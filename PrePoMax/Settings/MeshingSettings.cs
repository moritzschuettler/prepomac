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
using System.Runtime.Serialization;
using DynamicTypeDescriptor;
using System.Drawing;
using CaeMesh;

namespace PrePoMax
{
    [PmxType(10534)]
    public class MeshingSettings : ISettings
    {
        // Variables                                                                                                                
        public const int MinMesherTimeLimit = 1;
        public const int MaxMesherTimeLimit = 10080;
        public const int DefaultMesherTimeLimit = 30;
        [PmxKey(0)] private MeshingParameters _meshingParameters;
        [PmxKey(1)] private int _parallelMeshingThreads;
        [PmxKey(2)] private int _mesherTimeLimit;
        // CAD tessellation
        [PmxKey(3)] private bool _linearDeflectionRelative;
        [PmxKey(4)] private double _linearDeflection;
        [PmxKey(5)] private double _angularDeflectionDeg;
        // Mesh edge angle
        [PmxKey(6)] private double _edgeAngle;
        // CAD periodic surface split of older files when their history is regenerated
        [PmxKey(7)] private int _numOfSplitFaces;


        // Properties                                                                                                               
        public MeshingParameters MeshingParameters { get { return _meshingParameters; } set { _meshingParameters = value; } }
        public int ParallelMeshingThreads
        {
            get { return _parallelMeshingThreads; }
            set
            {
                if (value < 1) throw new Exception("The number of parallel meshing threads must be larger than 0.");
                _parallelMeshingThreads = value;
            }
        }
        // In minutes, for one run of a mesher executable
        public int MesherTimeLimit
        {
            get { return _mesherTimeLimit; }
            set { _mesherTimeLimit = Math.Min(MaxMesherTimeLimit, Math.Max(MinMesherTimeLimit, value)); }
        }
        public bool LinearDeflectionRelative
        {
            get { return _linearDeflectionRelative; }
            set { _linearDeflectionRelative = value; }
        }
        public double LinearDeflection
        {
            get { return _linearDeflection; }
            set
            {
                _linearDeflection = value;
                if (_linearDeflection < 0) _linearDeflection = 0;
            }
        }
        public double AngularDeflectionRad
        {
            get { return Math.Round(_angularDeflectionDeg * Math.PI / 180, 2); }
        }
        public double AngularDeflectionDeg
        {
            get { return _angularDeflectionDeg; }
            set
            {
                _angularDeflectionDeg = value;
                if (_angularDeflectionDeg < 0) _angularDeflectionDeg = 0;
            }
        }
        public double EdgeAngle
        {
            get { return _edgeAngle; }
            set
            {
                _edgeAngle = value;
                if (_edgeAngle < 0) _edgeAngle = 0;
                else if (_edgeAngle > 90) _edgeAngle = 90;
            }
        }
        public int NumOfSplitFaces
        {
            get { return _numOfSplitFaces; }
            set
            {
                _numOfSplitFaces = value;
                if (_numOfSplitFaces < 1) _numOfSplitFaces = 1;
            }
        }


        // Constructors                                                                                                             
        public MeshingSettings()
        {
            Reset();
        }


        // Methods                                                                                                                  
        public void CheckValues()
        {
            if (_meshingParameters == null) _meshingParameters = new MeshingParameters("Settings");
        }
        // The time limit was added after the settings file format was already in use, and deserialization does
        // not run the constructor, so a file written by an older version leaves it at zero
        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            if (_mesherTimeLimit < MinMesherTimeLimit) _mesherTimeLimit = DefaultMesherTimeLimit;
        }
        public void Reset()
        {
            if (_meshingParameters == null) CheckValues();
            else _meshingParameters.Reset();
            _parallelMeshingThreads = 1;
            _mesherTimeLimit = DefaultMesherTimeLimit;
            _linearDeflectionRelative = true;
            _linearDeflection = 0.01;
            _angularDeflectionDeg = 15;
            _edgeAngle = 30;
            _numOfSplitFaces = 2;
        }
    }
}
