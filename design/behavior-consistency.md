# Behavior consistency — plan

Status: all issues are implemented.

## 1. Goal

The behaviors of one component (biasing, frequency, time, noise, transient noise) should describe
the same device. This document lists where they do not, and how to fix each case.

**Constraint: DC model behavior does not change.** No fix here may alter an operating point or a
DC sweep.

## 2. Issues

| # | Issue | Affects | Decision needed |
|---|---|---|---|
| 1 | JFETs produce no noise | noise, transient noise | no |
| 2 | Switches produce no noise | noise, transient noise | no |
| 3 | AC ignores how the BJT base resistance varies with bias | AC, noise | yes |
| 4 | Reported transient currents differ per device | exported values only | yes |
| 5 | Only MOSFETs name their total noise properties | exported values only | no |

### Issue 1: JFETs produce no noise

The JFET has no `INoiseBehavior` and no `ITimeNoiseBehavior`. Its
[model](../SpiceSharp/Components/Semiconductors/Junction%20FETs/ModelParameters.cs) accepts `kf` and
`af`, but nothing uses them. With `kf` set and a 1 kΩ load, the output noise is that of the resistor
alone. There is no warning.

Fix: add `Noise` and `TimeNoise` behaviors with the sources ngspice uses:

| Source | Between | Density |
|---|---|---|
| `rd` thermal | drain, internal drain | conductance `DrainConductance * area * m` |
| `rs` thermal | source, internal source | conductance `SourceConductance * area * m` |
| `id` channel thermal | internal drain, internal source | conductance `2/3 * abs(gm)`, `gm` including `m` |
| `flicker` | internal drain, internal source | `m * kf * abs(id)^af / f`, `id` for one device |

The `nlev = 3` channel noise of ngspice is left out, since the model has no such parameter.

Tests: each density against its formula, `m = 2` against two devices in parallel, `Noise` against
`TimeNoise`, and the variance of a diode-connected device. The last two extend
[NoiseTransientDeviceTests.cs](../SpiceSharpTest/Simulations/NoiseTransientDeviceTests.cs).

### Issue 2: Switches produce no noise

A 1 kΩ switch in series with a 1 kΩ resistor gives 4.1e-18 V²/Hz at their shared node. Two resistors
give 8.3e-18 V²/Hz. ngspice gives both the voltage and the current switch thermal noise.

Fix: add `Noise` and `TimeNoise` behaviors for both switches, with thermal noise of the on or off
conductance, whichever applies.

- The switch has no temperature parameter, so use the temperature of the simulation.
- Transient noise freezes its currents before a timepoint is solved, but a switch can toggle while
  solving it. The noise current of the on state would then flow into the off resistance for one
  timestep. The switches therefore have a separate source for each state, and only inject the one of the
  state that is loaded.

Tests: on and off state against a resistor of the same value, for both switch types and both analyses.
For transient noise, also that the noise follows the state of a switch that toggles.

### Issue 3: AC ignores how the BJT base resistance varies with bias

When `rbm` is smaller than `rb`, the base conductance `gx` in
[Biasing.cs](../SpiceSharp/Components/Semiconductors/Bipolars/Biasing.cs) depends on the base charge,
or on the base current if `irb` is given. Its derivatives are not in the matrix, so the low-frequency
AC result is not the slope of the DC curve. Measured with `rb=1000 rbm=10`:

- transconductance is off by about 2%;
- output conductance is off by up to 14%;
- a constant `rb` gives no error.

Fix: compute the derivatives of `gx` to `vbe` and `vbc` and add them, times the voltage across the
base resistance, to the matrix in
[Frequency.cs](../SpiceSharp/Components/Semiconductors/Bipolars/Frequency.cs) only. The biasing matrix
stays as it is: a missing derivative there affects the path to convergence, not the solution. Leaving
it alone keeps DC results identical. The noise analysis follows, because it uses the AC matrix.

