using SpiceSharp.ParameterSets;
using System;
using System.Collections;
using System.Collections.Generic;

namespace SpiceSharp.Simulations.Sweeps;

/// <summary>
/// A geometric progression.
/// </summary>
public abstract class GeometricProgression : ParameterSet, IEnumerable<double>
{
    // The fraction of a step that is attributed to rounding errors
    private const double StepTolerance = 1e-6;

    /// <summary>
    /// Gets the Initial factor A.
    /// </summary>
    protected abstract double A { get; }

    /// <summary>
    /// Gets the progression factor R.
    /// </summary>
    protected abstract double R { get; }

    /// <summary>
    /// Gets the number of steps.
    /// </summary>
    protected abstract int N { get; }

    /// <summary>
    /// Gets the number of whole steps that do not go past the final value.
    /// </summary>
    /// <param name="steps">The exact number of steps to the final value. It is negative for decaying progressions.</param>
    /// <returns>The number of whole steps.</returns>
    protected static int GetWholeSteps(double steps)
    {
        // The final value can be a whole number of steps away, apart from rounding errors
        double rounded = Math.Round(steps);
        if (Math.Abs(steps - rounded) < StepTolerance)
            return (int)rounded;
        return (int)Math.Truncate(steps);
    }

    /// <summary>
    /// Returns an enumerator that iterates through the collection.
    /// </summary>
    /// <returns>
    /// An enumerator that can be used to iterate through the collection.
    /// </returns>
    public IEnumerator<double> GetEnumerator()
    {
        // Trivial case: The initial value and final value are the same
        int n = N;
        double current = A;
        yield return current;

        // Just the starting point
        if (n == 0)
            yield break;

        // Geometric decaying progressions
        double r = R;
        if (n < 0)
        {
            r = 1.0 / r;
            n = -n;
        }

        // Output the geometric progression
        for (int i = 0; i < n; i++)
        {
            current *= r;
            yield return current;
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
