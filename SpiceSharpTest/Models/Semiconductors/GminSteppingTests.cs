using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Algebra;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.Variables;
using System;
using System.Collections.Generic;
using System.Linq;
using Mosfet3ModelParameters = SpiceSharp.Components.Mosfets.Level3.ModelParameters;

namespace SpiceSharpTest.Models
{
    [TestFixture]
    public class GminSteppingTests
    {
        private sealed class IterationGminSimulation : BiasingSimulation
        {
            private readonly double _iterationGmin;

            public IterationGminSimulation(string name, double iterationGmin)
                : base(name)
            {
                _iterationGmin = iterationGmin;
            }

            protected override IEnumerable<int> Execute(int mask = Exports)
            {
                foreach (int exportType in base.Execute(mask))
                    yield return exportType;

                Iteration.Gmin = _iterationGmin;
                if (!Iterate(BiasingParameters.DcMaxIterations))
                    Assert.Fail("Iteration failed to converge.");

                yield return Exports;
            }
        }

        private sealed class DiagonalGminSteppingProbeSimulation : BiasingSimulation
        {
            private readonly int _steps;
            private readonly string _probeNode;

            public List<double> ObservedDiagonalIncrements { get; } = [];
            public bool Converged { get; private set; }

            public DiagonalGminSteppingProbeSimulation(string name, int steps, string probeNode)
                : base(name)
            {
                _steps = steps;
                _probeNode = probeNode;
            }

            protected override IEnumerable<int> Execute(int mask = Exports)
            {
                foreach (int exportType in base.Execute(mask))
                    yield return exportType;

                Converged = IterateDiagonalGminStepping(BiasingParameters.DcMaxIterations, _steps);
                yield return Exports;
            }

            protected override void OnAfterLoad(LoadStateEventArgs args)
            {
                base.OnAfterLoad(args);

                if (args.State is IBiasingSimulationState state && state.TryGetValue(_probeNode, out var variable))
                {
                    int index = state.Map[variable];
                    double diagonal = state.Solver.FindElement(new MatrixLocation(index, index))?.Value ?? 0.0;
                    ObservedDiagonalIncrements.Add(diagonal - 1.0);
                }
            }
        }

        [TestCase(Mosfet3ModelParameters.Versions.NgSpice)]
        [TestCase(Mosfet3ModelParameters.Versions.Spice3f5)]
        public void When_Mosfet3ReverseBiasedBulk_Expect_SingleGminContribution(Mosfet3ModelParameters.Versions version)
        {
            var model = new Mosfet3Model("M3");
            model.Parameters.JunctionSatCur = 0.0;
            model.Parameters.Version = version;

            var m1 = new Mosfet3("M1") { Model = "M3" };
            m1.Connect("d", "0", "0", "b");

            var ckt = new Circuit(
                model,
                m1,
                new VoltageSource("Vd", "d", "0", 0.0),
                new VoltageSource("Vb", "b", "0", -1.0));

            var op = new OP("op");
            op.BiasingParameters.Gmin = 1e-9;
            var ibExport = new RealCurrentExport(op, "Vb");

            bool exported = false;
            foreach (int _ in op.Run(ckt))
            {
                exported = true;
                // Bulk-source and bulk-drain junctions are in parallel at -1 V with Is = 0:
                // total bulk current = 2 * Gmin * 1 V = 2 nA.
                Assert.That(ibExport.Value, Is.EqualTo(2e-9).Within(1e-15));
            }

            Assert.That(exported, Is.True);
        }

