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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CaeGlobals;
using System.Runtime.Serialization;
using CaeResults;
using FileInOut.Output.Calculix;
using System.Xml.Linq;

namespace CaeModel
{
    [PmxType(3176)]
    public class Elastic : MaterialProperty
    {
        // Variables                                                                                                                
        [PmxKey(0)] private EquationContainer[][] _youngsPoissonsTemp;         //ISerializable


        // Properties                                                                                                               
        public EquationContainer[][] YoungsPoissonsTemp
        {
            get { return _youngsPoissonsTemp; }
            set { SetYoungsPoissonsTemp(value); }
        }


        // Constructors                                                                                                             
        public Elastic(double[][] youngsPoissonsTemp)
        {
            SetYoungsPoissonsTemp(youngsPoissonsTemp, false);
        }
        public Elastic(EquationContainer[][] youngsPoissonsTemp)
        {
            SetYoungsPoissonsTemp(youngsPoissonsTemp, false);
        }
        public Elastic(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            // Compatibility for version v1.0.0
            double youngsModulus = double.NaN;
            double poissonsRatio = double.NaN;
            //
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_youngsPoissonsTemp":
                        // Compatibility for version v1.4.0
                        if (entry.Value is double[][] values)
                            SetYoungsPoissonsTemp(values, false);
                        else
                            SetYoungsPoissonsTemp((EquationContainer[][])entry.Value, false);
                        break;
                    case "_youngsModulus":
                        youngsModulus = (double)entry.Value;
                        break;
                    case "_poissonsRatio":
                        poissonsRatio = (double)entry.Value;
                        break;
                    default:
                        break;
                }
            }
            //
            if (!double.IsNaN(youngsModulus) && !double.IsNaN(poissonsRatio))
            {
                double[][] values = new double[][] { new double[] { youngsModulus, poissonsRatio, 0 } };
                SetYoungsPoissonsTemp(values, false);
            }
        }


        // Methods                                                                                                                  
        [OnDeserialized]
        private void RestoreEquationCallbacks(StreamingContext context)
        {
            SetYoungsPoissonsTemp(_youngsPoissonsTemp, false);
        }
        private void SetYoungsPoissonsTemp(double[][] value, bool checkEquation = true)
        {
            _youngsPoissonsTemp = new EquationContainer[value.Length][];
            //
            for (int i = 0; i < value.Length; i++)
            {
                _youngsPoissonsTemp[i] = new EquationContainer[3];
                _youngsPoissonsTemp[i][0] = new EquationContainer(typeof(StringPressureConverter), value[i][0]);
                _youngsPoissonsTemp[i][1] = new EquationContainer(typeof(StringDoubleConverter), value[i][1]);
                _youngsPoissonsTemp[i][2] = new EquationContainer(typeof(StringTemperatureConverter), value[i][2]);
            }
            SetYoungsPoissonsTemp(_youngsPoissonsTemp, checkEquation);
        }
        private void SetYoungsPoissonsTemp(EquationContainer[][] value, bool checkEquation = true)
        {
            EquationContainer.SetAndCheck(ref _youngsPoissonsTemp, value,
                                          new Func<double, double>[] { CheckPositive, CheckPoissonsRatio, null }, checkEquation);
        }
        //
        private double CheckPositive(double value)
        {
            if (value <= 0) throw new CaeException(_positive);
            else return value;
        }
        public void CheckTemperatures()
        {
            for (int i = 1; i < _youngsPoissonsTemp.Length; i++)
            {
                if (_youngsPoissonsTemp[i][2].Value <= _youngsPoissonsTemp[i - 1][2].Value)
                    throw new CaeException("Elastic temperatures must be strictly increasing.");
            }
        }
        // IContainsEquations
        public override void CheckEquations()
        {
            for (int i = 0; i < _youngsPoissonsTemp.Length; i++)
            {
                _youngsPoissonsTemp[i][0].CheckEquation();
                _youngsPoissonsTemp[i][1].CheckEquation();
                _youngsPoissonsTemp[i][2].CheckEquation();
            }
        }
    }
}
