using NUnit.Framework;
using SpiceSharp.Behaviors;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class BehaviorListTests
{
    private class TestBehavior(string name) : Behavior(name)
    {
    }

    private static TestBehavior[] CreateBehaviors(int count)
        => [.. Enumerable.Range(0, count).Select(i => new TestBehavior($"B{i}"))];

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(3)]
    public void When_Enumerating_Expect_AllBehaviorsInOrder(int count)
    {
        var behaviors = CreateBehaviors(count);
        var list = new BehaviorList<IBehavior>(behaviors);

        var actual = new List<IBehavior>();
        foreach (var behavior in list)
            actual.Add(behavior);
        Assert.That(actual, Is.EqualTo(behaviors));

        // Through the interfaces
        Assert.That(((IEnumerable<IBehavior>)list).ToArray(), Is.EqualTo(behaviors));
        Assert.That(((IEnumerable)list).Cast<IBehavior>().ToArray(), Is.EqualTo(behaviors));
    }

    [Test]
    public void When_MoveNextAfterEnd_Expect_False()
    {
        var behaviors = CreateBehaviors(1);
        var enumerator = new BehaviorList<IBehavior>(behaviors).GetEnumerator();
        Assert.That(enumerator.MoveNext(), Is.True);
        Assert.That(enumerator.MoveNext(), Is.False);
        Assert.That(enumerator.MoveNext(), Is.False);

        enumerator.Reset();
        Assert.That(enumerator.MoveNext(), Is.True);
        Assert.That(enumerator.Current, Is.SameAs(behaviors[0]));
    }

    [Test]
    public void When_Enumerating_Expect_NoAllocations()
    {
        var list = new BehaviorList<IBehavior>(CreateBehaviors(3));
        int count = 0;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            foreach (var behavior in list)
            {
                if (behavior != null)
                    count++;
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.That(count, Is.EqualTo(300));
        Assert.That(allocated, Is.Zero);
    }
}
