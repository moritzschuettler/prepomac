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
using DynamicTypeDescriptor;
using System.Drawing;

namespace PrePoMax.Settings
{
    [PmxType(10489)]
    public class ViewPreSettings : IViewSettings, IReset
    {
        // Variables                                                                                                                
        [PmxKey(0)] private PreSettings _preSettings;
        [PmxKey(1)] private DynamicCustomTypeDescriptor _dctd = null;


        // Properties                                                                                                               
        [CategoryAttribute("Selection")]
        [OrderedDisplayName(0, 10, "Default geometry selection mode")]
        [DescriptionAttribute("Select the default geometry selection mode.")]
        public GeometrySelectModeEnum GeometrySelectMode
        {
            get { return _preSettings.GeometrySelectMode; }
            set { _preSettings.GeometrySelectMode = value; }
        }
        //
        [CategoryAttribute("Selection")]
        [OrderedDisplayName(1, 10, "Glow small selected items")]
        [DescriptionAttribute("Draw a glow around the selected items that are small on the screen.")]
        public bool GlowSmallSelectedItems
        {
            get { return _preSettings.GlowSmallSelectedItems; }
            set { _preSettings.GlowSmallSelectedItems = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(0, 10, "Symbol size")]
        [DescriptionAttribute("Select the symbol size.")]
        [TypeConverter(typeof(StringLengthPixelConverter))]
        public int SymbolSize
        {
            get { return _preSettings.SymbolSize; }
            set { _preSettings.SymbolSize = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(1, 10, "Node symbol size")]
        [DescriptionAttribute("Select the node symbol size.")]
        [TypeConverter(typeof(CaeGlobals.StringLengthPixelConverter))]
        public int NodeSymbolSize
        {
            get { return _preSettings.NodeSymbolSize; }
            set { _preSettings.NodeSymbolSize = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(2, 10, "Draw symbol edges")]
        [DescriptionAttribute("Draw symbol edges.")]
        public bool DrawSymbolEdges
        {
            get { return _preSettings.DrawSymbolEdges; }
            set { _preSettings.DrawSymbolEdges = value; }
        }


        // Constructors                                                                                                             
        public ViewPreSettings(PreSettings preSettings)
        {
            _preSettings = preSettings;
            _dctd = ProviderInstaller.Install(this);
            // Now lets display Yes/No instead of True/False
            _dctd.RenameBooleanPropertyToYesNo(nameof(GlowSmallSelectedItems));
            _dctd.RenameBooleanPropertyToYesNo(nameof(DrawSymbolEdges));
        }


        // Methods                                                                                                                  
        public ISettings GetBase()
        {
            return _preSettings;
        }

        public void Reset()
        {
            _preSettings.Reset();
        }
    }

}
