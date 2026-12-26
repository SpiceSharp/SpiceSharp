using NUnit.Framework;
using SpiceSharp.Algebra;
using SpiceSharp.Algebra.Solve;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Algebra;

[TestFixture]
public class AutomaticSolverTests
{
    private const int _threshold = KluParameters.AutomaticThreshold;

    private static AutomaticSolver<double> CreateSolver()
        => (AutomaticSolver<double>)new BiasingParameters().CreateSolver(SolverTypes.Automatic);

    /// <summary>
    /// Creates the elements of a chain, and returns a method that loads them.
    /// </summary>
    private static Action CreateChain(ISparsePivotingSolver<double> solver, int size)
    {
        var elements = new List<(Element<double> Element, double Value)>();
        for (int i = 1; i <= size; i++)
        {
            elements.Add((solver.GetElement(new MatrixLocation(i, i)), 3.0));
            elements.Add((solver.GetElement(i), i));
            if (i > 1)
            {
                elements.Add((solver.GetElement(new MatrixLocation(i, i - 1)), -1.0));
                elements.Add((solver.GetElement(new MatrixLocation(i - 1, i)), -0.5));
            }
        }
        return () =>
        {
            solver.Reset();
            foreach (var (element, value) in elements)
                element.Value = value;
        };
    }

    private static void AssertSolvesChain(ISparsePivotingSolver<double> solver, int size)
    {
        var solution = new DenseVector<double>(size);
        solver.ForwardSubstitute(solution);
        solver.BackwardSubstitute(solution);
        for (int i = 1; i <= size; i++)
        {
            double sum = 3.0 * solution[i];
            if (i > 1)
                sum -= solution[i - 1];
            if (i < size)
                sum -= 0.5 * solution[i + 1];
            Assert.That(sum, Is.EqualTo(i).Within(1e-9), $"row {i}");
        }
    }

    [TestCase(_threshold - 1, typeof(SparseRealSolver))]
    [TestCase(_threshold, typeof(KluRealSolver))]
    public void When_Factored_Expect_SolverBySize(int size, Type expected)
    {
        var solver = CreateSolver();
        var load = CreateChain(solver, size);

        // Swapping rows and columns should survive the choice
        solver.Precondition((matrix, vector) =>
        {
            matrix.SwapRows(2, 5);
            matrix.SwapColumns(2, 5);
        });

        load();
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(size));
        Assert.That(solver.Solver, Is.TypeOf(expected));
        AssertSolvesChain(solver, size);

