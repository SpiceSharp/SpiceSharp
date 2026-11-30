using SpiceSharp.Attributes;
using SpiceSharp.Behaviors;
using SpiceSharp.Simulations;
using SpiceSharp.Simulations.IntegrationMethods;
using System;

namespace SpiceSharp.Components.Mosfets
{
    /// <summary>
    /// Transient behavior for a mosfet.
    /// </summary>
    /// <seealso cref="Behavior"/>
    /// <seealso cref="ITimeBehavior"/>
    /// <seealso cref="IAcceptBehavior"/>
    [BehaviorFor(typeof(Mosfet1))]
    [BehaviorFor(typeof(Mosfet2))]
    [BehaviorFor(typeof(Mosfet3))]
    [AddBehaviorIfNo(typeof(ITimeBehavior))]
    [BehaviorRequires(typeof(IMosfetBiasingBehavior))]
    [GeneratedParameters]
    public partial class Time : Behavior,
        ITimeBehavior,
        IAcceptBehavior
    {
        private readonly ITimeSimulationState _time;
        private readonly IBiasingSimulationState _biasingState;
        private readonly IIntegrationMethod _method;
        private readonly int _drainNode, _gateNode, _sourceNode, _bulkNode;
        private readonly IDerivative _qbs, _qbd, _qgs, _qgd, _qgb;
        private readonly StateValue<double> _cgs, _cgd, _cgb, _vgs, _vbs, _vds;
        private readonly Charges _charges = new();
        private readonly IMosfetBiasingBehavior _behavior;
        private readonly ModelParameters _mp;
        private readonly Parameters _bp;
        private double _acceptedVgs, _acceptedVds, _acceptedVbs, _acceptedVbd, _acceptedVon;

        /// <include file='../common/docs.xml' path='docs/members/GateSourceCharge/*'/>
        [ParameterName("qgs"), ParameterInfo("Gate-source charge storage", Units = "C")]
        public double Qgs => _qgs.Value;

        /// <include file='../common/docs.xml' path='docs/members/GateSourceCapacitance/*'/>
        [ParameterName("cgs"), ParameterInfo("Gate-source capacitance", Units = "F")]
        public double Cgs => _charges.Cgs;

        /// <include file='../common/docs.xml' path='docs/members/GateDrainCharges/*'/>
        [ParameterName("qgd"), ParameterInfo("Gate-drain charge storage", Units = "C")]
        public double Qgd => _qgd.Value;

        /// <include file='../common/docs.xml' path='docs/members/GateDrainCapacitance/*'/>
        [ParameterName("cgd"), ParameterInfo("Gate-drain capacitance", Units = "F")]
        public double Cgd => _charges.Cgd;

        /// <include file='../common/docs.xml' path='docs/members/GateBulkCharge/*'/>
        [ParameterName("qgb"), ParameterInfo("Gate-bulk charge storage", Units = "C")]
        public double Qgb => _qgb.Value;

        /// <include file='../common/docs.xml' path='docs/members/GateBulkCapacitance/*'/>
        [ParameterName("cgb"), ParameterInfo("Gate-bulk capacitance", Units = "F")]
        public double Cgb => _charges.Cgb;

        /// <include file='../common/docs.xml' path='docs/members/BulkSourceCharge/*'/>
        [ParameterName("qbs"), ParameterInfo("Bulk-source charge storage", Units = "C")]
        public double Qbs => _charges.Qbs;

        /// <include file='../common/docs.xml' path='docs/members/BulkSourceCapacitance/*'/>
        [ParameterName("cbs"), ParameterInfo("Bulk-source capacitance", Units = "F")]
        public double Cbs => _charges.Cbs;

        /// <include file='../common/docs.xml' path='docs/members/BulkDrainCharge/*'/>
        [ParameterName("qbd"), ParameterInfo("Bulk-drain charge storage", Units = "C")]
        public double Qbd => _charges.Qbd;

        /// <include file='../common/docs.xml' path='docs/members/BulkDrainCapacitance/*'/>
        [ParameterName("cbd"), ParameterInfo("Bulk-drain capacitance", Units = "F")]
        public double Cbd => _charges.Cbd;

        /// <summary>
        /// Initializes a new instance of the <see cref="Time"/> class.
        /// </summary>
        /// <param name="context">The binding context.</param>
        /// <exception cref="ArgumentNullException">Thrown if <paramref name="context"/> is <c>null</c>.</exception>
        public Time(IComponentBindingContext context)
            : base(context)
        {
            context.ThrowIfNull(nameof(context));
            _time = context.GetState<ITimeSimulationState>();
            _biasingState = context.GetState<IBiasingSimulationState>();
            _drainNode = _biasingState.Map[_biasingState.GetSharedVariable(context.Nodes[0])];
            _gateNode = _biasingState.Map[_biasingState.GetSharedVariable(context.Nodes[1])];
            _sourceNode = _biasingState.Map[_biasingState.GetSharedVariable(context.Nodes[2])];
            _bulkNode = _biasingState.Map[_biasingState.GetSharedVariable(context.Nodes[3])];
            _behavior = context.Behaviors.GetValue<IMosfetBiasingBehavior>();
            _mp = context.ModelBehaviors.GetParameterSet<ModelParameters>();
            _bp = context.GetParameterSet<Parameters>();
            _method = context.GetState<IIntegrationMethod>();
            _vgs = new StateValue<double>(2); _method.RegisterState(_vgs);
            _vds = new StateValue<double>(2); _method.RegisterState(_vds);
            _vbs = new StateValue<double>(2); _method.RegisterState(_vbs);
            _cgs = new StateValue<double>(2); _method.RegisterState(_cgs);
            _cgd = new StateValue<double>(2); _method.RegisterState(_cgd);
            _cgb = new StateValue<double>(2); _method.RegisterState(_cgb);
            _qgs = _method.CreateDerivative();
            _qgd = _method.CreateDerivative();
            _qgb = _method.CreateDerivative();
            _qbd = _method.CreateDerivative();
            _qbs = _method.CreateDerivative();
            _behavior.UpdateContributions += UpdateTime;
        }

        /// <inheritdoc/>
        void ITimeBehavior.InitializeStates()
        {
            double vgs = _time.UseIc && _bp.InitialVgs.Given ?
                _bp.InitialVgs.Value : _behavior.Vgs;
            double vds = _time.UseIc && _bp.InitialVds.Given ?
                _bp.InitialVds.Value : _behavior.Vds;
            double vbs = _time.UseIc && _bp.InitialVbs.Given ?
                _bp.InitialVbs.Value : _behavior.Vbs;
            double vgd = vgs - vds;
            double vgb = vgs - vbs;

            _charges.Calculate(_behavior, _mp);

            double GateSourceOverlapCap = _mp.GateSourceOverlapCapFactor * _behavior.Parameters.ParallelMultiplier * _behavior.Parameters.Width;
            double GateDrainOverlapCap = _mp.GateDrainOverlapCapFactor * _behavior.Parameters.ParallelMultiplier * _behavior.Parameters.Width;
            double GateBulkOverlapCap = _mp.GateBulkOverlapCapFactor * _behavior.Parameters.ParallelMultiplier * _behavior.Properties.EffectiveLength;

            double capgs = 2 * _charges.Cgs + GateSourceOverlapCap;
            double capgd = 2 * _charges.Cgs + GateDrainOverlapCap;
            double capgb = 2 * _charges.Cgb + GateBulkOverlapCap;

            _qgs.Value = capgs * vgs;
            _qgd.Value = capgd * vgd;
            _qgb.Value = capgb * vgb;
            _vgs.Value = vgs;
            _vds.Value = vds;
            _vbs.Value = vbs;

            if (_time.UseIc)
                RestoreVoltages(vgs, vds, vbs, vbs - vds, _behavior.Von);
            _acceptedVgs = _behavior.Vgs;
            _acceptedVds = _behavior.Vds;
            _acceptedVbs = _behavior.Vbs;
            _acceptedVbd = _behavior.Vbd;
            _acceptedVon = _behavior.Von;
        }

        /// <inheritdoc/>
        void IAcceptBehavior.Probe()
        {
            var prev = _method.GetPreviousSolution(1);
            if (prev == null ||
                (_biasingState.Solution[_drainNode].Equals(prev[_drainNode]) &&
                 _biasingState.Solution[_gateNode].Equals(prev[_gateNode]) &&
                 _biasingState.Solution[_sourceNode].Equals(prev[_sourceNode]) &&
                 _biasingState.Solution[_bulkNode].Equals(prev[_bulkNode])))
            {
                RestoreVoltages(_acceptedVgs, _acceptedVds, _acceptedVbs, _acceptedVbd, _acceptedVon);
            }
        }

        /// <inheritdoc/>
        void IAcceptBehavior.Accept()
        {
            _acceptedVgs = _behavior.Vgs;
            _acceptedVds = _behavior.Vds;
            _acceptedVbs = _behavior.Vbs;
            _acceptedVbd = _behavior.Vbd;
            _acceptedVon = _behavior.Von;
        }

        private void RestoreVoltages(double vgs, double vds, double vbs, double vbd, double von)
        {
            switch (_behavior)
            {
                case Level1.Biasing level1:
                    level1.RestoreVoltages(vgs, vds, vbs, vbd, von);
                    break;
                case Level2.Biasing level2:
                    level2.RestoreVoltages(vgs, vds, vbs, vbd, von);
                    break;
                case Level3.Biasing level3:
                    level3.RestoreVoltages(vgs, vds, vbs, vbd, von);
                    break;
            }
        }

        /// <inheritdoc/>
        protected void UpdateTime(object sender, MosfetContributionEventArgs args)
        {
            if (_time.UseDc)
                return;
            var c = args.Contributions;
            double vgs = _behavior.Vgs;
            double vds = _behavior.Vds;
            double vbs = _behavior.Vbs;
            double vgd = vgs - vds;
            double vgb = vgs - vbs;

            // Update the charges and capacitances
            _charges.Calculate(_behavior, _mp);

            // Bulk junction capacitances
            _qbd.Value = _charges.Qbd;
            _qbd.Derive();
            c.Bd.G += _qbd.GetContributions(_charges.Cbd).Jacobian;
            c.Bd.C += _qbd.Derivative;
            c.Ds.C -= _qbd.Derivative;

            _qbs.Value = _charges.Qbs;
            _qbs.Derive();
            c.Bs.G += _qbs.GetContributions(_charges.Cbs).Jacobian;
            c.Bs.C += _qbs.Derivative;

            // Gate capacitances
            double GateSourceOverlapCap = _mp.GateSourceOverlapCapFactor * _behavior.Parameters.ParallelMultiplier * _behavior.Parameters.Width;
            double GateDrainOverlapCap = _mp.GateDrainOverlapCapFactor * _behavior.Parameters.ParallelMultiplier * _behavior.Parameters.Width;
            double GateBulkOverlapCap = _mp.GateBulkOverlapCapFactor * _behavior.Parameters.ParallelMultiplier * _behavior.Properties.EffectiveLength;

            double vgs1 = _vgs.GetPreviousValue(1);
            double vgd1 = vgs1 - _vds.GetPreviousValue(1);
            double vgb1 = vgs1 - _vbs.GetPreviousValue(1);
            _cgs.Value = _charges.Cgs;
            double capgs = _charges.Cgs + _cgs.GetPreviousValue(1) + GateSourceOverlapCap;
            _cgd.Value = _charges.Cgd;
            double capgd = _charges.Cgd + _cgd.GetPreviousValue(1) + GateDrainOverlapCap;
            _cgb.Value = _charges.Cgb;
            double capgb = _charges.Cgb + _cgb.GetPreviousValue(1) + GateBulkOverlapCap;
            _vgs.Value = vgs;
            _vds.Value = vds;
            _vbs.Value = vbs;
            _qgs.Value = (vgs - vgs1) * capgs + _qgs.GetPreviousValue(1);
            _qgd.Value = (vgd - vgd1) * capgd + _qgd.GetPreviousValue(1);
            _qgb.Value = (vgb1 - vgb1) * capgb + _qgb.GetPreviousValue(1);

            _qgs.Derive();
            var info = _qgs.GetContributions(capgs, vgs);
            c.Gs.G += info.Jacobian;
            c.Gs.C += info.Rhs;

            _qgd.Derive();
            info = _qgd.GetContributions(capgd, vgd);
            c.Gd.G += info.Jacobian;
            c.Gd.C += info.Rhs;

            _qgb.Derive();
            info = _qgb.GetContributions(capgb, vgb);
            c.Gb.G += info.Jacobian;
            c.Gb.C += info.Rhs;
        }
    }
}
