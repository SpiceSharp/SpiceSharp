using SpiceSharp.Algebra.Solve;
using System;
using System.Numerics;

namespace SpiceSharp.Algebra;

/// <summary>
/// Solves sparse sets of equations with complex numbers the way KLU does: the sparsity pattern
/// is analysed once and every factorization afterwards reuses that ordering.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="OrderAndFactor"/> analyses the pattern if it has changed and then factors from
/// scratch, choosing pivots as it goes. <see cref="Factor"/> reuses both the pattern and the
/// pivots that were chosen, which reduces the work to recomputing numbers along a route that
/// is already laid out. It reports failure if a pivot has collapsed, at which point the
/// caller is expected to fall back to <see cref="OrderAndFactor"/> - which is exactly what
/// the simulations in this library already do.
/// </para>
/// <para>
/// If <see cref="ISolver{T}.Degeneracy"/> is not zero, then the last rows and columns are not
/// eliminated. What remains of them is written back to the matrix once every pivot has been
/// accepted, so the matrix has to be loaded again before it can be factored again. If a pivot
/// is rejected, the matrix is still intact, and <see cref="Factor"/> then calls
/// <see cref="OrderAndFactor"/> by itself.
/// </para>
/// <para>
/// Note that for full systems <see cref="ForwardSubstitute"/> performs the whole solve and
/// <see cref="BackwardSubstitute"/> only writes the answer out. The two halves cannot be
/// separated there, because block triangular form interleaves them: each diagonal block has
/// to be solved completely before the block above it can be started. Partial systems are
/// factored as a single block, so there <see cref="ForwardSubstitute"/> only does the first
/// half, and <see cref="BackwardSubstitute"/> does the second half with the unknowns that are
/// not eliminated taken from the solution vector.
/// </para>
/// </remarks>
/// <seealso cref="KluSolver{T}"/>
public partial class KluComplexSolver : KluSolver<Complex>
{
    private Complex[] _values;
    private double[] _rowScaleReciprocal;

    // The factors, stored per column of the reordered matrix. Row indices are positions in
    // the reordered matrix, so the diagonal of column k sits at position k.
    private int[] _lowerStart;
    private int[] _lowerRows;
    private Complex[] _lowerValues;
    private int _lowerCount;
    private int[] _upperStart;
    private int[] _upperRows;
    private Complex[] _upperValues;
    private int _upperCount;
    private Complex[] _diagonal;

    // The entries above the diagonal blocks. These never need factoring, only substituting.
    private int[] _offStart;
    private int[] _offRows;
    private Complex[] _offValues;
    private int _offCount;

    // The number of entries in both the rows and the columns that are not eliminated.
    private int _remainderCount;

    private int[] _rowPermutation;
    private int[] _rowPosition;
    private int[] _columnPosition;
    private int[] _blockRows;

    // Where each matrix entry ends up once the pivots are known, so that refactoring can
    // scatter the values without working any of it out again.
    private int[] _entrySource;
    private int[] _entryTarget;
    private int[] _entryColumnStart;
    private bool _planValid;

    // Kernel workspace.
    private Complex[] _work;
    private int[] _stack;
    private int[] _progress;
    private int[] _pattern;
    private int[] _candidates;
    private int[] _visited;
    private int _visitFlag;
    private int[] _pivotRow;
    private int[] _pivotColumn;

    private Complex[] _intermediate;

    /// <inheritdoc/>
    public override int OrderAndFactor()
    {
        ThrowIfPartial();
        IsFactored = false;
        SingularRow = 0;

        // The previous factors are overwritten, so they can't be reused if this fails halfway
        _planValid = false;

        int size = Size;
        EnsureValueCapacity();
        if (NeedsReordering || Symbolic == null || !TryGather(_values))
        {
            Analyze();
            EnsureValueCapacity();
            if (!TryGather(_values))
                throw new AlgebraException(Properties.Resources.Algebra_SolverNotFactored);
        }

        Allocate(size);
        int order = Symbolic.Eliminated;
        int eliminated = FactorFromScratch();
        if (eliminated < order)
            return eliminated;

        BuildRefactorPlan();

        // The entries above the diagonal blocks count too. They are never factored, but they
        // are part of what the substitution walks over, and every entry of the matrix ends up
        // in exactly one of L, U, the diagonal or there. Leaving them out made the count come
        // out below the number of entries in the matrix for anything that block triangular
        // form actually managed to split up. The same goes for the entries that are left in the
        // rows and columns that are not eliminated.
        FactorNonZeroCount = _lowerCount + _upperCount + order + _offCount + _remainderCount;
        IsFactored = true;
        NeedsReordering = false;
        return order;
    }

