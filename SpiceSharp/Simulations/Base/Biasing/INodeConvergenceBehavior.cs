using SpiceSharp.Simulations;

namespace SpiceSharp.Behaviors;

/// <summary>
/// Interface for a behavior that solves nodes that the simulation does not know about, and that can check them for convergence.
/// </summary>
/// <remarks>
/// An <see cref="IConvergenceBehavior"/> tests convergence at the device-level, which does not stop a simulation from
/// accepting a solution. The nodes that are tested by this behavior do, just like the nodes of the simulation itself.
/// </remarks>
/// <seealso cref="IBehavior" />
/// <seealso cref="IConvergenceBehavior"/>
public interface INodeConvergenceBehavior : IBehavior
{
    /// <summary>
    /// Gets the variable that did not converge in the last test.
    /// </summary>
    /// <value>
    /// The variable, or <c>null</c> if all nodes converged.
    /// </value>
    IVariable ProblemVariable { get; }

    /// <summary>
    /// Tests whether the nodes converge to a solution.
    /// </summary>
    /// <returns>
    ///   <c>true</c> if all nodes converge; otherwise, <c>false</c>.
    /// </returns>
    /// <exception cref="SolutionNotANumberException">Thrown if a solution is not a number (NaN).</exception>
    bool AreNodesConvergent();
}
