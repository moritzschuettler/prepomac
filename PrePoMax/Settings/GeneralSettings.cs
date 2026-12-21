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
using System.Drawing;
using System.Windows.Forms;
using System.IO.Compression;
using System.Globalization;
using DynamicTypeDescriptor;

namespace PrePoMax
{
    [PmxType(10528)]
    public enum RunPostProcessingEnum
    {
        [StandardValue("Yes", DisplayName = "Yes")]
        Yes,
        //
        [StandardValue("No", DisplayName = "No")]
        No,
        //
        [StandardValue("Ask", DisplayName = "Ask")]
        Ask,
    }
    [PmxType(10538)]
    public enum NumberFormatType
    {
        Scientific,
        General
    }
    [PmxType(10555)]
    public enum DateFormatEnum
    {
        [StandardValue("System", DisplayName = "System (regional)",
                       Description = "The short date format of the Windows regional settings.")]
        System,
        //
        [StandardValue("Iso", DisplayName = "yyyy-MM-dd", Description = "Year, month, day (ISO 8601).")]
        Iso,
        //
        [StandardValue("DayMonthYear", DisplayName = "dd.MM.yyyy", Description = "Day, month, year.")]
        DayMonthYear,
        //
        [StandardValue("MonthDayYear", DisplayName = "MM/dd/yyyy", Description = "Month, day, year.")]
        MonthDayYear,
        //
        [StandardValue("Custom", DisplayName = "Custom", Description = "A custom .NET date format.")]
        Custom,
    }
    [PmxType(10556)]
    public enum TimeFormatEnum
    {
        [StandardValue("Hours24", DisplayName = "24-hour (HH:mm:ss)", Description = "24-hour clock.")]
        Hours24,
        //
        [StandardValue("Hours12", DisplayName = "12-hour (hh:mm:ss AM/PM)", Description = "12-hour clock.")]
        Hours12,
        //
        [StandardValue("System", DisplayName = "System (regional)",
                       Description = "The long time format of the Windows regional settings.")]
        System,
    }
    [PmxType(10529)]
    public class GeneralSettings : ISettings
    {
        // Variables                                                                                                                
        [PmxKey(0)] private bool _openLastFile;
        [PmxKey(1)] private string _lastFileName;
        [PmxKey(2)] private bool _saveResultsInPmx;
        [PmxKey(3)] private CompressionLevel _compressionLevel;
        [PmxKey(4)] private UnitSystemType _unitSystemType;
        // Display formats
        [PmxKey(15)] private NumberFormatType _numberFormat;
        [PmxKey(16)] private int _numberOfSignificantDigits;
        [PmxKey(17)] private DateFormatEnum _dateFormat;
        [PmxKey(18)] private string _customDateFormat;
        [PmxKey(19)] private TimeFormatEnum _timeFormat;
        // Post-processing
        [PmxKey(7)] private RunPostProcessingEnum _runHistoryPostprocessing;
        // Property editor
        [PmxKey(8)] private bool _showAllProperties;
        //
        [PmxKey(9)] private LinkedList<string> _recentFiles;
        [PmxKey(10)] private List<string> _materialLibraryFiles;
        // Form size and position
        [PmxKey(11)] private FormWindowState _formWindowState;
        [PmxKey(12)] private Size _formSize;
        [PmxKey(13)] private double _formRelativeXLocation;
        [PmxKey(14)] private double _formRelativeYLocation;


