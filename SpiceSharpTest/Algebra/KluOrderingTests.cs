using NUnit.Framework;
using SpiceSharp.Algebra.Solve;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Algebra;

[TestFixture]
public class KluOrderingTests
{
    /// <summary>
    /// Builds a compressed-column pattern from a list of (row, column) pairs.
    /// </summary>
    private static (int[] Columns, int[] Rows) Pattern(int size, IEnumerable<(int Row, int Column)> entries)
    {
        var perColumn = new List<int>[size];
        for (int j = 0; j < size; j++)
            perColumn[j] = [];
        foreach (var (row, column) in entries)
        {
            if (!perColumn[column].Contains(row))
                perColumn[column].Add(row);
        }

        int[] columns = new int[size + 1];
        var rows = new List<int>();
        for (int j = 0; j < size; j++)
        {
            columns[j] = rows.Count;
            perColumn[j].Sort();
            rows.AddRange(perColumn[j]);
        }
        columns[size] = rows.Count;
        return (columns, [.. rows]);
    }

    private static (int[] Columns, int[] Rows) RandomPattern(int size, double density, int seed, bool forceDiagonal)
    {
        var random = new Random(seed);
        var entries = new List<(int, int)>();
        for (int j = 0; j < size; j++)
        {
            if (forceDiagonal)
                entries.Add((j, j));
            for (int i = 0; i < size; i++)
            {
                if (random.NextDouble() < density)
                    entries.Add((i, j));
            }
        }
        return Pattern(size, entries);
    }

    private static void AssertIsPermutation(int[] permutation, int size)
    {
        Assert.That(permutation.Length, Is.GreaterThanOrEqualTo(size));
        bool[] seen = new bool[size];
        for (int k = 0; k < size; k++)
        {
            int value = permutation[k];
            Assert.That(value, Is.InRange(0, size - 1));
            Assert.That(seen[value], Is.False, $"Index {value} appears twice");
            seen[value] = true;
        }
    }

    [Test]
    public void When_MaximumTransversalOnFullDiagonal_Expect_PerfectMatching()
    {
        const int size = 40;
        var (columns, rows) = RandomPattern(size, 0.05, 1234, true);
        int[] match = new int[size];
        int matched = MaximumTransversal.Find(size, columns, rows, match);

        Assert.That(matched, Is.EqualTo(size));
        AssertIsPermutation(match, size);

        // Every matched pair has to be an actual nonzero entry.
        for (int i = 0; i < size; i++)
        {
            int j = match[i];
            bool exists = false;
            for (int p = columns[j]; p < columns[j + 1]; p++)
            {
                if (rows[p] == i)
                    exists = true;
            }
            Assert.That(exists, Is.True, $"({i},{j}) is not a nonzero entry");
        }
    }

    [Test]
    public void When_MaximumTransversalOnEmptyColumn_Expect_StructurallySingular()
    {
        // Column 2 is empty, so rows cannot all be matched.
        var (columns, rows) = Pattern(4, [(0, 0), (1, 1), (2, 1), (3, 3)]);
        int[] match = new int[4];
        Assert.That(MaximumTransversal.Find(4, columns, rows, match), Is.EqualTo(3));
    }

    [Test]
    public void When_MaximumTransversalNeedsAugmenting_Expect_PerfectMatching()
    {
        // A greedy first pass matches row 0 to column 0 and then gets stuck on column 1,
        // so this only succeeds if the search actually re-routes an existing match.
        var (columns, rows) = Pattern(3, [(0, 0), (1, 0), (0, 1), (2, 2)]);
        int[] match = new int[3];
        Assert.That(MaximumTransversal.Find(3, columns, rows, match), Is.EqualTo(3));
        AssertIsPermutation(match, 3);
    }

