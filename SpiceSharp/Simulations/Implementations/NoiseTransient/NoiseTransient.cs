using SpiceSharp.Behaviors;
using SpiceSharp.Entities;
using SpiceSharp.ParameterSets;
using System.Collections.Generic;

namespace SpiceSharp.Simulations;

/// <summary>
/// A class that implements a transient noise analysis: a regular time-domain analysis in which every
/// device also injects a stochastic current derived from its own noise density at its running
/// operating point.
/// </summary>
/// <seealso cref="Transient" />
public partial class NoiseTransient : Transient,
    IBehavioral<ITimeNoiseBehavior>,
    IStateful<ITimeNoiseSimulationState>,
    IParameterized<NoiseTransientParameters>
{
    private TimeNoiseSimulationState _state;
    private IIntegrationMethod _method;
    private BehaviorList<ITimeNoiseBehavior> _noiseBehaviors;

    /// <summary>
    /// Gets the transient noise parameters.
    /// </summary>
    /// <value>
    /// The transient noise parameters.
    /// </value>
    public NoiseTransientParameters NoiseParameters { get; } = new NoiseTransientParameters();

    /// <inheritdoc/>
    NoiseTransientParameters IParameterized<NoiseTransientParameters>.Parameters => NoiseParameters;

    /// <inheritdoc/>
    ITimeNoiseSimulationState IStateful<ITimeNoiseSimulationState>.State => _state;

    /// <summary>
    /// Initializes a new instance of the <see cref="NoiseTransient"/> class.
    /// </summary>
    /// <param name="name">The name of the simulation.</param>
    /// <exception cref="System.ArgumentNullException">Thrown if <paramref name="name"/> is <c>null</c>.</exception>
    public NoiseTransient(string name)
        : base(name)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NoiseTransient"/> class.
    /// </summary>
    /// <param name="name">The name of the simulation.</param>
    /// <param name="parameters">The time parameters.</param>
    /// <exception cref="System.ArgumentNullException">Thrown if <paramref name="name"/> or
    /// <paramref name="parameters"/> is <c>null</c>.</exception>
    public NoiseTransient(string name, TimeParameters parameters)
        : base(name, parameters)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NoiseTransient"/> class.
    /// </summary>
    /// <param name="name">The name of the simulation.</param>
    /// <param name="step">The step size.</param>
    /// <param name="final">The final time.</param>
    /// <param name="maximumNoiseFrequency">The maximum noise frequency.</param>
    /// <exception cref="System.ArgumentNullException">Thrown if <paramref name="name"/> is <c>null</c>.</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">Thrown if <paramref name="maximumNoiseFrequency"/>
    /// is not positive.</exception>
    public NoiseTransient(string name, double step, double final, double maximumNoiseFrequency)
        : base(name, step, final)
    {
        NoiseParameters.MaximumNoiseFrequency = maximumNoiseFrequency;
    }

    /// <inheritdoc />
    /// <exception cref="SpiceSharpException">Thrown if no maximum noise frequency was specified, or if the
    /// minimum noise frequency is not below it.</exception>
    protected override void CreateStates()
    {
        base.CreateStates();

        // Without a band limit every source would be silent rather than white, so refuse to run
        // instead of quietly producing a noiseless transient analysis.
        if (!(NoiseParameters.MaximumNoiseFrequency > 0.0))
            throw new SpiceSharpException(Properties.Resources.Simulations_NoiseTransient_NoMaximumFrequency.FormatString(Name));
        if (NoiseParameters.MinimumNoiseFrequency.Given && NoiseParameters.MinimumNoiseFrequency.Value >= NoiseParameters.MaximumNoiseFrequency)
            throw new SpiceSharpException(Properties.Resources.Simulations_NoiseTransient_InvalidMinimumFrequency.FormatString(Name));

        _method = GetState<IIntegrationMethod>();

        // Unless a minimum noise frequency is given, the run length is what sets the lowest frequency
        // of the flicker noise ladder: a run cannot resolve any frequency below its own reciprocal.
        _state = new TimeNoiseSimulationState(Name, _method, NoiseParameters, TimeParameters.StopTime);
    }

    /// <inheritdoc />
    protected override void CreateBehaviors(IEntityCollection entities)
    {
        base.CreateBehaviors(entities);
        _noiseBehaviors = EntityBehaviors.GetBehaviorList<ITimeNoiseBehavior>();
    }

    /// <inheritdoc/>
    protected override IEnumerable<int> Execute(int mask = Exports)
    {
        // The devices stamp their noise current whenever they are loaded, which includes the
        // operating point. The realization that a previous execution ended with has to be gone by
        // then, or it would bias the circuit.
        _state.Reset();
        foreach (int exportType in base.Execute(mask))
            yield return exportType;
    }

    /// <inheritdoc/>
    protected override void InitializeStates()
    {
        base.InitializeStates();

        // The devices compute their noise densities from the operating point first, so that the
        // stationary realization that is drawn here already has the right amplitude. Probing does
        // that, and whatever it does to the shaping states and streams over a timestep of 0 is
        // discarded when the sources are restarted.
        ProbeNoise(0.0);
        _state.Initialize();
    }

    /// <inheritdoc/>
    protected override void Probe()
    {
        base.Probe();
        ProbeNoise(_method.GetPreviousTimestep(0));
    }

    /// <summary>
    /// Probes all noise behaviors for a timestep.
    /// </summary>
    /// <param name="delta">The timestep, in seconds.</param>
    private void ProbeNoise(double delta)
    {
        // Set noise shaping coefficients, then pass this to all noise sources
        _state.SetCurrentPoint(delta);
        foreach (var behavior in _noiseBehaviors)
            behavior.ProbeNoise();
    }
}
