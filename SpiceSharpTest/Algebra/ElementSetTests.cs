using NUnit.Framework;
using SpiceSharp.Algebra;
using System;
using System.Linq;
using System.Numerics;

namespace SpiceSharpTest.Algebra;

[TestFixture]
public class ElementSetTests
{
    private const int Size = 12;

    private static readonly Action<ElementSet<double>>[] _adds =
    [
        s => s.Add(1),
        s => s.Add(1, 2),
        s => s.Add(1, 2, 3),
        s => s.Add(1, 2, 3, 4),
        s => s.Add(1, 2, 3, 4, 5),
        s => s.Add(1, 2, 3, 4, 5, 6),
        s => s.Add(1, 2, 3, 4, 5, 6, 7),
        s => s.Add(1, 2, 3, 4, 5, 6, 7, 8),
        s => s.Add(1, 2, 3, 4, 5, 6, 7, 8, 9),
        s => s.Add(1, 2, 3, 4, 5, 6, 7, 8, 9, 10),
        s => s.Add(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)
    ];

    private static ElementSet<T> Create<T>(ISparseSolver<T> solver, out Element<T>[] elements)
    {
        // Two thirds matrix elements, and the rest are right-hand side elements
        var matrix = Enumerable.Range(1, 8).Select(i => new MatrixLocation(i, i)).ToArray();
        var rhs = Enumerable.Range(1, Size - 8).ToArray();
        var set = new ElementSet<T>(solver, matrix, rhs);
        elements = [.. matrix.Select(solver.GetElement), .. rhs.Select(solver.GetElement)];
        return set;
    }

    [Test]
    public void When_AddValues_Expect_ElementsInOrder([Range(1, 11)] int count)
    {
        var set = Create(new SparseRealSolver(), out var elements);

        // Do it twice to make sure that the values are added, and not just copied
        _adds[count - 1](set);
        _adds[count - 1](set);

        double[] expected = [.. Enumerable.Range(1, Size).Select(i => i <= count ? 2.0 * i : 0.0)];
        Assert.That(elements.Select(e => e.Value), Is.EqualTo(expected));
    }

    [Test]
    public void When_AddComplexValues_Expect_ElementsInOrder()
    {
        var set = Create(new SparseComplexSolver(), out var elements);
        set.Add(1, new Complex(2, 3), -Complex.ImaginaryOne);
        Assert.That(elements.Take(4).Select(e => e.Value),
            Is.EqualTo(new[] { new Complex(1, 0), new Complex(2, 3), new Complex(0, -1), Complex.Zero }));
    }

    [Test]
    public void When_AddUpToTenValues_Expect_NoAllocations([Range(1, 10)] int count)
    {
        var set = Create(new SparseRealSolver(), out _);
        var add = _adds[count - 1];
        add(set);

        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
            add(set);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - start, Is.Zero);
    }
}
