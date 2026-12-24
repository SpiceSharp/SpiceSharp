using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.ParameterSets;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharp.Components.Resistors;

/// <summary>
/// Temperature behavior for a <see cref="Resistor"/>.
/// </summary>
/// <seealso cref="Behavior"/>
/// <seealso cref="ITemperatureBehavior"/>
/// <seealso cref="IParameterized{P}"/>
/// <seealso cref="Parameters"/>
[BehaviorFor(typeof(Resistor)), AddBehaviorIfNo(typeof(ITemperatureBehavior))]
[GeneratedParameters]
public partial class Temperature : Behavior,
    ITemperatureBehavior,
    IParameterized<Parameters>
{
    private readonly ITemperatureSimulationState _temperature;
    private readonly ModelParameters _mbp = null;

    /// <inheritdoc/>
    public Parameters Parameters { get; }

    /// <summary>
    /// Gets the conductance for this resistor.
    /// </summary>
    /// <value>
    /// The conductance.
    /// </value>
    [ParameterName("g"), ParameterInfo("The conductance of the resistor.")]
    public double Conductance { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Temperature"/> class.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
    public Temperature(IComponentBindingContext context) : base(context)
    {
        context.ThrowIfNull(nameof(context));
        _temperature = context.GetState<ITemperatureSimulationState>();
        Parameters = context.GetParameterSet<Parameters>();
        if (context.ModelBehaviors != null)
            _mbp = context.ModelBehaviors.GetParameterSet<ModelParameters>();
    }

    /// <inheritdoc/>
    /// <exception cref="SpiceSharpException">Thrown if neither a resistance nor a model was specified.</exception>
    void ITemperatureBehavior.Temperature()
    {
        double factor;
        double resistance = Parameters.Resistance;

        // Default Value Processing for Resistor Instance
        if (!Parameters.Temperature.Given)
            Parameters.Temperature = new GivenParameter<double>(_temperature.Temperature, false);

        if (_mbp != null)
        {
            if (!Parameters.Resistance.Given)
            {
                if (!Parameters.Width.Given)
                    Parameters.Width = new GivenParameter<double>(_mbp.DefaultWidth, false);

                if (!_mbp.SheetResistance.Equals(0.0) && Parameters.Length > 0)
                    resistance = _mbp.SheetResistance * (Parameters.Length - _mbp.Narrow) / (Parameters.Width - _mbp.Narrow);
                else
                {
                    SpiceSharpWarning.Warning(this, Properties.Resources.Resistors_ZeroResistance.FormatString(Name));
                    resistance = 1000;
                }
            }

            // Without a nominal temperature on the model, use the one of the simulation
            double nominalTemperature = _mbp.NominalTemperature.Given
                ? _mbp.NominalTemperature.Value
                : _temperature.NominalTemperature;
            double difference = Parameters.Temperature - nominalTemperature;

            if (_mbp.ExponentialCoefficient.Given)
                factor = Math.Pow(1.01, _mbp.ExponentialCoefficient * difference);
            else
                factor = 1.0 + _mbp.TemperatureCoefficient1 * difference + _mbp.TemperatureCoefficient2 * difference * difference;
        }
        else
        {
            if (!Parameters.Resistance.Given)
                throw new SpiceSharpException(Properties.Resources.Resistors_NoResistance.FormatString(Name));
            factor = 1.0;
        }

        if (resistance < Parameters.MinimumResistance)
        {
            SpiceSharpWarning.Warning(this, Properties.Resources.Parameters_NotGreaterOrEqual.FormatString("resistance", resistance, Parameters.MinimumResistance));
            resistance = Parameters.MinimumResistance;
        }

        // Calculate the final conductance
        Conductance = Parameters.ParallelMultiplier / Parameters.SeriesMultiplier / (resistance * factor);
    }
}