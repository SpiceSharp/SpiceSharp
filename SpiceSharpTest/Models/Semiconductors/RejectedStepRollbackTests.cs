using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.Mosfets;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using System;

namespace SpiceSharpTest.Models.Semiconductors
{
    [TestFixture]
    public class RejectedStepRollbackTests
    {
        private sealed class ForcedRejectionBehavior : Behavior,
            IBiasingBehavior,
            IAcceptBehavior
        {
            private readonly IIterationSimulationState _iteration;
            private readonly Func<bool> _shouldReject;
            private readonly Action _onProbe;

            public ForcedRejectionBehavior(string name, IIterationSimulationState iteration, Func<bool> shouldReject, Action onProbe)
                : base(name)
            {
                _iteration = iteration;
                _shouldReject = shouldReject;
                _onProbe = onProbe;
            }

            void IBiasingBehavior.Load()
            {
                if (_shouldReject())
                    _iteration.IsConvergent = false;
            }

            void IAcceptBehavior.Probe() => _onProbe?.Invoke();

            void IAcceptBehavior.Accept()
            {
            }
        }

        private sealed class ForcedRejectionEntity : Entity
        {
            private readonly Func<bool> _shouldReject;
            private readonly Action _onProbe;

            public ForcedRejectionEntity(string name, Func<bool> shouldReject, Action onProbe)
                : base(name)
            {
                _shouldReject = shouldReject;
                _onProbe = onProbe;
            }

            public override void CreateBehaviors(ISimulation simulation)
            {
                var behaviors = new BehaviorContainer(Name);
                if (simulation is Transient)
                    behaviors.Add(new ForcedRejectionBehavior(Name, simulation.GetState<IIterationSimulationState>(), _shouldReject, _onProbe));
                simulation.EntityBehaviors.Add(behaviors);
            }

            public override IEntity Clone() => new ForcedRejectionEntity(Name, _shouldReject, _onProbe);
        }

        [Test]
        public void When_DiodeStepRejected_Expect_LocalVoltageRolledBackToAcceptedPoint()
        {
            var model = new DiodeModel("DMOD");
            model.SetParameter("is", 1e-14);
            model.SetParameter("cjo", 10e-12);
            model.SetParameter("rs", 1.0);

            bool rejectActive = false;
            bool rejectionTriggered = false;
            bool verifiedRollback = false;
            bool verifiedIntraStepDamping = false;
            int loadInTrial = 0;
            double acceptedVoltage = 0.0;
            double excursionVoltage = 0.0;
            double iter2Voltage = 0.0;
            int prevRejected = 0;
            SpiceSharp.Components.Diodes.Biasing diodeBehavior = null;

            var tran = new Transient("tran", 1e-9, 100e-9, 5e-9);
            var hook = new ForcedRejectionEntity(
                "hook",
                () =>
                {
                    if (!tran.GetState<ITimeSimulationState>().UseDc &&
                        !rejectionTriggered &&
                        loadInTrial == 2 &&
                        diodeBehavior != null &&
                        Math.Abs(diodeBehavior.Voltage - acceptedVoltage) > 0.05)
                    {
                        rejectActive = true;
                        rejectionTriggered = true;
                        iter2Voltage = diodeBehavior.Voltage;
                    }
                    return rejectActive;
                },
                () =>
                {
                    loadInTrial = 0;
                    if (rejectActive && tran.Statistics.Rejected > prevRejected)
                        rejectActive = false;
                });

            var ckt = new Circuit(
                model,
                new Diode("D1", "n1", "0", "DMOD"),
                new Resistor("R1", "in", "n1", 100.0),
                new VoltageSource("V1", "in", "0", new Pulse(-2.0, 5.0, 20e-9, 1e-9, 1e-9, 50e-9, 100e-9)),
                hook);

            tran.BeforeLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc)
                    return;

                diodeBehavior ??= tran.EntityBehaviors["D1"].GetValue<SpiceSharp.Components.Diodes.Time>();
                loadInTrial++;

