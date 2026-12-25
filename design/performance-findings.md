# Performance findings in the SpiceSharp library

This is a list of places in the `SpiceSharp` project that do avoidable work, ordered so that we can go through them one by one. Findings 1 to 11 and some of the points in 15 are done, the others have not been started.

## Summary

| # | Finding | When it costs time | Evidence | Effort | Risk |
|---|---|---|---|---|---|
| 1 | [Every device load allocates an array](#1-every-device-load-allocates-an-array) | Every iteration | Load time −44% (RC), −13% (inverters) | Small | Low |
| 2 | [Truncation error allocates for every state](#2-truncation-error-allocates-for-every-state) | Every time point | About a third of all allocations (RC) | Small | Low |
| 3 | [The slower solver is the default](#3-the-slower-solver-is-the-default) | Every iteration, on mesh-like circuits | Factoring 9× slower than KLU (grid) | Tiny | Medium |
| 4 | [Parallel components start one task per behavior](#4-parallel-components-start-one-task-per-behavior) | Every iteration, only with a work distributor | Load 3.6× slower than without | Small | Low |
| 5 | [Nodesets scan all nodes at every load](#5-nodesets-scan-all-nodes-at-every-load) | Every load that applies nodesets or initial conditions | 89 ms → 333 ms with 400 nodesets | Small | Low |
| 6 | [A prediction is computed that nobody uses](#6-a-prediction-is-computed-that-nobody-uses) | Every time point | From the code; gain within noise | Tiny | Low |
| 7 | [Looping over behaviors allocates and uses interface calls](#7-looping-over-behaviors-allocates-and-uses-interface-calls) | Every iteration | From the code; gain within noise | Small | Low |
| 8 | [The convergence check walks a dictionary](#8-the-convergence-check-walks-a-dictionary) | Every iteration | From the code; gain within noise | Small | Low |
| 9 | [Adding to a matrix element goes through a delegate](#9-adding-to-a-matrix-element-goes-through-a-delegate) | Every stamp | Load time −55% (AC, .NET 8 and 10), −22% (RC, .NET Framework) | Small | Low |
| 10 | [The level 2 mosfet allocates four arrays per load](#10-the-level-2-mosfet-allocates-four-arrays-per-load) | Every iteration, per device | Allocations −73%, total time −8 to −10% (inverters) | Tiny | Low |
| 11 | [Linear circuits are solved twice per point](#11-linear-circuits-are-solved-twice-per-point) | Every time point, only with `ForceLinear` | Total time −14 to −32% (RC ladders and grid) | Small | Low |
| 12 | [The sparse solver walks linked lists through interfaces](#12-the-sparse-solver-walks-linked-lists-through-interfaces) | Every iteration | See 3 | Large | Medium |
| 13 | [KLU checks its pattern at every factorization](#13-klu-checks-its-pattern-at-every-factorization) | Every iteration with KLU | Measured, no gain found | Medium | Medium |
| 14 | [Dense vectors are copied and cleared one element at a time](#14-dense-vectors-are-copied-and-cleared-one-element-at-a-time) | Every iteration | From the code | Small | Low |
| 15 | [Smaller costs while setting up](#15-smaller-costs-while-setting-up) | Once per run | From the code | Small | Low |

I suggest starting with 1 and 2. They are small changes, and they remove most of the allocations.

### What the simple fixes give together

I made throwaway prototypes of findings 1, 2, 6, 7, 8 and 9 in a copy of the project, and compared them with the current code. All times are for the sparse solver unless noted, which was still the default at that time.

| Transient simulation | Time now | Time with prototypes | Change | Allocated now | Allocated with prototypes |
|---|---|---|---|---|---|
| RC ladder, 1000 sections | 32.7 ms | 16.9 ms | −48% | 49.2 MB | 6.2 MB |
| 50 chains of 4 inverters | 71.4 ms | 53.6 ms | −25% | 109.6 MB | 3.3 MB |
| 25×25 RC grid | 205 ms | 172 ms | −16% | 17.8 MB | 5.5 MB |
| 25×25 RC grid, KLU | 28.0 ms | 26.4 ms | −6% (within noise) | 17.8 MB | 5.6 MB |
| RC ladder, 5 sections | 6.4 ms | 5.1 ms | −20% | 4.6 MB | 0.0 MB |

### How far to trust the numbers

- They were measured on a laptop (Core Ultra 5 125H, .NET 10, Release build). Each time is the best of several runs. Between identical runs the times still moved by about 20%, so smaller differences mean little. The RC ladder and inverter rows had the most runs and are the most reliable. The sparse grid row had only a few.
- The allocation numbers are repeatable. In the table above they were measured with the .NET 10 stack allocation of small objects turned off, because it removed some of the arrays in some runs and not in others. Older runtimes do not have it.
- The prototypes gave the same number of iterations and time points on the RC ladder. They were **not** run against the test suite.
- "From the code" means that I read it but did not measure it separately. "Within noise" means that I did measure it, and could not tell the difference from normal variation.

## Findings

### 1. Every device load allocates an array

[ElementSet.cs:70](../SpiceSharp/Algebra/ElementSet.cs#L70) declares `Add(params T[] values)`, and `Subtract` just below does the same. Each call creates a new array, so every device allocates at least once per iteration. A resistor passes 4 values ([Biasing.cs:58](../SpiceSharp/Components/RLC/Resistors/Biasing.cs#L58)), a capacitor 6 ([Time.cs:83](../SpiceSharp/Components/RLC/Capacitors/Time.cs#L83)) and a mosfet 26. The frequency behaviors do this too, with complex numbers.

**Measured:** load time went from 15.5 to 8.7 ms on the RC ladder and from 41.1 to 35.9 ms on the inverters. Allocations roughly halved in both.

**Fix:** add overloads with a fixed number of arguments for the small sizes, and keep the `params` version for compatibility. The calling code does not change. For the big devices, the behavior can keep one array as a field, fill it and pass it, which already works with `params`. The prototype used overloads for `Add` only, up to 30 arguments, which is more than we would want to keep.

**Done:** `Add` has overloads for 1 to 10 values. The bipolar transistor, JFET, mosfets and transmission line keep an array as a field. `Subtract` was left alone, because nothing in the library calls it.

### 2. Truncation error allocates for every state

`Truncate()` creates two arrays and an iterator over the history for each state. This happens at every time point, and up to twice when the method considers raising its order ([SpiceMethod.SpiceInstance.cs:278](../SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/SpiceMethod.SpiceInstance.cs#L278) and line 292). The same code is in four places:

- [Trapezoidal derivative, line 98](../SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/Trapezoidal/Trapezoidal.Instance.DerivativeInstance.cs#L98)
- [Trapezoidal integral, line 97](../SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/Trapezoidal/Trapezoidal.Instance.IntegralInstance.cs#L97)
- [Gear derivative, line 89](../SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/Gear/Gear.Instance.DerivativeInstance.cs#L89)
- [Gear integral, line 90](../SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/Gear/Gear.Instance.IntegralInstance.cs#L90)

**Measured:** allocations on the RC ladder went from 49.2 to 32.7 MB. The time for the run went from 32.7 to 30.6 ms, which is within noise by itself. Only the trapezoidal method was tried.

**Fix:** create the two arrays once per state or once per integration method, and read the history by index instead of with `foreach`. They should not be static, because simulations can run on several threads.

**Done:** the four copies now call `GetDividedDifference()` on `SpiceInstance`, which keeps the two arrays once per integration method. On an RC ladder with 1000 sections, allocations went from 30.5 to 6.5 MB with the trapezoidal method and from 33.8 to 6.5 MB with Gear. The time points and voltages stayed exactly the same. The run time was not measured again.

### 3. The slower solver is the default

[BiasingParameters.cs:151](../SpiceSharp/Simulations/Base/Biasing/BiasingParameters.cs#L151) and [FrequencyParameters.cs:72](../SpiceSharp/Simulations/Base/Frequency/FrequencyParameters.cs#L72) both chose `SolverTypes.Sparse`.

**Measured:**

| Circuit | Sparse | KLU |
|---|---|---|
| 25×25 RC grid, whole run | 205 ms | 28 ms |
| 25×25 RC grid, factoring only | 99.8 ms | 11.1 ms |
| 60×60 RC grid, ordering for an operating point | 373 ms | 71 ms |
| 75 chains of 4 inverters, whole run | 438 ms | 476 ms |
| AC of an RC ladder, 2000 sections | 183 ms | 166 ms |

KLU wins clearly when the circuit is a mesh, because the matrix fills up while factoring. For ladders and separate small blocks the two are about equal.

**Fix:** change the default to KLU, or pick the solver by circuit size. **To decide:** a different pivot order changes results in the last digits and can change which difficult circuits converge. It is safest to run the full test suite with KLU as the default first.

**Done:** the default is now `SolverTypes.Automatic`. It uses KLU if there are at least 100 equations to eliminate, and the sparse solver otherwise. The number of equations is only known after all behaviors are created, so [AutomaticSolver.cs](../SpiceSharp/Algebra/Solve/LU/AutomaticSolver.cs) makes the choice when it factors for the first time. Local solvers of subcircuits each make their own choice. `SolverTypes.Sparse` and `SolverTypes.Klu` still force one of the two.

These are the times for a transient simulation of 100 fixed steps:

| Circuit | Nodes | Sparse | KLU | Automatic |
|---|---|---|---|---|
| RC grid | 25 | 1.12 ms | 1.08 ms | 1.14 ms |
| RC grid | 121 | 19.2 ms | 9.2 ms | 9.1 ms |
| RC grid | 625 | 433 ms | 78 ms | 76 ms |
| Random RC network | 25 | 0.78 ms | 0.94 ms | 0.79 ms |
| Random RC network | 625 | 706 ms | 141 ms | 123 ms |
| Inverters | 25 | 3.9 ms | 4.4 ms | 4.0 ms |
| Inverters | 625 | 184 ms | 165 ms | 169 ms |
| RC ladder | 25 | 0.86 ms | 1.05 ms | 0.86 ms |
| RC ladder | 625 | 20.5 ms | 24.5 ms | 23.0 ms |

KLU overtakes the sparse solver at about 40 equations for a grid, 65 for the random network and 100 for the inverters. It never does for the ladder, where big circuits now take 10 to 20% longer. The size alone can't tell a ladder from a grid, but the loss is small compared to what the others gain.

With KLU for every circuit, the test suite found one problem: a local KLU solver called a matrix with NaN singular, which stopped the simulation before it could try source stepping. KLU now lets NaN end up in the solution, like the sparse solver does. All other results stayed within the tolerances of the tests.

### 4. Parallel components start one task per behavior

[TPLWorkDistributor.cs](../SpiceSharp/Components/ParallelComponents/TPLWorkDistributors/TPLWorkDistributor.cs) and [TPLBooleanAndWorkDistributor.cs](../SpiceSharp/Components/ParallelComponents/TPLWorkDistributors/TPLBooleanAndWorkDistributor.cs) called `Task.Run` for each behavior in each iteration. Loading a resistor takes far less time than starting a task.

**Measured:** with 500 RC sections in a parallel component, loading took 39 ms without a distributor and 143 ms with one. The feature made it 3.6× slower.

**Fix:** split the list into one range per processor and start one task per range. Below a certain number of behaviors, just run them in order.

**Done:** the thread that runs the simulation now does work too, in small ranges of behaviors. Other threads join one by one, but only while there is work left. This differs from the suggested fix in two ways:

- There is no minimum number of behaviors, because the number says nothing about the amount of work. Four large subcircuits with local solvers are worth running in parallel, while 20 resistors are not. With little work, the first thread can finish before the others start, and then it doesn't wait for them.
- There are up to about four ranges per processor instead of one. With one range each, 60 subcircuits of different sizes took about twice as long, because some threads got all the big ones.

These are the median times for a transient simulation with a fixed step, on 18 logical processors. The number of steps is different for each circuit.

| Circuit | No distributor | Before | After |
|---|---|---|---|
| 2 RC sections | 0.58 ms | 3.60 ms | 1.25 ms |
| 20 RC sections | 1.96 ms | 26.2 ms | 7.87 ms |
| 500 RC sections | 12.7 ms | 74.4 ms | 16.9 ms |
| 5000 RC sections | 26.4 ms | 151 ms | 34.2 ms |
| 1000 bipolar transistors | 25.2 ms | 96.7 ms | 35.1 ms |
| 4 subcircuits with local solvers | 36.7 ms | 24.6 ms | 18.6 ms |
| 60 subcircuits of different sizes with local solvers | 114 ms | 25.3 ms | 26.4 ms |

For simple components, a work distributor is still slower than not using one. The times vary a lot between runs, so the differences in the last two rows between before and after mean little.

### 5. Nodesets scan all nodes at every load

[ConvergenceAid.cs:63](../SpiceSharp/Simulations/Base/Biasing/ConvergenceAid.cs#L63) clears one matrix row by looping over every node in the circuit and searching for a matching element. This is done for each nodeset or initial condition, at each load, so the cost grows with nodesets × nodes.

**Measured:** operating point of an RC ladder with 4000 sections:

| Nodesets | Time | Iterations |
|---|---|---|
| 0 | 89 ms | 3 |
| 100 | 196 ms | 4 |
| 400 | 333 ms | 4 |

One extra iteration explains part of the first step, but not the second.

**Fix:** walk only the elements that exist in that row, or remember them after the first time. If they are remembered, elements created later need to be picked up as well.

**Done:** the row is now walked through its existing elements, and nothing is remembered. The unit of each column is needed to recognize currents, so `VariableMap` now finds a variable by index with a dictionary instead of a search. These are the times for the same circuit as above, measured again before and after:

| Nodesets | Sparse, before | Sparse, after | Automatic, before | Automatic, after |
|---|---|---|---|---|
| 0 | 27 ms | 28 ms | 29 ms | 29 ms |
| 100 | 44 ms | 27 ms | 29 ms | 28 ms |
| 400 | 90 ms | 27 ms | 63 ms | 27 ms |

The solutions and number of iterations stayed exactly the same. There is one difference in the matrix: the large value of 1e10 on the diagonal is now only used if the row itself has a current, like Spice does. Before, any current in the circuit was enough. Other rows get 1 on the diagonal, which gives the same voltage.

### 6. A prediction is computed that nobody uses

[SpiceMethod.SpiceInstance.cs:202](../SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/SpiceMethod.SpiceInstance.cs#L202) calls `Predict()` at every time point, which computed a prediction for all nodes. Within the library the result is only read by the node truncation, which is off unless `TruncateNodes` is set. The Gear version was the most expensive, because it looked up the history again for every node and every order ([Gear.Instance.cs:124](../SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/Gear/Gear.Instance.cs#L124)).

**Fix:** only call it when `TruncateNodes` is set. `Prediction` is protected, so an integration method outside this library could be reading it. In Gear, also get each history entry once, outside the loop over the nodes.

**Done:** the Gear and trapezoidal methods now skip the prediction themselves if `TruncateNodes` is not set. `Predict()` is still always called, so integration methods outside this library that implement it are not affected. Only a class that derives from the Gear or trapezoidal instance and reads `Prediction` or `PredictionCoefficients` needs to set `TruncateNodes` now. Gear also gets each history entry once, and only computes the prediction coefficients if it needs them.

On an RC ladder with 1000 sections, two comparisons with Gear went from 597 to 541 ms and from 559 to 454 ms. With the trapezoidal method there was no measurable difference. On a ladder with 50 sections, the time points and voltages stayed exactly the same, with and without `TruncateNodes`.

### 7. Looping over behaviors allocates and uses interface calls

[BehaviorList.cs:53](../SpiceSharp/Simulations/Behaviors/BehaviorList.cs#L53) returned an `IEnumerator<T>`. Each `foreach` over the behaviors therefore allocated an object, and made two interface calls per behavior. This is used for loading, convergence, accepting and truncation.

**Fix:** return a struct enumerator from the public method, and keep the interface version as an explicit implementation. Existing `foreach` loops pick it up after recompiling. The return type of a public method changes, so already compiled code that calls it would need to be rebuilt.

**Done:** `GetEnumerator()` now returns the struct `BehaviorList<T>.Enumerator`, and none of the loops had to change. The struct still implements `IEnumerator<T>`, so code that stores the enumerator in a variable of that type also only needs to be rebuilt.

This removes about 32 kB for a transient simulation of about 250 time points, no matter how big the circuit is. On an RC ladder with 5 sections, allocations went from 0.101 to 0.070 MB, and with 1000 sections from 7.31 to 7.28 MB. The difference in time was within noise. The number of time points and the voltages stayed exactly the same.

### 8. The convergence check walks a dictionary

[BiasingSimulation.cs:648](../SpiceSharp/Simulations/Base/Biasing/BiasingSimulation.cs#L648) went through the variable map with an interface enumerator. For each node it read the solution vectors and the tolerances again through properties. The subcircuit version did the same ([Biasing.cs:109](../SpiceSharp/Components/Subcircuits/Behaviors/Biasing.cs#L109)), and so did the node truncation when it is enabled.

**Fix:** make an array of the nodes once, with a flag for voltage or current, and read the tolerances before the loop. The array has to be rebuilt if variables are added later.

**Done:** the simulation and the local solver of a subcircuit now share the class [NodeConvergence](../SpiceSharp/Simulations/Base/Biasing/NodeConvergence.cs), which keeps such an array. The node truncation of the Gear and trapezoidal methods only needs the voltages, so `SpiceInstance` keeps an array with their indices. Both arrays are rebuilt if the number of variables changed.

The difference in time was within noise, on RC ladders with 5 and 1000 sections, with a local solver and with `TruncateNodes`. On the ladder with 5 sections, allocations went from 0.055 to 0.045 MB. The time points and voltages stayed exactly the same.

### 9. Adding to a matrix element goes through a delegate

[Element.cs:40](../SpiceSharp/Algebra/Element.cs#L40) checked a static delegate and then called it, just to add two numbers. `Subtract` did the same.

**Fix:** handle `double` and `Complex` directly with a `typeof(T)` check, which the JIT resolves at compile time, and keep the delegate for other types. A custom `Addition` delegate for `double` or `Complex` would then be ignored. On .NET 10 the gain was within noise, but older runtimes are less good at optimizing delegates, so it is worth measuring there before deciding.

**Done:** `Add` and `Subtract` now handle `double` and `Complex` directly, but only if no custom delegate is set. Custom delegates therefore still work for all types, and checking for them costs almost nothing. The one difference is that `Addition` and `Subtraction` now stay `null` for `double` and `Complex`, while they used to contain the default after the first use.

These are the best times of three runs, for a transient simulation of an RC ladder with 1000 sections and of 50 chains of 4 inverters, and for an AC analysis of the same ladder:

| Circuit | Runtime | Load, before | Load, after | Total, before | Total, after |
|---|---|---|---|---|---|
| RC ladder, AC | .NET Framework 4.8 | 8.9 ms | 6.9 ms | 32.1 ms | 31.5 ms |
| RC ladder, AC | .NET 8 | 9.1 ms | 4.1 ms | 23.8 ms | 18.3 ms |
| RC ladder, AC | .NET 10 | 8.8 ms | 3.9 ms | 23.6 ms | 16.6 ms |
| RC ladder | .NET Framework 4.8 | 15.8 ms | 12.2 ms | 41.6 ms | 38.6 ms |
| RC ladder | .NET 8 | 7.1 ms | 7.4 ms | 22.2 ms | 22.7 ms |
| RC ladder | .NET 10 | 6.5 ms | 6.4 ms | 21.4 ms | 20.9 ms |
| Inverters | .NET Framework 4.8 | 60.0 ms | 55.7 ms | 88.8 ms | 86.6 ms |
| Inverters | .NET 8 | 30.7 ms | 29.7 ms | 48.6 ms | 47.5 ms |
| Inverters | .NET 10 | 27.5 ms | 26.9 ms | 45.4 ms | 44.9 ms |

Complex numbers gain the most. For transient simulations on .NET 8 and 10, the difference is within noise. The time points, voltages and AC results that were compared stayed exactly the same.

### 10. The level 2 mosfet allocates four arrays per load

[Biasing.cs:219](../SpiceSharp/Components/Semiconductors/Mosfets/Level2/Biasing.cs#L219) created `a4`, `b4`, `x4` and `poly4` at the start of each load. They are only used around line 600, inside the branch for `MaxDriftVelocity > 0`.

**Fix:** move them into that branch, or make them fields of the behavior.

**Done:** `x4` is now a field. The other three did not need to be arrays, because each value is only used in the same pass of the loop, so they are plain numbers now.

These are the best times for a transient simulation of 50 chains of 4 inverters with level 2 mosfets, on .NET 10 with the stack allocation of small objects turned off:

| `MaxDriftVelocity` | Time, before | Time, after | Allocated, before | Allocated, after |
|---|---|---|---|---|
| 0 | 141.9 ms | 128.0 ms | 147.3 MB | 40.2 MB |
| 5e4 | 175.3 ms | 160.8 ms | 162.2 MB | 43.8 MB |

The voltages and time points stayed exactly the same, and so did the currents and conductances in DC sweeps with several values of `MaxDriftVelocity`.

### 11. Linear circuits are solved twice per point

[Transient.cs:409](../SpiceSharp/Simulations/Implementations/Time/Transient.cs#L409) and [BiasingSimulation.cs:513](../SpiceSharp/Simulations/Base/Biasing/BiasingSimulation.cs#L513) never accept the first iteration. For a circuit without nonlinear devices, the second one loads, factors and solves the same matrix again. The RC ladder used 2016 iterations for 1009 time points.

This is how Spice works, so it is an opportunity and not a mistake. It could nearly halve the time for linear circuits. It needs a way for behaviors to say that they are linear, and custom behaviors that say nothing must count as nonlinear.

A smaller first step is to skip factoring when the matrix values did not change since the last iteration.

**Done:** [BiasingParameters](../SpiceSharp/Simulations/Base/Biasing/BiasingParameters.cs) has a new parameter `ForceLinear`, which is off by default. If it is on, the equations are factored and solved only once, and the solution is accepted without checking for convergence. The simulation does not check that the circuit really is linear, that is up to the user. Nodesets are ignored, because they are only released by iterating.

We first tried a property that lets behaviors say whether they are linear. It worked, but all behaviors needed it, including custom ones, while most circuits are nonlinear anyway.

The behaviors are still loaded a second time. This is needed because loading also calculates the charges and fluxes for the new solution, which the next time point uses. The gain is therefore smaller than the "nearly half" above.

These are median times for transient simulations on .NET 8 with the default solver. Runs with and without `ForceLinear` were alternated:

| Circuit | Iterations | Iterations, forced | Factor and solve | Factor and solve, forced | Total | Total, forced |
|---|---|---|---|---|---|---|
| RC ladder, 5 sections | 2106 | 1053 | 1.0 ms | 0.5 ms | 2.9 ms | 2.3 ms |
| RC ladder, 1000 sections | 474 | 237 | 23.9 ms | 12.7 ms | 81.7 ms | 70.3 ms |
| 25×25 RC grid | 472 | 236 | 65.4 ms | 32.9 ms | 108.6 ms | 73.3 ms |

The times for factoring and solving are those of the fastest run. The number of time points stayed the same, and the voltages only changed by rounding errors.

### 12. The sparse solver walks linked lists through interfaces

[SparseRealSolver.cs:198](../SpiceSharp/Algebra/Solve/LU/SparseSolver/SparseRealSolver.cs#L198) does the elimination by following linked elements through `ISparseMatrixElement<T>`, so each step is an interface call and a jump in memory. The forward and backward substitution and [SparseMatrix.Reset](../SpiceSharp/Algebra/Matrix/SparseMatrix/SparseMatrix.cs#L337) work the same way. The [Markowitz pivot search](../SpiceSharp/Algebra/Solve/LU/SparseSolver/Pivoting/MarkowitzQuickDiagonal.cs) also looks at all remaining diagonal elements for every pivot, so ordering grows with the square of the circuit size.

**Fix:** big circuits use KLU by default since finding 3, so this is probably not worth doing. Otherwise the elements could be copied to flat arrays after ordering, which is what the KLU solver does.

### 13. KLU checks its pattern at every factorization

[KluSolver.cs:188](../SpiceSharp/Algebra/Solve/LU/KluSolver/KluSolver.cs#L188) compares the row and column of each element with the stored pattern while it copies the values. That is two extra interface calls per element.

**Measured:** no gain. Without the check, factoring on the grid was slightly faster in one comparison (9.7 against 11.2 ms) and slightly slower in the next (11.9 against 11.1 ms). I would skip this one.

**Fix, if we ever want it:** the check protects against rows or columns that were swapped, so it cannot simply go. The matrix could keep a counter that goes up whenever its structure changes, and KLU would compare that one number.

### 14. Dense vectors are copied and cleared one element at a time

[DenseVector.cs:121](../SpiceSharp/Algebra/Vector/DenseVector/DenseVector.cs#L121) (`Reset`) and [line 140](../SpiceSharp/Algebra/Vector/DenseVector/DenseVector.cs#L140) (`CopyTo`) use loops, and `CopyTo` writes through the `IVector<T>` interface. The [indexer](../SpiceSharp/Algebra/Vector/DenseVector/DenseVector.cs#L36) checks the range itself, on top of the check that .NET already does.

**Fix:** use `Array.Clear`, and `Array.Copy` when the target is also a `DenseVector<T>`. The indexer can stay as it is.

### 15. Smaller costs while setting up

These happen once per run, so they only matter for big circuits or for many short simulations. None were measured separately.

- [ParameterSetCollection.cs:58](../SpiceSharp/Parameters/ParameterSetCollection.cs#L58): `ParameterSets` uses reflection each time it is read, which happens when parameters are set by name. The property lookup could be cached per type.
- [Component.cs:25](../SpiceSharp/Components/Component.cs#L25) and [Subcircuit.cs:32](../SpiceSharp/Components/Subcircuits/Subcircuit.cs#L32): `Nodes` created a new wrapper on each access. This is done, the wrapper is now kept.
- [Component.cs:57](../SpiceSharp/Components/Component.cs#L57) and [Subcircuit.cs:122](../SpiceSharp/Components/Subcircuits/Subcircuit.cs#L122): `Connect` formatted an error text for every node, even when nothing was wrong. This is done, the text is now only made if a node is `null`.
- [SubcircuitSolverState.cs:79](../SpiceSharp/Components/Subcircuits/Common/SubcircuitSolverState.cs#L79): the full node name is put together again for every lookup. This only happens while setting up. A cache was tried, but it did not reduce allocations and showed no clear gain in time, so this was left alone.
- [VoltageLoopRule.cs:67](../SpiceSharp/Validation/Components/VoltageLoopRule.cs#L67): merging two groups always moved the second one, even if it was the biggest. This is done, it now moves the smallest, like `FloatingNodeRule` already did.
- [VariableMap.cs:25](../SpiceSharp/Simulations/Variables/VariableMap.cs#L25): finding a variable by index searches the whole map. This is done, see 5.

## Found along the way

[VariableMap.cs:25](../SpiceSharp/Simulations/Variables/VariableMap.cs#L25) had a bug that was not a performance problem. When no variable had the given index, it returned `null` instead of throwing the exception that was intended. This was fixed together with finding 5. Adding two variables with the same index now also throws an exception, as the documentation already said.

## Looked at and left alone

I found nothing obvious in the KLU factorization itself, the waveforms, the delayed signals of the transmission line, the exports, the noise simulations or the breakpoints.
