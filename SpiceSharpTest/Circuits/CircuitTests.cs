using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Validation;

namespace SpiceSharpTest.Circuits;

/// <summary>
/// Tests for <seealso cref="Circuit" />
/// </summary>
[TestFixture]
public class CircuitTests
{
    [Test]
    public void When_CircuitMerge_Expect_Reference()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0));
        var subckt = new Circuit(
            new Resistor("Ra", "in", "out", 100),
            new Resistor("Rb", "out", "0", 100));

        // Merge the subcircuit into the circuit
        ckt.Merge(subckt);

        // Test
        Assert.That(subckt["Ra"], Is.EqualTo(ckt["Ra"]));
        Assert.That(subckt["Rb"], Is.EqualTo(ckt["Rb"]));
    }

    [Test]
    public void When_IsValidCorrectCircuit_Expect_True()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "out", 100),
            new Resistor("R2", "out", "0", 100));
        Assert.That(ckt.IsValid(), Is.True);
    }

    [Test]
    public void When_IsValidVoltageLoop_Expect_False()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new VoltageSource("V2", "in", "0", 2.0));
        Assert.That(ckt.IsValid(), Is.False);
    }

    [Test]
    public void When_IsValidFloatingNode_Expect_False()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Capacitor("C1", "in", "out", 1e-12));
        Assert.That(ckt.IsValid(), Is.False);
    }

    [Test]
    public void When_IsValidEmptyCircuit_Expect_False()
    {
        // There is no ground node
        Assert.That(new Circuit().IsValid(), Is.False);
    }
}
