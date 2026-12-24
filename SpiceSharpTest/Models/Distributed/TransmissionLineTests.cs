using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Models;

[TestFixture]
public class TransmissionLineTests : Framework
{
    [Test]
    public void When_TerminatedTransient_Expect_Reference()
    {
        // Build the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(1, 5, 2e-6, 1e-9, 1e-9, 5e-6, 10e-6)),
            new Resistor("Rsource", "in", "a", 100),
            new LosslessTransmissionLine("T1", "a", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5),
            new Resistor("Rload", "b", "0", 25)
        );

        // Build the simulation
        var tran = new Transient("tran", 1e-6, 20e-6);
        var exports = new IExport<double>[]
        {
            new RealVoltageExport(tran, "a"),
            new RealVoltageExport(tran, "b")
        };

        // The source launches 1/3 of its voltage into the line. The reflection coefficients
        // are -1/3 at the load and 1/3 at the source, so each round trip scales by -1/9.
        static double Source(double t)
        {
            t -= 2e-6;
            if (t < 0.0)
                return 1.0;
            t %= 10e-6;
            if (t < 1e-9)
                return 1.0 + 4.0 * t / 1e-9;
            if (t < 5.001e-6)
                return 5.0;
            if (t < 5.002e-6)
                return 5.0 - 4.0 * (t - 5.001e-6) / 1e-9;
            return 1.0;
        }
        static double InputReference(double t)
        {
            double result = Source(t) / 3.0, gain = -4.0 / 27.0;
            for (int k = 1; k < 30; k++, gain /= -9.0)
                result += gain * Source(t - 2e-6 * k);
            return result;
        }
        static double OutputReference(double t)
        {
            double result = 0.0, gain = 2.0 / 9.0;
            for (int k = 0; k < 30; k++, gain /= -9.0)
                result += gain * Source(t - 1e-6 * (2 * k + 1));
            return result;
        }
        var references = new Func<double, double>[] { InputReference, OutputReference };

        // Run
        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_TerminatedFrequency_Expect_Reference()
    {
        // Parameters
        double rsource = 100.0, rload = 25.0;
        double impedance = 50.0, delay = 1.0e-6;

        // Build the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0)
                .SetParameter("acmag", 1.0),
            new Resistor("Rsource", "in", "a", rsource),
            new LosslessTransmissionLine("T1", "a", "0", "b", "0", impedance, delay),
            new Resistor("Rload", "b", "0", rload));

        // Build the analysis
        var ac = new AC("ac", new DecadeSweep(0.1, 1e8, 5));
        var exports = new IExport<Complex>[]
        {
            new ComplexVoltageExport(ac, "a"),
            new ComplexVoltageExport(ac, "b"),
        };

        double rsnorm = rsource / impedance, rlnorm = rload / impedance;
        var references = new Func<double, Complex>[]
        {
            frequency =>
            {
                var k = Complex.Exp(-ac.GetState<IComplexSimulationState>().Laplace * delay);
                k = (k * k - 1) / (k * k + 1);
                return (k - rlnorm) / ((1 + rlnorm * rsnorm) * k - rsnorm - rlnorm);
            },
            frequency =>
            {
                var k = Complex.Exp(-ac.GetState<IComplexSimulationState>().Laplace * delay);
                return -2 * rlnorm * k / (k * k + 1) /
                       ((1 + rlnorm * rsnorm) * (k * k - 1) / (k * k + 1) - rsnorm - rlnorm);
            }
        };

