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
using System.Text;
using CaeGlobals;
using CaeModel;

namespace FileInOut.Output.Calculix
{
    [PmxType(3292)]
    internal class CalHyperelastic : CalculixKeyword
    {
        // Variables                                                                                                                
        private const int MaxValuesPerLine = 8;
        [PmxKey(0)] private Hyperelastic _hyperelastic;
        [PmxKey(1)] private bool _temperatureDependent;


        // Properties                                                                                                               


        // Constructor                                                                                                              
        public CalHyperelastic(Hyperelastic hyperelastic, bool temperatureDependent)
        {
            _hyperelastic = hyperelastic;
            _temperatureDependent = temperatureDependent;
        }


        // Methods                                                                                                                  
        public override string GetKeywordString()
        {
            string order = Hyperelastic.HasOrder(_hyperelastic.Model) ? ", N=" + _hyperelastic.Order : "";
            return string.Format("*Hyperelastic, {0}{1}{2}", Hyperelastic.GetKeywordName(_hyperelastic.Model), order,
                                 Environment.NewLine);
        }
        public override string GetDataString()
        {
            StringBuilder sb = new StringBuilder();
            EquationContainer[][] data = _hyperelastic.CoefficientsTemp;
            int temperatureId = _hyperelastic.TemperatureId;
            //
            for (int i = 0; i < data.Length; i++)
            {
                List<string> values = new List<string>();
                for (int j = 0; j < temperatureId; j++) values.Add(data[i][j].Value.ToCalculiX16String());
                if (_temperatureDependent) values.Add(data[i][temperatureId].Value.ToCalculiX16String());
                //
                for (int j = 0; j < values.Count; j += MaxValuesPerLine)
                {
                    int count = Math.Min(MaxValuesPerLine, values.Count - j);
                    sb.Append(string.Join(", ", values.GetRange(j, count))).Append(Environment.NewLine);
                }
                if (!_temperatureDependent) break;
            }
            return sb.ToString();
        }
    }
}
