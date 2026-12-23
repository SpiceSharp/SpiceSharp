using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class BreakpointsTests
{
    [Test]
    public void When_InsertingAtFront_Expect_SpacingToNext()
    {
        var breakpoints = new Breakpoints();
        breakpoints.SetBreakpoint(5.0);
        breakpoints.ClearBreakpoint();
        Assert.That(breakpoints.First, Is.EqualTo(5.0));

        breakpoints.SetBreakpoint(3.0);
        Assert.That(breakpoints.First, Is.EqualTo(3.0));
        Assert.That(breakpoints.Delta, Is.EqualTo(2.0));
    }

    [Test]
    public void When_InsertingAfterFront_Expect_SpacingToNext()
    {
        var breakpoints = new Breakpoints();
        breakpoints.SetBreakpoint(5.0);
        breakpoints.SetBreakpoint(3.0);
        Assert.That(breakpoints.First, Is.EqualTo(0.0));
        Assert.That(breakpoints.Delta, Is.EqualTo(3.0));
    }

    [TestCase(1e-14)]
    [TestCase(-1e-14)]
    public void When_NearlyIdenticalBreakpoints_Expect_NoTinyTimestep(double offset)
    {
        // The minimum timestep is 2e-14, so the breakpoints can't be told apart
        const double delay = 2e-4;
        var ckt = new Circuit(
            new VoltageSource("V1", "a", "0", new Pulse(0, 1, delay, 1e-5, 1e-5, 1e-4, 1)),
            new Resistor("R1", "a", "0", 1e3),
            new VoltageSource("V2", "b", "0", new Pulse(0, 1, delay + offset, 1e-5, 1e-5, 1e-4, 1)),
            new Resistor("R2", "b", "0", 1e3));
        var tran = new Transient("tran", new Trapezoidal { InitialStep = 1e-6, StopTime = 1e-3, MaxStep = 2e-5 });

        double previous = 0.0, smallest = double.PositiveInfinity;
        bool foundEnd = false;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            if (previous > 0.5 * delay)
                smallest = System.Math.Min(smallest, tran.Time - previous);
            previous = tran.Time;

            // The breakpoints that follow should still be found
            if (System.Math.Abs(tran.Time - (delay + 1.2e-4)) < 1e-12)
                foundEnd = true;
        }

        Assert.That(smallest, Is.GreaterThan(1e-9));
        Assert.That(foundEnd, Is.True);
    }
}
