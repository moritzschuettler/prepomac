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
using System.ComponentModel;
using CaeGlobals;
using System.IO;
using DynamicTypeDescriptor;
using System.Drawing;
using System.Runtime.Serialization;

namespace PrePoMax
{
    [PmxType(10541)]
    public class PreSettings : ISettings
    {
        // Variables                                                                                                                
        [PmxKey(0)] private GeometrySelectModeEnum _geometrySelectMode;
        [PmxKey(10)] private int _symbolSize;
        [PmxKey(11)] private int _nodeSymbolSize;
        [PmxKey(12)] private bool _drawSymbolEdges;
        [PmxKey(16)] private bool _glowSmallSelectedItems;


        // Properties                                                                                                               
        public GeometrySelectModeEnum GeometrySelectMode
        {
            get { return _geometrySelectMode; }
            set { _geometrySelectMode = value; }
        }
        public bool GlowSmallSelectedItems
        {
            get { return _glowSmallSelectedItems; }
            set { _glowSmallSelectedItems = value; }
        }
        public int SymbolSize
        {
            get { return _symbolSize; }
            set 
            {
                _symbolSize = value;
                if (_symbolSize < 1) _symbolSize = 1;
            }
        }
        public int NodeSymbolSize
        {
            get { return _nodeSymbolSize; }
            set
            {
                _nodeSymbolSize = value;
                if (_nodeSymbolSize < 1) _nodeSymbolSize = 1;
            }
        }
        public int HighlightNodeSymbolSize { get { return _nodeSymbolSize + 3; } }
        public bool DrawSymbolEdges
        {
            get { return _drawSymbolEdges; }
            set { _drawSymbolEdges = value; }
        }


        // Constructors                                                                                                             
        public PreSettings()
        {
            Reset();
        }


        // Methods                                                                                                                  
        public void CheckValues()
        {
        }
        public void Reset()
        {
            _glowSmallSelectedItems = true;
            _geometrySelectMode = GeometrySelectModeEnum.SelectLocation;
            _symbolSize = 50;
            _nodeSymbolSize = 5;
            _drawSymbolEdges = true;
        }
      
    }
}
