using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using System;

namespace SpiceSharp.Components.ParallelComponents;

/// <summary>
/// An <see cref="ITruncatingBehavior"/> for a <see cref="Parallel"/>.
/// </summary>
/// <remarks>
/// A work distributor for this behavior needs to be an <see cref="IWorkDistributor{R}"/> for timesteps
/// that returns the smallest one.
/// </remarks>
/// <seealso cref="Behavior" />
/// <seealso cref="ITruncatingBehavior" />
[BehaviorFor(typeof(Parallel))]
public class Truncating : Behavior,
    IParallelBehavior,
    ITruncatingBehavior
{
    private readonly Workload<double> _prepareWorkload, _evaluateWorkload;
    private BehaviorList<ITruncatingBehavior> _truncatingBehaviors;

    /// <summary>
    /// Initializes a new instance of the <see cref="Truncating" /> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Truncating(ParallelBindingContext context)
        : base(context)
    {
        var parameters = context.GetParameterSet<Parameters>();
        if (parameters.WorkDistributors.TryGetValue(typeof(ITruncatingBehavior), out var dist) && dist != null)
        {
            _prepareWorkload = new Workload<double>((IWorkDistributor<double>)dist, parameters.Entities.Count);
            _evaluateWorkload = new Workload<double>((IWorkDistributor<double>)dist, parameters.Entities.Count);
        }
    }

    /// <inheritdoc/>
    public virtual void FetchBehaviors(ParallelBindingContext context)
    {
        _truncatingBehaviors = context.GetBehaviors<ITruncatingBehavior>();
        if (_prepareWorkload != null)
        {
            foreach (var behavior in _truncatingBehaviors)
                _prepareWorkload.Functions.Add(behavior.Prepare);
        }
        if (_evaluateWorkload != null)
        {
            foreach (var behavior in _truncatingBehaviors)
                _evaluateWorkload.Functions.Add(behavior.Evaluate);
        }
    }

    /// <inheritdoc/>
    double ITruncatingBehavior.Prepare()
    {
        // Without behaviors, there is nothing for a work distributor to combine
        if (_prepareWorkload != null && _prepareWorkload.Functions.Count > 0)
            return _prepareWorkload.Execute();

        double max = double.PositiveInfinity;
        foreach (var behavior in _truncatingBehaviors)
            max = Math.Min(max, behavior.Prepare());
        return max;
    }

    /// <inheritdoc/>
    double ITruncatingBehavior.Evaluate()
    {
        // Without behaviors, there is nothing for a work distributor to combine
        if (_evaluateWorkload != null && _evaluateWorkload.Functions.Count > 0)
            return _evaluateWorkload.Execute();

        double max = double.PositiveInfinity;
        foreach (var behavior in _truncatingBehaviors)
            max = Math.Min(max, behavior.Evaluate());
        return max;
    }
}