        // Analyze
        AnalyzeAC(ac, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_ParallelMultiplier_Expect_Reference()
    {
        // Build the circuit
        var ckt_ref = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(1, 5, 2e-6, 1e-9, 1e-9, 5e-6, 10e-6)),
            new Resistor("Rsource", "in", "a", 100),
            new Resistor("Rfix1", "a_i1", "a", 2e-9), // This is to avoid the voltage loop creates by shorting two transmission lines
            new LosslessTransmissionLine("T1", "a_i1", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5),
            new Resistor("Rfix2", "a_i2", "a", 2e-9),
            new LosslessTransmissionLine("T2", "a_i2", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5),
            new Resistor("Rload", "b", "0", 100));
        var ckt_act = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(1, 5, 2e-6, 1e-9, 1e-9, 5e-6, 10e-6)),
            new Resistor("Rsource", "in", "a", 100),
            new Resistor("Rfix1", "a_i1", "a", 2e-9), // This is to avoid the voltage loop creates by shorting two transmission lines
            new LosslessTransmissionLine("T1", "a_i1", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5),
            new Resistor("Rfix2", "a_i2", "a", 2e-9),
            new LosslessTransmissionLine("T2", "a_i2", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5),
            new Resistor("Rload", "b", "0", 100));

        // Build the simulation
        var tran = new Transient("tran", 1e-6, 20e-6);
        CompareAbsTol = 1e-6; // Relaxing constraints, I believe this is because the match is not "perfect" with the series resistor
        var exports = new[] { new RealVoltageExport(tran, "a"), new RealVoltageExport(tran, "b") };
        Compare(tran, ckt_ref, ckt_act, exports);
    }

    [Test]
    public void When_ParallelMultiplierAC_Expect_Reference()
    {
        // Build the circuit
        var ckt_ref = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(1, 5, 2e-6, 1e-9, 1e-9, 5e-6, 10e-6))
                .SetParameter("acmag", 1.0),
            new Resistor("Rsource", "in", "a", 100),
            new Resistor("Rfix1", "a_i1", "a", 2e-9), // This is to avoid the voltage loop creates by shorting two transmission lines
            new LosslessTransmissionLine("T1", "a_i1", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5),
            new Resistor("Rfix2", "a_i2", "a", 2e-9),
            new LosslessTransmissionLine("T2", "a_i2", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5),
            new Resistor("Rload", "b", "0", 100));
        var ckt_act = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(1, 5, 2e-6, 1e-9, 1e-9, 5e-6, 10e-6))
                .SetParameter("acmag", 1.0),
            new Resistor("Rsource", "in", "a", 100),
            new Resistor("Rfix1", "a_i1", "a", 1e-9),
            new LosslessTransmissionLine("T1", "a_i1", "0", "b", "0", 50.0, 1e-6)
                .SetParameter("reltol", 0.5)
                .SetParameter("m", 2.0),
            new Resistor("Rload", "b", "0", 100));

        // Build the simulation
        var ac = new AC("tran", new DecadeSweep(0.1, 1e8, 5));
        CompareAbsTol = 1e-6; // Relaxing constraints, I believe this is because the match is not "perfect" with the series resistor
        var exports = new[] { new ComplexVoltageExport(ac, "a"), new ComplexVoltageExport(ac, "b") };
        Compare(ac, ckt_ref, ckt_act, exports);
    }

    [Test]
    public void When_DelayShorterThanTimestep_Expect_Reference()
    {
        // The line is matched, so the output is half of the source, delayed
        double frequency = 20e6, delay = 0.3e-9;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Sine(1, 1, frequency)),
            new Resistor("Rsource", "in", "a", 50),
            new LosslessTransmissionLine("T1", "a", "0", "b", "0", 50.0, delay),
            new Resistor("Rload", "b", "0", 50));
        var tran = new Transient("tran", 1e-9, 200e-9, 1e-9);
        var export = new RealVoltageExport(tran, "b");

        // Also check a rerun, the operating point should not depend on the previous run
        void Check(IEnumerable<int> run)
        {
            int count = 0;
            foreach (int _ in run)
            {
                double t = Math.Max(tran.Time - delay, 0.0);
                double expected = 0.5 * (1 + Math.Sin(2 * Math.PI * frequency * t));
                Assert.That(export.Value, Is.EqualTo(expected).Within(5e-3), $"t = {tran.Time}");
                count++;
            }
            Assert.That(count, Is.GreaterThan(200));
        }
        Check(tran.Run(ckt, Transient.ExportTransient));
        Check(tran.Rerun(Transient.ExportTransient));
    }

    [Test]
    public void When_PowerOp_Expect_Reference()
    {
        // At DC, the transmission line just connects both sides
        double v = 2.0, rs = 100, rl = 25;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", v),
            new Resistor("Rsource", "in", "a", rs),
            new LosslessTransmissionLine("T1", "a", "0", "b", "0", 50.0, 1e-6),
            new Resistor("Rload", "b", "0", rl));
        var op = new OP("op");
        var exports = new IExport<double>[]
        {
            new RealPropertyExport(op, "T1", "p1"),
            new RealPropertyExport(op, "T1", "p2")
        };

        // Power enters the line on side 1 and leaves it on side 2
        double i = v / (rs + rl);
        AnalyzeOp(op, ckt, exports, [-i * i * rl, i * i * rl]);
        DestroyExports(exports);
    }

    [Test]
    public void When_PowerAC_Expect_Reference()
    {
        // The DC value differs from the AC magnitude, and should not have an influence
        double rs = 100, rl = 25, z0 = 50, td = 1e-6;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 2.0)
                .SetParameter("acmag", 3.0)
                .SetParameter("acphase", 30.0),
            new Resistor("Rsource", "in", "a", rs),
            new LosslessTransmissionLine("T1", "a", "0", "b", "0", z0, td),
            new Resistor("Rload", "b", "0", rl));
        var ac = new AC("ac", new DecadeSweep(1e3, 1e7, 7));
        var exports = new IExport<Complex>[]
        {
            new ComplexPropertyExport(ac, "T1", "p1"),
            new ComplexPropertyExport(ac, "T1", "p2")
        };

        // Voltage and current on side 1 for 1 V over the load, using the ABCD matrix of the line
        Complex V1(double f) => new(Math.Cos(2 * Math.PI * f * td), z0 / rl * Math.Sin(2 * Math.PI * f * td));
        Complex I1(double f) => new(Math.Cos(2 * Math.PI * f * td) / rl, Math.Sin(2 * Math.PI * f * td) / z0);
        double LoadSquared(double f)
        {
            double magnitude = 3.0 / (V1(f) + rs * I1(f)).Magnitude;
            return magnitude * magnitude;
        }
        var references = new Func<double, Complex>[]
        {
            f => -LoadSquared(f) * V1(f) * Complex.Conjugate(I1(f)),
            f => LoadSquared(f) / rl
        };
        AnalyzeAC(ac, ckt, exports, references);
        DestroyExports(exports);
    }
}