    [Test]
    public void When_BlockTriangularFormOnLowerTriangular_Expect_AllSingletonBlocks()
    {
        // A triangular matrix has no cycles at all, so every block is a single entry.
        const int size = 8;
        var entries = new List<(int, int)>();
        for (int j = 0; j < size; j++)
        {
            for (int i = j; i < size; i++)
                entries.Add((i, j));
        }
        var (columns, rows) = Pattern(size, entries);

        int[] p = new int[size], q = new int[size], r = new int[size + 1];
        int blocks = BlockTriangularForm.Order(size, columns, rows, p, q, r, out bool singular);

        Assert.That(singular, Is.False);
        Assert.That(blocks, Is.EqualTo(size));
        AssertIsPermutation(p, size);
        AssertIsPermutation(q, size);
        AssertBlockUpperTriangular(size, columns, rows, p, q, r, blocks);
    }

    [Test]
    public void When_BlockTriangularFormOnIrreducible_Expect_SingleBlock()
    {
        // One big cycle through every node cannot be broken up.
        const int size = 10;
        var entries = new List<(int, int)>();
        for (int j = 0; j < size; j++)
        {
            entries.Add((j, j));
            entries.Add(((j + 1) % size, j));
        }
        var (columns, rows) = Pattern(size, entries);

        int[] p = new int[size], q = new int[size], r = new int[size + 1];
        int blocks = BlockTriangularForm.Order(size, columns, rows, p, q, r, out bool singular);

        Assert.That(singular, Is.False);
        Assert.That(blocks, Is.EqualTo(1));
        AssertBlockUpperTriangular(size, columns, rows, p, q, r, blocks);
    }

    [Test]
    public void When_BlockTriangularFormOnTwoCycles_Expect_TwoBlocks()
    {
        // Two independent 3-cycles, with a coupling that only runs one way.
        var entries = new List<(int, int)>
        {
            (0, 0), (1, 0), (1, 1), (2, 1), (2, 2), (0, 2),
            (3, 3), (4, 3), (4, 4), (5, 4), (5, 5), (3, 5),
            (0, 3)
        };
        var (columns, rows) = Pattern(6, entries);

        int[] p = new int[6], q = new int[6], r = new int[7];
        int blocks = BlockTriangularForm.Order(6, columns, rows, p, q, r, out bool singular);

        Assert.That(singular, Is.False);
        Assert.That(blocks, Is.EqualTo(2));
        Assert.That(r[1] - r[0], Is.EqualTo(3));
        Assert.That(r[2] - r[1], Is.EqualTo(3));
        AssertBlockUpperTriangular(6, columns, rows, p, q, r, blocks);
    }

    [Test]
    public void When_BlockTriangularFormOnRandomPatterns_Expect_BlockUpperTriangular()
    {
        for (int seed = 0; seed < 25; seed++)
        {
            int size = 5 + (seed % 30);
            var (columns, rows) = RandomPattern(size, 2.0 / size, seed, true);

            int[] p = new int[size], q = new int[size], r = new int[size + 1];
            int blocks = BlockTriangularForm.Order(size, columns, rows, p, q, r, out bool singular);

            Assert.That(singular, Is.False, $"seed {seed}");
            AssertIsPermutation(p, size);
            AssertIsPermutation(q, size);
            Assert.That(r[0], Is.EqualTo(0));
            Assert.That(r[blocks], Is.EqualTo(size));
            AssertBlockUpperTriangular(size, columns, rows, p, q, r, blocks);
        }
    }

    [Test]
    public void When_BlockTriangularFormOnSingularPattern_Expect_ValidPermutation()
    {
        // Two identical columns leave a column with nothing to match.
        var (columns, rows) = Pattern(3, [(0, 0), (0, 1), (2, 2)]);
        int[] p = new int[3], q = new int[3], r = new int[4];
        int blocks = BlockTriangularForm.Order(3, columns, rows, p, q, r, out bool singular);

        Assert.That(singular, Is.True);
        AssertIsPermutation(p, 3);
        AssertIsPermutation(q, 3);
        Assert.That(r[blocks], Is.EqualTo(3));
    }

