using NUnit.Framework;
using SpiceSharp.Algebra;
using SpiceSharp.Algebra.Solve;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Algebra;

/// <summary>
/// Tests the KLU solvers for systems of which the last rows and columns are not eliminated.
/// </summary>
[TestFixture(typeof(double))]
[TestFixture(typeof(Complex))]
public class KluPartialSolverTests<T> where T : struct, INumberBase<T>
{
    /// <summary>
    /// Counts the number of times that new pivots are chosen.
    /// </summary>
    private interface ICountingSolver
    {
        public int Orderings { get; }
    }

    private class CountingRealSolver : KluRealSolver, ICountingSolver
    {
        public int Orderings { get; private set; }

        public override int OrderAndFactor()
        {
            Orderings++;
            return base.OrderAndFactor();
        }
    }

    private class CountingComplexSolver : KluComplexSolver, ICountingSolver
    {
        public int Orderings { get; private set; }

        public override int OrderAndFactor()
        {
            Orderings++;
            return base.OrderAndFactor();
        }
    }

    private static KluSolver<T> CreateSolver()
        => (KluSolver<T>)(object)(typeof(T) == typeof(Complex) ? new CountingComplexSolver() : new CountingRealSolver());

    private static int Orderings(KluSolver<T> solver) => ((ICountingSolver)solver).Orderings;

    private static T Value(double real, double imaginary = 0.0)
        => typeof(T) == typeof(Complex) ? (T)(object)new Complex(real, imaginary) : (T)(object)real;

    private static double Magnitude(T value) => double.CreateChecked(T.Abs(value));

    private static T[][] Convert(double[][] matrix)
        => Array.ConvertAll(matrix, row => Array.ConvertAll(row, value => Value(value, value * 0.5)));

    /// <summary>
    /// Loads the matrix the way a simulation does, by clearing all the values first.
    /// </summary>
    private static void Load(KluSolver<T> solver, T[][] matrix)
    {
        solver.Reset();
        for (int r = 0; r < matrix.Length; r++)
        {
            for (int c = 0; c < matrix.Length; c++)
            {
                if (matrix[r][c] != T.Zero)
                    solver.GetElement(new MatrixLocation(r + 1, c + 1)).Value = matrix[r][c];
            }
        }
    }

    private static T GetValue(KluSolver<T> solver, int row, int column)
        => solver.FindElement(new MatrixLocation(row, column))?.Value ?? T.Zero;

    /// <summary>
    /// Eliminates the first rows and columns of a dense matrix, only using these for pivots.
    /// </summary>
    /// <returns>The smallest pivot.</returns>
    private static double Eliminate(T[][] matrix, int order)
    {
        double smallest = double.PositiveInfinity;
        for (int k = 0; k < order; k++)
        {
            int pivot = k;
            for (int r = k + 1; r < order; r++)
            {
                if (Magnitude(matrix[r][k]) > Magnitude(matrix[pivot][k]))
                    pivot = r;
            }
            (matrix[k], matrix[pivot]) = (matrix[pivot], matrix[k]);
            smallest = Math.Min(smallest, Magnitude(matrix[k][k]));
            if (smallest == 0.0)
                return smallest;
            for (int r = k + 1; r < matrix.Length; r++)
            {
                T factor = matrix[r][k] / matrix[k][k];
                for (int c = k; c < matrix.Length; c++)
                    matrix[r][c] -= factor * matrix[k][c];
            }
        }
        return smallest;
    }

    /// <summary>
    /// Copies a matrix in the order that is used by the solver.
    /// </summary>
    private static T[][] Reorder(KluSolver<T> solver, T[][] matrix)
    {
        var result = new T[matrix.Length][];
        for (int r = 0; r < matrix.Length; r++)
        {
            result[r] = new T[matrix.Length];
            for (int c = 0; c < matrix.Length; c++)
            {
                var location = solver.InternalToExternal(new MatrixLocation(r + 1, c + 1));
                result[r][c] = matrix[location.Row - 1][location.Column - 1];
            }
        }
        return result;
    }

