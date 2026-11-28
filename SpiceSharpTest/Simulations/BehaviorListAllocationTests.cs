using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.ParallelComponents;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace SpiceSharpTest.Simulations
{
    [TestFixture]
    public class BehaviorListAllocationTests
    {
        private sealed class StubBehavior : Behavior
        {
            public StubBehavior(string name)
                : base(name)
            {
            }
        }

        [Test]
        public void When_IteratingEmptyBehaviorList_Expect_ZeroHeapAllocations()
        {
            var list = new BehaviorList<IBehavior>(Array.Empty<IBehavior>());

            // Warm up JIT
            int count = 0;
            foreach (var behavior in list)
            {
                if (behavior != null)
                    count++;
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                foreach (var behavior in list)
                {
                    if (behavior != null)
                        count++;
                }
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(count, Is.EqualTo(0));
            Assert.That(after - before, Is.EqualTo(0L));
        }

        [Test]
        public void When_IteratingPopulatedBehaviorList_Expect_ZeroHeapAllocationsAndExactOrder()
        {
            var items = new IBehavior[]
            {
                new StubBehavior("B1"),
                new StubBehavior("B2"),
                new StubBehavior("B3"),
                new StubBehavior("B4")
            };
            var list = new BehaviorList<IBehavior>(items);

            // Verify struct enumerator order
            var observed = new List<IBehavior>();
            foreach (var behavior in list)
                observed.Add(behavior);
            Assert.That(observed, Is.EqualTo(items));

            // Verify explicit IEnumerable<T> and IEnumerable implementations
            var fromGeneric = new List<IBehavior>();
            IEnumerable<IBehavior> genericEnumerable = list;
            foreach (var behavior in genericEnumerable)
                fromGeneric.Add(behavior);
            Assert.That(fromGeneric, Is.EqualTo(items));

            var fromNonGeneric = new List<object>();
            IEnumerable nonGenericEnumerable = list;
            foreach (var behavior in nonGenericEnumerable)
                fromNonGeneric.Add(behavior);
            Assert.That(fromNonGeneric, Is.EqualTo(items));

            // Warm up JIT
            int visits = 0;
            foreach (var behavior in list)
            {
                if (behavior != null)
                    visits++;
            }
            visits = 0;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                foreach (var behavior in list)
                {
                    if (behavior != null)
                        visits++;
                }
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(visits, Is.EqualTo(40000));
            Assert.That(after - before, Is.EqualTo(0L));
        }

        [Test]
        public void When_TPLWorkDistributorExecutes_Expect_EmptySingleAndMultipleHandled()
        {
            var distributor = new TPLWorkDistributor();

            Assert.That(() => distributor.Execute(null), Throws.ArgumentNullException);
            Assert.That(() => distributor.Execute(Array.Empty<Action>()), Throws.Nothing);

            int singleRuns = 0;
            distributor.Execute(new Action[] { () => Interlocked.Increment(ref singleRuns) });
            Assert.That(singleRuns, Is.EqualTo(1));

            const int itemCount = 64;
            var executed = new int[itemCount];
            var actions = new Action[itemCount];
            for (int i = 0; i < itemCount; i++)
            {
                int index = i;
                actions[i] = () => Interlocked.Increment(ref executed[index]);
            }

            distributor.Execute(actions);
            for (int i = 0; i < itemCount; i++)
                Assert.That(executed[i], Is.EqualTo(1));
        }

        [Test]
        public void When_TPLBooleanAndWorkDistributorExecutes_Expect_AllMethodsEvaluatedAndCombined()
        {
            var distributor = new TPLBooleanAndWorkDistributor();

            Assert.That(() => distributor.Execute((IReadOnlyList<Func<bool>>)null), Throws.ArgumentNullException);
            Assert.That(distributor.Execute(Array.Empty<Func<bool>>()), Is.True);

            int singleTrueCalls = 0;
            Assert.That(distributor.Execute(new Func<bool>[]
            {
                () =>
                {
                    Interlocked.Increment(ref singleTrueCalls);
                    return true;
                }
            }), Is.True);
            Assert.That(singleTrueCalls, Is.EqualTo(1));

            int singleFalseCalls = 0;
            Assert.That(distributor.Execute(new Func<bool>[]
            {
                () =>
                {
                    Interlocked.Increment(ref singleFalseCalls);
                    return false;
                }
            }), Is.False);
            Assert.That(singleFalseCalls, Is.EqualTo(1));

            // Concurrent stress: all true and single false at varying positions, ensuring no short-circuit
            const int itemCount = 64;
            for (int round = 0; round < 50; round++)
            {
                int falseIndex = round % 2 == 0 ? -1 : (round * 7) % itemCount;
                int callCount = 0;
                var funcs = new Func<bool>[itemCount];
                for (int i = 0; i < itemCount; i++)
                {
                    int index = i;
                    funcs[i] = () =>
                    {
                        Interlocked.Increment(ref callCount);
                        return index != falseIndex;
                    };
                }

                bool result = distributor.Execute(funcs);
                Assert.That(callCount, Is.EqualTo(itemCount));
                Assert.That(result, Is.EqualTo(falseIndex < 0));
            }
        }

        private sealed class FakeIterationState : IIterationSimulationState
        {
            public IterationModes Mode { get; set; } = IterationModes.Float;
            public double SourceFactor { get; set; } = 1.0;
            public double Gmin { get; set; } = 1e-12;
            public bool IsConvergent { get; set; } = true;
        }

        private sealed class ParallelBiasingHarness : SpiceSharp.Components.ParallelComponents.Biasing
        {
            private ParallelBiasingHarness()
                : base(null)
            {
            }

            public static IIterationSimulationState CreateIterationState(IIterationSimulationState parent)
                => new IterationSimulationState(parent);
        }

        [Test]
        public void When_ParallelIterationStateAccessedConcurrently_Expect_ParentStatePropagatedAndResetVisible()
        {
            Assert.That(() => ParallelBiasingHarness.CreateIterationState(null), Throws.ArgumentNullException);

            var parent = new FakeIterationState
            {
                Mode = IterationModes.Junction,
                SourceFactor = 0.5,
                Gmin = 1e-9,
                IsConvergent = true
            };
            var state = ParallelBiasingHarness.CreateIterationState(parent);

            Assert.That(state.Mode, Is.EqualTo(IterationModes.Junction));
            Assert.That(state.SourceFactor, Is.EqualTo(0.5));
            Assert.That(state.Gmin, Is.EqualTo(1e-9));
            Assert.That(state.IsConvergent, Is.True);

            // Concurrent writes setting IsConvergent = false must propagate to parent
            var distributor = new TPLWorkDistributor();
            var actions = new Action[32];
            for (int i = 0; i < actions.Length; i++)
            {
                int index = i;
                actions[i] = () =>
                {
                    if (index % 3 == 0)
                        state.IsConvergent = false;
                    else
                        _ = state.IsConvergent;
                };
            }

            distributor.Execute(actions);
            Assert.That(parent.IsConvergent, Is.False);
            Assert.That(state.IsConvergent, Is.False);

            // Direct parent reset between Newton iterations must be immediately visible through wrapper
            parent.IsConvergent = true;
            Assert.That(state.IsConvergent, Is.True);

            // Setting true through wrapper must propagate to parent
            state.IsConvergent = false;
            Assert.That(parent.IsConvergent, Is.False);
            state.IsConvergent = true;
            Assert.That(parent.IsConvergent, Is.True);
        }

        [Test]
        public void When_ParallelNonlinearCircuitSolved_Expect_ParityWithSerialCircuit()
        {
            var serialCircuit = BuildNonlinearCircuit(parallel: false);
            var parallelCircuit = BuildNonlinearCircuit(parallel: true);

            var serialDc = new DC("serial", "V1", 0.0, 5.0, 0.25);
            var parallelDc = new DC("parallel", "V1", 0.0, 5.0, 0.25);

            var serialResults = new List<double>();
            foreach (int _ in serialDc.Run(serialCircuit))
                serialResults.Add(serialDc.GetVoltage("out0"));

            var parallelResults = new List<double>();
            foreach (int _ in parallelDc.Run(parallelCircuit))
                parallelResults.Add(parallelDc.GetVoltage("out0"));

            Assert.That(parallelResults.Count, Is.EqualTo(serialResults.Count));
            Assert.That(serialResults.Count, Is.GreaterThan(0));
            for (int i = 0; i < serialResults.Count; i++)
                Assert.That(parallelResults[i], Is.EqualTo(serialResults[i]).Within(1e-12));
        }

        [Test]
        public void When_Mosfet2SimulatedWithVelocitySaturation_Expect_DcAndTransientParity()
        {
            // Exercise DC sweep with MaxDriftVelocity > 0 so the quartic solver scratch buffers run across iterations
            var dcCircuit1 = BuildMosfet2Circuit(vmax: 1.0e5);
            var dcCircuit2 = BuildMosfet2Circuit(vmax: 1.0e5);

            var dc1 = new DC("dc1", new[]
            {
                new ParameterSweep("Vds", new LinearSweep(0.0, 3.0, 0.5)),
                new ParameterSweep("Vgs", new LinearSweep(0.0, 3.0, 0.5))
            });
            var dc2 = new DC("dc2", new[]
            {
                new ParameterSweep("Vds", new LinearSweep(0.0, 3.0, 0.5)),
                new ParameterSweep("Vgs", new LinearSweep(0.0, 3.0, 0.5))
            });

            var idExport1 = new RealPropertyExport(dc1, "Vds", "i");
            var idExport2 = new RealPropertyExport(dc2, "Vds", "i");

            var dcValues1 = new List<double>();
            foreach (int _ in dc1.Run(dcCircuit1))
                dcValues1.Add(idExport1.Value);

            var dcValues2 = new List<double>();
            foreach (int _ in dc2.Run(dcCircuit2))
                dcValues2.Add(idExport2.Value);

            Assert.That(dcValues1.Count, Is.EqualTo(49));
            Assert.That(dcValues2, Is.EqualTo(dcValues1));
            // Verify non-trivial drain current in saturation
            Assert.That(Math.Abs(dcValues1[dcValues1.Count - 1]), Is.GreaterThan(1e-5));

            // Exercise transient switching with MaxDriftVelocity > 0
            var tranCircuit1 = BuildMosfet2TransientCircuit(vmax: 1.0e5);
            var tranCircuit2 = BuildMosfet2TransientCircuit(vmax: 1.0e5);
            var tran1 = new Transient("tran1", 1e-8, 2e-6);
            var tran2 = new Transient("tran2", 1e-8, 2e-6);

            var tranValues1 = new List<double>();
            foreach (int _ in tran1.Run(tranCircuit1))
                tranValues1.Add(tran1.GetVoltage("out"));

            var tranValues2 = new List<double>();
            foreach (int _ in tran2.Run(tranCircuit2))
                tranValues2.Add(tran2.GetVoltage("out"));

            Assert.That(tranValues1.Count, Is.GreaterThan(10));
            Assert.That(tranValues2, Is.EqualTo(tranValues1));
        }

        private static Circuit BuildNonlinearCircuit(bool parallel)
        {
            var entities = new List<IEntity>();
            var diodeModel = new DiodeModel("DMOD");
            diodeModel.Parameters.SaturationCurrent = 1e-12;
            var mosModel = new Mosfet2Model("MMOD");
            mosModel.Parameters.Vt0 = 0.7;
            mosModel.Parameters.Transconductance = 5e-5;
            mosModel.Parameters.SubstrateDoping = 1e16;
            mosModel.Parameters.OxideThickness = 20e-9;
            mosModel.Parameters.MaxDriftVelocity = 1e5;

            var branchEntities = new List<IEntity>();
            for (int i = 0; i < 16; i++)
            {
                string outNode = $"out{i}";
                string midNode = $"mid{i}";
                branchEntities.Add(new Resistor($"R{i}", "in", outNode, 1e3 + i * 100.0));
                branchEntities.Add(new Diode($"D{i}", outNode, midNode, "DMOD"));
                branchEntities.Add(new Mosfet2($"M{i}", midNode, "in", "0", "0", "MMOD")
                    .SetParameter("w", 10e-6)
                    .SetParameter("l", 2e-6));
            }

            entities.Add(diodeModel);
            entities.Add(mosModel);
            entities.Add(new VoltageSource("V1", "in", "0", 2.5));

            if (parallel)
            {
                var p = new SpiceSharp.Components.Parallel("P1", branchEntities);
                p.SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IBiasingBehavior), new TPLWorkDistributor()));
                p.SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IConvergenceBehavior), new TPLBooleanAndWorkDistributor()));
                entities.Add(p);
            }
            else
            {
                entities.AddRange(branchEntities);
            }

            return new Circuit(entities);
        }

        private static Circuit BuildMosfet2Circuit(double vmax)
        {
            var model = new Mosfet2Model("NFET");
            model.Parameters.Vt0 = 0.7;
            model.Parameters.Transconductance = 5e-5;
            model.Parameters.SubstrateDoping = 1e16;
            model.Parameters.OxideThickness = 20e-9;
            model.Parameters.MaxDriftVelocity = vmax;

            return new Circuit(
                new VoltageSource("Vgs", "g", "0", 2.0),
                new VoltageSource("Vds", "d", "0", 2.0),
                new Mosfet2("M1", "d", "g", "0", "0", "NFET")
                    .SetParameter("w", 10e-6)
                    .SetParameter("l", 2e-6),
                model
            );
        }

        private static Circuit BuildMosfet2TransientCircuit(double vmax)
        {
            var model = new Mosfet2Model("NFET");
            model.Parameters.Vt0 = 0.7;
            model.Parameters.Transconductance = 5e-5;
            model.Parameters.SubstrateDoping = 1e16;
            model.Parameters.OxideThickness = 20e-9;
            model.Parameters.MaxDriftVelocity = vmax;

            return new Circuit(
                new VoltageSource("Vin", "in", "0", new Pulse(0.0, 3.3, 0.2e-6, 1e-8, 1e-8, 0.8e-6, 2e-6)),
                new VoltageSource("Vdd", "vdd", "0", 3.3),
                new Resistor("R1", "vdd", "out", 10e3),
                new Capacitor("C1", "out", "0", 10e-12),
                new Mosfet2("M1", "out", "in", "0", "0", "NFET")
                    .SetParameter("w", 10e-6)
                    .SetParameter("l", 2e-6),
                model
            );
        }
    }
}
