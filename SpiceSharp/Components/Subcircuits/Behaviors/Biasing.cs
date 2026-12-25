using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.Subcircuits;

/// <summary>
/// An <see cref="IBiasingBehavior"/> for a <see cref="SubcircuitDefinition"/>.
/// </summary>
/// <seealso cref="SubcircuitBehavior{T}" />
/// <seealso cref="IBiasingBehavior" />
/// <seealso cref="IConvergenceBehavior"/>
/// <seealso cref="INodeConvergenceBehavior"/>
[BehaviorFor(typeof(Subcircuit))]
public partial class Biasing : SubcircuitBehavior<IBiasingBehavior>,
    IBiasingBehavior,
    IBiasingUpdateBehavior,
    IConvergenceBehavior,
    INodeConvergenceBehavior
{
    private BehaviorList<IConvergenceBehavior> _convergenceBehaviors;
    private BehaviorList<INodeConvergenceBehavior> _nodeConvergenceBehaviors;
    private IVariable _problemVariable;
    private readonly LocalSimulationState _state;
    private readonly BiasingParameters _biasingParameters;

    /// <summary>
    /// Gets the update behaviors.
    /// </summary>
    protected BehaviorList<IBiasingUpdateBehavior> UpdateBehaviors { get; private set; }

    /// <inheritdoc/>
    IVariable INodeConvergenceBehavior.ProblemVariable => _problemVariable;

    /// <summary>
    /// Initializes a new instance of the <see cref="Biasing" /> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Biasing(SubcircuitBindingContext context)
        : base(context)
    {
        var parameters = context.GetParameterSet<Parameters>();
        var parent = context.GetState<IBiasingSimulationState>();
        _biasingParameters = context.GetSimulationParameterSet<BiasingParameters>();
        if (parameters.LocalSolver)
        {
            var type = parameters.LocalSolverType.Given ? parameters.LocalSolverType.Value : _biasingParameters.Solver;
            var solver = _biasingParameters.CreateSolver(type);
            _state = new LocalSimulationState(Name, parent, solver);
            context.AddLocalState<IBiasingSimulationState>(_state);
        }
        else
            context.AddLocalState<IBiasingSimulationState>(new FlatSimulationState(Name, parent, context.Bridges));
    }

    /// <inheritdoc/>
    public override void FetchBehaviors(SubcircuitBindingContext context)
    {
        base.FetchBehaviors(context);
        UpdateBehaviors = context.GetBehaviors<IBiasingUpdateBehavior>();
        _convergenceBehaviors = context.GetBehaviors<IConvergenceBehavior>();
        _nodeConvergenceBehaviors = context.GetBehaviors<INodeConvergenceBehavior>();
        _state?.Initialize(context.Bridges);
    }

    /// <summary>
    /// Clears the solution of the local solver, if there is one.
    /// </summary>
    protected void ResetLocalSolution() => _state?.Reset();

    /// <inheritdoc/>
    void IBiasingBehavior.Load()
    {
        if (_state != null)
        {
            _state.Update();
            do
            {
                _state.Solver.Reset();
                LoadBehaviors();
            }
            while (!_state.Apply());
        }
        else
            LoadBehaviors();
    }

    /// <summary>
    /// Loads the behaviors.
    /// </summary>
    protected virtual void LoadBehaviors()
    {
        foreach (var behavior in Behaviors)
            behavior.Load();
    }

    /// <inheritdoc/>
    bool INodeConvergenceBehavior.AreNodesConvergent()
    {
        _problemVariable = null;
        _state?.Update();

        // Check convergence for each node
        if (_state is not null)
        {
            foreach (var v in _state.Map)
            {
                var node = v.Key;
                double n = _state.Solution[v.Value];
                double o = _state.OldSolution[v.Value];

                if (double.IsNaN(n))
                    throw new SolutionNotANumberException(node);

                if (node.Unit == Units.Volt)
                {
                    double tol = _biasingParameters.RelativeTolerance * Math.Max(Math.Abs(n), Math.Abs(o)) + _biasingParameters.VoltageTolerance;
                    if (Math.Abs(n - o) > tol)
                    {
                        _problemVariable = node;
                        return false;
                    }
                }
                else
                {
                    double tol = _biasingParameters.RelativeTolerance * Math.Max(Math.Abs(n), Math.Abs(o)) + _biasingParameters.AbsoluteTolerance;
                    if (Math.Abs(n - o) > tol)
                    {
                        _problemVariable = node;
                        return false;
                    }
                }
            }
        }

        // Check the nodes of any local solvers inside this subcircuit
        foreach (var behavior in _nodeConvergenceBehaviors)
        {
            if (!behavior.AreNodesConvergent())
            {
                _problemVariable = behavior.ProblemVariable;
                return false;
            }
        }
        return true;
    }

    /// <inheritdoc/>
    bool IConvergenceBehavior.IsConvergent()
    {
        _state?.Update();

        // Run the convergence behaviors
        bool result = true;
        foreach (var behavior in _convergenceBehaviors)
            result &= behavior.IsConvergent();
        return result;
    }

    /// <inheritdoc />
    public void Update()
    {
        _state?.Update();
        foreach (var behavior in UpdateBehaviors)
            behavior.Update();
    }
}
