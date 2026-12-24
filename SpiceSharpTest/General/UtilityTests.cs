using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using System;

namespace SpiceSharpTest.General;

[TestFixture]
public class UtilityTests
{
    [Test]
    [TestCase(0)]
    [TestCase(9)]
    public void When_ArgumentCountOutOfRange_Expect_ArgumentException(int count)
    {
        var ex = Assert.Throws<ArgumentException>(() => new double[count].ThrowIfNotLength("test", 1, 5));
        Assert.That(ex.Message, Is.EqualTo($"Expected 1-5 arguments for test, but {count} were passed."));
    }

    [Test]
    public void When_ArgumentsNull_Expect_ArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => ((double[])null).ThrowIfNotLength("test", 1, 5));
        Assert.That(ex.Message, Is.EqualTo("Expected 1-5 arguments for test, but 0 were passed."));
    }

    [Test]
    [TestCase(1)]
    [TestCase(5)]
    public void When_ArgumentCountInRange_Expect_SameArray(int count)
    {
        double[] arguments = new double[count];
        Assert.That(arguments.ThrowIfNotLength("test", 1, 5), Is.SameAs(arguments));
    }

    [Test]
    public void When_ArgumentsNullAndOptional_Expect_EmptyArray()
    {
        Assert.That(((double[])null).ThrowIfNotLength("test", 0, 2), Is.Empty);
    }

    [Test]
    public void When_SourceAcNull_Expect_ZeroMagnitude()
    {
        var source = new VoltageSource("V1", "in", "0", 0.0);
        source.Parameters.SetAc([1.0]);
        source.Parameters.SetAc(null);
        Assert.That(source.Parameters.AcMagnitude, Is.EqualTo(0.0));
    }
}
