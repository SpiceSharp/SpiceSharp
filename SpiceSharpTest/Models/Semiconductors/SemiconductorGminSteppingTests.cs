using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using System;
using System.Collections.Generic;

namespace SpiceSharpTest.Models;

/// <summary>
/// Tests that all semiconductors use the conductance of gmin stepping over their junctions.
/// </summary>
[TestFixture]
public class SemiconductorGminSteppingTests
{
    private static (Component Component, IEntity Model, double Factor) CreateDevice(string type)
    {
        switch (type)
        {
            case "diode":
                return (new Diode("X1", "in", "0", "M"), new DiodeModel("M"), 1);
            case "bjt":
                // Gmin is a part of the transport currents, so the base only sees 1/Bf + 1/Br of it
                return (new BipolarJunctionTransistor("X1", "0", "in", "0", "0", "M"), new BipolarJunctionTransistorModel("M"), 1.01);
            case "jfet":
                return (new JFET("X1", "0", "in", "0", "M"), new JFETModel("M"), 2);
            case "mos1":
                return (new Mosfet1("X1", "0", "0", "0", "in", "M"), new Mosfet1Model("M"), 2);
            case "mos2":
                return (new Mosfet2("X1", "0", "0", "0", "in", "M"), new Mosfet2Model("M"), 2);
            default:
                var mosfet = new Mosfet3("X1") { Model = "M" };
                mosfet.Connect("0", "0", "0", "in");
                var model = new Mosfet3Model("M");
                if (type == "mos3-ngspice")
                    model.Parameters.Version = SpiceSharp.Components.Mosfets.Level3.ModelParameters.Versions.NgSpice;
                return (mosfet, model, 2);
        }
    }

    [Test]
    public void When_GminStepping_Expect_JunctionConductance(
        [Values("diode", "bjt", "jfet", "mos1", "mos2", "mos3", "mos3-ngspice")] string type)
    {
        // All junctions are reverse-biased by 1 V, so the current is mostly caused by Gmin (the rest is less than 1 pA)
        var (component, model, factor) = CreateDevice(type);
        var ckt = new Circuit(new VoltageSource("V1", "in", "0", -1.0), component, model);
        var op = new GminSteppingOP("op");
        op.RunToEnd(ckt);

        // One solution for each step, and a last one with the original Gmin
        Assert.That(op.Success, Is.True);
        Assert.That(op.Currents, Has.Count.EqualTo(12));
        for (int i = 0; i < op.Currents.Count; i++)
        {
            double expected = factor * Math.Max(1e-2 * Math.Pow(10.0, -i), 1e-12);
            Assert.That(op.Currents[i], Is.EqualTo(expected).Within(1e-6 * expected + 1e-12), $"Step {i}");
        }
    }

    /// <summary>
    /// An operating point analysis that only uses gmin stepping.
    /// </summary>
    private class GminSteppingOP : BiasingSimulation
    {
        private readonly RealPropertyExport _current;

        public List<double> Currents { get; } = [];

        public bool Success { get; private set; }

        public GminSteppingOP(string name)
            : base(name)
        {
            _current = new RealPropertyExport(this, "V1", "i");
        }

        protected override bool Iterate(int maxIterations)
        {
            bool success = base.Iterate(maxIterations);
            Currents.Add(_current.Value);
            return success;
        }

        protected override IEnumerable<int> Execute(int mask)
        {
            foreach (int exportType in base.Execute(mask))
                yield return exportType;
            Success = IterateGminStepping(BiasingParameters.DcMaxIterations, 10);
            yield return OP.ExportOperatingPoint;
        }
    }
}
