using NUnit.Framework;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class OPTests
{
    [Test]
    public void When_OPRun_Expect_YieldFlags()
    {
        // Create the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 10.0),
            new Resistor("R1", "in", "out", 10),
            new Capacitor("C1", "out", "0", 20)
        );

        // Create the transient analysis
        var tran = new OP("op 1");

        int flags = 0;
        foreach (int flag in tran.Run(ckt, mask: -1))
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
            OP.ExportOperatingPoint));
    }

    [Test]
    public void When_VoltageExportOnlyReference_Expect_NegativeVoltage()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "a", "0", 3.0),
            new Resistor("R1", "a", "0", 1e3));

        var op = new OP("op 1");
        var export = new RealVoltageExport(op, default, "a");
        var expected = new RealVoltageExport(op, "0", "a");

        int points = 0;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            Assert.That(export.Value, Is.EqualTo(-3.0).Within(1e-9));
            Assert.That(export.Value, Is.EqualTo(expected.Value).Within(1e-12));
            points++;
        }
        Assert.That(points, Is.EqualTo(1));
    }

    [TestCase(0.0, 1e-2)]
    [TestCase(1e-12, 1e-2)]
    [TestCase(1e-9, 10.0)]
    public void When_DiagonalGminStepping_Expect_InitialConductance(double gmin, double expectedConductance)
    {
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "a", 1.0),
            new Resistor("R1", "a", "0", 1e3));

        var op = new DiagonalGminOP("op 1");
        op.BiasingParameters.Gmin = gmin;
        var export = new RealVoltageExport(op, "a");

        // Track the first solution, which should be shunted by the largest conductance
        double first = 0.0;
        op.BeforeLoad += (sender, args) =>
        {
            if (first == 0.0)
                first = export.Value;
        };

        double final = 0.0;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            final = export.Value;

        double expected = 1.0 / (1e-3 + expectedConductance);
        Assert.That(first, Is.EqualTo(expected).Within(1e-6 * expected));
        Assert.That(final, Is.EqualTo(1e3).Within(1e-6));
        Assert.That(op.Success, Is.True);
    }

    /// <summary>
    /// An operating point analysis that only uses diagonal gmin stepping.
    /// </summary>
    private class DiagonalGminOP(string name) : BiasingSimulation(name)
    {
        public bool Success { get; private set; }

        protected override IEnumerable<int> Execute(int mask)
        {
            foreach (int exportType in base.Execute(mask))
                yield return exportType;
            Success = IterateDiagonalGminStepping(BiasingParameters.DcMaxIterations, 10);
            yield return OP.ExportOperatingPoint;
        }
    }
}
