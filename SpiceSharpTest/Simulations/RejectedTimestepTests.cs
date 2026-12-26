using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.Mosfets;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests the voltages that semiconductors use for limiting after a timestep has been rejected.
/// </summary>
[TestFixture]
public class RejectedTimestepTests
{
    /// <summary>
    /// An entity that follows the voltages of a device, and that can stop a timepoint from converging.
    /// </summary>
    private class Observer(Func<double[]> read, double rejectAfter) : Entity("observer")
    {
        public Func<double[]> Read { get; } = read;
        public double RejectAfter { get; } = rejectAfter;

        /// <summary>The voltages of the last accepted timepoint.</summary>
        public double[] Accepted { get; set; }

        /// <summary>The voltages after the last load.</summary>
        public double[] Loaded { get; set; }

        /// <summary>The voltages of the timepoint that did not converge.</summary>
        public double[] Failed { get; set; }

        /// <summary>The voltages just before trying again after a timepoint did not converge.</summary>
        public double[] Retried { get; set; }

        /// <summary>The number of timepoints that were rejected because of the truncation error.</summary>
        public int Truncated { get; set; }

        public override void CreateBehaviors(ISimulation simulation)
        {
            var behaviors = new BehaviorContainer(Name) { new ObserverBehavior(this, simulation) };
            simulation.EntityBehaviors.Add(behaviors);
        }

        public override IEntity Clone() => new Observer(Read, RejectAfter);
    }

    private class ObserverBehavior(Observer observer, ISimulation simulation) : Behavior("observer"),
        IBiasingBehavior,
        IAcceptBehavior
    {
        private readonly IIterationSimulationState _iteration = simulation.GetState<IIterationSimulationState>();
        private readonly IIntegrationMethod _method = simulation.GetState<IIntegrationMethod>();
        private readonly IBiasingSimulationState _state = simulation.GetState<IBiasingSimulationState>();
        private bool _failing, _probed;

        /// <summary>Whether the last accepted solution has been put back.</summary>
        private bool IsRestored
        {
            get
            {
                var previous = _method.GetPreviousSolution(1);
                for (int i = 1; i <= previous.Length; i++)
                {
                    if (!_state.Solution[i].Equals(previous[i]))
                        return false;
                }
                return true;
            }
        }

        void IBiasingBehavior.Load()
        {
            observer.Loaded = observer.Read();
            if (_failing)
                _iteration.IsConvergent = false;
        }

        void IAcceptBehavior.Probe()
        {
            // Ignore the probe that rewinds the simulation
            if (observer.Accepted is null)
                return;

            if (_failing)
            {
                observer.Failed = observer.Loaded;
                observer.Retried = observer.Read();
                _failing = false;
            }
            else if (observer.Failed is null && _method.Time > observer.RejectAfter)
                _failing = true;
            else if (_probed && observer.Failed is null && !IsRestored)
            {
                // The solution was not put back in this case, so the device should not go back either
                Assert.That(observer.Read(), Is.EqualTo(observer.Loaded));
                observer.Truncated++;
            }
            _probed = true;
        }

        void IAcceptBehavior.Accept()
        {
            // Only look at the first time that a timepoint does not converge
            if (observer.Failed is null)
                observer.Accepted = observer.Read();
            _probed = false;
        }
    }

    private static IEnumerable<TestCaseData> Methods
    {
        get
        {
            foreach (string device in new[] { "diode", "bipolar", "jfet", "mos1", "mos2", "mos3" })
            {
                yield return new TestCaseData(device, new Trapezoidal());
                yield return new TestCaseData(device, new Gear());
            }
        }
    }

    [TestCaseSource(nameof(Methods))]
    public void When_TimepointDoesNotConverge_Expect_LastAcceptedVoltages(string device, SpiceMethod method)
    {
        var observer = Run(device, method, 20.5e-9);

        Assert.That(observer.Failed, Is.Not.Null);
        Assert.That(observer.Failed, Is.Not.EqualTo(observer.Accepted).Within(0.05));
        Assert.That(observer.Retried, Is.EqualTo(observer.Accepted));
    }

