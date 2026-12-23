using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;

namespace SpiceSharp.Components.Subcircuits;

/// <summary>
/// An <see cref="ITimeBehavior"/> for a <see cref="SubcircuitDefinition"/>.
/// </summary>
/// <seealso cref="SubcircuitBehavior{T}" />
/// <seealso cref="ITimeBehavior" />
[BehaviorFor(typeof(Subcircuit))]
public class Time : Biasing,
    ITimeBehavior
{
    private readonly ITimeSimulationState _time;
    private BehaviorList<ITimeBehavior> _behaviors;

    /// <summary>
    /// Initializes a new instance of the <see cref="Time"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    public Time(SubcircuitBindingContext context)
        : base(context)
    {
        _time = context.GetState<ITimeSimulationState>();
    }

    /// <inheritdoc />
    public override void FetchBehaviors(SubcircuitBindingContext context)
    {
        base.FetchBehaviors(context);
        _behaviors = context.GetBehaviors<ITimeBehavior>();
    }

    /// <inheritdoc/>
    void ITimeBehavior.InitializeStates()
    {
        // Without an operating point, the local solution is still the one of a previous execution
        if (_time.UseIc)
            ResetLocalSolution();

        foreach (var behavior in _behaviors)
            behavior.InitializeStates();
    }
}
