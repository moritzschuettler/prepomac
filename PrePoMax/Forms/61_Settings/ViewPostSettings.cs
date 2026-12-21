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
using CaeResults;
using DynamicTypeDescriptor;
using System.Drawing.Design;

namespace PrePoMax.Settings
{
    [PmxType(10483)]
    public enum ColorSpectrum
    {
        [StandardValue("CoolWarm", DisplayName = "Cool-warm", Description = "Cool-warm")]
        CoolWarm,
        //
        [StandardValue("Rainbow", DisplayName = "Rainbow", Description = "Rainbow")]
        Rainbow,
        //
        [StandardValue("RainbowDesaturated", DisplayName = "Rainbow desaturated", Description = "Rainbow desaturated")]
        RainbowDesaturated,
        //
        [StandardValue("Turbo", DisplayName = "Turbo", Description = "Turbo")]
        Turbo,
        //
        [StandardValue("Jet", DisplayName = "Jet", Description = "Jet")]
        Jet,
        //
        [StandardValue("Warm", DisplayName = "Warm", Description = "Warm")]
        Warm,
        //
        [StandardValue("Cool", DisplayName = "Cool", Description = "Cool")]
        Cool,
        //
        [StandardValue("Cividis", DisplayName = "Cividis", Description = "Cividis")]
        Cividis,
        //
        [StandardValue("Viridis", DisplayName = "Viridis", Description = "Viridis")]
        Viridis,
        //
        [StandardValue("Plasma", DisplayName = "Plasma", Description = "Plasma")]
        Plasma,
        //
        [StandardValue("BlackBody", DisplayName = "Black body", Description = "Black body")]
        BlackBody,
        //
        [StandardValue("Inferno", DisplayName = "Inferno", Description = "Inferno")]
        Inferno,
        //
        [StandardValue("Kindlmann", DisplayName = "Kindlmann", Description = "Kindlmann")]
        Kindlmann,
        //
        [StandardValue("Grayscale", DisplayName = "Grayscale", Description = "Grayscale")]
        Grayscale
    }

    [PmxType(10488)]
    public class ViewPostSettings : IViewSettings, IReset
    {
        // Variables                                                                                                                
        [PmxKey(0)] private PostSettings _postSettings;
        [PmxKey(1)] private DynamicCustomTypeDescriptor _dctd = null;


