using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.Biasing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests that a rerun uses the temperatures of the simulation parameters.
/// </summary>
[TestFixture]
public class TemperatureRerunTests
{
    // The resistance is 1 kOhm at the nominal temperature, and increases by 10 Ohm per degree
    private static Circuit CreateCircuit()
    {
        var model = new ResistorModel("RM");
        model.Parameters.TemperatureCoefficient1 = 0.01;
        return new Circuit(
            new CurrentSource("I1", "0", "a", 1.0),
            new Resistor("R1", "a", "0", 1e3) { Model = "RM" },
            model);
    }

    private static double GetResistance(OP op, IEnumerable<int> run)
        => run.Select(_ => op.GetVoltage("a")).Single();

    [Test]
    public void When_TemperatureChanges_Expect_UsedByRerun()
    {
        var op = new OP("op");
        Assert.That(GetResistance(op, op.Run(CreateCircuit())), Is.EqualTo(1000.0).Within(1e-6));
        op.BiasingParameters.Temperature += 10.0;
        Assert.That(GetResistance(op, op.Rerun()), Is.EqualTo(1100.0).Within(1e-6));
        Assert.That(GetResistance(op, op.Rerun()), Is.EqualTo(1100.0).Within(1e-6));
        op.BiasingParameters.Temperature -= 10.0;
        Assert.That(GetResistance(op, op.Rerun()), Is.EqualTo(1000.0).Within(1e-6));
    }

    [Test]
    public void When_NominalTemperatureChanges_Expect_UsedByRerun()
    {
        static Circuit Create() => new(
            new CurrentSource("I1", "0", "a", 1e-3),
            new Diode("D1", "a", "0", "DM"),
            new DiodeModel("DM"));

        var reference = new OP("op");
        reference.BiasingParameters.NominalTemperature -= 20.0;
        double expected = reference.Run(Create()).Select(_ => reference.GetVoltage("a")).Single();

        var op = new OP("op");
        double original = op.Run(Create()).Select(_ => op.GetVoltage("a")).Single();
        Assert.That(Math.Abs(original - expected), Is.GreaterThan(1e-3));
        op.BiasingParameters.NominalTemperature -= 20.0;
        Assert.That(op.Rerun().Select(_ => op.GetVoltage("a")).Single(), Is.EqualTo(expected).Within(1e-6));
    }

    [Test]
    public void When_TemperatureStateChanges_Expect_KeptByRerun()
    {
        var op = new OP("op");
        Assert.That(GetResistance(op, op.Run(CreateCircuit())), Is.EqualTo(1000.0).Within(1e-6));
        op.GetState<TemperatureSimulationState>().Temperature += 10.0;
        Assert.That(GetResistance(op, op.Rerun()), Is.EqualTo(1100.0).Within(1e-6));
        Assert.That(GetResistance(op, op.Rerun()), Is.EqualTo(1100.0).Within(1e-6));
    }
}
