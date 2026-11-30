using SpiceSharp.Simulations;
using System;
using System.Threading;

namespace SpiceSharp.Components.ParallelComponents
{
    public partial class Biasing
    {
        /// <summary>
        /// An <see cref="IIterationSimulationState"/> that allows concurrent access.
        /// </summary>
        /// <seealso cref="IIterationSimulationState" />
        protected class IterationSimulationState : IIterationSimulationState
        {
            private readonly IIterationSimulationState _parent;
            private int _isConvergent;

            /// <inheritdoc/>
            IterationModes IIterationSimulationState.Mode => _parent.Mode;

            /// <inheritdoc/>
            double IIterationSimulationState.SourceFactor => _parent.SourceFactor;

            /// <inheritdoc/>
            double IIterationSimulationState.Gmin => _parent.Gmin;

            /// <inheritdoc/>
            bool IIterationSimulationState.IsConvergent
            {
                get
                {
                    Volatile.Read(ref _isConvergent);
                    return _parent.IsConvergent;
                }
                set
                {
                    _parent.IsConvergent = value;
                    Volatile.Write(ref _isConvergent, value ? 1 : 0);
                }
            }

            /// <summary>
            /// Initializes a new instance of the <see cref="IterationSimulationState"/> class.
            /// </summary>
            /// <param name="parent">The parent.</param>
            /// <exception cref="ArgumentNullException">Thrown if <paramref name="parent"/> is <c>null</c>.</exception>
            public IterationSimulationState(IIterationSimulationState parent)
            {
                _parent = parent.ThrowIfNull(nameof(parent));
                _isConvergent = _parent.IsConvergent ? 1 : 0;
            }
        }
    }
}
