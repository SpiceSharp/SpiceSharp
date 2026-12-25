using System;

namespace SpiceSharp.Algebra;

public partial class SparseMatrix<T>
{
    /// <summary>
    /// A sorted array of the elements in a row or column. It avoids stepping through all the elements of a long row or
    /// column to find one, for example for a supply node that is connected to a large part of the circuit.
    /// </summary>
    protected class ElementIndex
    {
        private readonly bool _isRow;
        private Element[] _elements;

        /// <summary>
        /// The number of elements in a row or column above which an index is used. Stepping through
        /// the elements is fast enough for shorter ones, which are by far the most common.
        /// </summary>
        public const int Threshold = 128;

        /// <summary>
        /// Gets the number of elements in the index.
        /// </summary>
        /// <value>
        /// The number of elements.
        /// </value>
        public int Count { get; private set; }

        /// <summary>
        /// Gets the element at the specified position.
        /// </summary>
        /// <value>
        /// The matrix element, or <c>null</c> if the position is past the last element.
        /// </value>
        /// <param name="position">The position in the index.</param>
        /// <returns>The matrix element.</returns>
        public Element this[int position] => position < Count ? _elements[position] : null;

        /// <summary>
        /// Initializes a new instance of the <see cref="ElementIndex"/> class.
        /// </summary>
        /// <param name="first">The first element in the row or column.</param>
        /// <param name="isRow">If <c>true</c>, the elements are those of a row; otherwise, those of a column.</param>
        public ElementIndex(Element first, bool isRow)
        {
            _isRow = isRow;
            _elements = new Element[2 * Threshold];
            for (var element = first; element != null; element = isRow ? element.Right : element.Below)
                Insert(Count, element);
        }

        /// <summary>
        /// Finds the position of the first element that does not come before the specified row or column.
        /// </summary>
        /// <param name="key">The column if the index is for a row; otherwise, the row.</param>
        /// <returns>The position, which is equal to <see cref="Count"/> if all elements come before it.</returns>
        public int Search(int key)
        {
            // Elements are often added in order
            if (Count == 0 || GetKey(_elements[Count - 1]) < key)
                return Count;

            int low = 0, high = Count - 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (GetKey(_elements[middle]) < key)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }

        /// <summary>
        /// Inserts an element.
        /// </summary>
        /// <param name="position">The position of the element.</param>
        /// <param name="element">The element.</param>
        public void Insert(int position, Element element)
        {
            if (Count == _elements.Length)
                Array.Resize(ref _elements, 2 * Count);
            Array.Copy(_elements, position, _elements, position + 1, Count - position);
            _elements[position] = element;
            Count++;
        }

        /// <summary>
        /// Removes the element at the specified position.
        /// </summary>
        /// <param name="position">The position of the element.</param>
        public void RemoveAt(int position)
        {
            Count--;
            Array.Copy(_elements, position + 1, _elements, position, Count - position);
            _elements[Count] = null;
        }

        /// <summary>
        /// Swaps the elements at the specified positions.
        /// </summary>
        /// <param name="position1">The first position.</param>
        /// <param name="position2">The second position.</param>
        public void Swap(int position1, int position2)
            => (_elements[position1], _elements[position2]) = (_elements[position2], _elements[position1]);

        private int GetKey(Element element) => _isRow ? element.Column : element.Row;
    }
}
