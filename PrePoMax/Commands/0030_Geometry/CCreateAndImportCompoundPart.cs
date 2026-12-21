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
    [PmxType(10056)]
    class CCreateAndImportCompoundPart : PreprocessCommand
    {
        // Variables                                                                                                                
        [PmxKey(0)] private string[] _partNames;
        [PmxKey(1)] private bool _extractSubPartsAndGroupBaseParts;
        [PmxKey(2)] private bool _mergeShellSubParts;


        // Constructor                                                                                                              
        public CCreateAndImportCompoundPart(string[] partNames)
            : this(partNames, false)
        {
        }
        public CCreateAndImportCompoundPart(string[] partNames, bool mergeShellSubParts)
            : base(mergeShellSubParts ? "Create merged compound part" : "Create compound part")
        {
            _partNames = partNames;
            _extractSubPartsAndGroupBaseParts = true;
            _mergeShellSubParts = mergeShellSubParts;
        }


        // Methods                                                                                                                  
        public override bool Execute(Controller receiver)
        {
            receiver.CreateAndImportCompoundPart(_partNames, _extractSubPartsAndGroupBaseParts, _mergeShellSubParts,
                                                 out string compoundPartName, out string[] importedFileNames);
            return true;
        }

        public override void ToPython(PythonJournalWriter writer)
        {
            writer.Statement(writer.Call("pmx.model.geometry.parts",
                                         _mergeShellSubParts ? "add_merged_compound" : "add_compound",
                                         PythonValueFormatter.List(_partNames)));
            writer.CountEmittedCommand();
        }
        public override string GetCommandString()
        {
            return base.GetCommandString() + GetArrayAsString(_partNames);
        }
    }
}
