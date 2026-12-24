using System;

namespace SpiceSharp.Simulations;

/// <summary>
/// A basic implementation of a <see cref="INoiseSource"/>.
/// </summary>
/// <seealso cref="INoiseSource" />
public abstract class NoiseSource : INoiseSource
{
    private double _lastOutputNoiseDensity;
    private bool _hasLastPoint;

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public double OutputNoiseDensity { get; protected set; }

    /// <inheritdoc/>
    public double TotalOutputNoise { get; private set; }

    /// <inheritdoc/>
    public double TotalInputNoise { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="NoiseSource"/> class.
    /// </summary>
    /// <param name="name">The name of the noise source.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="name"/> is <c>null</c>.</exception>
    protected NoiseSource(string name)
    {
        Name = name.ThrowIfNull(nameof(name));
    }

    /// <summary>
    /// Resets all the integrated noise. The next call to <see cref="Integrate"/>
    /// will be the initial point of the integration.
    /// </summary>
    public virtual void Initialize()
    {
        TotalOutputNoise = 0;
        TotalInputNoise = 0;
        _hasLastPoint = false;
    }

    /// <summary>
    /// Integrates the noise density into the total integrated noise figures.
    /// It computes the integration assuming that noise = a * frequency^exponent. It
    /// automatically tracks the noise density from one point to the next.
    /// </summary>
    /// <param name="state">The noise simulation state.</param>
    /// <remarks>
    /// This method should be called once for each frequency point, after computing the
    /// output noise density. The first point after <see cref="Initialize"/> is only stored.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="state"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown if the simulation state does not store enough points in history.</exception>
    public virtual void Integrate(INoiseSimulationState state)
    {
        state.ThrowIfNull(nameof(state));

        if (_hasLastPoint)
        {
            var current = state.Point.Value;
            var last = state.Point.GetPreviousValue(1);
            TotalOutputNoise += IntegrateDensity(
                last.Frequency, _lastOutputNoiseDensity,
                current.Frequency, OutputNoiseDensity);
            TotalInputNoise += IntegrateDensity(
                last.Frequency, _lastOutputNoiseDensity * last.InverseGainSquared,
                current.Frequency, OutputNoiseDensity * current.InverseGainSquared);
        }

        _lastOutputNoiseDensity = OutputNoiseDensity;
        _hasLastPoint = true;
    }

    /// <summary>
    /// Integrates a noise density between two frequency points, assuming that it is
    /// a * frequency^exponent in between.
    /// </summary>
    /// <param name="f1">The first frequency.</param>
    /// <param name="density1">The noise density at the first frequency.</param>
    /// <param name="f2">The second frequency.</param>
    /// <param name="density2">The noise density at the second frequency.</param>
    /// <returns>The integrated noise, also positive if the frequency decreases.</returns>
    private static double IntegrateDensity(double f1, double density1, double f2, double density2)
    {
        double p1 = density1 * f1;
        double p2 = density2 * f2;

        // A power law cannot go through 0, so use the trapezoidal rule instead
        if (!(p1 > 0 && p2 > 0))
            return 0.5 * (density1 + density2) * Math.Abs(f2 - f1);

        // The integral of a * f^exponent is (p2 - p1) / (exponent + 1),
        // where exponent + 1 = ln(p2 / p1) / ln(f2 / f1)
        double lnFrequencyRatio = Math.Log(f2 / f1);
        double lnRatio = Math.Log(p2 / p1);

        // For noise ~ 1/f, the fraction becomes 0/0 and approaches the average
        double mean = Math.Abs(lnRatio) < 1e-5 ? 0.5 * (p1 + p2) : (p2 - p1) / lnRatio;
        return mean * Math.Abs(lnFrequencyRatio);
    }
}
