using System;

namespace SpiceSharp.Simulations.IntegrationMethods;

public partial class Trapezoidal
{
    protected partial class Instance
    {
        /// <summary>
        /// An <see cref="IDerivative"/> for <see cref="Trapezoidal"/>.
        /// </summary>
        /// <seealso cref="IDerivative" />
        /// <seealso cref="ITruncatable"/>
        protected class DerivativeInstance : IDerivative, ITruncatable
        {
            private readonly int _index;
            private readonly Instance _method;
            private readonly IHistory<SpiceIntegrationState> _states;

            /// <inheritdoc/>
            public double Derivative => _states.Value.State[_index + 1];

            /// <inheritdoc/>
            public double Value
            {
                get => _states.Value.State[_index];
                set => _states.Value.State[_index] = value;
            }

            /// <summary>
            /// Initializes a new instance of the <see cref="DerivativeInstance"/> class.
            /// </summary>
            /// <param name="method">The integration method.</param>
            /// <param name="index">The integrated value index.</param>
            public DerivativeInstance(Instance method, int index)
            {
                _method = method.ThrowIfNull(nameof(method));
                _states = _method.States;
                _index = index;
            }

            /// <inheritdoc/>
            public JacobianInfo GetContributions(double coefficient, double currentValue)
            {
                double g = _method.Slope * coefficient;
                return new JacobianInfo(
                    g,
                    Derivative - g * currentValue);
            }

            /// <inheritdoc/>
            public JacobianInfo GetContributions(double coefficient)
            {
                double h = _method.Slope;
                var s = _states.Value.State;
                return new JacobianInfo(
                    h * coefficient,
                    s[_index + 1] - h * s[_index]);
            }

            /// <inheritdoc/>
            public double GetPreviousValue(int index)
                => _states.GetPreviousValue(index).State[_index];

            /// <inheritdoc/>
            public double GetPreviousDerivative(int index)
                => _states.GetPreviousValue(index).State[_index + 1];

            /// <inheritdoc/>
            public void Derive()
            {
                int derivativeIndex = _index + 1;
                var current = _states.Value.State;
                var previous = _states.GetPreviousValue(1).State;
                double[] ag = _method.Coefficients;

                switch (_method.Order)
                {
                    case 1:
                        current[derivativeIndex] = ag[0] * current[_index] + ag[1] * previous[_index];
                        break;

                    case 2:
                        current[derivativeIndex] = -previous[derivativeIndex] * ag[1] +
                                                   ag[0] * (current[_index] - previous[_index]);
                        break;
                }
            }

            /// <inheritdoc/>
            public double Truncate()
            {
                var parameters = _method.Parameters;
                int derivativeIndex = _index + 1;
                var current = _states.Value.State;
                var previous = _states.GetPreviousValue(1).State;

                // Calculate the tolerance
                double volttol =
                    parameters.AbsoluteTolerance + parameters.RelativeTolerance * Math.Max(Math.Abs(current[derivativeIndex]), Math.Abs(previous[derivativeIndex]));
                double chargetol = Math.Max(Math.Abs(current[_index]), Math.Abs(previous[_index]));
                chargetol = parameters.RelativeTolerance * Math.Max(chargetol, parameters.ChargeTolerance) / _states.Value.Delta;
                double tol = Math.Max(volttol, chargetol);

                double diff = _method.GetDividedDifference(_index);

                // Calculate the new timestep
                double factor = double.NaN;
                switch (_method.Order)
                {
                    case 1:
                        factor = 0.5;
                        break;
                    case 2:
                        factor = 0.0833333333;
                        break;
                }

                double del = parameters.TrTol * tol / Math.Max(parameters.AbsoluteTolerance, factor * Math.Abs(diff));
                if (_method.Order == 2)
                    del = Math.Sqrt(del);
                return del;
            }
        }
    }
}
