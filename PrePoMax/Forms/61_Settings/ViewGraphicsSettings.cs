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
    [PmxType(10482)]
    public class ViewGraphicsSettings : IViewSettings, IReset
    {
        // Variables                                                                                                                
        [PmxKey(0)] private GraphicsSettings _graphicsSettings;
        [PmxKey(1)] private DynamicCustomTypeDescriptor _dctd = null;

        // Background                                                                               
        [CategoryAttribute("Background")]
        [OrderedDisplayName(0, 10, "Type")]
        [DescriptionAttribute("Select the background color type.")]
        public BackgroundType BackgroundType
        {
            get { return _graphicsSettings.BackgroundType; }
            set
            {
                _graphicsSettings.BackgroundType = value;
                //
                if (value == BackgroundType.White)
                {
                    CustomPropertyDescriptor cpd;
                    cpd = _dctd.GetProperty(nameof(Color));
                    cpd.SetIsBrowsable(false);
                    cpd = _dctd.GetProperty(nameof(TopColor));
                    cpd.SetIsBrowsable(false);
                    cpd = _dctd.GetProperty(nameof(BottomColor));
                    cpd.SetIsBrowsable(false);
                }
                else if (value == BackgroundType.Solid)
                {
                    CustomPropertyDescriptor cpd;
                    cpd = _dctd.GetProperty(nameof(Color));
                    cpd.SetIsBrowsable(true);
                    cpd = _dctd.GetProperty(nameof(TopColor));
                    cpd.SetIsBrowsable(false);
                    cpd = _dctd.GetProperty(nameof(BottomColor));
                    cpd.SetIsBrowsable(false);
                }
                else
                {
                    CustomPropertyDescriptor cpd;
                    cpd = _dctd.GetProperty(nameof(Color));
                    cpd.SetIsBrowsable(false);
                    cpd = _dctd.GetProperty(nameof(TopColor));
                    cpd.SetIsBrowsable(true);
                    cpd = _dctd.GetProperty(nameof(BottomColor));
                    cpd.SetIsBrowsable(true);
                }
            }
        }
        //
        [CategoryAttribute("Background")]
        [OrderedDisplayName(1, 10, "Color")]
        [DescriptionAttribute("Select the background color.")]
        public Color Color
        {
            get { return _graphicsSettings.BottomColor; }
            set { _graphicsSettings.BottomColor = value; }
        }
        //
        [CategoryAttribute("Background")]
        [OrderedDisplayName(2, 10, "Top color")]
        [DescriptionAttribute("Select the top background color.")]
        public Color TopColor
        {
            get { return _graphicsSettings.TopColor; }
            set { _graphicsSettings.TopColor = value; }
        }
        //
        [CategoryAttribute("Background")]
        [OrderedDisplayName(3, 10, "Bottom color")]
        [DescriptionAttribute("Select the top bottom color.")]
        public Color BottomColor
        {
            get { return _graphicsSettings.BottomColor; }
            set { _graphicsSettings.BottomColor = value; }
        }
        // Lighting                                                                                 
        [CategoryAttribute("Lighting")]
        [OrderedDisplayName(0, 10, "Ambient component")]
        [DescriptionAttribute("Select the ambient light component (0 ... 1).")]
        [TypeConverter(typeof(StringDoubleConverter))]
        public double AmbientComponent
        {
            get { return _graphicsSettings.AmbientComponent; }
            set { _graphicsSettings.AmbientComponent = value; }
        }
        //
        [CategoryAttribute("Lighting")]
        [OrderedDisplayName(1, 10, "Diffuse component")]
        [DescriptionAttribute("Select the diffuse light component (0 ... 1).")]
        [TypeConverter(typeof(StringDoubleConverter))]
        public double DiffuseComponent
        {
            get { return _graphicsSettings.DiffuseComponent; }
            set { _graphicsSettings.DiffuseComponent = value; }
        }
        //
        [CategoryAttribute("Lighting")]
        [OrderedDisplayName(2, 10, "Ambient occlusion")]
        [DescriptionAttribute("Enable/disable screen space ambient occlusion (SSAO) shading of the model in the VTK 9 view.")]
        public bool AmbientOcclusion
        {
            get { return _graphicsSettings.AmbientOcclusion; }
            set { _graphicsSettings.AmbientOcclusion = value; UpdateVisibilities(); }
        }
        //
        [CategoryAttribute("Lighting")]
        [OrderedDisplayName(3, 10, "Ambient occlusion radius")]
        [DescriptionAttribute("Select the ambient occlusion sampling radius relative to the model size (0.001 ... 1).")]
        [TypeConverter(typeof(StringDoubleConverter))]
        public double AmbientOcclusionRadius
        {
            get { return _graphicsSettings.AmbientOcclusionRadius; }
            set { _graphicsSettings.AmbientOcclusionRadius = value; }
        }
        //
        [CategoryAttribute("Lighting")]
        [OrderedDisplayName(4, 10, "Ambient occlusion samples")]
        [DescriptionAttribute("Select the number of ambient occlusion samples per pixel (8 ... 512). Higher values are smoother "
                              + "but slower.")]
        public int AmbientOcclusionKernelSize
        {
            get { return _graphicsSettings.AmbientOcclusionKernelSize; }
            set { _graphicsSettings.AmbientOcclusionKernelSize = value; }
        }
        // Smoothing                                                                                
        [CategoryAttribute("Smoothing")]
        [OrderedDisplayName(0, 10, "Point smoothing")]
        [DescriptionAttribute("Enable/disable point smoothing.")]
        public bool PointSmoothing
        {
            get { return _graphicsSettings.PointSmoothing; }
            set { _graphicsSettings.PointSmoothing = value; }
        }
        //
        [CategoryAttribute("Smoothing")]
        [OrderedDisplayName(1, 10, "Line smoothing")]
        [DescriptionAttribute("Enable/disable line smoothing.")]
        public bool LineSmoothing
        {
            get { return _graphicsSettings.LineSmoothing; }
            set { _graphicsSettings.LineSmoothing = value; }
        }


        // Constructors                                                                               
        public ViewGraphicsSettings(GraphicsSettings graphicsSettings)
        {
            _graphicsSettings = graphicsSettings;
            _dctd = ProviderInstaller.Install(this);
            //
            BackgroundType = _graphicsSettings.BackgroundType;  // add this also to Reset()
            // Now lets display On/Off instead of True/False
            _dctd.RenameBooleanPropertyToOnOff(nameof(AmbientOcclusion));
            _dctd.RenameBooleanPropertyToOnOff(nameof(PointSmoothing));
            _dctd.RenameBooleanPropertyToOnOff(nameof(LineSmoothing));
            //
            UpdateVisibilities();
        }


        // Methods                                                                               
        public ISettings GetBase()
        {
            return _graphicsSettings;
        }

        public void Reset()
        {
            _graphicsSettings.Reset();
            //
            BackgroundType = _graphicsSettings.BackgroundType;
            //
            UpdateVisibilities();
        }
        public void UpdateVisibilities()
        {
            bool ambientOcclusion = _graphicsSettings.AmbientOcclusion;
            _dctd.GetProperty(nameof(AmbientOcclusionRadius)).SetIsBrowsable(ambientOcclusion);
            _dctd.GetProperty(nameof(AmbientOcclusionKernelSize)).SetIsBrowsable(ambientOcclusion);
        }
    }

}
