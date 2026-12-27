using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Validation;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests that a simulation can be used again after a run that did not reach its end.
/// </summary>
[TestFixture]
public class SimulationReuseTests
{
    private static Circuit CreateDivider() => new(
        new VoltageSource("V1", "in", "0", 10.0),
        new Resistor("R1", "in", "out", 1e3),
        new Resistor("R2", "out", "0", 1e3));

    private static void CheckEnded(ISimulation simulation)
    {
        Assert.That(simulation.CurrentRun, Is.EqualTo(-1));
        Assert.That(simulation.Status, Is.EqualTo(SimulationStatus.None));
    }

    private static void CheckDivider(OP op, IEnumerable<int> run)
    {
        int count = 0;
        foreach (int _ in run)
        {
            Assert.That(op.GetVoltage("out"), Is.EqualTo(5.0).Within(1e-9));
            count++;
        }
        Assert.That(count, Is.EqualTo(1));
        CheckEnded(op);
    }

    [Test]
    public void When_ValidationFails_Expect_CanRunAgain()
    {
        var op = new OP("op");
        var invalid = new Circuit(new VoltageSource("V1", "in", "0", 10.0), new Capacitor("C1", "in", "out", 1e-6));
        Assert.Throws<ValidationFailedException>(() => op.Run(invalid).ToArray());
        CheckEnded(op);
        CheckDivider(op, op.Run(CreateDivider()));
    }

    [Test]
    public void When_EntitiesAreNull_Expect_CanRunAgain()
    {
        var op = new OP("op");
        Assert.Throws<ArgumentNullException>(() => op.Run(null).ToArray());
        CheckEnded(op);
        CheckDivider(op, op.Run(CreateDivider()));
    }

    [TestCase(Simulation.BeforeSetup)]
    [TestCase(Simulation.AfterSetup)]
    [TestCase(Simulation.BeforeValidation)]
    [TestCase(Simulation.AfterValidation)]
    [TestCase(Simulation.BeforeExecute)]
    [TestCase(OP.ExportOperatingPoint)]
    [TestCase(Simulation.AfterExecute)]
    [TestCase(Simulation.BeforeUnsetup)]
    [TestCase(Simulation.AfterUnsetup)]
    public void When_RunStoppedEarly_Expect_CanRunAgain(int flag)
    {
        var op = new OP("op");
        foreach (int _ in op.Run(CreateDivider(), flag))
            break;
        CheckEnded(op);
        CheckDivider(op, op.Run(CreateDivider()));
    }

    [TestCase(Simulation.BeforeExecute)]
    [TestCase(OP.ExportOperatingPoint)]
    [TestCase(Simulation.AfterExecute)]
    [TestCase(Simulation.BeforeUnsetup)]
    [TestCase(Simulation.AfterUnsetup)]
    public void When_RerunStoppedEarly_Expect_CanRerun(int flag)
    {
        var op = new OP("op");
        CheckDivider(op, op.Run(CreateDivider()));
        foreach (int _ in op.Rerun(flag))
            break;
        CheckEnded(op);
        CheckDivider(op, op.Rerun());
    }

    [Test]
    public void When_RunIsActive_Expect_SecondRunThrowsAndFirstContinues()
    {
        var op = new OP("op");
        var ckt = CreateDivider();
        int count = 0;
        foreach (int _ in op.Run(ckt))
        {
            int run = op.CurrentRun;
            Assert.Throws<ArgumentException>(() => op.Run(ckt).ToArray());
            Assert.Throws<ArgumentException>(() => op.Rerun().ToArray());
            Assert.That(op.CurrentRun, Is.EqualTo(run));
            Assert.That(op.GetVoltage("out"), Is.EqualTo(5.0).Within(1e-9));
            count++;
        }
        Assert.That(count, Is.EqualTo(1));
        CheckEnded(op);
    }

    [Test]
    public void When_StartedAgainAfterUnsetup_Expect_NewRunStaysActive()
    {
        var op = new OP("op");
        using var first = op.Run(CreateDivider(), Simulation.AfterUnsetup).GetEnumerator();
        Assert.That(first.MoveNext(), Is.True);

        // Ending the first enumeration should not end the second run
        using var second = op.Run(CreateDivider()).GetEnumerator();
        Assert.That(second.MoveNext(), Is.True);
        Assert.That(first.MoveNext(), Is.False);
        Assert.That(op.CurrentRun, Is.EqualTo(1));
        Assert.That(op.GetVoltage("out"), Is.EqualTo(5.0).Within(1e-9));
    }

    [Test]
    public void When_SourceSteppingThrows_Expect_FullSourcesInNextRun()
    {
        var op = new OP("op");
        op.BiasingParameters.NoOperatingPointIterate = true;
        op.BiasingParameters.GminSteps = 0;
        op.BiasingParameters.SourceSteps = 10;
        static void Fail(object sender, LoadStateEventArgs args) => throw new SpiceSharpException("Load failed");
        op.BeforeLoad += Fail;
        Assert.Throws<SpiceSharpException>(() => op.Run(CreateDivider()).ToArray());
        CheckEnded(op);

        op.BeforeLoad -= Fail;
        op.BiasingParameters.NoOperatingPointIterate = false;
        CheckDivider(op, op.Run(CreateDivider()));
    }

    [Test]
    public void When_OperatingPointThrows_Expect_InitialConditionReleasedInNextRun()
    {
        // The capacitor starts at 0 V and charges to 10 V in 10 time constants
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 10.0),
            new Resistor("R1", "in", "out", 1e3),
            new Capacitor("C1", "out", "0", 1e-6));
        var tran = new Transient("tran", 1e-5, 10e-3);
        tran.TimeParameters.InitialConditions["out"] = 0.0;
        static void Fail(object sender, LoadStateEventArgs args) => throw new SpiceSharpException("Load failed");
        tran.BeforeLoad += Fail;
        Assert.Throws<SpiceSharpException>(() => tran.Run(ckt).ToArray());
        CheckEnded(tran);

        tran.BeforeLoad -= Fail;
        double last = double.NaN;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
            last = tran.GetVoltage("out");
        Assert.That(last, Is.EqualTo(10.0).Within(1e-2));
    }

    [Test]
    public void When_GminChanged_Expect_UsedInRerun()
    {
        // The diode is reverse-biased, so only Gmin is left
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", -1.0),
            new Diode("D1", "in", "0", "DM"),
            new DiodeModel("DM"));
        var op = new OP("op");
        var conductance = new RealPropertyExport(op, "D1", "gd");
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            Assert.That(conductance.Value, Is.EqualTo(1e-12).Within(1e-14));

        op.BiasingParameters.Gmin = 1e-6;
        foreach (int _ in op.Rerun(OP.ExportOperatingPoint))
            Assert.That(conductance.Value, Is.EqualTo(1e-6).Within(1e-9));
    }
}
