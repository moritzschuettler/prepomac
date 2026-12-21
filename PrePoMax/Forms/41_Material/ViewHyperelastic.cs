// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.Collections.Generic;
using System.ComponentModel;
using DynamicTypeDescriptor;
using CaeGlobals;
using CaeModel;

namespace PrePoMax
{
    [PmxType(10550)]
    public class ViewHyperelastic : ViewMaterialProperty
    {
        // Variables                                                                                                                
        [PmxKey(0)] private List<HyperelasticDataPoint> _points;
        [PmxKey(1)] private HyperelasticModel _model;
        [PmxKey(2)] private int _order;
        [PmxKey(3)] private bool _temperatureDependent;


        // Properties                                                                                                               
        public override string Name
        {
            get { return "Hyperelastic"; }
        }
        //
        [Browsable(false)]
        public List<HyperelasticDataPoint> DataPoints { get { return _points; } set { _points = value; } }
        [Browsable(false)]
        public string[] CoefficientNames { get { return Hyperelastic.GetCoefficientNames(_model, _order); } }
        //
        [CategoryAttribute("Data")]
        [OrderedDisplayName(0, 2, "Model")]
        [Id(1, 1)]
        [DescriptionAttribute("Select the hyperelastic material model, which defines the strain energy potential.")]
        public HyperelasticModel Model { get { return _model; } set { _model = value; UpdateVisibility(); } }
        //
        [CategoryAttribute("Data")]
        [OrderedDisplayName(1, 2, "Order N")]
        [Id(2, 1)]
        [DescriptionAttribute("Select the order of the strain energy potential: 1, 2 or 3.")]
        public int Order { get { return _order; } set { SetOrder(value); } }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(0, 9, "C10")]
        [Id(1, 2)]
        [DescriptionAttribute("The coefficient of the first deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C10
        {
            get { return GetEquation(Hyperelastic.C10); }
            set { SetEquation(Hyperelastic.C10, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(1, 9, "C01")]
        [Id(2, 2)]
        [DescriptionAttribute("The coefficient of the second deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C01
        {
            get { return GetEquation(Hyperelastic.C01); }
            set { SetEquation(Hyperelastic.C01, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(2, 9, "C20")]
        [Id(3, 2)]
        [DescriptionAttribute("The coefficient of the square of the first deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C20
        {
            get { return GetEquation(Hyperelastic.C20); }
            set { SetEquation(Hyperelastic.C20, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(3, 9, "C11")]
        [Id(4, 2)]
        [DescriptionAttribute("The coefficient of the product of both deviatoric invariants.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C11
        {
            get { return GetEquation(Hyperelastic.C11); }
            set { SetEquation(Hyperelastic.C11, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(4, 9, "C02")]
        [Id(5, 2)]
        [DescriptionAttribute("The coefficient of the square of the second deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C02
        {
            get { return GetEquation(Hyperelastic.C02); }
            set { SetEquation(Hyperelastic.C02, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(5, 9, "C30")]
        [Id(6, 2)]
        [DescriptionAttribute("The coefficient of the cube of the first deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C30
        {
            get { return GetEquation(Hyperelastic.C30); }
            set { SetEquation(Hyperelastic.C30, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(6, 9, "C21")]
        [Id(7, 2)]
        [DescriptionAttribute("The coefficient of the square of the first and the second deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C21
        {
            get { return GetEquation(Hyperelastic.C21); }
            set { SetEquation(Hyperelastic.C21, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(7, 9, "C12")]
        [Id(8, 2)]
        [DescriptionAttribute("The coefficient of the first and the square of the second deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C12
        {
            get { return GetEquation(Hyperelastic.C12); }
            set { SetEquation(Hyperelastic.C12, value); }
        }
        //
        [CategoryAttribute("Invariant coefficients")]
        [OrderedDisplayName(8, 9, "C03")]
        [Id(9, 2)]
        [DescriptionAttribute("The coefficient of the cube of the second deviatoric invariant.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString C03
        {
            get { return GetEquation(Hyperelastic.C03); }
            set { SetEquation(Hyperelastic.C03, value); }
        }
        //
        [CategoryAttribute("Arruda-Boyce coefficients")]
        [OrderedDisplayName(0, 2, "μ")]
        [Id(1, 3)]
        [DescriptionAttribute("The initial shear modulus.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString Mu
        {
            get { return GetEquation(Hyperelastic.Mu); }
            set { SetEquation(Hyperelastic.Mu, value); }
        }
        //
        [CategoryAttribute("Arruda-Boyce coefficients")]
        [OrderedDisplayName(1, 2, "λm")]
        [Id(2, 3)]
        [DescriptionAttribute("The locking stretch, at which the chains are fully extended. It must be larger than 1.")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString LambdaM
        {
            get { return GetEquation(Hyperelastic.LambdaM); }
            set { SetEquation(Hyperelastic.LambdaM, value); }
        }
        //
        [CategoryAttribute("Ogden coefficients")]
        [OrderedDisplayName(0, 6, "μ1")]
        [Id(1, 4)]
        [DescriptionAttribute("The modulus of the first term.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString Mu1
        {
            get { return GetEquation(Hyperelastic.Mu1); }
            set { SetEquation(Hyperelastic.Mu1, value); }
        }
        //
        [CategoryAttribute("Ogden coefficients")]
        [OrderedDisplayName(1, 6, "α1")]
        [Id(2, 4)]
        [DescriptionAttribute("The stretch exponent of the first term.")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString Alpha1
        {
            get { return GetEquation(Hyperelastic.Alpha1); }
            set { SetEquation(Hyperelastic.Alpha1, value); }
        }
        //
        [CategoryAttribute("Ogden coefficients")]
        [OrderedDisplayName(2, 6, "μ2")]
        [Id(3, 4)]
        [DescriptionAttribute("The modulus of the second term.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString Mu2
        {
            get { return GetEquation(Hyperelastic.Mu2); }
            set { SetEquation(Hyperelastic.Mu2, value); }
        }
        //
        [CategoryAttribute("Ogden coefficients")]
        [OrderedDisplayName(3, 6, "α2")]
        [Id(4, 4)]
        [DescriptionAttribute("The stretch exponent of the second term.")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString Alpha2
        {
            get { return GetEquation(Hyperelastic.Alpha2); }
            set { SetEquation(Hyperelastic.Alpha2, value); }
        }
        //
        [CategoryAttribute("Ogden coefficients")]
        [OrderedDisplayName(4, 6, "μ3")]
        [Id(5, 4)]
        [DescriptionAttribute("The modulus of the third term.")]
        [TypeConverter(typeof(EquationPressureConverter))]
        public EquationString Mu3
        {
            get { return GetEquation(Hyperelastic.Mu3); }
            set { SetEquation(Hyperelastic.Mu3, value); }
        }
        //
        [CategoryAttribute("Ogden coefficients")]
        [OrderedDisplayName(5, 6, "α3")]
        [Id(6, 4)]
        [DescriptionAttribute("The stretch exponent of the third term.")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString Alpha3
        {
            get { return GetEquation(Hyperelastic.Alpha3); }
            set { SetEquation(Hyperelastic.Alpha3, value); }
        }
        //
        [CategoryAttribute("Compressibility")]
        [OrderedDisplayName(0, 3, "D1")]
        [Id(1, 5)]
        [DescriptionAttribute("The compressibility of the first volumetric term, equal to 2/K0 for the initial bulk modulus K0. A value of 0 is replaced by the solver with 0.1/G0 for the initial shear modulus G0, the compressibility of an initial Poisson's ratio of about 0.475.")]
        [TypeConverter(typeof(EquationCompressibilityConverter))]
        public EquationString D1
        {
            get { return GetEquation(Hyperelastic.D1); }
            set { SetEquation(Hyperelastic.D1, value); }
        }
        //
        [CategoryAttribute("Compressibility")]
        [OrderedDisplayName(1, 3, "D2")]
        [Id(2, 5)]
        [DescriptionAttribute("The compressibility of the second volumetric term. A value of 0 is replaced by the solver with (0.1/G0)² for the initial shear modulus G0.")]
        [TypeConverter(typeof(EquationCompressibilityConverter))]
        public EquationString D2
        {
            get { return GetEquation(Hyperelastic.D2); }
            set { SetEquation(Hyperelastic.D2, value); }
        }
        //
        [CategoryAttribute("Compressibility")]
        [OrderedDisplayName(2, 3, "D3")]
        [Id(3, 5)]
        [DescriptionAttribute("The compressibility of the third volumetric term. A value of 0 is replaced by the solver with (0.1/G0)³ for the initial shear modulus G0.")]
        [TypeConverter(typeof(EquationCompressibilityConverter))]
        public EquationString D3
        {
            get { return GetEquation(Hyperelastic.D3); }
            set { SetEquation(Hyperelastic.D3, value); }
        }


        // Constructors                                                                                                             
        public ViewHyperelastic(Hyperelastic hyperelastic, bool temperatureDependent)
        {
            _model = hyperelastic.Model;
            _order = hyperelastic.Order;
            _temperatureDependent = temperatureDependent;
            _points = new List<HyperelasticDataPoint>();
            string[] coefficientNames = hyperelastic.CoefficientNames;
            EquationContainer[][] data = hyperelastic.CoefficientsTemp;
            for (int i = 0; i < data.Length; i++) _points.Add(new HyperelasticDataPoint(data[i], coefficientNames));
            //
            base.DynamicCustomTypeDescriptor = ProviderInstaller.Install(this);
            CustomPropertyDescriptor orderProperty = DynamicCustomTypeDescriptor.GetProperty(nameof(Order));
            orderProperty.StatandardValues.Clear();
            orderProperty.PropertyFlags |= PropertyFlags.ExclusiveStandardValues;
            for (int order = 1; order <= Hyperelastic.MaxOrder; order++)
                orderProperty.StatandardValues.Add(new StandardValueAttribute(order));
            //
            UpdateVisibility();
        }


        // Methods                                                                                                                  
        private EquationString GetEquation(string coefficientName)
        {
            if (_points != null && _points.Count > 0) return _points[0].GetContainer(coefficientName).Equation;
            else return new EquationString("0");
        }
        private void SetEquation(string coefficientName, EquationString value)
        {
            if (_points != null && _points.Count > 0) _points[0].GetContainer(coefficientName).Equation = value;
        }
        private void SetOrder(int order)
        {
            if (order < 1 || order > Hyperelastic.MaxOrder)
                throw new CaeException("The order of the hyperelastic strain energy must be 1, 2 or 3.");
            _order = order;
            UpdateVisibility();
        }
        public void SetTemperatureDependence(bool temperatureDependent)
        {
            _temperatureDependent = temperatureDependent;
            UpdateVisibility();
        }
        private void UpdateVisibility()
        {
            if (DynamicCustomTypeDescriptor == null) return;
            //
            DynamicCustomTypeDescriptor.GetProperty(nameof(Order)).SetIsBrowsable(Hyperelastic.HasOrder(_model));
            string[] coefficientNames = CoefficientNames;
            foreach (string coefficientName in Hyperelastic.AllCoefficientNames)
            {
                bool browsable = !_temperatureDependent && Array.IndexOf(coefficientNames, coefficientName) >= 0;
                DynamicCustomTypeDescriptor.GetProperty(coefficientName).SetIsBrowsable(browsable);
            }
        }
        public override MaterialProperty GetBase()
        {
            string[] coefficientNames = CoefficientNames;
            EquationContainer[][] data = new EquationContainer[_points.Count][];
            for (int i = 0; i < _points.Count; i++)
            {
                data[i] = new EquationContainer[coefficientNames.Length + 1];
                for (int j = 0; j < coefficientNames.Length; j++)
                    data[i][j] = _points[i].GetContainer(coefficientNames[j]);
                data[i][coefficientNames.Length] = _points[i].Temperature;
            }
            return new Hyperelastic(_model, _order, data);
        }
    }
}
