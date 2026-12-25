using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpiceSharp.Algebra;

namespace SpiceSharpTest.Algebra;

[TestFixture]
public class SparseVectorTests
{
    [Test]
    public void When_SwappingVectorElements_Expect_Reference()
    {
        // Test swapping of elements in all possible combinations

        for (int i = 0; i < 32; i++)
        {
            // Setup
            var vector = new SparseVector<double>(5);
            int fill = i;
            for (int k = 1; k <= 5; k++)
            {
                if ((fill & 0x01) != 0)
                    vector[k] = k;
                fill = (fill >> 1) & 0b011111;
            }

            // Swap rows
            vector.SwapElements(2, 4);

            // Check
            fill = i;
            for (int k = 1; k <= 5; k++)
            {
                int realk = k;
                if (k == 2)
                    realk = 4;
                else if (k == 4)
                    realk = 2;

                if ((fill & 0x01) != 0)
                    Assert.That(vector[realk], Is.EqualTo(k).Within(1e-12));
                else
                    Assert.That(vector.FindElement(realk), Is.Null);
                fill = (fill >> 1) & 0b011111;
            }
        }
    }

    [Test]
    [TestCase(1), TestCase(2), TestCase(3)]
    public void When_RemoveElement_Expect_Reference(int index)
    {
        var vector = new SparseVector<double>();
        vector.GetElement(1).Value = 1;
        vector.GetElement(2).Value = 2;
        vector.GetElement(3).Value = 3;

        vector.RemoveElement(index);

        for (int i = 1; i <= 3; i++)
        {
            if (i == index)
                Assert.That(vector.FindElement(i), Is.EqualTo(null));
            else
                Assert.That(vector.FindElement(i).Value, Is.EqualTo(i));
        }
    }

    [Test]
    public void When_SwappingOutsideVector_Expect_Expanded()
    {
        var vector = new SparseVector<double>();
        vector.GetElement(2).Value = 3.0;
        vector.SwapElements(5, 2);
        Assert.That(vector.Length, Is.EqualTo(5));
        Assert.That(vector[2], Is.EqualTo(0.0));
        Assert.That(vector[5], Is.EqualTo(3.0));
    }

    [Test]
    public void When_MovingElements_Expect_ElementCount()
    {
        // The trashcan element is counted as well
        var vector = new SparseVector<double>();
        vector.GetElement(1);
        vector.GetElement(3);
        vector.SwapElements(1, 5);
        Assert.That(vector.ElementCount, Is.EqualTo(3));
        vector.SwapElements(2, 5);
        Assert.That(vector.ElementCount, Is.EqualTo(3));
        vector.RemoveElement(2);
        Assert.That(vector.ElementCount, Is.EqualTo(2));
    }

    [Test]
    public void When_RandomOperations_Expect_Reference([Values(5, 100, 1000)] int size, [Values(1, 2, 3)] int seed)
    {
        // Compare to a sorted dictionary of the elements
        var random = new Random(seed);
        var vector = new SparseVector<double>();
        var reference = new SortedDictionary<int, Element<double>>();
        for (int i = 0; i < 3000; i++)
        {
            int index = random.Next(1, size + 1);
            switch (random.Next(5))
            {
                case 0:
                case 1:
                    var element = vector.GetElement(index);
                    if (reference.TryGetValue(index, out var expected))
                        Assert.That(element, Is.SameAs(expected));
                    else
                        reference.Add(index, element);
                    break;

                case 2:
                    Assert.That(vector.RemoveElement(index), Is.EqualTo(reference.Remove(index)));
                    break;

                default:
                    int other = random.Next(1, size + 1);
                    vector.SwapElements(index, other);
                    reference.Remove(index, out var first);
                    reference.Remove(other, out var second);
                    if (first != null)
                        reference[other] = first;
                    if (second != null)
                        reference[index] = second;
                    break;
            }

            Assert.That(vector.FindElement(index), Is.SameAs(reference.GetValueOrDefault(index)));
            if (i % 10 == 0)
                CheckLinks(vector, reference);
        }
        CheckLinks(vector, reference);

        // Everything should be gone
        vector.Clear();
        reference.Clear();
        CheckLinks(vector, reference);
        for (int i = 1; i <= size; i++)
            Assert.That(vector.FindElement(i), Is.Null);
    }

    private static void CheckLinks(SparseVector<double> vector, SortedDictionary<int, Element<double>> reference)
    {
        Assert.That(vector.ElementCount, Is.EqualTo(reference.Count + 1));
        ISparseVectorElement<double> last = null, current = vector.GetFirstInVector();
        foreach (var pair in reference)
        {
            Assert.That(current, Is.SameAs(pair.Value));
            Assert.That(current.Index, Is.EqualTo(pair.Key));
            Assert.That(current.Above, Is.SameAs(last));
            last = current;
            current = current.Below;
        }
        Assert.That(current, Is.Null);
        Assert.That(vector.GetLastInVector(), Is.SameAs(last));
    }
}