**Decision:** ngspice makes the same approximation, so this fix makes AC results differ from ngspice
for these models. Decided: fix it, as was done for the MOSFET conductances. This belongs in the release
notes.

Tests: AC at low frequency against the numerical DC slope, for `rb` with `rbm`, with `irb`, with
`xcjc`, and for a PNP.

### Issue 4: Reported transient currents differ per device

| Property | Included capacitive current |
|---|---|
| Diode `i` | yes |
| MOSFET `ibd`, `ibs` | yes |
| MOSFET `id` | no |
| BJT `ic`, `ib` | no |
| JFET `id`, `ig` | no |

The MOSFET therefore disagrees with itself: `id` is computed from the bulk-drain current before the
capacitive part is added to it. With the drain ramped at 1 V/ms and
`cbd` = 1 nF, MOS1 `id` reported 32.0 µA while 32.5 µA flowed into the drain. The simulation itself is
right; only the reported values differ.

**Decision:** pick one rule for all devices: include it everywhere, or exclude it everywhere. Decided:
include it everywhere, so a reported current is the current through the terminal.

- MOSFET `id` includes the bulk-drain and the gate-drain capacitance. ngspice only includes the
  bulk-drain part, which is not the complete current through the drain.
- BJT `ic` includes the base-collector and collector-substrate capacitances, `ib` the base-emitter and
  base-collector ones. Both include the part of the base-collector capacitance outside the base
  resistance (`xcjc`).
- BJT `p` follows from these currents. It now also includes the current into the substrate, so it is the
  power that is delivered through all terminals, including the power that charges the capacitances.
- JFET `id`, `ig` and `igd` include the gate-source and gate-drain capacitances where they apply.

Values change for existing users in transient analysis, so it belongs in the release notes. The
simulated voltages do not change: the convergence checks still use the same currents as before. The shot
and flicker noise in the `TimeNoise` behaviors keep using the conduction current, for which the MOSFETs
and the diode have a separate value. The diode used to subtract the capacitive part again, but used the
wrong timepoint for it, so its noise was wrong if the capacitive current changed.

Tests: the reported current against the current of the voltage source on that terminal during a ramp,
for every device, and in an operating point. The noise densities with and without capacitances, for the
same terminal voltages.

### Issue 5: Only MOSFETs name their total noise properties

The MOSFETs expose `noise`, `onoise` and `inoise`. Resistors, diodes and BJTs have the same properties
without a name, so exporting `noise` from them returns 0 instead of a value.

Fix: add the three names to the resistor, diode and BJT, and to the new behaviors of issues 1 and 2.

Tests: the named exports of all devices in a circuit add up to the total output noise density.

## 3. Order of work

One commit per step, each with its tests and a full run of the test suite.

1. Issue 5, so the new behaviors start from the complete pattern. Done; the behaviors of issues 1 and 2
   add the names themselves.
2. Issue 1. Done.
3. Issue 2. Done.
4. Issue 3. Done.
5. Issue 4. Done. Last, because it changes values users may already read.

## 4. What was checked

- The code of the biasing, frequency, time and noise behaviors was read side by side.
- For the diode, BJT, JFET and MOS1–3, 2,332 terminal pairs were compared numerically, each for AC
  conductance against the DC slope and AC capacitance against a transient ramp. Only issue 3 showed up.
- Not tested: the parallel and subcircuit wrappers. Sources, delays, transmission lines and RLC
  components were read but not measured.

## 5. Out of scope

These are DC behavior, or small errors left after the MOSFET conductance fixes:

- A level 2 device with `vmax` conducts when it should be off (66 µA at vgs = 0.55, vbs = -2, vds = 1).
- Level 2 `gds` is slightly off for `xj` in forward bias, for some `vmax` and `nfs` points, and at
  `vds = 0` with `nsub` but no `lambda`.
- Level 3 `gm` and `gmbs` in the `NgSpice` version are 0.1–0.5% off with `nsub`.
