using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Components.Distributed;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;

namespace SpiceSharpTest.Simulations
{
    [TestFixture]
    public class TruncationAllocationTests
    {
        private static IBiasingSimulationState CreateBiasingState()
        {
            var ckt = new Circuit(
                new VoltageSource("V1", "in", "0", 1.0),
                new Resistor("R1", "in", "0", 1e3));
            var op = new OP("op");
            foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
                return op.GetState<IBiasingSimulationState>();
            throw new InvalidOperationException("Operating point simulation did not yield a biasing state.");
        }

        private static double ComputeReferenceTruncate(
            SpiceMethod parameters,
            int order,
            double currentPrimary,
            double previousPrimary,
            double currentSecondary,
            double previousSecondary,
            double[] historyValues,
            double[] historyDeltas,
            bool isGear)
        {
            double volttol = parameters.AbsoluteTolerance +
                parameters.RelativeTolerance * Math.Max(Math.Abs(currentSecondary), Math.Abs(previousSecondary));
            double chargetol = Math.Max(Math.Abs(currentPrimary), Math.Abs(previousPrimary));
            chargetol = parameters.RelativeTolerance * Math.Max(chargetol, parameters.ChargeTolerance) / historyDeltas[0];
            double tol = Math.Max(volttol, chargetol);

            double[] diff = new double[historyValues.Length];
            double[] deltmp = new double[historyDeltas.Length];
            Array.Copy(historyValues, diff, historyValues.Length);
            Array.Copy(historyDeltas, deltmp, historyDeltas.Length);

            int j = order;
            while (true)
            {
                for (int i = 0; i <= j; i++)
                    diff[i] = (diff[i] - diff[i + 1]) / deltmp[i];
                if (--j < 0)
                    break;
                for (int i = 0; i <= j; i++)
                    deltmp[i] = deltmp[i + 1] + historyDeltas[i];
            }

            double factor = order switch
            {
                1 => 0.5,
                2 => isGear ? 0.2222222222 : 0.0833333333,
                3 => 0.1363636364,
                4 => 0.096,
                5 => 0.07299270073,
                6 => 0.05830903790,
                _ => double.NaN
            };

            double del = parameters.TrTol * tol / Math.Max(parameters.AbsoluteTolerance, factor * Math.Abs(diff[0]));
            if (order == 2)
                del = Math.Sqrt(del);
            else if (isGear && order > 2)
                del = Math.Exp(Math.Log(del) / order);
            return del;
        }

