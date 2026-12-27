using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Algebra;
using SpiceSharp.Algebra.Solve;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for choosing the kind of solver that is used by the local solver of a subcircuit.
/// </summary>
[TestFixture]
public class SubcircuitLocalSolverTypeTests
{
    /// <summary>
    /// An entity that keeps the solvers that it is given.
    /// </summary>
    private class SolverTracker(string name) : Entity(name)
    {
        public ISparsePivotingSolver<double> Solver { get; private set; }
        public ISparsePivotingSolver<Complex> ComplexSolver { get; private set; }

        public override void CreateBehaviors(ISimulation simulation)
        {
            Solver = simulation.GetState<IBiasingSimulationState>().Solver;
            ComplexSolver = simulation.GetState<IComplexSimulationState>().Solver;
            simulation.EntityBehaviors.Add(new BehaviorContainer(Name));
        }

        public override IEntity Clone() => new SolverTracker(Name);
    }

    /// <summary>
    /// An entity that loads a matrix for the nodes x, y and p. The matrix changes when the iterations are
    /// not limited anymore.
    /// </summary>
    private class ChangingMatrix(string name, double[][] first, double[][] last) : Entity(name)
    {
        private class Loader : Behavior, IBiasingBehavior
        {
            private readonly ChangingMatrix _parent;
            private readonly IIterationSimulationState _iteration;
            private readonly Element<double>[][] _elements;

            public Loader(ChangingMatrix parent, ISimulation simulation)
                : base(parent.Name)
            {
                _parent = parent;
                _iteration = simulation.GetState<IIterationSimulationState>();
                var state = simulation.GetState<IBiasingSimulationState>();
                int[] indices = Array.ConvertAll(["x", "y", "p"], (string node) => state.Map[state.GetSharedVariable(node)]);
                _elements = Array.ConvertAll(indices, row =>
                    Array.ConvertAll(indices, column => state.Solver.GetElement(new MatrixLocation(row, column))));
            }

            void IBiasingBehavior.Load()
            {
                bool changed = _iteration.Mode == IterationModes.Float;
                _parent.Loads++;
                if (changed)
                    _parent.ChangedLoads++;
                var matrix = changed ? _parent.Last : _parent.First;
                for (int row = 0; row < 3; row++)
                {
                    for (int column = 0; column < 3; column++)
                        _elements[row][column].Add(matrix[row][column]);
                }
            }
        }

        public double[][] First { get; } = first;
        public double[][] Last { get; } = last;
        public int Loads { get; private set; }
        public int ChangedLoads { get; private set; }

        public override void CreateBehaviors(ISimulation simulation)
            => simulation.EntityBehaviors.Add(new BehaviorContainer(Name) { new Loader(this, simulation) });

        public override IEntity Clone() => new ChangingMatrix(Name, First, Last);
    }

    private static Subcircuit SetLocalSolver(Subcircuit subcircuit, SolverTypes? type)
    {
        subcircuit.Parameters.LocalSolver = true;
        if (type.HasValue)
            subcircuit.Parameters.LocalSolverType = type.Value;
        return subcircuit;
    }

    private static Circuit CreateTrackedCircuit(SolverTracker tracker, out Subcircuit subcircuit)
    {
        var definition = new SubcircuitDefinition(new Circuit(
            new Resistor("R1", "a", "x", 1e3),
            new Resistor("R2", "x", "b", 1e3),
            tracker),
            "a", "b");
        subcircuit = new Subcircuit("X1", definition, "in", "out");
        return new Circuit(
            new VoltageSource("V1", "in", "0", 4.0).SetParameter("acmag", 8.0),
            subcircuit,
            new Resistor("Rl", "out", "0", 2e3));
    }

