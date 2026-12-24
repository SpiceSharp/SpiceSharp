using NUnit.Framework;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using System;

namespace SpiceSharpTest.General;

[TestFixture]
public class ConcurrentEntityCollectionTests
{
    [Test]
    public void When_DefaultComparer_Expect_CaseInsensitive()
    {
        var resistor = new Resistor("R1", "a", "b", 1.0);
        var entities = new ConcurrentEntityCollection { resistor };
        Assert.That(entities.Comparer, Is.EqualTo(new EntityCollection().Comparer));
        Assert.That(entities["r1"], Is.SameAs(resistor));
        Assert.Throws<ArgumentException>(() => entities.Add(new Resistor("r1", "a", "b", 1.0)));
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void When_AccessedInEntityRemoved_Expect_NoException(bool byName)
    {
        var resistor = new Resistor("R1", "a", "b", 1.0);
        var entities = new ConcurrentEntityCollection { resistor };
        int raised = 0;
        entities.EntityRemoved += (sender, args) =>
        {
            // The collection should not be locked anymore
            raised++;
            Assert.That(args.Entity, Is.SameAs(resistor));
            Assert.That(entities.Count, Is.EqualTo(0));
            entities.Add(new Resistor("R2", "a", "b", 1.0));
        };

        Assert.That(byName ? entities.Remove("R1") : entities.Remove(resistor), Is.True);
        Assert.That(raised, Is.EqualTo(1));
        Assert.That(entities.Contains("R2"), Is.True);

        // Nothing is removed, so no event
        Assert.That(entities.Remove("R1"), Is.False);
        Assert.That(raised, Is.EqualTo(1));
    }
}
