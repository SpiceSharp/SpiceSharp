using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace SpiceSharpTest.Waveforms;

[TestFixture]
public class PulseTests
{
    [Test]
    public void When_NegativeRiseTime_Expect_Exception()
    {
        // Negative rise time
        Assert.Throws<ArgumentOutOfRangeException>(() => new Pulse(0, 1, 0, -1, 1, 2, 5).Create(null));
    }

    [Test]
    public void When_NegativeFallTime_Expect_Exception()
    {
        // Negative fall time
        Assert.Throws<ArgumentOutOfRangeException>(() => new Pulse(0, 1, 0, 1, -1, 2, 5).Create(null));
    }

    [Test]
    public void When_NegativePulseWidth_Expect_Exception()
    {
        // Negative pulse width
        Assert.Throws<ArgumentOutOfRangeException>(() => new Pulse(0, 1, 0, 1, 1, -1, 5).Create(null));
    }

    [Test]
    public void When_NegativePeriod_Expect_Exception()
    {
        // Negative period
        Assert.Throws<ArgumentOutOfRangeException>(() => new Pulse(0, 1, 0, 1, 1, 1, -1).Create(null));
    }

    [Test]
    public void When_TooSmallPeriod_Expect_Exception()
    {
        // Sum of times is higher than a period
        Assert.Throws<ArgumentOutOfRangeException>(() => new Pulse(0, 1, 0, 1, 1, 1, 2).Create(null));
    }

    [Test]
    public void When_PulseBreakpoints_Expect_Reference()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0, 1, 0.2, 0.1, 0.1, 0.4, 1.0)));

        var tran = new Transient("tran", 0.1, 1.2);
        bool riseHit = false, risenHit = false, fallHit = false, fallenHit = false;

        foreach (int _ in tran.Run(ckt))
        {
            if (Math.Abs(tran.Time - 0.2) < 1e-12)
                riseHit = true;
            if (Math.Abs(tran.Time - 0.3) < 1e-12)
                risenHit = true;
            if (Math.Abs(tran.Time - 0.7) < 1e-12)
                fallHit = true;
            if (Math.Abs(tran.Time - 0.8) < 1e-12)
                fallenHit = true;
        }

        Assert.That(riseHit);
        Assert.That(risenHit);
        Assert.That(fallHit);
        Assert.That(fallenHit);
    }

    [Test]
    public void When_ZeroPulseWidth_Expect_Reference()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0, 1, 0, 0.1, 0.1, 0.0, 1.0)));
        var tran = new Transient("tran", 0.01, 1.0);
        var vout = new RealVoltageExport(tran, "in");

        foreach (int _ in tran.Run(ckt))
        {
            if (tran.Time < 0.1)
                Assert.That(Math.Abs(vout.Value - tran.Time / 0.1 * 1.0), Is.LessThan(1e-9));
            else if (tran.Time < 0.2)
                Assert.That(Math.Abs(vout.Value - 1.0 + (tran.Time - 0.1) / 0.1 * 1.0), Is.LessThan(1e-9));
            else
                Assert.That(Math.Abs(vout.Value), Is.LessThan(1e-9));
        }
    }

    [Test]
    public void When_ZeroActive_Expect_Reference()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0, 1, 0, 0, 0, 0, 1.0)));
        var tran = new Transient("tran", 0.01, 1.0);
        var vout = new RealVoltageExport(tran, "in");

        foreach (int _ in tran.Run(ckt))
        {
            Assert.That(Math.Abs(vout.Value), Is.LessThan(1e-9));
        }
    }

    [Test]
    [TestCase(double.PositiveInfinity, double.PositiveInfinity)]
    [TestCase(100.0, double.PositiveInfinity)] // Much longer than the delay
    [TestCase(1e-6, double.PositiveInfinity)]
    [TestCase(1e-6, 2e-6)]
    public void When_PulseDelayed_Expect_BreakpointsAtEdges(double pulseWidth, double period)
    {
        const double delay = 1e-6, edge = 1e-9, stop = 10e-6;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0, 1, delay, edge, edge, pulseWidth, period)));
        var tran = new Transient("tran", 1e-7, stop);

        var times = new List<double>();
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
            times.Add(tran.Time);

        for (double start = delay; start < stop; start += period)
        {
            foreach (double expected in new[] { start, start + edge, start + edge + pulseWidth, start + 2 * edge + pulseWidth })
            {
                if (expected < stop)
                    Assert.That(times, Has.Some.EqualTo(expected).Within(1e-15), $"No timepoint at {expected}");
            }
        }
    }

    [Test]
    public void When_PulseToString_Expect_OnlyValues()
    {
        Assert.That(new Pulse(0, 1, 2, 3, 4, 5, 6).ToString(), Is.EqualTo("pulse(0 1 2 3 4 5 6)"));
    }
}
