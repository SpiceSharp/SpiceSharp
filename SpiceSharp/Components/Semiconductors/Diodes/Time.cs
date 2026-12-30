using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;

namespace SpiceSharp.Components.Diodes;

/// <summary>
/// Transient behavior for a <see cref="Diode"/>
/// </summary>
/// <seealso cref="Dynamic"/>
/// <seealso cref="ITimeBehavior"/>
[BehaviorFor(typeof(Diode)), AddBehaviorIfNo(typeof(ITimeBehavior))]
[GeneratedParameters]
public partial class Time : Dynamic,
    ITimeBehavior
{
    private readonly IDerivative _capCharge;
    private readonly ITimeSimulationState _time;

    /// <summary>
    /// Gets the diode capacitor current.
    /// </summary>
    /// <value>
    /// The diode capacitor current.
    /// </value>
    [ParameterName("capcur"), ParameterInfo("Diode capacitor current")]
    public double CapCurrent => LocalCapCurrent * Parameters.ParallelMultiplier;

    /// <summary>
    /// The capacitor current of a single diode (not including parallel or series multipliers).
    /// </summary>
    protected double LocalCapCurrent => _capCharge.Derivative;

    /// <summary>
    /// The conduction current of a single diode (not including parallel or series multipliers).
    /// </summary>
    protected double LocalConductionCurrent { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Time"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Time(IComponentBindingContext context)
        : base(context)
    {
        _time = context.GetState<ITimeSimulationState>();
        var method = context.GetState<IIntegrationMethod>();
        _capCharge = method.CreateDerivative();

        // Voltages are limited with respect to the last ones, so they have to go back together with the solution
        method.RegisterState(new RestorableState<double>(
            () => LocalVoltage,
            voltage => LocalVoltage = voltage));
    }

    /// <inheritdoc/>
    void ITimeBehavior.InitializeStates()
    {
        // Without an operating point, the bias point is still the one of a previous execution
        if (_time.UseIc)
            ResetBias();
        LocalConductionCurrent = LocalCurrent;

        double vd = _time.UseIc && Parameters.InitCond.Given ?
            Parameters.InitCond.Value / Parameters.SeriesMultiplier :
            (Variables.PosPrime.Value - Variables.Negative.Value) / Parameters.SeriesMultiplier;
        CalculateCapacitance(vd);
        _capCharge.Value = LocalCapCharge;
    }

    /// <inheritdoc/>
    protected override void Load()
    {
        base.Load();
        LocalConductionCurrent = LocalCurrent;
        if (_time.UseDc)
            return;

        // Calculate the capacitance
        double n = Parameters.SeriesMultiplier;
        double m = Parameters.ParallelMultiplier;
        double vd = (Variables.PosPrime.Value - Variables.Negative.Value) / n;
        CalculateCapacitance(vd);

        // Integrate
        _capCharge.Value = LocalCapCharge;
        _capCharge.Derive();
        var info = _capCharge.GetContributions(LocalCapacitance, vd);
        double geq = info.Jacobian * m / n;
        double ceq = info.Rhs * m;

        // Store the current
        LocalCurrent += LocalCapCurrent;

        Elements.Add(
            // Y-matrix
            0, geq, geq, -geq, -geq, 0, 0,
            // RHS vector
            ceq, -ceq);
    }
}