        [Test]
        public void When_DiodeIterationGminScaled_Expect_ShuntConductanceTracksIterationGmin()
        {
            var model = new DiodeModel("DMOD");
            model.SetParameter("is", 1e-15);

            var ckt = new Circuit(
                model,
                new Diode("D1", "a", "0", "DMOD"),
                new VoltageSource("V1", "a", "0", -1.0));

            const double scaledGmin = 1e-6;
            var sim = new IterationGminSimulation("diode-gmin", scaledGmin);
            sim.BiasingParameters.Gmin = 1e-12;
            var currentExport = new RealCurrentExport(sim, "V1");
            var conductanceExport = new RealPropertyExport(sim, "D1", "gd");

            bool exported = false;
            foreach (int _ in sim.Run(ckt))
            {
                exported = true;
                Assert.That(currentExport.Value, Is.EqualTo(scaledGmin).Within(1e-11));
                Assert.That(conductanceExport.Value, Is.EqualTo(scaledGmin).Within(1e-11));
            }

            Assert.That(exported, Is.True);
        }

        [Test]
        public void When_BjtIterationGminScaled_Expect_ShuntConductanceTracksIterationGmin()
        {
            var model = new BipolarJunctionTransistorModel("QMOD");
            model.SetParameter("is", 1e-15);
            model.SetParameter("bf", 1.0);
            model.SetParameter("br", 1.0);

            var ckt = new Circuit(
                model,
                new BipolarJunctionTransistor("Q1", "c", "b", "0", "0", "QMOD"),
                new VoltageSource("Vc", "c", "0", 0.0),
                new VoltageSource("Vb", "b", "0", -1.0));

            const double scaledGmin = 1e-6;
            var sim = new IterationGminSimulation("bjt-gmin", scaledGmin);
            sim.BiasingParameters.Gmin = 1e-12;
            var baseCurrentExport = new RealCurrentExport(sim, "Vb");

            bool exported = false;
            foreach (int _ in sim.Run(ckt))
            {
                exported = true;
                Assert.That(baseCurrentExport.Value, Is.EqualTo(2.0 * scaledGmin).Within(1e-11));
            }

            Assert.That(exported, Is.True);
        }

        [Test]
        public void When_JfetIterationGminScaled_Expect_ShuntConductanceTracksIterationGmin()
        {
            var model = new JFETModel("JMOD");
            model.SetParameter("is", 1e-15);

            var ckt = new Circuit(
                model,
                new JFET("J1", "d", "g", "0", "JMOD"),
                new VoltageSource("Vd", "d", "0", 0.0),
                new VoltageSource("Vg", "g", "0", -1.0));

            const double scaledGmin = 1e-6;
            var sim = new IterationGminSimulation("jfet-gmin", scaledGmin);
            sim.BiasingParameters.Gmin = 1e-12;
            var gateCurrentExport = new RealCurrentExport(sim, "Vg");

            bool exported = false;
            foreach (int _ in sim.Run(ckt))
            {
                exported = true;
                Assert.That(gateCurrentExport.Value, Is.EqualTo(2.0 * scaledGmin).Within(1e-11));
            }

            Assert.That(exported, Is.True);
        }

        [Test]
        public void When_Mosfet1IterationGminScaled_Expect_ShuntConductanceTracksIterationGmin()
        {
            var model = new Mosfet1Model("M1MOD");
            model.Parameters.JunctionSatCur = 0.0;

            var ckt = new Circuit(
                model,
                new Mosfet1("M1", "d", "0", "0", "b", "M1MOD"),
                new VoltageSource("Vd", "d", "0", 0.0),
                new VoltageSource("Vb", "b", "0", -1.0));

            const double scaledGmin = 1e-6;
            var sim = new IterationGminSimulation("mos1-gmin", scaledGmin);
            sim.BiasingParameters.Gmin = 1e-12;
            var bulkCurrentExport = new RealCurrentExport(sim, "Vb");

            bool exported = false;
            foreach (int _ in sim.Run(ckt))
            {
                exported = true;
                Assert.That(bulkCurrentExport.Value, Is.EqualTo(2.0 * scaledGmin).Within(1e-12));
            }

            Assert.That(exported, Is.True);
        }