        // Undeformed model                                                     
        [CategoryAttribute("Undeformed model")]
        [OrderedDisplayName(0, 10, "Draw undeformed model")]
        [DescriptionAttribute("Draw undeformed model.")]
        [Id(1, 1)]
        public UndeformedModelTypeEnum UndeformedModelType
        {
            get { return _postSettings.UndeformedModelType; }
            set
            {
                _postSettings.UndeformedModelType = value;
            }
        }
        // Color spectrum                                                                      
        [CategoryAttribute("Color spectrum")]
        [OrderedDisplayName(0, 10, "Color spectrum type")]
        [DescriptionAttribute("Select the color spectrum type for the visualization of the results.")]
        [Id(1, 2)]
        public ColorSpectrum ColorSpectrum
        {
            get
            {
                if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.CoolWarm)
                    return ColorSpectrum.CoolWarm;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Rainbow)
                    return ColorSpectrum.Rainbow;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.RainbowDesaturated)
                    return ColorSpectrum.RainbowDesaturated;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Turbo)
                    return ColorSpectrum.Turbo;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Jet)
                    return ColorSpectrum.Jet;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Warm)
                    return ColorSpectrum.Warm;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Cool)
                    return ColorSpectrum.Cool;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Cividis)
                    return ColorSpectrum.Cividis;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Viridis)
                    return ColorSpectrum.Viridis;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Plasma)
                    return ColorSpectrum.Plasma;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.BlackBody)
                    return ColorSpectrum.BlackBody;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Inferno)
                    return ColorSpectrum.Inferno;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Kindlmann)
                    return ColorSpectrum.Kindlmann;
                else if (_postSettings.ColorSpectrum.Type == vtkControl.vtkColorSpectrumType.Grayscale)
                    return ColorSpectrum.Grayscale;
                else throw new NotSupportedException();
            }
            set
            {
                if (value == ColorSpectrum.CoolWarm)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.CoolWarm;
                else if (value == ColorSpectrum.Rainbow)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Rainbow;
                else if (value == ColorSpectrum.RainbowDesaturated)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.RainbowDesaturated;
                else if (value == ColorSpectrum.Turbo)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Turbo;
                else if (value == ColorSpectrum.Jet)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Jet;
                else if (value == ColorSpectrum.Warm)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Warm;
                else if (value == ColorSpectrum.Cool)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Cool;
                else if (value == ColorSpectrum.Cividis)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Cividis;
                else if (value == ColorSpectrum.Viridis)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Viridis;
                else if (value == ColorSpectrum.Plasma)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Plasma;
                else if (value == ColorSpectrum.BlackBody)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.BlackBody;
                else if (value == ColorSpectrum.Inferno)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Inferno;
                else if (value == ColorSpectrum.Kindlmann)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Kindlmann;
                else if (value == ColorSpectrum.Grayscale)
                    _postSettings.ColorSpectrum.Type = vtkControl.vtkColorSpectrumType.Grayscale;
                else throw new NotSupportedException();
            }
        }
        //
        [CategoryAttribute("Color spectrum")]
        [OrderedDisplayName(1, 10, "Color mode")]
        [DescriptionAttribute("Display result colors as discrete bands or as a smooth gradient.")]
        [Id(2, 2)]
        public vtkControl.vtkColorSpectrumMode ColorMode
        {
            get { return _postSettings.ColorSpectrum.Mode; }
            set
            {
                _postSettings.ColorSpectrum.Mode = value;
                UpdateVisibility();
            }
        }
        //
        [CategoryAttribute("Color spectrum")]
        [OrderedDisplayName(2, 10, "Brightness")]
        [DescriptionAttribute("Set the brightness of the color legend (0 ... 1).")]
        [Id(3, 2)]
        [TypeConverter(typeof(StringDoubleConverter))]
        public double ColorBrightness
        {
            get { return _postSettings.ColorSpectrum.ColorBrightness; }
            set { _postSettings.ColorSpectrum.ColorBrightness = value; }
        }
        //
        [CategoryAttribute("Color spectrum")]
        [OrderedDisplayName(3, 10, "Reverse colors")]
        [DescriptionAttribute("Reverse colors.")]
        [Id(4, 2)]
        public bool ReverseColors
        {
            get { return _postSettings.ColorSpectrum.ReverseColors; }
            set { _postSettings.ColorSpectrum.ReverseColors = value; }
        }
        //
        [CategoryAttribute("Color spectrum")]
        [OrderedDisplayName(4, 10, "Number of discrete colors")]
        [DescriptionAttribute("Set the number of discrete colors (2 ... 24).")]
        [Id(5, 2)]
        public int NumberOfDiscreteColors
        {
            get { return _postSettings.ColorSpectrum.NumberOfColors; }
            set { _postSettings.ColorSpectrum.NumberOfColors = value; }
        }
        // Color spectrum limits
        [CategoryAttribute("Color spectrum limits")]
        [OrderedDisplayName(0, 10, "Min/max limit type")]
        [DescriptionAttribute("Select the min/max limit type.")]
        [Id(1, 3)]
        public vtkControl.vtkColorSpectrumMinMaxType ColorSpectrumMinMaxType
        {
            get { return _postSettings.ColorSpectrum.MinMaxType; }
            set
            {
                _postSettings.ColorSpectrum.MinMaxType = value;
                UpdateVisibility();
            }
        }
        //
        [CategoryAttribute("Color spectrum limits")]
        [OrderedDisplayName(1, 10, "Min value")]
        [DescriptionAttribute("Set the min limit value.")]
        [Id(2, 3)]
        [TypeConverter(typeof(StringDoubleConverter))]
        public double ColorSpectrumMin
        {
            get { return _postSettings.ColorSpectrum.MinUserValue; }
            set { _postSettings.ColorSpectrum.MinUserValue = value; }
        }
        //
        [CategoryAttribute("Color spectrum limits")]
        [OrderedDisplayName(2, 10, "Max value")]
        [DescriptionAttribute("Set the max limit value.")]
        [Id(3, 3)]
        [TypeConverter(typeof(StringDoubleConverter))]
        public double ColorSpectrumMax
        {
            get { return _postSettings.ColorSpectrum.MaxUserValue; }
            set { _postSettings.ColorSpectrum.MaxUserValue = value; }
        }
        //
        [CategoryAttribute("Color spectrum limits")]
        [OrderedDisplayName(3, 10, "Min color")]
        [DescriptionAttribute("Select the color for the values below the min value.")]
        [Id(4, 3)]
        public System.Drawing.Color ColorSpectrumMinColor
        {
            get { return _postSettings.ColorSpectrum.MinColor; }
            set { _postSettings.ColorSpectrum.MinColor = value; }
        }
        //
        [CategoryAttribute("Color spectrum limits")]
        [OrderedDisplayName(4, 10, "Max color")]
        [DescriptionAttribute("Select the color for the values above the max value.")]
        [Id(5, 3)]
        public System.Drawing.Color ColorSpectrumMaxColor
        {
            get { return _postSettings.ColorSpectrum.MaxColor; }
            set { _postSettings.ColorSpectrum.MaxColor = value; }
        }
        //
        [CategoryAttribute("Color spectrum limits")]
        [OrderedDisplayName(5, 10, "Show min color in legend")]
        [DescriptionAttribute("Set the min limit color visibility.")]
        [Id(6, 3)]
        public bool MinColorVisible
        {
            get { return _postSettings.ColorSpectrum.MinColorVisible; }
            set { _postSettings.ColorSpectrum.MinColorVisible = value; }
        }
        //
        [CategoryAttribute("Color spectrum limits")]
        [OrderedDisplayName(6, 10, "Show max color in legend")]
        [DescriptionAttribute("Set the max limit color visibility.")]
        [Id(7, 3)]
        public bool MaxColorVisible
        {
            get { return _postSettings.ColorSpectrum.MaxColorVisible; }
            set { _postSettings.ColorSpectrum.MaxColorVisible = value; }
        }
        // Vector plot
        [CategoryAttribute("Vector plot")]
        [OrderedDisplayName(0, 10, "Vector plot scale factor")]
        [DescriptionAttribute("Set the overall scale factor for nodal point size, vector length, and arrowhead size.")]
        [TypeConverter(typeof(StringDoubleConverter))]
        [Id(1, 4)]
        public double VectorPlotScaleFactor
        {
            get { return _postSettings.VectorPlotScaleFactor; }
            set { _postSettings.VectorPlotScaleFactor = value; }
        }
        //
        [CategoryAttribute("Vector plot")]
        [OrderedDisplayName(1, 10, "Vector length scale factor")]
        [DescriptionAttribute("Set an additional vector length scale factor without changing nodal point or arrowhead size.")]
        [TypeConverter(typeof(StringDoubleConverter))]
        [Id(2, 4)]
        public double VectorPlotLengthScaleFactor
        {
            get { return _postSettings.VectorPlotLengthScaleFactor; }
            set { _postSettings.VectorPlotLengthScaleFactor = value; }
        }
        //
        [CategoryAttribute("Vector plot")]
        [OrderedDisplayName(2, 10, "Vector plot density")]
        [DescriptionAttribute("Set the percentage of spatially distributed surface nodes used by the vector plot.")]
        [TypeConverter(typeof(StringIntegerPercentConverter))]
        [Id(3, 4)]
        public int VectorPlotDensity
        {
            get { return _postSettings.VectorPlotDensity; }
            set { _postSettings.VectorPlotDensity = value; }
        }

        // Limit values                                                         
        [CategoryAttribute("Limit values")]
        [OrderedDisplayName(0, 10, "Show min value and location")]
        [DescriptionAttribute("Show min value and location.")]
        [Id(1, 5)]
        public bool ShowMinValueLocation
        {
            get { return _postSettings.ShowMinValueLocation; }
            set { _postSettings.ShowMinValueLocation = value; }
        }
        //
        [CategoryAttribute("Limit values")]
        [OrderedDisplayName(1, 10, "Show max value and location")]
        [DescriptionAttribute("Show max value and location.")]
        [Id(2, 5)]
        public bool ShowMaxValueLocation
        {
            get { return _postSettings.ShowMaxValueLocation; }
            set { _postSettings.ShowMaxValueLocation = value; }
        }
        // History output
        [CategoryAttribute("History output")]
        [OrderedDisplayName(0, 10, "Max history output entries")]
        [DescriptionAttribute("Enter the maximum number of the history outputs entries to show.")]
        [Id(1, 6)]
        public int MaxHistoryEntriesToShow
        {
            get { return _postSettings.MaxHistoryEntriesToShow; }
            set { _postSettings.MaxHistoryEntriesToShow = value; }
        }
        //
        [CategoryAttribute("History output")]
        [OrderedDisplayName(1, 10, "Max curves per plot")]
        [DescriptionAttribute("Enter the maximum number of curves to show in a single XY plot.")]
        [Id(2, 6)]
        public int MaxCurvesPerPlot
        {
            get { return _postSettings.MaxCurvesPerPlot; }
            set { _postSettings.MaxCurvesPerPlot = value; }
        }


        // Constructors                                                                                                             
        public ViewPostSettings(PostSettings postSettings)
        {
            _postSettings = postSettings;
            _dctd = ProviderInstaller.Install(this);
            //
            ColorSpectrumMinMaxType = _postSettings.ColorSpectrum.MinMaxType;       // add this also to Reset()
            // Now lets display Yes/No instead of True/False
            _dctd.RenameBooleanPropertyToYesNo(nameof(ReverseColors));
            _dctd.RenameBooleanPropertyToYesNo(nameof(MinColorVisible));
            _dctd.RenameBooleanPropertyToYesNo(nameof(MaxColorVisible));
            _dctd.RenameBooleanPropertyToYesNo(nameof(ShowMinValueLocation));
            _dctd.RenameBooleanPropertyToYesNo(nameof(ShowMaxValueLocation));
        }


        // Methods                                                                                                                  
        public ISettings GetBase()
        {
            return _postSettings;
        }
        public void Reset()
        {
            _postSettings.Reset();
            //
            ColorSpectrumMinMaxType = _postSettings.ColorSpectrum.MinMaxType;
        }
        public void UpdateVisibility()
        {
            var numberOfColorsProperty = _dctd.GetProperty(nameof(NumberOfDiscreteColors));
            if (_postSettings.ColorSpectrum.Mode == vtkControl.vtkColorSpectrumMode.Discrete)
            {
                numberOfColorsProperty.SetDisplayName("Number of discrete colors");
                numberOfColorsProperty.SetDescription("Set the number of discrete colors (2 ... 24).");
            }
            else
            {
                numberOfColorsProperty.SetDisplayName("Number of legend intervals");
                numberOfColorsProperty.SetDescription("Set the number of labeled intervals in the smooth color legend (2 ... 24).");
            }
            //
            if (_postSettings.ColorSpectrum.MinMaxType == vtkControl.vtkColorSpectrumMinMaxType.Automatic)
            {
                _dctd.GetProperty(nameof(MinColorVisible)).SetIsBrowsable(false);
                _dctd.GetProperty(nameof(MaxColorVisible)).SetIsBrowsable(false);
                _dctd.GetProperty(nameof(ColorSpectrumMin)).SetIsBrowsable(false);
                _dctd.GetProperty(nameof(ColorSpectrumMax)).SetIsBrowsable(false);
                _dctd.GetProperty(nameof(ColorSpectrumMinColor)).SetIsBrowsable(false);
                _dctd.GetProperty(nameof(ColorSpectrumMaxColor)).SetIsBrowsable(false);
            }
            else
            {
                _dctd.GetProperty(nameof(MinColorVisible)).SetIsBrowsable(true);
                _dctd.GetProperty(nameof(MaxColorVisible)).SetIsBrowsable(true);
                _dctd.GetProperty(nameof(ColorSpectrumMin)).SetIsBrowsable(true);
                _dctd.GetProperty(nameof(ColorSpectrumMax)).SetIsBrowsable(true);
                _dctd.GetProperty(nameof(ColorSpectrumMinColor)).SetIsBrowsable(true);
                _dctd.GetProperty(nameof(ColorSpectrumMaxColor)).SetIsBrowsable(true);
            }
        }
    }

}