    [TestCaseSource(nameof(Methods))]
    public void When_TimepointIsTruncated_Expect_VoltagesOfSolution(string device, SpiceMethod method)
    {
        var observer = Run(device, method, double.PositiveInfinity);

        Assert.That(observer.Failed, Is.Null);
        Assert.That(observer.Truncated, Is.GreaterThan(0));
    }

    [Test]
    public void When_FirstTimepointDoesNotConvergeWithUic_Expect_SameStart()
    {
        // The first timepoint starts without a bias point, so trying again should do the same
        var observer = Run("diode", new Trapezoidal { UseIc = true }, 0.0);

        Assert.That(observer.Failed, Is.Not.EqualTo(new[] { 0.0 }).Within(1e-4));
        Assert.That(observer.Retried, Is.EqualTo(new[] { 0.0 }));
    }

    private static Observer Run(string device, SpiceMethod method, double rejectAfter)
    {
        method.InitialStep = 1e-9;
        method.StopTime = 100e-9;
        method.MaxStep = 5e-9;
        var tran = new Transient("tran", method);

        double[] Read()
        {
            var behaviors = tran.EntityBehaviors["X1"];
            switch (device)
            {
                case "diode":
                    return [behaviors.GetValue<SpiceSharp.Components.Diodes.Time>().Voltage];
                case "bipolar":
                    var bipolar = behaviors.GetValue<SpiceSharp.Components.Bipolars.Time>();
                    return [bipolar.VoltageBe, bipolar.VoltageBc];
                case "jfet":
                    var jfet = behaviors.GetValue<SpiceSharp.Components.JFETs.Time>();
                    return [jfet.Vgs, jfet.Vgd];
                default:
                    var mosfet = behaviors.GetValue<IMosfetBiasingBehavior>();
                    return [mosfet.Vgs, mosfet.Vds, mosfet.Vbs, mosfet.Vbd, mosfet.Von];
            }
        }

        // The device should be loaded before the observer
        var circuit = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(-1.0, 5.0, 20e-9, 1e-9, 1e-9, 50e-9, 100e-9)),
            new VoltageSource("V2", "vdd", "0", 5.0),
            new Resistor("R1", "in", "a", 1e3),
            new Resistor("R2", "vdd", "b", 1e3));
        if (device != "diode")
            circuit.Add(new Resistor("R3", "c", "0", 200.0));
        foreach (var entity in CreateDevice(device))
            circuit.Add(entity);
        var observer = new Observer(Read, rejectAfter);
        circuit.Add(observer);

        foreach (int _ in tran.Run(circuit)) { }
        return observer;
    }

    private static IEntity[] CreateDevice(string device)
    {
        Entity model, instance;
        switch (device)
        {
            case "diode":
                model = new DiodeModel("model").SetParameter("cjo", 10e-12);
                instance = new Diode("X1", "a", "0", "model");
                break;
            case "bipolar":
                model = new BipolarJunctionTransistorModel("model").SetParameter("cje", 5e-12).SetParameter("cjc", 2e-12);
                instance = new BipolarJunctionTransistor("X1", "b", "a", "c", "0", "model");
                break;
            case "jfet":
                model = new JFETModel("model").SetParameter("cgs", 5e-12).SetParameter("cgd", 5e-12);
                instance = new JFET("X1", "b", "a", "c", "model");
                break;
            case "mos1":
                model = new Mosfet1Model("model");
                instance = new Mosfet1("X1", "b", "a", "c", "0", "model");
                break;
            case "mos2":
                model = new Mosfet2Model("model");
                instance = new Mosfet2("X1", "b", "a", "c", "0", "model");
                break;
            default:
                model = new Mosfet3Model("model");
                var mosfet = new Mosfet3("X1") { Model = "model" };
                mosfet.Connect("b", "a", "c", "0");
                instance = mosfet;
                break;
        }
        if (device.StartsWith("mos"))
        {
            // The overlap capacitances are per meter of gate width
            model.SetParameter("vto", 1.0).SetParameter("kp", 2e-4).SetParameter("gamma", 0.5)
                .SetParameter("cgso", 1e-8).SetParameter("cgdo", 1e-8);
            instance.SetParameter("w", 100e-6).SetParameter("l", 1e-6);
        }
        return [model, instance];
    }
}
