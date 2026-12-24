using SpiceSharp.Algebra;
using SpiceSharp.Simulations.Variables;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;
namespace SpiceSharp.Simulations;

public partial class DC
{
    /// <summary>
    /// A <see cref="IComplexSimulationState"/> that throws away most functionality and
    /// memory allocation to be used for DC simulations.
    /// </summary>
    /// <remarks>
    /// All variables are mapped to ground, so their value is always 0.
    /// </remarks>
    protected class ComplexSimulationState : VariableDictionary<IVariable<Complex>>, IComplexSimulationState
    {
        private readonly SparseComplexSolver _solver;
        private readonly DenseVector<Complex> _solution;
        private readonly IVariableMap _map;
        private readonly IVariable<Complex> _gndVariable;

        private class DummyVariableMap : IVariableMap
        {
            private readonly ComplexSimulationState _state;

            /// <inheritdoc />
            public int Count => 1;

            /// <inheritdoc />
            public int this[IVariable variable] => 0;

            /// <inheritdoc />
            public IVariable this[int index] => _state._gndVariable;

            /// <summary>
            /// Creates a new <see cref="DummyVariableMap"/>.
            /// </summary>
            /// <param name="state">The state.</param>
            /// <exception cref="ArgumentNullException">Thrown if <paramref name="state"/> is <c>null</c>.</exception>
            public DummyVariableMap(ComplexSimulationState state)
            {
                _state = state ?? throw new ArgumentNullException(nameof(state));
            }

            /// <inheritdoc />
            public bool Contains(IVariable variable) => true;

            /// <inheritdoc />
            public IEnumerator<KeyValuePair<IVariable, int>> GetEnumerator()
            {
                yield return new KeyValuePair<IVariable, int>(_state._gndVariable, 0);
            }

            /// <inheritdoc />
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <inheritdoc />
        public Complex Laplace => new();

        /// <inheritdoc />
        public ISparsePivotingSolver<Complex> Solver => _solver;

        /// <inheritdoc />
        public IVector<Complex> Solution => _solution;

        /// <inheritdoc />
        public IVariableMap Map => _map;

        /// <summary>
        /// Creates a new <see cref="ComplexSimulationState"/>.
        /// </summary>
        /// <param name="comparer">The comparer used for variable names.</param>
        public ComplexSimulationState(IEqualityComparer<string> comparer)
            : base(comparer)
        {
            _solver = new SparseComplexSolver();
            _solution = new DenseVector<Complex>(0);
            _gndVariable = new SolverVariable<Complex>(this, Constants.Ground, 0, Units.Volt);
            _map = new DummyVariableMap(this);
            Add(Constants.Ground, _gndVariable);
        }

        /// <inheritdoc />
        public IVariable<Complex> GetSharedVariable(string name)
        {
            // Just map everything to ground, but keep the name so that it can be found
            if (!ContainsKey(name))
                Add(name, _gndVariable);
            return _gndVariable;
        }

        /// <inheritdoc />
        public IVariable<Complex> CreatePrivateVariable(string name, IUnit unit)
        {
            // Normally this would create a new variable, but we will simply return ground regardless
            return _gndVariable;
        }
    }
}
