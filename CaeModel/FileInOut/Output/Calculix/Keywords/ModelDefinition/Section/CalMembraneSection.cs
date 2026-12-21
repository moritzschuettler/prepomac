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
    [PmxType(3102)]
    internal class CalMembraneSection : CalculixKeyword
    {
        // Variables                                                                                                                
        [PmxKey(0)] private MembraneSection _section;
        [NonSerialized] private string _elementSetName;
        [NonSerialized] private string _orientationName;


        // Properties                                                                                                               


        // Constructor                                                                                                              
        public CalMembraneSection(MembraneSection section)
            : this(section, section.RegionName, null)
        {
        }
        public CalMembraneSection(MembraneSection section, string elementSetName, string orientationName)
        {
            _section = section;
            _elementSetName = elementSetName;
            _orientationName = orientationName;
        }


        // Methods                                                                                                                  
        public override string GetKeywordString()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("*Membrane section, Elset={0}, Material={1}", _elementSetName, _section.MaterialName);
            if (_orientationName != null) sb.AppendFormat(", Orientation={0}", _orientationName);
            if (!double.IsNaN(_section.Offset.Value)) sb.AppendFormat(", Offset={0}", _section.Offset.Value.ToCalculiX16String());
            sb.AppendLine();
            //
            return sb.ToString();
        }
        public override string GetDataString()
        {
            return string.Format("{0}{1}", _section.Thickness.Value.ToCalculiX16String(), Environment.NewLine);
        }
    }
}
