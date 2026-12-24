using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System.Linq;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for truncating timesteps with the Gear method, based on the node voltages.
/// </summary>
[TestFixture]
public class GearNodeTruncationTests
{
    private static int CountPoints(Circuit ckt, double lteRelTol, double lteAbsTol)
    {
        var tran = new Transient("tran", new Gear
        {
            InitialStep = 1e-6,
            StopTime = 1e-3,
            TruncateNodes = true,
            LteRelTol = lteRelTol,
            LteAbsTol = lteAbsTol
        });
        return tran.Run(ckt, Transient.ExportTransient).Count();
    }

    [Test]
    public void When_LteTolerancesTightened_Expect_MoreTimepoints()
    {
        Circuit Create() => new(
            new VoltageSource("V1", "in", "0", new Sine(0.0, 1.0, 1e3)),
            new Resistor("R1", "in", "0", 1e3));
        int reference = CountPoints(Create(), 1e-3, 1e-3);
        Assert.That(CountPoints(Create(), 1e-3, 1e-6), Is.GreaterThan(reference));
        Assert.That(CountPoints(Create(), 1e-6, 1e-6), Is.GreaterThan(2 * reference));
    }

    [Test]
    public void When_OnlyCurrentsChange_Expect_NoTruncation()
    {
        // The only node is always at 0 V
        Circuit Create() => new(
            new CurrentSource("I1", "0", "a", new Sine(0.0, 1.0, 1e3)),
            new VoltageSource("V1", "a", "0", 0.0));
        Assert.That(CountPoints(Create(), 1e-6, 1e-6), Is.EqualTo(CountPoints(Create(), 1.0, 1.0)));
    }
}
