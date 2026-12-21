// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.ComponentModel;
using CaeGlobals;
using CaeModel;

namespace PrePoMax
{
    [PmxType(10551)]
    public class HyperelasticDataPoint : TempDataPoint
    {
        // Variables                                                                                                                
        [PmxKey(0)] private EquationContainer _c10;
        [PmxKey(1)] private EquationContainer _c01;
        [PmxKey(2)] private EquationContainer _c20;
        [PmxKey(3)] private EquationContainer _c11;
        [PmxKey(4)] private EquationContainer _c02;
        [PmxKey(5)] private EquationContainer _c30;
        [PmxKey(6)] private EquationContainer _c21;
        [PmxKey(7)] private EquationContainer _c12;
        [PmxKey(8)] private EquationContainer _c03;
        [PmxKey(9)] private EquationContainer _mu;
        [PmxKey(10)] private EquationContainer _lambdaM;
        [PmxKey(11)] private EquationContainer _mu1;
        [PmxKey(12)] private EquationContainer _alpha1;
        [PmxKey(13)] private EquationContainer _mu2;
        [PmxKey(14)] private EquationContainer _alpha2;
        [PmxKey(15)] private EquationContainer _mu3;
        [PmxKey(16)] private EquationContainer _alpha3;
        [PmxKey(17)] private EquationContainer _d1;
        [PmxKey(18)] private EquationContainer _d2;
        [PmxKey(19)] private EquationContainer _d3;


