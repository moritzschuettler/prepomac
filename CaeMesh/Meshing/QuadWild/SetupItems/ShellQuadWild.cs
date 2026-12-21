// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.Runtime.Serialization;
using CaeGlobals;

namespace CaeMesh
{
    [PmxType(2128)]
    public class ShellQuadWild : MeshSetupItem
    {
        // Variables
        [PmxKey(0)] private MesherTypeEnum _triangulationMesher;                      // ISerializable
        [PmxKey(1)] private bool _preview;                                           // ISerializable
        [PmxKey(2)] private bool _smooth;                                            // ISerializable
        [PmxKey(3)] private double _alpha;                                           // ISerializable
        [PmxKey(4)] private QuadWildFlowProfileEnum _flowProfile;                     // ISerializable
        [PmxKey(5)] private QuadWildBoundaryLayerEnum _boundaryLayer;                 // ISerializable
        [PmxKey(6)] private bool _keepFilesOnFailure;                                // ISerializable
        [PmxKey(7)] private bool _debugVisualization;                                // ISerializable
        [PmxKey(8)] private bool _oldAlgorithm;                                      // ISerializable
        [PmxKey(9)] private bool _pinEdgeNodes;                                      // ISerializable
        [PmxKey(10)] private bool _edgeRotations;                                     // ISerializable
        [PmxKey(11)] private double _singularityPosition;                             // ISerializable
        [PmxKey(12)] private int _countSearch;                                        // ISerializable
        [PmxKey(13)] private TransfiniteThreeSidedEnum _transfiniteThreeSided;        // ISerializable
        [PmxKey(14)] private bool _transfiniteFourSided;                              // ISerializable
        [PmxKey(15)] private double _transfiniteAngleDeg;                             // ISerializable


        // Properties
        public override MesherTypeEnum MesherType { get { return MesherTypeEnum.QuadWild; } }
        public MesherTypeEnum TriangulationMesher
        {
            get { return _triangulationMesher; }
            set
            {
                if (value != MesherTypeEnum.Gmsh && value != MesherTypeEnum.Netgen && value != MesherTypeEnum.Mmg)
                    throw new ArgumentException("The QuadWild triangulation mesher must be Gmsh, Netgen, or MMG.");
                _triangulationMesher = value;
            }
        }
        public bool Preview { get { return _preview; } set { _preview = value; } }
        public bool Smooth { get { return _smooth; } set { _smooth = value; } }
        public double Alpha { get { return _alpha; } set { _alpha = value; } }
        public QuadWildFlowProfileEnum FlowProfile
        {
            get { return _flowProfile; }
            set { _flowProfile = value; }
        }
        public QuadWildBoundaryLayerEnum BoundaryLayer { get { return _boundaryLayer; } set { _boundaryLayer = value; } }
        public bool KeepFilesOnFailure { get { return _keepFilesOnFailure; } set { _keepFilesOnFailure = value; } }
        public bool DebugVisualization { get { return _debugVisualization; } set { _debugVisualization = value; } }
        public bool OldAlgorithm { get { return _oldAlgorithm; } set { _oldAlgorithm = value; } }
        public bool PinEdgeNodes { get { return _pinEdgeNodes; } set { _pinEdgeNodes = value; } }
        public bool EdgeRotations { get { return _edgeRotations; } set { _edgeRotations = value; } }
        public double SingularityPosition
        {
            get { return _singularityPosition; }
            set { _singularityPosition = value < 0 ? 0 : value; }
        }
        public int CountSearch { get { return _countSearch; } set { _countSearch = value < 0 ? 0 : value; } }
        public TransfiniteThreeSidedEnum TransfiniteThreeSided
        {
            get { return _transfiniteThreeSided; }
            set { _transfiniteThreeSided = value; }
        }
        public bool IsTransfiniteThreeSided { get { return _transfiniteThreeSided != TransfiniteThreeSidedEnum.No; } }
        public bool TransfiniteFourSided { get { return _transfiniteFourSided; } set { _transfiniteFourSided = value; } }
        public double TransfiniteAngleDeg
        {
            get { return _transfiniteAngleDeg; }
            set { _transfiniteAngleDeg = Math.Max(90, Math.Min(180, value)); }
        }
        public double TransfiniteMinAngleDeg
        {
            get { return 180 - _transfiniteAngleDeg; }
            set { TransfiniteAngleDeg = 180 - value; }
        }


