using System;
using System.Collections.Generic;
using System.Threading;

namespace SpiceSharp.Components.ParallelComponents;

/// <summary>
/// An <see cref="IWorkDistributor{R}"/> that combines the results using the boolean And operator.
/// </summary>
/// <seealso cref="IWorkDistributor{R}" />
public class TPLBooleanAndWorkDistributor : TPLWorkDistributor,
    IWorkDistributor<bool>
{
    /// <inheritdoc/>
    /// <exception cref="AggregateException">Thrown if any of the methods throws an exception.</exception>
    public bool Execute(IReadOnlyList<Func<bool>> methods)
    {
        methods.ThrowIfNull(nameof(methods));

        // All methods are called, even if one of them already returned false
        bool result = true;
        Distribute(methods.Count, index =>
        {
            if (!methods[index]())
                Volatile.Write(ref result, false);
        });
        return result;
    }
}
