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

[TestFixture]
public class SamplerTests
{
    private IEnumerable<double> TimePoints
    {
        get
        {
            double time = 0;
            for (int i = 0; i < 100; i++)
            {
                yield return time;
                time += 1e-3;
            }    
        }
    }

    [Test]
    public void When_Transient_Expect_Reference()
    {
        IEnumerator<double> refPoints = TimePoints.GetEnumerator();
        var tran = new Transient("tran", 1e-6, 1);
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Sine(0, 1, 100)),
            new Sampler("Sampler1", TimePoints, (sender, args) =>
            {
                if (!refPoints.MoveNext())
                    throw new SpiceSharpException("Reference points already ended");
                Assert.That(refPoints.Current, Is.EqualTo(tran.Time).Within(1e-9));
            }));
        tran.RunToEnd(ckt);

        // Make sure we went through all our reference points
        Assert.That(refPoints.MoveNext(), Is.False);
    }

    [TestCaseSource(nameof(Nested))]
    public void When_NestedTransient_Expect_Reference(Func<IEntity, IEntity> nest)
    {
        // The timestep can grow up to 20ms here, so the points are only hit if the timestep is truncated
        var tran = new Transient("tran", 1e-6, 1);
        var actual = new List<double>();
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "0", 1e3),
            nest(new Sampler("Sampler1", TimePoints, (sender, args) => actual.Add(tran.Time))));
        tran.RunToEnd(ckt);

        Assert.That(actual, Is.EqualTo(TimePoints.ToArray()).Within(1e-9));
    }

    public static IEnumerable<TestCaseData> Nested
    {
        get
        {
            static IEntity Subcircuit(string name, IEntity entity, bool localSolver)
            {
                // The resistor makes sure that there is something to solve for a local solver
                var definition = new SubcircuitDefinition(new Circuit(
                    new Resistor("R1", "a", "b", 1e3),
                    new Resistor("R2", "b", "0", 1e3),
                    entity), "a");
                var subckt = new Subcircuit(name, definition, "in");
                subckt.Parameters.LocalSolver = localSolver;
                return subckt;
            }
            static IEntity Distributed(IEntity entity)
            {
                var parallel = new Parallel("P1", entity);
                parallel.Parameters.WorkDistributors.Add(typeof(ITruncatingBehavior), new MinimumWorkDistributor());
                return parallel;
            }

            yield return new TestCaseData((Func<IEntity, IEntity>)(e => Subcircuit("X1", e, false))).SetArgDisplayNames("subcircuit");
            yield return new TestCaseData((Func<IEntity, IEntity>)(e => Subcircuit("X1", e, true))).SetArgDisplayNames("subcircuit with local solver");
            yield return new TestCaseData((Func<IEntity, IEntity>)(e => new Parallel("P1", e))).SetArgDisplayNames("parallel");
            yield return new TestCaseData((Func<IEntity, IEntity>)Distributed).SetArgDisplayNames("parallel with work distributor");
            yield return new TestCaseData((Func<IEntity, IEntity>)(e => new Parallel("P1", Subcircuit("X1", e, false)))).SetArgDisplayNames("subcircuit in parallel");
        }
    }

    [TestCaseSource(nameof(Containers))]
    public void When_NestedTruncating_Expect_Minimum(Func<IEntity[], IEntity> nest)
    {
        // Both methods should return the smallest timestep of all entities
        var tran = new Transient("tran", 1e-6, 1e-3);
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            nest([
                new Resistor("R1", "in", "0", 1e3),
                new Truncator("T1", 3.0, 5.0),
                new Truncator("T2", 2.0, 7.0),
                new Truncator("T3", 4.0, 6.0)]));
        tran.RunToEnd(ckt);

        var behavior = tran.EntityBehaviors["N1"].GetValue<ITruncatingBehavior>();
        Assert.That(behavior.Prepare(), Is.EqualTo(2.0));
        Assert.That(behavior.Evaluate(), Is.EqualTo(5.0));
    }

    public static IEnumerable<TestCaseData> Containers
    {
        get
        {
            static IEntity Subcircuit(IEntity[] entities)
                => new Subcircuit("N1", new SubcircuitDefinition(new Circuit(entities), "in"), "in");
            static IEntity Distributed(IEntity[] entities)
            {
                var parallel = new Parallel("N1", entities);
                parallel.Parameters.WorkDistributors.Add(typeof(ITruncatingBehavior), new MinimumWorkDistributor());
                return parallel;
            }

            yield return new TestCaseData((Func<IEntity[], IEntity>)Subcircuit).SetArgDisplayNames("subcircuit");
            yield return new TestCaseData((Func<IEntity[], IEntity>)(e => new Parallel("N1", e))).SetArgDisplayNames("parallel");
            yield return new TestCaseData((Func<IEntity[], IEntity>)Distributed).SetArgDisplayNames("parallel with work distributor");
        }
    }

    /// <summary>
    /// An entity that truncates the timestep to fixed values.
    /// </summary>
    private class Truncator(string name, double prepare, double evaluate) : Entity(name)
    {
        private class TruncatorBehavior(string name, double prepare, double evaluate) : Behavior(name),
            ITruncatingBehavior
        {
            double ITruncatingBehavior.Prepare() => prepare;
            double ITruncatingBehavior.Evaluate() => evaluate;
        }

        public override void CreateBehaviors(ISimulation simulation)
        {
            simulation.EntityBehaviors.Add(new BehaviorContainer(Name)
            {
                new TruncatorBehavior(Name, prepare, evaluate)
            });
        }

        public override IEntity Clone() => new Truncator(Name, prepare, evaluate);
    }

    /// <summary>
    /// A work distributor that combines timesteps by taking the smallest one.
    /// </summary>
    private class MinimumWorkDistributor : IWorkDistributor<double>
    {
        public void Execute(IReadOnlyList<Action> methods)
        {
            foreach (var method in methods)
                method();
        }

        public double Execute(IReadOnlyList<Func<double>> methods)
            => methods.AsParallel().Select(method => method()).Min();
    }
}
