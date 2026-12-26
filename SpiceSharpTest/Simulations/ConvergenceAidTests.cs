using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Algebra;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System.Linq;

namespace SpiceSharpTest.Simulations;

[TestFixture]
public class ConvergenceAidTests
{
    private const int _nodes = 6;

    /// <summary>
    /// Creates a resistor ladder that is driven by a voltage source at node "n0".
    /// </summary>
    private static Circuit CreateLadder()
    {
        var ckt = new Circuit(new VoltageSource("V1", "n0", "0", 1.0));
        for (int i = 1; i < _nodes; i++)
        {
            ckt.Add(new Resistor($"R{i}", $"n{i - 1}", $"n{i}", 1e3));
            ckt.Add(new Resistor($"Rg{i}", $"n{i}", "0", 1e3 * i));
        }
        return ckt;
    }

    [TestCase(SolverTypes.Sparse, "n0", true)]
    [TestCase(SolverTypes.Sparse, "n1", false)]
    [TestCase(SolverTypes.Sparse, "n3", false)]
    [TestCase(SolverTypes.Klu, "n0", true)]
    [TestCase(SolverTypes.Klu, "n1", false)]
    [TestCase(SolverTypes.Klu, "n3", false)]
    public void When_Aid_Expect_OnlyVoltagesInRowCleared(SolverTypes solverType, string node, bool hasCurrent)
    {
        var op = new OP("op");
        op.BiasingParameters.Solver = solverType;
        int points = 0;
        foreach (int _ in op.Run(CreateLadder(), OP.ExportOperatingPoint))
        {
            // The rows and columns are reordered at this point
            var state = op.GetState<IBiasingSimulationState>();
            var solver = state.Solver;
            var aid = new ConvergenceAid(state.GetSharedVariable(node), state, 2.0);
            int row = state.Map[state.GetSharedVariable(node)];

            // Elements that are created after the convergence aid also have to be cleared
            solver.GetElement(new MatrixLocation(row, state.Map[state.GetSharedVariable("n5")]));
            for (int r = 1; r <= solver.Size; r++)
            {
                for (int c = 1; c <= solver.Size; c++)
                {
                    var elt = solver.FindElement(new MatrixLocation(r, c));
                    if (elt != null)
                        elt.Value = 5.0;
                }
            }

            aid.Aid();

            double diagonal = hasCurrent ? 1e10 : 1.0;
            Assert.That(solver[row], Is.EqualTo(2.0 * diagonal));
            foreach (var pair in state.Map.Where(p => p.Value > 0))
            {
                for (int r = 1; r <= solver.Size; r++)
                {
                    var elt = solver.FindElement(new MatrixLocation(r, pair.Value));
                    if (elt == null)
                        continue;
                    double expected = 5.0;
                    if (r == row && pair.Value == row)
                        expected = diagonal;
                    else if (r == row && pair.Key.Unit == Units.Volt)
                        expected = 0.0;
                    Assert.That(elt.Value, Is.EqualTo(expected), $"Row {r}, column {pair.Value}");
                }
            }
            points++;
        }
        Assert.That(points, Is.EqualTo(1));
    }

    [TestCase(SolverTypes.Sparse)]
    [TestCase(SolverTypes.Klu)]
    public void When_Nodesets_Expect_SameSolution(SolverTypes solverType)
    {
        double[] Solve(bool useNodesets)
        {
            var op = new OP("op");
            op.BiasingParameters.Solver = solverType;
            if (useNodesets)
            {
                op.BiasingParameters.Nodesets["0"] = 1.0;
                for (int i = 0; i < _nodes; i++)
                    op.BiasingParameters.Nodesets[$"n{i}"] = 3.0 - i;
            }
            double[] result = null;
            foreach (int _ in op.Run(CreateLadder(), OP.ExportOperatingPoint))
                result = [.. Enumerable.Range(0, _nodes).Select(i => op.GetVoltage($"n{i}"))];
            return result;
        }

        Assert.That(Solve(true), Is.EqualTo(Solve(false)).Within(1e-9));
    }
}
