using System;
using System.Linq;
using NUnit.Framework;
using SpiceSharp.Algebra;
using System.Collections.Generic;

namespace SpiceSharpTest.Algebra;

[TestFixture]
public class SparseMatrixTests
{
    [Test]
    public void When_BuildingMatrix_Expect_CorrectLinks()
    {
        int size = 20;
        int rStep = 7;
        int cStep = 11;

        var matrix = new SparseMatrix<double>();
        for (int c = 0; c < rStep * size; c += rStep)
        {
            for (int r = 0; r < cStep * size; r += cStep)
            {
                int row = r % size;
                int col = c % size;
                int expected = row * size + col + 1;
                matrix.GetElement(new MatrixLocation(row + 1, col + 1)).Value = expected;
            }
        }

        // Check links from left to right
        ISparseMatrixElement<double> element;
        for (int r = 0; r < size; r++)
        {
            element = matrix.GetFirstInRow(r + 1);
            for (int c = 0; c < size; c++)
            {
                int expected = r * size + c + 1;
                Assert.That(element.Value, Is.EqualTo(expected).Within(1e-12));
                element = element.Right;
            }
        }

        // Check links from right to left
        for (int r = 0; r < size; r++)
        {
            element = matrix.GetLastInRow(r + 1);
            for (int c = size - 1; c >= 0; c--)
            {
                int expected = r * size + c + 1;
                Assert.That(element.Value, Is.EqualTo(expected).Within(1e-12));
                element = element.Left;
            }
        }

        // Check links from top to bottom
        for (int c = 0; c < size; c++)
        {
            element = matrix.GetFirstInColumn(c + 1);
            for (int r = 0; r < size; r++)
            {
                int expected = r * size + c + 1;
                Assert.That(element.Value, Is.EqualTo(expected).Within(1e-12));
                element = element.Below;
            }
        }

        // Check links from bottom to top
        for (int c = 0; c < size; c++)
        {
            element = matrix.GetLastInColumn(c + 1);
            for (int r = size - 1; r >= 0; r--)
            {
                int expected = r * size + c + 1;
                Assert.That(element.Value, Is.EqualTo(expected).Within(1e-12));
                element = element.Above;
            }
        }

        matrix.Clear();
    }

    [Test]
    public void When_SwappingRows_Expect_Reference()
    {
        // Build the matrix
        var matrix = new SparseMatrix<double>();

        // We want to test all possible combinations for the row! We need 5 elements to be able to test it
        for (int i = 0; i < 32; i++)
        {
            // Our counter "i" will represent in binary which elements need to be filled.
            int fill = i;
            for (int k = 0; k < 5; k++)
            {
                // Get whether or not the element needs to be filled
                if ((fill & 0x01) != 0)
                {
                    int expected = k * 32 + i + 1;
                    matrix.GetElement(new MatrixLocation(k + 1, i + 1)).Value = expected;
                }
                fill = (fill >> 1) & 0b011111;
            }
        }

        // Swap the two rows of interest
        matrix.SwapRows(2, 4);

        // Find the elements back
        for (int i = 0; i < 32; i++)
        {
            int fill = i;
            for (int k = 0; k < 5; k++)
            {
                // Get the current row to test (remember we swapped them!)
                int crow = k + 1;
                if (crow == 2)
                    crow = 4;
                else if (crow == 4)
                    crow = 2;

                if ((fill & 0x01) != 0)
                {
                    int expected = k * 32 + i + 1;
                    Assert.That(matrix[crow, i + 1], Is.EqualTo(expected).Within(1e-12));
                }
                else
                    Assert.That(matrix.FindElement(new MatrixLocation(crow, i + 1)), Is.EqualTo(null));
                fill = (fill >> 1) & 0b011111;
            }
        }

        matrix.Clear();
    }

