using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class IntegralContributionTests
{
    private const double _coefficient = 3.0;

    /// <summary>
    /// An entity that integrates a multiple of the first solution variable, and
    /// compares the contributions with the integrated value.
    /// </summary>
    private class ContributionTester() : Entity("integral")
    {
        public int Count { get; set; }

        public override IEntity Clone() => (IEntity)MemberwiseClone();

        public override void CreateBehaviors(ISimulation simulation)
        {
            var container = new BehaviorContainer(Name);
            container.Add(new TesterBehavior(new BindingContext(this, simulation, container), this));
            simulation.EntityBehaviors.Add(container);
        }
    }

    private class TesterBehavior : Behavior, IBiasingBehavior, ITimeBehavior
    {
        private readonly ContributionTester _tester;
        private readonly IBiasingSimulationState _biasing;
        private readonly IIntegrationMethod _method;
        private readonly ITimeSimulationState _time;
        private readonly IIntegral _integral;

        public TesterBehavior(IBindingContext context, ContributionTester tester)
            : base(context)
        {
            _tester = tester;
            _biasing = context.GetState<IBiasingSimulationState>();
            _method = context.GetState<IIntegrationMethod>();
            _time = context.GetState<ITimeSimulationState>();
            _integral = _method.CreateIntegral();
        }

        void ITimeBehavior.InitializeStates() => _integral.Derivative = 0.0;

        void IBiasingBehavior.Load()
        {
            if (_time.UseDc || _method.Time.Equals(0.0))
                return;

            double x = _biasing.Solution[1];
            Integrate(x);
            var linear = _integral.GetContributions(_coefficient);
            var general = _integral.GetContributions(_coefficient, x);

            // The integrated value is linear, so the contributions should also predict it for another value
            foreach (double value in new[] { x + 1.0, x })
            {
                Integrate(value);
                Assert.That(linear.Jacobian * value + linear.Rhs, Is.EqualTo(_integral.Value).Within(1e-12));
                Assert.That(general.Jacobian * value + general.Rhs, Is.EqualTo(_integral.Value).Within(1e-12));
            }
            _tester.Count++;
        }

        private void Integrate(double value)
        {
            _integral.Derivative = _coefficient * value;
            _integral.Integrate();
        }
    }

    private static IEnumerable<TestCaseData> Methods
    {
        get
        {
            yield return new TestCaseData(new Trapezoidal { InitialStep = 1e-6, StopTime = 1e-3 }).SetArgDisplayNames("Trapezoidal");
            yield return new TestCaseData(new Gear { InitialStep = 1e-6, StopTime = 1e-3 }).SetArgDisplayNames("Gear");
            yield return new TestCaseData(new FixedEuler { Step = 1e-5, StopTime = 1e-3 }).SetArgDisplayNames("FixedEuler");
            yield return new TestCaseData(new FixedTrapezoidal { Step = 1e-5, StopTime = 1e-3 }).SetArgDisplayNames("FixedTrapezoidal");
        }
    }

    [TestCaseSource(nameof(Methods))]
    public void When_IntegralContributions_Expect_IntegratedValue(TimeParameters method)
    {
        var tester = new ContributionTester();
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Sine(1, 1, 1e3)),
            tester);
        foreach (int _ in new Transient("tran", method).Run(ckt)) { }
        Assert.That(tester.Count, Is.GreaterThan(10));
    }
}
