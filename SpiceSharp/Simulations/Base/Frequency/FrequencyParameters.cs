using SpiceSharp.Algebra;
using SpiceSharp.Algebra.Solve;
using SpiceSharp.ParameterSets;
using System;
using System.Collections.Generic;
using System.Numerics;
using SpiceSharp.Attributes;

namespace SpiceSharp.Simulations;

/// <summary>
/// A configuration for a <see cref="FrequencySimulation" />.
/// </summary>
/// <seealso cref="ParameterSet" />
[GeneratedParameters]
public partial class FrequencyParameters : ParameterSet, ICloneable<FrequencyParameters>
{
    /// <summary>
    /// Gets or sets a value indicating whether the operation point should be exported.
    /// </summary>
    /// <value>
    ///   <c>true</c> if operating point information should be exported; otherwise, <c>false</c>.
    /// </value>
    /// <remarks>
    /// This property has no effect. Whether the operating point is exported depends on the mask that is used
    /// for running the simulation, for example <see cref="AC.ExportOperatingPoint"/>.
    /// </remarks>
    [Obsolete("This property has no effect. Use the mask when running the simulation to choose whether the operating point is exported.")]
    public bool KeepOpInfo { get; set; } = false;

    /// <summary>
    /// Gets or sets the frequency points to be simulated.
    /// </summary>
    /// <value>
    /// The frequency points.
    /// </value>
    public IEnumerable<double> Frequencies { get; set; }

    /// <summary>
    /// Gets or sets the relative threshold for choosing a pivot.
    /// </summary>
    /// <value>
    /// The relative pivot threshold.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown if the value is not greater than 0.
    /// </exception>
    [ParameterName("pivrel"), ParameterInfo("The relative threshold for validating pivots")]
    [GreaterThan(0)]
    private double _relativePivotThreshold = 1e-3;

    /// <summary>
    /// Gets or sets the absolute threshold for choosing a pivot.
    /// </summary>
    /// <value>
    /// The absolute pivot threshold.
    /// </value>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown if the value is negative.
    /// </exception>
    [ParameterName("pivtol"), ParameterInfo("The absolute threshold for validating pivots")]
    [GreaterThanOrEquals(0)]
    private double _absolutePivotThreshold = 1e-13;

    /// <summary>
    /// Gets or sets the kind of solver used for the linear system.
    /// </summary>
    /// <value>
    /// The solver type. The default is <see cref="SolverTypes.Automatic"/>.
    /// </value>
    [ParameterName("frequency.solver"), ParameterInfo("The kind of solver used for the linear system")]
    public SolverTypes Solver { get; set; } = SolverTypes.Automatic;

    /// <summary>
    /// Creates solver used to solve equations.
    /// </summary>
    /// <returns>A solver that can be used to solve equations.</returns>
    public ISparsePivotingSolver<Complex> CreateSolver() => CreateSolver(Solver);

    /// <summary>
    /// Creates a solver of the given type, using the pivot thresholds of these parameters.
    /// </summary>
    /// <param name="type">The kind of solver.</param>
    /// <returns>A solver that can be used to solve equations.</returns>
    /// <exception cref="NotImplementedException">Thrown if the solver type is not recognized.</exception>
    public ISparsePivotingSolver<Complex> CreateSolver(SolverTypes type)
    {
        switch (type)
        {
            case SolverTypes.Automatic:
                var small = (SparseComplexSolver)CreateSolver(SolverTypes.Sparse);
                return new AutomaticSolver<Complex>(small)
                    .AddLevel(KluParameters.AutomaticThreshold, () => new KluComplexSolver(small));

            case SolverTypes.Klu:
                var klu = new KluComplexSolver();
                klu.Parameters.AbsolutePivotThreshold = AbsolutePivotThreshold;
                klu.Parameters.RelativePivotThreshold = RelativePivotThreshold;
                return klu;

            case SolverTypes.Sparse:
                var sparse = new SparseComplexSolver();
                sparse.Parameters.AbsolutePivotThreshold = AbsolutePivotThreshold;
                sparse.Parameters.RelativePivotThreshold = RelativePivotThreshold;
                return sparse;

            default:
                throw new NotImplementedException();
        }
    }

    /// <inheritdoc/>
    public FrequencyParameters Clone()
        => (FrequencyParameters)MemberwiseClone();

    /// <summary>
    /// Gets or sets a value indicating whether the simulation should be validated.
    /// </summary>
    /// <value>
    ///   <c>true</c> if the simulation should be validated; otherwise, <c>false</c>.
    /// </value>
    [ParameterName("frequency.validate"), ParameterInfo("Flag indicating whether the simulation should validate the circuit before executing")]
    public bool Validate { get; set; } = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="FrequencyParameters"/> class.
    /// Automatically specifies a sweep from 1Hz to 100Hz with 10 points per decade.
    /// </summary>
    public FrequencyParameters()
    {
        // Default frequency-sweep
        Frequencies = new DecadeSweep(1, 100, 10);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FrequencyParameters"/> class.
    /// </summary>
    /// <param name="frequencySweep">The frequency points.</param>
    public FrequencyParameters(IEnumerable<double> frequencySweep)
    {
        Frequencies = frequencySweep;
    }
}
