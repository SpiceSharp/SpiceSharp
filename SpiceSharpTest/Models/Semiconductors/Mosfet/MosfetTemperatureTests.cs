using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the temperature behavior that is shared by all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetTemperatureTests : Framework
{
    private static Circuit CreateCircuit(int level)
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
        mos.Connect("d", "g", "0", "0");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 1e-6);
        model.SetParameter("vto", 1.0);
        model.SetParameter("kp", 1e-4);
        return new Circuit(
            new VoltageSource("Vd", "d", "0", 5.0),
            new VoltageSource("Vg", "g", "0", 2.0),
            mos, model);
    }

    private static double DrainCurrent(Circuit ckt, double temperature, double nominalTemperature)
    {
        var op = new OP("op");
        op.BiasingParameters.Temperature = temperature;
        op.BiasingParameters.NominalTemperature = nominalTemperature;
        var export = new RealPropertyExport(op, "Vd", "i");
        double result = double.NaN;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            result = -export.Value;
        return result;
    }

    [Test]
    public void When_DefaultTnom_Expect_SimulationNominalTemperature([Values(1, 2, 3)] int level)
    {
        // Without tnom, the model parameters are specified at the nominal temperature of the
        // simulation, not at the temperature that is being simulated.
        var reference = CreateCircuit(level);
        reference["MM"].SetParameter("tnom", 310.0 - Constants.CelsiusKelvin);
        double expected = DrainCurrent(reference, 400.0, 310.0);

        double actual = DrainCurrent(CreateCircuit(level), 400.0, 310.0);
        Assert.That(actual, Is.EqualTo(expected).Within(1e-9));

        // The mobility drops with temperature
        double nominal = DrainCurrent(CreateCircuit(level), 310.0, 310.0);
        Assert.That(actual, Is.LessThan(0.9 * nominal));
    }

    [Test]
    public void When_DefaultTnomRunAgain_Expect_NewNominalTemperature([Values(1, 2, 3)] int level)
    {
        // The default should not stick to the model after the first simulation.
        double expected = DrainCurrent(CreateCircuit(level), 400.0, 350.0);

        // The instance temperature is explicit, such that only the model default can change
        var ckt = CreateCircuit(level);
        ckt["M1"].SetParameter("temp", 400.0 - Constants.CelsiusKelvin);
        DrainCurrent(ckt, 400.0, 300.0);
        Assert.That(DrainCurrent(ckt, 400.0, 350.0), Is.EqualTo(expected).Within(1e-9));
    }

    [Test]
    public void When_DefaultTemperatureRunAgain_Expect_NewTemperature([Values(1, 2, 3)] int level, [Values(0.0, 20.0)] double dtemp)
    {
        // The simulation temperature should not stick to the instance after the first simulation.
        var reference = CreateCircuit(level);
        reference["M1"].SetParameter("dtemp", dtemp);
        double expected = DrainCurrent(reference, 400.0, 300.0);

        var ckt = CreateCircuit(level);
        ckt["M1"].SetParameter("dtemp", dtemp);
        DrainCurrent(ckt, 300.0, 300.0);
        Assert.That(DrainCurrent(ckt, 400.0, 300.0), Is.EqualTo(expected).Within(1e-9));
    }

    /// <summary>
    /// Gets the small-signal bulk-drain and bulk-source capacitance of a mosfet that is turned off.
    /// </summary>
    private static (double Drain, double Source) BulkCapacitances(Circuit ckt, double temperature)
    {
        ((Component)ckt["M1"]).Connect("d", "g", "s", "b");
        ckt.Add(new VoltageSource("Vs", "s", "0", 5.0));
        ckt.Add(new VoltageSource("Vb", "b", "0", 0.0).SetParameter("acmag", 1.0));

        const double frequency = 1e6;
        var ac = new AC("ac", new[] { frequency });
        ac.BiasingParameters.Temperature = temperature;
        ac.BiasingParameters.NominalTemperature = 300.0;
        var drain = new ComplexPropertyExport(ac, "Vd", "i");
        var source = new ComplexPropertyExport(ac, "Vs", "i");
        (double, double) result = (double.NaN, double.NaN);
        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
        {
            double omega = 2.0 * System.Math.PI * frequency;
            result = (drain.Value.Imaginary / omega, source.Value.Imaginary / omega);
        }
        return result;
    }

    [Test]
    public void When_BulkCapacitance_Expect_SameTemperatureDependenceAsAreaCapacitance([Values(1, 2, 3)] int level, [Values(300.0, 400.0)] double temperature)
    {
        // The total capacitances cbd and cbs should scale with temperature like cj does.
        var reference = CreateCircuit(level);
        reference["MM"].SetParameter("cj", 1e-3);
        reference["M1"].SetParameter("ad", 1e-9);
        reference["M1"].SetParameter("as", 2e-9);
        var expected = BulkCapacitances(reference, temperature);
        Assert.That(expected.Drain, Is.GreaterThan(1e-13));

        var ckt = CreateCircuit(level);
        ckt["MM"].SetParameter("cbd", 1e-12);
        ckt["MM"].SetParameter("cbs", 2e-12);
        var actual = BulkCapacitances(ckt, temperature);
        Assert.That(actual.Drain, Is.EqualTo(expected.Drain).Within(1e-6).Percent);
        Assert.That(actual.Source, Is.EqualTo(expected.Source).Within(1e-6).Percent);
    }

    [Test]
    public void When_Mosfet2VelocitySaturation_Expect_TemperatureAdjustedMobility()
    {
        // A model that is specified at the simulated temperature, using the temperature-adjusted
        // parameters, should be the same transistor.
        const double temperature = 400.0, tnom = 300.0;
        static Circuit Create()
        {
            var ckt = CreateCircuit(2);
            ckt["MM"].SetParameter("gamma", 0.5);
            ckt["MM"].SetParameter("uo", 600.0);
            ckt["MM"].SetParameter("vmax", 5e4);
            ckt["MM"].SetParameter("ucrit", 1e4);
            ckt["MM"].SetParameter("uexp", 0.1);
            return ckt;
        }

        var op = new OP("op");
        op.BiasingParameters.Temperature = temperature;
        op.BiasingParameters.NominalTemperature = tnom;
        var ckt = Create();
        var export = new RealPropertyExport(op, "Vd", "i");
        double actual = double.NaN;
        var reference = Create();
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            actual = -export.Value;
            var properties = op.EntityBehaviors["M1"].GetValue<SpiceSharp.Components.Mosfets.IMosfetBiasingBehavior>().Properties;
            reference["MM"].SetParameter("vto", properties.TempVt0);
            reference["MM"].SetParameter("phi", properties.TempPhi);
            reference["MM"].SetParameter("kp", properties.TempTransconductance);
            reference["MM"].SetParameter("uo", properties.TempSurfaceMobility);
        }

        double expected = DrainCurrent(reference, temperature, temperature);
        Assert.That(expected, Is.GreaterThan(1e-5));
        Assert.That(actual, Is.EqualTo(expected).Within(1e-3).Percent);
    }
}
