namespace SpiceSharp.Components.Mosfets;

/// <summary>
/// Describes a mosfet biasing behavior that can forget its last calculated bias point.
/// </summary>
public interface IResettableBiasingBehavior
{
    /// <summary>
    /// Resets the bias point, as if nothing has been calculated yet.
    /// </summary>
    void ResetBias();
}
