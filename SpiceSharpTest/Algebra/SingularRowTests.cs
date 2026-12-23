using NUnit.Framework;
using SpiceSharp.Algebra;
using System.Numerics;

namespace SpiceSharpTest.Algebra;

/// <summary>
/// Tests that solvers report the original index of an equation without a pivot.
/// </summary>
[TestFixture]
public class SingularRowTests
{
    private const int _size = 4;

    // Fills the matrix such that only the equation at the specified row can be singular
    private static double GetValue(int row, int column, int singular, bool dense)
    {
        if (row == singular)
            return 0.0;
        if (row == column)
            return 5.0 + row;
        return dense || column == singular ? 1.0 : 0.0;
    }

    [Test]
    public void When_RealSingular_Expect_OriginalRow([Range(1, _size)] int singular, [Values] bool dense, [Values] bool klu)
    {
        ISparsePivotingSolver<double> solver = klu ? new KluRealSolver() : new SparseRealSolver();
        for (int r = 1; r <= _size; r++)
        {
            for (int c = 1; c <= _size; c++)
                solver.GetElement(new MatrixLocation(r, c)).Value = GetValue(r, c, singular, dense);
        }
        Assert.That(solver.OrderAndFactor(), Is.LessThan(_size));
        Assert.That(solver.SingularRow, Is.EqualTo(singular));

        // A solvable system clears the row again
        for (int r = 1; r <= _size; r++)
        {
            for (int c = 1; c <= _size; c++)
                solver.GetElement(new MatrixLocation(r, c)).Value = r == c ? 1.0 : 0.0;
        }
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(_size));
        Assert.That(solver.SingularRow, Is.EqualTo(0));
    }

    [Test]
    public void When_ComplexSingular_Expect_OriginalRow([Range(1, _size)] int singular, [Values] bool dense, [Values] bool klu)
    {
        ISparsePivotingSolver<Complex> solver = klu ? new KluComplexSolver() : new SparseComplexSolver();
        for (int r = 1; r <= _size; r++)
        {
            for (int c = 1; c <= _size; c++)
                solver.GetElement(new MatrixLocation(r, c)).Value = new Complex(0.0, GetValue(r, c, singular, dense));
        }
        Assert.That(solver.OrderAndFactor(), Is.LessThan(_size));
        Assert.That(solver.SingularRow, Is.EqualTo(singular));
    }

    [Test]
    public void When_DenseSingular_Expect_OriginalRow([Range(1, _size)] int singular)
    {
        var solver = new DenseRealSolver(_size);
        for (int r = 1; r <= _size; r++)
        {
            for (int c = 1; c <= _size; c++)
                solver[r, c] = GetValue(r, c, singular, true);
        }
        Assert.That(solver.OrderAndFactor(), Is.EqualTo(_size - 1));
        Assert.That(solver.SingularRow, Is.EqualTo(singular));
    }
}
