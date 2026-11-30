using System;
using System.Collections.Generic;

namespace SpiceSharp.Components.ParallelComponents
{
    /// <summary>
    /// An <see cref="IWorkDistributor"/> that simply gives each method its own task using the Task Parallel Library.
    /// </summary>
    /// <seealso cref="IWorkDistributor" />
    public class TPLWorkDistributor : IWorkDistributor
    {
        /// <inheritdoc/>
        public void Execute(IReadOnlyList<Action> methods)
        {
            methods.ThrowIfNull(nameof(methods));
            int count = methods.Count;
            if (count == 0)
                return;
            if (count == 1)
            {
                methods[0]();
                return;
            }

            System.Threading.Tasks.Parallel.For(0, count, i => methods[i]());
        }

        /// <inheritdoc/>
        public R Execute<R>(IReadOnlyList<Func<R>> methods)
        {
            if (this is IWorkDistributor<R> wd)
                return wd.Execute(methods);
            throw new ArgumentException("Return type not supported.");
        }
    }
}
