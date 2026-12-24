using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the drain and source resistance of mosfets, for all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetSeriesResistanceTests : Framework
{
    private static double DrainCurrent(int level, double? rd, double? rs, double? rsh, double nrd = 2.0, double nrs = 3.0)
    {
        Component mos = level switch
        {
            1 => new Mosfet1("M1") { Model = "MM" },
            2 => new Mosfet2("M1") { Model = "MM" },
            _ => new Mosfet3("M1") { Model = "MM" },
        };
        mos.Connect("d", "g", "0", "0");
        mos.SetParameter("w", 20e-6);
        mos.SetParameter("l", 2e-6);
        mos.SetParameter("nrd", nrd);
        mos.SetParameter("nrs", nrs);
        IEntity model = level switch
        {
            1 => new Mosfet1Model("MM"),
            2 => new Mosfet2Model("MM"),
            _ => new Mosfet3Model("MM"),
        };
        model.SetParameter("nmos", true);
        model.SetParameter("vto", 1.0);
        model.SetParameter("kp", 1e-4);
        if (rd.HasValue)
            model.SetParameter("rd", rd.Value);
        if (rs.HasValue)
            model.SetParameter("rs", rs.Value);
        if (rsh.HasValue)
            model.SetParameter("rsh", rsh.Value);

        // Bias in the linear region, such that both resistances affect the current
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", 0.5),
            new VoltageSource("Vg", "g", "0", 3.0),
            mos, model);
        var op = new OP("op");
        var export = new RealPropertyExport(op, "Vd", "i");
        double result = double.NaN;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            result = -export.Value;
        return result;
    }

    // Model rd/rs/rsh, and the rd/rs that should be used for nrd = 2 and nrs = 3
    [TestCase(0.0, 0.0, 100.0, null, null)]
    [TestCase(0.0, null, 100.0, null, 300.0)]
    [TestCase(null, 0.0, 100.0, 200.0, null)]
    [TestCase(null, null, 100.0, 200.0, 300.0)]
    [TestCase(50.0, 70.0, 100.0, 50.0, 70.0)]
    [TestCase(0.0, 0.0, null, null, null)]
    [TestCase(null, null, 0.0, null, null)]
    public void When_SheetResistance_Expect_EquivalentResistances(double? rd, double? rs, double? rsh, double? expectedRd, double? expectedRs)
    {
        Assert.Multiple(() =>
        {
            for (int level = 1; level <= 3; level++)
            {
                double expected = DrainCurrent(level, expectedRd, expectedRs, null);
                double actual = DrainCurrent(level, rd, rs, rsh);
                Assert.That(expected, Is.GreaterThan(1e-6));
                Assert.That(actual, Is.EqualTo(expected).Within(1e-6 * expected), $"Level {level}");
            }
        });
    }

    // Number of squares, and the rd/rs that should be used for rsh = 100
    [TestCase(0.0, 0.0, null, null)]
    [TestCase(0.0, 3.0, null, 300.0)]
    [TestCase(2.0, 0.0, 200.0, null)]
    public void When_ZeroSquares_Expect_NoSeriesResistance(double nrd, double nrs, double? expectedRd, double? expectedRs)
    {
        Assert.Multiple(() =>
        {
            for (int level = 1; level <= 3; level++)
            {
                double expected = DrainCurrent(level, expectedRd, expectedRs, null);
                double actual = DrainCurrent(level, null, null, 100.0, nrd, nrs);
                Assert.That(expected, Is.GreaterThan(1e-6));
                Assert.That(actual, Is.EqualTo(expected).Within(1e-6 * expected), $"Level {level}");
            }
        });
    }
}
