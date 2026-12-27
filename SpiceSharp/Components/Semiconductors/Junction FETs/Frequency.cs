using SpiceSharp.Algebra;
using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using System;
using System.Numerics;

namespace SpiceSharp.Components.JFETs;

/// <summary>
/// Frequency behavior for a <see cref="JFET" />.
/// </summary>
/// <seealso cref="Biasing" />
/// <seealso cref="IFrequencyBehavior" />
[BehaviorFor(typeof(JFET)), AddBehaviorIfNo(typeof(IFrequencyBehavior))]
[GeneratedParameters]
public partial class Frequency : Biasing,
    IFrequencyBehavior
{
    private readonly int _drainNode, _gateNode, _sourceNode, _drainPrimeNode, _sourcePrimeNode;
    private readonly Complex[] _values = new Complex[15];

    /// <summary>
    /// Gets the gate-source capacitance.
    /// </summary>
    [ParameterName("capgs"), ParameterInfo("Capacitance G-S")]
    public double CapGs => LocalCapGs * Parameters.ParallelMultiplier;

    /// <summary>
    /// The gate-source capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapGs { get; private set; }

    /// <summary>
    /// Gets the gate-drain capacitance.
    /// </summary>
    [ParameterName("capgd"), ParameterInfo("Capacitance G-D")]
    public double CapGd => LocalCapGd * Parameters.ParallelMultiplier;

    /// <summary>
    /// The gate-drain capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapGd { get; private set; }

    /// <summary>
    /// Gets the complex matrix elements.
    /// </summary>
    /// <value>
    /// The complex matrix elements.
    /// </value>
    protected ElementSet<Complex> ComplexElements { get; private set; }

    /// <summary>
    /// Gets the complex state.
    /// </summary>
    /// <value>
    /// The complex state.
    /// </value>
    protected IComplexSimulationState ComplexState { get; private set; }

    /// <summary>
    /// Gets the internal drain node.
    /// </summary>
    /// <value>
    /// The internal drain node.
    /// </value>
    protected new IVariable<Complex> DrainPrime { get; }

    /// <summary>
    /// Gets the internal source node.
    /// </summary>
    /// <value>
    /// The internal source node.
    /// </value>
    protected new IVariable<Complex> SourcePrime { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Frequency"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Frequency(IComponentBindingContext context)
        : base(context)
    {
        ComplexState = context.GetState<IComplexSimulationState>();

        DrainPrime = ComplexState.GetSharedVariable(context.Nodes[0]);
        _drainNode = ComplexState.Map[DrainPrime];
        _gateNode = ComplexState.Map[ComplexState.GetSharedVariable(context.Nodes[1])];
        SourcePrime = ComplexState.GetSharedVariable(context.Nodes[2]);
        _sourceNode = ComplexState.Map[SourcePrime];

        if (ModelParameters.DrainResistance > 0)
            DrainPrime = ComplexState.CreatePrivateVariable(Name.Combine("drain"), Units.Volt);
        _drainPrimeNode = ComplexState.Map[DrainPrime];

        if (ModelParameters.SourceResistance > 0)
            SourcePrime = ComplexState.CreatePrivateVariable(Name.Combine("source"), Units.Volt);
        _sourcePrimeNode = ComplexState.Map[SourcePrime];

        ComplexElements = new ElementSet<Complex>(ComplexState.Solver,
            new MatrixLocation(_drainNode, _drainNode),
            new MatrixLocation(_gateNode, _gateNode),
            new MatrixLocation(_sourceNode, _sourceNode),
            new MatrixLocation(_drainPrimeNode, _drainPrimeNode),
            new MatrixLocation(_sourcePrimeNode, _sourcePrimeNode),
            new MatrixLocation(_drainNode, _drainPrimeNode),
            new MatrixLocation(_gateNode, _drainPrimeNode),
            new MatrixLocation(_gateNode, _sourcePrimeNode),
            new MatrixLocation(_sourceNode, _sourcePrimeNode),
            new MatrixLocation(_drainPrimeNode, _drainNode),
            new MatrixLocation(_drainPrimeNode, _gateNode),
            new MatrixLocation(_drainPrimeNode, _sourcePrimeNode),
            new MatrixLocation(_sourcePrimeNode, _gateNode),
            new MatrixLocation(_sourcePrimeNode, _sourceNode),
            new MatrixLocation(_sourcePrimeNode, _drainPrimeNode));
    }

    /// <inheritdoc/>
    void IFrequencyBehavior.InitializeParameters()
    {
        double vgs = Vgs;
        double vgd = Vgd;

        // Calculate charge storage elements
        double czgs = TempCapGs * Parameters.Area;
        double czgd = TempCapGd * Parameters.Area;
        double twop = TempGatePotential + TempGatePotential;
        double czgsf2 = czgs / ModelTemperature.F2;
        double czgdf2 = czgd / ModelTemperature.F2;
        if (vgs < CorDepCap)
        {
            double sarg = Math.Sqrt(1 - vgs / TempGatePotential);
            LocalCapGs = czgs / sarg;
        }
        else
            LocalCapGs = czgsf2 * (ModelTemperature.F3 + vgs / twop);

        if (vgd < CorDepCap)
        {
            double sarg = Math.Sqrt(1 - vgd / TempGatePotential);
            LocalCapGd = czgd / sarg;
        }
        else
            LocalCapGd = czgdf2 * (ModelTemperature.F3 + vgd / twop);
    }

    /// <inheritdoc/>
    void IFrequencyBehavior.Load()
    {
        double omega = ComplexState.Laplace.Imaginary;

        double gdpr = ModelParameters.DrainConductance * Parameters.Area;
        double gspr = ModelParameters.SourceConductance * Parameters.Area;
        double gm = LocalGm;
        double gds = LocalGds;
        double ggs = LocalGgs;
        double xgs = LocalCapGs * omega;
        double ggd = LocalGgd;
        double xgd = LocalCapGd * omega;

        double m = Parameters.ParallelMultiplier;
        _values[0] = gdpr * m;
        _values[1] = new Complex(ggd + ggs, xgd + xgs) * m;
        _values[2] = gspr * m;
        _values[3] = new Complex(gdpr + gds + ggd, xgd) * m;
        _values[4] = new Complex(gspr + gds + gm + ggs, xgs) * m;
        _values[5] = -gdpr * m;
        _values[6] = -new Complex(ggd, xgd) * m;
        _values[7] = -new Complex(ggs, xgs) * m;
        _values[8] = -gspr * m;
        _values[9] = -gdpr * m;
        _values[10] = new Complex(-ggd + gm, -xgd) * m;
        _values[11] = (-gds - gm) * m;
        _values[12] = -new Complex(ggs + gm, xgs) * m;
        _values[13] = -gspr * m;
        _values[14] = -gds * m;
        ComplexElements.Add(_values);
    }
}
