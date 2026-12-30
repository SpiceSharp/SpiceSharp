using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Components.NoiseSources;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.JFETs;

/// <summary>
/// Transient noise behavior for a <see cref="JFET"/>.
/// </summary>
/// <seealso cref="Time"/>
/// <seealso cref="ITimeNoiseBehavior"/>
[BehaviorFor(typeof(JFET)), AddBehaviorIfNo(typeof(ITimeNoiseBehavior))]
[GeneratedParameters]
public partial class TimeNoise : Time,
    ITimeNoiseBehavior
{
    private readonly TimeNoiseThermal _rd, _rs, _id;
    private readonly TimeNoiseFlicker _flicker;

    /// <inheritdoc/>
    public double NoiseDensity => _rd.NoiseDensity + _rs.NoiseDensity + _id.NoiseDensity +
        _flicker.NoiseDensity;

    /// <inheritdoc/>
    /// <remarks>
    /// The sources sit across different node pairs, so the sum is an export convenience rather than
    /// a current that is injected anywhere.
    /// </remarks>
    public double Current => _rd.Current + _rs.Current + _id.Current + _flicker.Current;

    /// <summary>
    /// Gets the thermal noise source of the drain resistor.
    /// </summary>
    /// <value>
    /// The thermal noise source.
    /// </value>
    [ParameterName("rd"), ParameterInfo("The thermal noise of the drain resistor")]
    public ITimeNoiseSource ThermalDrain => _rd;

    /// <summary>
    /// Gets the thermal noise source of the source resistor.
    /// </summary>
    /// <value>
    /// The thermal noise source.
    /// </value>
    [ParameterName("rs"), ParameterInfo("The thermal noise of the source resistor")]
    public ITimeNoiseSource ThermalSource => _rs;

    /// <summary>
    /// Gets the thermal noise source of the channel.
    /// </summary>
    /// <value>
    /// The channel noise source.
    /// </value>
    [ParameterName("id"), ParameterInfo("The channel noise of the drain current")]
    public ITimeNoiseSource ChannelDrainCurrent => _id;

    /// <summary>
    /// Gets the flicker noise source.
    /// </summary>
    /// <value>
    /// The flicker noise source.
    /// </value>
    [ParameterName("flicker"), ParameterInfo("The flicker noise")]
    public ITimeNoiseSource Flicker => _flicker;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeNoise"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public TimeNoise(IComponentBindingContext context)
        : base(context)
    {
        var noise = context.GetState<ITimeNoiseSimulationState>();
        var d = BiasingState.GetSharedVariable(context.Nodes[0]);
        var s = BiasingState.GetSharedVariable(context.Nodes[2]);

        // The names are unique within the circuit, unlike the local names that the frequency-domain
        // noise sources use, because the random stream of a source is seeded from it.
        _rd = new TimeNoiseThermal(Name.Combine("rd"), noise, BiasingState, d, DrainPrime);
        _rs = new TimeNoiseThermal(Name.Combine("rs"), noise, BiasingState, s, SourcePrime);
        _id = new TimeNoiseThermal(Name.Combine("id"), noise, BiasingState, DrainPrime, SourcePrime);
        _flicker = new TimeNoiseFlicker(Name.Combine("flicker"), noise, BiasingState, DrainPrime, SourcePrime);
    }

    /// <inheritdoc/>
    void ITimeNoiseBehavior.ProbeNoise()
    {
        double m = Parameters.ParallelMultiplier;

        _rd.Compute(ModelParameters.DrainConductance * m * Parameters.Area, Parameters.Temperature);
        _rs.Compute(ModelParameters.SourceConductance * m * Parameters.Area, Parameters.Temperature);
        _id.Compute(2.0 / 3.0 * Math.Abs(Gm), Parameters.Temperature);

        // The drain current does not include the current through the capacitances, which does not
        // carry flicker noise.
        _flicker.Compute(ModelParameters.FnCoefficient * m,
            ModelParameters.FnExponent, LocalCd);

        _rd.ProbeNoise();
        _rs.ProbeNoise();
        _id.ProbeNoise();
        _flicker.ProbeNoise();
    }

    /// <inheritdoc/>
    protected override void Load()
    {
        base.Load();
        _rd.InjectNoise();
        _rs.InjectNoise();
        _id.InjectNoise();
        _flicker.InjectNoise();
    }
}
