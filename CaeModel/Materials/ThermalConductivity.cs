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
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using CaeGlobals;

namespace CaeModel
{
    [PmxType(3186)]
    public class ThermalConductivity : MaterialProperty
    {
        // Variables                                                                                                                
        [PmxKey(0)] private EquationContainer[][] _thermalConductivityTemp;


        // Properties                                                                                                               
        public EquationContainer[][] ThermalConductivityTemp
        {
            get { return _thermalConductivityTemp; }
            set { SetThermalConductivityTemp(value); }
        }


        // Constructors                                                                                                             
        public ThermalConductivity(double[][] thermalConductivityTemp)
        {
            SetThermalConductivityTemp(thermalConductivityTemp, false);
        }
        public ThermalConductivity(EquationContainer[][] thermalConductivityTemp)
        {
            SetThermalConductivityTemp(thermalConductivityTemp, false);
        }
        public ThermalConductivity(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_thermalConductivityTemp":
                        // Compatibility for version v1.4.0
                        if (entry.Value is double[][] values)
                            SetThermalConductivityTemp(values, false);
                        else
                            SetThermalConductivityTemp((EquationContainer[][])entry.Value, false);
                        break;
                    default:
                        break;
                }
            }
        }


        // Methods                                                                                                                  
        [OnDeserialized]
        private void RestoreEquationCallbacks(StreamingContext context)
        {
            SetThermalConductivityTemp(_thermalConductivityTemp, false);
        }
        private void SetThermalConductivityTemp(double[][] value, bool checkEquation = true)
        {
            _thermalConductivityTemp = new EquationContainer[value.Length][];
            //
            for (int i = 0; i < value.Length; i++)
            {
                _thermalConductivityTemp[i] = new EquationContainer[2];
                _thermalConductivityTemp[i][0] = new EquationContainer(typeof(StringThermalConductivityConverter), value[i][0]);
                _thermalConductivityTemp[i][1] = new EquationContainer(typeof(StringTemperatureConverter), value[i][1]);
            }
            SetThermalConductivityTemp(_thermalConductivityTemp, checkEquation);
        }
        private void SetThermalConductivityTemp(EquationContainer[][] value, bool checkEquation = true)
        {
            EquationContainer.SetAndCheck(ref _thermalConductivityTemp, value, new Func<double, double>[] { CheckPositive, null },
                                          checkEquation);
        }
        //
        private double CheckPositive(double value)
        {
            if (value <= 0) throw new CaeException(_positive);
            else return value;
        }
        public void CheckTemperatures()
        {
            for (int i = 1; i < _thermalConductivityTemp.Length; i++)
            {
                if (_thermalConductivityTemp[i][1].Value <= _thermalConductivityTemp[i - 1][1].Value)
                    throw new CaeException("Thermal conductivity temperatures must be strictly increasing.");
            }
        }
        // IContainsEquations
        public override void CheckEquations()
        {
            for (int i = 0; i < _thermalConductivityTemp.Length; i++)
            {
                _thermalConductivityTemp[i][0].CheckEquation();
                _thermalConductivityTemp[i][1].CheckEquation();
            }
        }
    }
}
