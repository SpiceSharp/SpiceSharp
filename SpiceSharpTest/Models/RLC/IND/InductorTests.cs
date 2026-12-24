using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using SpiceSharp.Validation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace SpiceSharpTest.Models;

[TestFixture]
public class InductorTests : Framework
{
    [Test]
    public void When_LowpassRLOP_Expect_Reference()
    {
        /*
         * Lowpass RL circuit
         * The inductor should act like an short circuit
         */
        var ckt = new Circuit(
            new VoltageSource("V1", "IN", "0", 1.0),
            new Inductor("L1", "IN", "OUT", 1e-3),
            new Resistor("R1", "OUT", "0", 1.0e3));

        // Create simulation
        var op = new OP("op");

        // Create exports
        var exports = new IExport<double>[1];
        exports[0] = new RealVoltageExport(op, "OUT");

        // Create references
        double[] references = [1.0];

        // Run test
        AnalyzeOp(op, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_LowpassRLSmallSignal_Expect_Reference()
    {
        /*
         * Lowpass RL filter in the frequency domain should have a single pole at s=-2pi*R/L
         */
        // Create circuit
        double resistance = 1;
        double inductance = 1e-3;
        var ckt = new Circuit(
            new VoltageSource("V1", "IN", "0", 0.0)
                .SetParameter("acmag", 1.0),
            new Inductor("L1", "IN", "OUT", inductance),
            new Resistor("R1", "OUT", "0", resistance));

        // Create simulation
        var ac = new AC("ac", new DecadeSweep(0.1, 1e6, 10));

        // Create exports
        var exports = new IExport<Complex>[1];
        exports[0] = new ComplexVoltageExport(ac, "OUT");

        // Create references
        Func<double, Complex>[] references = [f => 1.0 / new Complex(1.0, inductance / resistance * 2 * Math.PI * f)];

        // Run test
        AnalyzeAC(ac, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_LCTankTransient_Expect_Reference()
    {
        /*
         * Test for LC tank circuit, an inductor parallel with a capacitor will resonate at a frequency of 1/(2*pi*sqrt(LC))
         */
        // Build circuit
        double capacitance = 1e-3;
        double inductance = 1e-6;
        double initialCurrent = 1e-3;
        var ckt = new Circuit(
            new Inductor("L1", "OUT", "0", inductance)
                .SetParameter("ic", initialCurrent),
            new Capacitor("C1", "OUT", "0", capacitance)
            );

        /*
         * WARNING: An LC tank is a circuit that oscillates and does not converge. This causes the global truncation error
         * to increase as time goes by!
         * For this reason, the absolute tolerance is made a little bit less strict.
         */
        AbsTol = 1e-9;

        // Create simulation
        var tran = new Transient("tran", 1e-9, 1e-3, 1e-7);
        tran.TimeParameters.InitialConditions["OUT"] = 0.0;
        tran.TimeParameters.UseIc = true;

        // Create exports
        var exports = new IExport<double>[1];
        exports[0] = new RealPropertyExport(tran, "C1", "v");

        // Create reference function
        double amplitude = Math.Sqrt(inductance / capacitance) * initialCurrent;
        double omega = 1.0 / Math.Sqrt(inductance * capacitance);
        Func<double, double>[] references = [t => -amplitude * Math.Sin(omega * t)];

        // Run test
        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_InductorLoop_Expect_SimulationValidationFailedException()
    {
        var ckt = new Circuit(
            new CurrentSource("I1", "in", "0", 1e-3),
            new Inductor("L1", "in", "0", 1e-6),
            new Inductor("L2", "in", "0", 1e-6));

        var op = new OP("op");
        var ex = Assert.Throws<ValidationFailedException>(() => op.RunToEnd(ckt));
        Assert.That(ex.Rules.ViolationCount, Is.EqualTo(1));
        var violation = ex.Rules.Violations.First();
        Assert.That(violation, Is.InstanceOf<VoltageLoopRuleViolation>());
    }

    [Test]
    public void When_InductorIC_Expect_Reference()
    {
        double L = 1.0, R = 1.0e3, i0 = 1.0;
        double tau = L / R;

        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0),
            new Inductor("L1", "in", "out", L).SetParameter("ic", i0),
            new Resistor("R1", "out", "0", R));

        // Make small timesteps for the transient simulation to ensure small truncation errors
        var tran = new Transient("tran", new Trapezoidal() { StopTime = 1e-3, MaxStep = 1e-6 });
        tran.TimeParameters.UseIc = true;
        var exports = new IExport<double>[] { new RealVoltageExport(tran, "out") };
        var references = new Func<double, double>[] { time => time > 0 ? i0 * R * Math.Exp(-time / tau) : 0.0 };

        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_InductanceExported_Expect_Reference()
    {
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "a", 1.0),
            new Inductor("L1", "a", "0", 1e-6)
                .SetParameter("m", 2.0)
                .SetParameter("n", 3.0),
            new Resistor("R1", "a", "0", 1.0));
        double expected = 1.5e-6;

        void Check(ISimulation simulation, IEnumerable<int> run)
        {
            var export = new RealPropertyExport(simulation, "L1", "l");
            int count = 0;
            foreach (int _ in run)
            {
                Assert.That(export.Value, Is.EqualTo(expected).Within(1e-9).Percent);

                // The full name is the value that was specified
                Assert.That(simulation.GetProperty("L1", "inductance"), Is.EqualTo(1e-6));
                count++;
            }
            Assert.That(count, Is.GreaterThan(0));
        }
        var op = new OP("op");
        Check(op, op.Run(ckt));
        var ac = new AC("ac", new DecadeSweep(1, 100, 1));
        Check(ac, ac.Run(ckt));
        var tran = new Transient("tran", 1e-6, 1e-5);
        Check(tran, tran.Run(ckt));
    }
}
