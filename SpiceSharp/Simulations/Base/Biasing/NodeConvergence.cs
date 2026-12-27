using System;

namespace SpiceSharp.Simulations;

/// <summary>
/// Checks whether the nodes of a biasing simulation state converged to a solution.
/// </summary>
/// <remarks>
/// The nodes are stored in an array, which is only created again if variables were added to the state.
/// </remarks>
public class NodeConvergence
{
    private readonly IBiasingSimulationState _state;
    private readonly BiasingParameters _parameters;
    private Node[] _nodes = [];

    /// <summary>
    /// A node that needs to be checked.
    /// </summary>
    private readonly struct Node(IVariable variable, int index)
    {
        public readonly IVariable Variable = variable;
        public readonly int Index = index;
        public readonly bool IsVoltage = variable.Unit == Units.Volt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NodeConvergence"/> class.
    /// </summary>
    /// <param name="state">The biasing simulation state.</param>
    /// <param name="parameters">The parameters that contain the tolerances.</param>
    /// <exception cref="ArgumentNullException">Thrown if <paramref name="state"/> or <paramref name="parameters"/> is <c>null</c>.</exception>
    public NodeConvergence(IBiasingSimulationState state, BiasingParameters parameters)
    {
        _state = state.ThrowIfNull(nameof(state));
        _parameters = parameters.ThrowIfNull(nameof(parameters));
    }

    /// <summary>
    /// Finds the first variable that did not converge in the last iteration.
    /// </summary>
    /// <param name="isNaN">Is <c>true</c> if the solution of the returned variable is not a number (NaN).</param>
    /// <returns>
    /// The variable, or <c>null</c> if all variables converged.
    /// </returns>
    public IVariable FindProblemVariable(out bool isNaN)
    {
        if (_nodes.Length != _state.Map.Count)
            UpdateNodes();

        var solution = _state.Solution;
        var oldSolution = _state.OldSolution;
        double relativeTolerance = _parameters.RelativeTolerance;
        double voltageTolerance = _parameters.VoltageTolerance;
        double absoluteTolerance = _parameters.AbsoluteTolerance;
        foreach (var node in _nodes)
        {
            double n = solution[node.Index];
            double o = oldSolution[node.Index];
            if (double.IsNaN(n))
            {
                isNaN = true;
                return node.Variable;
            }

            double tol = relativeTolerance * Math.Max(Math.Abs(n), Math.Abs(o))
                + (node.IsVoltage ? voltageTolerance : absoluteTolerance);
            if (Math.Abs(n - o) > tol)
            {
                isNaN = false;
                return node.Variable;
            }
        }
        isNaN = false;
        return null;
    }

    /// <summary>
    /// Copies the nodes from the variable map.
    /// </summary>
    private void UpdateNodes()
    {
        _nodes = new Node[_state.Map.Count];
        int i = 0;
        foreach (var pair in _state.Map)
            _nodes[i++] = new Node(pair.Key, pair.Value);
    }
}
