using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharp.Behaviors;

/// <summary>
/// Class representing an ordered list of behaviors.
/// </summary>
/// <typeparam name="T">The base behavior type.</typeparam>
/// <seealso cref="IEnumerable{T}"/>
public class BehaviorList<T> : IEnumerable<T> where T : IBehavior
{
    private readonly T[] _behaviors;

    /// <summary>
    /// Gets the behavior at the specified index.
    /// </summary>
    /// <param name="index">The index.</param>
    /// <returns>The behavior at the specified index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if the index exceeds the bounds of the list.</exception>
    public T this[int index] => _behaviors[index];

    /// <summary>
    /// Gets the number of behaviors in the list.
    /// </summary>
    /// <value>
    /// The number of behaviors in the list.
    /// </value>
    public int Count { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="BehaviorList{T}"/> class.
    /// </summary>
    /// <param name="behaviors">An enumeration of all behaviors that need to be added.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="behaviors"/> is <c>null</c>.</exception>
    public BehaviorList(IEnumerable<T> behaviors)
    {
        behaviors.ThrowIfNull(nameof(behaviors));

        // Turn into an array
        _behaviors = behaviors.ToArray();
        Count = _behaviors.Length;
    }

    /// <summary>
    /// Returns an enumerator that iterates through the collection.
    /// </summary>
    /// <returns>
    /// An enumerator that can be used to iterate through the collection.
    /// </returns>
    public Enumerator GetEnumerator() => new(this);

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)_behaviors).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => _behaviors.GetEnumerator();

    /// <summary>
    /// An enumerator for a <see cref="BehaviorList{T}"/>. It is a structure to avoid allocating memory for each loop.
    /// </summary>
    /// <seealso cref="IEnumerator{T}"/>
    public struct Enumerator : IEnumerator<T>
    {
        private readonly T[] _behaviors;
        private int _index;

        /// <inheritdoc/>
        public readonly T Current => _behaviors[_index];

        readonly object IEnumerator.Current => Current;

        /// <summary>
        /// Initializes a new instance of the <see cref="Enumerator"/> struct.
        /// </summary>
        /// <param name="list">The list of behaviors.</param>
        /// <exception cref="ArgumentNullException">Thrown if <paramref name="list"/> is <c>null</c>.</exception>
        public Enumerator(BehaviorList<T> list)
        {
            list.ThrowIfNull(nameof(list));
            _behaviors = list._behaviors;
            _index = -1;
        }

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_index < _behaviors.Length)
                _index++;
            return _index < _behaviors.Length;
        }

        /// <inheritdoc/>
        public void Reset() => _index = -1;

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
