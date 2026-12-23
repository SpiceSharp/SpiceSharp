# Code review findings

Review of `development` at `da305f2b`, 2026-12-21. No source code was changed.

The existing test suite passes (485 of 485), so none of these is caught by a current test.

**How to read this**

- **Confirmed**: I reproduced it with a small program against the unmodified library. The numbers quoted are from those runs.
- **By reading**: I only inspected the code. Treat these as suspects.
- Suggested fixes are untested.
- "Spice" means Spice 3f5 / ngspice behaviour from memory; I did not run either for comparison.

**Where I would start**

1. Transient charge handling in the MOSFETs and JFET (A1 to A5): large spurious currents and wrong drain current.
2. `MOS3` temperature handling (A6, A7) and JFET `tnom` (A8).
3. Noise results: local solvers (D1), BJT multiplier (A11), MOS2 flicker (A12).
4. Simulations that cannot be run again after an exception or an early `break` (C1).
5. Validation helpers that give the opposite or a missing answer (E1, E2).

---

## A. Semiconductors

### High

**A1. MOSFET bulk charges are not initialised (all levels).** [Common/Time.cs:100](SpiceSharp/Components/Semiconductors/Mosfets/Common/Time.cs#L100)
`InitializeStates` sets the gate charges but not `_qbd` and `_qbs`, so the first timestep sees the full charge appear at once.
Confirmed: a transistor with constant bias and `cbd = cbs = 1 pF` draws a spike of -1.16 A from the drain supply at t = 4 ps; the DC current is -0.5 mA.
Fix: set `_qbd.Value` and `_qbs.Value` after `_charges.Calculate`.

**A2. MOSFET bulk-drain capacitor current is counted twice (all levels).** [Common/Time.cs:149](SpiceSharp/Components/Semiconductors/Mosfets/Common/Time.cs#L149)
`c.Ds.C -= _qbd.Derivative` puts the capacitor current into the drain-source source, while `c.Bd.C` already stamps it. Spice only adjusts the reported drain current.
Confirmed: with C·dV/dt = 0.2 mA on the drain of a device that is off, the drain draws 0.4 mA and 0.2 mA flows out of the source, which should be 0.
Fix: remove the line, or apply it to the reported current only.

**A3. MOSFET gate-bulk charge never changes (all levels).** [Common/Time.cs:175](SpiceSharp/Components/Semiconductors/Mosfets/Common/Time.cs#L175)
The charge update uses `(vgb1 - vgb1)`, which is always 0. It should be `(vgb - vgb1)`.
Confirmed: ramping the gate in accumulation gives 0 A; Cox·W·L·dV/dt is 3.45 µA.

**A4. JFET starts a transient with the wrong gate-drain voltage.** [Junction FETs/Time.cs:71](SpiceSharp/Components/Semiconductors/Junction%20FETs/Time.cs#L71)
`vds` is computed as `-Vgd - Vgs`; it should be `Vgs - Vgd`.
Confirmed: with constant bias and 1 pF capacitances, the drain supply sees 0.176 A at t = 4 ps; the DC current is -1 mA.

**A5. JFET parallel multiplier is applied twice to the charge currents.** [Junction FETs/Time.cs:100](SpiceSharp/Components/Semiconductors/Junction%20FETs/Time.cs#L100)
The conductances are multiplied by `m`, and then the right-hand side that uses them is multiplied by `m` again. The terms no longer cancel.
Confirmed: gate current during a ramp is -0.113 A for `m=2` and -0.226 mA for two devices in parallel.

**A6. MOS3 default `tnom` follows the simulation temperature.** [Level3/ModelTemperature.cs:56](SpiceSharp/Components/Semiconductors/Mosfets/Level3/ModelTemperature.cs#L56)
It uses `_temperature.Temperature` where levels 1 and 2 use the nominal temperature. It is also stored as given.
Confirmed: without an explicit `tnom`, a MOS3 carries exactly the same current at 300 K and 400 K (0.5 mA). Levels 1 and 2 drop to 0.382 mA.
Fix: `new GivenParameter<double>(_temperature.NominalTemperature, false)`.

**A7. MOS3 instance temperature sticks after the first run.** [Level3/Temperature.cs:86](SpiceSharp/Components/Semiconductors/Mosfets/Level3/Temperature.cs#L86)
The assignment goes through the implicit conversion, which marks the parameter as given. Later temperature changes are ignored.
Confirmed: running the same circuit at 300 K and then 400 K gives 0.5 mA twice; a fresh circuit at 400 K gives 0.382 mA. Levels 1 and 2 are correct.

**A8. JFET `tnom` test is inverted.** [Junction FETs/ModelTemperature.cs:99](SpiceSharp/Components/Semiconductors/Junction%20FETs/ModelTemperature.cs#L99)
`if (NominalTemperature.Given)` should be `if (!...Given)`.
Confirmed: `tnom = 50 °C` is reset to 27 °C by the simulation, and a simulation-wide nominal temperature of 350 K never reaches the model.

**A9. Mutual inductance is missing from the initial flux.** [Mutual Inductances/Time.cs:71](SpiceSharp/Components/RLC/Mutual%20Inductances/Time.cs#L71)
`InitializeStates` is empty, so the initial inductor flux leaves out M·I of the other inductor.
Confirmed: two coupled inductors (k = 0.9) with constant 1 mA currents show 0.47 V across L1, and its current dips to 0.53 mA. Both should stay constant.

**A10. MOS2 bulk capacitances are not temperature-corrected properly.** [Level2/Temperature.cs:166](SpiceSharp/Components/Semiconductors/Mosfets/Level2/Temperature.cs#L166)
`Cbd` and `Cbs` are multiplied by `capfact`, but `TempCbd` and `TempCbs` should be, as in level 1.
Confirmed: at 127 °C the same model gives 0.418 pF for level 2 and 0.469 pF for level 1.

**A11. BJT noise ignores the parallel multiplier.** [Bipolars/Noise.cs:129](SpiceSharp/Components/Semiconductors/Bipolars/Noise.cs#L129), [Bipolars/TimeNoise.cs:117](SpiceSharp/Components/Semiconductors/Bipolars/TimeNoise.cs#L117)
Confirmed (AC noise): output noise is 3.48e-17 for `m=4` and 8.93e-17 for four devices in parallel. The transient-noise version is by reading.

**A12. MOS2 flicker noise is divided by the multiplier once too often.** [Level2/Noise.cs:91](SpiceSharp/Components/Semiconductors/Mosfets/Level2/Noise.cs#L91), [Level2/TimeNoise.cs:91](SpiceSharp/Components/Semiconductors/Mosfets/Level2/TimeNoise.cs#L91)
Confirmed (AC noise): `m=2` gives half the noise of two devices in parallel. Levels 1 and 3 match.

**A13. Cloning MOSFET model parameters overflows the stack.** [Common/ModelParameters.cs:346](SpiceSharp/Components/Semiconductors/Mosfets/Common/ModelParameters.cs#L346)
`Clone()` calls itself.
Confirmed for levels 1, 2 and 3 (the process dies). Level 1 has a correct explicit interface version, but calling `Clone()` on the class still recurses.
Fix: `(ModelParameters)MemberwiseClone()`.

**A14. BJT with `uic` uses the collector for the initial Vbe.** [Bipolars/Time.cs:151](SpiceSharp/Components/Semiconductors/Bipolars/Time.cs#L151)
The fallback subtracts the collector prime node; it should be the emitter prime node.
Confirmed: with `uic` and node initial conditions, the first step has a base current of -10.5 A. With an explicit `icvbe` it is -12 nA.

**A15. Setting the BJT excess phase (`ptf`) breaks the transient.** [Bipolars/Time.cs:167](SpiceSharp/Components/Semiconductors/Bipolars/Time.cs#L167), [Bipolars/Time.cs:249](SpiceSharp/Components/Semiconductors/Bipolars/Time.cs#L249)
The states are initialised with `CapCurrentBe / BaseCharge` instead of `CurrentBe / BaseCharge`, and `ExcessPhaseCalculation` has no guard for the DC pass, which allows 0/0.
Confirmed: `tf=1e-10, ptf=30` with constant bias fails with a "not a number" exception. I did not isolate which of the two causes it.

### Medium

**A16. MOSFET model `w` and `l` are ignored.** [Common/ModelParameters.cs:18](SpiceSharp/Components/Semiconductors/Mosfets/Common/ModelParameters.cs#L18)
Confirmed: a model with `w=50u l=1u` and an instance without sizes gives 50 µA, which is W/L = 1, for all levels.

**A17. MOSFET with `rd=0` or `rs=0` and `rsh` set does not conduct.** [Common/MosfetVariables.cs:57](SpiceSharp/Components/Semiconductors/Mosfets/Common/MosfetVariables.cs#L57)
A private node is created without a resistor to it.
Confirmed: drain current is 0 for all levels.

**A18. MOS1 with `nrd=0` and `rsh` set gives NaN.** [Level1/Temperature.cs:227](SpiceSharp/Components/Semiconductors/Mosfets/Level1/Temperature.cs#L227)
There is no check for zero squares, so the conductance is infinite. The same pattern is in [Common/TemperatureProperties.cs:108](SpiceSharp/Components/Semiconductors/Mosfets/Common/TemperatureProperties.cs#L108).
Confirmed for level 1; levels 2 and 3 run.

**A19. MOS2 threshold depends on the multiplier.** [Level2/Biasing.cs:377](SpiceSharp/Components/Semiconductors/Mosfets/Level2/Biasing.cs#L377)
The narrow-width factor divides by an oxide capacitance that already contains `m`.
Confirmed with `delta=3, W=2u`: 0.614 mA for `m=4` and 0.548 mA for four in parallel.

**A20. Initial conditions of P-type devices use the wrong sign.** [Common/Time.cs:102](SpiceSharp/Components/Semiconductors/Mosfets/Common/Time.cs#L102), [Bipolars/Time.cs:149](SpiceSharp/Components/Semiconductors/Bipolars/Time.cs#L149), [Junction FETs/Time.cs:69](SpiceSharp/Components/Semiconductors/Junction%20FETs/Time.cs#L69)
The raw values are used, while the DC initialisation multiplies them by the device type.
Confirmed for a PMOS: the natural `icvgs=-2` causes a 63 mA gate spike and `icvgs=+2` does not. BJT and JFET are by reading.

**A21. BJT `p` ignores polarity and multiplier.** [Bipolars/Biasing.cs:117](SpiceSharp/Components/Semiconductors/Bipolars/Biasing.cs#L117)
Confirmed: an NPN reports +0.171 mW, the mirrored PNP reports -0.171 mW, and `m=2` does not change the value.

**A22. Diode AC power is low by the series multiplier.** [Diodes/Frequency.cs:30](SpiceSharp/Components/Semiconductors/Diodes/Frequency.cs#L30)
Confirmed: `n=2` reports 0.0549 W where V·I is 0.1097 W.

**A23. Diode breakdown is fitted without the emission coefficient.** [Diodes/Temperature.cs:192](SpiceSharp/Components/Semiconductors/Diodes/Temperature.cs#L192), [Diodes/Biasing.cs:133](SpiceSharp/Components/Semiconductors/Diodes/Biasing.cs#L133)
The fit uses Vt and the evaluation uses N·Vt.
Confirmed: at `V = BV` the current is `IBV` (1 mA) for `n=1` but 3.2 nA for `n=2`. Spice 3f5 may do the same, so this may be deliberate.

**A24. Diode junction charge is discontinuous away from `tnom`.** [Diodes/Dynamic.cs:60](SpiceSharp/Components/Semiconductors/Diodes/Dynamic.cs#L60)
The nominal junction potential is used where the temperature-adjusted one belongs. Spice legacy. By reading.

**A25. BJT `Geqcb` can keep an old value.** [Bipolars/Dynamic.cs:137](SpiceSharp/Components/Semiconductors/Bipolars/Dynamic.cs#L137)
It is not cleared when `tf == 0` or `vbe <= 0`. By reading.

**A26. MOS1 and MOS2 handle the `off` flag differently from MOS3.** [Level1/Biasing.cs:274](SpiceSharp/Components/Semiconductors/Mosfets/Level1/Biasing.cs#L274), [Level2/Biasing.cs:842](SpiceSharp/Components/Semiconductors/Mosfets/Level2/Biasing.cs#L842), [Level3/Biasing.cs:707](SpiceSharp/Components/Semiconductors/Mosfets/Level3/Biasing.cs#L707)
Levels 1 and 2 test `!Off && Mode != Fix`; level 3 tests `!Off || Mode != Fix`, which matches Spice. By reading.

**A27. MOS2 and MOS3 lack a `!UseDc` check that MOS1 has.** [Level2/Biasing.cs:908](SpiceSharp/Components/Semiconductors/Mosfets/Level2/Biasing.cs#L908), [Level3/Biasing.cs:774](SpiceSharp/Components/Semiconductors/Mosfets/Level3/Biasing.cs#L774)
By reading.

**A28. MOS3 adds Gmin twice in the ngspice-style branch.** [Level3/Biasing.cs:721](SpiceSharp/Components/Semiconductors/Mosfets/Level3/Biasing.cs#L721)
By reading.

**A29. `MosfetVariables.Equals` returns true for null and other types.** [Common/MosfetVariables.cs:138](SpiceSharp/Components/Semiconductors/Mosfets/Common/MosfetVariables.cs#L138)
By reading.

**A30. Inductor AC power has no conjugate.** [Inductors/Frequency.cs:37](SpiceSharp/Components/RLC/Inductors/Frequency.cs#L37)
Confirmed: an ideal inductor in series with a resistor reports a real power of -0.048 W, which should be 0. Capacitor and inductor also use the opposite sign convention from the resistor in the time domain ([Capacitors/Time.cs:33](SpiceSharp/Components/RLC/Capacitors/Time.cs#L33), [Inductors/Biasing.cs:38](SpiceSharp/Components/RLC/Inductors/Biasing.cs#L38); by reading).

**A31. MOSFET gate capacitances are not initialised (all levels).** [Common/Time.cs:100](SpiceSharp/Components/Semiconductors/Mosfets/Common/Time.cs#L100)
`InitializeStates` sets the gate charges and voltages but not `_cgs`, `_cgd` and `_cgb`. Each timestep adds half of the Meyer capacitance at the present point to half at the previous point, and at the first timestep that previous half is still 0. The first timestep then uses only about half of the Meyer capacitance, which matters if the gate voltage is already changing at t = 0.
By reading. Found while fixing A3, after the original review.
Fix: set `_cgs.Value`, `_cgd.Value` and `_cgb.Value` after `_charges.Calculate`.

**A32. JFET with `rd` or `rs` does not conduct.** [Junction FETs/ModelParameters.cs:230](SpiceSharp/Components/Semiconductors/Junction%20FETs/ModelParameters.cs#L230)
`CalculateDefaults` calculates the drain and source conductances, but nothing in the library calls it, so they stay 0. The internal nodes are still created, and are left without a connection to the drain and source.
Confirmed: with `beta=1e-3, vto=-2`, Vgs = 0 and Vds = 5 V, the drain current is 4 mA without series resistances and 0 with `rd=10 rs=10`. Found while fixing A21, after the original review.
Fix: calculate the conductances in the temperature behavior of the model, so that they also follow changes between runs.

### Low (by reading unless noted)

- [Common/Time.cs:118](SpiceSharp/Components/Semiconductors/Mosfets/Common/Time.cs#L118): initial `capgd` uses `Cgs` instead of `Cgd`. Clearly a typo, but I saw no effect on the current in a test, because later updates are incremental.
- [Junction FETs/Biasing.cs:120](SpiceSharp/Components/Semiconductors/Junction%20FETs/Biasing.cs#L120): `ParameterName("Conductance G-S")` should be `ParameterInfo`.
- The JFET has no `IConvergenceBehavior`.
- [Bipolars/Temperature.cs:206](SpiceSharp/Components/Semiconductors/Bipolars/Temperature.cs#L206): legacy mix of nominal and temperature-adjusted values, also at lines 213 and 224.
- [Bipolars/Noise.cs:56](SpiceSharp/Components/Semiconductors/Bipolars/Noise.cs#L56): `ThermalEmitterResistor` has no `[ParameterName("re")]`.
- Exported MOS `cgs`, `cgd` and `cgb` are half of the Meyer capacitance.
- [Level2/Biasing.cs:490](SpiceSharp/Components/Semiconductors/Mosfets/Level2/Biasing.cs#L490): the nominal surface mobility is used, also at line 497.
- MOS3 noise and overlap capacitances do not use the effective width.
- Unit labels: the inductor `ic` says V, `cjsw` says F/m^2.
- An unset resistor value silently becomes a very small resistance.

---

## B. Sources, waveforms, switches and delays

### High

**B1. AC power of a voltage switch overflows the stack.** [Switches/Frequency.cs:43](SpiceSharp/Components/Switches/Frequency.cs#L43)
`ComplexPower` calls itself; it should start from `ComplexVoltage`.
Confirmed: exporting `p` in an AC analysis kills the process.

**B2. AC power of a voltage source uses the DC voltage.** [VSRC/Frequency.cs:37](SpiceSharp/Components/Voltagesources/VSRC/Frequency.cs#L37)
Confirmed: with DC = 2 V and AC = 1 V, the reported power is twice -V·conj(I).

**B3. Transmission line port 2 power is a copy of port 1.** [LoslessTransmissionLines/Biasing.cs:128](SpiceSharp/Components/Distributed/LoslessTransmissionLines/Biasing.cs#L128), [LoslessTransmissionLines/Frequency.cs:99](SpiceSharp/Components/Distributed/LoslessTransmissionLines/Frequency.cs#L99), [LoslessTransmissionLines/Frequency.cs:108](SpiceSharp/Components/Distributed/LoslessTransmissionLines/Frequency.cs#L108)
Confirmed at DC: `p1` and `p2` are both -4.44 mW, while power goes in at one port and out at the other. The AC versions also use real voltage and current; that part is by reading.

**B4. Delays shorter than the timestep give wrong results.** [Distributed/DelayedSignal.cs:86](SpiceSharp/Components/Distributed/DelayedSignal.cs#L86)
Interpolation then involves the point that is being solved. In the cubic branch the check is `_reference == _probed` where it should be `_reference.Newer == _probed`, so `InputDerivative` stays 0. The probed point's old values are also included in the sum.
Confirmed: for a 1 V, 20 MHz sine, a delay of 0.3 ns with a maximum step of 1 ns is wrong by up to 0.70 V. With a step of 0.1 ns the error is below 1 µV.

**B5. A PWL source extrapolates on a second run.** [Pwl/Pwl.Instance.cs:92](SpiceSharp/Components/Waveforms/Pwl/Pwl.Instance.cs#L92)
`while (_index > 1 && ...)` cannot return to index 0.
Confirmed: with points (5 ns, 1 V) and (10 ns, 3 V), the value at t = 0 is 1 V on `Run` and -1 V on `Rerun`.

### Medium

**B6. AM and SFFM vector parameters.** [Am/AM.cs:65](SpiceSharp/Components/Waveforms/Am/AM.cs#L65), [Sffm/SFFM.cs:68](SpiceSharp/Components/Waveforms/Sffm/SFFM.cs#L68)
The AM vector parameter is named `sffm`. AM accepts at most 6 values although it handles 7; SFFM accepts at most 5 although it handles 7.
Confirmed: `am` is not found, and longer vectors are refused.

**B7. A pulse with the default width skips the breakpoint at its delay.** [Pulse/Pulse.Instance.cs:109](SpiceSharp/Components/Waveforms/Pulse/Pulse.Instance.cs#L109)
The tolerance is `1e-7 * pulse width`, which is infinite by default.
Confirmed: with `td = 1 µs`, no timepoint lands at `td`. The simulation goes from 0.9024 µs to 1.001 µs, after the edge.

**B8. A sine with a phase jumps at its delay.** [Sine/Sine.Instance.cs:52](SpiceSharp/Components/Waveforms/Sine/Sine.Instance.cs#L52)
Before `td` the phase is ignored; ngspice and PSpice hold `VO + VA·sin(phase)`.
Confirmed: with 90° phase the output is 0 V until `td` and then 1 V. Possibly deliberate.

**B9. Current sources ignore the waveform in DC, voltage sources do not.** [ISRC/Biasing.cs:75](SpiceSharp/Components/Currentsources/ISRC/Biasing.cs#L75), [VSRC/Biasing.cs:71](SpiceSharp/Components/Voltagesources/VSRC/Biasing.cs#L71)
Without a DC value, both warn that the waveform value is used, but only the voltage source does it.
Confirmed: a sine with offset 2 gives 2 V for the voltage source and 0 A for the current source.

**B10. Source stepping does not scale waveforms.** [ISRC/Biasing.cs:96](SpiceSharp/Components/Currentsources/ISRC/Biasing.cs#L96), [VSRC/Biasing.cs:113](SpiceSharp/Components/Voltagesources/VSRC/Biasing.cs#L113)
The transient operating point therefore gets no help from source stepping. By reading.

**B11. Reported currents and powers ignore the multiplier.** [CCCS/Biasing.cs:34](SpiceSharp/Components/Currentsources/CCCS/Biasing.cs#L34), [CCCS/Frequency.cs:32](SpiceSharp/Components/Currentsources/CCCS/Frequency.cs#L32), [VCCS/Biasing.cs:37](SpiceSharp/Components/Currentsources/VCCS/Biasing.cs#L37), [VCCS/Frequency.cs:31](SpiceSharp/Components/Currentsources/VCCS/Frequency.cs#L31), [ISRC/Frequency.cs:31](SpiceSharp/Components/Currentsources/ISRC/Frequency.cs#L31), [Switches/Frequency.cs:36](SpiceSharp/Components/Switches/Frequency.cs#L36)
Confirmed for the CCCS and VCCS at DC: with `m=3` the load receives 6 A and the source reports 2 A. The AC versions, the current source and the switch are by reading.

**B12. Switch hysteresis is not restored after a rejected timestep.** [Switches/Biasing.cs:135](SpiceSharp/Components/Switches/Biasing.cs#L135)
By reading.

### Low

- [VoltageDelays/Parameters.cs:19](SpiceSharp/Components/Distributed/VoltageDelays/Parameters.cs#L19): a delay of 0 is accepted by the parameter and then refused at run time. Confirmed.
- `Pwl.SetPoints` refuses a single point. Confirmed.
- A controlled source without a controlling source name throws a `NullReferenceException` rather than a useful message. Confirmed for the CCCS.
- `Pulse.ToString` prints "(set)"; "phsae" typo at [Am/AM.cs:51](SpiceSharp/Components/Waveforms/Am/AM.cs#L51); the voltage switch model describes `vt` and `vh` as currents. By reading.

---

## C. Simulations

### High

**C1. A simulation cannot be reused after an exception or an early `break`.** [Simulations/Simulation.cs:136](SpiceSharp/Simulations/Simulation.cs#L136), [Simulations/Simulation.cs:238](SpiceSharp/Simulations/Simulation.cs#L238)
`CurrentRun` is only reset in `Finish`, which is not reached in those cases.
Confirmed: after a failed validation, or after leaving the `foreach` early, the next `Run` throws "Cannot run multiple instances of the same simulation".
Fix: put the body in one `try/finally` that resets `CurrentRun` and `Status`.

**C2. Integrated noise totals are always 0.** [Noise/NoiseSource.cs:54](SpiceSharp/Simulations/Implementations/Noise/NoiseSource.cs#L54)
`Integrate` is never called.
Confirmed: totals are 0 after a noise sweep from 1 Hz to 1 MHz. Reading the method also shows errors in it: `a` is computed after the exponent is changed, the input noise uses the wrong factor, and the early return does not update the stored density.

**C3. Voltage exports with only a reference node have the wrong sign.** [Exports/RealVoltageExport.cs:59](SpiceSharp/Simulations/Exports/RealVoltageExport.cs#L59), [Exports/ComplexVoltageExport.cs:84](SpiceSharp/Simulations/Exports/ComplexVoltageExport.cs#L84)
Confirmed (real version): with V(a) = 3 V, leaving out the positive node gives +3 where V(0,a) gives -3.

**C4. Multiplying or dividing units mixes up kilogram and kelvin.** [Units/SIUnits.cs:206](SpiceSharp/Simulations/Variables/Units/SIUnits.cs#L206), [Units/SIUnits.cs:227](SpiceSharp/Simulations/Variables/Units/SIUnits.cs#L227)
Both use `right._k` where `right._kg` is meant.
Confirmed: kg·kg gives kg, and s·K gives s·kg·K.

**C5. Linear sweeps can miss the last point.** [Sweeps/LinearSweep.cs:74](SpiceSharp/Simulations/Base/Sweeps/LinearSweep.cs#L74)
`Math.Floor` is applied without a tolerance.
Confirmed: 0 to 0.3 in steps of 0.1 stops at 0.2; 0 to 0.7 in 0.1, 0 to 1.2 in 0.4 and 0 to 3.3 in 1.1 also lose the last point.

**C6. The `IIntegral` companion model is wrong for three methods.** [Trapezoidal/Trapezoidal.Instance.IntegralInstance.cs:43](SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/Trapezoidal/Trapezoidal.Instance.IntegralInstance.cs#L43), [Gear/Gear.Instance.IntegralInstance.cs:43](SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/Gear/Gear.Instance.IntegralInstance.cs#L43), [FixedTrapezoidal/FixedTrapezoidal.Instance.IntegralInstance.cs:43](SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/FixedTrapezoidal/FixedTrapezoidal.Instance.IntegralInstance.cs#L43)
The two-argument `GetContributions` uses `Derivative - g·x` where it should use `Value - g·x`, as fixed Euler does.
Confirmed: integrating a constant 1, the contributions evaluate to 1 instead of the integrated value (about 0.05 to 0.8 µs at that point). The one-argument version is correct. Inside the repository only a test uses integrals.

### Medium

**C7. Inserting a breakpoint at the front sets the spacing to 0.** [Breakpoints/Breakpoints.cs:51](SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Breakpoints/Breakpoints.cs#L51)
It should be `_bps[1] - First`.
Confirmed: with 5 in the list, inserting 3 gives `Delta = 0` instead of 2. By reading, this forces an unnecessarily tiny step. `MinBreak` is also never set, so near-identical breakpoints are not merged.

**C8. A DC sweep leaves the swept value behind.** [DC/ParameterSweep.cs:98](SpiceSharp/Simulations/Implementations/DC/ParameterSweep.cs#L98)
Confirmed: after sweeping V1 from 0 to 5, its `dc` stays 5 (it was 1).

**C9. The complex load timer is reset instead of stopped.** [Frequency/FrequencySimulation.cs:259](SpiceSharp/Simulations/Base/Frequency/FrequencySimulation.cs#L259)
`ComplexLoadTime` therefore always reads 0. By reading.

**C10. Diagonal Gmin stepping uses `Math.Min`.** [Biasing/BiasingSimulation.cs:298](SpiceSharp/Simulations/Base/Biasing/BiasingSimulation.cs#L298)
With `gmin = 0` stepping does nothing. Probably meant to be `Math.Max`. By reading.

**C11. NaN skips the convergence fallbacks.** [Biasing/BiasingSimulation.cs:574](SpiceSharp/Simulations/Base/Biasing/BiasingSimulation.cs#L574)
The exception leaves the iteration, so Gmin and source stepping are never tried. By reading.

**C12. No minimum-step check when a step is rejected for accuracy.** [Spice/SpiceMethod.SpiceInstance.cs:299](SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/SpiceMethod.SpiceInstance.cs#L299)
The step can keep shrinking without a `TimestepTooSmallException`. By reading.

**C13. The initial history is rewritten at the first accepted step.** [Spice/SpiceMethod.SpiceInstance.cs:215](SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/Spice/SpiceMethod.SpiceInstance.cs#L215)
`BaseTime == 0` is also true when the first real timepoint is accepted. By reading.

**C14. Fixed trapezoidal starts at order 2 on a rerun.** [FixedTrapezoidal/FixedTrapezoidal.Instance.cs:78](SpiceSharp/Simulations/Implementations/Time/IntegrationMethods/FixedTrapezoidal/FixedTrapezoidal.Instance.cs#L78)
The order is not reset. By reading. `Trapezoidal` and `Gear` also appear to add another `NodeTruncation` per rerun.

**C15. A rerun with `uic` starts from the previous solution.**
Confirmed with `FixedTrapezoidal`: an RC circuit with `ic=0` starts at 0 V on `Run`, but the first exported point on `Rerun` is 0.63 V. I did not trace the cause.

**C16. Transient bookkeeping.** [Time/Transient.cs:245](SpiceSharp/Simulations/Implementations/Time/Transient.cs#L245), [Time/Transient.cs:306](SpiceSharp/Simulations/Implementations/Time/Transient.cs#L306)
The solve time is added both at the end and in `finally`; the transient iteration never calls `IBiasingUpdateBehavior.Update`; the initial-condition handler is not removed on an exception. By reading.

**C17. The complex state of a DC analysis is not initialised.** [DC/DC.ComplexSimulationState.cs:18](SpiceSharp/Simulations/Implementations/DC/DC.ComplexSimulationState.cs#L18)
`_solution` and `_variables` stay null. By reading.

**C18. `NodeHistory` skips the default value for its first node.** [Histories/NodeHistory.cs:91](SpiceSharp/Simulations/States/Histories/NodeHistory.cs#L91)
By reading.

### Low

- `Fraction(0,1)` and `Fraction(0,2)` are not equal, and a negative divisor throws. Confirmed.
- Decade sweeps can go past the final value: 1 to 5000 at 10 points per decade ends at 5011.87. Confirmed. Spice behaves similarly.
- Changing `BiasingParameters.Temperature` has no effect on `Rerun`, only on `Run`. Confirmed. Changing the temperature state does work, so this may be intended.
- `KeepOpInfo` is never used. By reading.
- The Gear node truncation uses `abstol` rather than the LTE tolerances. By reading.
- [Common/LocalSolverState.cs:201](SpiceSharp/Components/Subcircuits/Common/LocalSolverState.cs#L201) and the simulations report a singular equation by its reordered position. The number in the message is not necessarily that of the original equation. By reading.

---

## D. Subcircuits and parallel components

**D1. High. Noise is wrong with a local solver.** [Common/LocalSolverState.cs:274](SpiceSharp/Components/Subcircuits/Common/LocalSolverState.cs#L274)
`UpdateTransposed` copies the right-hand side `Parent.Solver[...]` instead of `Parent.Solution[...]`.
Confirmed: a 4 kΩ resistive subcircuit gives 6.63e-17 V²/Hz without a local solver, which equals 4kTR, and 4.1e-24 with one.

**D2. High. `Parallel` crashes without entities.** [ParallelComponents/Parallel.cs:67](SpiceSharp/Components/ParallelComponents/Parallel.cs#L67)
The condition uses `||` where `&&` is needed.
Confirmed: `new Parallel("P")` in a circuit throws a `NullReferenceException`, and so does passing null.

**D3. Medium. Update behaviors of a subcircuit are always empty.** [Behaviors/Biasing.cs:39](SpiceSharp/Components/Subcircuits/Behaviors/Biasing.cs#L39), [Behaviors/Frequency.cs:35](SpiceSharp/Components/Subcircuits/Behaviors/Frequency.cs#L35)
They are collected before the inner behaviors exist. This affects nested local solvers. By reading.

**D4. Medium. Timestep truncation is not forwarded.**
Neither `Subcircuit` nor `Parallel` passes on `ITruncatingBehavior`, so a sampler inside one can miss its points. By reading.

**D5. Low (by reading).**
- Local solvers ignore the pivot thresholds and the chosen solver type.
- [ParallelComponents/ParallelSolver.cs:83](SpiceSharp/Components/ParallelComponents/ParallelSolver.cs#L83): `Clear` leaves the shared vector elements.
- [Subcircuits/Subcircuit.cs:119](SpiceSharp/Components/Subcircuits/Subcircuit.cs#L119): `$"node {0}"` always prints "node 0".

---

## E. Validation, entities and general code

**E1. High. `IsValid` returns the opposite.** [Validation/Helpers.cs:26](SpiceSharp/Validation/Helpers.cs#L26)
Confirmed: a correct circuit gives `False` and a voltage loop gives `True`. It should be `ViolationCount == 0`.

**E2. High. Voltage loops can be missed.** [Components/Group.cs:64](SpiceSharp/Validation/Components/Group.cs#L64)
`Join` does not move `_last`, so the next `Add` drops the joined members.
Confirmed: seven nodes connected by six sources and closed by one more report no violation.
Fix: `_last = group._last`.

**E3. High. A voltage source with both pins on one node crashes validation.** [Components/VoltageLoopRule.cs:83](SpiceSharp/Validation/Components/VoltageLoopRule.cs#L83)
Confirmed: this throws a duplicate-key `ArgumentException` instead of reporting a violation.

**E4. High. Cloning a circuit does not clone its entities.** [Entities/EntityCollection.cs:197](SpiceSharp/Entities/EntityCollection.cs#L197)
Confirmed: the clone holds the same resistor instance, so editing one circuit changes the other. By reading, `SubcircuitDefinition.Clone` is affected too. `ConcurrentEntityCollection` does clone them.

**E5. Medium. Wrong argument counts give a `FormatException`.** [General/Utility.cs:129](SpiceSharp/General/Utility.cs#L129)
The message needs three values and gets two.
Confirmed: passing 9 values where 1 to 5 are allowed hides the real message. A null array with a minimum of 0 also fails, by reading.

**E6. Medium. `MemberDocumentation` crashes on get-only properties.** [Reflection/MemberDocumentation.cs:113](SpiceSharp/General/Reflection/MemberDocumentation.cs#L113)
`SetMethod` is null there. Confirmed. The `GivenParameter<>` check at [Reflection/MemberDocumentation.cs:170](SpiceSharp/General/Reflection/MemberDocumentation.cs#L170) also never matches; confirmed, the base type stays `GivenParameter<double>`.

**E7. Medium. Linked parameters are cloned.** [Entities/BindingContext.cs:116](SpiceSharp/Entities/BindingContext.cs#L116)
`TryGetParameterSet` returns a clone where the comment says the original is returned. By reading.

**E8. Low (by reading).**
- `InterfaceTypeSet.GetValue` and `InheritedTypeSet.GetValue` return null instead of throwing.
- NaN passes the "greater than" style parameter checks.
- `ConcurrentEntityCollection()` is case-sensitive by default, unlike `EntityCollection`, and raises `EntityRemoved` while holding its write lock.

---

## F. Algebra

**F1. High. Writing 0 outside a dense matrix overwrites another element.** [DenseMatrix/DenseMatrix.cs:141](SpiceSharp/Algebra/Matrix/DenseMatrix/DenseMatrix.cs#L141)
The matrix is not enlarged, but the write still happens.
Confirmed on a 4x4: `m[1,6] = 0` clears `m[2,2]`, and `m[4,9] = 0` throws `IndexOutOfRangeException`.

**F2. High. The dense solver's transposed solve is wrong.** [DenseSolver/DenseRealSolver.cs:115](SpiceSharp/Algebra/Solve/LU/DenseSolver/DenseRealSolver.cs#L115)
It does not use transposed elements and reads the right-hand side instead of the intermediate values.
Confirmed: on a 3x3 system the residual is 1.25; the normal solve gives 7e-16.

**F3. Medium. `KluRealSolver.Factor` can succeed with wrong factors.** [KluSolver/KluRealSolver.cs:92](SpiceSharp/Algebra/Solve/LU/KluSolver/KluRealSolver.cs#L92)
If `OrderAndFactor` fails halfway, the plan from the previous factorisation stays marked as valid.
Confirmed: in 1580 of 3588 random cases, calling `Factor` after such a failure returned true with a wrong solution, or threw. The simulations reorder after a failure, so they do not appear to hit this; direct users of the solver can. The complex solver has the same code.
Fix: set `_planValid = false` before factoring from scratch.

**F4. Medium. Degenerate contributions of the dense solver.** [DenseSolver/DenseRealSolver.cs:95](SpiceSharp/Algebra/Solve/LU/DenseSolver/DenseRealSolver.cs#L95), [DenseSolver/DenseRealSolver.cs:166](SpiceSharp/Algebra/Solve/LU/DenseSolver/DenseRealSolver.cs#L166)
The sum runs over the wrong range and skips the row and column translation. By reading.

**F5. Low.**
- [SparseMatrix/SparseMatrix.cs:122](SpiceSharp/Algebra/Matrix/SparseMatrix/SparseMatrix.cs#L122): `RemoveElement` does not lower `ElementCount`. Confirmed.
- [DenseVector/DenseVector.cs:62](SpiceSharp/Algebra/Vector/DenseVector/DenseVector.cs#L62): `length < 0 && length > max` is never true; it should be `||`. By reading.
- `Translation.Clear` does not reset its length. By reading.
- `Markowitz` counts the right-hand side for at most one row, and `Markowitz.Clone` fails before setup. By reading.
- `SparsePivotingSolver.GetElement` swaps rows even when the row already existed. By reading.

---

## G. Source generator (low, by reading)

- [SpiceSharpGenerator/SyntaxReceiver.cs:86](SpiceSharpGenerator/SyntaxReceiver.cs#L86): `Finite` is missing from the attribute list, so a field with only `[Finite]` gets no property and no check.
- [SpiceSharpGenerator/ParameterImportExportResolver.cs:128](SpiceSharpGenerator/ParameterImportExportResolver.cs#L128): a type first seen through a member with only a setter does not get its export interface when generated properties of that type follow.
- [SpiceSharpGenerator/Helper.cs:194](SpiceSharpGenerator/Helper.cs#L194): infinite or NaN limits would generate code that does not compile.

---

## Checked and found in order

- **KLU solver.** 3869 random matrices of up to 39 rows, over all orderings and scalings, with and without block triangular form. Normal, transposed and refactored solves had relative residuals of at most 2e-8. I read the factorisation and block-ordering code, but I tested the two minimum-degree orderings only through these runs.
- **Transient noise.** I found no mistakes reading the time-noise states, sources and propagation, apart from the per-device multiplier issues in A11 and A12.
- **Constant-bias transients** of the diode and of the BJT without `ptf` stay constant.
