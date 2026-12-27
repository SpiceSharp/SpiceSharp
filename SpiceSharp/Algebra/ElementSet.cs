using System;

namespace SpiceSharp.Algebra;

/// <summary>
/// A set of matrix and right-hand-side vector elements
/// </summary>
/// <typeparam name="T">The base type.</typeparam>
public class ElementSet<T>
{
    private readonly Element<T>[] _elements;

    /// <summary>
    /// Initializes a new instance of the <see cref="ElementSet{T}"/> class.
    /// </summary>
    /// <param name="solver">The solver.</param>
    /// <param name="matrixPins">The Y-matrix indices.</param>
    /// <param name="rhsPins">The right-hand side vector indices.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="solver"/> is <c>null</c>.</exception>
    public ElementSet(ISparseSolver<T> solver, MatrixLocation[] matrixPins, int[] rhsPins = null)
    {
        solver.ThrowIfNull(nameof(solver));

        // Allocate memory for all the elements
        int length = (rhsPins?.Length ?? 0) + (matrixPins?.Length ?? 0);
        _elements = new Element<T>[length];
        int offset = 0;

        if (matrixPins != null)
        {
            for (int i = 0; i < matrixPins.Length; i++)
                _elements[i] = solver.GetElement(matrixPins[i]);
            offset = matrixPins.Length;
        }

        if (rhsPins != null)
        {
            for (int i = 0; i < rhsPins.Length; i++)
                _elements[i + offset] = solver.GetElement(rhsPins[i]);
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ElementSet{T}"/> class.
    /// </summary>
    /// <param name="solver">The solver.</param>
    /// <param name="matrixPins">The matrix pins.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="solver"/> is <c>null</c>.</exception>
    public ElementSet(ISparseSolver<T> solver, params MatrixLocation[] matrixPins)
        : this(solver, matrixPins, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ElementSet{T}"/> class.
    /// </summary>
    /// <param name="solver">The solver.</param>
    /// <param name="rhsPins">The RHS pins.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="solver"/> is <c>null</c>.</exception>
    public ElementSet(ISparseSolver<T> solver, params int[] rhsPins)
        : this(solver, null, rhsPins)
    {
    }

    /// <summary>
    /// Adds the specified value to the first element. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    public void Add(T value1)
    {
        _elements[0].Add(value1);
    }

    /// <summary>
    /// Adds the specified values to the first two elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    public void Add(T value1, T value2)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
    }

    /// <summary>
    /// Adds the specified values to the first three elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    public void Add(T value1, T value2, T value3)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
    }

    /// <summary>
    /// Adds the specified values to the first four elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    /// <param name="value4">The value for the fourth element.</param>
    public void Add(T value1, T value2, T value3, T value4)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
        _elements[3].Add(value4);
    }

    /// <summary>
    /// Adds the specified values to the first five elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    /// <param name="value4">The value for the fourth element.</param>
    /// <param name="value5">The value for the fifth element.</param>
    public void Add(T value1, T value2, T value3, T value4, T value5)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
        _elements[3].Add(value4);
        _elements[4].Add(value5);
    }

    /// <summary>
    /// Adds the specified values to the first six elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    /// <param name="value4">The value for the fourth element.</param>
    /// <param name="value5">The value for the fifth element.</param>
    /// <param name="value6">The value for the sixth element.</param>
    public void Add(T value1, T value2, T value3, T value4, T value5, T value6)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
        _elements[3].Add(value4);
        _elements[4].Add(value5);
        _elements[5].Add(value6);
    }

    /// <summary>
    /// Adds the specified values to the first seven elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    /// <param name="value4">The value for the fourth element.</param>
    /// <param name="value5">The value for the fifth element.</param>
    /// <param name="value6">The value for the sixth element.</param>
    /// <param name="value7">The value for the seventh element.</param>
    public void Add(T value1, T value2, T value3, T value4, T value5, T value6, T value7)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
        _elements[3].Add(value4);
        _elements[4].Add(value5);
        _elements[5].Add(value6);
        _elements[6].Add(value7);
    }

    /// <summary>
    /// Adds the specified values to the first eight elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    /// <param name="value4">The value for the fourth element.</param>
    /// <param name="value5">The value for the fifth element.</param>
    /// <param name="value6">The value for the sixth element.</param>
    /// <param name="value7">The value for the seventh element.</param>
    /// <param name="value8">The value for the eighth element.</param>
    public void Add(T value1, T value2, T value3, T value4, T value5, T value6, T value7, T value8)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
        _elements[3].Add(value4);
        _elements[4].Add(value5);
        _elements[5].Add(value6);
        _elements[6].Add(value7);
        _elements[7].Add(value8);
    }

    /// <summary>
    /// Adds the specified values to the first nine elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    /// <param name="value4">The value for the fourth element.</param>
    /// <param name="value5">The value for the fifth element.</param>
    /// <param name="value6">The value for the sixth element.</param>
    /// <param name="value7">The value for the seventh element.</param>
    /// <param name="value8">The value for the eighth element.</param>
    /// <param name="value9">The value for the ninth element.</param>
    public void Add(T value1, T value2, T value3, T value4, T value5, T value6, T value7, T value8, T value9)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
        _elements[3].Add(value4);
        _elements[4].Add(value5);
        _elements[5].Add(value6);
        _elements[6].Add(value7);
        _elements[7].Add(value8);
        _elements[8].Add(value9);
    }

    /// <summary>
    /// Adds the specified values to the first ten elements. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="value1">The value for the first element.</param>
    /// <param name="value2">The value for the second element.</param>
    /// <param name="value3">The value for the third element.</param>
    /// <param name="value4">The value for the fourth element.</param>
    /// <param name="value5">The value for the fifth element.</param>
    /// <param name="value6">The value for the sixth element.</param>
    /// <param name="value7">The value for the seventh element.</param>
    /// <param name="value8">The value for the eighth element.</param>
    /// <param name="value9">The value for the ninth element.</param>
    /// <param name="value10">The value for the tenth element.</param>
    public void Add(T value1, T value2, T value3, T value4, T value5, T value6, T value7, T value8, T value9, T value10)
    {
        _elements[0].Add(value1);
        _elements[1].Add(value2);
        _elements[2].Add(value3);
        _elements[3].Add(value4);
        _elements[4].Add(value5);
        _elements[5].Add(value6);
        _elements[6].Add(value7);
        _elements[7].Add(value8);
        _elements[8].Add(value9);
        _elements[9].Add(value10);
    }

    /// <summary>
    /// Adds the specified values to each element. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <remarks>
    /// Passing the values separately creates a new array for each call. If this is called often,
    /// keep an array and pass that one instead.
    /// </remarks>
    /// <param name="values">The values.</param>
    public void Add(params T[] values)
    {
        if (values == null)
            return;
        for (int i = 0; i < values.Length; i++)
            _elements[i].Add(values[i]);
    }

    /// <summary>
    /// Subtracts the specified values. First come
    /// the matrix elements, then the RHS vector elements.
    /// </summary>
    /// <param name="values">The values.</param>
    public void Subtract(params T[] values)
    {
        if (values == null)
            return;
        for (int i = 0; i < values.Length; i++)
            _elements[i].Subtract(values[i]);
    }

    /// <summary>
    /// Converts to string.
    /// </summary>
    /// <returns>
    /// A <see cref="string" /> that represents this instance.
    /// </returns>
    public override string ToString() => "ElementSet ({0})".FormatString(_elements.Length);
}