    [Test]
    public void When_SolverType_Expect_UsedByLocalSolver(
        [Values] SolverTypes biasingType,
        [Values] SolverTypes frequencyType,
        [Values(null, SolverTypes.Sparse, SolverTypes.Klu)] SolverTypes? localType)
    {
        var tracker = new SolverTracker("tracker");
        var ckt = CreateTrackedCircuit(tracker, out var subcircuit);
        SetLocalSolver(subcircuit, localType);

        var ac = new AC("ac", new[] { 1.0 });
        ac.BiasingParameters.Solver = biasingType;
        ac.BiasingParameters.RelativePivotThreshold = 0.25;
        ac.BiasingParameters.AbsolutePivotThreshold = 1e-10;
        ac.FrequencyParameters.Solver = frequencyType;
        ac.FrequencyParameters.RelativePivotThreshold = 0.5;
        ac.FrequencyParameters.AbsolutePivotThreshold = 1e-9;
        var export = new ComplexVoltageExport(ac, "out");
        int points = 0;
        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
        {
            Assert.That(export.Value.Real, Is.EqualTo(4.0).Within(1e-9));
            points++;
        }
        Assert.That(points, Is.EqualTo(1));

        // The thresholds always come from the simulation
        if ((localType ?? biasingType) == SolverTypes.Klu)
        {
            Assert.That(tracker.Solver, Is.InstanceOf<KluRealSolver>());
            var parameters = ((KluRealSolver)tracker.Solver).Parameters;
            Assert.That(parameters.RelativePivotThreshold, Is.EqualTo(0.25));
            Assert.That(parameters.AbsolutePivotThreshold, Is.EqualTo(1e-10));
        }
        else
        {
            // The circuit is too small to choose the KLU solver automatically
            var solver = tracker.Solver;
            if ((localType ?? biasingType) == SolverTypes.Automatic)
                solver = ((AutomaticSolver<double>)solver).Solver;
            Assert.That(solver, Is.InstanceOf<SparseRealSolver>());
            var parameters = ((SparseRealSolver)solver).Parameters;
            Assert.That(parameters.RelativePivotThreshold, Is.EqualTo(0.25));
            Assert.That(parameters.AbsolutePivotThreshold, Is.EqualTo(1e-10));
        }

        if ((localType ?? frequencyType) == SolverTypes.Klu)
        {
            Assert.That(tracker.ComplexSolver, Is.InstanceOf<KluComplexSolver>());
            var parameters = ((KluComplexSolver)tracker.ComplexSolver).Parameters;
            Assert.That(parameters.RelativePivotThreshold, Is.EqualTo(0.5));
            Assert.That(parameters.AbsolutePivotThreshold, Is.EqualTo(1e-9));
        }
        else
        {
            // The circuit is too small to choose the KLU solver automatically
            var solver = tracker.ComplexSolver;
            if ((localType ?? frequencyType) == SolverTypes.Automatic)
                solver = ((AutomaticSolver<Complex>)solver).Solver;
            Assert.That(solver, Is.InstanceOf<SparseComplexSolver>());
            var parameters = ((SparseComplexSolver)solver).Parameters;
            Assert.That(parameters.RelativePivotThreshold, Is.EqualTo(0.5));
            Assert.That(parameters.AbsolutePivotThreshold, Is.EqualTo(1e-9));
        }
    }

    [Test]
    public void When_SolverTypeWithoutLocalSolver_Expect_ParentSolver()
    {
        var tracker = new SolverTracker("tracker");
        var ckt = CreateTrackedCircuit(tracker, out var subcircuit);
        subcircuit.SetParameter("localsolver.type", SolverTypes.Klu);
        var parentTracker = new SolverTracker("parent");
        ckt.Add(parentTracker);

        var ac = new AC("ac", new[] { 1.0 });
        ac.RunToEnd(ckt);
        Assert.That(tracker.Solver, Is.InstanceOf<AutomaticSolver<double>>());
        Assert.That(tracker.Solver, Is.SameAs(parentTracker.Solver));
        Assert.That(tracker.ComplexSolver, Is.InstanceOf<AutomaticSolver<Complex>>());
        Assert.That(tracker.ComplexSolver, Is.SameAs(parentTracker.ComplexSolver));
    }

    [Test]
    public void When_SolverTypeWithoutFrequencyParameters_Expect_SparseComplexSolver()
    {
        // A DC analysis has a complex state, but no frequency parameters
        var tracker = new SolverTracker("tracker");
        var ckt = CreateTrackedCircuit(tracker, out var subcircuit);
        SetLocalSolver(subcircuit, SolverTypes.Klu);

        var dc = new DC("dc", "V1", 1.0, 3.0, 1.0);
        dc.DCParameters.FrequencyBehaviors = true;
        var export = new RealVoltageExport(dc, "out");
        var values = new List<double>();
        foreach (int _ in dc.Run(ckt, DC.ExportSweep))
            values.Add(export.Value);
        Assert.That(values, Is.EqualTo(new[] { 0.5, 1.0, 1.5 }).Within(1e-9));
        Assert.That(tracker.Solver, Is.InstanceOf<KluRealSolver>());
        Assert.That(tracker.ComplexSolver, Is.InstanceOf<SparseComplexSolver>());
    }

