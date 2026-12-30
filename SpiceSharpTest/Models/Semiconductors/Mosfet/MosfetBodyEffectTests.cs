using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the bulk transconductance, for all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetBodyEffectTests : Framework
{
    private const double _delta = 1e-4;

    private static Component CreateMosfet(string type) => type switch
    {
        "mos1" => new Mosfet1("M1") { Model = "MM" },
        "mos2" => new Mosfet2("M1") { Model = "MM" },
        _ => new Mosfet3("M1") { Model = "MM" },
    };

    private static IEntity CreateModel(string type) => type switch
    {
        "mos1" => new Mosfet1Model("MM"),
        "mos2" => new Mosfet2Model("MM"),
        _ => new Mosfet3Model("MM"),
    };

    [Test]
    public void When_BulkBiased_Expect_GmbsMatchesCurrentSlope(
        [Values("mos1", "mos2", "mos3")] string type,
        [Values("nmos", "pmos")] string polarity,
        [Values(2.0, 0.2)] double vds,
        [Values(false, true)] bool reversed,
        [Values(-1.0, 0.1, 0.3)] double vbs)
    {
        double sign = polarity == "nmos" ? 1 : -1;
        var mos = CreateMosfet(type);
        mos.Connect(reversed ? "0" : "d", "g", reversed ? "d" : "0", "b");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 1e-6);

        // The bulk junctions should not contribute to the current, even when they are forward biased
        var model = CreateModel(type);
        model.SetParameter(polarity, true);
        model.SetParameter("vto", sign * 0.7);
        model.SetParameter("kp", 1e-4);
        model.SetParameter("gamma", 0.5);
        model.SetParameter("phi", 0.7);
        model.SetParameter("is", 1e-60);

        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", sign * vds),
            new VoltageSource("Vg", "g", "0", sign * 1.5),
            new VoltageSource("Vb", "b", "0", sign * vbs),
            mos, model);

        var op = new OP("op");
        op.BiasingParameters.Gmin = 0;
        op.BiasingParameters.RelativeTolerance = 1e-9;
        var current = new RealPropertyExport(op, "Vd", "i");
        var gmbs = new RealPropertyExport(op, "M1", "gmbs");

        (double Current, double Gmbs) Evaluate(double bias)
        {
            ckt["Vb"].SetParameter("dc", sign * bias);
            (double, double) result = default;
            foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
                result = (-sign * current.Value, gmbs.Value);
            return result;
        }

        double slope = (Evaluate(vbs + _delta).Current - Evaluate(vbs - _delta).Current) / (2 * _delta);
        var (id, actual) = Evaluate(vbs);
        Assert.That(id, Is.GreaterThan(1e-6));
        Assert.That(actual, Is.EqualTo(slope).Within(1e-5 * slope));
    }

    [Test]
    public void When_BodyEffectClamped_Expect_NoGmbs()
    {
        // The linearized square root reaches 0 at twice the surface potential
        var mos = new Mosfet1("M1", "d", "g", "0", "b", "MM");
        var model = new Mosfet1Model("MM");
        model.SetParameter("nmos", true);
        model.SetParameter("vto", 0.7);
        model.SetParameter("gamma", 0.5);
        model.SetParameter("phi", 0.7);
        model.SetParameter("is", 1e-60);
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", 2),
            new VoltageSource("Vg", "g", "0", 1.5),
            new VoltageSource("Vb", "b", "0", 1.5),
            mos, model);

        var op = new OP("op");
        var id = new RealPropertyExport(op, "M1", "id");
        var gmbs = new RealPropertyExport(op, "M1", "gmbs");
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            Assert.That(id.Value, Is.GreaterThan(1e-6));
            Assert.That(gmbs.Value, Is.EqualTo(0.0));
        }
    }

    [Test]
    public void When_ForwardBodyBias_Expect_LowFrequencyGainMatchesDcSlope()
    {
        // Circuit of issue #265
        var mos = new Mosfet1("M1", "d", "g", "0", "b", "MM");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 1e-6);
        var model = new Mosfet1Model("MM");
        model.SetParameter("nmos", true);
        model.SetParameter("vto", 0.7);
        model.SetParameter("kp", 1e-4);
        model.SetParameter("gamma", 0.5);
        model.SetParameter("phi", 0.7);
        var ckt = new Circuit(
            new VoltageSource("VD", "d0", "0", 2),
            new Resistor("RD", "d0", "d", 1e3),
            new VoltageSource("VG", "g", "0", 1.5),
            new VoltageSource("VB", "b", "0", 0.3).SetParameter("acmag", 1.0),
            mos, model);

        var ac = new AC("ac", new[] { 1.0 });
        var gain = new ComplexVoltageExport(ac, "d");
        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
            Assert.That(gain.Value.Real, Is.EqualTo(-0.2658314).Within(1e-6));
    }
}