    /// <summary>
    /// Checks what is left in the rows and columns that are not eliminated.
    /// </summary>
    private static void AssertRemainder(KluSolver<T> solver, T[][] matrix, string message = null, double tolerance = 1e-9)
    {
        int size = matrix.Length;
        int order = size - solver.Degeneracy;
        var expected = Reorder(solver, matrix);
        Eliminate(expected, order);
        for (int r = order; r < size; r++)
        {
            for (int c = order; c < size; c++)
            {
                var location = solver.InternalToExternal(new MatrixLocation(r + 1, c + 1));
                T actual = GetValue(solver, location.Row, location.Column);
                Assert.That(Magnitude(actual - expected[r][c]), Is.LessThan(tolerance * (1.0 + Magnitude(expected[r][c]))),
                    $"{message} row {r + 1}, column {c + 1}: {actual} instead of {expected[r][c]}");
            }
        }
    }

    private static void LoadRightHandSide(KluSolver<T> solver, T[] rhs)
    {
        for (int i = 0; i < rhs.Length; i++)
        {
            // Not every equation has an element
            if (rhs[i] != T.Zero || solver.FindElement(i + 1) != null)
                solver.GetElement(i + 1).Value = rhs[i];
        }
    }

    /// <summary>
    /// Checks the contributions and the solution in both directions for a factored system. The
    /// right-hand side and the unknowns that are not solved are random.
    /// </summary>
    private static void AssertSolutions(KluSolver<T> solver, T[][] matrix, string message = null)
    {
        // The factors should be reusable, and one direction should not affect the other
        var random = new Random(1234);
        foreach (bool transposed in new[] { false, true, true, false })
        {
            var rhs = new T[matrix.Length];
            var given = new T[matrix.Length];
            for (int i = 0; i < matrix.Length; i++)
            {
                if (random.NextDouble() < 0.7)
                    rhs[i] = Value(random.NextDouble() - 0.5, random.NextDouble() - 0.5);
                given[i] = Value(random.NextDouble() - 0.5, random.NextDouble() - 0.5);
            }
            LoadRightHandSide(solver, rhs);
            AssertSolution(solver, matrix, rhs, given, transposed, $"{message} transposed {transposed},");
        }
    }

    private static void AssertSolution(KluSolver<T> solver, T[][] matrix, T[] rhs, T[] given, bool transposed, string message)
    {
        const double tolerance = 1e-9;
        int size = matrix.Length;
        int order = size - solver.Degeneracy;

        // The equations of the transposed system are the columns, and its unknowns are the rows
        var equations = new int[size];
        var unknowns = new int[size];
        for (int i = 0; i < size; i++)
        {
            var location = solver.InternalToExternal(new MatrixLocation(i + 1, i + 1));
            equations[i] = transposed ? location.Column : location.Row;
            unknowns[i] = transposed ? location.Row : location.Column;
        }
        T Coefficient(int i, int j) => transposed
            ? matrix[unknowns[j] - 1][equations[i] - 1]
            : matrix[equations[i] - 1][unknowns[j] - 1];

        // Eliminating with the right-hand side as an extra column leaves the negative
        // contributions in the rows that are not eliminated
        var expected = new T[size + 1][];
        for (int i = 0; i <= size; i++)
            expected[i] = new T[size + 1];
        for (int i = 0; i < size; i++)
        {
            for (int j = 0; j < size; j++)
                expected[i][j] = Coefficient(i, j);
            if (i < order)
                expected[i][size] = rhs[equations[i] - 1];
        }
        Eliminate(expected, order);

        var solution = new DenseVector<T>(size);
        if (transposed)
            solver.ForwardSubstituteTransposed(solution);
        else
            solver.ForwardSubstitute(solution);
        for (int i = order; i < size; i++)
        {
            T actual = transposed
                ? solver.ComputeDegenerateContributionTransposed(equations[i])
                : solver.ComputeDegenerateContribution(equations[i]);
            Assert.That(Magnitude(actual + expected[i][size]), Is.LessThan(tolerance * (1.0 + Magnitude(actual))),
                $"{message} contribution {i + 1}: {actual} instead of {-expected[i][size]}");
        }

        // The unknowns that are not solved are only known after the contributions are used
        for (int i = order; i < size; i++)
            solution[unknowns[i]] = given[i];
        if (transposed)
            solver.BackwardSubstituteTransposed(solution);
        else
            solver.BackwardSubstitute(solution);

        for (int i = order; i < size; i++)
            Assert.That(solution[unknowns[i]], Is.EqualTo(given[i]), $"{message} unknown {i + 1}");
        for (int i = 0; i < order; i++)
        {
            T error = -rhs[equations[i] - 1];
            double scale = 1.0;
            for (int j = 0; j < size; j++)
            {
                T term = Coefficient(i, j) * solution[unknowns[j]];
                error += term;
                scale += Magnitude(term);
            }
            Assert.That(Magnitude(error), Is.LessThan(tolerance * scale), $"{message} equation {i + 1}");
        }
    }