    /// <summary>
    /// Checks that every nonzero entry of the permuted matrix lands on or above the
    /// diagonal blocks, and that the diagonal itself is nonzero.
    /// </summary>
    private static void AssertBlockUpperTriangular(int size, int[] columns, int[] rows,
        int[] p, int[] q, int[] r, int blocks)
    {
        int[] rowPosition = new int[size];
        for (int k = 0; k < size; k++)
            rowPosition[p[k]] = k;

        int[] blockOf = new int[size];
        for (int b = 0; b < blocks; b++)
        {
            for (int k = r[b]; k < r[b + 1]; k++)
                blockOf[k] = b;
        }

        bool[] hasDiagonal = new bool[size];
        for (int k = 0; k < size; k++)
        {
            int column = q[k];
            for (int pos = columns[column]; pos < columns[column + 1]; pos++)
            {
                int row = rowPosition[rows[pos]];
                Assert.That(blockOf[row], Is.LessThanOrEqualTo(blockOf[k]),
                    $"Entry at position ({row},{k}) sits below the diagonal blocks");
                if (row == k)
                    hasDiagonal[k] = true;
            }
        }
        for (int k = 0; k < size; k++)
            Assert.That(hasDiagonal[k], Is.True, $"Diagonal position {k} is zero");
    }