        // Properties                                                                                                               
        public bool OpenLastFile { get { return _openLastFile; } set { _openLastFile = value; } }
        public string LastFileName { get { return _lastFileName; } set { _lastFileName = value; } }
        public bool SaveResultsInPmx { get { return _saveResultsInPmx; } set { _saveResultsInPmx = value; } }
        public CompressionLevel CompressionLevel { get { return _compressionLevel; } set { _compressionLevel = value; } }
        public UnitSystemType UnitSystemType { get { return _unitSystemType; } set { _unitSystemType = value; } }
        public NumberFormatType NumberFormat { get { return _numberFormat; } set { _numberFormat = value; } }
        public int NumberOfSignificantDigits
        {
            get { return _numberOfSignificantDigits; }
            set
            {
                _numberOfSignificantDigits = value;
                if (_numberOfSignificantDigits < 2) _numberOfSignificantDigits = 2;
                if (_numberOfSignificantDigits > 8) _numberOfSignificantDigits = 8;
            }
        }
        public DateFormatEnum DateFormat { get { return _dateFormat; } set { _dateFormat = value; } }
        public string CustomDateFormat
        {
            get { return _customDateFormat; }
            set
            {
                string format = value == null ? "" : value.Trim();
                if (format.Length == 0) throw new CaeException("The custom date format must not be empty.");
                try
                {
                    DateTime.Now.ToString(format, CultureInfo.InvariantCulture);
                }
                catch (FormatException)
                {
                    throw new CaeException("The custom date format '" + format + "' is not a valid date format.");
                }
                _customDateFormat = format;
            }
        }
        public TimeFormatEnum TimeFormat { get { return _timeFormat; } set { _timeFormat = value; } }
        public RunPostProcessingEnum RunHistoryPostprocessing
        {
            get { return _runHistoryPostprocessing; }
            set { _runHistoryPostprocessing = value; }
        }
        public bool ShowAllProperties { get { return _showAllProperties; } set { _showAllProperties = value; } }


        // Constructors                                                                                                             
        public GeneralSettings()
        {
            Reset();
        }


        // Methods                                                                                                                  
        public void CheckValues()
        {
        }
        public void Reset()
        {
            _openLastFile = false;
            _lastFileName = null;
            _saveResultsInPmx = true;
            _compressionLevel = CompressionLevel.Fastest;
            _unitSystemType = UnitSystemType.MM_TON_S_C;
            _numberFormat = NumberFormatType.General;
            _numberOfSignificantDigits = 4;
            _dateFormat = DateFormatEnum.System;
            _customDateFormat = "yyyy-MM-dd";
            _timeFormat = TimeFormatEnum.System;
            _runHistoryPostprocessing = RunPostProcessingEnum.Ask;
            _showAllProperties = true;
            //
            ResetFormSize();
        }
        // Display formats
        public string GetNumberFormat()
        {
            if (_numberFormat == NumberFormatType.General)
                return "G" + _numberOfSignificantDigits.ToString();
            else
                return "E" + (_numberOfSignificantDigits - 1).ToString();
        }
        public string GetDateFormat()
        {
            if (_dateFormat == DateFormatEnum.System) return Globals.SystemCulture.DateTimeFormat.ShortDatePattern;
            else if (_dateFormat == DateFormatEnum.Iso) return "yyyy-MM-dd";
            else if (_dateFormat == DateFormatEnum.DayMonthYear) return "dd.MM.yyyy";
            else if (_dateFormat == DateFormatEnum.MonthDayYear) return "MM/dd/yyyy";
            else if (_dateFormat == DateFormatEnum.Custom) return _customDateFormat;
            else throw new NotSupportedException();
        }
        public string GetTimeFormat()
        {
            if (_timeFormat == TimeFormatEnum.Hours24) return "HH:mm:ss";
            else if (_timeFormat == TimeFormatEnum.Hours12) return "hh:mm:ss tt";
            else if (_timeFormat == TimeFormatEnum.System) return Globals.SystemCulture.DateTimeFormat.LongTimePattern;
            else throw new NotSupportedException();
        }
        // The regional patterns are written with the regional separators and AM/PM designators
        public IFormatProvider GetDateTimeFormatProvider()
        {
            if (_dateFormat == DateFormatEnum.System || _timeFormat == TimeFormatEnum.System) return Globals.SystemCulture;
            else return CultureInfo.InvariantCulture;
        }
        // Recent files
        public string[] GetRecentFiles()
        {
            if (_recentFiles != null) return _recentFiles.ToArray();
            else return null;
        }
        public void AddRecentFile(string fileNameWithPath)
        {
            if (_recentFiles == null) _recentFiles = new LinkedList<string>();
            //
            if (_recentFiles.Count == 0) _recentFiles.AddFirst(fileNameWithPath);
            else
            {
                if (!_recentFiles.Contains(fileNameWithPath))
                {
                    int _maxRecentFiles = 15;
                    while (_recentFiles.Count >= _maxRecentFiles) _recentFiles.RemoveLast();
                    _recentFiles.AddFirst(fileNameWithPath);
                }
                else
                {
                    _recentFiles.Remove(fileNameWithPath);
                    _recentFiles.AddFirst(fileNameWithPath);
                }
            }
        }
        public void RemoveRecentFile(string fileNameWithPath)
        {
            if (_recentFiles == null) _recentFiles = new LinkedList<string>();
            if (_recentFiles.Count > 0) _recentFiles.Remove(fileNameWithPath);
        }

