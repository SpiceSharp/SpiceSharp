using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System;
using System.Numerics;

namespace SpiceSharpTest.Models;

[TestFixture]
public class MutualInductanceTests : Framework
{
    [Test]
    public void When_MutualInductanceTransient_Expect_Reference()
    {
        /*
         * Step function generator connect to a resistor-inductor in series, coupled to an inductor shunted by another resistor.
         * This linear circuit can be solved analytically. The result may deviate because of truncation errors (going to discrete
         * time points).
         */
        // Create circuit
        double r1 = 100.0;
        double r2 = 500.0;
        double l1 = 10e-3;
        double l2 = 2e-3;
        double k = 0.693;
        var ckt = new Circuit(
            new VoltageSource("V1", "IN", "0", 1.0),
            new Resistor("R1", "IN", "1", r1),
            new Inductor("L1", "1", "0", l1)
                .SetParameter("ic", 0.0),
            new Inductor("L2", "OUT", "0", l2),
            new Resistor("R2", "OUT", "0", r2),
            new MutualInductance("M1", "L1", "L2", k)
            );

        // Create simulation
        var tran = new Transient("tran", 1e-9, 1e-4, 1e-6);
        tran.TimeParameters.InitialConditions["1"] = 0;

        // Create exports
        var exports = new IExport<double>[1];
        exports[0] = new RealVoltageExport(tran, "OUT");

        // Create references
        double mut = k * Math.Sqrt(l1 * l2);
        double a = l1 * l2 - mut * mut;
        double b = r1 * l2 + r2 * l1;
        double c = r1 * r2;
        double discriminant = Math.Sqrt(b * b - 4 * a * c);
        double invtau1 = (-b + discriminant) / (2.0 * a);
        double invtau2 = (-b - discriminant) / (2.0 * a);
        double factor = mut * r2 / a / (invtau1 - invtau2);
        Func<double, double>[] references = [t => factor * (Math.Exp(t * invtau1) - Math.Exp(t * invtau2))];

        // Increase the allowed threshold
        // It should also be verfied that the error decreases if the maximum timestep is decreased
        AbsTol = 1.5e-3;

        // Run test
        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [TestCase(0.9, 1e-3)]
    [TestCase(0.9, -1e-3)]
    [TestCase(-0.5, 2e-3)]
    public void When_MutualInductanceConstantCurrent_Expect_Reference(double k, double i2)
    {
        // Nothing changes over time, so the operating point should be maintained
        var ckt = new Circuit(
            new VoltageSource("V1", "in1", "0", 1.0),
            new Resistor("R1", "in1", "out1", 1e3),
            new Inductor("L1", "out1", "0", 1e-3),
            new VoltageSource("V2", "in2", "0", i2 * 1e3),
            new Resistor("R2", "in2", "out2", 1e3),
            new Inductor("L2", "out2", "0", 4e-3),
            new MutualInductance("M1", "L1", "L2", k));

        var tran = new Transient("tran", 1e-7, 1e-5);
        IExport<double>[] exports = [
            new RealVoltageExport(tran, "out1"),
            new RealVoltageExport(tran, "out2"),
            new RealPropertyExport(tran, "L1", "i"),
            new RealPropertyExport(tran, "L2", "i")
        ];
        Func<double, double>[] references = [t => 0.0, t => 0.0, t => 1e-3, t => i2];
        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_MutualInductanceInitialConditions_Expect_Reference()
    {
        // Two identical coupled inductors that start with the same current behave
        // like two separate inductors L + M that discharge through their resistor
        double r = 1e3, l = 1e-3, k = 0.5, i0 = 1e-3;
        var ckt = new Circuit(
            new Resistor("R1", "out1", "0", r),
            new Inductor("L1", "out1", "0", l).SetParameter("ic", i0),
            new Resistor("R2", "out2", "0", r),
            new Inductor("L2", "out2", "0", l).SetParameter("ic", i0),
            new MutualInductance("M1", "L1", "L2", k));

        var tran = new Transient("tran", 1e-9, 5e-6, 1e-8);
        tran.TimeParameters.UseIc = true;
        var current1 = new RealPropertyExport(tran, "L1", "i");
        var current2 = new RealPropertyExport(tran, "L2", "i");
        double tau = l * (1 + k) / r;
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            // The solution at t = 0 is not calculated when using initial conditions
            if (tran.Time <= 0.0)
                continue;
            double expected = i0 * Math.Exp(-tran.Time / tau);
            Assert.That(current1.Value, Is.EqualTo(expected).Within(1e-3 * i0));
            Assert.That(current2.Value, Is.EqualTo(expected).Within(1e-3 * i0));
            points++;
        }
        Assert.That(points, Is.GreaterThan(0));
    }

    [Test]
    public void When_MutualInductanceSmallSignal_Expect_Reference()
    {
        // Create circuit
        double r1 = 100.0;
        double r2 = 500.0;
        double l1 = 10e-3;
        double l2 = 2e-3;
        double k = 0.693;
        var ckt = new Circuit(
            new VoltageSource("V1", "IN", "0", 0.0)
                .SetParameter("acmag", 1.0),
            new Resistor("R1", "IN", "1", r1),
            new Inductor("L1", "1", "0", l1),
            new Inductor("L2", "OUT", "0", l2),
            new Resistor("R2", "OUT", "0", r2),
            new MutualInductance("M1", "L1", "L2", k)
            );

        // Create simulation
        var ac = new AC("ac", new DecadeSweep(1, 1e8, 10));

        // Create exports
        var exports = new IExport<Complex>[1];
        exports[0] = new ComplexVoltageExport(ac, "OUT");

        // Create references
        double mut = k * Math.Sqrt(l1 * l2);
        double a = l1 * l2 - mut * mut;
        double b = r1 * l2 + r2 * l1;
        double c = r1 * r2;
        double num = mut * r2;
        Func<double, Complex>[] references = [
            f =>
            {
                var s = new Complex(0.0, 2.0 * Math.PI * f);
                var denom = (a * s + b) * s + c;
                return num * s / denom;
            }
        ];

        // Run simulation
        AnalyzeAC(ac, ckt, exports, references);
        DestroyExports(exports);
    }
}