    /// <inheritdoc/>
    public override bool Factor()
    {
        ThrowIfPartial();
        IsFactored = false;
        if (Symbolic == null || !_planValid || Symbolic.Size != Size)
            return false;
        EnsureValueCapacity();
        if (!TryGather(_values))
            return false;

        if (!Refactor())
        {
            // The matrix is still intact, so a partial system can choose new pivots right away.
            // This avoids that a subcircuit has to load all of its devices again.
            return Degeneracy > 0 && OrderAndFactor() == Symbolic.Eliminated;
        }
        IsFactored = true;
        return true;
    }

    private void EnsureValueCapacity()
    {
        int count = NonZeroCount;
        if (_values == null || _values.Length < count)
            _values = new Complex[Math.Max(count, 4)];
    }

    /// <summary>
    /// Makes sure every array the factorization needs is present and large enough.
    /// </summary>
    private void Allocate(int size)
    {
        if (_rowPermutation != null && _rowPermutation.Length >= size && _work != null)
            return;

        int capacity = Math.Max(size, 4);
        _rowScaleReciprocal = new double[capacity];
        _rowPermutation = new int[capacity];
        _rowPosition = new int[capacity];
        _columnPosition = new int[capacity];
        _blockRows = new int[capacity];
        _diagonal = new Complex[capacity];
        _lowerStart = new int[capacity + 1];
        _upperStart = new int[capacity + 1];
        _offStart = new int[capacity + 1];
        _work = new Complex[capacity];
        _stack = new int[capacity];
        _progress = new int[capacity];
        _pattern = new int[capacity];
        _candidates = new int[capacity];
        _visited = new int[capacity];
        _pivotRow = new int[capacity];
        _pivotColumn = new int[capacity];
        _intermediate = new Complex[capacity];
        _visitFlag = 0;

        int guess = Math.Max(4 * NonZeroCount, 16);
        _lowerRows = new int[guess];
        _lowerValues = new Complex[guess];
        _upperRows = new int[guess];
        _upperValues = new Complex[guess];
        _offRows = new int[Math.Max(NonZeroCount, 4)];
        _offValues = new Complex[Math.Max(NonZeroCount, 4)];
    }

    /// <inheritdoc/>
    protected override void ResetFactors()
    {
        _planValid = false;
        _lowerCount = 0;
        _upperCount = 0;
        _offCount = 0;
        _remainderCount = 0;
    }

    /// <summary>
    /// Divides every row by a measure of its size, so that the pivot tolerance means the same
    /// thing in a row of conductances as in a row of unit-valued incidence entries. The
    /// reciprocals are kept, because the right hand side has to be scaled the same way and
    /// multiplying is cheaper than dividing.
    /// </summary>
    /// <remarks>
    /// Rows that are not eliminated are not scaled, because what remains of them is written
    /// back to the matrix. Columns that are not eliminated don't count towards the size of a
    /// row, because they never contain a pivot.
    /// </remarks>
    private void ApplyScaling(int size)
    {
        int[] rows = PatternRows;
        int count = NonZeroCount;
        var scaling = Parameters.Scaling;

        if (scaling == KluScaling.None)
        {
            for (int i = 0; i < size; i++)
                _rowScaleReciprocal[i] = 1.0;
            return;
        }

        // The columns that are not eliminated are the last ones
        int eliminated = Symbolic.Eliminated;
        int measured = PatternColumns[eliminated];
        for (int i = 0; i < size; i++)
            _rowScaleReciprocal[i] = 0.0;
        if (scaling == KluScaling.Sum)
        {
            for (int p = 0; p < measured; p++)
                _rowScaleReciprocal[rows[p]] += Magnitude(_values[p]);
        }
        else
        {
            for (int p = 0; p < measured; p++)
            {
                double magnitude = Magnitude(_values[p]);
                if (magnitude > _rowScaleReciprocal[rows[p]])
                    _rowScaleReciprocal[rows[p]] = magnitude;
            }
        }

        for (int i = 0; i < eliminated; i++)
        {
            // An empty row, or one that has gone non-finite, is left alone. Also catches NaN.
            double scale = _rowScaleReciprocal[i];
            _rowScaleReciprocal[i] = scale > 0.0 && !double.IsPositiveInfinity(scale) ? 1.0 / scale : 1.0;
        }
        for (int i = eliminated; i < size; i++)
            _rowScaleReciprocal[i] = 1.0;
        for (int p = 0; p < count; p++)
            _values[p] = Scale(_values[p], _rowScaleReciprocal[rows[p]]);
    }

