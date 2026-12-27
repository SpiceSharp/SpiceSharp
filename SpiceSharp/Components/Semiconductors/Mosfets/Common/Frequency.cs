using SpiceSharp.Algebra;
using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using System.Numerics;
using System;

namespace SpiceSharp.Components.Mosfets;

/// <summary>
/// Small-signal behavior for a <see cref="Mosfet1" />.
/// </summary>
/// <seealso cref="Behavior"/>
/// <seealso cref="IFrequencyBehavior"/>
[BehaviorFor(typeof(Mosfet1))]
[BehaviorFor(typeof(Mosfet2))]
[BehaviorFor(typeof(Mosfet3))]
[AddBehaviorIfNo(typeof(IFrequencyBehavior))]
[BehaviorRequires(typeof(IMosfetBiasingBehavior))]
[GeneratedParameters]
public partial class Frequency : Behavior,
    IFrequencyBehavior
{
    private readonly ElementSet<Complex> _elements;
    private readonly Complex[] _values = new Complex[22];
    private readonly IComplexSimulationState _complex;
    private readonly Charges _charges = new();

    /// <summary>
    /// The model parameters.
    /// </summary>
    protected readonly ModelParameters ModelParameters;

    /// <summary>
    /// The behavior that biased the mosfet.
    /// </summary>
    protected readonly IMosfetBiasingBehavior Behavior;

    /// <summary>
    /// The variables used by the transistor.
    /// </summary>
    protected MosfetVariables<Complex> Variables;

    /// <include file='../common/docs.xml' path='docs/members/GateSourceCapacitance/*'/>
    [ParameterName("cgs"), ParameterInfo("Gate-source capacitance", Units = "F")]
    public double Cgs => 2 * _charges.Cgs;

    /// <include file='../common/docs.xml' path='docs/members/GateDrainCapacitance/*'/>
    [ParameterName("cgd"), ParameterInfo("Gate-drain capacitance", Units = "F")]
    public double Cgd => 2 * _charges.Cgd;

    /// <include file='../common/docs.xml' path='docs/members/GateBulkCapacitance/*'/>
    [ParameterName("cgb"), ParameterInfo("Gate-bulk capacitance", Units = "F")]
    public double Cgb => 2 * _charges.Cgb;

    /// <summary>
    /// Initializes a new instance of the <see cref="Frequency"/> class.
    /// </summary>
    /// <param name="context">The binding context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Frequency(IComponentBindingContext context)
        : base(context)
    {
        ModelParameters = context.ModelBehaviors.GetParameterSet<ModelParameters>();
        Behavior = context.Behaviors.GetValue<IMosfetBiasingBehavior>();
        _complex = context.GetState<IComplexSimulationState>();
        Variables = new MosfetVariables<Complex>(context, _complex);
        _elements = new ElementSet<Complex>(_complex.Solver, Variables.GetMatrixLocations(_complex.Map));
    }

    /// <inheritdoc/>
    void IFrequencyBehavior.InitializeParameters()
    {
        // Update the small-signal parameters
        _charges.Calculate(Behavior, ModelParameters);
    }

    /// <inheritdoc/>
    void IFrequencyBehavior.Load()
    {
        int xnrm, xrev;

        if (Behavior.Mode < 0)
        {
            xnrm = 0;
            xrev = 1;
        }
        else
        {
            xnrm = 1;
            xrev = 0;
        }

        // Charge oriented model parameters
        double gateSourceOverlapCap = ModelParameters.GateSourceOverlapCapFactor * Behavior.Parameters.ParallelMultiplier * Behavior.Properties.EffectiveWidth;
        double gateDrainOverlapCap = ModelParameters.GateDrainOverlapCapFactor  * Behavior.Parameters.ParallelMultiplier * Behavior.Properties.EffectiveWidth;
        double gateBulkOverlapCap = ModelParameters.GateBulkOverlapCapFactor * Behavior.Parameters.ParallelMultiplier * Behavior.Properties.EffectiveLength;

        // Meyer"s model parameters
        double capgs = _charges.Cgs * 2 + gateSourceOverlapCap;
        double capgd = _charges.Cgd * 2 + gateDrainOverlapCap;
        double capgb = _charges.Cgb * 2 + gateBulkOverlapCap;
        double xgs = capgs * _complex.Laplace.Imaginary;
        double xgd = capgd * _complex.Laplace.Imaginary;
        double xgb = capgb * _complex.Laplace.Imaginary;
        double xbd = _charges.Cbd * _complex.Laplace.Imaginary;
        double xbs = _charges.Cbs * _complex.Laplace.Imaginary;

        // Load Y-matrix
        _values[0] = Behavior.Properties.DrainConductance;
        _values[1] = new Complex(0.0, xgd + xgs + xgb);
        _values[2] = Behavior.Properties.SourceConductance;
        _values[3] = new Complex(Behavior.Gbd + Behavior.Gbs, xgb + xbd + xbs);
        _values[4] = new Complex(Behavior.Properties.DrainConductance + Behavior.Gds + Behavior.Gbd + xrev * (Behavior.Gm + Behavior.Gmbs), xgd + xbd);
        _values[5] = new Complex(Behavior.Properties.SourceConductance + Behavior.Gds + Behavior.Gbs + xnrm * (Behavior.Gm + Behavior.Gmbs), xgs + xbs);
        _values[6] = -Behavior.Properties.DrainConductance;
        _values[7] = -new Complex(0.0, xgb);
        _values[8] = -new Complex(0.0, xgd);
        _values[9] = -new Complex(0.0, xgs);
        _values[10] = -Behavior.Properties.SourceConductance;
        _values[11] = -new Complex(0.0, xgb);
        _values[12] = -new Complex(Behavior.Gbd, xbd);
        _values[13] = -new Complex(Behavior.Gbs, xbs);
        _values[14] = -Behavior.Properties.DrainConductance;
        _values[15] = new Complex((xnrm - xrev) * Behavior.Gm, -xgd);
        _values[16] = new Complex(-Behavior.Gbd + (xnrm - xrev) * Behavior.Gmbs, -xbd);
        _values[17] = -Behavior.Gds - xnrm * (Behavior.Gm + Behavior.Gmbs);
        _values[18] = -new Complex((xnrm - xrev) * Behavior.Gm, xgs);
        _values[19] = -Behavior.Properties.SourceConductance;
        _values[20] = -new Complex(Behavior.Gbs + (xnrm - xrev) * Behavior.Gmbs, xbs);
        _values[21] = -Behavior.Gds - xrev * (Behavior.Gm + Behavior.Gmbs);
        _elements.Add(_values);
    }
}
