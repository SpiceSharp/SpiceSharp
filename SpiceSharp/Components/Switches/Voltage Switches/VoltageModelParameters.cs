using SpiceSharp.Attributes;

namespace SpiceSharp.Components.Switches;

/// <summary>
/// Model parameters for a <see cref="VoltageSwitchModel" />.
/// </summary>
/// <seealso cref="ModelParameters" />
[GeneratedParameters]
public partial class VoltageModelParameters : ModelParameters, ICloneable<VoltageModelParameters>
{
    private double _threshold, _hysteresis;

    /// <summary>
    /// Gets the threshold voltage.
    /// </summary>
    [ParameterName("vt"), ParameterInfo("Threshold voltage")]
    [Finite]
    public override double Threshold
    {
        get => _threshold;
        set
        {
            Utility.Finite(value, nameof(Threshold));
            _threshold = value;
        }
    }

    /// <summary>
    /// Gets the hysteresis voltage.
    /// </summary>
    [ParameterName("vh"), ParameterInfo("Hysteresis voltage")]
    [Finite]
    public override double Hysteresis
    {
        get => _hysteresis;
        set
        {
            Utility.Finite(value, nameof(Hysteresis));
            _hysteresis = value;
        }
    }

    /// <inheritdoc/>
    VoltageModelParameters ICloneable<VoltageModelParameters>.Clone()
        => (VoltageModelParameters)Clone();
}
