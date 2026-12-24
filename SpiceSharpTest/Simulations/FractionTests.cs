using NUnit.Framework;
using SpiceSharp.Simulations.Variables;
using System;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for <see cref="Fraction"/>.
/// </summary>
[TestFixture]
public class FractionTests
{
    [TestCase(0, 1, 0, 1)]
    [TestCase(0, 2, 0, 1)]
    [TestCase(0, -3, 0, 1)]
    [TestCase(2, 4, 1, 2)]
    [TestCase(-1, 2, -1, 2)]
    [TestCase(-2, 4, -1, 2)]
    [TestCase(1, -2, -1, 2)]
    [TestCase(-1, -2, 1, 2)]
    [TestCase(-6, -3, 2, 1)]
    [TestCase(-16, 1, -16, 1)]
    [TestCase(15, 8, 15, 8)]
    public void When_Created_Expect_Simplified(int numerator, int denominator, int expectedNumerator, int expectedDenominator)
    {
        var fraction = new Fraction(numerator, denominator);
        Assert.That(fraction.Numerator, Is.EqualTo(expectedNumerator));
        Assert.That(fraction.Denominator, Is.EqualTo(expectedDenominator));
        Assert.That(fraction, Is.EqualTo(new Fraction(expectedNumerator, expectedDenominator)));
        Assert.That(fraction.GetHashCode(), Is.EqualTo(new Fraction(expectedNumerator, expectedDenominator).GetHashCode()));
    }

    [Test]
    public void When_HalvesCancel_Expect_Zero()
    {
        var half = new Fraction(1, 2);
        Assert.That(half - half, Is.EqualTo(new Fraction(0, 1)));
        Assert.That(half - half == 0, Is.True);
    }

    [Test]
    public void When_DividedByNegative_Expect_Reference()
    {
        Assert.That(new Fraction(1, 2) / -2, Is.EqualTo(new Fraction(-1, 4)));
    }

    [Test]
    public void When_Invalid_Expect_Exception()
    {
        Assert.Throws<DivideByZeroException>(() => new Fraction(1, 0));
        Assert.Throws<DivideByZeroException>(() => new Fraction(0, 0));
        Assert.Throws<ArgumentException>(() => new Fraction(16, 1));
        Assert.Throws<ArgumentException>(() => new Fraction(17, -1));
        Assert.Throws<ArgumentException>(() => new Fraction(1, 9));
        Assert.Throws<ArgumentException>(() => new Fraction(1, -9));
    }
}