                if (rejectActive && loadInTrial == 3)
                {
                    Assert.That(diodeBehavior.Voltage, Is.EqualTo(iter2Voltage).Within(1e-12));
                    Assert.That(Math.Abs(diodeBehavior.Voltage - acceptedVoltage), Is.GreaterThan(0.05));
                    verifiedIntraStepDamping = true;
                }

                if (rejectionTriggered && !rejectActive && !verifiedRollback && loadInTrial == 1 && tran.Statistics.Rejected > prevRejected)
                {
                    Assert.That(Math.Abs(excursionVoltage - acceptedVoltage), Is.GreaterThan(0.05));
                    Assert.That(diodeBehavior.Voltage, Is.EqualTo(acceptedVoltage).Within(1e-12));
                    verifiedRollback = true;
                }
            };

            tran.AfterLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc || diodeBehavior == null)
                    return;

                if (rejectActive)
                    excursionVoltage = diodeBehavior.Voltage;
            };

            foreach (int exportType in tran.Run(ckt))
            {
                if (exportType == Transient.ExportTransient)
                {
                    diodeBehavior ??= tran.EntityBehaviors["D1"].GetValue<SpiceSharp.Components.Diodes.Time>();
                    acceptedVoltage = diodeBehavior.Voltage;
                    prevRejected = tran.Statistics.Rejected;
                }
            }

            Assert.That(tran.EntityBehaviors["D1"].TryGetValue(out IAcceptBehavior _), Is.True);
            Assert.That(verifiedIntraStepDamping, Is.True);
            Assert.That(verifiedRollback, Is.True);
            Assert.That(tran.Statistics.Rejected, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void When_DiodeUseIcStepRejected_Expect_InitialConditionRestoredNotZero()
        {
            var model = new DiodeModel("DMOD");
            model.SetParameter("is", 1e-14);
            model.SetParameter("cjo", 1e-12);
            model.SetParameter("rs", 1.0);

            const double initialDiodeVoltage = 0.65;
            var diode = new Diode("D1", "n1", "0", "DMOD");
            diode.SetParameter("ic", initialDiodeVoltage);

            bool rejectActive = false;
            bool rejectionTriggered = false;
            bool verifiedFirstTrialProbe = false;
            bool verifiedRetryRollback = false;
            int loadInTrial = 0;
            double excursionVoltage = initialDiodeVoltage;
            int prevRejected = 0;
            SpiceSharp.Components.Diodes.Biasing diodeBehavior = null;

            var timeParams = new SpiceSharp.Simulations.IntegrationMethods.Trapezoidal
            {
                InitialStep = 1e-9,
                StopTime = 10e-9,
                MaxStep = 2e-9,
                UseIc = true
            };
            var tran = new Transient("tran", timeParams);
            var hook = new ForcedRejectionEntity(
                "hook",
                () => rejectActive,
                () =>
                {
                    loadInTrial = 0;
                    if (!rejectionTriggered)
                    {
                        rejectActive = true;
                        rejectionTriggered = true;
                    }
                    else if (rejectActive && tran.Statistics.Rejected > prevRejected)
                    {
                        rejectActive = false;
                    }
                });

            var ckt = new Circuit(
                model,
                diode,
                new Resistor("R1", "in", "n1", 10.0),
                new VoltageSource("V1", "in", "0", -2.0),
                hook);

            tran.BeforeLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc)
                    return;

                diodeBehavior ??= tran.EntityBehaviors["D1"].GetValue<SpiceSharp.Components.Diodes.Time>();
                loadInTrial++;

                if (rejectActive && !verifiedFirstTrialProbe && loadInTrial == 1)
                {
                    Assert.That(diodeBehavior.Voltage, Is.EqualTo(initialDiodeVoltage).Within(1e-12));
                    verifiedFirstTrialProbe = true;
                }
                else if (rejectionTriggered && !rejectActive && !verifiedRetryRollback && loadInTrial == 1 && tran.Statistics.Rejected > prevRejected)
                {
                    Assert.That(Math.Abs(excursionVoltage - initialDiodeVoltage), Is.GreaterThan(0.05));
                    Assert.That(diodeBehavior.Voltage, Is.EqualTo(initialDiodeVoltage).Within(1e-12));
                    verifiedRetryRollback = true;
                }
            };

            tran.AfterLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc || diodeBehavior == null)
                    return;

                if (rejectActive)
                    excursionVoltage = diodeBehavior.Voltage;
            };

            foreach (int exportType in tran.Run(ckt))
            {
                if (exportType == Transient.ExportTransient)
                    prevRejected = tran.Statistics.Rejected;
            }

            Assert.That(verifiedFirstTrialProbe, Is.True);
            Assert.That(verifiedRetryRollback, Is.True);
        }

        [Test]
        public void When_BipolarStepRejected_Expect_JunctionVoltagesRolledBackToAcceptedPoint()
        {
            var model = new BipolarJunctionTransistorModel("QMOD");
            model.SetParameter("is", 1e-14);
            model.SetParameter("bf", 100.0);
            model.SetParameter("cje", 5e-12);
            model.SetParameter("cjc", 2e-12);

            bool rejectActive = false;
            bool rejectionTriggered = false;
            bool verifiedRollback = false;
            bool verifiedIntraStepDamping = false;
            int loadInTrial = 0;
            double acceptedVbe = 0.0, acceptedVbc = 0.0;
            double excursionVbe = 0.0;
            double iter2Vbe = 0.0;
            int prevRejected = 0;
            SpiceSharp.Components.Bipolars.Biasing bjtBehavior = null;

            var tran = new Transient("tran", 1e-9, 100e-9, 5e-9);
            var hook = new ForcedRejectionEntity(
                "hook",
                () =>
                {
                    if (!tran.GetState<ITimeSimulationState>().UseDc &&
                        !rejectionTriggered &&
                        loadInTrial == 2 &&
                        bjtBehavior != null &&
                        Math.Abs(bjtBehavior.VoltageBe - acceptedVbe) > 0.05)
                    {
                        rejectActive = true;
                        rejectionTriggered = true;
                        iter2Vbe = bjtBehavior.VoltageBe;
                    }
                    return rejectActive;
                },
                () =>
                {
                    loadInTrial = 0;
                    if (rejectActive && tran.Statistics.Rejected > prevRejected)
                        rejectActive = false;
                });

            var ckt = new Circuit(
                model,
                new BipolarJunctionTransistor("Q1", "c", "b", "0", "0", "QMOD"),
                new VoltageSource("Vcc", "vcc", "0", 5.0),
                new Resistor("Rc", "vcc", "c", 1e3),
                new Resistor("Rb", "in", "b", 1e3),
                new VoltageSource("Vin", "in", "0", new Pulse(0.0, 5.0, 20e-9, 1e-9, 1e-9, 50e-9, 100e-9)),
                hook);

            tran.BeforeLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc)
                    return;

                bjtBehavior ??= tran.EntityBehaviors["Q1"].GetValue<SpiceSharp.Components.Bipolars.Time>();
                loadInTrial++;

                if (rejectActive && loadInTrial == 3)
                {
                    Assert.That(bjtBehavior.VoltageBe, Is.EqualTo(iter2Vbe).Within(1e-12));
                    Assert.That(Math.Abs(bjtBehavior.VoltageBe - acceptedVbe), Is.GreaterThan(0.05));
                    verifiedIntraStepDamping = true;
                }

                if (rejectionTriggered && !rejectActive && !verifiedRollback && loadInTrial == 1 && tran.Statistics.Rejected > prevRejected)
                {
                    Assert.That(Math.Abs(excursionVbe - acceptedVbe), Is.GreaterThan(0.05));
                    Assert.That(bjtBehavior.VoltageBe, Is.EqualTo(acceptedVbe).Within(1e-12));
                    Assert.That(bjtBehavior.VoltageBc, Is.EqualTo(acceptedVbc).Within(1e-12));
                    verifiedRollback = true;
                }
            };

            tran.AfterLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc || bjtBehavior == null)
                    return;

                if (rejectActive)
                    excursionVbe = bjtBehavior.VoltageBe;
            };

            foreach (int exportType in tran.Run(ckt))
            {
                if (exportType == Transient.ExportTransient)
                {
                    bjtBehavior ??= tran.EntityBehaviors["Q1"].GetValue<SpiceSharp.Components.Bipolars.Time>();
                    acceptedVbe = bjtBehavior.VoltageBe;
                    acceptedVbc = bjtBehavior.VoltageBc;
                    prevRejected = tran.Statistics.Rejected;
                }
            }

            Assert.That(tran.EntityBehaviors["Q1"].TryGetValue(out IAcceptBehavior _), Is.True);
            Assert.That(verifiedIntraStepDamping, Is.True);
            Assert.That(verifiedRollback, Is.True);
            Assert.That(tran.Statistics.Rejected, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void When_JfetStepRejected_Expect_GateVoltagesRolledBackToAcceptedPoint()
        {
            var model = new JFETModel("JMOD");
            model.SetParameter("vto", -2.0);
            model.SetParameter("beta", 1e-3);
            model.SetParameter("cgs", 5e-12);
            model.SetParameter("cgd", 5e-12);

            bool rejectActive = false;
            bool rejectionTriggered = false;
            bool verifiedRollback = false;
            bool verifiedIntraStepDamping = false;
            int loadInTrial = 0;
            double acceptedVgs = 0.0, acceptedVgd = 0.0;
            double excursionVgs = 0.0;
            double iter2Vgs = 0.0;
            int prevRejected = 0;
            SpiceSharp.Components.JFETs.Biasing jfetBehavior = null;

            var tran = new Transient("tran", 1e-9, 100e-9, 5e-9);
            var hook = new ForcedRejectionEntity(
                "hook",
                () =>
                {
                    if (!tran.GetState<ITimeSimulationState>().UseDc &&
                        !rejectionTriggered &&
                        loadInTrial == 2 &&
                        jfetBehavior != null &&
                        Math.Abs(jfetBehavior.Vgs - acceptedVgs) > 0.05)
                    {
                        rejectActive = true;
                        rejectionTriggered = true;
                        iter2Vgs = jfetBehavior.Vgs;
                    }
                    return rejectActive;
                },
                () =>
                {
                    loadInTrial = 0;
                    if (rejectActive && tran.Statistics.Rejected > prevRejected)
                        rejectActive = false;
                });

            var ckt = new Circuit(
                model,
                new JFET("J1", "d", "g", "0", "JMOD"),
                new VoltageSource("Vdd", "vdd", "0", 5.0),
                new Resistor("Rd", "vdd", "d", 1e3),
                new Resistor("Rg", "in", "g", 100.0),
                new VoltageSource("Vin", "in", "0", new Pulse(-3.0, 0.5, 20e-9, 1e-9, 1e-9, 50e-9, 100e-9)),
                hook);

            tran.BeforeLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc)
                    return;

                jfetBehavior ??= tran.EntityBehaviors["J1"].GetValue<SpiceSharp.Components.JFETs.Time>();
                loadInTrial++;

                if (rejectActive && loadInTrial == 3)
                {
                    Assert.That(jfetBehavior.Vgs, Is.EqualTo(iter2Vgs).Within(1e-12));
                    Assert.That(Math.Abs(jfetBehavior.Vgs - acceptedVgs), Is.GreaterThan(0.05));
                    verifiedIntraStepDamping = true;
                }

                if (rejectionTriggered && !rejectActive && !verifiedRollback && loadInTrial == 1 && tran.Statistics.Rejected > prevRejected)
                {
                    Assert.That(Math.Abs(excursionVgs - acceptedVgs), Is.GreaterThan(0.05));
                    Assert.That(jfetBehavior.Vgs, Is.EqualTo(acceptedVgs).Within(1e-12));
                    Assert.That(jfetBehavior.Vgd, Is.EqualTo(acceptedVgd).Within(1e-12));
                    verifiedRollback = true;
                }
            };

            tran.AfterLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc || jfetBehavior == null)
                    return;

                if (rejectActive)
                    excursionVgs = jfetBehavior.Vgs;
            };

            foreach (int exportType in tran.Run(ckt))
            {
                if (exportType == Transient.ExportTransient)
                {
                    jfetBehavior ??= tran.EntityBehaviors["J1"].GetValue<SpiceSharp.Components.JFETs.Time>();
                    acceptedVgs = jfetBehavior.Vgs;
                    acceptedVgd = jfetBehavior.Vgd;
                    prevRejected = tran.Statistics.Rejected;
                }
            }

            Assert.That(tran.EntityBehaviors["J1"].TryGetValue(out IAcceptBehavior _), Is.True);
            Assert.That(verifiedIntraStepDamping, Is.True);
            Assert.That(verifiedRollback, Is.True);
            Assert.That(tran.Statistics.Rejected, Is.GreaterThanOrEqualTo(1));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void When_MosfetStepRejected_Expect_BranchAndVonVoltagesRolledBackToAcceptedPoint(int level)
        {
            Entity model;
            Entity mosfet;
            switch (level)
            {
                case 1:
                {
                    var m = new Mosfet1Model("MMOD");
                    m.SetParameter("vto", 1.0);
                    m.SetParameter("kp", 2e-4);
                    m.SetParameter("gamma", 0.5);
                    m.SetParameter("cgso", 10e-12);
                    m.SetParameter("cgdo", 10e-12);
                    model = m;
                    mosfet = new Mosfet1("M1", "d", "g", "s", "0", "MMOD");
                    break;
                }
                case 2:
                {
                    var m = new Mosfet2Model("MMOD");
                    m.SetParameter("vto", 1.0);
                    m.SetParameter("kp", 2e-4);
                    m.SetParameter("gamma", 0.5);
                    m.SetParameter("cgso", 10e-12);
                    m.SetParameter("cgdo", 10e-12);
                    model = m;
                    mosfet = new Mosfet2("M1", "d", "g", "s", "0", "MMOD");
                    break;
                }
                default:
                {
                    var m = new Mosfet3Model("MMOD");
                    m.SetParameter("vto", 1.0);
                    m.SetParameter("kp", 2e-4);
                    m.SetParameter("gamma", 0.5);
                    m.SetParameter("cgso", 10e-12);
                    m.SetParameter("cgdo", 10e-12);
                    model = m;
                    var m3 = new Mosfet3("M1") { Model = "MMOD" };
                    m3.Connect("d", "g", "s", "0");
                    mosfet = m3;
                    break;
                }
            }

            bool rejectActive = false;
            bool rejectionTriggered = false;
            bool verifiedRollback = false;
            bool verifiedIntraStepDamping = false;
            int loadInTrial = 0;
            double acceptedVgs = 0.0, acceptedVds = 0.0, acceptedVbs = 0.0, acceptedVbd = 0.0, acceptedVon = 0.0;
            double excursionVgs = 0.0;
            double iter2Vgs = 0.0;
            int prevRejected = 0;
            IMosfetBiasingBehavior mosBehavior = null;

            var tran = new Transient("tran", 1e-9, 100e-9, 5e-9);
            var hook = new ForcedRejectionEntity(
                "hook",
                () =>
                {
                    if (!tran.GetState<ITimeSimulationState>().UseDc &&
                        !rejectionTriggered &&
                        loadInTrial == 2 &&
                        mosBehavior != null &&
                        Math.Abs(mosBehavior.Vgs - acceptedVgs) > 0.05)
                    {
                        rejectActive = true;
                        rejectionTriggered = true;
                        iter2Vgs = mosBehavior.Vgs;
                    }
                    return rejectActive;
                },
                () =>
                {
                    loadInTrial = 0;
                    if (rejectActive && tran.Statistics.Rejected > prevRejected)
                        rejectActive = false;
                });

            var ckt = new Circuit(
                model,
                mosfet,
                new VoltageSource("Vdd", "vdd", "0", 5.0),
                new Resistor("Rd", "vdd", "d", 1e3),
                new Resistor("Rs", "s", "0", 200.0),
                new Resistor("Rg", "in", "g", 10.0),
                new VoltageSource("Vg", "in", "0", new Pulse(0.0, 5.0, 20e-9, 1e-9, 1e-9, 50e-9, 100e-9)),
                hook);

            tran.BeforeLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc)
                    return;

                mosBehavior ??= tran.EntityBehaviors["M1"].GetValue<IMosfetBiasingBehavior>();
                loadInTrial++;

                if (rejectActive && loadInTrial == 3)
                {
                    Assert.That(mosBehavior.Vgs, Is.EqualTo(iter2Vgs).Within(1e-12));
                    Assert.That(Math.Abs(mosBehavior.Vgs - acceptedVgs), Is.GreaterThan(0.05));
                    verifiedIntraStepDamping = true;
                }

                if (rejectionTriggered && !rejectActive && !verifiedRollback && loadInTrial == 1 && tran.Statistics.Rejected > prevRejected)
                {
                    Assert.That(Math.Abs(excursionVgs - acceptedVgs), Is.GreaterThan(0.05));
                    Assert.That(mosBehavior.Vgs, Is.EqualTo(acceptedVgs).Within(1e-12));
                    Assert.That(mosBehavior.Vds, Is.EqualTo(acceptedVds).Within(1e-12));
                    Assert.That(mosBehavior.Vbs, Is.EqualTo(acceptedVbs).Within(1e-12));
                    Assert.That(mosBehavior.Vbd, Is.EqualTo(acceptedVbd).Within(1e-12));
                    Assert.That(mosBehavior.Von, Is.EqualTo(acceptedVon).Within(1e-12));
                    verifiedRollback = true;
                }
            };

            tran.AfterLoad += (sender, args) =>
            {
                if (tran.GetState<ITimeSimulationState>().UseDc || mosBehavior == null)
                    return;

                if (rejectActive)
                    excursionVgs = mosBehavior.Vgs;
            };

            foreach (int exportType in tran.Run(ckt))
            {
                if (exportType == Transient.ExportTransient)
                {
                    mosBehavior ??= tran.EntityBehaviors["M1"].GetValue<IMosfetBiasingBehavior>();
                    acceptedVgs = mosBehavior.Vgs;
                    acceptedVds = mosBehavior.Vds;
                    acceptedVbs = mosBehavior.Vbs;
                    acceptedVbd = mosBehavior.Vbd;
                    acceptedVon = mosBehavior.Von;
                    prevRejected = tran.Statistics.Rejected;
                }
            }

            Assert.That(tran.EntityBehaviors["M1"].TryGetValue(out IAcceptBehavior _), Is.True);
            Assert.That(verifiedIntraStepDamping, Is.True);
            Assert.That(verifiedRollback, Is.True);
            Assert.That(tran.Statistics.Rejected, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void When_MosfetFastEdgeTransient_Expect_CompletesWithoutTimestepTooSmall()
        {
            var model = new Mosfet1Model("MMOD");
            model.SetParameter("vto", 1.0);
            model.SetParameter("kp", 2e-3);
            model.SetParameter("cgso", 10e-12);
            model.SetParameter("cgdo", 10e-12);

            var ckt = new Circuit(
                model,
                new Mosfet1("M1", "d", "g_int", "0", "0", "MMOD"),
                new VoltageSource("Vd", "vdd", "0", 5.0),
                new Resistor("Rd", "vdd", "d", 1e3),
                new Resistor("Rg", "g", "g_int", 10.0),
                new VoltageSource("Vg", "g", "0", new Pulse(0.0, 5.0, 50e-9, 1e-10, 1e-10, 50e-9, 100e-9)));

            var tran = new Transient("tran", 40e-9, 120e-9);
            int points = 0;
            Assert.That(() =>
            {
                foreach (int exportType in tran.Run(ckt))
                {
                    if (exportType == Transient.ExportTransient)
                        points++;
                }
            }, Throws.Nothing);

            Assert.That(points, Is.GreaterThan(2));
            Assert.That(tran.Time, Is.GreaterThanOrEqualTo(120e-9));
        }
    }
}
