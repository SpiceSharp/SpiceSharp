using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.Variables;
using System;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class VariableMapTests
{
    private class Variable(string name) : IVariable
    {
        public string Name { get; } = name;

        public IUnit Unit => Units.Volt;
    }

    [Test]
    public void When_FindByIndex_Expect_Variable()
    {
        var ground = new Variable("0");
        var a = new Variable("a");
        var map = new VariableMap(ground) { { a, 3 } };
        Assert.That(map[0], Is.SameAs(ground));
        Assert.That(map[3], Is.SameAs(a));
        Assert.Throws<ArgumentException>(() => { var _ = map[1]; });
    }

    [Test]
    public void When_AddDuplicate_Expect_ExceptionAndUnchanged()
    {
        var a = new Variable("a");
        var b = new Variable("b");
        var map = new VariableMap(new Variable("0")) { { a, 1 } };
        Assert.Throws<ArgumentException>(() => map.Add(a, 2));
        Assert.Throws<ArgumentException>(() => map.Add(b, 1));
        Assert.That(map.Count, Is.EqualTo(2));
        Assert.That(map[1], Is.SameAs(a));
        Assert.That(map.Contains(b), Is.False);
    }
}
