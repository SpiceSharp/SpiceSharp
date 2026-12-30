using System;
using SpiceSharp.Attributes;

namespace SpiceSharp.Components.Bipolars;

/// <summary>
/// Common dynamic (time-dependent) parameter logic for a <see cref="BipolarJunctionTransistor" />.
/// </summary>
/// <seealso cref="Biasing" />
public abstract class Dynamic : Biasing
{
    /// <summary>
    /// Gets the voltage between the external base and the internal collector.
    /// </summary>
    /// <value>
    /// The base-X voltage.
    /// </value>
    protected double VoltageBx { get; private set; }

    /// <summary>
    /// Gets the voltage between the substrate and the internal collector.
    /// </summary>
    /// <value>
    /// The collector-substrate voltage.
    /// </value>
    protected double VoltageCs { get; private set; }

    /// <summary>
    /// Gets the internal base-emitter capacitance.
    /// </summary>
    /// <value>
    /// The internal base-emitter capacitance.
    /// </value>
    [ParameterName("cpi"), ParameterInfo("Internal base to emitter capactance")]
    public double CapBe => LocalCapBe * Parameters.ParallelMultiplier;

    /// <summary>
    /// The internal base-emitter capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapBe { get; private set; }

    /// <summary>
    /// Gets the internal base-collector capacitance.
    /// </summary>
    /// <value>
    /// The internal base-collector capacitance.
    /// </value>
    [ParameterName("cmu"), ParameterInfo("Internal base to collector capactiance")]
    public double CapBc => LocalCapBc * Parameters.ParallelMultiplier;

    /// <summary>
    /// The internal base-collector capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapBc { get; private set; }

    /// <summary>
    /// Gets the base-collector capacitance.
    /// </summary>
    /// <value>
    /// The base-collector capacitance.
    /// </value>
    [ParameterName("cbx"), ParameterInfo("Base to collector capacitance")]
    public double CapBx => LocalCapBx * Parameters.ParallelMultiplier;

    /// <summary>
    /// The base-collector capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapBx { get; private set; }

    /// <summary>
    /// Gets the collector-substrate capacitance.
    /// </summary>
    /// <value>
    /// The collector-substrate capacitance.
    /// </value>
    [ParameterName("ccs"), ParameterInfo("Collector to substrate capacitance")]
    public double CapCs => LocalCapCs * Parameters.ParallelMultiplier;

    /// <summary>
    /// The collector-substrate capacitance of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected double LocalCapCs { get; private set; }

    /// <summary>
    /// Gets or sets the base-emitter charge storage.
    /// </summary>
    /// <value>
    /// The base-emitter charge storage.
    /// </value>
    [ParameterName("qbe"), ParameterInfo("Charge storage B-E junction")]
    public double ChargeBe => LocalChargeBe * Parameters.ParallelMultiplier;

    /// <summary>
    /// The base-emitter charge storage of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected virtual double LocalChargeBe { get; set; }

    /// <summary>
    /// Gets or sets the base-collector charge storage.
    /// </summary>
    /// <value>
    /// The base-collector charge storage.
    /// </value>
    [ParameterName("qbc"), ParameterInfo("Charge storage B-C junction")]
    public double ChargeBc => LocalChargeBc * Parameters.ParallelMultiplier;

    /// <summary>
    /// The base-collector charge storage of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected virtual double LocalChargeBc { get; set; }

    /// <summary>
    /// Gets or sets the base-X charge storage.
    /// </summary>
    /// <value>
    /// The base-X charge storage.
    /// </value>
    [ParameterName("qbx"), ParameterInfo("Charge storage B-X junction")]
    public double ChargeBx => LocalChargeBx * Parameters.ParallelMultiplier;

    /// <summary>
    /// The base-X charge storage of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected virtual double LocalChargeBx { get; set; }

    /// <summary>
    /// Gets or sets the collector-substract charge storage.
    /// </summary>
    /// <value>
    /// The collector-substrate charge storage.
    /// </value>
    [ParameterName("qcs"), ParameterInfo("Charge storage C-S junction")]
    public double ChargeCs => LocalChargeCs * Parameters.ParallelMultiplier;

    /// <summary>
    /// The collector-substrate charge storage of a single transistor (not including the parallel multiplier).
    /// </summary>
    protected virtual double LocalChargeCs { get; set; }

