using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Components.NoiseSources;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.Switches;

/// <summary>
/// Noise behavior for switches.
/// </summary>
/// <seealso cref="Frequency"/>
/// <seealso cref="INoiseBehavior"/>
[BehaviorFor(typeof(CurrentSwitch))]
[BehaviorFor(typeof(VoltageSwitch))]
[AddBehaviorIfNo(typeof(INoiseBehavior))]
[GeneratedParameters]
public partial class Noise : Frequency,
    INoiseBehavior
{
    private readonly INoiseSimulationState _noise;
    private readonly ITemperatureSimulationState _temperature;
    private readonly NoiseThermal _thermal;

    /// <inheritdoc/>
    [ParameterName("noise"), ParameterInfo("The total output noise density")]
    public double OutputNoiseDensity => _thermal.OutputNoiseDensity;

    /// <inheritdoc/>
    [ParameterName("onoise"), ParameterInfo("The total integrated output noise")]
    public double TotalOutputNoise => _thermal.TotalOutputNoise;

    /// <inheritdoc/>
    [ParameterName("inoise"), ParameterInfo("The total integrated input noise")]
    public double TotalInputNoise => _thermal.TotalInputNoise;

    /// <summary>
    /// Gets the thermal noise source of the switch.
    /// </summary>
    /// <value>
    /// The thermal noise source.
    /// </value>
    [ParameterName("thermal"), ParameterInfo("The thermal noise source")]
    public INoiseSource Thermal => _thermal;

    /// <summary>
    /// Initializes a new instance of the <see cref="Noise"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Noise(ISwitchBindingContext context)
        : base(context)
    {
        var state = context.GetState<IComplexSimulationState>();
        _noise = context.GetState<INoiseSimulationState>();
        _temperature = context.GetState<ITemperatureSimulationState>();
        _thermal = new NoiseThermal("r",
            state.GetSharedVariable(context.Nodes[0]),
            state.GetSharedVariable(context.Nodes[1]));
    }

    /// <inheritdoc/>
    void INoiseSource.Initialize()
    {
        _thermal.Initialize();
    }

    /// <inheritdoc />
    void INoiseBehavior.Load() { }

    /// <inheritdoc/>
    void INoiseBehavior.Compute()
    {
        // Switches do not have a temperature of their own
        _thermal.Compute(Conductance, _temperature.Temperature);

        // Update the integrated noise
        _thermal.Integrate(_noise);
    }
}
