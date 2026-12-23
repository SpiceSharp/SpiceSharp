using NUnit.Framework;
using SpiceSharp.Simulations;
using System;
using System.Linq;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class LinearSweepTests
{
    [TestCase(0, 0.3, 0.1, 4)]
    [TestCase(0, 0.7, 0.1, 8)]
    [TestCase(0, 1.2, 0.4, 4)]
    [TestCase(0, 3.3, 1.1, 4)]
    [TestCase(0, -0.3, -0.1, 4)]
    [TestCase(0.3, 0, -0.1, 4)]
    [TestCase(-0.3, 0.3, 0.1, 7)]
    [TestCase(1000, 1000.3, 0.1, 4)]
    [TestCase(0, 1, 1e-6, 1000001)]
    [TestCase(0, 5, 1, 6)]
    [TestCase(2, 2, 1, 1)]
    public void When_WholeNumberOfSteps_Expect_FinalIncluded(double initial, double final, double delta, int count)
    {
        double[] points = new LinearSweep(initial, final, delta).ToArray();
        Assert.That(points.Length, Is.EqualTo(count));
        Assert.That(points[0], Is.EqualTo(initial));
        Assert.That(points[^1], Is.EqualTo(final));
        for (int i = 0; i < points.Length; i++)
        {
            if (Math.Abs(points[i] - (initial + i * delta)) > 1e-9)
                Assert.Fail($"Point {i} is {points[i]}");
        }
    }

    [TestCase(0, 0.35, 0.1, 4, 0.3)]
    [TestCase(0, 0.399, 0.1, 4, 0.3)]
    [TestCase(1, 0, -0.3, 4, 0.1)]
    public void When_PartialLastStep_Expect_StopBeforeFinal(double initial, double final, double delta, int count, double last)
    {
        double[] points = new LinearSweep(initial, final, delta).ToArray();
        Assert.That(points.Length, Is.EqualTo(count));
        Assert.That(points[^1], Is.EqualTo(last).Within(1e-12));
    }
}
