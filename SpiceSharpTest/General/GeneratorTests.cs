using NUnit.Framework;
using NUnit.Framework.Legacy;
using SpiceSharp.Attributes;
using SpiceSharp.ParameterSets;
using System;
using System.Linq;
using System.Reflection;

namespace SpiceSharpTest.General;

[GeneratedParameters]
public partial class TestParameters
{
    [GreaterThan(1.0)]
    private double _greaterThan1;

    [LessThan(1.0)]
    private double _lessThan1;

    [GreaterThanOrEquals(1.0)]
    private double _greaterThanOrEquals1;

    [LessThanOrEquals(1.0)]
    private double _lessThanOrEquals1;

    [LowerLimit(1.0)]
    private double _lowerLimit1;

    [UpperLimit(1.0)]
    private double _upperLimit1;

    [Finite]
    private double _finite;

    [GreaterThan(double.NegativeInfinity)]
    private double _greaterThanNegativeInfinity;

    [LessThan(double.PositiveInfinity)]
    private double _lessThanPositiveInfinity;

    [UpperLimit(double.NaN)]
    private double _upperLimitNaN;
}

[GeneratedParameters]
public partial class SetterFirstTestParameters : ParameterSet
{
    [ParameterName("setter")]
    public void SetValue(double value) => _generated = value;

    [ParameterName("generated")]
    private double _generated;
}

[GeneratedParameters]
public partial class SharedNameTestParameters : ParameterSet
{
    [ParameterName("shared")]
    public void SetShared(double value) => _shared = 2 * value;

    [ParameterName("shared")]
    private double _shared;
}

[TestFixture]
public class GeneratorTests
{
    [Test]
    public void When_GreaterThan_Expect_Reference()
    {
        var p = new TestParameters();
        p.GreaterThan1 = 1.5;
        Assert.Throws<ArgumentOutOfRangeException>(() => p.GreaterThan1 = 1.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => p.GreaterThan1 = 0.5);
    }

    [Test]
    public void When_LessThan_Expect_Reference()
    {
        var p = new TestParameters();
        p.LessThan1 = 0.5;
        Assert.Throws<ArgumentOutOfRangeException>(() => p.LessThan1 = 1.0);
        Assert.Throws<ArgumentOutOfRangeException>(() => p.LessThan1 = 1.5);
    }

    [Test]
    public void When_GreaterThanOrEquals_Expect_Reference()
    {
        var p = new TestParameters();
        p.GreaterThanOrEquals1 = 1.5;
        p.GreaterThanOrEquals1 = 1.0;
        Assert.Throws<ArgumentOutOfRangeException>(() => p.GreaterThanOrEquals1 = 0.5);
    }

    [Test]
    public void When_LessThanOrEquals_Expect_Reference()
    {
        var p = new TestParameters();
        p.LessThanOrEquals1 = 0.5;
        p.LessThanOrEquals1 = 1.0;
        Assert.Throws<ArgumentOutOfRangeException>(() => p.LessThanOrEquals1 = 1.5);
    }

    [Test]
    public void When_LowerLimit_Expect_Reference()
    {
        var p = new TestParameters();
        p.LowerLimit1 = 1.5;
        Assert.That(p.LowerLimit1, Is.EqualTo(1.5).Within(1e-12));
        p.LowerLimit1 = 0.5;
        Assert.That(p.LowerLimit1, Is.EqualTo(1.0).Within(1e-12));
    }

    [Test]
    public void When_UpperLimit_Expect_Reference()
    {
        var p = new TestParameters();
        p.UpperLimit1 = 1.5;
        Assert.That(p.UpperLimit1, Is.EqualTo(1.0).Within(1e-12));
        p.UpperLimit1 = 0.5;
        Assert.That(p.UpperLimit1, Is.EqualTo(0.5).Within(1e-12));
    }

    [Test]
    public void When_OnlyFinite_Expect_Reference()
    {
        var p = new TestParameters();
        p.Finite = 1.5;
        Assert.That(p.Finite, Is.EqualTo(1.5));
        Assert.Throws<ArgumentException>(() => p.Finite = double.NaN);
        Assert.Throws<ArgumentException>(() => p.Finite = double.PositiveInfinity);
        Assert.Throws<ArgumentException>(() => p.Finite = double.NegativeInfinity);
        Assert.That(p.Finite, Is.EqualTo(1.5));
    }

    [Test]
    public void When_InfiniteLimits_Expect_Reference()
    {
        var p = new TestParameters();
        p.GreaterThanNegativeInfinity = double.MinValue;
        Assert.Throws<ArgumentOutOfRangeException>(() => p.GreaterThanNegativeInfinity = double.NegativeInfinity);
        p.LessThanPositiveInfinity = double.MaxValue;
        Assert.Throws<ArgumentOutOfRangeException>(() => p.LessThanPositiveInfinity = double.PositiveInfinity);
    }

    [Test]
    public void When_NaNLimit_Expect_NoLimit()
    {
        var p = new TestParameters();
        p.UpperLimitNaN = 1e300;
        Assert.That(p.UpperLimitNaN, Is.EqualTo(1e300));
    }

    [Test]
    public void When_SetterBeforeGeneratedProperty_Expect_Export()
    {
        object p = new SetterFirstTestParameters();
        Assert.That(p, Is.InstanceOf<IImportParameterSet<double>>());
        ((IImportParameterSet<double>)p).GetParameterSetter("setter")(2.5);

        Assert.That(p, Is.InstanceOf<IExportPropertySet<double>>());
        var export = (IExportPropertySet<double>)p;
        Assert.That(export.GetPropertyGetter("generated")(), Is.EqualTo(2.5));
        Assert.That(export.GetPropertyGetter("setter"), Is.Null);
    }

    [Test]
    public void When_SetterSharesNameWithGeneratedProperty_Expect_Reference()
    {
        // The method was found first, but it can't be used for reading the value
        var p = new SharedNameTestParameters();
        p.SetParameter("shared", 1.5);
        Assert.That(p.GetProperty<double>("shared"), Is.EqualTo(3.0));
    }

    [Test]
    public void When_GeneratedProperties_Expect_FieldOrder()
    {
        // The metadata tokens follow the order of the source code. The generated
        // code should not have a different order for every build.
        var fields = typeof(TestParameters)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .OrderBy(field => field.MetadataToken)
            .Select(field => char.ToUpper(field.Name[1]) + field.Name.Substring(2));
        var properties = typeof(TestParameters)
            .GetProperties()
            .OrderBy(property => property.MetadataToken)
            .Select(property => property.Name);
        Assert.That(properties, Is.EqualTo(fields));
    }
}
