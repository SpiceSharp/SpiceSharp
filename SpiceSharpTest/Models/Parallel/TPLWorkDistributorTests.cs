using NUnit.Framework;
using SpiceSharp.Components.ParallelComponents;
using System;
using System.Linq;
using System.Threading;

namespace SpiceSharpTest.Models;

[TestFixture]
public class TPLWorkDistributorTests
{
    [Test]
    public void When_Execute_Expect_EachMethodOnce([Values(0, 1, 2, 7, 100, 1001)] int count)
    {
        var calls = new int[count];
        var methods = Enumerable.Range(0, count).Select(i => (Action)(() => Interlocked.Increment(ref calls[i]))).ToList();
        var distributor = new TPLWorkDistributor();

        // Repeat, because the threads don't divide the work in the same way each time
        for (int i = 0; i < 200; i++)
            distributor.Execute(methods);
        Assert.That(calls, Is.All.EqualTo(200));
    }

    [Test]
    public void When_ExecuteBoolean_Expect_AndOfAllMethods([Values(0, 1, 2, 7, 100, 1001)] int count)
    {
        int calls = 0;
        int failing = -1;
        var methods = Enumerable.Range(0, count).Select(i => (Func<bool>)(() =>
        {
            Interlocked.Increment(ref calls);
            return i != failing;
        })).ToList();
        var distributor = new TPLBooleanAndWorkDistributor();
        Assert.That(distributor.Execute(methods), Is.True);
        Assert.That(calls, Is.EqualTo(count));

        for (failing = 0; failing < count; failing++)
        {
            calls = 0;
            Assert.That(distributor.Execute(methods), Is.False);
            Assert.That(calls, Is.EqualTo(count));
        }
    }

    [Test]
    public void When_MethodsThrow_Expect_AllExceptions([Values(1, 2, 100)] int count)
    {
        // The other methods are still called, and even a single exception is wrapped
        int calls = 0;
        var methods = Enumerable.Range(0, count).Select(i => (Action)(() =>
        {
            Interlocked.Increment(ref calls);
            if (i % 10 == 0)
                throw new InvalidOperationException(i.ToString());
        })).ToList();
        var exception = Assert.Throws<AggregateException>(() => new TPLWorkDistributor().Execute(methods));
        Assert.That(calls, Is.EqualTo(count));
        Assert.That(exception.InnerExceptions.Select(ex => int.Parse(ex.Message)),
            Is.EquivalentTo(Enumerable.Range(0, count).Where(i => i % 10 == 0)));
    }

    [Test]
    [CancelAfter(30000)]
    public void When_TwoMethodsWaitForEachOther_Expect_DifferentThreads(CancellationToken token)
    {
        // A few big subcircuits should run at the same time, no matter how short the list is
        if (Environment.ProcessorCount < 2)
            Assert.Ignore("This needs at least two processors.");
        using var barrier = new Barrier(2);
        var methods = new Action[] { () => barrier.SignalAndWait(token), () => barrier.SignalAndWait(token) };
        new TPLWorkDistributor().Execute(methods);
        Assert.That(barrier.CurrentPhaseNumber, Is.EqualTo(1));
    }

    [Test]
    public void When_Nested_Expect_EachMethodOnce()
    {
        int calls = 0;
        var distributor = new TPLWorkDistributor();
        var inner = Enumerable.Repeat((Action)(() => Interlocked.Increment(ref calls)), 50).ToList();
        var outer = Enumerable.Repeat((Action)(() => distributor.Execute(inner)), 200).ToList();
        distributor.Execute(outer);
        Assert.That(calls, Is.EqualTo(10000));
    }

    [Test]
    public void When_MethodsAreNull_Expect_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new TPLWorkDistributor().Execute(null));
        Assert.Throws<ArgumentNullException>(() => new TPLBooleanAndWorkDistributor().Execute((Func<bool>[])null));
    }
}
