using SpiceSharp.Algebra;
using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Components.Semiconductors;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.Bipolars;

/// <summary>
/// DC biasing behavior for a <see cref="BipolarJunctionTransistor" />.
/// </summary>
/// <seealso cref="Temperature"/>
/// <seealso cref="IBiasingBehavior"/>
/// <seealso cref="IConvergenceBehavior"/>
[BehaviorFor(typeof(BipolarJunctionTransistor)), AddBehaviorIfNo(typeof(IBiasingBehavior))]
[GeneratedParameters]
public partial class Biasing : Temperature,
    IBiasingBehavior,
    IConvergenceBehavior
{
    private readonly int _collectorNode, _baseNode, _emitterNode, _collectorPrimeNode, _basePrimeNode, _emitterPrimeNode;
    private readonly ElementSet<double> _elements;
    private readonly double[] _values = new double[21];
    private readonly string _substrateName;
    private IVariable<double> _substrate;

    /// <summary>
    /// Gets the base configuration of the simulation.
    /// </summary>
    protected BiasingParameters BaseConfiguration { get; private set; }

    /// <summary>
    /// Gets the base-emitter voltage.
    /// </summary>
    /// <value>
    /// The base-emitter voltage.
    /// </value>
    [ParameterName("vbe"), ParameterInfo("B-E voltage")]
    public double VoltageBe { get; protected set; }

    /// <summary>
    /// Gets the base-collector voltage.
    /// </summary>
    /// <value>
    /// The base-collector voltage.
    /// </value>
    [ParameterName("vbc"), ParameterInfo("B-C voltage")]
    public double VoltageBc { get; protected set; }

    /// <summary>
    /// Gets the collector current.
    /// </summary>
    /// <value>
    /// The collector current.
    /// </value>
    [ParameterName("cc"), ParameterName("ic"), ParameterInfo("Current at collector node")]
    public virtual double CollectorCurrent => LocalCollectorCurrent * Parameters.ParallelMultiplier;

    /// <summary>
    /// The collector conduction current of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCollectorCurrent { get; set; }

    /// <summary>
    /// Gets the base current.
    /// </summary>
    /// <value>
    /// The base current.
    /// </value>
    [ParameterName("cb"), ParameterName("ib"), ParameterInfo("Current at base node")]
    public virtual double BaseCurrent => LocalBaseCurrent * Parameters.ParallelMultiplier;

    /// <summary>
    /// The base conduction current of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalBaseCurrent { get; set; }

    /// <summary>
    /// Gets the small signal input conductance - pi.
    /// </summary>
    /// <value>
    /// The small signal input conductance - pi.
    /// </value>
    [ParameterName("gpi"), ParameterInfo("Small signal input conductance - pi")]
    public double ConductancePi => LocalConductancePi * Parameters.ParallelMultiplier;

    /// <summary>
    /// The small signal input conductance - pi of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalConductancePi { get; set; }

    /// <summary>
    /// Gets the small signal conductance mu.
    /// </summary>
    /// <value>
    /// The small signal conductance mu.
    /// </value>
    [ParameterName("gmu"), ParameterInfo("Small signal conductance - mu")]
    public double ConductanceMu => LocalConductanceMu * Parameters.ParallelMultiplier;

    /// <summary>
    /// The small signal conductance - mu of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalConductanceMu { get; set; }

    /// <summary>
    /// Gets the transconductance.
    /// </summary>
    /// <value>
    /// The transconductance.
    /// </value>
    [ParameterName("gm"), ParameterInfo("Small signal transconductance")]
    public double Transconductance => LocalTransconductance * Parameters.ParallelMultiplier;

    /// <summary>
    /// The transconductance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalTransconductance { get; set; }

    /// <summary>
    /// Gets the output conductance.
    /// </summary>
    /// <value>
    /// The output conductance.
    /// </value>
    [ParameterName("go"), ParameterInfo("Small signal output conductance")]
    public double OutputConductance => LocalOutputConductance * Parameters.ParallelMultiplier;

    /// <summary>
    /// The output conductance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalOutputConductance { get; set; }

    /// <summary>
    /// Gets the conductance - X.
    /// </summary>
    /// <value>
    /// The conductance - X.
    /// </value>
    /// <remarks>
    /// This is the value of a single transistor (not including the parallel multiplier).
    /// </remarks>
    public double ConductanceX { get; protected set; }

    /// <summary>
    /// Gets the derivative of the current through the base resistance to the base-emitter voltage, because
    /// the base resistance depends on it.
    /// </summary>
    /// <value>
    /// The derivative to the base-emitter voltage.
    /// </value>
    /// <remarks>
    /// This is the value of a single transistor (not including the parallel multiplier). It is not part of
    /// the biasing Y-matrix, which only affects convergence, but the small-signal behavior needs it.
    /// </remarks>
    protected double ConductanceXBe { get; private set; }

    /// <summary>
    /// Gets the derivative of the current through the base resistance to the base-collector voltage, because
    /// the base resistance depends on it.
    /// </summary>
    /// <value>
    /// The derivative to the base-collector voltage.
    /// </value>
    /// <remarks>
    /// This is the value of a single transistor (not including the parallel multiplier). It is not part of
    /// the biasing Y-matrix, which only affects convergence, but the small-signal behavior needs it.
    /// </remarks>
    protected double ConductanceXBc { get; private set; }

    /// <summary>
    /// Gets the instantaneously dissipated power.
    /// </summary>
    /// <value>
    /// The instantaneously dissipated power.
    /// </value>
    [ParameterName("p"), ParameterInfo("Power dissipation")]
    public virtual double Power
    {
        get
        {
            double value = CollectorCurrent * BiasingState.Solution[_collectorNode];
            value += BaseCurrent * BiasingState.Solution[_baseNode];
            value -= (CollectorCurrent + BaseCurrent) * BiasingState.Solution[_emitterNode];

            // The currents are those of an NPN-equivalent device, while the node voltages are the actual ones
            return ModelParameters.BipolarType * value;
        }
    }

    /// <summary>
    /// Gets the external base node.
    /// </summary>
    /// <value>
    /// The external base node.
    /// </value>
    protected IVariable<double> Base { get; private set; }

    /// <summary>
    /// Gets the substrate node.
    /// </summary>
    /// <value>
    /// The substrate node.
    /// </value>
    /// <remarks>
    /// The biasing behavior does not load anything on the substrate, so the node is not created here: the
    /// matrix would be singular if nothing else is connected to it. The substrate is ground in that case.
    /// This should only be used after all behaviors have been created.
    /// </remarks>
    protected IVariable<double> Substrate => _substrate ??= FindSubstrate();

    /// <summary>
    /// Gets the internal collector node.
    /// </summary>
    /// <value>
    /// The internal collector node.
    /// </value>
    protected IVariable<double> CollectorPrime { get; private set; }

    /// <summary>
    /// Gets the internal base node.
    /// </summary>
    /// <value>
    /// The internal base node.
    /// </value>
    protected IVariable<double> BasePrime { get; private set; }

    /// <summary>
    /// Gets the internal emitter node.
    /// </summary>
    /// <value>
    /// The internal emitter node.
    /// </value>
    protected IVariable<double> EmitterPrime { get; private set; }

    /// <summary>
    /// Gets the base-emitter current.
    /// </summary>
    /// <value>
    /// The base-emitter current.
    /// </value>
    /// <remarks>
    /// This is the value of a single transistor (not including the parallel multiplier).
    /// </remarks>
    public virtual double CurrentBe { get; protected set; }

    /// <summary>
    /// Gets the base-collector current.
    /// </summary>
    /// <value>
    /// The base-collector current.
    /// </value>
    /// <remarks>
    /// This is the value of a single transistor (not including the parallel multiplier).
    /// </remarks>
    public virtual double CurrentBc { get; protected set; }

    /// <summary>
    /// Gets the base-emitter conductance.
    /// </summary>
    /// <value>
    /// The base-emitter conductance.
    /// </value>
    /// <remarks>
    /// This is the value of a single transistor (not including the parallel multiplier).
    /// </remarks>
    public double CondBe { get; protected set; }

    /// <summary>
    /// Gets the base-collector conductance.
    /// </summary>
    /// <value>
    /// The base-collector conductance.
    /// </value>
    /// <remarks>
    /// This is the value of a single transistor (not including the parallel multiplier).
    /// </remarks>
    public double CondBc { get; protected set; }

    /// <summary>
    /// Gets the base charge.
    /// </summary>
    /// <value>
    /// The base charge.
    /// </value>
    public double BaseCharge { get; protected set; }

    /// <summary>
    /// TODO: Try to factor out this part of the biasing behavior.
    /// Gets or sets the charge to collector voltage derivative.
    /// </summary>
    public double Dqbdvc { get; protected set; }

    /// <summary>
    /// TODO: Try to factor our this part of the biasing behavior.
    /// Gets or sets the charge to emitter voltage derivative.
    /// </summary>
    public double Dqbdve { get; protected set; }

    /// <summary>
    /// Gets the iteration.
    /// </summary>
    /// <value>
    /// The iteration.
    /// </value>
    protected IIterationSimulationState Iteration { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Biasing"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Biasing(IComponentBindingContext context)
        : base(context)
    {
        context.Nodes.CheckNodes(4);

        // Get configurations
        BaseConfiguration = context.GetSimulationParameterSet<BiasingParameters>();

        // Get states
        Iteration = context.GetState<IIterationSimulationState>();
        CollectorPrime = BiasingState.GetSharedVariable(context.Nodes[0]);
        Base = BiasingState.GetSharedVariable(context.Nodes[1]);
        BasePrime = Base;
        EmitterPrime = BiasingState.GetSharedVariable(context.Nodes[2]);
        _collectorNode = BiasingState.Map[CollectorPrime];
        _substrateName = context.Nodes[3];
        _baseNode = BiasingState.Map[Base];
        _emitterNode = BiasingState.Map[EmitterPrime];

        // Add a series collector node if necessary
        if (ModelParameters.CollectorResistance > 0)
            CollectorPrime = BiasingState.CreatePrivateVariable(Name.Combine("col"), Units.Volt);
        _collectorPrimeNode = BiasingState.Map[CollectorPrime];

        // Add a series base node if necessary
        if (ModelParameters.BaseResist > 0)
            BasePrime = BiasingState.CreatePrivateVariable(Name.Combine("base"), Units.Volt);
        _basePrimeNode = BiasingState.Map[BasePrime];

        // Add a series emitter node if necessary
        if (ModelParameters.EmitterResistance > 0)
            EmitterPrime = BiasingState.CreatePrivateVariable(Name.Combine("emit"), Units.Volt);
        _emitterPrimeNode = BiasingState.Map[EmitterPrime];

        // Get solver pointers
        _elements = new ElementSet<double>(BiasingState.Solver, [
            new MatrixLocation(_collectorNode, _collectorNode),
            new MatrixLocation(_baseNode, _baseNode),
            new MatrixLocation(_emitterNode, _emitterNode),
            new MatrixLocation(_collectorPrimeNode, _collectorPrimeNode),
            new MatrixLocation(_basePrimeNode, _basePrimeNode),
            new MatrixLocation(_emitterPrimeNode, _emitterPrimeNode),
            new MatrixLocation(_collectorNode, _collectorPrimeNode),
            new MatrixLocation(_baseNode, _basePrimeNode),
            new MatrixLocation(_emitterNode, _emitterPrimeNode),
            new MatrixLocation(_collectorPrimeNode, _collectorNode),
            new MatrixLocation(_collectorPrimeNode, _basePrimeNode),
            new MatrixLocation(_collectorPrimeNode, _emitterPrimeNode),
            new MatrixLocation(_basePrimeNode, _baseNode),
            new MatrixLocation(_basePrimeNode, _collectorPrimeNode),
            new MatrixLocation(_basePrimeNode, _emitterPrimeNode),
            new MatrixLocation(_emitterPrimeNode, _emitterNode),
            new MatrixLocation(_emitterPrimeNode, _collectorPrimeNode),
            new MatrixLocation(_emitterPrimeNode, _basePrimeNode)
        ], [_collectorPrimeNode, _basePrimeNode, _emitterPrimeNode]);
    }

    private IVariable<double> FindSubstrate()
    {
        // A node that is not used in any equation is not a part of the solution
        if (BiasingState.TryGetValue(_substrateName, out var variable) &&
            BiasingState.Map[variable] <= BiasingState.Solution.Length)
            return variable;
        return BiasingState.GetSharedVariable(Constants.Ground);
    }

    /// <inheritdoc/>
    protected virtual void Load()
    {
        // DC model parameters
        double rbpr = ModelParameters.MinimumBaseResistance / Parameters.Area;
        double rbpi = ModelParameters.BaseResist / Parameters.Area - rbpr;
        double gcpr = ModelTemperature.CollectorConduct * Parameters.Area;
        double gepr = ModelTemperature.EmitterConduct * Parameters.Area;
        double xjrb = ModelParameters.BaseCurrentHalfResist * Parameters.Area;

        // Get the current voltages
        Initialize(out double vbe, out double vbc);

        // Determine dc current and derivitives
        CalculateCurrents(vbe, vbc, out double cben, out double gben, out double cbcn, out double gbcn);

        // Excess phase calculation
        double cc = 0.0;
        double cex = CurrentBe;
        double gex = CondBe;
        ExcessPhaseCalculation(ref cc, ref cex, ref gex);

        // Determine dc incremental conductances
        cc = cc + (cex - CurrentBc) / BaseCharge - CurrentBc / TempBetaReverse - cbcn;
        double cb = CurrentBe / TempBetaForward + cben + CurrentBc / TempBetaReverse + cbcn;
        double gpi = CondBe / TempBetaForward + gben;
        double gmu = CondBc / TempBetaReverse + gbcn;

        // Determine the base resistance and its derivatives
        double gx = rbpr + rbpi / BaseCharge;
        double drdvbe = 0.0, drdvbc = 0.0;
        if (!xjrb.Equals(0)) // Avoid calculations
        {
            double arg1 = Math.Max(cb / xjrb, 1e-9);
            double sqarg = Math.Sqrt(1 + 14.59025 * arg1);
            double arg2 = (-1 + sqarg) / 2.4317 / Math.Sqrt(arg1);
            double tan = Math.Tan(arg2);
            gx = rbpr + 3 * rbpi * (tan - arg2) / arg2 / tan / tan;
            if (!rbpi.Equals(0) && arg1 > 1e-9) // The resistance is constant otherwise
            {
                double dtan = 1 + tan * tan;
                double drdarg2 = 3 * rbpi * (2 * dtan / tan - (tan + arg2 * dtan) / (arg2 * arg2)) / (tan * tan);
                double drdcb = drdarg2 * arg2 / (2 * arg1 * sqarg) / xjrb;
                drdvbe = drdcb * gpi;
                drdvbc = drdcb * gmu;
            }
        }
        else if (!rbpi.Equals(0))
        {
            double drdqb = -rbpi / BaseCharge / BaseCharge;
            drdvbe = drdqb * Dqbdve;
            drdvbc = drdqb * Dqbdvc;
        }
        if (!gx.Equals(0)) // Do not divide by 0
            gx = 1 / gx;
        double vrb = ModelParameters.BipolarType * (BiasingState.Solution[_baseNode] - BiasingState.Solution[_basePrimeNode]);
        double go = (CondBc + (cex - CurrentBc) * Dqbdvc / BaseCharge) / BaseCharge;
        double gm = (gex - (cex - CurrentBc) * Dqbdve / BaseCharge) / BaseCharge - go;

        VoltageBe = vbe;
        VoltageBc = vbc;
        LocalCollectorCurrent = cc;
        LocalBaseCurrent = cb;
        LocalConductancePi = gpi;
        LocalConductanceMu = gmu;
        LocalTransconductance = gm;
        LocalOutputConductance = go;
        ConductanceX = gx;
        ConductanceXBe = -gx * gx * vrb * drdvbe;
        ConductanceXBc = -gx * gx * vrb * drdvbc;

        // Load current excitation vector
        double ceqbe = ModelParameters.BipolarType * (cc + cb - vbe * (gm + go + gpi) + vbc * go);
        double ceqbc = ModelParameters.BipolarType * (-cc + vbe * (gm + go) - vbc * (gmu + go));

        double m = Parameters.ParallelMultiplier;

        // Y-matrix
        _values[0] = gcpr * m;
        _values[1] = gx * m;
        _values[2] = gepr * m;
        _values[3] = (gmu + go + gcpr) * m;
        _values[4] = (gx + gpi + gmu) * m;
        _values[5] = (gpi + gepr + gm + go) * m;
        _values[6] = -gcpr * m;
        _values[7] = -gx * m;
        _values[8] = -gepr * m;
        _values[9] = -gcpr * m;
        _values[10] = (-gmu + gm) * m;
        _values[11] = (-gm - go) * m;
        _values[12] = -gx * m;
        _values[13] = -gmu * m;
        _values[14] = -gpi * m;
        _values[15] = -gepr * m;
        _values[16] = -go * m;
        _values[17] = (-gpi - gm) * m;

        // RHS vector
        _values[18] = ceqbc * m;
        _values[19] = (-ceqbe - ceqbc) * m;
        _values[20] = ceqbe * m;
        _elements.Add(_values);
    }

    /// <inheritdoc/>
    void IBiasingBehavior.Load() => Load();

    /// <summary>
    /// Resets the bias point, as if nothing has been calculated yet.
    /// </summary>
    protected void ResetBias()
    {
        VoltageBe = VoltageBc = 0;
        LocalCollectorCurrent = LocalBaseCurrent = 0;
        LocalConductancePi = LocalConductanceMu = 0;
        LocalTransconductance = LocalOutputConductance = 0;
        ConductanceX = ConductanceXBe = ConductanceXBc = 0;
    }

    /// <summary>
    /// Calculates the junction currents, their conductances and the base charge.
    /// </summary>
    /// <param name="vbe">The base-emitter voltage.</param>
    /// <param name="vbc">The base-collector voltage.</param>
    /// <param name="cben">The base-emitter leakage current.</param>
    /// <param name="gben">The base-emitter leakage conductance.</param>
    /// <param name="cbcn">The base-collector leakage current.</param>
    /// <param name="gbcn">The base-collector leakage conductance.</param>
    protected void CalculateCurrents(double vbe, double vbc,
        out double cben, out double gben, out double cbcn, out double gbcn)
    {
        double csat = TempSaturationCurrent * Parameters.Area;
        double oik = ModelTemperature.InverseRollOffForward / Parameters.Area;
        double c2 = TempBeLeakageCurrent * Parameters.Area;
        double vte = ModelParameters.LeakBeEmissionCoefficient * Vt;
        double oikr = ModelTemperature.InverseRollOffReverse / Parameters.Area;
        double c4 = TempBcLeakageCurrent * Parameters.Area;
        double vtc = ModelParameters.LeakBcEmissionCoefficient * Vt;

        // Determine dc current and derivitives
        double vtn = Vt * ModelParameters.EmissionCoefficientForward;
        if (vbe > -5 * vtn)
        {
            double evbe = Math.Exp(vbe / vtn);
            CurrentBe = csat * (evbe - 1) + Iteration.Gmin * vbe;
            CondBe = csat * evbe / vtn + Iteration.Gmin;
            if (c2.Equals(0)) // Avoid Exp()
            {
                cben = 0;
                gben = 0;
            }
            else
            {
                double evben = Math.Exp(vbe / vte);
                cben = c2 * (evben - 1);
                gben = c2 * evben / vte;
            }
        }
        else
        {
            CondBe = -csat / vbe + Iteration.Gmin;
            CurrentBe = CondBe * vbe;
            gben = -c2 / vbe;
            cben = gben * vbe;
        }

        vtn = Vt * ModelParameters.EmissionCoefficientReverse;
        if (vbc > -5 * vtn)
        {
            double evbc = Math.Exp(vbc / vtn);
            CurrentBc = csat * (evbc - 1) + Iteration.Gmin * vbc;
            CondBc = csat * evbc / vtn + Iteration.Gmin;
            if (c4.Equals(0)) // Avoid Exp()
            {
                cbcn = 0;
                gbcn = 0;
            }
            else
            {
                double evbcn = Math.Exp(vbc / vtc);
                cbcn = c4 * (evbcn - 1);
                gbcn = c4 * evbcn / vtc;
            }
        }
        else
        {
            CondBc = -csat / vbc + Iteration.Gmin;
            CurrentBc = CondBc * vbc;
            gbcn = -c4 / vbc;
            cbcn = gbcn * vbc;
        }

        // Determine base charge terms
        double q1 = 1 / (1 - ModelTemperature.InverseEarlyVoltForward * vbc - ModelTemperature.InverseEarlyVoltReverse * vbe);
        if (oik.Equals(0) && oikr.Equals(0)) // Avoid computations
        {
            BaseCharge = q1;
            Dqbdve = q1 * BaseCharge * ModelTemperature.InverseEarlyVoltReverse;
            Dqbdvc = q1 * BaseCharge * ModelTemperature.InverseEarlyVoltForward;
        }
        else
        {
            double q2 = oik * CurrentBe + oikr * CurrentBc;
            double arg = Math.Max(0, 1 + 4 * q2);
            double sqarg = 1;
            if (!arg.Equals(0)) // Avoid Sqrt()
                sqarg = Math.Sqrt(arg);
            BaseCharge = q1 * (1 + sqarg) / 2;
            Dqbdve = q1 * (BaseCharge * ModelTemperature.InverseEarlyVoltReverse + oik * CondBe / sqarg);
            Dqbdvc = q1 * (BaseCharge * ModelTemperature.InverseEarlyVoltForward + oikr * CondBc / sqarg);
        }
    }

    /// <summary>
    /// Excess phase calculation.
    /// </summary>
    /// <param name="cc">The collector current.</param>
    /// <param name="cex">The excess phase current.</param>
    /// <param name="gex">The excess phase conductance.</param>
    protected virtual void ExcessPhaseCalculation(ref double cc, ref double cex, ref double gex)
    {
        // This is a time-dependent effect. Not implemented here.
    }

    /// <summary>
    /// Initializes the voltages for the current iteration.
    /// </summary>
    /// <param name="vbe">The base-emitter voltage.</param>
    /// <param name="vbc">The base-collector voltage.</param>
    protected virtual void Initialize(out double vbe, out double vbc)
    {
        var state = BiasingState;

        // Initialization
        if (Iteration.Mode == IterationModes.Junction && !Parameters.Off)
        {
            vbe = TempVCritical;
            vbc = 0;
        }
        else if (Iteration.Mode == IterationModes.Junction || Iteration.Mode == IterationModes.Fix && Parameters.Off)
        {
            vbe = 0;
            vbc = 0;
        }
        else
        {
            // Compute new nonlinear branch voltages
            vbe = ModelParameters.BipolarType * (state.Solution[_basePrimeNode] - state.Solution[_emitterPrimeNode]);
            vbc = ModelParameters.BipolarType * (state.Solution[_basePrimeNode] - state.Solution[_collectorPrimeNode]);

            // Limit nonlinear branch voltages
            bool limited = false;
            vbe = Semiconductor.LimitJunction(vbe, VoltageBe, Vt, TempVCritical, ref limited);
            vbc = Semiconductor.LimitJunction(vbc, VoltageBc, Vt, TempVCritical, ref limited);
            if (limited)
                Iteration.IsConvergent = false;
        }
    }

    // TODO: I believe this method of checking convergence can be improved. These calculations seem to be common for multiple behaviors.
    /// <inheritdoc/>
    bool IConvergenceBehavior.IsConvergent()
    {
        var state = BiasingState;
        double vbe = ModelParameters.BipolarType * (state.Solution[_basePrimeNode] - state.Solution[_emitterPrimeNode]);
        double vbc = ModelParameters.BipolarType * (state.Solution[_basePrimeNode] - state.Solution[_collectorPrimeNode]);
        double delvbe = vbe - VoltageBe;
        double delvbc = vbc - VoltageBc;
        double cchat = LocalCollectorCurrent + (LocalTransconductance + LocalOutputConductance) * delvbe - (LocalOutputConductance + LocalConductanceMu) * delvbc;
        double cbhat = LocalBaseCurrent + LocalConductancePi * delvbe + LocalConductanceMu * delvbc;
        double cc = LocalCollectorCurrent;
        double cb = LocalBaseCurrent;

        // Check convergence
        double tol = BaseConfiguration.RelativeTolerance * Math.Max(Math.Abs(cchat), Math.Abs(cc)) + BaseConfiguration.AbsoluteTolerance;
        if (Math.Abs(cchat - cc) > tol)
        {
            Iteration.IsConvergent = false;
            return false;
        }

        tol = BaseConfiguration.RelativeTolerance * Math.Max(Math.Abs(cbhat), Math.Abs(cb)) + BaseConfiguration.AbsoluteTolerance;
        if (Math.Abs(cbhat - cb) > tol)
        {
            Iteration.IsConvergent = false;
            return false;
        }
        return true;
    }
}
