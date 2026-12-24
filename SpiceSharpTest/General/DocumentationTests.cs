using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Attributes;
using SpiceSharp.Components;
using SpiceSharp.Documentation;
using SpiceSharp.Simulations;
using System;
using System.Linq;

namespace SpiceSharpTest.General;

[TestFixture]
public class DocumentationTests
{
    public class Members
    {
        private double _value;

        [ParameterName("getonly")]
        public double GetOnly => _value;

        [ParameterName("setonly")]
        public double SetOnly { set => _value = value; }

        [ParameterName("getset")]
        public double GetSet { get; set; }

        [ParameterName("privateset")]
        public double PrivateSet { get; private set; }

        [ParameterName("privateget")]
        public double PrivateGet { private get; set; }

        [ParameterName("givenproperty")]
        public GivenParameter<double> GivenProperty { get; set; }

        [ParameterName("givenfield")]
        public GivenParameter<int> GivenField;

        [ParameterName("givenmethod")]
        public void GivenMethod(GivenParameter<double> value) => _value = value;

        [ParameterName("nullable")]
        public double? Nullable { get; set; }
    }

    private static MemberDocumentation GetMember(string name)
        => Documentation.GetMembers(typeof(Members)).Single(m => m.Names.Contains(name));

    [Test]
    [TestCase("getonly", true, false)]
    [TestCase("setonly", false, true)]
    [TestCase("getset", true, true)]
    [TestCase("privateset", true, false)]
    [TestCase("privateget", false, true)]
    public void When_PropertyAccessors_Expect_ParameterAndProperty(string name, bool isProperty, bool isParameter)
    {
        var member = GetMember(name);
        Assert.That(member.IsProperty, Is.EqualTo(isProperty));
        Assert.That(member.IsParameter, Is.EqualTo(isParameter));
    }

    [Test]
    [TestCase("getonly", typeof(double), typeof(double))]
    [TestCase("givenproperty", typeof(GivenParameter<double>), typeof(double))]
    [TestCase("givenfield", typeof(GivenParameter<int>), typeof(int))]
    [TestCase("givenmethod", typeof(GivenParameter<double>), typeof(double))]
    [TestCase("nullable", typeof(double?), typeof(double?))]
    public void When_MemberType_Expect_BaseType(string name, Type memberType, Type baseType)
    {
        var member = GetMember(name);
        Assert.That(member.MemberType, Is.EqualTo(memberType));
        Assert.That(member.BaseType, Is.EqualTo(baseType));
    }

    [Test]
    public void When_ResistorParameters_Expect_BaseType()
    {
        var member = new Resistor("R1", "in", "0", 1e3).Parameters().Single(m => m.Names.Contains("resistance"));
        Assert.That(member.BaseType, Is.EqualTo(typeof(double)));
    }

    [Test]
    public void When_ResistorBehaviors_Expect_GetOnlyVoltage()
    {
        var op = new OP("op");
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1),
            new Resistor("R1", "in", "0", 1e3));

        MemberDocumentation member = null;
        foreach (int _ in op.Run(ckt, Simulation.AfterSetup))
        {
            member = op.EntityBehaviors["R1"]
                .SelectMany(behavior => Documentation.GetMembers(behavior.GetType()))
                .First(m => m.Names.Contains("v"));
        }
        Assert.That(member.IsProperty, Is.True);
        Assert.That(member.IsParameter, Is.False);
    }
}
