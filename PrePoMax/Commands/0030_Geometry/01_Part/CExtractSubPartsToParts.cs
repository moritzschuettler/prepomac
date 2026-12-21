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
using PrePoMax;
using CaeModel;
using CaeMesh;
using CaeGlobals;
using PrePoMax.Python.Journal;


namespace PrePoMax.Commands
{
    [PmxType(10554)]
    class CExtractSubPartsToParts : PreprocessCommand
    {
        // Variables
        [PmxKey(0)] private string[] _subPartNames;


        // Constructor
        public CExtractSubPartsToParts(string[] subPartNames)
            : base("Extract sub-parts to parts")
        {
            _subPartNames = subPartNames.ToArray();
        }


        // Methods
        public override bool Execute(Controller receiver)
        {
            receiver.ExtractSubPartsToParts(_subPartNames);
            return true;
        }
        public override void ToPython(PythonJournalWriter writer)
        {
            writer.Statement(writer.Call("pmx.model.geometry.parts", "extract_sub_parts",
                                         PythonValueFormatter.List(_subPartNames)));
            writer.CountEmittedCommand();
        }
        public override string GetCommandString()
        {
            return base.GetCommandString() + GetArrayAsString(_subPartNames);
        }
    }
}
