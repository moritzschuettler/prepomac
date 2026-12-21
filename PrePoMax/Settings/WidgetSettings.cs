// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using CaeGlobals;

namespace PrePoMax
{
    [PmxType(10532)]
    public enum AnnotationBackgroundType
    {
        None,
        White
    }

    [PmxType(10557)]
    public class WidgetSettings : ISettings
    {
        // Variables
        [PmxKey(0)] private bool _coorSysVisibility;
        [PmxKey(1)] private bool _scaleWidgetVisibility;
        [PmxKey(2)] private bool _widgetHighlightEnabled;
        [PmxKey(3)] private string _textFontFamily;
        [PmxKey(4)] private int _textFontSize;
        [PmxKey(5)] private bool _statusBlockVisibility;
        [PmxKey(6)] private AnnotationBackgroundType _statusBlockBackgroundType;
        [PmxKey(7)] private bool _statusBlockDrawBorder;
        [PmxKey(8)] private AnnotationBackgroundType _legendBackgroundType;
        [PmxKey(9)] private bool _legendDrawBorder;
        [PmxKey(10)] private AnnotationBackgroundType _colorBarBackgroundType;
        [PmxKey(11)] private bool _colorBarDrawBorder;


        // Properties
        public bool CoorSysVisibility { get { return _coorSysVisibility; } set { _coorSysVisibility = value; } }
        public bool ScaleWidgetVisibility { get { return _scaleWidgetVisibility; } set { _scaleWidgetVisibility = value; } }
        public bool WidgetHighlightEnabled
        {
            get { return _widgetHighlightEnabled; }
            set { _widgetHighlightEnabled = value; }
        }
        public string TextFontFamily
        {
            get { return _textFontFamily; }
            set
            {
                if (string.IsNullOrWhiteSpace(value))
                    _textFontFamily = vtkControl.Native.VtkNativeViewFont.PreferredFamilyName;
                else _textFontFamily = value.Trim();
            }
        }
        public int TextFontSize
        {
            get { return _textFontSize; }
            set { _textFontSize = vtkControl.Native.VtkNativeViewFont.ClampSize(value); }
        }
        // Status block
        public bool StatusBlockVisibility
        {
            get { return _statusBlockVisibility; }
            set { _statusBlockVisibility = value; }
        }
        public AnnotationBackgroundType StatusBlockBackgroundType
        {
            get { return _statusBlockBackgroundType; }
            set
            {
                if (value != _statusBlockBackgroundType)
                {
                    _statusBlockBackgroundType = value;
                    if (_statusBlockBackgroundType == AnnotationBackgroundType.White) _statusBlockDrawBorder = true;
                }
            }
        }
        public bool StatusBlockDrawBorder { get { return _statusBlockDrawBorder; } set { _statusBlockDrawBorder = value; } }
        // Legend
        public AnnotationBackgroundType LegendBackgroundType
        {
            get { return _legendBackgroundType; }
            set
            {
                if (value != _legendBackgroundType)
                {
                    _legendBackgroundType = value;
                    if (_legendBackgroundType == AnnotationBackgroundType.White) _legendDrawBorder = true;
                }
            }
        }
        public bool LegendDrawBorder { get { return _legendDrawBorder; } set { _legendDrawBorder = value; } }
        // Color bar
        public AnnotationBackgroundType ColorBarBackgroundType
        {
            get { return _colorBarBackgroundType; }
            set
            {
                if (value != _colorBarBackgroundType)
                {
                    _colorBarBackgroundType = value;
                    if (_colorBarBackgroundType == AnnotationBackgroundType.White) _colorBarDrawBorder = true;
                }
            }
        }
        public bool ColorBarDrawBorder { get { return _colorBarDrawBorder; } set { _colorBarDrawBorder = value; } }


        // Constructors
        public WidgetSettings()
        {
            Reset();
        }


        // Methods
        public void CheckValues()
        {
        }
        public void Reset()
        {
            _coorSysVisibility = true;
            _scaleWidgetVisibility = true;
            _widgetHighlightEnabled = true;
            _textFontFamily = vtkControl.Native.VtkNativeViewFont.PreferredFamilyName;
            _textFontSize = vtkControl.Native.VtkNativeViewFont.DefaultSize;
            //
            _statusBlockVisibility = true;
            _statusBlockBackgroundType = AnnotationBackgroundType.None;
            _statusBlockDrawBorder = true;
            //
            ResetLegend();
            //
            _colorBarBackgroundType = AnnotationBackgroundType.None;
            _colorBarDrawBorder = true;
        }
        public void ResetLegend()
        {
            _legendBackgroundType = AnnotationBackgroundType.None;
            _legendDrawBorder = false;
        }
    }
}