        [Test]
        public void When_Mosfet2IterationGminScaled_Expect_ShuntConductanceTracksIterationGmin()
        {
            var model = new Mosfet2Model("M2MOD");
            model.Parameters.JunctionSatCur = 0.0;

            var ckt = new Circuit(
                model,
                new Mosfet2("M1", "d", "0", "0", "b", "M2MOD"),
                new VoltageSource("Vd", "d", "0", 0.0),
                new VoltageSource("Vb", "b", "0", -1.0));

            const double scaledGmin = 1e-6;
            var sim = new IterationGminSimulation("mos2-gmin", scaledGmin);
            sim.BiasingParameters.Gmin = 1e-12;
            var bulkCurrentExport = new RealCurrentExport(sim, "Vb");

            bool exported = false;
            foreach (int _ in sim.Run(ckt))
            {
                exported = true;
                Assert.That(bulkCurrentExport.Value, Is.EqualTo(2.0 * scaledGmin).Within(1e-12));
            }

            Assert.That(exported, Is.True);
        }

        [TestCase(Mosfet3ModelParameters.Versions.NgSpice)]
        [TestCase(Mosfet3ModelParameters.Versions.Spice3f5)]
        public void When_Mosfet3IterationGminScaled_Expect_ShuntConductanceTracksIterationGmin(Mosfet3ModelParameters.Versions version)
        {
            var model = new Mosfet3Model("M3MOD");
            model.Parameters.JunctionSatCur = 0.0;
            model.Parameters.Version = version;

            var m1 = new Mosfet3("M1") { Model = "M3MOD" };
            m1.Connect("d", "0", "0", "b");

            var ckt = new Circuit(
                model,
                m1,
                new VoltageSource("Vd", "d", "0", 0.0),
                new VoltageSource("Vb", "b", "0", -1.0));

            const double scaledGmin = 1e-6;
            var sim = new IterationGminSimulation("mos3-gmin", scaledGmin);
            sim.BiasingParameters.Gmin = 1e-12;
            var bulkCurrentExport = new RealCurrentExport(sim, "Vb");

            bool exported = false;
            foreach (int _ in sim.Run(ckt))
            {
                exported = true;
                Assert.That(bulkCurrentExport.Value, Is.EqualTo(2.0 * scaledGmin).Within(1e-12));
            }

            Assert.That(exported, Is.True);
        }

        [Test]
        public void When_DiagonalGminSteppingWithZeroGmin_Expect_NonZeroSteppedDiagonalAndConvergence()
        {
            var ckt = new Circuit(
                new CurrentSource("I1", "0", "a", 1.0),
                new Resistor("R1", "a", "0", 1.0));

            const int steps = 6;
            var sim = new DiagonalGminSteppingProbeSimulation("diag-gmin", steps, "a");
            sim.BiasingParameters.Gmin = 0.0;
            var voltageExport = new RealVoltageExport(sim, "a");

            bool exported = false;
            foreach (int _ in sim.Run(ckt))
            {
                exported = true;
                Assert.That(voltageExport.Value, Is.EqualTo(1.0).Within(1e-12));
            }

            Assert.That(exported, Is.True);
            Assert.That(sim.Converged, Is.True);
            Assert.That(sim.ObservedDiagonalIncrements, Is.Not.Empty);
            Assert.That(sim.ObservedDiagonalIncrements.First(), Is.EqualTo(1e-6).Within(1e-12));
            Assert.That(sim.ObservedDiagonalIncrements.Last(), Is.EqualTo(0.0).Within(1e-15));
        }

        private sealed class GminSteppingControlSimulation : BiasingSimulation
        {
            private readonly Func<double, int, bool> _iterateOverride;
            private readonly bool _useDiagonal;
            private readonly int _steps;

            public List<double> SeenGmin { get; } = [];
            public int IterateCalls { get; private set; }
            public bool Result { get; private set; }
            public double FinalIterationGmin { get; private set; }
            public double PostExceptionDiagonalIncrement { get; private set; }

            public GminSteppingControlSimulation(string name, int steps, bool useDiagonal, Func<double, int, bool> iterateOverride)
                : base(name)
            {
                _steps = steps;
                _useDiagonal = useDiagonal;
                _iterateOverride = iterateOverride;
            }

