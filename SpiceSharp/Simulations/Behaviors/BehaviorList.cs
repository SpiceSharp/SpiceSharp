using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace SpiceSharp.Behaviors
{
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
        public Enumerator GetEnumerator() => new(_behaviors);

        IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)_behaviors).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _behaviors.GetEnumerator();

        /// <summary>
        /// Enumerates the elements of a <see cref="BehaviorList{T}"/>.
        /// </summary>
        public struct Enumerator
        {
            private readonly T[] _array;
            private int _index;

            internal Enumerator(T[] array)
            {
                _array = array;
                _index = -1;
            }

            /// <summary>
            /// Gets the behavior at the current position of the enumerator.
            /// </summary>
            /// <value>
            /// The behavior at the current position.
            /// </value>
            public T Current => _array[_index];

            /// <summary>
            /// Advances the enumerator to the next behavior of the <see cref="BehaviorList{T}"/>.
            /// </summary>
            /// <returns>
            /// <c>true</c> if the enumerator was successfully advanced to the next element;
            /// <c>false</c> if the enumerator has passed the end of the list.
            /// </returns>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool MoveNext() => ++_index < _array.Length;
        }
    }
}
