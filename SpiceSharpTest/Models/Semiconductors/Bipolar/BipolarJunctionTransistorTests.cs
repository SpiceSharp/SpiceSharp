using NUnit.Framework;
using SpiceSharp;
using SpiceSharp.Behaviors;
using SpiceSharp.Components;
using SpiceSharp.Entities;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpiceSharpTest.Models;

[TestFixture]
public class BipolarJunctionTransistorTests : Framework
{
    BipolarJunctionTransistor CreateBJT(string name,
        string c, string b, string e, string subst,
        string model)
    {
        // Create the transistor
        var bjt = new BipolarJunctionTransistor(name, c, b, e, subst, model);
        return bjt;
    }

    BipolarJunctionTransistorModel CreateBJTModel(string name, string parameters)
    {
        var bjtmodel = new BipolarJunctionTransistorModel(name);
        ApplyParameters(bjtmodel, parameters);
        return bjtmodel;
    }

    [Test]
    public void When_SimpleDC_Expect_Spice3f5Reference()
    {
        /*
         * BJT connect to only voltage sources
         * The current through the base and collector has to match the reference
         * The reference was simulated using Spice 3f5.
         */
        // Build circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "b", "0", 0),
            new VoltageSource("V2", "c", "0", 0),
            CreateBJT("Q1", "c", "b", "0", "0", "mjd44h11"),
            CreateBJTModel("mjd44h11", string.Join(" ",
                "IS = 1.45468e-14 BF = 135.617 NF = 0.85 VAF = 10",
                "IKF = 5.15565 ISE = 2.02483e-13 NE = 3.99964 BR = 13.5617",
                "NR = 0.847424 VAR = 100 IKR = 8.44427 ISC = 1.86663e-13",
                "NC = 1.00046 RB = 1.35729 IRB = 0.1 RBM = 0.1",
                "RE = 0.0001 RC = 0.037687 XTB = 0.90331 XTI = 1",
                "EG = 1.20459 CJE = 3.02297e-09 VJE = 0.649408 MJE = 0.351062",
                "TF = 2.93022e-09 XTF = 1.5 VTF = 1.00001 ITF = 0.999997",
                "CJC = 3.0004e-10 VJC = 0.600008 MJC = 0.409966 XCJC = 0.8",
                "FC = 0.533878 CJS = 0 VJS = 0.75 MJS = 0.5",
                "TR = 2.73328e-08 PTF = 0 KF = 0 AF = 1"))
            );

        // Create simulation
        var dc = new DC("dc", [
            new ParameterSweep("V1", new LinearSweep(0, 0.8, 0.1)),
            new ParameterSweep("V2", new LinearSweep(0, 5, 0.5))
        ]);

        // Create exports
        IExport<double>[] exports = [new RealPropertyExport(dc, "V2", "i"), new RealPropertyExport(dc, "V1", "i")];

        // Provided by Spice 3f5
        double[][] references =
        [
            [-7.749159418341102e-48, -7.656097977815080e-13, -1.374900193695794e-12, -2.039257651631488e-12, -2.742694960033987e-12, -3.524291969370097e-12, -4.320099833421409e-12, -5.186961971048731e-12, -6.096456672821660e-12, -7.077005648170598e-12, -8.100187187665142e-12, 8.841977827306400e-12, -2.163602630389505e-12, -2.838618229361600e-12, -3.559819106158102e-12, -4.341416115494212e-12, -5.172751116333529e-12, -6.053824108676054e-12, -6.977529665164184e-12, -7.958078640513122e-12, -8.981260180007666e-12, -1.003286342893261e-11, 4.376458554330776e-10, -1.342783662039437e-10, -1.413802408478659e-10, -1.485318534832913e-10, -1.557296513965412e-10, -1.629842927286518e-10, -1.702744611975504e-10, -1.776072622305946e-10, -1.849969066824997e-10, -1.924576054079807e-10, -1.999467258428922e-10, 2.168331802615873e-08, -1.248734982084443e-08, -1.310184316594132e-08, -1.371638091995919e-08, -1.433097907010961e-08, -1.494561274739681e-08, -1.556030326810287e-08, -1.617502221051836e-08, -1.678982641806215e-08, -1.740465904731536e-08, -1.801953430913272e-08, 1.118392232919437e-06, -1.167279563674128e-06, -1.225296003326548e-06, -1.283312485611532e-06, -1.341329031845362e-06, -1.399345634922611e-06, -1.457362245105287e-06, -1.515378954763946e-06, -1.573395692844315e-06, -1.631412473557248e-06, -1.689429325324454e-06, 6.188771226659289e-05, -1.090991015075815e-04, -1.145814656666744e-04, -1.200638293852307e-04, -1.255461928977297e-04, -1.310285561544333e-04, -1.365109192050795e-04, -1.419932820425629e-04, -1.474756446668835e-04, -1.529580070354086e-04, -1.584403691765601e-04, 3.275398651073244e-03, -1.012844747663877e-02, -1.064307370146267e-02, -1.115769751705642e-02, -1.167231893956000e-02, -1.218693796899117e-02, -1.270155460534284e-02, -1.321616884871446e-02, -1.373078069906342e-02, -1.424539015644655e-02, -1.475999722083543e-02, 4.151252071174639e-02, -6.251661192344482e-01, -6.571964478052514e-01, -6.892240252287039e-01, -7.212450477265975e-01, -7.532595094786672e-01, -7.852674132045365e-01, -8.172687616249732e-01, -8.492635574593237e-01, -8.812518034248455e-01, -9.132335022374605e-01, 9.946737270218727e-02, -4.309660066591821e+00, -4.531653532981817e+00, -4.752611214870441e+00, -4.973944322875667e+00, -5.195185187116579e+00, -5.416319633996054e+00, -5.637347314442820e+00, -5.858268298886514e+00, -6.079082670361529e+00, -6.299790512203472e+00],
            [9.775749704504574e-48, 2.246041725662363e-13, 2.614727067469995e-13, 2.983412409276807e-13, 3.352097751083868e-13, 3.720783092890974e-13, 4.089468434698100e-13, 4.458153776505225e-13, 4.826839118312330e-13, 5.195524460119474e-13, 5.564209801926601e-13, -9.163711456317003e-12, -1.234151669748940e-13, -8.655576255733877e-14, -4.969635813978357e-14, -1.280919814661274e-14, 2.405020627094245e-14, 6.092348847630547e-14, 9.778289289386066e-14, 1.346561750992237e-13, 1.715294573045867e-13, 2.083888617221419e-13, -4.362396277546310e-10, -1.946692806953365e-12, -1.909805646960194e-12, -1.872946242542639e-12, -1.836114593700700e-12, -1.799199678131913e-12, -1.762368029289973e-12, -1.725536380448034e-12, -1.688621464879247e-12, -1.651734304886077e-12, -1.614874900468521e-12, -2.127448267552623e-08, -9.381093124538609e-11, -9.377407184096853e-11, -9.373718468097536e-11, -9.370032527655781e-11, -9.366341036098902e-11, -9.362660646772270e-11, -9.358971930772952e-11, -9.355285990331197e-11, -9.351597274331880e-11, -9.347911333890124e-11, -1.063884238816648e-06, -8.565123721382406e-09, -8.565083031708554e-09, -8.565046116792985e-09, -8.565009201877416e-09, -8.564972342472998e-09, -8.564935538579732e-09, -8.564898734686466e-09, -8.564861764259746e-09, -8.564824960366479e-09, -8.564788045450911e-09, -5.531442661210750e-05, -8.085499940135854e-07, -8.085497492649196e-07, -8.085496922549673e-07, -8.085496352450150e-07, -8.085495781795515e-07, -8.085495211695992e-07, -8.085494641596469e-07, -8.085494070386723e-07, -8.085493500842311e-07, -8.085492930187677e-07, -2.681479351393345e-03, -7.605226249096653e-05, -7.605207619809651e-05, -7.605189896514597e-05, -7.605172173325014e-05, -7.605154450268659e-05, -7.605136727351081e-05, -7.605119004538974e-05, -7.605101281865645e-05, -7.605083559303338e-05, -7.605065836868707e-05, -3.951596310209637e-02, -5.338082814503875e-03, -5.337435769092402e-03, -5.336826073830347e-03, -5.336216637685243e-03, -5.335607383079921e-03, -5.334998309897032e-03, -5.334389418048646e-03, -5.333780707441726e-03, -5.333172177993561e-03, -5.332563829607673e-03, -1.557775293487333e-01, -6.274168022809146e-02, -6.272622161099883e-02, -6.269326326248359e-02, -6.267034294454477e-02, -6.264772942979435e-02, -6.262513987264506e-02, -6.260256606262404e-02, -6.258000774725092e-02, -6.255746490454839e-02, -6.253493751915851e-02]
        ];