    private static void AssertUnchanged(KluSolver<T> solver, T[][] matrix)
    {
        for (int r = 0; r < matrix.Length; r++)
        {
            for (int c = 0; c < matrix.Length; c++)
                Assert.That(GetValue(solver, r + 1, c + 1), Is.EqualTo(matrix[r][c]), $"row {r + 1}, column {c + 1}");
        }
    }

    private static void SetRandomValues(T[][] matrix, List<(int Row, int Column)> pattern, Random random)
    {
        foreach (var (r, c) in pattern)
            matrix[r][c] = Value((random.NextDouble() * 2.0) - 1.0, (random.NextDouble() * 2.0) - 1.0);
    }

    [Test]
    public void When_PartialDecomposition_Expect_Reference()
    {
        var solver = CreateSolver();
        solver.PivotSearchReduction = 2;
        solver.Degeneracy = 2;
        solver[1, 2] = Value(2);
        solver[2, 1] = Value(1);
        solver[1, 3] = Value(4);
        solver[4, 2] = Value(4);
        solver[3, 3] = Value(2);
        solver[3, 4] = Value(4);
        solver[4, 4] = Value(1);
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));
        Assert.That(solver.IsFactored, Is.True);
        Assert.That(Magnitude(solver[3, 3] - Value(2)), Is.LessThan(1e-12));
        Assert.That(Magnitude(solver[3, 4] - Value(4)), Is.LessThan(1e-12));
        Assert.That(Magnitude(solver[4, 3] - Value(-8)), Is.LessThan(1e-12));
        Assert.That(Magnitude(solver[4, 4] - Value(1)), Is.LessThan(1e-12));
    }

    [Test]
    public void When_RandomSystems_Expect_Reference(
        [Values] KluOrdering ordering, [Values] KluScaling scaling, [Values] bool blockTriangular)
    {
        int tested = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            int degeneracy = seed % 6;
            int size = degeneracy + 1 + (seed % 17);
            int order = size - degeneracy;
            var matrix = new T[size][];
            var pattern = new List<(int Row, int Column)>();
            for (int r = 0; r < size; r++)
            {
                matrix[r] = new T[size];
                for (int c = 0; c < size; c++)
                {
                    if (random.NextDouble() < (r == c ? 0.8 : 3.0 / size))
                        pattern.Add((r, c));
                }
            }
            SetRandomValues(matrix, pattern, random);

            var solver = CreateSolver();
            solver.Parameters.Ordering = ordering;
            solver.Parameters.Scaling = scaling;
            solver.Parameters.UseBlockTriangularForm = blockTriangular;
            solver.GetElement(new MatrixLocation(size, size));
            Load(solver, matrix);

            // Leave out arbitrary rows and columns
            solver.Precondition((m, v) =>
            {
                for (int i = 0; i < degeneracy; i++)
                {
                    m.SwapRows(random.Next(1, size - i + 1), size - i);
                    m.SwapColumns(random.Next(1, size - i + 1), size - i);
                }
            });
            solver.Degeneracy = degeneracy;
            solver.PivotSearchReduction = degeneracy;

            for (int step = 0; step < 5; step++)
            {
                if (step > 0)
                {
                    SetRandomValues(matrix, pattern, random);
                    Load(solver, matrix);
                }

                // Skip systems that are close to singular
                if (Eliminate(Reorder(solver, matrix), order) < 1e-3)
                    continue;
                string message = $"seed {seed}, step {step},";
                if (!solver.Factor())
                    Assert.That(solver.OrderAndFactor(), Is.EqualTo(order), message);
                Assert.That(solver.IsFactored, Is.True, message);
                Assert.That(solver.FactorNonZeroCount, Is.GreaterThanOrEqualTo(solver.MatrixNonZeroCount), message);
                AssertRemainder(solver, matrix, message);
                AssertSolutions(solver, matrix, message);
                tested++;
            }
        }
        Assert.That(tested, Is.GreaterThan(100));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void When_NothingOrSingleEliminated_Expect_Reference(int degeneracy)
    {
        // With 3 rows left out there is nothing to eliminate, with 2 there is a single pivot
        var matrix = Convert([[2.0, 1.0, 3.0], [4.0, 5.0, 0.0], [1.0, 0.0, 6.0]]);
        var solver = CreateSolver();
        Load(solver, matrix);
        solver.Degeneracy = degeneracy;
        solver.PivotSearchReduction = degeneracy;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(3 - degeneracy));
        AssertRemainder(solver, matrix);
        AssertSolutions(solver, matrix);

        Load(solver, matrix);
        Assert.That(solver.Factor(), Is.True);
        Assert.That(Orderings(solver), Is.EqualTo(1));
        AssertRemainder(solver, matrix);
        AssertSolutions(solver, matrix);
    }

    [Test]
    public void When_RemainingRowsLarge_Expect_PivotsReused()
    {
        // The last row should not count for the pivot threshold, and should not be scaled
        double[][] values = [[4.0, 1.0, 1.0], [1.0, 3.0, 2.0], [1.0, 1.0, 5.0]];
        var solver = CreateSolver();
        Load(solver, Convert(values));
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));

        values[2] = [1e9, -1e9, 5.0];
        var matrix = Convert(values);
        Load(solver, matrix);
        Assert.That(solver.Factor(), Is.True);
        Assert.That(Orderings(solver), Is.EqualTo(1));
        AssertRemainder(solver, matrix);
        AssertSolutions(solver, matrix);
    }

    [Test]
    public void When_RemainingColumnsLarge_Expect_PivotsReused()
    {
        // The last column should not count for the scale of a row. If it did, the pivots would
        // drop below the absolute threshold.
        double[][] values = [[4.0, 1.0, 1.0], [1.0, 3.0, 2.0], [1.0, 1.0, 5.0]];
        var solver = CreateSolver();
        Load(solver, Convert(values));
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));

        values[0][2] = 1e15;
        values[1][2] = -1e15;
        var matrix = Convert(values);
        Load(solver, matrix);
        Assert.That(solver.Factor(), Is.True);
        Assert.That(Orderings(solver), Is.EqualTo(1));
        AssertRemainder(solver, matrix);
        AssertSolutions(solver, matrix);
    }

    [Test]
    public void When_PivotRejected_Expect_NewPivotsWithoutLoading()
    {
        double[][] good = [[4.0, 1.0, 1.0], [1.0, 3.0, 2.0], [1.0, 1.0, 5.0]];
        double[][] degraded = [[1e-9, 1.0, 1.0], [1.0, 1e-9, 2.0], [1.0, 1.0, 5.0]];
        var solver = CreateSolver();
        Load(solver, Convert(good));
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));

        var matrix = Convert(degraded);
        Load(solver, matrix);
        Assert.That(solver.Factor(), Is.True);
        Assert.That(solver.IsFactored, Is.True);
        Assert.That(Orderings(solver), Is.EqualTo(2));
        AssertRemainder(solver, matrix);
        AssertSolutions(solver, matrix);

        // The new pivots can be reused
        Load(solver, matrix);
        Assert.That(solver.Factor(), Is.True);
        Assert.That(Orderings(solver), Is.EqualTo(2));
        AssertRemainder(solver, matrix);
        AssertSolutions(solver, matrix);
    }

    [Test]
    public void When_PivotRejectedInFullSystem_Expect_Failure()
    {
        var solver = CreateSolver();
        Load(solver, Convert([[4.0, 1.0], [1.0, 3.0]]));
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));
        Load(solver, Convert([[1e-9, 1.0], [1.0, 1e-9]]));
        Assert.That(solver.Factor(), Is.False);
        Assert.That(solver.IsFactored, Is.False);
        Assert.That(Orderings(solver), Is.EqualTo(1));
    }

    [Test]
    public void When_Singular_Expect_FailureAndMatrixIntact()
    {
        var good = Convert([[4.0, 1.0, 1.0], [1.0, 3.0, 2.0], [1.0, 1.0, 5.0]]);
        var singular = Convert([[1.0, 2.0, 1.0], [2.0, 4.0, 2.0], [1.0, 1.0, 5.0]]);
        var solver = CreateSolver();
        Load(solver, good);
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));

        Load(solver, singular);
        Assert.That(solver.Factor(), Is.False);
        Assert.That(solver.IsFactored, Is.False);
        AssertUnchanged(solver, singular);

        Assert.That(solver.OrderAndFactor(), Is.EqualTo(1));
        Assert.That(solver.SingularRow, Is.EqualTo(1).Or.EqualTo(2));
        AssertUnchanged(solver, singular);

        // There is nothing to reuse now
        Load(solver, good);
        Assert.That(solver.Factor(), Is.False);
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(2));
        AssertRemainder(solver, good);
    }

    [Test]
    public void When_OnlyRemainingRowHasEntry_Expect_NotUsedAsPivot()
    {
        // The second column only has an entry in the row that is not eliminated
        var matrix = Convert([[1.0, 0.0, 1.0], [1.0, 0.0, 2.0], [1.0, 1.0, 5.0]]);
        var solver = CreateSolver();
        Load(solver, matrix);
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(1));
        Assert.That(solver.SingularRow, Is.EqualTo(1).Or.EqualTo(2));
        AssertUnchanged(solver, matrix);
    }

    [Test]
    public void When_DegeneracyChangedOrCleared_Expect_Reference()
    {
        var matrix = Convert([[4.0, 1.0, 0.0, 1.0], [1.0, 3.0, 2.0, 0.0], [0.0, 1.0, 5.0, 1.0], [1.0, 0.0, 1.0, 6.0]]);
        var solver = CreateSolver();
        Load(solver, matrix);
        foreach (int degeneracy in new[] { 0, 1, 3, 4, 2, 0 })
        {
            solver.PivotSearchReduction = 0;
            solver.Degeneracy = degeneracy;
            solver.PivotSearchReduction = degeneracy;
            Load(solver, matrix);
            Assert.That(solver.Factor(), Is.False);
            Assert.That(solver.OrderAndFactor(), Is.EqualTo(4 - degeneracy));
            AssertRemainder(solver, matrix);
            AssertSolutions(solver, matrix);
        }

        solver.Clear();
        matrix = Convert([[4.0, 1.0], [1.0, 3.0]]);
        Load(solver, matrix);
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(1));
        AssertRemainder(solver, matrix);
        AssertSolutions(solver, matrix);
    }

    [Test]
    public void When_ContributionOfOtherIndex_Expect_Zero()
    {
        var solver = CreateSolver();
        Load(solver, Convert([[4.0, 1.0], [1.0, 3.0]]));
        LoadRightHandSide(solver, [Value(1), Value(2)]);
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(1));

        // Pins can be connected to ground, which has index 0
        var solution = new DenseVector<T>(2);
        solver.ForwardSubstitute(solution);
        Assert.That(solver.ComputeDegenerateContribution(0), Is.EqualTo(T.Zero));
        Assert.That(solver.ComputeDegenerateContribution(1), Is.EqualTo(T.Zero));
        Assert.That(solver.ComputeDegenerateContribution(2), Is.Not.EqualTo(T.Zero));
        solver.ForwardSubstituteTransposed(solution);
        Assert.That(solver.ComputeDegenerateContributionTransposed(0), Is.EqualTo(T.Zero));
        Assert.That(solver.ComputeDegenerateContributionTransposed(1), Is.EqualTo(T.Zero));
        Assert.That(solver.ComputeDegenerateContributionTransposed(2), Is.Not.EqualTo(T.Zero));
    }

    [Test]
    public void When_PartialNotFactored_Expect_Exception()
    {
        var solver = CreateSolver();
        Load(solver, Convert([[4.0, 1.0], [1.0, 3.0]]));
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        var solution = new DenseVector<T>(2);
        Assert.Throws<AlgebraException>(() => solver.ForwardSubstitute(solution));
        Assert.Throws<AlgebraException>(() => solver.ForwardSubstituteTransposed(solution));

        // The factors are for another degeneracy
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(1));
        solver.Degeneracy = 2;
        Assert.Throws<AlgebraException>(() => solver.ForwardSubstitute(solution));
        Assert.Throws<AlgebraException>(() => solver.ForwardSubstituteTransposed(solution));
    }
}