    [Test]
    public void When_AmdOnRandomPatterns_Expect_ValidPermutation()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            int size = 1 + (seed % 60);
            var (columns, rows) = RandomPattern(size, 3.0 / Math.Max(size, 1), seed, true);
            int[] permutation = new int[size];
            ApproximateMinimumDegree.Order(size, columns, rows, permutation);
            AssertIsPermutation(permutation, size);
        }
    }

    [Test]
    public void When_AmdOnDisconnectedPattern_Expect_ValidPermutation()
    {
        // Nothing but a diagonal: every node is isolated.
        var (columns, rows) = Pattern(6, [(0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5)]);
        int[] permutation = new int[6];
        ApproximateMinimumDegree.Order(6, columns, rows, permutation);
        AssertIsPermutation(permutation, 6);
    }

    [Test]
    public void When_AmdOnSeparateComponents_Expect_ComponentsNotInterleaved()
    {
        // Minimum degree has no reason to finish one part of the graph before starting the
        // next. Put two grids side by side and it works on whichever one happens to hold the
        // lowest degree, hopping over as soon as the one it is in fills in a little: the two
        // come out thoroughly interleaved. Postordering the assembly tree is what separates
        // them again, and a component is a whole subtree, so each has to come out as one
        // uninterrupted run.
        const int components = 2;
        const int side = 12;
        const int size = components * side * side;

        // The nodes of a component are spread out over the matrix, so nothing about the
        // numbering can hand the ordering the answer.
        var entries = new List<(int, int)>();
        for (int c = 0; c < components; c++)
            for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                {
                    int local = (y * side) + x;
                    int node = (local * components) + c;
                    entries.Add((node, node));
                    if (x > 0)
                    {
                        int left = ((local - 1) * components) + c;
                        entries.Add((node, left));
                        entries.Add((left, node));
                    }
                    if (y > 0)
                    {
                        int above = ((local - side) * components) + c;
                        entries.Add((node, above));
                        entries.Add((above, node));
                    }
                }
        var (columns, rows) = Pattern(size, entries);

        int[] permutation = new int[size];
        ApproximateMinimumDegree.Order(size, columns, rows, permutation);
        AssertIsPermutation(permutation, size);

        int runs = 1;
        for (int p = 1; p < size; p++)
        {
            if (permutation[p] % components != permutation[p - 1] % components)
                runs++;
        }
        Assert.That(runs, Is.EqualTo(components), "components came out interleaved");
    }

    [Test]
    public void When_AmdOnArrowPattern_Expect_DenseRowLast()
    {
        // A matrix whose last row and column are full is the classic case where the natural
        // ordering fills in completely and minimum degree does not: the hub has to go last.
        const int size = 30;
        var entries = new List<(int, int)>();
        for (int i = 0; i < size; i++)
        {
            entries.Add((i, i));
            entries.Add((i, size - 1));
            entries.Add((size - 1, i));
        }
        var (columns, rows) = Pattern(size, entries);

        int[] permutation = new int[size];
        ApproximateMinimumDegree.Order(size, columns, rows, permutation);
        AssertIsPermutation(permutation, size);
        Assert.That(permutation[size - 1], Is.EqualTo(size - 1));
        Assert.That(CountFill(size, columns, rows, permutation), Is.EqualTo(0));
    }

    [Test]
    public void When_AmdOnGridPattern_Expect_LessFillThanNaturalOrder()
    {
        // A 2D grid is the standard benchmark for a fill-reducing ordering.
        const int side = 14;
        int size = side * side;
        var entries = new List<(int, int)>();
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int node = (y * side) + x;
                entries.Add((node, node));
                if (x > 0)
                {
                    entries.Add((node, node - 1));
                    entries.Add((node - 1, node));
                }
                if (y > 0)
                {
                    entries.Add((node, node - side));
                    entries.Add((node - side, node));
                }
            }
        }
        var (columns, rows) = Pattern(size, entries);

        int[] natural = new int[size];
        for (int i = 0; i < size; i++)
            natural[i] = i;
        int[] permutation = new int[size];
        ApproximateMinimumDegree.Order(size, columns, rows, permutation);
        AssertIsPermutation(permutation, size);

        int naturalFill = CountFill(size, columns, rows, natural);
        int amdFill = CountFill(size, columns, rows, permutation);
        Assert.That(amdFill, Is.LessThan(naturalFill),
            $"AMD produced {amdFill} fill-ins, natural ordering {naturalFill}");

        // On a grid this size a good ordering lands well under half the natural fill.
        Assert.That(amdFill, Is.LessThan(naturalFill / 2));
    }

    [Test]
    public void When_AmdWithPinsOnRandomPatterns_Expect_PinsLast([Values(0, 1, 2, 5, 20)] int pins)
    {
        for (int seed = 0; seed < 60; seed++)
        {
            // The connections of the pins are random, nonexistent or complete
            int nodes = 1 + seed;
            int size = nodes + pins;
            var random = new Random(seed);
            var entries = new List<(int, int)>();
            double density = (seed % 2 == 0 ? 2.0 : 6.0) / nodes;
            for (int j = 0; j < nodes; j++)
            {
                entries.Add((j, j));
                for (int i = 0; i < nodes; i++)
                {
                    if (random.NextDouble() < density)
                        entries.Add((i, j));
                }
                for (int pin = 0; pin < pins; pin++)
                {
                    int kind = (pin + seed) % 4;
                    if (kind == 0 || (kind == 1 && random.NextDouble() < 0.2))
                        entries.Add((nodes + pin, j));
                    if (kind == 0 || (kind == 2 && random.NextDouble() < 0.2))
                        entries.Add((j, nodes + pin));
                }
            }
            var (columns, rows) = Pattern(size, entries);

            int[] permutation = new int[size];
            ApproximateMinimumDegree.Order(size, pins, columns, rows, permutation);
            AssertIsPermutation(permutation, size);
            Assert.That(permutation.Skip(nodes), Is.EqualTo(Enumerable.Range(nodes, pins)), $"seed {seed}");
        }
    }

    [Test]
    public void When_AmdWithOnlyPins_Expect_NaturalOrder([Values] bool connected)
    {
        const int size = 6;
        var (columns, rows) = RandomPattern(size, connected ? 1.0 : 0.0, 1, true);
        int[] permutation = new int[size];
        ApproximateMinimumDegree.Order(size, size, columns, rows, permutation);
        Assert.That(permutation, Is.EqualTo(Enumerable.Range(0, size)));
    }

    [Test]
    public void When_AmdWithoutPins_Expect_SameAsOverload()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            int size = 1 + seed;
            var (columns, rows) = RandomPattern(size, 3.0 / size, seed, true);
            int[] expected = new int[size];
            ApproximateMinimumDegree.Order(size, columns, rows, expected);
            int[] actual = new int[size];
            ApproximateMinimumDegree.Order(size, 0, columns, rows, actual);
            Assert.That(actual, Is.EqualTo(expected), $"seed {seed}");
        }
    }

    [Test]
    [TestCase(-1)]
    [TestCase(3)]
    public void When_AmdPinsOutOfRange_Expect_Exception(int pins)
    {
        var (columns, rows) = Pattern(2, [(0, 0), (1, 1)]);
        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ApproximateMinimumDegree.Order(2, pins, columns, rows, new int[2]));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ApproximateMinimumDegree.Order(SymmetricPattern.Create(2, columns, rows), pins, new int[2]));
        });
    }

    [Test]
    public void When_AmdWithDenseNodes_Expect_DenseNodesBeforePins([Values(0, 1, 3)] int pins)
    {
        // The nodes at the start and halfway are connected to all others, like supplies. The last
        // pin is as well, but it has to stay at the end.
        const int nodes = 500;
        int size = nodes + pins;
        int[] dense = [0, nodes / 2];
        var entries = new List<(int, int)>();
        for (int i = 0; i < nodes; i++)
        {
            entries.Add((i, i));
            if (i > 0)
            {
                entries.Add((i, i - 1));
                entries.Add((i - 1, i));
            }
            foreach (int supply in dense)
            {
                entries.Add((i, supply));
                entries.Add((supply, i));
            }
            if (pins > 0)
                entries.Add((size - 1, i));
        }
        var (columns, rows) = Pattern(size, entries);

        int[] permutation = new int[size];
        ApproximateMinimumDegree.Order(size, pins, columns, rows, permutation);
        AssertIsPermutation(permutation, size);
        Assert.That(permutation.Skip(nodes - 2), Is.EqualTo(dense.Concat(Enumerable.Range(nodes, pins))));

        // The chain itself doesn't need any fill
        if (pins < 2)
            Assert.That(CountFill(size, columns, rows, permutation, pins), Is.EqualTo(0));
    }

    [Test]
    public void When_AmdOnFullPattern_Expect_NaturalOrder([Values(0, 3)] int pins)
    {
        // Every node is dense here, so none of them are left to order
        const int size = 200;
        int[] columns = [.. Enumerable.Range(0, size + 1).Select(j => j * size)];
        int[] rows = [.. Enumerable.Range(0, size * size).Select(p => p % size)];
        int[] permutation = new int[size];
        ApproximateMinimumDegree.Order(size, pins, columns, rows, permutation);
        Assert.That(permutation, Is.EqualTo(Enumerable.Range(0, size)));
    }

    [Test]
    public void When_AmdWithDensePin_Expect_SameAsWithoutPin()
    {
        // A pin that is connected to every node says nothing about which node is better
        const int nodes = 1000;
        const int size = nodes + 1;
        var (innerColumns, innerRows) = RandomPattern(nodes, 2.0 / nodes, 1, true);
        var entries = new List<(int, int)>();
        for (int j = 0; j < nodes; j++)
        {
            for (int p = innerColumns[j]; p < innerColumns[j + 1]; p++)
                entries.Add((innerRows[p], j));
            entries.Add((nodes, j));
            entries.Add((j, nodes));
        }
        var (columns, rows) = Pattern(size, entries);

        int[] expected = new int[nodes];
        ApproximateMinimumDegree.Order(nodes, innerColumns, innerRows, expected);
        int[] actual = new int[size];
        ApproximateMinimumDegree.Order(size, 1, columns, rows, actual);
        AssertIsPermutation(actual, size);
        Assert.That(actual[nodes], Is.EqualTo(nodes));
        Assert.That(CountFill(size, columns, rows, actual, 1),
            Is.EqualTo(CountFill(size, columns, rows, [.. expected, nodes], 1)).Within(5).Percent);
    }

    [Test]
    public void When_AmdOnMeshWithPinsAlongEdge_Expect_LessFillThanIgnoringPins()
    {
        const int side = 20;
        const int nodes = side * side;
        const int size = nodes + side;
        var entries = new List<(int, int)>();
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int node = (y * side) + x;
                entries.Add((node, node));
                if (x > 0)
                {
                    entries.Add((node, node - 1));
                    entries.Add((node - 1, node));
                }
                if (y > 0)
                {
                    entries.Add((node, node - side));
                    entries.Add((node - side, node));
                }
            }
        }
        var (innerColumns, innerRows) = Pattern(nodes, entries);
        for (int x = 0; x < side; x++)
        {
            entries.Add((nodes + x, x));
            entries.Add((x, nodes + x));
        }
        var (columns, rows) = Pattern(size, entries);

        int[] ignored = [.. Enumerable.Range(0, size)];
        ApproximateMinimumDegree.Order(nodes, innerColumns, innerRows, ignored);
        int[] permutation = new int[size];
        ApproximateMinimumDegree.Order(size, side, columns, rows, permutation);

        Assert.That(CountFill(size, columns, rows, permutation, side),
            Is.LessThan(CountFill(size, columns, rows, ignored, side)));
    }

    [Test]
    public void When_ColamdOnRandomPatterns_Expect_ValidPermutation()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            int size = 1 + (seed % 60);
            var (columns, rows) = RandomPattern(size, 3.0 / Math.Max(size, 1), seed, true);
            int[] permutation = new int[size];
            ColumnApproximateMinimumDegree.Order(size, columns, rows, permutation);
            AssertIsPermutation(permutation, size);
        }
    }

    [Test]
    public void When_ColamdOnDenserPatterns_Expect_ValidPermutation()
    {
        // Denser patterns force row merging to grow the storage and compact it.
        for (int seed = 0; seed < 10; seed++)
        {
            int size = 40 + seed;
            var (columns, rows) = RandomPattern(size, 0.15, 500 + seed, true);
            int[] permutation = new int[size];
            ColumnApproximateMinimumDegree.Order(size, columns, rows, permutation);
            AssertIsPermutation(permutation, size);
        }
    }

    [Test]
    public void When_ColamdOnDisconnectedPattern_Expect_ValidPermutation()
    {
        var (columns, rows) = Pattern(6, [(0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5)]);
        int[] permutation = new int[6];
        ColumnApproximateMinimumDegree.Order(6, columns, rows, permutation);
        AssertIsPermutation(permutation, 6);
    }

    [Test]
    public void When_ColamdOnArrowPattern_Expect_DenseColumnLast()
    {
        // The full row and column have to go last here as well.
        const int size = 30;
        var entries = new List<(int, int)>();
        for (int i = 0; i < size; i++)
        {
            entries.Add((i, i));
            entries.Add((i, size - 1));
            entries.Add((size - 1, i));
        }
        var (columns, rows) = Pattern(size, entries);

        int[] permutation = new int[size];
        ColumnApproximateMinimumDegree.Order(size, columns, rows, permutation);
        AssertIsPermutation(permutation, size);
        Assert.That(permutation[size - 1], Is.EqualTo(size - 1));
    }

    [Test]
    public void When_ColamdOnGridPattern_Expect_LessFillThanNaturalOrder()
    {
        const int side = 14;
        int size = side * side;
        var entries = new List<(int, int)>();
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int node = (y * side) + x;
                entries.Add((node, node));
                if (x > 0)
                {
                    entries.Add((node, node - 1));
                    entries.Add((node - 1, node));
                }
                if (y > 0)
                {
                    entries.Add((node, node - side));
                    entries.Add((node - side, node));
                }
            }
        }
        var (columns, rows) = Pattern(size, entries);

        int[] natural = new int[size];
        for (int i = 0; i < size; i++)
            natural[i] = i;
        int[] permutation = new int[size];
        ColumnApproximateMinimumDegree.Order(size, columns, rows, permutation);
        AssertIsPermutation(permutation, size);

        Assert.That(CountFill(size, columns, rows, permutation),
            Is.LessThan(CountFill(size, columns, rows, natural)));
    }

    /// <summary>
    /// Counts the fill-ins that symmetric elimination in the given order produces on the
    /// symmetrized pattern. Straightforward elimination-graph bookkeeping, meant for
    /// checking the ordering rather than for speed. The last nodes can be pins, which are not
    /// eliminated.
    /// </summary>
    private static int CountFill(int size, int[] columns, int[] rows, int[] permutation, int pins = 0)
    {
        var pattern = SymmetricPattern.Create(size, columns, rows);
        int[] position = new int[size];
        for (int k = 0; k < size; k++)
            position[permutation[k]] = k;

        var neighbours = new HashSet<int>[size];
        for (int k = 0; k < size; k++)
            neighbours[k] = [];
        for (int node = 0; node < size; node++)
        {
            for (int p = pattern.Pointers[node]; p < pattern.Pointers[node + 1]; p++)
                neighbours[position[node]].Add(position[pattern.Indices[p]]);
        }

        int original = neighbours.Sum(n => n.Count);
        for (int k = 0; k < size - pins; k++)
        {
            var later = neighbours[k].Where(v => v > k).ToArray();
            foreach (int a in later)
            {
                foreach (int b in later)
                {
                    if (a != b)
                        neighbours[a].Add(b);
                }
            }
        }
        return (neighbours.Sum(n => n.Count) - original) / 2;
    }

    [Test]
    public void When_AnalyzePartialOnRandomPatterns_Expect_OrderedInsideAndRestInPlace(
        [Values] KluOrdering ordering, [Values] bool blockTriangular)
    {
        var parameters = new KluParameters { Ordering = ordering, UseBlockTriangularForm = blockTriangular };
        for (int seed = 0; seed < 40; seed++)
        {
            int size = 5 + seed;
            int eliminated = size - 1 - (seed % 5);
            if (eliminated == 0)
                continue;
            var (columns, rows) = RandomPattern(size, 2.5 / size, seed, seed % 2 == 0);
            var symbolic = KluSymbolic.Analyze(size, eliminated, columns, rows, parameters);

            // The part that is eliminated should have the same blocks as if the rest didn't exist.
            // Only minimum degree looks at the rest for the order inside each block.
            var entries = new List<(int, int)>();
            for (int j = 0; j < eliminated; j++)
            {
                for (int p = columns[j]; p < columns[j + 1]; p++)
                {
                    if (rows[p] < eliminated)
                        entries.Add((rows[p], j));
                }
            }
            var (innerColumns, innerRows) = Pattern(eliminated, entries);
            var inner = KluSymbolic.Analyze(eliminated, innerColumns, innerRows, parameters);
            var rest = Enumerable.Range(eliminated, size - eliminated);
            int[][] Pivots(KluSymbolic result, int block) => [.. Enumerable
                .Range(inner.BlockStarts[block], inner.BlockStarts[block + 1] - inner.BlockStarts[block])
                .Select(k => new[] { result.RowPermutation[k], result.ColumnPermutation[k] })];

            Assert.Multiple(() =>
            {
                Assert.That(symbolic.Size, Is.EqualTo(size));
                Assert.That(symbolic.Eliminated, Is.EqualTo(eliminated));
                Assert.That(symbolic.RowPermutation.Skip(eliminated), Is.EqualTo(rest), $"seed {seed}");
                Assert.That(symbolic.ColumnPermutation.Skip(eliminated), Is.EqualTo(rest), $"seed {seed}");
                for (int block = 0; block < inner.Blocks; block++)
                {
                    if (ordering == KluOrdering.ApproximateMinimumDegree)
                        Assert.That(Pivots(symbolic, block), Is.EquivalentTo(Pivots(inner, block)), $"seed {seed}");
                    else
                        Assert.That(Pivots(symbolic, block), Is.EqualTo(Pivots(inner, block)), $"seed {seed}");
                }
                Assert.That(symbolic.StructurallySingular, Is.EqualTo(inner.StructurallySingular));
                Assert.That(symbolic.Blocks, Is.EqualTo(1));
                Assert.That(symbolic.BlockStarts, Is.EqualTo(new[] { 0, eliminated }));
                Assert.That(symbolic.LargestBlock, Is.EqualTo(eliminated));
            });
            AssertIsPermutation(symbolic.RowPermutation, size);
            AssertIsPermutation(symbolic.ColumnPermutation, size);
        }
    }

    [Test]
    public void When_AnalyzePartialOnLadderWithPins_Expect_LittleFill([Values] bool inRows, [Values] bool inColumns)
    {
        // Eliminating a chain from its ends drags all the pins along that it passes, so ignoring
        // the pins causes a lot of fill. The direction of their connections doesn't matter.
        if (!inRows && !inColumns)
            return;
        const int nodes = 1000;
        const int pins = 50;
        const int size = nodes + pins;
        var entries = new List<(int, int)>();
        for (int i = 0; i < nodes; i++)
        {
            entries.Add((i, i));
            if (i > 0)
            {
                entries.Add((i, i - 1));
                entries.Add((i - 1, i));
            }
        }
        for (int pin = 0; pin < pins; pin++)
        {
            int node = pin * (nodes - 1) / (pins - 1);
            if (inRows)
                entries.Add((nodes + pin, node));
            if (inColumns)
                entries.Add((node, nodes + pin));

            // Any order connects all pins to each other, so this doesn't count as fill
            for (int other = 0; other < pins; other++)
                entries.Add((nodes + pin, nodes + other));
        }
        var (columns, rows) = Pattern(size, entries);
        var symbolic = KluSymbolic.Analyze(size, nodes, columns, rows, new KluParameters());

        // Every node only has to connect to about 2 neighbors or pins when it is eliminated
        Assert.That(CountFill(size, columns, rows, symbolic.ColumnPermutation, pins), Is.LessThan(2 * nodes));
    }

    [Test]
    public void When_AnalyzePartialEliminatesEverything_Expect_SameAsFull()
    {
        var parameters = new KluParameters();
        for (int seed = 0; seed < 20; seed++)
        {
            int size = 5 + seed;
            var (columns, rows) = RandomPattern(size, 1.5 / size, seed, true);
            var expected = KluSymbolic.Analyze(size, columns, rows, parameters);
            var actual = KluSymbolic.Analyze(size, size, columns, rows, parameters);
            Assert.Multiple(() =>
            {
                Assert.That(expected.Eliminated, Is.EqualTo(size));
                Assert.That(actual.Eliminated, Is.EqualTo(size));
                Assert.That(actual.Blocks, Is.EqualTo(expected.Blocks));
                Assert.That(actual.BlockStarts, Is.EqualTo(expected.BlockStarts));
                Assert.That(actual.RowPermutation, Is.EqualTo(expected.RowPermutation));
                Assert.That(actual.ColumnPermutation, Is.EqualTo(expected.ColumnPermutation));
            });
        }
    }

    [Test]
    public void When_AnalyzePartialEliminatesNothing_Expect_NoBlocks()
    {
        var (columns, rows) = Pattern(2, [(0, 0), (1, 0), (1, 1)]);
        var symbolic = KluSymbolic.Analyze(2, 0, columns, rows, new KluParameters());
        Assert.Multiple(() =>
        {
            Assert.That(symbolic.Size, Is.EqualTo(2));
            Assert.That(symbolic.Eliminated, Is.EqualTo(0));
            Assert.That(symbolic.Blocks, Is.EqualTo(0));
            Assert.That(symbolic.BlockStarts, Is.EqualTo(new[] { 0 }));
            Assert.That(symbolic.RowPermutation, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(symbolic.ColumnPermutation, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(symbolic.StructurallySingular, Is.False);
        });
    }

    [Test]
    public void When_AnalyzePartialNeedsRemainingRowAsPivot_Expect_StructurallySingular()
    {
        // The full matrix is fine, but the first column only has an entry in the last row
        var (columns, rows) = Pattern(2, [(1, 0), (0, 1)]);
        Assert.Multiple(() =>
        {
            Assert.That(KluSymbolic.Analyze(2, columns, rows, new KluParameters()).StructurallySingular, Is.False);
            Assert.That(KluSymbolic.Analyze(2, 1, columns, rows, new KluParameters()).StructurallySingular, Is.True);
        });
    }

    [Test]
    [TestCase(-1)]
    [TestCase(3)]
    public void When_AnalyzePartialOutOfRange_Expect_Exception(int eliminated)
    {
        var (columns, rows) = Pattern(2, [(0, 0), (1, 1)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => KluSymbolic.Analyze(2, eliminated, columns, rows, new KluParameters()));
    }
}