        // Run test
        AnalyzeDC(dc, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_CommonEmitterSmallSignal_Expect_Spice3f5Reference()
    {
        // Build circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0)
                .SetParameter("acmag", 1.0),
            new VoltageSource("Vsupply", "vdd", "0", 5.0),
            new Resistor("R1", "vdd", "out", 1.0e3),
            new Resistor("R2", "out", "b", 10.0e3),
            new Capacitor("Cin", "in", "b", 1e-6),
            CreateBJT("Q1", "c", "b", "0", "0", "mjd44h11"),
            CreateBJTModel("mjd44h11", string.Join(" ",
                "IS = 1.45468e-14 BF = 135.617 NF = 0.85 VAF = 10",
                "IKF = 5.15565 ISE = 2.02483e-13 NE = 3.99964 BR = 13.5617",
                "NR = 0.847424 VAR = 100 IKR = 8.44427 ISC = 1.86663e-13",
                "NC = 1.00046 RB = 1.35729 IRB = 0.1 RBM = 0.1",
                "RE = 0.0001 RC = 0.037687 XTB = 0.90331 XTI = 1",
                "EG = 1.20459 CJE = 3.02297e-09 VJE = 0.649408 MJE = 0.351062",
                "TF = 2.93022e-09 XTF = 1.5 VTF = 1.00001 ITF = 0.999997",
                "CJC = 3.0004e-10 VJC = 0.600008 MJC = 0.409966 XCJC = 0.8",
                "FC = 0.533878 CJS = 0 VJS = 0.75 MJS = 0.5",
                "TR = 2.73328e-08 PTF = 0 KF = 0 AF = 1"))
            );

        // Create simulation
        var ac = new AC("ac", new DecadeSweep(10, 10e9, 5));

        // Create exports
        IExport<Complex>[] exports = [new ComplexVoltageExport(ac, "out")];

        // Create references
        double[] riref = [1.334417655221981e-06, 3.471965089573855e-04, 3.351830745696013e-06, 5.502570946227631e-04, 8.418945895773095e-06, 8.720498043349111e-04, 2.114445669597715e-05, 1.381911086546095e-03, 5.309368526798768e-05, 2.189406695272188e-03, 1.332469066652801e-04, 3.466895147088519e-03, 3.339563613753496e-04, 5.482432501910041e-03, 8.341980040370838e-04, 8.640775529878610e-03, 2.066558898597437e-03, 1.350614394562201e-02, 5.017427448376650e-03, 2.069020111657962e-02, 1.162687214173939e-02, 3.025147596713823e-02, 2.444806066150139e-02, 4.013545957396424e-02, 4.357949902126839e-02, 4.514050832244691e-02, 6.329927287469508e-02, 4.136984589249247e-02, 7.720778968190564e-02, 3.183821694967992e-02, 8.460892410281305e-02, 2.201455496720340e-02, 8.796592758796802e-02, 1.444187547976473e-02, 8.937770311337523e-02, 9.259273400620089e-03, 8.995244044657570e-02, 5.881087349156842e-03, 9.018332766108905e-02, 3.722325696488050e-03, 9.027562051537531e-02, 2.354340724190566e-03, 9.031252808298670e-02, 1.491338054090604e-03, 9.032751174287083e-02, 9.494226860852369e-04, 9.033418279536445e-02, 6.121839678644588e-04, 9.033858322545092e-02, 4.068213923146900e-04, 9.034456220674270e-02, 2.884413123461178e-04, 9.035667499179965e-02, 2.293512095670885e-04, 9.038149464070865e-02, 2.102372862964381e-04, 9.042443030168182e-02, 2.125125991591739e-04, 9.048191631184549e-02, 2.196186992196002e-04, 9.054643271040638e-02, 2.275933681030558e-04, 9.062185343008869e-02, 2.359674744810228e-04, 9.071079692976204e-02, 2.293406880105455e-04, 9.079365040405127e-02, 1.944976240778528e-04, 9.084916360239491e-02, 1.441205567769769e-04, 9.087793546139709e-02, 9.797275248012720e-05, 9.089082649598122e-02, 6.381079386729101e-05, 9.089621923422748e-02, 4.078876004594734e-05, 9.089840984364973e-02, 2.587116901301420e-05, 9.089928903096885e-02, 1.635803306436918e-05, 9.089964017582838e-02, 1.033019503722961e-05, 9.089978014956063e-02, 6.520640901850731e-06, 9.089983590285976e-02, 4.115679165634339e-06, 9.089985810348898e-02, 2.598362267948606e-06, 9.089986694319310e-02, 1.641720674824373e-06, 9.089987046435224e-02, 1.039399501946855e-06];
        var references = new Complex[1][];
        references[0] = new Complex[riref.Length / 2];
        for (int i = 0; i < riref.Length; i += 2)
        {
            references[0][i / 2] = new Complex(riref[i], riref[i + 1]);
        }

        // Run test
        AnalyzeAC(ac, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_CommonEmitterTransient_Expect_Spice3f5Reference()
    {
        /*
         * Transient analysis of a BJT common emitter amplifier
         * Output voltage should behave like the reference. Reference is from Spice 3f5.
         */
        // Create circuit
        var ckt = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0, 5, 1e-6, 1e-9, 0.5e-6, 2e-6, 6e-6)),
            new VoltageSource("Vsupply", "vdd", "0", 5.0),
            new Resistor("R1", "vdd", "out", 10.0e3),
            new Resistor("R2", "in", "b", 1.0e3),
            CreateBJT("Q1", "out", "b", "0", "0", "mjd44h11"),
            CreateBJTModel("mjd44h11", string.Join(" ",
                "IS = 1.45468e-14 BF = 135.617 NF = 0.85 VAF = 10",
                "IKF = 5.15565 ISE = 2.02483e-13 NE = 3.99964 BR = 13.5617",
                "NR = 0.847424 VAR = 100 IKR = 8.44427 ISC = 1.86663e-13",
                "NC = 1.00046 RB = 1.35729 IRB = 0.1 RBM = 0.1",
                "RE = 0.0001 RC = 0.037687 XTB = 0.90331 XTI = 1",
                "EG = 1.20459 CJE = 3.02297e-09 VJE = 0.649408 MJE = 0.351062",
                "TF = 2.93022e-09 XTF = 1.5 VTF = 1.00001 ITF = 0.999997",
                "CJC = 3.0004e-10 VJC = 0.600008 MJC = 0.409966 XCJC = 0.8",
                "FC = 0.533878 CJS = 0 VJS = 0.75 MJS = 0.5",
                "TR = 2.73328e-08 PTF = 0 KF = 0 AF = 1"))
            );