        // Constructors
        public ShellQuadWild(string name)
            : base(name)
        {
            Reset();
        }
        public ShellQuadWild(ShellQuadWild shellQuadWild)
            : base("tmpName")
        {
            CopyFrom(shellQuadWild);
        }
        public ShellQuadWild(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            Reset();
            //
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_triangulationMesher":
                        _triangulationMesher = (MesherTypeEnum)entry.Value; break;
                    case "_preview":
                        _preview = (bool)entry.Value; break;
                    case "_smooth":
                        _smooth = (bool)entry.Value; break;
                    case "_scaleFactor":
                        break;  // Removed - the quad size follows the triangulation
                    case "_alpha":
                        _alpha = (double)entry.Value; break;
                    case "_flowProfile":
                        _flowProfile = (QuadWildFlowProfileEnum)entry.Value; break;
                    case "_boundaryLayer":
                        _boundaryLayer = (QuadWildBoundaryLayerEnum)entry.Value; break;
                    case "_keepFilesOnFailure":
                        _keepFilesOnFailure = (bool)entry.Value; break;
                    case "_debugVisualization":
                        _debugVisualization = (bool)entry.Value; break;
                    case "_oldAlgorithm":
                        _oldAlgorithm = (bool)entry.Value; break;
                    case "_pinEdgeNodes":
                        _pinEdgeNodes = (bool)entry.Value; break;
                    case "_edgeRotations":
                        _edgeRotations = (bool)entry.Value; break;
                    case "_singularityPosition":
                        _singularityPosition = (double)entry.Value; break;
                    case "_countSearch":
                        _countSearch = (int)entry.Value; break;
                    case "_transfiniteThreeSided":
                        // Compatibility for version v2.6.4: a switch, on for the three blocks of quads made then
                        if (entry.Value is bool threeSided)
                            _transfiniteThreeSided = threeSided ? TransfiniteThreeSidedEnum.Mapped :
                                                                  TransfiniteThreeSidedEnum.No;
                        else _transfiniteThreeSided = (TransfiniteThreeSidedEnum)entry.Value;
                        break;
                    case "_transfiniteFourSided":
                        _transfiniteFourSided = (bool)entry.Value; break;
                    case "_transfiniteAngleDeg":
                        _transfiniteAngleDeg = (double)entry.Value; break;
                    default:
                        break;
                }
            }
        }


        // Methods
        public override void Reset()
        {
            base.Reset();
            //
            _triangulationMesher = MesherTypeEnum.Gmsh;
            _preview = false;
            _smooth = true;
            _alpha = 0.005;
            _flowProfile = QuadWildFlowProfileEnum.Aligned;
            _boundaryLayer = QuadWildBoundaryLayerEnum.None;
            _keepFilesOnFailure = false;
            _debugVisualization = false;
            _oldAlgorithm = false;
            _pinEdgeNodes = false;
            _edgeRotations = false;
            _singularityPosition = 0;
            _countSearch = 0;
            _transfiniteThreeSided = TransfiniteThreeSidedEnum.Mapped;
            _transfiniteFourSided = true;
            _transfiniteAngleDeg = 150;
        }
        public void CopyFrom(ShellQuadWild shellQuadWild)
        {
            base.CopyFrom(shellQuadWild);
            //
            _triangulationMesher = shellQuadWild._triangulationMesher;
            _preview = shellQuadWild._preview;
            _smooth = shellQuadWild._smooth;
            _alpha = shellQuadWild._alpha;
            _flowProfile = shellQuadWild._flowProfile;
            _boundaryLayer = shellQuadWild._boundaryLayer;
            _keepFilesOnFailure = shellQuadWild._keepFilesOnFailure;
            _debugVisualization = shellQuadWild._debugVisualization;
            _oldAlgorithm = shellQuadWild._oldAlgorithm;
            _pinEdgeNodes = shellQuadWild._pinEdgeNodes;
            _edgeRotations = shellQuadWild._edgeRotations;
            _singularityPosition = shellQuadWild._singularityPosition;
            _countSearch = shellQuadWild._countSearch;
            _transfiniteThreeSided = shellQuadWild._transfiniteThreeSided;
            _transfiniteFourSided = shellQuadWild._transfiniteFourSided;
            _transfiniteAngleDeg = shellQuadWild._transfiniteAngleDeg;
        }
    }
}