    /// <summary>
    /// Factors the matrix from scratch, choosing pivots as it goes.
    /// </summary>
    /// <returns>
    /// The number of positions that were successfully eliminated, which is
    /// <see cref="KluSymbolic.Eliminated"/> if the factorization succeeded.
    /// </returns>
    private int FactorFromScratch()
    {
        var symbolic = Symbolic;
        int size = symbolic.Size;
        int eliminated = symbolic.Eliminated;
        int[] columnPermutation = symbolic.ColumnPermutation;
        int[] blockStarts = symbolic.BlockStarts;

        Array.Copy(symbolic.RowPermutation, _rowPermutation, size);
        for (int k = 0; k < size; k++)
        {
            _rowPosition[_rowPermutation[k]] = k;
            _columnPosition[columnPermutation[k]] = k;
        }

        ApplyScaling(size);
        _lowerCount = 0;
        _upperCount = 0;
        _offCount = 0;
        for (int i = 0; i < size; i++)
            _work[i] = 0.0;
        if (_visitFlag > int.MaxValue - size - 2)
        {
            Array.Clear(_visited, 0, _visited.Length);
            _visitFlag = 0;
        }

        double relative = Parameters.RelativePivotThreshold;
        double absolute = Parameters.AbsolutePivotThreshold;

        // The rows that are not eliminated never get a pivot
        for (int i = eliminated; i < size; i++)
            _pivotColumn[i] = -1;

        for (int block = 0; block < symbolic.Blocks; block++)
        {
            int from = blockStarts[block];
            int to = blockStarts[block + 1];
            int failed = to - from == 1 && eliminated == size
                ? FactorSingleton(from, absolute)
                : FactorBlock(from, to, relative, absolute);
            if (failed >= 0)
                return failed;
        }

        _lowerStart[eliminated] = _lowerCount;
        _upperStart[eliminated] = _upperCount;
        _offStart[eliminated] = _offCount;
        FactorRemainingColumns();
        return eliminated;
    }

    /// <summary>
    /// Handles a block of one, which needs no factoring at all: the single entry on the
    /// diagonal is the whole factorization.
    /// </summary>
    /// <returns>The position that failed, or -1 on success.</returns>
    private int FactorSingleton(int position, double absolute)
    {
        int[] patternColumns = PatternColumns;
        int[] patternRows = PatternRows;

        _lowerStart[position] = _lowerCount;
        _upperStart[position] = _upperCount;
        _offStart[position] = _offCount;

        int column = Symbolic.ColumnPermutation[position];
        int end = patternColumns[column + 1];
        Complex pivot = 0.0;
        bool found = false;
        for (int p = patternColumns[column]; p < end; p++)
        {
            int row = _rowPosition[patternRows[p]];
            if (row < position)
                AddOff(row, _values[p]);
            else if (row == position)
            {
                pivot = _values[p];
                found = true;
            }
        }

        if (!found || Magnitude(pivot) <= absolute)
        {
            SingularRow = Row.Reverse(_rowPermutation[position] + 1);
            return position;
        }
        _diagonal[position] = pivot;
        return -1;
    }

