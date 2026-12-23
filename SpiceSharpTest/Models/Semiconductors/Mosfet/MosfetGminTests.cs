using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the minimum conductance over the bulk junctions, for all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetGminTests : Framework
{
    private const double _gmin = 1e-9;

    private static IEntity CreateModel(string model) => model switch
    {
        "mos1" => new Mosfet1Model("MM"),
        "mos2" => new Mosfet2Model("MM"),
        "mos3" => new Mosfet3Model("MM"),
        _ => CreateNgSpiceModel(),
    };

    private static Mosfet3Model CreateNgSpiceModel()
    {
        var model = new Mosfet3Model("MM");
        model.Parameters.Version = SpiceSharp.Components.Mosfets.Level3.ModelParameters.Versions.NgSpice;
        return model;
    }

    [Test]
    public void When_BulkBiased_Expect_GminOnce(
        [Values("mos1", "mos2", "mos3", "mos3-ngspice")] string type,
        [Values("nmos", "pmos")] string polarity,
        [Values(-5.0, 0.1)] double vbs)
    {
        Component mos = type switch
        {
            "mos1" => new Mosfet1("M1") { Model = "MM" },
            "mos2" => new Mosfet2("M1") { Model = "MM" },
            _ => new Mosfet3("M1") { Model = "MM" },
        };
        mos.Connect("0", "0", "0", "b");
        var model = CreateModel(type);
        model.SetParameter(polarity, true);

        double vb = polarity == "nmos" ? vbs : -vbs;
        var ckt = new Circuit(new VoltageSource("Vb", "b", "0", vb), mos, model);
        var op = new OP("op");
        op.BiasingParameters.Gmin = _gmin;
        var current = new RealPropertyExport(op, "Vb", "i");

        // The saturation currents are negligible, so only Gmin over both junctions is left
        double expected = -2 * _gmin * vb;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            Assert.That(current.Value, Is.EqualTo(expected).Within(5e-12));
    }
}
