using SpiceSharp.Simulations;

namespace SpiceSharp.Behaviors;

/// <summary>
/// Interface for a behavior that checks convergence of nodes that it solves by itself, for example with a local solver.
/// </summary>
/// <remarks>
/// Unlike an <see cref="IConvergenceBehavior"/>, this can stop a simulation from accepting a solution.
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
