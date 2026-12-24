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
public class IntegrationStateTests
{
    private const double _initial = 10.0;

    /// <summary>
    /// An entity that tracks the timepoint in a registered state.
    /// </summary>
    private class StateTester(int length) : Entity("state")
    {
        public Behavior Tester { get; private set; }

        public override IEntity Clone() => (IEntity)MemberwiseClone();

        public override void CreateBehaviors(ISimulation simulation)
        {
            var eb = new BehaviorContainer(Name);
            Tester = new Behavior(new BindingContext(this, simulation, eb), length);
            eb.Add(Tester);
            simulation.EntityBehaviors.Add(eb);
        }

        public class Behavior : SpiceSharp.Behaviors.Behavior, IBiasingBehavior, ITimeBehavior
        {
            private readonly IIntegrationMethod _method;
            private readonly ITimeSimulationState _time;
            private readonly int _length;

            public StateValue<double> State { get; }

            /// <summary>
            /// Gets the previous values that were seen for each probed timepoint.
            /// </summary>
            public SortedDictionary<double, double[]> Previous { get; } = [];

            public Behavior(IBindingContext context, int length)
                : base(context)
            {
                _length = length;
                _method = context.GetState<IIntegrationMethod>();
                _time = context.GetState<ITimeSimulationState>();
                State = new StateValue<double>(length);
                _method.RegisterState(State);
            }

            void ITimeBehavior.InitializeStates()
            {
                State.Value = _initial;
            }

            void IBiasingBehavior.Load()
            {
                if (_time.UseDc)
                    return;
                State.Value = _initial + _method.Time;
                var previous = new double[_length - 1];
                for (int i = 1; i < _length; i++)
                    previous[i - 1] = State.GetPreviousValue(i);
                Previous[_method.Time] = previous;
            }
        }
    }

    private static IEnumerable<TimeParameters> Methods()
    {
        yield return new Trapezoidal { InitialStep = 1e-3, StopTime = 1e-1 };
        yield return new Gear { InitialStep = 1e-3, StopTime = 1e-1 };
        yield return new FixedEuler { Step = 1e-3, StopTime = 1e-1 };
        yield return new FixedTrapezoidal { Step = 1e-3, StopTime = 1e-1 };
    }

    [Test]
    public void When_RegisteredState_Expect_InitializedHistory(
        [ValueSource(nameof(Methods))] TimeParameters method,
        [Values(2, 3, 5)] int length)
    {
        var tester = new StateTester(length);
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "0", 1.0),
            tester);
        var tran = new Transient("tran", method);

        void Check(IEnumerable<int> run)
        {
            // The accepted timepoints, starting with t = 0
            var accepted = new List<double>();
            foreach (int _ in run)
                accepted.Add(tran.Time);
            Assert.That(accepted.Count, Is.GreaterThan(length));

            for (int n = 1; n < accepted.Count; n++)
            {
                double[] previous = tester.Tester.Previous[accepted[n]];
                for (int i = 1; i < length; i++)
                {
                    // Everything before t = 0 is equal to the initial value
                    double expected = _initial + (n - i > 0 ? accepted[n - i] : 0.0);
                    Assert.That(previous[i - 1], Is.EqualTo(expected), $"Point {n}, {i} points back");
                }
            }
            tester.Tester.Previous.Clear();
        }
        Check(tran.Run(ckt, Transient.ExportTransient));

        // The history of the first run should not be visible in the second run
        Check(tran.Rerun(Transient.ExportTransient));
    }
}
