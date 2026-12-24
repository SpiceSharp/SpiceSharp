using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.Mosfets;
using SpiceSharp.Simulations;
using System.Reflection;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the equality of <see cref="MosfetVariables{T}"/>.
/// </summary>
[TestFixture]
public class MosfetVariablesTests : Framework
{
    private static MosfetVariables<double> GetVariables(OP op, string name)
    {
        var field = typeof(SpiceSharp.Components.Mosfets.Level1.Biasing)
            .GetField("Variables", BindingFlags.Instance | BindingFlags.NonPublic);
        return (MosfetVariables<double>)field.GetValue(op.EntityBehaviors[name].GetValue<IBiasingBehavior>());
    }

    [Test]
    public void When_Equals_Expect_Reference()
    {
        // M1 and M2 share all nodes, M3 only has a different bulk
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", 1.0),
            new VoltageSource("Vg", "g", "0", 1.0),
            new VoltageSource("Vb", "b", "0", -1.0),
            new Mosfet1("M1", "d", "g", "0", "0", "MM"),
            new Mosfet1("M2", "d", "g", "0", "0", "MM"),
            new Mosfet1("M3", "d", "g", "0", "b", "MM"),
            new Mosfet1Model("MM"));
        var op = new OP("op");
        int count = 0;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            count++;
            var m1 = GetVariables(op, "M1");
            var m2 = GetVariables(op, "M2");
            var m3 = GetVariables(op, "M3");
            Assert.Multiple(() =>
            {
                Assert.That(m1.Equals((object)m2), Is.True);
                Assert.That(m1 == m2, Is.True);
                Assert.That(m1.GetHashCode(), Is.EqualTo(m2.GetHashCode()));
                Assert.That(m1.Equals((object)m3), Is.False);
                Assert.That(m1 != m3, Is.True);
                Assert.That(m1.Equals(null), Is.False);
                Assert.That(m1.Equals("M1"), Is.False);
            });
        }
        Assert.That(count, Is.EqualTo(1));
    }
}
