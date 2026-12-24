using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for the statistics and behavior updates of transient simulations.
/// </summary>
[TestFixture]
public class TransientBookkeepingTests
{
    /// <summary>
    /// An entity that keeps the voltage of a node when it is updated.
    /// </summary>
    private class UpdateTracker(string name, string node) : Entity(name)
    {
        public class Tracker(string name, IVariable<double> variable) : Behavior(name), IBiasingBehavior, IBiasingUpdateBehavior
        {
            public int Loads { get; private set; }
            public int Updates { get; private set; }
            public double Voltage { get; private set; } = double.NaN;

            void IBiasingBehavior.Load() => Loads++;

            void IBiasingUpdateBehavior.Update()
            {
                Updates++;
                Voltage = variable.Value;
            }
        }

        public override void CreateBehaviors(ISimulation simulation)
        {
            var variable = simulation.GetState<IBiasingSimulationState>().GetSharedVariable(node);
            simulation.EntityBehaviors.Add(new BehaviorContainer(Name) { new Tracker(Name, variable) });
        }

        public override IEntity Clone() => new UpdateTracker(Name, node);
    }

    private static Circuit CreateLowpass() => new(
        new VoltageSource("V1", "in", "0", new Pulse(0.0, 1.0, 0.0, 1e-6, 1e-6, 1.0, 2.0)),
        new Resistor("R1", "in", "out", 1e3),
        new Capacitor("C1", "out", "0", 1e-6));

    [Test]
    public void When_Transient_Expect_BehaviorsUpdatedWithSolution()
    {
        var circuit = CreateLowpass();
        circuit.Add(new UpdateTracker("tracker", "out"));
        var tran = new Transient("tran", 1e-5, 2e-3);

        UpdateTracker.Tracker tracker = null;
        int points = 0;
        foreach (int _ in tran.Run(circuit, Transient.ExportTransient))
        {
            tracker = tran.EntityBehaviors["tracker"].GetValue<UpdateTracker.Tracker>();
            Assert.That(tracker.Voltage, Is.EqualTo(tran.GetVoltage("out")));
            points++;
        }
        Assert.That(points, Is.GreaterThan(10));
        Assert.That(tracker.Updates, Is.EqualTo(tracker.Loads));
    }

    [Test]
    public void When_TransientFinishes_Expect_SolveTimeCountedOnce()
    {
        var tran = new Transient("tran", 1e-6, 2e-3, 1e-6);
        foreach (int _ in tran.Run(CreateLowpass())) { }

        // The total also includes the operating point
        var total = ((BiasingSimulation)tran).Statistics.SolveTime.Elapsed;
        Assert.That(tran.Statistics.TransientSolveTime, Is.GreaterThan(TimeSpan.Zero));
        Assert.That(tran.Statistics.TransientSolveTime, Is.LessThanOrEqualTo(total));
    }
}
