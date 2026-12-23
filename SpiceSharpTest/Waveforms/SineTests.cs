using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharpTest.Waveforms;

[TestFixture]
public class SineTests
{
    [Test]
    public void When_NegativeFrequency_Expect_Exception()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Sine(0, 1, -1).Create(null));
    }

    [Test]
    [TestCase(0.0, 0.0)]
    [TestCase(90.0, 0.0)]
    [TestCase(-30.0, 0.0)]
    [TestCase(90.0, 1e6)] // The damping only starts after the delay
    public void When_SineDelayed_Expect_StartingValueUntilDelay(double phase, double theta)
    {
        const double offset = 0.5, amplitude = 2.0, frequency = 1e6, delay = 1e-6;
        var sine = new Sine(offset, amplitude, frequency, delay, theta, phase);
        var ckt = new Circuit(new VoltageSource("V1", "in", "0", sine));
        var tran = new Transient("tran", 1e-8, 3e-6, 1e-8);
        var export = new RealVoltageExport(tran, "in");

        // The value before any probing
        double start = offset + amplitude * Math.Sin(phase * Math.PI / 180.0);
        Assert.That(sine.Create(null).Value, Is.EqualTo(start).Within(1e-12));

        int before = 0, after = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            double time = tran.Time - delay;
            if (time <= 0.0)
            {
                before++;
                Assert.That(export.Value, Is.EqualTo(start).Within(1e-9));
            }
            else
            {
                after++;
                double expected = offset + amplitude * Math.Exp(-time * theta)
                    * Math.Sin(2.0 * Math.PI * frequency * time + phase * Math.PI / 180.0);
                Assert.That(export.Value, Is.EqualTo(expected).Within(1e-9));
            }
        }
        Assert.That(before, Is.GreaterThan(1));
        Assert.That(after, Is.GreaterThan(1));
    }
}
