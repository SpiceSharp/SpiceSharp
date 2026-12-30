using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiceSharpTest.Simulations;

/// <summary>
/// Tests for the device coverage of the <see cref="NoiseTransient"/> analysis: the thermal and shot
/// noise sources of a <see cref="Diode"/>, a <see cref="BipolarJunctionTransistor"/>, a
/// <see cref="JFET"/>, the three mosfet levels and the switches.
/// </summary>
/// <remarks>
/// <para>
/// Every device is biased by an ideal current source, which is noiseless, and loaded by a capacitor.
/// The node then has a single pole, so the injected power has a closed-form output variance and the
/// captured fraction of section 3 of the design applies unchanged.
/// </para>
/// <para>
/// The variances are Monte-Carlo estimates over a single sample path, so their relative standard
/// error is a few percent no matter how right the implementation is. The windows below are wide
/// enough for that and still far narrower than the mistakes they guard against - a missing band
/// limit, a two-sided density, a thermal law where a shot law belongs, or a missing factor 2/3.
/// </para>
/// </remarks>
[TestFixture]
public class NoiseTransientDeviceTests
{
    private const double Capacitance = 1e-9;
    private const double BiasCurrent = 1e-3;
    private const int Seed = 0x5EED;

    /// <summary>
    /// The output variance of a node of conductance <paramref name="conductance"/> and capacitance
    /// <see cref="Capacitance"/>, driven by a total one-sided noise density
    /// <paramref name="density"/> that is band-limited to <paramref name="maximumFrequency"/>.
    /// </summary>
    private static double ExpectedVariance(double density, double conductance, double maximumFrequency, int order)
    {
        double unbanded = density / (4.0 * conductance * Capacitance);
        double pole = PoleFrequency(conductance);
        double a = maximumFrequency, b = pole;
        double captured = order == 1 ?
            a / (a + b) :
            a * (b + (2.0 * a)) / (2.0 * (a + b) * (a + b));
        return unbanded * captured;
    }

    /// <summary>
    /// The pole of the node, in Hz.
    /// </summary>
    private static double PoleFrequency(double conductance)
        => conductance / (2.0 * Math.PI * Capacitance);

    /// <summary>
    /// Builds time parameters that resolve the pole of the node 20 times per time constant, and that
    /// run for <paramref name="timeConstants"/> of them.
    /// </summary>
    private static Trapezoidal CreateTimeParameters(double conductance, int timeConstants)
    {
        double tau = 1.0 / (2.0 * Math.PI * PoleFrequency(conductance));
        return new Trapezoidal
        {
            InitialStep = tau / 20.0,
            MaxStep = tau / 20.0,
            StopTime = tau * timeConstants,

            // The injected process is rough, so the truncation error estimator would otherwise keep
            // cutting the timestep. These tests are about the injected power, not about step control.
            LteRelTol = 1e-1,
            LteAbsTol = 1e-1,
            ChargeTolerance = 1e-9
        };
    }

    /// <summary>
    /// Reads a property of an entity at the noiseless operating point.
    /// </summary>
    private static double OperatingPoint(IEntityCollection ckt, string entity, string property)
    {
        var op = new OP("op");
        op.RunToEnd(ckt);
        return op.EntityBehaviors[entity].GetProperty<double>(property);
    }

