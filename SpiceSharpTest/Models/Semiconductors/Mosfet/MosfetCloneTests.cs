using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for cloning mosfets and their models, for all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetCloneTests : Framework
{
    private static IEntity CreateModel(int level, bool nmos)
    {
        IEntity model = level switch
        {
            1 => new Mosfet1Model("MM"),
            2 => new Mosfet2Model("MM"),
            _ => new Mosfet3Model("MM"),
        };
        model.SetParameter(nmos ? "nmos" : "pmos", true);
        return model;
    }

    private static SpiceSharp.Components.Mosfets.ModelParameters GetParameters(IEntity model) => model switch
    {
        Mosfet1Model m => m.Parameters,
        Mosfet2Model m => m.Parameters,
        _ => ((Mosfet3Model)model).Parameters,
    };

    private static void CheckIndependentCopy(SpiceSharp.Components.Mosfets.ModelParameters original, SpiceSharp.Components.Mosfets.ModelParameters clone)
    {
        Assert.That(clone, Is.Not.SameAs(original));
        Assert.That(clone, Is.TypeOf(original.GetType()));
        Assert.That(clone.MosfetType, Is.EqualTo(original.MosfetType));
        Assert.That(clone.GetProperty<double>("vto"), Is.EqualTo(1.5));
        Assert.That(clone.GetProperty<double>("kp"), Is.EqualTo(1e-4));

        // Changing the clone should not affect the original
        clone.SetParameter("vto", 2.0);
        Assert.That(original.GetProperty<double>("vto"), Is.EqualTo(1.5));
    }

    [Test]
    public void When_CloneModelParameters_Expect_IndependentCopy([Values(1, 2, 3)] int level, [Values(true, false)] bool nmos)
    {
        var model = CreateModel(level, nmos);
        model.SetParameter("vto", 1.5);
        model.SetParameter("kp", 1e-4);

        // Call the class method directly, as well as through the entity
        var original = GetParameters(model);
        CheckIndependentCopy(original, original.Clone());
        CheckIndependentCopy(original, GetParameters(model.Clone()));
    }

    [Test]
    public void When_CloneCircuit_Expect_SameCurrent([Values(1, 2, 3)] int level)
    {
        Component mos = level switch
        {
            1 => new Mosfet1("M1") { Model = "MM" },
            2 => new Mosfet2("M1") { Model = "MM" },
            _ => new Mosfet3("M1") { Model = "MM" },
        };
        mos.Connect("d", "g", "0", "0");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 1e-6);
        var model = CreateModel(level, true);
        model.SetParameter("vto", 1.0);
        model.SetParameter("kp", 1e-4);
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", 5.0),
            new VoltageSource("Vg", "g", "0", 2.0),
            mos, model);
        var clone = (Circuit)ckt.Clone();

        double expected = DrainCurrent(ckt);
        Assert.That(expected, Is.GreaterThan(1e-5));
        Assert.That(DrainCurrent(clone), Is.EqualTo(expected).Within(1e-12));
    }

    private static double DrainCurrent(Circuit ckt)
    {
        var op = new OP("op");
        var export = new RealPropertyExport(op, "Vd", "i");
        double result = double.NaN;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            result = -export.Value;
        return result;
    }
}
