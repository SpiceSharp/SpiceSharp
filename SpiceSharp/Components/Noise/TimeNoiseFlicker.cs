using SpiceSharp.Algebra;
using SpiceSharp.Components.CommonBehaviors;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.NoiseSources;

/// <summary>
/// A time-domain noise source that can be described using 1/f^a noise.
/// </summary>
/// <remarks>
/// This is done by adding multiple band-limited noise sources
/// together that have the same approximate noise spectral density
/// as the 1/f^a noise.
/// </remarks>
/// <seealso cref="TimeNoiseSource"/>
public class TimeNoiseFlicker : TimeNoiseSource
{
    private readonly ElementSet<double> _elements;
    private readonly double[] _amplitudes;

    /// <summary>
    /// Gets the roll-off exponent of the density, <c>beta</c> in <c>1/f^beta</c>.
    /// </summary>
    /// <value>
    /// The roll-off exponent.
    /// </value>
    public double Exponent { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeNoiseFlicker"/> class.
    /// </summary>
    /// <param name="name">The name of the noise source. It has to be unique within the circuit.</param>
    /// <param name="noise">The time-noise simulation state.</param>
    /// <param name="biasing">The biasing simulation state.</param>
    /// <param name="pos">The positive node.</param>
    /// <param name="neg">The negative node.</param>
    /// <exception cref="ArgumentNullException">Thrown if any of the arguments are <c>null</c>.</exception>
    public TimeNoiseFlicker(string name, ITimeNoiseSimulationState noise, IBiasingSimulationState biasing,
        IVariable<double> pos, IVariable<double> neg)
        : this(name, noise, biasing, pos, neg, 1.0)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeNoiseFlicker" /> class.
    /// </summary>
    /// <param name="name">The name of the noise source. It has to be unique within the circuit.</param>
    /// <param name="noise">The transient noise simulation state.</param>
    /// <param name="biasing">The biasing simulation state.</param>
    /// <param name="pos">The positive node.</param>
    /// <param name="neg">The negative node.</param>
    /// <param name="exponent">The roll-off exponent <c>beta</c> of <c>1/f^beta</c>. It has to lie
    /// strictly between <see cref="FlickerWeights.MinimumExponent"/> and
    /// <see cref="FlickerWeights.MaximumExponent"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown if any of the arguments is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="exponent"/> is out of
    /// range.</exception>
    public TimeNoiseFlicker(string name, ITimeNoiseSimulationState noise, IBiasingSimulationState biasing,
        IVariable<double> pos, IVariable<double> neg, double exponent)
        : this(name, noise, biasing, pos, neg, noise.GetFlickerWeights(exponent))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeNoiseFlicker" /> class from weights that
    /// have already been resolved, which is what fixes the number of shaping sections.
    /// </summary>
    private TimeNoiseFlicker(string name, ITimeNoiseSimulationState noise, IBiasingSimulationState biasing,
        IVariable<double> pos, IVariable<double> neg, FlickerWeights weights)
        : base(name, noise, weights.Amplitudes.Count)
    {
        biasing.ThrowIfNull(nameof(biasing));
        var variables = new OnePort<double>(pos, neg);
        _elements = new(biasing.Solver, null, variables.GetRhsIndices(biasing.Map));

        Exponent = weights.Exponent;

        // The weights are resolved once and held, rather than looked up per timepoint: they only
        // depend on the ladder and the exponent, both of which are fixed for the whole run.
        _amplitudes = [.. weights.Amplitudes];
    }

    /// <summary>
    /// Computes the flicker noise density coefficient.
    /// </summary>
    /// <param name="coefficient">The flicker noise coefficient.</param>
    /// <param name="currentExponent">The flicker noise exponent.</param>
    /// <param name="magnitude">The current magnitude.</param>
    public void Compute(double coefficient, double currentExponent, double magnitude)
    {
        magnitude = Math.Max(Math.Abs(magnitude), 1e-38);
        double power;
        if (currentExponent == 1.0)
            power = magnitude; // common
        else if (currentExponent == 2.0)
            power = magnitude * magnitude;
        else
            power = Math.Exp(currentExponent * Math.Log(magnitude));

        // Not through SetNoiseDensity: that one multiplies by the equivalent noise bandwidth of a
        // white source pushed through the band-limit shaper, and the power of a flicker source is
        // already fully determined by the coefficient and the weights of its ladder.
        NoiseDensity = coefficient * power;
        Amplitude = Math.Sqrt(NoiseDensity);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Walks the shared ladder instead of the single band-limit point. The amplitude of a section is
    /// the square root of its weight, and the density coefficient is applied once to the sum.
    /// </remarks>
    protected override double Shape(bool initialize)
    {
        double sum = 0.0;
        if (initialize)
        {
            var stationary = TimeNoisePoint.Stationary(State.BandLimitOrder);
            for (int i = 0; i < _amplitudes.Length; i++)
                sum += _amplitudes[i] * Propagate(i, stationary);
            return sum;
        }

        // Short out
        if (Amplitude <= 0.0)
            return 0.0;

        var ladder = State.FlickerLadder;
        for (int i = 0; i < _amplitudes.Length; i++)
            sum += _amplitudes[i] * Propagate(i, ladder[i]);
        return sum;
    }

    /// <inheritdoc />
    public override void InjectNoise() => _elements.Add(-Current, Current);
}
