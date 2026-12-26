using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Validation;
using System;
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
    public void When_CloneCircuit_Expect_IndependentEntities()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "out", 100));
        var clone = (Circuit)ckt.Clone();
        Assert.That(clone.Count, Is.EqualTo(2));
        Assert.That(clone["V1"], Is.Not.SameAs(ckt["V1"]));

        // Changing the clone should not affect the original
        var original = (Resistor)ckt["R1"];
        var resistor = (Resistor)clone["R1"];
        resistor.SetParameter("resistance", 200.0);
        resistor.Connect("a", "b");
        Assert.That(original.GetProperty<double>("resistance"), Is.EqualTo(100.0));
        Assert.That(original.Nodes, Is.EqualTo(new[] { "in", "out" }));
        Assert.That(resistor.GetProperty<double>("resistance"), Is.EqualTo(200.0));
        Assert.That(resistor.Nodes, Is.EqualTo(new[] { "a", "b" }));
    }

    [Test]
    public void When_ReadNodesTwice_Expect_SameInstance()
    {
        var resistor = new Resistor("R1", "in", "out", 100);
        var subckt = new Subcircuit("X1", new SubcircuitDefinition(new Circuit(), "a", "b"), "in", "out");
        Assert.That(resistor.Nodes, Is.SameAs(resistor.Nodes));
        Assert.That(subckt.Nodes, Is.SameAs(subckt.Nodes));
    }

    [Test]
    public void When_ConnectAfterReadingNodes_Expect_NewNodes()
    {
        var resistor = new Resistor("R1", "in", "out", 100);
        var subckt = new Subcircuit("X1", new SubcircuitDefinition(new Circuit(), "a", "b"), "in", "out");
        foreach (var component in new IComponent[] { resistor, subckt })
        {
            Assert.That(component.Nodes, Is.EqualTo(new[] { "in", "out" }));
            component.Connect("c", "d");
            Assert.That(component.Nodes, Is.EqualTo(new[] { "c", "d" }));
        }
    }

    [Test]
    public void When_ConnectNullNode_Expect_ArgumentNullException()
    {
        var resistor = new Resistor("R1", "in", "out", 100);
        var subckt = new Subcircuit("X1", new SubcircuitDefinition(new Circuit(), "a", "b"), "in", "out");
        Assert.That(() => resistor.Connect("c", null),
            Throws.TypeOf<ArgumentNullException>().With.Property("ParamName").EqualTo("node2"));
        Assert.That(() => subckt.Connect("c", null),
            Throws.TypeOf<ArgumentNullException>().With.Property("ParamName").EqualTo("node 2"));
    }

    [Test]
    public void When_CloneAfterReadingNodes_Expect_IndependentNodes()
    {
        var resistor = new Resistor("R1", "in", "out", 100);
        var subckt = new Subcircuit("X1", new SubcircuitDefinition(new Circuit(), "a", "b"), "in", "out");
        foreach (var component in new IComponent[] { resistor, subckt })
        {
            // Read the nodes before cloning, because they are kept after the first time
            Assert.That(component.Nodes, Is.EqualTo(new[] { "in", "out" }));
            var clone = (IComponent)((IEntity)component).Clone();
            clone.Connect("c", "d");
            Assert.That(component.Nodes, Is.EqualTo(new[] { "in", "out" }));
            Assert.That(clone.Nodes, Is.EqualTo(new[] { "c", "d" }));
        }
    }

    [Test]
    public void When_CloneNestedEntities_Expect_IndependentEntities()
    {
        var definition = new SubcircuitDefinition(new Circuit(
            new Resistor("R1", "a", "b", 100)), "a", "b");
        var ckt = new Circuit(
            new Subcircuit("X1", definition, "in", "out"),
            new Parallel("P1", new Resistor("R1", "out", "0", 100)));
        var clone = (Circuit)ckt.Clone();

        // Changing the entities inside the clone should not affect the original
        ((Subcircuit)clone["X1"]).Parameters.Definition.Entities["R1"].SetParameter("resistance", 200.0);
        ((Parallel)clone["P1"]).Parameters.Entities["R1"].SetParameter("resistance", 200.0);
        Assert.That(definition.Entities["R1"].GetProperty<double>("resistance"), Is.EqualTo(100.0));
        Assert.That(((Parallel)ckt["P1"]).Parameters.Entities["R1"].GetProperty<double>("resistance"), Is.EqualTo(100.0));
    }

    [Test]
    public void When_CloneComponentWithoutPins_Expect_NoException()
    {
        var ckt = new Circuit(new NoPins("A1"));
        var clone = (Circuit)ckt.Clone();
        Assert.That(clone["A1"], Is.InstanceOf<NoPins>());
        Assert.That(clone["A1"], Is.Not.SameAs(ckt["A1"]));
    }

    [Test]
    public void When_ClonePwlWithoutPoints_Expect_NoException()
    {
        var source = new VoltageSource("V1", "in", "0", 0.0);
        source.Parameters.Waveform = new Pwl();
        var clone = (Circuit)new Circuit(source).Clone();
        var waveform = ((VoltageSource)clone["V1"]).Parameters.Waveform;
        Assert.That(waveform, Is.Not.SameAs(source.Parameters.Waveform));
        Assert.That(((Pwl)waveform).Points, Is.Null);
    }

    /// <summary>
    /// A component without any pins.
    /// </summary>
    private class NoPins(string name) : Component(name, 0)
    {
        public override void CreateBehaviors(ISimulation simulation)
        {
        }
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