    /// <summary>
    /// Factors one diagonal block, one column at a time. Each column is obtained by solving
    /// against the columns of the factor that are already known, and only then is a pivot
    /// picked from what is left. Because the columns already known are exactly the ones the
    /// new column reaches through the factor, the work stays proportional to the number of
    /// nonzero entries rather than to the size of the block.
    /// </summary>
    /// <remarks>
    /// In a partial system there is only one block, and the rows that are not eliminated are
    /// below it. They end up in the columns of L like any other row, but they can't be picked
    /// as a pivot. They don't count for the pivot threshold either.
    /// </remarks>
    /// <returns>The position that failed, or -1 on success.</returns>
    private int FactorBlock(int from, int to, double relative, double absolute)
    {
        int[] patternColumns = PatternColumns;
        int[] patternRows = PatternRows;
        int[] columnPermutation = Symbolic.ColumnPermutation;
        int size = to - from;

        // Inside the block, rows are numbered by where the analysis put them; pivoting then
        // decides which of them ends up on the diagonal of which column.
        for (int r = 0; r < size; r++)
            _pivotColumn[r] = -1;

        for (int j = 0; j < size; j++)
        {
            int position = from + j;
            _lowerStart[position] = _lowerCount;
            _upperStart[position] = _upperCount;
            _offStart[position] = _offCount;

            // ----- spread the column out, setting aside what belongs above this block -----
            _visitFlag++;
            int top = size;
            int candidateCount = 0;
            int column = columnPermutation[position];
            int end = patternColumns[column + 1];
            for (int p = patternColumns[column]; p < end; p++)
            {
                int row = _rowPosition[patternRows[p]];
                if (row < from)
                {
                    AddOff(row, _values[p]);
                    continue;
                }
                int local = row - from;
                _work[local] = _values[p];
                if (_visited[local] != _visitFlag)
                    top = Reach(local, top, from, ref candidateCount);
            }

            // ----- solve against the columns already computed -----
            for (int s = top; s < size; s++)
            {
                int earlier = _pattern[s];
                int pivotRow = _pivotRow[earlier];
                Complex value = _work[pivotRow];
                _work[pivotRow] = 0.0;
                AddUpper(from + earlier, value);

                int lowerEnd = _lowerStart[from + earlier + 1];
                for (int p = _lowerStart[from + earlier]; p < lowerEnd; p++)
                    _work[_lowerRows[p]] -= _lowerValues[p] * value;
            }

            // ----- pick the pivot -----
            double largest = 0.0;
            int chosen = -1;
            double diagonal = 0.0;
            bool diagonalAvailable = false;
            for (int c = 0; c < candidateCount; c++)
            {
                int row = _candidates[c];
                if (row >= size)
                    continue;
                double magnitude = Magnitude(_work[row]);
                if (magnitude > largest)
                {
                    largest = magnitude;
                    chosen = row;
                }
                if (row == j)
                {
                    diagonalAvailable = true;
                    diagonal = magnitude;
                }
            }
            if (chosen < 0 || largest <= absolute)
            {
                for (int c = 0; c < candidateCount; c++)
                    _work[_candidates[c]] = 0.0;

                // The rows are only permuted at the end of the block, so look for one without a pivot
                int unused = j;
                if (_pivotColumn[unused] >= 0)
                    unused = Array.IndexOf(_pivotColumn, -1, 0, size);
                SingularRow = Row.Reverse(_rowPermutation[from + unused] + 1);
                return position;
            }

            // Staying on the diagonal is worth a weaker pivot, because it is what keeps the
            // ordering the analysis computed intact.
            if (diagonalAvailable && diagonal >= relative * largest && diagonal > absolute)
                chosen = j;

            Complex pivot = _work[chosen];
            _diagonal[position] = pivot;
            _pivotRow[j] = chosen;
            _pivotColumn[chosen] = j;
            _work[chosen] = 0.0;

            // ----- whatever is left below the pivot becomes the column of L -----
            Complex reciprocal = Inverse(pivot);
            for (int c = 0; c < candidateCount; c++)
            {
                int row = _candidates[c];
                if (row == chosen)
                    continue;
                AddLower(row, _work[row] * reciprocal);
                _work[row] = 0.0;
            }
        }

        _lowerStart[to] = _lowerCount;
        _upperStart[to] = _upperCount;
        _offStart[to] = _offCount;

        // The columns of L were built while the rows were still numbered the way the analysis
        // left them. Now that every row has a pivot, they can be renumbered by position. The
        // rows that are not eliminated don't have a pivot, and keep their place.
        int lowerEndOfBlock = _lowerStart[to];
        for (int p = _lowerStart[from]; p < lowerEndOfBlock; p++)
        {
            int row = _lowerRows[p];
            if (row < size)
                _lowerRows[p] = from + _pivotColumn[row];
        }

        // And the block's share of the row permutation follows the pivots.
        for (int r = 0; r < size; r++)
            _blockRows[r] = _rowPermutation[from + r];
        for (int j = 0; j < size; j++)
        {
            int row = _blockRows[_pivotRow[j]];
            _rowPermutation[from + j] = row;
            _rowPosition[row] = from + j;
        }
        return -1;
    }

    /// <summary>
    /// Solves the columns that are not eliminated against the factors, and writes what remains
    /// in the rows that are not eliminated to the matrix. This can only be done after every
    /// pivot has been accepted, because it overwrites the matrix.
    /// </summary>
    private void FactorRemainingColumns()
    {
        int size = Symbolic.Size;
        int eliminated = Symbolic.Eliminated;
        int[] patternColumns = PatternColumns;
        int[] patternRows = PatternRows;
        _remainderCount = 0;
        if (eliminated == size)
            return;

        // The factors are numbered by position now, so every row has its pivot on the diagonal
        for (int k = 0; k < eliminated; k++)
            _pivotColumn[k] = k;

        for (int position = eliminated; position < size; position++)
        {
            _visitFlag++;
            int top = eliminated;
            int candidateCount = 0;
            int end = patternColumns[position + 1];
            for (int p = patternColumns[position]; p < end; p++)
            {
                int row = _rowPosition[patternRows[p]];
                _work[row] = _values[p];
                if (_visited[row] != _visitFlag)
                    top = Reach(row, top, 0, ref candidateCount);
            }

            for (int s = top; s < eliminated; s++)
            {
                int earlier = _pattern[s];
                Complex value = _work[earlier];
                _work[earlier] = 0.0;
                AddUpper(earlier, value);

                int lowerEnd = _lowerStart[earlier + 1];
                for (int p = _lowerStart[earlier]; p < lowerEnd; p++)
                    _work[_lowerRows[p]] -= _lowerValues[p] * value;
            }

            _lowerStart[position + 1] = _lowerCount;
            _upperStart[position + 1] = _upperCount;
            _offStart[position + 1] = _offCount;
            _remainderCount += StoreRemainder(position);
        }
    }

