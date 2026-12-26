using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Algebra;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.Variables;
using System;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for checking whether all nodes converged.
/// </summary>
[TestFixture]
public class NodeConvergenceTests
{
    /// <summary>
    /// A state with vectors that can be set directly.
    /// </summary>
    private class State : VariableDictionary<IVariable<double>>, IBiasingSimulationState
    {
        private readonly VariableMap _map;

        public ISparsePivotingSolver<double> Solver => null;
        public IVector<double> Solution { get; set; } = new DenseVector<double>(5);
        public IVector<double> OldSolution { get; set; } = new DenseVector<double>(5);
        public IVariableMap Map => _map;

        public State()
            : base(null)
        {
            _map = new VariableMap(new SolverVariable<double>(this, "0", 0, Units.Volt));
        }

        public IVariable<double> GetSharedVariable(string name) => CreatePrivateVariable(name, Units.Volt);

        public IVariable<double> CreatePrivateVariable(string name, IUnit unit)
        {
            int index = _map.Count;
            var result = new SolverVariable<double>(this, name, index, unit);
            _map.Add(result, index);
            return result;
        }
    }

    private static void Check(NodeConvergence convergence, IVariable expected, bool expectedNaN = false)
    {
        var actual = convergence.FindProblemVariable(out bool isNaN);
        Assert.Multiple(() =>
        {
            Assert.That(actual, Is.SameAs(expected));
            Assert.That(isNaN, Is.EqualTo(expectedNaN));
        });
    }

    [Test]
    public void When_VoltageAndCurrent_Expect_OwnTolerance()
    {
        var state = new State();
        var voltage = state.CreatePrivateVariable("v", Units.Volt);
        var current = state.CreatePrivateVariable("i", Units.Ampere);
        var parameters = new BiasingParameters { RelativeTolerance = 1e-3, VoltageTolerance = 1e-6, AbsoluteTolerance = 1e-12 };
        var convergence = new NodeConvergence(state, parameters);
        Check(convergence, null);

        // Small enough for a voltage, but not for a current
        state.Solution[1] = 1e-7;
        Check(convergence, null);
        state.Solution[2] = 1e-7;
        Check(convergence, current);

        // The first one is returned
        state.Solution[1] = 1e-5;
        Check(convergence, voltage);

        // Tolerances can change between checks
        parameters.VoltageTolerance = 1e-4;
        parameters.AbsoluteTolerance = 1e-4;
        Check(convergence, null);
    }

    [Test]
    public void When_NaN_Expect_IsNaN()
    {
        var state = new State();
        state.CreatePrivateVariable("a", Units.Volt);
        var b = state.CreatePrivateVariable("b", Units.Volt);
        var convergence = new NodeConvergence(state, new BiasingParameters());
        state.Solution[2] = double.NaN;
        Check(convergence, b, true);
    }

    [Test]
    public void When_VectorsAreSwapped_Expect_NewVectors()
    {
        // The simulation swaps the vectors for every iteration
        var state = new State();
        var a = state.CreatePrivateVariable("a", Units.Volt);
        var convergence = new NodeConvergence(state, new BiasingParameters());
        Check(convergence, null);
        state.Solution = new DenseVector<double>(5);
        state.Solution[1] = 1.0;
        Check(convergence, a);
        state.OldSolution = state.Solution;
        Check(convergence, null);
    }

    [Test]
    public void When_VariableIsAddedLater_Expect_Checked()
    {
        var state = new State();
        state.CreatePrivateVariable("a", Units.Volt);
        var convergence = new NodeConvergence(state, new BiasingParameters());
        Check(convergence, null);
        var b = state.CreatePrivateVariable("b", Units.Volt);
        state.Solution[2] = 1.0;
        Check(convergence, b);
    }

    [Test]
    public void When_NullArguments_Expect_Exception()
    {
        Assert.Throws<ArgumentNullException>(() => _ = new NodeConvergence(null, new BiasingParameters()));
        Assert.Throws<ArgumentNullException>(() => _ = new NodeConvergence(new State(), null));
    }
}
