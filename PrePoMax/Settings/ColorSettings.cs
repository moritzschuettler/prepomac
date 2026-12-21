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
    [PmxType(10526)]
    public enum ColorPaletteEnum
    {
        [StandardValue("Default", Description = "The default PrePoMax part colors.")]
        Default,

        [StandardValue("Expevo", Description = "Saturated warm to cool contrasts closing with gray.")]
        Expevo,

        [StandardValue("Minou", Description = "Teal, red and amber with muted blue gray tones.")]
        Minou,

        [StandardValue("Reading", Description = "Soft amber, sage and slate tones of low saturation.")]
        Reading,

        [StandardValue("Alger", Description = "Black and deep teal against sand and brick red.")]
        Alger,

        [StandardValue("Heatmap 0", Description = "A sequential ramp from dark blue over sand to deep red.")]
        Heatmap0,

        [StandardValue("Pantone 23", Description = "Steel blue and navy with amber, wine and olive.")]
        Pantone23,

        [StandardValue("Lincoln", Description = "Warm paper tones against dark navy and burnt orange.")]
        Lincoln,

        [StandardValue("Seafarer", Description = "Deep sea blue, cream, mist green and warm ochre.")]
        Seafarer,

        [StandardValue("Paloma", Description = "Light green, sand and peach closing with pink.")]
        Paloma,

        [StandardValue("Ploen", Description = "Dusty blue and lilac with apricot and rose.")]
        Ploen,

        [StandardValue("Gaby", Description = "Pale cream and coral shifting to blue and plum.")]
        Gaby,

        [StandardValue("Custom", Description = "The colors were changed individually.")]
        Custom,
    }

    [PmxType(10527)]
    public class ColorSettings : ISettings, Settings.IReset
    {
        // Variables                                                                                                                
        public const int NumOfColors = 10;
        public const double MinSaturation = 10;
        public const double MaxSaturation = 200;
        public const double DefaultSaturation = 100;
        private const double BrightnessCompensation = 0.6;
        //
        [PmxKey(0)] private ColorPaletteEnum _colorPalette;
        [PmxKey(1)] private double _saturation;
        [PmxKey(2)] private Color[] _colorTable;
        [PmxKey(3)] private Color _frontFaceColor;
        [PmxKey(4)] private Color _backFaceColor;
        [PmxKey(5)] private Color _transfiniteMeshColor;
        [PmxKey(6)] private Color _sweepMeshColor;
        [PmxKey(7)] private Color _revolveMeshColor;
        [PmxKey(8)] private Color _tetrahedralMeshColor;
        [PmxKey(9)] private Color _freeMeshColor;
        [PmxKey(10)] private Color _otherMeshColor;
        [PmxKey(11)] private Color _primaryHighlightColor;
        [PmxKey(12)] private Color _secondaryHighlightColor;
        [PmxKey(13)] private Color _mouseHighlightColor;
        [PmxKey(14)] private Color _splitToolSymbolColor;
        [PmxKey(15)] private Color _constraintSymbolColor;
        [PmxKey(16)] private Color _initialConditionSymbolColor;
        [PmxKey(17)] private Color _boundaryConditionSymbolColor;
        [PmxKey(18)] private Color _loadSymbolColor;
        [PmxKey(19)] private Color _definedFieldSymbolColor;
        [PmxKey(20)] private Color _undeformedWireModelColor;
        [PmxKey(21)] private Color _undeformedSolidModelColor;

        // Properties                                                                                                               
        public ColorPaletteEnum ColorPalette
        {
            get { return _colorPalette; }
            set { _colorPalette = value; }
        }
        public double Saturation
        {
            get { return LimitSaturation(_saturation); }
            set { _saturation = LimitSaturation(value); }
        }
        public Color[] ColorTable
        {
            get { return _colorTable; }
            set { _colorTable = value; }
        }
        public Color FrontFaceColor
        {
            get { return _frontFaceColor; }
            set { _frontFaceColor = value; }
        }
        public Color BackFaceColor
        {
            get { return _backFaceColor; }
            set { _backFaceColor = value; }
        }
        public Color TransfiniteMeshColor
        {
            get { return _transfiniteMeshColor; }
            set { _transfiniteMeshColor = value; }
        }
        public Color SweepMeshColor
        {
            get { return _sweepMeshColor; }
            set { _sweepMeshColor = value; }
        }
        public Color RevolveMeshColor
        {
            get { return _revolveMeshColor; }
            set { _revolveMeshColor = value; }
        }
        public Color TetrahedralMeshColor
        {
            get { return _tetrahedralMeshColor; }
            set { _tetrahedralMeshColor = value; }
        }
        public Color FreeMeshColor
        {
            get { return _freeMeshColor; }
            set { _freeMeshColor = value; }
        }
        public Color OtherMeshColor
        {
            get { return _otherMeshColor; }
            set { _otherMeshColor = value; }
        }
        // Selection
        public Color PrimaryHighlightColor
        {
            get { return _primaryHighlightColor; }
            set { _primaryHighlightColor = value; }
        }
        public Color SecondaryHighlightColor
        {
            get { return _secondaryHighlightColor; }
            set { _secondaryHighlightColor = value; }
        }
        public Color MouseHighlightColor
        {
            get { return _mouseHighlightColor; }
            set { _mouseHighlightColor = value; }
        }
        public Color SplitToolSymbolColor
        {
            get { return _splitToolSymbolColor; }
            set { _splitToolSymbolColor = value; }
        }
        // Symbols
        public Color ConstraintSymbolColor
        {
            get { return _constraintSymbolColor; }
            set { _constraintSymbolColor = value; }
        }
        public Color InitialConditionSymbolColor
        {
            get { return _initialConditionSymbolColor; }
            set { _initialConditionSymbolColor = value; }
        }
        public Color BoundaryConditionSymbolColor
        {
            get { return _boundaryConditionSymbolColor; }
            set { _boundaryConditionSymbolColor = value; }
        }
        public Color LoadSymbolColor
        {
            get { return _loadSymbolColor; }
            set { _loadSymbolColor = value; }
        }
        public Color DefinedFieldSymbolColor
        {
            get { return _definedFieldSymbolColor; }
            set { _definedFieldSymbolColor = value; }
        }
        // Results
        public Color UndeformedWireModelColor
        {
            get { return _undeformedWireModelColor; }
            set { _undeformedWireModelColor = value; }
        }
        public Color UndeformedSolidModelColor
        {
            get { return _undeformedSolidModelColor; }
            set { _undeformedSolidModelColor = value; }
        }


        // Constructors                                                                                                             
        public ColorSettings()
        {
            Reset();
        }


        // Methods                                                                                                                  
        public void CheckValues()
        {
            Saturation = _saturation;
        }
        public void Reset()
        {
            _colorPalette = ColorPaletteEnum.Default;
            _saturation = DefaultSaturation;
            ApplyColorPalette();
            //
            _frontFaceColor = Color.Coral;
            _backFaceColor = Color.PowderBlue;
            //
            _transfiniteMeshColor = Color.DarkSeaGreen;
            _sweepMeshColor = Color.Khaki;
            _revolveMeshColor = Color.SkyBlue;
            _tetrahedralMeshColor = Color.Coral;
            _freeMeshColor = Color.Plum;
            _otherMeshColor = Color.LightGray;
            //
            _primaryHighlightColor = Color.DodgerBlue;
            _secondaryHighlightColor = Color.Violet;
            _mouseHighlightColor = Color.Orange;
            _splitToolSymbolColor = vtkControl.vtkMaxWidgetHighlight.BorderColor;
            //
            _constraintSymbolColor = CaeModel.Constraint.DefaultColor;
            _initialConditionSymbolColor = CaeModel.InitialCondition.DefaultColor;
            _boundaryConditionSymbolColor = CaeModel.BoundaryCondition.DefaultColor;
            _loadSymbolColor = CaeModel.Load.DefaultColor;
            _definedFieldSymbolColor = CaeModel.DefinedField.DefaultColor;
            //
            _undeformedWireModelColor = Color.FromArgb(128, Color.Black);
            _undeformedSolidModelColor = Color.FromArgb(128, Color.Gray);
        }
        // White is used where no undeformed model is drawn
        public Color GetUndeformedModelColor(CaeResults.UndeformedModelTypeEnum undeformedModelType)
        {
            if (undeformedModelType == CaeResults.UndeformedModelTypeEnum.None) return Color.White;
            else if (undeformedModelType == CaeResults.UndeformedModelTypeEnum.WireframeBody) return _undeformedWireModelColor;
            else if (undeformedModelType == CaeResults.UndeformedModelTypeEnum.SolidBody) return _undeformedSolidModelColor;
            else throw new NotSupportedException();
        }
        public void ApplyColorPalette()
        {
            if (_colorPalette == ColorPaletteEnum.Custom) return;
            //
            double saturation = _colorPalette == ColorPaletteEnum.Default ? DefaultSaturation : _saturation;
            _colorTable = SaturateColors(ResampleColors(GetPaletteColors(_colorPalette), NumOfColors), saturation);
        }
        public void SetTableColor(int colorId, Color color)
        {
            _colorTable[colorId] = color;
            _colorPalette = ColorPaletteEnum.Custom;
        }
        private static Color[] GetPaletteColors(ColorPaletteEnum colorPalette)
        {
            switch (colorPalette)
            {
                case ColorPaletteEnum.Expevo:
                    return FromHtml("#FC4E07", "#E7B800", "#00AFBB", "#8B4769", "#1D457F", "#808080");
                case ColorPaletteEnum.Minou:
                    return FromHtml("#00798C", "#D1495B", "#EDAE49", "#66A182", "#2E4057", "#8D96A3");
                case ColorPaletteEnum.Reading:
                    return FromHtml("#EFBC68", "#919F89", "#EDBDAE", "#57717C", "#5F97A4", "#CAEAC8", "#95A1AE",
                                    "#C8CFD6");
                case ColorPaletteEnum.Alger:
                    return FromHtml("#000000", "#1A5B5B", "#ACC8BE", "#F4AB5C", "#D1422F");
                case ColorPaletteEnum.Heatmap0:
                    return FromHtml("#001219", "#005F73", "#0A9396", "#94D2BD", "#E9D8A6", "#EE9B00", "#CA6702",
                                    "#AE2012", "#9B2226");
                case ColorPaletteEnum.Pantone23:
                    return FromHtml("#7A92A5", "#1F2C43", "#FFB000", "#842C48", "#46483D");
                case ColorPaletteEnum.Lincoln:
                    return FromHtml("#EEE9DF", "#C9C1B1", "#2C3B4D", "#FFB162", "#A35139", "#1B2632");
                case ColorPaletteEnum.Seafarer:
                    return FromHtml("#013D5A", "#FCF3E3", "#BDD3CE", "#708C69", "#E4A25B");
                case ColorPaletteEnum.Paloma:
                    return FromHtml("#83AF9B", "#C8C8A9", "#F8DA8A", "#F7BF95", "#FE8CA1");
                case ColorPaletteEnum.Ploen:
                    return FromHtml("#3F5671", "#83A1C3", "#CEB5C8", "#FAC898", "#B17776");
                case ColorPaletteEnum.Gaby:
                    return FromHtml("#FCEAAB", "#F1A890", "#A8C4CC", "#82A0C2", "#85496F");
                default:
                    return new Color[]
                    {
                        Color.Beige,
                        Color.DarkSeaGreen,
                        Color.Khaki,
                        Color.Silver,
                        Color.BurlyWood,
                        Color.LightSteelBlue,
                        Color.MistyRose,
                        Color.DarkSalmon,
                        Color.DarkKhaki,
                        Color.NavajoWhite
                    };
            }
        }
        private static Color[] FromHtml(params string[] htmlColors)
        {
            Color[] colors = new Color[htmlColors.Length];
            for (int i = 0; i < htmlColors.Length; i++) colors[i] = ColorTranslator.FromHtml(htmlColors[i]);
            return colors;
        }
        private static Color[] ResampleColors(Color[] colors, int numOfColors)
        {
            if (colors.Length == numOfColors) return colors;
            //
            Color[] resampledColors = new Color[numOfColors];
            double position;
            double ratio;
            int previousId;
            int nextId;
            //
            for (int i = 0; i < numOfColors; i++)
            {
                if (numOfColors > 1) position = (double)i * (colors.Length - 1) / (numOfColors - 1);
                else position = 0;
                //
                previousId = (int)Math.Floor(position);
                if (previousId > colors.Length - 2) previousId = Math.Max(colors.Length - 2, 0);
                nextId = Math.Min(previousId + 1, colors.Length - 1);
                ratio = position - previousId;
                //
                resampledColors[i] = Color.FromArgb(BlendValues(colors[previousId].R, colors[nextId].R, ratio),
                                                    BlendValues(colors[previousId].G, colors[nextId].G, ratio),
                                                    BlendValues(colors[previousId].B, colors[nextId].B, ratio));
            }
            return resampledColors;
        }
        private static int BlendValues(int previousValue, int nextValue, double ratio)
        {
            return (int)Math.Round(previousValue + ratio * (nextValue - previousValue), MidpointRounding.AwayFromZero);
        }
        private static Color[] SaturateColors(Color[] colors, double saturation)
        {
            if (saturation == DefaultSaturation) return colors;
            //
            double factor = saturation / DefaultSaturation;
            Color[] saturatedColors = new Color[colors.Length];
            double gray;
            double brightness;
            //
            for (int i = 0; i < colors.Length; i++)
            {
                gray = 0.299 * colors[i].R + 0.587 * colors[i].G + 0.114 * colors[i].B;
                if (factor < 1) brightness = (1 - factor) * BrightnessCompensation * (255 - gray);
                else brightness = 0;
                //
                saturatedColors[i] = Color.FromArgb(LimitColorValue(gray + brightness + factor * (colors[i].R - gray)),
                                                    LimitColorValue(gray + brightness + factor * (colors[i].G - gray)),
                                                    LimitColorValue(gray + brightness + factor * (colors[i].B - gray)));
            }
            return saturatedColors;
        }
        private static int LimitColorValue(double value)
        {
            int colorValue = (int)Math.Round(value, MidpointRounding.AwayFromZero);
            if (colorValue < 0) return 0;
            else if (colorValue > 255) return 255;
            else return colorValue;
        }
        private static double LimitSaturation(double value)
        {
            if (value < MinSaturation) return MinSaturation;
            else if (value > MaxSaturation) return MaxSaturation;
            else return value;
        }
    }
}
