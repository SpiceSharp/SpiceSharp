using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class MinimumTimestepTests
{
    private const double _minStep = 1e-6;

    /// <summary>
    /// An entity that limits the timestep, and keeps track of all timesteps that were tried.
    /// </summary>
    private class Truncator(Func<double, double> truncate) : Entity("truncator")
    {
        public Func<double, double> Truncate { get; } = truncate;

        public List<double> Timesteps { get; } = [];

        public override IEntity Clone() => (IEntity)MemberwiseClone();

        public override void CreateBehaviors(ISimulation simulation)
        {
            var container = new BehaviorContainer(Name);
            container.Add(new TruncatorBehavior(new BindingContext(this, simulation, container), this));
            simulation.EntityBehaviors.Add(container);
        }
    }

    private class TruncatorBehavior : Behavior, IIntegrationState, ITruncatable
    {
        private readonly Truncator _truncator;
        private readonly IIntegrationMethod _method;

        public TruncatorBehavior(IBindingContext context, Truncator truncator)
            : base(context)
        {
            _truncator = truncator;
            _method = context.GetState<IIntegrationMethod>();
            _method.RegisterState(this);
        }

        void IIntegrationState.InitializeHistory() { }

        void IIntegrationState.Accept() { }

        double ITruncatable.Truncate()
        {
            double delta = _method.GetPreviousTimestep(0);
            _truncator.Timesteps.Add(delta);
            return _truncator.Truncate(delta);
        }
    }

    private static IEnumerable<TestCaseData> Methods
    {
        get
        {
            yield return new TestCaseData(new Trapezoidal { InitialStep = 1e-5, StopTime = 1e-3, MinStep = _minStep }).SetArgDisplayNames("Trapezoidal");
            yield return new TestCaseData(new Gear { InitialStep = 1e-5, StopTime = 1e-3, MinStep = _minStep }).SetArgDisplayNames("Gear");
        }
    }

    private static void Run(TimeParameters method, Truncator truncator)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "0", 1e3),
            truncator);
        foreach (int _ in new Transient("tran", method).Run(ckt)) { }
    }

    [TestCaseSource(nameof(Methods))]
    public void When_AlwaysInaccurate_Expect_TimestepTooSmallException(TimeParameters method)
    {
        var truncator = new Truncator(delta => delta / 3.0);
        Assert.Throws<TimestepTooSmallException>(() => Run(method, truncator));

        // The minimum timestep should be tried exactly once, and nothing below it
        Assert.That(truncator.Timesteps.Min(), Is.EqualTo(_minStep));
        Assert.That(truncator.Timesteps.Count(delta => delta == _minStep), Is.EqualTo(1));
    }

    [TestCaseSource(nameof(Methods))]
    public void When_AccurateAtMinimumTimestep_Expect_NoException(TimeParameters method)
    {
        // The proposed timestep is too small, but the minimum timestep turns out to be good enough
        var truncator = new Truncator(delta => delta > _minStep ? _minStep / 100.0 : double.PositiveInfinity);
        Run(method, truncator);
        Assert.That(truncator.Timesteps.Min(), Is.EqualTo(_minStep));
    }
}