        private static (IIntegrationMethod Method, IDerivative Derivative, IIntegral Integral, double[] Deltas, double[] DerivValues, double[] IntegDerivatives)
            PrepareMethodHistory(SpiceMethod configuration)
        {
            var biasingState = CreateBiasingState();
            var method = configuration.Create(biasingState);
            var derivative = method.CreateDerivative();
            var integral = method.CreateIntegral();
            method.Initialize();

            // Establish initial state at t = 0
            derivative.Value = 0.0;
            integral.Derivative = 0.0;
            method.Accept();

            // Advance 4 steps with distinct non-linear values and varying timesteps
            double[] stepDeltas = [1e-6, 1.5e-6, 2.0e-6, 2.5e-6];
            double[] stepValues = [0.1, 0.45, 1.35, 3.20];
            double[] stepIntegDerivs = [0.2, 0.75, 1.90, 4.10];

            for (int step = 0; step < stepDeltas.Length; step++)
            {
                method.Prepare();
                method.Truncate(stepDeltas[step]);
                method.Probe();
                derivative.Value = stepValues[step];
                derivative.Derive();
                integral.Derivative = stepIntegDerivs[step];
                integral.Integrate();
                if (step < stepDeltas.Length - 1)
                    method.Accept();
            }

            // Capture history ordered from most recent (0) to oldest (3)
            int historyLength = method.MaxOrder + 2;
            double[] deltas = new double[historyLength];
            double[] derivValues = new double[historyLength];
            double[] integDerivs = new double[historyLength];
            for (int i = 0; i < historyLength; i++)
            {
                deltas[i] = method.GetPreviousTimestep(i);
                derivValues[i] = derivative.GetPreviousValue(i);
                integDerivs[i] = integral.GetPreviousDerivative(i);
            }

            return (method, derivative, integral, deltas, derivValues, integDerivs);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void When_TrapezoidalDerivativeTruncate_Expect_ZeroAllocationsAndExactValue(int order)
        {
            var config = new Trapezoidal { InitialStep = 1e-6, StopTime = 1e-3, MaxStep = 1e-4 };
            var (method, derivative, _, deltas, derivValues, _) = PrepareMethodHistory(config);
            method.Order = order;

            var truncatable = (ITruncatable)derivative;
            double expected = ComputeReferenceTruncate(
                config,
                order,
                derivative.Value,
                derivative.GetPreviousValue(1),
                derivative.Derivative,
                derivative.GetPreviousDerivative(1),
                derivValues,
                deltas,
                isGear: false);

            // Warm up JIT
            double warmup = truncatable.Truncate();
            Assert.That(warmup, Is.EqualTo(expected));

            long before = GC.GetAllocatedBytesForCurrentThread();
            double last = 0.0;
            for (int i = 0; i < 100; i++)
                last = truncatable.Truncate();
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L));
            Assert.That(last, Is.EqualTo(expected));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void When_TrapezoidalIntegralTruncate_Expect_ZeroAllocationsAndExactValue(int order)
        {
            var config = new Trapezoidal { InitialStep = 1e-6, StopTime = 1e-3, MaxStep = 1e-4 };
            var (method, _, integral, deltas, _, integDerivs) = PrepareMethodHistory(config);
            method.Order = order;

            var truncatable = (ITruncatable)integral;
            double expected = ComputeReferenceTruncate(
                config,
                order,
                integral.Derivative,
                integral.GetPreviousDerivative(1),
                integral.Value,
                integral.GetPreviousValue(1),
                integDerivs,
                deltas,
                isGear: false);

            // Warm up JIT
            double warmup = truncatable.Truncate();
            Assert.That(warmup, Is.EqualTo(expected));

            long before = GC.GetAllocatedBytesForCurrentThread();
            double last = 0.0;
            for (int i = 0; i < 100; i++)
                last = truncatable.Truncate();
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L));
            Assert.That(last, Is.EqualTo(expected));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void When_GearDerivativeTruncate_Expect_ZeroAllocationsAndExactValue(int order)
        {
            var config = new Gear { InitialStep = 1e-6, StopTime = 1e-3, MaxStep = 1e-4 };
            var (method, derivative, _, deltas, derivValues, _) = PrepareMethodHistory(config);
            method.Order = order;

            var truncatable = (ITruncatable)derivative;
            double expected = ComputeReferenceTruncate(
                config,
                order,
                derivative.Value,
                derivative.GetPreviousValue(1),
                derivative.Derivative,
                derivative.GetPreviousDerivative(1),
                derivValues,
                deltas,
                isGear: true);

            // Warm up JIT
            double warmup = truncatable.Truncate();
            Assert.That(warmup, Is.EqualTo(expected));

            long before = GC.GetAllocatedBytesForCurrentThread();
            double last = 0.0;
            for (int i = 0; i < 100; i++)
                last = truncatable.Truncate();
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L));
            Assert.That(last, Is.EqualTo(expected));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void When_GearIntegralTruncate_Expect_ZeroAllocationsAndExactValue(int order)
        {
            var config = new Gear { InitialStep = 1e-6, StopTime = 1e-3, MaxStep = 1e-4 };
            var (method, _, integral, deltas, _, integDerivs) = PrepareMethodHistory(config);
            method.Order = order;

            var truncatable = (ITruncatable)integral;
            double expected = ComputeReferenceTruncate(
                config,
                order,
                integral.Derivative,
                integral.GetPreviousDerivative(1),
                integral.Value,
                integral.GetPreviousValue(1),
                integDerivs,
                deltas,
                isGear: true);

            // Warm up JIT
            double warmup = truncatable.Truncate();
            Assert.That(warmup, Is.EqualTo(expected));

            long before = GC.GetAllocatedBytesForCurrentThread();
            double last = 0.0;
            for (int i = 0; i < 100; i++)
                last = truncatable.Truncate();
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L));
            Assert.That(last, Is.EqualTo(expected));
        }

        [Test]
        public void When_DelayedSignalSetProbedValuesSingle_Expect_ZeroAllocationsAndValueStored()
        {
            var signal = new DelayedSignal(1, 1e-6);

            // Warm up JIT
            signal.SetProbedValues(1.25);
            Assert.That(signal.GetValue(0, 0), Is.EqualTo(1.25));

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                signal.SetProbedValues(i * 0.5);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L));
            Assert.That(signal.GetValue(0, 0), Is.EqualTo(99 * 0.5));
        }

        [Test]
        public void When_DelayedSignalSetProbedValuesPair_Expect_ZeroAllocationsAndValuesStored()
        {
            var signal = new DelayedSignal(2, 1e-6);

            // Warm up JIT
            signal.SetProbedValues(1.25, -2.5);
            Assert.That(signal.GetValue(0, 0), Is.EqualTo(1.25));
            Assert.That(signal.GetValue(0, 1), Is.EqualTo(-2.5));

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                signal.SetProbedValues(i * 0.5, -i * 0.25);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L));
            Assert.That(signal.GetValue(0, 0), Is.EqualTo(99 * 0.5));
            Assert.That(signal.GetValue(0, 1), Is.EqualTo(-99 * 0.25));
        }

        [TestCase(2)]
        [TestCase(3)]
        public void When_DelayedSignalSetProbedValuesSingleWrongSize_Expect_ArgumentException(int size)
        {
            var signal = new DelayedSignal(size, 1e-6);
            var ex = Assert.Throws<ArgumentException>(() => signal.SetProbedValues(1.0));
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Message, Does.Contain("1"));
            Assert.That(ex.Message, Does.Contain(size.ToString()));
        }

        [TestCase(1)]
        [TestCase(3)]
        public void When_DelayedSignalSetProbedValuesPairWrongSize_Expect_ArgumentException(int size)
        {
            var signal = new DelayedSignal(size, 1e-6);
            var ex = Assert.Throws<ArgumentException>(() => signal.SetProbedValues(1.0, 2.0));
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex.Message, Does.Contain("2"));
            Assert.That(ex.Message, Does.Contain(size.ToString()));
        }
    }
}
