using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.ParallelComponents;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Models;

[TestFixture]
public class SubcircuitLocalConvergenceTests : Framework
{
    /// <summary>
    /// The ways in which a local solver can be a part of the circuit.
    /// </summary>
    public enum Topologies
    {
        Plain,
        NestedInLocal,
        NestedInFlat,
        Parallel,
        ParallelDistributed,
        ParallelInLocal,
        ParallelDistributedInLocal,
    }

    /// <summary>
    /// An entity that keeps track of the biasing states that it is given.
    /// </summary>
    private class StateTracker(string name, List<IBiasingSimulationState> states) : Entity(name)
    {
        public override void CreateBehaviors(ISimulation simulation)
        {
            states.Add(simulation.GetState<IBiasingSimulationState>());
            simulation.EntityBehaviors.Add(new BehaviorContainer(Name));
        }

        public override IEntity Clone() => new StateTracker(Name, states);
    }

    /// <summary>
    /// A device without any contributions that never converges.
    /// </summary>
    private class NeverConvergent(string name) : Entity(name)
    {
        private class NeverConvergentBehavior(string name) : Behavior(name), IConvergenceBehavior
        {
            void IBiasingBehavior.Load() { }
            bool IConvergenceBehavior.IsConvergent() => false;
        }

        public override void CreateBehaviors(ISimulation simulation)
            => simulation.EntityBehaviors.Add(new BehaviorContainer(Name) { new NeverConvergentBehavior(Name) });

        public override IEntity Clone() => new NeverConvergent(Name);
    }

    /// <summary>
    /// Creates a ladder of diodes that has a lot of internal nodes, but only one pin.
    /// </summary>
    private static SubcircuitDefinition CreateLadder(params IEntity[] extra)
    {
        var entities = new Circuit(extra)
        {
            new DiodeModel("DM"),
            new Resistor("Rs", "a", "n0", 1e3)
        };
        for (int i = 1; i <= 4; i++)
        {
            entities.Add(new Diode($"D{i}", $"n{i - 1}", $"n{i}", "DM"));
            entities.Add(new Resistor($"R{i}", $"n{i}", "0", 10e3));
        }
        return new SubcircuitDefinition(entities, "a");
    }

    private static Subcircuit CreateSubcircuit(string name, SubcircuitDefinition definition, string node, bool local)
    {
        var result = new Subcircuit(name, definition, node);
        result.Parameters.LocalSolver = local;
        return result;
    }

    private static Parallel CreateParallel(bool distributed, params IEntity[] entities)
    {
        var result = new Parallel("PC1", entities);
        if (distributed)
        {
            result.Parameters.WorkDistributors.Add(typeof(IBiasingBehavior), new TPLWorkDistributor());
            result.Parameters.WorkDistributors.Add(typeof(IBiasingUpdateBehavior), new TPLWorkDistributor());
            result.Parameters.WorkDistributors.Add(typeof(IConvergenceBehavior), new TPLBooleanAndWorkDistributor());
        }
        return result;
    }

    private static IEntity CreateEntity(Topologies topology, SubcircuitDefinition ladder, bool local)
    {
        switch (topology)
        {
            case Topologies.Plain:
                return CreateSubcircuit("X1", ladder, "in", local);

            case Topologies.NestedInLocal:
            case Topologies.NestedInFlat:
                return CreateSubcircuit("X1", new SubcircuitDefinition(new Circuit(
                    new Resistor("R1", "p", "q", 100.0),
                    CreateSubcircuit("X1", ladder, "q", local)), "p"),
                    "in", local && topology == Topologies.NestedInLocal);

            case Topologies.Parallel:
            case Topologies.ParallelDistributed:
                return CreateParallel(topology == Topologies.ParallelDistributed,
                    new Resistor("R1", "in", "0", 1e3),
                    CreateSubcircuit("X1", ladder, "in", local),
                    CreateSubcircuit("X2", ladder, "in", local));

            case Topologies.ParallelInLocal:
            case Topologies.ParallelDistributedInLocal:
                return CreateSubcircuit("X1", new SubcircuitDefinition(new Circuit(
                    new Resistor("R1", "p", "q", 100.0),
                    CreateParallel(topology == Topologies.ParallelDistributedInLocal,
                        CreateSubcircuit("X1", ladder, "q", local),
                        CreateSubcircuit("X2", ladder, "q", local))), "p"),
                    "in", local);

            default:
                throw new ArgumentOutOfRangeException(nameof(topology));
        }
    }

