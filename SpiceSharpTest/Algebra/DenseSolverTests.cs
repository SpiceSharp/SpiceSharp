using NUnit.Framework;
using SpiceSharp.Algebra;
using System;

namespace SpiceSharpTest.Algebra;

[TestFixture]
public class DenseSolverTests
{
    [Test]
    public void When_SimpleMatrix_Expect_Reference()
    {
        double[][] matrix =
        [
            [1.0, 1.0, 1.0, 1.0],
            [0.0, 2.0, 0.0, 0.0],
            [0.0, 0.0, 4.0, 0.0],
            [0.0, 0.0, 0.0, 8.0]
        ];

        var solver = new DenseRealSolver();
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 4; c++)
                solver[r + 1, c + 1] = matrix[r][c];
        solver[1] = 2;
        solver[2] = 4;
        solver[3] = 5;
        solver[4] = 8;

        var solution = new DenseVector<double>(4);
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(4));
        solver.ForwardSubstitute(solution);
        solver.BackwardSubstitute(solution);

        Assert.That(solution[1], Is.EqualTo(-9.0 / 4.0).Within(1e-12));
        Assert.That(solution[2], Is.EqualTo(2.0).Within(1e-12));
        Assert.That(solution[3], Is.EqualTo(5.0 / 4.0).Within(1e-12));
        Assert.That(solution[4], Is.EqualTo(1.0).Within(1e-12));
    }

    [Test]
    public void When_GearExample_Expect_Reference()
    {
        var solver = new DenseRealSolver();
        for (int i = 1; i <= 4; i++)
            solver[1, i] = 1;
        for (int i = 2; i <= 4; i++)
            solver[i, 2] = 1;
        solver[2, 3] = 1.5;
        solver[3, 3] = 2.25;
        solver[4, 3] = 3.375;
        solver[2, 4] = 1.75;
        solver[3, 4] = 3.0625;
        solver[4, 4] = 5.359375;
        solver[2] = -25000000;

        solver.Factor();
        var sol = new DenseVector<double>(4);
        solver.ForwardSubstitute(sol);
        solver.BackwardSubstitute(sol);
        double[] reference = [5.595238095238093e+07, -1.749999999999999e+08, 2.333333333333332e+08, -1.142857142857142e+08];

        for (int i = 0; i < sol.Length; i++)
        {
            double tol = Math.Max(Math.Abs(sol[i + 1]), Math.Abs(reference[i])) * 1e-12;
            Assert.That(sol[i + 1], Is.EqualTo(reference[i]).Within(tol));
        }
    }

    // The zeros on the diagonal force both rows and columns to be swapped
    private static readonly double[][] _pivotingMatrix =
    [
        [0.0, 2.0, 7.0, 1.0],
        [3.0, 0.0, 1.0, -2.0],
        [1.0, 9.0, 0.0, 4.0],
        [-5.0, 1.0, 2.0, 6.0]
    ];
    private static readonly double[] _pivotingRhs = [1.0, -2.0, 3.0, 5.0];

    private static DenseRealSolver CreatePivotingSolver()
    {
        var solver = new DenseRealSolver(4);
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
                solver[r + 1, c + 1] = _pivotingMatrix[r][c];
            solver[r + 1] = _pivotingRhs[r];
        }
        return solver;
    }

    private static void AssertTransposedSolution(IVector<double> solution, int equations, int size)
    {
        for (int c = 0; c < equations; c++)
        {
            double sum = 0.0;
            for (int r = 0; r < size; r++)
                sum += _pivotingMatrix[r][c] * solution[r + 1];
            Assert.That(sum, Is.EqualTo(_pivotingRhs[c]).Within(1e-12), $"Equation {c + 1}");
        }
    }

    [Test]
    public void When_TransposedWithPivoting_Expect_TransposedSolution()
    {
        var solver = CreatePivotingSolver();
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(4));

        var solution = new DenseVector<double>(4);
        solver.ForwardSubstituteTransposed(solution);
        solver.BackwardSubstituteTransposed(solution);
        AssertTransposedSolution(solution, 4, 4);
    }

    [Test]
    public void When_TransposedDegenerate_Expect_GivenUnknownUsed()
    {
        var solver = CreatePivotingSolver();
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(3));

        // The last unknown is given between the forward and backward substitution
        var solution = new DenseVector<double>(4);
        solver.ForwardSubstituteTransposed(solution);
        solution[4] = 2.5;
        solver.BackwardSubstituteTransposed(solution);
        Assert.That(solution[4], Is.EqualTo(2.5));
        AssertTransposedSolution(solution, 3, 4);
    }

    [Test]
    public void When_TransposedLimitedSize_Expect_LeadingSolution()
    {
        // Only solve the leading 2x2 matrix
        var solver = CreatePivotingSolver();
        solver[1, 1] = 4.0;
        Assert.That(solver.Factor(2), Is.True);

        var solution = new DenseVector<double>(4);
        solution[3] = 10.0;
        solution[4] = 20.0;
        solver.ForwardSubstituteTransposed(solution, 2);
        solver.BackwardSubstituteTransposed(solution, 2);

        // 4 * x1 + 3 * x2 = 1 and 2 * x1 = -2
        Assert.That(solution[1], Is.EqualTo(-1.0).Within(1e-12));
        Assert.That(solution[2], Is.EqualTo(5.0 / 3.0).Within(1e-12));
        Assert.That(solution[3], Is.EqualTo(10.0));
        Assert.That(solution[4], Is.EqualTo(20.0));
    }

    [Test]
    public void When_Degenerate_Expect_GivenUnknownUsed()
    {
        // Keep row 1 and column 2 out of the elimination
        var solver = CreatePivotingSolver();
        solver.Precondition((matrix, vector) =>
        {
            matrix.SwapRows(1, 4);
            matrix.SwapColumns(2, 4);
        });
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(3));

        // The second unknown is given between the forward and backward substitution
        var solution = new DenseVector<double>(4);
        solver.ForwardSubstitute(solution);
        solution[2] = 2.5;
        solver.BackwardSubstitute(solution);
        Assert.That(solution[2], Is.EqualTo(2.5));

        // The first equation was not solved
        for (int r = 1; r < 4; r++)
        {
            double sum = 0.0;
            for (int c = 0; c < 4; c++)
                sum += _pivotingMatrix[r][c] * solution[c + 1];
            Assert.That(sum, Is.EqualTo(_pivotingRhs[r]).Within(1e-12), $"Equation {r + 1}");
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void When_DegenerateContribution_Expect_ReducedEquation(bool transposed)
    {
        // Reference solution of the complete system
        var reference = CreatePivotingSolver();
        Assert.That(reference.OrderAndFactor(), Is.EqualTo(4));
        var expected = new DenseVector<double>(4);
        if (transposed)
        {
            reference.ForwardSubstituteTransposed(expected);
            reference.BackwardSubstituteTransposed(expected);
        }
        else
        {
            reference.ForwardSubstitute(expected);
            reference.BackwardSubstitute(expected);
        }

        // Keep row 1 and column 2 out of the elimination
        var solver = CreatePivotingSolver();
        solver.Precondition((matrix, vector) =>
        {
            matrix.SwapRows(1, 4);
            matrix.SwapColumns(2, 4);
        });
        solver.Degeneracy = 1;
        solver.PivotSearchReduction = 1;
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(3));

        // The remaining equation only depends on the remaining unknown
        int equation = transposed ? 2 : 1;
        int unknown = transposed ? 1 : 2;
        var solution = new DenseVector<double>(4);
        double contribution;
        if (transposed)
        {
            solver.ForwardSubstituteTransposed(solution);
            contribution = solver.ComputeDegenerateContributionTransposed(equation);
        }
        else
        {
            solver.ForwardSubstitute(solution);
            contribution = solver.ComputeDegenerateContribution(equation);
        }
        double actual = (solver[equation] - contribution) / solver[1, 2];
        Assert.That(actual, Is.EqualTo(expected[unknown]).Within(1e-12));
    }
}
