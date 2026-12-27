using System;

namespace SpiceSharp.Simulations.IntegrationMethods;

/// <summary>
/// An integration state that remembers a value that is stored somewhere else, and that puts it back
/// when the integration method goes back to the last accepted timepoint.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <seealso cref="IIntegrationState" />
/// <seealso cref="IRestorable" />
public class RestorableState<T> : IIntegrationState, IRestorable
{
    private readonly Func<T> _get;
    private readonly Action<T> _set;
    private T _accepted;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestorableState{T}"/> class.
    /// </summary>
    /// <param name="get">The method that gets the current value.</param>
    /// <param name="set">The method that puts back the last accepted value.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="get"/> or <paramref name="set"/> is <c>null</c>.</exception>
    public RestorableState(Func<T> get, Action<T> set)
    {
        _get = get.ThrowIfNull(nameof(get));
        _set = set.ThrowIfNull(nameof(set));
    }

    /// <inheritdoc/>
    public void InitializeHistory() => _accepted = _get();

    /// <inheritdoc/>
    public void Accept() => _accepted = _get();

    /// <inheritdoc/>
    public void Restore() => _set(_accepted);
}
