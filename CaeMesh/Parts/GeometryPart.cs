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
using CaeGlobals;

namespace CaeMesh
{
    [PmxType(2137)]
    public class GeometryPart : BasePart
    {
        // Variables                                                                                                                
        [PmxKey(0)] private MeshingParameters _meshingParameters;
        [PmxKey(1)] private List<Enum> _elementTypeEnums;
        [PmxKey(2)] private int[] _freeEdgeCellIds;
        [PmxKey(3)] private int[] _errorEdgeCellIds;
        [PmxKey(4)] private int[] _freeNodeIds;
        [PmxKey(5)] private int[] _errorNodeIds;
        [PmxKey(6)] private string _cadFileData;
        [PmxKey(7)] [System.Runtime.Serialization.OptionalField]
        private ShellSubPart[] _shellSubParts;
        [PmxKey(8)] [System.Runtime.Serialization.OptionalField]
        private Guid _shellLinkedGroupId;
        [PmxKey(9)] [System.Runtime.Serialization.OptionalField]
        private string[] _meshPartNamesToReplace;
        //
        // Derived from the geometry and recomputed from it, so they are not saved
        [NonSerialized]
        private MeshTypeEnum _meshType;
        [NonSerialized]
        private SweepDetectionData _sweepDetection;
        [NonSerialized]
        private Dictionary<string, SweepDetectionData> _cellsSweepDetections;
        [NonSerialized]
        private VisualizationData _smallFeatureVisualization;
        [NonSerialized]
        private double[] _smallFeatureEdgeLengths;
        [NonSerialized]
        private double[] _smallFeatureFaceAreas;
        [NonSerialized]
        private double _smallFeatureSize;
        [NonSerialized]
        private int[] _smallFeatureEdgeIds;


        // Properties
        public MeshingParameters MeshingParameters
        {
            get { return _meshingParameters; }
            set
            {
                _meshingParameters = value;
                if (_meshingParameters != null && (PartType == PartType.Solid || PartType == PartType.SolidAsShell))
                    _meshingParameters.QuadDominated = false;
            }
        }
        
        public int[] FreeEdgeCellIds { get { return _freeEdgeCellIds; } set { _freeEdgeCellIds = value; } }
        public int[] ErrorEdgeCellIds { get { return _errorEdgeCellIds; } set { _errorEdgeCellIds = value; } }
        public int[] FreeNodeIds { get { return _freeNodeIds; } set { _freeNodeIds = value; } }
        public int[] ErrorNodeIds { get { return _errorNodeIds; } set { _errorNodeIds = value; } }
        public bool HasErrors
        {
            get
            {
                if (_errorEdgeCellIds != null) return true;
                else if (_errorNodeIds != null) return true;
                else return false;
            }
        }
        public bool HasFreeEdges
        {
            get
            {
                if (_freeEdgeCellIds != null) return true;
                else if (_freeNodeIds != null) return true;
                else return false;
            }
        }
        public string CADFileData
        {
            get
            {
                if (_cadFileData != null) return StringCompressor.DecompressString(_cadFileData);
                else return null;
            }
            set
            {
                if (value == null) _cadFileData = null;
                else _cadFileData = StringCompressor.CompressString(value);
            }
        }
        public bool IsCADPart { get { return _cadFileData != null; } }
        /// <summary>
        /// The groups of faces of a shell part that are meshed with it but become mesh parts of their own. The faces
        /// of no group stay in the mesh part named after the part.
        /// </summary>
        public ShellSubPart[] ShellSubParts
        {
            get { return _shellSubParts; }
            set { _shellSubParts = value != null && value.Length > 0 ? value : null; }
        }
        public bool HasShellSubParts { get { return _shellSubParts != null && _shellSubParts.Length > 0; } }
        /// <summary>
        /// The mesh parts of sub parts the part no longer has, which its next mesh replaces.
        /// </summary>
        public string[] MeshPartNamesToReplace
        {
            get { return _meshPartNamesToReplace ?? new string[0]; }
            set { _meshPartNamesToReplace = value != null && value.Length > 0 ? value : null; }
        }
        /// <summary>
        /// A part meshed into more than one mesh part - a compound part or a shell part with sub parts - gathers them
        /// in a group of the mesh parts that carries this id.
        /// </summary>
        public virtual bool HasLinkedGroup { get { return HasShellSubParts; } }
        public virtual Guid LinkedGroupId
        {
            get
            {
                if (_shellLinkedGroupId == Guid.Empty && HasShellSubParts) _shellLinkedGroupId = Guid.NewGuid();
                return _shellLinkedGroupId;
            }
            set { _shellLinkedGroupId = value; }
        }
        /// <summary>
        /// The most structured mesh the part supports, recognized from its geometry.
        /// </summary>
        public MeshTypeEnum MeshType { get { return _meshType; } set { _meshType = value; } }
        /// <summary>
        /// What the automatic sweep detection found for this part: for a single solid part or a cell of a compound,
        /// the part taken alone; for a compound part, all its cells swept together.
        /// </summary>
        public SweepDetectionData SweepDetection { get { return _sweepDetection; } set { _sweepDetection = value; } }
        /// <summary>
        /// What the automatic sweep detection found for some of the cells of the compound part this part stands for -
        /// its symmetric piece, the cells it sweeps without the others - keyed by the stamp of the cells, which names
        /// them and the geometry they were found on.
        /// </summary>
        public Dictionary<string, SweepDetectionData> CellsSweepDetections
        {
            get
            {
                if (_cellsSweepDetections == null) _cellsSweepDetections = new Dictionary<string, SweepDetectionData>();
                return _cellsSweepDetections;
            }
        }


