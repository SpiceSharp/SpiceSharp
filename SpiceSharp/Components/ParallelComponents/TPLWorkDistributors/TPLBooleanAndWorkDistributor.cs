using System;
using System.Collections.Generic;
using System.Threading;

namespace SpiceSharp.Components.ParallelComponents
{
    /// <summary>
    /// An <see cref="IWorkDistributor{R}"/> that combines the results using the boolean And operator.
    /// </summary>
    /// <seealso cref="IWorkDistributor{R}" />
    public class TPLBooleanAndWorkDistributor : TPLWorkDistributor,
        IWorkDistributor<bool>
    {
        /// <inheritdoc/>
        public bool Execute(IReadOnlyList<Func<bool>> methods)
        {
            methods.ThrowIfNull(nameof(methods));
            int count = methods.Count;
            if (count == 0)
                return true;
            if (count == 1)
                return methods[0]();

            int allTrue = 1;
            System.Threading.Tasks.Parallel.For(0, count, i =>
            {
                if (!methods[i]())
                    Volatile.Write(ref allTrue, 0);
            });
            return Volatile.Read(ref allTrue) != 0;
        }
    }
}
