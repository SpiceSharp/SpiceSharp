using SpiceSharp.Algebra;
using SpiceSharp.Behaviors;
using SpiceSharp.Entities;
using SpiceSharp.ParameterSets;
using SpiceSharp.Simulations.Biasing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharp.Simulations;

/// <summary>
/// A class that can bias components.
/// </summary>
/// <seealso cref="Simulation" />
/// <seealso cref="IBiasingSimulation"/>
/// <seealso cref="IStateful{S}"/>
/// <seealso cref="TemperatureSimulationState"/>
/// <seealso cref="IIterationSimulationState"/>
/// <seealso cref="IBiasingUpdateBehavior"/>
/// <seealso cref="IBehavioral{T}" />
/// <seealso cref="IParameterized{P}"/>
public abstract partial class BiasingSimulation : Simulation,
    IBiasingSimulation, IStateful<TemperatureSimulationState>,
    IStateful<IIterationSimulationState>,
    IBehavioral<IBiasingUpdateBehavior>,
    IParameterized<BiasingParameters>
{
    /// <summary>
    /// The largest conductance that gmin stepping starts with. Larger conductances short the circuit instead of helping it converge.
    /// </summary>
    private const double _maximumInitialGmin = 1e-2;

    private LoadStateEventArgs _realStateLoadArgs;
    private BehaviorList<IBiasingBehavior> _loadBehaviors;
    private BehaviorList<IConvergenceBehavior> _convergenceBehaviors;
    private BehaviorList<INodeConvergenceBehavior> _nodeConvergenceBehaviors;
    private BehaviorList<IBiasingUpdateBehavior> _updateBehaviors;
    private BehaviorList<ITemperatureBehavior> _temperatureBehaviors;
    private readonly List<ConvergenceAid> _nodesets = [];
    private bool _isPreordered, _shouldReorder;
    private SimulationState _state;
    private NodeConvergence _nodeConvergence;
    private TemperatureSimulationState _temperature;
    private double _lastTemperature, _lastNominalTemperature;

    /// <summary>
    /// Represents the action before doing temperature-dependent calculations.
    /// </summary>
    public const int BeforeTemperature = 0x0100_0000;

    /// <summary>
    /// Represents the action after doing temperature-dependent calculations.
    /// </summary>
    public const int AfterTemperature = 0x0200_0000;

    /// <summary>
    /// Gets the variable that causes issues.
    /// </summary>
    /// <remarks>
    /// This variable can be used to close in on the problem in case of non-convergence.
    /// </remarks>
    public IVariable ProblemVariable { get; protected set; }

    /// <summary>
    /// Gets the biasing parameters.
    /// </summary>
    /// <value>
    /// The biasing parameters.
    /// </value>
    public BiasingParameters BiasingParameters { get; } = new BiasingParameters();

    /// <summary>
    /// Gets the iteration state.
    /// </summary>
    /// <value>
    /// The iteration state.
    /// </value>
    protected IterationState Iteration { get; } = new IterationState();

    /// <inheritdoc />
    IIterationSimulationState IStateful<IIterationSimulationState>.State => Iteration;

    /// <inheritdoc />
    ITemperatureSimulationState IStateful<ITemperatureSimulationState>.State => _temperature;

    /// <inheritdoc />
    IBiasingSimulationState IStateful<IBiasingSimulationState>.State => _state;

    /// <inheritdoc />
    TemperatureSimulationState IStateful<TemperatureSimulationState>.State => _temperature;

    /// <inheritdoc />
    BiasingParameters IParameterized<BiasingParameters>.Parameters => BiasingParameters;

    /// <inheritdoc />
    IVariableDictionary<IVariable<double>> ISimulation<IVariable<double>>.Solved => _state;

    #region Events

    /// <summary>
    /// Occurs before loading the matrix and right-hand side vector.
    /// </summary>
    /// <remarks>
    /// For better performance, you can also create an entity with a high priority that
    /// generates a load behavior.
    /// </remarks>
    public event EventHandler<LoadStateEventArgs> BeforeLoad;

    /// <summary>
    /// Occurs after loading the matrix and right-hand side vector.
    /// </summary>
    /// <remarks>
    /// For better performance, you can also create an entity with a low priority that
    /// generates a load behavior.
    /// </remarks>
    public event EventHandler<LoadStateEventArgs> AfterLoad;
    #endregion

    /// <summary>
    /// Gets the statistics.
    /// </summary>
    /// <value>
    /// The statistics.
    /// </value>
    public new BiasingSimulationStatistics Statistics { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="BiasingSimulation"/> class.
    /// </summary>
    /// <param name="name">The name of the simulation.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="name"/> is <c>null</c>.</exception>
    protected BiasingSimulation(string name)
        : base(name)
    {
        ModifiedNodalAnalysisHelper<double>.Magnitude = Math.Abs;
        Statistics = new BiasingSimulationStatistics();
    }

    /// <inheritdoc/>
    protected override void CreateStates()
    {
        // Create simulation states
        _lastTemperature = BiasingParameters.Temperature;
        _lastNominalTemperature = BiasingParameters.NominalTemperature;
        _temperature = new TemperatureSimulationState(_lastTemperature, _lastNominalTemperature);
        _state = new SimulationState(BiasingParameters.CreateSolver(), BiasingParameters.NodeComparer);
        _nodeConvergence = new NodeConvergence(_state, BiasingParameters);
        Iteration.Gmin = BiasingParameters.Gmin;
        _isPreordered = false;
        _shouldReorder = true;
        _realStateLoadArgs = new LoadStateEventArgs(_state);
    }

    /// <inheritdoc/>
    protected override void CreateBehaviors(IEntityCollection entities)
    {
        base.CreateBehaviors(entities);
        _temperatureBehaviors = EntityBehaviors.GetBehaviorList<ITemperatureBehavior>();
        _loadBehaviors = EntityBehaviors.GetBehaviorList<IBiasingBehavior>();
        _convergenceBehaviors = EntityBehaviors.GetBehaviorList<IConvergenceBehavior>();
        _nodeConvergenceBehaviors = EntityBehaviors.GetBehaviorList<INodeConvergenceBehavior>();
        _updateBehaviors = EntityBehaviors.GetBehaviorList<IBiasingUpdateBehavior>();

        // We're going to set up our state now that all behaviors have allocated elements in the solver
        _state.Setup();

        // Set up nodesets for nodes that were referenced by an entity
        _nodesets.Clear();
        foreach (var ns in BiasingParameters.Nodesets)
        {
            if (_state.TryGetValue(ns.Key, out var variable))
                _nodesets.Add(new ConvergenceAid(variable, _state, ns.Value));
            else
                SpiceSharpWarning.Warning(this, Properties.Resources.Simulations_ConvergenceAidVariableNotFound.FormatString(ns.Key));
        }
    }

    /// <inheritdoc/>
    protected override void Validate(IEntityCollection entities)
    {
        if (BiasingParameters.Validate)
            Validate(new Rules(_state, BiasingParameters.NodeComparer), entities);
    }

    /// <inheritdoc/>
    protected override IEnumerable<int> Execute(int mask)
    {
        UpdateTemperatureState();

        // The parameter may have changed since the last run
        Iteration.Gmin = BiasingParameters.Gmin;

        if ((mask & BeforeTemperature) != 0)
            yield return BeforeTemperature;

        // Perform temperature-dependent calculations
        foreach (var behavior in _temperatureBehaviors)
            behavior.Temperature();

        if ((mask & AfterTemperature) != 0)
            yield return AfterTemperature;

        // Apply nodesets if they are specified
        if (_nodesets.Count > 0)
            AfterLoad += LoadNodeSets;
    }

    /// <summary>
    /// Copies the temperatures to the temperature state if the parameters have changed. If they haven't, then
    /// the state is left alone because it can also be changed directly.
    /// </summary>
    private void UpdateTemperatureState()
    {
        if (!BiasingParameters.Temperature.Equals(_lastTemperature))
        {
            _lastTemperature = BiasingParameters.Temperature;
            _temperature.Temperature = _lastTemperature;
        }
        if (!BiasingParameters.NominalTemperature.Equals(_lastNominalTemperature))
        {
            _lastNominalTemperature = BiasingParameters.NominalTemperature;
            _temperature.NominalTemperature = _lastNominalTemperature;
        }
    }

    /// <inheritdoc/>
    protected override void Finish()
    {
        // Remove nodeset events
        AfterLoad -= LoadNodeSets;
    }

    /// <summary>
    /// Calculates the operating point of the circuit.
    /// </summary>
    /// <param name="maxIterations">The maximum amount of allowed iterations.</param>
    protected void Op(int maxIterations)
    {
        Iteration.Mode = IterationModes.Junction;

        // First, let's try finding an operating point by using normal iterations
        if (!BiasingParameters.NoOperatingPointIterate)
        {
            if (Iterate(maxIterations))
                return;
        }

        // Try Gmin stepping
        if (BiasingParameters.GminSteps > 1)
        {
            if (IterateGminStepping(maxIterations, BiasingParameters.GminSteps))
                return;
        }

        // No convergence..., try GMIN stepping on the diagonal elements
        if (BiasingParameters.GminSteps > 1)
        {
            if (IterateDiagonalGminStepping(maxIterations, BiasingParameters.GminSteps))
                return;
        }

        // Nope, still not converging, let's try source stepping
        if (BiasingParameters.SourceSteps > 1)
        {
            if (IterateSourceStepping(maxIterations, BiasingParameters.SourceSteps))
                return;
        }

        // Failed
        throw new SpiceSharpException(Properties.Resources.Simulations_Biasing_NoOp);
    }

    /// <summary>
    /// Iterates to a solution while shunting PN-junctions with a conductance.
    /// </summary>
    /// <param name="maxIterations">The maximum number of iterations per step.</param>
    /// <param name="steps">The number of steps.</param>
    /// <returns>
    /// <c>true</c> if the gmin stepping succeeded; otherwise <c>false</c>.
    /// </returns>
    protected bool IterateGminStepping(int maxIterations, int steps)
    {
        // We will shunt all PN-junctions with a conductance (should be implemented by the components)
        SpiceSharpWarning.Warning(this, Properties.Resources.Simulations_Biasing_StartGminStepping);

        // We could've ended up with some crazy value, so let's reset it
        for (int i = 0; i <= _state.Solution.Length; i++)
            _state.Solution[i] = 0.0;

        double original = Iteration.Gmin;
        try
        {
            // Let's make it a bit easier for our iterations to converge
            double gmin = original > 0 ? original : 1e-12;
            steps = RaiseGmin(ref gmin, steps);
            Iteration.Gmin = gmin;

            // Start GMIN stepping
            Iteration.Mode = IterationModes.Junction;
            for (int i = 0; i <= steps; i++)
            {
                Iteration.IsConvergent = false;
                if (!Iterate(maxIterations))
                {
                    SpiceSharpWarning.Warning(this, Properties.Resources.Simulation_Biasing_GminSteppingFailed);
                    break;
                }

                // Success! Let's try to get more accurate now
                Iteration.Gmin /= 10.0;
                Iteration.Mode = IterationModes.Float;
            }
        }
        finally
        {
            Iteration.Gmin = original;
        }

        // Try one more time with the original gmin
        return Iterate(maxIterations);
    }

    /// <summary>
    /// Iterates to a solution while adding a conductive path to ground on all nodes.
    /// </summary>
    /// <param name="maxIterations">The maximum number of iterations per step.</param>
    /// <param name="steps">The number of steps.</param>
    /// <returns>
    /// <c>true</c> if the diagonal gmin stepping succeeded; otherwise <c>false</c>.
    /// </returns>
    protected bool IterateDiagonalGminStepping(int maxIterations, int steps)
    {
        // We will add a DC path to ground to all nodes to aid convergence
        SpiceSharpWarning.Warning(this, Properties.Resources.Simulations_Biasing_StartDiagonalGminStepping);

        // We'll hack into the loading algorithm to apply our diagonal contributions
        double diagonalGmin = Math.Max(Iteration.Gmin, 1e-12);
        var diagonal = GetVoltageDiagonal();
        void ApplyGminStep(object sender, LoadStateEventArgs args)
        {
            foreach (var element in diagonal)
                element.Add(diagonalGmin);
        }
        AfterLoad += ApplyGminStep;

        try
        {
            // We could've ended up with some crazy value, so let's reset it
            for (int i = 0; i <= _state.Solution.Length; i++)
                _state.Solution[i] = 0.0;

            // Let's make it a bit easier for our iterations to converge
            steps = RaiseGmin(ref diagonalGmin, steps);

            // Start GMIN stepping
            Iteration.Mode = IterationModes.Junction;
            for (int i = 0; i <= steps; i++)
            {
                Iteration.IsConvergent = false;
                if (!Iterate(maxIterations))
                {
                    SpiceSharpWarning.Warning(this, Properties.Resources.Simulation_Biasing_GminSteppingFailed);
                    break;
                }
                diagonalGmin /= 10.0;
                Iteration.Mode = IterationModes.Float;
            }
        }
        finally
        {
            AfterLoad -= ApplyGminStep;
        }

        // Try one more time without the gmin stepping
        return Iterate(maxIterations);
    }

    /// <summary>
    /// Raises a conductance by a factor of 10 for each step, as long as it doesn't become larger than
    /// <see cref="_maximumInitialGmin"/>.
    /// </summary>
    /// <param name="gmin">The conductance.</param>
    /// <param name="steps">The maximum number of steps.</param>
    /// <returns>The number of steps needed to get back to the original conductance.</returns>
    private static int RaiseGmin(ref double gmin, int steps)
    {
        int count = 0;

        // Leave some margin for rounding errors
        while (count < steps && gmin * 10.0 <= _maximumInitialGmin * 1.001)
        {
            gmin *= 10.0;
            count++;
        }
        return count;
    }

    /// <summary>
    /// Gets the diagonal matrix elements of all nodes that represent a voltage.
    /// </summary>
    /// <remarks>
    /// These can't be found by going over the diagonal of the matrix in the solver, because rows and columns are
    /// reordered. The diagonal can then contain elements of branch equations, e.g. those of a voltage source.
    /// </remarks>
    /// <returns>The matrix elements.</returns>
    private List<Element<double>> GetVoltageDiagonal()
    {
        var elements = new List<Element<double>>();
        int size = _state.Solver.Size;
        foreach (var pair in _state.Map)
        {
            // Skip ground, and nodes that aren't used in any equation
            int index = pair.Value;
            if (index > 0 && index <= size && pair.Key.Unit == Units.Volt)
                elements.Add(_state.Solver.GetElement(new MatrixLocation(index, index)));
        }
        return elements;
    }

    /// <summary>
    /// Iterates to a solution slowly ramping up independent voltages and currents.
    /// </summary>
    /// <param name="maxIterations">The maximum number of iterations per step.</param>
    /// <param name="steps">The number of steps.</param>
    /// <returns>
    /// <c>true</c> if source stepping succeeded; otherwise <c>false</c>.
    /// </returns>
    protected bool IterateSourceStepping(int maxIterations, int steps)
    {
        // We will slowly ramp up voltages starting at 0 to make sure it converges
        SpiceSharpWarning.Warning(this, Properties.Resources.Simulations_Biasing_StartSourceStepping);

        // We could've ended up with some crazy value, so let's reset it
        for (int i = 0; i <= _state.Solution.Length; i++)
            _state.Solution[i] = 0.0;

        // Start SRC stepping
        bool success = true;
        Iteration.Mode = IterationModes.Junction;
        try
        {
            for (int i = 0; i <= steps; i++)
            {
                Iteration.SourceFactor = i / (double)steps;
                if (!Iterate(maxIterations))
                {
                    SpiceSharpWarning.Warning(this, Properties.Resources.Simulations_Biasing_SourceSteppingFailed);
                    success = false;
                    break;
                }
            }
        }
        finally
        {
            Iteration.SourceFactor = 1.0;
        }

        return success;
    }

    /// <summary>
    /// Iterates towards a solution.
    /// </summary>
    /// <param name="maxIterations">The maximum allowed iterations.</param>
    /// <returns>
    ///   <c>true</c> if the iterations converged to a solution; otherwise, <c>false</c>.
    /// </returns>
    /// <remarks>
    /// A solution that is not a number (NaN) is treated as a failure to converge, such that other methods can still be tried.
    /// </remarks>
    /// <exception cref="SpiceSharpException">Thrown if any behavior cannot load the matrix and/or right hand side vector.</exception>
    /// <exception cref="SingularException">Thrown if the equation matrix is singular.</exception>
    protected virtual bool Iterate(int maxIterations)
    {
        var solver = _state.Solver;
        bool pass = false;
        int iterno = 0;

        try
        {
            while (true)
            {
                // Load the Y-matrix and right hand side vector
                Iteration.IsConvergent = true;
                Load();
                iterno++;

                // Preorder matrix
                if (!_isPreordered)
                {
                    solver.Precondition((matrix, vector)
                        => ModifiedNodalAnalysisHelper<double>.PreorderModifiedNodalAnalysis(matrix, solver.Size - solver.Degeneracy));
                    _isPreordered = true;
                }
                if (Iteration.Mode == IterationModes.Junction)
                    _shouldReorder = true;

                if (_shouldReorder)
                {
                    // Reorder and factor the solver
                    Statistics.ReorderTime.Start();
                    try
                    {
                        int eliminated = solver.OrderAndFactor();
                        if (eliminated < solver.Size)
                        {
                            // We should avoid throwing an exception here, because this may just be a starting
                            // error...
                            SpiceSharpWarning.Warning(this, Properties.Resources.Algebra_SingularMatrixIndexed.FormatString(solver.SingularRow));
                            return false;
                        }
                        _shouldReorder = false;
                    }
                    finally
                    {
                        Statistics.ReorderTime.Stop();
                    }
                }
                else
                {
                    // Just factor the solver (without losing time reordering)
                    Statistics.FactoringTime.Start();
                    try
                    {
                        if (!solver.Factor())
                        {
                            _shouldReorder = true;
                            continue;
                        }
                    }
                    finally
                    {
                        Statistics.FactoringTime.Stop();
                    }
                }

                // The current solution becomes the old solution
                _state.StoreSolution();

                // Solve the equation
                Statistics.SolveTime.Start();
                try
                {
                    solver.ForwardSubstitute(_state.Solution);
                    solver.BackwardSubstitute(_state.Solution);
                }
                finally
                {
                    Statistics.SolveTime.Stop();
                }

                // Reset ground nodes
                solver.GetElement(0).Value = 0.0;
                _state.Solution[0] = 0.0;
                _state.OldSolution[0] = 0.0;

                // Allow behaviors to update with the new solution
                UpdateBehaviors();

                // Exceeded maximum number of iterations
                if (iterno > maxIterations)
                    return false;

                if (BiasingParameters.ForceLinear || (Iteration.IsConvergent && iterno != 1))
                {
                    try
                    {
                        if (BiasingParameters.ForceLinear)
                        {
                            AcceptLinearSolution();
                            return true;
                        }
                        Iteration.IsConvergent = IsConvergent();
                    }
                    catch (Exception ex) when (IsNotANumber(ex))
                    {
                        // More iterations won't help, but another method (e.g. source stepping) might
                        Iteration.IsConvergent = false;
                        SpiceSharpWarning.Warning(this, ex.GetBaseException().Message);
                        return false;
                    }
                }
                else
                    Iteration.IsConvergent = false;

                switch (Iteration.Mode)
                {
                    case IterationModes.Float:
                        if (_nodesets.Count > 0)
                        {
                            if (pass)
                                Iteration.IsConvergent = false;
                            pass = false;
                        }
                        if (Iteration.IsConvergent)
                            return true;
                        break;

                    case IterationModes.Junction:
                        Iteration.Mode = IterationModes.Fix;
                        _shouldReorder = true;
                        break;

                    case IterationModes.Fix:
                        if (Iteration.IsConvergent)
                            Iteration.Mode = IterationModes.Float;
                        pass = true;
                        break;

                    case IterationModes.None:
                        Iteration.Mode = IterationModes.Float;
                        break;

                    default:
                        throw new SpiceSharpException(Properties.Resources.Simulations_InvalidInitializationMode);
                }
            }
        }
        finally
        {
            Statistics.Iterations += iterno;
        }
    }

    /// <summary>
    /// Determines whether an exception was only caused by solutions that are not a number.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>
    ///   <c>true</c> if the exception was caused by a solution that is not a number; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsNotANumber(Exception exception)
    {
        // Convergence tests that run in parallel have their exceptions wrapped
        if (exception is AggregateException aggregate)
            return aggregate.Flatten().InnerExceptions.All(ex => ex is SolutionNotANumberException);
        return exception is SolutionNotANumberException;
    }

    /// <summary>
    /// Stores the solution.
    /// </summary>
    protected void StoreSolution() => _state.StoreSolution();

    /// <summary>
    /// Updates all behaviors that need the new solution after solving an iteration.
    /// </summary>
    protected void UpdateBehaviors()
    {
        foreach (var behavior in _updateBehaviors)
            behavior.Update();
    }

    /// <summary>
    /// Accepts the current solution without iterating any further. This is used if <see cref="BiasingParameters.ForceLinear"/>
    /// is <c>true</c>.
    /// </summary>
    /// <remarks>
    /// The solver is not factored anymore after this.
    /// </remarks>
    /// <exception cref="SpiceSharpException">Thrown if any behavior cannot load the matrix or right hand side vector.</exception>
    /// <exception cref="SolutionNotANumberException">Thrown if a solution is not a number (NaN).</exception>
    protected void AcceptLinearSolution()
    {
        // Another iteration would find the same solution
        _state.Solution.CopyTo(_state.OldSolution);
        Iteration.Mode = IterationModes.Float;

        // Behaviors also calculate their states when loading (e.g. the charge of a capacitor), which
        // still has to be done for the new solution
        Load();
        UpdateBehaviors();

        // This is only used to detect solutions that are not a number
        IsConvergent();
        Iteration.IsConvergent = true;
    }

    /// <summary>
    /// Load the current simulation state solver.
    /// </summary>
    /// <exception cref="SpiceSharpException">Thrown if any behavior cannot load the matrix or right hand side vector.</exception>
    protected void Load()
    {
        OnBeforeLoad(_realStateLoadArgs);

        Statistics.LoadTime.Start();
        try
        {
            // Clear rhs and matrix
            _state.Solver.Reset();
            foreach (var behavior in _loadBehaviors)
                behavior.Load();
        }
        finally
        {
            Statistics.LoadTime.Stop();
        }

        OnAfterLoad(_realStateLoadArgs);
    }

    /// <summary>
    /// Applies nodesets.
    /// </summary>
    /// <param name="sender">The object sending the event.</param>
    /// <param name="e">The event arguments for loading the convergence aids.</param>
    protected void LoadNodeSets(object sender, LoadStateEventArgs e)
    {
        // Nodesets are only released by iterating
        if (BiasingParameters.ForceLinear)
            return;

        // Consider doing nodeset assignments when we're starting out or in trouble
        if (Iteration.Mode != IterationModes.Junction && Iteration.Mode != IterationModes.Fix)
            return;

        // Aid in convergence
        foreach (var aid in _nodesets)
            aid.Aid();
    }

    /// <summary>
    /// Checks that the solution converges to a solution.
    /// </summary>
    /// <returns>
    ///   <c>true</c> if the solution converges; otherwise, <c>false</c>.
    /// </returns>
    /// <exception cref="SolutionNotANumberException">Thrown if a solution is not a number (NaN).</exception>
    protected bool IsConvergent()
    {
        // Check convergence for each node
        var problem = _nodeConvergence.FindProblemVariable(out bool isNaN);
        if (problem is not null)
        {
            ProblemVariable = problem;
            if (isNaN)
                throw new SolutionNotANumberException(problem);
            return false;
        }

        // Check convergence for nodes that are solved by the behaviors themselves (e.g. by a local solver)
        foreach (var behavior in _nodeConvergenceBehaviors)
        {
            if (!behavior.AreNodesConvergent())
            {
                ProblemVariable = behavior.ProblemVariable;
                return false;
            }
        }

        // Device-level convergence tests
        foreach (var behavior in _convergenceBehaviors)
        {
            if (!behavior.IsConvergent())
            {
                // I believe this should return false, but Spice 3f5 and ngSpice don't...

                /*
                 * Each device that checks convergence returns (OK) = 0 regardless
                 * of convergence (eg. Dev2/mos2conv.c). Not being convergent is communicated
                 * through the CKTnoncon variable (state.IsCon for Spice#).
                 * 
                 * The convergence methods are called in CKT/cktop.c at line 121. If an error
                 * occurs, it is returned. If non-convergence is detected through CKTnoncon,
                 * (OK) is returned anyway, so it doesn't make a difference. Remember that 
                 * our devices aren't returning anything else but (OK) anyway.
                 * 
                 * CKTconvTest in turn is called in NI/niconv.c at line 65. The result is
                 * therefore always (OK) too, and so the returned value by NIconvTest()
                 * is always (OK) if each device has tested convergence. Note that 1 is
                 * returned in the case of non-convergence for nodes!
                 * 
                 * Finally, in NI/niiter.c at line 184, when convergence is tested, the result
                 * is used to overwrite CKTnoncon, so there is no way we can still find out if
                 * any device detected non-convergence.
                 */
                return true;
            }
        }

        // Convergence succeeded
        return true;
    }

    #region Methods for calling events

    /// <summary>
    /// Raises the <see cref="BeforeLoad" /> event.
    /// </summary>
    /// <param name="args">The <see cref="LoadStateEventArgs"/> instance containing the event data.</param>
    protected virtual void OnBeforeLoad(LoadStateEventArgs args) => BeforeLoad?.Invoke(this, args);

    /// <summary>
    /// Raises the <see cref="AfterLoad" /> event.
    /// </summary>
    /// <param name="args">The <see cref="LoadStateEventArgs"/> instance containing the event data.</param>
    protected virtual void OnAfterLoad(LoadStateEventArgs args) => AfterLoad?.Invoke(this, args);
    #endregion
}
