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
    [PmxType(10530)]
    public enum BackgroundType
    {
        [StandardValue("White", Description = "White color background.")]
        White,

        [StandardValue("Solid", Description = "One color background.")]
        Solid,

        [StandardValue("Gradient", DisplayName = "Gradient", Description = "Two color background.")]
        Gradient,
    }

    [PmxType(10531)]
    public class GraphicsSettings : ISettings
    {
        // Variables                                                                                                                
        [PmxKey(0)] private BackgroundType _backgroundType;
        [PmxKey(1)] private Color _topColor;
        [PmxKey(2)] private Color _bottomColor;
        [PmxKey(6)] private double _ambientComponent;
        [PmxKey(7)] private double _diffuseComponent;
        [PmxKey(8)] private bool _pointSmoothing;
        [PmxKey(9)] private bool _lineSmoothing;
        [PmxKey(14)] private bool _ambientOcclusion;
        [PmxKey(15)] private double _ambientOcclusionRadius;
        [PmxKey(16)] private int _ambientOcclusionKernelSize;


        // Properties                                                                                                               
        public BackgroundType BackgroundType
        {
            get
            {
                return _backgroundType;
            }
            set
            {
                if (value != _backgroundType)
                {
                    _backgroundType = value;
                    if (_backgroundType == BackgroundType.White) _bottomColor = Color.White;
                    else if (_backgroundType == BackgroundType.Solid) _bottomColor = Color.WhiteSmoke;
                    else if (_backgroundType == BackgroundType.Gradient)
                    {
                        _topColor = Color.Gainsboro;
                        _bottomColor = Color.WhiteSmoke;
                    }
                }
            }
        }
        public Color TopColor { get { return _topColor; } set { _topColor = value; } }
        public Color BottomColor { get { return _bottomColor; } set { _bottomColor = value; } }
        public double AmbientComponent
        {
            get { return _ambientComponent; }
            set
            {
                _ambientComponent = value;
                if (_ambientComponent < 0) _ambientComponent = 0;
                else if (_ambientComponent > 1) _ambientComponent = 1;
            }
        }
        public double DiffuseComponent
        {
            get { return _diffuseComponent; }
            set
            {
                _diffuseComponent = value;
                if (_diffuseComponent < 0) _diffuseComponent = 0;
                else if (_diffuseComponent > 1) _diffuseComponent = 1;
            }
        }
        public bool PointSmoothing { get { return _pointSmoothing; } set { _pointSmoothing = value; } }
        public bool LineSmoothing { get { return _lineSmoothing; } set { _lineSmoothing = value; } }
        public bool AmbientOcclusion { get { return _ambientOcclusion; } set { _ambientOcclusion = value; } }
        public double AmbientOcclusionRadius
        {
            get { return _ambientOcclusionRadius; }
            set
            {
                _ambientOcclusionRadius = value;
                if (_ambientOcclusionRadius < 0.001) _ambientOcclusionRadius = 0.001;
                else if (_ambientOcclusionRadius > 1) _ambientOcclusionRadius = 1;
            }
        }
        public int AmbientOcclusionKernelSize
        {
            get { return _ambientOcclusionKernelSize; }
            set
            {
                _ambientOcclusionKernelSize = value;
                if (_ambientOcclusionKernelSize < 8) _ambientOcclusionKernelSize = 8;
                else if (_ambientOcclusionKernelSize > 512) _ambientOcclusionKernelSize = 512;
            }
        }


        // Constructors                                                                                                             
        public GraphicsSettings()
        {
            Reset();
        }


        // Methods                                                                                                                  
        public void CheckValues()
        {
        }
        public void Reset()
        {
            _backgroundType = BackgroundType.Gradient;
            _topColor = Color.Gainsboro;
            _bottomColor = Color.WhiteSmoke;
            _ambientComponent = 0.6;
            _diffuseComponent = 0.6;
            _pointSmoothing = true;
            _lineSmoothing = true;
            _ambientOcclusion = false;
            _ambientOcclusionRadius = 0.05;
            _ambientOcclusionKernelSize = 64;
        }
    }
}
