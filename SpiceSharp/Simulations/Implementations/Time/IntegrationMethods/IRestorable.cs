namespace SpiceSharp.Simulations.IntegrationMethods;

/// <summary>
/// This interface indicates that the class is capable of going back to the last accepted timepoint.
/// </summary>
public interface IRestorable
{
    /// <summary>
    /// Goes back to the last accepted timepoint. The integration method calls this when it puts
    /// back the last accepted solution, because no solution was found for the current timepoint.
    /// </summary>
    void Restore();
}
