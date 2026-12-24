using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Algebra;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests that singular systems are reported using the index of the original equation.
/// </summary>
[TestFixture]
public class SingularEquationTests
{
    [Test]
    public void When_OperatingPointIsSingular_Expect_OriginalEquation([Values] SolverTypes type)
    {
        // There is no path to ground for the current. Node "x" is the first variable, but it is eliminated last
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "x", 1.0),
            new Capacitor("C1", "x", "0", 1e-6),
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "out", 1e3),
            new Resistor("R2", "out", "0", 1e3));
        var op = new OP("op");
        op.BiasingParameters.Validate = false;
        op.BiasingParameters.Solver = type;

        var messages = new List<string>();
        void Log(object sender, WarningEventArgs args)
        {
            if (ReferenceEquals(sender, op))
                messages.Add(args.Message);
        }
        SpiceSharpWarning.WarningGenerated += Log;
        try
        {
            Assert.Throws<SpiceSharpException>(() => op.RunToEnd(ckt));
        }
        finally
        {
            SpiceSharpWarning.WarningGenerated -= Log;
        }

        int index = op.GetState<IBiasingSimulationState>().Map[op.GetState<IBiasingSimulationState>().GetSharedVariable("x")];
        Assert.That(messages, Has.Some.EqualTo($"The matrix was found to be singular when eliminating row {index}."));
    }

    [Test]
    public void When_FrequencyPointIsSingular_Expect_OriginalEquation([Values] SolverTypes type)
    {
        // The LC tank is an open circuit at its resonance frequency. Its two equations come first
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "x", 0.0).SetParameter("acmag", 1.0),
            new Inductor("L1", "x", "0", 1.0),
            new Capacitor("C1", "x", "0", 1.0),
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "out", 1e3),
            new Resistor("R2", "out", "0", 1e3));
        var ac = new AC("ac", new[] { 1.0 / (2.0 * Math.PI) });
        ac.FrequencyParameters.Solver = type;

        var ex = Assert.Throws<SingularException>(() => ac.RunToEnd(ckt));
        Assert.That(ex.Index, Is.InRange(1, 2));
    }
}
