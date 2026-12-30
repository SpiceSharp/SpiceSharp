using SpiceSharp.Algebra;
using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;

namespace SpiceSharp.Components.JFETs;

/// <summary>
/// Transient behavior for a <see cref="JFET" />.
/// </summary>
/// <seealso cref="Biasing"/>
/// <seealso cref="ITimeBehavior"/>
[BehaviorFor(typeof(JFET)), AddBehaviorIfNo(typeof(ITimeBehavior))]
public class Time : Biasing,
    ITimeBehavior
{
    private readonly int _gateNode, _drainPrimeNode, _sourcePrimeNode;
    private readonly ITimeSimulationState _time;
    private readonly ElementSet<double> _elements;
    private readonly IDerivative _qgs, _qgd;
    private double _capCurrentGs, _capCurrentGd;

    /// <inheritdoc/>
    public override double Cg => base.Cg + (_capCurrentGs + _capCurrentGd) * Parameters.ParallelMultiplier;

    /// <inheritdoc/>
    public override double Cd => base.Cd - _capCurrentGd * Parameters.ParallelMultiplier;

    /// <inheritdoc/>
    public override double Cgd => base.Cgd + _capCurrentGd * Parameters.ParallelMultiplier;

    /// <summary>
    /// Gets the gate-source capacitance.
    /// </summary>
    /// <value>
    /// The gate-source capacitance.
    /// </value>
    public double CapGs => LocalCapGs * Parameters.ParallelMultiplier;

    /// <summary>
    /// The gate-source capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapGs { get; private set; }

    /// <summary>
    /// Gets the gate-drain capacitance.
    /// </summary>
    /// <value>
    /// The gate-drain capacitance.
    /// </value>
    public double CapGd => LocalCapGd * Parameters.ParallelMultiplier;

    /// <summary>
    /// The gate-drain capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapGd { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Time"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Time(IComponentBindingContext context) : base(context)
    {
        _time = context.GetState<ITimeSimulationState>();
        var method = context.GetState<IIntegrationMethod>();
        _qgs = method.CreateDerivative();
        _qgd = method.CreateDerivative();

        // Voltages are limited with respect to the last ones, so they have to go back together with the solution
        method.RegisterState(new RestorableState<(double Gs, double Gd)>(
            () => (Vgs, Vgd),
            voltages => (Vgs, Vgd) = voltages));

        _gateNode = BiasingState.Map[BiasingState.GetSharedVariable(context.Nodes[1])];
        _drainPrimeNode = BiasingState.Map[DrainPrime];
        _sourcePrimeNode = BiasingState.Map[SourcePrime];

        _elements = new ElementSet<double>(BiasingState.Solver, [
            new MatrixLocation(_gateNode, _drainPrimeNode),
            new MatrixLocation(_gateNode, _sourcePrimeNode),
            new MatrixLocation(_drainPrimeNode, _gateNode),
            new MatrixLocation(_sourcePrimeNode, _gateNode),
            new MatrixLocation(_gateNode, _gateNode),
            new MatrixLocation(_drainPrimeNode, _drainPrimeNode),
            new MatrixLocation(_sourcePrimeNode, _sourcePrimeNode)
        ], [_gateNode, _drainPrimeNode, _sourcePrimeNode]);
    }

    /// <inheritdoc/>
    void ITimeBehavior.InitializeStates()
    {
        // Without an operating point, the bias point is still the one of a previous execution
        if (_time.UseIc)
            ResetBias();
        _capCurrentGs = _capCurrentGd = 0;

        double vgs = _time.UseIc && Parameters.InitialVgs.Given ?
            ModelParameters.JFETType * Parameters.InitialVgs.Value : Vgs;
        double vds = _time.UseIc && Parameters.InitialVds.Given ?
            ModelParameters.JFETType * Parameters.InitialVds.Value : Vgs - Vgd;
        double vgd = vgs - vds;
        CalculateStates(vgs, vgd);
    }

    /// <inheritdoc/>
    protected override void Load()
    {
        base.Load();
        if (_time.UseDc)
        {
            _capCurrentGs = _capCurrentGd = 0;
            return;
        }

        // Calculate the states
        double vgs = Vgs;
        double vgd = Vgd;
        CalculateStates(vgs, vgd);

        // Integrate and add contributions
        _qgs.Derive();
        double ggs = _qgs.GetContributions(LocalCapGs).Jacobian;
        double cg = _qgs.Derivative;
        _qgd.Derive();
        double ggd = _qgd.GetContributions(LocalCapGd).Jacobian;
        cg += _qgd.Derivative;
        double cd = -_qgd.Derivative;
        double cgd = _qgd.Derivative;
        _capCurrentGs = _qgs.Derivative;
        _capCurrentGd = _qgd.Derivative;

        double ceqgd = ModelParameters.JFETType * (cgd - ggd * vgd);
        double ceqgs = ModelParameters.JFETType * (cg - cgd - ggs * vgs);
        double cdreq = ModelParameters.JFETType * (cd + cgd);

        double m = Parameters.ParallelMultiplier;
        _elements.Add(
            // Y-matrix
            -ggd * m,
            -ggs * m,
            -ggd * m,
            -ggs * m,
            (ggd + ggs) * m,
            ggd * m,
            ggs * m,
            // RHS vector
            (-ceqgs - ceqgd) * m,
            (-cdreq + ceqgd) * m,
            (cdreq + ceqgs) * m);
    }

    /// <summary>
    /// Calculates the states.
    /// </summary>
    /// <param name="vgs">The gate-source voltage.</param>
    /// <param name="vgd">The gate-drain voltage.</param>
    private void CalculateStates(double vgs, double vgd)
    {
        // Charge storage elements
        double czgs = TempCapGs * Parameters.Area;
        double czgd = TempCapGd * Parameters.Area;
        double twop = TempGatePotential + TempGatePotential;
        double fcpb2 = CorDepCap * CorDepCap;
        double czgsf2 = czgs / ModelTemperature.F2;
        double czgdf2 = czgd / ModelTemperature.F2;
        if (vgs < CorDepCap)
        {
            double sarg = Math.Sqrt(1 - vgs / TempGatePotential);
            _qgs.Value = twop * czgs * (1 - sarg);
            LocalCapGs = czgs / sarg;
        }
        else
        {
            _qgs.Value = czgs * F1 + czgsf2 *
                          (ModelTemperature.F3 * (vgs - CorDepCap) + (vgs * vgs - fcpb2) / (twop + twop));
            LocalCapGs = czgsf2 * (ModelTemperature.F3 + vgs / twop);
        }

        if (vgd < CorDepCap)
        {
            double sarg = Math.Sqrt(1 - vgd / TempGatePotential);
            _qgd.Value = twop * czgd * (1 - sarg);
            LocalCapGd = czgd / sarg;
        }
        else
        {
            _qgd.Value = czgd * F1 + czgdf2 *
                          (ModelTemperature.F3 * (vgd - CorDepCap) + (vgd * vgd - fcpb2) / (twop + twop));
            LocalCapGd = czgdf2 * (ModelTemperature.F3 + vgd / twop);
        }
    }
}
