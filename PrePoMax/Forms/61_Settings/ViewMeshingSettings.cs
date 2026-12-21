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
using CaeMesh;
using CaeGlobals;
using DynamicTypeDescriptor;

namespace PrePoMax.Settings
{
    [PmxType(10485)]
    public class ViewMeshingSettings : Forms.ViewMeshingParameters, IViewSettings, IReset
    {
        // Variables                                                                                                                
        [PmxKey(0)] MeshingSettings _meshingSettings;
        [PmxKey(1)] private bool _splitPeriodicFaces;


        // Properties                                                                                                               
        [CategoryAttribute("CAD tessellation")]
        [OrderedDisplayName(0, 10, "Linear CAD deflection type")]
        [DescriptionAttribute("This parameter determines if the linear CAD deflection is relative or absolute.")]
        [Id(1, -3)]
        public bool LinearDeflectionRelative
        {
            get { return _meshingSettings.LinearDeflectionRelative; }
            set { _meshingSettings.LinearDeflectionRelative = value; UpdateSettingsVisibility(); }
        }
        //
        [CategoryAttribute("CAD tessellation")]
        [OrderedDisplayName(1, 10, "Linear CAD deflection")]
        [DescriptionAttribute("This parameter limits the distance between a curve and its tessellation.")]
        [TypeConverter(typeof(StringDoubleConverter))]
        [Id(2, -3)]
        public double LinearDeflection
        {
            get { return _meshingSettings.LinearDeflection; }
            set { _meshingSettings.LinearDeflection = value; }
        }
        //
        [CategoryAttribute("CAD tessellation")]
        [OrderedDisplayName(2, 10, "Linear CAD deflection")]
        [DescriptionAttribute("This parameter limits the distance between a curve and its tessellation.")]
        [TypeConverter(typeof(StringLengthConverter))]
        [Id(3, -3)]
        public double LinearDeflectionInUnits
        {
            get { return _meshingSettings.LinearDeflection; }
            set { _meshingSettings.LinearDeflection = value; }
        }
        //
        [CategoryAttribute("CAD tessellation")]
        [OrderedDisplayName(3, 10, "Angular CAD deflection")]
        [DescriptionAttribute("This parameter limits the angle between subsequent segments in a polyline.")]
        [TypeConverter(typeof(StringAngleDegConverter))]
        [Id(4, -3)]
        public double AngularDeflectionDeg
        {
            get { return _meshingSettings.AngularDeflectionDeg; }
            set { _meshingSettings.AngularDeflectionDeg = value; }
        }
        //
        [CategoryAttribute("Import mesh")]
        [OrderedDisplayName(0, 10, "Edge angle")]
        [DescriptionAttribute("Select the edge angle for the detection of model edges. The angle will be used for " +
                              "future imports.")]
        [TypeConverter(typeof(StringAngleDegConverter))]
        [Id(1, -2)]
        public double EdgeAngle
        {
            get { return _meshingSettings.EdgeAngle; }
            set { _meshingSettings.EdgeAngle = value; }
        }
        //
        [CategoryAttribute("Regenerate older files")]
        [OrderedDisplayName(0, 10, "Split periodic faces")]
        [DescriptionAttribute("Older files split the CAD periodic faces automatically during geometry import and " +
                              "after every geometry operation. Select yes to regenerate their history the same way. " +
                              "New models split them using Geometry -> CAD Part -> Split Periodic Faces.")]
        [Id(1, -1)]
        public bool SplitPeriodicFaces
        {
            get { return _splitPeriodicFaces; }
            set
            {
                _splitPeriodicFaces = value;
                //
                if (_splitPeriodicFaces == true)
                {
                    if (_meshingSettings.NumOfSplitFaces < 2) _meshingSettings.NumOfSplitFaces = 2;
                }
                else _meshingSettings.NumOfSplitFaces = 1;
                //
                UpdateSettingsVisibility();
            }
        }
        //
        [CategoryAttribute("Regenerate older files")]
        [OrderedDisplayName(1, 10, "Number of resulting faces")]
        [DescriptionAttribute("Select the number of faces the CAD periodic faces of older files are split into when " +
                              "their history is regenerated.")]
        [Id(2, -1)]
        public int NumOfSplitFaces
        {
            get { return _meshingSettings.NumOfSplitFaces; }
            set { _meshingSettings.NumOfSplitFaces = value; }
        }
        //
        [CategoryAttribute("Parallelization")]
        [OrderedDisplayName(0, 10, "Number of threads")]
        [DescriptionAttribute("Set the positive number of threads used for Netgen meshing. Use 1 for serial meshing " +
                              "or a larger value for parallel meshing.")]
        [Id(1, 7)]
        public int ParallelMeshingThreads
        {
            get { return _meshingSettings.ParallelMeshingThreads; }
            set { _meshingSettings.ParallelMeshingThreads = value; }
        }
        //
        [CategoryAttribute("Time limit")]
        [OrderedDisplayName(0, 10, "Mesher time limit [min]")]
        [DescriptionAttribute("Set the time a mesher may run on one part. A mesher still running after it is stopped " +
                              "and the part is reported as not meshed. From 1 to 10080 minutes.")]
        [Id(1, 8)]
        public int MesherTimeLimit
        {
            get { return _meshingSettings.MesherTimeLimit; }
            set { _meshingSettings.MesherTimeLimit = value; }
        }


        // Constructors                                                                                                             
        public ViewMeshingSettings(MeshingSettings meshingSettings)
        {
            _meshingSettings = meshingSettings;
            _settingsView = true;
            _splitPeriodicFaces = _meshingSettings.NumOfSplitFaces > 1;
            //
            SetBase(_meshingSettings.MeshingParameters);
            //
            _dctd.RenameBooleanProperty(nameof(LinearDeflectionRelative), "Relative", "Absolute");
            _dctd.RenameBooleanPropertyToYesNo(nameof(SplitPeriodicFaces));
            //
            _dctd.GetProperty(nameof(AdvancedView)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(Name)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(RegionType)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(MaxH)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(MinH)).SetIsBrowsable(false);
            //
            UpdateSettingsVisibility();
        }


        // Methods                                                                                                                  
        new public ISettings GetBase()
        {
            return _meshingSettings;
        }
        public void Reset()
        {
            _meshingSettings.Reset();
            _splitPeriodicFaces = _meshingSettings.NumOfSplitFaces > 1;
            UpdateVisibility(); // apply settings view
            UpdateSettingsVisibility();
        }
        private void UpdateSettingsVisibility()
        {
            bool relative = _meshingSettings.LinearDeflectionRelative;
            _dctd.GetProperty(nameof(LinearDeflection)).SetIsBrowsable(relative);
            _dctd.GetProperty(nameof(LinearDeflectionInUnits)).SetIsBrowsable(!relative);
            _dctd.GetProperty(nameof(NumOfSplitFaces)).SetIsBrowsable(_splitPeriodicFaces);
        }
    }
}
