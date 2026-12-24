using NUnit.Framework;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.Variables;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for operations on <see cref="SIUnits"/>.
/// </summary>
[TestFixture]
public class SIUnitsTests
{
    // Every exponent is different, such that mixed up units are always detected
    private static readonly SIUnits _left = new(1, 2, 3, 4, 5, 6, 7);
    private static readonly SIUnits _right = new(7, 5, 3, 1, -1, -3, -5);

    [Test]
    public void When_Multiply_Expect_ExponentsAdded()
    {
        Assert.That(_left * _right, Is.EqualTo(new SIUnits(8, 7, 6, 5, 4, 3, 2)));
    }

    [Test]
    public void When_Divide_Expect_ExponentsSubtracted()
    {
        Assert.That(_left / _right, Is.EqualTo(new SIUnits(-6, -3, 0, 3, 6, 9, 12)));
    }

    [Test]
    public void When_VoltDividedByAmpere_Expect_Ohm()
    {
        Assert.That(Units.Volt.SI / Units.Ampere.SI, Is.EqualTo(Units.Ohm.SI));
        Assert.That(Units.Ohm.SI * Units.Ampere.SI, Is.EqualTo(Units.Volt.SI));
    }
}
