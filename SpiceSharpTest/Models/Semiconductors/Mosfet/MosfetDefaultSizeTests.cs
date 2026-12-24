using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the default width and length of mosfets, for all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetDefaultSizeTests : Framework
{
    private static Circuit CreateCircuit(int level, double? w, double? l, double? modelW, double? modelL)
    {
        Component mos = level switch
        {
            1 => new Mosfet1("M1") { Model = "MM" },
            2 => new Mosfet2("M1") { Model = "MM" },
            _ => new Mosfet3("M1") { Model = "MM" },
        };
        mos.Connect("d", "g", "0", "0");
        IEntity model = level switch
        {
            1 => new Mosfet1Model("MM"),
            2 => new Mosfet2Model("MM"),
            _ => new Mosfet3Model("MM"),
        };
        model.SetParameter("nmos", true);
        model.SetParameter("vto", 1.0);
        model.SetParameter("kp", 1e-4);
        SetSize(mos, w, l);
        SetSize(model, modelW, modelL);
        return new Circuit(
            new VoltageSource("Vd", "d", "0", 5.0),
            new VoltageSource("Vg", "g", "0", 2.0),
            mos, model);
    }

    private static void SetSize(IEntity entity, double? w, double? l)
    {
        if (w.HasValue)
            entity.SetParameter("w", w.Value);
        if (l.HasValue)
            entity.SetParameter("l", l.Value);
    }

    private static double DrainCurrent(OP op, Circuit ckt)
    {
        var export = new RealPropertyExport(op, "Vd", "i");
        double result = double.NaN;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            result = -export.Value;
        return result;
    }

    // Instance w/l, model w/l, and the w/l that should be used
    [TestCase(null, null, 50e-6, 2e-6, 50e-6, 2e-6)]
    [TestCase(20e-6, null, 50e-6, 2e-6, 20e-6, 2e-6)]
    [TestCase(null, 5e-6, 50e-6, 2e-6, 50e-6, 5e-6)]
    [TestCase(20e-6, 5e-6, 50e-6, 2e-6, 20e-6, 5e-6)]
    [TestCase(null, null, null, null, 1e-4, 1e-4)]
    public void When_SizeNotGiven_Expect_ModelSize(double? w, double? l, double? modelW, double? modelL, double expectedW, double expectedL)
    {
        Assert.Multiple(() =>
        {
            for (int level = 1; level <= 3; level++)
            {
                double expected = DrainCurrent(new OP("op"), CreateCircuit(level, expectedW, expectedL, null, null));
                double actual = DrainCurrent(new OP("op"), CreateCircuit(level, w, l, modelW, modelL));
                Assert.That(expected, Is.GreaterThan(1e-6));
                Assert.That(actual, Is.EqualTo(expected).Within(1e-9 * expected), $"Level {level}");
            }
        });
    }

    [Test]
    public void When_ModelSizeChanges_Expect_NewSize([Values(1, 2, 3)] int level)
    {
        // The model size should not stick to the instance between runs
        var ckt = CreateCircuit(level, null, null, 50e-6, 2e-6);
        var op = new OP("op");
        DrainCurrent(op, ckt);
        SetSize(ckt["MM"], 20e-6, 5e-6);
        double actual = DrainCurrent(op, ckt);

        double expected = DrainCurrent(new OP("op"), CreateCircuit(level, 20e-6, 5e-6, null, null));
        Assert.That(actual, Is.EqualTo(expected).Within(1e-9 * expected));
    }
}