            protected override bool Iterate(int maxIterations)
            {
                IterateCalls++;
                SeenGmin.Add(Iteration.Gmin);
                return _iterateOverride != null
                    ? _iterateOverride(Iteration.Gmin, IterateCalls)
                    : base.Iterate(maxIterations);
            }

            protected override IEnumerable<int> Execute(int mask = Exports)
            {
                foreach (int exportType in base.Execute(mask))
                    yield return exportType;

                if (_useDiagonal)
                {
                    try
                    {
                        Result = IterateDiagonalGminStepping(BiasingParameters.DcMaxIterations, _steps);
                    }
                    catch (InvalidOperationException)
                    {
                        // Verify AfterLoad handler was unsubscribed by loading once more and inspecting the diagonal
                        Load();
                        var state = GetState<IBiasingSimulationState>();
                        int idx = state.Map[state["a"]];
                        PostExceptionDiagonalIncrement = (state.Solver.FindElement(new MatrixLocation(idx, idx))?.Value ?? 0.0) - 1.0;
                    }
                }
                else
                {
                    Result = IterateGminStepping(BiasingParameters.DcMaxIterations, _steps);
                }

                FinalIterationGmin = Iteration.Gmin;
                yield return Exports;
            }
        }

        private sealed class BranchAndVoltageDiagonalProbeSimulation : BiasingSimulation
        {
            public List<double> BranchDiagonals { get; } = [];
            public List<double> VoltageDiagonals { get; } = [];
            public bool Converged { get; private set; }

            public BranchAndVoltageDiagonalProbeSimulation(string name)
                : base(name)
            {
            }

            protected override IEnumerable<int> Execute(int mask = Exports)
            {
                foreach (int exportType in base.Execute(mask))
                    yield return exportType;

                Converged = IterateDiagonalGminStepping(BiasingParameters.DcMaxIterations, 4);
                yield return Exports;
            }

            protected override void OnAfterLoad(LoadStateEventArgs args)
            {
                base.OnAfterLoad(args);

                if (args.State is IBiasingSimulationState state)
                {
                    foreach (var pair in state.Map)
                    {
                        if (pair.Value <= 0)
                            continue;
                        double diag = state.Solver.FindElement(new MatrixLocation(pair.Value, pair.Value))?.Value ?? 0.0;
                        if (pair.Key.Unit == Units.Ampere)
                            BranchDiagonals.Add(diag);
                        else if (pair.Key.Unit == Units.Volt && pair.Key.Name == "mid")
                            VoltageDiagonals.Add(diag);
                    }
                }
            }
        }

        private sealed class TestVariable : IVariable
        {
            public string Name { get; }
            public IUnit Unit { get; }

            public TestVariable(string name, IUnit unit)
            {
                Name = name;
                Unit = unit;
            }
        }

        [Test]
        public void When_DiagonalGminSteppingWithVoltageSource_Expect_OnlyVoltageNodesShuntedAndBranchesUntouched()
        {
            var ckt = new Circuit(
                new VoltageSource("V1", "in", "0", 5.0),
                new Resistor("R1", "in", "mid", 1.0),
                new Resistor("R2", "mid", "0", 1.0));

            var sim = new BranchAndVoltageDiagonalProbeSimulation("diag-units");
            var vMid = new RealVoltageExport(sim, "mid");
            foreach (int _ in sim.Run(ckt))
            {
                Assert.That(vMid.Value, Is.EqualTo(2.5).Within(1e-12));
            }

            Assert.That(sim.Converged, Is.True);
            Assert.That(sim.BranchDiagonals, Is.Not.Empty);
            Assert.That(sim.BranchDiagonals, Has.All.EqualTo(0.0).Within(1e-15));
            Assert.That(sim.VoltageDiagonals.Max(), Is.GreaterThan(2.0));
        }

