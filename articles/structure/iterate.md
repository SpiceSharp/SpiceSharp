# Iterating to a solution

Iterating to a solution is the core of any simulation. A flow chart of what happens when iterating is shown here:

<p align="center"><img src="images/iterate.svg" /></p>

Iterations are kept track of via the **[IBiasingSimulationState](xref:SpiceSharp.Simulations.IBiasingSimulationState)**. Each **[IBiasingBehavior](xref:SpiceSharp.Behaviors.IBiasingBehavior)** gets the chance to manipulate the Y-matrix and right-hand side vector, after which a solution is found.

Once the solution does not change significantly (if the error is within tolerances), then the method stops iterating.

## Linear circuits

If a circuit only has linear components, then the first solution is already the right one. The simulation does not know this, so it normally needs a second iteration to find out that the solution does not change anymore. This can be avoided by setting `ForceLinear` in the **[BiasingParameters](xref:SpiceSharp.Simulations.BiasingParameters)** of the simulation.

The simulation does not check whether the circuit really is linear. If there are any nonlinear components, such as diodes, transistors or switches, then the results will be wrong without a warning. The same is true for event handlers for `BeforeLoad` or `AfterLoad` that add contributions that depend on the solution.