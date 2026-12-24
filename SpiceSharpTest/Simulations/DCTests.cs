using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharpTest.Models;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class DCTests : Framework
{
    private Diode CreateDiode(string name, string anode, string cathode, string model)
    {
        var d = new Diode(name) { Model = model };
        d.Connect(anode, cathode);
        return d;
    }

    private DiodeModel CreateDiodeModel(string name, string parameters)
    {
        var model = new DiodeModel(name);
        ApplyParameters(model, parameters);
        return model;
    }

    [Test]
    public void When_DCSweepResistorParameter_Expect_Reference()
    {
        // Create the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0),
            new Resistor("R1", "in", "out", 1.0e4),
            new Resistor("R2", "out", "0", 1.0e4)
            );

        // Do a DC sweep where one of the sweeps is a parameter
        var dc = new DC("DC 1");
        dc.DCParameters.Sweeps.Add(new ParameterSweep("R2", "resistance", new LinearSweep(0.0, 1e4, 1e3), container =>
        {
            container.GetValue<ITemperatureBehavior>().Temperature();
        })); // Sweep R2 from 0 to 10k per 1k
        dc.DCParameters.Sweeps.Add(new ParameterSweep("V1", new LinearSweep(0, 5, 0.1))); // Sweep V1 from 0V to 5V per 100mV

        // Run simulation
        foreach (int _ in dc.Run(ckt))
        {
            double resistance = Math.Max(dc.GetCurrentSweepValue()[0], SpiceSharp.Components.Resistors.Parameters.MinimumResistance);
            double voltage = dc.GetCurrentSweepValue()[1];
            double expected = voltage * resistance / (resistance + 1.0e4);
            Assert.That(dc.GetVoltage("out"), Is.EqualTo(expected).Within(1e-12));
        }
    }

    [Test]
    public void When_DiodeDCTwice_Expect_NoException()
    {
        /*
         * Bug found by Marcin Golebiowski
         * Running simulations twice will give rise to errors. We are using a diode model here
         * in order to make sure we're use states, extra equations, etc.
         */

        var ckt = new Circuit
        {
            CreateDiode("D1", "OUT", "0", "1N914"),
            CreateDiodeModel("1N914", "Is=2.52e-9 Rs=0.568 N=1.752 Cjo=4e-12 M=0.4 tt=20e-9"),
            new VoltageSource("V1", "OUT", "0", 0.0)
        };

        // Create simulations
        var dc = new DC("DC 1", "V1", -1, 1, 10e-3);
        var op = new OP("OP 1");

        // Create exports
        var dcExportV1 = new RealPropertyExport(dc, "V1", "i");
        var dcExportV12 = new RealPropertyExport(dc, "V1", "i");
        var opExportV1 = new RealPropertyExport(op, "V1", "i");

        // Run DC and op
        foreach (int _ in dc.Run(ckt))
        {
            double v1 = dcExportV1.Value;
            double v12 = dcExportV12.Value;
        }
        foreach (int _ in dc.Run(ckt))
        {
            double v1 = dcExportV1.Value;
            double v12 = dcExportV12.Value;
        }
        foreach (int _ in op.Run(ckt))
        {
            double v1 = opExportV1.Value;
        }
    }

    [Test]
    public void When_DiodeDCRerun_Expect_Same()
    {
        var ckt = new Circuit
        {
            CreateDiode("D1", "OUT", "0", "1N914"),
            CreateDiodeModel("1N914", "Is=2.52e-9 Rs=0.568 N=1.752 Cjo=4e-12 M=0.4 tt=20e-9"),
            new VoltageSource("V1", "OUT", "0", 0.0)
        };

        // Create simulations
        var dc = new DC("DC 1", "V1", -1, 1, 10e-3);

        // Create exports
        var dcExportV1 = new RealPropertyExport(dc, "V1", "i");

        // First run: build the reference
        var r = new List<double>();
        foreach (int _ in dc.Run(ckt))
            r.Add(dcExportV1.Value);

        // Rerun: check with reference
        int index = 0;
        foreach (int _ in dc.Rerun())
            Assert.That(r[index++], Is.EqualTo(dcExportV1.Value).Within(1e-20));
    }

    [Test]
    public void When_MultipleDC_Expect_Reference()
    {
        /*
         * We test if the simulation can run twice on different circuits with
         * different number of equations.
         */
        var cktA = new Circuit(
            new VoltageSource("V1", "in", "0", 0),
            new Resistor("R1", "in", "out", 1e3),
            new Resistor("R2", "out", "0", 1e3));
        var cktB = new Circuit(
            new VoltageSource("V1", "in", "0", 0),
            new Resistor("R1", "in", "out", 1e3),
            new Resistor("R2", "out", "int", 1e3),
            new Resistor("R3", "int", "0", 1e3));

        var dc = new DC("dc", "V1", -2, 2, 0.1);
        foreach (int _ in dc.Run(cktB))
            Assert.That(dc.GetVoltage("out"), Is.EqualTo(dc.GetVoltage("in") * 2.0 / 3.0).Within(1e-12));
        foreach (int _ in dc.Run(cktA))
            Assert.That(dc.GetVoltage("out"), Is.EqualTo(dc.GetVoltage("in") * 0.5).Within(1e-12));
    }

    [Test]
    public void When_DCRun_Expect_YieldFlags()
    {
        // Create the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0),
            new Resistor("R1", "in", "out", 1.0e4),
            new Resistor("R2", "out", "0", 1.0e4)
            );

        // Create the simulation
        var dc = new DC("DC 1", [new ParameterSweep("R2", "resistance", new LinearSweep(0.0, 1e4, 1e3), container =>
        {
            container.GetValue<ITemperatureBehavior>().Temperature();
        })]);

        int flags = 0;
        foreach (int flag in dc.Run(ckt, mask: -1))
            flags |= flag;

        Assert.That(flags, Is.EqualTo(
            Simulation.BeforeSetup |
            Simulation.AfterSetup |
            Simulation.BeforeValidation |
            Simulation.AfterValidation |
            Simulation.BeforeExecute |
            Simulation.AfterExecute |
            Simulation.BeforeUnsetup |
            Simulation.AfterUnsetup |
            BiasingSimulation.BeforeTemperature |
            BiasingSimulation.AfterTemperature |
            DC.ExportSweep));
    }

    [Test]
    public void When_DCFrequencyBehaviors_Expect_NoExceptions()
    {
        // I needed a model that has some simulatable parameters in the frequency behavior
        // to check. To avoid also making the test being about simulating a model, I'll
        // simply check whether the export is successful.
        var m1 = new Mosfet1("M1", "d", "g", "0", "b", "MM");
        var model = new Mosfet1Model("MM");
        model
            .SetParameter("IS", 1e-32)
            .SetParameter("VTO", 3.03646)
            .SetParameter("LAMBDA", 0.0)
            .SetParameter("KP", 5.28747)
            .SetParameter("TOX", 200e-9)
            .SetParameter("CGSO", 6.5761e-6)
            .SetParameter("CGDO", 1e-11);

        // Create circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "g", "0", 0.0),
            new VoltageSource("V2", "d", "0", 0),
            new VoltageSource("V3", "b", "0", -5.0),
            m1, model);

        // Create simulation
        var dc = new DC("dc", [
            new ParameterSweep("V2", new LinearSweep(-5, 5, 0.5)),
            new ParameterSweep("V1", new LinearSweep(-5, 5, 0.5))
        ]);

        // --- REAL TEST ---
        dc.DCParameters.FrequencyBehaviors = true;

        // Create an export for a parameter that is not possible to get with normal execution
        var export = new RealPropertyExport(dc, "M1", "cgs");
        bool hasNoneZero = false;

        // Run the simulation and check that we at least get some non-zero values
        // The test implicitly also makes sure there are no exceptions
        foreach (int flag in dc.Run(ckt, Simulation.Exports))
        {
            // Find the parameter on 
            if (!export.Value.Equals(0.0))
                hasNoneZero = true;
        }
        Assert.That(hasNoneZero, Is.True);
    }

    [Test]
    public void When_DCFrequencyBehaviorsComplexState_Expect_Reference()
    {
        var ckt = CreateSweepCircuit();
        var dc = new DC("dc", "V1", 0, 5, 1);
        dc.DCParameters.FrequencyBehaviors = true;

        for (int run = 0; run < 2; run++)
        {
            int count = 0;
            foreach (int _ in run == 0 ? dc.Run(ckt) : dc.Rerun())
            {
                // There is no small-signal solution, so all complex values are 0
                Assert.That(dc.GetVoltage("out"), Is.EqualTo(count * 2.0 / 3.0).Within(1e-9));
                Assert.That(dc.GetComplexVoltage("out"), Is.EqualTo(Complex.Zero));
                Assert.That(dc.GetComplexVoltage("in", "out"), Is.EqualTo(Complex.Zero));
                Assert.That(dc.TryGetComplexVoltage("nonexistent", out Complex _), Is.False);
                count++;
            }
            Assert.That(count, Is.EqualTo(6));
        }

        var state = dc.GetState<IComplexSimulationState>();
        Assert.That(state.Solution[0], Is.EqualTo(Complex.Zero));
        Assert.That(state.Keys, Is.EquivalentTo(new[] { "0", "in", "out" }));
        Assert.That(state.Count, Is.EqualTo(3));
        Assert.That(state["out"].Value, Is.EqualTo(Complex.Zero));
        Assert.That(state.Comparer, Is.EqualTo(dc.BiasingParameters.NodeComparer));
        Assert.Throws<KeyNotFoundException>(() => _ = state["nonexistent"]);
    }

    [Test]
    public void When_DCFrequencyBehaviorsSubcircuit_Expect_Reference([Values(false, true)] bool localSolver)
    {
        var definition = new SubcircuitDefinition(new Circuit(
            new Resistor("R1", "a", "x", 1e3),
            new Resistor("R2", "x", "0", 1e3),
            new Capacitor("C1", "x", "0", 1e-9)), "a");
        var subckt = new Subcircuit("X1", definition, "in");
        subckt.SetParameter("localsolver", localSolver);
        var ckt = new Circuit(new VoltageSource("V1", "in", "0", 0), subckt);

        var dc = new DC("dc", "V1", 0, 5, 1);
        dc.DCParameters.FrequencyBehaviors = true;
        int count = 0;
        foreach (int _ in dc.Run(ckt))
        {
            Assert.That(dc.GetVoltage(new[] { "X1", "x" }), Is.EqualTo(count * 0.5).Within(1e-9));
            Assert.That(dc.GetComplexVoltage(new[] { "X1", "x" }), Is.EqualTo(Complex.Zero));
            count++;
        }
        Assert.That(count, Is.EqualTo(6));
    }

    [Test]
    public void When_DCParametersClone_Expect_Reference()
    {
        var parameters = new DCParameters { SweepMaxIterations = 5, FrequencyBehaviors = true };
        parameters.Sweeps.Add(new ParameterSweep("V1", new LinearSweep(0, 5, 1)));

        var clone = parameters.Clone();
        Assert.That(clone.SweepMaxIterations, Is.EqualTo(5));
        Assert.That(clone.FrequencyBehaviors, Is.True);
        Assert.That(clone.Sweeps, Has.Count.EqualTo(1));
    }

    private static Circuit CreateSweepCircuit() => new(
        new VoltageSource("V1", "in", "0", 1.0),
        new Resistor("R1", "in", "out", 1e3),
        new Resistor("R2", "out", "0", 2e3));

    private static DC CreateNestedSweep() => new("dc", [
        new ParameterSweep("R2", "resistance", new LinearSweep(1e3, 3e3, 1e3),
            container => container.GetValue<ITemperatureBehavior>().Temperature()),
        new ParameterSweep("V1", new LinearSweep(0, 5, 1.0))
    ]);

    private static void CheckRestored(Circuit ckt)
    {
        Assert.That(ckt["V1"].GetProperty<double>("dc"), Is.EqualTo(1.0));
        Assert.That(ckt["R2"].GetProperty<double>("resistance"), Is.EqualTo(2e3));

        // Other simulations shouldn't be affected by the sweep
        var op = new OP("op");
        foreach (int _ in op.Run(ckt))
            Assert.That(op.GetVoltage("out"), Is.EqualTo(2.0 / 3.0).Within(1e-9));
    }

    [Test]
    public void When_SweepEnds_Expect_OriginalValues()
    {
        var ckt = CreateSweepCircuit();
        var dc = CreateNestedSweep();

        // The rerun should give the same points
        for (int run = 0; run < 2; run++)
        {
            int count = 0;
            foreach (int _ in run == 0 ? dc.Run(ckt) : dc.Rerun())
            {
                double[] sweep = dc.GetCurrentSweepValue();
                Assert.That(sweep, Is.EqualTo(new double[] { (count / 6 + 1) * 1e3, count % 6 }).Within(1e-9));
                Assert.That(dc.GetVoltage("out"), Is.EqualTo(sweep[1] * sweep[0] / (sweep[0] + 1e3)).Within(1e-9));
                count++;
            }
            Assert.That(count, Is.EqualTo(18));
            CheckRestored(ckt);
        }
    }

    [Test]
    public void When_SweepStoppedEarly_Expect_OriginalValues()
    {
        var ckt = CreateSweepCircuit();
        int count = 0;
        foreach (int _ in CreateNestedSweep().Run(ckt))
        {
            if (++count == 9)
                break;
        }
        CheckRestored(ckt);
    }

    [Test]
    public void When_SweepFails_Expect_OriginalValues()
    {
        // A negative resistance is not allowed, so the second point throws an exception
        var ckt = CreateSweepCircuit();
        var dc = new DC("dc", [
            new ParameterSweep("V1", new double[] { 3.0 }),
            new ParameterSweep("R2", "resistance", new double[] { 1e3, -1.0 })
        ]);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            foreach (int _ in dc.Run(ckt)) { }
        });
        CheckRestored(ckt);
    }

    [Test]
    public void When_SweepParameterNotGiven_Expect_StillNotGiven()
    {
        // The resistance is calculated by the model, and the source uses its waveform if there is no DC value
        var model = new ResistorModel("RM");
        model.Parameters.SheetResistance = 50.0;
        var r1 = new Resistor("R1", "in", "0", "RM");
        r1.Parameters.Length = 10e-6;
        r1.Parameters.Width = 1e-6;
        var v1 = new VoltageSource("V1", "in", "0", new Pulse(2.0, 5.0, 1e-3, 1e-6, 1e-6, 1e-3, 2e-3));
        var ckt = new Circuit(v1, r1, model);

        var dc = new DC("dc", [
            new ParameterSweep("R1", "resistance", new LinearSweep(1e3, 3e3, 1e3),
                container => container.GetValue<ITemperatureBehavior>().Temperature()),
            new ParameterSweep("V1", new LinearSweep(0, 5, 1.0))
        ]);
        foreach (int _ in dc.Run(ckt)) { }

        Assert.That(r1.Parameters.Resistance.Given, Is.False);
        Assert.That(v1.Parameters.DcValue.Given, Is.False);

        var op = new OP("op");
        var current = new RealPropertyExport(op, "V1", "i");
        foreach (int _ in op.Run(ckt))
            Assert.That(current.Value, Is.EqualTo(-2.0 / 500.0).Within(1e-9));
    }
}
