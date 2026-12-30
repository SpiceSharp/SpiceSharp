using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.NoiseSources;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests that the currents reported by semiconductors are the currents through their terminals.
/// </summary>
[TestFixture]
public class ReportedCurrentTests : Framework
{
    private const string _resistances = "RD=10 RS=10";

    /// <summary>
    /// Creates a device "X1" of which each terminal is driven by a voltage source "V{terminal}".
    /// </summary>
    private static Circuit CreateCircuit(string device, bool inverted, bool capacitances, bool resistances, double m)
    {
        double sign = inverted ? -1.0 : 1.0;
        var ckt = new Circuit();

        void AddSource(string node, double offset, double amplitude, double frequency)
            => ckt.Add(new VoltageSource($"V{node}", node, "0", new Sine(sign * offset, sign * amplitude, frequency)));

        void AddDevice(Component component, Entity model, string parameters, string charges)
        {
            component.Model = "XM";
            component.SetParameter("m", m);
            ApplyParameters(model, parameters);
            if (capacitances)
                ApplyParameters(model, charges);
            ckt.Add(component);
            ckt.Add(model);
        }

        switch (device)
        {
            case "diode":
                ckt.Add(new VoltageSource("Va", "a", "0", new Sine(0.3, 0.3, 1e6)));
                AddDevice(new Diode("X1", "a", "0", "XM"), new DiodeModel("XM"),
                    "IS=1e-14 KF=1e-12 AF=1" + (resistances ? " RS=10" : ""), "CJO=1e-10 TT=1e-9");
                break;

            case "bjt":
                AddSource("c", 1.5, 1.5, 1e6);
                AddSource("b", 0.6, 0.1, 2e6);
                AddSource("e", 0.0, 0.05, 1.5e6);
                AddSource("s", -2.0, 1.0, 3e6);
                var bipolar = new BipolarJunctionTransistorModel("XM");
                bipolar.SetParameter(inverted ? "pnp" : "npn", true);
                AddDevice(new BipolarJunctionTransistor("X1", "c", "b", "e", "s", "XM"), bipolar,
                    "IS=1e-15 BF=100 VAF=50 KF=1e-12 AF=1" + (resistances ? " RB=100 RC=10 RE=1" : ""),
                    "CJE=2e-11 CJC=1e-11 XCJC=0.4 CJS=3e-11 TF=1e-9 TR=1e-9");
                break;

            case "jfet":
                AddSource("d", 1.0, 2.0, 1e6);
                AddSource("g", -0.5, 0.5, 2e6);
                AddSource("s", 0.0, 0.1, 1.5e6);
                var jfet = new JFETModel("XM");
                jfet.SetParameter(inverted ? "pjf" : "njf", true);
                AddDevice(new JFET("X1", "d", "g", "s", "XM"), jfet,
                    "VTO=-2 BETA=1e-4 KF=1e-12 AF=1 " + (resistances ? _resistances : ""), "CGS=1e-11 CGD=2e-11");
                break;

            default:
                AddSource("d", 1.0, 2.0, 1e6);
                AddSource("g", 1.5, 1.0, 2e6);
                AddSource("s", 0.0, 0.1, 1.5e6);
                AddSource("b", -3.0, 0.5, 3e6);
                Component mosfet = device switch
                {
                    "mos1" => new Mosfet1("X1"),
                    "mos2" => new Mosfet2("X1"),
                    _ => new Mosfet3("X1"),
                };
                Entity model = device switch
                {
                    "mos1" => new Mosfet1Model("XM"),
                    "mos2" => new Mosfet2Model("XM"),
                    _ => new Mosfet3Model("XM"),
                };
                mosfet.Connect("d", "g", "s", "b");
                mosfet.SetParameter("w", 100e-6);
                mosfet.SetParameter("l", 10e-6);
                model.SetParameter(inverted ? "pmos" : "nmos", true);
                AddDevice(mosfet, model, $"VTO={(inverted ? "-0.7" : "0.7")} KP=1e-5 TOX=1e-7 KF=1e-28 AF=1 " +
                    (resistances ? _resistances : ""), "CBD=1e-11 CBS=1e-11 CGDO=1e-7 CGSO=1e-7 CGBO=1e-8");
                break;
        }
        return ckt;
    }

    /// <summary>
    /// Gets the reported currents of a device, and the terminal through which each of them flows.
    /// </summary>
    private static (string Property, string Terminal)[] GetCurrents(string device) => device switch
    {
        "diode" => [("id", "a")],
        "bjt" => [("ic", "c"), ("ib", "b")],
        "jfet" => [("id", "d"), ("ig", "g")],
        _ => [("id", "d")],
    };

    private static void SetTolerances(BiasingSimulation simulation)
    {
        simulation.BiasingParameters.RelativeTolerance = 1e-8;
        simulation.BiasingParameters.VoltageTolerance = 1e-10;
    }

