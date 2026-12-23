using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests that integration methods start from a clean state when a transient simulation is rerun.
/// </summary>
[TestFixture]
public class TransientRerunTests
{
    /// <summary>
    /// A trapezoidal method that exposes the number of states that can truncate the timestep.
    /// </summary>
    private class CountingTrapezoidal : Trapezoidal
    {
        private CountingInstance _instance;

        public int Count => _instance.Count;

        public override IIntegrationMethod Create(IBiasingSimulationState state)
            => _instance = new CountingInstance(this, state);

        private class CountingInstance(Trapezoidal parameters, IBiasingSimulationState state) : Instance(parameters, state)
        {
            public int Count => TruncatableStates.Count;
        }
    }

    /// <summary>
    /// A Gear method that exposes the number of states that can truncate the timestep.
    /// </summary>
    private class CountingGear : Gear
    {
        private CountingInstance _instance;

        public int Count => _instance.Count;

        public override IIntegrationMethod Create(IBiasingSimulationState state)
            => _instance = new CountingInstance(this, state);

        private class CountingInstance(Gear parameters, IBiasingSimulationState state) : Instance(parameters, state)
        {
            public int Count => TruncatableStates.Count;
        }
    }

    private static IEnumerable<TestCaseData> Methods
    {
        get
        {
            yield return new TestCaseData(new FixedEuler { Step = 1e-4, StopTime = 2e-3 }).SetArgDisplayNames("FixedEuler");
            yield return new TestCaseData(new FixedTrapezoidal { Step = 1e-4, StopTime = 2e-3 }).SetArgDisplayNames("FixedTrapezoidal");
            yield return new TestCaseData(new Trapezoidal { InitialStep = 1e-5, StopTime = 2e-3, TruncateNodes = true }).SetArgDisplayNames("Trapezoidal");
            yield return new TestCaseData(new Gear { InitialStep = 1e-5, StopTime = 2e-3, TruncateNodes = true }).SetArgDisplayNames("Gear");
        }
    }

    private static Circuit CreateLowpass() => new(
        new VoltageSource("V1", "in", "0", new Pulse(0.0, 1.0, 0.0, 1e-6, 1e-6, 1.0, 2.0)),
        new Resistor("R1", "in", "out", 1e3),
        new Capacitor("C1", "out", "0", 1e-6));

    [TestCaseSource(nameof(Methods))]
    public void When_Rerun_Expect_SameTimepoints(TimeParameters method)
    {
        var tran = new Transient("tran", method);
        (double, double)[] Export(IEnumerable<int> run) => run.Select(_ => (tran.Time, tran.GetVoltage("out"))).ToArray();

        var first = Export(tran.Run(CreateLowpass(), Transient.ExportTransient));
        Assert.That(first.Length, Is.GreaterThan(10));
        Assert.That(Export(tran.Rerun(Transient.ExportTransient)), Is.EqualTo(first));
    }

    [Test]
    public void When_TrapezoidalRerun_Expect_SingleNodeTruncation()
    {
        var method = new CountingTrapezoidal { InitialStep = 1e-5, StopTime = 1e-4, TruncateNodes = true };
        CheckNodeTruncation(method, () => method.Count);
    }

    [Test]
    public void When_GearRerun_Expect_SingleNodeTruncation()
    {
        var method = new CountingGear { InitialStep = 1e-5, StopTime = 1e-4, TruncateNodes = true };
        CheckNodeTruncation(method, () => method.Count);
    }

    private static void CheckNodeTruncation(SpiceMethod method, Func<int> count)
    {
        var tran = new Transient("tran", method);
        foreach (int _ in tran.Run(CreateLowpass())) { }
        int expected = count();
        foreach (int _ in tran.Rerun()) { }
        Assert.That(count(), Is.EqualTo(expected));

        // Changes to the parameter also apply to a rerun
        method.TruncateNodes = false;
        foreach (int _ in tran.Rerun()) { }
        Assert.That(count(), Is.EqualTo(expected - 1));
    }
}
