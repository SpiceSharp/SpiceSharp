using System;
using System.Collections;
using System.Collections.Generic;
using SpiceSharp.Attributes;

namespace SpiceSharp.Simulations;

/// <summary>
/// A class that implements a linear sweep.
/// </summary>
/// <seealso cref="IEnumerable{T}" />
public class LinearSweep : IEnumerable<double>
{
    // The fraction of a step that is attributed to rounding errors
    private const double StepTolerance = 1e-6;

    /// <summary>
    /// Gets or sets the initial.
    /// </summary>
    /// <value>
    /// The initial frequency value.
    /// </value>
    [ParameterName("start"), ParameterName("initial"), ParameterInfo("The initial frequency of the sweep.")]
    public double Initial { get; set; }

    /// <summary>
    /// The final frequency of the sweep.
    /// </summary>
    /// <value>
    /// The final frequency value.
    /// </value>
    [ParameterName("stop"), ParameterName("final"), ParameterInfo("The final frequency of the sweep.")]
    public double Final { get; set; }

    /// <summary>
    /// Gets or sets the number of points.
    /// </summary>
    /// <value>
    /// The number of points.
    /// </value>
    [GreaterThan(0)]
    public int Points
    {
        get => _points;
        set
        {
            Utility.GreaterThan(value, nameof(Points), 0);
            _points = value;
        }
    }
    private int _points;

    /// <summary>
    /// Initializes a new instance of the <see cref="LinearSweep"/> class.
    /// </summary>
    /// <param name="initial">The initial value.</param>
    /// <param name="final">The final value.</param>
    /// <param name="points">The number of points.</param>
    public LinearSweep(double initial, double final, int points)
    {
        Initial = initial;
        Final = final;
        Points = points;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="LinearSweep"/> class.
    /// </summary>
    /// <param name="initial">The initial value.</param>
    /// <param name="final">The final value.</param>
    /// <param name="delta">The step size.</param>
    /// <remarks>
    /// If the final value is not a whole number of steps away from the initial value,
    /// the sweep stops at the last step before the final value.
    /// </remarks>
    public LinearSweep(double initial, double final, double delta)
    {
        Initial = initial;

        // Calculate the number of steps to be used
        double steps = (final - initial) / delta;
        double rounded = Math.Round(steps);
        if (Math.Abs(steps - rounded) < StepTolerance)
        {
            // The final value is a whole number of steps away, apart from rounding errors
            Final = final;
            Points = (int)rounded + 1;
        }
        else
        {
            int pts = (int)Math.Floor(steps);
            Final = initial + pts * delta;
            Points = pts + 1;
        }
    }

    /// <summary>
    /// Returns an enumerator that iterates through the collection.
    /// </summary>
    /// <returns>
    /// An enumerator that can be used to iterate through the collection.
    /// </returns>
    public IEnumerator<double> GetEnumerator()
    {
        if (Points == 1)
        {
            yield return Initial;
            yield break;
        }
        for (int i = 0; i < Points; i++)
        {
            double f = (double)i / (Points - 1);
            yield return Initial * (1 - f) + Final * f;
        }
    }

    /// <summary>
    /// Returns an enumerator that iterates through a collection.
    /// </summary>
    /// <returns>
    /// An <see cref="IEnumerator" /> object that can be used to iterate through the collection.
    /// </returns>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
