using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Validation;
using System.Linq;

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

    [Test]
    public void When_ValidateVoltageLoopThroughJoinedGroups_Expect_Violation()
    {
        var ckt = new Circuit(
            // Join two groups, and then extend the result
            new VoltageSource("V1", "a", "0", 1.0),
            new VoltageSource("V2", "c", "b", 1.0),
            new VoltageSource("V3", "a", "c", 1.0),
            new VoltageSource("V4", "d", "a", 1.0),

            // Join the result with another group
            new VoltageSource("V5", "f", "e", 1.0),
            new VoltageSource("V6", "f", "a", 1.0));
        Assert.That(ckt.Validate().ViolationCount, Is.EqualTo(0));

        // Close the loop
        ckt.Add(new VoltageSource("V7", "f", "c", 1.0));
        var violations = ckt.Validate().Violations.ToArray();
        Assert.That(violations.Length, Is.EqualTo(1));
        Assert.That(violations[0], Is.InstanceOf<VoltageLoopRuleViolation>());
        Assert.That(violations[0].Subject, Is.EqualTo(ckt["V7"]));
    }

    [Test]
    public void When_ValidateShortedVoltageSource_Expect_Violation([Values] bool shortedFirst)
    {
        // The result shouldn't depend on whether the node is already known
        var shorted = new VoltageSource("V1", "in", "in", 1.0);
        var other = new VoltageSource("V2", "in", "0", 1.0);
        var ckt = shortedFirst ? new Circuit(shorted, other) : new Circuit(other, shorted);

        var rules = ckt.Validate();
        Assert.That(rules.ViolationCount, Is.EqualTo(1));
        var violations = rules.Violations.ToArray();
        Assert.That(violations.Length, Is.EqualTo(1));
        Assert.That(violations[0], Is.InstanceOf<VoltageLoopRuleViolation>());
        Assert.That(violations[0].Subject, Is.EqualTo(shorted));
    }

    [Test]
    public void When_ValidateFloatingNodeWithJoinedGroups_Expect_Violation()
    {
        var ckt = new Circuit(
            // Join two groups, and then extend the result
            new Resistor("R1", "a", "b", 1e3),
            new Resistor("R2", "c", "d", 1e3),
            new Resistor("R3", "b", "c", 1e3),
            new Resistor("R4", "d", "e", 1e3),

            // Connect the result to ground twice
            new Resistor("R5", "e", "0", 1e3),
            new Resistor("R6", "d", "0", 1e3));
        var rules = ckt.Validate();
        Assert.That(rules.ViolationCount, Is.EqualTo(0));
        Assert.That(rules.Violations, Is.Empty);

        // Add a floating node
        ckt.Add(new Capacitor("C1", "a", "out", 1e-12));
        rules = ckt.Validate();
        Assert.That(rules.ViolationCount, Is.EqualTo(1));
        var violations = rules.Violations.ToArray();
        Assert.That(violations.Length, Is.EqualTo(1));
        Assert.That(violations[0], Is.InstanceOf<FloatingNodeRuleViolation>());
        Assert.That(((FloatingNodeRuleViolation)violations[0]).FloatingVariable.Name, Is.EqualTo("out"));
    }
}
