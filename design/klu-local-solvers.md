# KLU as a local solver — design plan

Status: all steps are implemented. Subcircuits can use the KLU solvers for their local solver, and the
default ordering takes the pins into account. The [first timings](#first-timings) come from a
throwaway prototype without pins, and the [benchmark](#benchmark-results) was run before
[step 7](#step-7-pin-aware-ordering-optional), which has its own results.

## 1. Goal

Let a subcircuit with `localsolver` set use the KLU solver for its own matrix. The solver type
can be chosen for each subcircuit. If it isn't, the subcircuit follows the solver type that is
configured on the simulation.

A local solver eliminates only the internal nodes of the subcircuit and leaves the pins to the
parent. Before this plan, `KluSolver` could only factor the whole matrix: it threw on any nonzero
`Degeneracy` or `PivotSearchReduction`. [Biasing.cs](../SpiceSharp/Components/Subcircuits/Behaviors/Biasing.cs)
and [Frequency.cs](../SpiceSharp/Components/Subcircuits/Behaviors/Frequency.cs) therefore always
created a sparse solver, even if the simulation is set to `SolverTypes.Klu`.

### Main use case

Local solvers are mainly there for solving on multiple threads: a very big circuit is partitioned
into a few large subcircuits with as few pins between them as possible, and these run inside a
`Parallel` entity. Each partition then loads, factors and does its half of the solve on its own
thread. Choices in this plan favor that case: few large partitions, few pins, and many
factorizations of the same pattern.

Without KLU as a local solver, partitioning a circuit means giving up KLU for nearly all of the
work.

### In scope

- Partial factorization and partial solves in `KluRealSolver` and `KluComplexSolver`, including
  the transposed solves that noise analysis needs.
- A subcircuit parameter for choosing the solver type of its local solver, see
  [Choosing the solver](#choosing-the-solver).
- Recovering from a rejected pivot without loading the subcircuit again.
- Optionally, an ordering that takes the pin entries into account, see
  [step 7](#step-7-pin-aware-ordering-optional).

### Out of scope

- Choosing different solver types for the real and the complex solver of one subcircuit. The
  simulation has separate settings for these, so leaving the subcircuit parameter unset still
  allows it.
- Other solver settings per subcircuit, such as pivot thresholds or the KLU ordering.
- `PivotSearchReduction` larger than `Degeneracy`. Nothing in the library uses it.
- Changes to `LocalSolverState`. The existing solver contract should be enough.
- Partitioning a circuit automatically. The user decides on the subcircuits.

### Behavior change

Simulations that already combined `SolverTypes.Klu` with `localsolver` used to get a sparse
solver inside those subcircuits, without being told. They now switch to KLU, unless the
subcircuit asks for `SolverTypes.Sparse`.

## 2. Approach

[LocalSolverState.cs](../SpiceSharp/Components/Subcircuits/Common/LocalSolverState.cs) already
moves the pins to the back of the matrix, so the local system is

```
[ A  B ] [ x ]   [ f ]
[ C  D ] [ y ] = [ g ]
```

with `x` the internal unknowns and `y` the pins. The parent needs `S = D - C*inv(A)*B` for its
matrix and `g - C*inv(A)*f` for its right-hand side.

The existing left-looking factorization is continued across the pins:

- **Pin rows** take part in the elimination, but can never be chosen as a pivot.
- **Pin columns** are processed last. What remains in their pin rows is `S`.

With row scaling `R` and permutations `P` and `Q` such that `P*R*A*Q = L*U`, this gives:

| Quantity | Value | Where it ends up |
|---|---|---|
| `Lc` | `C*Q*inv(U)` | the pin rows of the L columns |
| `Ub` | `inv(L)*P*R*B` | the U part of the pin columns |
| `S` | `D - Lc*Ub` | the matrix elements of `D` |

### Block triangular form

`C` sits below every diagonal block, so the blocks can no longer be factored independently.
The analysis is still used for ordering `A`: the zero-free diagonal and the fill-reducing order
of each block are kept, but the result is then factored as a single block.

- Pivots still stay inside their original block. By the time a column is reached, every row of
  the earlier blocks already has a pivot, and the later blocks have no entries in it.
- The cost is some extra fill above the diagonal blocks.
- In return, the forward and backward halves of the solve separate cleanly. The KLU solver
  currently does the whole solve in `ForwardSubstitute`, but `LocalSolverState` needs the halves
  separately: `Apply()` runs the first, and `Update()` runs the second once the parent has
  solved the pins.

### Rejected alternative

Keep the independent blocks and compute `inv(A)*B` with one full solve per pin. It changes less
code, but it adds a solve per pin to every Newton iteration.

### Full systems

The path for `Degeneracy == 0` stays as it is, including the independent blocks.

### Rejected pivots

KLU's `Factor()` rejects a reused pivot that has become small compared to the rest of its column,
while the sparse solver only rejects a pivot of exactly zero. KLU will therefore fall back to
`OrderAndFactor()` more often. In a local solver, `Factor()` returning `false` makes the subcircuit
load all its devices again first. In the main use case every other thread waits for that.

The reload is not needed for KLU: the factors are stored separately, and `S` is only written once
all pivots have been accepted, so the loaded matrix is still intact. For partial systems,
`Factor()` therefore calls `OrderAndFactor()` itself if `Refactor()` rejects a pivot. It only
returns `false` if that fails too, or if there is no earlier factorization to reuse. The subcircuit
then loads again and reports a singular matrix as it does now.

Full systems keep returning `false`, so nothing changes for the simulations.

### Choosing the solver

[Parameters.cs](../SpiceSharp/Components/Subcircuits/Parameters.cs) of the subcircuit gets a
`LocalSolverType` property next to `LocalSolver`:

```csharp
[ParameterName("localsolver.type"), ParameterInfo("The kind of solver used by the local solver. Follows the simulation if not given.")]
public GivenParameter<SolverTypes> LocalSolverType { get; set; }
```

```csharp
var subckt = new Subcircuit("X1", definition, "in", "out")
    .SetParameter("localsolver", true)
    .SetParameter("localsolver.type", SolverTypes.Klu);
```

| `localsolver` | `localsolver.type` | Solver used by the subcircuit |
|---|---|---|
| `false` | anything | none, it loads the parent solver directly |
| `true` | not given | the type set on the simulation: `BiasingParameters.Solver` for the real solver, `FrequencyParameters.Solver` for the complex solver |
| `true` | given | the given type, for both the real and the complex solver |

- `localsolver` stays the only switch that enables a local solver. Giving a type without it has
  no effect.
- `GivenParameter<T>` is needed to tell "not given" apart from `SolverTypes.Sparse`, which is the
  default value of the enum. The source generator already lets such a parameter be set with a
  plain `SolverTypes` value.
- The pivot thresholds always come from the simulation.
- A nested subcircuit does not inherit the type from the subcircuit around it. If its own type is
  not given, it follows the simulation.
- The parent solver does not matter, so any combination of parent and local solver type is allowed.

### First timings

One iteration (writing the values, factoring and solving) for matrices from
`SpiceSharpTest/Algebra/Matrices`, each treated as one partition. "4 threads" means four of these
at the same time. The last column estimates solving all four with one KLU solver on one thread, as
four times the time for a single matrix.

| Matrix | Nodes | Sparse, 4 threads | KLU as planned, 4 threads | One KLU solver, 1 thread (estimate) |
|---|---|---|---|---|
| `circuit_2` | 4510 | 6.5 ms | 0.84 ms | 2.4 ms |
| `add32` | 4960 | 0.65 ms | 0.35 ms | 1.2 ms |
| `Hamrle2` | 5952 | 9.4 ms | 4.1 ms | 10 ms |
| `circuit_3` | 12127 | 45 ms | 2.8 ms | 7.9 ms |
| `memplus` | 17758 | 29 ms | 8.9 ms | 28 ms |

- Local KLU solvers were about 2 to 16 times faster than local sparse solvers.
- Four threads with local KLU solvers would be about 2.5 to 3.5 times faster than one KLU solver on
  one thread. With local sparse solvers, only `add32` clearly gains from the threads.
- Factoring as a single block gave up to 1.6 times the fill of independent blocks, with residuals
  of the same size.

These are best-case numbers. They leave out the pins, the parent solve, waiting for the slowest
partition and evaluating the devices. The values only changed by a common factor, so no pivots were
rejected.

## 3. Steps

### Step 1: Analysis

[KluSymbolic.cs](../SpiceSharp/Algebra/Solve/LU/KluSolver/KluSymbolic.cs) and
[KluSolver.cs](../SpiceSharp/Algebra/Solve/LU/KluSolver/KluSolver.cs)

- Add an `Analyze` overload that also takes the number of rows to eliminate. It cuts `A` out of
  the pattern, orders it, and leaves the pins in place at the end. The existing overload keeps
  its behavior.
- Before taking the pattern snapshot, create the elements of `D` that elimination can fill:
  those for which both the row of `C` and the column of `B` are not empty. This is the same rule
  that `LocalSolverState.LinkElement` uses. Creating them later would invalidate the snapshot.
- Analyze again if `Degeneracy` changed since the last analysis.
- Replace the check in `ThrowIfPartial()` so that it only throws if `PivotSearchReduction` is
  larger than `Degeneracy`, and update the `Algebra.KluPartialNotSupported` resource text.
- Reset `PivotSearchReduction` in `Clear()`, as `SparseLUSolver` does. `Degeneracy` is already
  reset there, so leaving it would make a reused solver throw.

### Step 2: Factoring

[KluRealSolver.cs](../SpiceSharp/Algebra/Solve/LU/KluSolver/KluRealSolver.cs), then the same in
[KluComplexSolver.cs](../SpiceSharp/Algebra/Solve/LU/KluSolver/KluComplexSolver.cs)

- Extend `FactorBlock`, `BuildRefactorPlan` and `Refactor` with the pin rows and columns.
- Write `S` into the matrix elements of `D`, but only after every pivot has been accepted. After a
  successful factorization the matrix has to be loaded again before it is factored again, as with
  the sparse solver. After a rejected pivot it is still intact.
- For partial systems, let `Factor()` continue with `OrderAndFactor()` if `Refactor()` rejects a
  pivot, see [Rejected pivots](#rejected-pivots).
- `OrderAndFactor` returns `Size - Degeneracy` on success.
- Pin rows are left out of the pivot threshold in **both** `FactorBlock` and `Refactor`. If only
  `Refactor` counted them, it could reject pivots that `OrderAndFactor` accepts, and every
  iteration would fall back to a full factorization.
- Pin rows are not scaled, and pin columns do not count towards the scale of a row. Otherwise
  `S` would come out scaled.
- Handle an empty `A`: a subcircuit without internal nodes is valid.

### Step 3: Solving

Both solvers. All of this only applies if `Degeneracy` is not zero.

| Method | Calculates |
|---|---|
| `ForwardSubstitute` | `z = inv(L)*P*R*f` |
| `ComputeDegenerateContribution` | the pin's row of `Lc*z` |
| `BackwardSubstitute` | `x = Q*inv(U)*(z - Ub*y)` |
| `ForwardSubstituteTransposed` | `z = inv(U')*Q'*f` |
| `ComputeDegenerateContributionTransposed` | the pin's row of `Ub'*z` |
| `BackwardSubstituteTransposed` | `x = R*P'*inv(L')*(z - Lc'*y)` |

The right-hand side of the pins is not included in the contributions, because
`LocalSolverState` adds it separately.

### Step 4: Subcircuits

- Add `LocalSolverType` to the subcircuit parameters. `Clone()` already copies it.
- Add a `CreateSolver(SolverTypes type)` overload to
  [BiasingParameters.cs](../SpiceSharp/Simulations/Base/Biasing/BiasingParameters.cs) and
  [FrequencyParameters.cs](../SpiceSharp/Simulations/Base/Frequency/FrequencyParameters.cs), which
  sets the pivot thresholds. The existing `CreateSolver()` calls it with `Solver`.
- Use these in the biasing and frequency behaviors, with the given type or else the one of the
  simulation.
- Keep the sparse complex solver if there are no frequency parameters, whatever type is given.
  This happens for a DC analysis with frequency behaviors, where the complex system is only a
  placeholder that is never solved.

### Step 5: Tests

The tests for steps 1 to 3 are done. They are in
[KluPartialSolverTests.cs](../SpiceSharpTest/Algebra/KluPartialSolverTests.cs) for both KLU solvers,
and [SparseSolverTests.cs](../SpiceSharpTest/Algebra/SparseSolverTests.cs) runs its partial tests on
the KLU solvers too. Random systems are compared against dense elimination instead of the sparse
solver.

The tests for step 4 are done as well.
[SubcircuitLocalSolverTests.cs](../SpiceSharpTest/Models/Subcircuits/SubcircuitLocalSolverTests.cs)
runs with both solver types, and
[SubcircuitLocalSolverTypeTests.cs](../SpiceSharpTest/Models/Subcircuits/SubcircuitLocalSolverTypeTests.cs)
tests choosing the type.

- Compare random systems with zero to several pins against a reference, real and complex:
  `S`, the contributions and solutions in both directions, refactoring with new values, a changed
  `Degeneracy`, reuse after `Clear()`, and the reported singular row.
- Check that refactoring succeeds when a pin row has much larger values than the pivots.
- Check that a partial `Factor()` with a degraded pivot succeeds without loading again and gives the
  same result as a new solver, that it still returns `false` for a singular matrix, and that a full
  system still returns `false` for a degraded pivot.
- Check that a subcircuit with a local KLU solver loads its devices only once when a pivot is
  rejected.
- Run
  [SubcircuitLocalSolverTests.cs](../SpiceSharpTest/Models/Subcircuits/SubcircuitLocalSolverTests.cs)
  with both solver types: OP, AC, transient, noise and nested subcircuits.
- Replace `When_PivotThresholds_Expect_UsedByLocalSolver`, which expected a sparse solver for both
  solver types, by `When_SolverType_Expect_UsedByLocalSolver`. It covers every combination of the
  simulation type and the subcircuit type (not given, sparse, KLU), checking the type and the
  thresholds of both local solvers.
- Compare results for a parent and a local solver of different types, in both directions, and for
  nested subcircuits that each choose a different type.
- Check that the type can be set by name, survives cloning, and does nothing without
  `localsolver`.
- Compare a circuit split into a few subcircuits inside a `Parallel` entity against the same circuit
  without local solvers, for OP, transient and AC, with work distributors for loading, updating and
  convergence. The parallel tests are in
  [SimpleParallelTests.cs](../SpiceSharpTest/Models/Parallel/SimpleParallelTests.cs).

### Step 6: Benchmark and documentation

- Main benchmark: a big circuit split into a few large subcircuits with few pins, run inside a
  `Parallel` entity with 1, 2, 4 and 8 threads. Compare local KLU solvers against local sparse
  solvers, and against the same circuit without partitions on one KLU solver. The last one is what
  partitioning has to beat.
- Vary the balance between the partitions, and report the number of rejected pivots.
- Add cases with different numbers of pins and with small subcircuits to
  [KluBenchmark.cs](../SpiceSharpTest/Algebra/KluBenchmark.cs), to find out where KLU stops paying
  off.
- Describe `localsolver` and `localsolver.type` in the local solver section of
  [parallel.md](../articles/structure/parallel.md), with advice on when to choose KLU based on the
  benchmark.
- Describe there how to set up partitions for multiple threads:
  - Few pins and partitions of similar size, because every iteration waits for the slowest one.
    Shared supplies count as pins.
  - Register work distributors for `IBiasingBehavior`, `IBiasingUpdateBehavior` and
    `IConvergenceBehavior`. With only the first one, the second half of the local solve and the
    convergence checks run one partition at a time. The convergence checks need a
    `TPLBooleanAndWorkDistributor`.
  - The same goes for `IFrequencyBehavior` and `IFrequencyUpdateBehavior` in a frequency analysis.

#### Benchmark results

The benchmarks are explicit tests, so they only run on demand. Use a release build and leave the
computer alone while they run:

```
dotnet test SpiceSharpTest -c Release --filter "Name=BenchmarkPartial"
dotnet test SpiceSharpTest -c Release --filter "FullyQualifiedName~LocalSolverBenchmark"
```

[LocalSolverBenchmark.cs](../SpiceSharpTest/Models/Parallel/LocalSolverBenchmark.cs) runs a transient
analysis with fixed timesteps on 12000 nodes, split into 8 partitions. The *inverters* are chains of
CMOS inverters along a supply and clock line, with 3 pins for each partition. The *meshes* are square
grids of resistors with capacitors and diodes, with 4 pins. The parent solver is a KLU solver. "2x"
and "4x" mean that one partition is that many times bigger than each of the others.

The time for one iteration in ms, on a laptop with an Intel Core Ultra 5 125H:

| Circuit | One KLU solver | Local KLU, 1 / 2 / 4 / 8 threads | Local sparse, 1 / 2 / 4 / 8 threads |
|---|---|---|---|
| Inverters, equal | 12.0 | 11.3 / 6.5 / 3.6 / 3.6 | 12.9 / 6.8 / 4.0 / 3.8 |
| Inverters, 2x | 12.9 | 14.1 / 8.4 / 5.6 / 4.6 | 16.1 / 8.5 / 5.3 / 4.6 |
| Inverters, 4x | 12.5 | 12.0 / 6.5 / 5.0 / 5.1 | 13.4 / 7.5 / 5.9 / 5.7 |
| Meshes, equal | 15.9 | 14.5 / 7.4 / 4.1 / 3.5 | 63 / 49 / 31 / 28 |
| Meshes, 2x | 18.6 | 23.2 / 11.8 / 7.6 / 7.3 | 101 / 56 / 39 / 51 |
| Meshes, 4x | 18.8 | 19.0 / 11.0 / 10.5 / 9.2 | 163 / 142 / 150 / 167 |

- These are the best of 3 rounds. The worst round was usually within 20% for the inverters, but often 2
  times slower for the meshes, because the computer was also used for other things. Only the big
  differences mean something.
- Local KLU solvers on 8 threads were 2.5 to 3.4 times faster than one KLU solver for the inverters, and
  2 to 4.6 times faster for the meshes.
- Local sparse solvers are about as fast as local KLU solvers for the inverters, where evaluating the
  transistors takes most of the time. For the meshes they are 4 to 18 times slower, and even 8
  threads don't beat one KLU solver.
- Balance matters more than the number of threads. With one partition of 4x, there is little to gain
  from more than 2 to 4 threads.
- Loading the devices on 8 threads for one KLU solver gave at most a factor 1.2.
- No pivots were rejected by any solver, in any of these circuits.

`BenchmarkPartial` in [KluBenchmark.cs](../SpiceSharpTest/Algebra/KluBenchmark.cs) only looks at the local
solver. The pins are spread out over the matrix. This is how many times faster KLU was than the sparse
solver before step 7:

| Matrix | 2 pins | 4 | 8 | 16 | 32 | 64 | 128 |
|---|---|---|---|---|---|---|---|
| Ladder of 1 to 50 nodes | 0.6 - 0.7 | 0.6 - 0.7 | | | | | |
| Ladder of 200 nodes | 0.8 | 0.8 | | | | | |
| Ladder of 2000 nodes | 2.8 | 1.0 | 0.7 | 0.3 | 0.1 | 0.04 | 0.04 |
| Mesh of 5x5 | 1.0 | 1.0 | | | | | |
| Mesh of 10x10 | 1.9 | 1.6 | | | | | |
| Mesh of 20x20 | 7.1 | 6.4 | 7.0 | 6.6 | 5.7 | 5.0 | 5.4 |
| Mesh of 50x50 | 9.2 | 10 | 8.6 | 9.2 | 9.1 | 9.3 | 11 |

- KLU stops paying off for small subcircuits: below about 25 nodes for meshes, and a few hundred nodes
  for ladders.
- The number of pins doesn't matter for meshes. For the ladder of 2000 nodes, KLU goes from 0.10 ms
  with 2 pins to 15 ms with 128 pins, while the sparse solver only needs 0.56 ms. The sparse solver
  counts the pin entries when it picks a pivot, so a much better order exists. This is what step 7 is for,
  see its [results](#results-of-counting-the-pins).

#### Problems found by the benchmark

Both of these already existed before this plan. The first one is fixed, the second one is not.

- **Internal nodes that did not converge were accepted (fixed).** `BiasingSimulation.IsConvergent()`
  ignores it if a behavior is not convergent, like Spice 3f5 does for devices. A subcircuit with a local
  solver used the same method to report that its internal nodes did not converge, so that was ignored
  too. The inverters took less than half the iterations with local solvers because of this. The internal
  nodes are now tested by `INodeConvergenceBehavior`, which counts like the nodes of the simulation
  itself. The comparison above was measured before this was fixed, but it uses the time for each
  iteration, so that it is not affected by the number of iterations.
- **Setting up a big circuit was slow (fixed).** The time to create the behaviors grew quadratically with
  the size of the solver, for two reasons. `SparseVector` searched from its first element for every element
  that was requested; it now also stores its elements by index. `SparseMatrix` stepped through the complete
  row, which is long for a node that is connected to a large part of the circuit, like a supply; rows and
  columns of more than 128 elements now have a sorted index (`SparseMatrix<T>.ElementIndex`). Shorter ones
  don't, because the index then costs the sparse solver more time while reordering than it saves. The second
  reason was the worst: 20000 inverters with a common supply and input took about 2 minutes to create, and
  now take a few seconds.

### Step 7: Pin-aware ordering (optional)

Before this step, the fill-reducing ordering only looked at `A`. The sparse solver also counts the
pin entries when it picks a pivot, so KLU could create more fill in the pin rows and columns. This
step only affects speed, not results.

It was optional, because it does little for the main use case: with 2 to 4 pins, the comparison
below shows a gain of 0 to 4%. The [benchmark](#benchmark-results) showed that it does matter for long
chains with about 8 pins or more, which the comparison below doesn't include.

[ApproximateMinimumDegree.cs](../SpiceSharp/Algebra/Solve/LU/KluSolver/Ordering/ApproximateMinimumDegree.cs)
has an overload that also takes the number of pins, which are the last nodes of the pattern. The
pins count as connections, but are never eliminated:

- Pins never enter the degree lists that pivots are picked from.
- Pins are never eliminated together with a pivot, even if nothing outside the clique is left.
- Pins are never merged with an internal node, even if their neighborhoods are identical.
- Elimination stops once all internal nodes are done, and the pins keep their place at the end.
- Pins with more than `max(16, 10*sqrt(n))` connections, with `n` the number of internal nodes, are
  ignored. This is the limit that Amestoy, Davis and Duff use for nearly dense rows. These pins, like
  supplies, make little difference between one node and the next, but going through their long lists
  made the time to order grow quadratically: 1.5 to 2.4 s for 20000 nodes with 3 supplies, instead of
  8 to 26 ms.
- Internal nodes over that limit are left out as well, and are placed last, just before the pins. This
  also applies to full systems, which had the same problem. The factors of the real matrices in
  `SpiceSharpTest/Algebra/Matrices` kept the same size. For chains and meshes of 10000 nodes with 1, 3
  or 10 supplies, they were between 8% smaller and 12% bigger.

[KluSymbolic.cs](../SpiceSharp/Algebra/Solve/LU/KluSolver/KluSymbolic.cs) then orders each block
with the pins added to it, including their entries in `B` and `C`. Blocks of one or two nodes are
still skipped. Full systems have no pins.

`ColumnApproximateMinimumDegree` stays as it is. It relies on any row being usable as a pivot,
which does not hold for pin rows, and it is not the default.

Tests, in [KluOrderingTests.cs](../SpiceSharpTest/Algebra/KluOrderingTests.cs):

- Random patterns give a valid permutation with the pins last, including pins without connections,
  pins connected to every node, and a pattern with only pins.
- Without pins, the overload gives the same permutation as the existing one.
- A mesh with many pins along one edge gives less fill than when the pins are ignored.
- A long chain with many pins gives little fill, whether the pins are connected through their rows,
  their columns or both.
- A pin that is connected to every node doesn't make the order worse.
- Internal nodes that are connected to every node are placed just before the pins, and a completely full
  pattern keeps its order.

#### Results of counting the pins

`BenchmarkPartial` for the ladder of 2000 nodes, on the same laptop. The time for one iteration of the
KLU solver in ms, and how many times faster that is than the sparse solver. The two numbers for "after"
are from two runs, which shows how noisy these are:

| Pins | 2 | 4 | 8 | 16 | 32 | 64 | 128 |
|---|---|---|---|---|---|---|---|
| Time before | 0.20 | 0.27 | 0.40 | 0.79 | 2.3 | 8.0 | 27 |
| Time after | 0.21, 0.16 | 0.21, 0.37 | 0.19, 0.14 | 0.17, 0.17 | 0.21, 0.25 | 0.30, 0.22 | 1.0, 0.44 |
| Speedup before | 2.9 | 1.1 | 0.8 | 0.4 | 0.1 | 0.05 | 0.04 |
| Speedup after | 3.0, 2.0 | 1.5, 0.6 | 1.7, 1.8 | 1.8, 1.3 | 1.3, 1.1 | 1.5, 2.4 | 2.1, 3.2 |

- KLU is no longer slower than the sparse solver for long chains with many pins.
- For the meshes the differences are within the noise. KLU is still 5 to 18 times faster than the sparse
  solver for 400 nodes and more.
- Small subcircuits didn't change: the sparse solver is still faster there.

#### Comparison before implementing it

A small symbolic comparison gave the following change from counting the pins:

| Pattern | Factor entries | Factor operations |
|---|---|---|
| Ladder of 200 nodes, 2 pins | 0% | 0% |
| 300 transistor-like cells, input and output | -1% | -2% |
| 300 transistor-like cells, input, output and supplies | -1% | -1% |
| Mesh of 20x20, 4 pins | -2% | -4% |
| Random, 300 nodes, 4 pins | -1% | -3% |
| Random, 300 nodes, 20 pins | -4% | -8% |
| Mesh of 20x20, 20 pins spread out | -5% | -13% |
| Mesh of 20x20, 20 pins along one edge | -9% | -27% |

These numbers are only indicative. They come from exact minimum degree on made-up symmetric
patterns, without block triangular form or numerical pivoting, and they count operations rather
than time.

### Order of work

Steps 1 to 3 can land together, followed by step 4, each with its own tests from step 5. Step 6
decided that step 7 was worth doing for long chains with many pins, and it lands separately.

## 4. Risks

- **Speed depends on the circuit.** If evaluating the devices takes most of the time, that already runs
  in parallel and KLU adds little, as for the inverters in the [benchmark](#benchmark-results).
- **Small subcircuits.** KLU does not beat the sparse solver for small subcircuits. `localsolver.type`
  allows going back to the sparse solver for those.
- **Unbalanced partitions.** One slow partition holds up all threads. KLU does not change that.
- **Extra fill.** Subcircuits that split up into many blocks lose part of the advantage of the
  block triangular form. `ColumnApproximateMinimumDegree` and `Natural` still ignore the pins, which
  adds fill in the pin rows and columns.
- **Slower analysis.** Nodes and pins with many connections make the ordering slower, which is why step 7
  leaves out those with the most connections. Many supplies that each stay just below the limit still
  take longer.
- **Duplicated code.** The real and complex solvers are near-identical copies, so every change has
  to be made twice. The tests should cover both equally.

## 5. Licensing

SuiteSparse KLU and BTF are LGPL and Spice# is MIT, so the solver is written from the published
algorithms. The pin handling follows from the left-looking factorization that is already in
place, and nothing should be taken from the SuiteSparse sources.
