using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using System.Collections.Generic;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the noise behavior that is shared by all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetNoiseTests : Framework
{
    private static Component CreateMosfet(int level, string name)
    {
        Component mos = level switch
        {
            1 => new Mosfet1(name) { Model = "MM" },
            2 => new Mosfet2(name) { Model = "MM" },
            _ => new Mosfet3(name) { Model = "MM" }
        };
        mos.Connect("out", "in", "0", "0");
        mos.SetParameter("w", 10e-6);
        mos.SetParameter("l", 2e-6);
        return mos;
    }

    private static IEntity CreateModel(int level, double af)
    {
        IEntity model = level switch
        {
            1 => new Mosfet1Model("MM"),
            2 => new Mosfet2Model("MM"),
            _ => new Mosfet3Model("MM")
        };
        model.SetParameter("vto", 1.0);
        model.SetParameter("kp", 2e-5);
        model.SetParameter("tox", 20e-9);
        model.SetParameter("kf", 1e-25);
        model.SetParameter("af", af);
        return model;
    }

    private static double GetFlickerNoise(INoiseBehavior behavior) => behavior switch
    {
        SpiceSharp.Components.Mosfets.Level1.Noise n => n.Flicker.OutputNoiseDensity,
        SpiceSharp.Components.Mosfets.Level2.Noise n => n.Flicker.OutputNoiseDensity,
        SpiceSharp.Components.Mosfets.Level3.Noise n => n.Flicker.OutputNoiseDensity,
        _ => double.NaN
    };

    [Test]
    public void When_ParallelMultiplierFlickerNoise_Expect_Reference(
        [Values(1, 2, 3)] int level, [Values(1.0, 1.5)] double af)
    {
        // A transistor with a parallel multiplier has the same flicker noise as that many transistors
        // in parallel. The source is compared by itself, because the thermal noise could hide it.
        const int m = 4;
        double[] Run(int count, double multiplier)
        {
            var ckt = new Circuit(
                new VoltageSource("V1", "in", "0", 2.0)
                    .SetParameter("acmag", 1.0),
                new VoltageSource("V2", "vdd", "0", 5.0),
                new Resistor("R1", "vdd", "out", 1e3),
                CreateModel(level, af));
            for (int i = 1; i <= count; i++)
                ckt.Add(CreateMosfet(level, "M" + i).SetParameter("m", multiplier));

            var noise = new Noise("noise", "V1", "out", new DecadeSweep(10, 1e9, 2));
            noise.BiasingParameters.Gmin = 0.0; // May interfere with comparison
            var results = new List<double>();
            foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
            {
                double sum = 0.0;
                for (int i = 1; i <= count; i++)
                    sum += GetFlickerNoise(noise.EntityBehaviors["M" + i].GetValue<INoiseBehavior>());
                results.Add(sum);
            }
            return [.. results];
        }

        double[] expected = Run(m, 1.0);
        double[] actual = Run(1, m);
        Assert.That(actual, Has.Length.EqualTo(expected.Length));
        Assert.Multiple(() =>
        {
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(expected[i], Is.GreaterThan(0.0));
                Assert.That(actual[i], Is.EqualTo(expected[i]).Within(0.1).Percent);
            }
        });
    }
}
