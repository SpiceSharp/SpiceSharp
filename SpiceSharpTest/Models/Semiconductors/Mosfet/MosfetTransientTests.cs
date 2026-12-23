using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the transient behavior that is shared by all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetTransientTests : Framework
{
    private static IEntity[] CreateMosfet(int level, bool nmos)
    {
        Component mos;
        IEntity model;
        switch (level)
        {
            case 1:
                mos = new Mosfet1("M1") { Model = "MM" };
                model = new Mosfet1Model("MM");
                break;
            case 2:
                mos = new Mosfet2("M1") { Model = "MM" };
                model = new Mosfet2Model("MM");
                break;
            default:
                mos = new Mosfet3("M1") { Model = "MM" };
                model = new Mosfet3Model("MM");
                break;
        }
        mos.Connect("d", "g", "0", "b");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 1e-6);
        model.SetParameter(nmos ? "nmos" : "pmos", true);
        model.SetParameter("vto", nmos ? 1.0 : -1.0);
        model.SetParameter("kp", 1e-4);
        model.SetParameter("cbd", 1e-12);
        model.SetParameter("cbs", 1e-12);
        return [mos, model];
    }

    [Test]
    public void When_ConstantBiasTransient_Expect_ConstantCurrents(
        [Values(1, 2, 3)] int level, [Values] bool nmos)
    {
        // The bulk junctions are biased, so they store charge at the operating point. That charge
        // should already be there at t = 0, instead of being delivered in the first timestep.
        double sign = nmos ? 1.0 : -1.0;
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", sign * 5.0),
            new VoltageSource("Vg", "g", "0", sign * 2.0),
            new VoltageSource("Vb", "b", "0", sign * -1.0));
        foreach (var entity in CreateMosfet(level, nmos))
            ckt.Add(entity);

        var op = new OP("op");
        var opDrain = new RealPropertyExport(op, "Vd", "i");
        var opBulk = new RealPropertyExport(op, "Vb", "i");
        double drain = 0, bulk = 0;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            drain = opDrain.Value;
            bulk = opBulk.Value;
        }
        Assert.That(System.Math.Abs(drain), Is.GreaterThan(1e-5));

        var tran = new Transient("tran", 1e-9, 100e-9);
        var tranDrain = new RealPropertyExport(tran, "Vd", "i");
        var tranBulk = new RealPropertyExport(tran, "Vb", "i");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            Assert.That(tranDrain.Value, Is.EqualTo(drain).Within(1e-9));
            Assert.That(tranBulk.Value, Is.EqualTo(bulk).Within(1e-9));
            points++;
        }
        Assert.That(points, Is.GreaterThan(1));
    }

    [Test]
    public void When_DrainRampWhileOff_Expect_BulkDrainCapacitorCurrent(
        [Values(1, 2, 3)] int level, [Values] bool nmos)
    {
        // The channel is off, so the only current is the one through the bulk-drain capacitor. It
        // should flow from drain to bulk, and nothing should reach the source.
        double sign = nmos ? 1.0 : -1.0;
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", new Pwl() { Points = [new(0, sign * 1.0), new(10e-9, sign * 1.0), new(20e-9, sign * 3.0)] }),
            new VoltageSource("Vg", "g", "0", 0.0),
            new VoltageSource("Vb", "b", "0", sign * -1.0));
        foreach (var entity in CreateMosfet(level, nmos))
            ckt.Add(entity);
        ckt["MM"].SetParameter("mj", 1e-6); // Practically constant junction capacitance

        double expected = sign * 1e-12 * 2.0 / 10e-9;
        var tran = new Transient("tran", 1e-10, 20e-9, 1e-10);
        var drain = new RealPropertyExport(tran, "Vd", "i");
        var gate = new RealPropertyExport(tran, "Vg", "i");
        var bulk = new RealPropertyExport(tran, "Vb", "i");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            if (tran.Time < 10.5e-9 || tran.Time > 19.5e-9)
                continue;
            Assert.That(drain.Value, Is.EqualTo(-expected).Within(1e-8));
            Assert.That(bulk.Value, Is.EqualTo(expected).Within(1e-8));
            Assert.That(drain.Value + gate.Value + bulk.Value, Is.EqualTo(0.0).Within(1e-8)); // Source current
            points++;
        }
        Assert.That(points, Is.GreaterThan(1));
    }

    [Test]
    public void When_GateRampInAccumulation_Expect_GateBulkCapacitorCurrent(
        [Values(1, 2, 3)] int level, [Values] bool nmos)
    {
        // In accumulation, the full oxide capacitance sits between gate and bulk. The ramp current
        // should flow from gate to bulk, and nothing should reach the drain or source.
        double sign = nmos ? 1.0 : -1.0;
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", 0.0),
            new VoltageSource("Vg", "g", "0", new Pwl() { Points = [new(0, sign * -2.0), new(10e-9, sign * -2.0), new(20e-9, sign * -4.0)] }),
            new VoltageSource("Vb", "b", "0", 0.0));
        foreach (var entity in CreateMosfet(level, nmos))
            ckt.Add(entity);
        ckt["MM"].SetParameter("tox", 100e-9);

        double cox = 3.9 * 8.854214871e-12 / 100e-9 * 10e-6 * 1e-6;
        double expected = -sign * cox * 2.0 / 10e-9;
        var tran = new Transient("tran", 1e-10, 20e-9, 1e-10);
        var drain = new RealPropertyExport(tran, "Vd", "i");
        var gate = new RealPropertyExport(tran, "Vg", "i");
        var bulk = new RealPropertyExport(tran, "Vb", "i");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            if (tran.Time < 10.5e-9 || tran.Time > 19.5e-9)
                continue;
            Assert.That(gate.Value, Is.EqualTo(-expected).Within(1e-9));
            Assert.That(bulk.Value, Is.EqualTo(expected).Within(1e-9));
            Assert.That(drain.Value, Is.EqualTo(0.0).Within(1e-9));
            points++;
        }
        Assert.That(points, Is.GreaterThan(1));
    }

    [Test]
    public void When_GateRampFromStart_Expect_FullGateCapacitance(
        [Values(1, 2, 3)] int level, [Values] bool nmos,
        [Values("accumulation", "saturation", "linear")] string region)
    {
        // The gate voltage already changes at t = 0, so the first timestep should already use the
        // full Meyer capacitance. The capacitance is constant in each of these regions.
        (double vd, double vg1, double vg2, double factor) = region switch
        {
            "accumulation" => (0.0, -2.0, -4.0, 1.0), // Only gate-bulk
            "saturation" => (5.0, 2.0, 4.0, 2.0 / 3.0), // Only gate-source
            _ => (0.0, 2.0, 4.0, 1.0), // Half gate-source, half gate-drain
        };
        double sign = nmos ? 1.0 : -1.0;
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", sign * vd),
            new VoltageSource("Vg", "g", "0", new Pwl() { Points = [new(0, sign * vg1), new(10e-9, sign * vg2)] }),
            new VoltageSource("Vb", "b", "0", 0.0));
        foreach (var entity in CreateMosfet(level, nmos))
            ckt.Add(entity);
        ckt["MM"].SetParameter("tox", 100e-9);

        double cox = 3.9 * 8.854214871e-12 / 100e-9 * 10e-6 * 1e-6;
        double expected = -factor * cox * (sign * (vg2 - vg1)) / 10e-9;
        var tran = new Transient("tran", 1e-10, 10e-9, 1e-10);
        var gate = new RealPropertyExport(tran, "Vg", "i");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            if (tran.Time <= 0.0 || tran.Time > 9.5e-9)
                continue;
            Assert.That(gate.Value, Is.EqualTo(expected).Within(1e-9), $"t = {tran.Time}");
            points++;
        }
        Assert.That(points, Is.GreaterThan(1));
    }

    [Test]
    public void When_InitialConditions_Expect_NoGateCurrent(
        [Values(1, 2, 3)] int level, [Values] bool nmos)
    {
        // The initial conditions are the actual terminal voltages, so they are negative for a PMOS.
        // They match the bias, so the gate capacitances should not need any charge.
        double sign = nmos ? 1.0 : -1.0;
        double vds = sign * 5.0, vgs = sign * 2.0, vbs = sign * -1.0;
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", vds),
            new VoltageSource("Vg", "g", "0", vgs),
            new VoltageSource("Vb", "b", "0", vbs));
        foreach (var entity in CreateMosfet(level, nmos))
            ckt.Add(entity);
        ckt["M1"].SetParameter("icvds", vds);
        ckt["M1"].SetParameter("icvgs", vgs);
        ckt["M1"].SetParameter("icvbs", vbs);
        ckt["MM"].SetParameter("cgso", 1e-9);
        ckt["MM"].SetParameter("cgdo", 2e-9);
        ckt["MM"].SetParameter("cgbo", 3e-9);

        var tran = new Transient("tran", 1e-9, 100e-9);
        tran.TimeParameters.UseIc = true;
        var gate = new RealPropertyExport(tran, "Vg", "i");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            // The solution at t = 0 is not calculated when using initial conditions
            if (tran.Time <= 0.0)
                continue;
            Assert.That(gate.Value, Is.EqualTo(0.0).Within(1e-9));
            points++;
        }
        Assert.That(points, Is.GreaterThan(0));
    }
}