    /// <summary>
    /// Checks that all nodes changed by less than the tolerances in the last iteration.
    /// </summary>
    private static void AssertConverged(IEnumerable<IBiasingSimulationState> states, BiasingParameters parameters)
    {
        Assert.Multiple(() =>
        {
            foreach (var state in states)
            {
                foreach (var pair in state.Map)
                {
                    double n = state.Solution[pair.Value];
                    double o = state.OldSolution[pair.Value];
                    double tol = parameters.RelativeTolerance * Math.Max(Math.Abs(n), Math.Abs(o))
                        + (pair.Key.Unit == Units.Volt ? parameters.VoltageTolerance : parameters.AbsoluteTolerance);
                    Assert.That(Math.Abs(n - o), Is.LessThanOrEqualTo(tol), pair.Key.Name);
                }
            }
        });
    }

    [Test]
    public void When_LocalSolverDC_Expect_InternalNodesConverged([Values] Topologies topology, [Values] SolverTypes type, [Values] bool neverConvergent)
    {
        // A device that isn't convergent should not avoid checking the nodes of the subcircuits after it
        var states = new List<IBiasingSimulationState>();
        var ladder = neverConvergent
            ? CreateLadder(new NeverConvergent("N1"), new StateTracker("tracker", states))
            : CreateLadder(new StateTracker("tracker", states));
        var ckt = new Circuit(new VoltageSource("V1", "in", "0", 0.0));
        if (neverConvergent)
            ckt.Add(new NeverConvergent("N1"));
        ckt.Add(CreateEntity(topology, ladder, true));

        var dc = new DC("dc", "V1", 0.0, 10.0, 0.5);
        dc.BiasingParameters.Solver = type;
        int points = 0;
        foreach (int _ in dc.Run(ckt, DC.ExportSweep))
        {
            AssertConverged(states, dc.BiasingParameters);
            points++;
        }
        Assert.That(points, Is.EqualTo(21));
        Assert.That(states, Is.Not.Empty);
    }

    [Test]
    public void When_LocalSolverTransient_Expect_InternalNodesConverged([Values] Topologies topology, [Values] SolverTypes type)
    {
        var states = new List<IBiasingSimulationState>();
        var ladder = CreateLadder(new StateTracker("tracker", states), new Capacitor("C1", "n4", "0", 1e-9));
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0.0, 10.0, 1e-6, 1e-7, 1e-7, 5e-6, 10e-6)),
            CreateEntity(topology, ladder, true));

        var tran = new Transient("tran", 1e-7, 20e-6);
        tran.BiasingParameters.Solver = type;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
            AssertConverged(states, tran.BiasingParameters);
        Assert.That(states, Is.Not.Empty);
    }

    [Test]
    public void When_InternalNodeNotConvergent_Expect_ProblemVariable([Values] Topologies topology)
    {
        // Stop after a different number of iterations, internal nodes (n0 to n4) are the last ones to converge
        var variables = new List<string>();
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 10.0),
            CreateEntity(topology, CreateLadder(), true));
        var op = new OP("op");
        op.BiasingParameters.GminSteps = 0;
        op.BiasingParameters.SourceSteps = 0;
        for (int i = 2; i < 100; i++)
        {
            op.BiasingParameters.DcMaxIterations = i;
            try
            {
                op.RunToEnd(ckt);
                break;
            }
            catch (SpiceSharpException)
            {
                variables.Add(op.ProblemVariable?.Name);
            }
        }
        Assert.That(variables, Has.Some.StartsWith("n"));
    }

    [Test]
    public void When_DeviceNotConvergent_Expect_SameIterations([Values] Topologies topology, [Values] bool local, [Values] SolverTypes type)
    {
        // Like Spice 3f5, only nodes can decide that a solution is not convergent
        int Run(bool neverConvergent)
        {
            var ckt = new Circuit(new VoltageSource("V1", "in", "0", 0.0));
            if (neverConvergent)
                ckt.Add(new NeverConvergent("N1"));
            ckt.Add(CreateEntity(topology, neverConvergent ? CreateLadder(new NeverConvergent("N1")) : CreateLadder(), local));
            var dc = new DC("dc", "V1", 0.0, 10.0, 0.5);
            dc.BiasingParameters.Solver = type;
            dc.RunToEnd(ckt);
            return dc.Statistics.Iterations;
        }
        Assert.That(Run(true), Is.EqualTo(Run(false)));
    }
}
