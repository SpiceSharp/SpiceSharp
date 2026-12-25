using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class TruncationAllocationTests
{
    /// <summary>
    /// An entity that measures how much memory is allocated by truncating states.
    /// </summary>
    private class TruncationTester() : Entity("truncation")
    {
        public int Count { get; set; }

        public long Allocated { get; set; }

        public override IEntity Clone() => (IEntity)MemberwiseClone();

        public override void CreateBehaviors(ISimulation simulation)
        {
            var container = new BehaviorContainer(Name);
            container.Add(new TesterBehavior(new BindingContext(this, simulation, container), this));
            simulation.EntityBehaviors.Add(container);
        }
    }

    private class TesterBehavior : Behavior, IBiasingBehavior, ITimeBehavior, IAcceptBehavior
    {
        private readonly TruncationTester _tester;
        private readonly IBiasingSimulationState _biasing;
        private readonly IIntegrationMethod _method;
        private readonly ITimeSimulationState _time;
        private readonly IDerivative _derivative;
        private readonly IIntegral _integral;

        public TesterBehavior(IBindingContext context, TruncationTester tester)
            : base(context)
        {
            _tester = tester;
            _biasing = context.GetState<IBiasingSimulationState>();
            _method = context.GetState<IIntegrationMethod>();
            _time = context.GetState<ITimeSimulationState>();
            _derivative = _method.CreateDerivative();
            _integral = _method.CreateIntegral();
        }

        void ITimeBehavior.InitializeStates()
        {
            _derivative.Value = _biasing.Solution[1];
            _integral.Derivative = _biasing.Solution[1];
        }

        void IBiasingBehavior.Load()
        {
            if (_time.UseDc || _method.Time.Equals(0.0))
                return;
            _derivative.Value = _biasing.Solution[1];
            _derivative.Derive();
            _integral.Derivative = _biasing.Solution[1];
            _integral.Integrate();
        }

        void IAcceptBehavior.Probe()
        {
        }

        void IAcceptBehavior.Accept()
        {
            if (_method.Time.Equals(0.0))
                return;
            var derivative = (ITruncatable)_derivative;
            var integral = (ITruncatable)_integral;
            long start = GC.GetAllocatedBytesForCurrentThread();
            derivative.Truncate();
            integral.Truncate();
            _tester.Allocated += GC.GetAllocatedBytesForCurrentThread() - start;
            _tester.Count++;
        }
    }

    private static IEnumerable<TestCaseData> Methods
    {
        get
        {
            yield return new TestCaseData(new Trapezoidal { InitialStep = 1e-6, StopTime = 1e-3 }).SetArgDisplayNames("Trapezoidal");
            yield return new TestCaseData(new Gear { InitialStep = 1e-6, StopTime = 1e-3 }).SetArgDisplayNames("Gear");
        }
    }

    [TestCaseSource(nameof(Methods))]
    public void When_Truncating_Expect_NoAllocations(TimeParameters method)
    {
        var tester = new TruncationTester();
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Sine(1, 1, 1e3)),
            tester);
        foreach (int _ in new Transient("tran", method).Run(ckt)) { }
        Assert.That(tester.Count, Is.GreaterThan(10));
        Assert.That(tester.Allocated, Is.Zero);
    }
}