        public void ClearRecentFiles()
        {
            _recentFiles.Clear();
        }
        // Material library files
        public string[] GetMaterialLibraryFiles()
        {
            if (_materialLibraryFiles != null) return _materialLibraryFiles.ToArray();
            else return new string[0];
        }
        public void AddMaterialLibraryFile(string fileNameWithPath)
        {
            if (_materialLibraryFiles == null) _materialLibraryFiles = new List<string>();
            if (!_materialLibraryFiles.Contains(fileNameWithPath)) _materialLibraryFiles.Add(fileNameWithPath);
        }
        public void RemoveMaterialLibraryFile(string fileNameWithPath)
        {
            if (_materialLibraryFiles != null && _materialLibraryFiles.Contains(fileNameWithPath))
                _materialLibraryFiles.Remove(fileNameWithPath);
        }
        public void ClearMaterialLibraryFiles()
        {
            _materialLibraryFiles = null;
        }
        // Form size
        private void ResetFormSize()
        {
            _formWindowState = FormWindowState.Normal;
            _formSize = new Size(1280, 720);
            _formRelativeXLocation = 0.5;
            _formRelativeYLocation = 0.5;
        }
        public void SaveFormSize(Form form)
        {
            Size size;
            Point location;
            Rectangle resolution = Screen.FromControl(form).Bounds;
            //
            if (form.WindowState == FormWindowState.Maximized)
            {
                size = form.RestoreBounds.Size;
                location = form.RestoreBounds.Location;
            }
            else
            {
                size = form.Size;
                location = form.Location;
            }
            //
            Point center = new Point(location.X + size.Width / 2, location.Y + size.Height / 2);
            // Set values
            _formWindowState = form.WindowState;
            _formSize = size;
            _formRelativeXLocation = (double)center.X / resolution.Width;
            _formRelativeYLocation = (double)center.Y / resolution.Height;
        }
        public void ApplyFormSize(Form form)
        {
            Rectangle resolution = Screen.FromControl(form).Bounds;
            //
            if (_formSize.Width <= form.MinimumSize.Width || _formSize.Height <= form.MinimumSize.Height)
                ResetFormSize(); // also resets _formRelativeXLocation and _formRelativeYLocation
            //
            Point center = new Point((int)(resolution.Width * _formRelativeXLocation),
                                     (int)(resolution.Height * _formRelativeYLocation));
            //
            Rectangle bounds = new Rectangle(new Point(center.X - _formSize.Width / 2, center.Y - _formSize.Height / 2), _formSize);
            // Limit it to the screen
            if (bounds.Right > resolution.Width) bounds.X = resolution.Width - bounds.Width;
            if (bounds.Left <= 0) bounds.X = 0;
            if (bounds.Bottom > resolution.Bottom) bounds.Y = resolution.Height - bounds.Height;
            if (bounds.Top <= 0) bounds.Y = 0;
            // Set form size
            form.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);    // also sets the restore bounds
            form.WindowState = _formWindowState;
            // Prevent minimized window at startup
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
        }
    }
}
