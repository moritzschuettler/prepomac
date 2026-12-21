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
    [PmxType(10086)]
    class CCreateElementSetFromElementQuality : PreprocessCommand
    {
        // Variables                                                                                                                
        [PmxKey(0)] private string _setName;
        [PmxKey(1)] private string _elementQualityMetric;
        [PmxKey(2)] private string[] _partNames;
        [PmxKey(3)] private bool _largerThan;
        [PmxKey(4)] private double _limit;
        [PmxKey(5)] private ElementShapeEnum _elementShapes;


        // Constructor                                                                                                              
        public CCreateElementSetFromElementQuality(string name, string elementQualityMetric, string[] partNames,
                                                   bool largerThan, double limit, ElementShapeEnum elementShapes)
            : base("Create element set from element qualities")
        {
            _setName = name;
            _elementQualityMetric = elementQualityMetric;
            _partNames = partNames;
            _largerThan = largerThan;
            _limit = limit;
            _elementShapes = elementShapes;
        }


        // Methods                                                                                                                  
        public override bool Execute(Controller receiver)
        {
            receiver.CreateElementSetFromElementQuality(_setName, _elementQualityMetric, _partNames, _largerThan, _limit,
                                                        _elementShapes);
            return true;
        }
        public override void ToPython(PythonJournalWriter writer)
        {
            List<string> arguments = new List<string>()
            {
                PythonValueFormatter.Text(_setName),
                PythonValueFormatter.Text(_elementQualityMetric),
                PythonValueFormatter.List(_partNames),
                PythonValueFormatter.Format(_largerThan),
                PythonValueFormatter.Number(_limit)
            };
            if (_elementShapes != 0) arguments.Add("element_shapes=" + PythonValueFormatter.Flags(_elementShapes));
            writer.Statement(writer.Call("pmx.model.element_sets", "add_from_quality", arguments.ToArray()));
            writer.CountEmittedCommand();
        }
        public override string GetCommandString()
        {
            return base.GetCommandString() + _setName;
        }
    }
}
