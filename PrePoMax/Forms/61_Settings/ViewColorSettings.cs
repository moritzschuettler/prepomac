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
using System.Drawing.Design;

namespace PrePoMax.Settings
{
    [PmxType(10479)]
    public class ViewColorSettings : IViewSettings, IReset
    {
        // Variables                                                                                                                
        [PmxKey(0)] private ColorSettings _colorSettings;
        [PmxKey(1)] private DynamicCustomTypeDescriptor _dctd = null;


        // Properties                                                                                                               
        [CategoryAttribute("Face orientation")]
        [OrderedDisplayName(0, 10, "Front face color")]
        [DescriptionAttribute("Select the front shell face color.")]
        [Id(1, 2)]
        public Color FrontFaceColor
        {
            get { return _colorSettings.FrontFaceColor; }
            set { _colorSettings.FrontFaceColor = value; }
        }
        //
        [CategoryAttribute("Face orientation")]
        [OrderedDisplayName(1, 10, "Back face color")]
        [DescriptionAttribute("Select the back shell face color.")]
        [Id(2, 2)]
        public Color BackFaceColor
        {
            get { return _colorSettings.BackFaceColor; }
            set { _colorSettings.BackFaceColor = value; }
        }
        //
        [CategoryAttribute("Mesh types")]
        [OrderedDisplayName(0, 10, "Transfinite color")]
        [DescriptionAttribute("Select the color of the parts and shell faces that can be meshed by the transfinite " +
                              "algorithm.")]
        [Id(1, 3)]
        public Color TransfiniteMeshColor
        {
            get { return _colorSettings.TransfiniteMeshColor; }
            set { _colorSettings.TransfiniteMeshColor = value; }
        }
        //
        [CategoryAttribute("Mesh types")]
        [OrderedDisplayName(1, 10, "Sweep color")]
        [DescriptionAttribute("Select the color of the parts that can be swept.")]
        [Id(2, 3)]
        public Color SweepMeshColor
        {
            get { return _colorSettings.SweepMeshColor; }
            set { _colorSettings.SweepMeshColor = value; }
        }
        //
        [CategoryAttribute("Mesh types")]
        [OrderedDisplayName(2, 10, "Revolve color")]
        [DescriptionAttribute("Select the color of the parts that are swept by turning them about an axis they touch.")]
        [Id(3, 3)]
        public Color RevolveMeshColor
        {
            get { return _colorSettings.RevolveMeshColor; }
            set { _colorSettings.RevolveMeshColor = value; }
        }
        //
        [CategoryAttribute("Mesh types")]
        [OrderedDisplayName(3, 10, "Tetrahedral color")]
        [DescriptionAttribute("Select the color of the solid parts that can only be meshed by tetrahedra.")]
        [Id(4, 3)]
        public Color TetrahedralMeshColor
        {
            get { return _colorSettings.TetrahedralMeshColor; }
            set { _colorSettings.TetrahedralMeshColor = value; }
        }
        //
        [CategoryAttribute("Mesh types")]
        [OrderedDisplayName(4, 10, "Free color")]
        [DescriptionAttribute("Select the color of the shell faces that are meshed without a structured grid.")]
        [Id(5, 3)]
        public Color FreeMeshColor
        {
            get { return _colorSettings.FreeMeshColor; }
            set { _colorSettings.FreeMeshColor = value; }
        }
        //
        [CategoryAttribute("Mesh types")]
        [OrderedDisplayName(5, 10, "Other color")]
        [DescriptionAttribute("Select the color of the parts meshed in any other way, such as the stl based parts.")]
        [Id(6, 3)]
        public Color OtherMeshColor
        {
            get { return _colorSettings.OtherMeshColor; }
            set { _colorSettings.OtherMeshColor = value; }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(0, 20, "Color palette")]
        [DescriptionAttribute("Select the color palette to fill in the ten colors. " +
                              "Each color can then be changed individually, which switches the palette to Custom.")]
        [Id(1, 1)]
        public ColorPaletteEnum ColorPalette
        {
            get { return _colorSettings.ColorPalette; }
            set
            {
                _colorSettings.ColorPalette = value;
                _colorSettings.ApplyColorPalette();
                UpdateVisibilities();
            }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(1, 20, "Saturation")]
        [DescriptionAttribute("Set the saturation of the palette colors in percent. A value of 100 keeps the " +
                              "original palette colors, lower values wash them out and brighten them and higher " +
                              "values make them more vivid. Values from 10 to 200 are allowed.")]
        [Id(2, 1)]
        public double Saturation
        {
            get { return _colorSettings.Saturation; }
            set
            {
                _colorSettings.Saturation = value;
                _colorSettings.ApplyColorPalette();
            }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(2, 20, "Color 1")]
        [DescriptionAttribute("Select the first color.")]
        [Id(3, 1)]
        public Color Color1
        {
            get { return _colorSettings.ColorTable[0]; }
            set { SetTableColor(0, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(3, 20, "Color 2")]
        [DescriptionAttribute("Select the second color.")]
        [Id(4, 1)]
        public Color Color2
        {
            get { return _colorSettings.ColorTable[1]; }
            set { SetTableColor(1, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(4, 20, "Color 3")]
        [DescriptionAttribute("Select the third color.")]
        [Id(5, 1)]
        public Color Color3
        {
            get { return _colorSettings.ColorTable[2]; }
            set { SetTableColor(2, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(5, 20, "Color 4")]
        [DescriptionAttribute("Select the fourth color.")]
        [Id(6, 1)]
        public Color Color4
        {
            get { return _colorSettings.ColorTable[3]; }
            set { SetTableColor(3, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(6, 20, "Color 5")]
        [DescriptionAttribute("Select the fifth color.")]
        [Id(7, 1)]
        public Color Color5
        {
            get { return _colorSettings.ColorTable[4]; }
            set { SetTableColor(4, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(7, 20, "Color 6")]
        [DescriptionAttribute("Select the sixth color.")]
        [Id(8, 1)]
        public Color Color6
        {
            get { return _colorSettings.ColorTable[5]; }
            set { SetTableColor(5, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(8, 20, "Color 7")]
        [DescriptionAttribute("Select the seventh color.")]
        [Id(9, 1)]
        public Color Color7
        {
            get { return _colorSettings.ColorTable[6]; }
            set { SetTableColor(6, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(9, 20, "Color 8")]
        [DescriptionAttribute("Select the eight color.")]
        [Id(10, 1)]
        public Color Color8
        {
            get { return _colorSettings.ColorTable[7]; }
            set { SetTableColor(7, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(10, 20, "Color 9")]
        [DescriptionAttribute("Select the ninth color.")]
        [Id(11, 1)]
        public Color Color9
        {
            get { return _colorSettings.ColorTable[8]; }
            set { SetTableColor(8, value); }
        }
        //
        [CategoryAttribute("Palette")]
        [OrderedDisplayName(11, 20, "Color 10")]
        [DescriptionAttribute("Select the tenth color.")]
        [Id(12, 1)]
        public Color Color10
        {
            get { return _colorSettings.ColorTable[9]; }
            set { SetTableColor(9, value); }
        }

        //
        [CategoryAttribute("Selection")]
        [OrderedDisplayName(0, 10, "Primary highlight color")]
        [DescriptionAttribute("Select the color of the selected items in all views.")]
        [Id(1, 4)]
        public Color PrimaryHighlightColor
        {
            get { return _colorSettings.PrimaryHighlightColor; }
            set { _colorSettings.PrimaryHighlightColor = value; }
        }
        //
        [CategoryAttribute("Selection")]
        [OrderedDisplayName(1, 10, "Secondary highlight color")]
        [DescriptionAttribute("Select the secondary highlight color.")]
        [Id(2, 4)]
        public Color SecondaryHighlightColor
        {
            get { return _colorSettings.SecondaryHighlightColor; }
            set { _colorSettings.SecondaryHighlightColor = value; }
        }
        //
        [CategoryAttribute("Selection")]
        [OrderedDisplayName(2, 10, "Mouse highlight color")]
        [DescriptionAttribute("Select the mouse highlight color.")]
        [Id(3, 4)]
        public Color MouseHighlightColor
        {
            get { return _colorSettings.MouseHighlightColor; }
            set { _colorSettings.MouseHighlightColor = value; }
        }
        //
        [CategoryAttribute("Selection")]
        [OrderedDisplayName(3, 10, "Splitting tool color")]
        [DescriptionAttribute("Select the color of the geometry splitting tool and of the points it takes.")]
        [Id(4, 4)]
        public Color SplitToolSymbolColor
        {
            get { return _colorSettings.SplitToolSymbolColor; }
            set { _colorSettings.SplitToolSymbolColor = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(0, 10, "Constraint color")]
        [DescriptionAttribute("Select the constraint symbol color.")]
        [Id(1, 5)]
        public Color ConstraintSymbolColor
        {
            get { return _colorSettings.ConstraintSymbolColor; }
            set { _colorSettings.ConstraintSymbolColor = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(1, 10, "Initial condition color")]
        [DescriptionAttribute("Select the initial condition symbol color.")]
        [Id(2, 5)]
        public Color InitialConditionSymbolColor
        {
            get { return _colorSettings.InitialConditionSymbolColor; }
            set { _colorSettings.InitialConditionSymbolColor = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(2, 10, "Boundary condition color")]
        [DescriptionAttribute("Select the boundary condition symbol color.")]
        [Id(3, 5)]
        public Color BoundaryConditionSymbolColor
        {
            get { return _colorSettings.BoundaryConditionSymbolColor; }
            set { _colorSettings.BoundaryConditionSymbolColor = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(3, 10, "Load color")]
        [DescriptionAttribute("Select the load symbol color.")]
        [Id(4, 5)]
        public Color LoadSymbolColor
        {
            get { return _colorSettings.LoadSymbolColor; }
            set { _colorSettings.LoadSymbolColor = value; }
        }
        //
        [CategoryAttribute("Symbols")]
        [OrderedDisplayName(4, 10, "Defined field color")]
        [DescriptionAttribute("Select the defined field symbol color.")]
        [Id(5, 5)]
        public Color DefinedFieldSymbolColor
        {
            get { return _colorSettings.DefinedFieldSymbolColor; }
            set { _colorSettings.DefinedFieldSymbolColor = value; }
        }
        //
        [CategoryAttribute("Results")]
        [OrderedDisplayName(0, 10, "Undeformed wireframe color")]
        [DescriptionAttribute("Select the color of the undeformed model drawn as a wireframe.")]
        [Id(1, 6)]
        [Editor(typeof(UserControls.ColorEditorEx), typeof(UITypeEditor))]
        public Color UndeformedWireModelColor
        {
            get { return _colorSettings.UndeformedWireModelColor; }
            set { _colorSettings.UndeformedWireModelColor = value; }
        }
        //
        [CategoryAttribute("Results")]
        [OrderedDisplayName(1, 10, "Undeformed solid color")]
        [DescriptionAttribute("Select the color of the undeformed model drawn as a solid.")]
        [Id(2, 6)]
        [Editor(typeof(UserControls.ColorEditorEx), typeof(UITypeEditor))]
        public Color UndeformedSolidModelColor
        {
            get { return _colorSettings.UndeformedSolidModelColor; }
            set { _colorSettings.UndeformedSolidModelColor = value; }
        }

        // Constructors                                                                                                             
        public ViewColorSettings(ColorSettings colorSettings)
        {
            _colorSettings = colorSettings;
            _dctd = ProviderInstaller.Install(this);
            //
            UpdateVisibilities();
        }


        // Methods                                                                                                                  
        public ISettings GetBase()
        {
            return _colorSettings;
        }

        public void Reset()
        {
            _colorSettings.Reset();
            //
            UpdateVisibilities();
        }
        public void UpdateVisibilities()
        {
            bool visible = _colorSettings.ColorPalette != ColorPaletteEnum.Custom &&
                           _colorSettings.ColorPalette != ColorPaletteEnum.Default;
            _dctd.GetProperty(nameof(Saturation)).SetIsBrowsable(visible);
        }
        private void SetTableColor(int colorId, Color color)
        {
            _colorSettings.SetTableColor(colorId, color);
            //
            UpdateVisibilities();
        }
    }

}
