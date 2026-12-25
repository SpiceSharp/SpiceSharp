using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.ParallelComponents;

/// <summary>
/// An <see cref="IConvergenceBehavior"/> and <see cref="INodeConvergenceBehavior"/> for a <see cref="Parallel"/>.
/// </summary>
/// <seealso cref="Biasing" />
/// <seealso cref="IConvergenceBehavior" />
/// <seealso cref="INodeConvergenceBehavior" />
[BehaviorFor(typeof(Parallel))]
public partial class Convergence : Biasing,
    IParallelBehavior,
    IConvergenceBehavior,
    INodeConvergenceBehavior
{
    private BehaviorList<IConvergenceBehavior> _convergenceBehaviors;
    private BehaviorList<INodeConvergenceBehavior> _nodeConvergenceBehaviors;
    private readonly Workload<bool> _convergenceWorkload, _nodeConvergenceWorkload;

    /// <inheritdoc/>
    IVariable INodeConvergenceBehavior.ProblemVariable
    {
        get
        {
            foreach (var behavior in _nodeConvergenceBehaviors)
            {
                if (behavior.ProblemVariable != null)
                    return behavior.ProblemVariable;
            }
            return null;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Convergence" /> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Convergence(ParallelBindingContext context)
        : base(context)
    {
        var parameters = context.GetParameterSet<Parameters>();
        if (parameters.WorkDistributors.TryGetValue(typeof(IConvergenceBehavior), out var dist) && dist != null)
        {
            _convergenceWorkload = new Workload<bool>((IWorkDistributor<bool>)dist, parameters.Entities.Count);
            _nodeConvergenceWorkload = new Workload<bool>((IWorkDistributor<bool>)dist, parameters.Entities.Count);
            if (context.TryGetState<IIterationSimulationState>(out var parent))
            {
                if (parent is not IterationSimulationState)
                    context.AddLocalState<IIterationSimulationState>(new IterationSimulationState(parent));
            }
        }
    }

    /// <inheritdoc />
    public override void FetchBehaviors(ParallelBindingContext context)
    {
        base.FetchBehaviors(context);
        _convergenceBehaviors = context.GetBehaviors<IConvergenceBehavior>();
        _nodeConvergenceBehaviors = context.GetBehaviors<INodeConvergenceBehavior>();
        if (_convergenceWorkload != null)
        {
            foreach (var behavior in _convergenceBehaviors)
                _convergenceWorkload.Functions.Add(behavior.IsConvergent);
        }
        if (_nodeConvergenceWorkload != null)
        {
            foreach (var behavior in _nodeConvergenceBehaviors)
                _nodeConvergenceWorkload.Functions.Add(behavior.AreNodesConvergent);
        }
    }

    /// <inheritdoc/>
    bool IConvergenceBehavior.IsConvergent()
    {
        if (_convergenceWorkload != null)
            return _convergenceWorkload.Execute();
        else
        {
            bool convergence = true;
            foreach (var behavior in _convergenceBehaviors)
                convergence &= behavior.IsConvergent();
            return convergence;
        }
    }

    /// <inheritdoc/>
    bool INodeConvergenceBehavior.AreNodesConvergent()
    {
        if (_nodeConvergenceWorkload != null)
            return _nodeConvergenceWorkload.Execute();

        // All nodes are checked, such that the problem variable is never the one of an older test
        bool convergence = true;
        foreach (var behavior in _nodeConvergenceBehaviors)
            convergence &= behavior.AreNodesConvergent();
        return convergence;
    }
}