    /// <summary>
    /// Gets the small-signal equivalent collector-bulk conductance.
    /// </summary>
    /// <value>
    /// The small-signal equivalent collector-bulk conductance.
    /// </value>
    protected double Geqcb { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Dynamic"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    protected Dynamic(IComponentBindingContext context)
        : base(context)
    {
    }

    /// <inheritdoc/>
    protected override void Load()
    {
        base.Load();
        VoltageBx = ModelParameters.BipolarType * (Base.Value - CollectorPrime.Value);
        VoltageCs = ModelParameters.BipolarType * (Substrate.Value - CollectorPrime.Value);
    }

    /// <summary>
    /// Calculates the capacitances.
    /// </summary>
    /// <param name="vbe">The base-emitter voltage.</param>
    /// <param name="vbc">The base-collector voltage.</param>
    /// <param name="vbx">The base-X voltage.</param>
    /// <param name="vcs">The collector-substrate voltage.</param>
    protected void CalculateCapacitances(double vbe, double vbc, double vbx, double vcs)
    {
        double cbe = CurrentBe;
        double gbe = CondBe;
        double cbc = CurrentBc;
        double gbc = CondBc;
        double qb = BaseCharge;
        double f1, f2, f3;

        // Charge storage elements
        double tf = ModelParameters.TransitTimeForward;
        double tr = ModelParameters.TransitTimeReverse;
        double czbe = TempBeCap * Parameters.Area;
        double pe = TempBePotential;
        double xme = ModelParameters.JunctionExpBe;
        double cdis = ModelParameters.BaseFractionBcCap;
        double ctot = TempBcCap * Parameters.Area;
        double czbc = ctot * cdis;
        double czbx = ctot - czbc;
        double pc = TempBcPotential;
        double xmc = ModelParameters.JunctionExpBc;
        double fcpe = TempDepletionCap;
        double czcs = ModelParameters.CapCs * Parameters.Area;
        double ps = ModelParameters.PotentialSubstrate;
        double xms = ModelParameters.ExponentialSubstrate;
        double xtf = ModelParameters.TransitTimeBiasCoefficientForward;
        double ovtf = ModelTemperature.TransitTimeVoltageBcFactor;
        double xjtf = ModelParameters.TransitTimeHighCurrentForward * Parameters.Area;
        Geqcb = 0; // Do not keep the value of a previous bias point
        if (!tf.Equals(0) && vbe > 0) // Avoid computations
        {
            double argtf = 0;
            double arg2 = 0;
            double arg3 = 0;
            if (!xtf.Equals(0)) // Avoid computations
            {
                argtf = xtf;
                if (!ovtf.Equals(0)) // Avoid expensive Exp()
                {
                    argtf *= Math.Exp(vbc * ovtf);
                }
                arg2 = argtf;
                if (!xjtf.Equals(0)) // Avoid computations
                {
                    double tmp = cbe / (cbe + xjtf);
                    argtf = argtf * tmp * tmp;
                    arg2 = argtf * (3 - tmp - tmp);
                }
                arg3 = cbe * argtf * ovtf;
            }
            cbe = cbe * (1 + argtf) / qb;
            gbe = (gbe * (1 + arg2) - cbe * Dqbdve) / qb;
            Geqcb = tf * (arg3 - cbe * Dqbdvc) / qb;
        }
        if (vbe < fcpe)
        {
            double arg = 1 - vbe / pe;
            double sarg = Math.Exp(-xme * Math.Log(arg));
            LocalChargeBe = tf * cbe + pe * czbe * (1 - arg * sarg) / (1 - xme);
            LocalCapBe = tf * gbe + czbe * sarg;
        }
        else
        {
            f1 = TempFactor1;
            f2 = ModelTemperature.F2;
            f3 = ModelTemperature.F3;
            double czbef2 = czbe / f2;
            LocalChargeBe = tf * cbe + czbe * f1 + czbef2 * (f3 * (vbe - fcpe) + xme / (pe + pe) * (vbe * vbe -
                 fcpe * fcpe));
            LocalCapBe = tf * gbe + czbef2 * (f3 + xme * vbe / pe);
        }
        double fcpc = TempFactor4;
        f1 = TempFactor5;
        f2 = ModelTemperature.F6;
        f3 = ModelTemperature.F7;
        if (vbc < fcpc)
        {
            double arg = 1 - vbc / pc;
            double sarg = Math.Exp(-xmc * Math.Log(arg));
            LocalChargeBc = tr * cbc + pc * czbc * (1 - arg * sarg) / (1 - xmc);
            LocalCapBc = tr * gbc + czbc * sarg;
        }
        else
        {
            double czbcf2 = czbc / f2;
            LocalChargeBc = tr * cbc + czbc * f1 + czbcf2 * (f3 * (vbc - fcpc) + xmc / (pc + pc) * (vbc * vbc -
                 fcpc * fcpc));
            LocalCapBc = tr * gbc + czbcf2 * (f3 + xmc * vbc / pc);
        }
        if (vbx < fcpc)
        {
            double arg = 1 - vbx / pc;
            double sarg = Math.Exp(-xmc * Math.Log(arg));
            LocalChargeBx = pc * czbx * (1 - arg * sarg) / (1 - xmc);
            LocalCapBx = czbx * sarg;
        }
        else
        {
            double czbxf2 = czbx / f2;
            LocalChargeBx = czbx * f1 + czbxf2 * (f3 * (vbx - fcpc) + xmc / (pc + pc) * (vbx * vbx - fcpc * fcpc));
            LocalCapBx = czbxf2 * (f3 + xmc * vbx / pc);
        }
        if (vcs < 0)
        {
            double arg = 1 - vcs / ps;
            double sarg = Math.Exp(-xms * Math.Log(arg));
            LocalChargeCs = ps * czcs * (1 - arg * sarg) / (1 - xms);
            LocalCapCs = czcs * sarg;
        }
        else
        {
            LocalChargeCs = vcs * czcs * (1 + xms * vcs / (2 * ps));
            LocalCapCs = czcs * (1 + xms * vcs / ps);
        }
    }
}
