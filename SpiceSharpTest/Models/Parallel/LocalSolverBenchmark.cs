using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Algebra;
using SpiceSharp.Algebra.Solve;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.ParallelComponents;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Parallel = SpiceSharp.Components.Parallel;

namespace SpiceSharpTest.Models;

/// <summary>
/// Compares the kinds of local solvers for a big circuit that is split into a few large partitions, which are
/// solved on multiple threads.
/// </summary>
[TestFixture]
public class LocalSolverBenchmark
{
    private const int _partitions = 8;
    private const int _steps = 20;
    private const int _rounds = 3;

    /// <summary>
    /// A work distributor that uses a limited number of threads. A thread that is done with one partition
    /// continues with the next one.
    /// </summary>
    private class LimitedWorkDistributor(int threads) : IWorkDistributor, IWorkDistributor<bool>
    {
        public void Execute(IReadOnlyList<Action> methods) => Run(methods.Count, i => methods[i]());

        public bool Execute(IReadOnlyList<Func<bool>> methods)
        {
            var results = new bool[methods.Count];
            Run(methods.Count, i => results[i] = methods[i]());
            return Array.TrueForAll(results, result => result);
        }

        public R Execute<R>(IReadOnlyList<Func<R>> methods)
            => this is IWorkDistributor<R> distributor ? distributor.Execute(methods) : throw new NotSupportedException();

        private void Run(int count, Action<int> method)
        {
            int next = -1;
            void Work()
            {
                for (int i = Interlocked.Increment(ref next); i < count; i = Interlocked.Increment(ref next))
                    method(i);
            }

            // The current thread also does its part
            var tasks = new Task[Math.Min(threads, count) - 1];
            for (int i = 0; i < tasks.Length; i++)
                tasks[i] = Task.Run(Work);
            Work();
            Task.WaitAll(tasks);
        }
    }

    /// <summary>
    /// A KLU solver that counts how many times new pivots are chosen. For partial systems this can happen
    /// while calling <see cref="KluRealSolver.Factor"/>.
    /// </summary>
    private class CountingKluSolver : KluRealSolver
    {
        public int Orderings { get; private set; }

        public override int OrderAndFactor()
        {
            Orderings++;
            return base.OrderAndFactor();
        }
    }

    /// <summary>
    /// An entity that counts the rejected pivots of the solver that it is loaded in. It has to be the last entity.
    /// </summary>
    private class RejectionCounter(string name, bool local) : Entity(name)
    {
        /// <summary>
        /// A local solver doesn't tell when it chooses new pivots, so everything is repeated on a copy of it.
        /// </summary>
        private class LocalCounter : Behavior, IBiasingBehavior
        {
            private readonly RejectionCounter _parent;
            private readonly ISparsePivotingSolver<double> _solver;
            private readonly List<(ISparseMatrixElement<double> Source, Element<double> Target)> _elements = [];
            private ISparsePivotingSolver<double> _copy;
            private bool _shouldReorder;

            public LocalCounter(RejectionCounter parent, ISimulation simulation)
                : base(parent.Name)
            {
                _parent = parent;
                _solver = simulation.GetState<IBiasingSimulationState>().Solver;
            }

            void IBiasingBehavior.Load()
            {
                bool isFirst = _copy == null;
                if (isFirst)
                    CreateCopy();
                _copy.Reset();
                foreach (var (source, target) in _elements)
                    target.Value = source.Value;

                if (isFirst)
                {
                    // This is what the local solver does right after loading for the first time
                    _copy.Precondition((matrix, vector) => ModifiedNodalAnalysisHelper<double>.PreorderModifiedNodalAnalysis(
                        matrix, _copy.Size - _copy.PivotSearchReduction));
                }
                if (isFirst || _shouldReorder)
                {
                    _copy.OrderAndFactor();
                    _shouldReorder = false;
                }
                else
                {
                    int orderings = (_copy as CountingKluSolver)?.Orderings ?? 0;
                    _shouldReorder = !_copy.Factor();
                    if (_shouldReorder || ((_copy as CountingKluSolver)?.Orderings ?? 0) != orderings)
                        _parent.Rejections++;
                }
            }