        // Create simulation
        var tran = new Transient("tran", 1e-9, 10e-6);

        // Create exports
        IExport<double>[] exports =
        [
            new GenericExport<double>(tran, () => tran.GetState<IIntegrationMethod>().Time),
            new RealVoltageExport(tran, "out")
        ];

        // Create references
        double[][] references =
        [
            [
                0.000000000000000e+00, 1.000000000000000e-11, 2.000000000000000e-11, 4.000000000000000e-11,
                8.000000000000001e-11, 1.600000000000000e-10, 3.200000000000000e-10, 6.400000000000001e-10,
                1.280000000000000e-09, 2.560000000000000e-09, 5.120000000000001e-09, 1.024000000000000e-08,
                2.048000000000000e-08, 4.096000000000000e-08, 8.192000000000001e-08, 1.638400000000000e-07,
                3.276800000000000e-07, 5.276800000000000e-07, 7.276800000000000e-07, 9.276800000000000e-07,
                1.000000000000000e-06, 1.000100000000000e-06, 1.000300000000000e-06, 1.000700000000000e-06,
                1.001000000000000e-06, 1.001049696459596e-06, 1.001149089378787e-06, 1.001347875217170e-06,
                1.001745446893937e-06, 1.002540590247469e-06, 1.004130876954533e-06, 1.007311450368662e-06,
                1.013672597196919e-06, 1.026394890853435e-06, 1.051839478166465e-06, 1.102728652792526e-06,
                1.204507002044648e-06, 1.404507002044648e-06, 1.604507002044648e-06, 1.795021509131585e-06,
                1.948987782233362e-06, 2.108098212473162e-06, 2.308098212473162e-06, 2.508098212473162e-06,
                2.708098212473161e-06, 2.908098212473161e-06, 3.001000000000000e-06, 3.021000000000000e-06,
                3.061000000000000e-06, 3.141000000000000e-06, 3.301000000000000e-06, 3.501000000000000e-06,
                3.520999999999999e-06, 3.560999999999999e-06, 3.641000000000000e-06, 3.801000000000000e-06,
                3.979595922338221e-06, 4.179595922338221e-06, 4.379595922338221e-06, 4.579595922338221e-06,
                4.779595922338220e-06, 4.979595922338220e-06, 5.179595922338220e-06, 5.379595922338220e-06,
                5.579595922338220e-06, 5.779595922338219e-06, 5.979595922338219e-06, 6.179595922338219e-06,
                6.379595922338219e-06, 6.579595922338218e-06, 6.779595922338218e-06, 6.979595922338218e-06,
                7.000000000000000e-06, 7.000100000000000e-06, 7.000300000000000e-06, 7.000700000000000e-06,
                7.001000000000000e-06, 7.001079999999999e-06, 7.001239999999999e-06, 7.001559999999999e-06,
                7.002199999999999e-06, 7.003479999999999e-06, 7.006039999999998e-06, 7.011159999999996e-06,
                7.021399999999993e-06, 7.041879999999985e-06, 7.082839999999971e-06, 7.164759999999943e-06,
                7.306390803451833e-06, 7.318457007126392e-06, 7.342589414475512e-06, 7.390854229173751e-06,
                7.487383858570229e-06, 7.608189185587905e-06, 7.799377569976748e-06, 7.979897663539773e-06,
                8.179897663539773e-06, 8.379897663539772e-06, 8.579897663539772e-06, 8.779897663539772e-06,
                8.979897663539772e-06, 9.000999999999999e-06, 9.020999999999999e-06, 9.060999999999998e-06,
                9.140999999999998e-06, 9.300999999999998e-06, 9.500999999999998e-06, 9.520999999999997e-06,
                9.560999999999997e-06, 9.640999999999996e-06, 9.800999999999996e-06, 9.979847833014078e-06,
                9.999999999999999e-06
            ],
            [
                4.999999919200253e+00, 4.999999919200253e+00, 4.999999919200256e+00, 4.999999919200265e+00,
                4.999999919200269e+00, 4.999999919200270e+00, 4.999999919200274e+00, 4.999999919200310e+00,
                4.999999919200295e+00, 4.999999919200242e+00, 4.999999919200256e+00, 4.999999919200442e+00,
                4.999999919200887e+00, 4.999999919202219e+00, 4.999999919203312e+00, 4.999999919203345e+00,
                4.999999919206253e+00, 4.999999919222164e+00, 4.999999919212636e+00, 4.999999919216738e+00,
                4.999999919222017e+00, 5.000124015022816e+00, 5.000449651951924e+00, 5.001329576247615e+00,
                5.002151293341414e+00, 5.002257929417378e+00, 5.002438724039524e+00, 5.002759846404913e+00,
                5.003418712876405e+00, 5.004723224530464e+00, 5.007336318800409e+00, 5.012530149220850e+00,
                5.022833882134534e+00, 5.042977334556558e+00, 5.081660920713526e+00, 5.152804197265928e+00,
                5.271902529014626e+00, 5.255961725511093e+00, 1.875617294698409e+00, 1.655361247606981e-02,
                9.556306793041053e-03, 8.143095659325651e-03, 7.985097494789570e-03, 7.763414179333034e-03,
                7.883787330306542e-03, 7.763690924611548e-03, 7.859821345931772e-03, 7.719451331631350e-03,
                7.459392533437188e-03, 7.089071427095065e-03, 6.635610778872991e-03, 6.022467496745492e-03,
                6.343863966130725e-03, 7.492855234706399e-03, 1.052275592393182e-02, 2.183241153816638e-02,
                5.191584805748978e-02, 1.338907237316577e-01, 2.754693238928807e-01, 4.714359645347004e-01,
                7.100201039096334e-01, 9.802510338232866e-01, 1.271772571759655e+00, 1.575010844052070e+00,
                1.881305068174714e+00, 2.183111109781683e+00, 2.474135133404021e+00, 2.749486790768636e+00,
                3.005688322429076e+00, 3.240642802699120e+00, 3.453443398605113e+00, 3.644179134223966e+00,
                3.662399421927875e+00, 3.662585980380271e+00, 3.663068357316088e+00, 3.664214225053304e+00,
                3.665186716351549e+00, 3.665385093496764e+00, 3.665735976785826e+00, 3.666393731870234e+00,
                3.667733083761534e+00, 3.670388572950689e+00, 3.675700454677043e+00, 3.686242649710791e+00,
                3.707066783973132e+00, 3.747384438419909e+00, 3.816652716661827e+00, 3.570754348234623e+00,
                1.137869825844853e+00, 9.017578147962754e-01, 5.119216821757923e-01, 5.719297855302363e-02,
                1.040524054037467e-02, 1.031992808124030e-02, 7.390171637647398e-03, 8.473790636603534e-03,
                7.323373000914274e-03, 8.259971607174201e-03, 7.429929491719251e-03, 8.155605287781932e-03,
                7.520712383840975e-03, 7.883804956866466e-03, 7.726158297204401e-03, 7.454864159210270e-03,
                7.091777207495147e-03, 6.631670831021268e-03, 6.030619162773506e-03, 6.347620862065411e-03,
                7.491968104873916e-03, 1.052291098192216e-02, 2.183098313886757e-02, 5.198925048548046e-02,
                5.739702363159462e-02
            ]
        ];

