using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests for the convergence of mosfets that are initially off, for all mosfet levels.
/// </summary>
[TestFixture]
public class MosfetOffTests : Framework
{
    /// <summary>
    /// The state of a mosfet right after it was loaded.
    /// </summary>
    private record LoadResult(IterationModes Mode, double Vgs, double Vds, double Vbs, bool IsLimited, bool IsConvergent);

    /// <summary>
    /// An entity that tracks the state of mosfet "M1" for each iteration. It needs to be loaded after the mosfet.
    /// </summary>
    private class LoadTracker(List<LoadResult> results) : Entity("tracker")
    {
        private class Tracker(string name, ISimulation simulation, List<LoadResult> results) : Behavior(name), IBiasingBehavior
        {
            private readonly IIterationSimulationState _iteration = simulation.GetState<IIterationSimulationState>();
            private readonly IBiasingSimulationState _state = simulation.GetState<IBiasingSimulationState>();

            void IBiasingBehavior.Load()
            {
                // The source is grounded, so without limiting vbs is the bulk voltage
                var mos = simulation.EntityBehaviors["M1"];
                double vbs = mos.GetProperty<double>("vbs");
                bool isLimited = Math.Abs(vbs - _state.GetSharedVariable("b").Value) > 1e-9;
                results.Add(new(_iteration.Mode, mos.GetProperty<double>("vgs"), mos.GetProperty<double>("vds"), vbs, isLimited, _iteration.IsConvergent));
            }
        }

        public override void CreateBehaviors(ISimulation simulation)
        {
            simulation.EntityBehaviors.Add(new BehaviorContainer(Name)
            {
                new Tracker(Name, simulation, results)
            });
        }

        public override IEntity Clone() => new LoadTracker(results);
    }

    private static List<LoadResult> Run(int level, bool off, bool transient = false)
    {
        Component mos = level switch
        {
            1 => new Mosfet1("M1") { Model = "MM" },
            2 => new Mosfet2("M1") { Model = "MM" },
            _ => new Mosfet3("M1") { Model = "MM" },
        };
        mos.Connect("d", "g", "0", "b");
        mos.SetParameter("off", off);
        IEntity model = level switch
        {
            1 => new Mosfet1Model("MM"),
            2 => new Mosfet2Model("MM"),
            _ => new Mosfet3Model("MM"),
        };
        model.SetParameter("nmos", true);
        model.SetParameter("vto", 1.0);
        model.SetParameter("kp", 1e-4);

        // The bulk junction is forward biased, such that its voltage needs limiting
        var results = new List<LoadResult>();
        var ckt = new Circuit(
            new VoltageSource("Vd", "d", "0", 5.0),
            new VoltageSource("Vg", "g", "0", 2.0),
            new VoltageSource("Vb", "in", "0", 5.0),
            new Resistor("Rb", "in", "b", 1e3),
            mos, model,
            new LoadTracker(results));
        if (transient)
        {
            // Only keep the iterations for the operating point
            foreach (int _ in new Transient("tran", 1e-9, 1e-8).Run(ckt, Transient.ExportOperatingPoint))
                return [.. results];
        }
        else
        {
            foreach (int _ in new OP("op").Run(ckt, OP.ExportOperatingPoint)) { }
        }
        return results;
    }

    [Test]
    public void When_JunctionLimited_Expect_NotConvergent([Values(1, 2, 3)] int level, [Values] bool off)
    {
        var mode = off ? IterationModes.Float : IterationModes.Fix;
        var limited = Run(level, off).Where(r => r.Mode == mode && r.IsLimited).ToList();
        Assert.That(limited, Is.Not.Empty);
        Assert.That(limited.Select(r => r.IsConvergent), Is.All.False);
    }

    [Test]
    public void When_OffAndFixed_Expect_Convergent([Values(1, 2, 3)] int level)
    {
        // The device is kept off here, which should not keep the other devices from converging
        var results = Run(level, true).Where(r => r.Mode == IterationModes.Fix).ToList();
        Assert.That(results, Is.Not.Empty);
        Assert.That(results.Select(r => r.IsConvergent), Is.All.True);
    }

    [Test]
    public void When_TransientOperatingPoint_Expect_SameIterationsAsOP([Values(1, 2, 3)] int level, [Values] bool off)
    {
        // The operating point of a transient should start from the same initial voltages as OP
        var expected = Run(level, off);
        Assert.That(expected[0].Mode, Is.EqualTo(IterationModes.Junction));
        Assert.That(expected[0].Vgs, Is.EqualTo(off ? 0.0 : 1.0).Within(1e-9));
        Assert.That(Run(level, off, true), Is.EqualTo(expected));
    }
}
