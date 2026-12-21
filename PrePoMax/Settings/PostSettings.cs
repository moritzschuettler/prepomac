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
using System.IO;
using DynamicTypeDescriptor;
using System.Drawing;

namespace PrePoMax
{

    [PmxType(10540)]
    public class PostSettings : ISettings
    {
        // Variables                                                                                                                
        [PmxKey(0)] private UndeformedModelTypeEnum _undeformedModelType;
        [PmxKey(3)] private double _vectorPlotScaleFactor;
        [PmxKey(4)] private double _vectorPlotLengthScaleFactor;
        [PmxKey(5)] private int _vectorPlotDensity;
        [PmxKey(6)] private bool _showMinValueLocation;
        [PmxKey(7)] private bool _showMaxValueLocation;
        [PmxKey(8)] private int _maxHistoryEntriesToShow;
        [PmxKey(9)] private int _maxCurvesPerPlot;
        [PmxKey(10)] private vtkControl.vtkMaxColorSpectrum _colorSpectrum;


        // Properties                                                                                                               
        public UndeformedModelTypeEnum UndeformedModelType
        {
            get { return _undeformedModelType; }
            set { _undeformedModelType = value; }
        }
        public double VectorPlotScaleFactor
        {
            get { return _vectorPlotScaleFactor > 0 ? _vectorPlotScaleFactor : 1; }
            set
            {
                _vectorPlotScaleFactor = value;
                if (_vectorPlotScaleFactor <= 0) _vectorPlotScaleFactor = 1;
            }
        }
        public double VectorPlotLengthScaleFactor
        {
            get { return _vectorPlotLengthScaleFactor > 0 ? _vectorPlotLengthScaleFactor : 1; }
            set
            {
                _vectorPlotLengthScaleFactor = value;
                if (_vectorPlotLengthScaleFactor <= 0) _vectorPlotLengthScaleFactor = 1;
            }
        }
        public int VectorPlotDensity
        {
            get { return _vectorPlotDensity; }
            set
            {
                _vectorPlotDensity = value;
                if (_vectorPlotDensity < 0) _vectorPlotDensity = 0;
                else if (_vectorPlotDensity > 100) _vectorPlotDensity = 100;
            }
        }
        public bool ShowMinValueLocation { get { return _showMinValueLocation; } set { _showMinValueLocation = value; } }
        public bool ShowMaxValueLocation { get { return _showMaxValueLocation; } set { _showMaxValueLocation = value; } }
        public int MaxHistoryEntriesToShow
        {
            get { return _maxHistoryEntriesToShow; }
            set
            {
                _maxHistoryEntriesToShow = value;
                if (_maxHistoryEntriesToShow < 1) _maxHistoryEntriesToShow = 1;
            } 
        }
        public int MaxCurvesPerPlot
        {
            get { return _maxCurvesPerPlot; }
            set
            {
                _maxCurvesPerPlot = value;
                if (_maxCurvesPerPlot < 1) _maxCurvesPerPlot = 1;
            }
        }
        public vtkControl.vtkMaxColorSpectrum ColorSpectrum { get { return _colorSpectrum; } set { _colorSpectrum = value; } }


        // Constructors                                                                                                             
        public PostSettings()
        {
            Reset();
        }


        // Methods                                                                                                                  
        public void CheckValues()
        {
            VectorPlotScaleFactor = _vectorPlotScaleFactor;
            VectorPlotDensity = _vectorPlotDensity;
            VectorPlotLengthScaleFactor = _vectorPlotLengthScaleFactor;
            MaxCurvesPerPlot = _maxCurvesPerPlot;
        }
        public void Reset()
        {
            _undeformedModelType = UndeformedModelTypeEnum.WireframeBody;
            _vectorPlotScaleFactor = 1;
            _vectorPlotDensity = 100;
            _vectorPlotLengthScaleFactor = 1;
            //
            _showMinValueLocation = false;
            _showMaxValueLocation = true;
            //
            _maxHistoryEntriesToShow = 1000;
            _maxCurvesPerPlot = 10;
            //
            ResetColorSpectrum();
        }
        public void ResetColorSpectrum()
        {
            _colorSpectrum = new vtkControl.vtkMaxColorSpectrum();
        }
        
    }
}
