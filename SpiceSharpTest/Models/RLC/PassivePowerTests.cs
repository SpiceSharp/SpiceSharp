using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System;
using System.Numerics;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the power of resistors, inductors and capacitors, which should all be the
/// power that is dissipated (absorbed) by the component.
/// </summary>
[TestFixture]
public class PassivePowerTests
{
    [Test]
    public void When_SmallSignalPower_Expect_Reference()
    {
        double r = 10.0, l = 1e-3, c = 1e-6;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0).SetParameter("acmag", 1.0),
            new Resistor("R1", "in", "a", r),
            new Inductor("L1", "a", "b", l),
            new Capacitor("C1", "b", "0", c));

        var ac = new AC("ac", new DecadeSweep(1e2, 1e6, 5));
        var current = new ComplexCurrentExport(ac, "V1");
        var pr = new ComplexPropertyExport(ac, "R1", "p");
        var pl = new ComplexPropertyExport(ac, "L1", "p");
        var pc = new ComplexPropertyExport(ac, "C1", "p");

        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
        {
            // Inductors absorb reactive power, capacitors supply it, and neither dissipates real power
            double omega = 2.0 * Math.PI * ac.Frequency;
            double i2 = current.Value.Magnitude * current.Value.Magnitude;
            double tol = i2 * (r + omega * l + 1.0 / (omega * c)) * 1e-9;
            Assert.That((pr.Value - i2 * r).Magnitude, Is.LessThan(tol));
            Assert.That((pl.Value - new Complex(0.0, i2 * omega * l)).Magnitude, Is.LessThan(tol));
            Assert.That((pc.Value - new Complex(0.0, -i2 / (omega * c))).Magnitude, Is.LessThan(tol));

            // The input is 1V, so the source supplies the conjugate of the current
            var supplied = Complex.Conjugate(-current.Value);
            Assert.That((pr.Value + pl.Value + pc.Value - supplied).Magnitude, Is.LessThan(tol));
        }
    }

    [Test]
    public void When_TransientPower_Expect_SuppliedPower()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Sine(0.0, 1.0, 1e3)),
            new Resistor("R1", "in", "a", 10.0),
            new Inductor("L1", "a", "b", 1e-3),
            new Capacitor("C1", "b", "0", 1e-6));

        var tran = new Transient("tran", 1e-6, 2e-3);
        var current = new RealCurrentExport(tran, "V1");
        var pr = new RealPropertyExport(tran, "R1", "p");
        var pl = new RealPropertyExport(tran, "L1", "p");
        var pc = new RealPropertyExport(tran, "C1", "p");

        double maxInductor = 0.0, maxCapacitor = 0.0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            double i = -current.Value;
            double va = tran.GetVoltage("a"), vb = tran.GetVoltage("b");
            Assert.That(pl.Value, Is.EqualTo((va - vb) * i).Within(1e-9));
            Assert.That(pc.Value, Is.EqualTo(vb * i).Within(1e-9));

            // The components together absorb what the source supplies
            Assert.That(pr.Value + pl.Value + pc.Value, Is.EqualTo(tran.GetVoltage("in") * i).Within(1e-9));
            maxInductor = Math.Max(maxInductor, Math.Abs(pl.Value));
            maxCapacitor = Math.Max(maxCapacitor, Math.Abs(pc.Value));
        }

        // Make sure that the powers are large enough for the comparisons to mean something
        Assert.That(maxInductor, Is.GreaterThan(1e-5));
        Assert.That(maxCapacitor, Is.GreaterThan(1e-5));
    }
}
