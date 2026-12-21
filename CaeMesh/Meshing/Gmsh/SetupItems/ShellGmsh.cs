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
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using CaeGlobals;
using DynamicTypeDescriptor;
using GmshCommon;

namespace CaeMesh
{
    [PmxType(2119)]
    public class ShellGmsh : GmshSetupItem
    {
        // Variables                                                                                                                
        // The faces that join smoothly are meshed as one surface (GmshFaceMerger)
        [PmxKey(0)] private GmshBoundaryLayerEnum _boundaryLayer;                   // ISerializable
        [PmxKey(900)] private bool _mergeFaces;
        [PmxKey(901)] private double _mergeAngleDeg;
        [PmxKey(902)] private double _mergeMaxSize;


        // Properties                                                                                                               
        public GmshBoundaryLayerEnum BoundaryLayer { get { return _boundaryLayer; } set { _boundaryLayer = value; } }
        public const double DefaultMergeAngleDeg = 20;
        // The size of a region when none is given, in maximum element sizes
        public const double MergeSizeInElementSizes = 36;
        public bool MergeFaces { get { return _mergeFaces; } set { _mergeFaces = value; } }
        public double MergeAngleDeg
        {
            get { return _mergeAngleDeg > 0 ? _mergeAngleDeg : DefaultMergeAngleDeg; }
            set
            {
                if (value <= 0 || value >= 90) throw new CaeException("The merge angle must be larger than 0 and smaller than 90°.");
                _mergeAngleDeg = value;
            }
        }
        // 0 stands for the automatic size
        public double MergeMaxSize
        {
            get { return _mergeMaxSize; }
            set
            {
                if (value < 0) throw new CaeException("The merge region size must not be negative.");
                _mergeMaxSize = value;
            }
        }


        // Constructors                                                                                                             
        public ShellGmsh(string name)
            : base(name)
        {
            Reset();
        }
        public ShellGmsh(ShellGmsh shellGmsh)
            : base("tmpName")
        {
            CopyFrom(shellGmsh);
        }
        public ShellGmsh(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            _boundaryLayer = GmshBoundaryLayerEnum.None;
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_boundaryLayer":
                        _boundaryLayer = (GmshBoundaryLayerEnum)entry.Value; break;
                    case "_mergeFaces":
                        _mergeFaces = (bool)entry.Value; break;
                    case "_mergeAngleDeg":
                        _mergeAngleDeg = (double)entry.Value; break;
                    case "_mergeMaxSize":
                        _mergeMaxSize = (double)entry.Value; break;
                    default:
                        break;
                }
            }
        }


        // Methods                                                                                                                  
        public override void Reset()
        {
            base.Reset();
            AlgorithmRecombine = GmshAlgorithmRecombineEnum.QuadDominant;
            _boundaryLayer = GmshBoundaryLayerEnum.Irregular;
            _mergeFaces = false;
            _mergeAngleDeg = DefaultMergeAngleDeg;
            _mergeMaxSize = 0;
        }
        public void CopyFrom(ShellGmsh shellGmsh)
        {
            base.CopyFrom(shellGmsh);
            _boundaryLayer = shellGmsh._boundaryLayer;
            _mergeFaces = shellGmsh._mergeFaces;
            _mergeAngleDeg = shellGmsh._mergeAngleDeg;
            _mergeMaxSize = shellGmsh._mergeMaxSize;
        }
    }
}