        // Constructors
        public GeometryPart(string name, int partId,  int[] nodeLabels, int[] elementLabels, Type[] elementTypes)
            : base(name, partId, nodeLabels, elementLabels, elementTypes)
        {
            _meshingParameters = null;
            _elementTypeEnums = null;
            _freeEdgeCellIds = null;
            _errorEdgeCellIds = null;
            _freeNodeIds = null;
            _errorNodeIds = null;
            _cadFileData = null;
            _meshType = MeshTypeEnum.Unknown;
            _sweepDetection = null;
            _cellsSweepDetections = null;
        }
        public GeometryPart(BasePart part)
            : base(part)
        {
            _meshingParameters = null;
            _elementTypeEnums = null;
            _freeEdgeCellIds = null;
            _errorEdgeCellIds = null;
            _freeNodeIds = null;
            _errorNodeIds = null;
            _cadFileData = null;
            _meshType = MeshTypeEnum.Unknown;
            _sweepDetection = null;
            _cellsSweepDetections = null;
        }
        public GeometryPart(GeometryPart part)
            : base((BasePart)part)
        {
            _meshingParameters = part._meshingParameters != null ? part._meshingParameters.DeepClone() : null;
            _elementTypeEnums = part._elementTypeEnums != null ? part._elementTypeEnums.ToList() : null;
            _freeEdgeCellIds = part.FreeEdgeCellIds != null ? part.FreeEdgeCellIds.ToArray() : null;
            _errorEdgeCellIds = part.ErrorEdgeCellIds != null ? part.ErrorEdgeCellIds.ToArray() : null;
            _freeNodeIds = part.FreeNodeIds != null ? part.FreeNodeIds.ToArray() : null;
            _errorNodeIds = part.ErrorNodeIds != null ? part.ErrorNodeIds.ToArray() : null;
            _cadFileData = part._cadFileData != null ? part._cadFileData : null;
            _shellSubParts = part._shellSubParts?.Select(shellSubPart => shellSubPart.DeepCopy()).ToArray();
            _shellLinkedGroupId = part._shellLinkedGroupId;
            _meshPartNamesToReplace = part._meshPartNamesToReplace?.ToArray();
            _meshType = part._meshType;
            _sweepDetection = part._sweepDetection;
            _cellsSweepDetections = part._cellsSweepDetections;
        }


