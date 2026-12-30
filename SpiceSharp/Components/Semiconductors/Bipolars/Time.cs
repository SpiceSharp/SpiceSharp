using SpiceSharp.Algebra;
using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;

namespace SpiceSharp.Components.Bipolars;

/// <summary>
/// Transient behavior for a <see cref="BipolarJunctionTransistor"/>.
/// </summary>
/// <seealso cref="Dynamic"/>
/// <seealso cref="ITimeBehavior"/>
[BehaviorFor(typeof(BipolarJunctionTransistor)), AddBehaviorIfNo(typeof(ITimeBehavior))]
[GeneratedParameters]
public partial class Time : Dynamic,
    ITimeBehavior
{
    private readonly IDerivative _biasingStateChargeBe, _biasingStateChargeBc, _biasingStateChargeCs, _biasingStateChargeBx;
    private readonly StateValue<double> _biasingStateExcessPhaseCurrentBc;
    private readonly IIntegrationMethod _method;
    private readonly int _baseNode, _emitterNode, _substrateNode, _collectorPrimeNode, _basePrimeNode, _emitterPrimeNode;
    private readonly ITimeSimulationState _time;
    private readonly ElementSet<double> _elements;
    private readonly double[] _values = new double[19];
    private double _capCurrentCollector, _capCurrentBase, _capCurrentSubstrate;

    /// <inheritdoc/>
    public override double CollectorCurrent => base.CollectorCurrent + _capCurrentCollector * Parameters.ParallelMultiplier;

    /// <inheritdoc/>
    public override double BaseCurrent => base.BaseCurrent + _capCurrentBase * Parameters.ParallelMultiplier;

    /// <inheritdoc/>
    public override double Power
    {
        get
        {
            // The current into the substrate also leaves through the emitter
            double substrate = ModelParameters.BipolarType * _capCurrentSubstrate * Parameters.ParallelMultiplier;
            return base.Power + substrate * (BiasingState.Solution[_substrateNode] - BiasingState.Solution[_emitterNode]);
        }
    }

    /// <summary>
    /// Gets the base-emitter capacitor current.
    /// </summary>
    /// <value>
    /// The base-emitter capacitor current.
    /// </value>
    [ParameterName("cqbe"), ParameterInfo("Capacitance current due to charges in the B-E junction")]
    public double CapCurrentBe => _biasingStateChargeBe.Derivative * Parameters.ParallelMultiplier;

    /// <summary>
    /// Gets the base-collector capacitor current.
    /// </summary>
    /// <value>
    /// The base-collector capacitor current.
    /// </value>
    [ParameterName("cqbc"), ParameterInfo("Capacitance current due to charges in the B-C junction")]
    public double CapCurrentBc => _biasingStateChargeBc.Derivative * Parameters.ParallelMultiplier;

    /// <summary>
    /// Gets the collector-substrate capacitor current.
    /// </summary>
    /// <value>
    /// The collector-substrate capacitor current.
    /// </value>
    [ParameterName("cqcs"), ParameterInfo("Capacitance current due to charges in the C-S junction")]
    public double CapCurrentCs => _biasingStateChargeCs.Derivative * Parameters.ParallelMultiplier;

    /// <summary>
    /// Gets the base-X capacitor current.
    /// </summary>
    /// <value>
    /// The base-X capacitor current.
    /// </value>
    [ParameterName("cqbx"), ParameterInfo("Capacitance current due to charges in the B-X junction")]
    public double CapCurrentBx => _biasingStateChargeBx.Derivative * Parameters.ParallelMultiplier;

    /// <summary>
    /// Gets the excess phase base-X capacitor current.
    /// </summary>
    /// <value>
    /// The excess phase base-X capacitor current.
    /// </value>
    [ParameterName("cexbc"), ParameterInfo("Total capacitance in B-X junction")]
    public double CurrentExBc => _biasingStateExcessPhaseCurrentBc.Value * Parameters.ParallelMultiplier;

    /// <inheritdoc/>
    protected sealed override double LocalChargeBe
    {
        get => _biasingStateChargeBe.Value;
        set => _biasingStateChargeBe.Value = value;
    }

    /// <inheritdoc/>
    protected sealed override double LocalChargeBc
    {
        get => _biasingStateChargeBc.Value;
        set => _biasingStateChargeBc.Value = value;
    }

    /// <inheritdoc/>
    protected sealed override double LocalChargeCs
    {
        get => _biasingStateChargeCs.Value;
        set => _biasingStateChargeCs.Value = value;
    }

    /// <inheritdoc/>
    protected sealed override double LocalChargeBx
    {
        get => _biasingStateChargeBx.Value;
        set => _biasingStateChargeBx.Value = value;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Time"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Time(IComponentBindingContext context)
        : base(context)
    {
        _time = context.GetState<ITimeSimulationState>();

        _baseNode = BiasingState.Map[BiasingState.GetSharedVariable(context.Nodes[1])];
        _emitterNode = BiasingState.Map[BiasingState.GetSharedVariable(context.Nodes[2])];
        _substrateNode = BiasingState.Map[BiasingState.GetSharedVariable(context.Nodes[3])];
        _collectorPrimeNode = BiasingState.Map[CollectorPrime];
        _basePrimeNode = BiasingState.Map[BasePrime];
        _emitterPrimeNode = BiasingState.Map[EmitterPrime];

        _elements = new ElementSet<double>(BiasingState.Solver, [
            new MatrixLocation(_baseNode, _baseNode),
            new MatrixLocation(_collectorPrimeNode, _collectorPrimeNode),
            new MatrixLocation(_basePrimeNode, _basePrimeNode),
            new MatrixLocation(_emitterPrimeNode, _emitterPrimeNode),
            new MatrixLocation(_collectorPrimeNode, _basePrimeNode),
            new MatrixLocation(_basePrimeNode, _collectorPrimeNode),
            new MatrixLocation(_basePrimeNode, _emitterPrimeNode),
            new MatrixLocation(_emitterPrimeNode, _collectorPrimeNode),
            new MatrixLocation(_emitterPrimeNode, _basePrimeNode),
            new MatrixLocation(_substrateNode, _substrateNode),
            new MatrixLocation(_collectorPrimeNode, _substrateNode),
            new MatrixLocation(_substrateNode, _collectorPrimeNode),
            new MatrixLocation(_baseNode, _collectorPrimeNode),
            new MatrixLocation(_collectorPrimeNode, _baseNode)
        ], [_baseNode, _substrateNode, _collectorPrimeNode, _basePrimeNode, _emitterPrimeNode]);

        _method = context.GetState<IIntegrationMethod>();
        _biasingStateChargeBe = _method.CreateDerivative();
        _biasingStateChargeBc = _method.CreateDerivative();
        _biasingStateChargeCs = _method.CreateDerivative();
        _biasingStateChargeBx = _method.CreateDerivative(false); // Spice 3f5 does not include this state for LTE calculations
        _biasingStateExcessPhaseCurrentBc = new StateValue<double>(3);
        _method.RegisterState(_biasingStateExcessPhaseCurrentBc);

        // Voltages are limited with respect to the last ones, so they have to go back together with the solution
        _method.RegisterState(new RestorableState<(double Be, double Bc)>(
            () => (VoltageBe, VoltageBc),
            voltages => (VoltageBe, VoltageBc) = voltages));
    }

    /// <inheritdoc/>
    void ITimeBehavior.InitializeStates()
    {
        _capCurrentCollector = _capCurrentBase = _capCurrentSubstrate = 0;

        // Calculate capacitances
        double vbe, vbc, vbx, vcs;
        if (_time.UseIc)
        {
            // Without an operating point, the bias point is still the one of a previous execution
            ResetBias();

            vbe = Parameters.InitialVoltageBe.Given ?
                ModelParameters.BipolarType * Parameters.InitialVoltageBe.Value :
                ModelParameters.BipolarType * (BiasingState.Solution[_basePrimeNode] - BiasingState.Solution[_emitterPrimeNode]);
            double vce = Parameters.InitialVoltageCe.Given ?
                ModelParameters.BipolarType * Parameters.InitialVoltageCe.Value :
                ModelParameters.BipolarType * (BiasingState.Solution[_collectorPrimeNode] - BiasingState.Solution[_emitterPrimeNode]);
            vbc = vbe - vce;
            vbx = vbc;
            vcs = 0;

            // There is no operating point, so the currents and base charge still need to be calculated
            CalculateCurrents(vbe, vbc, out _, out _, out _, out _);
        }
        else
        {
            vbe = VoltageBe;
            vbc = VoltageBc;
            vbx = ModelParameters.BipolarType * (BiasingState.Solution[_baseNode] - BiasingState.Solution[_collectorPrimeNode]);
            vcs = ModelParameters.BipolarType * (BiasingState.Solution[_substrateNode] - BiasingState.Solution[_collectorPrimeNode]);
        }
        CalculateCapacitances(vbe, vbc, vbx, vcs);
        _biasingStateExcessPhaseCurrentBc.Value = CurrentBe / BaseCharge;
    }

    /// <inheritdoc/>
    protected override void Load()
    {
        base.Load();
        if (_time.UseDc)
        {
            _capCurrentCollector = _capCurrentBase = _capCurrentSubstrate = 0;
            return;
        }
        double gpi = 0.0;
        double gmu = 0.0;
        double cb = 0.0;
        double cc = 0.0;

        double vbe = VoltageBe;
        double vbc = VoltageBc;
        double vbx = VoltageBx;
        double vcs = VoltageCs;
        CalculateCapacitances(vbe, vbc, vbx, vcs);

        _biasingStateChargeBe.Derive();
        var info = _biasingStateChargeBe.GetContributions(Geqcb);
        double geqcb = info.Jacobian; // Multiplies geqcb with method.Slope (ag[0])
        gpi += _biasingStateChargeBe.GetContributions(LocalCapBe).Jacobian;
        cb += _biasingStateChargeBe.Derivative;
        _biasingStateChargeBc.Derive();
        gmu += _biasingStateChargeBc.GetContributions(LocalCapBc).Jacobian;
        cb += _biasingStateChargeBc.Derivative;
        cc -= _biasingStateChargeBc.Derivative;

        // Charge storage for c-s and b-x junctions
        _biasingStateChargeCs.Derive();
        double gccs = _biasingStateChargeCs.GetContributions(LocalCapCs).Jacobian;
        _biasingStateChargeBx.Derive();
        double geqbx = _biasingStateChargeBx.GetContributions(LocalCapBx).Jacobian;

        // Store the capacitive currents that flow into the terminals
        _capCurrentCollector = cc - _biasingStateChargeCs.Derivative - _biasingStateChargeBx.Derivative;
        _capCurrentBase = cb + _biasingStateChargeBx.Derivative;
        _capCurrentSubstrate = _biasingStateChargeCs.Derivative;

        // Load current excitation vector
        double ceqcs = ModelParameters.BipolarType * (_biasingStateChargeCs.Derivative - vcs * gccs);
        double ceqbx = ModelParameters.BipolarType * (_biasingStateChargeBx.Derivative - vbx * geqbx);
        double ceqbe = ModelParameters.BipolarType * (cc + cb - vbe * gpi + vbc * -geqcb);
        double ceqbc = ModelParameters.BipolarType * (-cc + -vbc * gmu);

        double m = Parameters.ParallelMultiplier;

        // Y-matrix
        _values[0] = geqbx * m;
        _values[1] = (gmu + gccs + geqbx) * m;
        _values[2] = (gpi + gmu + geqcb) * m;
        _values[3] = gpi * m;
        _values[4] = -gmu * m;
        _values[5] = (-gmu - geqcb) * m;
        _values[6] = -gpi * m;
        _values[7] = geqcb * m;
        _values[8] = (-gpi - geqcb) * m;
        _values[9] = gccs * m;
        _values[10] = -gccs * m;
        _values[11] = -gccs * m;
        _values[12] = -geqbx * m;
        _values[13] = -geqbx * m;

        // RHS vector
        _values[14] = -ceqbx * m;
        _values[15] = -ceqcs * m;
        _values[16] = (ceqcs + ceqbx + ceqbc) * m;
        _values[17] = (-ceqbe - ceqbc) * m;
        _values[18] = ceqbe * m;
        _elements.Add(_values);
    }

    /// <inheritdoc/>
    protected override void Initialize(out double vbe, out double vbc)
    {
        if (Iteration.Mode == IterationModes.Junction && _time.UseDc && _time.UseIc)
        {
            vbe = ModelParameters.BipolarType * Parameters.InitialVoltageBe;
            double vce = ModelParameters.BipolarType * Parameters.InitialVoltageCe;
            vbc = vbe - vce;
            return;
        }
        base.Initialize(out vbe, out vbc);
    }

    /// <inheritdoc/>
    protected override void ExcessPhaseCalculation(ref double cc, ref double cex, ref double gex)
    {
        double td = ModelTemperature.ExcessPhaseFactor;
        if (td.Equals(0) || _time.UseDc)
        {
            // There is no excess phase for a constant current
            _biasingStateExcessPhaseCurrentBc.Value = cex;
            return;
        }

        /* 
         * weil's approx. for excess phase applied with backward - 
         * euler integration
         */
        double cbe = cex;
        double gbe = gex;

        double delta = _method.GetPreviousTimestep(0);
        double prevdelta = _method.GetPreviousTimestep(1);
        double arg1 = delta / td;
        double arg2 = 3 * arg1;
        arg1 = arg2 * arg1;
        double denom = 1 + arg1 + arg2;
        double arg3 = arg1 / denom;

        cc = (_biasingStateExcessPhaseCurrentBc.GetPreviousValue(1) * (1 + delta / prevdelta + arg2)
            - _biasingStateExcessPhaseCurrentBc.GetPreviousValue(2) * delta / prevdelta) / denom;
        cex = cbe * arg3;
        gex = gbe * arg3;
        _biasingStateExcessPhaseCurrentBc.Value = cc + cex / BaseCharge;
    }
}