        // The elements from before the choice should still be used
        load();
        Assert.That(solver.Factor(), Is.True);
        AssertSolvesChain(solver, size);
    }

    [Test]
    public void When_ClearedAfterChoice_Expect_NewChoice()
    {
        var solver = CreateSolver();
        CreateChain(solver, _threshold)();
        solver.OrderAndFactor();
        Assert.That(solver.Solver, Is.TypeOf<KluRealSolver>());

        solver.Clear();
        Assert.That(solver.Size, Is.EqualTo(0));
        CreateChain(solver, 6)();
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(6));
        Assert.That(solver.Solver, Is.TypeOf<SparseRealSolver>());
        AssertSolvesChain(solver, 6);

        solver.Clear();
        CreateChain(solver, _threshold + 1)();
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(_threshold + 1));
        Assert.That(solver.Solver, Is.TypeOf<KluRealSolver>());
        AssertSolvesChain(solver, _threshold + 1);
    }

    /// <summary>
    /// A solver for a second level.
    /// </summary>
    private class BigSolver(SparseLUSolver<double> source) : KluRealSolver(source)
    {
    }

    [TestCase(9, typeof(SparseRealSolver))]
    [TestCase(10, typeof(KluRealSolver))]
    [TestCase(19, typeof(KluRealSolver))]
    [TestCase(20, typeof(BigSolver))]
    [TestCase(50, typeof(BigSolver))]
    public void When_MultipleLevels_Expect_HighestReached(int size, Type expected)
    {
        // The order of adding levels shouldn't matter
        var initial = new SparseRealSolver();
        var solver = new AutomaticSolver<double>(initial)
            .AddLevel(20, () => new BigSolver(initial))
            .AddLevel(10, () => new KluRealSolver(initial));
        var load = CreateChain(solver, size);
        for (int i = 0; i < 2; i++)
        {
            load();
            Assert.That(solver.OrderAndFactor(), Is.EqualTo(size));
            Assert.That(solver.Solver, Is.TypeOf(expected));
            AssertSolvesChain(solver, size);
        }
    }

    [Test]
    public void When_NoLevels_Expect_InitialSolver()
    {
        var initial = new KluRealSolver();
        var solver = new AutomaticSolver<double>(initial);
        CreateChain(solver, 30)();
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(30));
        Assert.That(solver.Solver, Is.SameAs(initial));
        AssertSolvesChain(solver, 30);
    }

    [Test]
    public void When_InvalidLevel_Expect_Exception()
    {
        var initial = new SparseRealSolver();
        var solver = new AutomaticSolver<double>(initial).AddLevel(10, () => new KluRealSolver(initial));
        Assert.Throws<ArgumentException>(() => solver.AddLevel(10, () => new KluRealSolver(initial)));
        Assert.Throws<ArgumentOutOfRangeException>(() => solver.AddLevel(-1, () => new KluRealSolver(initial)));
        Assert.Throws<ArgumentNullException>(() => solver.AddLevel(20, null));
        Assert.Throws<ArgumentNullException>(() => new AutomaticSolver<double>(null));
    }

    [TestCase(1, 1, typeof(SparseRealSolver))] // One less to eliminate
    [TestCase(0, 1, typeof(SparseRealSolver))] // Not supported by the KLU solver
    [TestCase(0, 0, typeof(KluRealSolver))]
    public void When_PartialSystem_Expect_SupportedSolver(int degeneracy, int reduction, Type expected)
    {
        var solver = CreateSolver();
        CreateChain(solver, _threshold)();
        solver.Degeneracy = degeneracy;
        solver.PivotSearchReduction = reduction;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(_threshold - degeneracy));
        Assert.That(solver.Solver, Is.TypeOf(expected));
    }

    [Test]
    public void When_LargePartialSystem_Expect_KluWithSameSettings()
    {
        var solver = CreateSolver();
        CreateChain(solver, _threshold + 2)();
        solver.Degeneracy = 2;
        solver.PivotSearchReduction = 2;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(_threshold));
        Assert.That(solver.Solver, Is.TypeOf<KluRealSolver>());
        Assert.That(solver.Degeneracy, Is.EqualTo(2));
        Assert.That(solver.PivotSearchReduction, Is.EqualTo(2));
    }

    [TestCase(0.25, 0.25)]
    [TestCase(5.0, 1.0)] // The KLU solver doesn't allow more than 1
    public void When_PivotThresholds_Expect_CopiedToKlu(double relative, double expected)
    {
        var parameters = new BiasingParameters { RelativePivotThreshold = relative, AbsolutePivotThreshold = 1e-10 };
        var solver = (AutomaticSolver<double>)parameters.CreateSolver();
        var load = CreateChain(solver, _threshold);
        load();

        // Parameters that are changed on the solver itself should not get lost
        solver.GetParameterSet<Markowitz<double>>().AbsolutePivotThreshold = 1e-9;
        solver.OrderAndFactor();
        var klu = (KluRealSolver)solver.Solver;
        Assert.That(klu.Parameters.RelativePivotThreshold, Is.EqualTo(expected));
        Assert.That(klu.Parameters.AbsolutePivotThreshold, Is.EqualTo(1e-9));
    }

    [Test]
    public void When_KluMatrixIsNotANumber_Expect_NotSingular([Values(1, 3)] int size)
    {
        var real = new KluRealSolver();
        var complex = new KluComplexSolver();
        for (int row = 1; row <= size; row++)
        {
            real[row] = 1.0;
            complex[row] = 1.0;
            for (int column = 1; column <= size; column++)
            {
                real[row, column] = double.NaN;
                complex[row, column] = new Complex(double.NaN, 0.0);
            }
        }

        Assert.That(real.OrderAndFactor(), Is.EqualTo(size));
        var realSolution = new DenseVector<double>(size);
        real.ForwardSubstitute(realSolution);
        real.BackwardSubstitute(realSolution);
        Assert.That(realSolution[1], Is.NaN);

        Assert.That(complex.OrderAndFactor(), Is.EqualTo(size));
        var complexSolution = new DenseVector<Complex>(size);
        complex.ForwardSubstitute(complexSolution);
        complex.BackwardSubstitute(complexSolution);
        Assert.That(complexSolution[1].Real, Is.NaN);
    }

    /// <summary>
    /// A square mesh with a diode at each node.
    /// </summary>
    private static Circuit CreateMesh(int side)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "n0_0", "0", new Pulse(0.5, 1.0, 1e-9, 1e-9, 1e-9, 5e-9, 1e-8)).SetParameter("acmag", 1.0),
            new DiodeModel("DM").SetParameter("is", 1e-14).SetParameter("cjo", 1e-12));
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                string node = $"n{x}_{y}";
                if (x > 0)
                    ckt.Add(new Resistor($"Rx{x}_{y}", $"n{x - 1}_{y}", node, 100.0 + x));
                if (y > 0)
                    ckt.Add(new Resistor($"Ry{x}_{y}", $"n{x}_{y - 1}", node, 120.0 + y));
                ckt.Add(new Diode($"D{x}_{y}", node, "0", "DM"));
            }
        }
        return ckt;
    }

    [TestCase(5, typeof(SparseRealSolver), typeof(SparseComplexSolver))]
    [TestCase(12, typeof(KluRealSolver), typeof(KluComplexSolver))]
    public void When_DefaultSimulation_Expect_SolverBySize(int side, Type expected, Type expectedComplex)
    {
        string output = $"n{side - 1}_{side - 1}";
        Complex[] Simulate(SolverTypes? type, out AC ac)
        {
            ac = new AC("ac", new DecadeSweep(1e6, 1e10, 2));
            if (type.HasValue)
            {
                ac.BiasingParameters.Solver = type.Value;
                ac.FrequencyParameters.Solver = type.Value;
            }
            var export = new ComplexVoltageExport(ac, output);
            var result = new List<Complex>();
            foreach (int _ in ac.Run(CreateMesh(side), AC.ExportSmallSignal))
                result.Add(export.Value);
            return [.. result];
        }

        var actual = Simulate(null, out var simulation);
        var solver = (AutomaticSolver<double>)simulation.GetState<IBiasingSimulationState>().Solver;
        var complexSolver = (AutomaticSolver<Complex>)simulation.GetState<IComplexSimulationState>().Solver;
        Assert.That(solver.Solver, Is.TypeOf(expected));
        Assert.That(complexSolver.Solver, Is.TypeOf(expectedComplex));

        var reference = Simulate(SolverTypes.Sparse, out _);
        Assert.That(actual.Length, Is.EqualTo(reference.Length));
        for (int i = 0; i < actual.Length; i++)
            Assert.That((actual[i] - reference[i]).Magnitude, Is.LessThan(1e-9), $"point {i}");
    }

    [Test]
    public void When_DefaultLargeTransient_Expect_SameAsSparse()
    {
        List<(double Time, double Value)> Simulate(SolverTypes type)
        {
            var tran = new Transient("tran", 1e-10, 2e-8);
            tran.BiasingParameters.Solver = type;
            var export = new RealVoltageExport(tran, "n11_11");
            var result = new List<(double, double)>();
            foreach (int _ in tran.Run(CreateMesh(12), Transient.ExportTransient))
                result.Add((tran.Time, export.Value));
            return result;
        }

        var actual = Simulate(SolverTypes.Automatic);
        var reference = Simulate(SolverTypes.Sparse);
        Assert.That(actual.Count, Is.EqualTo(reference.Count));
        for (int i = 0; i < actual.Count; i++)
        {
            Assert.That(actual[i].Time, Is.EqualTo(reference[i].Time).Within(1e-15));
            Assert.That(actual[i].Value, Is.EqualTo(reference[i].Value).Within(1e-6));
        }
    }
}
