using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.Switches;

/// <summary>
/// Accepting behavior for switches.
/// </summary>
/// <seealso cref="Biasing"/>
/// <seealso cref="IAcceptBehavior"/>
[BehaviorFor(typeof(CurrentSwitch))]
[BehaviorFor(typeof(VoltageSwitch))]
[AddBehaviorIfNo(typeof(IAcceptBehavior))]
[GeneratedParameters]
public partial class Accept : Biasing,
    IAcceptBehavior,
    ITimeBehavior
{
    private readonly ITimeSimulationState _time;

    /// <summary>
    /// Initializes a new instance of the <see cref="Accept" /> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Accept(ISwitchBindingContext context)
        : base(context)
    {
        context.TryGetState(out _time);
    }

    /// <inheritdoc/>
    void ITimeBehavior.InitializeStates()
    {
        // Without an operating point, the state is still the one of a previous execution
        if (_time != null && _time.UseIc)
            ResetState();
    }

    /// <inheritdoc/>
    void IAcceptBehavior.Probe()
    {
        // The last timepoint may have been rejected, so go back to the last accepted state
        UseOldState = true;
        PreviousState = AcceptedState;
        CurrentState = AcceptedState;
    }

    /// <inheritdoc/>
    void IAcceptBehavior.Accept()
    {
        AcceptedState = CurrentState;
    }
}
