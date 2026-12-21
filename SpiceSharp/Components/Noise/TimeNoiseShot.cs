using SpiceSharp.Algebra;
using SpiceSharp.Components.CommonBehaviors;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.NoiseSources;

/// <summary>
/// A time-domain noise source that can be described using shot noise models.
/// </summary>
/// <seealso cref="TimeNoiseSource"/>
public class TimeNoiseShot : TimeNoiseSource
{
    private readonly ElementSet<double> _elements;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeNoiseShot" /> class.
    /// </summary>
    /// <param name="name">The name of the noise source. It has to be unique within the circuit.</param>
    /// <param name="noise">The transient noise simulation state.</param>
    /// <param name="biasing">The biasing simulation state.</param>
    /// <param name="pos">The positive node.</param>
    /// <param name="neg">The negative node.</param>
    /// <exception cref="ArgumentNullException">Thrown if any of the arguments is <c>null</c>.</exception>
    public TimeNoiseShot(string name, ITimeNoiseSimulationState noise, IBiasingSimulationState biasing,
        IVariable<double> pos, IVariable<double> neg)
        : base(name, noise, 1)
    {
        biasing.ThrowIfNull(nameof(biasing));
        var variables = new OnePort<double>(pos, neg);
        _elements = new(biasing.Solver, null, variables.GetRhsIndices(biasing.Map));
    }

    /// <summary>
    /// Computes the shot noise density. This is 2 * q * |I|.
    /// </summary>
    /// <param name="current">The current.</param>
    public void Compute(double current)
        => SetNoiseDensity(2.0 * Constants.Charge * Math.Abs(current));

    /// <inheritdoc />
    public override void InjectNoise()
        => _elements.Add(-Current, Current);
}
