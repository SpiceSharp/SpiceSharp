using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.Base;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for <see cref="BiasingParameters.ForceLinear"/>.
/// </summary>
[TestFixture]
public class ForceLinearTests
{
    private static Pulse CreatePulse() => new(0.0, 1.0, 1e-7, 1e-8, 1e-8, 1e-6, 2e-6);

    private static SubcircuitDefinition CreateLowpass() => new(new Circuit(
        new Resistor("R1", "a", "b", 1e3),
        new Capacitor("C1", "b", "0", 1e-10)), "a", "b");

    private static Subcircuit CreateLocal(string name, SubcircuitDefinition definition, params string[] nodes)
    {
        var result = new Subcircuit(name, definition, nodes);
        result.Parameters.LocalSolver = true;
        return result;
    }

    private static IEnumerable<TestCaseData> Circuits
    {
        get
        {
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                new Resistor("R1", "in", "out", 1e3),
                new Capacitor("C1", "out", "0", 1e-10)))).SetArgDisplayNames("RC");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new CurrentSource("I1", "0", "in", CreatePulse()),
                new Resistor("R1", "in", "0", 50.0),
                new Inductor("L1", "in", "out", 1e-6),
                new Capacitor("C1", "out", "0", 1e-10),
                new Resistor("R2", "out", "0", 1e3)))).SetArgDisplayNames("RLC");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                new Resistor("R1", "in", "a", 10.0),
                new Inductor("L1", "a", "0", 1e-5),
                new Inductor("L2", "out", "0", 4e-5),
                new MutualInductance("K1", "L1", "L2", 0.9),
                new Resistor("R2", "out", "0", 100.0)))).SetArgDisplayNames("Mutual inductance");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                new Resistor("R1", "in", "a", 25.0),
                new LosslessTransmissionLine("T1", "a", "0", "out", "0", 50.0, 1.3e-7),
                new Resistor("R2", "out", "0", 100.0)))).SetArgDisplayNames("Transmission line");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                new VoltageDelay("D1", "a", "0", "in", "0", 1.3e-7),
                new Resistor("R1", "a", "out", 1e3),
                new Capacitor("C1", "out", "0", 1e-10)))).SetArgDisplayNames("Voltage delay");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                new Resistor("R1", "in", "a", 1e3),
                new Capacitor("C1", "a", "0", 1e-10),
                new VoltageControlledVoltageSource("E1", "b", "0", "a", "0", 2.0),
                new Resistor("R2", "b", "0", 1e3),
                new VoltageControlledCurrentSource("G1", "c", "0", "b", "0", 1e-3),
                new Resistor("R3", "c", "0", 1e3),
                new CurrentControlledCurrentSource("F1", "d", "0", "V1", 1.5),
                new Resistor("R4", "d", "0", 1e3),
                new CurrentControlledVoltageSource("H1", "e", "d", "V1", 100.0),
                new Resistor("R5", "e", "out", 1e3),
                new Capacitor("C2", "out", "c", 1e-10)))).SetArgDisplayNames("Controlled sources");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                new Subcircuit("X1", CreateLowpass(), "in", "a"),
                new Subcircuit("X2", CreateLowpass(), "a", "out")))).SetArgDisplayNames("Subcircuits");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                CreateLocal("X1", CreateLowpass(), "in", "a"),
                CreateLocal("X2", CreateLowpass(), "a", "out")))).SetArgDisplayNames("Local solvers");
            yield return new TestCaseData((Func<Circuit>)(() => new Circuit(
                new VoltageSource("V1", "in", "0", CreatePulse()),
                new Parallel("P1",
                    new Resistor("R1", "in", "out", 1e3),
                    new Capacitor("C1", "out", "0", 1e-10))))).SetArgDisplayNames("Parallel");
        }
    }

    private static TimeParameters CreateMethod(bool gear) => gear
        ? new Gear { InitialStep = 1e-8, StopTime = 4e-6 }
        : new Trapezoidal { InitialStep = 1e-8, StopTime = 4e-6 };

    private static (List<double> Times, List<double> Values) Run(Transient tran, Circuit circuit)
    {
        var times = new List<double>();
        var values = new List<double>();
        foreach (int _ in tran.Run(circuit, Transient.ExportTransient))
        {
            times.Add(tran.Time);
            values.Add(tran.GetVoltage("out"));
        }
        return (times, values);
    }

    /// <summary>
    /// Runs a transient simulation with and without iterating, and checks that the results are the same.
    /// </summary>
    private static void CompareTransient(Func<Circuit> circuit, Func<Transient> factory, double tolerance = 1e-6)
    {
        var iterated = factory();
        var reference = Run(iterated, circuit());
        var tran = factory();
        tran.BiasingParameters.ForceLinear = true;
        var actual = Run(tran, circuit());

        Assert.That(actual.Times.Count, Is.EqualTo(reference.Times.Count).And.GreaterThan(20));
        Assert.That(actual.Times, Is.EqualTo(reference.Times).Within(1e-14));
        Assert.That(actual.Values, Is.EqualTo(reference.Values).Within(tolerance));

        // The number of time points includes the operating point
        Assert.That(tran.Statistics.TransientIterations, Is.EqualTo(tran.Statistics.TimePoints - 1));
        Assert.That(iterated.Statistics.TransientIterations, Is.GreaterThanOrEqualTo(2 * (iterated.Statistics.TimePoints - 1)));
    }

    [TestCaseSource(nameof(Circuits))]
    public void When_LinearTransient_Expect_SameAsIterating(Func<Circuit> factory)
    {
        CompareTransient(factory, () => new Transient("tran", CreateMethod(false)));
        CompareTransient(factory, () => new Transient("tran", CreateMethod(true)));
    }

    [Test]
    public void When_UseIc_Expect_SameAsIterating()
    {
        CompareTransient(
            () => new Circuit(
                new Resistor("R1", "out", "0", 1e3),
                new Capacitor("C1", "out", "0", 1e-10).SetParameter("ic", 2.0)),
            () => new Transient("tran", new Trapezoidal { InitialStep = 1e-9, StopTime = 5e-7, UseIc = true }));
    }

    [Test]
    public void When_InitialConditions_Expect_SameAsIterating()
    {
        CompareTransient(
            () => new Circuit(
                new VoltageSource("V1", "in", "0", 1.0),
                new Resistor("R1", "in", "out", 1e3),
                new Capacitor("C1", "out", "0", 1e-10)),
            () =>
            {
                var tran = new Transient("tran", 1e-9, 5e-7);
                tran.TimeParameters.InitialConditions["out"] = 3.0;
                return tran;
            });
    }

    [Test]
    public void When_TransientNoise_Expect_SameAsIterating()
    {
        CompareTransient(
            () => new Circuit(
                new VoltageSource("V1", "in", "0", 0.0),
                new Resistor("R1", "in", "out", 1e6),
                new Capacitor("C1", "out", "0", 1e-15)),
            () => new NoiseTransient("noise", 1e-10, 1e-8, 1e9),
            1e-12);
    }

    [Test]
    public void When_DC_Expect_OneIterationPerPoint([Values] bool nodeset, [Values] bool local)
    {
        var divider = new SubcircuitDefinition(new Circuit(
            new Resistor("R1", "a", "x", 500.0),
            new Resistor("R2", "x", "b", 500.0)), "a", "b");
        var circuit = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0),
            local ? CreateLocal("X1", divider, "in", "out") : new Subcircuit("X1", divider, "in", "out"),
            new Resistor("R3", "out", "0", 3e3));
        var dc = new DC("dc", "V1", -5.0, 5.0, 1.0);
        dc.BiasingParameters.ForceLinear = true;
        if (nodeset)
            dc.BiasingParameters.Nodesets["out"] = 10.0;
        int points = 0;
        foreach (int _ in dc.Run(circuit, DC.ExportSweep))
        {
            double v = dc.GetCurrentSweepValue()[0];
            Assert.That(dc.GetVoltage("out"), Is.EqualTo(0.75 * v).Within(1e-9));
            Assert.That(dc.GetVoltage(new Reference("X1", "x")), Is.EqualTo(0.875 * v).Within(1e-9));
            points++;
        }
        Assert.That(points, Is.EqualTo(11));
        Assert.That(dc.Statistics.Iterations, Is.EqualTo(points));
    }

    [Test]
    public void When_NotANumber_Expect_Exception([Values] bool forceLinear, [Values] bool transient)
    {
        var circuit = new Circuit(
            new CurrentSource("I1", "0", "out", 1e-3),
            new Resistor("R1", "out", "0", 1e3));
        BiasingSimulation simulation = transient ? new Transient("tran", 1e-9, 1e-7) : new OP("op");
        simulation.BiasingParameters.ForceLinear = forceLinear;
        simulation.AfterLoad += (sender, args) =>
        {
            // The operating point of the transient simulation should still succeed
            if (transient && ((Transient)simulation).Time.Equals(0.0))
                return;
            var state = simulation.GetState<IBiasingSimulationState>();
            state.Solver.GetElement(state.Map[state["out"]]).Add(double.NaN);
        };
        Assert.That(() =>
        {
            foreach (int _ in simulation.Run(circuit)) { }
        }, transient ? Throws.TypeOf<SolutionNotANumberException>() : Throws.InstanceOf<SpiceSharpException>());
    }

    [Test]
    public void When_Default_Expect_NonlinearConverges()
    {
        static double Solve(OP op)
        {
            var circuit = new Circuit(
                new VoltageSource("V1", "in", "0", 5.0),
                new Resistor("R1", "in", "out", 1e3),
                new Diode("D1", "out", "0", "model"),
                new DiodeModel("model"));
            foreach (int _ in op.Run(circuit)) { }
            return op.GetVoltage("out");
        }
        var op = new OP("op");
        Assert.That(op.BiasingParameters.ForceLinear, Is.False);
        double v = Solve(op);
        Assert.That(v, Is.EqualTo(0.7).Within(0.1));
        Assert.That(op.Statistics.Iterations, Is.GreaterThan(2));

        // Forcing it anyway stops after one iteration
        var forced = new OP("op");
        forced.SetParameter("forcelinear", true);
        Solve(forced);
        Assert.That(forced.Statistics.Iterations, Is.EqualTo(1));
    }
}