    /// <summary>
    /// Moves what remains of a column that is not eliminated from the workspace to the matrix.
    /// The analysis made sure that there is a matrix element for every row that can be filled.
    /// </summary>
    /// <param name="position">The position of the column.</param>
    /// <returns>The number of entries that were written.</returns>
    private int StoreRemainder(int position)
    {
        int eliminated = Symbolic.Eliminated;
        int[] patternRows = PatternRows;
        var elements = PatternElements;

        // The rows are ascending, and the ones that are not eliminated are the last ones
        int start = PatternColumns[position];
        int end = PatternColumns[position + 1];
        int p = end - 1;
        for (; p >= start && patternRows[p] >= eliminated; p--)
        {
            int row = patternRows[p];
            elements[p].Value = _work[row];
            _work[row] = 0.0;
        }
        return end - 1 - p;
    }

    /// <summary>
    /// Walks the factor backwards from one entry of the column being computed, to find out
    /// which of the columns already computed feed into it. They come out in an order that
    /// lets the substitution run straight through, and any row that has no pivot yet is
    /// recorded as a candidate to become one.
    /// </summary>
    private int Reach(int start, int top, int from, ref int candidateCount)
    {
        int head = 0;
        _stack[0] = start;
        while (head >= 0)
        {
            int row = _stack[head];
            int column = _pivotColumn[row];
            if (_visited[row] != _visitFlag)
            {
                _visited[row] = _visitFlag;
                if (column < 0)
                {
                    // No pivot yet, so this row is a candidate and there is nothing under it.
                    _candidates[candidateCount++] = row;
                    head--;
                    continue;
                }
                _progress[head] = _lowerStart[from + column];
            }

            int end = _lowerStart[from + column + 1];
            bool descended = false;
            for (int p = _progress[head]; p < end; p++)
            {
                int next = _lowerRows[p];
                if (_visited[next] == _visitFlag)
                    continue;
                _progress[head] = p + 1;
                head++;
                _stack[head] = next;
                descended = true;
                break;
            }
            if (descended)
                continue;

            _pattern[--top] = column;
            head--;
        }
        return top;
    }

    /// <summary>
    /// Records where every matrix entry has to go once the pivots are settled, so that a
    /// refactorization is a straight pass over the values. The columns that are not eliminated
    /// don't need this, because they are never moved.
    /// </summary>
    private void BuildRefactorPlan()
    {
        var symbolic = Symbolic;
        int size = symbolic.Size;
        int[] patternColumns = PatternColumns;
        int[] patternRows = PatternRows;
        int[] columnPermutation = symbolic.ColumnPermutation;
        int[] blockStarts = symbolic.BlockStarts;
        int count = NonZeroCount;

        if (_entrySource == null || _entrySource.Length < count)
        {
            _entrySource = new int[Math.Max(count, 4)];
            _entryTarget = new int[Math.Max(count, 4)];
        }
        if (_entryColumnStart == null || _entryColumnStart.Length < size + 1)
            _entryColumnStart = new int[size + 1];

        int entry = 0;
        int off = 0;
        for (int block = 0; block < symbolic.Blocks; block++)
        {
            int from = blockStarts[block];
            int to = blockStarts[block + 1];
            for (int position = from; position < to; position++)
            {
                _entryColumnStart[position] = entry;
                int column = columnPermutation[position];
                int end = patternColumns[column + 1];
                for (int p = patternColumns[column]; p < end; p++)
                {
                    int row = _rowPosition[patternRows[p]];
                    _entrySource[entry] = p;
                    _entryTarget[entry] = row < from ? -off++ - 1 : row;
                    entry++;
                }
            }
        }
        _entryColumnStart[symbolic.Eliminated] = entry;
        _planValid = true;
    }

