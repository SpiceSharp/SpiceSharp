using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using Level3Versions = SpiceSharp.Components.Mosfets.Level3.ModelParameters.Versions;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the body effect and its small-signal parameters, for all mosfet levels.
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
    public void When_Mosfet2Biased_Expect_ConductancesMatchCurrentSlopes(
        [Values("", "nfs=1e11 tox=2e-8", "tox=2e-8 delta=1", "tox=2e-8 nsub=1e16 vmax=5e4", "tox=2e-8 nsub=1e16 vmax=5e4 lambda=0.02")] string parameters,
        [Values(0.2, 2.0)] double vds,
        [Values(0.55, 1.0, 1.5)] double vgs,
        [Values(-0.5, 0.3, 0.5, 0.8)] double vbs)
    {
        var mos = new Mosfet2("M1") { Model = "MM" };
        mos.Connect("d", "g", "0", "b");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 2e-6);
        var model = new Mosfet2Model("MM");
        ApplyParameters(model, "vto=0.7 kp=1e-4 gamma=0.5 phi=0.7 is=1e-60 " + parameters);
        model.SetParameter("nmos", true);
        AssertConductancesMatchCurrentSlopes(mos, model, vds, vgs, vbs);
    }

    [Test]
    public void When_Mosfet3Biased_Expect_ConductancesMatchCurrentSlopes(
        [Values] Level3Versions version,
        [Values("", "tox=2e-8 delta=1", "tox=2e-8 delta=1 nfs=1e11", "tox=2e-8 delta=1 nsub=1e16 xj=2e-7 kappa=0")] string parameters,
        [Values(0.2, 2.0)] double vds,
        [Values(0.55, 1.0, 1.5)] double vgs,
        [Values(-0.5, 0.3, 0.5, 0.8)] double vbs)
    {
        var mos = new Mosfet3("M1") { Model = "MM" };
        mos.Connect("d", "g", "0", "b");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 2e-6);
        var model = new Mosfet3Model("MM");
        ApplyParameters(model, "vto=0.7 kp=1e-4 gamma=0.5 phi=0.7 is=1e-60 " + parameters);
        model.SetParameter("nmos", true);
        model.Parameters.Version = version;
        AssertConductancesMatchCurrentSlopes(mos, model, vds, vgs, vbs);
    }

    private static void AssertConductancesMatchCurrentSlopes(IEntity mos, IEntity model, double vds, double vgs, double vbs)
    {
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", vds),
            new VoltageSource("Vg", "g", "0", vgs),
            new VoltageSource("Vb", "b", "0", vbs),
            mos, model);

        var op = new OP("op");
        op.BiasingParameters.Gmin = 1e-30;
        op.BiasingParameters.RelativeTolerance = 1e-10;
        var id = new RealPropertyExport(op, "M1", "id");
        var gm = new RealPropertyExport(op, "M1", "gm");
        var gds = new RealPropertyExport(op, "M1", "gds");
        var gmbs = new RealPropertyExport(op, "M1", "gmbs");

        (double Id, double Gm, double Gds, double Gmbs) result = default;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            result = (id.Value, gm.Value, gds.Value, gmbs.Value);

        double Slope(string source, double bias)
        {
            double Current(double value)
            {
                ckt[source].SetParameter("dc", value);
                double current = double.NaN;
                foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
                    current = id.Value;
                return current;
            }
            double slope = (Current(bias + _delta) - Current(bias - _delta)) / (2 * _delta);
            ckt[source].SetParameter("dc", bias);
            return slope;
        }

        // Allow for the accuracy of the numerical slope if there is barely any dependence
        double tolerance = 1e-5 * System.Math.Abs(result.Id) + 1e-14;
        Assert.Multiple(() =>
        {
            double slope = Slope("Vg", vgs);
            Assert.That(result.Gm, Is.EqualTo(slope).Within(1e-3 * System.Math.Abs(slope) + tolerance), "gm");
            slope = Slope("Vd", vds);
            Assert.That(result.Gds, Is.EqualTo(slope).Within(1e-3 * System.Math.Abs(slope) + tolerance), "gds");
            slope = Slope("Vb", vbs);
            Assert.That(result.Gmbs, Is.EqualTo(slope).Within(1e-3 * System.Math.Abs(slope) + tolerance), "gmbs");
        });
    }

    [Test]
    public void When_Mosfet2Off_Expect_NoTransconductance(
        [Values("", "tox=2e-8 nsub=1e16 vmax=5e4")] string parameters)
    {
        // The channel is pinched off by the forward biased bulk, even though vgs is above von
        var mos = new Mosfet2("M1") { Model = "MM" };
        mos.Connect("d", "g", "0", "b");
        var model = new Mosfet2Model("MM");
        ApplyParameters(model, "vto=0.7 kp=1e-4 gamma=0.5 phi=0.7 is=1e-60 " + parameters);
        model.SetParameter("nmos", true);
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", 1.0),
            new VoltageSource("Vg", "g", "0", 0.55),
            new VoltageSource("Vb", "b", "0", 1.2),
            mos, model);

        var op = new OP("op");
        var gm = new RealPropertyExport(op, "M1", "gm");
        var gmbs = new RealPropertyExport(op, "M1", "gmbs");
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            Assert.That(gm.Value, Is.EqualTo(0.0).Within(1e-15));
            Assert.That(gmbs.Value, Is.EqualTo(0.0).Within(1e-15));
        }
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
