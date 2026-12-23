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
}
