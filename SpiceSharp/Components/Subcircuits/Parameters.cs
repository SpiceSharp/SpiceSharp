using SpiceSharp.ParameterSets;
using SpiceSharp.Attributes;
using SpiceSharp.Simulations;

namespace SpiceSharp.Components.Subcircuits;

/// <summary>
/// Parameters for a <see cref="Subcircuit"/>.
/// </summary>
/// <seealso cref="ParameterSet" />
[GeneratedParameters]
public partial class Parameters : ParameterSet, ICloneable<Parameters>
{
    /// <summary>
    /// Gets or sets the subcircuit definition.
    /// </summary>
    /// <value>
    /// The definition.
    /// </value>
    [ParameterName("definition"), ParameterInfo("The subcircuit definition.")]
    public ISubcircuitDefinition Definition { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a local solver can be used.
    /// </summary>
    /// <value>
    ///   <c>true</c> if a local solver should be used; otherwise, <c>false</c>.
    /// </value>
    [ParameterName("localsolver"), ParameterInfo("Flag indicating whether or not a local solver should be used.")]
    public bool LocalSolver { get; set; }

    /// <summary>
    /// Gets or sets the kind of solver that is used by the local solver.
    /// </summary>
    /// <value>
    /// The solver type.
    /// </value>
    /// <remarks>
    /// This has no effect if <see cref="LocalSolver"/> is <c>false</c>. If it is not given, then the solver type
    /// of the simulation is used, also if the subcircuit is inside another subcircuit with a local solver.
    /// </remarks>
    [ParameterName("localsolver.type"), ParameterInfo("The kind of solver used by the local solver. Follows the simulation if not given.")]
    public GivenParameter<SolverTypes> LocalSolverType { get; set; }

    /// <inheritdoc/>
    public Parameters Clone()
    {
        var clone = (Parameters)MemberwiseClone();
        clone.Definition = Definition?.Clone();
        return clone;
    }
}
