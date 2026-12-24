using NUnit.Framework;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using ResistorModelParameters = SpiceSharp.Components.Resistors.ModelParameters;
using ResistorParameters = SpiceSharp.Components.Resistors.Parameters;

namespace SpiceSharpTest.General;

[TestFixture]
public class BindingContextTests
{
    [Test]
    public void When_ParametersLinked_Expect_SameReference()
    {
        var resistor = new Resistor("R1", "a", "b", 1e3);
        var context = new BindingContext(resistor, new OP("op"), new BehaviorContainer("R1"));

        Assert.That(context.TryGetParameterSet(out ResistorParameters parameters), Is.True);
        Assert.That(parameters, Is.SameAs(resistor.Parameters));
        Assert.That(context.GetParameterSet<ResistorParameters>(), Is.SameAs(resistor.Parameters));
    }

    [Test]
    public void When_ParametersNotLinked_Expect_SingleClone()
    {
        var resistor = new Resistor("R1", "a", "b", 1e3) { LinkParameters = false };
        var context = new BindingContext(resistor, new OP("op"), new BehaviorContainer("R1"));

        Assert.That(context.TryGetParameterSet(out ResistorParameters parameters), Is.True);
        Assert.That(parameters, Is.Not.SameAs(resistor.Parameters));
        Assert.That(context.GetParameterSet<ResistorParameters>(), Is.SameAs(parameters));
    }

    [Test]
    [TestCase(true)]
    [TestCase(false)]
    public void When_ParameterSetMissing_Expect_False(bool linkParameters)
    {
        var resistor = new Resistor("R1", "a", "b", 1e3) { LinkParameters = linkParameters };
        var context = new BindingContext(resistor, new OP("op"), new BehaviorContainer("R1"));

        Assert.That(context.TryGetParameterSet(out ResistorModelParameters parameters), Is.False);
        Assert.That(parameters, Is.Null);
    }
}
