namespace SpiceSharp.Simulations;

/// <summary>
/// Describes a general state with a history for a <see cref="IIntegrationMethod"/>.
/// </summary>
public interface IIntegrationState
{
    /// <summary>
    /// Copies the current value to all previous points, as if the state was constant before t = 0.
    /// The integration method calls this once when t = 0 is accepted, just before <see cref="Accept"/>.
    /// </summary>
    void InitializeHistory();

    /// <summary>
    /// Accepts the current point and moves on to the next.
    /// </summary>
    void Accept();
}
