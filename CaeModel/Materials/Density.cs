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
    [PmxType(3175)]
    public class Density : MaterialProperty
    {
        // Variables                                                                                                                
        [PmxKey(0)] private EquationContainer[][] _densityTemp;         //ISerializable


        // Properties                                                                                                               
        public EquationContainer[][] DensityTemp { get { return _densityTemp; } set { SetDensityTemp(value); } }


        // Constructors                                                                                                             
        public Density(double[][] densityTemp)
        {
            SetDensityTemp(densityTemp, false);
        }
        public Density(EquationContainer[][] densityTemp)
        {
            SetDensityTemp(densityTemp, false);
        }
        public Density(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_densityTemp":
                        // Compatibility for version v1.4.0
                        if (entry.Value is double[][] values)
                            SetDensityTemp(values, false);
                        else
                            SetDensityTemp((EquationContainer[][])entry.Value, false);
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
            SetDensityTemp(_densityTemp, false);
        }
        private void SetDensityTemp(double[][] value, bool checkEquation = true)
        {
            _densityTemp = new EquationContainer[value.Length][];
            //
            for (int i = 0; i < value.Length; i++)
            {
                _densityTemp[i] = new EquationContainer[2];
                _densityTemp[i][0] = new EquationContainer(typeof(StringDensityConverter), value[i][0]);
                _densityTemp[i][1] = new EquationContainer(typeof(StringTemperatureConverter), value[i][1]);
            }
            SetDensityTemp(_densityTemp, checkEquation);
        }
        private void SetDensityTemp(EquationContainer[][] value, bool checkEquation = true)
        {
            EquationContainer.SetAndCheck(ref _densityTemp, value, new Func<double, double>[] { CheckPositive, null },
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
            for (int i = 1; i < _densityTemp.Length; i++)
            {
                if (_densityTemp[i][1].Value <= _densityTemp[i - 1][1].Value)
                    throw new CaeException("Density temperatures must be strictly increasing.");
            }
        }
        // IContainsEquations
        public override void CheckEquations()
        {
            for (int i = 0; i < _densityTemp.Length; i++)
            {
                _densityTemp[i][0].CheckEquation();
                _densityTemp[i][1].CheckEquation();
            }
        }
    }
}
