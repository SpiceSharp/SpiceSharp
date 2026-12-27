using SpiceSharp.ParameterSets;
using System;
using System.Collections.Generic;

namespace SpiceSharp.Algebra.Solve;

/// <summary>
/// A solver that chooses between other solvers by looking at the number of equations. The
/// choice is made when the equations are factored for the first time, because the size isn't
/// known before that.
/// </summary>
/// <typeparam name="T">The base value type.</typeparam>
/// <remarks>
/// It starts with an initial solver, which is kept for small systems. Each level that is added with
/// <see cref="AddLevel"/> replaces it from a certain number of equations. Elements stay valid when the
/// choice is made, because the new solver takes over the equations of the initial solver. The solver
/// doesn't change anymore afterwards, unless it is cleared.
/// </remarks>
/// <seealso cref="ISparsePivotingSolver{T}"/>
/// <seealso cref="SparsePivotingSolver{T}"/>
public class AutomaticSolver<T> : ParameterSetCollection,
    ISparsePivotingSolver<T>
{
    private readonly SparsePivotingSolver<T> _initial;
    private readonly SortedList<int, Func<SparsePivotingSolver<T>>> _levels = [];
    private bool _isChosen;

    /// <summary>
    /// Gets the solver that is being used. This is the initial solver until the equations are
    /// factored for the first time.
    /// </summary>
    /// <value>
    /// The solver.
    /// </value>
    public SparsePivotingSolver<T> Solver { get; private set; }

    /// <inheritdoc/>
    public override IEnumerable<IParameterSet> ParameterSets => Solver.ParameterSets;

    /// <inheritdoc/>
    public int Degeneracy { get => Solver.Degeneracy; set => Solver.Degeneracy = value; }

    /// <inheritdoc/>
    public int PivotSearchReduction { get => Solver.PivotSearchReduction; set => Solver.PivotSearchReduction = value; }

    /// <inheritdoc/>
    public bool NeedsReordering { get => Solver.NeedsReordering; set => Solver.NeedsReordering = value; }

    /// <inheritdoc/>
    public int SingularRow => Solver.SingularRow;

    /// <inheritdoc/>
    public int Size => Solver.Size;

    /// <inheritdoc/>
    public bool IsFactored => Solver.IsFactored;

    /// <inheritdoc/>
    public T this[int row, int column] { get => Solver[row, column]; set => Solver[row, column] = value; }

    /// <inheritdoc/>
    public T this[MatrixLocation location] { get => Solver[location]; set => Solver[location] = value; }

    /// <inheritdoc/>
    public T this[int row] { get => Solver[row]; set => Solver[row] = value; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AutomaticSolver{T}"/> class.
    /// </summary>
    /// <param name="initial">The solver that collects the equations, and that solves them if they don't reach any level.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="initial"/> is <c>null</c>.</exception>
    public AutomaticSolver(SparsePivotingSolver<T> initial)
    {
        _initial = initial.ThrowIfNull(nameof(initial));
        Solver = initial;
    }

    /// <summary>
    /// Adds a solver for bigger systems. The highest level that is reached is used, so the order in
    /// which levels are added doesn't matter.
    /// </summary>
    /// <param name="equations">The number of equations to eliminate from which the solver is used.</param>
    /// <param name="create">
    /// Creates the solver. It has to take over the equations of the initial solver, for example with
    /// <see cref="KluRealSolver(SparseLUSolver{double})"/>.
    /// </param>
    /// <returns>This solver, for chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="create"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="equations"/> is negative.</exception>
    /// <exception cref="ArgumentException">Thrown if there already is a level for the same number of equations.</exception>
    public AutomaticSolver<T> AddLevel(int equations, Func<SparsePivotingSolver<T>> create)
    {
        equations.GreaterThanOrEquals(nameof(equations), 0);
        _levels.Add(equations, create.ThrowIfNull(nameof(create)));
        return this;
    }

    /// <summary>
    /// Chooses the solver if this hasn't been done yet.
    /// </summary>
    private void Choose()
    {
        if (_isChosen)
            return;
        _isChosen = true;

        // Not every solver can eliminate rows that can't be used as a pivot, so leave those to the initial one
        if (PivotSearchReduction > Degeneracy)
            return;

        int equations = Size - Degeneracy;
        for (int i = _levels.Count - 1; i >= 0; i--)
        {
            if (equations >= _levels.Keys[i])
            {
                Solver = _levels.Values[i]();
                return;
            }
        }
    }

    /// <inheritdoc/>
    public int OrderAndFactor()
    {
        Choose();
        return Solver.OrderAndFactor();
    }

    /// <inheritdoc/>
    public bool Factor()
    {
        Choose();
        return Solver.Factor();
    }

    /// <inheritdoc/>
    public void Precondition(PreconditioningMethod<ISparseMatrix<T>, ISparseVector<T>, T> method) => Solver.Precondition(method);

    /// <inheritdoc/>
    public MatrixLocation InternalToExternal(MatrixLocation indices) => Solver.InternalToExternal(indices);

    /// <inheritdoc/>
    public MatrixLocation ExternalToInternal(MatrixLocation indices) => Solver.ExternalToInternal(indices);

    /// <inheritdoc/>
    public Element<T> FindElement(MatrixLocation location) => Solver.FindElement(location);

    /// <inheritdoc/>
    public Element<T> FindElement(int row) => Solver.FindElement(row);

    /// <inheritdoc/>
    public Element<T> GetElement(MatrixLocation location) => Solver.GetElement(location);

    /// <inheritdoc/>
    public Element<T> GetElement(int row) => Solver.GetElement(row);

    /// <inheritdoc/>
    public bool RemoveElement(MatrixLocation location) => Solver.RemoveElement(location);

    /// <inheritdoc/>
    public bool RemoveElement(int row) => Solver.RemoveElement(row);

    /// <inheritdoc/>
    public void ForwardSubstitute(IVector<T> solution) => Solver.ForwardSubstitute(solution);

    /// <inheritdoc/>
    public void BackwardSubstitute(IVector<T> solution) => Solver.BackwardSubstitute(solution);

    /// <inheritdoc/>
    public T ComputeDegenerateContribution(int index) => Solver.ComputeDegenerateContribution(index);

    /// <inheritdoc/>
    public void ForwardSubstituteTransposed(IVector<T> solution) => Solver.ForwardSubstituteTransposed(solution);

    /// <inheritdoc/>
    public void BackwardSubstituteTransposed(IVector<T> solution) => Solver.BackwardSubstituteTransposed(solution);

    /// <inheritdoc/>
    public T ComputeDegenerateContributionTransposed(int index) => Solver.ComputeDegenerateContributionTransposed(index);

    /// <inheritdoc/>
    public void Reset() => Solver.Reset();

    /// <inheritdoc/>
    public void Clear()
    {
        // The equations are shared, so this also clears them if another solver was chosen
        _initial.Clear();
        Solver = _initial;
        _isChosen = false;
    }

    /// <summary>
    /// Returns a <see cref="string" /> that represents this instance.
    /// </summary>
    /// <returns>
    /// A <see cref="string" /> that represents this instance.
    /// </returns>
    public override string ToString() => Solver.ToString();
}