    /// <summary>
    /// Compares the reported currents with the currents through the voltage sources.
    /// </summary>
    private static void CompareWithSources(BiasingSimulation simulation, IEnumerable<int> run, string device, double sign)
    {
        var currents = GetCurrents(device);
        var points = new List<(double Reported, double Terminal)[]>();
        foreach (int _ in run)
        {
            points.Add(Array.ConvertAll(currents, c => (
                sign * simulation.EntityBehaviors["X1"].GetProperty<double>(c.Property),
                -simulation.EntityBehaviors[$"V{c.Terminal}"].GetProperty<double>("i"))));
        }

        Assert.That(points, Is.Not.Empty);
        for (int i = 0; i < currents.Length; i++)
        {
            double max = 0.0;
            foreach (var point in points)
                max = Math.Max(max, Math.Abs(point[i].Terminal));
            Assert.That(max, Is.GreaterThan(1e-14), currents[i].Property);
            foreach (var point in points)
                Assert.That(point[i].Reported, Is.EqualTo(point[i].Terminal).Within(1e-5 * max + 1e-14), currents[i].Property);
        }
    }

    [Test]
    public void When_Transient_Expect_TerminalCurrents(
        [Values("diode", "bjt", "jfet", "mos1", "mos2", "mos3")] string device,
        [Values] bool inverted, [Values] bool resistances, [Values(1.0, 3.0)] double m)
    {
        if (device == "diode" && inverted)
            Assert.Ignore("A diode does not have a polarity.");

        var ckt = CreateCircuit(device, inverted, true, resistances, m);
        var tran = new Transient("tran", 1e-9, 1e-6, 5e-9);
        SetTolerances(tran);
        CompareWithSources(tran, tran.Run(ckt, Transient.ExportTransient), device, inverted ? -1.0 : 1.0);

        // The capacitive current of the last timepoint should not end up in the operating point of a rerun
        CompareWithSources(tran, tran.Rerun(Transient.ExportTransient), device, inverted ? -1.0 : 1.0);
    }

    [Test]
    public void When_OperatingPoint_Expect_TerminalCurrents(
        [Values("diode", "bjt", "jfet", "mos1", "mos2", "mos3")] string device, [Values] bool inverted)
    {
        if (device == "diode" && inverted)
            Assert.Ignore("A diode does not have a polarity.");

        var op = new OP("op");
        SetTolerances(op);
        CompareWithSources(op, op.Run(CreateCircuit(device, inverted, true, true, 1.0), OP.ExportOperatingPoint),
            device, inverted ? -1.0 : 1.0);
    }

    [Test]
    public void When_BipolarTransient_Expect_TerminalPower([Values] bool inverted, [Values(1.0, 3.0)] double m)
    {
        // All of the terminals are driven by voltage sources, so together they deliver the power
        var ckt = CreateCircuit("bjt", inverted, true, true, m);
        var tran = new Transient("tran", 1e-9, 1e-6, 5e-9);
        SetTolerances(tran);
        double max = 0.0;
        var points = new List<(double Actual, double Expected)>();
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            double expected = 0.0;
            foreach (string terminal in new[] { "c", "b", "e", "s" })
            {
                var source = tran.EntityBehaviors[$"V{terminal}"];
                expected -= source.GetProperty<double>("v") * source.GetProperty<double>("i");
            }
            max = Math.Max(max, Math.Abs(expected));
            points.Add((tran.EntityBehaviors["X1"].GetProperty<double>("p"), expected));
        }
        Assert.That(points, Is.Not.Empty);
        foreach (var (actual, expected) in points)
            Assert.That(actual, Is.EqualTo(expected).Within(1e-5 * max));
    }

    [Test]
    public void When_TransientNoise_Expect_NoNoiseOfCapacitiveCurrents(
        [Values("diode", "bjt", "jfet", "mos1", "mos2", "mos3")] string device)
    {
        // The terminal voltages are fixed, so the capacitances do not change the conduction currents
        List<double> Simulate(bool capacitances)
        {
            var tran = new NoiseTransient("tran", new FixedEuler { Step = 5e-9, StopTime = 1e-6 });
            tran.NoiseParameters.MaximumNoiseFrequency = 1e7;
            SetTolerances(tran);
            var result = new List<double>();
            foreach (int _ in tran.Run(CreateCircuit(device, false, capacitances, false, 1.0), Transient.ExportTransient))
            {
                var behavior = tran.EntityBehaviors["X1"].GetValue<ITimeNoiseBehavior>();
                result.Add(behavior.GetProperty<ITimeNoiseSource>("flicker").NoiseDensity);
            }
            return result;
        }

        var expected = Simulate(false);
        var actual = Simulate(true);
        Assert.That(expected, Is.Not.Empty);
        Assert.That(actual, Has.Count.EqualTo(expected.Count));
        double max = 0.0;
        foreach (double density in expected)
            max = Math.Max(max, density);
        Assert.That(max, Is.GreaterThan(0.0));
        for (int i = 0; i < expected.Count; i++)
            Assert.That(actual[i], Is.EqualTo(expected[i]).Within(1e-5 * max));
    }
}
