using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;

namespace SpiceSharp.Components;

/// <summary>
/// Pulse waveform description.
/// </summary>
public partial class Pulse
{
    /// <summary>
    /// The instance for a pulsed waveform.
    /// </summary>
    /// <seealso cref="IWaveform" />
    protected class Instance : IWaveform
    {
        private readonly double _v1, _v2, _td, _tr, _tf, _pw, _per;
        private readonly IIntegrationMethod _method;

        /// <inheritdoc/>
        public double Value { get; private set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="Instance"/> class.
        /// </summary>
        /// <param name="method">The integration method.</param>
        /// <param name="v1">The initial/low value.</param>
        /// <param name="v2">The pulsed/high value.</param>
        /// <param name="td">The delay.</param>
        /// <param name="tr">The rise time.</param>
        /// <param name="tf">The fall time.</param>
        /// <param name="pw">The pulse width.</param>
        /// <param name="per">The period.</param>
        public Instance(IIntegrationMethod method,
            double v1, double v2, double td, double tr, double tf, double pw, double per)
        {
            _method = method;

            // Cache parameter values
            _v1 = v1;
            _v2 = v2;
            _td = td;
            _tr = tr.GreaterThanOrEquals(nameof(tr), 0);
            _tf = tf.GreaterThanOrEquals(nameof(tf), 0);
            _pw = pw.GreaterThanOrEquals(nameof(pw), 0);
            _per = per.GreaterThanOrEquals(nameof(per), _tr + _pw + _tf);

            // Initialize the value
            At(0.0);
        }

        /// <summary>
        /// Calculate the pulse value at the designated timepoint.
        /// </summary>
        /// <param name="time">The time value.</param>
        private void At(double time)
        {
            // Get a relative time variable
            time -= _td;
            if (time > _per)
            {
                double basetime = _per * Math.Floor(time / _per);
                time -= basetime;
            }

            if (time <= 0.0 || time >= _tr + _pw + _tf)
                Value = _v1;
            else if (time >= _tr && time <= _tr + _pw)
                Value = _v2;
            else if (time > 0 && time < _tr)
                Value = _v1 + (_v2 - _v1) * time / _tr;
            else
                Value = _v2 + (_v1 - _v2) * (time - _tr - _pw) / _tf;
        }

        /// <inheritdoc/>
        public void Probe()
        {
            double time = _method?.Time ?? 0.0;
            At(time);
        }

        /// <inheritdoc/>
        public void Accept()
        {
            _method.ThrowIfNull("time state");

            // Initialize the pulse
            if (_method.Time.Equals(0.0))
                Value = _v1;

            // Are we at a breakpoint?
            if (_method is IBreakpointMethod method && method.Break)
            {
                double next = NextEdge(method.Time);
                if (!double.IsPositiveInfinity(next))
                    method.Breakpoints.SetBreakpoint(next);
            }
        }

        /// <summary>
        /// Finds the first corner of the waveform after the specified time.
        /// </summary>
        /// <param name="time">The time value.</param>
        /// <returns>The time of the next corner, or infinity if there isn't any.</returns>
        private double NextEdge(double time)
        {
            // Corners that are only later due to rounding errors have already been reached. This tolerance
            // cannot depend on the pulse width or period, as these can be much longer than the delay or infinite.
            double threshold = time + 1e-12 * (Math.Abs(time) + Math.Abs(_td));

            // Rounding errors can put us right before the next period, so consider that one as well
            double period = Math.Max(0.0, Math.Floor((time - _td) / _per));
            for (int i = 0; i < 2; i++, period++)
            {
                // Avoid 0 * infinity for a pulse that doesn't repeat
                double edge = period > 0.0 ? _td + period * _per : _td;
                if (edge > threshold)
                    return edge;
                edge += _tr;
                if (edge > threshold)
                    return edge;
                edge += _pw;
                if (edge > threshold)
                    return edge;
                edge += _tf;
                if (edge > threshold)
                    return edge;
            }
            return double.PositiveInfinity;
        }
    }
}
