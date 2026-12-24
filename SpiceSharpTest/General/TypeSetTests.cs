using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.General;
using System.Collections.Generic;

namespace SpiceSharpTest.General;

[TestFixture]
public class TypeSetTests
{
    private interface IA { }
    private class A : IA { }

    private static IEnumerable<ITypeSet<object>> Sets
    {
        get
        {
            yield return new InterfaceTypeSet<object>();
            yield return new InheritedTypeSet<object>();
        }
    }

    [Test]
    [TestCaseSource(nameof(Sets))]
    public void When_TypeMissing_Expect_TypeNotFoundException(ITypeSet<object> set)
    {
        var ex = Assert.Throws<TypeNotFoundException>(() => set.GetValue<IA>());
        Assert.That(ex.Type, Is.EqualTo(typeof(IA)));
        Assert.Throws<TypeNotFoundException>(() => set.GetValue<A>());
        Assert.That(set.TryGetValue<IA>(out _), Is.False);
    }

    [Test]
    [TestCaseSource(nameof(Sets))]
    public void When_TypePresent_Expect_Reference(ITypeSet<object> set)
    {
        var a = new A();
        set.Add(a);
        Assert.That(set.GetValue<IA>(), Is.SameAs(a));
        Assert.That(set.GetValue<A>(), Is.SameAs(a));
    }

    [Test]
    [TestCaseSource(nameof(Sets))]
    public void When_TypeNotFoundHandled_Expect_AddedValue(ITypeSet<object> set)
    {
        var a = new A();
        set.TypeNotFound += (sender, args) => args.Value = a;
        Assert.That(set.GetValue<IA>(), Is.SameAs(a));
        Assert.That(set.Count, Is.EqualTo(1));
    }
}