    /// <summary>
    /// Recomputes the factors along the route the previous factorization laid out.
    /// </summary>
    /// <returns>
    /// <c>true</c> if the route still works; <c>false</c> if a pivot has collapsed, in which
    /// case the caller has to go back to <see cref="OrderAndFactor"/>.
    /// </returns>
    private bool Refactor()
    {
        var symbolic = Symbolic;
        int size = symbolic.Size;
        int eliminated = symbolic.Eliminated;
        int[] blockStarts = symbolic.BlockStarts;
        double absolute = Parameters.AbsolutePivotThreshold;
        double relative = Parameters.RelativePivotThreshold;

        ApplyScaling(size);

        for (int block = 0; block < symbolic.Blocks; block++)
        {
            int from = blockStarts[block];
            int to = blockStarts[block + 1];
            for (int position = from; position < to; position++)
            {
                int entryEnd = _entryColumnStart[position + 1];
                for (int entry = _entryColumnStart[position]; entry < entryEnd; entry++)
                {
                    int target = _entryTarget[entry];
                    Complex value = _values[_entrySource[entry]];
                    if (target >= 0)
                        _work[target] = value;
                    else
                        _offValues[-target - 1] = value;
                }

                int upperEnd = _upperStart[position + 1];
                for (int p = _upperStart[position]; p < upperEnd; p++)
                {
                    int earlier = _upperRows[p];
                    Complex value = _work[earlier];
                    _work[earlier] = 0.0;
                    _upperValues[p] = value;

                    int lowerEnd = _lowerStart[earlier + 1];
                    for (int q = _lowerStart[earlier]; q < lowerEnd; q++)
                        _work[_lowerRows[q]] -= _lowerValues[q] * value;
                }

                Complex pivot = _work[position];
                _work[position] = 0.0;
                double magnitude = Magnitude(pivot);
                double largest = magnitude;

                // Empty the rest of the column into L while noting how big it got. Emptying it
                // as we go means the workspace is already clean if we have to give up below.
                int start = _lowerStart[position];
                int end = _lowerStart[position + 1];
                for (int p = start; p < end; p++)
                {
                    int row = _lowerRows[p];
                    Complex value = _work[row];
                    _work[row] = 0.0;
                    _lowerValues[p] = value;
                    double candidate = Magnitude(value);
                    if (candidate > largest && row < eliminated)
                        largest = candidate;
                }

                if (!(magnitude > absolute) || magnitude < relative * largest)
                    return false;
                _diagonal[position] = pivot;

                Complex reciprocal = Inverse(pivot);
                for (int p = start; p < end; p++)
                    _lowerValues[p] *= reciprocal;
            }
        }

        // Every pivot is accepted, so the matrix can be overwritten from here on
        for (int position = eliminated; position < size; position++)
            RefactorRemainingColumn(position);
        return true;
    }

    /// <summary>
    /// Recomputes a column that is not eliminated along the route the previous factorization
    /// laid out, and writes what remains of it to the matrix.
    /// </summary>
    /// <param name="position">The position of the column.</param>
    private void RefactorRemainingColumn(int position)
    {
        int[] patternRows = PatternRows;
        int end = PatternColumns[position + 1];
        for (int p = PatternColumns[position]; p < end; p++)
            _work[_rowPosition[patternRows[p]]] = _values[p];

        int upperEnd = _upperStart[position + 1];
        for (int p = _upperStart[position]; p < upperEnd; p++)
        {
            int earlier = _upperRows[p];
            Complex value = _work[earlier];
            _work[earlier] = 0.0;
            _upperValues[p] = value;

            int lowerEnd = _lowerStart[earlier + 1];
            for (int q = _lowerStart[earlier]; q < lowerEnd; q++)
                _work[_lowerRows[q]] -= _lowerValues[q] * value;
        }
        StoreRemainder(position);
    }

    /// <summary>
    /// Measures how big a complex value is. The sum of the two magnitudes is used rather than
    /// the true modulus, which is the same choice <see cref="SparseComplexSolver"/> makes: it
    /// costs no square root and never differs from the modulus by more than a factor of two,
    /// which is far finer than any pivot decision needs.
    /// </summary>
    private static double Magnitude(Complex value)
        => Math.Abs(value.Real) + Math.Abs(value.Imaginary);

    /// <summary>
    /// Multiplies a complex value by a real one without going through a full complex multiply.
    /// </summary>
    private static Complex Scale(Complex value, double factor)
        => new Complex(value.Real * factor, value.Imaginary * factor);

    /// <summary>
    /// Calculates the reciprocal of a complex number, dividing by whichever part is larger so
    /// that a value with one very large part cannot overflow on the way.
    /// </summary>
    private static Complex Inverse(Complex value)
    {
        double real, imaginary, ratio;
        if ((value.Real >= value.Imaginary && value.Real > -value.Imaginary) ||
            (value.Real < value.Imaginary && value.Real <= -value.Imaginary))
        {
            ratio = value.Imaginary / value.Real;
            real = 1.0 / (value.Real + (ratio * value.Imaginary));
            imaginary = -ratio * real;
        }
        else
        {
            ratio = value.Real / value.Imaginary;
            imaginary = -1.0 / (value.Imaginary + (ratio * value.Real));
            real = -ratio * imaginary;
        }
        return new Complex(real, imaginary);
    }

    private void AddLower(int row, Complex value)
    {
        if (_lowerCount == _lowerRows.Length)
        {
            Array.Resize(ref _lowerRows, 2 * _lowerCount);
            Array.Resize(ref _lowerValues, 2 * _lowerCount);
        }
        _lowerRows[_lowerCount] = row;
        _lowerValues[_lowerCount++] = value;
    }

