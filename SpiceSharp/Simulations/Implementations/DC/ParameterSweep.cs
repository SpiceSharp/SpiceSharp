using SpiceSharp.Behaviors;
using SpiceSharp.ParameterSets;
using System;
using System.Collections.Generic;

namespace SpiceSharp.Simulations;

/// <summary>
/// A sweep of a property of an entity.
/// </summary>
/// <seealso cref="ParameterSet" />
/// <seealso cref="ISweep" />
public class ParameterSweep : ParameterSet, ISweep
{
    /// <summary>
    /// Gets the name of the sweep.
    /// </summary>
    /// <value>
    /// The name of the sweep.
    /// </value>
    public string Name { get; }

    /// <summary>
    /// Gets the property that needs to be swept.
    /// </summary>
    /// <value>
    /// The property to be swept.
    /// </value>
    public string Property { get; }

    /// <summary>
    /// Gets the method called when the value has been updated. This includes restoring
    /// the original value at the end of the sweep.
    /// </summary>
    /// <value>
    /// The update method.
    /// </value>
    public Action<IBehaviorContainer> Update { get; }

    /// <summary>
    /// Gets or sets the points to apply.
    /// </summary>
    /// <value>
    /// The points to apply.
    /// </value>
    public IEnumerable<double> Points { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ParameterSweep"/> class.
    /// </summary>
    /// <param name="name">The name of the entity.</param>
    /// <param name="property">The property name.</param>
    /// <param name="points">The points.</param>
    public ParameterSweep(string name, string property, IEnumerable<double> points)
    {
        Name = name.ThrowIfNull(nameof(name));
        Property = property.ThrowIfNull(nameof(property));
        Points = points.ThrowIfNull(nameof(points));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ParameterSweep"/> class.
    /// </summary>
    /// <param name="name">The name of the entity.</param>
    /// <param name="points">The points.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="name"/> or <paramref name="points"/> is <c>null</c>.</exception>
    public ParameterSweep(string name, IEnumerable<double> points)
    {
        Name = name.ThrowIfNull(nameof(name));
        Property = "dc";
        Points = points.ThrowIfNull(nameof(points));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ParameterSweep"/> class.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="property">The property.</param>
    /// <param name="points">The points.</param>
    /// <param name="update">The method used to update the entity.</param>
    public ParameterSweep(string name, string property, IEnumerable<double> points, Action<IBehaviorContainer> update)
    {
        Name = name.ThrowIfNull(nameof(name));
        Property = property.ThrowIfNull(nameof(property));
        Points = points.ThrowIfNull(nameof(points));
        Update = update;
    }

    /// <summary>
    /// Creates an enumerable that can sweep properties of the simulation.
    /// </summary>
    /// <param name="simulation">The simulation to create the points for.</param>
    /// <returns>
    /// The created sweep points.
    /// </returns>
    public IEnumerator<double> CreatePoints(IBiasingSimulation simulation)
    {
        var behaviors = simulation.EntityBehaviors[Name];
        Action<double> setter = null;
        Action restore = null;
        foreach (var behavior in behaviors)
        {
            foreach (var ps in behavior.ParameterSets)
            {
                setter = ps.CreateParameterSetter<double>(Property);
                if (setter != null)
                {
                    restore = CreateRestore(ps, setter);
                    break;
                }
            }
            if (setter != null)
                break;
        }

        // Enumerate the points
        try
        {
            foreach (double pt in Points)
            {
                setter(pt);
                Update?.Invoke(behaviors);
                yield return pt;
            }
        }
        finally
        {
            // The parameters can be shared with the entity, so don't leave the last point behind
            if (restore != null)
            {
                restore();
                Update?.Invoke(behaviors);
            }
        }
    }

    /// <summary>
    /// Creates an action that restores the current value of the swept property.
    /// </summary>
    /// <param name="parameters">The parameter set that contains the property.</param>
    /// <param name="setter">The method that sets the property.</param>
    /// <returns>
    /// The action, or <c>null</c> if the current value cannot be read.
    /// </returns>
    private Action CreateRestore(IParameterSet parameters, Action<double> setter)
    {
        // Also restore whether or not the parameter was given if possible
        var givenSetter = parameters.CreateParameterSetter<GivenParameter<double>>(Property);
        var givenGetter = parameters.CreatePropertyGetter<GivenParameter<double>>(Property);
        if (givenSetter != null && givenGetter != null)
        {
            var original = givenGetter();
            return () => givenSetter(original);
        }

        var getter = parameters.CreatePropertyGetter<double>(Property);
        if (getter != null)
        {
            double original = getter();
            return () => setter(original);
        }
        return null;
    }

    /// <inheritdoc/>
    public ISweep Clone()
        => (ISweep)MemberwiseClone();
}
