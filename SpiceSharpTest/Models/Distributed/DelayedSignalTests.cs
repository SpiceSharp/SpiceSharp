using NUnit.Framework;
using SpiceSharp.Components.Distributed;
using System;

namespace SpiceSharpTest.Models;

[TestFixture]
public class DelayedSignalTests
{
    [Test]
    public void When_SetOneProbedValue_Expect_StoredWithoutAllocations()
    {
        var signal = new DelayedSignal(1, 1e-6);
        signal.SetProbedValues(1.25);
        Assert.That(signal.GetValue(0, 0), Is.EqualTo(1.25));

        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
            signal.SetProbedValues(i * 0.5);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

        Assert.That(allocated, Is.Zero);
        Assert.That(signal.GetValue(0, 0), Is.EqualTo(49.5));
    }

    [Test]
    public void When_SetTwoProbedValues_Expect_StoredWithoutAllocations()
    {
        var signal = new DelayedSignal(2, 1e-6);
        signal.SetProbedValues(1.25, -2.5);
        Assert.That(signal.GetValue(0, 0), Is.EqualTo(1.25));
        Assert.That(signal.GetValue(0, 1), Is.EqualTo(-2.5));

        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
            signal.SetProbedValues(i * 0.5, i * -0.25);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

        Assert.That(allocated, Is.Zero);
        Assert.That(signal.GetValue(0, 0), Is.EqualTo(49.5));
        Assert.That(signal.GetValue(0, 1), Is.EqualTo(-24.75));
    }

    [Test]
    public void When_SetThreeProbedValues_Expect_Stored()
    {
        var signal = new DelayedSignal(3, 1e-6);
        signal.SetProbedValues(1.0, 2.0, 3.0);
        Assert.That(signal.GetValue(0, 0), Is.EqualTo(1.0));
        Assert.That(signal.GetValue(0, 1), Is.EqualTo(2.0));
        Assert.That(signal.GetValue(0, 2), Is.EqualTo(3.0));
    }

    [TestCase(2)]
    [TestCase(3)]
    public void When_SetOneProbedValueWrongSize_Expect_Exception(int size)
    {
        var signal = new DelayedSignal(size, 1e-6);
        Assert.Throws<ArgumentException>(() => signal.SetProbedValues(1.0));
    }

    [TestCase(1)]
    [TestCase(3)]
    public void When_SetTwoProbedValuesWrongSize_Expect_Exception(int size)
    {
        var signal = new DelayedSignal(size, 1e-6);
        Assert.Throws<ArgumentException>(() => signal.SetProbedValues(1.0, 2.0));
    }
}