    [Test]
    public void When_SwappingColumns_Expect_Reference()
    {
        // Build the matrix
        var matrix = new SparseMatrix<double>();

        // We want to test all possible combinations for the row! We need 5 elements to be able to test it
        for (int i = 0; i < 32; i++)
        {
            // Our counter "i" will represent in binary which elements need to be filled.
            int fill = i;
            for (int k = 0; k < 5; k++)
            {
                // Get whether or not the element needs to be filled
                if ((fill & 0x01) != 0)
                {
                    int expected = k * 32 + i + 1;
                    matrix.GetElement(new MatrixLocation(i + 1, k + 1)).Value = expected;
                }
                fill = (fill >> 1) & 0b011111;
            }
        }

        // Swap the two rows of interest
        matrix.SwapColumns(2, 4);

        // Find the elements back
        for (int i = 0; i < 32; i++)
        {
            int fill = i;
            for (int k = 0; k < 5; k++)
            {
                // Get the current row to test (remember we swapped them!)
                int ccolumn = k + 1;
                if (ccolumn == 2)
                    ccolumn = 4;
                else if (ccolumn == 4)
                    ccolumn = 2;

                if ((fill & 0x01) != 0)
                {
                    int expected = k * 32 + i + 1;
                    Assert.That(matrix[i + 1, ccolumn], Is.EqualTo(expected).Within(1e-12));
                }
                else
                    Assert.That(matrix.FindElement(new MatrixLocation(i + 1, ccolumn)), Is.EqualTo(null));
                fill = (fill >> 1) & 0b011111;
            }
        }

        matrix.Clear();
    }

    [Test]
    [TestCaseSource(nameof(Locations3By3))]
    public void When_RemoveElement_Expect_Reference(int row, int column)
    {
        var matrix = new SparseMatrix<double>();
        int index = 1;
        for (int r = 1; r <= 3; r++)
        {
            for (int c = 1; c <= 3; c++)
            {
                matrix.GetElement(new MatrixLocation(r, c)).Value = index;
                index++;
            }
        }

        matrix.RemoveElement(new MatrixLocation(row, column));

        index = 1;
        for (int r = 1; r <= 3; r++)
        {
            for (int c = 1; c <= 3; c++)
            {
                if (r == row && c == column)
                    Assert.That(matrix.FindElement(new MatrixLocation(r, c)), Is.EqualTo(null));
                else
                    Assert.That(matrix.FindElement(new MatrixLocation(r, c)).Value, Is.EqualTo(index).Within(1e-9));
                index++;
            }
        }
    }

    public static IEnumerable<TestCaseData> Locations3By3
    {
        get
        {
            for (int r = 1; r <= 3; r++)
            {
                for (int c = 1; c <= 3; c++)
                    yield return new TestCaseData(r, c);
            }
        }
    }

    [Test]
    public void When_RemovingElements_Expect_ElementCount()
    {
        var matrix = new SparseMatrix<double>();
        int empty = matrix.ElementCount;
        matrix.GetElement(new MatrixLocation(1, 1)).Value = 1.0;
        matrix.GetElement(new MatrixLocation(1, 2)).Value = 2.0;
        Assert.That(matrix.ElementCount, Is.EqualTo(empty + 2));

        // Diagonal element
        Assert.That(matrix.RemoveElement(new MatrixLocation(1, 1)), Is.True);
        Assert.That(matrix.ElementCount, Is.EqualTo(empty + 1));

        // Off-diagonal element
        Assert.That(matrix.RemoveElement(new MatrixLocation(1, 2)), Is.True);
        Assert.That(matrix.ElementCount, Is.EqualTo(empty));

        // Elements that don't exist
        Assert.That(matrix.RemoveElement(new MatrixLocation(1, 1)), Is.False);
        Assert.That(matrix.RemoveElement(new MatrixLocation(1, 2)), Is.False);
        Assert.That(matrix.ElementCount, Is.EqualTo(empty));
    }