        // Properties                                                                                                               
        [DisplayName("C10\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C10Eq { get { return _c10.Equation; } set { _c10.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C10 { get { return _c10; } set { _c10 = value; } }
        //
        [DisplayName("C01\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C01Eq { get { return _c01.Equation; } set { _c01.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C01 { get { return _c01; } set { _c01 = value; } }
        //
        [DisplayName("C20\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C20Eq { get { return _c20.Equation; } set { _c20.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C20 { get { return _c20; } set { _c20 = value; } }
        //
        [DisplayName("C11\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C11Eq { get { return _c11.Equation; } set { _c11.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C11 { get { return _c11; } set { _c11 = value; } }
        //
        [DisplayName("C02\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C02Eq { get { return _c02.Equation; } set { _c02.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C02 { get { return _c02; } set { _c02 = value; } }
        //
        [DisplayName("C30\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C30Eq { get { return _c30.Equation; } set { _c30.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C30 { get { return _c30; } set { _c30 = value; } }
        //
        [DisplayName("C21\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C21Eq { get { return _c21.Equation; } set { _c21.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C21 { get { return _c21; } set { _c21 = value; } }
        //
        [DisplayName("C12\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C12Eq { get { return _c12.Equation; } set { _c12.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C12 { get { return _c12; } set { _c12 = value; } }
        //
        [DisplayName("C03\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString C03Eq { get { return _c03.Equation; } set { _c03.Equation = value; } }
        [Browsable(false)]
        public EquationContainer C03 { get { return _c03; } set { _c03 = value; } }
        //
        [DisplayName("μ\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString MuEq { get { return _mu.Equation; } set { _mu.Equation = value; } }
        [Browsable(false)]
        public EquationContainer Mu { get { return _mu; } set { _mu = value; } }
        //
        [DisplayName("λm\n[?]")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString LambdaMEq { get { return _lambdaM.Equation; } set { _lambdaM.Equation = value; } }
        [Browsable(false)]
        public EquationContainer LambdaM { get { return _lambdaM; } set { _lambdaM = value; } }
        //
        [DisplayName("μ1\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString Mu1Eq { get { return _mu1.Equation; } set { _mu1.Equation = value; } }
        [Browsable(false)]
        public EquationContainer Mu1 { get { return _mu1; } set { _mu1 = value; } }
        //
        [DisplayName("α1\n[?]")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString Alpha1Eq { get { return _alpha1.Equation; } set { _alpha1.Equation = value; } }
        [Browsable(false)]
        public EquationContainer Alpha1 { get { return _alpha1; } set { _alpha1 = value; } }
        //
        [DisplayName("μ2\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString Mu2Eq { get { return _mu2.Equation; } set { _mu2.Equation = value; } }
        [Browsable(false)]
        public EquationContainer Mu2 { get { return _mu2; } set { _mu2 = value; } }
        //
        [DisplayName("α2\n[?]")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString Alpha2Eq { get { return _alpha2.Equation; } set { _alpha2.Equation = value; } }
        [Browsable(false)]
        public EquationContainer Alpha2 { get { return _alpha2; } set { _alpha2 = value; } }
        //
        [DisplayName("μ3\n[?]")]
        [TypeConverter(typeof(EquationPressureFromConverter))]
        public EquationString Mu3Eq { get { return _mu3.Equation; } set { _mu3.Equation = value; } }
        [Browsable(false)]
        public EquationContainer Mu3 { get { return _mu3; } set { _mu3 = value; } }
        //
        [DisplayName("α3\n[?]")]
        [TypeConverter(typeof(EquationDoubleConverter))]
        public EquationString Alpha3Eq { get { return _alpha3.Equation; } set { _alpha3.Equation = value; } }
        [Browsable(false)]
        public EquationContainer Alpha3 { get { return _alpha3; } set { _alpha3 = value; } }
        //
        [DisplayName("D1\n[?]")]
        [TypeConverter(typeof(EquationCompressibilityFromConverter))]
        public EquationString D1Eq { get { return _d1.Equation; } set { _d1.Equation = value; } }
        [Browsable(false)]
        public EquationContainer D1 { get { return _d1; } set { _d1 = value; } }
        //
        [DisplayName("D2\n[?]")]
        [TypeConverter(typeof(EquationCompressibilityFromConverter))]
        public EquationString D2Eq { get { return _d2.Equation; } set { _d2.Equation = value; } }
        [Browsable(false)]
        public EquationContainer D2 { get { return _d2; } set { _d2 = value; } }
        //
        [DisplayName("D3\n[?]")]
        [TypeConverter(typeof(EquationCompressibilityFromConverter))]
        public EquationString D3Eq { get { return _d3.Equation; } set { _d3.Equation = value; } }
        [Browsable(false)]
        public EquationContainer D3 { get { return _d3; } set { _d3 = value; } }


        // Constructors                                                                                                             
        public HyperelasticDataPoint()
            : base(0)
        {
            _c10 = Hyperelastic.CreateContainer(Hyperelastic.C10, 0);
            _c01 = Hyperelastic.CreateContainer(Hyperelastic.C01, 0);
            _c20 = Hyperelastic.CreateContainer(Hyperelastic.C20, 0);
            _c11 = Hyperelastic.CreateContainer(Hyperelastic.C11, 0);
            _c02 = Hyperelastic.CreateContainer(Hyperelastic.C02, 0);
            _c30 = Hyperelastic.CreateContainer(Hyperelastic.C30, 0);
            _c21 = Hyperelastic.CreateContainer(Hyperelastic.C21, 0);
            _c12 = Hyperelastic.CreateContainer(Hyperelastic.C12, 0);
            _c03 = Hyperelastic.CreateContainer(Hyperelastic.C03, 0);
            _mu = Hyperelastic.CreateContainer(Hyperelastic.Mu, 0);
            _lambdaM = Hyperelastic.CreateContainer(Hyperelastic.LambdaM, 0);
            _mu1 = Hyperelastic.CreateContainer(Hyperelastic.Mu1, 0);
            _alpha1 = Hyperelastic.CreateContainer(Hyperelastic.Alpha1, 0);
            _mu2 = Hyperelastic.CreateContainer(Hyperelastic.Mu2, 0);
            _alpha2 = Hyperelastic.CreateContainer(Hyperelastic.Alpha2, 0);
            _mu3 = Hyperelastic.CreateContainer(Hyperelastic.Mu3, 0);
            _alpha3 = Hyperelastic.CreateContainer(Hyperelastic.Alpha3, 0);
            _d1 = Hyperelastic.CreateContainer(Hyperelastic.D1, 0);
            _d2 = Hyperelastic.CreateContainer(Hyperelastic.D2, 0);
            _d3 = Hyperelastic.CreateContainer(Hyperelastic.D3, 0);
        }
        public HyperelasticDataPoint(EquationContainer[] data, string[] coefficientNames)
            : this()
        {
            for (int i = 0; i < coefficientNames.Length; i++) SetContainer(coefficientNames[i], data[i]);
            Temperature = data[coefficientNames.Length];
        }


        // Methods                                                                                                                  
        public EquationContainer GetContainer(string coefficientName)
        {
            switch (coefficientName)
            {
                case Hyperelastic.C10: return _c10;
                case Hyperelastic.C01: return _c01;
                case Hyperelastic.C20: return _c20;
                case Hyperelastic.C11: return _c11;
                case Hyperelastic.C02: return _c02;
                case Hyperelastic.C30: return _c30;
                case Hyperelastic.C21: return _c21;
                case Hyperelastic.C12: return _c12;
                case Hyperelastic.C03: return _c03;
                case Hyperelastic.Mu: return _mu;
                case Hyperelastic.LambdaM: return _lambdaM;
                case Hyperelastic.Mu1: return _mu1;
                case Hyperelastic.Alpha1: return _alpha1;
                case Hyperelastic.Mu2: return _mu2;
                case Hyperelastic.Alpha2: return _alpha2;
                case Hyperelastic.Mu3: return _mu3;
                case Hyperelastic.Alpha3: return _alpha3;
                case Hyperelastic.D1: return _d1;
                case Hyperelastic.D2: return _d2;
                case Hyperelastic.D3: return _d3;
                default: throw new NotSupportedException();
            }
        }
        private void SetContainer(string coefficientName, EquationContainer container)
        {
            switch (coefficientName)
            {
                case Hyperelastic.C10: _c10 = container; break;
                case Hyperelastic.C01: _c01 = container; break;
                case Hyperelastic.C20: _c20 = container; break;
                case Hyperelastic.C11: _c11 = container; break;
                case Hyperelastic.C02: _c02 = container; break;
                case Hyperelastic.C30: _c30 = container; break;
                case Hyperelastic.C21: _c21 = container; break;
                case Hyperelastic.C12: _c12 = container; break;
                case Hyperelastic.C03: _c03 = container; break;
                case Hyperelastic.Mu: _mu = container; break;
                case Hyperelastic.LambdaM: _lambdaM = container; break;
                case Hyperelastic.Mu1: _mu1 = container; break;
                case Hyperelastic.Alpha1: _alpha1 = container; break;
                case Hyperelastic.Mu2: _mu2 = container; break;
                case Hyperelastic.Alpha2: _alpha2 = container; break;
                case Hyperelastic.Mu3: _mu3 = container; break;
                case Hyperelastic.Alpha3: _alpha3 = container; break;
                case Hyperelastic.D1: _d1 = container; break;
                case Hyperelastic.D2: _d2 = container; break;
                case Hyperelastic.D3: _d3 = container; break;
                default: throw new NotSupportedException();
            }
        }
    }
}
