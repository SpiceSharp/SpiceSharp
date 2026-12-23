using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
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

    private static Circuit CreateInitialConditionCircuit(string type)
    {
        var lowpass = new IEntity[]
        {
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "out", 1e3)
        };
        switch (type)
        {
            case "Capacitor":
                return new Circuit(lowpass) { new Capacitor("C1", "out", "0", 1e-6).SetParameter("ic", 0.0) };

            case "CapacitorWithoutIc":
                return new Circuit(lowpass) { new Capacitor("C1", "out", "0", 1e-6) };

            case "Inductor":
                return new Circuit(lowpass) { new Inductor("L1", "out", "0", 1.0) };

            case "Diode":
                var diodeModel = new DiodeModel("DM");
                diodeModel.SetParameter("cjo", 1e-7);
                return new Circuit(lowpass) { diodeModel, new Diode("D1", "out", "0", "DM") };

            case "Mosfet":
                var mosfetModel = new Mosfet1Model("MM");
                mosfetModel.SetParameter("vto", 0.5);
                mosfetModel.SetParameter("kp", 1e-3);
                mosfetModel.SetParameter("cgso", 1e-3);
                mosfetModel.SetParameter("cgdo", 1e-3);
                return new Circuit(lowpass)
                {
                    mosfetModel,
                    new Mosfet1("M1", "out", "out", "0", "0", "MM"),
                    new Capacitor("C1", "out", "0", 1e-6)
                };

            case "JFET":
                var jfetModel = new JFETModel("JM");
                jfetModel.SetParameter("cgs", 1e-7);
                jfetModel.SetParameter("cgd", 1e-7);
                return new Circuit(lowpass)
                {
                    jfetModel,
                    new JFET("J1", "out", "0", "0", "JM"),
                    new Capacitor("C1", "out", "0", 1e-6)
                };

            case "BJT":
                var bjtModel = new BipolarJunctionTransistorModel("QM");
                bjtModel.SetParameter("cje", 1e-7);
                bjtModel.SetParameter("cjc", 1e-7);
                return new Circuit(lowpass)
                {
                    bjtModel,
                    new BipolarJunctionTransistor("Q1", "out", "out", "0", "0", "QM")
                };

            case "Switch":
                // The final voltage is inside the hysteresis, so the state depends on the previous one
                var switchModel = new VoltageSwitchModel("SM");
                switchModel.SetParameter("vt", 0.5);
                switchModel.SetParameter("vh", 0.2);
                switchModel.SetParameter("ron", 1e3);
                switchModel.SetParameter("roff", 1e9);
                return new Circuit(lowpass)
                {
                    switchModel,
                    new VoltageSwitch("S1", "out", "0", "out", "0", "SM"),
                    new Capacitor("C1", "out", "0", 1e-6)
                };

            default:
                // The capacitor is on a node that is only solved inside the subcircuit
                var subckt = new SubcircuitDefinition(new Circuit(
                    new Resistor("R1", "a", "x", 1e3),
                    new Capacitor("C1", "x", "0", 1e-6),
                    new Resistor("R2", "x", "b", 1e3)), "a", "b");
                var instance = new Subcircuit("X1", subckt, "in", "out");
                instance.Parameters.LocalSolver = type == "LocalSolver";
                return new Circuit(
                    new VoltageSource("V1", "in", "0", 1.0),
                    instance,
                    new Resistor("RL", "out", "0", 1e6));
        }
    }

    [Test]
    public void When_RerunWithUseIc_Expect_SameTimepoints(
        [Values("Capacitor", "CapacitorWithoutIc", "Inductor", "Diode", "Mosfet", "JFET", "BJT", "Switch", "Subcircuit", "LocalSolver")] string circuit,
        [Values("FixedEuler", "FixedTrapezoidal", "Trapezoidal", "Gear")] string method)
    {
        TimeParameters parameters = method switch
        {
            "FixedEuler" => new FixedEuler { Step = 1e-4, StopTime = 2e-3 },
            "FixedTrapezoidal" => new FixedTrapezoidal { Step = 1e-4, StopTime = 2e-3 },
            "Trapezoidal" => new Trapezoidal { InitialStep = 1e-5, StopTime = 2e-3, TruncateNodes = true },
            _ => new Gear { InitialStep = 1e-5, StopTime = 2e-3, TruncateNodes = true }
        };
        parameters.UseIc = true;
        var tran = new Transient("tran", parameters);
        (double Time, double Voltage)[] Export(IEnumerable<int> run) => run.Select(_ => (tran.Time, tran.GetVoltage("out"))).ToArray();

        var first = Export(tran.Run(CreateInitialConditionCircuit(circuit), Transient.ExportTransient));
        Assert.That(first.Length, Is.GreaterThan(10));
        Assert.That(first[0].Voltage, Is.EqualTo(0.0));

        var second = Export(tran.Rerun(Transient.ExportTransient));
        Assert.That(second.Length, Is.EqualTo(first.Length));
        for (int i = 0; i < first.Length; i++)
        {
            Assert.That(second[i].Time, Is.EqualTo(first[i].Time).Within(1e-9));
            Assert.That(second[i].Voltage, Is.EqualTo(first[i].Voltage).Within(1e-6));
        }
    }

    [TestCase("Diode", "D1", "id")]
    [TestCase("Mosfet", "M1", "id")]
    [TestCase("JFET", "J1", "vgd")]
    [TestCase("BJT", "Q1", "vbe")]
    [TestCase("Switch", "S1", "state")]
    public void When_RerunWithUseIc_Expect_SameInitialBias(string circuit, string name, string property)
    {
        var tran = new Transient("tran", new Trapezoidal { InitialStep = 1e-5, StopTime = 2e-3, UseIc = true });
        double GetValue() => property == "state" ?
            (tran.EntityBehaviors[name].GetProperty<bool>(property) ? 1.0 : 0.0) :
            tran.EntityBehaviors[name].GetProperty<double>(property);
        double[] Export(IEnumerable<int> run) => run.Select(_ => GetValue()).ToArray();

        var first = Export(tran.Run(CreateInitialConditionCircuit(circuit), Transient.ExportTransient));
        Assert.That(first[^1], Is.Not.EqualTo(first[0]));
        Assert.That(Export(tran.Rerun(Transient.ExportTransient))[0], Is.EqualTo(first[0]));
    }

    [Test]
    public void When_RerunWithNodeInitialCondition_Expect_SameTimepoints()
    {
        var parameters = new Trapezoidal { InitialStep = 1e-5, StopTime = 2e-3, UseIc = true };
        parameters.InitialConditions["out"] = 0.25;
        var tran = new Transient("tran", parameters);
        (double Time, double Voltage)[] Export(IEnumerable<int> run) => run.Select(_ => (tran.Time, tran.GetVoltage("out"))).ToArray();

        var first = Export(tran.Run(CreateInitialConditionCircuit("CapacitorWithoutIc"), Transient.ExportTransient));
        Assert.That(first[0].Voltage, Is.EqualTo(0.25));
        Assert.That(Export(tran.Rerun(Transient.ExportTransient)), Is.EqualTo(first));
    }
}
