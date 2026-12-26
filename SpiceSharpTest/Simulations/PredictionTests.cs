using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Linq;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for the solution that is predicted for truncating timesteps based on the node voltages.
/// </summary>
[TestFixture]
public class PredictionTests
{
    /// <summary>
    /// A trapezoidal method that exposes the prediction.
    /// </summary>
    private class PredictingTrapezoidal : Trapezoidal
    {
        public Func<double> Prediction { get; private set; }

        public override IIntegrationMethod Create(IBiasingSimulationState state)
        {
            var instance = new PredictingInstance(this, state);
            Prediction = () => instance.InputPrediction;
            return instance;
        }

        private class PredictingInstance(Trapezoidal parameters, IBiasingSimulationState state) : Instance(parameters, state)
        {
            public double InputPrediction => Prediction[State.Map.First(p => p.Key.Name == "in").Value];
        }
    }

    /// <summary>
    /// A Gear method that exposes the prediction.
    /// </summary>
    private class PredictingGear : Gear
    {
        public Func<double> Prediction { get; private set; }

        public override IIntegrationMethod Create(IBiasingSimulationState state)
        {
            var instance = new PredictingInstance(this, state);
            Prediction = () => instance.InputPrediction;
            return instance;
        }

        private class PredictingInstance(Gear parameters, IBiasingSimulationState state) : Instance(parameters, state)
        {
            public double InputPrediction => Prediction[State.Map.First(p => p.Key.Name == "in").Value];
        }
    }

    private static void CheckPrediction(SpiceMethod method, Func<double> prediction)
    {
        method.InitialStep = 1e-5;
        method.StopTime = 1e-3;

        // The input is a straight line, which can be predicted exactly
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0.0, 1.0, 0.0, 1e-2, 1e-2, 1.0, 2.0)),
            new Resistor("R1", "in", "out", 1e3),
            new Capacitor("C1", "out", "0", 1e-7));
        var tran = new Transient("tran", method);

        method.TruncateNodes = true;
        foreach (int _ in tran.Run(ckt)) { }
        Assert.That(tran.GetVoltage("in"), Is.EqualTo(0.1).Within(1e-9));
        Assert.That(prediction(), Is.EqualTo(0.1).Within(1e-9));

        // Nothing needs the prediction
        method.TruncateNodes = false;
        foreach (int _ in tran.Rerun()) { }
        Assert.That(prediction(), Is.Zero);
    }

    [Test]
    public void When_Trapezoidal_Expect_PredictionOnlyForNodeTruncation()
    {
        var method = new PredictingTrapezoidal();
        CheckPrediction(method, () => method.Prediction());
    }

    [Test]
    public void When_Gear_Expect_PredictionOnlyForNodeTruncation()
    {
        var method = new PredictingGear();
        CheckPrediction(method, () => method.Prediction());
    }
}