    [Test]
    public void When_SolverTypeByName_Expect_Given()
    {
        var subcircuit = new Subcircuit("X1", new SubcircuitDefinition(new Circuit(), "a"), "a");
        Assert.That(subcircuit.Parameters.LocalSolverType.Given, Is.False);

        // Sparse is the default value, but it should still count as given
        subcircuit.SetParameter("localsolver.type", SolverTypes.Sparse);
        Assert.That(subcircuit.Parameters.LocalSolverType.Given, Is.True);
        Assert.That(subcircuit.Parameters.LocalSolverType.Value, Is.EqualTo(SolverTypes.Sparse));

        subcircuit.SetParameter("localsolver.type", SolverTypes.Klu);
        Assert.That(subcircuit.Parameters.LocalSolverType.Given, Is.True);
        Assert.That(subcircuit.Parameters.LocalSolverType.Value, Is.EqualTo(SolverTypes.Klu));
    }

    [Test]
    public void When_Clone_Expect_SameSolverType([Values(null, SolverTypes.Sparse, SolverTypes.Klu)] SolverTypes? type)
    {
        var subcircuit = SetLocalSolver(new Subcircuit("X1", new SubcircuitDefinition(new Circuit(), "a"), "a"), type);
        var clone = (Subcircuit)subcircuit.Clone();
        Assert.That(clone.Parameters, Is.Not.SameAs(subcircuit.Parameters));
        Assert.That(clone.Parameters.LocalSolver, Is.True);
        Assert.That(clone.Parameters.LocalSolverType.Given, Is.EqualTo(type.HasValue));
        Assert.That(clone.Parameters.LocalSolverType.Value, Is.EqualTo(type ?? default));
    }