            private void CreateCopy()
            {
                if (_solver is KluRealSolver klu)
                {
                    var copy = new CountingKluSolver();
                    copy.Parameters.RelativePivotThreshold = klu.Parameters.RelativePivotThreshold;
                    copy.Parameters.AbsolutePivotThreshold = klu.Parameters.AbsolutePivotThreshold;
                    _copy = copy;
                }
                else
                {
                    var sparse = (SparseRealSolver)_solver;
                    var copy = new SparseRealSolver();
                    copy.Parameters.RelativePivotThreshold = sparse.Parameters.RelativePivotThreshold;
                    copy.Parameters.AbsolutePivotThreshold = sparse.Parameters.AbsolutePivotThreshold;
                    _copy = copy;
                }

                // The pins have already been moved to the end, so use the internal order of the solver
                _solver.Precondition((matrix, vector) =>
                {
                    for (int column = 1; column <= matrix.Size; column++)
                    {
                        for (var element = matrix.GetFirstInColumn(column); element != null; element = element.Below)
                            _elements.Add((element, _copy.GetElement(new MatrixLocation(element.Row, element.Column))));
                    }
                });
                _copy.Degeneracy = _solver.Degeneracy;
                _copy.PivotSearchReduction = _solver.PivotSearchReduction;
                Assert.That(_copy.Size, Is.EqualTo(_solver.Size));
            }
        }

        /// <summary>
        /// If the simulation rejects a pivot, then it loads again without updating.
        /// </summary>
        private class GlobalCounter(RejectionCounter parent) : Behavior(parent.Name), IBiasingBehavior, IBiasingUpdateBehavior
        {
            void IBiasingBehavior.Load() => parent.Rejections++;
            void IBiasingUpdateBehavior.Update() => parent.Rejections--;
        }

        public int Rejections { get; private set; }

        public override void CreateBehaviors(ISimulation simulation)
        {
            Behavior behavior = local ? new LocalCounter(this, simulation) : new GlobalCounter(this);
            simulation.EntityBehaviors.Add(new BehaviorContainer(Name) { behavior });
        }

        public override IEntity Clone() => new RejectionCounter(Name, local);
    }

    /// <summary>
    /// Supply and clock lines with chains of CMOS inverters connected to them. Most of the time goes to the transistors, and
    /// the matrix has little fill.
    /// </summary>
    /// <remarks>
    /// The pins are the clock and both ends of the supply rail.
    /// </remarks>
    private static IEntityCollection CreateInverters(int nodes)
    {
        const int depth = 5;
        const int nodesPerCell = 2 + (2 * depth);
        int cells = nodes / nodesPerCell;

        var entities = new Circuit(
            new Mosfet1Model("NM").SetParameter("nmos", true).SetParameter("vto", 0.7).SetParameter("kp", 100e-6)
                .SetParameter("lambda", 0.1).SetParameter("tox", 1e-8).SetParameter("cgso", 1e-10).SetParameter("cgdo", 1e-10),
            new Mosfet1Model("PM").SetParameter("pmos", true).SetParameter("vto", -0.7).SetParameter("kp", 40e-6)
                .SetParameter("lambda", 0.1).SetParameter("tox", 1e-8).SetParameter("cgso", 1e-10).SetParameter("cgdo", 1e-10),
            new Resistor("Rrail", $"s{cells - 1}", "right", 0.1));
        for (int i = 0; i < cells; i++)
        {
            string supply = $"s{i}";
            entities.Add(new Resistor($"Rs{i}", i == 0 ? "left" : $"s{i - 1}", supply, 0.1));
            entities.Add(new Capacitor($"Cs{i}", supply, "0", 1e-13));
            string input = $"c{i}";
            entities.Add(new Resistor($"Rc{i}", i == 0 ? "clk" : $"c{i - 1}", input, 0.1));
            for (int k = 0; k < depth; k++)
            {
                // Some variation between the inverters
                double width = (2.0 + (((i * depth) + k) % 7 * 0.25)) * 1e-6;
                string output = $"o{i}_{k}", wire = $"w{i}_{k}";
                entities.Add(new Mosfet1($"MN{i}_{k}", output, input, "0", "0", "NM")
                    .SetParameter("w", width).SetParameter("l", 0.5e-6));
                entities.Add(new Mosfet1($"MP{i}_{k}", output, input, supply, supply, "PM")
                    .SetParameter("w", 2.5 * width).SetParameter("l", 0.5e-6));
                entities.Add(new Resistor($"Rw{i}_{k}", output, wire, 100.0));
                entities.Add(new Capacitor($"Cw{i}_{k}", wire, "0", 1e-14));
                input = wire;
            }
        }
        return entities;
    }