    private void AddUpper(int row, Complex value)
    {
        if (_upperCount == _upperRows.Length)
        {
            Array.Resize(ref _upperRows, 2 * _upperCount);
            Array.Resize(ref _upperValues, 2 * _upperCount);
        }
        _upperRows[_upperCount] = row;
        _upperValues[_upperCount++] = value;
    }

    private void AddOff(int row, Complex value)
    {
        if (_offCount == _offRows.Length)
        {
            Array.Resize(ref _offRows, 2 * _offCount);
            Array.Resize(ref _offValues, 2 * _offCount);
        }
        _offRows[_offCount] = row;
        _offValues[_offCount++] = value;
    }

    /// <inheritdoc/>
    public override void ForwardSubstitute(IVector<Complex> solution)
    {
        PrepareSolve(solution);
        int size = Symbolic.Size;
        int eliminated = Symbolic.Eliminated;

        // Gather the right hand side into the order the blocks are in, scaled the way the
        // matrix was.
        for (int k = 0; k < size; k++)
            _intermediate[k] = 0.0;
        for (var element = Vector.GetFirstInVector(); element != null; element = element.Below)
        {
            int row = element.Index - 1;
            if (row >= 0 && row < eliminated)
                _intermediate[_rowPosition[row]] = Scale(element.Value, _rowScaleReciprocal[row]);
        }

        if (eliminated < size)
        {
            // The rest has to wait until the unknowns that are not eliminated are given. This
            // also subtracts the contributions to the rows that are not eliminated.
            SolveLower(0, eliminated);
            return;
        }

        int[] blockStarts = Symbolic.BlockStarts;
        for (int block = Symbolic.Blocks - 1; block >= 0; block--)
        {
            int from = blockStarts[block];
            int to = blockStarts[block + 1];
            SolveLower(from, to);
            SolveUpper(from, to);

            // Now that this block is known, take its contribution out of the blocks above it.
            for (int k = from; k < to; k++)
            {
                Complex value = _intermediate[k];
                if (value == Complex.Zero)
                    continue;
                int end = _offStart[k + 1];
                for (int p = _offStart[k]; p < end; p++)
                    _intermediate[_offRows[p]] -= _offValues[p] * value;
            }
        }
    }

    /// <inheritdoc/>
    public override void BackwardSubstitute(IVector<Complex> solution)
    {
        int size = Symbolic.Size;
        int eliminated = Symbolic.Eliminated;
        int[] columnPermutation = Symbolic.ColumnPermutation;

        if (eliminated < size)
        {
            // Move the unknowns that are given to the right hand side
            for (int k = eliminated; k < size; k++)
            {
                Complex value = solution[Column.Reverse(columnPermutation[k] + 1)];
                _intermediate[k] = value;
                SubtractUpper(k, value);
            }
            SolveUpper(0, eliminated);
        }

        for (int k = 0; k < size; k++)
            solution[Column.Reverse(columnPermutation[k] + 1)] = _intermediate[k];
    }

    /// <inheritdoc/>
    public override void ForwardSubstituteTransposed(IVector<Complex> solution)
    {
        PrepareSolve(solution);
        int size = Symbolic.Size;
        int eliminated = Symbolic.Eliminated;

        // The right hand side of the transposed system is indexed by column, so every entry
        // has to travel through the outside index to get there.
        for (int k = 0; k < size; k++)
            _intermediate[k] = 0.0;
        for (var element = Vector.GetFirstInVector(); element != null; element = element.Below)
        {
            int column = Column[Row.Reverse(element.Index)] - 1;
            if (column >= 0 && column < eliminated)
                _intermediate[_columnPosition[column]] = element.Value;
        }

        if (eliminated < size)
        {
            // The rest has to wait until the unknowns that are not eliminated are given
            SolveUpperTransposed(0, eliminated);
            return;
        }

        int[] blockStarts = Symbolic.BlockStarts;
        for (int block = 0; block < Symbolic.Blocks; block++)
        {
            int from = blockStarts[block];
            int to = blockStarts[block + 1];

            // Transposing turns the entries above the diagonal blocks into entries below
            // them, so they are consumed before the block instead of after it.
            for (int k = from; k < to; k++)
            {
                Complex sum = _intermediate[k];
                int end = _offStart[k + 1];
                for (int p = _offStart[k]; p < end; p++)
                    sum -= _offValues[p] * _intermediate[_offRows[p]];
                _intermediate[k] = sum;
            }

            SolveUpperTransposed(from, to);
            SolveLowerTransposed(from, to);
        }
    }

