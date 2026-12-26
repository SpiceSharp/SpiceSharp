using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SpiceSharp.Components.ParallelComponents;

/// <summary>
/// An <see cref="IWorkDistributor"/> that divides the methods over multiple threads using the Task Parallel Library.
/// </summary>
/// <remarks>
/// The calling thread also executes methods. Other threads only join while there are methods left, so very little
/// time is lost if there isn't much work.
/// </remarks>
/// <seealso cref="IWorkDistributor" />
public class TPLWorkDistributor : IWorkDistributor
{
    /// <inheritdoc/>
    /// <exception cref="AggregateException">Thrown if any of the methods throws an exception.</exception>
    public void Execute(IReadOnlyList<Action> methods)
    {
        methods.ThrowIfNull(nameof(methods));
        Distribute(methods.Count, index => methods[index]());
    }

    /// <inheritdoc/>
    public R Execute<R>(IReadOnlyList<Func<R>> methods)
    {
        if (this is IWorkDistributor<R> wd)
            return wd.Execute(methods);
        throw new ArgumentException("Return type not supported.");
    }

    /// <summary>
    /// Calls a method for each index, divided over multiple threads. All indices are handled, even if some of them
    /// throw an exception.
    /// </summary>
    /// <param name="count">The number of indices.</param>
    /// <param name="method">The method that is called with each index from 0 to <paramref name="count"/> - 1.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="method"/> is <c>null</c>.</exception>
    /// <exception cref="AggregateException">Thrown if <paramref name="method"/> throws any exceptions.</exception>
    protected static void Distribute(int count, Action<int> method)
    {
        method.ThrowIfNull(nameof(method));
        if (count > 0)
            new Job(count, method).Execute();
    }

    /// <summary>
    /// The work of a single call, which is shared by all threads that take part in it.
    /// </summary>
    private class Job
    {
        // Multiple ranges per thread, because some methods can take much longer than others
        private const int _rangesPerThread = 4;

        private readonly int _count, _rangeSize;
        private readonly Action<int> _method;
        private readonly ManualResetEventSlim _finished = new(false);
        private List<Exception> _exceptions;
        private int _next, _completed, _helpers;

        /// <summary>
        /// Initializes a new instance of the <see cref="Job"/> class.
        /// </summary>
        /// <param name="count">The number of indices.</param>
        /// <param name="method">The method.</param>
        public Job(int count, Action<int> method)
        {
            int threads = Math.Min(count, Environment.ProcessorCount);
            _count = count;
            _method = method;
            _rangeSize = Math.Max(1, count / (threads * _rangesPerThread));
            _helpers = threads - 1;
        }

        /// <summary>
        /// Executes all the work.
        /// </summary>
        public void Execute()
        {
            StartHelper();
            Work();

            // This doesn't wait for helpers that didn't start yet, they will not find any work anymore
            _finished.Wait();
            if (_exceptions != null)
                throw new AggregateException(_exceptions);
        }

        private void StartHelper()
        {
            if (Interlocked.Decrement(ref _helpers) >= 0)
                Task.Run(Help);
        }

        private void Help()
        {
            if (Volatile.Read(ref _next) >= _count)
                return;

            // There is still work, so another helper is useful too
            StartHelper();
            Work();
        }

        private void Work()
        {
            while (true)
            {
                int start = Interlocked.Add(ref _next, _rangeSize) - _rangeSize;
                if (start >= _count)
                    return;
                int end = Math.Min(_count, start + _rangeSize);
                for (int i = start; i < end; i++)
                {
                    try
                    {
                        _method(i);
                    }
                    catch (Exception ex)
                    {
                        lock (_finished)
                            (_exceptions ??= []).Add(ex);
                    }
                }
                if (Interlocked.Add(ref _completed, end - start) == _count)
                    _finished.Set();
            }
        }
    }
}
