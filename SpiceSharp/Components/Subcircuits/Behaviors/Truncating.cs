using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using System;

namespace SpiceSharp.Components.Subcircuits;

/// <summary>
/// An <see cref="ITruncatingBehavior"/> for a <see cref="SubcircuitDefinition"/>.
/// </summary>
/// <seealso cref="SubcircuitBehavior{T}" />
/// <seealso cref="ITruncatingBehavior" />
[BehaviorFor(typeof(Subcircuit))]
public class Truncating : SubcircuitBehavior<ITruncatingBehavior>,
    ITruncatingBehavior
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Truncating" /> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Truncating(SubcircuitBindingContext context)
        : base(context)
    {
    }

    /// <inheritdoc/>
    double ITruncatingBehavior.Prepare()
    {
        double max = double.PositiveInfinity;
        foreach (var behavior in Behaviors)
            max = Math.Min(max, behavior.Prepare());
        return max;
    }

    /// <inheritdoc/>
    double ITruncatingBehavior.Evaluate()
    {
        double max = double.PositiveInfinity;
        foreach (var behavior in Behaviors)
            max = Math.Min(max, behavior.Evaluate());
        return max;
    }
}
