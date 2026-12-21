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
using System.Drawing.Design;
using System.IO.Compression;

namespace PrePoMax.Settings
{
    [PmxType(10480)]
    public enum CompressionEnum
    {
        [StandardValue("NoCompression", DisplayName = "No compression")]
        NoCompression,
        //
        [StandardValue("Fastest", DisplayName = "Fastest")]
        Fastest,
        //
        [StandardValue("Optimal", DisplayName = "Optimal")]
        Optimal,
    }
    //
    [PmxType(10481)]
    public class ViewGeneralSettings : IViewSettings, IReset
    {
        // Variables                                                                                                                
        [PmxKey(0)] private GeneralSettings _generalSettings;
        [PmxKey(1)] private DynamicCustomTypeDescriptor _dctd = null;


        // Properties                                                                                                               
        [Category("Files")]
        [OrderedDisplayName(0, 10, "Open last file")]
        [Description("When the program starts open the last file Saved/Opened.")]
        [Id(1, 1)]
        public bool OpenLastFile { get { return _generalSettings.OpenLastFile; } set { _generalSettings.OpenLastFile = value; } }
        //
        [Category("Files")]
        [OrderedDisplayName(1, 10, "Last file name")]
        [Description("The name of the last file Saved/Opened.")]
        [Id(2, 1)]
        [ReadOnly(true)]
        public string LastFileName { get { return _generalSettings.LastFileName; } set { _generalSettings.LastFileName = value; } }
        //
        [Category("Files")]
        [OrderedDisplayName(2, 10, "Save results in .pmx files")]
        [Description("Save the results in the PrePoMax .pmx file.")]
        [Id(3, 1)]
        public bool SaveResultsInPmx
        {
            get { return _generalSettings.SaveResultsInPmx; }
            set { _generalSettings.SaveResultsInPmx = value; }
        }
        //
        [Category("Files")]
        [OrderedDisplayName(3, 10, "Compress .pmx files")]
        [Description("Select the .pmx file compression level.")]
        [Id(4, 1)]
        public CompressionEnum Compression
        {
            get
            {
                if (_generalSettings.CompressionLevel == CompressionLevel.NoCompression) return CompressionEnum.NoCompression;
                else if (_generalSettings.CompressionLevel == CompressionLevel.Fastest) return CompressionEnum.Fastest;
                else if (_generalSettings.CompressionLevel == CompressionLevel.Optimal) return CompressionEnum.Optimal;
                else throw new NotSupportedException();
            }
            set
            {
                if (value == CompressionEnum.NoCompression) _generalSettings.CompressionLevel = CompressionLevel.NoCompression;
                else if (value == CompressionEnum.Fastest) _generalSettings.CompressionLevel = CompressionLevel.Fastest;
                else if (value == CompressionEnum.Optimal) _generalSettings.CompressionLevel = CompressionLevel.Optimal;
                else throw new NotSupportedException();
            }
        }
        //
        [Category("Units")]
        [OrderedDisplayName(0, 10, "Default unit system")]
        [Description("Select the default unit system for new models.")]
        [Id(1, 2)]
        public string UnitSystemType
        {
            get
            {
                return _generalSettings.UnitSystemType.GetDescription();
            }
            set
            {
                foreach (UnitSystemType unitSystemType in Enum.GetValues(typeof(UnitSystemType)))
                {
                    if (unitSystemType.GetDescription() == value)
                    {
                        _generalSettings.UnitSystemType = unitSystemType;
                        return;
                    }
                }
                throw new NotSupportedException();
            }
        }
        //
        [Category("Display formats")]
        [OrderedDisplayName(0, 10, "Number format")]
        [Description("Select the number format for displayed output values.")]
        [Id(1, 3)]
        public NumberFormatType NumberFormat
        {
            get { return _generalSettings.NumberFormat; }
            set { _generalSettings.NumberFormat = value; }
        }
        //
        [Category("Display formats")]
        [OrderedDisplayName(1, 10, "Number of significant digits")]
        [Description("Set the number of significant digits for displayed output values (2 ... 8).")]
        [Id(2, 3)]
        public int NumberOfSignificantDigits
        {
            get { return _generalSettings.NumberOfSignificantDigits; }
            set { _generalSettings.NumberOfSignificantDigits = value; }
        }
        //
        [Category("Display formats")]
        [OrderedDisplayName(2, 10, "Date format")]
        [Description("Select the format of the displayed dates: the results status block, the command history " +
                     "and the output window.")]
        [Id(3, 3)]
        public DateFormatEnum DateFormat
        {
            get { return _generalSettings.DateFormat; }
            set
            {
                _generalSettings.DateFormat = value;
                UpdateVisibility();
            }
        }
        //
        [Category("Display formats")]
        [OrderedDisplayName(3, 10, "Custom date format")]
        [Description("Enter a .NET date format, such as yyyy-MM-dd, dd.MM.yyyy or d. MMM yyyy.")]
        [Id(4, 3)]
        public string CustomDateFormat
        {
            get { return _generalSettings.CustomDateFormat; }
            set { _generalSettings.CustomDateFormat = value; }
        }
        //
        [Category("Display formats")]
        [OrderedDisplayName(4, 10, "Time format")]
        [Description("Select the format of the displayed times.")]
        [Id(5, 3)]
        public TimeFormatEnum TimeFormat
        {
            get { return _generalSettings.TimeFormat; }
            set { _generalSettings.TimeFormat = value; }
        }
        //
        [Category("Open results")]
        [OrderedDisplayName(0, 10, "Run history postprocessing")]
        [Description("Select yes to run existing history postprocessing commands from the results with the same file name.")]
        [Id(1, 4)]
        public RunPostProcessingEnum RunPostprocessingCommands
        {
            get { return _generalSettings.RunHistoryPostprocessing; }
            set { _generalSettings.RunHistoryPostprocessing = value; }
        }
        //
        [Category("Property editor")]
        [OrderedDisplayName(0, 10, "Show all properties")]
        [Description("Select yes to always show the amplitude, coordinate system and distribution selection properties.")]
        [Id(1, 5)]
        public bool ShowAllProperties
        {
            get { return _generalSettings.ShowAllProperties; }
            set { _generalSettings.ShowAllProperties = value; }
        }


        // Constructors                                                                                                             
        public ViewGeneralSettings(GeneralSettings generalSettings)
        {
            _generalSettings = generalSettings;
            //
            _dctd = ProviderInstaller.Install(this);
            // Now lets display Yes/No instead of True/False
            _dctd.RenameBooleanPropertyToYesNo(nameof(OpenLastFile));
            _dctd.RenameBooleanPropertyToYesNo(nameof(SaveResultsInPmx));
            _dctd.RenameBooleanPropertyToYesNo(nameof(ShowAllProperties));
            // Add unit system types as description strings
            List<string> descriptions = new List<string>();
            foreach (UnitSystemType unitSystemType in Enum.GetValues(typeof(UnitSystemType)))
                descriptions.Add(unitSystemType.GetDescription());
            _dctd.PopulateProperty(nameof(UnitSystemType), descriptions.ToArray());
            //
            UpdateVisibility();
        }


        // Methods                                                                                                                  
        public ISettings GetBase()
        {
            return _generalSettings;
        }
        public void Reset()
        {
            _generalSettings.Reset();
            //
            UpdateVisibility();
        }
        private void UpdateVisibility()
        {
            _dctd.GetProperty(nameof(CustomDateFormat)).SetIsBrowsable(_generalSettings.DateFormat == DateFormatEnum.Custom);
        }
    }

}
