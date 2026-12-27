using NUnit.Framework;
using SpiceSharp.Algebra;
using System;
using System.Numerics;

namespace SpiceSharpTest.Algebra;

[TestFixture]
[NonParallelizable] // The custom delegates are static
public class ElementTests
{
    private static void AddAndSubtract<T>(T start, T value, T sum, T difference)
    {
        var element = new Element<T> { Value = start };
        element.Add(value);
        Assert.That(element.Value, Is.EqualTo(sum));

        element.Value = start;
        element.Subtract(value);
        Assert.That(element.Value, Is.EqualTo(difference));
    }

    private static void UseCustomDelegates<T>(T start, T value, T custom)
    {
        var addition = Element<T>.Addition;
        var subtraction = Element<T>.Subtraction;
        try
        {
            // Use the defaults first, to make sure that they can still be replaced afterwards
            var element = new Element<T> { Value = start };
            element.Add(value);
            element.Subtract(value);

            Element<T>.Addition = (a, b) => custom;
            element.Value = start;
            element.Add(value);
            Assert.That(element.Value, Is.EqualTo(custom));

            Element<T>.Subtraction = (a, b) => custom;
            element.Value = start;
            element.Subtract(value);
            Assert.That(element.Value, Is.EqualTo(custom));
        }
        finally
        {
            Element<T>.Addition = addition;
            Element<T>.Subtraction = subtraction;
        }
    }

    private static long GetAllocatedBytes<T>(T value)
    {
        var element = new Element<T>();
        element.Add(value);
        element.Subtract(value);

        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            element.Add(value);
            element.Subtract(value);
        }
        return GC.GetAllocatedBytesForCurrentThread() - start;
    }

    [Test]
    public void When_AddAndSubtract_Expect_Reference()
    {
        AddAndSubtract(1.5, 0.25, 1.75, 1.25);
        AddAndSubtract(new Complex(1, 2), new Complex(3, -5), new Complex(4, -3), new Complex(-2, 7));

        // Types without a direct implementation
        AddAndSubtract(5, 3, 8, 2);
        AddAndSubtract(1.5m, 0.25m, 1.75m, 1.25m);
    }

    [Test]
    public void When_CustomDelegates_Expect_Used()
    {
        UseCustomDelegates(1.0, 2.0, 42.0);
        UseCustomDelegates(new Complex(1, 2), new Complex(3, 4), new Complex(42, -42));
        UseCustomDelegates(1, 2, 42);
    }

    [Test]
    public void When_AddAndSubtract_Expect_NoAllocations()
    {
        Assert.That(GetAllocatedBytes(1.0), Is.Zero);
        Assert.That(GetAllocatedBytes(new Complex(1, 2)), Is.Zero);
    }
}