    [Test]
    public void When_RandomOperationsLongRowsAndColumns_Expect_Reference([Values(40, 400)] int size, [Values(1, 2, 3)] int seed)
    {
        // Compare to a dictionary of the elements. Some rows and columns are favored, so that they become long.
        var random = new Random(seed);
        var matrix = new SparseMatrix<double>();
        var reference = new Dictionary<(int Row, int Column), Element<double>>();
        int Index() => random.Next(3) == 0 ? random.Next(1, 4) * size / 4 : random.Next(1, size + 1);
        for (int i = 0; i < 20000; i++)
        {
            int row = Index(), column = Index();
            var location = new MatrixLocation(row, column);
            int operation = random.Next(200);
            if (operation < 160)
            {
                var element = matrix.GetElement(location);
                if (reference.TryGetValue((row, column), out var expected))
                    Assert.That(element, Is.SameAs(expected));
                else
                    reference.Add((row, column), element);
            }
            else if (operation < 198)
                Assert.That(matrix.RemoveElement(location), Is.EqualTo(reference.Remove((row, column))));
            else
            {
                bool rows = operation == 198;
                if (rows)
                    matrix.SwapRows(row, column);
                else
                    matrix.SwapColumns(row, column);
                int Swap(int index) => index == row ? column : index == column ? row : index;
                reference = reference.ToDictionary(
                    p => rows ? (Swap(p.Key.Row), p.Key.Column) : (p.Key.Row, Swap(p.Key.Column)),
                    p => p.Value);
            }

            Assert.That(matrix.FindElement(location), Is.SameAs(reference.GetValueOrDefault((row, column))));
            if (operation >= 198 || i % 500 == 0)
                CheckLinks(matrix, reference);
        }
        CheckLinks(matrix, reference);
        if (size > 128)
        {
            // Only long rows and columns are indexed
            Assert.That(reference.Keys.GroupBy(k => k.Row).Max(g => g.Count()), Is.GreaterThan(128));
            Assert.That(reference.Keys.GroupBy(k => k.Column).Max(g => g.Count()), Is.GreaterThan(128));
        }

        // The matrix can be used again after clearing it
        matrix.Clear();
        reference.Clear();
        for (int i = size; i > 0; i--)
        {
            reference.Add((1, i), matrix.GetElement(new MatrixLocation(1, i)));
            if (i > 1)
                reference.Add((i, 1), matrix.GetElement(new MatrixLocation(i, 1)));
        }
        CheckLinks(matrix, reference);
    }

    private static void CheckLinks(SparseMatrix<double> matrix, Dictionary<(int Row, int Column), Element<double>> reference)
    {
        Assert.That(matrix.ElementCount, Is.EqualTo(reference.Count + 1));
        var rows = reference.OrderBy(p => p.Key.Column).ToLookup(p => p.Key.Row);
        var columns = reference.OrderBy(p => p.Key.Row).ToLookup(p => p.Key.Column);
        for (int i = 1; i <= matrix.Size; i++)
        {
            // There are a lot of elements, so only assert once for each row and column
            bool isCorrect = true;
            ISparseMatrixElement<double> last = null, current = matrix.GetFirstInRow(i);
            foreach (var pair in rows[i])
            {
                isCorrect &= ReferenceEquals(current, pair.Value) && (current.Row, current.Column) == pair.Key && current.Left == last;
                last = current;
                current = current?.Right;
            }
            Assert.That(isCorrect && current == null && matrix.GetLastInRow(i) == last, Is.True, $"Row {i}");

            last = null;
            current = matrix.GetFirstInColumn(i);
            foreach (var pair in columns[i])
            {
                isCorrect &= ReferenceEquals(current, pair.Value) && current.Above == last;
                last = current;
                current = current?.Below;
            }
            Assert.That(isCorrect && current == null && matrix.GetLastInColumn(i) == last, Is.True, $"Column {i}");
            Assert.That(matrix.FindDiagonalElement(i), Is.SameAs(reference.GetValueOrDefault((i, i))));
        }
    }
}
