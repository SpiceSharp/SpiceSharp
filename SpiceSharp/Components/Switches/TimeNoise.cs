using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Components.NoiseSources;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.Switches;

/// <summary>
/// Transient noise behavior for switches.
/// </summary>
/// <seealso cref="Accept"/>
/// <seealso cref="ITimeNoiseBehavior"/>
[BehaviorFor(typeof(CurrentSwitch))]
[BehaviorFor(typeof(VoltageSwitch))]
[AddBehaviorIfNo(typeof(ITimeNoiseBehavior))]
[GeneratedParameters]
public partial class TimeNoise : Accept,
    ITimeNoiseBehavior
{
    private readonly ITemperatureSimulationState _temperature;
    private readonly TimeNoiseThermal _on, _off;

    /// <inheritdoc/>
    public double NoiseDensity => Thermal.NoiseDensity;

    /// <inheritdoc/>
    /// <remarks>
    /// Implemented explicitly, because <see cref="Biasing.Current"/> is the deterministic current
    /// through the switch and this one is the noise current that is injected next to it.
    /// </remarks>
    double ITimeNoiseSource.Current => Thermal.Current;

    /// <summary>
    /// Gets the thermal noise source for the current state of the switch.
    /// </summary>
    /// <value>
    /// The thermal noise source.
    /// </value>
    [ParameterName("thermal"), ParameterInfo("The thermal noise source")]
    public ITimeNoiseSource Thermal => CurrentState ? _on : _off;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeNoise"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public TimeNoise(ISwitchBindingContext context)
        : base(context)
    {
        var biasing = context.GetState<IBiasingSimulationState>();
        var noise = context.GetState<ITimeNoiseSimulationState>();
        _temperature = context.GetState<ITemperatureSimulationState>();
        var pos = biasing.GetSharedVariable(context.Nodes[0]);
        var neg = biasing.GetSharedVariable(context.Nodes[1]);

        // The noise current is frozen before the timepoint is solved, but the switch can still toggle
        // while solving it. A single source would then inject the noise of the on conductance into the
        // off conductance, which can be a very large voltage. Each state has its own source instead.
        _on = new TimeNoiseThermal(Name.Combine("on"), noise, biasing, pos, neg);
        _off = new TimeNoiseThermal(Name.Combine("off"), noise, biasing, pos, neg);
    }

    /// <inheritdoc/>
    void ITimeNoiseBehavior.ProbeNoise()
    {
        // Switches do not have a temperature of their own
        double m = Parameters.ParallelMultiplier;
        _on.Compute(ModelTemperature.OnConductance * m, _temperature.Temperature);
        _off.Compute(ModelTemperature.OffConductance * m, _temperature.Temperature);

        // Both sources advance, such that they are up to date whenever the switch toggles
        _on.ProbeNoise();
        _off.ProbeNoise();
    }

    /// <inheritdoc/>
    protected override void Load()
    {
        base.Load();
        if (CurrentState)
            _on.InjectNoise();
        else
            _off.InjectNoise();
    }
}
