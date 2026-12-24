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

    [Test]
    public void When_GateCapacitanceProperties_Expect_TotalGateCapacitance(
        [Values(1, 2, 3)] int level, [Values(-3.0, 1.5, 2.0, 4.0)] double vgs, [Values(0.1, 5.0)] double vds)
    {
        // Without overlap, the gate capacitances together are what is seen at the gate
        const double frequency = 1e6;
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", vds),
            new VoltageSource("Vg", "g", "0", vgs).SetParameter("acmag", 1.0),
            new VoltageSource("Vb", "b", "0", 0.0));
        foreach (var entity in CreateMosfet(level, true))
            ckt.Add(entity);
        ckt["MM"].SetParameter("tox", 20e-9);

        string[] names = ["cgs", "cgd", "cgb"];
        var ac = new AC("ac", new[] { frequency });
        var current = new ComplexPropertyExport(ac, "Vg", "i");
        var acExports = System.Array.ConvertAll(names, name => new RealPropertyExport(ac, "M1", name));
        double[] expected = null;
        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
        {
            expected = System.Array.ConvertAll(acExports, export => export.Value);
            double total = -current.Value.Imaginary / (2.0 * System.Math.PI * frequency);
            Assert.That(total, Is.GreaterThan(1e-16));
            Assert.That(expected[0] + expected[1] + expected[2], Is.EqualTo(total).Within(1e-3).Percent);
        }

        // The voltages are constant, so the charges are those of the initial capacitances
        var tran = new Transient("tran", 1e-9, 10e-9);
        var tranExports = System.Array.ConvertAll(names, name => new RealPropertyExport(tran, "M1", name));
        var qgs = new RealPropertyExport(tran, "M1", "qgs");
        var qgd = new RealPropertyExport(tran, "M1", "qgd");
        var qgb = new RealPropertyExport(tran, "M1", "qgb");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            for (int i = 0; i < names.Length; i++)
                Assert.That(tranExports[i].Value, Is.EqualTo(expected[i]).Within(1e-20), names[i]);
            Assert.That(qgs.Value, Is.EqualTo(expected[0] * vgs).Within(1e-20));
            Assert.That(qgd.Value, Is.EqualTo(expected[1] * (vgs - vds)).Within(1e-20));
            Assert.That(qgb.Value, Is.EqualTo(expected[2] * vgs).Within(1e-20));
            points++;
        }
        Assert.That(points, Is.GreaterThan(1));
    }

    [Test]
    public void When_Mosfet3WidthCorrection_Expect_EffectiveWidth()
    {
        // The overlap capacitances and the flicker noise use the same width as the drain current
        Circuit CreateCircuit(double w, double l, double wd, double xw, double xl)
        {
            var model = new Mosfet3Model("MM");
            model.SetParameter("vto", 1.0);
            model.SetParameter("kp", 1e-4);
            model.SetParameter("cgso", 1e-9);
            model.SetParameter("cgdo", 2e-9);
            model.SetParameter("cgbo", 3e-9);
            model.SetParameter("kf", 1e-22);
            model.SetParameter("ld", 0.1e-6);
            model.SetParameter("wd", wd);
            model.SetParameter("xw", xw);
            model.SetParameter("xl", xl);
            var mos = new Mosfet3("M1") { Model = "MM" };
            mos.Connect("out", "in", "0", "0");
            mos.SetParameter("w", w);
            mos.SetParameter("l", l);
            return new Circuit(
                new VoltageSource("Vg", "in", "0", new Sine(2.0, 0.5, 1e7)).SetParameter("dc", 2.0).SetParameter("acmag", 1.0),
                new VoltageSource("Vd", "vdd", "0", 5.0),
                new Resistor("R1", "vdd", "out", 1e3),
                mos, model);
        }
        var reference = CreateCircuit(8.5e-6, 1.7e-6, 0.0, 0.0, 0.0);
        var corrected = CreateCircuit(10e-6, 2e-6, 1e-6, 0.5e-6, -0.3e-6);

        var ac = new AC("ac", new DecadeSweep(1e3, 1e9, 1));
        IExport<System.Numerics.Complex>[] acExports = [new ComplexPropertyExport(ac, "Vg", "i"), new ComplexPropertyExport(ac, "Vd", "i")];
        Compare(ac, reference, corrected, acExports);
        DestroyExports(acExports);

        var tran = new Transient("tran", 1e-9, 2e-7);
        IExport<double>[] tranExports = [new RealPropertyExport(tran, "Vg", "i"), new RealPropertyExport(tran, "Vd", "i")];
        Compare(tran, reference, corrected, tranExports);
        DestroyExports(tranExports);

        double FlickerNoise(Circuit ckt)
        {
            var noise = new Noise("noise", "Vg", "out", new[] { 10.0 });
            double result = double.NaN;
            foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
                result = ((SpiceSharp.Components.Mosfets.Level3.Noise)noise.EntityBehaviors["M1"].GetValue<SpiceSharp.Behaviors.INoiseBehavior>()).Flicker.OutputNoiseDensity;
            return result;
        }
        double expected = FlickerNoise(reference);
        Assert.That(expected, Is.GreaterThan(0.0));
        Assert.That(FlickerNoise(corrected), Is.EqualTo(expected).Within(1e-3).Percent);
    }
}