    /// <summary>
    /// A square mesh of resistors with a capacitor at every node and a diode at some of them. Most of the time goes to
    /// the matrix, which has a lot of fill.
    /// </summary>
    /// <remarks>
    /// The pins are the corners of the mesh.
    /// </remarks>
    private static IEntityCollection CreateMesh(int nodes)
    {
        int side = (int)Math.Round(Math.Sqrt(nodes));
        string Node(int x, int y) => (x == 0, x == side - 1, y == 0, y == side - 1) switch
        {
            (true, _, true, _) => "a",
            (true, _, _, true) => "b",
            (_, true, true, _) => "c",
            (_, true, _, true) => "d",
            _ => $"n{x}_{y}"
        };

        var entities = new Circuit(new DiodeModel("DM").SetParameter("is", 1e-14).SetParameter("cjo", 1e-13));
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                string node = Node(x, y);
                int index = (y * side) + x;
                if (x > 0)
                    entities.Add(new Resistor($"Rx{index}", Node(x - 1, y), node, 1.0 + (index % 5 * 0.1)));
                if (y > 0)
                    entities.Add(new Resistor($"Ry{index}", Node(x, y - 1), node, 1.0 + (index % 3 * 0.1)));
                entities.Add(new Capacitor($"C{index}", node, "0", 1e-13));
                if (index % 4 == 0)
                    entities.Add(new Diode($"D{index}", node, "0", "DM"));
            }
        }
        return entities;
    }

    /// <summary>
    /// Creates the complete circuit.
    /// </summary>
    /// <param name="mesh">If <c>true</c>, the partitions are meshes; otherwise, they contain inverters.</param>
    /// <param name="nodes">The number of nodes of each partition.</param>
    /// <param name="local">The kind of local solver, or <c>null</c> if the circuit has a single solver.</param>
    /// <param name="threads">The number of threads, or 0 to leave out the parallel entity.</param>
    /// <param name="counters">If not <c>null</c>, rejected pivots are counted by the entities that are added to it.</param>
    private static Circuit CreateCircuit(bool mesh, int[] nodes, SolverTypes? local, int threads, List<RejectionCounter> counters)
    {
        var subcircuits = new List<IEntity>();
        for (int i = 0; i < nodes.Length; i++)
        {
            var entities = mesh ? CreateMesh(nodes[i]) : CreateInverters(nodes[i]);
            if (local.HasValue && counters != null)
            {
                counters.Add(new RejectionCounter("counter", true));
                entities.Add(counters[^1]);
            }
            var subcircuit = mesh
                ? new Subcircuit($"X{i}", new SubcircuitDefinition(entities, "a", "b", "c", "d"), $"a{i}", $"b{i}", $"a{i + 1}", $"b{i + 1}")
                : new Subcircuit($"X{i}", new SubcircuitDefinition(entities, "clk", "left", "right"), "clk", $"a{i}", $"a{i + 1}");
            subcircuit.Parameters.LocalSolver = local.HasValue;
            if (local.HasValue)
                subcircuit.Parameters.LocalSolverType = local.Value;
            subcircuits.Add(subcircuit);
        }

        var ckt = new Circuit();
        var pulse = new Pulse(0.0, 3.3, 1e-10, 2e-10, 2e-10, 2e-10, 1e-9);
        if (mesh)
        {
            ckt.Add(new VoltageSource("V1", "in", "0", pulse));
            ckt.Add(new Resistor("R1", "in", "a0", 1.0));
            ckt.Add(new Resistor("R2", $"b{nodes.Length}", "0", 10.0));
        }
        else
        {
            ckt.Add(new VoltageSource("V1", "in", "0", pulse));
            ckt.Add(new Resistor("R1", "in", "clk", 1.0));
            ckt.Add(new VoltageSource("Vdd", "vdd", "0", 3.3));
            ckt.Add(new Resistor("R2", "vdd", "a0", 0.1));
            ckt.Add(new Resistor("R3", "vdd", $"a{nodes.Length}", 0.1));
        }

        if (threads > 0)
        {
            var parallel = new Parallel("PC1", subcircuits);
            var distributor = new LimitedWorkDistributor(threads);
            foreach (var type in new[] { typeof(IBiasingBehavior), typeof(IBiasingUpdateBehavior), typeof(IConvergenceBehavior) })
                parallel.SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(type, distributor));
            ckt.Add(parallel);
        }
        else
        {
            foreach (var subcircuit in subcircuits)
                ckt.Add(subcircuit);
        }

        if (!local.HasValue && counters != null)
        {
            counters.Add(new RejectionCounter("counter", false));
            ckt.Add(counters[^1]);
        }
        return ckt;
    }

    /// <summary>
    /// Runs a transient analysis.
    /// </summary>
    /// <returns>
    /// The time it takes to get to the first time point, the median over all other time points of the time for one
    /// iteration, the number of iterations after the first time point, and a voltage at each time point.
    /// </returns>
    private static (double Start, double Iteration, int Iterations, List<double> Values) Run(Circuit ckt, SolverTypes type)
    {
        // The timesteps are fixed, such that every solver does the same work
        const double step = 2e-11;
        var tran = new Transient("tran", new FixedTrapezoidal { Step = step, StopTime = _steps * step });
        tran.BiasingParameters.Solver = type;
        tran.BiasingParameters.Validate = false;
        tran.TimeParameters.TransientMaxIterations = 100;
        var export = new RealVoltageExport(tran, $"a{_partitions / 2}");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        var values = new List<double>();
        var times = new List<double>();
        double start = 0.0;
        int iterations = 0;
        var watch = Stopwatch.StartNew();
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            double time = watch.Elapsed.TotalMilliseconds;
            int total = tran.Statistics.TransientIterations;
            if (values.Count == 0)
                start = time;
            else
                times.Add(time / (total - iterations));
            iterations = total;
            values.Add(export.Value);
            watch.Restart();
        }
        times.Sort();
        return (start, times[times.Count / 2], iterations, values);
    }

    [Test, Explicit("Timing comparison, run on demand rather than as part of the suite.")]
    public void Benchmark([Values] bool mesh, [Values(1, 2, 4)] int imbalance)
    {
        // The first partition is bigger than the others, but the total stays the same
        const int total = 12000;
        int small = total / (_partitions - 1 + imbalance);
        int[] nodes = [.. Enumerable.Repeat(small, _partitions)];
        nodes[0] = small * imbalance;

        TestContext.Progress.WriteLine($"{(mesh ? "mesh" : "inverters")}, {_partitions} partitions, "
            + $"the first one has {nodes[0]} nodes and the others {small}");
        // A throwaway pass with small partitions so that everything is jitted before anything is timed
        int[] warmup = [.. Enumerable.Repeat(200, _partitions)];
        foreach (var type in new[] { SolverTypes.Klu, SolverTypes.Sparse })
        {
            Run(CreateCircuit(mesh, warmup, null, 0, null), type);
            Run(CreateCircuit(mesh, warmup, type, 2, null), type);
        }

        var cases = new List<(string Name, SolverTypes? Local, int Threads)>
        {
            ("one KLU solver", null, 0),
            ("one KLU, load on 8 threads", null, 8)
        };
        foreach (var type in new[] { SolverTypes.Klu, SolverTypes.Sparse })
        {
            foreach (int threads in new[] { 1, 2, 4, 8 })
                cases.Add(($"local {type}, {threads} thread(s)", type, threads));
        }

        // The speed of the computer can change over time, so go over all the cases a few times and keep the best result
        List<double> expected = null;
        var results = new (double Start, double Best, double Worst, int Iterations)[cases.Count];
        for (int round = 0; round < _rounds; round++)
        {
            for (int i = 0; i < cases.Count; i++)
            {
                var (name, local, threads) = cases[i];
                var (start, time, iterations, values) = Run(CreateCircuit(mesh, nodes, local, threads, null), SolverTypes.Klu);
                expected ??= values;
                Assert.That(values, Is.EqualTo(expected).Within(1e-2), name);
                results[i] = round == 0
                    ? (start, time, time, iterations)
                    : (Math.Min(results[i].Start, start), Math.Min(results[i].Best, time), Math.Max(results[i].Worst, time), iterations);
            }
        }
        for (int i = 0; i < cases.Count; i++)
        {
            var (start, best, worst, iterations) = results[i];
            TestContext.Progress.WriteLine($"   {cases[i].Name,-28} {best,7:F2} ms/iteration (worst {worst,7:F2})  "
                + $"{results[0].Best / best,5:F2}x  iterations={iterations}  start={start:F0} ms");
        }

        // Counting takes time, so this is done separately. The number of threads doesn't matter.
        foreach (var local in new SolverTypes?[] { null, SolverTypes.Klu, SolverTypes.Sparse })
        {
            var counters = new List<RejectionCounter>();
            Run(CreateCircuit(mesh, nodes, local, local.HasValue ? _partitions : 0, counters), SolverTypes.Klu);
            TestContext.Progress.WriteLine($"   rejected pivots, {(local.HasValue ? $"local {local}" : "one KLU solver")}: "
                + string.Join('+', counters.Select(counter => counter.Rejections)));
        }
    }
}
