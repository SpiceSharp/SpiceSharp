using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Algebra;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Components.ParallelComponents;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Models;

[TestFixture]
public class SimpleParallelTests : Framework
{
    [Test]
    public void When_ParallelSolverClear_Expect_DirectElements()
    {
        var parent = new SparseRealSolver();
        var location = new MatrixLocation(1, 1);
        var matrixElement = parent.GetElement(location);
        var vectorElement = parent.GetElement(1);

        // Only the first one can have direct access to the element
        ISparsePivotingSolver<double> solver = new ParallelSolver<double>(parent);
        Assert.That(solver.GetElement(location), Is.SameAs(matrixElement));
        Assert.That(solver.GetElement(location), Is.Not.SameAs(matrixElement));
        Assert.That(solver.GetElement(1), Is.SameAs(vectorElement));
        Assert.That(solver.GetElement(1), Is.Not.SameAs(vectorElement));

        solver.Clear();
        Assert.That(solver.GetElement(location), Is.SameAs(matrixElement));
        Assert.That(solver.GetElement(1), Is.SameAs(vectorElement));
    }

    [TestCaseSource(typeof(SimpleParallelTests), nameof(WorkDistributor))]
    public void When_ParallelBiasingLoadOp_Expect_Reference(IWorkDistributor workDistributor)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Parallel("PC1",
                new Resistor("R1", "in", "out", 1e3),
                new Resistor("R2", "out", "0", 1e3))
                .SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IBiasingBehavior), workDistributor))
            );

        var op = new OP("op");
        var exports = new IExport<double>[] { new RealVoltageExport(op, "out") };
        double[] references = [0.5];
        AnalyzeOp(op, ckt, exports, references);
        DestroyExports(exports);
    }

    [TestCaseSource(typeof(SimpleParallelTests), nameof(BoolWorkDistributor))]
    public void When_ParallelConvergenceOp_Expect_Reference(IWorkDistributor<bool> workDistributor)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Parallel("PC1",
                new Resistor("R1", "in", "out", 1e3),
                new Resistor("R2", "out", "0", 1e3))
                .SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IConvergenceBehavior), workDistributor)));

        var op = new OP("op");
        var exports = new IExport<double>[] { new RealVoltageExport(op, "out") };
        double[] references = [0.5];
        AnalyzeOp(op, ckt, exports, references);
        DestroyExports(exports);
    }

    [TestCaseSource(typeof(SimpleParallelTests), nameof(WorkDistributor))]
    public void When_ParallelAcLoadAc_Expect_Reference(IWorkDistributor workDistributor)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0).SetParameter("acmag", 1.0),
            new Parallel("PC1",
                new Resistor("R1", "in", "out", 1e3),
                new Capacitor("C1", "out", "0", 1e-6))
                .SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IFrequencyBehavior), workDistributor))
            );

        var ac = new AC("ac", new DecadeSweep(1, 1e6, 2));
        var exports = new IExport<Complex>[] { new ComplexVoltageExport(ac, "out") };
        var references = new Func<double, Complex>[] { f => 1.0 / (1.0 + new Complex(0.0, f * 2e-3 * Math.PI)) };
        AnalyzeAC(ac, ckt, exports, references);
        DestroyExports(exports);
    }

    [TestCaseSource(typeof(SimpleParallelTests), nameof(WorkDistributor))]
    public void When_ParallelBiasingLoadTransient_Expect_Reference(IWorkDistributor workDistributor)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Parallel("PC1",
                new Resistor("R1", "in", "out", 1e3),
                new Capacitor("C1", "out", "0", 1e-6))
                .SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IBiasingBehavior), workDistributor)));

        var tran = new Transient("tran", 1e-7, 10e-6);
        var exports = new IExport<double>[] { new RealVoltageExport(tran, "out") };
        var references = new Func<double, double>[] { time => 1.0 };
        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [TestCaseSource(typeof(SimpleParallelTests), nameof(WorkDistributor))]
    public void When_ParallelTransientInitTransient_Expect_Reference(IWorkDistributor workDistributor)
    {
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Parallel("PC1",
                new Resistor("R1", "in", "out", 1e3),
                new Capacitor("C1", "out", "0", 1e-6),
                new Capacitor("C2", "out", "0", 1e-6))
                .SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(ITimeBehavior), workDistributor)));

        var tran = new Transient("tran", 1e-7, 10e-6);
        var exports = new IExport<double>[] { new RealVoltageExport(tran, "out") };
        var references = new Func<double, double>[] { time => 1.0 };
        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_ParallelAcceptTransient_Expect_AcceptInOrder()
    {
        // Accepting a timepoint can change the breakpoints of the integration method, which is shared by all behaviors.
        // This can only go wrong sometimes, so check that the work distributor isn't used instead.
        var distributor = new TrackingWorkDistributor();
        var entities = new List<AcceptRecorder>();
        var accepted = new List<string>();
        for (int i = 0; i < 4; i++)
            entities.Add(new AcceptRecorder($"A{i}", distributor, accepted));
        var parallel = new Parallel("PC1", entities);
        parallel.Parameters.WorkDistributors[typeof(IAcceptBehavior)] = distributor;
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0),
            new Resistor("R1", "in", "0", 1e3),
            parallel);

        var tran = new Transient("tran", 1e-7, 1e-6);
        foreach (int _ in tran.Run(ckt))
        { }

        Assert.That(accepted, Is.Not.Empty);
        for (int i = 0; i < accepted.Count; i++)
            Assert.That(accepted[i], Is.EqualTo($"A{i % entities.Count}"));
        foreach (var entity in entities)
        {
            Assert.That(entity.DistributedAccepts, Is.Zero);
            Assert.That(entity.DistributedProbes, Is.GreaterThan(0));
        }
    }

    /// <summary>
    /// A work distributor that keeps track of whether it is executing methods.
    /// </summary>
    private class TrackingWorkDistributor : IWorkDistributor
    {
        public bool IsExecuting { get; private set; }

        public void Execute(IReadOnlyList<Action> methods)
        {
            IsExecuting = true;
            foreach (var method in methods)
                method();
            IsExecuting = false;
        }

        public R Execute<R>(IReadOnlyList<Func<R>> methods) => throw new NotSupportedException();
    }

    /// <summary>
    /// An entity that counts how many times its timepoints are probed and accepted by a work distributor.
    /// </summary>
    private class AcceptRecorder(string name, TrackingWorkDistributor distributor, List<string> accepted) : Entity(name)
    {
        private class AcceptBehavior(AcceptRecorder parent) : Behavior(parent.Name), IAcceptBehavior
        {
            void IAcceptBehavior.Probe()
            {
                if (parent._distributor.IsExecuting)
                    parent.DistributedProbes++;
            }

            void IAcceptBehavior.Accept()
            {
                parent._accepted.Add(Name);
                if (parent._distributor.IsExecuting)
                    parent.DistributedAccepts++;
            }
        }

        private readonly TrackingWorkDistributor _distributor = distributor;
        private readonly List<string> _accepted = accepted;

        public int DistributedProbes { get; private set; }

        public int DistributedAccepts { get; private set; }

        public override void CreateBehaviors(ISimulation simulation)
            => simulation.EntityBehaviors.Add(new BehaviorContainer(Name) { new AcceptBehavior(this) });

        public override IEntity Clone() => new AcceptRecorder(Name, _distributor, _accepted);
    }

    [TestCaseSource(typeof(SimpleParallelTests), nameof(WithoutEntities))]
    public void When_ParallelWithoutEntities_Expect_Reference(Func<Parallel> factory)
    {
        // The parallel component should not have any effect, also not on validation
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 1.0).SetParameter("acmag", 1.0),
            new Resistor("R1", "in", "out", 1e3),
            new Resistor("R2", "out", "0", 1e3),
            factory());

        var op = new OP("op");
        var opExports = new IExport<double>[] { new RealVoltageExport(op, "out") };
        AnalyzeOp(op, ckt, opExports, [0.5]);
        DestroyExports(opExports);

        var ac = new AC("ac", new DecadeSweep(1, 1e3, 1));
        var acExports = new IExport<Complex>[] { new ComplexVoltageExport(ac, "out") };
        AnalyzeAC(ac, ckt, acExports, new Func<double, Complex>[] { f => 0.5 });
        DestroyExports(acExports);

        var tran = new Transient("tran", 1e-7, 10e-6);
        var tranExports = new IExport<double>[] { new RealVoltageExport(tran, "out") };
        AnalyzeTransient(tran, ckt, tranExports, new Func<double, double>[] { time => 0.5 });
        DestroyExports(tranExports);
    }

    /// <summary>
    /// Creates a nonlinear circuit that is split into a few subcircuits, which are run in parallel.
    /// </summary>
    /// <param name="localSolver">If <c>true</c>, the subcircuits have a local solver.</param>
    /// <param name="type">The kind of local solver.</param>
    /// <returns>The circuit.</returns>
    private static Circuit CreatePartitionedCircuit(bool localSolver, SolverTypes type)
    {
        const int partitions = 4;
        const int sections = 25;
        var subcircuits = new List<IEntity>();
        for (int i = 0; i < partitions; i++)
        {
            var entities = new Circuit(new DiodeModel("DM1").SetParameter("is", 1e-14));
            for (int k = 0; k < sections; k++)
            {
                string left = k == 0 ? "a" : $"n{k}";
                string right = k == sections - 1 ? "b" : $"n{k + 1}";
                entities.Add(new Resistor($"R{k}", left, $"m{k}", 10.0 + i));
                entities.Add(new Inductor($"L{k}", $"m{k}", right, 1e-8));
                entities.Add(new Capacitor($"C{k}", right, "0", 1e-12));
                entities.Add(new Diode($"D{k}", right, $"d{k}", "DM1"));
                entities.Add(new Resistor($"Rd{k}", $"d{k}", "0", 1e4));
            }
            subcircuits.Add(new Subcircuit($"X{i}", new SubcircuitDefinition(entities, "a", "b"), $"p{i}", $"p{i + 1}")
                .SetParameter("localsolver", localSolver)
                .SetParameter("localsolver.type", type));
        }

        var parallel = new Parallel("PC1", subcircuits);
        var distributor = new TPLWorkDistributor();
        foreach (var behavior in new[] { typeof(IBiasingBehavior), typeof(IBiasingUpdateBehavior), typeof(IFrequencyBehavior), typeof(IFrequencyUpdateBehavior) })
            parallel.SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(behavior, distributor));
        parallel.SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IConvergenceBehavior), new TPLBooleanAndWorkDistributor()));

        return new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(1.0, 3.0, 1e-9, 1e-9, 1e-9, 2e-8, 5e-8)).SetParameter("acmag", 1.0),
            new Resistor("Rs", "in", "p0", 50.0),
            parallel,
            new Resistor("Rl", $"p{partitions}", "0", 1e3));
    }

    [Test]
    public void When_ParallelLocalSolvers_Expect_NonLocal([Values] SolverTypes simulationType, [Values] SolverTypes localType)
    {
        List<double> Run(Circuit ckt, SolverTypes type)
        {
            var values = new List<double>();
            string[] path = ["PC1", "X2", "n10"];

            var op = new OP("op");
            op.BiasingParameters.Solver = type;
            op.BiasingParameters.RelativeTolerance = 1e-9;
            op.BiasingParameters.VoltageTolerance = 1e-10;
            var opExport = new RealVoltageExport(op, path);
            foreach (int _ in op.Run(ckt))
                values.AddRange([op.GetVoltage("p4"), opExport.Value]);

            // Fixed timesteps, so that the results can be compared directly
            var tran = new Transient("tran", new FixedTrapezoidal { Step = 5e-10, StopTime = 5e-8 });
            tran.BiasingParameters.Solver = type;
            tran.BiasingParameters.RelativeTolerance = 1e-9;
            tran.BiasingParameters.VoltageTolerance = 1e-10;
            var tranExport = new RealVoltageExport(tran, path);
            foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
                values.AddRange([tran.GetVoltage("p4"), tranExport.Value]);

            var ac = new AC("ac", new DecadeSweep(1e3, 1e9, 3));
            ac.BiasingParameters.Solver = type;
            ac.BiasingParameters.RelativeTolerance = 1e-9;
            ac.BiasingParameters.VoltageTolerance = 1e-10;
            ac.FrequencyParameters.Solver = type;
            var acOut = new ComplexVoltageExport(ac, "p4");
            var acExport = new ComplexVoltageExport(ac, path);
            foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
                values.AddRange([acOut.Value.Real, acOut.Value.Imaginary, acExport.Value.Real, acExport.Value.Imaginary]);
            return values;
        }

        var expected = Run(CreatePartitionedCircuit(false, localType), SolverTypes.Sparse);
        var actual = Run(CreatePartitionedCircuit(true, localType), simulationType);
        Assert.That(expected.Count, Is.GreaterThan(200));
        Assert.That(actual, Is.EqualTo(expected).Within(1e-7));
    }

    [Test]
    public void TestParallelSolve()
    {
        // Raised by sudsy - GitHub discussion #225
        // Modified
        int childCircuits = 72;
        int parentCircuits = 28;
        double I01 = 0.00000000001;
        int m1 = 1;
        int ILbase = 8;
        double ILvary = 0.1;
        double Rs = 0.0025;
        int Rsh = 150;

        var r = new Random(); // Should be declared at the topmost level
        var parallelComponents = new List<IEntity>();

        for (int parentCircuitIndex = 0; parentCircuitIndex < parentCircuits; parentCircuitIndex++)
        {
            string parentCircuitID = "ParentCircuit_" + parentCircuitIndex.ToString();
            string parentN1 = parentCircuitIndex.ToString() + "_" + "0";
            string parentN2 = parentCircuitIndex.ToString() + "_" + "1";
            string parentN3 = (parentCircuitIndex + 1).ToString() + "_" + "0";

            var parentEntities = new List<IEntity>();

            for (int childIndex = 0; childIndex < childCircuits; childIndex++)
            {
                string childCircuitID = "Child_" + childIndex.ToString();
                string Node1 = "CN_" + childIndex.ToString();
                string Node2 = "CN_" + (childIndex + 1).ToString();

                var scDef = new SubcircuitDefinition(new EntityCollection(), ["posTerm", "negTerm"]);

                var diodeModel = new DiodeModel("J1Diode");
                diodeModel.Parameters.SaturationCurrent = I01;
                diodeModel.Parameters.EmissionCoefficient = m1;
                scDef.Entities.Add(diodeModel);
                var newDiode = new Diode("D1", "1", "negTerm", "J1Diode");
                scDef.Entities.Add(newDiode);
                double IL = ILbase + (ILvary * r.NextDouble()) - (ILvary * r.NextDouble());
                scDef.Entities.Add(new CurrentSource("iL", "negTerm", "1", IL));
                scDef.Entities.Add(new Resistor("RS", "1", "posTerm", Rs));
                scDef.Entities.Add(new Resistor("RSH", "1", "negTerm", Rsh));

                var scCircuit = new Subcircuit(childCircuitID, scDef, [Node1, Node2]);
                parentEntities.Add(scCircuit);
            }

            parentEntities.Add(new VoltageSource("Vterm1", "CN_0", "parent_terminal_pos", 0));
            parentEntities.Add(new VoltageSource("Vterm2", "CN_" + (childCircuits).ToString(), "parent_terminal_neg", 0));

            var newSubCircuitParentDef = new SubcircuitDefinition(new EntityCollection(), ["parent_terminal_pos", "parent_terminal_neg"]);

            foreach (var item in parentEntities)
            {
                newSubCircuitParentDef.Entities.Add(item);
            }

            var newSubCircuit = new Subcircuit(parentCircuitID, newSubCircuitParentDef, [parentN2, parentN3]);
            newSubCircuit.Parameters.LocalSolver = true;
            parallelComponents.Add(newSubCircuit);
            parallelComponents.Add(new Resistor("R" + parentCircuitIndex.ToString(), parentN1, parentN2, 1));
        }

        string lastNodeName = parentCircuits.ToString() + "_" + "0";
        parallelComponents.Add(new VoltageSource("Vterm1", "0_0", "parallel_terminal_pos", 0));
        parallelComponents.Add(new VoltageSource("Vterm2", lastNodeName, "parallel_terminal_neg", 0));

        var solveCirc = new Circuit();
        var newParallel = new Parallel("PL1", parallelComponents);
        var workDistributor = new TPLWorkDistributor();
        newParallel.SetParameter("workdistributor", new KeyValuePair<Type, IWorkDistributor>(typeof(IBiasingBehavior), workDistributor));
        solveCirc.Add(newParallel);

        // Ground the negative lead (will not work without something grounded)
        solveCirc.Add(new Resistor("Rgnd", "parallel_terminal_neg", "0", 0));
        // Define the vterm for solving
        solveCirc.Add(new VoltageSource("vterm", "parallel_terminal_pos", "parallel_terminal_neg", 0));

        var dc = new DC("DC1", "vterm", 0, parentCircuits * 55, parentCircuits * 55 / 100);

        var currentExport = new RealCurrentExport(dc, "vterm");

        double maxPower = 0.0;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (int _ in dc.Run(solveCirc))
        {
            double input = dc.GetVoltage("parallel_terminal_pos");
            double output = currentExport.Value;

            double power = input * output;
            if (power > maxPower)
            {
                maxPower = power;
            }
        }
        watch.Stop();
        Assert.That(maxPower, Is.Not.EqualTo(0.0));
    }

    public static IEnumerable<TestCaseData> WithoutEntities
    {
        get
        {
            yield return new TestCaseData((Func<Parallel>)(() => new Parallel("PC1"))).SetArgDisplayNames("name only");
            yield return new TestCaseData((Func<Parallel>)(() => new Parallel("PC1", (IEntity[])null))).SetArgDisplayNames("null array");
            yield return new TestCaseData((Func<Parallel>)(() => new Parallel("PC1", (IEnumerable<IEntity>)null))).SetArgDisplayNames("null enumerable");
            yield return new TestCaseData((Func<Parallel>)(() => new Parallel("PC1", new List<IEntity>()))).SetArgDisplayNames("empty");
        }
    }

    public static IEnumerable<TestCaseData> WorkDistributor
    {
        get
        {
            yield return new TestCaseData(null);
            yield return new TestCaseData(new TPLWorkDistributor());
        }
    }

    public static IEnumerable<TestCaseData> BoolWorkDistributor
    {
        get
        {
            yield return new TestCaseData(null);
            yield return new TestCaseData(new TPLBooleanAndWorkDistributor());
        }
    }
}