        [Test]
        public void When_ApplyDiagonalGminOnDenseSolverWithMap_Expect_OnlyVoltageDiagonalsUpdated()
        {
            var solver = new DenseRealSolver(2);
            var map = new VariableMap(new TestVariable("0", Units.Volt));
            map.Add(new TestVariable("n1", Units.Volt), 1);
            map.Add(new TestVariable("i_v1", Units.Ampere), 2);

            ModifiedNodalAnalysisHelper<double>.ApplyDiagonalGmin(solver, map, 1e-4);

            Assert.That(solver[1, 1], Is.EqualTo(1e-4).Within(1e-15));
            Assert.That(solver[2, 2], Is.EqualTo(0.0).Within(1e-15));
        }

        [Test]
        public void When_DiagonalGminSteppingThrowsException_Expect_AfterLoadUnsubscribed()
        {
            var ckt = new Circuit(
                new CurrentSource("I1", "0", "a", 1.0),
                new Resistor("R1", "a", "0", 1.0));

            var sim = new GminSteppingControlSimulation(
                "diag-throw",
                steps: 6,
                useDiagonal: true,
                (_, _) => throw new InvalidOperationException("simulated solver failure"));

            foreach (int _ in sim.Run(ckt)) { }

            Assert.That(sim.PostExceptionDiagonalIncrement, Is.EqualTo(0.0).Within(1e-15));
        }

        [Test]
        public void When_GminSteppingWithLargeConfiguredGmin_Expect_StartGminCapped()
        {
            var ckt = new Circuit(
                new CurrentSource("I1", "0", "a", 1.0),
                new Resistor("R1", "a", "0", 1.0));

            var sim = new GminSteppingControlSimulation(
                "gmin-cap",
                steps: 10,
                useDiagonal: false,
                (_, _) => true);
            sim.BiasingParameters.Gmin = 1e-6;

            foreach (int _ in sim.Run(ckt)) { }

            Assert.That(sim.Result, Is.True);
            Assert.That(sim.SeenGmin.First(), Is.LessThanOrEqualTo(1e-2 + 1e-15));
            Assert.That(sim.FinalIterationGmin, Is.EqualTo(1e-6).Within(1e-15));
        }

        [Test]
        public void When_GminSteppingHitsSteepTransition_Expect_AdaptiveBacktrackingRecovers()
        {
            var ckt = new Circuit(
                new CurrentSource("I1", "0", "a", 1.0),
                new Resistor("R1", "a", "0", 1.0));

            double lastGood = double.PositiveInfinity;
            var sim = new GminSteppingControlSimulation(
                "gmin-backtrack",
                steps: 4,
                useDiagonal: false,
                (gmin, _) =>
                {
                    // Reject any drop larger than 4x from the previous converged Gmin, forcing adaptive backtracking
                    if (!double.IsInfinity(lastGood) && gmin < lastGood / 4.0)
                        return false;
                    lastGood = gmin;
                    return true;
                });
            sim.BiasingParameters.Gmin = 1e-12;

            foreach (int _ in sim.Run(ckt)) { }

            Assert.That(sim.Result, Is.True);
            Assert.That(sim.FinalIterationGmin, Is.EqualTo(1e-12).Within(1e-20));
            Assert.That(sim.IterateCalls, Is.GreaterThan(6));
        }

        [Test]
        public void When_GminSteppingFailsOnFirstStep_Expect_NoWastedFinalIterateAndOriginalRestored()
        {
            var ckt = new Circuit(
                new CurrentSource("I1", "0", "a", 1.0),
                new Resistor("R1", "a", "0", 1.0));

            var sim = new GminSteppingControlSimulation(
                "gmin-fail-fast",
                steps: 6,
                useDiagonal: false,
                (_, _) => false);
            sim.BiasingParameters.Gmin = 1e-11;

            foreach (int _ in sim.Run(ckt)) { }

            Assert.That(sim.Result, Is.False);
            Assert.That(sim.IterateCalls, Is.EqualTo(1));
            Assert.That(sim.FinalIterationGmin, Is.EqualTo(1e-11).Within(1e-20));
        }
    }
}
