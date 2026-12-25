using NUnit.Framework;
using SpiceSharp.Algebra;
using SpiceSharp.Algebra.Solve;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace SpiceSharpTest.Algebra;

[TestFixture]
public class KluBenchmark : SolveFramework
{
    private static List<(int Row, int Col)> Ladder(int stages)
    {
        // A chain of RC stages: the classic sparse circuit matrix shape.
        var e = new List<(int, int)>();
        for (int i = 1; i <= stages; i++)
        {
            e.Add((i, i));
            if (i > 1) { e.Add((i, i - 1)); e.Add((i - 1, i)); }
        }
        return e;
    }

    private static List<(int Row, int Col)> Mesh(int side)
    {
        var e = new List<(int, int)>();
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int n = (y * side) + x + 1;
                e.Add((n, n));
                if (x > 0) { e.Add((n, n - 1)); e.Add((n - 1, n)); }
                if (y > 0) { e.Add((n, n - side)); e.Add((n - side, n)); }
            }
        return e;
    }

    private static (double Order, double Refactor, int Fill, int Fallbacks) Measure(
        ISparsePivotingSolver<double> solver, List<(int Row, int Col)> pattern, int size, int repeats)
    {
        var random = new Random(42);
        var elements = new List<(Element<double> E, double Base)>();
        foreach (var (r, c) in pattern)
        {
            double v = r == c ? 4.0 + random.NextDouble() : -1.0 - (random.NextDouble() * 0.5);
            elements.Add((solver.GetElement(new MatrixLocation(r, c)), v));
        }
        var rhs = new List<(Element<double> E, double Base)>();
        for (int i = 1; i <= size; i++)
            rhs.Add((solver.GetElement(i), random.NextDouble()));

        void LoadValues(double scale)
        {
            solver.Reset();
            foreach (var (e, b) in elements)
                e.Value = b * scale;
            foreach (var (e, b) in rhs)
                e.Value = b;
        }

        IVector<double> solution = new DenseVector<double>(size);

        LoadValues(1.0);
        var sw = Stopwatch.StartNew();
        if (solver.OrderAndFactor() != size)
            throw new Exception("singular");
        sw.Stop();
        double orderMs = sw.Elapsed.TotalMilliseconds;

        // Warm up
        for (int i = 0; i < 5; i++)
        {
            LoadValues(1.0 + (i * 1e-4));
            if (!solver.Factor() && solver.OrderAndFactor() != size) throw new Exception("singular in warmup");
            solver.ForwardSubstitute(solution);
            solver.BackwardSubstitute(solution);
        }

        int fallbacks = 0;
        sw.Restart();
        for (int i = 0; i < repeats; i++)
        {
            LoadValues(1.0 + (i * 1e-6));
            if (!solver.Factor())
            {
                fallbacks++;
                if (solver.OrderAndFactor() != size)
                    throw new Exception("singular");
            }
            solver.ForwardSubstitute(solution);
            solver.BackwardSubstitute(solution);
        }
        sw.Stop();

        int fill = solver is KluRealSolver klu
            ? klu.FactorNonZeroCount - klu.MatrixNonZeroCount
            : ((SparseRealSolver)solver).Fillins;
        return (orderMs, sw.Elapsed.TotalMilliseconds, fill, fallbacks);
    }

    [Test, Explicit("Timing comparison, run on demand rather than as part of the suite.")]
    public void Benchmark()
    {
        var report = new StringBuilder();
        var cases = new List<(string Name, List<(int, int)> Pattern, int Size, int Repeats)>
        {
            ("ladder-200", Ladder(200), 200, 3000),
            ("ladder-2000", Ladder(2000), 2000, 500),
            ("mesh-20x20", Mesh(20), 400, 2000),
            ("mesh-50x50", Mesh(50), 2500, 300),
        };

        // A throwaway pass so that everything is jitted before anything is timed.
        foreach (var (_, pattern, size, _) in cases)
        {
            Measure(new SparseRealSolver(), pattern, size, 200);
            Measure(new KluRealSolver(), pattern, size, 200);
        }

        foreach (var (name, pattern, size, repeats) in cases)
        {
            var s = Measure(new SparseRealSolver(), pattern, size, repeats);
            var k = Measure(new KluRealSolver(), pattern, size, repeats);
            var kn = new KluRealSolver(); kn.Parameters.Scaling = KluScaling.None;
            var k2 = Measure(kn, pattern, size, repeats);
            report.AppendLine($"{name} n={size} repeats={repeats}");
            report.AppendLine($"   sparse: order={s.Order:F2}ms  {repeats}x(factor+solve)={s.Refactor:F1}ms  fill={s.Fill} fallbacks={s.Fallbacks}");
            report.AppendLine($"   klu:    order={k.Order:F2}ms  {repeats}x(factor+solve)={k.Refactor:F1}ms  fill={k.Fill} fallbacks={k.Fallbacks}");
            report.AppendLine($"   klu-noscale: {repeats}x(factor+solve)={k2.Refactor:F1}ms");
            report.AppendLine($"   speedup={s.Refactor / k.Refactor:F2}x  noscale={s.Refactor / k2.Refactor:F2}x");
        }
        TestContext.Out.Write(report.ToString());
    }

    /// <summary>
    /// Counts the number of times that new pivots are chosen, because <see cref="KluRealSolver.Factor"/> can do this
    /// by itself for partial systems.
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
    /// Measures one iteration of a local solver, of which the last rows and columns are pins.
    /// </summary>
    /// <returns>The median time for one iteration in microseconds, and the number of rejected pivots.</returns>
    private static (double Time, int Rejections) MeasurePartial(
        ISparsePivotingSolver<double> solver, List<(int Row, int Col)> pattern, int nodes, int pins)
    {
        const int batches = 15;
        const double batchTime = 4.0;

        var random = new Random(42);
        var elements = new List<(Element<double> E, double Base)>();
        foreach (var (r, c) in pattern)
        {
            double v = r == c ? 4.0 + random.NextDouble() : -1.0 - (random.NextDouble() * 0.5);
            elements.Add((solver.GetElement(new MatrixLocation(r, c)), v));
        }

        // Every pin is connected to one node, and these are spread out over the matrix
        int size = nodes + pins;
        for (int i = 0; i < pins; i++)
        {
            int node = 1 + (pins == 1 ? 0 : (int)((long)i * (nodes - 1) / (pins - 1)));
            int pin = nodes + i + 1;
            elements.Add((solver.GetElement(new MatrixLocation(pin, node)), -1.0));
            elements.Add((solver.GetElement(new MatrixLocation(node, pin)), -1.0));
            elements.Add((solver.GetElement(new MatrixLocation(pin, pin)), 1.0));
        }
        var rhs = new List<(Element<double> E, double Base)>();
        for (int i = 1; i <= size; i++)
            rhs.Add((solver.GetElement(i), random.NextDouble()));

        // The elements that are copied to the parent solver
        var shared = new List<Element<double>>();
        for (int r = nodes + 1; r <= size; r++)
        {
            for (int c = nodes + 1; c <= size; c++)
                shared.Add(solver.GetElement(new MatrixLocation(r, c)));
        }
        solver.Degeneracy = pins;
        solver.PivotSearchReduction = pins;

        IVector<double> solution = new DenseVector<double>(size);
        int count = 0, rejections = 0;
        double sum = 0.0;
        void Iterate(bool order)
        {
            double scale = 1.0 + (count++ % 100 * 1e-6);
            solver.Reset();
            foreach (var (e, b) in elements)
                e.Value = b * scale;
            foreach (var (e, b) in rhs)
                e.Value = b;

            if (order)
            {
                if (solver.OrderAndFactor() != nodes)
                    throw new Exception("singular");
            }
            else if (!solver.Factor())
            {
                // The matrix is not loaded again, so this shouldn't happen
                throw new Exception("pivot rejected");
            }
            foreach (var e in shared)
                sum += e.Value;
            solver.ForwardSubstitute(solution);
            for (int i = nodes + 1; i <= size; i++)
                sum += solver.ComputeDegenerateContribution(i);
            for (int i = nodes + 1; i <= size; i++)
                solution[i] = 0.5;
            solver.BackwardSubstitute(solution);
        }

        // Warm up, and find out how many iterations are needed for a reliable measurement
        Iterate(true);
        int repeats = 0;
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalMilliseconds < 2 * batchTime)
        {
            Iterate(false);
            repeats++;
        }
        repeats = Math.Max(1, repeats / 2);

        var times = new double[batches];
        for (int batch = 0; batch < batches; batch++)
        {
            watch.Restart();
            for (int i = 0; i < repeats; i++)
                Iterate(false);
            times[batch] = watch.Elapsed.TotalMilliseconds * 1e3 / repeats;
        }
        if (solver is CountingKluSolver klu)
            rejections = klu.Orderings - 1;
        Assert.That(double.IsFinite(sum), Is.True);
        Array.Sort(times);
        return (times[batches / 2], rejections);
    }

    [Test, Explicit("Timing comparison, run on demand rather than as part of the suite.")]
    public void BenchmarkPartial()
    {
        var cases = new List<(string Name, List<(int, int)> Pattern, int Nodes, int[] Pins)>();
        foreach (int nodes in new[] { 1, 2, 5, 10, 20, 50, 100, 200 })
            cases.Add(($"ladder-{nodes}", Ladder(nodes), nodes, [2, 4]));
        foreach (int side in new[] { 3, 5, 10 })
            cases.Add(($"mesh-{side}x{side}", Mesh(side), side * side, [2, 4]));
        cases.Add(("ladder-2000", Ladder(2000), 2000, [2, 4, 8, 16, 32, 64, 128]));
        cases.Add(("mesh-20x20", Mesh(20), 400, [2, 4, 8, 16, 32, 64, 128]));
        cases.Add(("mesh-50x50", Mesh(50), 2500, [2, 4, 8, 16, 32, 64, 128]));

        // A throwaway pass so that everything is jitted before anything is timed
        for (int i = 0; i < 5; i++)
        {
            foreach (int side in new[] { 2, 10 })
            {
                MeasurePartial(new SparseRealSolver(), Mesh(side), side * side, 4);
                MeasurePartial(new CountingKluSolver(), Mesh(side), side * side, 4);
            }
            Thread.Sleep(200); // Optimized code is compiled in the background
        }

        var report = new StringBuilder();
        foreach (var (name, pattern, nodes, pinCounts) in cases)
        {
            foreach (int pins in pinCounts)
            {
                var sparse = MeasurePartial(new SparseRealSolver(), pattern, nodes, pins);
                var klu = MeasurePartial(new CountingKluSolver(), pattern, nodes, pins);
                report.AppendLine($"{name,-12} pins={pins,-4} sparse={sparse.Time,9:F2}us  klu={klu.Time,9:F2}us  "
                    + $"speedup={sparse.Time / klu.Time,5:F2}x  rejected pivots={klu.Rejections}");
            }
        }
        TestContext.Out.Write(report.ToString());
    }
}
