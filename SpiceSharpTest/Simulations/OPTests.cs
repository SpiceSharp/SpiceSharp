using NUnit.Framework;
using SpiceSharp.Algebra;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp;
using SpiceSharp.Components.ParallelComponents;
using SpiceSharp.Entities;
using SpiceSharp.Simulations.Base;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class OPTests
{
    [Test]
    public void When_OPRun_Expect_YieldFlags()
    {
        // Create the circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 10.0),
            new Resistor("R1", "in", "out", 10),
            new Capacitor("C1", "out", "0", 20)
        );

        // Create the transient analysis
        var tran = new OP("op 1");

        int flags = 0;
        foreach (int flag in tran.Run(ckt, mask: -1))
            flags |= flag;

        Assert.That(flags, Is.EqualTo(
            Simulation.BeforeSetup |
            Simulation.AfterSetup |
            Simulation.BeforeValidation |
            Simulation.AfterValidation |
            Simulation.BeforeExecute |
            Simulation.AfterExecute |
            Simulation.BeforeUnsetup |
            Simulation.AfterUnsetup |
            BiasingSimulation.BeforeTemperature |
            BiasingSimulation.AfterTemperature |
            OP.ExportOperatingPoint));
    }

    [Test]
    public void When_VoltageExportOnlyReference_Expect_NegativeVoltage()
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "a", "0", 3.0),
            new Resistor("R1", "a", "0", 1e3));

        var op = new OP("op 1");
        var export = new RealVoltageExport(op, default, "a");
        var expected = new RealVoltageExport(op, "0", "a");

        int points = 0;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            Assert.That(export.Value, Is.EqualTo(-3.0).Within(1e-9));
            Assert.That(export.Value, Is.EqualTo(expected.Value).Within(1e-12));
            points++;
        }
        Assert.That(points, Is.EqualTo(1));
    }

    [TestCase(0.0, 1e-2)]
    [TestCase(1e-12, 1e-2)]
    [TestCase(1e-9, 1e-2)]
    public void When_DiagonalGminStepping_Expect_InitialConductance(double gmin, double expectedConductance)
    {
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "a", 1.0),
            new Resistor("R1", "a", "0", 1e3));

        var op = new DiagonalGminOP("op 1");
        op.BiasingParameters.Gmin = gmin;
        var export = new RealVoltageExport(op, "a");

        // Track the first solution, which should be shunted by the largest conductance
        double first = 0.0;
        op.BeforeLoad += (sender, args) =>
        {
            if (first == 0.0)
                first = export.Value;
        };

        double final = 0.0;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            final = export.Value;

        double expected = 1.0 / (1e-3 + expectedConductance);
        Assert.That(first, Is.EqualTo(expected).Within(1e-6 * expected));
        Assert.That(final, Is.EqualTo(1e3).Within(1e-6));
        Assert.That(op.Success, Is.True);
    }

    [Test]
    public void When_DiagonalGminStepping_Expect_BranchEquationsUnchanged(
        [Values(SolverTypes.Automatic, SolverTypes.Klu)] SolverTypes solver)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "a", "0", 10.0),
            new VoltageSource("V2", "0", "b", 5.0),
            new VoltageSource("V3", "c", "b", 2.0),
            new Resistor("R1", "a", "d", 1e3),
            new Inductor("L1", "d", "e", 1e-3),
            new Resistor("R2", "e", "c", 1e3),
            new Resistor("R3", "e", "0", 1e3));

        var op = new DiagonalGminOP("op 1");
        op.BiasingParameters.Solver = solver;
        var a = new RealVoltageExport(op, "a");
        var b = new RealVoltageExport(op, "b");
        var cb = new RealVoltageExport(op, "c", "b");
        var de = new RealVoltageExport(op, "d", "e");

        // The conductances should only change the currents, not the voltages that are imposed
        int solutions = 0;
        op.BeforeLoad += (sender, args) =>
        {
            // Nothing has been solved yet the first time
            if (solutions++ == 0)
                return;
            Assert.That(a.Value, Is.EqualTo(10.0).Within(1e-9));
            Assert.That(b.Value, Is.EqualTo(-5.0).Within(1e-9));
            Assert.That(cb.Value, Is.EqualTo(2.0).Within(1e-9));
            Assert.That(de.Value, Is.EqualTo(0.0).Within(1e-9));
        };
        op.RunToEnd(ckt);
        Assert.That(op.Success, Is.True);
        Assert.That(solutions, Is.GreaterThan(10));
    }

    [TestCase(false, false, SolverTypes.Automatic)]
    [TestCase(true, false, SolverTypes.Automatic)]
    [TestCase(true, true, SolverTypes.Automatic)]
    [TestCase(false, false, SolverTypes.Klu)]
    [TestCase(true, false, SolverTypes.Klu)]
    [TestCase(true, true, SolverTypes.Klu)]
    public void When_SolutionNotANumber_Expect_Fallback(bool localSolver, bool parallel, SolverTypes solver)
    {
        // Normal iterations and gmin stepping overshoot to a voltage where the current is not a
        // number, only source stepping finds the solution
        IEntity[] entities = [
            new CurrentSource("I1", "0", "x", 2.0),
            new Resistor("Rx", "x", "0", 1e9),
            new LogarithmicLoad("N1", "x")
        ];
        var ckt = new Circuit(
            new VoltageSource("V1", "a", "0", 1.0),
            new Resistor("R1", "a", "0", 1e3));
        if (localSolver)
        {
            // The parent solver doesn't see the variable that is not a number
            var definition = new SubcircuitDefinition(new Circuit(entities)
            {
                new Resistor("R1", "p", "0", 1e3)
            }, "p");
            IEntity subcircuit = new Subcircuit("X1", definition, "a").SetParameter("localsolver", true);
            if (parallel)
            {
                subcircuit = new Parallel("P1", subcircuit)
                    .SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(
                        typeof(IConvergenceBehavior), new TPLBooleanAndWorkDistributor()));
            }
            ckt.Add(subcircuit);
        }
        else
        {
            foreach (var entity in entities)
                ckt.Add(entity);
        }

        var op = new OP("op 1");
        op.BiasingParameters.Solver = solver;
        Reference reference = parallel ? new[] { "P1", "X1", "x" } : localSolver ? new[] { "X1", "x" } : "x";
        var export = new RealVoltageExport(op, reference);

        var warnings = new List<string>();
        void AddWarning(object sender, WarningEventArgs args)
        {
            if (ReferenceEquals(sender, op))
                warnings.Add(args.Message);
        }

        int points = 0;
        SpiceSharpWarning.WarningGenerated += AddWarning;
        try
        {
            foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            {
                Assert.That(export.Value, Is.EqualTo(1.0 - Math.Exp(-2.0)).Within(1e-3));
                points++;
            }
        }
        finally
        {
            SpiceSharpWarning.WarningGenerated -= AddWarning;
        }
        Assert.That(points, Is.EqualTo(1));
        Assert.That(warnings, Has.Some.Contains("not a number"));
    }

    [Test]
    public void When_SolutionNotANumberWithoutFallback_Expect_Exception()
    {
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "x", 2.0),
            new Resistor("Rx", "x", "0", 1e9),
            new LogarithmicLoad("N1", "x"));

        // Without source stepping there is no way to find the solution
        var op = new OP("op 1");
        op.BiasingParameters.SourceSteps = 0;
        var ex = Assert.Throws<SpiceSharpException>(() => op.RunToEnd(ckt));
        Assert.That(ex.Message, Does.Contain("operating point"));
    }

    /// <summary>
    /// A load to ground with a current of -ln(1 - v), which is not a number for voltages above 1V.
    /// </summary>
    private class LogarithmicLoad(string name, string node) : Entity(name)
    {
        public override void CreateBehaviors(ISimulation simulation)
        {
            var behaviors = new BehaviorContainer(Name);
            behaviors.Add(new LoadBehavior(new BindingContext(this, simulation, behaviors), node));
            simulation.EntityBehaviors.Add(behaviors);
        }

        public override IEntity Clone() => (IEntity)MemberwiseClone();

        private class LoadBehavior : Behavior, IBiasingBehavior
        {
            private readonly IIterationSimulationState _iteration;
            private readonly IVariable<double> _variable;
            private readonly ElementSet<double> _elements;

            public LoadBehavior(IBindingContext context, string node)
                : base(context)
            {
                _iteration = context.GetState<IIterationSimulationState>();
                var state = context.GetState<IBiasingSimulationState>();
                _variable = state.GetSharedVariable(node);
                int index = state.Map[_variable];
                _elements = new ElementSet<double>(state.Solver, [new MatrixLocation(index, index)], [index]);
            }

            void IBiasingBehavior.Load()
            {
                double v = _iteration.Mode == IterationModes.Junction ? 0.0 : _variable.Value;
                double g = 1.0 / (1.0 - v);
                double i = -Math.Log(1.0 - v);
                _elements.Add(g, g * v - i);
            }
        }
    }

    /// <summary>
    /// An operating point analysis that only uses diagonal gmin stepping.
    /// </summary>
    private class DiagonalGminOP(string name) : BiasingSimulation(name)
    {
        public bool Success { get; private set; }

        protected override IEnumerable<int> Execute(int mask)
        {
            foreach (int exportType in base.Execute(mask))
                yield return exportType;
            Success = IterateDiagonalGminStepping(BiasingParameters.DcMaxIterations, 10);
            yield return OP.ExportOperatingPoint;
        }
    }
}
