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
using System.ComponentModel;
using CaeGlobals;
using DynamicTypeDescriptor;

namespace PrePoMax.Settings
{
    [PmxType(10558)]
    public class ViewWidgetSettings : IViewSettings, IReset
    {
        // Variables
        [PmxKey(0)] private WidgetSettings _widgetSettings;
        [PmxKey(1)] private DynamicCustomTypeDescriptor _dctd = null;


        // Common
        [CategoryAttribute("Common")]
        [OrderedDisplayName(0, 10, "Widget highlighting")]
        [DescriptionAttribute("Highlight viewport widgets and their interactive parts when the mouse pointer is over them.")]
        [Id(1, 1)]
        public bool WidgetHighlightEnabled
        {
            get { return _widgetSettings.WidgetHighlightEnabled; }
            set { _widgetSettings.WidgetHighlightEnabled = value; }
        }
        //
        [CategoryAttribute("Common")]
        [OrderedDisplayName(1, 10, "Font family")]
        [DescriptionAttribute("Select the font family of the viewport text: widgets, annotations, legends and " +
                              "captions.")]
        [Id(2, 1)]
        public string TextFontFamily
        {
            get { return _widgetSettings.TextFontFamily; }
            set { _widgetSettings.TextFontFamily = value; }
        }
        //
        [CategoryAttribute("Common")]
        [OrderedDisplayName(2, 10, "Font size")]
        [DescriptionAttribute("Select the font size of the viewport text in pixels (8 ... 48): widgets, annotations, " +
                              "legends and captions.")]
        [Id(3, 1)]
        public int TextFontSize
        {
            get { return _widgetSettings.TextFontSize; }
            set { _widgetSettings.TextFontSize = value; }
        }
        // Coordinate system
        [CategoryAttribute("Coordinate system")]
        [OrderedDisplayName(0, 10, "Visibility")]
        [DescriptionAttribute("Turn the coordinate system on or off.")]
        [Id(1, 2)]
        public bool CoorSysVisibility
        {
            get { return _widgetSettings.CoorSysVisibility; }
            set { _widgetSettings.CoorSysVisibility = value; }
        }
        // Scale widget
        [CategoryAttribute("Scale widget")]
        [OrderedDisplayName(0, 10, "Visibility")]
        [DescriptionAttribute("Turn the scale widget on or off.")]
        [Id(1, 3)]
        public bool ScaleWidgetVisibility
        {
            get { return _widgetSettings.ScaleWidgetVisibility; }
            set { _widgetSettings.ScaleWidgetVisibility = value; }
        }
        // Status block
        [CategoryAttribute("Status block")]
        [OrderedDisplayName(0, 10, "Visibility")]
        [DescriptionAttribute("Turn the status block on or off.")]
        [Id(1, 4)]
        public bool StatusBlockVisibility
        {
            get { return _widgetSettings.StatusBlockVisibility; }
            set { _widgetSettings.StatusBlockVisibility = value; }
        }
        //
        [CategoryAttribute("Status block")]
        [OrderedDisplayName(1, 10, "Background type")]
        [DescriptionAttribute("Select the background type of the status block.")]
        [Id(2, 4)]
        public AnnotationBackgroundType StatusBlockBackgroundType
        {
            get { return _widgetSettings.StatusBlockBackgroundType; }
            set { _widgetSettings.StatusBlockBackgroundType = value; }
        }
        //
        [CategoryAttribute("Status block")]
        [OrderedDisplayName(2, 10, "Draw a border rectangle")]
        [DescriptionAttribute("Draw a border rectangle around the status block.")]
        [Id(3, 4)]
        public bool StatusBlockDrawBorder
        {
            get { return _widgetSettings.StatusBlockDrawBorder; }
            set { _widgetSettings.StatusBlockDrawBorder = value; }
        }
        // Legend
        [CategoryAttribute("Legend")]
        [OrderedDisplayName(0, 10, "Background type")]
        [DescriptionAttribute("Select the background type of the results legend.")]
        [Id(1, 5)]
        public AnnotationBackgroundType LegendBackgroundType
        {
            get { return _widgetSettings.LegendBackgroundType; }
            set { _widgetSettings.LegendBackgroundType = value; }
        }
        //
        [CategoryAttribute("Legend")]
        [OrderedDisplayName(1, 10, "Draw a border rectangle")]
        [DescriptionAttribute("Draw a border rectangle around the results legend.")]
        [Id(2, 5)]
        public bool LegendDrawBorder
        {
            get { return _widgetSettings.LegendDrawBorder; }
            set { _widgetSettings.LegendDrawBorder = value; }
        }
        // Color bar
        [CategoryAttribute("Color bar")]
        [OrderedDisplayName(0, 10, "Background type")]
        [DescriptionAttribute("Select the background type of the color bar.")]
        [Id(1, 6)]
        public AnnotationBackgroundType ColorBarBackgroundType
        {
            get { return _widgetSettings.ColorBarBackgroundType; }
            set { _widgetSettings.ColorBarBackgroundType = value; }
        }
        //
        [CategoryAttribute("Color bar")]
        [OrderedDisplayName(1, 10, "Draw a border rectangle")]
        [DescriptionAttribute("Draw a border rectangle around the color bar.")]
        [Id(2, 6)]
        public bool ColorBarDrawBorder
        {
            get { return _widgetSettings.ColorBarDrawBorder; }
            set { _widgetSettings.ColorBarDrawBorder = value; }
        }


        // Constructors
        public ViewWidgetSettings(WidgetSettings widgetSettings)
        {
            _widgetSettings = widgetSettings;
            _dctd = ProviderInstaller.Install(this);
            // Now lets display On/Off and Yes/No instead of True/False
            _dctd.RenameBooleanPropertyToOnOff(nameof(WidgetHighlightEnabled));
            _dctd.RenameBooleanPropertyToOnOff(nameof(CoorSysVisibility));
            _dctd.RenameBooleanPropertyToOnOff(nameof(ScaleWidgetVisibility));
            _dctd.RenameBooleanPropertyToOnOff(nameof(StatusBlockVisibility));
            _dctd.RenameBooleanPropertyToYesNo(nameof(StatusBlockDrawBorder));
            _dctd.RenameBooleanPropertyToYesNo(nameof(LegendDrawBorder));
            _dctd.RenameBooleanPropertyToYesNo(nameof(ColorBarDrawBorder));
            //
            List<string> familyNames = new List<string>(vtkControl.Native.VtkNativeViewFont.GetFamilyNames());
            if (!familyNames.Contains(TextFontFamily)) familyNames.Insert(0, TextFontFamily);
            _dctd.PopulateProperty(nameof(TextFontFamily), familyNames.ToArray());
        }


        // Methods
        public ISettings GetBase()
        {
            return _widgetSettings;
        }
        public void Reset()
        {
            _widgetSettings.Reset();
        }
    }
}
