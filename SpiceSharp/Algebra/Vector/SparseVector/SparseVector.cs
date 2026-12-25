using System;

namespace SpiceSharp.Algebra;

/// <summary>
/// A vector that uses sparse storage methods with doubly-linked elements.
/// </summary>
/// <typeparam name="T">The base value type.</typeparam>
/// <seealso cref="ISparseVector{T}" />
/// <remarks>
/// <para>The element at index 0 is considered a "trashcan" element under the hood, consistent to <see cref="SparseMatrix{T}" />.
/// This doesn't really make a difference for indexing the vector though.
/// </para>
/// <para>This vector automatically expands size if necessary.</para>
/// <para>The elements are also stored by their index, such that finding an element does not depend on the number of
/// elements in the vector.</para>
/// </remarks>
public partial class SparseVector<T> : ISparseVector<T>
{
    private Element _firstInVector, _lastInVector;
    private Element[] _elements;
    private readonly Element _trashCan;

    private const int _initialSize = 4;
    private const float _expansionFactor = 1.5f;

    /// <summary>
    /// Gets the length of the vector.
    /// </summary>
    /// <value>
    /// The length.
    /// </value>
    public int Length { get; private set; }

    /// <inheritdoc/>
    public int ElementCount { get; private set; }

    /// <inheritdoc/>
    public T this[int index]
    {
        get => GetVectorValue(index);
        set => SetVectorValue(index, value);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SparseVector{T}"/> class.
    /// </summary>
    public SparseVector()
    {
        Length = 0;
        _elements = new Element[_initialSize + 1];
        _trashCan = new Element(0);
        ElementCount = 1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SparseVector{T}"/> class.
    /// </summary>
    /// <param name="length">The length of the vector.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="length"/> is negative.</exception>
    public SparseVector(int length)
    {
        Length = length.GreaterThanOrEquals(nameof(length), 0);
        _elements = new Element[_initialSize + 1];
        _trashCan = new Element(0);
        ElementCount = 1;
    }

    /// <inheritdoc/>
    public Element<T> GetElement(int index)
    {
        index.GreaterThanOrEquals(nameof(index), 0);
        if (index == 0)
            return _trashCan;

        // Expand the vector if it is necessary
        if (index > Length)
            Length = index;

        // Find the element
        var element = Find(index);
        if (element == null)
        {
            element = new Element(index);
            Insert(element);
            ElementCount++;
        }
        return element;
    }

    /// <inheritdoc/>
    public bool RemoveElement(int index)
    {
        if (index < 1 || index > Length)
            return false;

        // Find the element
        var element = Find(index);
        if (element == null)
            return false;
        Remove(element);
        ElementCount--;
        return true;
    }

    /// <inheritdoc/>
    public Element<T> FindElement(int index)
    {
        index.GreaterThanOrEquals(nameof(index), 0);
        if (index > Length)
            return null;
        if (index == 0)
            return _trashCan;

        return Find(index);
    }

    /// <inheritdoc/>
    public ISparseVectorElement<T> GetFirstInVector() => _firstInVector;

    /// <inheritdoc/>
    public ISparseVectorElement<T> GetLastInVector() => _lastInVector;

    /// <inheritdoc/>
    public void CopyTo(IVector<T> target)
    {
        target.ThrowIfNull(nameof(target));
        if (Length != target.Length)
            throw new ArgumentException(Properties.Resources.Algebra_VectorLengthMismatch.FormatString(target.Length, Length), nameof(target));
        if (target == this)
            return;
        for (int i = 1; i <= Length; i++)
            target[i] = GetVectorValue(i);
    }

    /// <inheritdoc/>
    public void SwapElements(int index1, int index2)
    {
        index1.GreaterThan(nameof(index1), 0);
        index2.GreaterThan(nameof(index2), 0);
        if (index1 == index2)
            return;
        if (index2 < index1)
        {
            (index2, index1) = (index1, index2);
        }

        // Expand the vector if it is necessary
        if (index2 > Length)
            Length = index2;

        // Swap the elements
        Swap(Find(index1), Find(index2), index1, index2);
    }

    /// <inheritdoc/>
    public void Reset()
    {
        _trashCan.Value = default;
        var elt = _firstInVector;
        while (elt != null)
        {
            elt.Value = default;
            elt = elt.NextInVector;
        }
    }

    /// <inheritdoc/>
    public void Clear()
    {
        _trashCan.Value = default;
        _firstInVector = null;
        _lastInVector = null;
        _elements = new Element[_initialSize + 1];
        ElementCount = 1;
        Length = 0;
    }

    /// <summary>
    /// Returns a <see cref="string" /> that represents this instance.
    /// </summary>
    /// <returns>
    /// A <see cref="string" /> that represents this instance.
    /// </returns>
    public override string ToString() => "Sparse vector ({0})".FormatString(Length);

    private T GetVectorValue(int index)
    {
        var element = FindElement(index);
        if (element == null)
            return default;
        return element.Value;
    }
    private void SetVectorValue(int index, T value)
    {
        if (value.Equals(default))
        {
            // We don't need to create a new element unnecessarily
            var element = FindElement(index);
            if (element != null)
                element.Value = default;
        }
        else
        {
            var element = GetElement(index);
            element.Value = value;
        }
    }
    private Element Find(int index) => index < _elements.Length ? _elements[index] : null;
    private void Swap(Element first, Element second, int index1, int index2)
    {
        // Nothing to do
        if (first == null && second == null)
            return;

        // Swap the elements
        if (first == null)
        {
            // Move the element back
            Remove(second);
            second.Index = index1;
            Insert(second);
        }
        else if (second == null)
        {
            // Move the element forward
            Remove(first);
            first.Index = index2;
            Insert(first);
        }
        else
        {
            _elements[index1] = second;
            _elements[index2] = first;

            // Are they adjacent or not?
            if (first.NextInVector == second)
            {
                // Correct surrounding links
                if (first.PreviousInVector == null)
                    _firstInVector = second;
                else
                    first.PreviousInVector.NextInVector = second;
                if (second.NextInVector == null)
                    _lastInVector = first;
                else
                    second.NextInVector.PreviousInVector = first;

                // Correct element links
                first.NextInVector = second.NextInVector;
                second.PreviousInVector = first.PreviousInVector;
                first.PreviousInVector = second;
                second.NextInVector = first;
                first.Index = index2;
                second.Index = index1;
            }
            else
            {
                // Swap surrounding links
                if (first.PreviousInVector == null)
                    _firstInVector = second;
                else
                    first.PreviousInVector.NextInVector = second;
                first.NextInVector.PreviousInVector = second;
                if (second.NextInVector == null)
                    _lastInVector = first;
                else
                    second.NextInVector.PreviousInVector = first;
                second.PreviousInVector.NextInVector = first;

                // Swap element links
                (second.PreviousInVector, first.PreviousInVector) = (first.PreviousInVector, second.PreviousInVector);
                (second.NextInVector, first.NextInVector) = (first.NextInVector, second.NextInVector);
                first.Index = index2;
                second.Index = index1;
            }
        }
    }
    private void Insert(Element element)
    {
        int index = element.Index;
        if (index >= _elements.Length)
            Array.Resize(ref _elements, Math.Max(index + 1, (int)(_elements.Length * _expansionFactor)));

        // Find the neighbors
        Element previous, next;
        if (_lastInVector == null || _lastInVector.Index < index)
        {
            previous = _lastInVector;
            next = null;
        }
        else if (_firstInVector.Index > index)
        {
            previous = null;
            next = _firstInVector;
        }
        else
        {
            // There are elements on both sides, so the search stops at the nearest one. Searching both sides at the
            // same time avoids that a large gap has to be searched again for every element that is inserted next to it.
            int below = index - 1, above = index + 1;
            while (_elements[below] == null && _elements[above] == null)
            {
                below--;
                above++;
            }
            previous = _elements[below] ?? _elements[above].PreviousInVector;
            next = previous.NextInVector;
        }

        // Update links
        element.PreviousInVector = previous;
        if (previous == null)
            _firstInVector = element;
        else
            previous.NextInVector = element;
        element.NextInVector = next;
        if (next == null)
            _lastInVector = element;
        else
            next.PreviousInVector = element;
        _elements[index] = element;
    }
    private void Remove(Element element)
    {
        // Update surrounding links
        if (element.PreviousInVector == null)
            _firstInVector = element.NextInVector;
        else
            element.PreviousInVector.NextInVector = element.NextInVector;
        if (element.NextInVector == null)
            _lastInVector = element.PreviousInVector;
        else
            element.NextInVector.PreviousInVector = element.PreviousInVector;
        _elements[element.Index] = null;
    }
}
