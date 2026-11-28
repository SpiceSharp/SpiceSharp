using System;

namespace SpiceSharp.Simulations.IntegrationMethods
{
    public partial class Gear
    {
        protected partial class Instance
        {
            /// <summary>
            /// An <see cref="IIntegral"/> for <see cref="Gear"/>.
            /// </summary>
            /// <seealso cref="IIntegral"/>
            /// <seealso cref="ITruncatable"/>
            protected class IntegralInstance : IIntegral, ITruncatable
            {
                private readonly int _index;
                private readonly Instance _method;
                private readonly IHistory<SpiceIntegrationState> _states;
                private readonly double[] _diff;
                private readonly double[] _deltmp;

                /// <inheritdoc/>
                public double Derivative
                {
                    get => _states.Value.State[_index];
                    set => _states.Value.State[_index] = value;
                }

                /// <inheritdoc/>
                public double Value => _states.Value.State[_index + 1];

                /// <summary>
                /// Initializes a new instance of the <see cref="IntegralInstance"/> class.
                /// </summary>
                /// <param name="method">The method.</param>
                /// <param name="index">The index.</param>
                public IntegralInstance(Instance method, int index)
                {
                    _method = method.ThrowIfNull(nameof(method));
                    _states = _method.States;
                    _index = index;
                    _diff = new double[_method.MaxOrder + 2];
                    _deltmp = new double[_states.Length];
                }

                /// <inheritdoc/>
                public JacobianInfo GetContributions(double coefficient, double currentValue)
                {
                    double g = coefficient / _method.Slope;
                    return new JacobianInfo(
                        g,
                        Derivative - g * currentValue);
                }

                /// <inheritdoc/>
                public JacobianInfo GetContributions(double coefficient)
                {
                    double h = 1 / _method.Slope;
                    var s = _states.Value.State;
                    return new JacobianInfo(
                        h * coefficient,
                        coefficient * (s[_index + 1] - h * s[_index]));
                }

                /// <inheritdoc/>
                public double GetPreviousValue(int index)
                    => _states.GetPreviousValue(index).State[_index + 1];

                /// <inheritdoc/>
                public double GetPreviousDerivative(int index)
                    => _states.GetPreviousValue(index).State[_index];

                /// <inheritdoc/>
                public void Integrate()
                {
                    int integratedIndex = _index + 1;
                    var ag = _method.Coefficients;
                    var current = _states.Value.State;

                    double result = current[_index];
                    for (int i = 1; i <= _method.Order; i++)
                        result -= ag[i + 1] * _states.GetPreviousValue(i).State[_index + 1];
                    current[_index + 1] = result / ag[1];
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

                    // Now compute divided differences
                    int count = _method.Order + 2;
                    for (int k = 0; k < count; k++)
                    {
                        var state = _states.GetPreviousValue(k);
                        _diff[k] = state.State[_index];
                        _deltmp[k] = state.Delta;
                    }

                    int j = _method.Order;
                    while (true)
                    {
                        for (int i = 0; i <= j; i++)
                            _diff[i] = (_diff[i] - _diff[i + 1]) / _deltmp[i];
                        if (--j < 0)
                            break;
                        for (int i = 0; i <= j; i++)
                            _deltmp[i] = _deltmp[i + 1] + _states.GetPreviousValue(i).Delta;
                    }

                    // Calculate the new timestep
                    double factor = double.NaN;
                    switch (_method.Order)
                    {
                        case 1:
                            factor = 0.5;
                            break;
                        case 2:
                            factor = 0.2222222222;
                            break;
                        case 3:
                            factor = 0.1363636364;
                            break;
                        case 4:
                            factor = 0.096;
                            break;
                        case 5:
                            factor = 0.07299270073;
                            break;
                        case 6:
                            factor = 0.05830903790;
                            break;
                    }

                    double del = parameters.TrTol * tol / Math.Max(parameters.AbsoluteTolerance, factor * Math.Abs(_diff[0]));
                    if (_method.Order == 2)
                        del = Math.Sqrt(del);
                    else if (_method.Order > 2)
                        del = Math.Exp(Math.Log(del) / _method.Order);
                    return del;
                }
            }
        }
    }
}
