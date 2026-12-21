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
using CaeModel;
using CaeMesh;
using CaeGlobals;

namespace FileInOut.Output.Calculix
{
    [PmxType(3152)]
    internal class CalGravityLoad : CalLoad
    {
        // Variables                                                                                                                
        [PmxKey(0)] private GravityLoad _load;
        [PmxKey(1)] private ComplexLoadTypeEnum _complexLoadType;
        [PmxKey(2)] private string[] _regionNames;


        // Properties                                                                                                               


        // Constructor                                                                                                              
        public CalGravityLoad(GravityLoad load, string[] regionNames, ComplexLoadTypeEnum complexLoadType)
        {
            _load = load;
            _regionNames = regionNames;
            _complexLoadType = complexLoadType;
        }


        // Methods                                                                                                                  
        public override string GetKeywordString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("** Name: " + _load.Name);
            string amplitude = "";
            if (_load.AmplitudeName != Amplitude.DefaultAmplitudeName) amplitude = ", Amplitude=" + _load.AmplitudeName;
            //
            string loadCase = GetComplexLoadCase(_complexLoadType);
            //
            sb.AppendFormat("*Dload{0}{1}{2}{3}", amplitude, loadCase, OpTypeString(), Environment.NewLine);
            //
            return sb.ToString();
        }
        public override string GetDataString()
        {
            StringBuilder sb = new StringBuilder();
            //
            double ratio = GetComplexRatio(_complexLoadType, _load.PhaseDeg.Value);
            //
            Vec3D f = ratio * new Vec3D(_load.F1.Value, _load.F2.Value, _load.F3.Value);
            double len = f.Normalize();
            //
            foreach (var regionName in _regionNames)
            {
                sb.AppendFormat("{0}, Grav, {1}, {2}, {3}, {4}", regionName, len.ToCalculiX16String(),
                                f.X.ToCalculiX16String(), f.Y.ToCalculiX16String(), f.Z.ToCalculiX16String());
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
