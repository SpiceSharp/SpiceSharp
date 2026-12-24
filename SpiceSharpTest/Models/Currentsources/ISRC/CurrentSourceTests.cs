using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Components;
using SpiceSharp.Simulations;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Models;

[TestFixture]
public class CurrentSourceTests : Framework
{
    /// <summary>
    /// Creates a circuit with a resistor and a voltage source which is connected to IN
    /// node and a ground node
    /// </summary>
    static Circuit CreateResistorCircuit(double current, double resistance)
    {
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "IN", current),
            new Resistor("R1", "IN", "0", resistance));
        return ckt;
    }

    [Test]
    public void When_ResistorOP_Expect_Reference()
    {
        /*
         * A circuit contains a current source 10A and resistor 1000 Ohms
         * The test verifies that after OP simulation:
         * 1) a current through resistor is 10A
         * 2) the voltage across the current source is 1000V
         */
        var ckt = CreateResistorCircuit(10, 1.0e3);

        // Create simulation, exports and references
        var op = new OP("op");
        var exports = new IExport<double>[2];
        exports[0] = new RealPropertyExport(op, "I1", "v");
        exports[1] = new RealPropertyExport(op, "R1", "i");
        double[] references =
        [
            -10.0e3,
            10
        ];

        // Run test
        AnalyzeOp(op, ckt, exports, references);
        DestroyExports(exports);
    }

    /// <summary>
    /// Create a circuit with a current source and N resistors in series to ground
    /// </summary>
    /// <param name="count">Number of resistors to ground</param>
    /// <param name="current">Current (A)</param>
    /// <param name="resistance">Resistance (Ohm)</param>
    /// <returns></returns>
    static Circuit CreateResistorsInSeriesCircuit(int count, double current, double resistance)
    {
        Assert.That(count > 1);
        var ckt = new Circuit(
            new CurrentSource("I1", "IN", "0", current),
            new Resistor("R1", "IN", "B1", resistance),
            new Resistor($"R{count}", $"B{count - 1}", "0", resistance)
            );
        for (int i = 2; i <= count - 1; i++)
        {
            ckt.Add(new Resistor($"R{i}", $"B{i - 1}", $"B{i}", resistance));
        }
        return ckt;
    }

    [Test]
    public void When_SeriesResistorOP_Expect_Reference()
    {
        /*
         * A circuit contains a current source 100A and 500 resistor 1000 Ohms
         * The test verifies that after OP simulation:
         * 1) a current through each resistor is 100A
         * 2) a voltage across the current source is 500000V (currentInAmp * resistanceInOhms * resistorCount)
         */
        int currentInAmp = 100;
        int resistanceInOhms = 10;
        int resistorCount = 500;
        var ckt = CreateResistorsInSeriesCircuit(resistorCount, currentInAmp, resistanceInOhms);
        var op = new OP("op");

        // Create exports
        var exports = new List<IExport<double>>();
        for (int i = 1; i <= resistorCount; i++)
            exports.Add(new RealPropertyExport(op, $"R{i}", "i"));
        exports.Add(new RealPropertyExport(op, "I1", "v"));

        // Add references
        var references = new List<double>();
        for (int i = 1; i <= resistorCount; i++)
            references.Add(-100);
        references.Add(-currentInAmp * resistanceInOhms * resistorCount);

        // Run test
        AnalyzeOp(op, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_ResistorTransient_Expect_NoException()
    {
        // Found by Marcin Golebiowski
        var ckt = new Circuit(
            new CurrentSource("I1", "1", "0", new Pulse(0, 6, 3.69e-6, 41e-9, 41e-9, 3.256e-6, 6.52e-6)),
            new Resistor("R1", "1", "0", 10.0)
        );

        var tran = new Transient("tran", 1e-8, 1e-5);
        tran.Run(ckt);
    }

    [Test]
    public void When_Cloned_Expect_Reference()
    {
        // Let's check cloning of entities here.
        var isrc = (CurrentSource)new CurrentSource("I1", "A", "B", 1.0)
            .SetParameter("ac", new double[] { 1.0, 2.0 })
            .SetParameter("waveform", new Pulse(0.0, 1.0, 1e-9, 1e-8, 1e-7, 1e-6, 1e-5));

        // Clone the entity
        var clone = (CurrentSource)isrc.Clone();

        // Change some stuff (should not be reflected in the clone)
        isrc.GetProperty<IWaveformDescription>("waveform").SetParameter("v2", 2.0);

        // Check
        Assert.That(clone.Name, Is.EqualTo(isrc.Name));
        var origNodes = isrc.Nodes;
        var cloneNodes = clone.Nodes;
        Assert.That(cloneNodes[0], Is.EqualTo(origNodes[0]));
        Assert.That(cloneNodes[1], Is.EqualTo(origNodes[1]));
        var waveform = (Pulse)clone.GetProperty<IWaveformDescription>("waveform");
        Assert.That(waveform.InitialValue, Is.EqualTo(0.0).Within(1e-12));
        Assert.That(waveform.PulsedValue, Is.EqualTo(1.0).Within(1e-12));
        Assert.That(isrc.GetProperty<IWaveformDescription>("waveform").GetProperty<double>("v2"), Is.EqualTo(2.0));
        Assert.That(waveform.GetProperty<double>("v2"), Is.EqualTo(1.0));
        Assert.That(waveform.GetProperty<double>("per"), Is.EqualTo(1e-5).Within(1e-12));
    }

    [Test]
    public void When_ParallelMultiplier_Expect_Reference()
    {
        var ckt_ref = new Circuit(
            new CurrentSource("I1", "out", "0", 1.0),
            new CurrentSource("I2", "out", "0", 1.0),
            new Resistor("R1", "out", "0", 1.0));
        var ckt_act = new Circuit(
            new CurrentSource("I1", "out", "0", 1.0)
                .SetParameter("m", 2.0),
            new Resistor("R1", "out", "0", 1.0));

        var op = new OP("op");
        var exports = new[] { new RealVoltageExport(op, "out") };
        Compare(op, ckt_ref, ckt_act, exports);
        DestroyExports(exports);
    }

    [Test]
    public void When_ParallelMultiplierAC_Expect_Reference()
    {
        var ckt_ref = new Circuit(
            new CurrentSource("I1", "ref", "0", 1.0)
                .SetParameter("ac", new[] { 1.0, 1.0 }),
            new CurrentSource("I2", "ref", "0", 1.0)
                .SetParameter("ac", new[] { 1.0, 1.0 }),
            new Resistor("R1", "ref", "0", 1.0));
        var ckt_act = new Circuit(
            new CurrentSource("I1", "ref", "0", 1.0)
                .SetParameter("ac", new[] { 1.0, 1.0 })
                .SetParameter("m", 2.0),
            new Resistor("R1", "ref", "0", 1.0));

        var op = new OP("op");
        var exports = new[] { new RealVoltageExport(op, "ref") };
        Compare(op, ckt_ref, ckt_act, exports);
        DestroyExports(exports);
    }

    [Test]
    public void When_WaveformWithoutDcValue_Expect_WaveformValue()
    {
        // Without a DC value, the starting value of the waveform is used, just like for voltage sources
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "i", new Sine(2.0, 1.0, 1e3)),
            new Resistor("R1", "i", "0", 1.0),
            new VoltageSource("V1", "v", "0", new Sine(2.0, 1.0, 1e3)));

        var op = new OP("op");
        var exports = new IExport<double>[]
        {
            new RealPropertyExport(op, "I1", "i"),
            new RealVoltageExport(op, "i"),
            new RealVoltageExport(op, "v")
        };
        AnalyzeOp(op, ckt, exports, [2.0, 2.0, 2.0]);
        DestroyExports(exports);
    }

    [Test]
    public void When_WaveformWithDcValue_Expect_DcValue()
    {
        // An explicit DC value has priority over the waveform, even if it is 0
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "a", new Sine(2.0, 1.0, 1e3))
                .SetParameter("dc", 0.0),
            new CurrentSource("I2", "0", "b", new Sine(2.0, 1.0, 1e3))
                .SetParameter("dc", 3.0),
            new Resistor("R1", "a", "0", 1.0),
            new Resistor("R2", "b", "0", 1.0));

        var op = new OP("op");
        var exports = new IExport<double>[]
        {
            new RealVoltageExport(op, "a"),
            new RealVoltageExport(op, "b")
        };
        AnalyzeOp(op, ckt, exports, [0.0, 3.0]);
        DestroyExports(exports);
    }

    [Test]
    public void When_WaveformSourceStepping_Expect_ScaledWaveform()
    {
        // Source stepping should also ramp up waveforms for the operating point of a transient analysis
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "a", new Sine(2.0, 0.0, 1e3)),
            new Resistor("R1", "a", "0", 1.0));

        // Skip everything but source stepping
        var tran = new Transient("tran", 1e-6, 1e-5);
        tran.BiasingParameters.NoOperatingPointIterate = true;
        tran.BiasingParameters.GminSteps = 0;
        tran.BiasingParameters.SourceSteps = 4;

        // Track the different values that are loaded for the operating point
        var source = new RealPropertyExport(tran, "I1", "i");
        var output = new RealVoltageExport(tran, "a");
        var loaded = new List<double>();
        void Track(object sender, LoadStateEventArgs args)
        {
            if (loaded.Count == 0 || loaded[^1] != source.Value)
                loaded.Add(source.Value);
        }
        tran.AfterLoad += Track;

        bool isOperatingPoint = true;
        foreach (int _ in tran.Run(ckt, Transient.ExportOperatingPoint | Transient.ExportTransient))
        {
            if (isOperatingPoint)
            {
                Assert.That(loaded, Is.EqualTo(new[] { 0.0, 0.5, 1.0, 1.5, 2.0 }).Within(1e-12));
                isOperatingPoint = false;
            }

            // The waveform should not be scaled anymore after source stepping
            Assert.That(output.Value, Is.EqualTo(2.0).Within(1e-9));
        }
        Assert.That(isOperatingPoint, Is.False);
        tran.AfterLoad -= Track;
    }

    [Test]
    public void When_ParallelMultiplierProperties_Expect_Total()
    {
        // The reported current and power should match what the rest of the circuit receives
        var ckt = new Circuit(
            new CurrentSource("I1", "0", "out", 2.0)
                .SetParameter("ac", new[] { 1.0, 90.0 })
                .SetParameter("m", 3.0),
            new Resistor("R1", "out", "0", 2.0));

        var op = new OP("op");
        var exports = new[] { new RealPropertyExport(op, "I1", "i"), new RealPropertyExport(op, "I1", "p") };
        AnalyzeOp(op, ckt, exports, [6.0, 72.0]);
        DestroyExports(exports);

        var ac = new AC("ac", new DecadeSweep(1, 100, 1));
        var complexExports = new[] { new ComplexPropertyExport(ac, "I1", "i"), new ComplexPropertyExport(ac, "I1", "p") };
        AnalyzeAC(ac, ckt, complexExports, new Func<double, Complex>[] { _ => new Complex(0.0, 3.0), _ => 18.0 });
        DestroyExports(complexExports);
    }
}
