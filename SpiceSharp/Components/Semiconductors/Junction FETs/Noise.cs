using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Components.NoiseSources;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.JFETs;

/// <summary>
/// Noise behavior for a <see cref="JFET"/>.
/// </summary>
/// <seealso cref="Frequency"/>
/// <seealso cref="INoiseBehavior"/>
[BehaviorFor(typeof(JFET)), AddBehaviorIfNo(typeof(INoiseBehavior))]
[GeneratedParameters]
public partial class Noise : Frequency,
    INoiseBehavior
{
    private readonly INoiseSimulationState _state;
    private readonly NoiseThermal _rd, _rs, _id;
    private readonly NoiseGain _flicker;

    /// <inheritdoc/>
    [ParameterName("noise"), ParameterInfo("The total output noise density")]
    public double OutputNoiseDensity => _rd.OutputNoiseDensity + _rs.OutputNoiseDensity + _id.OutputNoiseDensity + _flicker.OutputNoiseDensity;

    /// <inheritdoc/>
    [ParameterName("onoise"), ParameterInfo("The total integrated output noise")]
    public double TotalOutputNoise => _rd.TotalOutputNoise + _rs.TotalOutputNoise + _id.TotalOutputNoise + _flicker.TotalOutputNoise;

    /// <inheritdoc/>
    [ParameterName("inoise"), ParameterInfo("The total integrated input noise")]
    public double TotalInputNoise => _rd.TotalInputNoise + _rs.TotalInputNoise + _id.TotalInputNoise + _flicker.TotalInputNoise;

    /// <summary>
    /// Gets the thermal noise source of the drain resistor.
    /// </summary>
    /// <value>
    /// The thermal noise source.
    /// </value>
    [ParameterName("rd"), ParameterInfo("The thermal noise of the drain resistor")]
    public INoiseSource ThermalDrain => _rd;

    /// <summary>
    /// Gets the thermal noise source of the source resistor.
    /// </summary>
    /// <value>
    /// The thermal noise source.
    /// </value>
    [ParameterName("rs"), ParameterInfo("The thermal noise of the source resistor")]
    public INoiseSource ThermalSource => _rs;

    /// <summary>
    /// Gets the thermal noise source of the channel.
    /// </summary>
    /// <value>
    /// The channel noise source.
    /// </value>
    [ParameterName("id"), ParameterInfo("The channel noise of the drain current")]
    public INoiseSource ChannelDrainCurrent => _id;

    /// <summary>
    /// Gets the flicker noise source.
    /// </summary>
    /// <value>
    /// The flicker noise source.
    /// </value>
    [ParameterName("flicker"), ParameterInfo("The flicker noise")]
    public INoiseSource Flicker => _flicker;

    /// <summary>
    /// Initializes a new instance of the <see cref="Noise"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Noise(IComponentBindingContext context)
        : base(context)
    {
        _state = context.GetState<INoiseSimulationState>();
        var d = ComplexState.GetSharedVariable(context.Nodes[0]);
        var s = ComplexState.GetSharedVariable(context.Nodes[2]);

        _rd = new NoiseThermal("rd", d, DrainPrime);
        _rs = new NoiseThermal("rs", s, SourcePrime);
        _id = new NoiseThermal("id", DrainPrime, SourcePrime);
        _flicker = new NoiseGain("flicker", DrainPrime, SourcePrime);
    }

    /// <inheritdoc/>
    void INoiseSource.Initialize()
    {
        _rd.Initialize();
        _rs.Initialize();
        _id.Initialize();
        _flicker.Initialize();
    }

    /// <inheritdoc />
    void INoiseBehavior.Load() { }

    /// <inheritdoc/>
    void INoiseBehavior.Compute()
    {
        double m = Parameters.ParallelMultiplier;

        _rd.Compute(ModelParameters.DrainConductance * m * Parameters.Area, Parameters.Temperature);
        _rs.Compute(ModelParameters.SourceConductance * m * Parameters.Area, Parameters.Temperature);
        _id.Compute(2.0 / 3.0 * Math.Abs(Gm), Parameters.Temperature);
        _flicker.Compute(ModelParameters.FnCoefficient * m * Math.Exp(ModelParameters.FnExponent
            * Math.Log(Math.Max(Math.Abs(LocalCd), 1e-38))) / _state.Point.Value.Frequency);

        // Update the integrated noise
        _rd.Integrate(_state);
        _rs.Integrate(_state);
        _id.Integrate(_state);
        _flicker.Integrate(_state);
    }
}