    /// <inheritdoc/>
    public override void BackwardSubstituteTransposed(IVector<Complex> solution)
    {
        int size = Symbolic.Size;
        int eliminated = Symbolic.Eliminated;

        if (eliminated < size)
        {
            // The columns of L also contain the rows that are not eliminated, so the unknowns
            // that are given only have to be in place. These rows are not scaled.
            for (int k = eliminated; k < size; k++)
                _intermediate[k] = solution[Row.Reverse(_rowPermutation[k] + 1)];
            SolveLowerTransposed(0, eliminated);
        }

        for (int k = 0; k < size; k++)
        {
            int row = _rowPermutation[k];
            solution[Row.Reverse(row + 1)] = Scale(_intermediate[k], _rowScaleReciprocal[row]);
        }
    }

    /// <inheritdoc/>
    public override Complex ComputeDegenerateContribution(int index)
    {
        ThrowIfPartial();
        int position = Row[index] - 1;
        if (!IsRemaining(position))
            return 0.0;

        // Forward substitution started from 0 here, and subtracted the contribution
        return -_intermediate[position];
    }

    /// <inheritdoc/>
    public override Complex ComputeDegenerateContributionTransposed(int index)
    {
        ThrowIfPartial();
        int position = Column[index] - 1;
        if (!IsRemaining(position))
            return 0.0;

        Complex result = 0.0;
        int end = _upperStart[position + 1];
        for (int p = _upperStart[position]; p < end; p++)
            result += _upperValues[p] * _intermediate[_upperRows[p]];
        return result;
    }

    /// <summary>
    /// Determines whether a row or column is one of those that are not eliminated. These keep
    /// their place, so their index is also their position.
    /// </summary>
    /// <param name="position">The zero-based index of the row or column in the reordered matrix.</param>
    /// <returns><c>true</c> if the row or column is not eliminated; otherwise, <c>false</c>.</returns>
    private bool IsRemaining(int position)
        => Symbolic != null && position >= Symbolic.Eliminated && position < Symbolic.Size;

    /// <summary>
    /// Solves the intermediate vector against the columns of L in the given range.
    /// </summary>
    private void SolveLower(int from, int to)
    {
        for (int k = from; k < to; k++)
        {
            Complex value = _intermediate[k];
            if (value == Complex.Zero)
                continue;
            int end = _lowerStart[k + 1];
            for (int p = _lowerStart[k]; p < end; p++)
                _intermediate[_lowerRows[p]] -= _lowerValues[p] * value;
        }
    }

    /// <summary>
    /// Solves the intermediate vector against the columns of U in the given range.
    /// </summary>
    private void SolveUpper(int from, int to)
    {
        for (int k = to - 1; k >= from; k--)
        {
            Complex value = _intermediate[k] / _diagonal[k];
            _intermediate[k] = value;
            SubtractUpper(k, value);
        }
    }

    /// <summary>
    /// Takes the contribution of an unknown out of the intermediate vector, using the entries
    /// above the diagonal in its column of U.
    /// </summary>
    private void SubtractUpper(int position, Complex value)
    {
        if (value == Complex.Zero)
            return;
        int end = _upperStart[position + 1];
        for (int p = _upperStart[position]; p < end; p++)
            _intermediate[_upperRows[p]] -= _upperValues[p] * value;
    }

    /// <summary>
    /// Solves the intermediate vector against the transposed columns of U in the given range.
    /// </summary>
    private void SolveUpperTransposed(int from, int to)
    {
        for (int k = from; k < to; k++)
        {
            Complex sum = _intermediate[k];
            int end = _upperStart[k + 1];
            for (int p = _upperStart[k]; p < end; p++)
                sum -= _upperValues[p] * _intermediate[_upperRows[p]];
            _intermediate[k] = sum / _diagonal[k];
        }
    }

    /// <summary>
    /// Solves the intermediate vector against the transposed columns of L in the given range.
    /// </summary>
    private void SolveLowerTransposed(int from, int to)
    {
        for (int k = to - 1; k >= from; k--)
        {
            Complex sum = _intermediate[k];
            int end = _lowerStart[k + 1];
            for (int p = _lowerStart[k]; p < end; p++)
                sum -= _lowerValues[p] * _intermediate[_lowerRows[p]];
            _intermediate[k] = sum;
        }
    }

    /// <summary>
    /// Checks that the solver is in a state where it can produce a solution.
    /// </summary>
    private void PrepareSolve(IVector<Complex> solution)
    {
        solution.ThrowIfNull(nameof(solution));
        ThrowIfPartial();
        if (!IsFactored || Symbolic == null || Symbolic.Size != Size || Symbolic.Eliminated != Size - Degeneracy)
            throw new AlgebraException(Properties.Resources.Algebra_SolverNotFactored);
        if (solution.Length != Size)
            throw new ArgumentException(Properties.Resources.Algebra_VectorLengthMismatch.FormatString(solution.Length, Size), nameof(solution));
    }
}
