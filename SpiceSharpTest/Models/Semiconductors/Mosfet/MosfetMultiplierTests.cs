using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the parallel multiplier of mosfets, for all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetMultiplierTests : Framework
{
    private static Circuit CreateCircuit(int level, int count, double m, double vgs, double vds, double vbs, double nfs)
    {
        IEntity model = level switch
        {
            1 => new Mosfet1Model("MM"),
            2 => new Mosfet2Model("MM"),
            _ => new Mosfet3Model("MM"),
        };
        model.SetParameter("nmos", true);
        model.SetParameter("vto", 1.0);
        model.SetParameter("kp", 1e-4);
        model.SetParameter("gamma", 0.5);
        model.SetParameter("tox", 50e-9);
        if (level > 1)
        {
            // Narrow-width effect and subthreshold conduction
            model.SetParameter("delta", 3.0);
            model.SetParameter("nfs", nfs);
        }

        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", vds),
            new VoltageSource("Vg", "g", "0", vgs),
            new VoltageSource("Vb", "b", "0", vbs),
            model);
        for (int i = 1; i <= count; i++)
        {
            Component mos = level switch
            {
                1 => new Mosfet1($"M{i}") { Model = "MM" },
                2 => new Mosfet2($"M{i}") { Model = "MM" },
                _ => new Mosfet3($"M{i}") { Model = "MM" },
            };
            mos.Connect("d", "g", "0", "b");
            mos.SetParameter("w", 2e-6);
            mos.SetParameter("l", 2e-6);
            mos.SetParameter("m", m);
            ckt.Add(mos);
        }
        return ckt;
    }

    private static (double Current, double Von) Simulate(Circuit ckt)
    {
        var op = new OP("op");

        // Make sure that the small subthreshold currents are also accurate
        op.BiasingParameters.RelativeTolerance = 1e-9;
        op.BiasingParameters.AbsoluteTolerance = 1e-18;

        // Gmin is added for every device, so it does not scale with the multiplier
        op.BiasingParameters.Gmin = 0.0;
        var current = new RealPropertyExport(op, "Vd", "i");
        var von = new RealPropertyExport(op, "M1", "von");
        (double, double) result = (double.NaN, double.NaN);
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            result = (-current.Value, von.Value);
        return result;
    }

    [Test]
    public void When_Multiplier_Expect_ParallelDevices(
        [Values(1, 2, 3)] int level,
        [Values(1.5, 5.0)] double vgs,
        [Values(0.1, 5.0)] double vds,
        [Values(0.0, -2.0)] double vbs,
        [Values(0.0, 1e11)] double nfs)
    {
        var expected = Simulate(CreateCircuit(level, 4, 1.0, vgs, vds, vbs, nfs));
        var actual = Simulate(CreateCircuit(level, 1, 4.0, vgs, vds, vbs, nfs));
        Assert.Multiple(() =>
        {
            Assert.That(actual.Von, Is.EqualTo(expected.Von).Within(1e-9));
            Assert.That(actual.Current, Is.EqualTo(expected.Current).Within(1e-6 * System.Math.Abs(expected.Current) + 1e-15));
        });
    }
}
