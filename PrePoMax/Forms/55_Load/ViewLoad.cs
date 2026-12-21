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
using CaeMesh;
using System.ComponentModel;
using CaeGlobals;
using System.Drawing.Design;
using DynamicTypeDescriptor;

namespace PrePoMax
{
    [PmxType(10469)]
    public abstract class ViewLoad: ViewMultiRegion
    {
        // Variables                                                                                                                
        [PmxKey(0)] private string _selectionHidden;


        // Properties                                                                                                               
        [CategoryAttribute("Data")]
        [OrderedDisplayName(0, 10, "Name")]
        [DescriptionAttribute("Name of the load.")]
        [Id(1, 1)]
        public abstract string Name { get; set; }
        //
        [CategoryAttribute("Region")]
        [OrderedDisplayName(0, 10, "Region type")]
        [DescriptionAttribute("Select the region type for the creation of the load.")]
        [Id(1, 2)]
        public override string RegionType
        {
            get { return base.RegionType; }
            set
            {
                base.RegionType = value;
                // A whole model load names no region
                if (GetBase().RegionType == RegionTypeEnum.WholeModel) GetBase().RegionName = "";
            }
        }
        //
        [CategoryAttribute("Region")]
        [OrderedDisplayName(1, 10, "Hidden")]
        [DescriptionAttribute("Hidden.")]
        [Id(2, 2)]
        public string SelectionHidden { get { return _selectionHidden; } set { _selectionHidden = value; } }
        //
        [CategoryAttribute("Time/Frequency")]
        [OrderedDisplayName(0, 10, "Amplitude")]
        [DescriptionAttribute("Select the amplitude for the load.")]
        [Id(1, 18)]
        public abstract string AmplitudeName { get; set; }
        //
        [CategoryAttribute("Orientation")]
        [DisplayName("Coordinate system")]
        [DescriptionAttribute("Select the coordinate system for the boundary condition.")]
        [Id(1, 19)]
        public abstract string CoordinateSystemName { get; set; }
        //
        [Category("Appearance")]
        [DisplayName("Color")]
        [Description("Select load color.")]
        [Editor(typeof(UserControls.ColorEditorEx), typeof(UITypeEditor))]
        [Id(1, 20)]
        public abstract System.Drawing.Color Color { get; set; }


        // Constructors                                                                                                             


        // Methods                                                                                                                  
        public abstract CaeModel.Load GetBase();
        public override void UpdateRegionVisibility()
        {
            base.UpdateRegionVisibility();
            // Hide SelectionHidden
            if (base.RegionType == RegionTypeEnum.Selection.ToFriendlyString() ||
                base.RegionType == RegionTypeEnum.WholeModel.ToFriendlyString())
            {
                DynamicCustomTypeDescriptor.GetProperty(nameof(SelectionHidden)).SetIsBrowsable(false);
            }
        }
        public void PopulateAmplitudeNames(string[] amplitudeNames)
        {
            List<string> names = new List<string>() { CaeModel.Amplitude.DefaultAmplitudeName };
            names.AddRange(amplitudeNames);
            DynamicCustomTypeDescriptor.PopulateOptionalProperty(nameof(AmplitudeName), names.ToArray(), false, 2);
        }
        public void PopulateCoordinateSystemNames(string[] coordinateSystemNames)
        {
            List<string> names = new List<string>() { CoordinateSystem.DefaultCoordinateSystemName };
            names.AddRange(coordinateSystemNames);
            DynamicCustomTypeDescriptor.PopulateOptionalProperty(nameof(CoordinateSystemName), names.ToArray(),
                                                                 false, 2);
        }
    }
}
