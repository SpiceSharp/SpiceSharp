using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Behaviors;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class NoiseTests
{
    [Test]
    public void When_NoiseRerun_Expect_Same()
    {
        // Create the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 10.0),
            new Resistor("R1", "in", "out", 10),
            new Capacitor("C1", "out", "0", 20)
        );

        // Create the transient analysis
        var noise = new Noise("noise 1", "V1", "out", new DecadeSweep(1, 1e9, 10));
        var export = new OutputNoiseDensityExport(noise);

        // Run the simulation a first time for building the reference values
        var r = new List<double>();
        foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
            r.Add(export.Value);

        // Rerun the simulation for building the reference values
        int index = 0;
        foreach (int _ in noise.Rerun(Noise.ExportNoise))
            Assert.That(export.Value, Is.EqualTo(r[index++]).Within(1e-20));
    }

    [Test]
    public void When_NoiseRun_Expect_YieldFlags()
    {
        // Create the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 10.0),
            new Resistor("R1", "in", "out", 10),
            new Capacitor("C1", "out", "0", 20)
        );

        // Create the transient analysis
        var noise = new Noise("noise 1", "V1", "out", new DecadeSweep(1, 1e9, 10));

        int flags = 0;
        foreach (int flag in noise.Run(ckt, mask: -1))
            flags |= flag;

        Assert.That(flags, Is.EqualTo(
            Simulation.BeforeSetup |
            Simulation.AfterSetup |
            Simulation.BeforeValidation |
            Simulation.AfterValidation |
            Simulation.BeforeExecute |
            Simulation.AfterExecute |
            Simulation.BeforeUnsetup |
            Simulation.AfterUnsetup |
            BiasingSimulation.BeforeTemperature |
            BiasingSimulation.AfterTemperature |
            Noise.ExportOperatingPoint |
            Noise.ExportSmallSignal |
            Noise.ExportNoise));
    }

    // Runs a noise analysis, and returns the total integrated noise after each point
    private static List<(double Output, double Input)> GetTotals(Noise noise, IEnumerable<int> run)
    {
        var result = new List<(double, double)>();
        foreach (int _ in run)
        {
            var state = noise.GetState<INoiseSimulationState>();
            result.Add((state.TotalOutputNoise, state.TotalInputNoise));
        }
        return result;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void When_NoiseIntegratedLowPass_Expect_Reference(bool descending)
    {
        double r = 1e3, c = 1e-9;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0),
            new Resistor("R1", "in", "out", r),
            new Capacitor("C1", "out", "0", c));
        double[] frequencies = [.. new DecadeSweep(1, 1e7, 50)];
        double low = frequencies[0], high = frequencies[^1];
        if (descending)
            Array.Reverse(frequencies);
        var noise = new Noise("noise", "V1", "out", frequencies);
        var totals = GetTotals(noise, noise.Run(ckt, Noise.ExportNoise));

        // The density is 4kTR / (1 + (f/fc)^2) at the output, and 4kTR at the input
        double density = 4.0 * Constants.Boltzmann * 300.15 * r;
        double fc = 1.0 / (2.0 * Math.PI * r * c);
        double output = density * fc * (Math.Atan(high / fc) - Math.Atan(low / fc));
        double input = density * (high - low);

        Assert.That(totals[0].Output, Is.EqualTo(0.0));
        Assert.That(totals[0].Input, Is.EqualTo(0.0));
        Assert.That(totals[^1].Output, Is.EqualTo(output).Within(1e-3 * output));
        Assert.That(totals[^1].Input, Is.EqualTo(input).Within(1e-6 * input));

        // The totals should start over
        var rerun = GetTotals(noise, noise.Rerun(Noise.ExportNoise));
        Assert.That(rerun[0].Output, Is.EqualTo(0.0));
        Assert.That(rerun[^1].Output, Is.EqualTo(totals[^1].Output).Within(1e-9 * output));
        Assert.That(rerun[^1].Input, Is.EqualTo(totals[^1].Input).Within(1e-9 * input));
    }

    [Test]
    public void When_NoiseIntegratedFromZeroFrequency_Expect_Reference()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0),
            new Resistor("R1", "in", "out", 1e3),
            new Resistor("R2", "out", "0", 1e3));
        var noise = new Noise("noise", "V1", "out", new[] { 0.0, 10.0, 10.0, 100.0 });
        var totals = GetTotals(noise, noise.Run(ckt, Noise.ExportNoise));

        double output = 4.0 * Constants.Boltzmann * 300.15 * 500.0 * 100.0;
        Assert.That(totals[^1].Output, Is.EqualTo(output).Within(1e-6 * output));
        Assert.That(totals[^1].Input, Is.EqualTo(4.0 * output).Within(4e-6 * output));
    }

    [Test]
    public void When_NoiseIntegratedFlicker_Expect_Reference()
    {
        // Without charge storage, the flicker noise is exactly 1/f
        var model = new DiodeModel("DM");
        model.Parameters.FlickerNoiseCoefficient = 1e-10;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 5.0),
            new Resistor("R1", "in", "out", 1e3),
            new Diode("D1", "out", "0", "DM"),
            model);
        var noise = new Noise("noise", "V1", "out", new DecadeSweep(1, 1e4, 3));

        double first = 0.0, firstFrequency = 0.0, lastFrequency = 0.0, total = 0.0;
        foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
        {
            var flicker = noise.EntityBehaviors["D1"].GetProperty<INoiseSource>("flicker");
            lastFrequency = noise.Frequency;
            if (firstFrequency == 0.0)
            {
                first = flicker.OutputNoiseDensity;
                firstFrequency = lastFrequency;
            }
            total = flicker.TotalOutputNoise;
        }

        double expected = first * firstFrequency * Math.Log(lastFrequency / firstFrequency);
        Assert.That(expected, Is.GreaterThan(0.0));
        Assert.That(total, Is.EqualTo(expected).Within(1e-6 * expected));
    }

    private static IEnumerable<TestCaseData> DeviceCircuits
    {
        get
        {
            var diode = new DiodeModel("M");
            diode.SetParameter("rs", 10.0);
            diode.SetParameter("cjo", 1e-9);
            diode.SetParameter("kf", 1e-12);
            yield return new TestCaseData(new Circuit(diode, new Diode("X1", "out", "0", "M"))).SetArgDisplayNames("Diode");

            var bipolar = new BipolarJunctionTransistorModel("M");
            bipolar.SetParameter("rb", 100.0);
            bipolar.SetParameter("rc", 10.0);
            bipolar.SetParameter("re", 1.0);
            bipolar.SetParameter("cje", 1e-9);
            bipolar.SetParameter("kf", 1e-12);
            yield return new TestCaseData(new Circuit(bipolar,
                new BipolarJunctionTransistor("X1", "out", "out", "0", "0", "M"))).SetArgDisplayNames("Bipolar");

            var jfet = new JFETModel("M");
            jfet.SetParameter("vto", 1.0);
            jfet.SetParameter("beta", 1e-3);
            jfet.SetParameter("rd", 10.0);
            jfet.SetParameter("rs", 10.0);
            jfet.SetParameter("cgs", 1e-9);
            jfet.SetParameter("kf", 1e-12);
            yield return new TestCaseData(new Circuit(jfet,
                new JFET("X1", "out", "out", "0", "M"))).SetArgDisplayNames("JFET");

            var mos1 = new Mosfet1Model("M");
            var mos2 = new Mosfet2Model("M");
            var mos3 = new Mosfet3Model("M");
            var devices = new (SpiceSharp.Entities.IEntity Model, SpiceSharp.Entities.IEntity Device)[]
            {
                (mos1, new Mosfet1("X1", "out", "out", "0", "0", "M")),
                (mos2, new Mosfet2("X1", "out", "out", "0", "0", "M")),
                (mos3, new Mosfet3("X1") { Model = "M" }.Connect("out", "out", "0", "0"))
            };
            for (int i = 0; i < devices.Length; i++)
            {
                var (m, d) = devices[i];
                m.SetParameter("rd", 10.0);
                m.SetParameter("rs", 10.0);
                m.SetParameter("tox", 1e-7);
                m.SetParameter("kf", 1e-26);
                d.SetParameter("w", 100e-6);
                d.SetParameter("l", 10e-6);
                yield return new TestCaseData(new Circuit(m, d)).SetArgDisplayNames($"Mosfet{i + 1}");
            }
        }
    }

    [TestCaseSource(nameof(DeviceCircuits))]
    public void When_NoiseIntegratedDevice_Expect_IntegratedDensity(Circuit ckt)
    {
        ckt.Add(new VoltageSource("V1", "in", "0", 5.0));
        ckt.Add(new Resistor("R1", "in", "out", 1e3));
        ckt.Add(new Capacitor("C1", "out", "0", 1e-9));
        var noise = new Noise("noise", "V1", "out", new DecadeSweep(1, 1e7, 100));

        // Compare to the trapezoidal rule on the exported densities
        double f = 0.0, density = 0.0, gain = 0.0;
        double output = 0.0, input = 0.0, deviceOutput = 0.0, deviceDensity = 0.0;
        INoiseSimulationState state = null;
        INoiseBehavior device = null;
        double totalOutput = 0.0, totalInput = 0.0, totalDevice = 0.0;
        foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
        {
            state = noise.GetState<INoiseSimulationState>();
            device = noise.EntityBehaviors["X1"].GetValue<INoiseBehavior>();
            var point = state.Point.Value;
            if (f > 0.0)
            {
                double df = point.Frequency - f;
                output += 0.5 * (density + state.OutputNoiseDensity) * df;
                input += 0.5 * (density * gain + state.OutputNoiseDensity * point.InverseGainSquared) * df;
                deviceOutput += 0.5 * (deviceDensity + device.OutputNoiseDensity) * df;
            }
            f = point.Frequency;
            gain = point.InverseGainSquared;
            density = state.OutputNoiseDensity;
            deviceDensity = device.OutputNoiseDensity;
            totalOutput = state.TotalOutputNoise;
            totalInput = state.TotalInputNoise;
            totalDevice = device.TotalOutputNoise;
        }

        Assert.That(deviceOutput, Is.GreaterThan(0.0));
        Assert.That(totalOutput, Is.EqualTo(output).Within(1e-3 * output));
        Assert.That(totalInput, Is.EqualTo(input).Within(1e-3 * input));
        Assert.That(totalDevice, Is.EqualTo(deviceOutput).Within(1e-3 * deviceOutput));
    }

    [TestCaseSource(nameof(DeviceCircuits))]
    public void When_NoiseNamedExports_Expect_CircuitTotals(Circuit ckt)
    {
        // The resistor and the device are the only noise sources, so together they make up the noise of the circuit
        ckt.Add(new VoltageSource("V1", "in", "0", 5.0));
        ckt.Add(new Resistor("R1", "in", "out", 1e3));
        ckt.Add(new Capacitor("C1", "out", "0", 1e-9));
        var noise = new Noise("noise", "V1", "out", new DecadeSweep(1, 1e7, 5));
        string[] entities = ["R1", "X1"];
        var densities = Array.ConvertAll(entities, name => new RealPropertyExport(noise, name, "noise"));
        var outputs = Array.ConvertAll(entities, name => new RealPropertyExport(noise, name, "onoise"));
        var inputs = Array.ConvertAll(entities, name => new RealPropertyExport(noise, name, "inoise"));

        int points = 0;
        foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
        {
            var state = noise.GetState<INoiseSimulationState>();
            foreach (var export in densities)
                Assert.That(export.Value, Is.GreaterThan(0.0));
            Assert.That(densities[0].Value + densities[1].Value, Is.EqualTo(state.OutputNoiseDensity).Within(1e-9).Percent);

            // The integrated noise is still zero at the first point
            if (points > 0)
            {
                foreach (var export in outputs)
                    Assert.That(export.Value, Is.GreaterThan(0.0));
                foreach (var export in inputs)
                    Assert.That(export.Value, Is.GreaterThan(0.0));
            }
            Assert.That(outputs[0].Value + outputs[1].Value, Is.EqualTo(state.TotalOutputNoise).Within(1e-9).Percent);
            Assert.That(inputs[0].Value + inputs[1].Value, Is.EqualTo(state.TotalInputNoise).Within(1e-9).Percent);
            points++;
        }
        Assert.That(points, Is.GreaterThan(1));
    }
}