        // Run simulation
        AnalyzeTransient(tran, ckt, exports, references);
        DestroyExports(exports);
    }

    [Test]
    public void When_CommonEmitter2OPSmallSignal_Expect_NoException()
    {
        // Build the circuit
        var ckt = new Circuit(
            new VoltageSource("vin", "1", "0", 0),
            new Resistor("rs", "1", "2", 1),
            new Capacitor("C1", "2", "3", 100e-6),
            new Resistor("rb", "5", "3", 465e3),
            new Resistor("rc", "5", "4", 3e3),
            new VoltageSource("vcc", "5", "0", 10.0),
            CreateBJT("q1", "4", "3", "0", "0", "npn-trans"),
            CreateBJTModel("npn-trans", "is=2e-15 bf=100 vaf=200")
        );

        // Create the simulation
        var op = new OP("OP 1");
        var ac = new AC("AC 1", new DecadeSweep(100, 10e3, 10));

        op.Run(ckt);
        ac.Run(ckt);
    }

    [Test]
    public void When_ParallelMultiplier_Expect_Reference()
    {
        // Create circuit
        var ckt_ref = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0, 5, 1e-6, 1e-9, 0.5e-6, 2e-6, 6e-6)),
            new VoltageSource("Vsupply", "vdd", "0", 5.0),
            new Resistor("R1", "vdd", "out", 10.0e3),
            new Resistor("R2", "in", "b", 1.0e3),
            CreateBJT("Q1", "out", "b", "0", "0", "mjd44h11"),
            CreateBJT("Q2", "out", "b", "0", "0", "mjd44h11"),
            CreateBJTModel("mjd44h11", string.Join(" ",
                "IS = 1.45468e-14 BF = 135.617 NF = 0.85 VAF = 10",
                "IKF = 5.15565 ISE = 2.02483e-13 NE = 3.99964 BR = 13.5617",
                "NR = 0.847424 VAR = 100 IKR = 8.44427 ISC = 1.86663e-13",
                "NC = 1.00046 RB = 1.35729 IRB = 0.1 RBM = 0.1",
                "RE = 0.0001 RC = 0.037687 XTB = 0.90331 XTI = 1",
                "EG = 1.20459 CJE = 3.02297e-09 VJE = 0.649408 MJE = 0.351062",
                "TF = 2.93022e-09 XTF = 1.5 VTF = 1.00001 ITF = 0.999997",
                "CJC = 3.0004e-10 VJC = 0.600008 MJC = 0.409966 XCJC = 0.8",
                "FC = 0.533878 CJS = 0 VJS = 0.75 MJS = 0.5",
                "TR = 2.73328e-08 PTF = 0 KF = 0 AF = 1")));
        var ckt_act = new Circuit(
            new VoltageSource("V1", "in", "0", new Pulse(0, 5, 1e-6, 1e-9, 0.5e-6, 2e-6, 6e-6)),
            new VoltageSource("Vsupply", "vdd", "0", 5.0),
            new Resistor("R1", "vdd", "out", 10.0e3),
            new Resistor("R2", "in", "b", 1.0e3),
            CreateBJT("Q1", "out", "b", "0", "0", "mjd44h11")
                .SetParameter("m", 2.0),
            CreateBJTModel("mjd44h11", string.Join(" ",
                "IS = 1.45468e-14 BF = 135.617 NF = 0.85 VAF = 10",
                "IKF = 5.15565 ISE = 2.02483e-13 NE = 3.99964 BR = 13.5617",
                "NR = 0.847424 VAR = 100 IKR = 8.44427 ISC = 1.86663e-13",
                "NC = 1.00046 RB = 1.35729 IRB = 0.1 RBM = 0.1",
                "RE = 0.0001 RC = 0.037687 XTB = 0.90331 XTI = 1",
                "EG = 1.20459 CJE = 3.02297e-09 VJE = 0.649408 MJE = 0.351062",
                "TF = 2.93022e-09 XTF = 1.5 VTF = 1.00001 ITF = 0.999997",
                "CJC = 3.0004e-10 VJC = 0.600008 MJC = 0.409966 XCJC = 0.8",
                "FC = 0.533878 CJS = 0 VJS = 0.75 MJS = 0.5",
                "TR = 2.73328e-08 PTF = 0 KF = 0 AF = 1")));

        // Create simulation
        var tran = new Transient("tran", 1e-9, 10e-6);
        tran.BiasingParameters.Gmin = 0.0; // May interfere with comparison
        var exports = new[] { new RealVoltageExport(tran, "out") };
        Compare(tran, ckt_ref, ckt_act, exports);
        DestroyExports(exports);
    }

    [Test]
    public void When_ParallelMultiplierAC_Expect_Reference()
    {
        // Build circuit
        var ckt_ref = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0)
                .SetParameter("acmag", 1.0),
            new VoltageSource("Vsupply", "vdd", "0", 5.0),
            new Resistor("R1", "vdd", "out", 1.0e3),
            new Resistor("R2", "out", "b", 10.0e3),
            new Capacitor("Cin", "in", "b", 1e-6),
            CreateBJT("Q1", "c", "b", "0", "0", "mjd44h11"),
            CreateBJT("Q2", "c", "b", "0", "0", "mjd44h11"),
            CreateBJTModel("mjd44h11", string.Join(" ",
                "IS = 1.45468e-14 BF = 135.617 NF = 0.85 VAF = 10",
                "IKF = 5.15565 ISE = 2.02483e-13 NE = 3.99964 BR = 13.5617",
                "NR = 0.847424 VAR = 100 IKR = 8.44427 ISC = 1.86663e-13",
                "NC = 1.00046 RB = 1.35729 IRB = 0.1 RBM = 0.1",
                "RE = 0.0001 RC = 0.037687 XTB = 0.90331 XTI = 1",
                "EG = 1.20459 CJE = 3.02297e-09 VJE = 0.649408 MJE = 0.351062",
                "TF = 2.93022e-09 XTF = 1.5 VTF = 1.00001 ITF = 0.999997",
                "CJC = 3.0004e-10 VJC = 0.600008 MJC = 0.409966 XCJC = 0.8",
                "FC = 0.533878 CJS = 0 VJS = 0.75 MJS = 0.5",
                "TR = 2.73328e-08 PTF = 0 KF = 0 AF = 1")));
        // Build circuit
        var ckt_act = new Circuit(
            new VoltageSource("V1", "in", "0", 0.0)
                .SetParameter("acmag", 1.0),
            new VoltageSource("Vsupply", "vdd", "0", 5.0),
            new Resistor("R1", "vdd", "out", 1.0e3),
            new Resistor("R2", "out", "b", 10.0e3),
            new Capacitor("Cin", "in", "b", 1e-6),
            CreateBJT("Q1", "c", "b", "0", "0", "mjd44h11")
                .SetParameter("m", 2.0),
            CreateBJTModel("mjd44h11", string.Join(" ",
                "IS = 1.45468e-14 BF = 135.617 NF = 0.85 VAF = 10",
                "IKF = 5.15565 ISE = 2.02483e-13 NE = 3.99964 BR = 13.5617",
                "NR = 0.847424 VAR = 100 IKR = 8.44427 ISC = 1.86663e-13",
                "NC = 1.00046 RB = 1.35729 IRB = 0.1 RBM = 0.1",
                "RE = 0.0001 RC = 0.037687 XTB = 0.90331 XTI = 1",
                "EG = 1.20459 CJE = 3.02297e-09 VJE = 0.649408 MJE = 0.351062",
                "TF = 2.93022e-09 XTF = 1.5 VTF = 1.00001 ITF = 0.999997",
                "CJC = 3.0004e-10 VJC = 0.600008 MJC = 0.409966 XCJC = 0.8",
                "FC = 0.533878 CJS = 0 VJS = 0.75 MJS = 0.5",
                "TR = 2.73328e-08 PTF = 0 KF = 0 AF = 1")));

        // Create simulation
        var ac = new AC("ac", new DecadeSweep(10, 10e9, 5));
        ac.BiasingParameters.Gmin = 0.0; // May interfere with comparison
        var exports = new[] { new ComplexVoltageExport(ac, "out") };
        Compare(ac, ckt_ref, ckt_act, exports);
        DestroyExports(exports);
    }

    [Test]
    public void When_ParallelMultiplierNoise_Expect_Reference()
    {
        // A transistor with a parallel multiplier has the same noise as that many transistors in
        // parallel. The sources are compared one by one, because the small ones would otherwise
        // disappear in the total.
        const int m = 4;
        Circuit Build(int count, double multiplier)
        {
            var ckt = new Circuit(
                new VoltageSource("Vsupply", "vdd", "0", 5.0),
                new VoltageSource("V1", "in", "0", 0.7)
                    .SetParameter("acmag", 1.0),
                new Resistor("R1", "vdd", "out", 1.0e3),
                new Resistor("R2", "in", "b", 1.0e3),
                CreateBJTModel("QM", "IS=1e-15 BF=100 RB=100 RC=20 RE=5 CJE=1e-12 CJC=1e-12 KF=1e-12 AF=1.5"));
            for (int i = 1; i <= count; i++)
                ckt.Add(CreateBJT("Q" + i, "out", "b", "0", "0", "QM").SetParameter("m", multiplier));
            return ckt;
        }

        List<double[]> Run(Circuit ckt, int count)
        {
            var noise = new Noise("noise", "V1", "out", new DecadeSweep(10, 1e9, 2));
            noise.BiasingParameters.Gmin = 0.0; // May interfere with comparison
            var results = new List<double[]>();
            foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
            {
                var sums = new double[6];
                for (int i = 1; i <= count; i++)
                {
                    var behavior = (SpiceSharp.Components.Bipolars.Noise)noise.EntityBehaviors["Q" + i].GetValue<INoiseBehavior>();
                    sums[0] += behavior.ThermalCollectorResistor.OutputNoiseDensity;
                    sums[1] += behavior.ThermalBaseResistor.OutputNoiseDensity;
                    sums[2] += behavior.ThermalEmitterResistor.OutputNoiseDensity;
                    sums[3] += behavior.ShotCollectorCurrent.OutputNoiseDensity;
                    sums[4] += behavior.ShotBaseCurrent.OutputNoiseDensity;
                    sums[5] += behavior.Flicker.OutputNoiseDensity;
                }
                results.Add(sums);
            }
            return results;
        }

        var expected = Run(Build(m, 1.0), m);
        var actual = Run(Build(1, m), 1);
        string[] names = ["rc", "rb", "re", "ic", "ib", "flicker"];
        Assert.That(actual, Has.Count.EqualTo(expected.Count));
        Assert.Multiple(() =>
        {
            for (int i = 0; i < expected.Count; i++)
            {
                for (int k = 0; k < names.Length; k++)
                {
                    Assert.That(expected[i][k], Is.GreaterThan(0.0), names[k]);
                    Assert.That(actual[i][k], Is.EqualTo(expected[i][k]).Within(0.1).Percent, names[k]);
                }
            }
        });
    }

    [TestCase("npn", 1.0)]
    [TestCase("pnp", -1.0)]
    public void When_NodeInitialConditions_Expect_InitialBaseVoltage(string type, double sign)
    {
        // The base is only held by the junction capacitances, so its voltage has to start from the
        // initial condition. The emitter isn't grounded to make sure that vbe is a difference.
        double ve = sign * 1.0, vb = sign * 1.6, vc = sign * 5.0;
        var model = CreateBJTModel("QM", "IS=1e-15 BF=100 CJE=1e-12 CJC=1e-12");
        model.SetParameter(type, true);
        var ckt = new Circuit(
            new VoltageSource("VE", "e", "0", ve),
            new VoltageSource("VC", "c", "0", vc),
            new Resistor("RB", "b", "e", 1e6),
            CreateBJT("Q1", "c", "b", "e", "0", "QM"),
            model);

        var tran = new Transient("tran", 1e-12, 1e-10);
        tran.TimeParameters.UseIc = true;
        tran.TimeParameters.InitialConditions["e"] = ve;
        tran.TimeParameters.InitialConditions["b"] = vb;
        tran.TimeParameters.InitialConditions["c"] = vc;
        var baseVoltage = new RealVoltageExport(tran, "b");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            // The solution at t = 0 is not calculated when using initial conditions
            if (tran.Time <= 0.0)
                continue;
            Assert.That(baseVoltage.Value, Is.EqualTo(vb).Within(1e-3));
            points++;
        }
        Assert.That(points, Is.GreaterThan(0));
    }

    static IEnumerable<TimeParameters> ExcessPhaseMethods()
    {
        yield return new Trapezoidal { InitialStep = 1e-11, StopTime = 1e-8 };
        yield return new Gear { InitialStep = 1e-11, StopTime = 1e-8 };
        yield return new FixedEuler { Step = 1e-11, StopTime = 1e-8 };
        yield return new FixedTrapezoidal { Step = 1e-11, StopTime = 1e-8 };
    }

    [Test]
    public void When_ExcessPhaseConstantBias_Expect_ConstantCurrent(
        [ValueSource(nameof(ExcessPhaseMethods))] TimeParameters method,
        [Values("npn", "pnp")] string type,
        [Values] bool useIc)
    {
        double sign = type == "npn" ? 1.0 : -1.0;
        var model = CreateBJTModel("QM", "IS=1e-15 BF=100 VAF=50 IKF=1e-3 CJE=1e-12 CJC=1e-12 TF=1e-10 PTF=30");
        model.SetParameter(type, true);
        var ckt = new Circuit(
            new VoltageSource("VB", "b", "0", sign * 0.7),
            new VoltageSource("VC", "c", "0", sign * 5.0),
            CreateBJT("Q1", "c", "b", "0", "0", "QM"),
            model);

        // The operating point is the reference
        double expected = 0.0;
        var op = new OP("op");
        var opCurrent = new RealPropertyExport(op, "Q1", "ic");
        foreach (int _ in op.Run(ckt))
            expected = opCurrent.Value;

        var tran = new Transient("tran", method);
        method.UseIc = useIc;
        if (useIc)
        {
            method.InitialConditions["b"] = sign * 0.7;
            method.InitialConditions["c"] = sign * 5.0;
        }
        var current = new RealPropertyExport(tran, "Q1", "ic");

        int points = 0;
        void Check()
        {
            // The solution at t = 0 is not calculated when using initial conditions
            if (useIc && tran.Time <= 0.0)
                return;
            Assert.That(current.Value, Is.EqualTo(expected).Within(1e-6 * expected));
            points++;
        }
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
            Check();
        foreach (int _ in tran.Rerun(Transient.ExportTransient))
            Check();
        Assert.That(points, Is.GreaterThan(0));
    }

    [Test]
    public void When_ExcessPhaseTransient_Expect_DelayedCurrent()
    {
        // For signals that are slow compared to the excess phase delay, the collector current
        // is the static collector current delayed by td = PTF * pi / 180 * TF.
        double tf = 1e-9, ptf = 60.0, td = ptf * System.Math.PI / 180.0 * tf;
        double offset = 0.65, amplitude = 5e-3, frequency = 5e6;
        double saturation = 1e-15;
        var ckt = new Circuit(
            new VoltageSource("VB", "b", "0", new Sine(offset, amplitude, frequency)),
            new VoltageSource("VC", "c", "0", 5.0),
            CreateBJT("Q1", "c", "b", "0", "0", "QM"),
            CreateBJTModel("QM", "IS=1e-15 BF=100 TF=1e-9 PTF=60"));

        var tran = new Transient("tran", 1e-10, 4e-7, 1e-10);
        var current = new RealPropertyExport(tran, "Q1", "ic");
        double vt = Constants.KOverQ * Constants.ReferenceTemperature;
        double Static(double t) => saturation * System.Math.Exp(
            (offset + amplitude * System.Math.Sin(2.0 * System.Math.PI * frequency * t)) / vt);

        // The delay changes the current by up to 0.6%, so the tolerance has to be well below that
        double maxDelayEffect = 0.0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            // Skip the start-up
            if (tran.Time < 2e-8)
                continue;
            double expected = Static(tran.Time - td);
            Assert.That(current.Value, Is.EqualTo(expected).Within(1e-3 * expected));
            maxDelayEffect = System.Math.Max(maxDelayEffect, System.Math.Abs(Static(tran.Time) / expected - 1.0));
        }
        Assert.That(maxDelayEffect, Is.GreaterThan(5e-3));
    }

    [TestCase("npn", 1.0, 1.0)]
    [TestCase("npn", 1.0, 2.0)]
    [TestCase("pnp", -1.0, 1.0)]
    [TestCase("pnp", -1.0, 2.0)]
    public void When_PowerAndCurrents_Expect_Sources(string type, double sign, double multiplier)
    {
        // The dissipated power should be equal to the power that is delivered by the sources
        double vb = sign * 1.7, vc = sign * 5.0, ve = sign * 1.0;
        var model = CreateBJTModel("QM", "IS=1e-15 BF=100 RB=100 RC=20 RE=5");
        model.SetParameter(type, true);
        var ckt = new Circuit(
            new VoltageSource("VB", "b", "0", vb),
            new VoltageSource("VC", "c", "0", vc),
            new VoltageSource("VE", "e", "0", ve),
            CreateBJT("Q1", "c", "b", "e", "0", "QM").SetParameter("m", multiplier),
            model);

        var op = new OP("op");
        var power = new RealPropertyExport(op, "Q1", "p");
        var collector = new RealPropertyExport(op, "Q1", "ic");
        var @base = new RealPropertyExport(op, "Q1", "ib");
        var ib = new RealPropertyExport(op, "VB", "i");
        var ic = new RealPropertyExport(op, "VC", "i");
        var ie = new RealPropertyExport(op, "VE", "i");
        int points = 0;
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
        {
            double expected = -(vb * ib.Value + vc * ic.Value + ve * ie.Value);
            Assert.That(expected, Is.GreaterThan(1e-4));
            Assert.That(power.Value, Is.EqualTo(expected).Within(1e-6 * expected));

            // The currents of the BJT are those of an NPN equivalent
            Assert.That(collector.Value, Is.EqualTo(-sign * ic.Value).Within(1e-3).Percent);
            Assert.That(@base.Value, Is.EqualTo(-sign * ib.Value).Within(1e-3).Percent);
            points++;
        }
        Assert.That(points, Is.GreaterThan(0));
    }

    [TestCase("npn", 1.0)]
    [TestCase("pnp", -1.0)]
    public void When_DeviceInitialConditions_Expect_ConstantBaseCurrent(string type, double sign)
    {
        // The initial conditions are the actual terminal voltages, so they are negative for a PNP.
        // They match the bias, so the junction capacitances should not need any charge.
        double vbe = sign * 0.6, vce = sign * 5.0;
        var model = CreateBJTModel("QM", "IS=1e-15 BF=100 CJE=1e-12 CJC=2e-12 TF=1e-10");
        model.SetParameter(type, true);
        var bjt = CreateBJT("Q1", "c", "b", "0", "0", "QM");
        bjt.SetParameter("icvbe", vbe);
        bjt.SetParameter("icvce", vce);
        var ckt = new Circuit(
            new VoltageSource("VB", "b", "0", vbe),
            new VoltageSource("VC", "c", "0", vce),
            bjt,
            model);

        // The operating point is the reference
        double expected = double.NaN;
        var op = new OP("op");
        var opCurrent = new RealPropertyExport(op, "VB", "i");
        foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
            expected = opCurrent.Value;

        var tran = new Transient("tran", 1e-9, 1e-7);
        tran.TimeParameters.UseIc = true;
        var current = new RealPropertyExport(tran, "VB", "i");
        int points = 0;
        foreach (int _ in tran.Run(ckt, Transient.ExportTransient))
        {
            // The solution at t = 0 is not calculated when using initial conditions
            if (tran.Time <= 0.0)
                continue;
            Assert.That(current.Value, Is.EqualTo(expected).Within(1e-9));
            points++;
        }
        Assert.That(points, Is.GreaterThan(0));
    }

    [TestCase("npn", 1.0)]
    [TestCase("pnp", -1.0)]
    public void When_ParallelMultiplierProperties_Expect_Total(string type, double sign)
    {
        Circuit CreateCircuit(double multiplier)
        {
            var model = CreateBJTModel("QM", "IS=1e-15 BF=100 BR=2 VAF=50 RB=100 RC=20 RE=5 CJE=1e-12 CJC=2e-12 XCJC=0.5 CJS=1e-12 TF=1e-10 TR=1e-9 PTF=30");
            model.SetParameter(type, true);
            return new Circuit(
                new VoltageSource("VB", "b", "0", new Sine(sign * 0.7, 0.05, 1e7)),
                new VoltageSource("VC", "c", "0", new Sine(sign * 3.0, 0.5, 1e7)).SetParameter("dc", sign * 3.0),
                CreateBJT("Q1", "c", "b", "0", "0", "QM").SetParameter("m", multiplier),
                model);
        }

        string[] names = ["ic", "ib", "gpi", "gmu", "gm", "go", "p", "cpi", "cmu", "cbx", "ccs",
            "qbe", "qbc", "qbx", "qcs", "cqbe", "cqbc", "cqbx", "cqcs", "cexbc"];
        CompareWithSingle(multiplier =>
        {
            var tran = new Transient("tran", 1e-9, 2e-7);
            var exports = Array.ConvertAll(names, name => new RealPropertyExport(tran, "Q1", name));
            var result = new List<double[]>();
            foreach (int _ in tran.Run(CreateCircuit(multiplier), Transient.ExportTransient))
                result.Add(Array.ConvertAll(exports, export => export.Value));
            return result;
        }, names);

        // The small-signal behavior has its own capacitances
        CompareWithSingle(multiplier =>
        {
            var ac = new AC("ac", new DecadeSweep(1e3, 1e6, 1));
            var result = new List<double[]>();
            foreach (int _ in ac.Run(CreateCircuit(multiplier), AC.ExportSmallSignal))
            {
                var behavior = (SpiceSharp.Components.Bipolars.Frequency)ac.EntityBehaviors["Q1"].GetValue<IFrequencyBehavior>();
                result.Add([behavior.CapBe, behavior.CapBc, behavior.CapBx, behavior.CapCs]);
            }
            return result;
        }, ["cpi", "cmu", "cbx", "ccs"]);
    }

    [TestCase(-1.0, 1e-10)]
    [TestCase(0.0, 1e-10)]
    [TestCase(0.7, 0.0)]
    public void When_RerunWithoutForwardTransitCharge_Expect_SameAsNewSimulation(double vbe, double tf)
    {
        // The first run has a forward transit charge that depends on the base-collector voltage.
        // It disappears for the second run, which should not remember anything of the first one.
        Circuit CreateCircuit(double vbe, double tf)
        {
            var model = CreateBJTModel("QM", "IS=1e-15 BF=100 VAF=50");
            model.SetParameter("tf", tf);
            return new Circuit(
                new VoltageSource("VB", "b", "0", vbe).SetParameter("acmag", 1.0),
                new VoltageSource("VC", "c", "0", 3.0),
                CreateBJT("Q1", "c", "b", "0", "0", "QM"),
                model);
        }

        var reference = new AC("ac", new DecadeSweep(1e3, 1e9, 1));
        var referenceCurrent = new ComplexPropertyExport(reference, "VB", "i");
        var expected = new List<Complex>();
        foreach (int _ in reference.Run(CreateCircuit(vbe, tf), AC.ExportSmallSignal))
            expected.Add(referenceCurrent.Value);

        var ac = new AC("ac", new DecadeSweep(1e3, 1e9, 1));
        var current = new ComplexPropertyExport(ac, "VB", "i");
        var ckt = CreateCircuit(0.7, 1e-10);
        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal)) { }

        ckt["VB"].SetParameter("dc", vbe);
        ckt["QM"].SetParameter("tf", tf);
        var actual = new List<Complex>();
        foreach (int _ in ac.Rerun(AC.ExportSmallSignal))
            actual.Add(current.Value);

        Assert.That(expected, Is.Not.Empty);
        Assert.That(actual, Has.Count.EqualTo(expected.Count));
        for (int i = 0; i < expected.Count; i++)
            Assert.That((actual[i] - expected[i]).Magnitude, Is.LessThanOrEqualTo(1e-6 * expected[i].Magnitude));
    }

    /// <summary>
    /// Checks that the values with a parallel multiplier of 2 are twice those of a single device.
    /// </summary>
    private static void CompareWithSingle(Func<double, List<double[]>> simulate, string[] names)
    {
        var single = simulate(1.0);
        var total = simulate(2.0);
        Assert.That(single, Is.Not.Empty);
        Assert.That(total, Has.Count.EqualTo(single.Count));
        for (int i = 0; i < names.Length; i++)
        {
            double max = 0.0;
            foreach (double[] values in single)
                max = System.Math.Max(max, System.Math.Abs(values[i]));
            Assert.That(max, Is.GreaterThan(0.0), names[i]);
            for (int k = 0; k < single.Count; k++)
                Assert.That(total[k][i], Is.EqualTo(2.0 * single[k][i]).Within(1e-6 * max), names[i]);
        }
    }

    [Test]
    public void When_JunctionCapacitance_Expect_SameTemperatureDependenceAsDiode(
        [Values(-40.0, 27.0, 125.0)] double temperature, [Values(27.0, 80.0)] double tnom)
    {
        // Both junctions are reverse biased, so the base current only charges the junctions
        const double frequency = 1e6;
        double Capacitance(params IEntity[] entities)
        {
            var ckt = new Circuit(
                new VoltageSource("VB", "b", "0", 0.0).SetParameter("acmag", 1.0),
                new VoltageSource("VE", "e", "0", 1.0),
                new VoltageSource("VC", "c", "0", 3.0));
            foreach (var entity in entities)
                ckt.Add(entity);
            var ac = new AC("ac", new[] { frequency });
            ac.BiasingParameters.Temperature = temperature + Constants.CelsiusKelvin;
            var current = new ComplexPropertyExport(ac, "VB", "i");
            double result = double.NaN;
            foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
                result = -current.Value.Imaginary / (2.0 * System.Math.PI * frequency);
            return result;
        }

        var emitterModel = new DiodeModel("DE");
        ApplyParameters(emitterModel, "CJO=2e-12 VJ=0.8 M=0.4");
        emitterModel.SetParameter("tnom", tnom);
        var collectorModel = new DiodeModel("DC");
        ApplyParameters(collectorModel, "CJO=1e-12 VJ=0.6 M=0.3");
        collectorModel.SetParameter("tnom", tnom);
        double expected = Capacitance(
            new Diode("D1", "b", "e", "DE"), new Diode("D2", "b", "c", "DC"), emitterModel, collectorModel);

        var model = CreateBJTModel("QM", "CJE=2e-12 VJE=0.8 MJE=0.4 CJC=1e-12 VJC=0.6 MJC=0.3");
        model.SetParameter("tnom", tnom);
        double actual = Capacitance(CreateBJT("Q1", "c", "b", "e", "0", "QM"), model);

        Assert.That(expected, Is.GreaterThan(1e-12));
        Assert.That(actual, Is.EqualTo(expected).Within(1e-3).Percent);
    }

    [Test]
    public void When_NoiseSourceNames_Expect_NoiseSources()
    {
        var ckt = new Circuit(
            new VoltageSource("VB", "b", "0", 0.7).SetParameter("acmag", 1.0),
            new VoltageSource("VC", "vcc", "0", 5.0),
            new Resistor("RC", "vcc", "c", 1e3),
            CreateBJT("Q1", "c", "b", "0", "0", "QM"),
            CreateBJTModel("QM", "IS=1e-15 BF=100 RB=100 RC=10 RE=10 KF=1e-15"));

        var noise = new Noise("noise", "VB", "c", new[] { 1e3 });
        int points = 0;
        foreach (int _ in noise.Run(ckt, Noise.ExportNoise))
        {
            foreach (string name in new[] { "rc", "rb", "re", "ic", "ib", "flicker" })
            {
                var source = noise.EntityBehaviors["Q1"].GetProperty<INoiseSource>(name);
                Assert.That(source.OutputNoiseDensity, Is.GreaterThan(0.0), name);
            }
            points++;
        }
        Assert.That(points, Is.EqualTo(1));
    }

    [Test]
    public void When_BaseResistance_Expect_LowFrequencyAdmittanceMatchesDcSlope(
        [Values("npn", "pnp")] string type,
        [Values(
            "rb=1000",
            "rb=1000 rbm=10",
            "rb=1000 rbm=10 xcjc=0.5",
            "rb=1000 rbm=10 irb=1e-5",
            "rb=1000 rbm=10 irb=1e-5 xcjc=0.5",
            "rb=1000 rbm=0 irb=1e-5",
            "rb=1000 rbm=10 irb=1e-2")] string parameters,
        [Values(3.0, 0.1, -3.0)] double vce)
    {
        // The base resistance depends on the base charge, or on the base current if irb is given
        const double delta = 1e-4;
        double sign = type == "npn" ? 1 : -1;
        var bjt = CreateBJT("Q1", "c", "b", "e", "0", "QM");
        bjt.SetParameter("area", 2.0);
        bjt.SetParameter("m", 3.0);
        var model = CreateBJTModel("QM",
            "is=1e-15 bf=100 br=5 vaf=20 var=10 ikf=1e-3 ikr=1e-3 ise=1e-14 isc=1e-14 rc=10 re=1 cje=1e-12 cjc=1e-12 tf=1e-10 " + parameters);
        model.SetParameter(type, true);

        // Swap the bias of the collector and emitter in reverse, such that the device is always on
        var bias = new Dictionary<string, double>
        {
            ["VB"] = sign * 0.85,
            ["VC"] = sign * System.Math.Max(vce, 0.0),
            ["VE"] = sign * System.Math.Max(-vce, 0.0)
        };
        string[] sources = ["VB", "VC", "VE"];
        var ckt = new Circuit(
            new VoltageSource("VB", "b", "0", bias["VB"]),
            new VoltageSource("VC", "c", "0", bias["VC"]),
            new VoltageSource("VE", "e", "0", bias["VE"]),
            bjt, model);

        void SetAccuracy(BiasingParameters parameters)
        {
            parameters.RelativeTolerance = 1e-10;
            parameters.VoltageTolerance = 1e-12;
            parameters.AbsoluteTolerance = 1e-16;
            parameters.DcMaxIterations = 1000;
        }

        double[] Currents()
        {
            var op = new OP("op");
            SetAccuracy(op.BiasingParameters);
            var exports = Array.ConvertAll(sources, name => new RealPropertyExport(op, name, "i"));
            double[] result = null;
            foreach (int _ in op.Run(ckt, OP.ExportOperatingPoint))
                result = Array.ConvertAll(exports, export => export.Value);
            return result;
        }

        Assert.Multiple(() =>
        {
            foreach (string input in sources)
            {
                ckt[input].SetParameter("dc", bias[input] + delta);
                double[] high = Currents();
                ckt[input].SetParameter("dc", bias[input] - delta);
                double[] low = Currents();
                ckt[input].SetParameter("dc", bias[input]);

                var ac = new AC("ac", new[] { 1e-3 });
                SetAccuracy(ac.BiasingParameters);
                ckt[input].SetParameter("acmag", 1.0);
                var exports = Array.ConvertAll(sources, name => new ComplexPropertyExport(ac, name, "i"));
                foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
                {
                    for (int i = 0; i < sources.Length; i++)
                    {
                        double slope = (high[i] - low[i]) / (2 * delta);
                        Assert.That(System.Math.Abs(slope), Is.GreaterThan(1e-9));
                        Assert.That(exports[i].Value.Real, Is.EqualTo(slope).Within(1e-2).Percent, $"{sources[i]} to {input}");
                    }
                }
                ckt[input].SetParameter("acmag", 0.0);
            }
        });
    }

    [Test]
    public void When_ReverseBiased_Expect_CapacitancesOfBias(
        [Values("npn", "pnp")] string type,
        [Values(false, true)] bool dcSweep,
        [Values(false, true)] bool transistorFirst,
        [Values(false, true)] bool connectSubstrate)
    {
        // The transistor has internal nodes, and the substrate node may be created after them. The
        // capacitances should not depend on the order in which nodes are created.
        double sign = type == "npn" ? 1 : -1;
        var entities = new List<IEntity>
        {
            new VoltageSource("VB", "b", "0", 0.0).SetParameter("acmag", 1.0),
            new VoltageSource("VC", "c", "0", sign * 5.0)
        };
        if (connectSubstrate)
            entities.Add(new VoltageSource("VS", "s", "0", sign * -2.0));
        entities.Insert(transistorFirst ? 0 : entities.Count, CreateBJT("Q1", "c", "b", "0", "s", "QM"));
        var model = CreateBJTModel("QM", "RB=100 RC=10 CJC=1e-12 VJC=0.6 MJC=0.3 XCJC=0.4 CJS=2e-12 VJS=0.7 MJS=0.5");
        model.SetParameter(type, true);
        entities.Add(model);

        Simulation simulation;
        int mask;
        if (dcSweep)
        {
            var dc = new DC("dc", "VC", sign * 5.0, sign * 5.0, 1.0);
            dc.DCParameters.FrequencyBehaviors = true;
            (simulation, mask) = (dc, DC.ExportSweep);
        }
        else
            (simulation, mask) = (new AC("ac", new[] { 1e3 }), AC.ExportSmallSignal);

        // An unconnected substrate is considered to be at 0V
        double vcs = connectSubstrate ? -7.0 : -5.0;
        int points = 0;
        foreach (int _ in simulation.Run(new Circuit(entities), mask))
        {
            var behavior = (SpiceSharp.Components.Bipolars.Frequency)simulation.EntityBehaviors["Q1"].GetValue<IFrequencyBehavior>();
            Assert.That(behavior.CapBx, Is.EqualTo(0.6e-12 * System.Math.Pow(1 + 5.0 / 0.6, -0.3)).Within(1e-4).Percent);
            Assert.That(behavior.CapCs, Is.EqualTo(2e-12 * System.Math.Pow(1 - vcs / 0.7, -0.5)).Within(1e-4).Percent);
            points++;
        }
        Assert.That(points, Is.EqualTo(1));
    }

    [Test]
    public void When_SubcircuitSubstrate_Expect_CapacitanceOfBias([Values(false, true)] bool localSolver)
    {
        // The resistor makes sure that the substrate is a part of the local solver
        const double frequency = 1e6;
        var definition = new SubcircuitDefinition(new Circuit(
            CreateBJT("Q1", "c", "b", "0", "s", "QM"),
            new Resistor("R1", "s", "0", 1e6),
            CreateBJTModel("QM", "RB=100 RC=10 CJS=2e-12 VJS=0.7 MJS=0.5")), "c", "b", "s");
        var ckt = new Circuit(
            new Subcircuit("X1", definition, "c", "b", "sub").SetParameter("localsolver", localSolver),
            new VoltageSource("VB", "b", "0", 0.0),
            new VoltageSource("VC", "c", "0", 5.0),
            new VoltageSource("VS", "sub", "0", -2.0).SetParameter("acmag", 1.0));

        var ac = new AC("ac", new[] { frequency });
        var current = new ComplexPropertyExport(ac, "VS", "i");
        double actual = double.NaN;
        foreach (int _ in ac.Run(ckt, AC.ExportSmallSignal))
            actual = -current.Value.Imaginary / (2.0 * System.Math.PI * frequency);
        Assert.That(actual, Is.EqualTo(2e-12 * System.Math.Pow(1 + 7.0 / 0.7, -0.5)).Within(1e-2).Percent);
    }
}