    [Test]
    public void When_LocalPivotRejected_Expect_NoExtraLoads()
    {
        double[][] first = [[4.0, 1.0, 1.0], [1.0, 3.0, 2.0], [1.0, 1.0, 5.0]];
        double[][] last = [[1e-9, 1.0, 1.0], [1.0, 1e-9, 2.0], [1.0, 1.0, 5.0]];

        // Make sure that the pivots for the internal nodes are really rejected
        var solver = new KluRealSolver();
        void LoadInternal(double[][] matrix)
        {
            for (int row = 0; row < 2; row++)
            {
                for (int column = 0; column < 2; column++)
                    solver.GetElement(new MatrixLocation(row + 1, column + 1)).Value = matrix[row][column];
            }
        }
        LoadInternal(first);
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));
        LoadInternal(last);
        Assert.That(solver.Factor(), Is.False);

        var entity = new ChangingMatrix("M1", first, last);
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "in", 1.0),
            SetLocalSolver(new Subcircuit("X1", new SubcircuitDefinition(new Circuit(entity), "p"), "in"), SolverTypes.Klu));
        var op = new OP("op");
        op.BiasingParameters.Validate = false; // The entity doesn't tell the validation about its conductive paths
        var export = new RealVoltageExport(op, "in");
        int points = 0;
        foreach (int _ in op.Run(ckt))
        {
            // The equivalent conductance of the last matrix is 5 - 2 - 1 = 2
            Assert.That(export.Value, Is.EqualTo(0.5).Within(1e-6));
            points++;
        }
        Assert.That(points, Is.EqualTo(1));
        Assert.That(entity.ChangedLoads, Is.GreaterThan(0));
        Assert.That(entity.ChangedLoads, Is.LessThan(entity.Loads));
        Assert.That(entity.Loads, Is.EqualTo(op.Statistics.Iterations));
    }

    /// <summary>
    /// Creates an amplifier inside two levels of subcircuits.
    /// </summary>
    private static Circuit CreateNestedCircuit(bool localSolver, SolverTypes? outerType, SolverTypes? innerType)
    {
        var inner = new Subcircuit("X1", new SubcircuitDefinition(new Circuit(
            new Resistor("R1", "a", "x", 1e3),
            new Capacitor("C1", "x", "0", 1e-9),
            new DiodeModel("DM1").SetParameter("is", 1e-14),
            new Diode("D1", "x", "z", "DM1"),
            new Resistor("R2", "z", "0", 2e3),
            new VoltageControlledCurrentSource("G1", "b", "0", "z", "0", 1e-3),
            new Resistor("R3", "b", "0", 5e3)),
            "a", "b"), "a", "y");
        var outer = new Subcircuit("X1", new SubcircuitDefinition(new Circuit(
            inner,
            new VoltageSource("V1", "y", "w", 0.1),
            new Resistor("R1", "w", "z", 2e3),
            new Capacitor("C1", "z", "0", 1e-10),
            new Resistor("R2", "z", "b", 3e3)),
            "a", "b"), "in", "out");
        if (localSolver)
        {
            SetLocalSolver(inner, innerType);
            SetLocalSolver(outer, outerType);
        }
        return new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(1.0, 3.0, 1e-7, 1e-7, 1e-7, 2e-6, 5e-6)).SetParameter("acmag", 1.0),
            outer,
            new Resistor("Rl", "out", "0", 10e3));
    }

    /// <summary>
    /// Runs an operating point, transient, small-signal and noise analysis.
    /// </summary>
    private static List<double> RunAll(Circuit ckt, SolverTypes type)
    {
        var values = new List<double>();
        string[] path = ["X1", "X1", "z"];

        var op = new OP("op");
        op.BiasingParameters.Solver = type;
        op.BiasingParameters.RelativeTolerance = 1e-9;
        op.BiasingParameters.VoltageTolerance = 1e-10;
        foreach (int _ in op.Run(ckt))
        {
            values.Add(op.GetVoltage("out"));
            values.Add(new RealVoltageExport(op, path).Value);
        }

        // Fixed timesteps, so that the results can be compared directly
        var tran = new Transient("tran", new FixedTrapezoidal { Step = 5e-8, StopTime = 5e-6 });
        tran.BiasingParameters.Solver = type;
        tran.BiasingParameters.RelativeTolerance = 1e-9;
        tran.BiasingParameters.VoltageTolerance = 1e-10;
        var tranOut = new RealVoltageExport(tran, "out");
        var tranInternal = new RealVoltageExport(tran, path);
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            values.Add(tranOut.Value);
            values.Add(tranInternal.Value);
        }

        var ac = new AC("ac", new DecadeSweep(1.0, 1e9, 3));
        ac.BiasingParameters.Solver = type;
        ac.BiasingParameters.RelativeTolerance = 1e-9;
        ac.BiasingParameters.VoltageTolerance = 1e-10;
        ac.FrequencyParameters.Solver = type;
        var acOut = new ComplexVoltageExport(ac, "out");
        var acInternal = new ComplexVoltageExport(ac, path);
        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
        {
            values.AddRange([acOut.Value.Real, acOut.Value.Imaginary]);
            values.AddRange([acInternal.Value.Real, acInternal.Value.Imaginary]);
        }

        var noise = new Noise("noise", "V1", "out", new DecadeSweep(1.0, 1e9, 3));
        noise.BiasingParameters.Solver = type;
        noise.BiasingParameters.RelativeTolerance = 1e-9;
        noise.BiasingParameters.VoltageTolerance = 1e-10;
        noise.FrequencyParameters.Solver = type;
        var noiseOut = new OutputNoiseDensityExport(noise);
        foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
        {
            // Bring the noise density to the same order of magnitude as the other results
            values.Add(noiseOut.Value * 1e15);
        }
        return values;
    }

    [Test]
    public void When_MixedSolverTypes_Expect_NonLocal(
        [Values] SolverTypes simulationType,
        [Values(null, SolverTypes.Sparse, SolverTypes.Klu)] SolverTypes? outerType,
        [Values(null, SolverTypes.Sparse, SolverTypes.Klu)] SolverTypes? innerType)
    {
        var expected = RunAll(CreateNestedCircuit(false, null, null), SolverTypes.Sparse);
        var actual = RunAll(CreateNestedCircuit(true, outerType, innerType), simulationType);
        Assert.That(expected.Count, Is.GreaterThan(200));
        Assert.That(actual, Is.EqualTo(expected).Within(1e-7));
    }
}
