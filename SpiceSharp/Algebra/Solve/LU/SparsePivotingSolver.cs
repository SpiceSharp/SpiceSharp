using System;

namespace SpiceSharp.Algebra.Solve;

/// <summary>
/// A base class for solvers that keep their equations in a sparse matrix and a sparse
/// right hand side vector, and that are allowed to reorder them. It takes care of handing
/// out element references, of translating between the indices the outside world uses and
/// the ones the reordered system uses, and of exposing the system for preconditioning.
/// How the system is actually factored is left to the derived class.
/// </summary>
/// <typeparam name="T">The base value type.</typeparam>
/// <seealso cref="PivotingSolver{M, V, T}"/>
/// <seealso cref="ISparsePivotingSolver{T}"/>
public abstract partial class SparsePivotingSolver<T> : PivotingSolver<ISparseMatrix<T>, ISparseVector<T>, T>,
    ISparsePivotingSolver<T>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SparsePivotingSolver{T}"/> class.
    /// </summary>
    protected SparsePivotingSolver()
        : base(new SparseMatrix<T>(), new SparseVector<T>())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SparsePivotingSolver{T}"/> class that takes over
    /// the equations of another solver. Elements of the other solver stay valid.
    /// </summary>
    /// <param name="source">The other solver. It shares its equations, so it can't be used anymore.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="source"/> is <c>null</c>.</exception>
    protected SparsePivotingSolver(SparsePivotingSolver<T> source)
        : base(source)
    {
    }

    /// <inheritdoc/>
    public override void Precondition(PreconditioningMethod<ISparseMatrix<T>, ISparseVector<T>, T> method)
    {
        var reorderedMatrix = new ReorderedMatrix(this);
        var reorderedVector = new ReorderedVector(this);
        method(reorderedMatrix, reorderedVector);
    }

    /// <summary>
    /// Finds the diagonal element at the specified row/column.
    /// </summary>
    /// <param name="index">The row/column index.</param>
    /// <returns>
    /// The matrix element.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="index"/> is negative.</exception>
    public Element<T> FindDiagonalElement(int index)
    {
        index.GreaterThanOrEquals(nameof(index), 0);
        if (index > Size)
            return null;
        int row = Row[index];
        int column = Column[index];
        return Matrix.FindElement(new MatrixLocation(row, column));
    }

    /// <inheritdoc/>
    public Element<T> FindElement(MatrixLocation location) => Matrix.FindElement(ExternalToInternal(location));

    /// <inheritdoc/>
    public Element<T> FindElement(int row) => Vector.FindElement(Row[row]);

    /// <summary>
    /// Gets a matrix element by its position in the reordered system, creating it if it does
    /// not exist yet. Every route that can add a matrix element passes through here, so a
    /// derived class that caches anything about the sparsity pattern can find out about the
    /// change by overriding this.
    /// </summary>
    /// <param name="location">The location in the reordered system.</param>
    /// <returns>The matrix element.</returns>
    protected virtual Element<T> GetInternalElement(MatrixLocation location) => Matrix.GetElement(location);

    /// <summary>
    /// Removes a matrix element by its position in the reordered system. Every route that can
    /// remove a matrix element passes through here.
    /// </summary>
    /// <param name="location">The location in the reordered system.</param>
    /// <returns><c>true</c> if the element was removed; otherwise, <c>false</c>.</returns>
    protected virtual bool RemoveInternalElement(MatrixLocation location) => Matrix.RemoveElement(location);

    /// <summary>
    /// Gets a right hand side element by its position in the reordered system, creating it if
    /// it does not exist yet.
    /// </summary>
    /// <param name="row">The row in the reordered system.</param>
    /// <returns>The vector element.</returns>
    protected virtual Element<T> GetInternalElement(int row) => Vector.GetElement(row);

    /// <summary>
    /// Removes a right hand side element by its position in the reordered system.
    /// </summary>
    /// <param name="row">The row in the reordered system.</param>
    /// <returns><c>true</c> if the element was removed; otherwise, <c>false</c>.</returns>
    protected virtual bool RemoveInternalElement(int row) => Vector.RemoveElement(row);

    /// <inheritdoc/>
    public Element<T> GetElement(MatrixLocation location)
    {
        location = ExternalToInternal(location);
        int size = Size;
        var elt = GetInternalElement(location);
        KeepDegenerate(size);
        return elt;
    }

    /// <inheritdoc/>
    public bool RemoveElement(MatrixLocation location)
    {
        location = ExternalToInternal(location);
        return RemoveInternalElement(location);
    }

    /// <inheritdoc/>
    public Element<T> GetElement(int row)
    {
        if (row < 0)
            throw new ArgumentOutOfRangeException(nameof(row));
        row = Row[row];
        int size = Size;
        var elt = GetInternalElement(row);
        KeepDegenerate(size);
        return elt;
    }

    /// <summary>
    /// Moves the rows and columns that were added to the system in front of the degenerate
    /// ones, such that the same rows and columns are kept out of the elimination.
    /// </summary>
    /// <param name="oldSize">The size of the system before it was expanded.</param>
    private void KeepDegenerate(int oldSize)
    {
        if (Degeneracy == 0)
            return;

        // The system is always square, so a new row also means a new column
        int newSize = Size;
        for (int i = Math.Max(oldSize, Degeneracy) + 1; i <= newSize; i++)
        {
            SwapRows(i, i - Degeneracy);
            SwapColumns(i, i - Degeneracy);
        }
    }

    /// <inheritdoc/>
    public bool RemoveElement(int row)
    {
        row = Row[row];
        return RemoveInternalElement(row);
    }
}