        // Methods                                                                                                                  
        public override BasePart DeepCopy()
        {
            return new GeometryPart(this);
        }
        /// <summary>
        /// The edges of the small features of the part for the given size, found on its visualization and kept until
        /// the visualization, its lengths or areas, or the size change.
        /// </summary>
        public int[] GetSmallFeatureEdgeIds(double size)
        {
            VisualizationData vis = Visualization;
            if (vis == null) return new int[0];
            if (_smallFeatureEdgeIds == null || _smallFeatureVisualization != vis ||
                _smallFeatureEdgeLengths != vis.EdgeLengths || _smallFeatureFaceAreas != vis.FaceAreas ||
                _smallFeatureSize != size)
            {
                _smallFeatureEdgeIds = vis.GetSmallFeatureEdgeIds(size);
                _smallFeatureVisualization = vis;
                _smallFeatureEdgeLengths = vis.EdgeLengths;
                _smallFeatureFaceAreas = vis.FaceAreas;
                _smallFeatureSize = size;
            }
            return _smallFeatureEdgeIds;
        }
        public int GetFaceKey(int faceId)
        {
            int[] faceKernelIds = Visualization.FaceKernelIds;
            if (faceKernelIds != null && faceKernelIds.Length == Visualization.FaceCount) return faceKernelIds[faceId];
            else return faceId;
        }
        public int GetFaceIdOfKey(int faceKey)
        {
            for (int i = 0; i < Visualization.FaceCount; i++)
            {
                if (GetFaceKey(i) == faceKey) return i;
            }
            return -1;
        }
        /// <summary>
        /// The index of the shell sub part each face of the part belongs to, or -1 for a face of none.
        /// </summary>
        public int[] GetFaceShellSubPartIds()
        {
            int[] faceShellSubPartIds = Enumerable.Repeat(-1, Visualization.FaceCount).ToArray();
            if (_shellSubParts == null) return faceShellSubPartIds;
            //
            Dictionary<int, int> faceKeyFaceId = new Dictionary<int, int>();
            for (int i = 0; i < faceShellSubPartIds.Length; i++) faceKeyFaceId[GetFaceKey(i)] = i;
            //
            int faceId;
            for (int i = 0; i < _shellSubParts.Length; i++)
            {
                foreach (int faceKey in _shellSubParts[i].FaceKeys)
                {
                    if (faceKeyFaceId.TryGetValue(faceKey, out faceId)) faceShellSubPartIds[faceId] = i;
                }
            }
            return faceShellSubPartIds;
        }
        public ShellSubPart GetShellSubPart(string subPartName)
        {
            if (_shellSubParts == null) return null;
            return _shellSubParts.FirstOrDefault(shellSubPart => shellSubPart.Name == subPartName);
        }
        public string[] GetShellSubPartNames()
        {
            if (_shellSubParts == null) return new string[0];
            return _shellSubParts.Select(shellSubPart => shellSubPart.Name).ToArray();
        }
        //
        public void CADFileDataFromFile(string brepFileName)
        {
            if (System.IO.Path.GetExtension(brepFileName) == ".brep") CADFileData = System.IO.File.ReadAllText(brepFileName);
            else throw new NotSupportedException();
        }
        //
        public override PartProperties GetProperties()
        {
            PartProperties properties = base.GetProperties();
            properties.IsCADPart = IsCADPart;
            return properties;
        }
        public override void SetProperties(PartProperties properties)
        {
            base.SetProperties(properties);
        }
        public List<Enum> GetElementTypeEnums()
        {
            return _elementTypeEnums;
        }
        public void AddElementTypeEnums(List<Enum> elementTypeEnums)
        {     
            if (elementTypeEnums != null)
            {
                Dictionary<Type, Enum> oldEnums = new Dictionary<Type, Enum>();
                if (_elementTypeEnums != null)
                {
                    foreach (var oldElementTypeEnum in _elementTypeEnums)
                        oldEnums.Add(oldElementTypeEnum.GetType(), oldElementTypeEnum);
                }
                //
                foreach (var newEnum in elementTypeEnums)
                {
                    if (oldEnums.ContainsKey(newEnum.GetType())) oldEnums[newEnum.GetType()] = newEnum;
                    else oldEnums.Add(newEnum.GetType(), newEnum);
                }
                //
                _elementTypeEnums = oldEnums.Values.ToList();
            }
        }
        public override void RenumberVisualizationElements(Dictionary<int, int> newIds)
        {
            base.RenumberVisualizationElements(newIds);
        }
        public override void RenumberVisualizationNodes(Dictionary<int, int> newIds)
        {
            base.RenumberVisualizationNodes(newIds);
            //
            if (_errorNodeIds != null)
            {
                for (int i = 0; i < _errorNodeIds.Length; i++) _errorNodeIds[i] = newIds[_errorNodeIds[i]];
            }
            if (_freeNodeIds != null)
            {
                for (int i = 0; i < _freeNodeIds.Length; i++) _freeNodeIds[i] = newIds[_freeNodeIds[i]];
            }
        }
    }
}