    /// <summary>
    /// Runs a simulation and returns the timestep-weighted mean and variance of the output node,
    /// ignoring the first tenth of the run.
    /// </summary>
    /// <remarks>
    /// The nodes of these circuits sit at a bias of a few volts while the noise on them is of the
    /// order of a microvolt, so <c>E[v^2] - E[v]^2</c> cancels away every significant digit of the
    /// answer. Everything is therefore accumulated relative to the first sample, which brings the
    /// summands down to the scale of the quantity being measured.
    /// </remarks>
    private static (double Mean, double Variance) Measure(NoiseTransient tran, IEntityCollection ckt, string node)
    {
        double burnIn = tran.TimeParameters.StopTime / 10.0;
        double weight = 0.0, sum = 0.0, squares = 0.0, previousTime = 0.0, reference = double.NaN;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            double time = tran.Time;
            double dt = time - previousTime;
            previousTime = time;
            if (time < burnIn)
                continue;

            double v = tran.GetVoltage(node);
            if (double.IsNaN(reference))
                reference = v;
            v -= reference;

            weight += dt;
            sum += dt * v;
            squares += dt * v * v;
        }
        Assert.That(weight, Is.GreaterThan(0.0));
        double mean = sum / weight;
        return (reference + mean, (squares / weight) - (mean * mean));
    }

    private static NoiseTransient CreateSimulation(double conductance, int order, int timeConstants = 5000)
    {
        var tran = new NoiseTransient("tran", CreateTimeParameters(conductance, timeConstants));
        tran.NoiseParameters.MaximumNoiseFrequency = 2.0 * PoleFrequency(conductance);
        tran.NoiseParameters.BandLimitOrder = order;
        tran.NoiseParameters.Seed = Seed;
        return tran;
    }

    private static Circuit CreateDiodeCircuit(double seriesResistance = 0.0)
    {
        var model = new DiodeModel("DM");
        if (seriesResistance > 0.0)
            model.SetParameter("rs", seriesResistance);
        return new Circuit(
            new CurrentSource("I1", "0", "out", BiasCurrent),
            new Diode("D1", "out", "0", "DM"),
            new Capacitor("C1", "out", "0", Capacitance),
            model);
    }

    /// <summary>
    /// A bipolar transistor with its base tied to its collector, so that the whole bias current runs
    /// into a single node.
    /// </summary>
    private static Circuit CreateDiodeConnectedBipolarCircuit()
    {
        var q = new BipolarJunctionTransistor("Q1") { Model = "QM" };
        q.Connect("out", "out", "0", "0");
        return new Circuit(
            new CurrentSource("I1", "0", "out", BiasCurrent),
            q,
            new Capacitor("C1", "out", "0", Capacitance),
            new BipolarJunctionTransistorModel("QM"));
    }

    /// <summary>
    /// A JFET with its gate tied to its drain. The threshold voltage is positive to have the channel
    /// saturated, and the gate junctions are too small to carry any current of importance.
    /// </summary>
    private static Circuit CreateDiodeConnectedJFETCircuit()
        => new(
            new CurrentSource("I1", "0", "out", BiasCurrent),
            new JFET("J1", "out", "out", "0", "JM"),
            new Capacitor("C1", "out", "0", Capacitance),
            new JFETModel("JM")
                .SetParameter("vto", 0.1)
                .SetParameter("beta", 1e-2)
                .SetParameter("is", 1e-18));

    /// <summary>
    /// A mosfet with its gate tied to its drain, so that the node it drives has a conductance of
    /// <c>gm + gds</c> and the channel noise of <c>4kT*(2/3)*gm</c> charges it.
    /// </summary>
    private static Circuit CreateDiodeConnectedMosfetCircuit(int level)
    {
        IComponent mosfet = level switch
        {
            1 => new Mosfet1("M1") { Model = "MM" },
            2 => new Mosfet2("M1") { Model = "MM" },
            _ => new Mosfet3("M1") { Model = "MM" }
        };
        mosfet.Connect("out", "out", "0", "0");

        IEntity model = level switch
        {
            1 => new Mosfet1Model("MM"),
            2 => new Mosfet2Model("MM"),
            _ => new Mosfet3Model("MM")
        };
        model.SetParameter("kp", 1e-3);
        model.SetParameter("vto", 1.0);

        return new Circuit(
            new CurrentSource("I1", "0", "out", BiasCurrent),
            mosfet,
            new Capacitor("C1", "out", "0", Capacitance),
            model);
    }

    /// <summary>
    /// Creates a switch with the name "S1" between the output and ground, with everything that is
    /// needed to control it. The switch is on if the control waveform is above 0.5.
    /// </summary>
    private static Circuit CreateSwitchCircuit(bool currentControlled, IWaveformDescription control, double ron, double roff)
    {
        if (currentControlled)
        {
            return new Circuit(
                new CurrentSource("Ic", "0", "c", control),
                new VoltageSource("Vc", "c", "0", 0.0),
                new CurrentSwitch("S1", "out", "0", "Vc") { Model = "SM" },
                new CurrentSwitchModel("SM")
                    .SetParameter("it", 0.5)
                    .SetParameter("ron", ron)
                    .SetParameter("roff", roff));
        }
        return new Circuit(
            new VoltageSource("Vc", "c", "0", control),
            new VoltageSwitch("S1", "out", "0", "c", "0", "SM"),
            new VoltageSwitchModel("SM")
                .SetParameter("vt", 0.5)
                .SetParameter("ron", ron)
                .SetParameter("roff", roff));
    }

    private static Pwl CreateConstant(double value)
        => new() { Points = [new(0.0, value), new(1.0, value)] };

    [Test]
    [TestCase(1)]
    [TestCase(2)]
    public void When_Diode_Expect_ShotNoiseVariance(int order)
    {
        // A current-biased diode loaded by a capacitor. Its shot noise is 2*q*I and the node it
        // charges has a conductance gd, so the output variance is q*Vte/(2*C) - half of the kT/C
        // that the thermal noise of a resistor of the same conductance would give.
        var ckt = CreateDiodeCircuit();
        double gd = OperatingPoint(ckt, "D1", "gd");
        double current = OperatingPoint(ckt, "D1", "id");
        double density = 2.0 * Constants.Charge * Math.Abs(current);

        var tran = CreateSimulation(gd, order);
        double expected = ExpectedVariance(density, gd, tran.NoiseParameters.MaximumNoiseFrequency, order);

        var (mean, variance) = Measure(tran, ckt, "out");
        Assert.Multiple(() =>
        {
            // The bias point moves with the noise, so the mean is not the noiseless solution. It has
            // to stay within a fraction of a standard deviation of it all the same.
            Assert.That(mean - OperatingPoint(ckt, "D1", "v"),
                Is.EqualTo(0.0).Within(0.15 * Math.Sqrt(expected)), "mean");
            Assert.That(variance, Is.EqualTo(expected).Within(12.0).Percent, "variance");
        });
    }

    [Test]
    public void When_DiodeConnectedBipolar_Expect_ShotNoiseVariance()
    {
        // The two shot noise sources of a bipolar transistor inject 2*q*(Ic + Ib) into a node whose
        // conductance is gpi + gm + go, which for an ideal transistor is exactly (Ic + Ib)/Vt again.
        var ckt = CreateDiodeConnectedBipolarCircuit();
        double conductance = OperatingPoint(ckt, "Q1", "gpi") +
            OperatingPoint(ckt, "Q1", "gm") +
            OperatingPoint(ckt, "Q1", "go");
        double density = 2.0 * Constants.Charge *
            (Math.Abs(OperatingPoint(ckt, "Q1", "ic")) + Math.Abs(OperatingPoint(ckt, "Q1", "ib")));

        var tran = CreateSimulation(conductance, 2);
        double expected = ExpectedVariance(density, conductance, tran.NoiseParameters.MaximumNoiseFrequency, 2);

        var (_, variance) = Measure(tran, ckt, "out");
        Assert.That(variance, Is.EqualTo(expected).Within(12.0).Percent);
    }

    [Test]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void When_DiodeConnectedMosfet_Expect_ChannelNoiseVariance(int level)
    {
        // The channel noise of a mosfet is the thermal noise of 2/3 of its transconductance, so a
        // diode-connected mosfet without channel-length modulation charges its load to (2/3)*kT/C.
        var ckt = CreateDiodeConnectedMosfetCircuit(level);
        double gm = OperatingPoint(ckt, "M1", "gm");
        double conductance = gm + OperatingPoint(ckt, "M1", "gds");
        double density = 4.0 * Constants.Boltzmann * Constants.ReferenceTemperature * (2.0 / 3.0) * gm;

        var tran = CreateSimulation(conductance, 2);
        double expected = ExpectedVariance(density, conductance, tran.NoiseParameters.MaximumNoiseFrequency, 2);

        var (_, variance) = Measure(tran, ckt, "out");
        Assert.That(variance, Is.EqualTo(expected).Within(12.0).Percent);
    }

    [Test]
    public void When_DiodeConnectedJFET_Expect_ChannelNoiseVariance()
    {
        // The channel noise of a JFET is the thermal noise of 2/3 of its transconductance
        var ckt = CreateDiodeConnectedJFETCircuit();
        double gm = OperatingPoint(ckt, "J1", "gm");
        double conductance = gm + OperatingPoint(ckt, "J1", "gds");
        double density = 4.0 * Constants.Boltzmann * Constants.ReferenceTemperature * (2.0 / 3.0) * gm;

        var tran = CreateSimulation(conductance, 2);
        double expected = ExpectedVariance(density, conductance, tran.NoiseParameters.MaximumNoiseFrequency, 2);

        var (_, variance) = Measure(tran, ckt, "out");
        Assert.That(variance, Is.EqualTo(expected).Within(12.0).Percent);
    }

    [Test]
    public void When_Diode_Expect_NoiseDensities()
    {
        // The densities that the device hands to its sources have to be the ones of its own
        // operating point: 4kTG for the series resistance and 2q|I| for the junction current.
        var ckt = CreateDiodeCircuit(10.0);
        double gd = OperatingPoint(ckt, "D1", "gd");
        var tran = CreateSimulation(gd, 2, timeConstants: 20);
        var behavior = RunAndGetBehavior(tran, ckt, "D1");

        double expectedThermal = 4.0 * Constants.Boltzmann * Constants.ReferenceTemperature * 0.1;
        double expectedShot = 2.0 * Constants.Charge *
            Math.Abs(tran.EntityBehaviors["D1"].GetProperty<double>("id"));

        Assert.Multiple(() =>
        {
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rs").NoiseDensity,
                Is.EqualTo(expectedThermal).Within(1e-6).Percent, "rs");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("id").NoiseDensity,
                Is.EqualTo(expectedShot).Within(0.1).Percent, "id");
            Assert.That(behavior.NoiseDensity, Is.GreaterThan(0.0), "total");
        });
    }

    [Test]
    public void When_Bipolar_Expect_NoiseDensities()
    {
        var ckt = CreateDiodeConnectedBipolarCircuit();
        ckt["QM"].SetParameter("rb", 10.0);
        ckt["QM"].SetParameter("rc", 20.0);
        ckt["QM"].SetParameter("re", 5.0);
        double conductance = OperatingPoint(ckt, "Q1", "gpi") + OperatingPoint(ckt, "Q1", "gm");
        var tran = CreateSimulation(conductance, 2, timeConstants: 20);
        var behavior = RunAndGetBehavior(tran, ckt, "Q1");

        double kt = Constants.Boltzmann * Constants.ReferenceTemperature;
        Assert.Multiple(() =>
        {
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rc").NoiseDensity,
                Is.EqualTo(4.0 * kt / 20.0).Within(1e-6).Percent, "rc");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("re").NoiseDensity,
                Is.EqualTo(4.0 * kt / 5.0).Within(1e-6).Percent, "re");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rb").NoiseDensity,
                Is.GreaterThan(0.0), "rb");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("ic").NoiseDensity,
                Is.EqualTo(2.0 * Constants.Charge *
                    Math.Abs(tran.EntityBehaviors["Q1"].GetProperty<double>("ic"))).Within(0.1).Percent, "ic");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("ib").NoiseDensity,
                Is.EqualTo(2.0 * Constants.Charge *
                    Math.Abs(tran.EntityBehaviors["Q1"].GetProperty<double>("ib"))).Within(0.1).Percent, "ib");
        });
    }

    [Test]
    public void When_BipolarParallelMultiplier_Expect_NoiseDensities()
    {
        // The currents and conductances of the device are the total of all transistors, and every
        // density is m times the one of a single transistor. The flicker noise exponent is not 1,
        // because the multiplier has to scale the density and not the current inside the power.
        const double m = 4.0;
        var ckt = CreateDiodeConnectedBipolarCircuit();
        ckt["Q1"].SetParameter("m", m);
        ckt["QM"].SetParameter("rb", 10.0);
        ckt["QM"].SetParameter("rc", 20.0);
        ckt["QM"].SetParameter("re", 5.0);
        ckt["QM"].SetParameter("kf", 1e-14);
        ckt["QM"].SetParameter("af", 1.5);
        double conductance = OperatingPoint(ckt, "Q1", "gpi") + OperatingPoint(ckt, "Q1", "gm");
        var tran = CreateSimulation(conductance, 2, timeConstants: 20);
        var behavior = RunAndGetBehavior(tran, ckt, "Q1");

        double kt = Constants.Boltzmann * Constants.ReferenceTemperature;
        double ic = Math.Abs(tran.EntityBehaviors["Q1"].GetProperty<double>("ic"));
        double ib = Math.Abs(tran.EntityBehaviors["Q1"].GetProperty<double>("ib"));
        Assert.Multiple(() =>
        {
            Assert.That(ic + ib, Is.EqualTo(BiasCurrent).Within(1.0).Percent, "bias");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rc").NoiseDensity,
                Is.EqualTo(m * 4.0 * kt / 20.0).Within(1e-6).Percent, "rc");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rb").NoiseDensity,
                Is.EqualTo(m * 4.0 * kt / 10.0).Within(1e-6).Percent, "rb");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("re").NoiseDensity,
                Is.EqualTo(m * 4.0 * kt / 5.0).Within(1e-6).Percent, "re");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("ic").NoiseDensity,
                Is.EqualTo(2.0 * Constants.Charge * ic).Within(0.1).Percent, "ic");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("ib").NoiseDensity,
                Is.EqualTo(2.0 * Constants.Charge * ib).Within(0.1).Percent, "ib");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("flicker").NoiseDensity,
                Is.EqualTo(m * 1e-14 * Math.Pow(ib / m, 1.5)).Within(0.1).Percent, "flicker");
        });
    }

    [Test]
    public void When_JFET_Expect_NoiseDensities([Values(1.0, 4.0)] double m, [Values(1.0, 2.0)] double area)
    {
        // The drain current is that of all parallel transistors, while the flicker noise density is
        // m times the one of a single transistor.
        var ckt = CreateDiodeConnectedJFETCircuit();
        ckt["J1"].SetParameter("m", m);
        ckt["J1"].SetParameter("area", area);
        ckt["JM"].SetParameter("rd", 20.0);
        ckt["JM"].SetParameter("rs", 5.0);
        ckt["JM"].SetParameter("kf", 1e-14);
        ckt["JM"].SetParameter("af", 1.5);
        double gm = OperatingPoint(ckt, "J1", "gm");
        var tran = CreateSimulation(gm, 2, timeConstants: 20);
        var behavior = RunAndGetBehavior(tran, ckt, "J1");

        double kt = Constants.Boltzmann * Constants.ReferenceTemperature;
        Assert.Multiple(() =>
        {
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rd").NoiseDensity,
                Is.EqualTo(m * area * 4.0 * kt / 20.0).Within(1e-6).Percent, "rd");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rs").NoiseDensity,
                Is.EqualTo(m * area * 4.0 * kt / 5.0).Within(1e-6).Percent, "rs");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("id").NoiseDensity,
                Is.EqualTo(4.0 * kt * (2.0 / 3.0) * gm).Within(0.5).Percent, "id");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("flicker").NoiseDensity,
                Is.EqualTo(m * 1e-14 * Math.Pow(BiasCurrent / m, 1.5)).Within(0.5).Percent, "flicker");
        });
    }

    [Test]
    public void When_JFET_Expect_NoiseDensitiesOfNoiseAnalysis()
    {
        // The current through the device is fixed, so without capacitors the gain of each noise source
        // to the output only depends on the resistances and the conductances of the channel.
        const double frequency = 10.0, m = 4.0;
        var ckt = CreateDiodeConnectedJFETCircuit();
        ckt["J1"].SetParameter("m", m);
        ckt["JM"].SetParameter("lambda", 0.1);
        ckt["JM"].SetParameter("rd", 20.0);
        ckt["JM"].SetParameter("rs", 5.0);
        ckt["JM"].SetParameter("kf", 1e-14);
        ckt["JM"].SetParameter("af", 1.5);
        double gm = OperatingPoint(ckt, "J1", "gm"), gds = OperatingPoint(ckt, "J1", "gds");
        var gains = new Dictionary<string, double>
        {
            ["rd"] = 20.0 / m * gds / (gm + gds),
            ["rs"] = 5.0 / m,
            ["id"] = 1.0 / (gm + gds),
            ["flicker"] = 1.0 / (gm + gds)
        };

        var behavior = RunAndGetBehavior(CreateSimulation(gm, 2, timeConstants: 20), ckt, "J1");
        var expected = gains.ToDictionary(p => p.Key,
            p => behavior.GetProperty<ITimeNoiseSource>(p.Key).NoiseDensity * p.Value * p.Value);
        expected["flicker"] /= frequency;

        ckt.Remove("C1");
        var noise = new Noise("noise", "I1", "out", new[] { frequency });
        foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
        {
            Assert.Multiple(() =>
            {
                foreach (var pair in expected)
                {
                    Assert.That(noise.EntityBehaviors["J1"].GetProperty<INoiseSource>(pair.Key).OutputNoiseDensity,
                        Is.EqualTo(pair.Value).Within(0.5).Percent, pair.Key);
                }
            });
        }
    }

    [Test]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void When_Mosfet_Expect_NoiseDensities(int level)
    {
        var ckt = CreateDiodeConnectedMosfetCircuit(level);
        ckt["MM"].SetParameter("rd", 20.0);
        ckt["MM"].SetParameter("rs", 5.0);
        double conductance = OperatingPoint(ckt, "M1", "gm") + OperatingPoint(ckt, "M1", "gds");
        var tran = CreateSimulation(conductance, 2, timeConstants: 20);
        var behavior = RunAndGetBehavior(tran, ckt, "M1");

        double kt = Constants.Boltzmann * Constants.ReferenceTemperature;
        double expectedChannel = 4.0 * kt * (2.0 / 3.0) *
            Math.Abs(tran.EntityBehaviors["M1"].GetProperty<double>("gm"));
        Assert.Multiple(() =>
        {
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rd").NoiseDensity,
                Is.EqualTo(4.0 * kt / 20.0).Within(1e-6).Percent, "rd");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("rs").NoiseDensity,
                Is.EqualTo(4.0 * kt / 5.0).Within(1e-6).Percent, "rs");
            Assert.That(behavior.GetProperty<ITimeNoiseSource>("id").NoiseDensity,
                Is.EqualTo(expectedChannel).Within(0.5).Percent, "id");
        });
    }

    [Test]
    public void When_MosfetParallelMultiplier_Expect_FlickerNoiseDensity(
        [Values(1, 2, 3)] int level, [Values(1.0, 1.5)] double af)
    {
        // The drain current is that of all parallel transistors, while the flicker noise density is
        // m times the one of a single transistor.
        const double m = 4.0, width = 10e-6, length = 2e-6, tox = 20e-9, kf = 1e-25;
        var ckt = CreateDiodeConnectedMosfetCircuit(level);
        ckt["M1"].SetParameter("m", m);
        ckt["M1"].SetParameter("w", width);
        ckt["M1"].SetParameter("l", length);
        ckt["MM"].SetParameter("tox", tox);
        ckt["MM"].SetParameter("kf", kf);
        ckt["MM"].SetParameter("af", af);
        double conductance = OperatingPoint(ckt, "M1", "gm") + OperatingPoint(ckt, "M1", "gds");
        var tran = CreateSimulation(conductance, 2, timeConstants: 20);
        var behavior = RunAndGetBehavior(tran, ckt, "M1");

        double cox = 3.9 * 8.854214871e-12 / tox;
        double expected = m * kf * Math.Pow(BiasCurrent / m, af) / (width * length * cox * cox);
        Assert.That(behavior.GetProperty<ITimeNoiseSource>("flicker").NoiseDensity,
            Is.EqualTo(expected).Within(1.0).Percent);
    }

    [Test]
    [TestCase("D1")]
    [TestCase("Q1")]
    [TestCase("J1")]
    [TestCase("S1")]
    [TestCase("M1", 1)]
    [TestCase("M1", 2)]
    [TestCase("M1", 3)]
    public void When_Rerun_Expect_SameInitialNoise(string name, int level = 0)
    {
        // The densities of these devices follow from the operating point, so they have to be known
        // as soon as there is one. Otherwise the sources are silent at t = 0 in the first run, and
        // start from the densities that the previous run ended with in any other run.
        var ckt = name switch
        {
            "D1" => CreateDiodeCircuit(),
            "Q1" => CreateDiodeConnectedBipolarCircuit(),
            "J1" => CreateDiodeConnectedJFETCircuit(),
            "S1" => new Circuit(CreateSwitchCircuit(false, CreateConstant(1.0), 25.0, 1e6))
            {
                new Capacitor("C1", "out", "0", Capacitance)
            },
            _ => CreateDiodeConnectedMosfetCircuit(level)
        };
        var tran = CreateSimulation(BiasCurrent / Constants.Vt0, 2, 10);
        const int mask = Transient.ExportOperatingPoint | Transient.ExportTransient;

        (double Density, double Current)[] Collect(IEnumerable<int> run)
            => [.. run.Select(_ =>
            {
                var behavior = tran.EntityBehaviors[name].GetValue<ITimeNoiseBehavior>();
                return (behavior.NoiseDensity, behavior.Current);
            })];

        var first = Collect(tran.Run(ckt, mask));
        var second = Collect(tran.Rerun(mask));

        // The node barely moves, so the density at the operating point is also that of the last timepoint
        Assert.Multiple(() =>
        {
            Assert.That(first[0].Density, Is.EqualTo(first[^1].Density).Within(1.0).Percent, "density");
            Assert.That(first[0].Current, Is.Not.Zero, "current");
            Assert.That(second.Select(p => p.Density), Is.EqualTo(first.Select(p => p.Density)).Within(0.1).Percent, "density of the rerun");
            Assert.That(second.Select(p => p.Current), Is.EqualTo(first.Select(p => p.Current)).Within(0.1).Percent, "current of the rerun");
        });
    }

    [Test]
    public void When_Switch_Expect_ThermalNoiseOfResistor([Values] bool currentControlled, [Values] bool on)
    {
        // The temperature is not the default one, because switches have to follow the simulation
        const double ron = 1e3, roff = 1e5, m = 2.0, temperature = 400.0;
        double conductance = m / (on ? ron : roff);
        var ckt = CreateSwitchCircuit(currentControlled, CreateConstant(on ? 1.0 : 0.0), ron, roff);
        ckt["S1"].SetParameter("m", m);
        ckt.Add(new Capacitor("C1", "out", "0", Capacitance));

        var reference = CreateSimulation(conductance, 2, 20);
        reference.BiasingParameters.Temperature = temperature;
        var resistor = RunAndGetBehavior(reference, new Circuit(
            new Resistor("R1", "out", "0", 1.0 / conductance),
            new Capacitor("C1", "out", "0", Capacitance)), "R1");

        var tran = CreateSimulation(conductance, 2);
        tran.BiasingParameters.Temperature = temperature;
        double density = 4.0 * Constants.Boltzmann * temperature * conductance;
        double expected = ExpectedVariance(density, conductance, tran.NoiseParameters.MaximumNoiseFrequency, 2);
        var (_, variance) = Measure(tran, ckt, "out");
        double actualDensity = tran.EntityBehaviors["S1"].GetValue<ITimeNoiseBehavior>().NoiseDensity;

        Assert.Multiple(() =>
        {
            Assert.That(resistor.NoiseDensity, Is.EqualTo(density).Within(1e-6).Percent, "resistor");
            Assert.That(actualDensity, Is.EqualTo(density).Within(1e-6).Percent, "density");
            Assert.That(variance, Is.EqualTo(expected).Within(12.0).Percent, "variance");
        });
    }

    [Test]
    public void When_SwitchToggles_Expect_NoiseOfState([Values] bool currentControlled)
    {
        // The noise current has to follow the state at the timepoint itself. If the noise current of
        // the on state is still there when the switch opens, it causes a large spike over the off
        // resistance: a factor sqrt(roff / ron) larger than the noise of the off resistance.
        const double ron = 1.0, roff = 1e6, frequency = 1e6;
        var ckt = CreateSwitchCircuit(currentControlled,
            new Pulse(0.0, 1.0, 1e-5, 1e-7, 1e-7, 1e-5, 2e-5), ron, roff);
        var tran = new NoiseTransient("tran", new Trapezoidal { InitialStep = 1e-7, MaxStep = 1e-7, StopTime = 2e-4 });
        tran.NoiseParameters.MaximumNoiseFrequency = frequency;
        tran.NoiseParameters.Seed = Seed;

        double kt = Constants.Boltzmann * Constants.ReferenceTemperature;
        bool previous = false;
        int opened = 0, closed = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            var behaviors = tran.EntityBehaviors["S1"];
            bool state = behaviors.GetProperty<bool>("state");
            var behavior = behaviors.GetValue<ITimeNoiseBehavior>();
            if (state != previous)
            {
                if (state)
                    closed++;
                else
                    opened++;
            }
            previous = state;

            // The band limit is at most pi/2 times the maximum frequency, and 6 sigma leaves enough margin
            double resistance = state ? ron : roff;
            double limit = 6.0 * Math.Sqrt(4.0 * kt * resistance * frequency * Math.PI / 2.0);
            double voltage = tran.GetVoltage("out");
            Assert.That(behavior.NoiseDensity, Is.EqualTo(4.0 * kt / resistance).Within(1e-6).Percent, $"density at {tran.Time} s");
            Assert.That(Math.Abs(voltage), Is.LessThan(limit), $"voltage at {tran.Time} s");

            // The first point is the operating point, which does not have any noise
            if (tran.Time > 0.0)
                Assert.That(voltage, Is.EqualTo(-behavior.Current * resistance).Within(1e-9), $"current at {tran.Time} s");
        }
        Assert.That(opened, Is.GreaterThan(5));
        Assert.That(closed, Is.GreaterThan(5));
    }

    [Test]
    public void When_CustomNoiseSource_Expect_SpecifiedDensity()
    {
        // A density that a device outside the framework supplies through its own subclass of
        // TimeNoiseCurrentSource, injected on top of the thermal noise of the resistor that sets the
        // pole. Both are white and independent, so their powers add and the output is 3 times kT/C.
        const double resistance = 1e3;
        double conductance = 1.0 / resistance;
        double thermal = 4.0 * Constants.Boltzmann * Constants.ReferenceTemperature * conductance;

        var ckt = new Circuit(
            new Resistor("R1", "out", "0", resistance),
            new Capacitor("C1", "out", "0", Capacitance),
            new NoiseInjector("N1", "out", "0", 2.0 * thermal));

        var tran = CreateSimulation(conductance, 2);
        double expected = ExpectedVariance(3.0 * thermal, conductance,
            tran.NoiseParameters.MaximumNoiseFrequency, 2);

        var (_, variance) = Measure(tran, ckt, "out");
        Assert.That(variance, Is.EqualTo(expected).Within(12.0).Percent);
    }

    /// <summary>
    /// Runs a simulation to the end and returns the transient noise behavior of an entity, so that
    /// the densities of the last probed timepoint can be compared against the operating point that
    /// they were computed from.
    /// </summary>
    private static ITimeNoiseBehavior RunAndGetBehavior(NoiseTransient tran, IEntityCollection ckt, string name)
    {
        tran.RunToEnd(ckt);
        return tran.EntityBehaviors[name].GetValue<ITimeNoiseBehavior>();
    }
}
