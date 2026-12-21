// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using CaeGlobals;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.OleDb;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Runtime.Serialization;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using System.Windows.Input;
using System.Xml.Linq;
using static GmshCommon.Gmsh;

namespace CaeMesh
{
    [PmxType(2077)]
    public class FeMesh
    {
        // Variables                                                                                                                
        private static int _partDigits = 10000;
        private static int _typeDigits = _partDigits * 10;
        //
        [NonSerialized] private Dictionary<int, FeNode> _nodes;                     // Deep copy
        [NonSerialized] private Dictionary<int, FeElement> _elements;               // Deep copy
        [NonSerialized] private Octree.PointOctree<int> _octree;                    // Deep copy
        [NonSerialized] private Dictionary<string, double[]> _partOffsets;          // Deep copy
        [NonSerialized] private Dictionary<int, HashSet<int>> _nodeIdElementIds;    // Deep copy
        [NonSerialized] private DisassemblyExplodedViewCache _disassemblyExplodedViewCache;
        [NonSerialized] private MeshVisibilityCache _visibilityCache;
        //
        [PmxKey(0)] private MeshRepresentation _meshRepresentation;                             //ISerializable
        [PmxKey(1)] private CaeGlobals.OrderedDictionary<string, MeshSetupItem> _meshSetupItems;           //ISerializable
        [PmxKey(2)] private CaeGlobals.OrderedDictionary<string, BasePart> _parts;                         //ISerializable
        [PmxKey(3)] private CaeGlobals.OrderedDictionary<string, FeNodeSet> _nodeSets;                     //ISerializable
        [PmxKey(4)] private CaeGlobals.OrderedDictionary<string, FeElementSet> _elementSets;               //ISerializable
        [PmxKey(5)] private CaeGlobals.OrderedDictionary<string, FeSurface> _surfaces;                     //ISerializable
        [PmxKey(6)] private CaeGlobals.OrderedDictionary<string, FeReferencePoint> _referencePoints;       //ISerializable
        [PmxKey(7)] private CaeGlobals.OrderedDictionary<string, CoordinateSystem> _coordinateSystems;     //ISerializable
        [PmxKey(8)] private int _maxNodeId;                                                     //ISerializable
        [PmxKey(9)] private int _maxElementId;                                                  //ISerializable
        [PmxKey(10)] private BoundingBox _boundingBox;                                           //ISerializable


        // Properties                                                                                                               
        public Dictionary<int, FeNode> Nodes
        {
            get { return _nodes; }
            set { _nodes = value; }
        }
        public Dictionary<int, FeElement> Elements
        {
            get { return _elements; }
            set { _elements = value; }
        }
        public CaeGlobals.OrderedDictionary<string, MeshSetupItem> MeshSetupItems
        {
            get { return _meshSetupItems; }
        }
        public CaeGlobals.OrderedDictionary<string, BasePart> Parts
        {
            get { return _parts; }
            set { _parts = value; }
        }
        public CaeGlobals.OrderedDictionary<string, FeNodeSet> NodeSets
        {
            get { return _nodeSets; }
        }
        public CaeGlobals.OrderedDictionary<string, FeElementSet> ElementSets { get { return _elementSets; } set { _elementSets = value; } }
        public CaeGlobals.OrderedDictionary<string, FeSurface> Surfaces { get { return _surfaces; } set { _surfaces = value; } }
        public CaeGlobals.OrderedDictionary<string, FeReferencePoint> ReferencePoints
        {
            get { return _referencePoints; }
        }
        public CaeGlobals.OrderedDictionary<string, CoordinateSystem> CoordinateSystems { get { return _coordinateSystems; } }
        public int MaxNodeId
        {
            get { return _maxNodeId; }
        }
        public int MaxElementId
        {
            get { return _maxElementId; }
        }
        public BoundingBox BoundingBox { get { return _boundingBox.DeepCopy(); } }        


        // Constructors                                                                                                             
        public FeMesh(MeshRepresentation representation)
            : this(new Dictionary<int, FeNode>(), new Dictionary<int, FeElement>(), representation)
        {
        }
        public FeMesh(Dictionary<int, FeNode> nodes, Dictionary<int, FeElement> elements, MeshRepresentation representation,
                      ImportOptions importOptions = ImportOptions.DetectEdges)
            : this(nodes, elements, representation, null, null, false, importOptions)
        {
        }
        public FeMesh(Dictionary<int, FeNode> nodes, Dictionary<int, FeElement> elements, MeshRepresentation representation,
                      List<InpElementSet> inpElementTypeSets)
            : this(nodes, elements, representation, inpElementTypeSets, null, false, ImportOptions.DetectEdges)
        {
        }
        public FeMesh(Dictionary<int, FeNode> nodes, Dictionary<int, FeElement> elements, MeshRepresentation representation,
                      List<InpElementSet> inpElementTypeSets, string partNamePrefix, bool convertToSecondOrder,
                      ImportOptions importOptions)
        {
            if (convertToSecondOrder) LinearToParabolic(ref nodes, ref elements);
            //
            int id;
            int[] ids;
            _nodes = new Dictionary<int, FeNode>(nodes.Count);
            _elements = new Dictionary<int, FeElement>(elements.Count);
            // Sort nodes is here because of the sort elements
            ids = nodes.Keys.ToArray();
            Array.Sort(ids);
            for (int i = 0; i < ids.Length; i++)
            {
                id = ids[i];
                _nodes.Add(id, nodes[id]);
            }
            // Sort elements - the extract part starts at the first element; if this is not the element with
            // the lowest id then the elements may get renumbered if the part with the lowest element id is
            // not hte first part
            ids = elements.Keys.ToArray();
            Array.Sort(ids);
            for (int i = 0; i < ids.Length; i++)
            {
                id = ids[i];
                _elements.Add(id, elements[id]);
            }
            //
            StringComparer sc = StringComparer.OrdinalIgnoreCase;
            //
            _meshRepresentation = representation;
            _meshSetupItems = new CaeGlobals.OrderedDictionary<string, MeshSetupItem>("Mesh Setup Items", sc);
            //
            _nodeSets = new CaeGlobals.OrderedDictionary<string, FeNodeSet>("Node Sets", sc);
            _elementSets = new CaeGlobals.OrderedDictionary<string, FeElementSet>("Element Sets", sc);
            //
            _surfaces = new CaeGlobals.OrderedDictionary<string, FeSurface>("Surfaces", sc);
            _referencePoints = new CaeGlobals.OrderedDictionary<string, FeReferencePoint>("Reference Points", sc);
            _coordinateSystems = new CaeGlobals.OrderedDictionary<string, CoordinateSystem>("Coordinate Systems", sc);
            //
            _parts = new CaeGlobals.OrderedDictionary<string, BasePart>("Base Parts", sc);
            ExtractParts(inpElementTypeSets, partNamePrefix, importOptions);
            //
            UpdateMaxNodeAndElementIds();
            //
            UpdateNodeIdElementIds();
            // Bounding box
            ComputeBoundingBox();
            //
            ComputeVolumeArea();
        }
        public FeMesh(FeMesh mesh, string[] partsToKeep)
        {
            StringComparer sc = StringComparer.OrdinalIgnoreCase;
            //
            _meshRepresentation = mesh._meshRepresentation;
            _meshSetupItems = new CaeGlobals.OrderedDictionary<string, MeshSetupItem>("Mesh Setup Items", sc);
            //
            _parts = new CaeGlobals.OrderedDictionary<string, BasePart>("Base Parts", sc);
            foreach (var partName in partsToKeep)
            {
                _parts.Add(partName, mesh.Parts[partName].DeepCopy());
            }
            //
            HashSet<int> nodeIds = new HashSet<int>();
            HashSet<int> elementIds = new HashSet<int>();
            foreach (var entry in _parts)
            {
                nodeIds.UnionWith(entry.Value.NodeLabels);
                elementIds.UnionWith(entry.Value.Labels);
            }
            //
            _nodes = new Dictionary<int, FeNode>();
            foreach (var nodeId in nodeIds)
            {
                _nodes.Add(nodeId, mesh.Nodes[nodeId].DeepCopy());
            }
            //
            _elements = new Dictionary<int, FeElement>();
            foreach (var elementId in elementIds)
            {
                _elements.Add(elementId, mesh.Elements[elementId].DeepCopy());
            }
            //
            _nodeSets = new CaeGlobals.OrderedDictionary<string, FeNodeSet>("Node Sets", sc);
            _elementSets = new CaeGlobals.OrderedDictionary<string, FeElementSet>("Element Sets", sc);
            _surfaces = new CaeGlobals.OrderedDictionary<string, FeSurface>("Surfaces", sc);
            _referencePoints = new CaeGlobals.OrderedDictionary<string, FeReferencePoint>("Reference Points", sc);
            _coordinateSystems = new CaeGlobals.OrderedDictionary<string, CoordinateSystem>("Coordinate Systems", sc);
            //
            _maxNodeId = mesh._maxNodeId;
            _maxElementId = mesh._maxElementId;
            //
            UpdateNodeIdElementIds();
            //
            ComputeBoundingBox();
        }
        public FeMesh(SerializationInfo info, StreamingContext context)
        {
            StringComparer sc = StringComparer.OrdinalIgnoreCase;
            CaeGlobals.OrderedDictionary<string, MeshingParameters> meshingParameters
                = new CaeGlobals.OrderedDictionary<string, MeshingParameters>("mp");
            CaeGlobals.OrderedDictionary<string, FeMeshRefinement> meshRefinements
                = new CaeGlobals.OrderedDictionary<string, FeMeshRefinement>("mr");
            //
            foreach (SerializationEntry entry in info)
            {
                switch (entry.Name)
                {
                    case "_meshRepresentation":
                        _meshRepresentation = (MeshRepresentation)entry.Value; break;
                    case "_meshingParameters":      // Compatibility for version v1.4.1
                        meshingParameters = (CaeGlobals.OrderedDictionary<string, MeshingParameters>)entry.Value; break;
                    case "_meshRefinements":        // Compatibility for version v1.4.1
                        meshRefinements = (CaeGlobals.OrderedDictionary<string, FeMeshRefinement>)entry.Value; break;
                    case "_meshSetupItems":
                        _meshSetupItems = (CaeGlobals.OrderedDictionary<string, MeshSetupItem>)entry.Value; break;
                    case "_parts":
                        if (entry.Value is Dictionary<string, BasePart> bpd)
                        {
                            // Compatibility for version v0.5.1
                            bpd.OnDeserialization(null);
                            _parts = new CaeGlobals.OrderedDictionary<string, BasePart>("", bpd, sc);
                        }
                        else if (entry.Value is CaeGlobals.OrderedDictionary<string, BasePart> bpod) _parts = bpod;
                        else if (entry.Value == null) _parts = null;
                        else throw new NotSupportedException();
                        break;
                    case "_nodeSets":
                        if (entry.Value is Dictionary<string, FeNodeSet> nsd)
                        {
                            // Compatibility for version v0.5.1
                            nsd.OnDeserialization(null);
                            _nodeSets = new CaeGlobals.OrderedDictionary<string, FeNodeSet>("", nsd, sc);
                        }
                        else if (entry.Value is CaeGlobals.OrderedDictionary<string, FeNodeSet> nsod) _nodeSets = nsod;
                        else if (entry.Value == null) _nodeSets = null;
                        else throw new NotSupportedException();
                        break;
                    case "_elementSets":
                        if (entry.Value is Dictionary<string, FeElementSet> esd)
                        {
                            // Compatibility for version v0.5.1
                            esd.OnDeserialization(null);
                            _elementSets = new CaeGlobals.OrderedDictionary<string, FeElementSet>("", esd, sc);
                        }
                        else if (entry.Value is CaeGlobals.OrderedDictionary<string, FeElementSet> esod) _elementSets = esod;
                        else if (entry.Value == null) _elementSets = null;
                        else throw new NotSupportedException();
                        break;
                    case "_surfaces":
                        if (entry.Value is Dictionary<string, FeSurface> sd)
                        {
                            // Compatibility for version v0.5.1
                            sd.OnDeserialization(null);
                            _surfaces = new CaeGlobals.OrderedDictionary<string, FeSurface>("", sd, sc);
                        }
                        else if (entry.Value is CaeGlobals.OrderedDictionary<string, FeSurface> sod) _surfaces = sod;
                        else if (entry.Value == null) _surfaces = null;
                        else throw new NotSupportedException();
                        break;
                    case "_referencePoints":
                        if (entry.Value is Dictionary<string, FeReferencePoint> rpd)
                        {
                            // Compatibility for version v0.5.1
                            rpd.OnDeserialization(null);
                            _referencePoints = new CaeGlobals.OrderedDictionary<string, FeReferencePoint>("", rpd, sc);
                        }
                        else if (entry.Value is CaeGlobals.OrderedDictionary<string, FeReferencePoint> rpod) _referencePoints = rpod;
                        else if (entry.Value == null) _referencePoints = null;
                        else throw new NotSupportedException();
                        break;
                    case "_coordinateSystems":
                        _coordinateSystems = (CaeGlobals.OrderedDictionary<string, CoordinateSystem>)entry.Value; break;
                    case "_maxNodeId":
                        _maxNodeId = (int)entry.Value; break;
                    case "_maxElementId":
                        _maxElementId = (int)entry.Value; break;
                    case "_boundingBox":
                        _boundingBox = (BoundingBox)entry.Value; break;
                    // Compatibility for version v0.9.0
                    case "_manifoldGeometry":
                        break;
                    default:
                        throw new NotSupportedException();
                }
            }
            // Compatibility for version v1.4.1
            if (_meshSetupItems == null) _meshSetupItems =
                    new CaeGlobals.OrderedDictionary<string, MeshSetupItem>("Mesh Setup Items", sc);
            meshingParameters.OnDeserialization(null);
            meshRefinements.OnDeserialization(null);
            foreach (var entry in meshingParameters) _meshSetupItems.Add(entry.Key, entry.Value);
            foreach (var entry in meshRefinements) _meshSetupItems.Add(entry.Key, entry.Value);
            // Compatibility for version v.2.1.0
            if (_coordinateSystems == null)
                _coordinateSystems = new CaeGlobals.OrderedDictionary<string, CoordinateSystem>("Coordinate Systems", sc);
            // Compatibility for version v.2.4.4
            _meshSetupItems.OnDeserialization(null);
            foreach (var entry in _meshSetupItems.ToArray())
            {
                if (entry.Value is FeMeshRefinement mr)
                {
                    _meshSetupItems[entry.Key] = new LocalMeshSize(mr);
                }
            }
        }


        // Static methods                                                                                                           
        public static void WriteToBinaryWriter(FeMesh mesh, BinaryWriter bw)
        {
            if (mesh == null)
            {
                bw.Write(0);   // 0 nodes
                bw.Write(0);   // 0 elements
                bw.Write(0);   // 0 parts
            }
            else
            {
                // Nodes
                Dictionary<int, FeNode> nodes = mesh.Nodes;
                if (nodes == null) bw.Write(0);
                else
                {
                    bw.Write(nodes.Count);
                    foreach (var entry in nodes)
                    {
                        bw.Write(entry.Key);
                        bw.Write(entry.Value.X);
                        bw.Write(entry.Value.Y);
                        bw.Write(entry.Value.Z);
                    }
                }
                // Elements
                Dictionary<int, FeElement> elements = mesh.Elements;
                if (elements == null) bw.Write(0);
                else
                {
                    bw.Write(elements.Count);
                    foreach (var entry in elements)
                    {
                        bw.Write(entry.Value.PartId);
                        bw.Write(entry.Key);
                        bw.Write(entry.Value.GetVtkCellType());

                        bw.Write(entry.Value.NodeIds.Length);
                        for (int i = 0; i < entry.Value.NodeIds.Length; i++)
                        {
                            bw.Write(entry.Value.NodeIds[i]);
                        }
                    }
                }
                // Parts
                CaeGlobals.OrderedDictionary<string, BasePart> parts = mesh._parts;
                if (parts == null) bw.Write(-1);
                else
                {
                    bw.Write(parts.Count);
                    foreach (var entry in parts)
                    {
                        bw.Write(entry.Key);
                        VisualizationData.WriteToBinaryStream(entry.Value.Visualization, bw);
                    }
                }
            }
        }
        public static void ReadFromBinaryReader(FeMesh mesh, BinaryReader br, int version)
        {
            // Nodes
            if (mesh.Nodes == null) mesh.Nodes = new Dictionary<int, FeNode>();
            else mesh.Nodes.Clear();
            //
            int numOfNodes = br.ReadInt32();
            int id;
            double x, y, z;
            for (int i = 0; i < numOfNodes; i++)
            {
                id = br.ReadInt32();
                x = br.ReadDouble();
                y = br.ReadDouble();
                z = br.ReadDouble();
                mesh.Nodes.Add(id, new FeNode(id, x, y, z));
            }
            // Elements
            if (mesh.Elements == null) mesh.Elements = new Dictionary<int, FeElement>();
            else mesh.Elements.Clear();
            //
            int partId;
            int[] nodeIds;
            vtkCellType cellType;
            int numOfElements = br.ReadInt32();
            for (int i = 0; i < numOfElements; i++)
            {
                partId = br.ReadInt32();
                id = br.ReadInt32();
                cellType = (vtkCellType)br.ReadInt32();

                numOfNodes = br.ReadInt32();
                nodeIds = new int[numOfNodes];
                for (int j = 0; j < numOfNodes; j++)
                {
                    nodeIds[j] = br.ReadInt32();
                }
                //
                switch (cellType)
                {
                    case vtkCellType.VTK_LINE:
                        mesh.Elements.Add(id, new LinearBeamElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUADRATIC_EDGE:
                        mesh.Elements.Add(id, new ParabolicBeamElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_TRIANGLE:
                        mesh.Elements.Add(id, new LinearTriangleElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUAD:
                        mesh.Elements.Add(id, new LinearQuadrilateralElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUADRATIC_TRIANGLE:
                        mesh.Elements.Add(id, new ParabolicTriangleElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUADRATIC_QUAD:
                        mesh.Elements.Add(id, new ParabolicQuadrilateralElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_TETRA:
                        mesh.Elements.Add(id, new LinearTetraElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_PYRAMID:
                        mesh.Elements.Add(id, new LinearPyramidElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_WEDGE:
                        mesh.Elements.Add(id, new LinearWedgeElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_HEXAHEDRON:
                        mesh.Elements.Add(id, new LinearHexaElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUADRATIC_TETRA:
                        mesh.Elements.Add(id, new ParabolicTetraElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUADRATIC_PYRAMID:
                        mesh.Elements.Add(id, new ParabolicPyramidElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUADRATIC_WEDGE:
                        mesh.Elements.Add(id, new ParabolicWedgeElement(id, nodeIds) { PartId = partId });
                        break;
                    case vtkCellType.VTK_QUADRATIC_HEXAHEDRON:
                        mesh.Elements.Add(id, new ParabolicHexaElement(id, nodeIds) { PartId = partId });
                        break;
                    default:
                        if (Debugger.IsAttached) Debugger.Break();
                        break;
                }
            }
            // Parts
            string partName;
            if (version >= 1_003_001 || version == -1)
            {
                VisualizationData visualization;
                int numOfParts = br.ReadInt32();
                //
                if (version >= 2_004_004 || version == -1)
                {
                    for (int i = 0; i < numOfParts; i++)
                    {
                        partName = br.ReadString();
                        VisualizationData.ReadFromBinaryStream(out visualization, br, version);
                        mesh._parts[partName].Visualization = visualization;
                    }
                }
                else
                {
                    foreach (var entry in mesh._parts)
                    {
                        VisualizationData.ReadFromBinaryStream(out visualization, br, version);
                        entry.Value.Visualization = visualization;
                    }
                }
            }
            //
            mesh.UpdateNodeIdElementIds();
        }


        // Methods                                                                                                                  
        public string[] CheckValidity(List<Tuple<NamedClass, string>> items,
                                      Func<MeshSetupItem, string> IsMeshSetupItemProperlyDefined)
        {
            // Tuple<NamedClass, string>   ...   Tuple<invalidItem, stepName>
            List<string> invalidItems = new List<string>();
            bool valid;
            // Mesh setup items
            int partId;
            foreach (var entry in _meshSetupItems)
            {
                if (entry.Value is MeshingParameters || entry.Value is ShellMmg)
                {
                    MeshSetupItem parameters = entry.Value;
                    valid = parameters.Valid;              // this is set to invalid after deleting a part
                    if (!valid) parameters.Valid = true;   // set this to true to detect a change in validity
                    //
                    string[] partNames = GetPartNamesFromPartOrGeometryIds(parameters.CreationIds);
                    if (partNames == null || partNames.Length == 0) valid &= false;
                    else
                    {
                        foreach (var partName in partNames)
                        {
                            if (!_parts.ContainsKey(partName))
                            {
                                valid &= false;
                                break;
                            }
                        }
                    }
                    //
                    SetItemValidity(parameters, valid, items);
                    if (!valid && parameters.Active)
                    {
                        string type = parameters is ShellMmg ? "Shell Mmg: " : "Meshing parameters: ";
                        invalidItems.Add(type + parameters.Name);
                    }
                }
                else if (entry.Value is LocalMeshSize lms)
                {
                    valid = lms.Valid;              // this is set to invalid after deleting a part
                    if (!valid) lms.Valid = true;   // set this to true to detect a change in validity
                    if (lms.CreationIds.Length == 0) valid &= false;
                    else
                    {
                        // The selection is limited to one part
                        partId = GetPartIdFromGeometryId(lms.CreationIds[0]);
                        if (GetPartFromId(partId) == null) valid &= false;
                    }
                    //
                    SetItemValidity(lms, valid, items);
                    if (!valid && lms.Active) invalidItems.Add("Local mesh size: " + lms.Name);
                }
                else if (entry.Value is ShellGmsh sg)
                {
                    valid = sg.Valid;              // this is set to invalid after deleting a part
                    if (!valid) sg.Valid = true;   // set this to true to detect a change in validity
                    //
                    string[] partNames = GetPartNamesFromPartOrGeometryIds(sg.CreationIds);
                    if (partNames == null || partNames.Length == 0) valid &= false;
                    else
                    {
                        foreach (var partName in partNames)
                        {
                            if (!_parts.ContainsKey(partName))
                            {
                                valid &= false;
                                break;
                            }
                        }
                    }
                    //
                    SetItemValidity(sg, valid, items);
                    if (!valid && sg.Active) invalidItems.Add("Shell gmsh: " + sg.Name);
                }
                else if (entry.Value is ShellQuadWild sqw)
                {
                    valid = sqw.Valid;             // this is set to invalid after deleting a part
                    if (!valid) sqw.Valid = true;  // set this to true to detect a change in validity
                    //
                    string[] partNames = GetPartNamesFromPartOrGeometryIds(sqw.CreationIds);
                    if (partNames == null || partNames.Length == 0) valid &= false;
                    else
                    {
                        foreach (var partName in partNames)
                        {
                            if (!_parts.ContainsKey(partName))
                            {
                                valid &= false;
                                break;
                            }
                        }
                    }
                    //
                    SetItemValidity(sqw, valid, items);
                    if (!valid && sqw.Active) invalidItems.Add("Shell QuadWild: " + sqw.Name);
                }
                else if (entry.Value is ThickenShellMesh tsm)
                {
                    valid = tsm.Valid;              // this is set to invalid after deleting a part
                    if (!valid) tsm.Valid = true;   // set this to true to detect a change in validity
                    //
                    string[] partNames = GetPartNamesFromPartOrGeometryIds(tsm.CreationIds);
                    if (partNames == null || partNames.Length == 0) valid &= false;
                    else
                    {
                        foreach (var partName in partNames)
                        {
                            if (!_parts.ContainsKey(partName))
                            {
                                valid &= false;
                                break;
                            }
                        }
                    }
                    //
                    SetItemValidity(tsm, valid, items);
                    if (!valid && tsm.Active) invalidItems.Add("Thicken shell mesh: " + tsm.Name);
                }
                else if (entry.Value is NetgenMesh nm)
                {
                    valid = nm.Valid;              // this is set to invalid after deleting a part
                    if (!valid) nm.Valid = true;   // set this to true to detect a change in validity
                    //
                    string[] partNames = GetPartNamesFromPartOrGeometryIds(nm.CreationIds);
                    if (partNames == null || partNames.Length == 0) valid &= false;
                    else
                    {
                        foreach (var partName in partNames)
                        {
                            if (!_parts.ContainsKey(partName))
                            {
                                valid &= false;
                                break;
                            }
                        }
                    }
                    //
                    SetItemValidity(nm, valid, items);
                    if (!valid && nm.Active) invalidItems.Add("Netgen mesh: " + nm.Name);
                }
                else if (entry.Value is TetrahedralGmsh tg)
                {
                    valid = tg.Valid;              // this is set to invalid after deleting a part
                    if (!valid) tg.Valid = true;   // set this to true to detect a change in validity
                    //
                    string[] partNames = GetPartNamesFromPartOrGeometryIds(tg.CreationIds);
                    if (partNames == null || partNames.Length == 0) valid &= false;
                    else
                    {
                        foreach (var partName in partNames)
                        {
                            if (!_parts.ContainsKey(partName))
                            {
                                valid &= false;
                                break;
                            }
                        }
                    }
                    //
                    SetItemValidity(tg, valid, items);
                    if (!valid && tg.Active) invalidItems.Add("Tetrahedron gmsh: " + tg.Name);
                }
                else if (entry.Value is TransfiniteMesh tm)
                {
                    valid = tm.Valid;              // this is set to invalid after deleting a part
                    if (!valid) tm.Valid = true;   // set this to true to detect a change in validity
                    //
                    string[] partNames = GetPartNamesFromPartOrGeometryIds(tm.CreationIds);
                    if (partNames == null || partNames.Length == 0) valid &= false;
                    else
                    {
                        foreach (var partName in partNames)
                        {
                            if (!_parts.ContainsKey(partName))
                            {
                                valid &= false;
                                break;
                            }
                        }
                    }
                    //
                    SetItemValidity(tm, valid, items);
                    if (!valid && tm.Active) invalidItems.Add("Transfinite mesh: " + tm.Name);
                }
                else if (entry.Value is SweepMesh sm)
                {
                    valid = sm.Valid;              // this is set to invalid after deleting a part
                    if (!valid) sm.Valid = true;   // set this to true to detect a change in validity
                    if (sm.CreationIds.Length == 0) valid &= false;
                    else
                    {
                        // The selection is limited to one part
                        partId = GetPartIdFromGeometryId(sm.CreationIds[0]);
                        if (GetPartFromId(partId) == null) valid &= false;
                    }
                    //
                    SetItemValidity(sm, valid, items);
                    if (!valid && sm.Active) invalidItems.Add("Sweep mesh: " + sm.Name);
                }
                else throw new NotSupportedException("MeshSetupItemTypeException");
                //
                if (IsMeshSetupItemProperlyDefined != null)
                {
                    string error = IsMeshSetupItemProperlyDefined(entry.Value);
                    if (error != null)
                    {
                        entry.Value.Valid = false;
                        invalidItems.Add("Mesh setup item: " + entry.Key);
                    }
                }
            }
            // Node set
            FeNodeSet nodeSet;
            foreach (var entry in _nodeSets)
            {
                nodeSet = entry.Value;
                if (!nodeSet.Valid)
                {
                    items.Add(new Tuple<NamedClass, string>(nodeSet, null));
                    invalidItems.Add("Node set: " + nodeSet.Name);
                }
            }
            // Element set
            FeElementSet elementSet;
            foreach (var entry in _elementSets)
            {
                elementSet = entry.Value;
                // Element set from parts
                //if (elementSet.CreatedFromParts)
                //{
                //    elementSet.Valid = elementSet.Labels.Length != 0 &&
                //                       GetPartNamesFromPartIds(elementSet.Labels).Length == elementSet.Labels.Length;
                //}
                //
                if (!elementSet.Valid)
                {
                    items.Add(new Tuple<NamedClass, string>(elementSet, null));
                    invalidItems.Add("Element set: " + elementSet.Name);
                }
            }
            // Surfaces
            FeSurface surface = null;
            foreach (var entry in _surfaces)
            {
                surface = entry.Value;
                //
                valid = surface.Valid;              // this is set to invalid after deleting a part
                if (!valid) surface.Valid = true;   // set this to true to detect a change in validity
                // Type node and created from selection - surface creates a node set with name: surface.NodeSetName
                valid &= !(surface.Type == FeSurfaceType.Node && surface.CreatedFrom == FeSurfaceCreatedFrom.Selection
                          && !_nodeSets.ContainsValidKey(surface.NodeSetName));
                // From node set
                valid &= !(surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet &&
                         !_nodeSets.ContainsValidKey(surface.CreatedFromNodeSetName));
                // Has element faces
                if (surface.ElementFaces != null)
                {
                    foreach (var faceEntry in surface.ElementFaces) valid &= _elementSets.ContainsValidKey(faceEntry.Value);
                }
                valid &= !(surface.Type == FeSurfaceType.Element && surface.Area <= 0);
                SetItemValidity(surface, valid, items);
                if (!valid && surface.Active) invalidItems.Add("Surface: " + surface.Name);
            }
            // Reference points
            FeReferencePoint referencePoint;
            bool validFromSelection;
            bool validFromCoordinates;
            bool validFromBB;
            bool validFromCG;
            foreach (var entry in _referencePoints)
            {
                referencePoint = entry.Value;
                validFromSelection = IsReferencePointCreatedFromSelection(referencePoint) &&
                                     GetReferencePointCoorFromCreationIds(referencePoint) != null;
                validFromCoordinates = referencePoint.CreatedFrom == FeReferencePointCreatedFrom.Coordinates;
                validFromBB = (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.BoundingBoxCenter &&
                               (_nodeSets.ContainsValidKey(referencePoint.RegionName) ||
                               _surfaces.ContainsValidKey(referencePoint.RegionName)));
                validFromCG = (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.CenterOfGravity &&
                               (_nodeSets.ContainsValidKey(referencePoint.RegionName) ||
                               _surfaces.ContainsValidKey(referencePoint.RegionName)));
                valid = validFromSelection || validFromCoordinates || validFromBB || validFromCG;
                // Check equations
                valid &= referencePoint.TryCheckEquations();
                //
                SetItemValidity(referencePoint, valid, items);
                if (!valid && referencePoint.Active) invalidItems.Add("Reference point: " + referencePoint.Name);
            }
            // Coordinate systems
            CoordinateSystem coordinateSystem;
            foreach (var entry in _coordinateSystems)
            {
                coordinateSystem = entry.Value;
                valid = coordinateSystem.IsProperlyDefined(out _);
                //
                SetItemValidity(coordinateSystem, valid, items);
                if (!valid && coordinateSystem.Active) invalidItems.Add("Coordinate system: " + coordinateSystem.Name);
            }
            //
            return invalidItems.ToArray();
        }
        // A whole part mesher records either the parts the dialog picked or the geometry those parts
        // cover, and both are offered. Resolving only the part form leaves an item created from the
        // geometry form invalid, and an invalid item is silently skipped at mesh time
        private string[] GetPartNamesFromPartOrGeometryIds(int[] creationIds)
        {
            string[] partNames = GetPartNamesFromPartIds(creationIds);
            if (partNames == null || partNames.Length == 0) partNames = GetPartNamesFromGeometryIds(creationIds);
            return partNames;
        }
        private void SetItemValidity(NamedClass item, bool validity, List<Tuple<NamedClass, string>> items)
        {
            // only changed items are added for the update
            if (item.Valid != validity)
            {
                item.Valid = validity;
                items.Add(new Tuple<NamedClass, string>(item, null));
            }
        }
        public string[] GetAllMeshEntityNames()
        {
            List<string> names = new List<string>();
            names.AddRange(_parts.Keys);
            names.AddRange(_nodeSets.Keys);
            names.AddRange(_elementSets.Keys);
            names.AddRange(_surfaces.Keys);
            names.AddRange(_referencePoints.Keys);
            return names.ToArray();
        }

        // Compare 
        public Dictionary<string, PartMappingEnum> GetPartMappings(FeMesh mesh)
        {
            Dictionary<string, PartMappingEnum> partMappings = new Dictionary<string, PartMappingEnum>();
            foreach (var entry in mesh.Parts) partMappings.Add(entry.Key, GetPartMapping(mesh, entry.Value));
            return partMappings;
        }
        private PartMappingEnum GetPartMapping(FeMesh mesh, BasePart part)
        {
            FeElement element;
            FeElement partElement;
            PartMappingEnum partMapping = PartMappingEnum.Copy;
            //
            foreach (var elementId in part.Labels)
            {
                if (!_elements.TryGetValue(elementId, out element)) return PartMappingEnum.None;
                //
                partElement = mesh.Elements[elementId];
                if (AreElementNodeIdsEqual(partElement, element)) continue;
                if (!IsSameElementInPlace(mesh, partElement, element)) return PartMappingEnum.None;
                partMapping = PartMappingEnum.Rebuild;
            }
            return partMapping;
        }
        private bool IsSameElementInPlace(FeMesh mesh, FeElement element, FeElement resultElement)
        {
            bool expandedToSolid = !(element is FeElement3D) && resultElement is FeElement3D;
            if ((element is FeElement3D) != (resultElement is FeElement3D) && !expandedToSolid) return false;
            //
            double[] center;
            if (!TryGetElementCenter(mesh.Nodes, element, out center)) return false;
            double[] resultCenter;
            if (!TryGetElementCenter(_nodes, resultElement, out resultCenter)) return false;
            //
            BoundingBox boundingBox = new BoundingBox();
            foreach (var nodeId in resultElement.NodeIds) boundingBox.IncludeNode(_nodes[nodeId]);
            double tolerance = 0.05 * boundingBox.GetDiagonal();
            // A shell, a beam or a 2D element expanded to a solid keeps its own centre inside the solid, offset or not
            if (expandedToSolid) return boundingBox.MaxOutsideAxialDistance(center) <= tolerance;
            double dx = center[0] - resultCenter[0];
            double dy = center[1] - resultCenter[1];
            double dz = center[2] - resultCenter[2];
            return Math.Sqrt(dx * dx + dy * dy + dz * dz) <= tolerance;
        }
        private static bool TryGetElementCenter(Dictionary<int, FeNode> nodes, FeElement element, out double[] center)
        {
            FeNode node;
            center = new double[3];
            foreach (var nodeId in element.NodeIds)
            {
                if (!nodes.TryGetValue(nodeId, out node))
                {
                    center = null;
                    return false;
                }
                center[0] += node.X;
                center[1] += node.Y;
                center[2] += node.Z;
            }
            for (int i = 0; i < 3; i++) center[i] /= element.NodeIds.Length;
            return true;
        }
        private bool AreElementNodeIdsEqual(FeElement element1, FeElement element2)
        {
            int[] nodeIds1 = element1.NodeIds;
            int[] nodeIds2 = element2.NodeIds;
            //
            if (nodeIds1.Length == nodeIds2.Length)
            {
                int i;
                for (i = 0; i < nodeIds1.Length; i++) if (nodeIds1[i] != nodeIds2[i]) break;
                if (i == nodeIds1.Length) return true;
            }
            // A pyramid collapsed to a wedge or a hexahedron repeats a node id but keeps the same set of node ids
            return new HashSet<int>(nodeIds1).SetEquals(nodeIds2);
        }
        public bool AreNodeCoordinatesEqual(FeMesh mesh, IEnumerable<int> nodeIds)
        {
            BoundingBox boundingBox = _boundingBox != null ? _boundingBox : mesh.BoundingBox;
            double epsilon = boundingBox != null ? boundingBox.GetDiagonal() / 1E4 : 1E-4;
            if (epsilon < 1E-4) epsilon = 1E-4;
            //
            FeNode node1;
            FeNode node2;
            foreach (var nodeId in nodeIds)
            {
                if (!_nodes.TryGetValue(nodeId, out node1)) return false;
                if (!mesh.Nodes.TryGetValue(nodeId, out node2)) return false;
                if (!node1.IsEqual(node2, epsilon)) return false;
            }
            return true;
        }
        public override int GetHashCode()
        {
            int hash = 0;
            if (_nodes != null)
            {
                foreach (var entry in _nodes)
                {
                    hash ^= entry.Value.X.GetHashCode() ^ entry.Value.Y.GetHashCode() << 2 ^ entry.Value.Z.GetHashCode() >> 2;
                }
            }
            return hash;
        }
        // Max ids
        public void UpdateMaxNodeAndElementIds()
        {
            // determine max node id
            _maxNodeId = 0;
            foreach (var entry in _nodes)
            {
                if (entry.Value.Id > _maxNodeId) _maxNodeId = entry.Value.Id;
            }

            // determine max element id
            _maxElementId = 0;
            foreach (var entry in _elements)
            {
                if (entry.Value.Id > _maxElementId) _maxElementId = entry.Value.Id;
            }
        }
        // Reference point node ids
        public HashSet<int> GetReferencePointNodeIds()
        {
            return GetReferencePointNodeIds(null);
        }
        private HashSet<int> GetReferencePointNodeIds(string excludedReferencePointName)
        {
            HashSet<int> nodeIds = new HashSet<int>();
            if (_referencePoints == null) return nodeIds;
            //
            foreach (var entry in _referencePoints)
            {
                if (excludedReferencePointName != null &&
                    string.Equals(entry.Key, excludedReferencePointName, StringComparison.OrdinalIgnoreCase)) continue;
                //
                if (entry.Value.RefNodeId > 0) nodeIds.Add(entry.Value.RefNodeId);
                if (entry.Value.RotNodeId > 0) nodeIds.Add(entry.Value.RotNodeId);
            }
            return nodeIds;
        }
        public int GetMaxNodeIdWithReferencePoints()
        {
            int maxNodeId = _maxNodeId;
            foreach (int nodeId in GetReferencePointNodeIds())
            {
                if (nodeId > maxNodeId) maxNodeId = nodeId;
            }
            return maxNodeId;
        }
        public void SetFreeReferencePointNodeIds(FeReferencePoint referencePoint)
        {
            int maxNodeId = GetMaxNodeIdWithReferencePoints();
            referencePoint.RefNodeId = maxNodeId + 1;
            referencePoint.RotNodeId = maxNodeId + 2;
        }
        public bool IsReferencePointNodeIdUsedByMesh(FeReferencePoint referencePoint)
        {
            return _nodes.ContainsKey(referencePoint.RefNodeId) || _nodes.ContainsKey(referencePoint.RotNodeId);
        }
        public void CheckReferencePointNodeIds(FeReferencePoint referencePoint, string referencePointToReplaceName)
        {
            string name = referencePoint.Name;
            if (referencePoint.RefNodeId <= 0 || referencePoint.RotNodeId <= 0)
                throw new CaeException("The node ids of the reference point '" + name + "' must be positive.");
            if (referencePoint.RefNodeId == referencePoint.RotNodeId)
                throw new CaeException("The reference node id and the rotation node id of the reference point '" + name +
                                       "' must differ.");
            //
            HashSet<int> otherReferencePointNodeIds = GetReferencePointNodeIds(referencePointToReplaceName);
            foreach (int nodeId in new int[] { referencePoint.RefNodeId, referencePoint.RotNodeId })
            {
                if (_nodes.ContainsKey(nodeId))
                    throw new CaeException("The node id " + nodeId + " of the reference point '" + name +
                                           "' is used by a mesh node.");
                if (otherReferencePointNodeIds.Contains(nodeId))
                    throw new CaeException("The node id " + nodeId + " of the reference point '" + name +
                                           "' is used by another reference point.");
            }
        }
        // NodeId-ElementIds
        public void UpdateNodeIdElementIds()
        {
            HashSet<int> elementIds;
            _nodeIdElementIds = new Dictionary<int, HashSet<int>>();
            foreach (var entry in _elements)
            {
                foreach (var nodeId in entry.Value.NodeIds)
                {
                    if (_nodeIdElementIds.TryGetValue(nodeId, out elementIds)) elementIds.Add(entry.Value.Id);
                    else _nodeIdElementIds.Add(nodeId, new HashSet<int>() { entry.Value.Id });
                }
            }
        }
        public void FixShellPartOrientation(FeMesh geometryMesh, BasePart geometryPart)
        {
            if (geometryMesh == null || geometryPart == null) return;
            //
            List<BasePart> geometryParts = new List<BasePart>();
            if (geometryPart is CompoundGeometryPart compoundPart)
            {
                BasePart subPart;
                foreach (string subPartName in compoundPart.SubPartNames)
                {
                    if (geometryMesh.Parts.TryGetValue(subPartName, out subPart) && subPart.PartType == PartType.Shell)
                        geometryParts.Add(subPart);
                }
            }
            else if (geometryPart.PartType == PartType.Shell) geometryParts.Add(geometryPart);
            //
            List<BasePart> shellParts = new List<BasePart>();
            foreach (var entry in _parts)
            {
                if (entry.Value.PartType == PartType.Shell) shellParts.Add(entry.Value);
            }
            if (geometryParts.Count != shellParts.Count) return;
            //
            if (geometryMesh._nodeIdElementIds == null) geometryMesh.UpdateNodeIdElementIds();
            //
            for (int i = 0; i < shellParts.Count; i++)
            {
                if (IsShellPartReversed(shellParts[i], geometryMesh, geometryParts[i]))
                {
                    foreach (int elementId in shellParts[i].Labels)
                    {
                        if (_elements[elementId] is FeElement2D element) element.Mirror();
                    }
                    shellParts[i].Visualization.MirrorCells();
                }
            }
        }
        private bool IsShellPartReversed(BasePart shellPart, FeMesh geometryMesh, BasePart geometryPart)
        {
            int[] geometryVertexNodeIds = geometryPart.Visualization.VertexNodeIds;
            int[] shellVertexNodeIds = shellPart.Visualization.VertexNodeIds;
            if (geometryVertexNodeIds == null || geometryVertexNodeIds.Length == 0 ||
                shellVertexNodeIds == null || shellVertexNodeIds.Length == 0) return false;
            //
            double modelSize = shellPart.BoundingBox.GetDiagonal();
            if (modelSize <= 0) modelSize = 1;
            int orientation = 0;
            //
            foreach (int geometryVertexNodeId in geometryVertexNodeIds)
            {
                int shellVertexNodeId = GetNodeIdAtGeometryVertex(geometryMesh.Nodes[geometryVertexNodeId].Coor,
                                                                  shellVertexNodeIds, modelSize);
                if (shellVertexNodeId != -1)
                {
                    FeElement2D geometryElement = geometryMesh.GetShellElementAtNode(geometryVertexNodeId,
                                                                                     geometryPart.PartId);
                    FeElement2D shellElement = GetShellElementAtNode(shellVertexNodeId, shellPart.PartId);
                    if (geometryElement != null && shellElement != null)
                    {
                        geometryMesh.GetElementFaceCenterAndNormal(geometryElement, FeFaceName.S2, out _,
                                                                   out double[] geometryNormal, out _);
                        GetElementFaceCenterAndNormal(shellElement, FeFaceName.S2, out _,
                                                      out double[] shellNormal, out _);
                        if (geometryNormal == null || shellNormal == null) continue;
                        //
                        double dot = Vec3D.DotProduct(new Vec3D(geometryNormal), new Vec3D(shellNormal));
                        if (dot > 1E-6) orientation++;
                        else if (dot < -1E-6) orientation--;
                    }
                }
            }
            //
            return orientation < 0;
        }
        private FeElement2D GetShellElementAtNode(int nodeId, int partId)
        {
            if (_nodeIdElementIds.TryGetValue(nodeId, out HashSet<int> elementIds))
            {
                foreach (int elementId in elementIds)
                {
                    if (_elements.TryGetValue(elementId, out FeElement element) &&
                        element.PartId == partId && element is FeElement2D shellElement) return shellElement;
                }
            }
            return null;
        }
        private int GetNodeIdAtGeometryVertex(double[] coor, int[] shellVertexNodeIds, double modelSize)
        {
            int closestNodeId = -1;
            double minDistance2 = double.MaxValue;
            Vec3D geometryVertex = new Vec3D(coor);
            //
            foreach (int nodeId in shellVertexNodeIds)
            {
                Vec3D delta = new Vec3D(_nodes[nodeId].Coor) - geometryVertex;
                if (delta.Len2 < minDistance2)
                {
                    minDistance2 = delta.Len2;
                    closestNodeId = nodeId;
                }
            }
            //
            double tolerance = Math.Max(modelSize * 1E-6, 1E-12);
            if (minDistance2 <= tolerance * tolerance) return closestNodeId;
            else return -1;
        }
        // Bounding box
        private void ComputeBoundingBox()
        {
            if (_boundingBox == null) _boundingBox = new BoundingBox();
            _boundingBox.Reset();
            //
            if (_nodes != null && _nodes.Count > 0)
            {
                FeNode node;
                foreach (var entry in _parts)
                {
                    entry.Value.BoundingBox.Reset();
                    for (int i = 0; i < entry.Value.NodeLabels.Length; i++)
                    {
                        node = _nodes[entry.Value.NodeLabels[i]];
                        entry.Value.BoundingBox.IncludeNode(node);
                    }
                }
                ComputeBoundingBoxFromParts();
            }
        }
        /// <summary>
        /// The box of the mesh and of every compound part gathered from the boxes the parts have. A part keeps its
        /// own box, which for a CAD part is the one the CAD geometry gave it, not the one around its nodes.
        /// </summary>
        private void ComputeBoundingBoxFromParts()
        {
            if (_boundingBox == null) _boundingBox = new BoundingBox();
            _boundingBox.Reset();
            //
            if (_nodes != null && _nodes.Count > 0)
            {
                foreach (var entry in _parts)
                {
                    if (!(entry.Value is CompoundGeometryPart)) _boundingBox.IncludeBox(entry.Value.BoundingBox);
                }
                // Compound parts
                foreach (var entry in _parts)
                {
                    if (entry.Value is CompoundGeometryPart cgp)
                    {
                        cgp.BoundingBox.Reset();
                        foreach (var partName in cgp.SubPartNames)
                        {
                            cgp.BoundingBox.IncludeBox(_parts[partName].BoundingBox);
                        }
                    }
                }
            }
        }
        public double GetBoundingBoxVolumeAsCubeSide()
        {
            return Math.Pow((_boundingBox.MaxX - _boundingBox.MinX) *
                            (_boundingBox.MaxY - _boundingBox.MinY) *
                            (_boundingBox.MaxZ - _boundingBox.MinZ), 1.0 / 3.0);


        }
        public double GetBoundingBoxAreaAsSquareSide()
        {
            return Math.Pow((_boundingBox.MaxX - _boundingBox.MinX) *
                            (_boundingBox.MaxY - _boundingBox.MinY),
                            1.0 / 2.0);
        }
        public BoundingBox GetBoundingBoxForNodeIds(int[] nodeIds)
        {
            BoundingBox boundingBox = new BoundingBox();
            _boundingBox.Reset();
            //
            if (_nodes != null && _nodes.Count > 0)
            {
                if (nodeIds != null && nodeIds.Length > 0)
                {
                    FeNode node;
                    node = _nodes[nodeIds[0]];
                    boundingBox.IncludeFirstCoor(node.Coor);
                    //
                    for (int i = 1; i < nodeIds.Length; i++)
                    {
                        node = _nodes[nodeIds[i]];
                        boundingBox.IncludeCoorFast(node.Coor);
                    }
                }
            }
            //
            return boundingBox;
        }

        // Convert to parabolic
        public static void LinearToParabolic(ref Dictionary<int, FeNode> nodes, ref Dictionary<int, FeElement> elements,
                                             int firstNodeId = -1, Dictionary<(int, int), FeNode> midNodes = null)
        {
            if (midNodes == null) midNodes = new Dictionary<(int, int), FeNode>();
            //
            Dictionary<int, FeElement> elementsOut = new Dictionary<int, FeElement>();
            //
            int maxNodeId = int.MinValue;
            foreach (var entry in nodes) if (entry.Key > maxNodeId) maxNodeId = entry.Key;
            maxNodeId = Math.Max(maxNodeId, firstNodeId);
            //
            int[] nodeIds;
            FeNode[] elNodes;
            FeElement linElement;
            FeElement parElement;
            foreach (var entry in elements)
            {
                linElement = entry.Value;
                if (linElement is LinearBeamElement)
                {
                    elNodes = new FeNode[3];
                    elNodes[0] = nodes[linElement.NodeIds[0]];
                    elNodes[1] = nodes[linElement.NodeIds[1]];
                    elNodes[2] = GetOrCreateMidNode(elNodes[0], elNodes[1], ref midNodes, ref maxNodeId);
                    //
                    nodeIds = new int[] { elNodes[0].Id, elNodes[1].Id, elNodes[2].Id };
                    parElement = new ParabolicBeamElement(entry.Key, nodeIds);
                }
                else if (linElement is LinearTriangleElement)
                {
                    elNodes = new FeNode[6];
                    elNodes[0] = nodes[linElement.NodeIds[0]];
                    elNodes[1] = nodes[linElement.NodeIds[1]];
                    elNodes[2] = nodes[linElement.NodeIds[2]];
                    elNodes[3] = GetOrCreateMidNode(elNodes[0], elNodes[1], ref midNodes, ref maxNodeId);
                    elNodes[4] = GetOrCreateMidNode(elNodes[1], elNodes[2], ref midNodes, ref maxNodeId);
                    elNodes[5] = GetOrCreateMidNode(elNodes[2], elNodes[0], ref midNodes, ref maxNodeId);
                    //
                    nodeIds = new int[] { elNodes[0].Id, elNodes[1].Id, elNodes[2].Id,
                                          elNodes[3].Id, elNodes[4].Id, elNodes[5].Id };
                    parElement = new ParabolicTriangleElement(entry.Key, nodeIds);
                }
                else if (linElement is LinearQuadrilateralElement)
                {
                    elNodes = new FeNode[8];
                    elNodes[0] = nodes[linElement.NodeIds[0]];
                    elNodes[1] = nodes[linElement.NodeIds[1]];
                    elNodes[2] = nodes[linElement.NodeIds[2]];
                    elNodes[3] = nodes[linElement.NodeIds[3]];
                    elNodes[4] = GetOrCreateMidNode(elNodes[0], elNodes[1], ref midNodes, ref maxNodeId);
                    elNodes[5] = GetOrCreateMidNode(elNodes[1], elNodes[2], ref midNodes, ref maxNodeId);
                    elNodes[6] = GetOrCreateMidNode(elNodes[2], elNodes[3], ref midNodes, ref maxNodeId);
                    elNodes[7] = GetOrCreateMidNode(elNodes[3], elNodes[0], ref midNodes, ref maxNodeId);
                    //
                    nodeIds = new int[] { elNodes[0].Id, elNodes[1].Id, elNodes[2].Id, elNodes[3].Id,
                                          elNodes[4].Id, elNodes[5].Id, elNodes[6].Id, elNodes[7].Id };
                    parElement = new ParabolicQuadrilateralElement(entry.Key, nodeIds);
                }
                else if (linElement is LinearTetraElement linTetEl)
                {
                    elNodes = new FeNode[10];
                    elNodes[0] = nodes[linElement.NodeIds[0]];
                    elNodes[1] = nodes[linElement.NodeIds[1]];
                    elNodes[2] = nodes[linElement.NodeIds[2]];
                    elNodes[3] = nodes[linElement.NodeIds[3]];
                    elNodes[4] = GetOrCreateMidNode(elNodes[0], elNodes[1], ref midNodes, ref maxNodeId);
                    elNodes[5] = GetOrCreateMidNode(elNodes[1], elNodes[2], ref midNodes, ref maxNodeId);
                    elNodes[6] = GetOrCreateMidNode(elNodes[2], elNodes[0], ref midNodes, ref maxNodeId);
                    elNodes[7] = GetOrCreateMidNode(elNodes[0], elNodes[3], ref midNodes, ref maxNodeId);
                    elNodes[8] = GetOrCreateMidNode(elNodes[1], elNodes[3], ref midNodes, ref maxNodeId);
                    elNodes[9] = GetOrCreateMidNode(elNodes[2], elNodes[3], ref midNodes, ref maxNodeId);
                    //
                    nodeIds = new int[] { elNodes[0].Id, elNodes[1].Id, elNodes[2].Id, elNodes[3].Id,
                                          elNodes[4].Id, elNodes[5].Id, elNodes[6].Id,
                                          elNodes[7].Id, elNodes[8].Id, elNodes[9].Id };
                    parElement = new ParabolicTetraElement(entry.Key, nodeIds);
                }
                else throw new NotSupportedException();
                //
                parElement.PartId = linElement.PartId;
                elementsOut.Add(parElement.Id, parElement);
            }
            // Add nodes
            Dictionary<int, FeNode> nodesOut = new Dictionary<int, FeNode>(nodes);
            foreach (var entry in midNodes) nodesOut.Add(entry.Value.Id, entry.Value);
            //
            nodes = nodesOut;
            elements = elementsOut;
        }
        private static FeNode GetOrCreateMidNode(FeNode n1, FeNode n2, ref Dictionary<(int, int), FeNode> midNodes, ref int maxNodeId)
        {
            (int, int) key;
            if (n1.Id < n2.Id) key = (n1.Id, n2.Id);
            else key = (n2.Id, n1.Id);
            //
            FeNode newNode;
            if (!midNodes.TryGetValue(key, out newNode))
            {
                maxNodeId++;
                newNode = new FeNode(maxNodeId, GetMidNodeCoor(n1, n2));
                midNodes.Add(key, newNode);
            }
            return newNode;
        }
        public static double[] GetMidNodeCoor(FeNode n1, FeNode n2)
        {
            double[] coor = new double[3];
            coor[0] = 0.5 * (n1.X + n2.X);
            coor[1] = 0.5 * (n1.Y + n2.Y);
            coor[2] = 0.5 * (n1.Z + n2.Z);
            return coor;
        }
        // Element order
        private const double MaxMidNodeProjectionToEdgeLength = 0.5;
        private static readonly int[][] _beamEdgeMidNodeIndices = new int[][] { new[] { 0, 1, 2 } };
        private static readonly int[][] _triangleEdgeMidNodeIndices = new int[][]
        {
            new[] { 0, 1, 3 }, new[] { 1, 2, 4 }, new[] { 2, 0, 5 }
        };
        private static readonly int[][] _quadrilateralEdgeMidNodeIndices = new int[][]
        {
            new[] { 0, 1, 4 }, new[] { 1, 2, 5 }, new[] { 2, 3, 6 }, new[] { 3, 0, 7 }
        };
        private static readonly int[][] _tetraEdgeMidNodeIndices = new int[][]
        {
            new[] { 0, 1, 4 }, new[] { 1, 2, 5 }, new[] { 2, 0, 6 }, new[] { 0, 3, 7 }, new[] { 1, 3, 8 }, new[] { 2, 3, 9 }
        };
        private static readonly int[][] _pyramidEdgeMidNodeIndices = new int[][]
        {
            new[] { 0, 1, 5 }, new[] { 1, 2, 6 }, new[] { 2, 3, 7 }, new[] { 3, 0, 8 },
            new[] { 0, 4, 9 }, new[] { 1, 4, 10 }, new[] { 2, 4, 11 }, new[] { 3, 4, 12 }
        };
        private static readonly int[][] _wedgeEdgeMidNodeIndices = new int[][]
        {
            new[] { 0, 1, 6 }, new[] { 1, 2, 7 }, new[] { 2, 0, 8 }, new[] { 3, 4, 9 }, new[] { 4, 5, 10 },
            new[] { 5, 3, 11 }, new[] { 0, 3, 12 }, new[] { 1, 4, 13 }, new[] { 2, 5, 14 }
        };
        private static readonly int[][] _hexaEdgeMidNodeIndices = new int[][]
        {
            new[] { 0, 1, 8 }, new[] { 1, 2, 9 }, new[] { 2, 3, 10 }, new[] { 3, 0, 11 }, new[] { 4, 5, 12 },
            new[] { 5, 6, 13 }, new[] { 6, 7, 14 }, new[] { 7, 4, 15 }, new[] { 0, 4, 16 }, new[] { 1, 5, 17 },
            new[] { 2, 6, 18 }, new[] { 3, 7, 19 }
        };
        private static int[][] GetEdgeMidNodeIndices(FeElement element)
        {
            if (element is LinearBeamElement || element is ParabolicBeamElement) return _beamEdgeMidNodeIndices;
            else if (element is LinearTriangleElement || element is ParabolicTriangleElement) return _triangleEdgeMidNodeIndices;
            else if (element is LinearQuadrilateralElement || element is ParabolicQuadrilateralElement)
                return _quadrilateralEdgeMidNodeIndices;
            else if (element is LinearTetraElement || element is ParabolicTetraElement) return _tetraEdgeMidNodeIndices;
            else if (element is LinearPyramidElement || element is ParabolicPyramidElement) return _pyramidEdgeMidNodeIndices;
            else if (element is LinearWedgeElement || element is ParabolicWedgeElement) return _wedgeEdgeMidNodeIndices;
            else if (element is LinearHexaElement || element is ParabolicHexaElement) return _hexaEdgeMidNodeIndices;
            else return null;
        }
        private static FeElement CreateElementOfOtherOrder(FeElement element, int[] nodeIds)
        {
            int id = element.Id;
            int partId = element.PartId;
            if (element is LinearBeamElement) return new ParabolicBeamElement(id, partId, nodeIds);
            else if (element is ParabolicBeamElement) return new LinearBeamElement(id, partId, nodeIds);
            else if (element is LinearTriangleElement) return new ParabolicTriangleElement(id, partId, nodeIds);
            else if (element is ParabolicTriangleElement) return new LinearTriangleElement(id, partId, nodeIds);
            else if (element is LinearQuadrilateralElement) return new ParabolicQuadrilateralElement(id, partId, nodeIds);
            else if (element is ParabolicQuadrilateralElement) return new LinearQuadrilateralElement(id, partId, nodeIds);
            else if (element is LinearTetraElement) return new ParabolicTetraElement(id, partId, nodeIds);
            else if (element is ParabolicTetraElement) return new LinearTetraElement(id, partId, nodeIds);
            else if (element is LinearPyramidElement) return new ParabolicPyramidElement(id, partId, nodeIds);
            else if (element is ParabolicPyramidElement) return new LinearPyramidElement(id, partId, nodeIds);
            else if (element is LinearWedgeElement) return new ParabolicWedgeElement(id, partId, nodeIds);
            else if (element is ParabolicWedgeElement) return new LinearWedgeElement(id, partId, nodeIds);
            else if (element is LinearHexaElement) return new ParabolicHexaElement(id, partId, nodeIds);
            else if (element is ParabolicHexaElement) return new LinearHexaElement(id, partId, nodeIds);
            else throw new NotSupportedException();
        }
        private static (int, int) GetEdgeKey(int nodeId1, int nodeId2)
        {
            if (nodeId1 < nodeId2) return (nodeId1, nodeId2);
            else return (nodeId2, nodeId1);
        }
        public static string GetChangeElementOrderError(BasePart part, Dictionary<int, FeElement> elements)
        {
            if (!(part is MeshPart))
                return "The element order of the part " + part.Name + " cannot be changed since it is not a mesh part.";
            //
            foreach (var elementId in part.Labels)
            {
                if (GetEdgeMidNodeIndices(elements[elementId]) == null)
                    return "The element order of the part " + part.Name + " cannot be changed since it contains " +
                           elements[elementId].GetType().Name + " elements.";
            }
            return null;
        }
        public bool HasParabolicElements()
        {
            foreach (var entry in _elements)
            {
                if (FeElement.IsParabolic(entry.Value)) return true;
            }
            return false;
        }
        /// <summary>
        /// Changes the element order of the parts and returns the number of the new midside nodes moved onto the
        /// geometry. The projection function takes the part name and the new midside nodes on each edge and on each face
        /// of the part, by their visualization ids, and returns the projected coordinates by node id, or null.
        /// </summary>
        public int ChangeElementOrder(string[] partNames, bool secondOrder,
                                      Func<string, Dictionary<int, FeNode[]>, Dictionary<int, FeNode[]>,
                                           Dictionary<int, double[]>> projectMidNodesToGeometry = null)
        {
            BasePart part;
            string error;
            List<MeshPart> meshParts = new List<MeshPart>();
            foreach (var partName in partNames)
            {
                if (!_parts.TryGetValue(partName, out part))
                    throw new CaeException("The part " + partName + " does not exist.");
                error = GetChangeElementOrderError(part, _elements);
                if (error != null) throw new CaeException(error);
                meshParts.Add((MeshPart)part);
            }
            //
            UpdateMaxNodeAndElementIds();
            int numberOfProjectedNodes = 0;
            if (secondOrder) numberOfProjectedNodes = ChangeElementOrderToParabolic(meshParts, projectMidNodesToGeometry);
            else ChangeElementOrderToLinear(meshParts);
            //
            HashSet<int> partNodeIds = new HashSet<int>();
            HashSet<Type> partElementTypes = new HashSet<Type>();
            foreach (var meshPart in meshParts)
            {
                partNodeIds.Clear();
                partElementTypes.Clear();
                foreach (var elementId in meshPart.Labels)
                {
                    partNodeIds.UnionWith(_elements[elementId].NodeIds);
                    partElementTypes.Add(_elements[elementId].GetType());
                }
                int[] nodeLabels = partNodeIds.ToArray();
                Array.Sort(nodeLabels);
                meshPart.NodeLabels = nodeLabels;
                meshPart.ChangeElementTypesOrder(partElementTypes.ToArray(), secondOrder);
                //
                ComputeVolumeArea(meshPart);
            }
            //
            UpdateNodeIdElementIds();
            UpdateMaxNodeAndElementIds();
            //
            return numberOfProjectedNodes;
        }
        private int ChangeElementOrderToParabolic(List<MeshPart> meshParts,
                                                  Func<string, Dictionary<int, FeNode[]>, Dictionary<int, FeNode[]>,
                                                       Dictionary<int, double[]>> projectMidNodesToGeometry)
        {
            int[][] edgeMidNodeIndices;
            FeElement element;
            Dictionary<(int, int), int> edgeMidNodeIds = new Dictionary<(int, int), int>();
            foreach (var entry in _elements)
            {
                element = entry.Value;
                if (FeElement.IsParabolic(element))
                {
                    edgeMidNodeIndices = GetEdgeMidNodeIndices(element);
                    foreach (var indices in edgeMidNodeIndices)
                    {
                        edgeMidNodeIds[GetEdgeKey(element.NodeIds[indices[0]], element.NodeIds[indices[1]])] =
                            element.NodeIds[indices[2]];
                    }
                }
            }
            //
            int midNodeId;
            int maxNodeId = GetMaxNodeIdWithReferencePoints();
            int numberOfProjectedNodes = 0;
            int[] nodeIds;
            (int, int) edgeKey;
            Dictionary<(int, int), int> newEdgeMidNodeIds = new Dictionary<(int, int), int>();
            Dictionary<int, (int, int)> partNewMidNodeIdEdgeKey = new Dictionary<int, (int, int)>();
            Dictionary<int, (int, int)> partExistingMidNodeIdEdgeKey = new Dictionary<int, (int, int)>();
            foreach (var meshPart in meshParts)
            {
                partNewMidNodeIdEdgeKey.Clear();
                partExistingMidNodeIdEdgeKey.Clear();
                foreach (var elementId in meshPart.Labels)
                {
                    element = _elements[elementId];
                    if (FeElement.IsParabolic(element))
                    {
                        foreach (var indices in GetEdgeMidNodeIndices(element))
                        {
                            partExistingMidNodeIdEdgeKey[element.NodeIds[indices[2]]] =
                                GetEdgeKey(element.NodeIds[indices[0]], element.NodeIds[indices[1]]);
                        }
                        continue;
                    }
                    //
                    edgeMidNodeIndices = GetEdgeMidNodeIndices(element);
                    nodeIds = new int[element.NodeIds.Length + edgeMidNodeIndices.Length];
                    Array.Copy(element.NodeIds, nodeIds, element.NodeIds.Length);
                    foreach (var indices in edgeMidNodeIndices)
                    {
                        edgeKey = GetEdgeKey(element.NodeIds[indices[0]], element.NodeIds[indices[1]]);
                        if (!edgeMidNodeIds.TryGetValue(edgeKey, out midNodeId))
                        {
                            maxNodeId++;
                            midNodeId = maxNodeId;
                            _nodes.Add(midNodeId, new FeNode(midNodeId, GetMidNodeCoor(_nodes[edgeKey.Item1],
                                                                                       _nodes[edgeKey.Item2])));
                            edgeMidNodeIds.Add(edgeKey, midNodeId);
                            newEdgeMidNodeIds.Add(edgeKey, midNodeId);
                            partNewMidNodeIdEdgeKey.Add(midNodeId, edgeKey);
                        }
                        nodeIds[indices[2]] = midNodeId;
                    }
                    _elements[elementId] = CreateElementOfOtherOrder(element, nodeIds);
                }
                //
                ChangeVisualizationOrder(meshPart, edgeMidNodeIds, null);
                // The midside nodes of the elements that were parabolic already are projected to the geometry again or
                // moved back to the middle of the straight element edges
                if (projectMidNodesToGeometry == null)
                {
                    foreach (var entry in partExistingMidNodeIdEdgeKey)
                    {
                        _nodes[entry.Key] = new FeNode(entry.Key, GetMidNodeCoor(_nodes[entry.Value.Item1],
                                                                                 _nodes[entry.Value.Item2]));
                    }
                }
                else
                {
                    foreach (var entry in partExistingMidNodeIdEdgeKey) partNewMidNodeIdEdgeKey[entry.Key] = entry.Value;
                    if (partNewMidNodeIdEdgeKey.Count > 0)
                        numberOfProjectedNodes += ProjectMidNodesToGeometry(meshPart, partNewMidNodeIdEdgeKey,
                                                                            projectMidNodesToGeometry);
                }
            }
            //
            AddMidNodesToNodeSets(newEdgeMidNodeIds);
            //
            return numberOfProjectedNodes;
        }
        private int ProjectMidNodesToGeometry(BasePart part, Dictionary<int, (int, int)> midNodeIdEdgeKey,
                                              Func<string, Dictionary<int, FeNode[]>, Dictionary<int, FeNode[]>,
                                                   Dictionary<int, double[]>> projectMidNodesToGeometry)
        {
            FeNode[] nodes;
            VisualizationData visualization = part.Visualization;
            Dictionary<int, FeNode[]> edgeIdNodes = new Dictionary<int, FeNode[]>();
            Dictionary<int, FeNode[]> faceIdNodes = new Dictionary<int, FeNode[]>();
            if (visualization.EdgeCellIdsByEdge != null)
            {
                for (int i = 0; i < visualization.EdgeCount; i++)
                {
                    nodes = visualization.GetNodeIdsForEdgeId(i).Where(midNodeIdEdgeKey.ContainsKey)
                                                                .Select(nodeId => _nodes[nodeId]).ToArray();
                    if (nodes.Length > 0) edgeIdNodes.Add(i, nodes);
                }
            }
            for (int i = 0; i < visualization.FaceCount; i++)
            {
                nodes = visualization.GetNodeIdsForSurfaceId(i).Where(midNodeIdEdgeKey.ContainsKey)
                                                               .Select(nodeId => _nodes[nodeId]).ToArray();
                if (nodes.Length > 0) faceIdNodes.Add(i, nodes);
            }
            if (edgeIdNodes.Count == 0 && faceIdNodes.Count == 0) return 0;
            //
            Dictionary<int, double[]> nodeIdProjectedCoor = projectMidNodesToGeometry(part.Name, edgeIdNodes, faceIdNodes);
            if (nodeIdProjectedCoor == null) return 0;
            // A projection farther from the middle of the straight edge than half of its length is not onto the surface
            // the edge lies on, and the node stays in the middle
            int numberOfProjectedNodes = 0;
            double edgeLength;
            double[] midCoor;
            (int, int) edgeKey;
            foreach (var entry in nodeIdProjectedCoor)
            {
                if (!midNodeIdEdgeKey.TryGetValue(entry.Key, out edgeKey) || entry.Value == null ||
                    entry.Value.Length != 3) continue;
                //
                edgeLength = GetDistance(_nodes[edgeKey.Item1].Coor, _nodes[edgeKey.Item2].Coor);
                midCoor = GetMidNodeCoor(_nodes[edgeKey.Item1], _nodes[edgeKey.Item2]);
                if (GetDistance(midCoor, entry.Value) > MaxMidNodeProjectionToEdgeLength * edgeLength) continue;
                //
                _nodes[entry.Key] = new FeNode(entry.Key, entry.Value);
                numberOfProjectedNodes++;
            }
            return numberOfProjectedNodes;
        }
        private static double GetDistance(double[] coor1, double[] coor2)
        {
            double dx = coor1[0] - coor2[0];
            double dy = coor1[1] - coor2[1];
            double dz = coor1[2] - coor2[2];
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        private void ChangeElementOrderToLinear(List<MeshPart> meshParts)
        {
            int numberOfCornerNodes;
            int[] nodeIds;
            FeElement element;
            HashSet<int> possiblyUnrefNodeIds = new HashSet<int>();
            foreach (var meshPart in meshParts)
            {
                foreach (var elementId in meshPart.Labels)
                {
                    element = _elements[elementId];
                    if (!FeElement.IsParabolic(element)) continue;
                    //
                    numberOfCornerNodes = element.NodeIds.Length - GetEdgeMidNodeIndices(element).Length;
                    nodeIds = new int[numberOfCornerNodes];
                    Array.Copy(element.NodeIds, nodeIds, numberOfCornerNodes);
                    for (int i = numberOfCornerNodes; i < element.NodeIds.Length; i++)
                        possiblyUnrefNodeIds.Add(element.NodeIds[i]);
                    _elements[elementId] = CreateElementOfOtherOrder(element, nodeIds);
                }
                //
                ChangeVisualizationOrder(meshPart, null, possiblyUnrefNodeIds);
            }
            //
            RemoveUnreferencedNodes(possiblyUnrefNodeIds, false, false);
        }
        private void ChangeVisualizationOrder(BasePart part, Dictionary<(int, int), int> edgeMidNodeIds,
                                              HashSet<int> removedMidNodeIds)
        {
            VisualizationData visualization = part.Visualization;
            bool cellsAreEdges = part.PartType == PartType.Wire;
            //
            if (visualization.Cells != null)
            {
                int[][] cells = new int[visualization.Cells.Length][];
                for (int i = 0; i < cells.Length; i++)
                    cells[i] = ChangeCellOrder(visualization.Cells[i], cellsAreEdges, edgeMidNodeIds, removedMidNodeIds);
                visualization.SetCellsAndCellIds(cells, visualization.CellIds);
            }
            //
            if (visualization.EdgeCells != null)
            {
                int[][] edgeCells = visualization.EdgeCells;
                for (int i = 0; i < edgeCells.Length; i++)
                    edgeCells[i] = ChangeCellOrder(edgeCells[i], true, edgeMidNodeIds, removedMidNodeIds);
            }
            //
            int[][][] cellIdCellIdEdgeNodeIds = visualization.CellIdCellIdEdgeNodeIds;
            if (cellIdCellIdEdgeNodeIds != null)
            {
                for (int i = 0; i < cellIdCellIdEdgeNodeIds.Length; i++)
                {
                    if (cellIdCellIdEdgeNodeIds[i] == null) continue;
                    for (int j = 0; j < cellIdCellIdEdgeNodeIds[i].Length; j++)
                    {
                        cellIdCellIdEdgeNodeIds[i][j] = ChangeCellOrder(cellIdCellIdEdgeNodeIds[i][j], true, edgeMidNodeIds,
                                                                        removedMidNodeIds);
                    }
                }
            }
        }
        private static int[] ChangeCellOrder(int[] cell, bool isEdge, Dictionary<(int, int), int> edgeMidNodeIds,
                                             HashSet<int> removedMidNodeIds)
        {
            if (removedMidNodeIds != null)
            {
                List<int> cornerNodeIds = new List<int>(cell.Length);
                foreach (var nodeId in cell)
                {
                    if (!removedMidNodeIds.Contains(nodeId)) cornerNodeIds.Add(nodeId);
                }
                if (cornerNodeIds.Count == cell.Length) return cell;
                return cornerNodeIds.ToArray();
            }
            //
            int numberOfCornerNodes;
            if (isEdge && cell.Length == 2) numberOfCornerNodes = 2;
            else if (!isEdge && (cell.Length == 3 || cell.Length == 4)) numberOfCornerNodes = cell.Length;
            else return cell;
            //
            int numberOfMidNodes = numberOfCornerNodes == 2 ? 1 : numberOfCornerNodes;
            int[] parabolicCell = new int[numberOfCornerNodes + numberOfMidNodes];
            Array.Copy(cell, parabolicCell, numberOfCornerNodes);
            for (int i = 0; i < numberOfMidNodes; i++)
            {
                parabolicCell[numberOfCornerNodes + i] =
                    edgeMidNodeIds[GetEdgeKey(cell[i], cell[(i + 1) % numberOfCornerNodes])];
            }
            return parabolicCell;
        }
        private void AddMidNodesToNodeSets(Dictionary<(int, int), int> newEdgeMidNodeIds)
        {
            FeNodeSet nodeSet;
            HashSet<string> surfaceNodeSetNames = new HashSet<string>();
            foreach (var entry in _surfaces)
            {
                FeSurface surface = entry.Value;
                if (surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet || surface.NodeSetName == null ||
                    surface.FaceIds == null || surface.FaceIds.Length == 0) continue;
                if (!_nodeSets.TryGetValue(surface.NodeSetName, out nodeSet) || !nodeSet.Internal) continue;
                //
                GetNodeIdsElementSetsFromFaceIds(surface.FaceIds, out int[] nodeIds, out _, out _, out _);
                nodeSet.Labels = nodeIds;
                UpdateNodeSetCenterOfGravity(nodeSet);
                surfaceNodeSetNames.Add(nodeSet.Name);
            }
            //
            List<int> addedNodeIds = new List<int>();
            HashSet<int> nodeSetNodeIds;
            foreach (var entry in _nodeSets)
            {
                nodeSet = entry.Value;
                if (nodeSet.CreationData != null || surfaceNodeSetNames.Contains(nodeSet.Name)) continue;
                //
                addedNodeIds.Clear();
                nodeSetNodeIds = new HashSet<int>(nodeSet.Labels);
                foreach (var edgeEntry in newEdgeMidNodeIds)
                {
                    if (nodeSetNodeIds.Contains(edgeEntry.Key.Item1) && nodeSetNodeIds.Contains(edgeEntry.Key.Item2))
                        addedNodeIds.Add(edgeEntry.Value);
                }
                if (addedNodeIds.Count > 0)
                {
                    nodeSet.Labels = nodeSet.Labels.Concat(addedNodeIds).ToArray();
                    UpdateNodeSetCenterOfGravity(nodeSet);
                }
            }
        }

        #region Parts  #############################################################################################################
        private void ExtractParts(List<InpElementSet> inpElementTypeSets, string namePrefix, ImportOptions importOptions)
        {
            Stopwatch watch = new Stopwatch();
            watch.Start();
            // Find connected elements for each node
            FeElement element;
            HashSet<int> partNodeIds;
            List<int> partElementIds;
            HashSet<Type> partElementTypes;
            //
            HashSet<int> existingPartIds = new HashSet<int>();
            Dictionary<int, HashSet<int>> existingPartNodeIds = new Dictionary<int, HashSet<int>>();
            Dictionary<int, List<int>> existingPartElementIds = new Dictionary<int, List<int>>();
            Dictionary<int, HashSet<Type>> existingPartElementTypes = new Dictionary<int, HashSet<Type>>();
            Dictionary<int, List<FeElement>> nodeElements = new Dictionary<int, List<FeElement>>();
            //
            foreach (var entry in _elements)
            {
                element = entry.Value;
                //
                foreach (var nodeId in element.NodeIds)
                {
                    if (nodeElements.TryGetValue(nodeId, out var list)) list.Add(element);
                    else nodeElements.Add(nodeId, new List<FeElement>() { element });
                }
                // Get existing part data
                if (element.PartId != -1)
                {
                    existingPartIds.Add(element.PartId);
                    //
                    if (existingPartElementIds.TryGetValue(element.PartId, out partElementIds)) partElementIds.Add(element.Id);
                    else existingPartElementIds.Add(element.PartId, new List<int>() { element.Id });
                    //
                    if (existingPartNodeIds.TryGetValue(element.PartId, out partNodeIds)) partNodeIds.UnionWith(element.NodeIds);
                    else existingPartNodeIds.Add(element.PartId, new HashSet<int>(element.NodeIds));
                    //
                    if (existingPartElementTypes.TryGetValue(element.PartId, out partElementTypes))
                        partElementTypes.Add(element.GetType());
                    else existingPartElementTypes.Add(element.PartId, new HashSet<Type>() { element.GetType() });
                }
            }
            // Create new 
            partNodeIds = new HashSet<int>();
            partElementIds = new List<int>();
            partElementTypes = new HashSet<Type>();
            //
            bool toManyPartsId = false;
            int partId;
            HashSet<int> addedPartIds = new HashSet<int>();
            string name;
            BasePart part;
            List<int> sortedPartNodeIds;
            HashSet<string> inpElementTypeNames = null;
            HashSet<int> inpElementTypeSetLabels = null;
            // Extract parts
            foreach (var entry in _elements)
            {
                element = entry.Value;
                if (element.PartId == -1)
                {
                    // Find new free partId
                    partId = 0;
                    do { partId++; } while (addedPartIds.Contains(partId) || existingPartIds.Contains(partId));
                    element.PartId = partId;    // set Part Id to the seed element of the Flood Fill
                    //
                    partNodeIds.Clear();
                    partNodeIds.UnionWith(element.NodeIds);
                    //
                    partElementIds.Clear();
                    partElementIds.Add(entry.Key);
                    //
                    partElementTypes.Clear();
                    partElementTypes.Add(element.GetType());
                    // Find inp element type set
                    if (inpElementTypeSets != null)
                    {
                        foreach (var elementTypeEntry in inpElementTypeSets)
                        {
                            if (elementTypeEntry.ElementLabels.Contains(element.Id))
                            {
                                if (inpElementTypeNames == null) inpElementTypeNames = new HashSet<string>();
                                inpElementTypeNames.UnionWith(elementTypeEntry.InpElementTypeNames);
                                //
                                inpElementTypeSetLabels = elementTypeEntry.ElementLabels;
                                break;
                            }
                        }
                    }
                    // Find connected elements of the same type
                    FloodFill(element, partId, nodeElements, ref partNodeIds, ref partElementIds,
                              ref partElementTypes, inpElementTypeSetLabels);
                }
                else if (existingPartIds.Contains(element.PartId) && !addedPartIds.Contains(element.PartId))
                {
                    partId = element.PartId;
                    partNodeIds = existingPartNodeIds[element.PartId];
                    partElementIds = existingPartElementIds[element.PartId];
                    partElementTypes = existingPartElementTypes[element.PartId];
                }
                else if (addedPartIds.Contains(element.PartId)) continue;
                else throw new NotSupportedException();
                // Use name prefix
                if (namePrefix != null && namePrefix != "") name = namePrefix + "-";
                else name = "";
                // Get new name
                if (element is FeElement1D) name += "Wire_part";
                else if (element is FeElement2D) name += "Shell_part";
                else if (element is FeElement3D) name += "Solid_part";
                else throw new NotSupportedException();
                name = _parts.GetNextNumberedKey(name);
                // Sort node ids
                sortedPartNodeIds = new List<int>(partNodeIds);
                sortedPartNodeIds.Sort();
                // Sort element ids
                partElementIds.Sort();
                // Create part
                if (_meshRepresentation == MeshRepresentation.Geometry)
                    part = new GeometryPart(name, partId, sortedPartNodeIds.ToArray(), partElementIds.ToArray(),
                                            partElementTypes.ToArray());
                else if (_meshRepresentation == MeshRepresentation.Mesh)
                {
                    part = new MeshPart(name, partId, sortedPartNodeIds.ToArray(), partElementIds.ToArray(),
                                        partElementTypes.ToArray());
                    if (inpElementTypeNames != null)
                        (part as MeshPart).SetPropertiesFromInpElementTypeName(inpElementTypeNames.ToArray());
                }
                else if (_meshRepresentation == MeshRepresentation.Results)
                    part = new ResultPart(name, partId, sortedPartNodeIds.ToArray(), partElementIds.ToArray(),
                                          partElementTypes.ToArray());
                else throw new NotSupportedException();
                // Add part
                _parts.Add(name, part);
                addedPartIds.Add(part.PartId);
                //
                if (part.PartId >= 9900)
                {
                    toManyPartsId = true;
                    MessageBoxes.ShowWarning("The number of parts is too large. Only the first 9900 parts were created.");
                    break;
                }
            }
            HashSet<int> elementIdsToRemove = new HashSet<int>();
            if (toManyPartsId)
            {
                foreach (var entry in _elements)
                {
                    element = entry.Value;
                    if (element.PartId == -1) elementIdsToRemove.Add(element.Id);
                }
                foreach (int elementIdToRemove in elementIdsToRemove)
                    _elements.Remove(elementIdToRemove);
            }
            //
            watch.Stop();
            // Merge geometry parts   ???
            if (importOptions == ImportOptions.ImportOneCADSolidPart &&
                _meshRepresentation == MeshRepresentation.Geometry && _parts.Count > 1) MergeGeometryParts();
            //Extract visualization
            double edgeAngle;
            bool isCADPart;
            if (importOptions == ImportOptions.ImportCADShellParts || importOptions == ImportOptions.ImportOneCADSolidPart)
            {
                edgeAngle = -1;
                isCADPart = true;
            }
            else if (importOptions == ImportOptions.DetectEdges || importOptions == ImportOptions.ImportStlParts)
            {
                edgeAngle = Globals.EdgeAngle;
                isCADPart = false;
                //
                if (importOptions == ImportOptions.ImportStlParts && _elements.Count > 1E5) edgeAngle = -1;
            }
            else throw new NotSupportedException();
            //
            GeometryPart geometryPart;
            List<string> partsToRename = new List<string>();
            // Extract visualization for all parts
            foreach (var entry in _parts) ExtractPartVisualization(entry.Value, isCADPart, edgeAngle);
            // Collect shell parts to be converted to solidAsShell
            foreach (var entry in _parts)
            {
                if (entry.Value.PartType == PartType.Shell && entry.Value is GeometryPart gp)
                {
                    if (importOptions == ImportOptions.ImportOneCADSolidPart ||
                        (importOptions == ImportOptions.ImportStlParts && !gp.HasFreeEdges)) partsToRename.Add(gp.Name);
                }
            }
            // Rename shell geometry parts to solidAsShell parts
            foreach (var partName in partsToRename)
            {
                geometryPart = _parts[partName] as GeometryPart;
                _parts.Remove(partName);
                geometryPart.Name = geometryPart.Name.Replace("Shell", "Solid");
                geometryPart.SetPartType(PartType.SolidAsShell);
                _parts.Add(geometryPart.Name, geometryPart);
            }
            // Sort parts by part id - for compound parts the ids are important since names are renamed
            string[] partNames = new string[_parts.Count];
            int[] partIds = new int[_parts.Count];
            int count = 0;
            foreach (var entry in _parts)
            {
                partNames[count] = entry.Key;
                partIds[count] = entry.Value.PartId;
                count++;
            }
            Array.Sort(partIds, partNames);
            _parts.SortKeysAs(partNames);
        }
        private void FloodFill(FeElement element, int partId, Dictionary<int, List<FeElement>> nodeElements,
                               ref HashSet<int> partNodeIds, ref List<int> partElementIds,
                               ref HashSet<Type> partElementTypes, HashSet<int> elementTypeSet)
        {
            List<int> nodeIds = new List<int>();
            Queue<FeElement> neighbors = new Queue<FeElement>();
            neighbors.Enqueue(element);
            //
            FeElement el;
            while (neighbors.Count > 0)
            {
                el = neighbors.Dequeue();
                //
                foreach (var nodeId in el.NodeIds)
                {
                    foreach (var currEl in nodeElements[nodeId])
                    {
                        if (currEl.PartId == -1 && currEl.Dimension == element.Dimension && !(elementTypeSet != null &&
                            !elementTypeSet.Contains(currEl.Id)))
                        {
                            currEl.PartId = partId;
                            neighbors.Enqueue(currEl);
                            nodeIds.AddRange(currEl.NodeIds);
                            partElementIds.Add(currEl.Id);
                            partElementTypes.Add(currEl.GetType());
                        }
                    }
                }
            }
            partNodeIds.UnionWith(nodeIds);
        }
        // Visualization
        public void ExtractPartVisualization(BasePart part, bool isCADPart, double edgeAngle)
        {
            if (part.PartType == PartType.Solid)
                ExtractSolidPartVisualization(part, edgeAngle);
            else if (part.PartType == PartType.Shell || part.PartType == PartType.SolidAsShell)
                ExtractShellPartVisualization(part, isCADPart, edgeAngle);
            else if (part.PartType == PartType.Wire)
                ExtractWirePartVisualization(part, edgeAngle);
            else if (part.PartType == PartType.Unknown)
                throw new NotSupportedException();
        }
        public void ExtractSolidPartVisualization(BasePart part, double edgeAngle)
        {
            part.Visualization.ExtractVisualizationCellsFromElements3D(_elements, part.Labels);
            //
            ExtractEdgesFromShellByAngle(part, edgeAngle);  // extracts free and error elements
            //
            HashSet<int> vertexNodeIds = ExtractVerticesFromEdgesByAngle(part, edgeAngle);
            //
            SplitVisualizationEdgesAndFaces(part, vertexNodeIds);
        }
        public void ExtractShellPartVisualization(BasePart part, bool isCADPart, double edgeAngle)
        {
            part.Visualization.ExtractVisualizationCellsFromElements2D(_elements, part.Labels);
            //
            ExtractEdgesFromShellByAngle(part, edgeAngle);  // extracts free and error elements
            //
            HashSet<int> vertexNodeIds = ExtractVerticesFromEdgesByAngle(part, edgeAngle);            
            //
            SplitVisualizationEdgesAndFaces(part, vertexNodeIds);
            //
            if (part is GeometryPart gp)
            {
                if (isCADPart) CheckForFreeAndErrorElementsInCADPart(part);
                // Stl geometry part
                else
                {
                    // For shell geometry parts clear error elements
                    if (gp.FreeEdgeCellIds != null)
                    {
                        gp.ErrorEdgeCellIds = null;
                        gp.ErrorNodeIds = null;
                    }
                }
            }
        }
        private void ExtractWirePartVisualization(BasePart part, double edgeAngle)
        {
            int n = part.Labels.Length;
            int[] elementIds = part.Labels;
            //
            int[] visualizationCellsIds = part.Labels.ToArray(); //copy
            int[][] visualizationCells = new int[n][];
            int[][] edgeCells = new int[n][];
            //
            int count = 0;
            foreach (var id in elementIds)
            {
                visualizationCells[count] = _elements[id].GetVtkNodeIds();
                edgeCells[count] = visualizationCells[count].ToArray(); // copy
                count++;
            }
            //
            part.Visualization.SetCellsAndCellIds(visualizationCells, visualizationCellsIds);
            // Model edges
            part.Visualization.EdgeCells = edgeCells;
            HashSet<int> vertexNodeIds = ExtractVerticesFromEdgesByAngle(part, edgeAngle, true);
            //
            SplitVisualizationEdgesAndFaces(part, vertexNodeIds);
        }
        private void ExtractEdgesFromShellByAngle(BasePart part, double angle, List<int[]> flatFaceEdgeNodes = null)
        {
            // Find shared nodes with neighbouring parts
            HashSet<int> sharedNodes = new HashSet<int>();
            if (part.PartType == PartType.Shell)
            {
                foreach (var entry in _parts)
                {
                    if (entry.Value.Name != part.Name)
                        sharedNodes.UnionWith(entry.Value.Visualization.GetNodeIdsForAllEdges());
                }
            }
            //
            int[][] cells = part.Visualization.Cells;
            // Get all edges
            Dictionary<int[], CellEdgeData> allEdges;
            allEdges = part.Visualization.GetCellEdgeData3(GetVisualizationEdgeCells);
            // Get only edges where cells meet at an angle > input angle
            // Get free surface edges
            double phi;
            int[] cellsIds;
            CellEdgeData data;
            int visualizationCell1i;
            int visualizationCell2i;
            List<int[]> edgeCells = new List<int[]>();
            GeometryPart geometryPart;
            List<int> freeEdgeCellIds = new List<int>();
            HashSet<int> freeNodeIds = new HashSet<int>();
            List<int> errorEdgeCellIds = new List<int>();
            HashSet<int> errorNodeIds = new HashSet<int>();
            //
            angle *= Math.PI / 180;
            if (part is GeometryPart gp) geometryPart = gp;
            else geometryPart = null;
            //
            bool sharedEdge;
            foreach (var entry in allEdges)
            {
                // Free and error edges
                data = entry.Value;
                cellsIds = data.CellIds.ToArray();      // for faster loops
                if (cellsIds.Length != 2)
                {
                    edgeCells.Add(data.NodeIds);
                    //
                    if (geometryPart != null)
                    {
                        if (cellsIds.Length == 1)
                        {
                            // Free edges
                            freeEdgeCellIds.Add(edgeCells.Count() - 1);
                            freeNodeIds.UnionWith(data.NodeIds);
                        }
                        else
                        {
                            // Error edges
                            errorEdgeCellIds.Add(edgeCells.Count() - 1);
                            errorNodeIds.UnionWith(data.NodeIds);
                        }
                    }
                    //
                    continue;
                }
                // Shared shell edges
                if (sharedNodes.Count > 0)
                {
                    sharedEdge = true;
                    for (int i = 0; i < data.NodeIds.Length; i++)
                    {
                        if (!sharedNodes.Contains(data.NodeIds[i]))
                        {
                            sharedEdge = false;
                            break;
                        }
                    }
                    if (sharedEdge)
                    {
                        edgeCells.Add(data.NodeIds);
                        continue;
                    }
                }
                // Angle edges
                if (angle >= 0)
                {
                    for (int i = 0; i < cellsIds.Length - 1; i++)
                    {
                        for (int j = i + 1; j < cellsIds.Length; j++)
                        {
                            visualizationCell1i = cellsIds[i];
                            visualizationCell2i = cellsIds[j];
                            // phi [0 ... Math.PI]
                            phi = ComputeAngleInRadFromCellIndices(cells[visualizationCell1i], cells[visualizationCell2i]);
                            // Move phi to [0 ... Math.PI / 2]
                            if (phi > Math.PI / 2) phi = Math.PI - phi;
                            if (phi > angle) edgeCells.Add(data.NodeIds);
                        }
                    }
                }                
            }
            //
            if (flatFaceEdgeNodes != null) edgeCells.AddRange(flatFaceEdgeNodes);
            //
            part.Visualization.EdgeCells = RemoveInvalidEdgesFromEdgeCells(edgeCells, out int[] newEdgeCellIdByOld);
            freeEdgeCellIds = RenumberEdgeCellIds(freeEdgeCellIds, newEdgeCellIdByOld);
            errorEdgeCellIds = RenumberEdgeCellIds(errorEdgeCellIds, newEdgeCellIdByOld);
            //
            if (geometryPart != null)
            {
                if (freeEdgeCellIds.Count > 0) geometryPart.FreeEdgeCellIds = freeEdgeCellIds.ToArray();
                else geometryPart.FreeEdgeCellIds = null;
                if (freeNodeIds.Count > 0) geometryPart.FreeNodeIds = freeNodeIds.ToArray();
                else geometryPart.ErrorNodeIds = null;
                //
                if (errorEdgeCellIds.Count > 0) geometryPart.ErrorEdgeCellIds = errorEdgeCellIds.ToArray();
                else geometryPart.ErrorEdgeCellIds = null;
                if (errorNodeIds.Count > 0) geometryPart.ErrorNodeIds = errorNodeIds.ToArray();
                else geometryPart.ErrorNodeIds = null;
            }
            // Get cell neighbours
            List<int>[] cellNeighbours = new List<int>[cells.Length];
            List<int[]>[] cellIdCellIdEdgeNodeIds = new List<int[]>[cells.Length];
            foreach (var entry in allEdges)
            {
                cellsIds = entry.Value.CellIds.ToArray();   // for faster loops 
                // Free edges
                if (cellsIds.Length == 1)
                {
                    visualizationCell1i = cellsIds[0];
                    // Edges
                    if (cellIdCellIdEdgeNodeIds[visualizationCell1i] == null)
                        cellIdCellIdEdgeNodeIds[visualizationCell1i] = new List<int[]>();
                    //
                    cellIdCellIdEdgeNodeIds[visualizationCell1i].Add(entry.Value.NodeIds);
                    // Cells
                    if (cellNeighbours[visualizationCell1i] == null) cellNeighbours[visualizationCell1i] = new List<int>();
                    //
                    cellNeighbours[visualizationCell1i].Add(-1); // -1 for the free edge
                }
                else
                {
                    //
                    for (int i = 0; i < cellsIds.Length - 1; i++)
                    {
                        for (int j = i + 1; j < cellsIds.Length; j++)
                        {
                            visualizationCell1i = cellsIds[i];
                            visualizationCell2i = cellsIds[j];
                            // Edges
                            if (cellIdCellIdEdgeNodeIds[visualizationCell1i] == null)
                                cellIdCellIdEdgeNodeIds[visualizationCell1i] = new List<int[]>();
                            if (cellIdCellIdEdgeNodeIds[visualizationCell2i] == null)
                                cellIdCellIdEdgeNodeIds[visualizationCell2i] = new List<int[]>();
                            //
                            cellIdCellIdEdgeNodeIds[visualizationCell1i].Add(entry.Value.NodeIds);
                            cellIdCellIdEdgeNodeIds[visualizationCell2i].Add(entry.Value.NodeIds);
                            // Cells
                            if (cellNeighbours[visualizationCell1i] == null)
                                cellNeighbours[visualizationCell1i] = new List<int>();
                            if (cellNeighbours[visualizationCell2i] == null)
                                cellNeighbours[visualizationCell2i] = new List<int>();
                            //
                            cellNeighbours[visualizationCell1i].Add(visualizationCell2i);
                            cellNeighbours[visualizationCell2i].Add(visualizationCell1i);
                        }
                    }
                }
            }
            // Collect cell cell edgeNodeIds in an array
            int[][][] cellIdCellIdEdgeNodeIdsArray = new int[cellIdCellIdEdgeNodeIds.Length][][];
            for (int i = 0; i < cellIdCellIdEdgeNodeIds.Length; i++)
            {
                if (cellIdCellIdEdgeNodeIds[i] != null) cellIdCellIdEdgeNodeIdsArray[i] = cellIdCellIdEdgeNodeIds[i].ToArray();
            }
            part.Visualization.CellIdCellIdEdgeNodeIds = cellIdCellIdEdgeNodeIdsArray;
            // Collect cell neighbours in an array
            int[][] cellNeighboursArray = new int[cellNeighbours.Length][];
            for (int i = 0; i < cellNeighbours.Length; i++)
            {
                if (cellNeighbours[i] != null) cellNeighboursArray[i] = cellNeighbours[i].ToArray();
            }
            part.Visualization.CellNeighboursOverCellEdge = cellNeighboursArray;
        }
        private int[][] RemoveInvalidEdgesFromEdgeCells(List<int[]> edgeCells, out int[] newEdgeCellIdByOld)
        {
            Graph<NodeData> graph = new Graph<NodeData>();
            if (edgeCells == null || edgeCells.Count == 0)
            {
                newEdgeCellIdByOld = new int[0];
                return new int[0][];
            }
            //
            newEdgeCellIdByOld = new int[edgeCells.Count];
            for (int i = 0; i < newEdgeCellIdByOld.Length; i++) newEdgeCellIdByOld[i] = -1;
            //
            Dictionary<int, Node<NodeData>> nodeIdNode = new Dictionary<int, Node<NodeData>>();
            Dictionary<int, List<int>> edgeIdsByNodeId = new Dictionary<int, List<int>>();
            bool[] activeEdges = new bool[edgeCells.Count];
            int[] edgeNodeId1 = new int[edgeCells.Count];
            int[] edgeNodeId2 = new int[edgeCells.Count];
            Dictionary<int, int> discoveryIds = new Dictionary<int, int>();
            Dictionary<int, int> lowIds = new Dictionary<int, int>();
            Dictionary<int, int> parentNodeIds = new Dictionary<int, int>();
            Dictionary<int, int> parentEdgeIds = new Dictionary<int, int>();
            Dictionary<int, int> nextEdgeIds = new Dictionary<int, int>();
            Stack<int> nodeIds = new Stack<int>();
            bool[] bridgeEdges = new bool[edgeCells.Count];
            //
            Node<NodeData> node1;
            Node<NodeData> node2;
            List<int> edgeIds;
            int nodeId1;
            int nodeId2;
            for (int i = 0; i < edgeCells.Count; i++)
            {
                if (edgeCells[i] == null || edgeCells[i].Length < 2) continue;
                //
                nodeId1 = edgeCells[i][0];
                nodeId2 = edgeCells[i][1];
                if (nodeId1 == nodeId2) continue;
                //
                activeEdges[i] = true;
                edgeNodeId1[i] = nodeId1;
                edgeNodeId2[i] = nodeId2;
                //
                if (!nodeIdNode.TryGetValue(nodeId1, out node1))
                {
                    node1 = new Node<NodeData>(new NodeData(nodeId1, null, null, 0));
                    nodeIdNode.Add(nodeId1, node1);
                    graph.AddNode(node1);
                }
                if (!nodeIdNode.TryGetValue(nodeId2, out node2))
                {
                    node2 = new Node<NodeData>(new NodeData(nodeId2, null, null, 0));
                    nodeIdNode.Add(nodeId2, node2);
                    graph.AddNode(node2);
                }
                graph.AddUndirectedEdge(node1, node2);
                //
                if (edgeIdsByNodeId.TryGetValue(nodeId1, out edgeIds)) edgeIds.Add(i);
                else edgeIdsByNodeId.Add(nodeId1, new List<int>() { i });
                if (edgeIdsByNodeId.TryGetValue(nodeId2, out edgeIds)) edgeIds.Add(i);
                else edgeIdsByNodeId.Add(nodeId2, new List<int>() { i });
            }
            //
            int nextDiscoveryId = 0;
            int edgeId;
            foreach (int startNodeId in edgeIdsByNodeId.Keys)
            {
                if (discoveryIds.ContainsKey(startNodeId)) continue;
                //
                discoveryIds.Add(startNodeId, nextDiscoveryId);
                lowIds.Add(startNodeId, nextDiscoveryId);
                nextDiscoveryId++;
                parentNodeIds.Add(startNodeId, -1);
                parentEdgeIds.Add(startNodeId, -1);
                nextEdgeIds.Add(startNodeId, 0);
                nodeIds.Push(startNodeId);
                //
                while (nodeIds.Count > 0)
                {
                    nodeId1 = nodeIds.Peek();
                    edgeIds = edgeIdsByNodeId[nodeId1];
                    //
                    if (nextEdgeIds[nodeId1] < edgeIds.Count)
                    {
                        edgeId = edgeIds[nextEdgeIds[nodeId1]];
                        nextEdgeIds[nodeId1]++;
                        if (!activeEdges[edgeId]) continue;
                        //
                        nodeId2 = edgeNodeId1[edgeId] == nodeId1 ? edgeNodeId2[edgeId] : edgeNodeId1[edgeId];
                        if (!discoveryIds.ContainsKey(nodeId2))
                        {
                            discoveryIds.Add(nodeId2, nextDiscoveryId);
                            lowIds.Add(nodeId2, nextDiscoveryId);
                            nextDiscoveryId++;
                            parentNodeIds.Add(nodeId2, nodeId1);
                            parentEdgeIds.Add(nodeId2, edgeId);
                            nextEdgeIds.Add(nodeId2, 0);
                            nodeIds.Push(nodeId2);
                        }
                        else if (edgeId != parentEdgeIds[nodeId1])
                        {
                            lowIds[nodeId1] = Math.Min(lowIds[nodeId1], discoveryIds[nodeId2]);
                        }
                    }
                    else
                    {
                        nodeIds.Pop();
                        edgeId = parentEdgeIds[nodeId1];
                        if (edgeId >= 0)
                        {
                            nodeId2 = parentNodeIds[nodeId1];
                            if (lowIds[nodeId1] > discoveryIds[nodeId2]) bridgeEdges[edgeId] = true;
                            lowIds[nodeId2] = Math.Min(lowIds[nodeId2], lowIds[nodeId1]);
                        }
                    }
                }
            }
            //
            List<int[]> validEdgeCells = new List<int[]>(edgeCells.Count);
            for (int i = 0; i < edgeCells.Count; i++)
            {
                if (activeEdges[i] && !bridgeEdges[i])
                {
                    newEdgeCellIdByOld[i] = validEdgeCells.Count;
                    validEdgeCells.Add(edgeCells[i]);
                }
            }
            return validEdgeCells.ToArray();
        }
        private List<int> RenumberEdgeCellIds(List<int> edgeCellIds, int[] newEdgeCellIdByOld)
        {
            List<int> renumberedIds = new List<int>(edgeCellIds.Count);
            int newId;
            foreach (int edgeCellId in edgeCellIds)
            {
                if (edgeCellId >= 0 && edgeCellId < newEdgeCellIdByOld.Length)
                {
                    newId = newEdgeCellIdByOld[edgeCellId];
                    if (newId >= 0) renumberedIds.Add(newId);
                }
            }
            return renumberedIds;
        }
        private HashSet<int> ExtractVerticesFromEdgesByAngle(BasePart part, double angle, bool includeEndPoints = false)
        {
            int[] cell1;
            int[] cell2;
            int commonNode;
            double phi;
            HashSet<int> vertexNodeIds = new HashSet<int>();
            //
            if (angle >= 0)
            {
                angle *= Math.PI / 180;
                //
                List<int> edgeIdCellIds;
                Dictionary<int, List<int>> nodeIdEdgeCellIds = new Dictionary<int, List<int>>();
                // Speed optimization for dealing with last iteration spring elements
                int[] sorted;
                HashSet<int[]> existingCells;
                CompareIntArray comparer = new CompareIntArray();
                Dictionary<int, HashSet<int[]>> nodeIdExistingCells = new Dictionary<int, HashSet<int[]>>();
                //
                for (int i = 0; i < part.Visualization.EdgeCells.Length; i++)
                {
                    cell1 = part.Visualization.EdgeCells[i];
                    sorted = cell1.ToArray();
                    Array.Sort(sorted);
                    //
                    for (int j = 0; j < 2; j++)     // only consider the outer 2 nodes
                    {
                        if (nodeIdEdgeCellIds.TryGetValue(cell1[j], out edgeIdCellIds) &&
                            nodeIdExistingCells.TryGetValue(cell1[j], out existingCells))
                        {
                            if (!existingCells.Contains(sorted))
                            {
                                edgeIdCellIds.Add(i);
                                existingCells.Add(sorted);
                            }
                        }
                        else
                        {
                            nodeIdEdgeCellIds.Add(cell1[j], new List<int> { i });
                            nodeIdExistingCells.Add(cell1[j], new HashSet<int[]>(comparer) { sorted });
                        }
                    }
                }
                //
                bool nodeAdded;
                foreach (var entry in nodeIdEdgeCellIds)
                {
                    nodeAdded = false;
                    edgeIdCellIds = entry.Value;
                    //
                    if (edgeIdCellIds.Count == 1)
                    {
                        if (includeEndPoints) vertexNodeIds.Add(entry.Key);
                    }
                    else
                    {
                        for (int i = 0; i < edgeIdCellIds.Count; i++)
                        {
                            cell1 = part.Visualization.EdgeCells[edgeIdCellIds[i]];
                            for (int j = i + 1; j < edgeIdCellIds.Count; j++)
                            {
                                cell2 = part.Visualization.EdgeCells[edgeIdCellIds[j]];
                                commonNode = entry.Key;
                                //
                                phi = ComputeAngleInRadFromEdgeCellIndices(cell1, cell2, commonNode);
                                //
                                phi = Math.PI - phi;
                                if (phi > angle)
                                {
                                    vertexNodeIds.Add(commonNode);
                                    nodeAdded = true;
                                    break;
                                }
                            }
                            if (nodeAdded) break;
                        }
                    }
                }
            }
            if (vertexNodeIds.Count == 0) return null;
            else return vertexNodeIds;
        }
        private void CheckForFreeAndErrorElementsInCADPart(BasePart part)
        {
            if (part.PartType == PartType.Wire) return;
            else if (part is GeometryPart gp)
            {
                // Clear
                gp.FreeEdgeCellIds = null;
                gp.FreeNodeIds = null;
                //
                VisualizationData vis = gp.Visualization;
                int[] freeEdgeCellIds = vis.GetFreeEdgeCellIds(GetVisualizationEdgeCells);
                int[] freeVertexNodeIds = vis.GetFreeVertexNodeIds(freeEdgeCellIds);
                // Save
                if (freeEdgeCellIds.Length > 0) gp.FreeEdgeCellIds = freeEdgeCellIds;
                else gp.FreeEdgeCellIds = null;
                if (freeVertexNodeIds.Length > 0) gp.FreeNodeIds = freeVertexNodeIds;
                else gp.FreeNodeIds = null;
                // Error
                CheckForErrorElementsInCADPart(gp);
            }
        }
        private void CheckForErrorElementsInCADPart(GeometryPart gp)
        {
            // Clear
            gp.ErrorEdgeCellIds = null;
            gp.ErrorNodeIds = null;
            //
            int[] errorEdgeCellIds = null;
            int[] errorNodeIds = null;
            // Shell parts
            if (gp.PartType == PartType.Shell)
            {
                gp.Visualization.CheckForErrorElementsInShellCADPart(out errorEdgeCellIds, out errorNodeIds);
            }
            // Save
            gp.ErrorEdgeCellIds = errorEdgeCellIds;
            gp.ErrorNodeIds = errorNodeIds;
        }
        private void SplitVisualizationEdgesAndFaces(BasePart part, HashSet<int> vertexNodeIds = null)
        {
            SplitEdgesByVertices(part, vertexNodeIds);
            ComputeEdgeLengths(part);
            SplitVisualizationFacesByEdges(part);
            ComputeFaceAreas(part);
        }
        /// <summary>
        /// Recognizes the geometric type of the visualization faces of all parts from the mesh.
        /// Call it after the visualization surfaces were renumbered.
        /// </summary>
        public void DetectFaceTypes(bool overwriteExistingTypes = true)
        {
            if (!FaceTypeRecognition.AutoDetect) return;
            //
            foreach (var entry in _parts) DetectPartFaceTypes(entry.Value, overwriteExistingTypes);
        }
        /// <summary>
        /// Recognizes the geometric type of the visualization faces of a part from the mesh and returns
        /// the parameters of the recognized surfaces (axis, radius, ...).
        /// </summary>
        public GeomFaceData[] DetectPartFaceTypes(BasePart part, bool overwriteExistingTypes = false)
        {
            VisualizationData vis = part.Visualization;
            if (vis == null || vis.CellIdsByFace == null || vis.Cells == null) return null;      // wire parts
            //
            if (!overwriteExistingTypes && vis.FaceTypes != null &&
                vis.FaceTypes.Length == vis.CellIdsByFace.Length) return null;
            //
            GeomFaceData[] faceData = new GeomFaceData[vis.CellIdsByFace.Length];
            GeomFaceType[] faceTypes = FaceTypeRecognition.GetFaceTypes(vis, _nodes, faceData);
            if (faceTypes == null) return null;
            //
            vis.FaceTypes = faceTypes;
            //
            return faceData;
        }
        /// <summary>
        /// Recognizes the geometric type and the parameters of a single visualization face from the mesh.
        /// </summary>
        public GeomFaceData GetFaceData(int geometryFaceId)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryFaceId);
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            if (!geomType.IsSurface()) throw new NotSupportedException();
            //
            VisualizationData vis = GetPartFromId(itemTypePartIds[2]).Visualization;
            //
            return FaceTypeRecognition.GetFaceData(vis, _nodes, itemTypePartIds[0]);
        }
        /// <summary>
        /// Recognizes the geometric type of the visualization edges of all parts from the mesh.
        /// Call it after the visualization edges were renumbered.
        /// </summary>
        public void DetectEdgeTypes(bool overwriteExistingTypes = true)
        {
            if (!EdgeTypeRecognition.AutoDetect) return;
            //
            foreach (var entry in _parts) DetectPartEdgeTypes(entry.Value, overwriteExistingTypes);
        }
        /// <summary>
        /// Recognizes the geometric type of the visualization edges of a part from the mesh and returns
        /// the parameters of the recognized curves (direction, radius, ...).
        /// </summary>
        public GeomCurveData[] DetectPartEdgeTypes(BasePart part, bool overwriteExistingTypes = false)
        {
            VisualizationData vis = part.Visualization;
            if (vis == null || vis.EdgeCellIdsByEdge == null || vis.EdgeCells == null) return null;
            //
            if (!overwriteExistingTypes && vis.EdgeTypes != null &&
                vis.EdgeTypes.Length == vis.EdgeCellIdsByEdge.Length) return null;
            //
            GeomCurveData[] edgeData = new GeomCurveData[vis.EdgeCellIdsByEdge.Length];
            GeomCurveType[] edgeTypes = EdgeTypeRecognition.GetEdgeTypes(vis, _nodes, edgeData);
            if (edgeTypes == null) return null;
            //
            vis.EdgeTypes = edgeTypes;
            //
            return edgeData;
        }
        /// <summary>
        /// Recognizes the geometric type and the parameters of a single visualization edge from the mesh.
        /// </summary>
        public GeomCurveData GetEdgeData(int geometryEdgeId)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryEdgeId);
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            if (!geomType.IsEdge()) throw new NotSupportedException();
            //
            VisualizationData vis = GetPartFromId(itemTypePartIds[2]).Visualization;
            //
            return EdgeTypeRecognition.GetEdgeData(vis, _nodes, itemTypePartIds[0]);
        }
        private void SplitEdgesByVertices(BasePart part, HashSet<int> vertexNodeIds = null)
        {
            part.Visualization.EdgeCellIdsByEdge = null;
            // Build part edges map
            //
            // This are edge cells connected to the node
            Dictionary<int, List<int>> nodeEdgeCellIds = new Dictionary<int, List<int>>();  
            List<int> edgeCellIds;
            int nodeId;
            int[][] allEdgeCells = part.Visualization.EdgeCells;
            for (int i = 0; i < allEdgeCells.Length; i++)
            {
                for (int j = 0; j < 2; j++)
                {
                    nodeId = allEdgeCells[i][j];
                    if (nodeEdgeCellIds.TryGetValue(nodeId, out edgeCellIds)) edgeCellIds.Add(i);
                    else nodeEdgeCellIds.Add(nodeId, new List<int>() { i });
                }
            }
            //
            if (vertexNodeIds == null)
            {
                vertexNodeIds = new HashSet<int>();
                // Vertex connects one or more than two edge cells
                foreach (var entry in nodeEdgeCellIds)
                {
                    if (entry.Value.Count != 2) vertexNodeIds.Add(entry.Key);
                }
            }
            else vertexNodeIds = part.NodeLabels.Intersect(vertexNodeIds).ToHashSet();  // only part nodes can be vertices
            // Find edge neighbours
            HashSet<int>[] edgeNeighboursHash = new HashSet<int>[allEdgeCells.Length];  
            foreach (var entry in nodeEdgeCellIds)
            {
                foreach (var edge1Id in entry.Value)
                {
                    if (edgeNeighboursHash[edge1Id] == null) edgeNeighboursHash[edge1Id] = new HashSet<int>();
                    //
                    foreach (var edge2Id in entry.Value)
                    {
                        if (edge1Id == edge2Id) continue;
                        else edgeNeighboursHash[edge1Id].Add(edge2Id);
                    }
                }
            }
            // Speed up
            int[][] edgeNeighbours = new int[allEdgeCells.Length][];
            for (int i = 0; i < edgeNeighbours.Length; i++) edgeNeighbours[i] = edgeNeighboursHash[i].ToArray();
            // Spread
            int[] oneEdgeCells;
            List<int[]> edges = new List<int[]>();
            HashSet<int> visitedEdgeCellIds = new HashSet<int>();
            //
            for (int i = 0; i < allEdgeCells.Length; i++)
            {
                if (!visitedEdgeCellIds.Contains(i))
                {
                    oneEdgeCells = GetSplitEdgeByEdgeCellId(part, i, edgeNeighbours, vertexNodeIds);
                    edges.Add(oneEdgeCells);
                    visitedEdgeCellIds.UnionWith(oneEdgeCells);
                }
            }
            // Use intersect if vertexNodeIds were 
            part.Visualization.VertexNodeIds = vertexNodeIds.ToArray();
            part.Visualization.EdgeCellIdsByEdge = edges.ToArray();
            // The edges were redefined - the existing edge types can no longer be mapped to them
            if (part.Visualization.EdgeTypes != null &&
                part.Visualization.EdgeTypes.Length != edges.Count) part.Visualization.EdgeTypes = null;
        }
        private void ComputeEdgeLengths(BasePart part)
        {
            int edgeCellId;
            int[] edgeCell;
            Vec3D v1;
            Vec3D v2;
            VisualizationData visualization = part.Visualization;
            double[] edgeLengths = new double[visualization.EdgeCellIdsByEdge.Length];
            // For each edge
            for (int i = 0; i < visualization.EdgeCellIdsByEdge.Length; i++)
            {
                edgeLengths[i] = 0;
                // For each edge cell
                for (int j = 0; j < visualization.EdgeCellIdsByEdge[i].Length; j++)
                {
                    edgeCellId = visualization.EdgeCellIdsByEdge[i][j];
                    edgeCell = visualization.EdgeCells[edgeCellId];
                    //
                    if (edgeCell.Length == 2)
                        edgeLengths[i] += GeometryTools.BeamLength(_nodes[edgeCell[0]], _nodes[edgeCell[1]]);
                    else if (edgeCell.Length == 3)
                        edgeLengths[i] += GeometryTools.BeamLength(_nodes[edgeCell[0]], _nodes[edgeCell[1]], _nodes[edgeCell[2]]);
                    else throw new NotSupportedException();
                }
            }
            //
            visualization.EdgeLengths = edgeLengths;
        }
        private void SplitVisualizationFacesByEdges(BasePart part)
        {
            part.Visualization.CellIdsByFace = null;
            //
            if (part.PartType == PartType.Solid || part.PartType == PartType.SolidAsShell || part.PartType == PartType.Shell)
            {
                // Build part edges map
                CompareIntArray comparer = new CompareIntArray();
                Dictionary<int[], int> modelEdges = new Dictionary<int[], int>(comparer);
                int[] sortedNodes;
                for (int i = 0; i < part.Visualization.EdgeCellIdsByEdge.Length; i++)
                {
                    foreach (var edgeCellId in part.Visualization.EdgeCellIdsByEdge[i])
                    {
                        sortedNodes = part.Visualization.EdgeCells[edgeCellId].ToArray();
                        Array.Sort(sortedNodes);
                        if (!modelEdges.ContainsKey(sortedNodes)) modelEdges.Add(sortedNodes, i);
                        else
                        {
                            // This gets hit on element selection on parabolic meshes
                            int error = 1;
                        }
                    }
                }
                //
                int[] faceCellIds;
                int[] faceEdgeIds;
                List<int[]> visualizationFaces = new List<int[]>();
                List<int[]> faceEdges = new List<int[]>();
                HashSet<int> visitedVisualizationCellIds = new HashSet<int>();
                //
                for (int cellId = 0; cellId < part.Visualization.CellIds.Length; cellId++)
                {
                    if (!visitedVisualizationCellIds.Contains(cellId))
                    {
                        GetSplitVisualizationFaceByCellId(part, cellId, modelEdges, out faceCellIds, out faceEdgeIds);
                        visualizationFaces.Add(faceCellIds);
                        faceEdges.Add(faceEdgeIds);
                        visitedVisualizationCellIds.UnionWith(faceCellIds);
                    }
                }
                //
                part.Visualization.CellIdsByFace = visualizationFaces.ToArray();
                part.Visualization.FaceEdgeIds = faceEdges.ToArray();
            }
            // The faces were redefined - the existing face types can no longer be mapped to them
            VisualizationData vis = part.Visualization;
            if (vis.FaceTypes != null &&
                (vis.CellIdsByFace == null || vis.FaceTypes.Length != vis.CellIdsByFace.Length)) vis.FaceTypes = null;
        }
        private void ComputeFaceAreas(BasePart part)
        {
            VisualizationData visualization = part.Visualization;
            if (visualization.CellIdsByFace != null)    // for wire parts
            {
                visualization.FaceAreas = new double[visualization.CellIdsByFace.Length];
                // For each face
                for (int i = 0; i < visualization.CellIdsByFace.Length; i++)
                {
                    visualization.FaceAreas[i] = ComputeFaceArea(visualization, i, _nodes);
                }
            }
        }
        public double ComputeFaceArea(VisualizationData visualization, int faceId, Dictionary<int, FeNode> nodes)
        {
            int faceCellId;
            int[] cell;
            double faceArea = 0;
            // For each face cell
            for (int i = 0; i < visualization.CellIdsByFace[faceId].Length; i++)
            {
                faceCellId = visualization.CellIdsByFace[faceId][i];
                cell = visualization.Cells[faceCellId];
                //
                if (cell.Length == 3)
                    faceArea += GeometryTools.TriangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]]);
                else if (cell.Length == 4)
                    faceArea += GeometryTools.RectangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]],
                                                            nodes[cell[3]]);
                else if (cell.Length == 6)
                    faceArea += GeometryTools.TriangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]],
                                                           nodes[cell[3]], nodes[cell[4]], nodes[cell[5]]);
                else if (cell.Length == 8)
                    faceArea += GeometryTools.RectangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]],
                                                            nodes[cell[3]], nodes[cell[4]], nodes[cell[5]],
                                                            nodes[cell[6]], nodes[cell[7]]);
                else throw new NotSupportedException();
            }
            //
            return faceArea;
        }
        public double ComputeAngleInRadFromCellIndices(int[] cell1, int[] cell2)
        {
            FeNode n1 = ComputeNormalFromFaceCellIndices(cell1);
            FeNode n2 = ComputeNormalFromFaceCellIndices(cell2);
            //
            double scalar = n1.X * n2.X + n1.Y * n2.Y + n1.Z * n2.Z;
            if (scalar > 1) return 0;
            else if (scalar < -1) return Math.PI;
            else return Math.Acos(scalar);
        }
        public static double[] ComputeDirectionFromEdgeCellNodes(FeNode n1, FeNode n2)
        {
            double[] d = new double[3];
            d[0] = n2.X - n1.X;
            d[1] = n2.Y - n1.Y;
            d[2] = n2.Z - n1.Z;
            return d;
        }
        public FeNode ComputeNormalFromFaceCellIndices(int[] cell)
        {
            FeNode node1 = _nodes[cell[0]];
            FeNode node2 = _nodes[cell[1]];
            FeNode node3 = _nodes[cell[2]];
            //
            if (cell.Length == 3 || cell.Length == 6)
            {
                return ComputeNormalFromFaceCellNodes(node1, node2, node3);
            }
            else if (cell.Length == 4 || cell.Length == 8)
            {
                FeNode node4 = _nodes[cell[3]];
                return ComputeNormalFromFaceCellNodes(node1, node2, node3, node4);
            }
            else throw new NotSupportedException();
        }
        private FeNode ComputeNormalFromFaceCellNodes(FeNode n1, FeNode n2, FeNode n3)
        {
            FeNode v = new FeNode(0, n2.X - n1.X, n2.Y - n1.Y, n2.Z - n1.Z);
            FeNode w = new FeNode(0, n3.X - n1.X, n3.Y - n1.Y, n3.Z - n1.Z);
            //
            FeNode n = new FeNode();
            n.X = v.Y * w.Z - v.Z * w.Y;
            n.Y = v.Z * w.X - v.X * w.Z;
            n.Z = v.X * w.Y - v.Y * w.X;
            //
            double d = Math.Sqrt(Math.Pow(n.X, 2) + Math.Pow(n.Y, 2) + Math.Pow(n.Z, 2));
            if (d != 0)
            {
                n.X /= d;
                n.Y /= d;
                n.Z /= d;
            }
            return n;
        }
        private FeNode ComputeNormalFromFaceCellNodes(FeNode n1, FeNode n2, FeNode n3, FeNode n4)
        {
            FeNode v1 = ComputeNormalFromFaceCellNodes(n1, n2, n3);
            FeNode v2 = ComputeNormalFromFaceCellNodes(n2, n3, n4);
            FeNode v3 = ComputeNormalFromFaceCellNodes(n3, n4, n1);
            FeNode v4 = ComputeNormalFromFaceCellNodes(n4, n1, n2);
            return new FeNode(-1, (v1.X + v2.X + v3.X + v4.X) / 4,
                                  (v1.Y + v2.Y + v3.Y + v4.Y) / 4,
                                  (v1.Z + v2.Z + v3.Z + v4.Z) / 4);
        }
        public double ComputeAngleInRadFromEdgeCellIndices(int[] cell1, int[] cell2, int nodeIdAtAngle)
        {
            Vec3D t1 = ComputeDirectionFromEdgeCellIndices(cell1, nodeIdAtAngle);
            Vec3D t2 = ComputeDirectionFromEdgeCellIndices(cell2, nodeIdAtAngle);
            //
            double scalar = Vec3D.DotProduct(t1, t2);
            if (scalar > 1) return 0;
            else if (scalar < -1) return Math.PI;
            else return Math.Acos(scalar);
        }
        public Vec3D ComputeDirectionFromEdgeCellIndices(int[] cell, int nodeIdAtAngle)
        {
            Vec3D n1 = new Vec3D(_nodes[cell[0]].Coor);
            Vec3D n2 = new Vec3D(_nodes[cell[1]].Coor);
            Vec3D t;
            if (cell[0] == nodeIdAtAngle) t = n2 - n1;
            else if (cell[1] == nodeIdAtAngle) t = n1 - n2;
            else throw new NotSupportedException();
            //
            t.Normalize();
            //
            return t;
        }
        public int[] GetSplitEdgeByEdgeCellId(BasePart part, int edgeCellId, int[][] edgeNeighbours, HashSet<int> vertexNodeIds)
        {
            int[][] edgeCells = part.Visualization.EdgeCells;
            if (edgeCells == null) return null;
            //
            int nodeId;
            int[] edgeCell1;
            int[] edgeCell2;
            HashSet<int> newEdgeCellIds = new HashSet<int>();
            HashSet<int> edgeCellIds = new HashSet<int>();
            HashSet<int> notVisitedEdgeCellIds = new HashSet<int>();
            edgeCellIds.Add(edgeCellId);
            notVisitedEdgeCellIds.Add(edgeCellId);
            //
            do
            {
                // Find new edge candidates
                newEdgeCellIds.Clear();
                // Search each not visited edge cell
                foreach (var notVisitedCellId in notVisitedEdgeCellIds)
                {
                    // Continue if edge has at least one neighbour
                    if (edgeNeighbours[notVisitedCellId] != null)
                    {
                        edgeCell1 = edgeCells[notVisitedCellId];
                        // Continue for each edge neighbour
                        foreach (var edgeNeighbourId in edgeNeighbours[notVisitedCellId])
                        {
                            // Is it a new edge cell
                            if (!edgeCellIds.Contains(edgeNeighbourId) && !newEdgeCellIds.Contains(edgeNeighbourId))
                            {
                                edgeCell2 = edgeCells[edgeNeighbourId];
                                //
                                if (edgeCell1[0] == edgeCell2[0] || edgeCell1[0] == edgeCell2[1]) nodeId = edgeCell1[0];
                                else if (edgeCell1[1] == edgeCell2[0] || edgeCell1[1] == edgeCell2[1]) nodeId = edgeCell1[1];
                                else throw new NotSupportedException();
                                // Stop the edge at the node that connects more than two edge cells
                                if (!vertexNodeIds.Contains(nodeId))   
                                {
                                    newEdgeCellIds.Add(edgeNeighbourId);
                                }
                            }
                        }
                    }
                    else
                    {
                        int error = 1;
                    }
                }
                // Add new edge candidates to edge and to cells to visit
                notVisitedEdgeCellIds.Clear();
                edgeCellIds.UnionWith(newEdgeCellIds);
                notVisitedEdgeCellIds.UnionWith(newEdgeCellIds);
            }
            while (notVisitedEdgeCellIds.Count > 0);
            //
            return SortEdgeCellIds(part, edgeCellIds, vertexNodeIds);
        }
        //
        private int[] SortEdgeCellIds(BasePart part, HashSet<int> edgeCellIds, HashSet<int> vertexNodeIds)
        {
            int[][] edgeCells = part.Visualization.EdgeCells;
            //
            int nodeId;
            List<int> ids;
            Dictionary<int, List<int>> nodeEdgeCellIds = new Dictionary<int, List<int>>();
            foreach (int edgeCellId in edgeCellIds)
            {
                for (int i = 0; i < 2; i++)
                {
                    nodeId = edgeCells[edgeCellId][i];
                    if (nodeEdgeCellIds.TryGetValue(nodeId, out ids)) ids.Add(edgeCellId);
                    else nodeEdgeCellIds.Add(nodeId, new List<int>() { edgeCellId });
                }
            }
            //
            int firstNodeId = -1;
            int lastNodeId = -1;
            foreach (var entry in nodeEdgeCellIds)
            {
                // Find first or last node id
                if (entry.Value.Count == 1)
                {
                    if (firstNodeId == -1) firstNodeId = entry.Key;
                    else if (lastNodeId == -1)
                    {
                        // use first id before overwriting it in the next line
                        lastNodeId = Math.Max(firstNodeId, entry.Key);
                        firstNodeId = Math.Min(firstNodeId, entry.Key);
                    }
                    else
                        return edgeCellIds.ToArray();
                        //throw new Exception("More than two nodes should not be external nodes!");
                }
            }
            // Check for loop
            if (firstNodeId == -1)
            {
                if (vertexNodeIds != null)
                {
                    var intersection = nodeEdgeCellIds.Keys.Intersect(vertexNodeIds);
                    if (intersection.Count() > 0) firstNodeId = intersection.First();
                }
                if (firstNodeId == -1) firstNodeId = nodeEdgeCellIds.Keys.First();
                //
                lastNodeId = firstNodeId;
            }
            //
            int[] edgeCell;
            HashSet<int> visitedEdgeCellIds = new HashSet<int>();
            List<int> sortedEdgeCellIds = new List<int>();
            int count = 0;
            do
            {
                ids = nodeEdgeCellIds[firstNodeId];
                foreach (var cellId in ids)
                {
                    if (visitedEdgeCellIds.Add(cellId)) // if add possible 
                    {
                        edgeCell = edgeCells[cellId];
                        if (edgeCell[0] != firstNodeId) // swap
                        {
                            edgeCell[1] = edgeCell[0];
                            edgeCell[0] = firstNodeId;
                        }
                        sortedEdgeCellIds.Add(cellId);
                        firstNodeId = edgeCell[1];      // for the next edge cell the last node is the first
                        count = 0;
                        // If the first one is added break:
                        // by loops this prevents going in the opposite direction
                        break;
                    }
                }
            }
            while (firstNodeId != lastNodeId && count++ < 1000);
            //
            return sortedEdgeCellIds.ToArray();
        }
        public void GetSplitVisualizationFaceByCellId(BasePart part, int cellId, Dictionary<int[], int> modelEdges,
                                                      out int[] surfaceCellIds, out int[] surfaceEdgeIds)
        {
            surfaceCellIds = null;
            surfaceEdgeIds = null;
            //
            int[][] visualizationCells = part.Visualization.Cells;
            int[][] allCellNeighbours = part.Visualization.CellNeighboursOverCellEdge;
            int[][][] cellIdCellIdEdgeNodeIds = part.Visualization.CellIdCellIdEdgeNodeIds;
            if (visualizationCells == null) return;
            // Spread
            int edgeId;
            int[] edgeNodes;
            HashSet<int> surfaceEdgeIdsHash = new HashSet<int>();
            HashSet<int> cellNodes = new HashSet<int>();
            HashSet<int> newSurfaceCellIds = new HashSet<int>();        // cells added per one layer
            HashSet<int> surfaceCellIdsHash = new HashSet<int>();       // all added cells
            HashSet<int> notVisitedCellIds = new HashSet<int>();        // new border cells to be examined
            HashSet<int> freeEdgeIds = new HashSet<int>();
            //
            int neighbourId;
            surfaceCellIdsHash.Add(cellId);
            notVisitedCellIds.Add(cellId);
            //
            do
            {
                // Find new surface candidates
                newSurfaceCellIds.Clear();
                // Try to add cells from the border layer of already added cells
                foreach (var notVisitedCellId in notVisitedCellIds)
                {
                    // Check if the border cell exists
                    if (allCellNeighbours[notVisitedCellId] != null)
                    {
                        // Check all neighbours of the selected border cell
                        for (int i = 0; i < allCellNeighbours[notVisitedCellId].Length; i++)
                        {
                            neighbourId = allCellNeighbours[notVisitedCellId][i];
                            edgeNodes = cellIdCellIdEdgeNodeIds[notVisitedCellId][i].ToArray();
                            Array.Sort(edgeNodes);
                            // -1 stands for a cell with no neighbour
                            if (neighbourId == -1)
                            {
                                if (modelEdges.TryGetValue(edgeNodes, out edgeId)) freeEdgeIds.Add(edgeId);
                                else
                                {
                                    int error = 1;
                                }
                            }
                            else
                            {
                                // Check if the neighbour was already added in the previous or in this border layer
                                if (!surfaceCellIdsHash.Contains(neighbourId) && !newSurfaceCellIds.Contains(neighbourId))
                                {
                                    if (modelEdges.TryGetValue(edgeNodes, out edgeId)) surfaceEdgeIdsHash.Add(edgeId);
                                    else newSurfaceCellIds.Add(neighbourId);
                                }
                                else
                                {
                                    if (modelEdges.TryGetValue(edgeNodes, out edgeId)) surfaceEdgeIdsHash.Add(edgeId);
                                }
                            }
                        }
                    }
                    else
                    {
                        int error = 1;
                    }
                }
                // Add new surface candidates to surface and to cells to visit
                notVisitedCellIds.Clear();
                surfaceCellIdsHash.UnionWith(newSurfaceCellIds);
                notVisitedCellIds.UnionWith(newSurfaceCellIds);
            }
            while (notVisitedCellIds.Count > 0);
            // Cells
            surfaceCellIds = surfaceCellIdsHash.ToArray();
            // Add Free edges

            surfaceEdgeIdsHash.UnionWith(freeEdgeIds);

            //HashSet<int> freeEdgeCellsNodeIds = new HashSet<int>();
            //if (freeEdgeCellIds.Count > 0)
            //{
            //    foreach (var freeEdgeCellId in freeEdgeCellIds)
            //    {
            //        freeEdgeCellsNodeIds.UnionWith(visualizationCells[freeEdgeCellId]);
            //    }
            //    foreach (var entry in modelEdges)
            //    {
            //        if (!surfaceEdgeIdsHash.Contains(entry.Value) && 
            //            freeEdgeCellsNodeIds.Intersect(entry.Key).Count() == entry.Key.Length)
            //            surfaceEdgeIdsHash.Add(entry.Value);
            //    }
            //    //
            //    //for (int i = 0; i < surfaceCellIds.Length; i++)
            //    //    freeEdgeCellsNodeIds.UnionWith(visualizationCells[surfaceCellIds[i]]);
            //    //foreach (var entry in modelEdges)
            //    //{
            //    //    if (freeEdgeCellsNodeIds.Intersect(entry.Key).Count() == entry.Key.Length) surfaceEdgeIdsHash.Add(entry.Value);
            //    //}
            //}

            surfaceEdgeIds = surfaceEdgeIdsHash.ToArray();
        }
        public void GetSplitVisualizationFaceByCellId_old(BasePart part, int cellId, Dictionary<int[], int> modelEdges,
                                                          out int[] surfaceCellIds, out int[] surfaceEdgeIds)
        {
            surfaceCellIds = null;
            surfaceEdgeIds = null;
            //
            int[][] visualizationCells = part.Visualization.Cells;
            int[][] allCellNeighbours = part.Visualization.CellNeighboursOverCellEdge;
            if (visualizationCells == null) return;
            // Spread
            int edgeId;
            int[] edgeNodes;
            HashSet<int> surfaceEdgeIdsHash = new HashSet<int>();
            HashSet<int> cellNodes = new HashSet<int>();
            HashSet<int> newSurfaceCellIds = new HashSet<int>();        // cells added per one layer
            HashSet<int> surfaceCellIdsHash = new HashSet<int>();       // all added cells
            HashSet<int> notVisitedCellIds = new HashSet<int>();        // new border cells to be examined
            HashSet<int> freeEdgeCellIds = new HashSet<int>();
            //
            surfaceCellIdsHash.Add(cellId);
            notVisitedCellIds.Add(cellId);
            //
            do
            {
                // Find new surface candidates
                newSurfaceCellIds.Clear();
                // Try to add cells from the border layer of already added cells
                foreach (var notVisitedCellId in notVisitedCellIds)
                {
                    // Check if the border cell exists
                    if (allCellNeighbours[notVisitedCellId] != null)
                    {
                        // Check all neighbours of the selected border cell
                        foreach (var neighbourId in allCellNeighbours[notVisitedCellId])
                        {
                            // Check if the neighbour was already added in the previous or in this border layer
                            if (!surfaceCellIdsHash.Contains(neighbourId) && !newSurfaceCellIds.Contains(neighbourId))
                            {
                                // -1 stands for a cell with no neighbour
                                if (neighbourId == -1) freeEdgeCellIds.Add(notVisitedCellId);
                                // If neighbour exists
                                else
                                {
                                    cellNodes.Clear();
                                    cellNodes.UnionWith(visualizationCells[notVisitedCellId]);
                                    cellNodes.IntersectWith(visualizationCells[neighbourId]);
                                    edgeNodes = cellNodes.ToArray();
                                    Array.Sort(edgeNodes);
                                    //
                                    if (modelEdges.TryGetValue(edgeNodes, out edgeId)) surfaceEdgeIdsHash.Add(edgeId);
                                    else newSurfaceCellIds.Add(neighbourId);
                                }
                            }
                        }
                    }
                    else
                    {
                        int error = 1;
                    }
                }
                // Add new surface candidates to surface and to cells to visit
                notVisitedCellIds.Clear();
                surfaceCellIdsHash.UnionWith(newSurfaceCellIds);
                notVisitedCellIds.UnionWith(newSurfaceCellIds);
            }
            while (notVisitedCellIds.Count > 0);
            // Cells
            surfaceCellIds = surfaceCellIdsHash.ToArray();
            // Add Free edges
            HashSet<int> freeEdgeCellsNodeIds = new HashSet<int>();
            if (freeEdgeCellIds.Count > 0)
            {
                foreach (var freeEdgeCellId in freeEdgeCellIds)
                {
                    freeEdgeCellsNodeIds.UnionWith(visualizationCells[freeEdgeCellId]);
                }
                foreach (var entry in modelEdges)
                {
                    if (!surfaceEdgeIdsHash.Contains(entry.Value) && freeEdgeCellsNodeIds.Intersect(entry.Key).Count() == entry.Key.Length)
                        surfaceEdgeIdsHash.Add(entry.Value);
                }
                //
                //for (int i = 0; i < surfaceCellIds.Length; i++)
                //    freeEdgeCellsNodeIds.UnionWith(visualizationCells[surfaceCellIds[i]]);
                //foreach (var entry in modelEdges)
                //{
                //    if (freeEdgeCellsNodeIds.Intersect(entry.Key).Count() == entry.Key.Length) surfaceEdgeIdsHash.Add(entry.Value);
                //}
            }
            surfaceEdgeIds = surfaceEdgeIdsHash.ToArray();
        }
        //
        public void RenumberVisualizationSurfaces(Dictionary<string, Dictionary<int, HashSet<int>>> partSurfaceIdNodeIds,
                                                  Dictionary<int, GeomFaceType> faceTypes = null, // Plane, Cylinder, ...
                                                  Dictionary<string, Dictionary<int, int>> partIdNewSurfIdOldSurfId = null)
        {
            Dictionary<int, int> newSurfIdOldSurfId;
            // For each part
            foreach (var entry in _parts)
            {
                newSurfIdOldSurfId = RenumberVisualizationSurfaces(entry.Value, partSurfaceIdNodeIds[entry.Key], faceTypes);
                if (partIdNewSurfIdOldSurfId != null && newSurfIdOldSurfId != null)
                    partIdNewSurfIdOldSurfId.Add(entry.Key, newSurfIdOldSurfId);
                if (faceTypes != null) CheckForFreeAndErrorElementsInCADPart(entry.Value);
            }
        }
        public void RenumberVisualizationSurfaces(Dictionary<int, HashSet<int>> surfaceIdNodeIds,
                                                  Dictionary<int, GeomFaceType> faceTypes = null, // Plane, Cylinder, ...
                                                  Dictionary<string, Dictionary<int, int>> partIdNewSurfIdOldSurfId = null)
        {
            // Prepare a list of surfaces for each node id - speedup
            // All parts share the same surfaceIdNodeIds, so this is built once instead
            // of once per part
            List<int> surfaceIds;
            Dictionary<int, List<int>> nodeIdSurfaceIds = new Dictionary<int, List<int>>();
            foreach (var entry in surfaceIdNodeIds)
            {
                foreach (var nodeId in entry.Value)
                {
                    if (nodeIdSurfaceIds.TryGetValue(nodeId, out surfaceIds)) surfaceIds.Add(entry.Key);
                    else nodeIdSurfaceIds.Add(nodeId, new List<int> { entry.Key });
                }
            }
            //
            Dictionary<int, int> newSurfIdOldSurfId;
            // For each part
            foreach (var entry in _parts)
            {
                newSurfIdOldSurfId = RenumberVisualizationSurfaces(entry.Value, surfaceIdNodeIds, faceTypes,
                                                                  nodeIdSurfaceIds);
                if (partIdNewSurfIdOldSurfId != null && newSurfIdOldSurfId != null)
                    partIdNewSurfIdOldSurfId.Add(entry.Key, newSurfIdOldSurfId);
                if (faceTypes != null) CheckForFreeAndErrorElementsInCADPart(entry.Value);
            }
        }
        public Dictionary<int, int> RenumberVisualizationSurfaces(BasePart part, Dictionary<int, HashSet<int>> surfaceIdNodeIds,
                                                                  Dictionary<int, GeomFaceType> faceTypes = null,
                                                                  Dictionary<int, List<int>> nodeIdSurfaceIds = null)
        {
            VisualizationData vis;
            HashSet<int> faceNodeIds;        // node ids of the part surface
            Dictionary<int, int> oldIdNewId = new Dictionary<int, int>();
            int[] newSurfaceIds;
            int[] oldSurfaceIds;
            GeomFaceType[] partFaceTypes;
            int oneSurfCount;
            //
            vis = part.Visualization;
            // Skip wire parts
            if (vis.CellIdsByFace == null) return null;
            //
            newSurfaceIds = new int[vis.CellIdsByFace.Length];
            oldSurfaceIds = new int[vis.CellIdsByFace.Length];
            partFaceTypes = new GeomFaceType[vis.CellIdsByFace.Length];
            Dictionary<int, HashSet<int>> faceIdNodeIds = vis.GetSurfaceIdNodeIds();
            // Prepare a list of surfaces for each node id for netgen ids
            List<int> surfaceIds;
            if (nodeIdSurfaceIds == null)
            {
                nodeIdSurfaceIds = new Dictionary<int, List<int>>();
                foreach (var entry in surfaceIdNodeIds)
                {
                    foreach (var nodeId in entry.Value)
                    {
                        if (nodeIdSurfaceIds.TryGetValue(nodeId, out surfaceIds)) surfaceIds.Add(entry.Key);
                        else nodeIdSurfaceIds.Add(nodeId, new List<int> { entry.Key });
                    }
                }
            }
            // For each part surface
            int foundKey;
            int foundFirstKey;
            int foundSecondKey;
            HashSet<int> surfaceNodeIds;
            for (int i = 0; i < vis.CellIdsByFace.Length; i++)
            {
                faceNodeIds = faceIdNodeIds[i];
                // Find the surface with the same node ids
                foundFirstKey = -1;
                foundSecondKey = -1;
                oneSurfCount = 0;
                //
                foreach (var nodeId in faceNodeIds)
                {
                    if (nodeIdSurfaceIds.TryGetValue(nodeId, out surfaceIds))
                    {
                        // If nodeIdSurfaceIds does not contain a node id, this node id was created during conversion
                        // of first order mesh to second order mesh and does not exist in netgen
                        if (surfaceIds.Count > 0)
                        {
                            foreach (var surfaceId in surfaceIds)
                            {
                                surfaceNodeIds = surfaceIdNodeIds[surfaceId];
                                //
                                if (surfaceNodeIds.Count > 0)
                                {
                                    if (surfaceNodeIds.Count == faceNodeIds.Count &&
                                        surfaceNodeIds.Except(faceNodeIds).Count() == 0)
                                    {
                                        foundFirstKey = surfaceId;
                                        break;
                                    }
                                    else if (surfaceNodeIds.Intersect(faceNodeIds).Count() == surfaceNodeIds.Count())
                                    {
                                        foundSecondKey = surfaceId;
                                        // Do not break, search the rest of the faces for possible firstKey
                                    }
                                }
                            }
                            // if node exists in netgen its surfaces must contain the face
                            break;
                        }
                    }
                }
                //
                // A surface that is not found keeps its place with the kernel id 0, so the surfaces after it keep theirs
                oldSurfaceIds[i] = i;
                if (foundFirstKey != -1 || foundSecondKey != -1)
                {
                    foundKey = foundFirstKey != -1 ? foundFirstKey : foundSecondKey;
                    //
                    newSurfaceIds[i] = foundKey;
                    //
                    oldIdNewId.Add(i, foundKey);
                    //
                    oneSurfCount++;
                }
                //
                if (oneSurfCount == 0)
                {
                    //"RenumberVisualizationSurfaces: the surface to renumber was not found.");
                    if (Debugger.IsAttached) Debugger.Break();
                }
            }
            Array.Sort(newSurfaceIds, oldSurfaceIds);
            // Renumber surfaces
            part.RenumberVisualizationSurfaces(oldSurfaceIds);
            // Invert map
            int[] invertMap = new int[oldSurfaceIds.Length];
            for (int i = 0; i < oldSurfaceIds.Length; i++) invertMap[oldSurfaceIds[i]] = i;
            Dictionary<int, int> tmp = new Dictionary<int, int>();
            foreach (var entry in oldIdNewId) tmp.Add(invertMap[entry.Key], entry.Value);
            oldIdNewId = tmp;
            //
            int faceId;
            if (faceTypes != null)
            {
                for (int i = 0; i < newSurfaceIds.Length; i++)
                {
                    faceId = newSurfaceIds[i];
                    if (faceTypes.ContainsKey(faceId)) partFaceTypes[i] = faceTypes[faceId];
                    else partFaceTypes[i] = GeomFaceType.Unknown;
                }
                part.Visualization.FaceTypes = partFaceTypes;
            }
            // After the sort the entry of a visualization surface holds the id the kernel gave it
            part.Visualization.FaceKernelIds = newSurfaceIds.ToArray();
            //
            return oldIdNewId;
        }
        public void RenumberVisualizationEdges(Dictionary<string, Dictionary<int, HashSet<int>>> partEdgeIdNodeIds,
                                               Dictionary<string, Dictionary<int, int>> partIdNewEdgeIdOldEdgeId = null)
        {
            Dictionary<int, int> newEdgeIdOldEdgeId;
            // For each part
            foreach (var entry in _parts)
            {
                newEdgeIdOldEdgeId = RenumberPartVisualizationEdges(entry.Value, partEdgeIdNodeIds[entry.Key]);
                if (partIdNewEdgeIdOldEdgeId != null && newEdgeIdOldEdgeId != null)
                    partIdNewEdgeIdOldEdgeId.Add(entry.Key, newEdgeIdOldEdgeId);
            }
        }
        public void RenumberVisualizationEdges(Dictionary<int, HashSet<int>> edgeIdNodeIds,
                                               Dictionary<int, GeomCurveType> edgeTypes = null,
                                               Dictionary<string, Dictionary<int, int>> partIdNewEdgeIdOldEdgeId = null)
        {
            // Prepare a list of edges for each node id - speedup
            List<int> edgeIds;
            Dictionary<int, List<int>> nodeIdEdgeIds = new Dictionary<int, List<int>>();
            foreach (var entry in edgeIdNodeIds)
            {
                foreach (var nodeId in entry.Value)
                {
                    if (nodeIdEdgeIds.TryGetValue(nodeId, out edgeIds)) edgeIds.Add(entry.Key);
                    else nodeIdEdgeIds.Add(nodeId, new List<int> { entry.Key });
                }
            }
            // For each part
            Dictionary<int, int> newEdgeIdOldEdgeId;
            foreach (var entry in _parts)
            {
                newEdgeIdOldEdgeId = RenumberPartVisualizationEdges(entry.Value, edgeIdNodeIds, nodeIdEdgeIds, edgeTypes);
                if (partIdNewEdgeIdOldEdgeId != null && newEdgeIdOldEdgeId != null)
                    partIdNewEdgeIdOldEdgeId.Add(entry.Key, newEdgeIdOldEdgeId);
            }
        }
        public Dictionary<int, int> RenumberPartVisualizationEdges(BasePart part,
                                                                   Dictionary<int, HashSet<int>> targetEdgeIdNodeIds,
                                                                   Dictionary<int, List<int>> targetNodeIdEdgeIds = null,
                                                                   Dictionary<int, GeomCurveType> edgeTypes = null)
        {
            VisualizationData vis;
            HashSet<int> edgeNodeIds;       // node ids of the part surface
            Dictionary<int, int> oldIdNewId = new Dictionary<int, int>();
            int[] newEdgeIds;
            int[] oldEdgeIds;
            GeomCurveType[] partEdgeTypes;
            //
            vis = part.Visualization;
            // Skip wire parts
            if (vis.EdgeCellIdsByEdge == null) return null;
            // Prepare a list of edges for each node id for target ids
            List<int> targetEdgeIds;
            if (targetNodeIdEdgeIds == null)
            {
                targetNodeIdEdgeIds = new Dictionary<int, List<int>>();
                foreach (var entry in targetEdgeIdNodeIds)
                {
                    foreach (var nodeId in entry.Value)
                    {
                        if (targetNodeIdEdgeIds.TryGetValue(nodeId, out targetEdgeIds)) targetEdgeIds.Add(entry.Key);
                        else targetNodeIdEdgeIds.Add(nodeId, new List<int> { entry.Key });
                    }
                }
            }
            // Split edges with midpoints
            if (SplitVisualizationEdges(vis, targetEdgeIdNodeIds, targetNodeIdEdgeIds)) ComputeEdgeLengths(part);
            //
            newEdgeIds = new int[vis.EdgeCellIdsByEdge.Length];
            oldEdgeIds = new int[vis.EdgeCellIdsByEdge.Length];
            partEdgeTypes = new GeomCurveType[vis.EdgeCellIdsByEdge.Length];
            Dictionary<int, HashSet<int>> nodeIdsByEdges = vis.GetEdgeIdNodeIds();
            // For each part edge
            int oneEdgeCount;
            int foundKey;
            int foundFirstKey;
            int foundSecondKey;
            HashSet<int> netgenNodeIds;
            foreach (var entry in nodeIdsByEdges)
            {
                edgeNodeIds = entry.Value;
                // Find the surface with the same node ids
                foundFirstKey = -1;
                foundSecondKey = -1;
                oneEdgeCount = 0;
                //
                foreach (var nodeId in edgeNodeIds)
                {
                    if (targetNodeIdEdgeIds.TryGetValue(nodeId, out targetEdgeIds))
                    {
                        // If targetNodeIdEdgeIds does not contain a node id, this node id was created during conversion
                        // of first order mesh to second order mesh and does not exist in target ids
                        if (targetEdgeIds.Count > 0)
                        {
                            foreach (var netgenEdgeId in targetEdgeIds)
                            {
                                netgenNodeIds = targetEdgeIdNodeIds[netgenEdgeId];
                                //
                                if (netgenNodeIds.Count > 0)
                                {
                                    if (netgenNodeIds.Count == edgeNodeIds.Count &&
                                        netgenNodeIds.Except(edgeNodeIds).Count() == 0)
                                    {
                                        foundFirstKey = netgenEdgeId;
                                        break;
                                    }
                                    else if (netgenNodeIds.Intersect(edgeNodeIds).Count() == netgenNodeIds.Count())
                                    {
                                        foundSecondKey = netgenEdgeId;
                                        // Do not break, search the rest of the edges for possible firstKey
                                    }
                                }
                            }
                            // if node exists in target ids its edge must contain the paired edge
                            break;
                        }
                    }
                }
                //
                // An edge that is not found keeps its place with the kernel id 0, so the edges after it keep theirs
                oldEdgeIds[entry.Key] = entry.Key;
                if (foundFirstKey != -1 || foundSecondKey != -1)
                {
                    foundKey = foundFirstKey != -1 ? foundFirstKey : foundSecondKey;
                    //
                    newEdgeIds[entry.Key] = foundKey;
                    //
                    oldIdNewId.Add(entry.Key, foundKey);
                    //
                    oneEdgeCount++;
                }
                //
                if (oneEdgeCount == 0)
                {
                    //"RenumberPartVisualizationEdges: the edge to renumber was not found."
                    //if (Debugger.IsAttached) Debugger.Break();
                }
            }
            //
            Array.Sort(newEdgeIds, oldEdgeIds);
            // Renumber edges
            part.RenumberVisualizationEdges(oldEdgeIds);
            // Invert map
            int[] invertMap = new int[oldEdgeIds.Length];
            for (int i = 0; i < oldEdgeIds.Length; i++) invertMap[oldEdgeIds[i]] = i;
            Dictionary<int, int> tmp = new Dictionary<int, int>();
            foreach (var entry in oldIdNewId) tmp.Add(invertMap[entry.Key], entry.Value);
            oldIdNewId = tmp;
            //
            int edgeId;
            if (edgeTypes != null)
            {
                for (int i = 0; i < newEdgeIds.Length; i++)
                {
                    edgeId = newEdgeIds[i];
                    if (edgeTypes.ContainsKey(edgeId)) partEdgeTypes[i] = edgeTypes[edgeId];
                    else partEdgeTypes[i] = GeomCurveType.Unknown;
                }
                part.Visualization.EdgeTypes = partEdgeTypes;
            }
            // After the sort the entry of a visualization edge holds the id the kernel gave it. The two
            // are not the same number: a kernel edge split by a vertex in its interior becomes several
            // visualization edges that all carry its id, and every edge after them is shifted.
            part.Visualization.EdgeKernelIds = newEdgeIds.ToArray();
            //
            return oldIdNewId;
        }
        private bool SplitVisualizationEdges(VisualizationData visualization, Dictionary<int, HashSet<int>> targetEdgeIdNodeIds,
                                             Dictionary<int, List<int>> targetNodeIdEdgeIds)
        {
            bool edgeFound;
            bool parabolic;
            int[] edgeCellIdsByEdge;
            int[] edgeCell;
            List<int> newEdge = new List<int>();
            List<int> oldEdge = new List<int>();
            List<int[]> newEdges = new List<int[]>();
            List<int> targetEdgeIds;
            HashSet<int> edgeNodeIds;
            HashSet<int> targetEdgeNodeIds;
            HashSet<int> edgeCellHash = new HashSet<int>();
            Dictionary<int, List<int>> edgeSplitTo = new Dictionary<int, List<int>>();
            //
            parabolic = visualization.EdgeCells.Length > 0 && visualization.EdgeCells[0].Length == 3;
            Dictionary<int, HashSet<int>> nodeIdsByEdges = visualization.GetEdgeIdNodeIds();
            // For each edge
            for (int i = 0; i < visualization.EdgeCellIdsByEdge.Length; i++)
            {
                edgeNodeIds = nodeIdsByEdges[i];
                edgeCellIdsByEdge = visualization.EdgeCellIdsByEdge[i];
                //
                edgeFound = false;
                foreach (var nodeId in edgeNodeIds)
                {
                    if (targetNodeIdEdgeIds.TryGetValue(nodeId, out targetEdgeIds))
                    {
                        // If targetNodeIdEdgeIds does not contain a node id, this node id was created during conversion
                        // of first order mesh to second order mesh and does not exist in netgen
                        if (targetEdgeIds.Count > 0)
                        {
                            foreach (var targetEdgeId in targetEdgeIds)
                            {
                                targetEdgeNodeIds = targetEdgeIdNodeIds[targetEdgeId];
                                // All nodes are the same
                                if (targetEdgeNodeIds.Count == edgeNodeIds.Count &&
                                    targetEdgeNodeIds.Except(edgeNodeIds).Count() == 0)
                                {
                                    edgeFound = true;
                                    break;
                                }
                                // Next line is for when the mesh is converted to parabolic outside netgen
                                if (parabolic & targetEdgeNodeIds.Intersect(edgeNodeIds).Count() == targetEdgeNodeIds.Count())
                                {
                                    edgeFound = true;
                                    break;
                                }
                            }
                            // if node exists in target ids its edge must contain the paired edge
                            break;
                        }
                    }
                }
                // Try to find all nodes of the new edge inside the existing edge
                if (!edgeFound)
                {
                    int newEdgeId;
                    edgeFound = false;
                    List<int> newEdgeIds = new List<int>();
                    foreach (var entry in targetEdgeIdNodeIds)
                    {
                        // Check if it is a part of the edge
                        if (entry.Value.IsProperSubsetOf(edgeNodeIds))
                        {
                            newEdge.Clear();
                            oldEdge.Clear();
                            for (int j = 0; j < edgeCellIdsByEdge.Length; j++)
                            {
                                edgeCell = visualization.EdgeCells[edgeCellIdsByEdge[j]];
                                edgeCellHash.Clear();
                                edgeCellHash.UnionWith(edgeCell);
                                // Split edge to oldEdge and newEdge
                                if (edgeCellHash.IsSubsetOf(entry.Value)) oldEdge.Add(edgeCellIdsByEdge[j]);
                                else newEdge.Add(edgeCellIdsByEdge[j]);
                            }
                            // Overwrite the old edge
                            visualization.EdgeCellIdsByEdge[i] = oldEdge.ToArray();
                            // Add the new edge to the new edge list
                            newEdges.Add(newEdge.ToArray());
                            // Get the id for the new edge
                            newEdgeId = visualization.EdgeCellIdsByEdge.Length + newEdges.Count - 1;
                            // Save the new id the edge was split into
                            if (edgeSplitTo.TryGetValue(i, out newEdgeIds)) newEdgeIds.Add(newEdgeId);
                            else edgeSplitTo.Add(i, new List<int>() { newEdgeId });
                            //
                            edgeFound = true;
                            break;
                        }
                    }
                    if (!edgeFound)
                    {
                        int error = 1;
                    }
                }
            }
            // Add new vertices - end points of edges
            int n1;
            int n2;
            HashSet<int> vertices = new HashSet<int>(visualization.VertexNodeIds);
            foreach (var newEdgeEntry in newEdges)
            {
                n1 = visualization.EdgeCells[newEdgeEntry[0]][0];
                n2 = visualization.EdgeCells[newEdgeEntry.Last()][1];
                vertices.Add(n1);
                vertices.Add(n2);
            }
            visualization.VertexNodeIds = vertices.ToArray();
            Array.Sort(visualization.VertexNodeIds);
            // Add new edges to the visualization
            List<int[]> oldEdges = visualization.EdgeCellIdsByEdge.ToList();
            oldEdges.AddRange(newEdges);
            visualization.EdgeCellIdsByEdge = oldEdges.ToArray();
            // Add new edges to the surfaces
            HashSet<int> edgeIdsHash = new HashSet<int>();
            Dictionary<int, HashSet<int>> surfaceIdNewEdgeIds = new Dictionary<int, HashSet<int>>();
            int count = 0;
            if (visualization.FaceCount > 0)
            {
                foreach (int[] edgeIds in visualization.FaceEdgeIds)
                {
                    foreach (int edgeId in edgeIds)
                    {
                        if (edgeSplitTo.ContainsKey(edgeId))
                        {
                            if (surfaceIdNewEdgeIds.TryGetValue(count, out edgeIdsHash))
                            {
                                edgeIdsHash.UnionWith(edgeSplitTo[edgeId]);
                            }
                            else
                            {
                                edgeIdsHash = new HashSet<int>(edgeIds);
                                edgeIdsHash.UnionWith(edgeSplitTo[edgeId]);
                                surfaceIdNewEdgeIds.Add(count, edgeIdsHash);
                            }
                        }
                    }
                    count++;
                }
                foreach (var entry in surfaceIdNewEdgeIds)
                {
                    visualization.FaceEdgeIds[entry.Key] = entry.Value.ToArray();
                }
            }
            // If changes were made return true in order to recompute edge lengths
            return true;
        }
        // Merge and split parts
        public bool ArePartsMergeable(string[] partNames)
        {
            HashSet<PartType> partTypes = new HashSet<PartType>();
            foreach (var partName in partNames) partTypes.Add(_parts[partName].PartType);
            return partTypes.Count == 1;
        }
        private void MergeGeometryParts()
        {
            string name = null;
            int partId = -1;
            BasePart part;
            List<string> mergedPartNames = new List<string>();
            List<int> allNodeIds = new List<int>();
            List<int> allElementIds = new List<int>();
            HashSet<Type> allElementTypes = new HashSet<Type>();
            List<PartType> partTypes = new List<PartType>() { PartType.Shell, PartType.Wire };
            //
            foreach (var partType in partTypes)
            {
                // Clear
                mergedPartNames.Clear();
                allNodeIds.Clear();
                allElementIds.Clear();
                allElementTypes.Clear();
                // Gather all data
                foreach (var entry in _parts)
                {
                    if (mergedPartNames.Count == 0)
                    {
                        name = entry.Key;
                        partId = entry.Value.PartId;
                    }
                    if (entry.Value.PartType == partType)
                    {
                        mergedPartNames.Add(entry.Key);
                        allNodeIds.AddRange(entry.Value.NodeLabels);
                        allElementIds.AddRange(entry.Value.Labels);
                        allElementTypes.UnionWith(entry.Value.ElementTypes);
                    }
                }
                // Remove merged parts
                foreach (var mergedPartName in mergedPartNames) _parts.Remove(mergedPartName);
                // Add merged part
                allNodeIds.Sort();
                allElementIds.Sort();
                //
                part = new GeometryPart(name, partId, allNodeIds.ToArray(), allElementIds.ToArray(), allElementTypes.ToArray());
                _parts.Add(name, part);
                // Renumber element PartIds
                foreach (var elementId in allElementIds) _elements[elementId].PartId = partId;
            }
        }
        public void MergeGeometryParts(string[] partNamesToMerge, out GeometryPart newGeometryPart, out string[] mergedPartNames)
        {
            newGeometryPart = null;
            mergedPartNames = null;
            if (partNamesToMerge == null || partNamesToMerge.Length < 2) return;
            // Find parts to merge
            HashSet<int> allElementIds = new HashSet<int>();
            List<string> mergedPartsList = new List<string>();
            int minId = int.MaxValue;
            BasePart part;
            foreach (string partName in partNamesToMerge)
            {
                if (_parts.TryGetValue(partName, out part) && part is GeometryPart meshPart)
                {
                    mergedPartsList.Add(partName);
                    allElementIds.UnionWith(meshPart.Labels);
                    if (meshPart.PartId < minId) minId = meshPart.PartId;
                }
            }
            if (mergedPartsList.Count == 1) return;
            //
            mergedPartNames = mergedPartsList.ToArray();
            // Hide parts
            HashSet<PartType> geometryPartTypes = new HashSet<PartType>();
            foreach (var partName in mergedPartNames)
            {
                part = _parts[partName];
                part.Visible = false;
                geometryPartTypes.Add(part.PartType);
            }
            if (geometryPartTypes.Count != 1) throw new NotSupportedException();
            // Create new part
            part = CreateBasePartFromElementIds(allElementIds.ToArray());
            //
            newGeometryPart = new GeometryPart(part);
            newGeometryPart.Name = _parts.GetNextNumberedKey("Compound_part");
            newGeometryPart.PartId = minId;
            newGeometryPart.SetPartType(geometryPartTypes.First());
            SetPartColorFromColorTable(newGeometryPart);
            // Renumber elements
            foreach (var elementId in newGeometryPart.Labels) _elements[elementId].PartId = minId;
            // Add new part
            _parts.Add(newGeometryPart.Name, newGeometryPart);
            // Update bounding boxes
            ComputeBoundingBox();
        }
        public void MergeMeshParts(string[] partNamesToMerge, out MeshPart newMeshPart, out string[] mergedPartNames)
        {
            BasePart[] sourceParts = partNamesToMerge.Select(partName => _parts[partName]).ToArray();
            HashSet<int> elementIds = new HashSet<int>();
            for (int i = 0; i < partNamesToMerge.Length; i++) elementIds.UnionWith(_parts[partNamesToMerge[i]].Labels);
            string name = _elementSets.GetNextNumberedKey("parts");
            FeElementSet elementSet = new FeElementSet(name, elementIds.ToArray());
            _elementSets.Add(elementSet.Name, elementSet);
            //
            CreatePartsFromElementSets(new string[] { elementSet.Name }, out BasePart[] modifiedParts, out BasePart[] newParts);
            //
            if (newParts.Length != 1)
                throw new NotSupportedException();
            // Remove parts
            foreach (var partName in partNamesToMerge) _parts.Remove(partName);
            //
            newMeshPart = (MeshPart)newParts[0];
            mergedPartNames = partNamesToMerge;
            //
            CarryGeometryMetadataToMergedPart(sourceParts, newMeshPart);
        }
        /// <summary>
        /// A merged part is drawn again from its elements, so its faces and edges are numbered anew and the
        /// geometry metadata of the parts it was merged from no longer names them. Each face and edge of the
        /// merged part is made of the triangles and segments of one face or edge of a source part, which is
        /// how it is found, and it takes the metadata and the type of that face or edge. Solids, shells and
        /// vertices describe topology the merge has changed, so they are not carried; a face or an edge no
        /// source part had keeps what the mesh recognizes in it.
        /// </summary>
        private void CarryGeometryMetadataToMergedPart(BasePart[] sourceParts, BasePart mergedPart)
        {
            VisualizationData mergedVisualization = mergedPart.Visualization;
            if (mergedVisualization == null || mergedVisualization.Cells == null) return;
            if (!sourceParts.Any(part => part.GeometryMetadata != null && part.Visualization != null)) return;
            //
            Dictionary<string, int[]> sourceFaceByCell = new Dictionary<string, int[]>();
            Dictionary<string, int[]> sourceEdgeByCell = new Dictionary<string, int[]>();
            for (int i = 0; i < sourceParts.Length; i++)
            {
                VisualizationData visualization = sourceParts[i].Visualization;
                if (sourceParts[i].GeometryMetadata == null || visualization?.Cells == null) continue;
                //
                AddCellKeys(visualization.CellIdsByFace, visualization.Cells, i, sourceFaceByCell);
                if (visualization.EdgeCells != null)
                    AddCellKeys(visualization.EdgeCellIdsByEdge, visualization.EdgeCells, i, sourceEdgeByCell);
            }
            // [merged id] -> { source part index, source id }
            int[][] faceSources = FindCellSources(mergedVisualization.CellIdsByFace, mergedVisualization.Cells,
                                                  sourceFaceByCell);
            int[][] edgeSources = mergedVisualization.EdgeCells == null ? new int[0][] :
                                  FindCellSources(mergedVisualization.EdgeCellIdsByEdge,
                                                  mergedVisualization.EdgeCells, sourceEdgeByCell);
            // [source part index] -> source id -> merged id
            Dictionary<int, int>[] faceIds = GetMergedIdsBySourceId(faceSources, sourceParts.Length);
            Dictionary<int, int>[] edgeIds = GetMergedIdsBySourceId(edgeSources, sourceParts.Length);
            //
            GeometryMetadata firstMetadata = sourceParts.First(part => part.GeometryMetadata != null).GeometryMetadata;
            GeometryMetadata metadata = new GeometryMetadata(firstMetadata.FormatVersion,
                                                             firstMetadata.CoordinateSystem,
                                                             firstMetadata.LengthUnit);
            CarryMergedEntities("face", faceSources, sourceParts, faceIds, edgeIds, metadata);
            CarryMergedEntities("edge", edgeSources, sourceParts, faceIds, edgeIds, metadata);
            if (metadata.IsEmpty) return;
            mergedPart.GeometryMetadata = metadata;
            // The types come with the metadata; the rest are recognized from the mesh
            if (mergedVisualization.FaceTypes == null ||
                mergedVisualization.FaceTypes.Length != mergedVisualization.FaceCount)
                DetectPartFaceTypes(mergedPart, true);
            GeomFaceType[] faceTypes = mergedVisualization.FaceTypes;
            GeomCurveType[] edgeTypes = mergedVisualization.EdgeTypes;
            for (int i = 0; i < faceSources.Length; i++)
            {
                GeomFaceType[] sourceTypes = faceSources[i] == null ? null :
                                             sourceParts[faceSources[i][0]].Visualization.FaceTypes;
                if (faceTypes != null && sourceTypes != null && faceSources[i][1] < sourceTypes.Length)
                    faceTypes[i] = sourceTypes[faceSources[i][1]];
            }
            for (int i = 0; i < edgeSources.Length; i++)
            {
                GeomCurveType[] sourceTypes = edgeSources[i] == null ? null :
                                              sourceParts[edgeSources[i][0]].Visualization.EdgeTypes;
                if (edgeTypes != null && sourceTypes != null && i < edgeTypes.Length &&
                    edgeSources[i][1] < sourceTypes.Length)
                    edgeTypes[i] = sourceTypes[edgeSources[i][1]];
            }
        }
        private static string GetCellKey(int[] cell)
        {
            int[] nodeIds = cell.ToArray();
            Array.Sort(nodeIds);
            return string.Join(",", nodeIds);
        }
        private static void AddCellKeys(int[][] cellIdsByItem, int[][] cells, int partIndex,
                                        Dictionary<string, int[]> itemByCell)
        {
            if (cellIdsByItem == null) return;
            for (int itemId = 0; itemId < cellIdsByItem.Length; itemId++)
            {
                foreach (int cellId in cellIdsByItem[itemId])
                    itemByCell[GetCellKey(cells[cellId])] = new int[] { partIndex, itemId };
            }
        }
        private static int[][] FindCellSources(int[][] cellIdsByItem, int[][] cells,
                                               Dictionary<string, int[]> itemByCell)
        {
            if (cellIdsByItem == null) return new int[0][];
            int[][] sources = new int[cellIdsByItem.Length][];
            for (int itemId = 0; itemId < cellIdsByItem.Length; itemId++)
            {
                foreach (int cellId in cellIdsByItem[itemId])
                {
                    if (itemByCell.TryGetValue(GetCellKey(cells[cellId]), out sources[itemId])) break;
                }
            }
            return sources;
        }
        private static Dictionary<int, int>[] GetMergedIdsBySourceId(int[][] sources, int numOfSourceParts)
        {
            Dictionary<int, int>[] mergedIds = new Dictionary<int, int>[numOfSourceParts];
            for (int i = 0; i < numOfSourceParts; i++) mergedIds[i] = new Dictionary<int, int>();
            for (int mergedId = 0; mergedId < sources.Length; mergedId++)
            {
                if (sources[mergedId] == null) continue;
                // The first merged item a source item became names it, which is where the source ended up
                if (!mergedIds[sources[mergedId][0]].ContainsKey(sources[mergedId][1]))
                    mergedIds[sources[mergedId][0]].Add(sources[mergedId][1], mergedId);
            }
            return mergedIds;
        }
        /// <summary>
        /// Copies the entity of each source face or edge under the number of the merged face or edge it
        /// became. Metadata ids are the visualization ids plus one, and an id list the entity carries is
        /// renumbered the same way; an id of a face or an edge the merged part does not have is dropped.
        /// </summary>
        private static void CarryMergedEntities(string kind, int[][] sources, BasePart[] sourceParts,
                                                Dictionary<int, int>[] faceIds, Dictionary<int, int>[] edgeIds,
                                                GeometryMetadata metadata)
        {
            for (int mergedId = 0; mergedId < sources.Length; mergedId++)
            {
                if (sources[mergedId] == null) continue;
                int partIndex = sources[mergedId][0];
                GeometryMetadataEntity sourceEntity =
                    sourceParts[partIndex].GeometryMetadata?.GetEntity(kind, sources[mergedId][1] + 1);
                if (sourceEntity == null) continue;
                //
                GeometryMetadataEntity entity = new GeometryMetadataEntity(kind, mergedId + 1);
                foreach (var entry in sourceEntity.Properties)
                {
                    GeometryMetadataProperty property = entry.Value.DeepCopy();
                    if (entry.Key.EndsWith("_ids"))
                    {
                        Dictionary<int, int> ids = entry.Key == "face_ids" ? faceIds[partIndex] :
                                                   entry.Key == "edge_ids" ? edgeIds[partIndex] : null;
                        if (ids == null || !property.IsNumeric) continue;
                        List<double> mergedIds = new List<double>();
                        foreach (double id in property.NumericValues)
                        {
                            int newId;
                            if (ids.TryGetValue((int)id - 1, out newId)) mergedIds.Add(newId + 1);
                        }
                        if (mergedIds.Count == 0) continue;
                        property = new GeometryMetadataProperty(mergedIds.ToArray());
                    }
                    entity.Properties.Add(entry.Key, property);
                }
                metadata.AddEntity(entity);
            }
        }
        public void MergeResultParts(string[] partNamesToMerge, out ResultPart newResultPart, out string[] mergedParts)
        {
            newResultPart = null;
            mergedParts = null;
            if (partNamesToMerge == null || partNamesToMerge.Length < 2) return;
            // Find parts to merge
            HashSet<int> allElementIds = new HashSet<int>();
            List<string> mergedPartsList = new List<string>();
            int minId = int.MaxValue;
            BasePart part;
            foreach (string partName in partNamesToMerge)
            {
                if (_parts.TryGetValue(partName, out part) && part is ResultPart resultPart)
                {
                    mergedPartsList.Add(partName);
                    allElementIds.UnionWith(resultPart.Labels);
                    if (resultPart.PartId < minId) minId = resultPart.PartId;
                }
            }
            if (mergedPartsList.Count == 1) return;
            //
            mergedParts = mergedPartsList.ToArray();
            // Remove parts
            foreach (var partName in mergedParts) _parts.Remove(partName);
            // Create new part
            part = CreateBasePartFromElementIds(allElementIds.ToArray());
            //
            newResultPart = new ResultPart(part);
            newResultPart.Name = _parts.GetNextNumberedKey("Merged_part");
            newResultPart.PartId = minId;
            SetPartColorFromColorTable(newResultPart);
            // Renumber elements
            foreach (var elementId in newResultPart.Labels) _elements[elementId].PartId = minId;
            // Add new part
            _parts.Add(newResultPart.Name, newResultPart);
            // Update bounding boxes
            ComputeBoundingBox();
        }
        public string[] MapPartsFromMesh(FeMesh mesh, Type resultingPartType, out string[] rebuiltPartNames)
        {
            Dictionary<string, PartMappingEnum> partMappings = GetPartMappings(mesh);
            // Collect the mapped parts and the elements they claim
            HashSet<int> mappedElementIds = new HashSet<int>();
            List<string> copiedPartNames = new List<string>();
            List<string> rebuiltNames = new List<string>();
            foreach (var entry in mesh.Parts)
            {
                if (partMappings[entry.Key] == PartMappingEnum.Copy) copiedPartNames.Add(entry.Key);
                else if (partMappings[entry.Key] == PartMappingEnum.Rebuild) rebuiltNames.Add(entry.Key);
                else continue;
                //
                mappedElementIds.UnionWith(entry.Value.Labels);
            }
            rebuiltPartNames = rebuiltNames.ToArray();
            if (copiedPartNames.Count == 0 && rebuiltNames.Count == 0) return new string[0];
            // The parts of the elements that were not mapped must be collected before the parts are cleared
            List<BasePart> unmappedParts = GetPartsOfUnmappedElements(mappedElementIds, resultingPartType);
            //
            _parts.Clear();
            //
            int maxPartId = 0;
            BasePart part;
            foreach (var entry in mesh.Parts)
            {
                if (partMappings[entry.Key] == PartMappingEnum.Copy) part = entry.Value;
                else if (partMappings[entry.Key] == PartMappingEnum.Rebuild)
                {
                    part = CreateBasePartFromElementIds(entry.Value.Labels, entry.Value.Name);
                    part.Color = entry.Value.Color;
                    part.FillMissingGeometryDataFrom(entry.Value);
                }
                else continue;
                // Convert a base part
                part = ConvertPartType(part, resultingPartType);
                part.PartId = entry.Value.PartId;
                if (part.PartId > maxPartId) maxPartId = part.PartId;
                // Add new part
                _parts.Add(part.Name, part);
            }
            // Add the parts of the elements that were not mapped
            foreach (var unmappedPart in unmappedParts)
            {
                unmappedPart.Name = GetNextFreePartName(unmappedPart.Name);
                unmappedPart.PartId = ++maxPartId;
                //
                _parts.Add(unmappedPart.Name, unmappedPart);
            }
            // Renumber elements
            foreach (var entry in _parts)
            {
                foreach (var elementId in entry.Value.Labels) _elements[elementId].PartId = entry.Value.PartId;
            }
            _visibilityCache = null;
            // Update bounding boxes
            ComputeBoundingBox();
            //
            return copiedPartNames.ToArray();
        }
        private List<BasePart> GetPartsOfUnmappedElements(HashSet<int> mappedElementIds, Type resultingPartType)
        {
            int[] unmappedElementIds;
            BasePart unmappedPart;
            List<BasePart> unmappedParts = new List<BasePart>();
            foreach (var entry in _parts)
            {
                unmappedElementIds = entry.Value.Labels.Except(mappedElementIds).ToArray();
                //
                if (unmappedElementIds.Length == 0) continue;
                else if (unmappedElementIds.Length == entry.Value.Labels.Length) unmappedPart = entry.Value;
                else
                {
                    unmappedPart = CreateBasePartFromElementIds(unmappedElementIds, entry.Value.Name);
                    unmappedPart.Color = entry.Value.Color;
                    unmappedPart = ConvertPartType(unmappedPart, resultingPartType);
                }
                unmappedParts.Add(unmappedPart);
            }
            return unmappedParts;
        }
        private BasePart ConvertPartType(BasePart part, Type resultingPartType)
        {
            if (resultingPartType == typeof(GeometryPart)) return new GeometryPart(part);
            else if (resultingPartType == typeof(MeshPart)) return new MeshPart(part);
            else if (resultingPartType == typeof(ResultPart)) return new ResultPart(part);
            else throw new NotSupportedException();
        }
        private string GetNextFreePartName(string name)
        {
            if (!_parts.ContainsKey(name)) return name;
            //
            int number;
            string baseName = name;
            int index = name.LastIndexOf('-');
            if (index > 0 && int.TryParse(name.Substring(index + 1), out number)) baseName = name.Substring(0, index);
            //
            return _parts.GetNextNumberedKey(baseName);
        }
        /// <summary>
        /// Divides a shell mesh part, whose faces are the faces of its geometry part in their order, into one part for
        /// each sub part and keeps the faces of no sub part in the part. The parts share their nodes where they meet, and
        /// each takes the faces, the edges and their kernel ids of the faces it is made of. When every face belongs to a
        /// sub part the part itself becomes the first of them. Answers the names of the parts the mesh part became.
        /// </summary>
        public string[] SplitShellPartIntoSubParts(string partName, string[] subPartNames, int[] faceSubPartIds,
                                                   VisualizationData geometryVisualization)
        {
            BasePart part = _parts[partName];
            VisualizationData vis = part.Visualization;
            if (vis.CellIdsByFace == null || vis.FaceCount != faceSubPartIds.Length)
                throw new CaeException("The mesh of the part " + partName + " has " + vis.FaceCount + " faces and its " +
                                       "geometry " + faceSubPartIds.Length + ", so its sub-parts cannot be made.");
            // The faces and edges as they are before the parts are made, keyed by their ids plus one, since a face or
            // an edge the renumbering cannot pair is given the key 0
            Dictionary<int, HashSet<int>> faceKeyNodeIds = vis.GetSurfaceIdNodeIds().ToDictionary(entry => entry.Key + 1,
                                                                                                  entry => entry.Value);
            Dictionary<int, HashSet<int>> faceIdElementIds = vis.GetSurfaceIdElementIds();
            Dictionary<int, HashSet<int>> edgeKeyNodeIds = vis.EdgeCellIdsByEdge != null ?
                vis.GetEdgeIdNodeIds().ToDictionary(entry => entry.Key + 1, entry => entry.Value) : null;
            // The faces, and the edges when there are as many, are those of the geometry in their order, so they take
            // the kernel ids of the geometry
            VisualizationData kernelVis = geometryVisualization ?? vis;
            int[] faceKernelIds = kernelVis.FaceKernelIds != null && kernelVis.FaceKernelIds.Length == vis.FaceCount ?
                                  kernelVis.FaceKernelIds.ToArray() : null;
            int edgeCount = vis.EdgeCellIdsByEdge != null ? vis.EdgeCellIdsByEdge.Length : 0;
            int geometryEdgeCount = kernelVis.EdgeCellIdsByEdge != null ? kernelVis.EdgeCellIdsByEdge.Length : 0;
            if (geometryEdgeCount != edgeCount) kernelVis = vis;
            int[] edgeKernelIds = kernelVis.EdgeKernelIds != null && kernelVis.EdgeKernelIds.Length == edgeCount ?
                                  kernelVis.EdgeKernelIds.ToArray() : null;
            Dictionary<int, GeomFaceType> faceTypes = null;
            if (vis.FaceTypes != null && vis.FaceTypes.Length == vis.FaceCount)
            {
                faceTypes = new Dictionary<int, GeomFaceType>();
                for (int i = 0; i < vis.FaceTypes.Length; i++) faceTypes.Add(i + 1, vis.FaceTypes[i]);
            }
            Dictionary<int, GeomCurveType> edgeTypes = null;
            if (vis.EdgeTypes != null && vis.EdgeCellIdsByEdge != null && vis.EdgeTypes.Length == vis.EdgeCellIdsByEdge.Length)
            {
                edgeTypes = new Dictionary<int, GeomCurveType>();
                for (int i = 0; i < vis.EdgeTypes.Length; i++) edgeTypes.Add(i + 1, vis.EdgeTypes[i]);
            }
            //
            HashSet<int>[] subPartElementIds = new HashSet<int>[subPartNames.Length];
            for (int i = 0; i < subPartNames.Length; i++) subPartElementIds[i] = new HashSet<int>();
            bool partKeepsFaces = false;
            for (int i = 0; i < faceSubPartIds.Length; i++)
            {
                if (faceSubPartIds[i] < 0) partKeepsFaces = true;
                else subPartElementIds[faceSubPartIds[i]].UnionWith(faceIdElementIds[i]);
            }
            int partSubPartId = -1;
            if (!partKeepsFaces)
            {
                for (int i = 0; i < subPartNames.Length && partSubPartId < 0; i++)
                {
                    if (subPartElementIds[i].Count > 0) partSubPartId = i;
                }
            }
            //
            List<int> movedSubPartIds = new List<int>();
            List<string> elementSetNames = new List<string>();
            for (int i = 0; i < subPartNames.Length; i++)
            {
                if (i == partSubPartId || subPartElementIds[i].Count == 0) continue;
                //
                string elementSetName = _elementSets.GetNextNumberedKey(Globals.InternalName + "_Shell_sub_part");
                FeElementSet elementSet = new FeElementSet(elementSetName, subPartElementIds[i].ToArray());
                elementSet.Internal = true;
                _elementSets.Add(elementSetName, elementSet);
                elementSetNames.Add(elementSetName);
                movedSubPartIds.Add(i);
            }
            //
            List<string> partNames = new List<string>();
            if (elementSetNames.Count > 0)
            {
                CreatePartsFromElementSets(elementSetNames.ToArray(), out _, out BasePart[] newParts);
                for (int i = 0; i < newParts.Length; i++)
                    RenamePart(newParts[i].Name, subPartNames[movedSubPartIds[i]]);
            }
            if (partSubPartId >= 0) RenamePart(partName, subPartNames[partSubPartId]);
            else partNames.Add(partName);
            partNames.AddRange(movedSubPartIds.Select(id => subPartNames[id]));
            if (partSubPartId >= 0) partNames.Insert(0, subPartNames[partSubPartId]);
            // Each part takes the faces and the edges of the geometry
            foreach (string name in partNames)
            {
                BasePart newPart = _parts[name];
                VisualizationData newVis = newPart.Visualization;
                RenumberVisualizationSurfaces(newPart, faceKeyNodeIds, faceTypes);
                if (newVis.FaceKernelIds != null)
                    newVis.FaceKernelIds = newVis.FaceKernelIds.Select(faceKey => GetKernelIdOfKey(faceKernelIds, faceKey))
                                                               .ToArray();
                if (edgeKeyNodeIds != null && newVis.EdgeCellIdsByEdge != null)
                {
                    RenumberPartVisualizationEdges(newPart, edgeKeyNodeIds, null, edgeTypes);
                    if (newVis.EdgeKernelIds != null)
                        newVis.EdgeKernelIds = newVis.EdgeKernelIds.Select(edgeKey => GetKernelIdOfKey(edgeKernelIds, edgeKey))
                                                                   .ToArray();
                }
                ComputeEdgeLengths(newPart);
                ComputeFaceAreas(newPart);
            }
            return partNames.ToArray();
        }
        private static int GetKernelIdOfKey(int[] kernelIds, int key)
        {
            if (key <= 0) return 0;
            if (kernelIds == null) return key;
            return key - 1 < kernelIds.Length ? kernelIds[key - 1] : 0;
        }
        private void RenamePart(string oldName, string newName)
        {
            if (oldName == newName) return;
            BasePart part = _parts[oldName];
            part.Name = newName;
            _parts.Replace(oldName, newName, part);
        }
        public void SplitSolidCompoundMesh()
        {
            bool found;
            foreach (var entry1 in _parts)
            {
                found = false;
                foreach (var entry2 in _parts)
                {
                    // Find the same part
                    if (entry1.Key == entry2.Key) found = true;
                    // Skip the same part
                    if (!found || entry1.Key == entry2.Key) continue;
                    // Split the parts which share the same nodes
                    SplitSolidCompoundParts(entry1.Value, entry2.Value);
                }
            }
        }
        public void SplitSolidCompoundParts(BasePart part1, BasePart part2)
        {
            HashSet<int> nodeIds1 = new HashSet<int>(part1.NodeLabels);
            HashSet<int> nodeIds2 = new HashSet<int>(part2.NodeLabels);
            nodeIds1.IntersectWith(nodeIds2);
            // Split the parts if they share the same nodes
            if (nodeIds1.Count > 0)
            {
                FeNode oldNode;
                FeNode newNode;
                Dictionary<int, int> newIds = new Dictionary<int, int>();
                // Duplicate shared nodes
                foreach (var nodeId in nodeIds1)
                {
                    oldNode = _nodes[nodeId];
                    newNode = AddNodeByCoor(oldNode.X, oldNode.Y, oldNode.Z);
                    newIds.Add(oldNode.Id, newNode.Id);
                }
                // Renumber element nodes
                int id;
                FeElement element;
                foreach (var elementId in part2.Labels)
                {
                    element = _elements[elementId];
                    for (int i = 0; i < element.NodeIds.Length; i++)
                    {
                        if (newIds.TryGetValue(element.NodeIds[i], out id)) element.NodeIds[i] = id;
                    }
                }
                // Renumber 3D part's node labels
                for (int i = 0; i < part2.NodeLabels.Length; i++)
                {
                    if (newIds.TryGetValue(part2.NodeLabels[i], out id)) part2.NodeLabels[i] = id;
                }
                // Rename visualization cells and edges
                part2.RenumberVisualizationNodes(newIds);
                _visibilityCache = null;    // the part labels were renumbered in place
            }
        }
        //
        // The elements of the element sets are reassigned to a new part id and stripped from the labels
        // of the part they came from before the part that receives them is created. Without this
        // snapshot a throw in between leaves them in no part at all: they keep a part id no part uses,
        // are never drawn, can never be selected in the GUI and are never written to the solver deck,
        // but they stay in the model and in every saved .pmx file and are reported as missing a section
        // assignment on every analysis run.
        public void CreatePartsFromElementSets(string[] elementSetNames, out BasePart[] modifiedParts, out BasePart[] newParts)
        {
            FeElement element;
            FeElementSet elementSet;
            Dictionary<int, int> elementIdPartId = new Dictionary<int, int>();
            Dictionary<string, FeElementSet> consumedElementSets = new Dictionary<string, FeElementSet>();
            foreach (var elementSetName in elementSetNames)
            {
                if (_elementSets.TryGetValue(elementSetName, out elementSet))
                {
                    if (!consumedElementSets.ContainsKey(elementSetName))
                        consumedElementSets.Add(elementSetName, elementSet);
                    //
                    foreach (var elementId in elementSet.Labels)
                    {
                        if (_elements.TryGetValue(elementId, out element) && !elementIdPartId.ContainsKey(elementId))
                            elementIdPartId.Add(elementId, element.PartId);
                    }
                }
            }
            // The existing parts are replaced by new objects and their Labels array is reassigned,
            // so keeping the object and the array reference is enough to undo both
            Dictionary<string, BasePart> existingParts = new Dictionary<string, BasePart>();
            Dictionary<string, int[]> existingPartLabels = new Dictionary<string, int[]>();
            foreach (var entry in _parts)
            {
                existingParts.Add(entry.Key, entry.Value);
                existingPartLabels.Add(entry.Key, entry.Value.Labels);
            }
            //
            try
            {
                CreatePartsFromElementSetsCore(elementSetNames, out modifiedParts, out newParts);
            }
            catch
            {
                RollbackPartsFromElementSets(elementIdPartId, existingParts, existingPartLabels, consumedElementSets);
                throw;
            }
        }
        private void RollbackPartsFromElementSets(Dictionary<int, int> elementIdPartId,
                                                  Dictionary<string, BasePart> existingParts,
                                                  Dictionary<string, int[]> existingPartLabels,
                                                  Dictionary<string, FeElementSet> consumedElementSets)
        {
            // Remove the parts that were created before the failure
            List<string> addedPartNames = new List<string>();
            foreach (var entry in _parts) if (!existingParts.ContainsKey(entry.Key)) addedPartNames.Add(entry.Key);
            foreach (var partName in addedPartNames) _parts.Remove(partName);
            // Restore the replaced parts and their element labels
            foreach (var entry in existingParts)
            {
                entry.Value.Labels = existingPartLabels[entry.Key];
                _parts[entry.Key] = entry.Value;
            }
            // Restore the part id of every reassigned element
            FeElement element;
            foreach (var entry in elementIdPartId)
            {
                if (_elements.TryGetValue(entry.Key, out element)) element.PartId = entry.Value;
            }
            // Restore the element sets that were already consumed
            foreach (var entry in consumedElementSets)
            {
                if (!_elementSets.ContainsKey(entry.Key)) _elementSets.Add(entry.Key, entry.Value);
            }
            //
            ComputeBoundingBox();
        }
        private void CreatePartsFromElementSetsCore(string[] elementSetNames, out BasePart[] modifiedParts,
                                                    out BasePart[] newParts)
        {
            // Get parts from ids
            int maxPartId = -int.MaxValue;
            Dictionary<int, BasePart> partIdNamePairs = new Dictionary<int, BasePart>();
            foreach (var entry in _parts)
            {
                partIdNamePairs.Add(entry.Value.PartId, entry.Value);
                if (entry.Value.PartId > maxPartId) maxPartId = entry.Value.PartId;
            }
            maxPartId++;
            // Get element ids to remove from parts by partIds
            int partId;
            FeElementSet elementSet;
            FeElement element;
            List<string> newPartNames = new List<string>();
            Dictionary<int, List<int>> partIdElementIdsToRemove = new Dictionary<int, List<int>>();
            List<int> elementIds;
            for (int i = 0; i < elementSetNames.Length; i++)
            {
                if (_elementSets.TryGetValue(elementSetNames[i], out elementSet))
                {
                    newPartNames.Add(elementSetNames[i]);
                    //
                    foreach (var elementId in elementSet.Labels)
                    {
                        element = _elements[elementId];
                        partId = element.PartId;
                        //
                        if (partId != -1)   // for contact elements in .cel files
                        {
                            if (partIdElementIdsToRemove.TryGetValue(partId, out elementIds)) elementIds.Add(elementId);
                            else partIdElementIdsToRemove.Add(partId, new List<int>() { elementId });
                        }
                        //
                        element.PartId = maxPartId + i;
                    }
                }
            }
            HashSet<int> vertices = new HashSet<int>();
            // Gather all mesh vertices
            foreach (var partEntry in _parts) vertices.UnionWith(partEntry.Value.Visualization.VertexNodeIds);
            // Modify existing parts
            int count = 0;
            BasePart part;
            BasePart newBasePart;
            GeometryPart newGeometryPart;
            MeshPart newMeshPart;
            ResultPart newResultPart;
            List<FeElement1D> edgeElements = new List<FeElement1D>();
            modifiedParts = new BasePart[partIdElementIdsToRemove.Count];
            foreach (var entry in partIdElementIdsToRemove)
            {
                part = partIdNamePairs[entry.Key];
                part.Labels = part.Labels.Except(entry.Value).ToArray();
                // Overwrite default part name to prevent the search for common nodes with itself. The part keeps its
                // own edges, so the edges it gets here are only the free edges along the elements taken from it
                newBasePart = CreateBasePartFromElementIds(part.Labels, part.Name, -1);
                vertices.UnionWith(newBasePart.Visualization.VertexNodeIds);    // add new vertices
                edgeElements.AddRange(GetLineElementsFromEdges(newBasePart));   // get new free edges
                //
                if (part is GeometryPart gp)
                {
                    newGeometryPart = new GeometryPart(newBasePart);
                    newBasePart = newGeometryPart;
                }
                else if (part is MeshPart mp)
                {
                    newMeshPart = new MeshPart(newBasePart);
                    newMeshPart.CopyActiveElementTypesFrom(mp);
                    newBasePart = newMeshPart;
                }
                else if (part is ResultPart rp)
                {
                    newResultPart = new ResultPart(newBasePart);
                    newBasePart = newResultPart;
                }
                //
                newBasePart.Name = part.Name;
                newBasePart.PartId = part.PartId;
                SetPartColorFromColorTable(newBasePart);
                // Replace part
                _parts[newBasePart.Name] = newBasePart;
                // Keep existing edges
                edgeElements.AddRange(GetLineElementsFromEdges(part));
                ConvertLineFeElementsToEdges(edgeElements, new string[] { newBasePart.Name }, vertices);
                //
                modifiedParts[count++] = newBasePart;
                //
                ComputeVolumeArea(newBasePart); // after convert line elements to edges
            }
            // Create new parts
            count = 0;
            newParts = new BasePart[newPartNames.Count];
            string[] allMeshNames;
            foreach (var newPartName in newPartNames)
            {
                newBasePart = CreateBasePartFromElementIds(_elementSets[newPartName].Labels);
                vertices.UnionWith(newBasePart.Visualization.VertexNodeIds);    // add new vertices
                //
                if (_meshRepresentation == MeshRepresentation.Mesh)
                {
                    newMeshPart = new MeshPart(newBasePart);
                    newBasePart = newMeshPart;
                }
                else if (_meshRepresentation == MeshRepresentation.Results)
                {
                    newResultPart = new ResultPart(newBasePart);
                    newBasePart = newResultPart;
                }
                // Check name
                newBasePart.Name = "From_" + newPartName;
                allMeshNames = GetAllMeshEntityNames();
                if (allMeshNames.Contains(newBasePart.Name))
                    newBasePart.Name = allMeshNames.GetNextNumberedKey(newBasePart.Name);
                //
                newBasePart.PartId = maxPartId + count;
                SetPartColorFromColorTable(newBasePart);
                //
                _parts.Add(newBasePart.Name, newBasePart);
                newParts[count++] = newBasePart;
                // Keep existing edges
                ConvertLineFeElementsToEdges(edgeElements, new string[] { newBasePart.Name }, vertices);
                //
                ComputeVolumeArea(newBasePart); // after convert line elements to edges
            }
            // Remove element sets
            for (int i = 0; i < elementSetNames.Length; i++) _elementSets.Remove(elementSetNames[i]);
            // Update bounding boxes
            ComputeBoundingBox();
        }
        public BasePart CreateBasePartFromElementIds(int[] elementIds, string newPartName = null)
        {
            return CreateBasePartFromElementIds(elementIds, newPartName, Globals.EdgeAngle);
        }
        public BasePart CreateBasePartFromElementIds(int[] elementIds, string newPartName, double edgeAngle)
        {
            HashSet<Type> partElementTypes = new HashSet<Type>();
            HashSet<int> partNodeIds = new HashSet<int>();
            HashSet<int> partElementIds = new HashSet<int>();
            FeElement element;
            for (int i = 0; i < elementIds.Length; i++)
            {
                element = _elements[elementIds[i]];
                partElementIds.Add(element.Id);
                partElementTypes.Add(element.GetType());
                partNodeIds.UnionWith(element.NodeIds);
            }
            //
            if (newPartName == null) newPartName = "Part-from-element-Ids";
            BasePart part = new BasePart(newPartName, -1, partNodeIds.ToArray(),
                                         partElementIds.ToArray(), partElementTypes.ToArray());
            //
            ExtractPartVisualization(part, isCADPart: false, edgeAngle);
            //
            ComputeVolumeArea(part);
            //
            return part;
        }
        // Undoes the partial mesh changes of a build operation that threw before it finished.
        // Nodes and elements are inserted into the mesh before the part that owns them is created,
        // so without this an aborted operation leaves elements that belong to no part. Such elements
        // keep their default PartId of -1, are never drawn, can never be selected in the GUI and are
        // never written to the solver deck, but they stay in the model and in every saved .pmx file,
        // and they are reported as missing a section assignment on every analysis run.
        private void RollbackMeshAdditions(List<int> addedElementIds, List<int> addedNodeIds,
                                           List<string> addedElementSetNames,
                                           int maxElementIdBefore, int maxNodeIdBefore)
        {
            if (addedElementSetNames != null)
                foreach (string name in addedElementSetNames) if (name != null) _elementSets.Remove(name);
            if (addedElementIds != null)
                foreach (int id in addedElementIds) _elements.Remove(id);
            if (addedNodeIds != null)
                foreach (int id in addedNodeIds) _nodes.Remove(id);
            //
            _maxElementId = maxElementIdBefore;
            _maxNodeId = maxNodeIdBefore;
        }
        public void ExtractShellMeshFromSolidPart(int[] selectedFaceIds, bool condenseNodes, bool secondOrder,
                                                   string newPartName, out MeshPart newShellPart)
        {
            int maxElementIdBefore = _maxElementId;
            int maxNodeIdBefore = _maxNodeId;
            List<int> addedElementIds = new List<int>();
            List<int> addedNodeIds = new List<int>();
            try
            {
                ExtractShellMeshFromSolidPartCore(selectedFaceIds, condenseNodes, secondOrder, newPartName,
                                                  addedElementIds, addedNodeIds, out newShellPart);
            }
            catch
            {
                RollbackMeshAdditions(addedElementIds, addedNodeIds, null, maxElementIdBefore, maxNodeIdBefore);
                throw;
            }
        }
        private void ExtractShellMeshFromSolidPartCore(int[] selectedFaceIds, bool condenseNodes, bool secondOrder,
                                                       string newPartName, List<int> newElemIds, List<int> newNodeIds,
                                                       out MeshPart newShellPart)
        {
            // Step 1: Create shell elements from the selected solid faces (faceId = elementId*10 + vtkCellId)
            var nodeMapping = new Dictionary<int, int>();
            // Elements that are still linear after step 1 and must be converted for a second order mesh
            var elemIdsToConvert = new List<int>();
            int nextNodeId = _maxNodeId;
            int nextElemId = _maxElementId;
            //
            foreach (int faceId in selectedFaceIds)
            {
                int elementId = faceId / 10;
                int vtkCellId = faceId % 10;
                FeFaceName faceName = FeElement.FaceNameFromVtkCellId(vtkCellId);
                //
                if (!_elements.TryGetValue(elementId, out FeElement elem) || !(elem is FeElement3D)) continue;
                FeElement3D solidElem = (FeElement3D)elem;
                int[] faceNodeIds = solidElem.GetVtkCellFromFaceName(faceName);
                // The order of the extracted shell is set by the secondOrder flag, not by the order
                // of the source solid. A parabolic face lists its corner nodes first and its midside
                // nodes last, so a linear face is obtained by keeping the first half of the nodes.
                bool faceIsParabolic = faceNodeIds.Length == 6 || faceNodeIds.Length == 8;
                if (faceIsParabolic && !secondOrder)
                {
                    int[] cornerNodeIds = new int[faceNodeIds.Length / 2];
                    Array.Copy(faceNodeIds, cornerNodeIds, cornerNodeIds.Length);
                    faceNodeIds = cornerNodeIds;
                    faceIsParabolic = false;
                }
                //
                int[] shellNodeIds;
                if (condenseNodes)
                {
                    shellNodeIds = faceNodeIds;
                }
                else
                {
                    shellNodeIds = new int[faceNodeIds.Length];
                    for (int i = 0; i < faceNodeIds.Length; i++)
                    {
                        int origId = faceNodeIds[i];
                        if (!nodeMapping.TryGetValue(origId, out int newId))
                        {
                            newId = ++nextNodeId;
                            nodeMapping[origId] = newId;
                            FeNode orig = _nodes[origId];
                            _nodes.Add(newId, new FeNode(newId, orig.X, orig.Y, orig.Z));
                            newNodeIds.Add(newId);
                        }
                        shellNodeIds[i] = newId;
                    }
                }
                //
                int shellElemId = ++nextElemId;
                FeElement shellElem = CreateShellElementFromFaceNodes(shellElemId, shellNodeIds);
                _elements.Add(shellElemId, shellElem);
                newElemIds.Add(shellElemId);
                // A face of a parabolic solid is already parabolic and must not be converted again
                if (secondOrder && !faceIsParabolic) elemIdsToConvert.Add(shellElemId);
            }
            //
            if (newElemIds.Count == 0)
                throw new CaeException("No valid solid faces found for extraction.");
            //
            _maxNodeId = nextNodeId;
            _maxElementId = nextElemId;
            //
            // Convert to parabolic: add midside nodes at edge midpoints and replace elements
            if (elemIdsToConvert.Count > 0)
            {
                var tempElements = new Dictionary<int, FeElement>();
                var tempNodes = new Dictionary<int, FeNode>();
                foreach (int eid in elemIdsToConvert)
                {
                    FeElement el = _elements[eid];
                    tempElements.Add(eid, el);
                    foreach (int nid in el.NodeIds)
                        if (!tempNodes.ContainsKey(nid)) tempNodes.Add(nid, _nodes[nid]);
                }
                //
                LinearToParabolic(ref tempNodes, ref tempElements, _maxNodeId);
                //
                foreach (var entry in tempNodes)
                {
                    if (!_nodes.ContainsKey(entry.Key))
                    {
                        _nodes.Add(entry.Key, entry.Value);
                        newNodeIds.Add(entry.Key);
                        if (entry.Key > _maxNodeId) _maxNodeId = entry.Key;
                    }
                }
                foreach (var entry in tempElements)
                    _elements[entry.Key] = entry.Value;
            }
            //
            // Step 2: Compute next available PartId
            int nextPartId = 1;
            foreach (var entry in _parts)
                if (entry.Value.PartId >= nextPartId) nextPartId = entry.Value.PartId + 1;
            //
            // Step 3: Assign PartId to new elements
            foreach (int eid in newElemIds)
                _elements[eid].PartId = nextPartId;
            //
            // Step 4: Build unique part name
            string[] allNamesArr = GetAllMeshEntityNames();
            HashSet<string> allNames = new HashSet<string>(allNamesArr);
            if (allNames.Contains(newPartName))
                newPartName = allNamesArr.GetNextNumberedKey(newPartName);
            //
            // Step 5: Create MeshPart
            BasePart basePart = CreateBasePartFromElementIds(newElemIds.ToArray(), newPartName);
            newShellPart = new MeshPart(basePart);
            newShellPart.Name = basePart.Name;
            newShellPart.PartId = nextPartId;
            newShellPart.Color = Color.FromArgb(192, 192, 255);
            newShellPart.SurfaceOffset = 1e-5;
            _parts.Add(newShellPart.Name, newShellPart);
        }
        private static FeElement CreateShellElementFromFaceNodes(int id, int[] nodeIds)
        {
            switch (nodeIds.Length)
            {
                case 3: return new LinearTriangleElement(id, nodeIds);
                case 4: return new LinearQuadrilateralElement(id, nodeIds);
                case 6: return new ParabolicTriangleElement(id, nodeIds);
                case 8: return new ParabolicQuadrilateralElement(id, nodeIds);
                default: throw new NotSupportedException("Face with " + nodeIds.Length + " nodes is not supported.");
            }
        }
        // Extrudes a linear shell mesh into solid layers.
        // plyRegions: element-set name per ply (null/empty = all elements in part).
        // plyThicknesses: thickness per ply.
        // startOffset: signed distance along node normals to the first layer bottom
        //   (0 = shell is bottom face, -totalThickness = shell is top face, -totalThickness/2 = mid-plane).
        // Returns the new solid MeshPart; fills plyElementSetNames with one element-set name per ply (null when a ply produced no elements).
        public MeshPart ExtrudeShellMeshFromSections(string shellPartName, string[] plyRegions,
                                                     double[] plyThicknesses, double startOffset,
                                                     string newPartName, bool condenseNodes,
                                                     double condenseTolerance,
                                                     out string[] plyElementSetNames,
                                                     out int condensedNodeCount)
        {
            int maxElementIdBefore = _maxElementId;
            int maxNodeIdBefore = _maxNodeId;
            List<int> addedElementIds = new List<int>();
            List<int> addedNodeIds = new List<int>();
            List<string> addedElementSetNames = new List<string>();
            try
            {
                return ExtrudeShellMeshFromSectionsCore(shellPartName, plyRegions, plyThicknesses, startOffset,
                                                        newPartName, condenseNodes, condenseTolerance,
                                                        addedElementIds, addedNodeIds, addedElementSetNames,
                                                        out plyElementSetNames, out condensedNodeCount);
            }
            catch
            {
                RollbackMeshAdditions(addedElementIds, addedNodeIds, addedElementSetNames,
                                      maxElementIdBefore, maxNodeIdBefore);
                throw;
            }
        }
        private MeshPart ExtrudeShellMeshFromSectionsCore(string shellPartName, string[] plyRegions,
                                                          double[] plyThicknesses, double startOffset,
                                                          string newPartName, bool condenseNodes,
                                                          double condenseTolerance,
                                                          List<int> addedElementIds, List<int> addedNodeIds,
                                                          List<string> addedElementSetNames,
                                                          out string[] plyElementSetNames,
                                                          out int condensedNodeCount)
        {
            int plyCount = plyThicknesses.Length;
            condensedNodeCount = 0;
            //
            if (!_parts.TryGetValue(shellPartName, out BasePart bp) || !(bp is MeshPart))
                throw new CaeException("Shell part not found: " + shellPartName);
            //
            // Build set of element IDs belonging to the shell part
            var shellElemIdSet = new HashSet<int>(bp.Labels);
            //
            // Resolve per-ply element sets (intersected with the shell part elements)
            var plyElemSets = new HashSet<int>[plyCount];
            for (int i = 0; i < plyCount; i++)
            {
                if (string.IsNullOrEmpty(plyRegions[i]))
                {
                    plyElemSets[i] = new HashSet<int>(shellElemIdSet);
                }
                else if (_elementSets.TryGetValue(plyRegions[i], out FeElementSet elSet))
                {
                    HashSet<int> regionElemIds;
                    if (elSet.CreatedFromParts)
                    {
                        regionElemIds = new HashSet<int>();
                        foreach (int partId in elSet.Labels)
                        {
                            BasePart rp = GetPartFromId(partId);
                            if (rp != null) regionElemIds.UnionWith(rp.Labels);
                        }
                    }
                    else
                    {
                        regionElemIds = new HashSet<int>(elSet.Labels);
                    }
                    plyElemSets[i] = new HashSet<int>(regionElemIds.Intersect(shellElemIdSet));
                }
                else
                {
                    plyElemSets[i] = new HashSet<int>();
                }
            }
            //
            // Accumulate element normals per corner node only (weighted sum → average direction).
            // Parabolic shells (6-node tri, 8-node quad) use their first 3/4 corner nodes.
            var nodeNormalAcc = new Dictionary<int, double[]>();
            foreach (int eid in shellElemIdSet)
            {
                if (!_elements.TryGetValue(eid, out FeElement elem)) continue;
                double[] n = ComputeShellElementNormal(elem);
                if (n == null) continue;
                int[] sn = elem.NodeIds;
                int cc = ShellCornerCount(sn.Length);
                if (cc == 0) continue;
                for (int j = 0; j < cc; j++)
                {
                    int nid = sn[j];
                    if (!nodeNormalAcc.TryGetValue(nid, out double[] acc))
                    {
                        acc = new double[3];
                        nodeNormalAcc[nid] = acc;
                    }
                    acc[0] += n[0]; acc[1] += n[1]; acc[2] += n[2];
                }
            }
            // Normalize averaged normals
            foreach (double[] acc in nodeNormalAcc.Values)
            {
                double len = Math.Sqrt(acc[0] * acc[0] + acc[1] * acc[1] + acc[2] * acc[2]);
                if (len > 1e-15) { acc[0] /= len; acc[1] /= len; acc[2] /= len; }
            }
            //
            // Compute cumulative z-offsets for each of the (plyCount+1) layer boundaries
            double[] layerOffsets = new double[plyCount + 1];
            layerOffsets[0] = startOffset;
            for (int i = 0; i < plyCount; i++)
                layerOffsets[i + 1] = layerOffsets[i] + plyThicknesses[i];
            //
            // Create one new node per (layer boundary × shell node) — shared between plies
            int nextNodeId = _maxNodeId;
            var layerNodes = new Dictionary<int, int>[plyCount + 1]; // [layer][origNodeId] = newNodeId
            for (int lyr = 0; lyr <= plyCount; lyr++)
            {
                layerNodes[lyr] = new Dictionary<int, int>();
                double dz = layerOffsets[lyr];
                foreach (var kv in nodeNormalAcc)
                {
                    int origId = kv.Key;
                    FeNode orig = _nodes[origId];
                    double[] nrm = kv.Value;
                    int newId = ++nextNodeId;
                    _nodes.Add(newId, new FeNode(newId,
                        orig.X + nrm[0] * dz,
                        orig.Y + nrm[1] * dz,
                        orig.Z + nrm[2] * dz));
                    addedNodeIds.Add(newId);
                    layerNodes[lyr][origId] = newId;
                }
            }
            _maxNodeId = nextNodeId;
            //
            // Create solid elements per ply
            int nextElemId = _maxElementId;
            var allNewElemIds = new List<int>();
            var plyNewElemIds = new List<int>[plyCount];
            for (int i = 0; i < plyCount; i++) plyNewElemIds[i] = new List<int>();
            //
            for (int plyIdx = 0; plyIdx < plyCount; plyIdx++)
            {
                var botLayer = layerNodes[plyIdx];
                var topLayer = layerNodes[plyIdx + 1];
                foreach (int shellEid in plyElemSets[plyIdx])
                {
                    if (!_elements.TryGetValue(shellEid, out FeElement shellElem)) continue;
                    int[] sn = shellElem.NodeIds;
                    // Accept linear (3,4 nodes) and parabolic (6,8 nodes) shells.
                    // Parabolic shells are extruded using corner nodes only → linear solid.
                    int cc = ShellCornerCount(sn.Length);
                    if (cc == 0) continue;
                    if (!botLayer.ContainsKey(sn[0]) || !botLayer.ContainsKey(sn[1]) ||
                        !botLayer.ContainsKey(sn[2])) continue;
                    if (cc == 4 && (!botLayer.ContainsKey(sn[3]))) continue;
                    //
                    int newEid = ++nextElemId;
                    FeElement solidElem;
                    if (cc == 3)
                    {
                        solidElem = new LinearWedgeElement(newEid, new int[]
                        {
                            botLayer[sn[0]], botLayer[sn[1]], botLayer[sn[2]],
                            topLayer[sn[0]], topLayer[sn[1]], topLayer[sn[2]]
                        });
                    }
                    else
                    {
                        solidElem = new LinearHexaElement(newEid, new int[]
                        {
                            botLayer[sn[0]], botLayer[sn[1]], botLayer[sn[2]], botLayer[sn[3]],
                            topLayer[sn[0]], topLayer[sn[1]], topLayer[sn[2]], topLayer[sn[3]]
                        });
                    }
                    _elements.Add(newEid, solidElem);
                    addedElementIds.Add(newEid);
                    allNewElemIds.Add(newEid);
                    plyNewElemIds[plyIdx].Add(newEid);
                }
            }
            _maxElementId = nextElemId;
            //
            if (allNewElemIds.Count == 0)
                throw new CaeException("No solid elements were created. Check that composite layup ply regions reference elements in this part.");
            //
            // Assign a new unique part ID
            int nextPartId = 1;
            foreach (var entry in _parts)
                if (entry.Value.PartId >= nextPartId) nextPartId = entry.Value.PartId + 1;
            foreach (int eid in allNewElemIds)
                _elements[eid].PartId = nextPartId;
            //
            // Ensure unique part name
            string[] allNamesArr = GetAllMeshEntityNames();
            var allNames = new HashSet<string>(allNamesArr);
            if (allNames.Contains(newPartName))
                newPartName = allNamesArr.GetNextNumberedKey(newPartName);
            allNames.Add(newPartName);
            //
            // Create per-ply element sets in the mesh
            plyElementSetNames = new string[plyCount];
            for (int i = 0; i < plyCount; i++)
            {
                if (plyNewElemIds[i].Count == 0) { plyElementSetNames[i] = null; continue; }
                string setName = newPartName + "-Ply-" + (i + 1);
                while (allNames.Contains(setName)) setName += "_1";
                _elementSets.Add(setName, new FeElementSet(setName, plyNewElemIds[i].ToArray()));
                addedElementSetNames.Add(setName);
                plyElementSetNames[i] = setName;
                allNames.Add(setName);
            }
            //
            // Condense boundary nodes with adjacent active parts (if requested)
            if (condenseNodes && condenseTolerance > 0)
            {
                // Collect node IDs from all other active parts (not the source shell, not the new solid)
                var otherNodeIds = new HashSet<int>();
                foreach (var kv in _parts)
                {
                    if (kv.Key == shellPartName || !kv.Value.Active) continue;
                    foreach (int eid in kv.Value.Labels)
                    {
                        if (_elements.TryGetValue(eid, out FeElement el))
                            foreach (int nid in el.NodeIds) otherNodeIds.Add(nid);
                    }
                }
                if (otherNodeIds.Count > 0)
                {
                    // Build spatial grid from "other" nodes
                    double cellSize = condenseTolerance * 1.0001;
                    var grid = new Dictionary<long, List<int>>();
                    foreach (int nid in otherNodeIds)
                    {
                        if (!_nodes.TryGetValue(nid, out FeNode on)) continue;
                        long key = ExtrudeCellKey(
                            (int)Math.Floor(on.X / cellSize),
                            (int)Math.Floor(on.Y / cellSize),
                            (int)Math.Floor(on.Z / cellSize));
                        if (!grid.TryGetValue(key, out List<int> list))
                        { list = new List<int>(); grid[key] = list; }
                        list.Add(nid);
                    }
                    // Collect new solid node IDs
                    var newSolidNodeIds = new HashSet<int>();
                    foreach (int eid in allNewElemIds)
                        if (_elements.TryGetValue(eid, out FeElement el))
                            foreach (int nid in el.NodeIds) newSolidNodeIds.Add(nid);
                    // Find nearest other-part node within tolerance for each new node
                    double tol2 = condenseTolerance * condenseTolerance;
                    var remap = new Dictionary<int, int>();
                    foreach (int nid in newSolidNodeIds)
                    {
                        if (!_nodes.TryGetValue(nid, out FeNode n)) continue;
                        int cx = (int)Math.Floor(n.X / cellSize);
                        int cy = (int)Math.Floor(n.Y / cellSize);
                        int cz = (int)Math.Floor(n.Z / cellSize);
                        int bestId = -1;
                        double bestDist2 = double.MaxValue;
                        for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            long key = ExtrudeCellKey(cx + dx, cy + dy, cz + dz);
                            if (!grid.TryGetValue(key, out List<int> list)) continue;
                            foreach (int otherId in list)
                            {
                                if (!_nodes.TryGetValue(otherId, out FeNode o)) continue;
                                double d2 = (n.X - o.X) * (n.X - o.X)
                                          + (n.Y - o.Y) * (n.Y - o.Y)
                                          + (n.Z - o.Z) * (n.Z - o.Z);
                                if (d2 <= tol2 && d2 < bestDist2) { bestDist2 = d2; bestId = otherId; }
                            }
                        }
                        if (bestId >= 0) remap[nid] = bestId;
                    }
                    // Apply remap to all new solid elements
                    foreach (int eid in allNewElemIds)
                    {
                        if (!_elements.TryGetValue(eid, out FeElement el)) continue;
                        int[] ids = el.NodeIds;
                        for (int i = 0; i < ids.Length; i++)
                            if (remap.TryGetValue(ids[i], out int mappedId)) ids[i] = mappedId;
                    }
                    // Remove condensed (now-duplicate) nodes
                    foreach (int nid in remap.Keys) _nodes.Remove(nid);
                    condensedNodeCount = remap.Count;
                }
            }
            //
            // Build MeshPart
            BasePart basePart = CreateBasePartFromElementIds(allNewElemIds.ToArray(), newPartName);
            MeshPart newSolidPart = new MeshPart(basePart);
            newSolidPart.Name = basePart.Name;
            newSolidPart.PartId = nextPartId;
            newSolidPart.Color = Color.FromArgb(192, 255, 192);
            _parts.Add(newSolidPart.Name, newSolidPart);
            return newSolidPart;
        }
        // Returns 3 for tri-based (3 or 6 nodes), 4 for quad-based (4 or 8 nodes), 0 for unsupported.
        private static int ShellCornerCount(int nodeCount)
        {
            if (nodeCount == 3 || nodeCount == 6) return 3;
            if (nodeCount == 4 || nodeCount == 8) return 4;
            return 0;
        }
        // Encodes a 3-int cell index into a long key for the condensation spatial grid.
        // Supports ±2^20 (~1M) cells per axis; at 0.01 tolerance that covers ±10 000 model units.
        private static long ExtrudeCellKey(int cx, int cy, int cz)
        {
            const long OFF = 1L << 20;
            const long MASK = (1L << 21) - 1;
            return (((long)cx + OFF) & MASK) << 42
                 | (((long)cy + OFF) & MASK) << 21
                 | (((long)cz + OFF) & MASK);
        }
        private double[] ComputeShellElementNormal(FeElement elem)
        {
            int[] ids = elem.NodeIds;
            if (ids.Length < 3) return null;
            FeNode n0 = _nodes[ids[0]], n1 = _nodes[ids[1]], n2 = _nodes[ids[2]];
            double ax = n1.X - n0.X, ay = n1.Y - n0.Y, az = n1.Z - n0.Z;
            double bx = n2.X - n0.X, by = n2.Y - n0.Y, bz = n2.Z - n0.Z;
            double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
            double len = Math.Sqrt(cx * cx + cy * cy + cz * cz);
            if (len < 1e-15) return null;
            return new double[] { cx / len, cy / len, cz / len };
        }
        public BasePart[] CreateBasePartsByTypeFromElementIds(int[] elementIds, bool onlyVisible = false)
        {
            HashSet<Type>[] partElementTypes = new HashSet<Type>[3];
            HashSet<int>[] partNodeIds = new HashSet<int>[3];
            HashSet<int>[] partElementIds = new HashSet<int>[3];
            for (int i = 0; i < 3; i++)
            {
                partElementTypes[i] = new HashSet<Type>();
                partNodeIds[i] = new HashSet<int>();
                partElementIds[i] = new HashSet<int>();
            }
            //
            int index;
            FeElement element;
            // Array for speed optimization
            bool[] partVisible = null;
            if (onlyVisible)
            {
                partVisible = new bool[GetMaxPartId() + 1];
                foreach (var entry in _parts)
                    if (entry.Value.Active && entry.Value.Visible) partVisible[entry.Value.PartId] = true;
            }
            for (int i = 0; i < elementIds.Length; i++)
            {
                element = _elements[elementIds[i]];
                if (onlyVisible && !partVisible[element.PartId]) continue;
                //
                if (element is FeElement3D) index = 0;
                else if (element is FeElement2D) index = 1;
                else if (element is FeElement1D) index = 2;
                else throw new NotSupportedException();
                //
                partElementIds[index].Add(element.Id);
                partElementTypes[index].Add(element.GetType());
                partNodeIds[index].UnionWith(element.NodeIds);
            }
            BasePart part;
            List<BasePart> parts = new List<BasePart>();
            if (partElementIds[0].Count > 0)
            {
                part = new BasePart("Part-3D-from-element-Ids", -1, partNodeIds[0].ToArray(),
                                    partElementIds[0].ToArray(), partElementTypes[0].ToArray());
                parts.Add(part);
            }
            if (partElementIds[1].Count > 0)
            {
                part = new BasePart("Part-2D-from-element-Ids", -1, partNodeIds[1].ToArray(),
                                    partElementIds[1].ToArray(), partElementTypes[1].ToArray());
                parts.Add(part);
            }
            if (partElementIds[2].Count > 0)
            {
                part = new BasePart("Part-1D-from-element-Ids", -1, partNodeIds[2].ToArray(),
                                    partElementIds[2].ToArray(), partElementTypes[2].ToArray());
                parts.Add(part);
            }
            //
            foreach (var newPart in parts) ExtractPartVisualization(newPart, isCADPart: false, Globals.EdgeAngle);
            //
            return parts.ToArray();
        }
        public GeometryPart CreateGeometryPartFromElementIds(int[] elementIds)
        {
            HashSet<Type> partElementTypes = new HashSet<Type>();
            HashSet<int> partNodeIds = new HashSet<int>();
            HashSet<int> partElementIds = new HashSet<int>();
            FeElement element;
            for (int i = 0; i < elementIds.Length; i++)
            {
                element = _elements[elementIds[i]];
                partElementIds.Add(element.Id);
                partElementTypes.Add(element.GetType());
                partNodeIds.UnionWith(element.NodeIds);
            }
            GeometryPart part = new GeometryPart("Part-from-element-Ids", -1, partNodeIds.ToArray(),
                                                 partElementIds.ToArray(), partElementTypes.ToArray());
            //
            ExtractPartVisualization(part, isCADPart: false, Globals.EdgeAngle);
            //
            return part;
        }
        private FeElement1D[] GetLineElementsFromEdges(BasePart part)
        {
            VisualizationData vis = part.Visualization;
            FeElement1D[] edgeElements = new FeElement1D[vis.EdgeCells.Length];
            for (int i = 0; i < vis.EdgeCells.Length; i++)
            {
                edgeElements[i] = new LinearBeamElement(i, vis.EdgeCells[i]);
            }
            return edgeElements;
        }
        //
        public void ConvertLineFeElementsToEdges(HashSet<int> vertexNodeIds = null, bool checkForErrors = false,
                                                 string partName = null)
        {
            // Create a list of all 1D elements
            List<FeElement1D> edgeElements = new List<FeElement1D>();
            foreach (var entry in _elements)
            {
                if (entry.Value is FeElement1D element1D) edgeElements.Add(element1D);
            }
            //
            string[] partNames;
            if (partName != null) partNames = new string[] { partName };
            else partNames = _parts.Keys.ToArray();
            //
            ConvertLineFeElementsToEdges(edgeElements, partNames, vertexNodeIds, checkForErrors);
        }
        public void ConvertLineFeElementsToEdges(List<FeElement1D> edgeElements, string[] partNames,
                                                 HashSet<int> vertexNodeIds = null, bool checkForErrors = false)
        {
            bool add;
            int n1;
            int[] key;
            int[][] cells;
            int[][] cellEdges;
            BasePart part;
            List<int> cellIds;
            List<int[]> edgeCells = new List<int[]>();
            CompareIntArray comparer = new CompareIntArray();
            HashSet<int[]> sortedEdgeCells = new HashSet<int[]>(comparer);    // to be unique
            Dictionary<int, List<int>> nodeCellIds = new Dictionary<int, List<int>>();
            // For each part
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                //
                if (part.PartType == PartType.Solid
                    || part.PartType == PartType.SolidAsShell
                    || part.PartType == PartType.Shell)
                {
                    // Build a map of cellIds connected to each node
                    cells = part.Visualization.Cells;
                    nodeCellIds.Clear();
                    for (int i = 0; i < cells.Length; i++)
                    {
                        foreach (var nodeId in cells[i])
                        {
                            if (nodeCellIds.TryGetValue(nodeId, out cellIds)) cellIds.Add(i);
                            else nodeCellIds.Add(nodeId, new List<int>() { i });
                        }
                    }
                    //
                    edgeCells.Clear();
                    sortedEdgeCells.Clear();
                    // For each LinearFeElement find a cell edge
                    foreach (var element in edgeElements)
                    {
                        n1 = element.NodeIds[0];
                        // Get neighbouring cells
                        if (nodeCellIds.TryGetValue(n1, out cellIds))
                        {
                            foreach (var cellId in cellIds)
                            {
                                // Get linear or parabolic cell edge and compare it to LinearFeElement
                                cellEdges = GetVisualizationEdgeCells(cells[cellId], ElementFaceType.Face);
                                // Check all cell edges
                                foreach (var cellEdge in cellEdges)
                                {
                                    add = true;
                                    // Check all LinearFeElement nodeIds
                                    foreach (var nodeId in element.NodeIds)
                                    {
                                        if (!cellEdge.Contains(nodeId))
                                        {
                                            add = false;
                                            break;
                                        }
                                    }
                                    if (add)
                                    {
                                        key = cellEdge.ToArray();
                                        Array.Sort(key);
                                        if (sortedEdgeCells.Add(key)) edgeCells.Add(cellEdge);
                                    }
                                }
                            }
                        }
                    }
                    //
                    part.Visualization.EdgeCells = edgeCells.ToArray();
                    //
                    SplitVisualizationEdgesAndFaces(part, vertexNodeIds);
                    //
                    if (checkForErrors) CheckForFreeAndErrorElementsInCADPart(part);
                }
                else if (part.PartType == PartType.Wire)
                {
                    SplitEdgesByVertices(part, vertexNodeIds);
                }
            }
        }
        public void SetPartVisualizationModelEdges(BasePart part,
                                                   Dictionary<int, List<int[]>> edgeIdEdgeCells)
        {
            if (part == null) throw new ArgumentNullException(nameof(part));
            if (edgeIdEdgeCells == null)
                throw new ArgumentNullException(nameof(edgeIdEdgeCells));
            if (part.Visualization == null || part.Visualization.Cells == null)
                throw new CaeException("The mesh part does not contain visualization cells.");
            //
            List<int[]> allEdgeCells = new List<int[]>();
            int[][] edgeCellIdsByEdge = new int[edgeIdEdgeCells.Count][];
            HashSet<(int, int)> usedEdgeKeys = new HashSet<(int, int)>();
            HashSet<int> vertexNodeIds = new HashSet<int>();
            for (int edgeId = 0; edgeId < edgeCellIdsByEdge.Length; edgeId++)
            {
                if (!edgeIdEdgeCells.TryGetValue(edgeId, out List<int[]> edgeCells) ||
                    edgeCells == null || edgeCells.Count == 0)
                    throw new CaeException("Model edge " + edgeId + " does not contain any mesh segments.");
                List<int[]> orderedEdgeCells = OrderVisualizationModelEdgeCells(edgeId, edgeCells);
                int[] ids = new int[orderedEdgeCells.Count];
                for (int i = 0; i < orderedEdgeCells.Count; i++)
                {
                    int[] edgeCell = orderedEdgeCells[i];
                    if (!_nodes.ContainsKey(edgeCell[0]) || !_nodes.ContainsKey(edgeCell[1]) ||
                        (edgeCell.Length == 3 && !_nodes.ContainsKey(edgeCell[2])))
                        throw new CaeException("A recovered model edge references a missing mesh node.");
                    (int, int) key = edgeCell[0] < edgeCell[1]
                                   ? (edgeCell[0], edgeCell[1]) : (edgeCell[1], edgeCell[0]);
                    if (!usedEdgeKeys.Add(key))
                        throw new CaeException("A mesh segment was assigned to more than one model edge.");
                    ids[i] = allEdgeCells.Count;
                    allEdgeCells.Add(edgeCell);
                }
                edgeCellIdsByEdge[edgeId] = ids;
                if (orderedEdgeCells[0][0] != orderedEdgeCells[orderedEdgeCells.Count - 1][1])
                {
                    vertexNodeIds.Add(orderedEdgeCells[0][0]);
                    vertexNodeIds.Add(orderedEdgeCells[orderedEdgeCells.Count - 1][1]);
                }
            }
            // Preserve the supplied edge order. It is the original zero-based model-edge order from the
            // triangular pre-pass and therefore also the geometry edge order used by PrePoMax selections.
            VisualizationData visualization = part.Visualization;
            visualization.EdgeCells = allEdgeCells.ToArray();
            visualization.EdgeCellIdsByEdge = edgeCellIdsByEdge;
            visualization.VertexNodeIds = vertexNodeIds.OrderBy(id => id).ToArray();
            visualization.EdgeTypes = null;
            visualization.FaceTypes = null;
            ComputeEdgeLengths(part);
            SplitVisualizationFacesByEdges(part);
            ComputeFaceAreas(part);
        }
        private static List<int[]> OrderVisualizationModelEdgeCells(int edgeId, List<int[]> edgeCells)
        {
            Dictionary<int, List<int>> nodeIdEdgeCellIds = new Dictionary<int, List<int>>();
            for (int i = 0; i < edgeCells.Count; i++)
            {
                int[] edgeCell = edgeCells[i];
                if (edgeCell == null || (edgeCell.Length != 2 && edgeCell.Length != 3) ||
                    edgeCell[0] == edgeCell[1])
                    throw new CaeException("Model edge " + edgeId + " contains an invalid mesh segment.");
                for (int j = 0; j < 2; j++)
                {
                    int nodeId = edgeCell[j];
                    if (nodeIdEdgeCellIds.TryGetValue(nodeId, out List<int> cellIds)) cellIds.Add(i);
                    else nodeIdEdgeCellIds.Add(nodeId, new List<int>() { i });
                }
            }
            if (nodeIdEdgeCellIds.Values.Any(ids => ids.Count > 2))
                throw new CaeException("Model edge " + edgeId + " branches in the recovered mesh.");
            int[] endNodeIds = nodeIdEdgeCellIds.Where(entry => entry.Value.Count == 1)
                                                .Select(entry => entry.Key).OrderBy(id => id).ToArray();
            if (endNodeIds.Length != 0 && endNodeIds.Length != 2)
                throw new CaeException("Model edge " + edgeId + " is not a continuous path.");
            int startNodeId = endNodeIds.Length == 2 ? endNodeIds[0] : nodeIdEdgeCellIds.Keys.Min();
            int currentNodeId = startNodeId;
            bool[] used = new bool[edgeCells.Count];
            List<int[]> ordered = new List<int[]>();
            for (int i = 0; i < edgeCells.Count; i++)
            {
                int nextCellId = -1;
                int nextNodeId = Int32.MaxValue;
                foreach (int cellId in nodeIdEdgeCellIds[currentNodeId])
                {
                    if (used[cellId]) continue;
                    int[] candidate = edgeCells[cellId];
                    int otherNodeId = candidate[0] == currentNodeId ? candidate[1] : candidate[0];
                    if (otherNodeId < nextNodeId)
                    {
                        nextCellId = cellId;
                        nextNodeId = otherNodeId;
                    }
                }
                if (nextCellId == -1)
                    throw new CaeException("Model edge " + edgeId + " contains disconnected mesh segments.");
                int[] orderedCell = edgeCells[nextCellId].ToArray();
                if (orderedCell[0] != currentNodeId)
                {
                    int tmp = orderedCell[0];
                    orderedCell[0] = orderedCell[1];
                    orderedCell[1] = tmp;
                }
                ordered.Add(orderedCell);
                used[nextCellId] = true;
                currentNodeId = orderedCell[1];
            }
            if ((endNodeIds.Length == 2 && currentNodeId != endNodeIds[1]) ||
                (endNodeIds.Length == 0 && currentNodeId != startNodeId))
                throw new CaeException("Model edge " + edgeId + " is not a continuous path.");
            return ordered;
        }
        public void ConvertEdgeNodesToEdges(BasePart part, Dictionary<int, HashSet<int>> edgeIdNodeIds)
        {
            int[] key;
            int[][] cells;
            int[][] cellEdges;
            List<int> cellIds;
            List<int[]> allEdgeCells = new List<int[]>();
            CompareIntArray comparer = new CompareIntArray();
            HashSet<int[]> sortedEdgeCells = new HashSet<int[]>(comparer);    // to be unique
            Dictionary<int, List<int>> nodeCellIds = new Dictionary<int, List<int>>();
            //
            if (part.PartType == PartType.Solid || part.PartType == PartType.SolidAsShell || part.PartType == PartType.Shell)
            {
                // Build a map of cellIds connected to each node
                cells = part.Visualization.Cells;
                nodeCellIds.Clear();
                for (int i = 0; i < cells.Length; i++)
                {
                    foreach (var nodeId in cells[i])
                    {
                        if (nodeCellIds.TryGetValue(nodeId, out cellIds)) cellIds.Add(i);
                        else nodeCellIds.Add(nodeId, new List<int>() { i });
                    }
                }
                //
                allEdgeCells.Clear();
                sortedEdgeCells.Clear();
                // For each edge find a cell edges
                foreach (var edgeEntry in edgeIdNodeIds)
                {
                    foreach (var nodeId in edgeEntry.Value)
                    {
                        // Get neighbouring cells
                        if (nodeCellIds.TryGetValue(nodeId, out cellIds))
                        {
                            foreach (var cellId in cellIds)
                            {
                                // Get linear or parabolic cell edge and compare it to edge nodes
                                cellEdges = GetVisualizationEdgeCells(cells[cellId], ElementFaceType.Face);
                                // Check all cell edges
                                foreach (var cellEdge in cellEdges)
                                {
                                    if (edgeEntry.Value.Intersect(cellEdge).Count() == cellEdge.Length)
                                    {
                                        key = cellEdge.ToArray();
                                        Array.Sort(key);
                                        if (sortedEdgeCells.Add(key)) allEdgeCells.Add(cellEdge);
                                    }
                                }
                            }
                        }
                    }
                }
                //
                part.Visualization.EdgeCells = allEdgeCells.ToArray();
                //
                SplitVisualizationEdgesAndFaces(part);
            }
        }
        //
        public int[] GetAllPartIds()
        {
            List<int> partIds = new List<int>();
            foreach (var entry in _parts) partIds.Add(entry.Value.PartId);
            return partIds.ToArray();
        }
        public int GetMaxPartId()
        {
            // Find the max part id
            int maxId = -1;
            foreach (var entry in _parts)
            {
                if (entry.Value.PartId > maxId)
                {
                    maxId = entry.Value.PartId;
                }
            }
            return maxId;
        }
        public int[] GetVisiblePartIds()
        {
            // Find the part
            List<int> ids = new List<int>();
            foreach (var entry in _parts)
            {
                if (entry.Value.Active && entry.Value.Visible) ids.Add(entry.Value.PartId);
            }
            return ids.ToArray();
        }
        public int[] GetActivePartIds()
        {
            List<int> ids = new List<int>();
            foreach (var entry in _parts)
            {
                if (entry.Value.Active) ids.Add(entry.Value.PartId);
            }
            return ids.ToArray();
        }
        public string[] GetVisibleAndActivePartNames()
        {
            // Find the part
            List<string> partNames = new List<string>();
            foreach (var entry in _parts)
            {
                if (entry.Value.Active && entry.Value.Visible) partNames.Add(entry.Key);
            }
            return partNames.ToArray();
        }
        public string[] GetHiddenActivePartNames()
        {
            List<string> partNames = new List<string>();
            foreach (var entry in _parts)
            {
                if (entry.Value.Active && !entry.Value.Visible) partNames.Add(entry.Key);
            }
            return partNames.ToArray();
        }
        public string[] GetInactivePartNames()
        {
            List<string> inactivePartNames = new List<string>();
            foreach (var entry in _parts)
            {
                if (!entry.Value.Active) inactivePartNames.Add(entry.Key);
            }
            return inactivePartNames.ToArray();
        }
        public HashSet<int> GetInactivePartIds()
        {
            return GetPartIdsFomPartNames(GetInactivePartNames()).ToHashSet();
        }
        public void SetPartVisibilities(string[] partNames, bool visible)
        {
            foreach (var partName in partNames) _parts[partName].Visible = visible;
        }
        public BasePart GetPartFromId(int id)
        {
            // Find the part
            BasePart part = null;
            foreach (var entry in _parts)
            {
                if (entry.Value.PartId == id)
                {
                    part = entry.Value;
                    break;
                }
            }
            return part;
        }
        public BasePart GetPartContainingElementId(int elementId)
        {
            if (elementId < 0) return null;
            //
            FeElement element = _elements[elementId];
            foreach (var entry in _parts)
            {
                if (entry.Value.PartId == element.PartId) return entry.Value;
            }
            return null;
        }
        public string[] GetPartNamesFromPartIds(int[] ids)
        {
            if (ids == null) return null;
            //
            HashSet<int> idsHash = new HashSet<int>(ids);
            List<string> partNames = new List<string>();
            foreach (var entry in _parts)
            {
                if (idsHash.Contains(entry.Value.PartId)) partNames.Add(entry.Key); 
            }
            return partNames.ToArray();
        }
        public int[] GetPartIdsFomPartNames(string[] partNames)
        {
            int[] partIds = new int[partNames.Length];
            for (int i = 0; i < partNames.Length; i++) partIds[i] = _parts[partNames[i]].PartId;
            return partIds;
        }
        public double[][] GetPartOffsetsFromPartNames(string[] partNames)
        {
            double[][] partOffsets = new double[partNames.Length][];
            for (int i = 0; i < partNames.Length; i++) partOffsets[i] = _parts[partNames[i]].Offset.ToArray();
            return partOffsets;
        }
        public int[] GetPartIdsFromElementIds(IEnumerable<int> elementIds)
        {
            HashSet<int> partIds = new HashSet<int>();
            foreach (var elementId in elementIds) partIds.Add(_elements[elementId].PartId);
            return partIds.ToArray();
        }
        public int[] GetPartGeometryIdsFromPartIds(IEnumerable<int> partIds)
        {
            HashSet<int> partGeometryIds = new HashSet<int>();
            foreach (var partId in partIds)
                partGeometryIds.Add(GetGeometryId(0, (int)GeometryType.Part, partId));
            return partGeometryIds.ToArray();
        }
        public string[] GetPartNamesFromElementIds(int[] elementIds)
        {
            int[] ids = GetPartIdsFromElementIds(elementIds);
            return GetPartNamesFromPartIds(ids);
        }
        public string GetPartNameFromNodeId(int nodeId)
        {
            foreach (var entry in _parts)
            {
                if (entry.Value.NodeLabels.Contains(nodeId)) return entry.Value.Name;
            }
            return null;
        }
        public int[] GetPartIdsFromNodeIds(int[] nodeIds)
        {
            List<int> partIds = new List<int>();
            HashSet<int> nodeIdsHash = new HashSet<int>();
            foreach (var entry in _parts)
            {
                if (entry.Value.NodeLabels.Intersect(nodeIds).Count() > 0) partIds.Add(entry.Value.PartId);
            }
            return partIds.ToArray();
        }
        public BasePart GetPartFromGeometryId(int geometryId)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryId);
            return GetPartFromId(itemTypePartIds[2]);
        }        
        public HashSet<BasePart> GetPartsFromSelectionIds(int[] prevIds, vtkSelectItem selectItem)
        {
            HashSet<BasePart> parts = new HashSet<BasePart>();
            if (selectItem == vtkSelectItem.Node)
            {
                foreach (var entry in _parts)
                {
                    if (entry.Value.NodeLabels.Intersect(prevIds).Count() > 0) parts.Add(entry.Value);
                }
            }
            else if (selectItem == vtkSelectItem.Element)
            {
                foreach (var entry in _parts)
                {
                    if (entry.Value.Labels.Intersect(prevIds).Count() > 0) parts.Add(entry.Value);
                }
            }
            else if (selectItem == vtkSelectItem.GeometryEdge)
            {
                int[] itemTypePartIds;
                foreach (var edgeId in prevIds)
                {
                    itemTypePartIds = FeMesh.GetItemTypePartIdsFromGeometryId(edgeId);
                    parts.Add(GetPartFromId(itemTypePartIds[2]));
                }
            }
            else if (selectItem == vtkSelectItem.Surface)
            {
                int elementId;
                int vtkCellId;
                HashSet<int> partIds = new HashSet<int>();
                foreach (var faceId in prevIds)
                {
                    GetElementIdVtkCellIdFromFaceId(faceId, out elementId, out vtkCellId);
                    partIds.Add(_elements[elementId].PartId);
                }
                foreach (var partId in partIds) parts.Add(GetPartFromId(partId));
            }
            else if (selectItem == vtkSelectItem.Geometry || selectItem == vtkSelectItem.GeometrySurface)
            {
                foreach (var geometryId in prevIds) parts.Add(GetPartFromGeometryId(geometryId));
            }
            else if (selectItem == vtkSelectItem.Part)
            {
                foreach (var partId in prevIds) parts.Add(GetPartFromId(partId));
            }
            else throw new NotSupportedException();
            //
            return parts;
        }
        public string[] GetMeshablePartNames(string[] partNames)
        {
            if (partNames == null) return null;
            //
            BasePart part;
            List<string> allPartNames = new List<string>();
            foreach (var partName in partNames)
            {
                if (_parts.TryGetValue(partName, out part) && part is GeometryPart gp && gp is CompoundGeometryPart cp)
                    allPartNames.AddRange(cp.SubPartNames);
                else allPartNames.Add(partName);
            }
            //
            return allPartNames.ToArray();
        }
        public string[] GetAllCADPartNames()
        {
            HashSet<string> CADPartNames = new HashSet<string>();
            if (_meshRepresentation == MeshRepresentation.Geometry)
            {
                foreach (var entry in _parts)
                {
                    if (entry.Value is CompoundGeometryPart cgp && cgp.IsCADPart) CADPartNames.UnionWith(cgp.SubPartNames);
                    else if (entry.Value is GeometryPart gp && gp.IsCADPart) CADPartNames.Add(entry.Key);
                }
            }
            return CADPartNames.ToArray();
        }
        public void GetPartTopologyForGmsh(string partName, ref GmshData gmshData)
        {
            CompareIntArray comparer = new CompareIntArray();
            gmshData.VertexNodes = new Dictionary<int, FeNode>();
            gmshData.EdgeVertexNodeIdsEdgeId = new Dictionary<int[], List<GmshIdLocation>>(comparer);
            gmshData.FaceVertexNodeIdsFaceId = new Dictionary<int[], List<GmshIdLocation>>(comparer);
            //
            int[] vertexIds;
            int[] visNodeIds;
            double size;
            Vec3D cog;
            BasePart part;
            VisualizationData vis;
            HashSet<int> nodeIdsHash;
            Dictionary<int, HashSet<int>> edgeIdNodeIds;
            Dictionary<int, HashSet<int>> faceIdNodeIds;
            Dictionary<int, Vec3D> nodeIdVec;
            GmshIdLocation idLocation;
            List<GmshIdLocation> idLocationList;
            //
            string[] partNames = GetMeshablePartNames(new string[] { partName });
            // The names the messages of the mesher use to say which part an entity is on
            gmshData.PartIdPartName = new Dictionary<int, string>();
            //
            for (int i = 0; i < partNames.Length; i++)
            {
                part = _parts[partNames[i]];
                gmshData.PartIdPartName[part.PartId] = part.Name;
                vis = part.Visualization;
                edgeIdNodeIds = vis.GetEdgeIdNodeIds();
                faceIdNodeIds = vis.GetSurfaceIdNodeIds();
                //
                nodeIdVec = new Dictionary<int, Vec3D>();
                visNodeIds = part.Visualization.GetNodeIds().ToArray();
                for (int j = 0; j < visNodeIds.Length; j++) nodeIdVec[visNodeIds[j]] = new Vec3D(_nodes[visNodeIds[j]].Coor);
                // Vertices
                for (int j = 0; j < vis.VertexNodeIds.Length; j++)
                    gmshData.VertexNodes.Add(vis.VertexNodeIds[j], _nodes[vis.VertexNodeIds[j]]);
                // Edges
                for (int j = 0; j < vis.EdgeCount; j++)
                {
                    cog = new Vec3D();
                    nodeIdsHash = edgeIdNodeIds[j];
                    foreach (var nodeId in nodeIdsHash) cog += nodeIdVec[nodeId];
                    cog *= 1.0 / nodeIdsHash.Count();
                    //
                    size = vis.EdgeLengths[j];
                    //
                    vertexIds = vis.GetVertexNodeIdsForEdgeId(j);
                    Array.Sort(vertexIds);
                    //
                    idLocation = new GmshIdLocation();
                    idLocation.Id = GmshTopologyId(j, part.PartId);
                    idLocation.Size = size;
                    idLocation.Location = cog.Coor;
                    //
                    if (gmshData.EdgeVertexNodeIdsEdgeId.TryGetValue(vertexIds, out idLocationList))
                        idLocationList.Add(idLocation);
                    else
                        gmshData.EdgeVertexNodeIdsEdgeId[vertexIds] = new List<GmshIdLocation>() { idLocation };
                }
                // Faces
                for (int j = 0; j < vis.FaceCount; j++)
                {
                    cog = new Vec3D();
                    nodeIdsHash = faceIdNodeIds[j];
                    foreach (var nodeId in nodeIdsHash) cog += nodeIdVec[nodeId];
                    cog *= 1.0 / nodeIdsHash.Count();
                    //
                    size = vis.FaceAreas[j];
                    //
                    vertexIds = vis.GetVertexNodeIdsForSurfaceId(j);
                    Array.Sort(vertexIds);
                    //
                    idLocation = new GmshIdLocation();
                    idLocation.Id = GmshTopologyId(j, part.PartId);
                    idLocation.Size = size;
                    idLocation.Location = cog.Coor;
                    //
                    if (gmshData.FaceVertexNodeIdsFaceId.TryGetValue(vertexIds, out idLocationList))
                        idLocationList.Add(idLocation);
                    else
                        gmshData.FaceVertexNodeIdsFaceId[vertexIds] = new List<GmshIdLocation>() { idLocation };
                }
            }
            // A shell is structured on the faces the one definition all meshers follow finds
            ShellGmsh shellGmsh = gmshData.GmshSetupItems?.OfType<ShellGmsh>().FirstOrDefault();
            if (shellGmsh != null) gmshData.TransfiniteFaces = GetTransfiniteFacesForGmsh(partNames, shellGmsh, null);
            // and submapped on the faces whose corners lie near multiples of 90 degrees
            if (shellGmsh != null && shellGmsh.TransfiniteSubmapped)
            {
                gmshData.SubmapFaces = GetSubmapFacesForGmsh(partNames, shellGmsh, gmshData.TransfiniteFaces, null);
                gmshData.RingFaces = GetRingFacesForGmsh(partNames, gmshData.TransfiniteFaces, null);
                gmshData.TubeFaces = GetTubeFacesForGmsh(partNames, null);
                gmshData.CapFaces = GetCapFacesForGmsh(partNames, null);
                gmshData.LensFaces = GetLensFacesForGmsh(partNames, shellGmsh, null);
                // A face none of them found a grid for may be submapped with turns its angles alone do not tell
                gmshData.SubmapFaces = gmshData.SubmapFaces.Concat(
                    GetSubmapFacesByTurnSearchForGmsh(partNames, gmshData, null)).ToArray();
                // and a face of none of them may be split into patches each of which is submapped
                gmshData.PatchFaces = GetPatchFacesForGmsh(partNames, gmshData);
            }
            // So are the sources of a sweep
            SweepMesh sweepMesh = gmshData.GmshSetupItems?.OfType<SweepMesh>().FirstOrDefault();
            if (sweepMesh != null && sweepMesh.BlockSourceSurfaceIds != null)
            {
                HashSet<int> sourceSurfaceIds = new HashSet<int>(sweepMesh.BlockSourceSurfaceIds.SelectMany(ids => ids));
                HashSet<int> structuredFaceIds = GetSweepStructuredFaceIds(partNames, sourceSurfaceIds);
                gmshData.TransfiniteFaces = GetTransfiniteFacesForGmsh(partNames, sweepMesh, structuredFaceIds);
                if (sweepMesh.TransfiniteSubmapped)
                {
                    gmshData.SubmapFaces = GetSubmapFacesForGmsh(partNames, sweepMesh, gmshData.TransfiniteFaces,
                                                                 sourceSurfaceIds);
                    gmshData.RingFaces = GetRingFacesForGmsh(partNames, gmshData.TransfiniteFaces, sourceSurfaceIds);
                    // A source is judged by the candidates of a shell face in their order: a tube or a cap the shell
                    // would take it for is no other kind, though the sweep meshes it free
                    gmshData.TubeFaces = GetTubeFacesForGmsh(partNames, sourceSurfaceIds);
                    gmshData.CapFaces = GetCapFacesForGmsh(partNames, sourceSurfaceIds);
                    gmshData.LensFaces = GetLensFacesForGmsh(partNames, sweepMesh, sourceSurfaceIds);
                    // A source none of them found a grid for may be submapped with turns its angles alone do not tell,
                    // as a shell face is
                    gmshData.SubmapFaces = gmshData.SubmapFaces.Concat(
                        GetSubmapFacesByTurnSearchForGmsh(partNames, gmshData, sourceSurfaceIds)).ToArray();
                    // and a source of none of them may be split into patches
                    gmshData.PatchFaces = GetPatchFacesForGmsh(partNames, gmshData, sourceSurfaceIds);
                }
            }
        }
        /// <summary>
        /// The faces of a sweep that may be structured: every face of the parts. Which cells the sweep leaves to
        /// tetrahedra shows only once its blocks are built, so the sweep takes of the faces that are not sources the
        /// ones that bound no block, and leaves the others to its walls and targets.
        /// </summary>
        private HashSet<int> GetSweepStructuredFaceIds(string[] partNames, HashSet<int> sourceSurfaceIds)
        {
            HashSet<int> faceIds = new HashSet<int>(sourceSurfaceIds);
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                for (int i = 0; i < part.Visualization.FaceCount; i++) faceIds.Add(GmshTopologyId(i, part.PartId));
            }
            return faceIds;
        }
        /// <summary>
        /// The structured faces of the parts by the one definition all meshers follow, with gmsh topology ids: of the
        /// shells, or, where faceTopologyIds is given, those faces of any part.
        /// </summary>
        private TransfiniteFace[] GetTransfiniteFacesForGmsh(string[] partNames, GmshSetupItem gmshSetupItem,
                                                             HashSet<int> faceTopologyIds)
        {
            List<TransfiniteFace> transfiniteFaces = new List<TransfiniteFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if (faceTopologyIds == null && part.PartType != PartType.Shell) continue;
                //
                // The faces of five and six sides are laid as well where the faces are submapped, of a shell as of a
                // sweep, so that a sweep source is laid as the same face of a shell is
                bool moreSided = gmshSetupItem.TransfiniteSubmapped;
                foreach (var face in TransfiniteFaceDetector.Detect(this, part, gmshSetupItem.TransfiniteThreeSided,
                                                                    gmshSetupItem.TransfiniteFourSided,
                                                                    gmshSetupItem.TransfiniteAngleDeg, moreSided))
                {
                    if (faceTopologyIds != null && !faceTopologyIds.Contains(GmshTopologyId(face.FaceId, part.PartId)))
                        continue;
                    int[][] sideEdgeIds = face.SideEdgeIds.Select(side => side.Select(edgeId =>
                                                                  GmshTopologyId(edgeId, part.PartId)).ToArray())
                                                          .ToArray();
                    transfiniteFaces.Add(new TransfiniteFace(GmshTopologyId(face.FaceId, part.PartId),
                                                             face.CornerNodeIds.ToArray(),
                                                             face.CornerAnglesDeg.ToArray(), sideEdgeIds));
                }
            }
            return transfiniteFaces.ToArray();
        }
        /// <summary>
        /// The faces of the shells that none of the detectors found a grid for and that are submapped with turns found
        /// by search (SubmapFaceDetector.DetectByTurnSearch), with gmsh topology ids; where faceTopologyIds is given,
        /// those faces of any part.
        /// </summary>
        private SubmapFace[] GetSubmapFacesByTurnSearchForGmsh(string[] partNames, GmshData gmshData,
                                                              HashSet<int> faceTopologyIds)
        {
            HashSet<int> foundFaceIds = new HashSet<int>();
            if (gmshData.TransfiniteFaces != null) foundFaceIds.UnionWith(gmshData.TransfiniteFaces.Select(f => f.FaceId));
            if (gmshData.SubmapFaces != null) foundFaceIds.UnionWith(gmshData.SubmapFaces.Select(f => f.FaceId));
            if (gmshData.RingFaces != null) foundFaceIds.UnionWith(gmshData.RingFaces.Select(f => f.FaceId));
            if (gmshData.TubeFaces != null) foundFaceIds.UnionWith(gmshData.TubeFaces.Select(f => f.FaceId));
            if (gmshData.CapFaces != null) foundFaceIds.UnionWith(gmshData.CapFaces.Select(f => f.FaceId));
            if (gmshData.LensFaces != null) foundFaceIds.UnionWith(gmshData.LensFaces.Select(f => f.FaceId));
            List<SubmapFace> submapFaces = new List<SubmapFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if ((faceTopologyIds == null && part.PartType != PartType.Shell) || part.Visualization == null) continue;
                //
                int[] faceIds = Enumerable.Range(0, part.Visualization.FaceCount)
                                          .Where(i => !foundFaceIds.Contains(GmshTopologyId(i, part.PartId)) &&
                                                      (faceTopologyIds == null ||
                                                       faceTopologyIds.Contains(GmshTopologyId(i, part.PartId))))
                                          .ToArray();
                foreach (var face in SubmapFaceDetector.DetectByTurnSearch(this, part, faceIds))
                    submapFaces.Add(GetSubmapLoopForGmsh(face, GmshTopologyId(face.FaceId, part.PartId), part.PartId, null));
            }
            return submapFaces.ToArray();
        }
        /// <summary>
        /// The faces of the shells that none of the detectors found a grid for and that are split into submapped patches
        /// (PatchFaceDetector), with gmsh topology ids; where faceTopologyIds is given, those faces of any part.
        /// </summary>
        private PatchFace[] GetPatchFacesForGmsh(string[] partNames, GmshData gmshData,
                                                 HashSet<int> faceTopologyIds = null)
        {
            HashSet<int> foundFaceIds = new HashSet<int>();
            if (gmshData.TransfiniteFaces != null) foundFaceIds.UnionWith(gmshData.TransfiniteFaces.Select(f => f.FaceId));
            if (gmshData.SubmapFaces != null) foundFaceIds.UnionWith(gmshData.SubmapFaces.Select(f => f.FaceId));
            if (gmshData.RingFaces != null) foundFaceIds.UnionWith(gmshData.RingFaces.Select(f => f.FaceId));
            if (gmshData.TubeFaces != null) foundFaceIds.UnionWith(gmshData.TubeFaces.Select(f => f.FaceId));
            if (gmshData.CapFaces != null) foundFaceIds.UnionWith(gmshData.CapFaces.Select(f => f.FaceId));
            if (gmshData.LensFaces != null) foundFaceIds.UnionWith(gmshData.LensFaces.Select(f => f.FaceId));
            List<PatchFace> patchFaces = new List<PatchFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if ((faceTopologyIds == null && part.PartType != PartType.Shell) || part.Visualization == null) continue;
                //
                int[] faceIds = Enumerable.Range(0, part.Visualization.FaceCount)
                                          .Where(i => !foundFaceIds.Contains(GmshTopologyId(i, part.PartId)) &&
                                                      (faceTopologyIds == null ||
                                                       faceTopologyIds.Contains(GmshTopologyId(i, part.PartId))))
                                          .ToArray();
                foreach (var face in PatchFaceDetector.Detect(this, part, faceIds))
                {
                    patchFaces.Add(face.WithIds(GmshTopologyId(face.FaceId, part.PartId),
                                                edgeId => GmshTopologyId(edgeId, part.PartId)));
                }
            }
            return patchFaces.ToArray();
        }
        /// <summary>
        /// The submapped faces with gmsh topology ids, other than the structured faces already found: of the shells,
        /// or, where faceTopologyIds is given, those faces of any part.
        /// </summary>
        private SubmapFace[] GetSubmapFacesForGmsh(string[] partNames, GmshSetupItem gmshSetupItem,
                                                  TransfiniteFace[] transfiniteFaces, HashSet<int> faceTopologyIds)
        {
            HashSet<int> transfiniteFaceIds = new HashSet<int>();
            if (transfiniteFaces != null)
            {
                foreach (var face in transfiniteFaces) transfiniteFaceIds.Add(face.FaceId);
            }
            List<SubmapFace> submapFaces = new List<SubmapFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if (faceTopologyIds == null && part.PartType != PartType.Shell) continue;
                //
                // Only the wanted faces are judged: a face with holes may take seconds
                Func<int, bool> isWanted = null;
                if (faceTopologyIds != null) isWanted = i => faceTopologyIds.Contains(GmshTopologyId(i, part.PartId));
                foreach (var face in SubmapFaceDetector.Detect(this, part, gmshSetupItem.TransfiniteAngleDeg, true,
                                                               isWanted))
                {
                    int faceId = GmshTopologyId(face.FaceId, part.PartId);
                    if (transfiniteFaceIds.Contains(faceId)) continue;
                    if (faceTopologyIds != null && !faceTopologyIds.Contains(faceId)) continue;
                    SubmapFace[] holes = null;
                    if (face.HasHoles)
                    {
                        holes = new SubmapFace[face.Holes.Length];
                        for (int h = 0; h < holes.Length; h++)
                            holes[h] = GetSubmapLoopForGmsh(face.Holes[h], faceId, part.PartId, null);
                    }
                    submapFaces.Add(GetSubmapLoopForGmsh(face, faceId, part.PartId, holes));
                }
            }
            return submapFaces.ToArray();
        }
        /// <summary>
        /// A loop of a submapped face with the gmsh topology ids of its face and its edges.
        /// </summary>
        private SubmapFace GetSubmapLoopForGmsh(SubmapFace loop, int faceId, int partId, SubmapFace[] holes)
        {
            int[] edgeIds = new int[loop.EdgeIds.Length];
            for (int k = 0; k < edgeIds.Length; k++) edgeIds[k] = GmshTopologyId(loop.EdgeIds[k], partId);
            return new SubmapFace(faceId, loop.VertexNodeIds.ToArray(), edgeIds, loop.EdgeDirections.ToArray(),
                                  loop.VertexAnglesDeg.ToArray(), loop.EdgeTurns == null ? null : loop.EdgeTurns.ToArray(),
                                  holes, loop.IsRound, loop.HasUnequalRoundEdges)
            { HasSearchedTurns = loop.HasSearchedTurns };
        }
        /// <summary>
        /// The ring faces with gmsh topology ids, other than the structured faces already found: of the shells, or, where
        /// faceTopologyIds is given, those faces of any part.
        /// </summary>
        private RingFace[] GetRingFacesForGmsh(string[] partNames, TransfiniteFace[] transfiniteFaces,
                                               HashSet<int> faceTopologyIds)
        {
            HashSet<int> transfiniteFaceIds = new HashSet<int>();
            if (transfiniteFaces != null)
            {
                foreach (var face in transfiniteFaces) transfiniteFaceIds.Add(face.FaceId);
            }
            List<RingFace> ringFaces = new List<RingFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if (faceTopologyIds == null && part.PartType != PartType.Shell) continue;
                //
                Func<int, bool> isWanted = null;
                if (faceTopologyIds != null) isWanted = i => faceTopologyIds.Contains(GmshTopologyId(i, part.PartId));
                foreach (var face in RingFaceDetector.Detect(this, part, isWanted))
                {
                    int faceId = GmshTopologyId(face.FaceId, part.PartId);
                    if (transfiniteFaceIds.Contains(faceId)) continue;
                    if (faceTopologyIds != null && !faceTopologyIds.Contains(faceId)) continue;
                    int[] outerEdgeIds = new int[face.OuterEdgeIds.Length];
                    for (int k = 0; k < outerEdgeIds.Length; k++)
                        outerEdgeIds[k] = GmshTopologyId(face.OuterEdgeIds[k], part.PartId);
                    int[] innerEdgeIds = new int[face.InnerEdgeIds.Length];
                    for (int k = 0; k < innerEdgeIds.Length; k++)
                        innerEdgeIds[k] = GmshTopologyId(face.InnerEdgeIds[k], part.PartId);
                    ringFaces.Add(new RingFace(faceId, face.OuterVertexNodeIds.ToArray(), outerEdgeIds,
                                               face.InnerVertexNodeIds.ToArray(), innerEdgeIds, face.IsPaired,
                                               face.MinLoopDistance, face.MeanLoopDistance));
                }
            }
            return ringFaces.ToArray();
        }
        /// <summary>
        /// The tube faces of the shells with gmsh topology ids; where faceTopologyIds is given, those faces of any part. A
        /// face closed along a seam is never one of the structured faces found before.
        /// </summary>
        private TubeFace[] GetTubeFacesForGmsh(string[] partNames, HashSet<int> faceTopologyIds)
        {
            List<TubeFace> tubeFaces = new List<TubeFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if (faceTopologyIds == null && part.PartType != PartType.Shell) continue;
                //
                foreach (var face in TubeFaceDetector.Detect(this, part))
                {
                    if (faceTopologyIds != null && !faceTopologyIds.Contains(GmshTopologyId(face.FaceId, part.PartId)))
                        continue;
                    int[] firstRimEdgeIds = new int[face.FirstRimEdgeIds.Length];
                    for (int k = 0; k < firstRimEdgeIds.Length; k++)
                        firstRimEdgeIds[k] = GmshTopologyId(face.FirstRimEdgeIds[k], part.PartId);
                    int[] secondRimEdgeIds = new int[face.SecondRimEdgeIds.Length];
                    for (int k = 0; k < secondRimEdgeIds.Length; k++)
                        secondRimEdgeIds[k] = GmshTopologyId(face.SecondRimEdgeIds[k], part.PartId);
                    tubeFaces.Add(new TubeFace(GmshTopologyId(face.FaceId, part.PartId),
                                               GmshTopologyId(face.SeamEdgeId, part.PartId),
                                               face.FirstRimVertexNodeIds.ToArray(), firstRimEdgeIds,
                                               face.SecondRimVertexNodeIds.ToArray(), secondRimEdgeIds, face.IsPaired));
                }
            }
            return tubeFaces.ToArray();
        }
        /// <summary>
        /// The cap faces of the shells with gmsh topology ids; where faceTopologyIds is given, those faces of any part. A
        /// face closed along a seam that ends in a pole is never one of the structured faces found before.
        /// </summary>
        private CapFace[] GetCapFacesForGmsh(string[] partNames, HashSet<int> faceTopologyIds)
        {
            List<CapFace> capFaces = new List<CapFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if (faceTopologyIds == null && part.PartType != PartType.Shell) continue;
                //
                foreach (var face in CapFaceDetector.Detect(part))
                {
                    if (faceTopologyIds != null && !faceTopologyIds.Contains(GmshTopologyId(face.FaceId, part.PartId)))
                        continue;
                    int[] rimEdgeIds = new int[face.RimEdgeIds.Length];
                    for (int k = 0; k < rimEdgeIds.Length; k++) rimEdgeIds[k] = GmshTopologyId(face.RimEdgeIds[k], part.PartId);
                    capFaces.Add(new CapFace(GmshTopologyId(face.FaceId, part.PartId),
                                             GmshTopologyId(face.SeamEdgeId, part.PartId), face.RimVertexNodeIds.ToArray(),
                                             rimEdgeIds, face.PoleVertexNodeIds.ToArray()));
                }
            }
            return capFaces.ToArray();
        }
        /// <summary>
        /// The lens faces with gmsh topology ids: of the shells, or, where faceTopologyIds is given, those faces of any
        /// part. A face with two corners, one or none is never one of the structured faces found before but a submapped
        /// one, which the submapping keeps.
        /// </summary>
        private LensFace[] GetLensFacesForGmsh(string[] partNames, GmshSetupItem gmshSetupItem,
                                               HashSet<int> faceTopologyIds)
        {
            List<LensFace> lensFaces = new List<LensFace>();
            foreach (var partName in partNames)
            {
                BasePart part = _parts[partName];
                if (faceTopologyIds == null && part.PartType != PartType.Shell) continue;
                //
                foreach (var face in LensFaceDetector.Detect(this, part, gmshSetupItem.TransfiniteAngleDeg))
                {
                    if (faceTopologyIds != null && !faceTopologyIds.Contains(GmshTopologyId(face.FaceId, part.PartId)))
                        continue;
                    int[] edgeIds = new int[face.EdgeIds.Length];
                    for (int k = 0; k < edgeIds.Length; k++) edgeIds[k] = GmshTopologyId(face.EdgeIds[k], part.PartId);
                    lensFaces.Add(new LensFace(GmshTopologyId(face.FaceId, part.PartId), face.VertexNodeIds.ToArray(),
                                               edgeIds, face.CornerIndices.ToArray(), face.ReentrantIndices.ToArray()));
                }
            }
            return lensFaces.ToArray();
        }
        /// <summary>
        /// Finds the surfaces that two of the given parts have in common - the interfaces between the
        /// sub-parts of a compound part. Every part carries its own copy of the nodes, so the surfaces are
        /// matched by geometry: the same vertex positions, the same area and the same centroid. The result
        /// maps the gmsh topology id of each shared surface to the id of its twin on the other part. With
        /// firstCopies it maps instead every surface of a part to the same surface of the first part that has
        /// it, in the order of the parts, so that a surface three parts have reaches one id.
        /// </summary>
        public Dictionary<int, int> GetSharedSurfaceIds(BasePart[] parts, bool firstCopies = false)
        {
            VisualizationData vis;
            List<int> surfaceIds = new List<int>();
            List<int> partIds = new List<int>();
            List<double> areas = new List<double>();
            List<double[]> centroids = new List<double[]>();
            List<double[][]> vertexCoors = new List<double[][]>();
            foreach (var part in parts)
            {
                vis = part.Visualization;
                if (vis == null || vis.CellIdsByFace == null) continue;
                //
                for (int i = 0; i < vis.CellIdsByFace.Length; i++)
                {
                    surfaceIds.Add(GmshTopologyId(i, part.PartId));
                    partIds.Add(part.PartId);
                    areas.Add(vis.FaceAreas != null ? vis.FaceAreas[i] : ComputeFaceArea(vis, i, _nodes));
                    centroids.Add(ComputeFaceCentroid(vis, i));
                    vertexCoors.Add(GetVertexCoordinates(vis.GetVertexNodeIdsForSurfaceId(i)));
                }
            }
            return MatchSharedItems(parts, surfaceIds, partIds, areas, centroids, vertexCoors, firstCopies);
        }
        /// <summary>
        /// Finds the edges that two of the given parts have in common, the way GetSharedSurfaceIds finds
        /// the surfaces: by the vertex positions, the length and the centroid.
        /// </summary>
        public Dictionary<int, int> GetSharedEdgeIds(BasePart[] parts, bool firstCopies = false)
        {
            VisualizationData vis;
            List<int> edgeIds = new List<int>();
            List<int> partIds = new List<int>();
            List<double> lengths = new List<double>();
            List<double[]> centroids = new List<double[]>();
            List<double[][]> vertexCoors = new List<double[][]>();
            foreach (var part in parts)
            {
                vis = part.Visualization;
                if (vis == null || vis.EdgeCellIdsByEdge == null) continue;
                //
                for (int i = 0; i < vis.EdgeCount; i++)
                {
                    edgeIds.Add(GmshTopologyId(i, part.PartId));
                    partIds.Add(part.PartId);
                    lengths.Add(vis.EdgeLengths[i]);
                    centroids.Add(ComputeEdgeCentroid(vis, i));
                    vertexCoors.Add(GetVertexCoordinates(vis.GetVertexNodeIdsForEdgeId(i)));
                }
            }
            return MatchSharedItems(parts, edgeIds, partIds, lengths, centroids, vertexCoors, firstCopies);
        }
        private Dictionary<int, int> MatchSharedItems(BasePart[] parts, List<int> itemIds, List<int> partIds,
                                                      List<double> sizes, List<double[]> centroids,
                                                      List<double[][]> vertexCoors, bool firstCopies)
        {
            BoundingBox boundingBox = new BoundingBox();
            foreach (var part in parts) boundingBox.IncludeBox(part.BoundingBox);
            double diagonal = boundingBox.GetDiagonal();
            double vertexTolerance = 1E-5 * diagonal;
            double centroidTolerance = 1E-3 * diagonal;
            //
            Dictionary<int, int> sharedItemIds = new Dictionary<int, int>();
            for (int i = 0; i < itemIds.Count; i++)
            {
                if (sharedItemIds.ContainsKey(itemIds[i])) continue;
                //
                for (int j = i + 1; j < itemIds.Count; j++)
                {
                    if (partIds[i] == partIds[j] || sharedItemIds.ContainsKey(itemIds[j])) continue;
                    if (vertexCoors[i].Length != vertexCoors[j].Length) continue;
                    if (Math.Abs(sizes[i] - sizes[j]) > 1E-3 * Math.Max(sizes[i], sizes[j])) continue;
                    if (GetCoorDistance(centroids[i], centroids[j]) > centroidTolerance) continue;
                    if (!AreVertexCoordinatesEqual(vertexCoors[i], vertexCoors[j], vertexTolerance)) continue;
                    //
                    if (firstCopies)
                    {
                        sharedItemIds.Add(itemIds[j], itemIds[i]);
                        continue;
                    }
                    sharedItemIds.Add(itemIds[i], itemIds[j]);
                    sharedItemIds.Add(itemIds[j], itemIds[i]);
                    break;
                }
            }
            //
            return sharedItemIds;
        }
        public double[] ComputeFaceCentroid(VisualizationData visualization, int faceId)
        {
            int[] cell;
            int numOfCorners;
            double area;
            double totalArea = 0;
            double[] centroid = new double[3];
            FeNode n1;
            FeNode n2;
            FeNode n3;
            // A cell with more than three corner nodes is split into a fan of triangles
            foreach (var cellId in visualization.CellIdsByFace[faceId])
            {
                cell = visualization.Cells[cellId];
                numOfCorners = cell.Length == 6 ? 3 : cell.Length == 8 ? 4 : cell.Length;
                n1 = _nodes[cell[0]];
                for (int i = 1; i < numOfCorners - 1; i++)
                {
                    n2 = _nodes[cell[i]];
                    n3 = _nodes[cell[i + 1]];
                    area = GeometryTools.TriangleArea(n1, n2, n3);
                    centroid[0] += area * (n1.X + n2.X + n3.X) / 3;
                    centroid[1] += area * (n1.Y + n2.Y + n3.Y) / 3;
                    centroid[2] += area * (n1.Z + n2.Z + n3.Z) / 3;
                    totalArea += area;
                }
            }
            if (totalArea > 0)
            {
                centroid[0] /= totalArea;
                centroid[1] /= totalArea;
                centroid[2] /= totalArea;
            }
            return centroid;
        }
        public double[] ComputeEdgeCentroid(VisualizationData visualization, int edgeId)
        {
            int[] cell;
            double length;
            double totalLength = 0;
            double[] centroid = new double[3];
            FeNode n1;
            FeNode n2;
            // Only the end nodes of a cell count, so a curved second order cell is taken as its chord
            foreach (var cellId in visualization.EdgeCellIdsByEdge[edgeId])
            {
                cell = visualization.EdgeCells[cellId];
                n1 = _nodes[cell[0]];
                n2 = _nodes[cell[1]];
                length = Math.Sqrt(Math.Pow(n2.X - n1.X, 2) + Math.Pow(n2.Y - n1.Y, 2) + Math.Pow(n2.Z - n1.Z, 2));
                centroid[0] += length * (n1.X + n2.X) / 2;
                centroid[1] += length * (n1.Y + n2.Y) / 2;
                centroid[2] += length * (n1.Z + n2.Z) / 2;
                totalLength += length;
            }
            if (totalLength > 0)
            {
                centroid[0] /= totalLength;
                centroid[1] /= totalLength;
                centroid[2] /= totalLength;
            }
            return centroid;
        }
        private double[][] GetVertexCoordinates(int[] vertexNodeIds)
        {
            double[][] coordinates = new double[vertexNodeIds.Length][];
            for (int i = 0; i < vertexNodeIds.Length; i++) coordinates[i] = _nodes[vertexNodeIds[i]].Coor;
            return coordinates;
        }
        private static bool AreVertexCoordinatesEqual(double[][] coordinates1, double[][] coordinates2, double tolerance)
        {
            bool found;
            bool[] matched = new bool[coordinates2.Length];
            for (int i = 0; i < coordinates1.Length; i++)
            {
                found = false;
                for (int j = 0; j < coordinates2.Length; j++)
                {
                    if (matched[j]) continue;
                    if (GetCoorDistance(coordinates1[i], coordinates2[j]) <= tolerance)
                    {
                        matched[j] = true;
                        found = true;
                        break;
                    }
                }
                if (!found) return false;
            }
            return true;
        }
        private static double GetCoorDistance(double[] coor1, double[] coor2)
        {
            return Math.Sqrt(Math.Pow(coor1[0] - coor2[0], 2) + Math.Pow(coor1[1] - coor2[1], 2) +
                             Math.Pow(coor1[2] - coor2[2], 2));
        }
        public static int GmshTopologyId(int itemId, int partId)
        {
            // Add 1 to prevent 0 * 10000 + 5 = 5
            return (itemId + 1) * 10000 + partId;
        }
        public static int GetPartIdFromGmshTopologyId(int gmshTopologyId)
        {
            return gmshTopologyId % 10000;
        }
        public static int GetItemIdFromGmshTopologyId(int gmshTopologyId)
        {
            return gmshTopologyId / 10000 - 1;
        }
        // 3D - 2D
        public void UpdatePartsElementTypes(Dictionary<Type, HashSet<Enum>> elementTypeEnums)
        {
            foreach (var entry in _parts)
            {
                if (entry.Value is MeshPart mp) mp.UpdateElementTypeEnums(elementTypeEnums);
            }
        }
        
        // Exploded view
        public DisassemblyContactGraph GetDisassemblyContactGraph(double tolerance = -1, string[] partNames = null)
        {
            if (partNames == null) partNames = _parts.Keys.ToArray();
            //
            List<List<BasePart>> allConnectedParts = GetAllConnectedParts(partNames);
            if (allConnectedParts.Count == 0) return null;
            //
            if (tolerance <= 0)
            {
                List<BoundingBox> boundingBoxes = new List<BoundingBox>();
                foreach (var connectedParts in allConnectedParts)
                {
                    foreach (var connectedPart in connectedParts) boundingBoxes.Add(connectedPart.BoundingBox);
                }
                tolerance = DisassemblyContactGraph.GetDefaultTolerance(boundingBoxes);
            }
            //
            return DisassemblyContactGraph.Create(this, allConnectedParts, tolerance);
        }
        public DisassemblyExplodedViewLayout GetDisassemblyExplodedViewLayout(int explodedDirection = 0,
                                                                             double tolerance = -1,
                                                                             string[] partNames = null)
        {
            DisassemblyContactGraph graph = GetDisassemblyContactGraph(tolerance, partNames);
            if (graph == null) return null;
            //
            return DisassemblyExplodedViewLayout.Create(graph, explodedDirection);
        }
        /// <summary>
        /// The offsets of the disassembly method, or null when the model gives it nothing to work with and
        /// the caller has to fall back to another method
        /// </summary>
        private Dictionary<string, double[]> GetDisassemblyExplodedViewOffsets(int explodedDirection,
                                                                               double scaleFactor, double tolerance,
                                                                               bool sequential, string[] partNames)
        {
            UpdateDisassemblyExplodedViewCache(explodedDirection, tolerance, partNames);
            //
            return _disassemblyExplodedViewCache.GetPartOffsets(scaleFactor, sequential);
        }
        /// <summary>
        /// The number of steps the sequential disassembly explosion is taken in, which is the number of the
        /// assembly levels. One means that a sequential explosion is the same as a simultaneous one.
        /// </summary>
        public int GetExplodedViewStepCount(int explodedMethod, int explodedDirection, double tolerance,
                                            string[] partNames = null)
        {
            if (explodedMethod != 0) return 1;      // Disassembly
            //
            if (partNames == null) partNames = _parts.Keys.ToArray();
            UpdateDisassemblyExplodedViewCache(explodedDirection, tolerance, partNames);
            //
            return _disassemblyExplodedViewCache.StepCount;
        }
        private void UpdateDisassemblyExplodedViewCache(int explodedDirection, double tolerance, string[] partNames)
        {
            string[] sortedPartNames = partNames.OrderBy(partName => partName, StringComparer.Ordinal).ToArray();
            double[] partState = DisassemblyExplodedViewCache.GetPartState(this, sortedPartNames);
            //
            if (_disassemblyExplodedViewCache == null ||
                !_disassemblyExplodedViewCache.IsValidFor(explodedDirection, tolerance, sortedPartNames, partState))
            {
                _disassemblyExplodedViewCache =
                    new DisassemblyExplodedViewCache(explodedDirection, tolerance, sortedPartNames, partState,
                                                     GetDisassemblyStagedOffsets(explodedDirection, tolerance,
                                                                                 partNames));
            }
        }
        private ExplodedViewStagedOffsets GetDisassemblyStagedOffsets(int explodedDirection, double tolerance,
                                                                      string[] partNames)
        {
            try
            {
                DisassemblyContactGraph graph = GetDisassemblyContactGraph(tolerance, partNames);
                if (graph == null || graph.Clusters.Length < 2 || graph.Interfaces.Length == 0) return null;
                //
                DisassemblyExplodedViewLayout layout = DisassemblyExplodedViewLayout.Create(graph, explodedDirection);
                if (layout == null) return null;
                //
                return layout.GetStagedOffsets();
            }
            catch
            {
                return null;
            }
        }
        public Dictionary<string, double[]> GetExplodedViewOffsets(int explodedMethod, double[] centerPoint,
                                                                   int explodedDirection, double scaleFactor,
                                                                   double tolerance, bool sequential,
                                                                   string[] partNames = null)
        {
            //
            // https://stackoverflow.com/questions/3265986/an-algorithm-to-space-out-overlapping-rectangles
            //
            if (partNames == null) partNames = _parts.Keys.ToArray();
            //
            if (explodedMethod == 0)        // Disassembly
            {
                Dictionary<string, double[]> disassemblyOffsets =
                    GetDisassemblyExplodedViewOffsets(explodedDirection, scaleFactor, tolerance, sequential,
                                                      partNames);
                if (disassemblyOffsets != null) return disassemblyOffsets;
                // Fall back to the assembly center method
                explodedMethod = 1;
            }
            // Get connected part names
            List<List<BasePart>> allConnectedParts = GetAllConnectedParts(partNames);
            // Get bounding boxes of the selected parts
            int count = 0;
            BoundingBox[] boxes = new BoundingBox[allConnectedParts.Count];
            foreach (var connectedParts in allConnectedParts)
            {
                boxes[count] = new BoundingBox();
                foreach (var connectedPart in connectedParts) boxes[count].IncludeBox(connectedPart.BoundingBox);
                //
                boxes[count].InflateIfThinn(0.1);
                count++;
            }
            // Compute BB offsets
            double[][] offsets;
            if (explodedMethod == 1)        // Assembly center
                offsets = BoundingBox.GetExplodedBBOffsets(explodedDirection, scaleFactor, boxes);
            else if (explodedMethod == 2)   // Center point
                offsets = BoundingBox.GetExplodedBBbyCPOffsets(centerPoint, explodedDirection, scaleFactor, boxes);
            else
                throw new NotSupportedException();
            //
            count = 0;
            Dictionary<string, double[]> partOffsets = new Dictionary<string, double[]>();
            foreach (var connectedParts in allConnectedParts)
            {
                foreach (var connectedPart in connectedParts) partOffsets.Add(connectedPart.Name, offsets[count]);
                count++;
            }
            //
            return partOffsets;
        }
        public void ApplyExplodedView(Dictionary<string, double[]> partOffsets)
        {
            double[] offset;
            BasePart part;
            FeNode node;
            HashSet<int> movedNodes = new HashSet<int>();
            //
            foreach (var entry in partOffsets)
            {
                offset = entry.Value;
                if (_parts.TryGetValue(entry.Key, out part))
                {
                    part.Offset = offset;
                    if (offset != null && (offset[0] != 0 || offset[1] != 0 || offset[2] != 0))
                    {
                        part.BoundingBox.AddOffset(offset);
                        //
                        foreach (var nodeId in part.NodeLabels.Except(movedNodes))
                        {
                            node = _nodes[nodeId];
                            node.X += offset[0];
                            node.Y += offset[1];
                            node.Z += offset[2];
                            _nodes[nodeId] = node;
                        }
                        movedNodes.UnionWith(part.NodeLabels);
                    }
                }
            }
            if (movedNodes.Count > 0)
            {
                UpdateCompoundPartBoundingBoxes();
                foreach (var entry in _nodeSets) UpdateNodeSetCenterOfGravity(entry.Value);
                foreach (var entry in _referencePoints) UpdateReferencePoint(entry.Value);
            }
        }
        public void SuppressExplodedView(string[] partNames = null)
        {
            // Safety check
            if (partNames != null)
            {
                BasePart part;
                foreach (var partName in partNames)
                {
                    if (_parts.TryGetValue(partName, out part))
                    {
                        if (part is CompoundGeometryPart) throw new NotSupportedException();
                    }
                }
            }
            //
            partNames = ConnectedPartNames(partNames);
            // Remove already suppressed parts
            if (_partOffsets != null) partNames = partNames.Except(_partOffsets.Keys).ToArray();
            // Suppress exploded view
            Dictionary<string, double[]>  partOffsets = RemoveExplodedView(partNames);
            //
            if (_partOffsets == null) _partOffsets = partOffsets;
            else
            {
                foreach (var entry in partOffsets) _partOffsets.Add(entry.Key, entry.Value);
            }
        }
        public bool ResumeExplodedView()
        {
            bool update = false;
            if (_partOffsets != null && _partOffsets.Count > 0)
            {
                ApplyExplodedView(_partOffsets);
                update = true;
            }
            _partOffsets = null;
            //
            return update;
        }
        public Dictionary<string, double[]> RemoveExplodedView(string[] partNames = null)
        {
            double[] offset;
            BasePart part;
            FeNode node;
            HashSet<int> movedNodes = new HashSet<int>();
            Dictionary<string, double[]> partOffsets = new Dictionary<string, double[]>();
            //
            if (partNames == null) partNames = _parts.Keys.ToArray();
            //
            foreach (var partName in partNames)
            {
                if (_parts.TryGetValue(partName, out part))
                {
                    part = _parts[partName];
                    offset = part.Offset;
                    //
                    if (offset != null && (offset[0] != 0 || offset[1] != 0 || offset[2] != 0))
                    {
                        foreach (var nodeId in part.NodeLabels.Except(movedNodes))
                        {
                            node = _nodes[nodeId];
                            node.X -= offset[0];
                            node.Y -= offset[1];
                            node.Z -= offset[2];
                            _nodes[nodeId] = node;
                        }
                        movedNodes.UnionWith(part.NodeLabels);
                        //
                        _parts[partName].Offset = new double[3];
                        part.BoundingBox.RemoveOffset(offset);
                        //
                        partOffsets.Add(partName, offset); // only add non-zero offsets
                    }
                }
            }
            if (movedNodes.Count > 0)
            {
                UpdateCompoundPartBoundingBoxes();
                foreach (var entry in _nodeSets) UpdateNodeSetCenterOfGravity(entry.Value);
                foreach (var entry in _referencePoints) UpdateReferencePoint(entry.Value);
            }
            return partOffsets;
        }
        /// <summary>
        /// A compound part holds no nodes of its own and is never given an exploded view offset, so its
        /// bounding box is read again from the sub parts that were moved. The bounding box is what the
        /// camera and the section view plane are placed by, and a stale one places them off the model.
        /// </summary>
        private void UpdateCompoundPartBoundingBoxes()
        {
            BasePart subPart;
            BoundingBox boundingBox;
            //
            foreach (var entry in _parts)
            {
                if (!(entry.Value is CompoundGeometryPart compoundPart)) continue;
                //
                boundingBox = new BoundingBox();
                foreach (string subPartName in compoundPart.SubPartNames)
                {
                    if (_parts.TryGetValue(subPartName, out subPart)) boundingBox.IncludeBox(subPart.BoundingBox);
                }
                compoundPart.BoundingBox = boundingBox;
            }
        }
        private List<List<BasePart>> GetAllConnectedParts(string[] partNames)
        {
            BasePart part;
            HashSet<BasePart> partsToInclude = new HashSet<BasePart>();
            foreach (var partName in partNames)
            {
                if (_parts.TryGetValue(partName, out part)) partsToInclude.Add(part);
            }
            //
            BasePart[] parts = _parts.Values.ToArray();
            HashSet<string> includedParts = new HashSet<string>();
            List<BasePart> connectedParts;
            List<List<BasePart>> allConnectedParts = new List<List<BasePart>>();
            //
            if (_meshRepresentation == MeshRepresentation.Geometry)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i] is CompoundGeometryPart cgp)
                    {
                        connectedParts = new List<BasePart>();
                        for (int j = 0; j < cgp.SubPartNames.Length; j++)
                        {
                            part = _parts[cgp.SubPartNames[j]];
                            if (partsToInclude.Contains(part))
                            {
                                connectedParts.Add(part);
                                includedParts.Add(cgp.SubPartNames[j]);
                            }
                        }
                        if (connectedParts.Count() > 0) allConnectedParts.Add(connectedParts);
                        //
                        includedParts.Add(parts[i].Name);   // add compound part
                    }
                }
                for (int i = 0; i < parts.Length; i++)
                {
                    if (partsToInclude.Contains(parts[i]) && !includedParts.Contains(parts[i].Name))
                    {
                        connectedParts = new List<BasePart>() { parts[i] };
                        allConnectedParts.Add(connectedParts);
                    }
                }
            }
            else if (_meshRepresentation == MeshRepresentation.Mesh || _meshRepresentation == MeshRepresentation.Results)
            {
                Node<BasePart> node1;
                Node<BasePart> node2;
                Graph<BasePart> graph = new Graph<BasePart>();
                Dictionary<BasePart, Node<BasePart>> keys = new Dictionary<BasePart, Node<BasePart>>();
                //
                for (int i = 0; i < parts.Length; i++)
                {
                    if (partsToInclude.Contains(parts[i]))
                    {
                        if (!keys.TryGetValue(parts[i], out node1))
                        {
                            node1 = new Node<BasePart>(parts[i]);
                            keys.Add(parts[i], node1);
                            graph.AddNode(node1);
                        }
                        //
                        for (int j = i + 1; j < parts.Length; j++)
                        {
                            if (partsToInclude.Contains(parts[j]) &&
                            parts[i].BoundingBox.Intersects(parts[j].BoundingBox, 0.01) &&
                            parts[i].NodeLabels.Intersect(parts[j].NodeLabels).Count() > 0)
                            {
                                if (!keys.TryGetValue(parts[j], out node2))
                                {
                                    node2 = new Node<BasePart>(parts[j]);
                                    keys.Add(parts[j], node2);
                                    graph.AddNode(node2);
                                }
                                graph.AddUndirectedEdge(node1, node2);
                            }
                        }
                    }
                }
                List<Graph<BasePart>> subGraphs = graph.GetConnectedSubgraphs();
                foreach (var subGraph in subGraphs)
                {
                    connectedParts = new List<BasePart>();
                    foreach (var node in subGraph.Nodes) connectedParts.Add(node.Value);
                    if (partsToInclude.Intersect(connectedParts).Count() > 0) allConnectedParts.Add(connectedParts);
                }
            }
            //
            return allConnectedParts;
        }
        private string[] ConnectedPartNames(string[] partNames)
        {
            if (partNames == null) return _parts.Keys.ToArray();
            else
            {
                HashSet<string> connectedPartNames = new HashSet<string>(partNames);
                // Get all part names that are connected to the given part names
                if (partNames != null)
                {
                    List<List<BasePart>> allConnectedParts = GetAllConnectedParts(_parts.Keys.ToArray());
                    foreach (var connectedParts in allConnectedParts)
                    {
                        if (connectedParts.Count > 1)
                        {
                            foreach (var connectedPart in connectedParts)
                            {
                                if (connectedPartNames.Contains(connectedPart.Name))
                                {
                                    // Add all connected part names
                                    foreach (var connectedPartForName in connectedParts)
                                        connectedPartNames.Add(connectedPartForName.Name);
                                    break;
                                }
                            }
                        }
                    }
                }
                return connectedPartNames.ToArray();
            }
        }
        // Colors
        public void ResetPartsColor()
        {
            foreach (var entry in _parts)
            {
                if (entry.Value.Color == Color.Gray) // gray is the default base part color
                    SetPartColorFromColorTable(entry.Value);
            }
        }
        public void SetPartColorFromColorTable(BasePart part)
        {
            part.Color = Globals.ColorTable[(part.PartId - 1) % Globals.ColorTable.Length];
        }
        // Mesh types
        /// <summary>
        /// Which faces of a shell part are meshed by a structured grid, by the one definition all meshers follow, and
        /// with submapped also the faces SubmapFaceDetector, RingFaceDetector, TubeFaceDetector, CapFaceDetector and
        /// LensFaceDetector find. A face with an edge inside it is among them only with internalEdges, for a mesher
        /// whose grid follows such an edge.
        /// </summary>
        public bool[] GetTransfiniteShellFaces(BasePart part, TransfiniteThreeSidedEnum threeSided, bool fourSided,
                                               double transfiniteAngleDeg, bool submapped = false,
                                               bool internalEdges = false)
        {
            Task<SubmapFace[]> submapFaces = null;
            Task<RingFace[]> ringFaces = null;
            Task<TubeFace[]> tubeFaces = null;
            Task<CapFace[]> capFaces = null;
            Task<LensFace[]> lensFaces = null;
            if (submapped)
            {
                submapFaces = Task.Run(() => SubmapFaceDetector.Detect(this, part, transfiniteAngleDeg));
                ringFaces = Task.Run(() => RingFaceDetector.Detect(this, part));
                tubeFaces = Task.Run(() => TubeFaceDetector.Detect(this, part));
                capFaces = Task.Run(() => CapFaceDetector.Detect(part));
                lensFaces = Task.Run(() => LensFaceDetector.Detect(this, part, transfiniteAngleDeg));
            }
            bool[] transfinite = TransfiniteFaceDetector.GetTransfiniteFaceFlags(this, part, threeSided, fourSided,
                                                                                 transfiniteAngleDeg,
                                                                                 submapped && internalEdges);
            if (!internalEdges)
            {
                for (int i = 0; i < transfinite.Length; i++)
                    transfinite[i] &= !TransfiniteFaceDetector.HasInternalEdges(part.Visualization, i);
            }
            if (submapped)
            {
                try
                {
                    Task.WaitAll(submapFaces, ringFaces, tubeFaces, capFaces, lensFaces);
                }
                catch (AggregateException ex)
                {
                    throw ex.InnerException;
                }
                foreach (var face in submapFaces.Result) transfinite[face.FaceId] = true;
                foreach (var face in ringFaces.Result) transfinite[face.FaceId] = true;
                foreach (var face in tubeFaces.Result) transfinite[face.FaceId] = true;
                foreach (var face in capFaces.Result) transfinite[face.FaceId] = true;
                foreach (var face in lensFaces.Result) transfinite[face.FaceId] = true;
                int[] faceIds = Enumerable.Range(0, transfinite.Length).Where(i => !transfinite[i]).ToArray();
                foreach (var face in SubmapFaceDetector.DetectByTurnSearch(this, part, faceIds))
                    transfinite[face.FaceId] = true;
            }
            return transfinite;
        }

        #endregion #################################################################################################################

        #region Renumber  ##########################################################################################################
        public void RenumberNodes(int startId = 0)
        {
            Dictionary<int, int> oldIdNewId = new Dictionary<int, int>();
            Dictionary<int, FeNode> renNodes = new Dictionary<int, FeNode>();
            int oldId;
            int newId = startId;
            FeNode newNode;
            HashSet<int> referencePointNodeIds = GetReferencePointNodeIds();
            // Renumber nodes and fill the lookup map oldIds
            foreach (FeNode node in _nodes.Values)
            {
                newNode = node;
                oldId = node.Id;
                //
                while (referencePointNodeIds.Contains(newId)) newId++;
                oldIdNewId.Add(oldId, newId);
                newNode.Id = newId;
                renNodes.Add(newId, newNode);
                //
                newId++;
            }
            _nodes = renNodes;
            _maxNodeId = newId - 1;
            // Renumber by map
            RenumberNodeReferences(oldIdNewId);
        }
        public void RenumberNodeReferences(Dictionary<int, int> oldIdNewId)
        {
            // Renumber element nodes
            int nodeId;
            FeElement newElement;
            foreach (FeElement element in _elements.Values)
            {
                newElement = element;
                for (int i = 0; i < newElement.NodeIds.Length; i++)
                {
                    if (oldIdNewId.TryGetValue(newElement.NodeIds[i], out nodeId))
                        newElement.NodeIds[i] = nodeId;
                }
            }
            // Renumber node sets
            FeNodeSet nodeSet;
            foreach (var entry in _nodeSets)
            {
                nodeSet = entry.Value;
                for (int i = 0; i < nodeSet.Labels.Length; i++)
                {
                    if (oldIdNewId.TryGetValue(nodeSet.Labels[i], out nodeId))
                        nodeSet.Labels[i] = nodeId;
                }
                // Renumber selection
                if (nodeSet.CreationData != null)
                {
                    foreach (var node in nodeSet.CreationData.Nodes)
                    {
                        if (node is SelectionNodeIds snids)
                        {
                            if (snids.IsGeometryBased) { }
                            else if (snids.ItemIds == null) { }
                            else
                            {
                                for (int i = 0; i < snids.ItemIds.Length; i++)
                                {
                                    if (oldIdNewId.TryGetValue(snids.ItemIds[i], out nodeId))
                                        snids.ItemIds[i] = nodeId;
                                }
                            }
                        }
                    }
                }
            }
            // Renumber 3D part's nodes, visualization cells and edges
            BasePart part;
            foreach (var entry in _parts)
            {
                part = entry.Value;
                //
                for (int i = 0; i < part.NodeLabels.Length; i++)
                {
                    if (oldIdNewId.TryGetValue(part.NodeLabels[i], out nodeId))
                        part.NodeLabels[i] = nodeId;
                }
                //
                part.RenumberVisualizationNodes(oldIdNewId);
            }
            _visibilityCache = null;    // the part labels were renumbered in place
            // Renumber node-element map - renumbering only nodes does not work when this is called after merge coincident nodes
            UpdateNodeIdElementIds();
        }
        public void RenumberElements(int startId = 0)
        {
            Dictionary<int, int> oldIdNewId = new Dictionary<int, int>();
            Dictionary<int, FeElement> renumberedElements = new Dictionary<int, FeElement>();
            int oldId;
            int newId = startId;
            FeElement newElement;
            // Renumber elements and fill the lookup map oldIds
            foreach (var entry in _elements)
            {
                newElement = entry.Value;
                oldId = entry.Key;
                //
                oldIdNewId.Add(oldId, newId);
                newElement.Id = newId;
                renumberedElements.Add(newId, newElement);
                //
                newId++;
            }
            _elements = renumberedElements;
            _maxElementId = newId - 1;
            // Renumber element sets
            FeElementSet elementSet;
            foreach (var entry in _elementSets)
            {
                elementSet = entry.Value;
                if (elementSet.CreatedFromParts) continue;
                //
                for (int i = 0; i < elementSet.Labels.Length; i++)
                {
                    elementSet.Labels[i] = oldIdNewId[elementSet.Labels[i]];
                }
                // Renumber selection
                if (elementSet.CreationData != null)
                {                    
                    foreach (var node in elementSet.CreationData.Nodes)
                    {
                        if (node is SelectionNodeIds snids)
                        {
                            for (int i = 0; i < snids.ItemIds.Length; i++)
                            {
                                snids.ItemIds[i] = oldIdNewId[snids.ItemIds[i]];
                            }
                        }
                    }
                }
            }
            // Renumber surface faceIds
            int faceId;
            FeSurface surface;
            foreach (var entry in _surfaces)
            {
                surface = entry.Value;
                if (surface.FaceIds != null)
                {
                    for (int i = 0; i < surface.FaceIds.Length; i++)
                    {
                        faceId = surface.FaceIds[i] % 10;
                        oldId = surface.FaceIds[i] / 10;
                        newId = oldIdNewId[oldId];
                        surface.FaceIds[i] = newId * 10 + faceId;
                    }
                }
            }
            BasePart part;
            foreach (var entry in _parts)
            {
                // Renumber parts
                part = entry.Value;
                for (int i = 0; i < part.Labels.Length; i++)
                {
                    part.Labels[i] = oldIdNewId[part.Labels[i]];
                }
                // Renumber 3D part's visualization cells
                part.RenumberVisualizationElements(oldIdNewId);
            }
            _visibilityCache = null;    // the part labels were renumbered in place
            // Renumber node-element map
            HashSet<int> newIds;
            foreach (var entry in _nodeIdElementIds)
            {
                newIds = new HashSet<int>();
                foreach (var elementId in entry.Value) newIds.Add(oldIdNewId[elementId]);
                entry.Value.Clear();
                entry.Value.UnionWith(newIds);
            }
        }
        public void RenumberParts(HashSet<int> reservedIds)
        {
            if (reservedIds != null)
            {
                int id;
                Dictionary<int, int> newId = new Dictionary<int, int>();
                foreach (var part in _parts)
                {
                    if (reservedIds.Contains(part.Value.PartId))
                    {
                        id = 1;
                        while (reservedIds.Contains(id)) id++;
                    }
                    else id = part.Value.PartId;
                    //
                    newId.Add(part.Value.PartId, id);
                    part.Value.PartId = id;
                    reservedIds.Add(id);
                }
                //
                foreach (var entry in _elements) entry.Value.PartId = newId[entry.Value.PartId];
            }
        }
        public void ChangePartId(string partName, int newPartId)
        {
            int oldPartId;
            BasePart part = _parts[partName];
            oldPartId = part.PartId;
            if (newPartId == oldPartId) return;
            // Renumber
            part.PartId = newPartId;
            foreach (var elementId in part.Labels) _elements[elementId].PartId = newPartId;
        }

        #endregion #################################################################################################################

        #region Surfaces  ##########################################################################################################
        public void GetSurfaceGeometry(string name, out double[][] nodeCoor, out int[][] cells, out int[] cellTypes,
                                       bool onlyVisible)
        {
            GetSurfaceGeometry(name, out nodeCoor, out cells, out cellTypes, out _, onlyVisible);
        }
        public void GetSurfaceGeometry(string name, out double[][] nodeCoor, out int[][] cells, out int[] cellTypes,
                                       out int[] cellElementIds, bool onlyVisible, bool splitAtFaceEdges = true)
        {
            FeSurface surface = _surfaces[name];
            KeyValuePair<FeFaceName, string>[] elementSets = surface.ElementFaces.ToArray();
            //
            List<int[]> cellList = new List<int[]>();
            List<int> cellElementIdList = new List<int>();
            FeElement element;
            //
            Dictionary<int, bool> partVisibilities = new Dictionary<int, bool>();
            foreach (var entry in _parts) partVisibilities.Add(entry.Value.PartId, entry.Value.Active && entry.Value.Visible);
            //
            foreach (var entry in elementSets)
            {
                foreach (int elementId in _elementSets[entry.Value].Labels)
                {
                    element = _elements[elementId];
                    if (!(onlyVisible && !partVisibilities[element.PartId]))
                    {
                        cellList.Add(element.GetVtkCellFromFaceName(entry.Key));
                        cellElementIdList.Add(elementId);
                    }
                }
            }
            cells = cellList.ToArray();
            cellElementIds = cellElementIdList.ToArray();
            //
            GetSurfaceGeometry(cells, out _, out nodeCoor, out cellTypes, splitAtFaceEdges);
        }
        public void GetSurfaceGeometry(int[][] cells, out double[][] nodeCoor, out int[] cellTypes)
        {
            GetSurfaceGeometry(cells, out int[] nodeIds, out nodeCoor, out cellTypes);
        }
        public void GetSurfaceGeometry(int[][] cells, out int[] nodeIds, out double[][] nodeCoor, out int[] cellTypes,
                                       bool splitAtFaceEdges = true)
        {
            // A node shared by cells of different geometry faces is duplicated, as in the drawn parts, so that the
            // shading normals are not averaged over the edges between the faces
            int[] cellGroupIds = splitAtFaceEdges ? GetSurfaceCellGroupIdsSplitByFaceEdges(cells) : new int[cells.Length];
            List<int> nodeIdsList = new List<int>();
            List<double[]> nodeCoorList = new List<double[]>();
            Dictionary<long, int> groupNodeIdNewId = new Dictionary<long, int>();
            long groupNodeId;
            int newId;
            // Renumber triangles and add cell type
            cellTypes = new int[cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                for (int j = 0; j < cells[i].Length; j++)
                {
                    groupNodeId = ((long)cellGroupIds[i] << 32) | (uint)cells[i][j];
                    if (!groupNodeIdNewId.TryGetValue(groupNodeId, out newId))
                    {
                        newId = nodeIdsList.Count;
                        nodeIdsList.Add(cells[i][j]);
                        nodeCoorList.Add(_nodes[cells[i][j]].Coor);
                        groupNodeIdNewId.Add(groupNodeId, newId);
                    }
                    cells[i][j] = newId;
                }
                //
                if (cells[i].Length == 2) cellTypes[i] = (int)vtkCellType.VTK_LINE;
                else if (cells[i].Length == 3) cellTypes[i] = (int)vtkCellType.VTK_TRIANGLE;
                else if (cells[i].Length == 4) cellTypes[i] = (int)vtkCellType.VTK_QUAD;
                else if (cells[i].Length == 6) cellTypes[i] = (int)vtkCellType.VTK_QUADRATIC_TRIANGLE;
                else if (cells[i].Length == 8) cellTypes[i] = (int)vtkCellType.VTK_QUADRATIC_QUAD;
                else throw new NotSupportedException();
            }
            nodeIds = nodeIdsList.ToArray();
            nodeCoor = nodeCoorList.ToArray();
        }
        private int[] GetSurfaceCellGroupIdsSplitByFaceEdges(int[][] cells)
        {
            HashSet<int> cellNodeIds = new HashSet<int>();
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].Length > 2) cellNodeIds.UnionWith(cells[i]);
            }
            // The edges between two different faces - a seam edge borders only one face
            int[] edgeFaceCount;
            int[] edgeCell;
            HashSet<int> faceEdgeIds = new HashSet<int>();
            HashSet<long> faceBorderEdgeKeys = new HashSet<long>();
            VisualizationData visualization;
            foreach (var entry in _parts)
            {
                visualization = entry.Value.Visualization;
                if (visualization == null || visualization.FaceEdgeIds == null || visualization.EdgeCells == null ||
                    visualization.EdgeCellIdsByEdge == null) continue;
                //
                edgeFaceCount = new int[visualization.EdgeCellIdsByEdge.Length];
                for (int i = 0; i < visualization.FaceEdgeIds.Length; i++)
                {
                    faceEdgeIds.Clear();
                    faceEdgeIds.UnionWith(visualization.FaceEdgeIds[i]);
                    foreach (int edgeId in faceEdgeIds) edgeFaceCount[edgeId]++;
                }
                for (int i = 0; i < edgeFaceCount.Length; i++)
                {
                    if (edgeFaceCount[i] < 2) continue;
                    foreach (int edgeCellId in visualization.EdgeCellIdsByEdge[i])
                    {
                        edgeCell = visualization.EdgeCells[edgeCellId];
                        if (cellNodeIds.Contains(edgeCell[0]) && cellNodeIds.Contains(edgeCell[1]))
                            faceBorderEdgeKeys.Add(GetUndirectedEdgeKey(edgeCell[0], edgeCell[1]));
                    }
                }
            }
            // Join the cells over the cell edges that do not border a face
            int[] parentIds = new int[cells.Length];
            for (int i = 0; i < parentIds.Length; i++) parentIds[i] = i;
            //
            int numOfCorners;
            int otherCellId;
            long edgeKey;
            Dictionary<long, int> edgeKeyCellId = new Dictionary<long, int>();
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].Length <= 2) continue;
                numOfCorners = cells[i].Length == 6 ? 3 : cells[i].Length == 8 ? 4 : cells[i].Length;
                for (int j = 0; j < numOfCorners; j++)
                {
                    edgeKey = GetUndirectedEdgeKey(cells[i][j], cells[i][(j + 1) % numOfCorners]);
                    if (faceBorderEdgeKeys.Contains(edgeKey)) continue;
                    //
                    if (edgeKeyCellId.TryGetValue(edgeKey, out otherCellId))
                        parentIds[GetRootId(parentIds, i)] = GetRootId(parentIds, otherCellId);
                    else edgeKeyCellId.Add(edgeKey, i);
                }
            }
            // Lines have no shading and all stay connected
            int[] cellGroupIds = new int[cells.Length];
            for (int i = 0; i < cells.Length; i++) cellGroupIds[i] = cells[i].Length <= 2 ? -1 : GetRootId(parentIds, i);
            return cellGroupIds;
        }
        private static long GetUndirectedEdgeKey(int nodeId1, int nodeId2)
        {
            if (nodeId1 > nodeId2) return ((long)nodeId2 << 32) | (uint)nodeId1;
            else return ((long)nodeId1 << 32) | (uint)nodeId2;
        }
        private static int GetRootId(int[] parentIds, int id)
        {
            while (parentIds[id] != id)
            {
                parentIds[id] = parentIds[parentIds[id]];
                id = parentIds[id];
            }
            return id;
        }
        public void GetSurfaceEdgesGeometry(string name, out double[][] nodeCoor, out int[][] cells, out int[] vtkCellTypes,
                                            bool onlyVisible)
        {
            FeSurface surface = _surfaces[name];
            KeyValuePair<FeFaceName, string>[] elementSets = surface.ElementFaces.ToArray();
            //
            List<int[]> cellList = new List<int[]>();
            List<ElementFaceType> elementFaceTypes = new List<ElementFaceType>();
            FeElement element;
            //
            Dictionary<int, bool> partVisibilities = new Dictionary<int, bool>();
            foreach (var entry in _parts) partVisibilities.Add(entry.Value.PartId, entry.Value.Active && entry.Value.Visible);
            //
            foreach (var entry in elementSets)
            {                
                foreach (int elementId in _elementSets[entry.Value].Labels)
                {
                    element = _elements[elementId];
                    // Skip shell edge faces
                    if (element is FeElement2D && !(entry.Key == FeFaceName.S1 || entry.Key == FeFaceName.S2))
                        elementFaceTypes.Add(ElementFaceType.Edge);
                    else elementFaceTypes.Add(ElementFaceType.Face);
                    //
                    if (!(onlyVisible && !partVisibilities[element.PartId])) cellList.Add(element.GetVtkCellFromFaceName(entry.Key));
                }
            }
            // Get edges
            cells = GetFreeEdgesFromVisualizationCells(cellList.ToArray(), elementFaceTypes.ToArray());
            //
            GetSurfaceEdgesGeometry(cells, out int[] nodeIds, out nodeCoor, out vtkCellTypes);
        }
        public void GetSurfaceEdgesGeometry(int[][] cells, out int[] nodeIds, out double[][] nodeCoor, out int[] vtkCellTypes)
        {
            // Get the node ids of the used nodes
            HashSet<int> nodesNeeded = new HashSet<int>();
            for (int i = 0; i < cells.Length; i++) nodesNeeded.UnionWith(cells[i]);
            // Create node array and a lookup table
            nodeCoor = new double[nodesNeeded.Count][];
            nodeIds = new int[nodesNeeded.Count];
            Dictionary<int, int> oldNew = new Dictionary<int, int>();
            int count = 0;
            //
            foreach (int id in nodesNeeded)
            {
                nodeIds[count] = id;
                nodeCoor[count] = _nodes[id].Coor;
                oldNew.Add(id, count);
                count++;
            }
            // Renumber edge cell node ids
            vtkCellTypes = new int[cells.Length];
            //
            for (int i = 0; i < cells.Length; i++)
            {
                for (int j = 0; j < cells[i].Length; j++) cells[i][j] = oldNew[cells[i][j]];
                //
                if (cells[i].Length == 2) vtkCellTypes[i] = (int)vtkCellType.VTK_LINE;
                else if (cells[i].Length == 3) vtkCellTypes[i] = (int)vtkCellType.VTK_QUADRATIC_EDGE;
                else throw new NotSupportedException();
            }
        }
        //
        public void CreateSurfaceItems(FeSurface surface)
        {
            surface.ClearElementFaces();     // area = 0;
            //
            if (surface.Type == FeSurfaceType.Node) CreateSurfaceNodeSet(surface);
            else if (surface.Type == FeSurfaceType.Element) CreateSurfaceFaces(surface);
            else throw new CaeException("Surface type not supported.");
        }
        private void CreateSurfaceNodeSet(FeSurface surface)
        {
            double area;
            int[] nodeIds;
            FeSurfaceFaceTypes surfaceFaceTypes;
            Dictionary<FeFaceName, List<int>> elementSets;
            //
            if (surface.CreatedFrom == FeSurfaceCreatedFrom.Selection)
            {
                GetNodeIdsElementSetsFromFaceIds(surface.FaceIds, out nodeIds, out elementSets, out area, out surfaceFaceTypes);
                // Node set
                string nodeSetName = GetNextFreeInternalName(_nodeSets, surface.Name);
                FeNodeSet nodeSet = new FeNodeSet(nodeSetName, nodeIds);
                nodeSet.Internal = true;
                UpdateNodeSetCenterOfGravity(nodeSet);
                _nodeSets.Add(nodeSetName, nodeSet);
                surface.NodeSetName = nodeSetName;
                surface.SurfaceFaceTypes = surfaceFaceTypes;
            }
            else if (surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet)
            {
                surface.NodeSetName = surface.CreatedFromNodeSetName;
            }
            else throw new NotSupportedException();
            //
            surface.Area = 0;
        }
        private void CreateSurfaceFaces(FeSurface surface)
        {
            double area;
            int[] nodeIds;
            FeSurfaceFaceTypes surfaceFaceTypes = FeSurfaceFaceTypes.Unknown;
            Dictionary<FeFaceName, List<int>> elementSets;
            //
            surface.ClearElementFaces(); // area = 0 
            //
            if (surface.CreatedFrom == FeSurfaceCreatedFrom.Selection || surface.CreatedFrom == FeSurfaceCreatedFrom.Faces)
            {
                GetNodeIdsElementSetsFromFaceIds(surface.FaceIds, out nodeIds, out elementSets, out area, out surfaceFaceTypes);
                surface.Area = area;
                surface.SurfaceFaceTypes = surfaceFaceTypes;
            }
            else if (surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet)
            {
                CreateSurfaceFacesFromNodeSet(surface, out nodeIds, out elementSets, out area, out surfaceFaceTypes);
                surface.Area = area;
                surface.SurfaceFaceTypes = surfaceFaceTypes;
            }
            else throw new NotSupportedException();
            //
            if (elementSets.Count == 0)
            {
                surface.NodeSetName = null;
                surface.ClearElementFaces();
                return;
            }
            // Node set
            string nodeSetName = GetNextFreeInternalName(_nodeSets, surface.Name);
            FeNodeSet nodeSet = new FeNodeSet(nodeSetName, nodeIds);
            nodeSet.Internal = true;
            UpdateNodeSetCenterOfGravity(nodeSet);
            _nodeSets.Add(nodeSetName, nodeSet);
            surface.NodeSetName = nodeSetName;
            // Element sets
            FeElementSet elementSet;
            string elementSetName;
            foreach (KeyValuePair<FeFaceName, List<int>> entry in elementSets)
            {
                elementSetName = GetNextFreeInternalName(_elementSets, surface.Name + "_" + entry.Key);
                elementSet = new FeElementSet(elementSetName, entry.Value.ToArray());
                elementSet.Internal = true;
                _elementSets.Add(elementSetName, elementSet);
                surface.AddElementFace(entry.Key, elementSetName);
            }
        }
        private void GetNodeAndElementIdsFromNodeSetSurface(FeSurface surface, out int[] nodeIds, out int[] elementIds,
                                                            out bool edgeBased)
        {
            edgeBased = false;
            if (surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet)
            {
                if (_nodeSets.ContainsKey(surface.CreatedFromNodeSetName))
                {
                    HashSet<int> surfaceNodeIds = new HashSet<int>(_nodeSets[surface.CreatedFromNodeSetName].Labels);
                    HashSet<int> visualizationNodeIds = new HashSet<int>();
                    HashSet<int> hashElementIds = new HashSet<int>();
                    // For each node get all elements
                    int elementId;
                    HashSet<int> allFreeEdgeNodeIds = new HashSet<int>();
                    foreach (var entry in _parts)
                    {
                        for (int i = 0; i < entry.Value.Visualization.Cells.Length; i++)
                        {
                            elementId = entry.Value.Visualization.CellIds[i];
                            foreach (var nodeId in entry.Value.Visualization.Cells[i])
                            {
                                if (surfaceNodeIds.Contains(nodeId))
                                {
                                    visualizationNodeIds.Add(nodeId);
                                    hashElementIds.Add(elementId);
                                }
                            }
                        }
                        //
                        allFreeEdgeNodeIds.UnionWith(entry.Value.Visualization.GetFreeEdgeNodeIds());
                    }
                    nodeIds = visualizationNodeIds.ToArray();
                    elementIds = hashElementIds.ToArray();
                    //
                    edgeBased = allFreeEdgeNodeIds.Intersect(visualizationNodeIds).Count() == visualizationNodeIds.Count;
                }
                else // return empty sets
                {
                    nodeIds = new int[0];
                    elementIds = new int[0];
                }
            }
            else throw new CaeException("The surface is not created from node set.");
        }
        public void GetNodeIdsElementSetsFromFaceIds(int[] surfaceFaceIds, out int[] nodeIds,
                                                     out Dictionary<FeFaceName, List<int>> elementSets,
                                                     out double area, out FeSurfaceFaceTypes surfaceFaceTypes)
        {
            nodeIds = null;
            elementSets = new Dictionary<FeFaceName, List<int>>();
            area = 0;
            //
            int vtkCellId;
            int elementId;
            FeFaceName faceName;
            List<int> elementIds;
            HashSet<int> allNodeIds = new HashSet<int>();
            //
            int[] cell;
            foreach (var faceId in surfaceFaceIds)
            {
                cell = GetCellFromFaceId(faceId, out ElementFaceType elementFaceType, out FeElement element);
                allNodeIds.UnionWith(cell);
                //
                GetElementIdVtkCellIdFromFaceId(faceId, out elementId, out vtkCellId);
                faceName = FeElement.FaceNameFromVtkCellId(vtkCellId);
                //
                area += element.GetArea(faceName, _nodes);
                //
                if (elementSets.TryGetValue(faceName, out elementIds)) elementIds.Add(element.Id);
                else elementSets.Add(faceName, new List<int>() { element.Id });
            }
            nodeIds = allNodeIds.ToArray();
            //
            surfaceFaceTypes = GetSurfaceTypeFromFaceIds(surfaceFaceIds);
        }
        private FeSurfaceFaceTypes GetSurfaceTypeFromFaceIds(IEnumerable<int> surfaceFaceIds)
        {
            FeSurfaceFaceTypes surfaceFaceTypes = FeSurfaceFaceTypes.Unknown;
            if (surfaceFaceIds.Count() > 0)
            {
                HashSet<FeSurfaceFaceTypes> allSurfaceFaceTypes = GetSurfaceFaceTypesFromFaceIds(surfaceFaceIds);
                if (allSurfaceFaceTypes.Count == 1) surfaceFaceTypes = allSurfaceFaceTypes.First();
                else if (allSurfaceFaceTypes.Count > 1)
                    surfaceFaceTypes = allSurfaceFaceTypes.First();
                else throw new NotSupportedException();
            }
            return surfaceFaceTypes;
        }
        private void CreateSurfaceFacesFromNodeSet(FeSurface surface, out int[] nodeIds,
                                                   out Dictionary<FeFaceName, List<int>> elementSets,
                                                   out double area, out FeSurfaceFaceTypes surfaceFaceTypes)
        {
            int[] elementIds;
            bool edgeBased;
            GetNodeAndElementIdsFromNodeSetSurface(surface, out nodeIds, out elementIds, out edgeBased);
            // To speed up the search
            HashSet<int> nodeSetLookUp = new HashSet<int>(nodeIds);
            //
            area = 0;
            FeElement element;
            List<int> elementIdList;
            Dictionary<FeFaceName, double> faces;
            HashSet<int> faceIds = new HashSet<int>();
            elementSets = new Dictionary<FeFaceName, List<int>>();
            //
            foreach (int elementId in elementIds)
            {
                element = _elements[elementId];
                faces = element.GetFaceNamesAndAreasFromNodeSet(nodeSetLookUp, _nodes, edgeBased);
                //
                foreach (var entry in faces)
                {
                    area += entry.Value;
                    //
                    if (elementSets.TryGetValue(entry.Key, out elementIdList)) elementIdList.Add(elementId);
                    else elementSets.Add(entry.Key, new List<int>() { elementId });
                    //
                    faceIds.Add(elementId * 10 + FeElement.VtkCellIdFromFaceName(entry.Key));
                }
            }
            //
            surfaceFaceTypes = FeSurfaceFaceTypes.Unknown;
            if (faceIds.Count > 0)
            {
                HashSet<FeSurfaceFaceTypes> allSurfaceFaceTypes = GetSurfaceFaceTypesFromFaceIds(faceIds);
                if (allSurfaceFaceTypes.Count == 1) surfaceFaceTypes = allSurfaceFaceTypes.First();
                else if (!surface.TemporarySurface) throw new NotSupportedException();
            }
        }
        public HashSet<FeSurfaceFaceTypes> GetSurfaceFaceTypesFromFaceIds(IEnumerable<int> faceIds)
        {
            int elementId;
            int vtkCellId;
            FeElement element;
            HashSet<FeSurfaceFaceTypes> allSurfaceFaceTypes = new HashSet<FeSurfaceFaceTypes>();
            foreach (var faceId in faceIds)
            {
                GetElementIdVtkCellIdFromFaceId(faceId, out elementId, out vtkCellId);
                element = _elements[elementId];
                //
                if (element is FeElement1D) allSurfaceFaceTypes.Add(FeSurfaceFaceTypes.BeamFaces);
                else if (element is FeElement2D)
                {
                    GetElementIdVtkCellIdFromFaceId(faceId, out elementId, out vtkCellId);
                    if (vtkCellId <= 1) allSurfaceFaceTypes.Add(FeSurfaceFaceTypes.ShellFaces);
                    else allSurfaceFaceTypes.Add(FeSurfaceFaceTypes.ShellEdgeFaces);
                }
                else if (element is FeElement3D) allSurfaceFaceTypes.Add(FeSurfaceFaceTypes.SolidFaces);
                else throw new NotSupportedException();
            }
            return allSurfaceFaceTypes;
        }
        public void GetElementIdVtkCellIdFromFaceId(int faceId, out int elementId, out int vtkCellId)
        {
            elementId = faceId / 10;
            vtkCellId = faceId % 10;
        }
        public int[] GetCellFromFaceId(int faceId, out ElementFaceType elementFaceType, out FeElement element)
        {
            int elementId;
            int vtkCellId;
            GetElementIdVtkCellIdFromFaceId(faceId, out elementId, out vtkCellId);
            //
            FeFaceName faceName = FeElement.FaceNameFromVtkCellId(vtkCellId);
            //
            if (_elements.TryGetValue(elementId, out element))
            {
                if (element is FeElement3D element3D)
                {
                    elementFaceType = ElementFaceType.Face;
                    return element3D.GetVtkCellFromFaceName(faceName);
                }
                else if (element is FeElement2D element2D)    // shell and geometry
                {
                    if (vtkCellId <= 1) elementFaceType = ElementFaceType.Face;
                    else elementFaceType = ElementFaceType.Edge;
                    //
                    return element2D.GetVtkCellFromFaceName(faceName);
                }
                else throw new NotSupportedException();
            }
            else throw new CaeException("The selected face id does not exist.");
        }
        //
        public static string GetNextFreeInternalName<T>(IDictionary<string, T> dictionary, string postFix)
        {
            return dictionary.GetNextNumberedKey(Globals.InternalName, "_" + postFix);
        }
        public static string GetNextFreeSelectionName<T>(IDictionary<string, T> dictionary, string postFix)
        {
            return dictionary.GetNextNumberedKey(Globals.InternalSelectionName, "_" + postFix);
        }
        // The journal, the propagation of a step and the reader of the history results have only the name of a
        // region to tell a set or a surface made from a selection by, so a name the user gives must not start as one
        public static string GetReservedNameError(string name)
        {
            if (name == null || !name.StartsWith(Globals.InternalSelectionName, StringComparison.OrdinalIgnoreCase))
                return null;
            //
            return "The name cannot start with '" + Globals.InternalSelectionName + "', which is reserved for the " +
                   "regions the application makes from a selection: '" + name + "'.";
        }
        //
        public FeNodeSet GetSurfaceNodeSet(string surfaceName)
        {
            FeSurface surface;

            if (_surfaces.TryGetValue(surfaceName, out surface)) return _nodeSets[surface.NodeSetName];
            else return null;
        }
        public FeNodeSet GetRegionNodeSet(string regionName, RegionTypeEnum regionType)
        {
            if (regionType == RegionTypeEnum.NodeSetName) return _nodeSets[regionName];
            else if (regionType == RegionTypeEnum.SurfaceName) return _nodeSets[_surfaces[regionName].NodeSetName];
            else throw new NotSupportedException();
        }
        public void GetRegionNodeIdsAndCoordinates(string regionName, RegionTypeEnum regionType, out int[] nodeIds,
                                                   out double[][] coordinates)
        {
            nodeIds = GetRegionNodeSet(regionName, regionType).Labels.ToArray();
            coordinates = new double[nodeIds.Length][];
            for (int i = 0; i < nodeIds.Length; i++) coordinates[i] = _nodes[nodeIds[i]].Coor;
        }
        public double GetSurfaceArea(int geometrySurfaceId)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometrySurfaceId);
            BasePart part = GetPartFromId(itemTypePartIds[2]);
            return part.Visualization.FaceAreas[itemTypePartIds[0]];
        }
        public int[][] GetSurfaceCells(int geometrySurfaceId, out ElementFaceType[] elementFaceTypes)
        {
            return GetSurfaceCells(geometrySurfaceId, out elementFaceTypes, out _);
        }
        public int[][] GetSurfaceCells(int geometrySurfaceId, out ElementFaceType[] elementFaceTypes,
                                       out int[] cellElementIds)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometrySurfaceId);
            BasePart part = GetPartFromId(itemTypePartIds[2]);
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            int[] cellIds = part.Visualization.CellIdsByFace[itemTypePartIds[0]];
            int[] visualizationCellIds = part.Visualization.CellIds;
            int[][] cells = new int[cellIds.Length][];
            elementFaceTypes = new ElementFaceType[cellIds.Length];
            cellElementIds = visualizationCellIds != null ? new int[cellIds.Length] : null;
            //
            ElementFaceType elementFaceType = ElementFaceType.Face;
            if (geomType == GeometryType.ShellEdgeSurface) elementFaceType = ElementFaceType.Edge;
            else if (geomType == GeometryType.Vertex) elementFaceType = ElementFaceType.Vertex;
            //
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = part.Visualization.Cells[cellIds[i]].ToArray();
                elementFaceTypes[i] = elementFaceType;
                if (cellElementIds != null) cellElementIds[i] = visualizationCellIds[cellIds[i]];
            }
            return cells;
        }
        //
        public double[] GetSurfaceCG(string surfaceName)
        {
            FeSurface surface;
            HashSet<int> inactiveElementIds = GetInactiveElementIds();
            //
            if (_surfaces.TryGetValue(surfaceName, out surface))
            {
                if (surface.Type == FeSurfaceType.Node)
                {
                    return _nodeSets[surface.NodeSetName].CenterOfGravity;
                }
                else if (surface.Type == FeSurfaceType.Element)
                {
                    double area = 0;
                    double[] cg = new double[3];
                    double elArea;
                    double[] elCg;
                    if (surface.ElementFaces != null)
                    {
                        foreach (var entry in surface.ElementFaces)
                        {
                            foreach (var elementId in _elementSets[entry.Value].Labels)
                            {
                                if (inactiveElementIds.Count > 0 && inactiveElementIds.Contains(elementId)) continue;
                                //
                                elCg = _elements[elementId].GetFaceCG(entry.Key, _nodes, out elArea);
                                cg[0] += elCg[0] * elArea;
                                cg[1] += elCg[1] * elArea;
                                cg[2] += elCg[2] * elArea;
                                area += elArea;
                            }
                        }
                        if (area != 0)
                        {
                            cg[0] /= area;
                            cg[1] /= area;
                            cg[2] /= area;
                        }
                    }
                    //
                    return cg;
                }
                else throw new CaeException("The surface type is not supported.");
            }
            //
            return new double[3];
        }
        public double[] GetSurfaceNormal(string surfaceName)
        {
            FeSurface surface;
            if (_surfaces.TryGetValue(surfaceName, out surface))
            {
                if (surface.Type == FeSurfaceType.Element)
                {
                    double elArea = 0;
                    double[] normal = new double[3];
                    double[] elNormal;
                    foreach (var entry in surface.ElementFaces)
                    {
                        foreach (var elementId in _elementSets[entry.Value].Labels)
                        {
                            GetElementFaceNormalAndArea(elementId, entry.Key, out elNormal, out elArea);
                            normal[0] += elNormal[0] * elArea;
                            normal[1] += elNormal[1] * elArea;
                            normal[2] += elNormal[2] * elArea;
                        }
                    }
                    //
                    double len = Math.Sqrt(Math.Pow(normal[0], 2) + Math.Pow(normal[1], 2) + Math.Pow(normal[2], 2));
                    if (len > 0)
                    {
                        normal[0] /= len;
                        normal[1] /= len;
                        normal[2] /= len;
                        return normal;
                    }
                }
                else throw new CaeException("The surface type is not supported.");
            }
            //
            return new double[3];
        }

        public BoundingBox GetSurfaceBoundingBox(string surfaceName)
        {
            FeSurface surface = _surfaces[surfaceName];
            FeNodeSet nodeSet = _nodeSets[surface.NodeSetName];
            BoundingBox bb = new BoundingBox();
            if (nodeSet.Labels.Length > 0)
            {
                bb.IncludeFirstCoor(_nodes[nodeSet.Labels[0]].Coor);
                //
                for (int i = 0; i < nodeSet.Labels.Length; i++) bb.IncludeCoorFast(_nodes[nodeSet.Labels[i]].Coor);
            }
            return bb;
        }
        #endregion #################################################################################################################

        #region Extraction  ########################################################################################################
        public bool IsShellElementFrontFaceSelected(int elementId, double[] selectionDirection)
        {
            if (selectionDirection != null)
            {
                FeElement element;
                if (_elements.TryGetValue(elementId, out element))
                {
                    if (element is FeElement2D)
                    {
                        // Front face is S2
                        GetElementFaceNormal(elementId, FeFaceName.S2, out double[] elementNormal);
                        //
                        Vec3D n1 = new Vec3D(selectionDirection);
                        Vec3D n2 = new Vec3D(elementNormal);
                        double cross = Vec3D.DotProduct(n1, n2);
                        //
                        if (cross > 0) return false;
                    }
                }
            }
            return true;
        }
        public int[] GetPartNodeIds(int elementId)
        {
            int partId = _elements[elementId].PartId;
            BasePart part = GetPartFromId(partId);
            return part.NodeLabels;
        }
        public int[] GetPartElementIds(int elementId)
        {
            int partId = _elements[elementId].PartId;
            BasePart part = GetPartFromId(partId);
            return part.Labels.ToArray();
        }
        public int[] GetSurfaceElementIds(string surfaceName)
        {
            FeSurface surface;
            HashSet<int> elementIds = new HashSet<int>();
            //
            if (_surfaces.TryGetValue(surfaceName, out surface))
            {
                foreach (var entry in surface.ElementFaces)
                {
                    elementIds.UnionWith(_elementSets[entry.Value].Labels);
                }
            }
            return elementIds.ToArray();
        }
        public int GetCellFaceNodeIdClosestToPoint(double[] point, int[] cellFaceNodeIds)
        {
            double distance;
            double minDistance = double.MaxValue;
            int minId = -1;
            double[] coor;
            //
            for (int i = 0; i < cellFaceNodeIds.Length; i++)
            {
                coor = _nodes[cellFaceNodeIds[i]].Coor;
                distance = Math.Pow(coor[0] - point[0], 2) + Math.Pow(coor[1] - point[1], 2) +
                           Math.Pow(coor[2] - point[2], 2);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    minId = i;
                }
            }
            return cellFaceNodeIds[minId];
        }
        public int GetCellFaceNodeIdClosestToPoint(double[] point, int[] cellFaceNodeIds, double[][] cellFaceNodeCoor)
        {
            double distance;
            double minDistance = double.MaxValue;
            int minId = -1;
            double[] coor;
            //
            for (int i = 0; i < cellFaceNodeCoor.Length; i++)
            {
                coor = cellFaceNodeCoor[i];
                distance = Math.Pow(coor[0] - point[0], 2) + Math.Pow(coor[1] - point[1], 2) +
                           Math.Pow(coor[2] - point[2], 2);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    minId = i;
                }
            }
            return cellFaceNodeIds[minId];
        }
        public int[][] GetEdgeCells(int elementId, int[] edgeNodeIds)
        {
            BasePart part;
            int partEdgeId;
            return GetEdgeCells(elementId, edgeNodeIds, out part, out partEdgeId);
        }
        public int GetEdgeGeometryIdFromNodeIds(int elementId, int[] edgeNodeIds)
        {
            BasePart part;
            int partEdgeId;
            GetEdgeCells(elementId, edgeNodeIds, out part, out partEdgeId);
            int geometryId = GetGeometryId(partEdgeId, (int)GeometryType.Edge, part.PartId);
            return geometryId;
        }
        public int[][] GetEdgeCells(int elementId, int[] edgeNodeIds, out BasePart part, out int edgeId)
        {
            // Get all faces containing at least 1 node id
            // Face id = 10 * elementId + vtkCellId
            int[] faceIds = GetVisualizationFaceIds(edgeNodeIds, new int[] { elementId }, false, false,
                                                    FrontBackBothFaceSideEnum.Front);
            bool add;
            int[] cell = null;
            FeElement element = null;
            HashSet<int> hashCell = new HashSet<int>();
            HashSet<int> allCells = new HashSet<int>();
            // Find the first face containing all edge node ids and save it to allCells
            foreach (int faceId in faceIds)
            {
                // The same element is always returned, but not the same cell
                cell = GetCellFromFaceId(faceId, out ElementFaceType elementFaceType, out element);
                if (cell.Length < edgeNodeIds.Length) continue;
                //
                hashCell.Clear();
                hashCell.UnionWith(cell);
                allCells.UnionWith(cell);
                add = true;
                for (int i = 0; i < edgeNodeIds.Length; i++)
                {
                    if (!hashCell.Contains(edgeNodeIds[i]))
                    {
                        add = false;
                        break;
                    }
                }
                if (add) break;
            }
            // Find "surface" edge cells that contain edgeNodeIds
            CompareIntArray comparer = new CompareIntArray();
            int edgeCellId;
            int[] edgeCell;
            Dictionary<int[], int> edgeCellEdgeId = new Dictionary<int[], int>(comparer);
            //
            edgeId = -1;
            part = GetPartContainingElementId(elementId);
            if (part == null) return null;
            VisualizationData visualization = part.Visualization;
            HashSet<int> intersection = new HashSet<int>();
            // For each edge
            for (int i = 0; i < visualization.EdgeCellIdsByEdge.Length; i++)
            {
                // For each edge cell
                for (int j = 0; j < visualization.EdgeCellIdsByEdge[i].Length; j++)
                {
                    edgeCellId = visualization.EdgeCellIdsByEdge[i][j];
                    edgeCell = visualization.EdgeCells[edgeCellId].ToArray();
                    //
                    intersection.Clear();
                    intersection.UnionWith(edgeCell);
                    intersection.IntersectWith(edgeNodeIds);
                    //
                    if (intersection.Count > 0) edgeCellEdgeId.Add(edgeCell, i);
                }
            }
            // If the face is connected to more than one "surface" edge, find the one with the most equal nodes
            if (edgeCellEdgeId.Count == 1) edgeId = edgeCellEdgeId.Values.First();
            else if (edgeCellEdgeId.Count > 1)
            {
                int maxEqualNodes = 0;
                int maxEqualCellNodes = 0;
                foreach (var entry in edgeCellEdgeId)
                {
                    intersection.Clear();
                    intersection.UnionWith(edgeNodeIds);
                    intersection.IntersectWith(entry.Key);

                    if (intersection.Count > maxEqualNodes)
                    {
                        maxEqualNodes = intersection.Count;
                        edgeId = entry.Value;
                        //
                        if (intersection.Count == 1)
                        {
                            intersection.Clear();
                            intersection.UnionWith(allCells);
                            intersection.IntersectWith(entry.Key);
                            maxEqualCellNodes = intersection.Count;
                        }
                    }
                    // edgeNodeIds contain only one "surface" edge node
                    else if (intersection.Count == maxEqualNodes && intersection.Count == 1 &&
                             intersection.First() == edgeNodeIds[0])    // first edgeNode is the closest
                    {
                        intersection.Clear();
                        intersection.UnionWith(allCells);
                        intersection.IntersectWith(entry.Key);
                        if (intersection.Count > maxEqualCellNodes)
                        {
                            maxEqualCellNodes = intersection.Count;
                            maxEqualNodes = 1;
                            edgeId = entry.Value;
                        }
                    }
                }
            }
            //
            if (edgeId != -1)
            {
                int[][] edgeCells = new int[visualization.EdgeCellIdsByEdge[edgeId].Length][];
                for (int i = 0; i < edgeCells.Length; i++)
                {
                    edgeCells[i] = visualization.EdgeCells[visualization.EdgeCellIdsByEdge[edgeId][i]];
                }
                return edgeCells;
            }
            else return null;
        }
        public int[] GetEdgeNodeIds(int elementId, int[] edgeNodeIds)
        {
            int[][] edgeCells = GetEdgeCells(elementId, edgeNodeIds);
            if (edgeCells != null)
            {
                HashSet<int> nodeIds = new HashSet<int>();
                foreach (var edgeCell in edgeCells)
                {
                    nodeIds.UnionWith(edgeCell);
                }
                return nodeIds.ToArray();
            }
            else return null;
        }
        public bool GetFaceId(int elementId, int[] cellFaceGlobalNodeIds, out BasePart part, out int faceId)
        {
            part = null;
            faceId = -1;
            if (elementId < 0) return false;
            //
            int partId = _elements[elementId].PartId;
            part = GetPartFromId(partId);
            // Find the picked surface cell
            int[][] cells = part.Visualization.Cells;
            int[] cellIds = part.Visualization.CellIds;
            if (cells == null) return false;
            //
            int faceCellId = -1;
            int numberOfSameNodes = cellFaceGlobalNodeIds.Length;
            HashSet<int> faceNodeIds = new HashSet<int>(cellFaceGlobalNodeIds);
            int count;
            for (int i = 0; i < cells.Length; i++)
            {
                if (part.Visualization.CellIds[i] == elementId)     // is this one of element cells
                {
                    count = 0;
                    for (int j = 0; j < cells[i].Length; j++)
                    {
                        if (faceNodeIds.Contains(cells[i][j]))
                        {
                            count++;
                            if (count == numberOfSameNodes)
                            {
                                faceCellId = i;
                                break;
                            }
                        }
                    }
                }
                if (faceCellId != -1) break;
            }
            if (faceCellId == -1) return false;
            //
            for (int i = 0; i < part.Visualization.CellIdsByFace.Length; i++)
            {
                if (part.Visualization.CellIdsByFace[i].Contains(faceCellId))
                {
                    faceId = i;
                    break;
                }
            }
            //
            return true;
        }
        public int[] GetSurfaceNodeIds(string surfaceName)
        {
            string nodeSetName = _surfaces[surfaceName].NodeSetName;
            return _nodeSets[nodeSetName].Labels;
        }
        public int[] GetSurfaceNodeIds(int elementId, int[] cellFaceGlobalNodeIds)
        {
            BasePart part;
            int faceId;
            if (GetFaceId(elementId, cellFaceGlobalNodeIds, out part, out faceId))
            {
                int[][] cells = part.Visualization.Cells;
                HashSet<int> surfaceNodes = new HashSet<int>();
                if (faceId != -1)
                {
                    foreach (var surfaceCellId in part.Visualization.CellIdsByFace[faceId])
                    {
                        surfaceNodes.UnionWith(cells[surfaceCellId]);
                    }
                }
                return surfaceNodes.ToArray();
            }
            else return null;
        }
        public int[] GetEdgeByAngleNodeIds(int elementId, int[] edgeGlobalNodeIds, double angle)
        {
            int partId = _elements[elementId].PartId;
            BasePart part = GetPartFromId(partId);
            int[][] cells = part.Visualization.Cells;
            // Build node neighbours map
            Dictionary<int, HashSet<int>> nodeNeighbours = new Dictionary<int, HashSet<int>>();
            HashSet<int> neighbours;
            //
            int n1Id, n2Id;
            int[] lookUp = null;
            int[] lookUp3 = new int[] { 0, 1, 2, 0 };
            int[] lookUp4 = new int[] { 0, 1, 2, 3, 0 };
            int[] lookUp6 = new int[] { 0, 3, 1, 4, 2, 5, 0 };
            int[] lookUp8 = new int[] { 0, 4, 1, 5, 2, 6, 3, 7, 0 };
            //
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].Length == 3) lookUp = lookUp3;
                else if (cells[i].Length == 4) lookUp = lookUp4;
                else if (cells[i].Length == 6) lookUp = lookUp6;
                else if (cells[i].Length == 8) lookUp = lookUp8;
                else throw new NotSupportedException();
                //
                for (int j = 0; j < cells[i].Length; j++)
                {
                    n1Id = cells[i][lookUp[j]];
                    n2Id = cells[i][lookUp[j + 1]];
                    //
                    if (nodeNeighbours.TryGetValue(n1Id, out neighbours)) neighbours.Add(n2Id);
                    else nodeNeighbours.Add(n1Id, new HashSet<int>() { n2Id });
                    //
                    if (nodeNeighbours.TryGetValue(n2Id, out neighbours)) neighbours.Add(n1Id);
                    else nodeNeighbours.Add(n2Id, new HashSet<int>() { n1Id });
                }
            }
            // Spread
            angle *= Math.PI / 180;
            int n3Id;
            HashSet<int> allNodeIds = new HashSet<int>(edgeGlobalNodeIds);
            // Go forward
            n1Id = edgeGlobalNodeIds[0];
            n2Id = edgeGlobalNodeIds[edgeGlobalNodeIds.Length - 1]; // for quadratic mesh it is node id 2
            while (true)
            {
                n3Id = GetNextEdgeNodeId(n1Id, n2Id, nodeNeighbours[n2Id], angle);
                if (n3Id >= 0 && !allNodeIds.Contains(n3Id))
                {
                    allNodeIds.Add(n3Id);
                    n1Id = n2Id;
                    n2Id = n3Id;
                }
                else break;
            }
            // Go backward
            n1Id = edgeGlobalNodeIds[edgeGlobalNodeIds.Length - 1];
            n2Id = edgeGlobalNodeIds[0];
            while (true)
            {
                n3Id = GetNextEdgeNodeId(n1Id, n2Id, nodeNeighbours[n2Id], angle);
                if (n3Id >= 0 && !allNodeIds.Contains(n3Id))
                {
                    allNodeIds.Add(n3Id);
                    n1Id = n2Id;
                    n2Id = n3Id;
                }
                else break;
            }
            //
            return allNodeIds.ToArray();
        }
        public int[] GetSurfaceByAngleNodeIds(int elementId, int[] cellFaceGlobalNodeIds, double angle)
        {
            int partId = _elements[elementId].PartId;
            BasePart part = GetPartFromId(partId);
            // Find the picked surface cell
            int[][] cells = part.Visualization.Cells;
            int[] cellIds = part.Visualization.CellIds;
            if (cells == null) return null;
            //
            int surfaceCellId = -1;
            int numberOfSameNodes = cellFaceGlobalNodeIds.Length;
            HashSet<int> faceNodeIds = new HashSet<int>(cellFaceGlobalNodeIds);
            int count;
            for (int i = 0; i < cells.Length; i++)
            {
                if (part.Visualization.CellIds[i] == elementId)     // is this one of element cells
                {
                    count = 0;
                    for (int j = 0; j < cells[i].Length; j++)
                    {
                        if (faceNodeIds.Contains(cells[i][j]))
                        {
                            count++;
                            if (count == numberOfSameNodes)
                            {
                                surfaceCellId = i;
                                break;
                            }
                        }
                    }
                }
                if (surfaceCellId != -1) break;
            }
            if (surfaceCellId == -1) return null;
            // Spread
            int[][] allCellNeighbours = part.Visualization.CellNeighboursOverCellEdge;
            HashSet<int> surfaceCellIds = new HashSet<int>();
            HashSet<int> notVisitedCellIds = new HashSet<int>();
            surfaceCellIds.Add(surfaceCellId);
            notVisitedCellIds.Add(surfaceCellId);
            //
            double alpha;
            angle *= Math.PI / 180;
            HashSet<int> newSurfaceCellIds = new HashSet<int>();
            do
            {
                // Find new surface candidates
                newSurfaceCellIds.Clear();
                foreach (var notVisitedCellId in notVisitedCellIds)
                {
                    foreach (var neighbourId in allCellNeighbours[notVisitedCellId])
                    {
                        if (neighbourId == -1) continue;
                        //
                        if (!surfaceCellIds.Contains(neighbourId) && !newSurfaceCellIds.Contains(neighbourId))
                        {
                            alpha = ComputeAngleInRadFromCellIndices(cells[notVisitedCellId], cells[neighbourId]);
                            if (alpha <= angle)
                            {
                                newSurfaceCellIds.Add(neighbourId);
                            }
                        }
                    }
                }
                // Add new surface candidates to surface and to cells to visit
                notVisitedCellIds.Clear();
                foreach (var newSurfaceCellId in newSurfaceCellIds)
                {
                    surfaceCellIds.Add(newSurfaceCellId);
                    notVisitedCellIds.Add(newSurfaceCellId);
                }
            }
            while (newSurfaceCellIds.Count > 0);
            //
            HashSet<int> surfaceNodes = new HashSet<int>();
            foreach (var cellId in surfaceCellIds) surfaceNodes.UnionWith(cells[cellId]);
            //
            return surfaceNodes.ToArray();
        }
        public int[] GetElementIdsFromNodeIdsOld(int[] nodeIds, bool containsEdge, bool containsFace, bool containsElement,
                                                 int partId = -1)
        {
            if (nodeIds == null) return null;
            //
            ConcurrentBag<int> allElementIds = new ConcurrentBag<int>();
            // Get a collection of partId - selectedNodeIds for all selected nodes
            Dictionary<int, HashSet<int>> partIdSelectedNodeIds = new Dictionary<int, HashSet<int>>();
            if (partId > -1)
            {
                partIdSelectedNodeIds.Add(partId, new HashSet<int>(GetPartFromId(partId).NodeLabels));
            }
            else
            {
                if (_parts.Count == 1)
                {
                    BasePart part = _parts.First().Value;
                    partIdSelectedNodeIds.Add(part.PartId, new HashSet<int>(part.NodeLabels));
                }
                else
                {
                    foreach (var entry in _parts)
                    {
                        HashSet<int> intersectionNodeIds;
                        HashSet<int> allIntersectionNodeIds = new HashSet<int>();
                        //
                        intersectionNodeIds = entry.Value.NodeLabels.Intersect(nodeIds).ToHashSet();
                        if (entry.Value.NodeLabels.Intersect(nodeIds).Count() > 0)
                        {
                            allIntersectionNodeIds.UnionWith(intersectionNodeIds);
                            partIdSelectedNodeIds.Add(entry.Value.PartId, intersectionNodeIds);
                            if (allIntersectionNodeIds.Count == nodeIds.Length) break;
                        }
                    }
                }
            }
            //
            Parallel.ForEach(_elements, entry =>
            //foreach (var entry in _elements)
            {
                int minNumberOfNodesToContain = 1;
                FeElement element;
                int[][] vtkCells;
                HashSet<int> partNodeIds;
                //
                element = entry.Value;
                // Filter the elements by part id
                if (!partIdSelectedNodeIds.ContainsKey(element.PartId)) return; // continue;
                //
                if (containsEdge) minNumberOfNodesToContain = 2;
                else if (containsFace)
                {
                    vtkCells = null;
                    if (element is LinearTriangleElement || element is LinearTetraElement)
                        minNumberOfNodesToContain = 3;
                    else if (element is ParabolicTriangleElement || element is ParabolicTetraElement)
                        minNumberOfNodesToContain = 6;
                    else if (element is LinearQuadrilateralElement || element is LinearHexaElement)
                        minNumberOfNodesToContain = 4;
                    else if (element is ParabolicQuadrilateralElement || element is ParabolicHexaElement)
                        minNumberOfNodesToContain = 8;
                    else if (element is LinearPyramidElement lpe) vtkCells = lpe.GetAllVtkCells();
                    else if (element is ParabolicPyramidElement ppe) vtkCells = ppe.GetAllVtkCells();
                    else if (element is LinearWedgeElement lwe) vtkCells = lwe.GetAllVtkCells();
                    else if (element is ParabolicWedgeElement pwe) vtkCells = pwe.GetAllVtkCells();
                    else throw new NotSupportedException();
                    //
                    if (vtkCells != null)   // for elements with different number of nodes per side
                    {
                        partNodeIds = partIdSelectedNodeIds[element.PartId];
                        for (int i = 0; i < vtkCells.Length; i++)
                        {
                            if (partNodeIds.Intersect(vtkCells[i]).Count() == vtkCells[i].Length)
                            {
                                allElementIds.Add(entry.Key);
                                break;
                            }
                        }
                        return; // continue;  // for each element
                    }
                }
                else if (containsElement) minNumberOfNodesToContain = element.NodeIds.Length;
                //
                int countNodes = 0;
                partNodeIds = partIdSelectedNodeIds[element.PartId];
                for (int i = 0; i < element.NodeIds.Length; i++)
                {
                    if (partNodeIds.Contains(element.NodeIds[i])) countNodes++;
                    if (countNodes >= minNumberOfNodesToContain)
                    {
                        allElementIds.Add(entry.Key);
                        break;
                    }
                }
            }
            );
            // Return
            return allElementIds.ToArray();
        }
        public int[] GetElementIdsFromNodeIds(int[] nodeIds, bool containsEdge, bool containsFace, bool containsElement,
                                              int partId = -1)
        {
            if (nodeIds == null) return null;
            //
            if (_nodeIdElementIds == null)
            {
                //"FeMesh:GetElementIdsFromNodeIds: This should not happen!"
                if (Debugger.IsAttached) Debugger.Break();
                UpdateNodeIdElementIds();
            }
            //
            HashSet<int> nodeIdsHash = new HashSet<int>(nodeIds);
            // Get possibly selected element ids
            HashSet<int> elementIds = new HashSet<int>();
            foreach (var nodeId in nodeIds) elementIds.UnionWith(_nodeIdElementIds[nodeId]);
            // Create a collection to iterate through
            Dictionary<int, FeElement> elementsToIterate;
            if (elementIds.Count < _elements.Count / 10)
            {
                elementsToIterate = new Dictionary<int, FeElement>();
                foreach (var elementId in elementIds)
                {
                    elementsToIterate.Add(elementId, _elements[elementId]);
                }
            }
            else elementsToIterate = _elements;
            //
            int countNodes;
            FeElement element;
            int[][] vtkCells;
            HashSet<int> partNodeIds;
            HashSet<int> allElementIds = new HashSet<int>();
            foreach (var entry in elementsToIterate)
            {
                element = entry.Value;
                // Filter the elements
                if (partId > -1 && element.PartId != partId) continue;  // must be here to use selection by part in a compound
                if (!elementIds.Contains(element.Id)) continue;
                //
                int minNumberOfNodesToContain = 1;
                //
                if (containsEdge) minNumberOfNodesToContain = 2;
                else if (containsFace)
                {
                    vtkCells = null;
                    if (element is LinearTriangleElement || element is LinearTetraElement)
                        minNumberOfNodesToContain = 3;
                    else if (element is ParabolicTriangleElement || element is ParabolicTetraElement)
                        minNumberOfNodesToContain = 6;
                    else if (element is LinearQuadrilateralElement || element is LinearHexaElement)
                        minNumberOfNodesToContain = 4;
                    else if (element is ParabolicQuadrilateralElement || element is ParabolicHexaElement)
                        minNumberOfNodesToContain = 8;
                    else if (element is LinearPyramidElement lpe) vtkCells = lpe.GetAllVtkCells();
                    else if (element is ParabolicPyramidElement ppe) vtkCells = ppe.GetAllVtkCells();
                    else if (element is LinearWedgeElement lwe) vtkCells = lwe.GetAllVtkCells();
                    else if (element is ParabolicWedgeElement pwe) vtkCells = pwe.GetAllVtkCells();
                    else throw new NotSupportedException();
                    //
                    if (vtkCells != null)   // for elements with different number of nodes per side
                    {
                        partNodeIds = nodeIdsHash;
                        for (int i = 0; i < vtkCells.Length; i++)
                        {
                            if (partNodeIds.Intersect(vtkCells[i]).Count() == vtkCells[i].Length)
                            {
                                allElementIds.Add(entry.Key);
                                break;
                            }
                        }
                        continue;  // for each element
                    }
                }
                else if (containsElement) minNumberOfNodesToContain = element.NodeIds.Length;
                //
                countNodes = 0;
                partNodeIds = nodeIdsHash;
                for (int i = 0; i < element.NodeIds.Length; i++)
                {
                    if (partNodeIds.Contains(element.NodeIds[i])) countNodes++;
                    if (countNodes >= minNumberOfNodesToContain)
                    {
                        allElementIds.Add(entry.Key);
                        break;
                    }
                }
            }
            // Return
            return allElementIds.ToArray();
        }
        public int[] GetVisualizationFaceIds(int[] nodeIds, int[] elementIds, bool containsEdge, bool containsFace,
                                             FrontBackBothFaceSideEnum faceSide)
        {
            if (containsEdge && containsFace) throw new NotSupportedException();
            //
            if (nodeIds == null || elementIds == null) return null;
            //
            HashSet<int> hashElementIds = new HashSet<int>(elementIds);
            HashSet<int> hashNodeIds;
            HashSet<int> globalVisualizationFaceIds = new HashSet<int>();
            // Get all visualization cell ids
            int elementId;
            int vtkCellId;
            int[] vtkCellIds;
            int[] cell;
            int minNumberOfNodes;
            FeElement element;
            HashSet<int> edgeNodes = new HashSet<int>();
            //
            if (nodeIds != null && nodeIds.Length > 0) hashNodeIds = new HashSet<int>(nodeIds);
            else return new int[0];
            //
            foreach (var entry in _parts)
            {
                if (entry.Value is CompoundGeometryPart) continue;
                //
                for (int i = 0; i < entry.Value.Visualization.CellIds.Length; i++)
                {
                    elementId = entry.Value.Visualization.CellIds[i];
                    //
                    if (hashElementIds.Contains(elementId))
                    {
                        cell = entry.Value.Visualization.Cells[i];          // these are surface cells
                        //
                        if (containsEdge)
                        {
                            if (cell.Length <= 4) minNumberOfNodes = 2;     // linear
                            else minNumberOfNodes = 3;                      // parabolic
                        }
                        else if (containsFace)
                        {
                            if (cell.Length <= 4) minNumberOfNodes = 3;     // linear
                            else minNumberOfNodes = 4;                      // parabolic
                        }
                        else
                        {
                            if (hashNodeIds.Count > 0) minNumberOfNodes = 1;
                            else minNumberOfNodes = -1;
                        }
                        //
                        edgeNodes.Clear();
                        foreach (int nodeId in cell)                        // maybe try the Intersect !!!
                        {
                            if (hashNodeIds.Contains(nodeId)) edgeNodes.Add(nodeId);
                            if (edgeNodes.Count >= minNumberOfNodes) break;
                        }
                        //
                        if (edgeNodes.Count >= minNumberOfNodes)
                        {
                            element = _elements[elementId];
                            //
                            if (element is FeElement3D element3D)           // solid
                            {
                                vtkCellId = element3D.GetVtkCellIdFromCell(cell);
                                if (vtkCellId != -1) globalVisualizationFaceIds.Add(10 * elementId + vtkCellId);
                                else
                                {
                                    element3D.GetVtkCellIdFromCell(cell);
                                    throw new Exception();
                                }
                            }
                            else if (element is FeElement2D element2D)      // shell and geometry
                            {
                                if (containsEdge) // for shell edge surface
                                {
                                    vtkCellIds = element2D.GetAllVtkCellIdsFromNodeIds(edgeNodes);
                                    //
                                    if (vtkCellIds.Length > 0)
                                    {
                                        foreach (var edgeVtkCellId in vtkCellIds)
                                        {
                                            globalVisualizationFaceIds.Add(10 * elementId + edgeVtkCellId);
                                        }
                                    }
                                    else throw new Exception();
                                }
                                else
                                {
                                    if (faceSide == FrontBackBothFaceSideEnum.Front || faceSide == FrontBackBothFaceSideEnum.Both)
                                    {
                                        vtkCellId = 1;
                                        globalVisualizationFaceIds.Add(10 * elementId + vtkCellId);
                                    }
                                    else if (faceSide == FrontBackBothFaceSideEnum.Back || faceSide == FrontBackBothFaceSideEnum.Both)
                                    {
                                        vtkCellId = 0;
                                        globalVisualizationFaceIds.Add(10 * elementId + vtkCellId);
                                    }
                                    else throw new NotSupportedException();
                                }
                            }
                            else throw new NotSupportedException();
                        }
                    }
                }
            }
            return globalVisualizationFaceIds.ToArray();
        }
        public int[] GetVisualizationFaceIds(int geometrySurfaceId, int partId, bool shellFrontFace)
        {
            BasePart part = GetPartFromId(partId);
            if (part == null) return new int[0];
            int[][] cells = part.Visualization.Cells;
            int[] cellIds = part.Visualization.CellIds;
            HashSet<int> globalVisualizationFaceIds = new HashSet<int>();
            //
            if (geometrySurfaceId < part.Visualization.CellIdsByFace.Length)
            {
                int[] cellFaceIds = part.Visualization.CellIdsByFace[geometrySurfaceId];
                //
                int vtkCellId;
                int elementId;
                FeElement element;
                //
                for (int i = 0; i < cellFaceIds.Length; i++)
                {
                    elementId = cellIds[cellFaceIds[i]];
                    element = _elements[elementId];
                    if (element is FeElement3D element3D)
                    {
                        vtkCellId = element3D.GetVtkCellIdFromCell(cells[cellFaceIds[i]]);
                        if (vtkCellId != -1) globalVisualizationFaceIds.Add(10 * elementId + vtkCellId);
                        else throw new Exception();
                    }
                    else if (element is FeElement2D) // shell and geometry
                    {
                        vtkCellId = shellFrontFace ? 1 : 0;
                        globalVisualizationFaceIds.Add(10 * elementId + vtkCellId);
                    }
                    else throw new NotSupportedException();
                }
            }
            return globalVisualizationFaceIds.ToArray();
        }
        public int[] GetVisualizationFaceIdsFromShellEdge(int geometryEdgeId, int partId)
        {
            BasePart part = GetPartFromId(partId);
            if (part == null || part.PartType != PartType.Shell) return new int[0];
            //
            int count = 0;
            int faceId = -1;
            // Find the face id of the geometry edge
            for (int i = 0; i < part.Visualization.FaceEdgeIds.Length; i++)
            {
                foreach (var edgeId in part.Visualization.FaceEdgeIds[i])
                {
                    if (edgeId == geometryEdgeId)
                    {
                        faceId = i;
                        count++;
                    }
                    if (count > 1) return new int[0];
                }
            }
            //
            HashSet<int> hashNodeIds = new HashSet<int>();
            int[][] cells = part.Visualization.Cells;
            int[] cellIds = part.Visualization.CellIds;
            int[][] edgeCells = part.Visualization.EdgeCells;
            int[] edgeCellIds = part.Visualization.EdgeCellIdsByEdge[geometryEdgeId];
            // Collect all edge node ids
            for (int i = 0; i < edgeCellIds.Length; i++) hashNodeIds.UnionWith(edgeCells[edgeCellIds[i]]);
            //            
            int[] cell;
            int elementId;
            int[] vtkCellIds;
            FeElement2D element2D;
            int minNumberOfNodes;
            HashSet<int> globalVisualizationFaceIds = new HashSet<int>();
            HashSet<int> edgeNodes = new HashSet<int>();
            // For each cell on the edge face
            foreach (var visCellId in part.Visualization.CellIdsByFace[faceId])
            {
                cell = cells[visCellId];
                if (cell.Length <= 4) minNumberOfNodes = 2;
                else minNumberOfNodes = 3;
                // Get all cell nodes that are on the edge
                edgeNodes.Clear();
                foreach (int nodeId in cell)
                {
                    if (hashNodeIds.Contains(nodeId)) edgeNodes.Add(nodeId);
                }
                //
                if (edgeNodes.Count >= minNumberOfNodes)
                {
                    elementId = cellIds[visCellId];
                    element2D = (FeElement2D)_elements[elementId];
                    vtkCellIds = element2D.GetAllVtkCellIdsFromNodeIds(edgeNodes);
                    //
                    if (vtkCellIds.Length > 0)
                    {
                        foreach (var vtkCellId in vtkCellIds)
                        {
                            globalVisualizationFaceIds.Add(10 * elementId + vtkCellId);
                        }
                    }
                    else throw new Exception();
                }
            }
            //
            return globalVisualizationFaceIds.ToArray();
        }
        public int[] GetVisualizationFaceIds(string partName, FrontBackBothFaceSideEnum faceSide)
        {
            // Get all visualization cell ids
            int elementId;
            int vtkCellId;
            int[] cell;
            FeElement element;
            BasePart part;
            HashSet<int> visualizationFaceIds = new HashSet<int>();
            //
            if (_parts.TryGetValue(partName, out part))
            {
                for (int i = 0; i < part.Visualization.CellIds.Length; i++)
                {
                    cell = part.Visualization.Cells[i];   // these are surface cells
                    elementId = part.Visualization.CellIds[i];
                    element = _elements[elementId];
                    if (element is FeElement3D element3D)
                    {
                        vtkCellId = element3D.GetVtkCellIdFromCell(cell);
                        if (vtkCellId != -1) visualizationFaceIds.Add(10 * elementId + vtkCellId);
                        else throw new Exception();
                    }
                    else if (element is FeElement2D) // shell and geometry
                    {
                        if (faceSide == FrontBackBothFaceSideEnum.Front || faceSide == FrontBackBothFaceSideEnum.Both)
                        {
                            vtkCellId = 1;
                            visualizationFaceIds.Add(10 * elementId + vtkCellId);
                        }
                        if (faceSide == FrontBackBothFaceSideEnum.Back || faceSide == FrontBackBothFaceSideEnum.Both)
                        {
                            vtkCellId = 0;
                            visualizationFaceIds.Add(10 * elementId + vtkCellId);
                        }
                    }
                    else throw new NotSupportedException();
                }
            }
            //
            return visualizationFaceIds.ToArray();
        }
        public int[] GetVisibleVisualizationFaceIds(bool shellFrontFace = true)
        {
            return GetActiveVisualizationFaceIds(true, shellFrontFace);
        }
        public int[] GetActiveVisualizationFaceIds(bool onlyVisible, bool shellFrontFace = true)
        {
            // Get all visualization cell ids
            int elementId;
            int vtkCellId;
            int[] cell;
            FeElement element;
            HashSet<int> visualizationFaceIds = new HashSet<int>();
            //
            foreach (var entry in _parts)
            {
                if (entry.Value.Active && (entry.Value.Visible || !onlyVisible))
                {
                    for (int i = 0; i < entry.Value.Visualization.CellIds.Length; i++)
                    {
                        cell = entry.Value.Visualization.Cells[i];   // these are surface cells
                        elementId = entry.Value.Visualization.CellIds[i];
                        element = _elements[elementId];
                        if (element is FeElement3D element3D)
                        {
                            vtkCellId = element3D.GetVtkCellIdFromCell(cell);
                            if (vtkCellId != -1) visualizationFaceIds.Add(10 * elementId + vtkCellId);
                            else throw new Exception();
                        }
                        else if (element is FeElement2D) // shell and geometry
                        {
                            vtkCellId = shellFrontFace ? 1 : 0;
                            visualizationFaceIds.Add(10 * elementId + vtkCellId);
                        }
                        else throw new NotSupportedException();
                    }
                }
            }
            return visualizationFaceIds.ToArray();
        }

        // Get geometry ids
        public int GetGeometryIdByPrecision(double[] point, int elementId, int[] cellFaceNodeIds, bool shellFrontFace,
                                            double precision)
        {
            if (precision <= 0) throw new NotSupportedException();
            // GeometryId = itemId * 100000 + typeId * 10000 + partId
            int itemId = -1;
            int typeId = (int)GeometryType.Unknown;
            int partId = -1;
            int geometryId;
            //
            BasePart part;
            int faceId;
            if (GetFaceId(elementId, cellFaceNodeIds, out part, out faceId))
            {
                partId = part.PartId;
                VisualizationData visualization = part.Visualization;
                int vertexId = -1;
                int edgeId = -1;
                double vertexDistance;
                double edgeDistance;
                // Get closest edge distance
                edgeDistance = PointToClosestFaceEdgeDistance(point, visualization, faceId, out edgeId);
                // Check if any edge was found (for models without edges)
                if (edgeId != -1) vertexDistance = PointToClosestEdgeVertexDistance(point, visualization, edgeId, out vertexId);
                else vertexDistance = double.MaxValue;
                //
                double edgeDelta = precision;
                double faceDelta = precision;
                //
                if (vertexDistance < edgeDelta)
                {
                    typeId = (int)GeometryType.Vertex;
                    itemId = vertexId;
                }
                else if (edgeDistance < faceDelta)
                {
                    if (part.PartType == PartType.Shell)
                        typeId = (int)GeometryType.ShellEdgeSurface;
                    else if (part.PartType == PartType.SolidAsShell || part.PartType == PartType.Solid)
                        typeId = (int)GeometryType.Edge;
                    else throw new NotSupportedException();
                    //
                    itemId = edgeId;
                }
                else
                {
                    // Surfaces
                    if (part.PartType == PartType.Shell)
                        typeId = shellFrontFace ? (int)GeometryType.ShellFrontSurface : (int)GeometryType.ShellBackSurface;
                    else if (part.PartType == PartType.SolidAsShell)
                        typeId = (int)GeometryType.ShellFrontSurface;
                    else if (part.PartType == PartType.Solid)
                        typeId = (int)GeometryType.SolidSurface;
                    else throw new NotSupportedException();
                    //
                    itemId = faceId;
                }
            }
            //
            geometryId = GetGeometryId(itemId, typeId, partId);
            return geometryId;
        }
        public int GetGeometryVertexIdByPrecision(double[] point, int elementId, int[] cellFaceNodeIds, double precision)
        {
            if (precision <= 0) throw new NotSupportedException();
            // GeometryId = itemId * 100000 + typeId * 10000 + partId
            int itemId = -1;
            int typeId = (int)GeometryType.Unknown;
            int partId = -1;
            int geometryId;
            //
            BasePart part;
            int faceId;
            if (GetFaceId(elementId, cellFaceNodeIds, out part, out faceId))
            {
                partId = part.PartId;
                VisualizationData visualization = part.Visualization;
                int vertexId;
                int edgeId;
                // Get closest edge distance
                double edgeDistance = PointToClosestFaceEdgeDistance(point, visualization, faceId, out edgeId);
                double vertexDistance = PointToClosestEdgeVertexDistance(point, visualization, edgeId, out vertexId);
                //
                if (vertexDistance < 2 * precision)
                {
                    typeId = (int)GeometryType.Vertex;
                    itemId = vertexId;
                }
            }
            //
            geometryId = GetGeometryId(itemId, typeId, partId);
            return geometryId;
        }
        public int[] GetGeometryIds(int[] nodeIds, int[] elementIds, bool completelyInside = true, string singlePartNamefilter = null)
        {
            // geometryId = itemId * 100000 + typeId * 10000 + partId       
            int itemId;// = -1;
            int typeId;// = (int)GeometryType.Unknown;
            int partId;// = -1;
            HashSet<int> geometryIds = new HashSet<int>();
            VisualizationData visualization;
            HashSet<int> selectedNodes = new HashSet<int>(nodeIds);
            HashSet<int> nodesToRemove = new HashSet<int>();
            Dictionary<int, HashSet<int>> nodeIdsByItems;
            // Surfaces
            foreach (var entry in _parts)
            {
                if (singlePartNamefilter != null && entry.Key != singlePartNamefilter) continue;
                if (entry.Value is CompoundGeometryPart) continue;
                if (!entry.Value.Active) continue;  // do not check for visible here
                if (!selectedNodes.Overlaps(entry.Value.NodeLabels)) continue;   // speed
                //
                partId = entry.Value.PartId;
                visualization = entry.Value.Visualization;
                //
                if (entry.Value.PartType == PartType.Shell) typeId = (int)GeometryType.ShellFrontSurface;
                else if (entry.Value.PartType == PartType.SolidAsShell) typeId = (int)GeometryType.ShellFrontSurface;
                else if (entry.Value.PartType == PartType.Solid) typeId = (int)GeometryType.SolidSurface;
                else throw new NotSupportedException();
                //
                nodeIdsByItems = visualization.GetSurfaceIdNodeIds();
                foreach (var surfaceEntry in nodeIdsByItems)
                {
                    if (completelyInside)
                    {
                        // Check for one first - speed?
                        if (selectedNodes.Count >= surfaceEntry.Value.Count && selectedNodes.Contains(surfaceEntry.Value.First()))
                        {
                            if (surfaceEntry.Value.IsSubsetOf(selectedNodes))
                            {
                                itemId = surfaceEntry.Key;
                                geometryIds.Add(GetGeometryId(itemId, typeId, partId));
                                nodesToRemove.UnionWith(surfaceEntry.Value);
                            }
                        }
                    }
                    else
                    {
                        if (selectedNodes.Overlaps(surfaceEntry.Value))    // sloooow
                        {
                            itemId = surfaceEntry.Key;
                            geometryIds.Add(GetGeometryId(itemId, typeId, partId));
                            nodesToRemove.UnionWith(surfaceEntry.Value);
                        }
                    }
                }
            }
            selectedNodes.ExceptWith(nodesToRemove);
            nodesToRemove.Clear();
            // Edges
            foreach (var entry in _parts)
            {
                if (singlePartNamefilter != null && entry.Key != singlePartNamefilter) continue;
                if (entry.Value is CompoundGeometryPart) continue;
                if (!(entry.Value.Active && entry.Value.Visible)) continue;
                if (!selectedNodes.Overlaps(entry.Value.NodeLabels)) continue;   // speed
                //
                partId = entry.Value.PartId;
                visualization = entry.Value.Visualization;
                //
                typeId = (int)GeometryType.Edge;
                //
                nodeIdsByItems = visualization.GetEdgeIdNodeIds();
                foreach (var edgeEntry in nodeIdsByItems)
                {
                    // Check for one first - speed?
                    if (selectedNodes.Count >= edgeEntry.Value.Count && selectedNodes.Contains(edgeEntry.Value.First()))
                    {
                        if (edgeEntry.Value.IsSubsetOf(selectedNodes))
                        {
                            itemId = edgeEntry.Key;
                            geometryIds.Add(GetGeometryId(itemId, typeId, partId));
                            nodesToRemove.UnionWith(edgeEntry.Value);
                        }
                    }
                }
            }
            selectedNodes.ExceptWith(nodesToRemove);
            nodesToRemove.Clear();
            // Vertices 
            foreach (var entry in _parts)
            {
                if (singlePartNamefilter != null && entry.Key != singlePartNamefilter) continue;
                if (entry.Value is CompoundGeometryPart) continue;
                if (!(entry.Value.Active && entry.Value.Visible)) continue;
                if (!selectedNodes.Overlaps(entry.Value.NodeLabels)) continue;   // speed
                //
                partId = entry.Value.PartId;
                visualization = entry.Value.Visualization;
                //
                typeId = (int)GeometryType.Vertex;
                //
                for (int i = 0; i < visualization.VertexNodeIds.Length; i++)
                {
                    if (selectedNodes.Contains(visualization.VertexNodeIds[i]))
                    {
                        itemId = i;
                        geometryIds.Add(GetGeometryId(itemId, typeId, partId));
                    }
                }
            }
            //
            return geometryIds.ToArray();
        }
        private double PointToClosestFaceEdgeDistance(double[] point, VisualizationData visualization, int faceId, out int closestEdgeId)
        {
            int currEdgeId;
            int edgeIdMin = -1;
            double minDistance = double.MaxValue;
            double distance;
            // For each face edge
            for (int i = 0; i < visualization.FaceEdgeIds[faceId].Length; i++)
            {
                currEdgeId = visualization.FaceEdgeIds[faceId][i];
                distance = PointToFaceEdgeDistance(point, visualization, currEdgeId);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    edgeIdMin = currEdgeId;
                }
            }
            closestEdgeId = edgeIdMin;
            return minDistance;
        }
        private double PointToFaceEdgeDistance(double[] point, VisualizationData visualization, int edgeId)
        {
            double min = double.MaxValue;
            double distance;
            int edgeCellId;
            int[] nodeIds;
            // For each edge cell
            for (int i = 0; i < visualization.EdgeCellIdsByEdge[edgeId].Length; i++)
            {
                edgeCellId = visualization.EdgeCellIdsByEdge[edgeId][i];
                nodeIds = visualization.EdgeCells[edgeCellId];
                // Ignore the middle node on the parabolic edge
                distance = Geometry.PointToSegmentDistance(point, _nodes[nodeIds[0]].Coor, _nodes[nodeIds[1]].Coor);
                if (distance < min) min = distance;
            }
            return min;
        }
        private double PointToClosestEdgeVertexDistance(double[] point, VisualizationData visualization, int edgeId, out int vertexId)
        {
            int edgeCellId;
            int node1Id;
            int node2Id;
            edgeCellId = visualization.EdgeCellIdsByEdge[edgeId][0];
            node1Id = visualization.EdgeCells[edgeCellId][0];
            edgeCellId = visualization.EdgeCellIdsByEdge[edgeId][visualization.EdgeCellIdsByEdge[edgeId].Length - 1];
            node2Id = visualization.EdgeCells[edgeCellId][1];
            // Compute distances
            Vec3D p = new Vec3D(point);
            Vec3D v1 = new Vec3D(_nodes[node1Id].Coor);
            Vec3D v2 = new Vec3D(_nodes[node2Id].Coor);
            double d1 = (v1 - p).Len;
            double d2 = (v2 - p).Len;
            // Find smallest distance
            double minDistance;
            double minNodeId;
            if (d1 < d2)
            {
                minDistance = d1;
                minNodeId = node1Id;
            }
            else
            {
                minDistance = d2;
                minNodeId = node2Id;
            }
            // Find vertex id
            vertexId = -1;
            for (int i = 0; i < visualization.VertexNodeIds.Length; i++)
            {
                if (visualization.VertexNodeIds[i] == minNodeId)
                {
                    vertexId = i;
                    break;
                }
            }
            return minDistance;
        }
        //
        public int[] GetGeometryEdgeIdsByAngle(double[] point, int elementId, int[] edgeNodeIds, int[] cellFaceNodeIds,
                                               double angle, bool shellEdgeFace)
        {
            BasePart part;
            int faceId;
            // First find a face
            if (!GetFaceId(elementId, cellFaceNodeIds, out part, out faceId)) return new int[0];
            //
            int partEdgeId;
            VisualizationData visualization = part.Visualization;
            // Check for models with no model edges
            if (visualization.EdgeCells.Length == 0) return new int[0];
            // Get closest edge
            PointToClosestFaceEdgeDistance(point, visualization, faceId, out partEdgeId);
            // Get edge cell ids from edge id
            HashSet<int> allEdgeIds = new HashSet<int>();
            int[] edgeCellIds = visualization.EdgeCellIdsByEdge[partEdgeId];
            int[][] edgeCells = new int[edgeCellIds.Length][];
            for (int i = 0; i < edgeCells.Length; i++) edgeCells[i] = visualization.EdgeCells[edgeCellIds[i]];
            if (edgeCells == null) return new int[0];
            //
            allEdgeIds.Add(partEdgeId);
            // Get all edge ids connected to the vertex (node)
            int node1Id;
            int node2Id;
            Dictionary<int, HashSet<int>> nodeEdgeIds = new Dictionary<int, HashSet<int>>();
            HashSet<int> edgeIds;
            for (int i = 0; i < visualization.EdgeCellIdsByEdge.Length; i++)
            {
                edgeCellIds = visualization.EdgeCellIdsByEdge[i];
                // Get the first node of the first edge cell
                node1Id = visualization.EdgeCells[edgeCellIds[0]][0];
                // Get the last node of the last edge cell
                node2Id = visualization.EdgeCells[edgeCellIds[edgeCellIds.Length - 1]][1];
                //
                if (nodeEdgeIds.TryGetValue(node1Id, out edgeIds)) edgeIds.Add(i);
                else nodeEdgeIds.Add(node1Id, new HashSet<int>() { i });
                //
                if (nodeEdgeIds.TryGetValue(node2Id, out edgeIds)) edgeIds.Add(i);
                else nodeEdgeIds.Add(node2Id, new HashSet<int>() { i });
            }
            // Spread
            angle *= Math.PI / 180;
            // Go forward
            HashSet<int> nodes = new HashSet<int>();
            node1Id = edgeCells[0][0];
            int edge1Id = partEdgeId;
            int edge2Id;
            while (true)
            {
                // An attempt to prevent multiple loops
                if (nodes.Contains(node1Id)) break;
                nodes.Add(node1Id);
                // This is computed on undeformed mesh
                GetNextEdgeAndNodeId(edge1Id, node1Id, nodeEdgeIds[node1Id], angle, visualization, out edge2Id, out node2Id);
                if (edge2Id >= 0 && !allEdgeIds.Contains(edge2Id))
                {
                    allEdgeIds.Add(edge2Id);
                    edge1Id = edge2Id;
                    node1Id = node2Id;
                }
                else break;
            }
            // Go backward
            node1Id = edgeCells[edgeCells.Length - 1][1];
            edge1Id = partEdgeId;
            while (true)
            {
                // An attempt to prevent multiple loops
                if (nodes.Contains(node1Id)) break;
                nodes.Add(node1Id);
                // This is computed on undeformed mesh
                GetNextEdgeAndNodeId(edge1Id, node1Id, nodeEdgeIds[node1Id], angle, visualization, out edge2Id, out node2Id);
                if (edge2Id >= 0 && !allEdgeIds.Contains(edge2Id))
                {
                    allEdgeIds.Add(edge2Id);
                    edge1Id = edge2Id;
                    node1Id = node2Id;
                }
                else break;
            }
            // Get geometry ids                                             
            int typeId = shellEdgeFace ? (int)GeometryType.ShellEdgeSurface : (int)GeometryType.Edge;
            int partId = part.PartId;
            //
            int count = 0;
            int[] geometryIds = new int[allEdgeIds.Count];
            foreach (int edgeId in allEdgeIds)
            {
                geometryIds[count++] = GetGeometryId(edgeId, typeId, partId);
            }
            return geometryIds;
        }
        /// <summary>
        /// The smallest angle at which two faces of a part meet anywhere along the boundary between them, by
        /// the pair of face ids. The angle is the deviation from flat: two faces that continue one another
        /// meet at 0, two that stand perpendicular at 90.
        /// </summary>
        public Dictionary<int[], double[]> GetSurfaceIdPairAngles(BasePart part)
        {
            Dictionary<int[], double[]> facePairAngles = new Dictionary<int[], double[]>(new CompareIntArray());
            VisualizationData vis = part.Visualization;
            if (vis == null || vis.Cells == null || vis.CellIdsByFace == null ||
                vis.CellNeighboursOverCellEdge == null) return facePairAngles;
            //
            int[][] cells = vis.Cells;
            int[] faceIdOfCell = new int[cells.Length];
            for (int faceId = 0; faceId < vis.CellIdsByFace.Length; faceId++)
            {
                foreach (var cellId in vis.CellIdsByFace[faceId]) faceIdOfCell[cellId] = faceId;
            }
            //
            int face1Id;
            int face2Id;
            int cell2Id;
            double alpha;
            double[] minAngle;
            int[] facePair;
            for (int cell1Id = 0; cell1Id < cells.Length; cell1Id++)
            {
                face1Id = faceIdOfCell[cell1Id];
                for (int i = 0; i < vis.CellNeighboursOverCellEdge[cell1Id].Length; i++)
                {
                    cell2Id = vis.CellNeighboursOverCellEdge[cell1Id][i];
                    if (cell2Id == -1) continue;
                    face2Id = faceIdOfCell[cell2Id];
                    if (face1Id == face2Id) continue;
                    //
                    alpha = ComputeAngleInRadFromCellIndices(cells[cell1Id], cells[cell2Id]) * 180 / Math.PI;
                    facePair = new int[] { Math.Min(face1Id, face2Id), Math.Max(face1Id, face2Id) };
                    if (facePairAngles.TryGetValue(facePair, out minAngle))
                    {
                        if (alpha < minAngle[0]) minAngle[0] = alpha;
                    }
                    else facePairAngles.Add(facePair, new double[] { alpha });
                }
            }
            return facePairAngles;
        }
        /// <summary>
        /// The faces of a part gathered into the groups that continue one another smoothly: two faces belong
        /// to one group when the visualization cells on the two sides of the boundary between them meet
        /// anywhere at an angle below the one that makes an edge. This is the group of faces that one click of
        /// the angle picker selects - the front face of a bent plate is a plane, the cylinder of the bend and
        /// a plane again. A face that continues no other is in no group.
        /// </summary>
        public List<HashSet<int>> GetSmoothSurfaceIdGroups(BasePart part, double angleDeg)
        {
            List<HashSet<int>> groups = new List<HashSet<int>>();
            Dictionary<int[], double[]> facePairAngles = GetSurfaceIdPairAngles(part);
            if (facePairAngles.Count == 0) return groups;
            // The faces that continue one another
            Dictionary<int, HashSet<int>> smoothNeighbourIds = new Dictionary<int, HashSet<int>>();
            foreach (var entry in facePairAngles)
            {
                if (entry.Value[0] > angleDeg) continue;
                AddSmoothNeighbourId(smoothNeighbourIds, entry.Key[0], entry.Key[1]);
                AddSmoothNeighbourId(smoothNeighbourIds, entry.Key[1], entry.Key[0]);
            }
            // The connected groups of such faces
            HashSet<int> group;
            HashSet<int> groupedFaceIds = new HashSet<int>();
            Stack<int> pendingFaceIds = new Stack<int>();
            foreach (var entry in smoothNeighbourIds)
            {
                if (!groupedFaceIds.Add(entry.Key)) continue;
                //
                group = new HashSet<int>() { entry.Key };
                pendingFaceIds.Push(entry.Key);
                while (pendingFaceIds.Count > 0)
                {
                    foreach (var neighbourId in smoothNeighbourIds[pendingFaceIds.Pop()])
                    {
                        if (!groupedFaceIds.Add(neighbourId)) continue;
                        //
                        group.Add(neighbourId);
                        pendingFaceIds.Push(neighbourId);
                    }
                }
                groups.Add(group);
            }
            return groups;
        }
        private static void AddSmoothNeighbourId(Dictionary<int, HashSet<int>> smoothNeighbourIds, int faceId,
                                                 int neighbourId)
        {
            HashSet<int> neighbourIds;
            if (smoothNeighbourIds.TryGetValue(faceId, out neighbourIds)) neighbourIds.Add(neighbourId);
            else smoothNeighbourIds.Add(faceId, new HashSet<int>() { neighbourId });
        }
        public int[] GetGeometrySurfaceIdsByAngle(int elementId, int[] cellFaceNodeIds, bool shellFrontFace, double angle)
        {
            BasePart part;
            int faceId;
            if (GetFaceId(elementId, cellFaceNodeIds, out part, out faceId))
            {
                int count;
                HashSet<int> surfaceIds = new HashSet<int>();
                surfaceIds.Add(faceId);
                //
                if (angle >= 0)
                {
                    int[][] cells = part.Visualization.Cells;
                    count = 0;
                    int[] faceIdOfCells = new int[cells.Length];
                    // Create array of face ids for all cells
                    foreach (int[] faceCellIds in part.Visualization.CellIdsByFace)
                    {
                        foreach (int cellId in faceCellIds)
                        {
                            faceIdOfCells[cellId] = count;
                        }
                        count++;
                    }
                    //
                    int cell1Id;
                    int cell2Id;
                    int face1Id;
                    int face2Id;
                    int[] edgeHash;
                    double alpha;
                    double[] minAngle;  // Array for easier/faster assignment of new values                
                    HashSet<int> faceNeighbours;
                    Dictionary<int, HashSet<int>> allFaceNeighbours = new Dictionary<int, HashSet<int>>();
                    CompareIntArray comparer = new CompareIntArray();
                    Dictionary<int[], double[]> edgeAngles = new Dictionary<int[], double[]>(comparer);
                    // Create a face neighbours map and compute edge angles
                    for (int i = 0; i < part.Visualization.Cells.Length; i++)
                    {
                        cell1Id = i;
                        face1Id = faceIdOfCells[cell1Id];
                        for (int j = 0; j < part.Visualization.CellNeighboursOverCellEdge[i].Length; j++)
                        {
                            cell2Id = part.Visualization.CellNeighboursOverCellEdge[i][j];
                            if (cell2Id == -1) continue;
                            //
                            face2Id = faceIdOfCells[cell2Id];
                            // Compute angle only for edge cells
                            if (face1Id != face2Id)
                            {
                                if (allFaceNeighbours.TryGetValue(face1Id, out faceNeighbours)) faceNeighbours.Add(face2Id);
                                else allFaceNeighbours.Add(face1Id, new HashSet<int>() { face2Id });
                                //
                                if (allFaceNeighbours.TryGetValue(face2Id, out faceNeighbours)) faceNeighbours.Add(face1Id);
                                else allFaceNeighbours.Add(face2Id, new HashSet<int>() { face1Id });
                                //
                                alpha = ComputeAngleInRadFromCellIndices(cells[cell1Id], cells[cell2Id]);
                                edgeHash = new int[] { Math.Min(face1Id, face2Id), Math.Max(face1Id, face2Id) };
                                //
                                if (edgeAngles.TryGetValue(edgeHash, out minAngle))
                                {
                                    if (alpha < minAngle[0]) minAngle[0] = alpha;
                                }
                                else edgeAngles.Add(edgeHash, new double[] { alpha });
                            }
                        }
                    }
                    //
                    angle *= Math.PI / 180;
                    HashSet<int> notVisitedSurfaceIds = new HashSet<int>();
                    HashSet<int> newSurfaceIds = new HashSet<int>();
                    notVisitedSurfaceIds.Add(faceId);
                    // Spread
                    do
                    {
                        if (allFaceNeighbours.Count == 0) break;    // for shells with 1 surface there is no neighbours
                                                                    // Find new surface candidates
                        newSurfaceIds.Clear();
                        foreach (var notVisitedSurfaceId in notVisitedSurfaceIds)
                        {
                            if (allFaceNeighbours.TryGetValue(notVisitedSurfaceId, out faceNeighbours))
                            {
                                foreach (var neighbourId in faceNeighbours)
                                {
                                    if (!surfaceIds.Contains(neighbourId) && !newSurfaceIds.Contains(neighbourId))
                                    {
                                        alpha = edgeAngles[new int[] { Math.Min(notVisitedSurfaceId, neighbourId),
                                                                   Math.Max(notVisitedSurfaceId, neighbourId) }][0];
                                        if (alpha <= angle)
                                        {
                                            newSurfaceIds.Add(neighbourId);
                                        }
                                    }
                                }
                            }
                        }

                        // Add new surface candidates to surfaces and to surfaces to visit
                        notVisitedSurfaceIds.Clear();
                        foreach (var newSurfaceId in newSurfaceIds)
                        {
                            surfaceIds.Add(newSurfaceId);
                            notVisitedSurfaceIds.Add(newSurfaceId);
                        }
                    }
                    while (newSurfaceIds.Count > 0);
                }
                // Get geometry ids
                int partId = part.PartId;
                int typeId;
                // Surfaces
                if (part.PartType == PartType.Shell)
                    typeId = shellFrontFace ? (int)GeometryType.ShellFrontSurface : (int)GeometryType.ShellBackSurface;
                else if (part.PartType == PartType.SolidAsShell)
                    typeId = (int)GeometryType.ShellFrontSurface; // why is this not SolidSurface?
                else if (part.PartType == PartType.Solid)
                    typeId = (int)GeometryType.SolidSurface;
                else throw new NotSupportedException();
                //
                count = 0;
                int[] geometryIds = new int[surfaceIds.Count];
                foreach (int surfaceId in surfaceIds)
                {
                    geometryIds[count++] = GetGeometryId(surfaceId, typeId, partId);
                }
                return geometryIds;
            }
            //
            return null;
        }

        // Get node, element or face ids from geometry ids
        public int[] GetIdsFromGeometryIds(int[] geometryIds, vtkSelectItem selectItem, bool onlyVisible = false)
        {
            HashSet<int> ids = new HashSet<int>();
            for (int i = 0; i < geometryIds.Length; i++)
            {
                ids.UnionWith(GetIdsFromGeometryId(geometryIds[i], selectItem, onlyVisible));
            }
            return ids.ToArray();
        }
        private int[] GetIdsFromGeometryId(int geometryId, vtkSelectItem selectItem, bool onlyVisible)
        {
            // geometryId = itemId * 100000 + typeId * 10000 + partId;
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryId);
            int[] nodeIds;
            GeometryType geomType;
            //
            BasePart part = GetPartFromId(itemTypePartIds[2]);
            if (part == null || (onlyVisible && !(part.Active && part.Visible))) return new int[0];
            if (!HasGeometryItem(part, (GeometryType)itemTypePartIds[1], itemTypePartIds[0])) return new int[0];
            //
            if (selectItem == vtkSelectItem.Node)
            {
                nodeIds = GetNodeIdsFromGeometryId(geometryId);
                return nodeIds;
            }
            else if (selectItem == vtkSelectItem.Element)
            {
                return GetElementIdsFromGeometryId(geometryId, itemTypePartIds);
            }
            else if (selectItem == vtkSelectItem.Geometry)
            {
                return new int[] { geometryId };
            }
            else if (selectItem == vtkSelectItem.GeometryVertex)
            {
                return new int[] { geometryId };
            }
            else if (selectItem == vtkSelectItem.GeometryEdge)
            {
                return GetGeometryEdgeIdsFromGeometryId(geometryId, itemTypePartIds);
            }
            else if (selectItem == vtkSelectItem.GeometrySurface)
            {
                geomType = (GeometryType)itemTypePartIds[1];
                if (geomType.IsSurface()) return new int[] { geometryId };
                else return new int[] { };
            }
            else if (selectItem == vtkSelectItem.Surface)
            {
                geomType = (GeometryType)itemTypePartIds[1];
                if (geomType == GeometryType.ShellEdgeSurface)
                {
                    return GetVisualizationFaceIdsFromShellEdge(itemTypePartIds[0], itemTypePartIds[2]);
                }
                else if (geomType.IsSurface())
                {
                    bool shellFrontFace = geomType == GeometryType.ShellFrontSurface;
                    return GetVisualizationFaceIds(itemTypePartIds[0], itemTypePartIds[2], shellFrontFace);
                }
                else if (geomType == GeometryType.Part)
                {
                    return GetVisualizationFaceIds(part.Name, FrontBackBothFaceSideEnum.Both);
                }
                else return new int[] { };
            }
            else if (selectItem == vtkSelectItem.Part)
            {
                return new int[] { itemTypePartIds[2] };
            }
            else throw new NotSupportedException();
        }
        // A selection kept by geometry id names a vertex, an edge or a face by its number in the part, and a new mesh
        // of the part may have fewer of them; one it no longer has selects nothing, as a part it no longer has does
        private static bool HasGeometryItem(BasePart part, GeometryType geomType, int itemId)
        {
            VisualizationData vis = part.Visualization;
            if (itemId < 0) return false;
            else if (geomType == GeometryType.Vertex) return vis.VertexNodeIds != null && itemId < vis.VertexNodeIds.Length;
            else if (geomType.IsEdge()) return vis.EdgeCellIdsByEdge != null && itemId < vis.EdgeCellIdsByEdge.Length;
            else if (geomType.IsSurface()) return vis.CellIdsByFace != null && itemId < vis.CellIdsByFace.Length;
            else return true;
        }
        public int[] GetNodeIdsFromGeometryId(int geometryId)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryId);
            // Find part by id
            BasePart part = GetPartFromId(itemTypePartIds[2]);
            if (part == null) return new int[0];
            //
            VisualizationData vis = part.Visualization;
            HashSet<int> nodeIds = new HashSet<int>();
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            if (!HasGeometryItem(part, geomType, itemTypePartIds[0])) return new int[0];
            //
            if (geomType == GeometryType.Vertex)
            {
                nodeIds.Add(vis.VertexNodeIds[itemTypePartIds[0]]);
            }
            else if (geomType.IsEdge())
            {
                foreach (var edgeCellId in vis.EdgeCellIdsByEdge[itemTypePartIds[0]])
                {
                    nodeIds.UnionWith(vis.EdgeCells[edgeCellId]);
                }
            }
            else if (geomType.IsSurface())
            {
                foreach (var cellId in vis.CellIdsByFace[itemTypePartIds[0]])
                {
                    nodeIds.UnionWith(vis.Cells[cellId]);
                }
            }
            else if (geomType == GeometryType.Part)
            {
                nodeIds.UnionWith(part.NodeLabels);
            }
            else throw new NotSupportedException();
            //
            return nodeIds.ToArray();
        }
        public int[] GetElementIdsFromGeometryId(int geometryId, int[] itemTypePartIds)
        {
            bool containsEdge = false;
            bool containsFace = false;
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            if (geomType == GeometryType.Vertex) { }
            else if (geomType.IsEdge()) containsEdge = true;
            else if (geomType.IsSurface() || geomType == GeometryType.Part) containsFace = true;
            else throw new NotSupportedException();
            //
            if (geomType == GeometryType.Vertex || geomType.IsEdge()) return new int[0]; // fix for section selection
            //
            int[] nodeIds = GetNodeIdsFromGeometryId(geometryId);
            return GetElementIdsFromNodeIds(nodeIds, containsEdge, containsFace, false, itemTypePartIds[2]);
        }
        public int[] GetGeometryEdgeIdsFromGeometryId(int geometryId, int[] itemTypePartIds)
        {
            int[] ids = null;
            int itemId = itemTypePartIds[0];
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            BasePart part = GetPartFromId(itemTypePartIds[2]);
            HashSet<int> geometryEdgeIds = new HashSet<int>();
            //
            if (geomType == GeometryType.Vertex)
            {
                ids = new int[0];
            }
            else if (geomType == GeometryType.Edge || geomType == GeometryType.ShellEdgeSurface)
            {
                ids = new int[] { geometryId };
            }
            else if (geomType.IsSurface())
            {
                ids = part.Visualization.FaceEdgeIds[itemId].ToArray(); // copy
                for (int i = 0; i < ids.Length; i++)
                    ids[i] = GetGeometryId(ids[i], (int)GeometryType.Edge, itemTypePartIds[2]);
            }
            else if (geomType == GeometryType.Part)
            {
                ids = new int[part.Visualization.EdgeCount];
                for (int i = 0; i < ids.Length; i++)
                    ids[i] = GetGeometryId(i, (int)GeometryType.Edge, itemTypePartIds[2]);
            }
            else throw new NotSupportedException();
            //
            return ids;
        }
        // Get node, edge or triangle coordinates for mesh refinement for Netgen
        public void GetVertexAndEdgeCoorFromGeometryIds(int[] ids, double meshSize, bool edgeRepresentation,
                                                        out double[][] points, out double[][][] lines)
        {
            int[][] cells = GetCellsFromGeometryIds(ids, edgeRepresentation);
            List<double[]> pointList = new List<double[]>();
            List<double[][]> lineList = new List<double[][]>();
            //
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].Length == 1)
                {
                    pointList.Add(_nodes[cells[i][0]].Coor);
                }
                else if (cells[i].Length == 2)
                {
                    lineList.Add(GetEdgePointCoor(cells[i]));
                }
                else if (cells[i].Length == 3)
                {
                    SplitTriangle(cells[i], meshSize, out double[][] trianglePoints, out double[][][] triangleLines);
                    pointList.AddRange(trianglePoints);
                    lineList.AddRange(triangleLines);
                }
                else throw new NotSupportedException();
            }
            points = pointList.ToArray();
            lines = lineList.ToArray();
        }
        // Get node, edge or triangle coordinates for mesh refinement for Highlight
        public void GetLocalMeshSizeCoor(int[] geometryIds, double meshSize, int numOfElements, out double[][] coor)
        {
            coor = null;
            //
            int[] itemTypePartIds;
            int itemId;
            GeometryType geomType;
            BasePart part;
            //
            int[] edgeIds;
            int edgeCellId;
            int numOfElementsPerEdge;
            double edgeLen;
            double edgeCellLen;
            double elemLen;
            double accLen;
            double missLen;
            Vec3D p;
            Vec3D n;
            Vec3D p1;
            Vec3D p2;
            Vec3D pStart;
            List<double[]> pointList = new List<double[]>();
            //
            foreach (int geometryId in geometryIds)
            {
                itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryId);
                itemId = itemTypePartIds[0];
                geomType = (GeometryType)itemTypePartIds[1];
                part = GetPartFromId(itemTypePartIds[2]);
                if (part == null) continue;
                //
                VisualizationData vis = part.Visualization;
                //
                if (geomType == GeometryType.Vertex)
                {
                    pointList.Add(_nodes[vis.VertexNodeIds[itemId]].Coor);
                }
                else
                {
                    if (geomType.IsEdge()) edgeIds = new int[] { itemId };
                    else if (geomType.IsSurface()) edgeIds = vis.FaceEdgeIds[itemId];
                    else if (geomType == GeometryType.Part)
                    {
                        edgeIds = new int[vis.EdgeCount];
                        for (int i = 0; i < vis.EdgeCount; i++) edgeIds[i] = i;
                    }
                    else throw new NotSupportedException();
                    //
                    foreach (var edgeId in edgeIds)
                    {
                        accLen = 0;
                        edgeLen = vis.EdgeLengths[edgeId];
                        //
                        if (meshSize != -1)
                            numOfElementsPerEdge = (int)Math.Round(edgeLen / meshSize, 0, MidpointRounding.AwayFromZero);
                        else if (numOfElements != -1)
                            numOfElementsPerEdge = numOfElements;
                        else throw new NotSupportedException();
                        //
                        if (numOfElementsPerEdge == 0) numOfElementsPerEdge = 1;
                        elemLen = edgeLen / numOfElementsPerEdge;
                        //
                        for (int i = 0; i < vis.EdgeCellIdsByEdge[edgeId].Length; i++)
                        {
                            edgeCellId = vis.EdgeCellIdsByEdge[edgeId][i];
                            p1 = new Vec3D(_nodes[vis.EdgeCells[edgeCellId][0]].Coor);
                            p2 = new Vec3D(_nodes[vis.EdgeCells[edgeCellId][1]].Coor);
                            pStart = p1;
                            n = p2 - p1;
                            edgeCellLen = n.Normalize();
                            // First
                            if (i == 0) pointList.Add(pStart.Coor);
                            //
                            while (accLen + edgeCellLen > elemLen)
                            {
                                missLen = elemLen - accLen;
                                p = pStart + n * missLen;
                                pointList.Add(p.Coor);
                                //
                                accLen = 0;
                                pStart = p;
                                edgeCellLen -= missLen;
                            }
                            //
                            accLen += edgeCellLen;
                            // Last
                            if (i == vis.EdgeCellIdsByEdge[edgeId].Length - 1 && accLen > 0.9 * elemLen)
                                pointList.Add(p2.Coor);
                        }
                    }
                }
            }
            coor = pointList.ToArray();
        }
        private int[][] GetCellsFromGeometryIds(int[] ids, bool edgeRepresentation)
        {
            int[][] cells;
            List<int[]> cellsList = new List<int[]>();
            foreach (var id in ids)
            {
                cells = GetCellsFromGeometryId(id, edgeRepresentation);
                if (cells != null) cellsList.AddRange(cells);
            }
            return cellsList.ToArray();
        }
        private int[][] GetCellsFromGeometryId(int geometryId, bool edgeRepresentation)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryId);
            // Find part by id
            BasePart part = GetPartFromId(itemTypePartIds[2]);
            if (part == null) return null;
            //
            VisualizationData vis = part.Visualization;
            List<int[]> cellsList = new List<int[]>();
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            //
            if (geomType == GeometryType.Vertex)
            {
                cellsList.Add(new int[] { vis.VertexNodeIds[itemTypePartIds[0]] });
            }
            else if (geomType.IsEdge())
            {
                foreach (var edgeCellId in vis.EdgeCellIdsByEdge[itemTypePartIds[0]])
                {
                    cellsList.Add(vis.EdgeCells[edgeCellId]);
                }
            }
            else if (geomType.IsSurface())
            {
                if (edgeRepresentation)
                {
                    foreach (var edgeId in vis.FaceEdgeIds[itemTypePartIds[0]])
                    {
                        foreach (var edgeCellId in vis.EdgeCellIdsByEdge[edgeId])
                        {
                            cellsList.Add(vis.EdgeCells[edgeCellId]);
                        }
                    }
                }
                else
                {
                    foreach (var cellId in vis.CellIdsByFace[itemTypePartIds[0]])
                    {
                        cellsList.Add(vis.Cells[cellId]);
                    }
                }
            }
            else if (geomType == GeometryType.Part)
            {
                if (edgeRepresentation)
                {
                    cellsList.AddRange(vis.EdgeCells);
                }
                else
                {
                    cellsList.AddRange(vis.Cells);
                }
            }
            else throw new NotSupportedException();
            //
            return cellsList.ToArray();
        }
        private double[][] SplitEdge(int[] edgeNodeIds, double meshSize)
        {
            Vec3D n1 = new Vec3D(_nodes[edgeNodeIds[0]].Coor);
            Vec3D n2 = new Vec3D(_nodes[edgeNodeIds[1]].Coor);
            Vec3D e = n2 - n1;
            //
            int numSeg = (int)Math.Round((e.Len / meshSize), 0, MidpointRounding.AwayFromZero);
            double[][] coor = new double[numSeg + 1][];
            coor[0] = n1.Coor;
            coor[numSeg] = n2.Coor;
            if (numSeg > 1)
            {
                e *= (1.0 / numSeg);
                for (int i = 1; i < numSeg; i++)
                {
                    coor[i] = (n1 + i * e).Coor;
                }
            }
            return coor;
        }
        private double[][] GetEdgePointCoor(int[] edgeNodeIds)
        {
            Vec3D n1 = new Vec3D(_nodes[edgeNodeIds[0]].Coor);
            Vec3D n2 = new Vec3D(_nodes[edgeNodeIds[1]].Coor);
            //
            double[][] coor = new double[2][];
            coor[0] = n1.Coor;
            coor[1] = n2.Coor;
            return coor;
        }
        private Vec3D[] SplitTriangleEdge(Vec3D n1, Vec3D n2, double meshSize)
        {
            Vec3D e = n2 - n1;
            //
            int numSeg = (int)(e.Len / meshSize) + 1;
            Vec3D[] coor = new Vec3D[numSeg + 1];
            coor[0] = n1;
            coor[numSeg] = n2;
            if (numSeg > 1)
            {
                e *= (1.0 / numSeg);
                for (int i = 1; i < numSeg; i++)
                {
                    coor[i] = (n1 + i * e);
                }
            }
            return coor;
        }
        private void SplitTriangle(int[] triangleNodeIds, double meshSize, out double[][] points, out double[][][] lines)
        {
            Vec3D[] triangle = new Vec3D[3];
            triangle[0] = new Vec3D(_nodes[triangleNodeIds[0]].Coor);
            triangle[1] = new Vec3D(_nodes[triangleNodeIds[1]].Coor);
            triangle[2] = new Vec3D(_nodes[triangleNodeIds[2]].Coor);
            //
            HashSet<Vec3D[]> splitTriangles = new HashSet<Vec3D[]>();
            HashSet<Vec3D[]> trianglesToSplit = new HashSet<Vec3D[]>();
            HashSet<Vec3D[]> newTrianglesToSplit = new HashSet<Vec3D[]>();
            trianglesToSplit.Add(triangle);
            //
            while (trianglesToSplit.Count > 0)
            {
                newTrianglesToSplit.Clear();
                foreach (var triangleToSplit in trianglesToSplit)
                {
                    if (TriangleSize(triangleToSplit) > meshSize)
                    {
                        newTrianglesToSplit.UnionWith(SplitTriangle(triangleToSplit));
                    }
                    else
                    {
                        splitTriangles.Add(triangleToSplit);
                    }
                }
                trianglesToSplit.Clear();
                trianglesToSplit.UnionWith(newTrianglesToSplit);
            }
            //
            HashSet<Vec3D> nodes = new HashSet<Vec3D>();
            List<double[][]> lineList = new List<double[][]>();
            double[][] line;
            foreach (var splitTriangle in splitTriangles)
            {
                //nodes.UnionWith(SplitTriangleEdge(splitTriangle[0], splitTriangle[1], meshSize));
                //nodes.UnionWith(SplitTriangleEdge(splitTriangle[1], splitTriangle[2], meshSize));
                //nodes.UnionWith(SplitTriangleEdge(splitTriangle[2], splitTriangle[0], meshSize));
                //
                line = new double[2][];
                line[0] = splitTriangle[0].Coor;
                line[1] = splitTriangle[1].Coor;
                lineList.Add(line);
                //
                line = new double[2][];
                line[0] = splitTriangle[1].Coor;
                line[1] = splitTriangle[2].Coor;
                lineList.Add(line);
                //
                line = new double[2][];
                line[0] = splitTriangle[2].Coor;
                line[1] = splitTriangle[1].Coor;
                lineList.Add(line);
            }
            //
            int count = 0;
            points = new double[nodes.Count][];
            foreach (var node in nodes) points[count++] = node.Coor;
            //
            lines = lineList.ToArray();
        }
        private double TriangleSize(Vec3D[] triangle)
        {
            Vec3D n1 = triangle[0];
            Vec3D n2 = triangle[1];
            Vec3D n3 = triangle[2];
            //
            double l1 = (n2 - n1).Len;
            double l2 = (n3 - n2).Len;
            double l3 = (n1 - n3).Len;
            //
            double s = (l1 + l2 + l3) / 2;
            // Herons formula for area
            double A = Math.Sqrt(s * (s - l1) * (s - l2) * (s - l3));
            // Return min triangle height
            return 2 * A / Math.Max(Math.Max(l1, l2), l3);
        }
        private Vec3D[][] SplitTriangle(Vec3D[] triangle)
        {
            Vec3D n1 = triangle[0];
            Vec3D n2 = triangle[1];
            Vec3D n3 = triangle[2];
            //
            Vec3D n4 = (n1 + n2) * 0.5;
            Vec3D n5 = (n2 + n3) * 0.5;
            Vec3D n6 = (n3 + n1) * 0.5;
            //
            Vec3D[][] coor = new Vec3D[4][];
            coor[0] = new Vec3D[3];
            coor[0][0] = n1;
            coor[0][1] = n4;
            coor[0][2] = n6;
            //
            coor[1] = new Vec3D[3];
            coor[1][0] = n4;
            coor[1][1] = n5;
            coor[1][2] = n6;
            //
            coor[2] = new Vec3D[3];
            coor[2][0] = n4;
            coor[2][1] = n2;
            coor[2][2] = n5;
            //
            coor[3] = new Vec3D[3];
            coor[3][0] = n6;
            coor[3][1] = n5;
            coor[3][2] = n3;
            //
            return coor;
        }
        //
        public bool IsThisIdGeometryId(int id)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(id);
            //
            if (itemTypePartIds[0] >= 0 &&
                Enum.IsDefined(typeof(GeometryType), itemTypePartIds[1]) &&
                GetPartFromId(itemTypePartIds[2]) != null)
                return true;
            else
                return false;
        }
        public string[] GetPartNamesFromGeometryIds(int[] geometryIds)
        {
            int[] partIds = GetPartIdsFromGeometryIds(geometryIds);
            if (partIds == null) return null;
            //
            BasePart part;
            List<string> partNames = new List<string>();
            foreach (var partId in partIds)
            {
                part = GetPartFromId(partId);
                if (part != null) partNames.Add(part.Name);
            }
            //
            return partNames.ToArray();
        }
        public int[] GetGeometryPartIdsForSubPartsFromGeometryIds(int[] ids)
        {
            if (ids.Length > 0)
            {
                int geometryId;
                HashSet<int> geometrySubPartIds;
                List<HashSet<int>> compoundGeometrySubPartIds = new List<HashSet<int>>();
                foreach (var entry in _parts)
                {
                    if (entry.Value is CompoundGeometryPart cgp)
                    {
                        geometrySubPartIds = new HashSet<int>();
                        foreach (var subPartName in cgp.SubPartNames)
                        {
                            geometryId = GetGeometryId(0, (int)GeometryType.Part, _parts[subPartName].PartId);
                            geometrySubPartIds.Add(geometryId);
                        }
                        compoundGeometrySubPartIds.Add(geometrySubPartIds);
                    }
                }
                //
                if (compoundGeometrySubPartIds.Count > 0)
                {
                    int[] itemTypePartIds;
                    HashSet<int> geometryPartIds = new HashSet<int>();
                    for (int i = 0; i < ids.Length; i++)
                    {
                        itemTypePartIds = GetItemTypePartIdsFromGeometryId(ids[i]);
                        geometryId = GetGeometryId(0, (int)GeometryType.Part, itemTypePartIds[2]);
                        geometryPartIds.Add(geometryId);
                        //
                        foreach (var listEntry in compoundGeometrySubPartIds)
                        {
                            if (listEntry.Contains(geometryId)) geometryPartIds.UnionWith(listEntry);
                        }
                    }
                    ids = geometryPartIds.ToArray();
                }
            }
            return ids;
        }
        public static int[] GetPartIdsFromGeometryIds(int[] geometryIds)
        {
            if (geometryIds == null) return null;
            //
            HashSet<int> partIds = new HashSet<int>();
            int[] itemTypePartIds;
            for (int i = 0; i < geometryIds.Length; i++)
            {
                itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryIds[i]);
                partIds.Add(itemTypePartIds[2]);
            }
            //
            return partIds.ToArray();
        }
        public static int GetPartIdFromGeometryId(int geometryId)
        {
            return GetItemTypePartIdsFromGeometryId(geometryId)[2];
        }
        public static int[] GetItemTypePartIdsFromGeometryId(int geometryId)
        {
            // geometryId = itemId * 100000 + typeId * 10000 + partId;
            int partId = geometryId % _partDigits;
            int typeId = (geometryId / _partDigits) % 10;     // GeometryType
            int itemId = geometryId / _typeDigits;
            return new int[] { itemId, typeId, partId };
        }
        /// <summary>
        /// Whether a geometry id names a whole part. A part selection records the bare part id, with no
        /// item and type digits, and a part converted from another selection carries the part type digit.
        /// </summary>
        public static bool IsPartGeometryId(int geometryId)
        {
            int typeId = GetTypeIdFromGeometryId(geometryId);
            return typeId == 0 || typeId == (int)GeometryType.Part;
        }
        public static int GetTypeIdFromGeometryId(int geometryId)
        {
            // geometryId = itemId * 100000 + typeId * 10000 + partId;
            //int partId = geometryId % _partDigits;
            int typeId = (geometryId / 10000) % 10;     // GeometryType
            //int itemId = geometryId / _typeDigits;
            return typeId;
        }
        public static int GetItemIdFromGeometryId(int geometryId)
        {
            // geometryId = itemId * 100000 + typeId * 10000 + partId;
            //int partId = geometryId % _partDigits;
            //int typeId = (geometryId / 10000) % 10;     // GeometryType
            int itemId = geometryId / _typeDigits;
            return itemId;
        }
        public static int GetGeometryPartIdFromGeometryId(int geometryId)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryId);
            return GetGeometryId(0, (int)GeometryType.Part, itemTypePartIds[2]);
        }
        public static int GetGeometryId(int itemId, int typeId, int partId)
        {
            return itemId * _typeDigits + typeId * _partDigits + partId;
        }
        //
        private int GetNextEdgeNodeId(int n1Id, int n2Id, HashSet<int> n2Neighbours, double angle)
        {
            double minAngle = double.MaxValue;
            int minNodeId = -1;
            double alpha;

            foreach (int nId3 in n2Neighbours)
            {
                if (nId3 != n1Id)   // skip the first node
                {
                    alpha = GetEdgeAngle(n1Id, n2Id, nId3);
                    if (alpha <= angle && alpha < minAngle)
                    {
                        minAngle = alpha;
                        minNodeId = nId3;
                    }
                }
            }

            return minNodeId;
        }
        private double GetEdgeAngle(int n1Id, int n2Id, int n3Id)
        {
            double[] n1 = _nodes[n1Id].Coor;
            double[] n2 = _nodes[n2Id].Coor;
            double[] n3 = _nodes[n3Id].Coor;

            double[] a = new double[] { n2[0] - n1[0], n2[1] - n1[1], n2[2] - n1[2] };
            double[] b = new double[] { n3[0] - n2[0], n3[1] - n2[1], n3[2] - n2[2] };

            double d = Math.Sqrt(Math.Pow(a[0], 2) + Math.Pow(a[1], 2) + Math.Pow(a[2], 2));
            a[0] /= d;
            a[1] /= d;
            a[2] /= d;

            d = Math.Sqrt(Math.Pow(b[0], 2) + Math.Pow(b[1], 2) + Math.Pow(b[2], 2));
            b[0] /= d;
            b[1] /= d;
            b[2] /= d;

            double cosAngle = Math.Min(1, a[0] * b[0] + a[1] * b[1] + a[2] * b[2]);

            return Math.Acos(cosAngle);
        }
        private void GetNextEdgeAndNodeId(int edge1Id, int node1Id, HashSet<int> nodeEdges, double angle,
                                         VisualizationData visualization, out int edge2Id, out int node2Id)
        {
            edge2Id = -1;
            node2Id = -1;
            double minAngle = double.MaxValue;
            int minEdgeId = -1;
            double alpha;
            //
            foreach (int edgeId in nodeEdges)
            {
                if (edgeId != edge1Id)   // skip self
                {
                    alpha = GetEdgeAngle(edge1Id, edgeId, node1Id, visualization);
                    if (alpha <= angle && alpha < minAngle)
                    {
                        minAngle = alpha;
                        minEdgeId = edgeId;
                    }
                }
            }
            if (minEdgeId < 0) return;
            //
            edge2Id = minEdgeId;
            int[] edgeCellIds = visualization.EdgeCellIdsByEdge[edge2Id];
            if (visualization.EdgeCells[edgeCellIds[0]][0] == node1Id)
                node2Id = visualization.EdgeCells[edgeCellIds.Last()][1];
            else node2Id = visualization.EdgeCells[edgeCellIds[0]][0];
        }
        private double GetEdgeAngle(int edge1Id, int edge2Id, int nodeId, VisualizationData visualization)
        {
            int[] edge1CellIds = visualization.EdgeCellIdsByEdge[edge1Id];
            int[] edge2CellIds = visualization.EdgeCellIdsByEdge[edge2Id];
            //
            int n1;
            int n2;
            if (visualization.EdgeCells[edge1CellIds[0]][0] == nodeId)
                n1 = visualization.EdgeCells[edge1CellIds[0]][1];
            else n1 = visualization.EdgeCells[edge1CellIds.Last()][0];
            //
            if (visualization.EdgeCells[edge2CellIds[0]][0] == nodeId)
                n2 = visualization.EdgeCells[edge2CellIds[0]][1];
            else n2 = visualization.EdgeCells[edge2CellIds.Last()][0];
            //
            return GetEdgeAngle(n1, nodeId, n2);
        }

        #endregion #################################################################################################################

        #region Add entities #######################################################################################################
        public FeNode AddNodeByCoor(double x, double y, double z)
        {
            _maxNodeId++;
            FeNode node = new FeNode(_maxNodeId, x, y, z);
            _nodes.Add(node.Id, node);
            _boundingBox.IncludeNode(node);
            return node;
        }
        public void AddNodeSet(FeNodeSet nodeSet)
        {
            FeNodeSet existingNodeSet;
            // Sort labels
            Array.Sort(nodeSet.Labels);
            //
            if (_nodeSets.TryGetValue(nodeSet.Name, out existingNodeSet))   // in Calculix the sets with the same name are merged
            {
                existingNodeSet.Labels = existingNodeSet.Labels.Concat(nodeSet.Labels).Distinct().ToArray();
            }
            else
            {
                List<int> nodeIds = new List<int>();
                // Add only node ids of existing elements
                foreach (int nodeId in nodeSet.Labels)
                {
                    if (_nodes.ContainsKey(nodeId)) nodeIds.Add(nodeId);
                }
                //
                if (nodeIds.Count > 0)
                {
                    FeNodeSet newNodeSet = new FeNodeSet(nodeSet.Name, nodeIds.ToArray());
                    //
                    UpdateNodeSetCenterOfGravity(newNodeSet);
                    //
                    if (nodeSet.Labels.Length != newNodeSet.Labels.Length) newNodeSet.Valid = false;
                    //
                    _nodeSets.Add(newNodeSet.Name, newNodeSet);
                }
            }
        }
        public void AddNodeSetFromElementSet(string elementSetName)
        {
            FeNodeSet nodeSet = GetNodeSetFromPartOrElementSetName(elementSetName, false);
            _nodeSets.Add(nodeSet.Name, nodeSet);
        }
        public FeNodeSet GetNodeSetFromPartOrElementSetName(string regionName, bool onlyVisible)
        {
            FeGroup group;
            if (_elementSets.ContainsKey(regionName)) group = _elementSets[regionName];
            else if (_parts.ContainsKey(regionName)) group = _parts[regionName];
            else throw new CaeException("The element set name or part name does not exist.");
            //
            if (group is FeElementSet es && es.CreatedFromParts)
            {
                HashSet<int> elementIds = new HashSet<int>();
                foreach (int partId in es.Labels) elementIds.UnionWith(GetPartFromId(partId).Labels);
                group = new FeGroup("tmp", elementIds.ToArray());
            }
            //
            Dictionary<int, bool> partVisibilities = new Dictionary<int, bool>();
            foreach (var entry in _parts) partVisibilities.Add(entry.Value.PartId, entry.Value.Active && entry.Value.Visible);
            // Create a node set from the element set
            HashSet<int> nodeIds = new HashSet<int>();
            FeElement element;
            for (int i = 0; i < group.Labels.Length; i++)
            {
                element = _elements[group.Labels[i]];
                if (!(onlyVisible && !partVisibilities[element.PartId])) nodeIds.UnionWith(element.NodeIds);
            }
            //
            string nodeSetName = regionName + "_fromEl";
            if (_nodeSets.ContainsKey(nodeSetName)) nodeSetName = _nodeSets.GetNextNumberedKey(nodeSetName);
            FeNodeSet nodeSet = new FeNodeSet(nodeSetName, nodeIds.ToArray());
            UpdateNodeSetCenterOfGravity(nodeSet);
            return nodeSet;
        }
        public FeNodeSet GetNodeSetFromPartNames(string[] partNames, bool onlyVisible)
        {
            // Create a node set from parts
            string nodeSetName = "_";
            HashSet<int> nodeIds = new HashSet<int>();
            BasePart part;
            if (partNames.Length == 0) nodeSetName += "None_";
            else
            {
                foreach (var partName in partNames)
                {
                    part = _parts[partName];
                    if (!(onlyVisible && !(part.Active && part.Visible))) nodeIds.UnionWith(part.NodeLabels);
                    nodeSetName += partName + "_";
                }
            }
            nodeSetName += DateTime.Now.Ticks;
            FeNodeSet nodeSet = new FeNodeSet(nodeSetName, nodeIds.ToArray());
            UpdateNodeSetCenterOfGravity(nodeSet);
            return nodeSet;
        }
        public void AddElementSet(FeElementSet elementSet)
        {
            FeElementSet existingElementSet;
            BasePart part;
            // Sort labels
            Array.Sort(elementSet.Labels);
            //
            if (_elementSets.TryGetValue(elementSet.Name, out existingElementSet))  // in Calculix the sets with the same name are merged
            {
                existingElementSet.Labels = existingElementSet.Labels.Concat(elementSet.Labels).Distinct().ToArray();
                return;
            }
            else if (_parts.TryGetValue(elementSet.Name, out part))             // does a part exists
            {
                CompareIntArray comparer = new CompareIntArray();
                if (comparer.Equals(part.Labels, elementSet.Labels)) return;    // skip element sets with the same name and ids as parts
                else
                {
                    // Rename part;
                    HashSet<string> allNames = new HashSet<string>(_elementSets.Keys);
                    allNames.UnionWith(_parts.Keys);
                    _parts.Remove(part.Name);
                    part.Name = allNames.GetNextNumberedKey(part.Name.Split('-')[0]);
                    _parts.Add(part.Name, part);
                }
            }
            //
            List<int> elementIds = new List<int>();
            // Add only element ids of existing elements
            foreach (int elementId in elementSet.Labels)
            {
                if (_elements.ContainsKey(elementId)) elementIds.Add(elementId);
            }
            //
            if (elementIds.Count > 0)
            {
                FeElementSet newElementSet = new FeElementSet(elementSet.Name, elementIds.ToArray());
                //
                if (elementSet.Labels.Length != newElementSet.Labels.Length) newElementSet.Valid = false;
                //
                _elementSets.Add(newElementSet.Name, newElementSet);
            }
        }
        public void AddSurface(FeSurface surface)
        {
            if (surface.CreatedFrom == FeSurfaceCreatedFrom.Faces)
            {
                AddSurfaceFromFaces(ref surface);
            }
            else if (surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet)
            {
                AddSurfaceFromNodeSet(surface);
            }
            else throw new CaeException("Function 'Add surface' only usable for surfaces created from faces.");
            //
            _surfaces.Add(surface.Name, surface);
        }
        private void AddSurfaceFromFaces(ref FeSurface surface)
        {
            FeElementSet elementSet;
            List<FeFaceName> tmpFaces;
            Dictionary<int, List<FeFaceName>> allElementIdsFaces = new Dictionary<int, List<FeFaceName>>();
            //
            foreach (var entry in surface.ElementFaces)
            {
                if (_elementSets.TryGetValue(entry.Value, out elementSet))
                {
                    foreach (int elementId in elementSet.Labels)
                    {
                        if (allElementIdsFaces.TryGetValue(elementId, out tmpFaces)) tmpFaces.Add(entry.Key);
                        else allElementIdsFaces.Add(elementId, new List<FeFaceName>() { entry.Key });
                    }
                    elementSet.Internal = true;     // hide element set
                }
                else surface.Valid = false;
            }
            //
            FeElement element;
            List<int> faceIds = new List<int>();
            HashSet<int> allNodeIds = new HashSet<int>();
            CompareIntArray comparer = new CompareIntArray();
            //
            int vtkCellId;
            int[] cell;
            foreach (var entry in allElementIdsFaces)
            {
                element = _elements[entry.Key];
                if (element is FeElement3D element3D)
                {
                    foreach (var faceName in entry.Value)
                    {
                        cell = element3D.GetVtkCellFromFaceName(faceName);
                        vtkCellId = element3D.GetVtkCellIdFromCell(cell);
                        if (vtkCellId != -1)
                        {
                            allNodeIds.UnionWith(cell);
                            faceIds.Add(10 * element.Id + vtkCellId);
                        }
                    }
                }
                else if (element is FeElement2D element2D)
                {
                    foreach (var faceName in entry.Value)
                    {
                        cell = element2D.GetVtkCellFromFaceName(faceName);
                        vtkCellId = element2D.GetVtkCellIdFromCell(cell);
                        if (vtkCellId != -1)
                        {
                            allNodeIds.UnionWith(cell);
                            faceIds.Add(10 * element.Id + vtkCellId);
                        }
                    }
                }
                else throw new NotSupportedException();
            }
            //
            FeSurface surfaceFromFaceIds = new FeSurface(surface.Name, faceIds.ToArray(), null);
            foreach (var entry in surface.ElementFaces) surfaceFromFaceIds.AddElementFace(entry.Key, entry.Value);
            // Get the surface face type
            surfaceFromFaceIds.SurfaceFaceTypes = GetSurfaceTypeFromFaceIds(surfaceFromFaceIds.FaceIds);
            // Node set
            string nodeSetName = GetNextFreeInternalName(_nodeSets, surfaceFromFaceIds.Name);
            FeNodeSet nodeSet = new FeNodeSet(nodeSetName, allNodeIds.ToArray());
            nodeSet.Internal = true;
            UpdateNodeSetCenterOfGravity(nodeSet);
            _nodeSets.Add(nodeSetName, nodeSet);
            surfaceFromFaceIds.NodeSetName = nodeSetName;
            //
            UpdateSurfaceArea(surfaceFromFaceIds);
            //
            surface = surfaceFromFaceIds;
        }
        private void AddSurfaceFromNodeSet(FeSurface surface)
        {
            CreateSurfaceItems(surface);
        }
        //
        public string[] AddMesh(FeMesh mesh, ICollection<string> reservedPartNames, HashSet<int> reservedPartIds,
                                bool forceRenameParts = true,
                                bool renumberNodesAndElements = true)
        {
            return AddMesh(mesh, reservedPartNames, reservedPartIds, forceRenameParts, renumberNodesAndElements, true);
        }
        public string[] AddMesh(FeMesh mesh, ICollection<string> reservedPartNames, HashSet<int> reservedPartIds,
                                bool forceRenameParts, bool renumberNodesAndElements, bool updateNodeIdElementIds)
        {
            int numOfNodes = mesh.Nodes.Count;
            int numOfElements = mesh.Elements.Count;
            HashSet<int> referencePointNodeIds = GetReferencePointNodeIds();
            int firstNodeId = _nodes.FindFreeIntervalOfKeys(numOfNodes, GetMaxNodeIdWithReferencePoints(),
                                                            referencePointNodeIds);
            int firstElementId = _elements.FindFreeIntervalOfKeys(numOfElements, _maxElementId);
            //
            if (!renumberNodesAndElements &&
                (_nodes.Keys.Intersect(mesh.Nodes.Keys).Count() > 0 || _elements.Keys.Intersect(mesh.Elements.Keys).Count() > 0 ||
                 referencePointNodeIds.Overlaps(mesh.Nodes.Keys)))
            {
                renumberNodesAndElements = true;
            }
            //
            int count;
            string entryName;
            // Renumber nodes
            if (renumberNodesAndElements) mesh.RenumberNodes(firstNodeId);
            _nodes.AddRange(mesh.Nodes);
            if (_maxNodeId < mesh.MaxNodeId) _maxNodeId = mesh.MaxNodeId;
            // Renumber elements
            if (renumberNodesAndElements) mesh.RenumberElements(firstElementId);
            _elements.AddRange(mesh.Elements);
            if (_maxElementId < mesh.MaxElementId) _maxElementId = mesh.MaxElementId;
            //
            if (updateNodeIdElementIds) UpdateNodeIdElementIds();
            // Add and rename nodeSets
            count = 1;
            foreach (var entry in mesh.NodeSets)
            {
                entryName = entry.Key;
                if (_nodeSets.ContainsKey(entryName))
                {
                    entryName += "_Im-";
                    while (_nodeSets.ContainsKey(entryName + count.ToString())) count++;
                    entryName += count.ToString();
                    entry.Value.Name = entryName;
                }
                _nodeSets.Add(entry.Value.Name, entry.Value);
            }
            // Add and rename elementSets
            count = 1;
            foreach (var entry in mesh.ElementSets)
            {
                entryName = entry.Key;
                if (_elementSets.ContainsKey(entryName))
                {
                    entryName += "_Im-";
                    while (_elementSets.ContainsKey(entryName + count.ToString())) count++;
                    entryName += count.ToString();
                    entry.Value.Name = entryName;
                }
                _elementSets.Add(entry.Value.Name, entry.Value);
            }
            // Add and rename surfaces
            count = 1;
            foreach (var entry in mesh.Surfaces)
            {
                entryName = entry.Key;
                if (_surfaces.ContainsKey(entryName))
                {
                    entryName += "_Im-";
                    while (_surfaces.ContainsKey(entryName + count.ToString())) count++;
                    entryName += count.ToString();
                    entry.Value.Name = entryName;
                }
                _surfaces.Add(entry.Value.Name, entry.Value);
            }
            // Renumber parts
            mesh.RenumberParts(reservedPartIds);
            // Add and rename parts
            List<string> addedPartNames = new List<string>();
            HashSet<string> allNames = new HashSet<string>(_parts.Keys);
            if (reservedPartNames != null) allNames.UnionWith(reservedPartNames);
            //
            BasePart newPart;
            foreach (var entry in mesh.Parts)
            {
                newPart = entry.Value.DeepCopy();
                // Set color after renumbering
                SetPartColorFromColorTable(newPart);
                //
                entryName = entry.Key;
                if (forceRenameParts || allNames.Contains(entryName))
                {
                    entryName = NamedClass.GetNameWithoutLastValue(entryName);
                    entryName = allNames.GetNextNumberedKey(entryName);
                }
                //
                newPart.Name = entryName;
                _parts.Add(entryName, newPart);
                addedPartNames.Add(entryName);
                allNames.Add(entryName);
                //
                newPart.MassProperties = entry.Value.MassProperties;
            }
            // Bounding box
            _boundingBox.IncludeBox(mesh.BoundingBox);
            //
            return addedPartNames.ToArray();
        }
        public string[] AddPartsFromMesh(FeMesh mesh, string[] partNames,
                                         ICollection<string> reservedPartNames, HashSet<int> reservedPartIds,
                                         bool forceRenameParts = true, bool renumberNodesAndElements = true)
        {
            FeMesh partialMesh = new FeMesh(mesh, partNames);
            return AddMesh(partialMesh, reservedPartNames, reservedPartIds, forceRenameParts, renumberNodesAndElements);
        }
       
        #endregion #################################################################################################################

        #region Update entities ####################################################################################################
        public void UpdateMeshEntities()
        {
            foreach (var entry in _nodeSets)
            {
                UpdateNodeSetCenterOfGravity(entry.Value);
            }
            //
            foreach(var entry in _surfaces)
            {
                UpdateSurfaceArea(entry.Value);
            }
            //
            foreach (var entry in _referencePoints)
            {
                UpdateReferencePoint(entry.Value);
            }
        }
        public void UpdateNodeSetCenterOfGravity(FeNodeSet nodeSet)
        {
            double[] coor;
            double[] centerOfGravity = new double[3];
            double[][] boundingBox = new double[3][];
            HashSet<int> inactiveNodeIds = GetInactiveNodeIds();
            //
            for (int i = 0; i < 3; i++) boundingBox[i] = new double[2];
            //
            boundingBox[0][0] = double.MaxValue;
            boundingBox[1][0] = double.MaxValue;
            boundingBox[2][0] = double.MaxValue;
            boundingBox[0][1] = -double.MaxValue;
            boundingBox[1][1] = -double.MaxValue;
            boundingBox[2][1] = -double.MaxValue;
            //
            if (nodeSet.Labels != null && nodeSet.Labels.Length > 0)
            {
                foreach (var nodeId in nodeSet.Labels)
                {
                    if (inactiveNodeIds.Count > 0 && inactiveNodeIds.Contains(nodeId)) continue;
                    //
                    coor = _nodes[nodeId].Coor;
                    //
                    for (int i = 0; i < 3; i++)
                    {
                        centerOfGravity[i] += coor[i];
                        //
                        if (coor[i] < boundingBox[i][0]) boundingBox[i][0] = coor[i];
                        if (coor[i] > boundingBox[i][1]) boundingBox[i][1] = coor[i];
                    }
                }
                centerOfGravity[0] /= nodeSet.Labels.Length;
                centerOfGravity[1] /= nodeSet.Labels.Length;
                centerOfGravity[2] /= nodeSet.Labels.Length;
            }
            //
            nodeSet.CenterOfGravity = centerOfGravity;
            nodeSet.BoundingBox = boundingBox;
        }
        public void UpdateSurfaceArea(FeSurface surface)
        {
            if (surface.Type == FeSurfaceType.Node)
            {
                surface.Area = 0;
            }
            else if (surface.Type == FeSurfaceType.Element)
            {
                double area;
                int[] nodeIds;
                FeSurfaceFaceTypes surfaceFaceTypes;
                Dictionary<FeFaceName, List<int>> elementSets;
                //
                if (surface.CreatedFrom == FeSurfaceCreatedFrom.Selection)
                {
                    GetNodeIdsElementSetsFromFaceIds(surface.FaceIds, out nodeIds, out elementSets,
                                                    out area, out surfaceFaceTypes);
                }
                else if (surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet)
                {
                    CreateSurfaceFacesFromNodeSet(surface, out nodeIds, out elementSets, out area,
                                                  out surfaceFaceTypes);
                }
                else throw new CaeException("The surface created from faces is not supported.");
                //
                surface.Area = area;
            }
            else throw new CaeException("The surface type is not supported.");
        }
        public void UpdateReferencePoint(FeReferencePoint referencePoint)
        {
            try
            {
                if (IsReferencePointCreatedFromSelection(referencePoint))
                {
                    double[] center = GetReferencePointCoorFromCreationIds(referencePoint);
                    if (center != null)
                    {
                        referencePoint.X.SetEquationFromValue(center[0], true);
                        referencePoint.Y.SetEquationFromValue(center[1], true);
                        referencePoint.Z.SetEquationFromValue(center[2], true);
                    }
                }
                else if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.BoundingBoxCenter ||
                         referencePoint.CreatedFrom == FeReferencePointCreatedFrom.CenterOfGravity)
                {
                    // Update reference point
                    FeNodeSet nodeSet;
                    string regionName = referencePoint.RegionName;
                    if (regionName != null)
                    {
                        if (referencePoint.RegionType == RegionTypeEnum.NodeSetName)
                        {
                            if (_nodeSets.TryGetValue(regionName, out nodeSet))
                            {
                                if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.BoundingBoxCenter)
                                    referencePoint.UpdateCoordinates(nodeSet.BoundingBox);
                                else if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.CenterOfGravity)
                                    referencePoint.UpdateCoordinates(nodeSet.CenterOfGravity);
                                else throw new NotSupportedException();
                            }
                        }
                        else if (referencePoint.RegionType == RegionTypeEnum.SurfaceName)
                        {
                            if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.BoundingBoxCenter)
                            {
                                nodeSet = GetSurfaceNodeSet(regionName);
                                if (nodeSet != null) referencePoint.UpdateCoordinates(nodeSet.BoundingBox);
                            }
                            else if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.CenterOfGravity)
                            {
                                double[] cg = GetSurfaceCG(regionName);
                                referencePoint.UpdateCoordinates(cg);
                            }
                            else throw new NotSupportedException();
                        }
                        else throw new NotSupportedException();
                    }
                }
            }
            catch (Exception ex)
            {
            }
        }
        private static bool IsReferencePointCreatedFromSelection(FeReferencePoint referencePoint)
        {
            return referencePoint.CreatedFrom == FeReferencePointCreatedFrom.OnPoint ||
                   referencePoint.CreatedFrom == FeReferencePointCreatedFrom.BetweenTwoPoints ||
                   referencePoint.CreatedFrom == FeReferencePointCreatedFrom.CircleCenter;
        }
        private double[] GetReferencePointCoorFromCreationIds(FeReferencePoint referencePoint)
        {
            int numberOfNodes;
            if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.OnPoint) numberOfNodes = 1;
            else if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.BetweenTwoPoints) numberOfNodes = 2;
            else if (referencePoint.CreatedFrom == FeReferencePointCreatedFrom.CircleCenter) numberOfNodes = 3;
            else return null;
            //
            if (referencePoint.CreationIds == null || referencePoint.CreationIds.Length != numberOfNodes) return null;
            //
            double[] coor = GetPointFromNodeIds(referencePoint.CreationIds);
            if (coor == null) return null;
            foreach (var value in coor)
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) return null;
            }
            return coor;
        }
        public void UpdateCoordinateSystem(CoordinateSystem coordinateSystem)
        {
            double[] coor;
            //
            coor = GetCSCoordinatesFromSelectionIds(coordinateSystem.CenterCreatedFrom, coordinateSystem.CenterCreationIds);
            if (coor != null)
            {
                coordinateSystem.X1.SetEquationFromValue(coor[0], true);
                coordinateSystem.Y1.SetEquationFromValue(coor[1], true);
                coordinateSystem.Z1.SetEquationFromValue(coor[2], true);
            }
            //
            coor = GetCSCoordinatesFromSelectionIds(coordinateSystem.PointXCreatedFrom, coordinateSystem.PointXCreationIds);
            if (coor != null)
            {
                coordinateSystem.X2.SetEquationFromValue(coor[0], true);
                coordinateSystem.Y2.SetEquationFromValue(coor[1], true);
                coordinateSystem.Z2.SetEquationFromValue(coor[2], true);
            }
            //
            coor = GetCSCoordinatesFromSelectionIds(coordinateSystem.PointXYCreatedFrom, coordinateSystem.PointXYCreationIds);
            if (coor != null)
            {
                coordinateSystem.X3.SetEquationFromValue(coor[0], true);
                coordinateSystem.Y3.SetEquationFromValue(coor[1], true);
                coordinateSystem.Z3.SetEquationFromValue(coor[2], true);
            }
        }
        private double[] GetCSCoordinatesFromSelectionIds(CsPointCreatedFromEnum createdFrom, int[] creationIds)
        {
            int numberOfNodes;
            if (createdFrom == CsPointCreatedFromEnum.OnPoint) numberOfNodes = 1;
            else if (createdFrom == CsPointCreatedFromEnum.BetweenTwoPoints) numberOfNodes = 2;
            else if (createdFrom == CsPointCreatedFromEnum.CircleCenter) numberOfNodes = 3;
            else return null;
            //
            if (creationIds == null || creationIds.Length != numberOfNodes) return null;
            //
            return GetPointFromNodeIds(creationIds);
        }
        public double[] GetPointFromNodeIds(int[] nodeIds)
        {
            // One node is the point itself, two nodes the point midway between them and three nodes the centre
            // of the circle they lie on
            if (nodeIds == null) return null;
            //
            if (nodeIds.Length == 1)
            {
                if (!_nodes.ContainsKey(nodeIds[0])) return null;
                return new Vec3D(_nodes[nodeIds[0]].Coor).Coor;
            }
            else if (nodeIds.Length == 2)
            {
                if (!_nodes.ContainsKey(nodeIds[0]) || !_nodes.ContainsKey(nodeIds[1])) return null;
                Vec3D v1 = new Vec3D(_nodes[nodeIds[0]].Coor);
                Vec3D v2 = new Vec3D(_nodes[nodeIds[1]].Coor);
                return ((v1 + v2) * 0.5).Coor;
            }
            else if (nodeIds.Length == 3)
            {
                if (!_nodes.ContainsKey(nodeIds[0]) || !_nodes.ContainsKey(nodeIds[1]) ||
                    !_nodes.ContainsKey(nodeIds[2])) return null;
                Vec3D v1 = new Vec3D(_nodes[nodeIds[0]].Coor);
                Vec3D v2 = new Vec3D(_nodes[nodeIds[1]].Coor);
                Vec3D v3 = new Vec3D(_nodes[nodeIds[2]].Coor);
                Vec3D v12 = v2 - v1;
                Vec3D v13 = v3 - v1;
                if (Vec3D.CrossProduct(v12, v13).Len <= 1E-6 * v12.Len * v13.Len) return null;
                Vec3D.GetCircle(v1, v2, v3, out double r, out Vec3D center, out Vec3D axis);
                return center.Coor;
            }
            else return null;
        }
        #endregion #################################################################################################################

        #region Remove entities ####################################################################################################
        public void RemoveDeletedPartsFromMeshSetupItems(bool keepGeometrySelections)
        {
            bool changed;
            int partId;
            BasePart part;
            List<int> remainingPartIds = new List<int>();
            //
            foreach (var entry in _meshSetupItems)
            {
                if (entry.Value is MeshingParameters || entry.Value is ShellMmg ||
                    entry.Value is ShellGmsh || entry.Value is ShellQuadWild ||
                    entry.Value is ThickenShellMesh || entry.Value is NetgenMesh ||
                    entry.Value is TetrahedralGmsh || entry.Value is TransfiniteMesh)
                {
                    if (!(keepGeometrySelections && entry.Value.CreationData.IsGeometryBased()))
                    {
                        changed = false;
                        remainingPartIds.Clear();
                        foreach (var creationId in entry.Value.CreationIds)
                        {
                            part = GetPartFromId(creationId);
                            if (part != null) remainingPartIds.Add(creationId);
                            else changed = true;
                        }
                        //
                        if (changed)
                        {
                            entry.Value.CreationIds = remainingPartIds.ToArray();
                            entry.Value.CreationData.Nodes.Clear();
                            entry.Value.CreationData.Add(new SelectionNodeIds(vtkSelectOperation.None, false,
                                                                              entry.Value.CreationIds));
                            if (entry.Value.CreationIds.Length == 0)
                                entry.Value.Valid = false;  // mark it as invalid to highlight it for the user
                        }
                    }
                }
                else if (entry.Value is LocalMeshSize || entry.Value is SweepMesh)
                {
                    if (!(keepGeometrySelections && entry.Value.CreationData.IsGeometryBased()))
                    {
                        foreach (var geometryId in entry.Value.CreationIds)
                        {
                            partId = GetPartIdFromGeometryId(geometryId);
                            part = GetPartFromId(partId);
                            if (part == null)
                            {
                                entry.Value.CreationIds = new int[0];
                                entry.Value.CreationData.Nodes.Clear();
                                if (entry.Value.CreationIds.Length == 0)
                                    entry.Value.Valid = false;      // mark it as invalid to highlight it for the user
                            }
                        }
                    }
                }
                else throw new NotSupportedException("MeshSetupItemTypeException");
            }
        }
        public HashSet<int> RemoveUnreferencedNodesOld(HashSet<int> possiblyUnrefNodeIds, bool removeEmptyNodeSets,
                                                    bool removeForRemeshing)
        {
            UpdateNodeIdElementIds();
            // Get unreferenced nodes
            HashSet<int> unreferenced = new HashSet<int>();
            foreach (var nodeId in possiblyUnrefNodeIds)
            {
                if (!_nodeIdElementIds.ContainsKey(nodeId)) unreferenced.Add(nodeId);
            }
            if (unreferenced.Count > 0)
            {
                // Remove unreferenced nodes
                foreach (var key in unreferenced) _nodes.Remove(key);
                // Remove unreferenced nodes from node sets
                List<int> newNodeSetLabels = new List<int>();
                List<string> emptyNodeSets = new List<string>();
                List<string> changedNodeSets = new List<string>();
                foreach (var entry in _nodeSets)
                {
                    newNodeSetLabels.Clear();
                    foreach (var id in entry.Value.Labels)
                    {
                        if (!unreferenced.Contains(id)) newNodeSetLabels.Add(id);
                    }
                    if (newNodeSetLabels.Count != entry.Value.Labels.Length)
                    {
                        entry.Value.Labels = newNodeSetLabels.ToArray();
                        changedNodeSets.Add(entry.Key);
                    }
                    if (entry.Value.Labels.Length == 0) emptyNodeSets.Add(entry.Key);
                }
                // Changed node sets
                bool geometryBased;
                FeNodeSet nodeSet;
                foreach (string name in changedNodeSets)
                {
                    nodeSet = _nodeSets[name];
                    // Do not change the geometry based node set if remeshing is done
                    geometryBased = nodeSet.CreationData != null && nodeSet.CreationData.IsGeometryBased();
                    //
                    if (!(removeForRemeshing && geometryBased))
                    {
                        UpdateNodeSetCenterOfGravity(nodeSet);
                        nodeSet.CreationData = new Selection();
                        nodeSet.CreationData.SelectItem = vtkSelectItem.Node;
                        //
                        if (nodeSet.Labels.Length > 0)
                            nodeSet.CreationData.Add(new SelectionNodeIds(vtkSelectOperation.None, false, nodeSet.Labels));
                        if (nodeSet.Labels.Length == 0)
                            nodeSet.Valid = false;  // mark it as invalid to highlight it for the user
                    }
                }
                // Remove empty node sets
                if (removeEmptyNodeSets)
                {
                    foreach (var name in emptyNodeSets) _nodeSets.Remove(name);
                }
                // Remove unreferenced nodes from parts
                foreach (var entry in _parts)
                {
                    newNodeSetLabels.Clear();
                    foreach (var id in entry.Value.NodeLabels)
                    {
                        if (!unreferenced.Contains(id)) newNodeSetLabels.Add(id);
                    }
                    if (newNodeSetLabels.Count != entry.Value.NodeLabels.Length)
                    {
                        entry.Value.NodeLabels = newNodeSetLabels.ToArray();
                    }
                }
            }
            //
            foreach (var entry in _referencePoints)
            {
                UpdateReferencePoint(entry.Value);
            }
            //
            UpdateMaxNodeAndElementIds();
            //
            return unreferenced;
        }
        public HashSet<int> RemoveUnreferencedNodes(HashSet<int> possiblyUnrefNodeIds, bool removeEmptyNodeSets,
                                                     bool removeForRemeshing, HashSet<int> removedPartIds = null)
        {
            UpdateNodeIdElementIds();
            // Get unreferenced nodes
            HashSet<int> unreferenced = new HashSet<int>();
            foreach (var nodeId in possiblyUnrefNodeIds)
            {
                if (!_nodeIdElementIds.ContainsKey(nodeId)) unreferenced.Add(nodeId);
            }
            if (unreferenced.Count > 0)
            {
                // Remove unreferenced nodes
                foreach (var key in unreferenced) _nodes.Remove(key);
                // Remove unreferenced nodes from node sets
                List<int> newNodeSetLabels = new List<int>();
                List<string> emptyNodeSets = new List<string>();
                List<string> changedNodeSets = new List<string>();
                foreach (var entry in _nodeSets)
                {
                    newNodeSetLabels.Clear();
                    foreach (var id in entry.Value.Labels)
                    {
                        if (!unreferenced.Contains(id)) newNodeSetLabels.Add(id);
                    }
                    if (newNodeSetLabels.Count != entry.Value.Labels.Length)
                    {
                        entry.Value.Labels = newNodeSetLabels.ToArray();
                        changedNodeSets.Add(entry.Key);
                    }
                    if (entry.Value.Labels.Length == 0) emptyNodeSets.Add(entry.Key);
                }
                // Changed node sets
                FeNodeSet nodeSet;
                foreach (string name in changedNodeSets)
                {
                    nodeSet = _nodeSets[name];
                    // Do not change the node set selection if remeshing is done
                    if (nodeSet.CreationData != null)
                    {
                        if (!removeForRemeshing && removedPartIds != null)
                        {
                            nodeSet.CreationData = RemoveSelectionNodesByPartIds(nodeSet.CreationData, removedPartIds);
                        }
                    }
                    if (nodeSet.Labels.Length == 0) nodeSet.Valid = false;  // mark it as invalid
                }
                // Remove empty node sets
                if (removeEmptyNodeSets)
                {
                    foreach (var name in emptyNodeSets) _nodeSets.Remove(name);
                }
                // Remove unreferenced nodes from parts
                foreach (var entry in _parts)
                {
                    newNodeSetLabels = entry.Value.NodeLabels.Except(unreferenced).ToList();
                    if (newNodeSetLabels.Count != entry.Value.NodeLabels.Length)
                    {
                        entry.Value.NodeLabels = newNodeSetLabels.ToArray();
                    }
                }
            }
            //
            foreach (var entry in _referencePoints)
            {
                UpdateReferencePoint(entry.Value);
            }
            //
            UpdateMaxNodeAndElementIds();
            //
            return unreferenced;
        }
        public string[] RemoveElementsFromElementSets(HashSet<int> removedElementIds, bool removeEmptyElementSets,
                                                      bool removeForRemeshing, HashSet<int> removedPartIds = null)
        {
            IEnumerable<int> newElementSetLabels;
            List<string> emptyElementSets = new List<string>();
            List<string> changedElementSets = new List<string>();
            //
            FeElementSet elementSet;
            //
            foreach (var entry in _elementSets)
            {
                elementSet = entry.Value;
                //
                if (elementSet.CreatedFromParts)    // by selection of parts
                    newElementSetLabels = elementSet.Labels.Except(removedPartIds);
                else
                    newElementSetLabels = elementSet.Labels.Except(removedElementIds);
                //
                if (newElementSetLabels.Count() != elementSet.Labels.Length)
                {
                    elementSet.Labels = newElementSetLabels.ToArray();
                    // Do not change the element set selection if remeshing is done
                    if (elementSet.CreationData != null)
                    {
                        if (!removeForRemeshing && removedPartIds != null)
                        {
                            elementSet.CreationData = RemoveSelectionNodesByPartIds(elementSet.CreationData, removedPartIds);
                        }
                    }
                    if (elementSet.Labels.Length == 0) elementSet.Valid = false;  // mark it as invalid
                    //
                    changedElementSets.Add(elementSet.Name);
                }
                //
                if (elementSet.Labels.Length == 0) emptyElementSets.Add(elementSet.Name);
            }
            // Remove empty element sets
            if (removeEmptyElementSets)
            {
                foreach (var name in emptyElementSets) _elementSets.Remove(name);
            }
            //
            return changedElementSets.ToArray();
        }
        public string[] RemoveElementsFromSurfaceFaces(HashSet<int> removedElementIds, bool removeEmptySurfaces,
                                                       bool removeForRemeshing, HashSet<int> removedPartIds = null)
        {
            int elementId;
            List<int> newSurfaceFaceIds = new List<int>();
            List<string> changedSurfaces = new List<string>();
            List<string> emptySurfaces = new List<string>();
            foreach (var entry in _surfaces)
            {
                newSurfaceFaceIds.Clear();
                //
                if (entry.Value.FaceIds != null)
                {
                    foreach (var faceId in entry.Value.FaceIds)
                    {
                        GetElementIdVtkCellIdFromFaceId(faceId, out elementId, out _);
                        if (!removedElementIds.Contains(elementId)) newSurfaceFaceIds.Add(faceId);
                    }
                    if (entry.Value.FaceIds.Length != newSurfaceFaceIds.Count)
                    {
                        entry.Value.FaceIds = newSurfaceFaceIds.ToArray();
                        changedSurfaces.Add(entry.Key);
                    }
                    if (entry.Value.FaceIds.Length == 0) emptySurfaces.Add(entry.Key);
                }
            }
            // Changed surfaces
            FeSurface surface;
            foreach (string name in changedSurfaces)
            {
                surface = _surfaces[name];
                // Do not change the node set selection if remeshing is done
                if (surface.CreationData != null)
                {
                    if (!removeForRemeshing && removedPartIds != null)
                    {
                        surface.CreationData = RemoveSelectionNodesByPartIds(surface.CreationData, removedPartIds);
                    }
                }
                // Remove empty element sets
                foreach (var entry in surface.ElementFaces.ToList())  // use list to prevent modified collection exception
                {
                    if (_elementSets[entry.Value].Labels.Length == 0)
                    {
                        surface.ElementFaces.Remove(entry.Key);
                        _elementSets.Remove(entry.Value);
                    }
                }
                if (surface.FaceIds.Length == 0) surface.Valid = false;  // mark it as invalid
            }
            // Remove empty surfaces
            if (removeEmptySurfaces)
            {
                string[] nodeSets;
                string[] elementSets;
                RemoveSurfaces(emptySurfaces.ToArray(), out nodeSets, out elementSets);
            }
            //
            return changedSurfaces.ToArray();
        }
        //
        public int[] RemoveParts(string[] partNames, out string[] removedPartNames, bool removeForRemeshing)
        {
            HashSet<int> possiblyUnrefNodeIds = new HashSet<int>();
            HashSet<int> removedElementIds = new HashSet<int>();
            HashSet<int> removedPartIds = new HashSet<int>();
            List<string> removedPartNamesList = new List<string>();     // Use a list to keep the sorting of the input partNames
            //
            int partCount = 0;
            foreach (var name in partNames)
            {
                if (!_parts.ContainsKey(name)) removedPartIds.Add(-1);
                else
                {
                    removedPartIds.Add(_parts[name].PartId);
                    // Remove elements
                    removedElementIds.UnionWith(_parts[name].Labels);
                    //
                    foreach (int elementId in _parts[name].Labels)
                    {
                        possiblyUnrefNodeIds.UnionWith(_elements[elementId].NodeIds);
                        _elements.Remove(elementId);
                    }
                    // Remove parts
                    _parts.Remove(name);
                    removedPartNamesList.Add(name);
                }
                partCount++;
            }
            removedPartNames = removedPartNamesList.ToArray();
            // Remove parts from mesh setup items
            RemoveDeletedPartsFromMeshSetupItems(removeForRemeshing);
            // Remove unreferenced nodes and keep empty node sets
            RemoveUnreferencedNodes(possiblyUnrefNodeIds, false, removeForRemeshing, removedPartIds);
            // Remove elements from element sets and find empty element sets but do not remove them
            RemoveElementsFromElementSets(removedElementIds, false, removeForRemeshing, removedPartIds);
            // Find changed surfaces
            RemoveElementsFromSurfaceFaces(removedElementIds, false, removeForRemeshing, removedPartIds);
            // Bounding box - the parts that are left are where they were
            ComputeBoundingBoxFromParts();
            //
            return removedPartIds.ToArray();
        }
        public FeSurface[] RemoveSurfaces(string[] surfaceNames, out string[] removedNodeSets, out string[] removedElementSets)
        {
            HashSet<string> removedElementSetsHashSet = new HashSet<string>();
            HashSet<string> removedNodeSetsHashSet = new HashSet<string>();
            FeSurface surface;
            List<FeSurface> removedSurfaces = new List<FeSurface>();
            //
            foreach (var name in surfaceNames)
            {
                // Remove old element sets
                if (Surfaces.TryGetValue(name, out surface))
                {
                    if (surface.ElementFaces != null)
                    {
                        foreach (var entry in surface.ElementFaces)
                        {
                            if (_elementSets.ContainsKey(entry.Value))
                            {
                                _elementSets.Remove(entry.Value);
                                removedElementSetsHashSet.Add(entry.Value);
                            }
                        }
                    }
                    //
                    if (!(surface.Type == FeSurfaceType.Node && surface.CreatedFrom == FeSurfaceCreatedFrom.NodeSet))
                    {
                        // Null is in the case when no elements were found to form a surface
                        if (surface.NodeSetName != null)
                        {
                            removedNodeSetsHashSet.Add(surface.NodeSetName);
                            _nodeSets.Remove(surface.NodeSetName);
                        }
                    }
                    // Remove surface
                    Surfaces.Remove(name);
                    removedSurfaces.Add(surface);
                }
            }
            removedNodeSets = removedNodeSetsHashSet.ToArray();
            removedElementSets = removedElementSetsHashSet.ToArray();
            //
            return removedSurfaces.ToArray();
        }
        public void RemoveElementsByType<T>()
        {
            HashSet<int> removedElementIds = new HashSet<int>();
            HashSet<int> possiblyUnrefNodeIds = new HashSet<int>();
            foreach (var entry in _elements)
            {
                if (entry.Value is T)
                {
                    // Get removed element ids
                    foreach (int nodeId in entry.Value.NodeIds) possiblyUnrefNodeIds.Add(nodeId);
                    removedElementIds.Add(entry.Key);
                }
            }
            //
            if (removedElementIds.Count > 0)
                RemoveElementsByIds(removedElementIds, possiblyUnrefNodeIds, true, true, false);
        }
        // Orphan elements belong to no part. They keep their default PartId of -1, are never drawn, can
        // not be selected in the GUI and are not written to the solver deck, but they stay in the model
        // and are counted as missing a section assignment on every analysis run.
        public int[] GetOrphanElementIds()
        {
            HashSet<int> partElementIds = new HashSet<int>();
            foreach (var entry in _parts) partElementIds.UnionWith(entry.Value.Labels);
            //
            List<int> orphanElementIds = new List<int>();
            foreach (var elementId in _elements.Keys)
            {
                if (!partElementIds.Contains(elementId)) orphanElementIds.Add(elementId);
            }
            //
            return orphanElementIds.ToArray();
        }
        public int[] RemoveOrphanElements(out HashSet<int> removedNodeIds)
        {
            removedNodeIds = new HashSet<int>();
            //
            int[] orphanElementIds = GetOrphanElementIds();
            if (orphanElementIds.Length == 0) return orphanElementIds;
            //
            HashSet<int> possiblyUnrefNodeIds = new HashSet<int>();
            foreach (var elementId in orphanElementIds) possiblyUnrefNodeIds.UnionWith(_elements[elementId].NodeIds);
            //
            removedNodeIds = RemoveElementsByIds(new HashSet<int>(orphanElementIds), possiblyUnrefNodeIds, true, false, false);
            //
            return orphanElementIds;
        }
        public HashSet<int> RemoveElementsByIds(HashSet<int> elementIds, HashSet<int> possiblyUnrefNodeIds,
                                                bool removeEmptyParts,
                                                bool removeEmptyNodeSets,
                                                bool removeForRemeshing)
        {
            // Remove elements
            foreach (var elementId in elementIds) _elements.Remove(elementId);
            // Remove elements from element sets
            List<int> newLabels = new List<int>();
            List<string> emptyElementSets = new List<string>();
            foreach (var entry in _elementSets)
            {
                newLabels.Clear();
                foreach (var id in entry.Value.Labels)
                {
                    if (!elementIds.Contains(id)) newLabels.Add(id);
                }
                if (newLabels.Count == 0) emptyElementSets.Add(entry.Key);
                else entry.Value.Labels = newLabels.ToArray();
            }
            //
            foreach (var key in emptyElementSets) _elementSets.Remove(key);
            //
            List<string> emptyParts = new List<string>();
            // Remove elements from Parts
            foreach (var entry in _parts)
            {
                newLabels.Clear();
                foreach (var id in entry.Value.Labels)
                {
                    if (!elementIds.Contains(id)) newLabels.Add(id);
                }
                entry.Value.Labels = newLabels.ToArray();
                //
                if (newLabels.Count == 0) emptyParts.Add(entry.Key);
                else entry.Value.Labels = newLabels.ToArray();
            }
            //
            if (removeEmptyParts) foreach (var key in emptyParts) _parts.Remove(key);
            //
            HashSet<int> unreferenced = RemoveUnreferencedNodes(possiblyUnrefNodeIds, removeEmptyNodeSets, removeForRemeshing);
            //
            ComputeBoundingBox();
            //
            return unreferenced;
        }
        public void RemoveElementsUpdatingVisualization(IEnumerable<int> elementIds)
        {
            string elementSetName = GetReservedElementSetNames().GetNextNumberedKey("Elements_to_delete");
            FeElementSet elementSet = new FeElementSet(elementSetName, elementIds.ToArray());
            AddElementSet(elementSet);
            CreatePartsFromElementSets(new string[] { elementSetName }, out _, out BasePart[] newParts);
            string[] newPartNames = new string[newParts.Length];
            for (int i = 0; i < newParts.Length; i++) newPartNames[i] = newParts[i].Name;
            RemoveParts(newPartNames, out _, false);
        }
        //
        private Selection RemoveSelectionNodesByPartIds(Selection selection, HashSet<int> removedPartIds)
        {
            bool removed = false;
            List<SelectionNode> singlePartSelections = new List<SelectionNode>();
            Selection splitSelection = SplitSelectionToSingleParts(selection);
            //
            if (removedPartIds != null)
            {
                foreach (var node in splitSelection.Nodes)
                {
                    if (node.PartIds != null && node.PartIds.Length == 1 && removedPartIds.Contains(node.PartIds[0]))
                        removed = true;
                    else singlePartSelections.Add(node);
                }
            }
            //
            if (removed) splitSelection.Nodes = singlePartSelections;
            return splitSelection;
        }
        private Selection SplitSelectionToSingleParts(Selection selection)
        {
            bool mustSplit = false;
            foreach (var node in selection.Nodes)
            {
                if (node is SelectionNodeIds) mustSplit = true;
            }
            //
            bool wasSplit = false;
            List<SelectionNode> singlePartSelections = new List<SelectionNode>();
            if (mustSplit)
            {
                foreach (var node in selection.Nodes)
                {
                    if (node is SelectionNodeIds sni && (sni.PartIds == null || sni.PartIds.Length != 1))
                    {
                        singlePartSelections.AddRange(SplitSelectionToSingleParts(sni, selection.SelectItem));
                        wasSplit = true;
                    }
                    else singlePartSelections.Add(node);
                }
            }
            //
            Selection splitSelection = selection.DeepCopy(true, false);
            if (wasSplit) splitSelection.Nodes = singlePartSelections;
            return splitSelection;
        }
        private List<SelectionNode> SplitSelectionToSingleParts(SelectionNodeIds selectionNode, vtkSelectItem selectItem)
        {
            BasePart part;
            SelectionNodeIds singlePartSelection = null;
            List<SelectionNode> singlePartSelections = new List<SelectionNode>();
            //
            string[] partNames = GetVisibleAndActivePartNames();
            //
            if (selectionNode.SelectAll)
            {
                foreach (var partName in partNames)
                {
                    part = _parts[partName];
                    singlePartSelection = selectionNode.DeepClone();
                    singlePartSelection.SelectAll = false;
                    singlePartSelection.SetPartId(part.PartId);
                    //
                    if (selectItem == vtkSelectItem.Node)
                    {
                        singlePartSelection.ItemIds = part.NodeLabels.ToArray();
                        
                    }
                    else if (selectItem == vtkSelectItem.Element)
                    {
                        singlePartSelection.ItemIds = part.Labels.ToArray();
                    }
                    else if (selectItem == vtkSelectItem.Surface)
                    {
                        singlePartSelection.ItemIds = GetVisualizationFaceIds(partName, FrontBackBothFaceSideEnum.Front);
                    }
                    else if (selectItem == vtkSelectItem.Part)
                    {
                        singlePartSelection.ItemIds = new int[] { part.PartId };
                    }
                    else throw new NotSupportedException();
                    //
                    singlePartSelections.Add(singlePartSelection);
                }
            }
            else
            {
                if (selectItem == vtkSelectItem.Node || selectItem == vtkSelectItem.Element ||
                    selectItem == vtkSelectItem.Surface || selectItem == vtkSelectItem.Part)
                {
                    int partId;
                    HashSet<int> itemIds;
                    Dictionary<int, HashSet<int>> partIdItemIds = new Dictionary<int, HashSet<int>>();
                    //
                    if (selectionNode.IsGeometryBased)
                    {
                        foreach (var geometryId in selectionNode.ItemIds)
                        {
                            partId = GetPartIdFromGeometryId(geometryId);
                            if (partIdItemIds.TryGetValue(partId, out itemIds)) itemIds.Add(geometryId);
                            else partIdItemIds.Add(partId, new HashSet<int>() { geometryId });
                        }
                    }
                    else
                    {
                        HashSet<int> partItemIds;
                        HashSet<int> allItemIds = new HashSet<int>(selectionNode.ItemIds);
                        //
                        foreach (var entry in _parts)
                        {
                            if (selectItem == vtkSelectItem.Node)
                            {
                                partItemIds = new HashSet<int>(allItemIds.Intersect(entry.Value.NodeLabels));
                            }
                            else if (selectItem == vtkSelectItem.Element)
                            {
                                partItemIds = new HashSet<int>(allItemIds.Intersect(entry.Value.Labels));
                            }
                            else if (selectItem == vtkSelectItem.Surface)
                            {
                                partItemIds = new HashSet<int>(GetVisualizationFaceIds(entry.Key, FrontBackBothFaceSideEnum.Front));
                                partItemIds = new HashSet<int>(allItemIds.Intersect(partItemIds));
                            }
                            else if (selectItem == vtkSelectItem.Part)
                            {
                                partItemIds = new HashSet<int>(entry.Value.PartId);
                                partItemIds = new HashSet<int>(allItemIds.Intersect(partItemIds));
                            }
                            else throw new NotSupportedException();
                            //
                            if (partItemIds.Count > 0)
                            {
                                partId = entry.Value.PartId;
                                if (partIdItemIds.TryGetValue(partId, out itemIds)) itemIds.UnionWith(partItemIds);
                                else partIdItemIds.Add(partId, partItemIds);
                            }
                        }
                    }
                    //
                    foreach (var entry in partIdItemIds)
                    {
                        singlePartSelection = selectionNode.DeepClone();
                        singlePartSelection.SetPartId(entry.Key);
                        singlePartSelection.ItemIds = entry.Value.ToArray();
                        //
                        singlePartSelections.Add(singlePartSelection);
                    }
                }
                else if (selectItem == vtkSelectItem.Geometry ||
                         selectItem == vtkSelectItem.GeometryEdge ||
                         selectItem == vtkSelectItem.GeometrySurface)
                {
                    //if (selectionNode.IsGeometryBased)
                    //{
                    //    // Change geometry ids to node, cell ids
                    //    //ids = DisplayedMesh.GetIdsFromGeometryIds(selectionNode.ItemIds, _selection.SelectItem);
                    //}
                    //else
                    throw new NotSupportedException();
                }
                else throw new NotSupportedException();
            }
            return singlePartSelections;
        }
        //
        #endregion #################################################################################################################


        // Nodes 
        public double[][] GetAllNodeCoor()
        {
            double[][] coor = new double[_nodes.Count][];
            int count = 0;
            foreach (int key in _nodes.Keys)
            {
                coor[count++] = _nodes[key].Coor;
            }
            return coor;
        }
        public string[] GetNodeSetNames()
        {
            return _nodeSets.Keys.ToArray();
        }
        public double[][] GetNodeSetCoor(int[] nodeIds)
        {
            List<double[]> coor = new List<double[]>();
            for (int i = 0; i < nodeIds.Length; i++) coor.Add(_nodes[nodeIds[i]].Coor);
            return coor.ToArray();
        }
        public float[] GetNodeSetFlatCoor(int[] nodeIds)
        {
            FeNode node;
            float[] coor = new float[3 * nodeIds.Length];
            int count = 0;
            for (int i = 0; i < nodeIds.Length; i++)
            {
                node = _nodes[nodeIds[i]];
                coor[count++] = (float)node.X;
                coor[count++] = (float)node.Y;
                coor[count++] = (float)node.Z;
            }
            return coor;
        }
        public double[][] GetNodeSetCoor(int[] nodeIds, bool onlyVisible)
        {
            int nodeId;
            FeNode node;
            List<double[]> coor = new List<double[]>();
            //
            if (onlyVisible)
            {
                HashSet<int> visibleNodes = GetVisibleNodeIdsSet();
                //
                for (int i = 0; i < nodeIds.Length; i++)
                {
                    nodeId = nodeIds[i];
                    if (visibleNodes.Contains(nodeId) && _nodes.TryGetValue(nodeId, out node)) coor.Add(node.Coor);
                }
                //
                return coor.ToArray();
            }
            else return GetNodeSetCoor(nodeIds);
        }
        public bool[] GetNodeVisibilities(int[] nodeIds)
        {
            bool[] visible = new bool[nodeIds.Length];
            //
            HashSet<int> visibleIds = GetVisibleNodeIdsSet();
            for (int i = 0; i < nodeIds.Length; i++) visible[i] = visibleIds.Contains(nodeIds[i]);
            //
            return visible;
        }
        public int[] GetVisibleNodeIds()
        {
            return GetVisibleNodeIdsSet().ToArray();
        }
        public int[] GetActiveNodeIds()
        {
            return GetVisibilityCache().GetActiveNodeIds().ToArray();
        }
        public int[] GetActiveElementIds()
        {
            return GetVisibilityCache().GetActiveElementIds().ToArray();
        }
        private HashSet<int> GetVisibleNodeIdsSet()
        {
            return GetVisibilityCache().GetVisibleNodeIds();
        }
        private HashSet<int> GetVisibleElementIdsSet()
        {
            return GetVisibilityCache().GetVisibleElementIds();
        }
        private MeshVisibilityCache GetVisibilityCache()
        {
            if (_visibilityCache == null || !_visibilityCache.IsValidFor(_parts))
                _visibilityCache = new MeshVisibilityCache(_parts);
            return _visibilityCache;
        }
        public void UpdateNodalCoordinatesFromMesh(FeMesh mesh)
        {
            FeNode node;
            foreach (var key in _nodes.Keys.ToArray())  // to copy
            {
                if (mesh.Nodes.TryGetValue(key, out node))
                {
                    _nodes[key] = node;
                }
            }
            //
            ComputeVolumeArea();
        }
        public void UpdateNodalCoordinatesFromDeformations(Dictionary<int, double[]> deformations, bool subtract = false)
        {
            if (deformations == null || deformations.Count == 0) return;
            //
            FeNode node;
            foreach (var entry in deformations)
            {
                if (_nodes.TryGetValue(entry.Key, out node))
                {
                    if (subtract)
                    {
                        node.X -= entry.Value[0];
                        node.Y -= entry.Value[1];
                        node.Z -= entry.Value[2];
                    }
                    else
                    {
                        node.X += entry.Value[0];
                        node.Y += entry.Value[1];
                        node.Z += entry.Value[2];
                    }
                    _nodes[entry.Key] = node;
                }
            }
            //
            ComputeVolumeArea();
        }
        public int[] GetNodeIdsFromElementSet(FeElementSet elementSet)
        {
            return GetNodeIdsFromElementIds(elementSet.Labels);
        }
        public int[] GetNodeIdsFromElementIds(IEnumerable<int> elementIds)
        {
            HashSet<int> nodeIds = new HashSet<int>();
            foreach (var elementId in elementIds) nodeIds.UnionWith(_elements[elementId].NodeIds);
            return nodeIds.ToArray();
        }
        public int[] GetNodeIdsFromParts(string[] partNames)
        {
            HashSet<int> nodeIds = new HashSet<int>();
            foreach (var partName in partNames) nodeIds.UnionWith(_parts[partName].NodeLabels);
            return nodeIds.ToArray();
        }
        public int[] GetNodeIdsFromFaceIds(int[] faceIds)
        {
            int elementId;
            HashSet<int> nodeIds = new HashSet<int>();
            for (int i = 0; i < faceIds.Length; i++)
            {
                GetElementIdVtkCellIdFromFaceId(faceIds[i], out elementId, out _);
                nodeIds.UnionWith(_elements[elementId].NodeIds);
            }
            return nodeIds.ToArray();
        }

        public HashSet<int> GetInactiveNodeIds()
        {
            int inactiveParts = 0;
            HashSet<int> inactiveNodes = new HashSet<int>();
            foreach (var entry in _parts)
            {
                if (!entry.Value.Active) inactiveParts++;
            }
            if (inactiveParts > 0)
            {
                HashSet<int> activeNodeIds = new HashSet<int>();
                foreach (var entry in _parts)
                {
                    if (entry.Value.Active) activeNodeIds.UnionWith(entry.Value.NodeLabels);
                }
                inactiveNodes = _nodes.Keys.ToHashSet().Except(activeNodeIds).ToHashSet();
            }
            return inactiveNodes;
        }
        //
        public int MergeCoincidentNodes(string nodeSetName, MergeCoincidentNodes mergeCoincidentNodes)
        {
            Dictionary<int, int> oldIdNewId = GetCoincidentNodeMap(nodeSetName, mergeCoincidentNodes);
            // Build merged nodes groups - 
            bool groupFound;
            List<HashSet<int>> coincidentGroups = new List<HashSet<int>>();
            foreach (var idEntry in oldIdNewId)
            {
                groupFound = false;
                foreach (var group in coincidentGroups)
                {
                    if (group.Contains(idEntry.Value))
                    {
                        group.Add(idEntry.Key);
                        groupFound = true;
                        break;
                    }
                }
                if (!groupFound)
                {
                    coincidentGroups.Add(new HashSet<int>() { idEntry.Key, idEntry.Value });
                }
            }
            //
            oldIdNewId.Clear();
            int[] sortedGroup;
            foreach (var group in coincidentGroups)
            {
                sortedGroup = group.ToArray();
                Array.Sort(sortedGroup);
                //
                if (mergeCoincidentNodes.NodesToKeep == NodesToKeepEnum.SmallerID) { }
                else if (mergeCoincidentNodes.NodesToKeep == NodesToKeepEnum.LargerID) Array.Reverse(sortedGroup);
                else throw new NotSupportedException();
                //
                for (int i = 1; i < sortedGroup.Length; i++) oldIdNewId.Add(sortedGroup[i], sortedGroup[0]);
            }
            RenumberNodeReferences(oldIdNewId);
            //
            RemoveUnreferencedNodes(oldIdNewId.Keys.ToHashSet(), false, false);
            //
            HashSet<int> partIds = new HashSet<int>();
            HashSet<int> newNodeIds = new HashSet<int>(oldIdNewId.Values);
            foreach (var nodeId in newNodeIds)
            {
                foreach (var elementId in _nodeIdElementIds[nodeId])
                {
                    partIds.Add(_elements[elementId].PartId);
                }
            }
            BasePart part;
            foreach (var partId in partIds)
            {
                part = GetPartFromId(partId);
                //
                HashSet<int> vertices = new HashSet<int>();
                vertices.UnionWith(part.Visualization.VertexNodeIds);
                //
                List<FeElement1D> edgeElements = new List<FeElement1D>();
                edgeElements.AddRange(GetLineElementsFromEdges(part));
                //
                ExtractPartVisualization(part, isCADPart: false, Globals.EdgeAngle);
                //
                ConvertLineFeElementsToEdges(edgeElements, new string[] { part.Name }, vertices);
                //
                ComputeVolumeArea(part);
            }
            return oldIdNewId.Count;
        }
        public Dictionary<int, int> GetCoincidentNodeMap(string nodeSetName, MergeCoincidentNodes mergeCoincidentNodes)
        {
            FeNode node1;
            FeNode node2;
            double t = mergeCoincidentNodes.Tolerance;
            FeNodeSet nodeSet = _nodeSets[nodeSetName];
            // Sort the nodes by x
            int count = 0;
            FeNode[] sortedNodes = new FeNode[nodeSet.Labels.Length];
            foreach (var nodeId in nodeSet.Labels) sortedNodes[count++] = _nodes[nodeId];
            IComparer<FeNode> comparerByX = new CompareFeNodeByX();
            Array.Sort(sortedNodes, comparerByX);
            // Create a map of node ids to be merged to another node id
            Dictionary<int, int> oldIdNewId = new Dictionary<int, int>();
            for (int i = 0; i < sortedNodes.Length - 1; i++)
            {
                node1 = sortedNodes[i];
                if (oldIdNewId.ContainsKey(node1.Id)) continue;     // this node was merged and does not exist anymore
                //
                for (int j = i + 1; j < sortedNodes.Length; j++)
                {
                    node2 = sortedNodes[j];
                    if (oldIdNewId.ContainsKey(node2.Id)) continue; // this node was merged and does not exist anymore
                    //
                    if (Math.Abs(node1.X - node2.X) < t)
                    {
                        if (Math.Abs(node1.Y - node2.Y) < t)
                        {
                            if (Math.Abs(node1.Z - node2.Z) < t)
                            {
                                oldIdNewId.Add(node2.Id, node1.Id);
                            }
                        }
                    }
                    else
                    {
                        break;
                    }
                }
            }
            //
            return oldIdNewId;
        }
        public double GetMinElementEdgeLength()
        {
            double minLength = double.MaxValue;
            foreach (var entry in _parts)
            {
                VisualizationData vis = entry.Value.Visualization;
                if (vis == null || vis.EdgeCells == null) continue;
                foreach (int[] edgeCell in vis.EdgeCells)
                {
                    double len;
                    if (edgeCell.Length == 2)
                        len = GeometryTools.BeamLength(_nodes[edgeCell[0]], _nodes[edgeCell[1]]);
                    else if (edgeCell.Length == 3)
                        len = GeometryTools.BeamLength(_nodes[edgeCell[0]], _nodes[edgeCell[1]], _nodes[edgeCell[2]]);
                    else continue;
                    if (len < minLength) minLength = len;
                }
            }
            return minLength;
        }

        // Elements
        public string[] GetElementSetNames()
        {
            return _elementSets.Keys.ToArray();
        }
        public HashSet<string> GetReservedElementSetNames()
        {
            HashSet<string> reservedElementSetNames = new HashSet<string>(_elementSets.Keys);
            reservedElementSetNames.UnionWith(_parts.Keys);
            return reservedElementSetNames;
        }
        public void GetElementFaceNormal(int elementId, FeFaceName faceName, out double[] faceNormal)
        {
            GetElementFaceCenterAndNormal(elementId, faceName, out double[] faceCenter, out faceNormal,
                                          out bool shellElement);
        }
        public void GetElementFaceCenter(int elementId, FeFaceName faceName, out double[] faceCenter)
        {
            GetElementFaceCenterAndNormal(elementId, faceName, out faceCenter, out double[] faceNormal,
                                          out bool shellElement);
        }
        public void GetElementFaceNormalAndArea(int elementId, FeFaceName faceName, out double[] faceNormal, out double area)
        {
            GetElementFaceCenterAndNormal(elementId, faceName, out double[] faceCenter, out faceNormal,
                                          out bool shellElement);
            area = _elements[elementId].GetArea(faceName, _nodes);
        }
        public void GetElementFaceCenterAndNormal(int elementId, FeFaceName faceName, out double[] faceCenter,
                                                  out double[] faceNormal, out bool shellElement)
        {
            FeElement element = _elements[elementId];
            GetElementFaceCenterAndNormal(element, faceName, out faceCenter, out faceNormal, out shellElement);
        }
        public void GetElementFaceCenterAndNormal(FeElement element, FeFaceName faceName, out double[] faceCenter,
                                                  out double[] faceNormal, out bool shellElement)
        {
            GetElementFaceCenterAndNormal(this, element, faceName, out faceCenter, out faceNormal, out shellElement);
        }
        public void GetElementFaceCenterAndNormal(FeMesh mesh, FeElement element, FeFaceName faceName, out double[] faceCenter,
                                                  out double[] faceNormal, out bool shellElement)
        {
            int[] nodeIds;
            FeNode[] nodes;
            faceCenter = null;
            faceNormal = null;
            //
            if (element is LinearTriangleElement || element is ParabolicTriangleElement)
            {
                // Shell surface face
                if (faceName == FeFaceName.S1 || faceName == FeFaceName.S2)
                {
                    nodeIds = element.GetNodeIdsFromFaceName(faceName);
                    nodes = new FeNode[3];
                    faceCenter = new double[3];
                    //
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        nodes[i] = mesh.Nodes[nodeIds[i]];
                        faceCenter[0] += nodes[i].X;
                        faceCenter[1] += nodes[i].Y;
                        faceCenter[2] += nodes[i].Z;
                    }
                    faceCenter[0] /= nodes.Length;
                    faceCenter[1] /= nodes.Length;
                    faceCenter[2] /= nodes.Length;
                    //
                    faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2]).Coor;
                }
                // Shell edge face
                else
                {
                    nodeIds = element.GetNodeIdsFromFaceName(FeFaceName.S2); // the element normal
                    nodes = new FeNode[3];
                    for (int i = 0; i < nodes.Length; i++) nodes[i] = mesh.Nodes[nodeIds[i]];
                    faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2]).Coor;
                    //
                    nodeIds = element.GetNodeIdsFromFaceName(faceName);
                    nodes = new FeNode[2];
                    faceCenter = new double[3];
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        nodes[i] = mesh.Nodes[nodeIds[i]];
                        faceCenter[0] += nodes[i].X;
                        faceCenter[1] += nodes[i].Y;
                        faceCenter[2] += nodes[i].Z;
                    }
                    faceCenter[0] /= nodes.Length;
                    faceCenter[1] /= nodes.Length;
                    faceCenter[2] /= nodes.Length;
                    //
                    double[] edgeDirection = ComputeDirectionFromEdgeCellNodes(nodes[0], nodes[1]);
                    // Return the normal towards element inside
                    Vec3D n = new Vec3D(faceNormal);
                    Vec3D d = new Vec3D(edgeDirection);
                    Vec3D en = Vec3D.CrossProduct(n, d);
                    en.Normalize();
                    faceNormal = en.Coor;
                }
                //
                shellElement = true;
            }
            else if (element is LinearQuadrilateralElement || element is ParabolicQuadrilateralElement)
            {
                // Shell surface face
                if (faceName == FeFaceName.S1 || faceName == FeFaceName.S2)
                {
                    nodeIds = element.GetNodeIdsFromFaceName(faceName);
                    nodes = new FeNode[4];
                    faceCenter = new double[3];
                    //
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        nodes[i] = mesh.Nodes[nodeIds[i]];
                        faceCenter[0] += nodes[i].X;
                        faceCenter[1] += nodes[i].Y;
                        faceCenter[2] += nodes[i].Z;
                    }
                    faceCenter[0] /= nodes.Length;
                    faceCenter[1] /= nodes.Length;
                    faceCenter[2] /= nodes.Length;
                    //
                    faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2], nodes[3]).Coor;
                }
                // Shell edge face
                else
                {
                    nodeIds = element.GetNodeIdsFromFaceName(FeFaceName.S2); // the element normal
                    nodes = new FeNode[4];
                    for (int i = 0; i < nodes.Length; i++) nodes[i] = mesh.Nodes[nodeIds[i]];
                    faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2], nodes[3]).Coor;
                    //
                    nodeIds = element.GetNodeIdsFromFaceName(faceName);
                    nodes = new FeNode[2];
                    faceCenter = new double[3];
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        nodes[i] = mesh.Nodes[nodeIds[i]];
                        faceCenter[0] += nodes[i].X;
                        faceCenter[1] += nodes[i].Y;
                        faceCenter[2] += nodes[i].Z;
                    }
                    faceCenter[0] /= nodes.Length;
                    faceCenter[1] /= nodes.Length;
                    faceCenter[2] /= nodes.Length;
                    //
                    double[] edgeDirection = ComputeDirectionFromEdgeCellNodes(nodes[0], nodes[1]);
                    // Return the normal towards element inside
                    Vec3D n = new Vec3D(faceNormal);
                    Vec3D d = new Vec3D(edgeDirection);
                    Vec3D en = Vec3D.CrossProduct(n, d);
                    en.Normalize();
                    faceNormal = en.Coor;
                }
                //
                shellElement = true;
            }
            else if(element is LinearTetraElement || element is ParabolicTetraElement)
            {
                nodeIds = element.GetNodeIdsFromFaceName(faceName);
                nodes = new FeNode[3];
                faceCenter = new double[3];
                //
                for (int i = 0; i < nodes.Length; i++)
                {
                    nodes[i] = mesh.Nodes[nodeIds[i]];
                    faceCenter[0] += nodes[i].X;
                    faceCenter[1] += nodes[i].Y;
                    faceCenter[2] += nodes[i].Z;
                }
                faceCenter[0] /= nodes.Length;
                faceCenter[1] /= nodes.Length;
                faceCenter[2] /= nodes.Length;
                // Element normal to inside
                faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2]).Coor;
                //
                shellElement = false;
            }
            else if (element is LinearPyramidElement || element is ParabolicPyramidElement)
            {
                nodeIds = element.GetNodeIdsFromFaceName(faceName);
                //
                if (faceName == FeFaceName.S1) nodes = new FeNode[4];
                else nodes = new FeNode[3];
                //
                faceCenter = new double[3];
                for (int i = 0; i < nodes.Length; i++)
                {
                    nodes[i] = mesh.Nodes[nodeIds[i]];
                    faceCenter[0] += nodes[i].X;
                    faceCenter[1] += nodes[i].Y;
                    faceCenter[2] += nodes[i].Z;
                }
                faceCenter[0] /= nodes.Length;
                faceCenter[1] /= nodes.Length;
                faceCenter[2] /= nodes.Length;
                // Element normal to inside
                if (faceName == FeFaceName.S1)
                    faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2], nodes[3]).Coor;
                // Element normal to inside
                else faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2]).Coor;
                //
                shellElement = false;
            }
            else if (element is LinearWedgeElement || element is ParabolicWedgeElement)
            {
                nodeIds = element.GetNodeIdsFromFaceName(faceName);
                //
                if (faceName == FeFaceName.S1 || faceName == FeFaceName.S2) nodes = new FeNode[3];
                else nodes = new FeNode[4];
                //
                faceCenter = new double[3];
                for (int i = 0; i < nodes.Length; i++)
                {
                    nodes[i] = mesh.Nodes[nodeIds[i]];
                    faceCenter[0] += nodes[i].X;
                    faceCenter[1] += nodes[i].Y;
                    faceCenter[2] += nodes[i].Z;
                }
                faceCenter[0] /= nodes.Length;
                faceCenter[1] /= nodes.Length;
                faceCenter[2] /= nodes.Length;
                // Element normal to inside
                if (faceName == FeFaceName.S1) faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2]).Coor;
                // Element normal to outside
                else if (faceName == FeFaceName.S2) faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[2], nodes[1]).Coor;
                // Element normal to outside
                else faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[3], nodes[2], nodes[1]).Coor;

                //
                shellElement = false;
            }
            else if (element is LinearHexaElement || element is ParabolicHexaElement)
            {
                nodeIds = element.GetNodeIdsFromFaceName(faceName);
                nodes = new FeNode[4];
                faceCenter = new double[3];
                //
                for (int i = 0; i < nodes.Length; i++)
                {
                    nodes[i] = mesh.Nodes[nodeIds[i]];
                    faceCenter[0] += nodes[i].X;
                    faceCenter[1] += nodes[i].Y;
                    faceCenter[2] += nodes[i].Z;
                }
                faceCenter[0] /= nodes.Length;
                faceCenter[1] /= nodes.Length;
                faceCenter[2] /= nodes.Length;
                // Element normal to inside
                faceNormal = ComputeNormalFromFaceCellNodes(nodes[0], nodes[1], nodes[2], nodes[3]).Coor;
                //
                shellElement = false;
            }
            else throw new NotSupportedException();
        }
        public int[] GetVisibleElementIds()
        {
            return GetVisibleElementIdsSet().ToArray();
        }
        public HashSet<int> GetInactiveElementIds()
        {
            HashSet<int> inactiveElementIds = new HashSet<int>();
            foreach (var entry in _parts)
            {
                if (!entry.Value.Active) inactiveElementIds.UnionWith(entry.Value.Labels);
            }
            return inactiveElementIds;
        }
        public HashSet<int> GetVisibleElementIds(string elementSetName)
        {
            int[] ids = _elementSets[elementSetName].Labels;
            HashSet<int> allVisibleIds = GetVisibleElementIdsSet();
            HashSet<int> visibleIds = new HashSet<int>();
            for (int i = 0; i < ids.Length; i++)
            {
                if (allVisibleIds.Contains(ids[i])) visibleIds.Add(ids[i]);
            }
            return visibleIds;
        }

        public Dictionary<FeFaceName, FeFaceName> GetPyramidFaceConversion(ConvertPyramidsToEnum convertPyramidsTo)
        {
            // Create a mapping from pyramid faces to wedge or hex faces
            Dictionary<FeFaceName, FeFaceName> pyramidToConvertedFaceName;
            if (convertPyramidsTo == ConvertPyramidsToEnum.Wedges)
            {
                pyramidToConvertedFaceName = new Dictionary<FeFaceName, FeFaceName>() {{ FeFaceName.S1, FeFaceName.S5 },
                                                                                       { FeFaceName.S2, FeFaceName.S1 },
                                                                                       { FeFaceName.S3, FeFaceName.S4 },
                                                                                       { FeFaceName.S4, FeFaceName.S2 },
                                                                                       { FeFaceName.S5, FeFaceName.S3 }};
            }
            else if (convertPyramidsTo == ConvertPyramidsToEnum.Hexahedrons)
            {
                pyramidToConvertedFaceName = new Dictionary<FeFaceName, FeFaceName>() {{ FeFaceName.S1, FeFaceName.S1 },
                                                                                       { FeFaceName.S2, FeFaceName.S3 },
                                                                                       { FeFaceName.S3, FeFaceName.S4 },
                                                                                       { FeFaceName.S4, FeFaceName.S5 },
                                                                                       { FeFaceName.S5, FeFaceName.S6 }};
            }
            else throw new NotSupportedException();
            //
            return pyramidToConvertedFaceName;
        }
        // Cells 
        public void GetAllNodesAndCells(out int[] nodeIds, out double[][] nodeCoor, out int[] cellIds,
                                        out int[][] cells, out int[] cellTypes)
        {
            cellIds = _elements.Keys.ToArray();
            cells = new int[cellIds.Length][];
            cellTypes = new int[cellIds.Length];
            int i = 0;
            //
            foreach (var entry in _elements)
            {
                GetVtkCell(entry.Value, out cells[i], out cellTypes[i]);
                i++;
            }
            //
            nodeIds = GetRenumberedNodesAndCells(out nodeCoor, ref cells);
        }
        public void GetSetNodesAndCells(FeGroup elementSet, out int[] nodeIds, out double[][] nodeCoor, out int[] cellIds,
                                        out int[][] cells, out int[] cellTypes)
        {
            cellIds = elementSet.Labels;
            cells = new int[cellIds.Length][];
            cellTypes = new int[cellIds.Length];
            int i = 0;
            FeElement element;
            //
            if (elementSet is BasePart part)
            {
                foreach (var elemId in part.Labels)
                {
                    element = _elements[elemId];
                    // Copy the array because it will be renumbered
                    GetVtkCell(element, out cells[i], out cellTypes[i]);
                    i++;
                }
            }
            else
            {
                // Get all cells and all node ids for elementSet
                for (i = 0; i < cellIds.Length; i++)
                {
                    // Copy the array because it will be renumbered
                    element = _elements[cellIds[i]];
                    GetVtkCell(element, out cells[i], out cellTypes[i]);
                }
            }
            nodeIds = GetRenumberedNodesAndCells(out nodeCoor, ref cells);
        }
        /// <summary>
        /// The cell an element is drawn as. The solver takes a pyramid as a wedge or a hexahedron collapsed onto its
        /// apex, and the results bring it back in that form; drawn so, its side faces repeat a node and match none of
        /// the triangles of the tetrahedra beside it, and every face between them counts as an outer face of the
        /// part. It is drawn as the pyramid it stands for.
        /// </summary>
        private static void GetVtkCell(FeElement element, out int[] cell, out int cellType)
        {
            FeElement3D pyramid = LinearPyramidElement.FromCollapsedElement(element);
            if (pyramid == null) pyramid = ParabolicPyramidElement.FromCollapsedElement(element);
            FeElement drawnElement = pyramid != null ? pyramid : element;
            //
            cell = drawnElement.GetVtkNodeIds();
            cellType = drawnElement.GetVtkCellType();
        }
        public void GetVisualizationNodesAndCells(BasePart part, out int[] nodeIds, out double[][] nodeCoor, out int[] cellIds,
                                                  out int[][] cells, out int[] cellTypes)
        {
            cellIds = part.Visualization.CellIds.ToArray();
            int[][] visualizationCells = part.Visualization.Cells;
            //
            List<int> nodeIdsList = new List<int>();
            List<double[]> nodeCoorList = new List<double[]>();
            List<int> cellIdsList = new List<int>();
            List<int[]> cellsList = new List<int[]>();
            List<int> cellTypesList = new List<int>();
            int visualizationCellId;
            // Create visualization for each visualization face
            if (part.PartType == PartType.Solid || part.PartType == PartType.SolidAsShell || part.PartType == PartType.Shell)
            {
                for (int i = 0; i < part.Visualization.CellIdsByFace.Length; i++)
                {
                    cellIds = new int[part.Visualization.CellIdsByFace[i].Length];
                    cells = new int[part.Visualization.CellIdsByFace[i].Length][];
                    cellTypes = new int[part.Visualization.CellIdsByFace[i].Length];
                    //
                    for (int j = 0; j < part.Visualization.CellIdsByFace[i].Length; j++)
                    {
                        visualizationCellId = part.Visualization.CellIdsByFace[i][j];
                        cellIds[j] = part.Visualization.CellIds[visualizationCellId];
                        cells[j] = visualizationCells[visualizationCellId].ToArray(); // node ids in cells will be renumbered
                        //
                        if (cells[j].Length == 3) cellTypes[j] = (int)vtkCellType.VTK_TRIANGLE;
                        else if (cells[j].Length == 4) cellTypes[j] = (int)vtkCellType.VTK_QUAD;
                        else if (cells[j].Length == 6) cellTypes[j] = (int)vtkCellType.VTK_QUADRATIC_TRIANGLE;
                        else if (cells[j].Length == 8) cellTypes[j] = (int)vtkCellType.VTK_QUADRATIC_QUAD;
                        else throw new NotSupportedException();
                    }
                    nodeIds = GetRenumberedNodesAndCells(nodeIdsList.Count, out nodeCoor, ref cells);
                    //
                    nodeIdsList.AddRange(nodeIds);
                    nodeCoorList.AddRange(nodeCoor);
                    cellIdsList.AddRange(cellIds);
                    cellsList.AddRange(cells);
                    cellTypesList.AddRange(cellTypes);
                }
                //
                nodeIds = nodeIdsList.ToArray();
                nodeCoor = nodeCoorList.ToArray();
                cellIds = cellIdsList.ToArray();
                cells = cellsList.ToArray();
                cellTypes = cellTypesList.ToArray();
                if (part.SurfaceOffset != 0)
                    ApplySurfaceNormalOffset(nodeCoor, cells, part.SurfaceOffset);
            }
            else if (part.PartType == PartType.Wire)
            {
                cellIds = part.Visualization.CellIds.ToArray();
                cells = new int[visualizationCells.Length][];
                cellTypes = new int[visualizationCells.Length];
                //
                for (int i = 0; i < visualizationCells.Length; i++)
                {
                    cells[i] = visualizationCells[i].ToArray();

                    if (cells[i].Length == 2) cellTypes[i] = (int)vtkCellType.VTK_LINE;
                    else if (cells[i].Length == 3) cellTypes[i] = (int)vtkCellType.VTK_QUADRATIC_EDGE;
                    else throw new NotSupportedException();
                }
                //
                nodeIds = GetRenumberedNodesAndCells(out nodeCoor, ref cells);
            }
            else
            {
                throw new NotSupportedException();
            }
        }
        private static void ApplySurfaceNormalOffset(double[][] nodeCoor, int[][] cells, double offsetFactor)
        {
            // Compute bounding box diagonal from the actual display coordinates
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = -double.MaxValue, maxY = -double.MaxValue, maxZ = -double.MaxValue;
            foreach (double[] c in nodeCoor)
            {
                if (c[0] < minX) minX = c[0]; if (c[0] > maxX) maxX = c[0];
                if (c[1] < minY) minY = c[1]; if (c[1] > maxY) maxY = c[1];
                if (c[2] < minZ) minZ = c[2]; if (c[2] > maxZ) maxZ = c[2];
            }
            double diagonal = Math.Sqrt(Math.Pow(maxX - minX, 2) + Math.Pow(maxY - minY, 2) + Math.Pow(maxZ - minZ, 2));
            double offset = diagonal * offsetFactor;
            if (offset <= 0) return;
            //
            double[][] nodeNormals = new double[nodeCoor.Length][];
            for (int i = 0; i < nodeNormals.Length; i++) nodeNormals[i] = new double[3];
            foreach (int[] cell in cells)
            {
                if (cell.Length < 3) continue;
                double[] p0 = nodeCoor[cell[0]];
                double[] p1 = nodeCoor[cell[1]];
                double[] p2 = nodeCoor[cell[2]];
                double ax = p1[0] - p0[0], ay = p1[1] - p0[1], az = p1[2] - p0[2];
                double bx = p2[0] - p0[0], by = p2[1] - p0[1], bz = p2[2] - p0[2];
                double nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
                for (int k = 0; k < cell.Length; k++)
                {
                    nodeNormals[cell[k]][0] += nx;
                    nodeNormals[cell[k]][1] += ny;
                    nodeNormals[cell[k]][2] += nz;
                }
            }
            for (int i = 0; i < nodeCoor.Length; i++)
            {
                double[] n = nodeNormals[i];
                double len = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (len < 1e-15) continue;
                double inv = offset / len;
                nodeCoor[i][0] += n[0] * inv;
                nodeCoor[i][1] += n[1] * inv;
                nodeCoor[i][2] += n[2] * inv;
            }
        }
        public void GetNodesAndCellsForModelEdges(FeGroup elementSet, out int[] nodeIds, out double[][] nodeCoor,
                                                  out int[][] cells, out int[] cellTypes)
        {
            GetNodesAndCellsForModelEdges(elementSet, null, out nodeIds, out nodeCoor, out cells, out cellTypes);
        }
        public void GetNodesAndCellsForModelEdges(FeGroup elementSet, HashSet<int> skippedEdgeCellIds, out int[] nodeIds,
                                                  out double[][] nodeCoor, out int[][] cells, out int[] cellTypes)
        {
            nodeIds = null;
            nodeCoor = null;
            cells = null;
            cellTypes = null;
            //
            if (elementSet is BasePart part)
            {
                int[][] edgeCells;
                if (part.PartType.HasEdges())
                {
                    if (part.PartType == PartType.Wire) edgeCells = part.Visualization.Cells;
                    else edgeCells = GetEdgeCellsWithoutSkippedEdgeCells(part.Visualization.EdgeCells, skippedEdgeCellIds);
                }
                else throw new Exception();
                //
                GetNodesAndCellsForEdges(edgeCells, out nodeIds, out nodeCoor, out cells, out cellTypes);
            }
        }
        private int[][] GetEdgeCellsWithoutSkippedEdgeCells(int[][] edgeCells, HashSet<int> skippedEdgeCellIds)
        {
            if (skippedEdgeCellIds == null || skippedEdgeCellIds.Count == 0) return edgeCells;
            //
            List<int[]> remainingEdgeCells = new List<int[]>();
            for (int i = 0; i < edgeCells.Length; i++)
            {
                if (!skippedEdgeCellIds.Contains(i)) remainingEdgeCells.Add(edgeCells[i]);
            }
            return remainingEdgeCells.ToArray();
        }
        public int[][] GetEdgeCellsFromGeometryEdgeIds(int[] geometryEdgeIds)
        {
            int[] itemTypePartIds;
            BasePart part;
            List<int[]> edgeCells = new List<int[]>();
            //
            foreach (int geometryEdgeId in geometryEdgeIds)
            {
                itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryEdgeId);
                //
                part = GetPartFromId(itemTypePartIds[2]);
                if (part == null) continue;
                //
                foreach (int edgeCellId in part.Visualization.EdgeCellIdsByEdge[itemTypePartIds[0]])
                {
                    edgeCells.Add(part.Visualization.EdgeCells[edgeCellId]);
                }
            }
            return edgeCells.ToArray();
        }
        public void GetNodesAndCellsForEdges(int[][] edgeCells, out int[] nodeIds, out double[][] nodeCoor, out int[][] cells,
                                             out int[] cellTypes)
        {
            cells = new int[edgeCells.Length][];
            cellTypes = new int[edgeCells.Length];
            for (int i = 0; i < edgeCells.Length; i++)
            {
                cells[i] = edgeCells[i].ToArray();
                if (cells[i].Length == 1) cellTypes[i] = (int)vtkCellType.VTK_VERTEX;
                else if (cells[i].Length == 2) cellTypes[i] = (int)vtkCellType.VTK_LINE;
                else if (cells[i].Length == 3) cellTypes[i] = (int)vtkCellType.VTK_QUADRATIC_EDGE;
                else throw new NotSupportedException();
            }
            //
            nodeIds = GetRenumberedNodesAndCells(out nodeCoor, ref cells);
        }
        private int[] GetRenumberedNodesAndCells(out double[][] nodeCoor, ref int[][] cells)
        {
            return GetRenumberedNodesAndCells(0, out nodeCoor, ref cells);
        }
        private int[] GetSortedUniqueIds(int[][] cells)
        {
            //int maxId = -1;
            //for (int i = 0; i < cells.Length; i++)
            //{
            //    for (int j = 0; j < cells[i].Length; j++)
            //    {
            //        if (cells[i][j] > maxId) maxId = cells[i][j];
            //    }
            //}
            //maxId++;        // add 1
            ////
            int[] nodeIds;
            //int count = 0;
            //int twoGig = 2147483591;
            //if (maxId < twoGig)
            //{
            //    byte[] idArray = new byte[maxId];
            //    for (int i = 0; i < cells.Length; i++)
            //    {
            //        for (int j = 0; j < cells[i].Length; j++)
            //        {
            //            if (idArray[cells[i][j]] == 0)
            //            {
            //                idArray[cells[i][j]] = 1;
            //                count++;
            //            }
            //        }
            //    }
            //    //
            //    nodeIds = new int[count];
            //    count = 0;
            //    for (int i = 0; i < idArray.Length; i++)
            //    {
            //        if (idArray[i] == 1) nodeIds[count++] = i;
            //    }
            //}
            //else
            {
                HashSet<int> nodeIdsHash = new HashSet<int>();
                // Get all cells and all nodes ids for elementSet
                for (int i = 0; i < cells.Length; i++) nodeIdsHash.UnionWith(cells[i]);
                nodeIds = nodeIdsHash.ToArray();
                Array.Sort(nodeIds);
            }
            //
            return nodeIds;
        }
        private int[] GetRenumberedNodesAndCells(int firstNodeId, out double[][] nodeCoor, ref int[][] cells)
        {
            int[] nodeIds = GetSortedUniqueIds(cells);
            // Get all node coordinates and prepare re-numbering map
            Dictionary<int, int> oldIds = new Dictionary<int, int>();   // the order of items is not retained
            int[] orderedNodeIds = new int[nodeIds.Length];
            nodeCoor = new double[nodeIds.Length][];
            int count = 0;
            foreach (int nodeId in nodeIds)
            {
                nodeCoor[count] = _nodes[nodeId].Coor;
                oldIds.Add(nodeId, count);
                orderedNodeIds[count] = nodeId;
                count++;
            }
            //
            for (int i = 0; i < cells.Length; i++)
            {
                for (int j = 0; j < cells[i].Length; j++)
                {
                    cells[i][j] = oldIds[cells[i][j]] + firstNodeId;
                }
            }
            //
            return orderedNodeIds;       // return ordered node ids for the node coordinates
        }
        public int[][] GetFreeEdgesFromVisualizationCells(int[][] cells, ElementFaceType[] elementFaceTypes)
        {
            CompareIntArray comparer = new CompareIntArray();
            HashSet<int[]> addedFaceCells = new HashSet<int[]>(comparer);   // cells might be from the front or back surface
            HashSet<int[]> freeEdges = new HashSet<int[]>(comparer);
            //
            int[] key;
            int[][] cellEdges;
            ElementFaceType elementFaceType;
            // Get free edges
            for (int i = 0; i < cells.Length; i++)
            {
                if (elementFaceTypes != null) elementFaceType = elementFaceTypes[i];
                else elementFaceType = ElementFaceType.Unknown;
                //
                if (elementFaceType == ElementFaceType.Face)
                {
                    key = cells[i].ToArray();
                    Array.Sort(key);
                    if (!addedFaceCells.Add(key)) continue;
                }
                //
                cellEdges = GetVisualizationEdgeCells(cells[i], elementFaceType);
                foreach (var cellEdge in cellEdges)
                {
                    key = cellEdge.ToArray();
                    Array.Sort(key);
                    if (!freeEdges.Add(key)) freeEdges.Remove(key);
                }
            }
            //
            return freeEdges.ToArray();
        }
        public static int[][] GetVisualizationEdgeCells(int[] cell, ElementFaceType elementFaceType)
        {
            //int[] lookUp3 = new int[] { 0, 1, 2, 0 };
            //int[] lookUp4 = new int[] { 0, 1, 2, 3, 0 };
            //int[] lookUp6 = new int[] { 0, 3, 1, 4, 2, 5, 0 };
            //int[] lookUp8 = new int[] { 0, 4, 1, 5, 2, 6, 3, 7, 0 };

            if (elementFaceType == ElementFaceType.Edge)
            {
                if (cell.Length == 2) return new int[][] { new int[] { cell[0], cell[1] } };
                else if (cell.Length == 3) return new int[][] { new int[] { cell[0], cell[1], cell[2] } };
                else throw new NotSupportedException();
            }
            else
            {
                if (cell.Length == 3)
                {
                    return new int[][] { new int[] { cell[0], cell[1] },
                                         new int[] { cell[1], cell[2] },
                                         new int[] { cell[2], cell[0] } };
                }
                else if (cell.Length == 4)
                {
                    return new int[][] { new int[] { cell[0], cell[1] },
                                         new int[] { cell[1], cell[2] },
                                         new int[] { cell[2], cell[3] },
                                         new int[] { cell[3], cell[0] } };
                }
                else if (cell.Length == 6)
                {
                    return new int[][] { new int[] { cell[0], cell[1], cell[3] },
                                         new int[] { cell[1], cell[2], cell[4] },
                                         new int[] { cell[2], cell[0], cell[5] } };

                    //return new int[][] {    new int[] { cell[0], cell[3], cell[1] },
                    //                        new int[] { cell[1], cell[4], cell[2] },
                    //                        new int[] { cell[2], cell[5], cell[0] } };
                }
                else if (cell.Length == 8)
                {
                    return new int[][] { new int[] { cell[0], cell[1], cell[4] },
                                         new int[] { cell[1], cell[2], cell[5] },
                                         new int[] { cell[2], cell[3], cell[6] },
                                         new int[] { cell[3], cell[0], cell[7] } };

                    //return new int[][] {    new int[] { cell[0], cell[4], cell[1] },
                    //                        new int[] { cell[1], cell[5], cell[2] },
                    //                        new int[] { cell[2], cell[6], cell[3] },
                    //                        new int[] { cell[3], cell[7], cell[0] } };
                }
                else throw new NotSupportedException();
            }
        }
        public static void InvertVisualizationCell(int[] cell)
        {
            int tmp;
            if (cell.Length == 3)
            {
                tmp = cell[1];
                cell[1] = cell[2];
                cell[2] = tmp;
            }
            else if (cell.Length == 4)
            {
                tmp = cell[1];
                cell[1] = cell[3];
                cell[3] = tmp;
            }
            else if (cell.Length == 6)
            {
                tmp = cell[1];
                cell[1] = cell[2];
                cell[2] = tmp;

                tmp = cell[3];
                cell[3] = cell[5];
                cell[5] = tmp;
            }
            else if (cell.Length == 8)
            {
                tmp = cell[1];
                cell[1] = cell[3];
                cell[3] = tmp;

                tmp = cell[4];
                cell[4] = cell[7];
                cell[7] = tmp;

                tmp = cell[5];
                cell[5] = cell[6];
                cell[6] = tmp;

            }
            else throw new NotSupportedException();
        }
        public bool AreAnyCellsTransparent(int[][] cells)
        {
            bool transparent = false;
            foreach (var entry in _parts)
            {
                if (entry.Value.Color.A < 255)
                {
                    transparent = true;
                    break;
                }
            }
            if (transparent)
            {
                HashSet<int> nodeIds = new HashSet<int>();
                for (int i = 0; i < cells.Length; i++) nodeIds.UnionWith(cells[i]);
                //
                foreach (var entry in _parts)
                {
                    if (entry.Value.Color.A < 255)
                    {
                        // Has at least one triangle in common
                        int count = nodeIds.Intersect(entry.Value.NodeLabels).Count();
                        if (count > 3) return true;
                    }
                }
            }
            return false;
        }

        // Edges
        public double GetEdgeLength(int geometryEdgeId)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryEdgeId);
            if (itemTypePartIds[1] == (int)GeometryType.Edge)
            {
                BasePart part = GetPartFromId(itemTypePartIds[2]);
                return part.Visualization.EdgeLengths[itemTypePartIds[0]];
            }
            else throw new NotSupportedException();
        }
        public void GetEdgeNodeCoor(int geometryEdgeId, out int[] nodeIds, out double[][] nodeCoor)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryEdgeId);
            if (itemTypePartIds[1] == (int)GeometryType.Edge)
            {
                VisualizationData visualization = GetPartFromId(itemTypePartIds[2]).Visualization;
                GetEdgeNodeCoor(itemTypePartIds[0], visualization, out nodeIds, out nodeCoor);
            }
            else throw new NotSupportedException();
        }
        public void GetEdgeNodeCoor(int edgeId, VisualizationData visualization, out int[] nodeIds, out double[][] nodeCoor)
        {
            int edgeCellId;
            int[] oneEdgeNodeIds;
            List<double[]> edgeNodeCoor = new List<double[]>();
            List<int> allNodeIds = new List<int>();

            // each edge cell
            for (int i = 0; i < visualization.EdgeCellIdsByEdge[edgeId].Length; i++)
            {
                edgeCellId = visualization.EdgeCellIdsByEdge[edgeId][i];
                oneEdgeNodeIds = visualization.EdgeCells[edgeCellId];

                // for each cell add the first node
                allNodeIds.Add(oneEdgeNodeIds[0]);
                edgeNodeCoor.Add(_nodes[oneEdgeNodeIds[0]].Coor);
                // for parabolic cell add the the middle node
                if (oneEdgeNodeIds.Length == 3)
                {
                    allNodeIds.Add(oneEdgeNodeIds[2]);
                    edgeNodeCoor.Add(_nodes[oneEdgeNodeIds[2]].Coor);
                }
                // for the last cell add the last node
                if (i == visualization.EdgeCellIdsByEdge[edgeId].Length - 1)
                {
                    allNodeIds.Add(oneEdgeNodeIds[1]);
                    edgeNodeCoor.Add(_nodes[oneEdgeNodeIds[1]].Coor);
                }
            }
            nodeIds = allNodeIds.ToArray();
            nodeCoor = edgeNodeCoor.ToArray();
        }

        // Faces
        public void GetFaceNodes(int geometryFaceId, out int[] nodeIds)
        {
            int[] itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometryFaceId);
            GeometryType geomType = (GeometryType)itemTypePartIds[1];
            VisualizationData vis = GetPartFromId(itemTypePartIds[2]).Visualization;
            // Face
            if (geomType.IsSurface())
            {
                int cellId;
                int faceId = itemTypePartIds[0];
                HashSet<int> allNodeIds = new HashSet<int>();
                List<double[]> nodeCoor = new List<double[]>();
                //
                for (int i = 0; i < vis.CellIdsByFace[faceId].Length; i++)
                {
                    cellId = vis.CellIdsByFace[faceId][i];
                    allNodeIds.UnionWith(vis.Cells[cellId]);
                }
                //
                nodeIds = allNodeIds.ToArray();
            }
            else throw new NotSupportedException();
        }
        public void GetFaceNodeLumpedWeights(VisualizationData visualization, int faceId,
            Dictionary<int, FeNode> nodes, out Dictionary<int, double> weights, out double area)
        {
            int[] cell;
            int faceCellId;
            double faceArea;
            double[] faceWeights;
            double a = 1.0 / 3.0;
            double b = 1.0 / 4.0;
            double c = 1.0 / 12.0;
            double d = 3.0 / 12.0;
            double e = 1.0 / 16.0;
            double f = 3.0 / 16.0;
            area = 0;
            weights = new Dictionary<int, double>();
            // For each face cell
            for (int i = 0; i < visualization.CellIdsByFace[faceId].Length; i++)
            {
                faceArea = 0;
                faceCellId = visualization.CellIdsByFace[faceId][i];
                cell = visualization.Cells[faceCellId];
                //
                if (cell.Length == 3)
                {
                    faceArea = GeometryTools.TriangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]]);
                    faceWeights = new double[] { faceArea * a, faceArea * a, faceArea * a };
                }
                else if (cell.Length == 4)
                {
                    faceArea += GeometryTools.RectangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]],
                                                            nodes[cell[3]]);
                    faceWeights = new double[] { faceArea * b, faceArea * b, faceArea * b, faceArea * b };
                }
                else if (cell.Length == 6)
                {
                    faceArea += GeometryTools.TriangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]],
                                                           nodes[cell[3]], nodes[cell[4]], nodes[cell[5]]);
                    faceWeights = new double[] { faceArea * c, faceArea * c, faceArea * c,
                        faceArea * d, faceArea * d, faceArea * d };
                }
                else if (cell.Length == 8)
                {
                    faceArea += GeometryTools.RectangleArea(nodes[cell[0]], nodes[cell[1]], nodes[cell[2]],
                                                            nodes[cell[3]], nodes[cell[4]], nodes[cell[5]],
                                                            nodes[cell[6]], nodes[cell[7]]);
                    faceWeights = new double[] { faceArea * e, faceArea * e, faceArea * e, faceArea * e,
                        faceArea * f, faceArea * f, faceArea * f, faceArea * f  };
                }
                else throw new NotSupportedException();
                //
                for (int j = 0; j < cell.Length; j++)
                {
                    if (weights.ContainsKey(cell[j])) weights[cell[j]] += faceWeights[j];
                    else weights.Add(cell[j], faceWeights[j]);
                }
                //
                area += faceArea;
            }
        }


        // Analyze
        public double GetShortestEdgeLen(string[] partNames)
        {
            double min = double.MaxValue;
            VisualizationData visualization;
            BasePart part;
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is CaeMesh.CompoundGeometryPart) continue;
                //
                visualization = part.Visualization;
                // For each edge
                for (int i = 0; i < visualization.EdgeLengths.Length; i++)
                {
                    if (visualization.EdgeLengths[i] < min)
                        min = visualization.EdgeLengths[i];
                }
            }
            return min;
        }
        /// <summary>
        /// Returns an array of edges. Each edge is an array of connected points and each point is a 3D coordinate - array
        /// </summary>
        /// <param name="minEdgeLen"></param>
        /// <returns></returns>
        public double[][][] GetShortEdges(double minEdgeLen, string[] partNames)
        {
            double[][] nodeCoor;
            List<double[][]> allNodeCoor = new List<double[][]>();
            VisualizationData visualization;
            BasePart part;
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is CaeMesh.CompoundGeometryPart) continue;
                //
                visualization = part.Visualization;
                // For each edge
                for (int i = 0; i < visualization.EdgeLengths.Length; i++)
                {
                    if (visualization.EdgeLengths[i] < minEdgeLen)
                    {
                        GetEdgeNodeCoor(i, visualization, out int[] nodeIds, out nodeCoor);
                        allNodeCoor.Add(nodeCoor);
                    }
                }
            }
            return allNodeCoor.ToArray();
        }
        //
        public double GetClosestUnConnectedEdgesDistance(string[] partNames)
        {
            double min = double.MaxValue;
            VisualizationData visualization;
            BasePart part;
            double distance;
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is CaeMesh.CompoundGeometryPart) continue;
                //
                visualization = part.Visualization;
                // For each face
                for (int i = 0; i < visualization.FaceEdgeIds.Length; i++)
                {
                    distance = GetClosestUnConnectedEdgesDistanceOnFace(visualization, i);
                    if (distance < min)
                        min = distance;
                }
            }
            return min;
        }
        public double GetClosestUnConnectedEdgesDistanceOnFace(VisualizationData visualization, int faceId)
        {
            double min = double.MaxValue;
            int edge1Id;
            int edge2Id;
            double distance;
            // For each face edge
            for (int i = 0; i < visualization.FaceEdgeIds[faceId].Length - 1; i++)
            {
                edge1Id = visualization.FaceEdgeIds[faceId][i];
                // Compare to each other face edge
                for (int j = i + 1; j < visualization.FaceEdgeIds[faceId].Length; j++)
                {
                    edge2Id = visualization.FaceEdgeIds[faceId][j];
                    // Get edge to edge distance; for connected edges the distance is -1
                    distance = EdgeToEdgeMinDistance(visualization, edge1Id, edge2Id);
                    //
                    if (distance != -1 && distance < min)
                        min = distance;
                }
            }
            return min;
        }
        public double[][][] ShowCloseUnConnectedEdges(double minDistance, string[] partNames)
        {
            VisualizationData visualization;
            BasePart part;
            int edge1Id;
            int edge2Id;
            double distance;
            double[][] nodeCoor;
            List<double[][]> allNodeCoor = new List<double[][]>();
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is CaeMesh.CompoundGeometryPart) continue;
                //
                visualization = part.Visualization;
                // For each face
                for (int i = 0; i < visualization.FaceEdgeIds.Length; i++)
                {
                    // For each face edge
                    for (int j = 0; j < visualization.FaceEdgeIds[i].Length - 1; j++)
                    {
                        edge1Id = visualization.FaceEdgeIds[i][j];
                        // Compare to each other face edge
                        for (int k = j + 1; k < visualization.FaceEdgeIds[i].Length; k++)
                        {
                            edge2Id = visualization.FaceEdgeIds[i][k];
                            // Get edge to edge distance; for connected edges the distance is -1
                            distance = EdgeToEdgeMinDistance(visualization, edge1Id, edge2Id);
                            //
                            if (distance != -1 && distance <= minDistance)
                            {
                                GetEdgeNodeCoor(edge1Id, visualization, out int[] nodeIds1, out nodeCoor);
                                allNodeCoor.Add(nodeCoor);
                                GetEdgeNodeCoor(edge2Id, visualization, out int[] nodeIds2, out nodeCoor);
                                allNodeCoor.Add(nodeCoor);
                            }
                        }
                    }
                }
            }
            return allNodeCoor.ToArray();
        }
        private double EdgeToEdgeMinDistance(VisualizationData visualization, int localEdgeId1, int localEdgeId2)
        {
            HashSet<int> edge1NodeIds = new HashSet<int>();
            HashSet<int> edge2NodeIds = new HashSet<int>();
            double distance;
            double min = double.MaxValue;
            double[] a1;
            double[] a2;
            double[] b1;
            double[] b2;
            int[] edgeCell;
            int[][] edge1Cells = new int[visualization.EdgeCellIdsByEdge[localEdgeId1].Length][];
            int[][] edge2Cells = new int[visualization.EdgeCellIdsByEdge[localEdgeId2].Length][];
            // For each edge 1 cell
            for (int i = 0; i < visualization.EdgeCellIdsByEdge[localEdgeId1].Length; i++)
            {
                edgeCell = visualization.EdgeCells[visualization.EdgeCellIdsByEdge[localEdgeId1][i]];
                edge1Cells[i] = edgeCell;
                edge1NodeIds.UnionWith(edgeCell);
                if (edgeCell.Length != 2) throw new NotSupportedException();
            }
            // For each edge 2 cell
            for (int i = 0; i < visualization.EdgeCellIdsByEdge[localEdgeId2].Length; i++)
            {
                edgeCell = visualization.EdgeCells[visualization.EdgeCellIdsByEdge[localEdgeId2][i]];
                edge2Cells[i] = edgeCell;
                edge2NodeIds.UnionWith(edgeCell);
                if (edgeCell.Length != 2) throw new NotSupportedException();
            }
            // For connected edges
            if (edge1NodeIds.Intersect(edge2NodeIds).Count() != 0)
            {
                return -1;
            }
            // For un-connected edges
            else
            {
                for (int i = 0; i < edge1Cells.Length; i++)
                {
                    for (int j = 0; j < edge2Cells.Length; j++)
                    {
                        a1 = _nodes[edge1Cells[i][0]].Coor;
                        a2 = _nodes[edge1Cells[i][1]].Coor;
                        b1 = _nodes[edge2Cells[j][0]].Coor;
                        b2 = _nodes[edge2Cells[j][1]].Coor;
                        distance = Geometry.SegmentToSegmentDistance(a1, a2, b1, b2);
                        if (distance < min)
                            min = distance;
                    }
                }
                return min;
            }
        }
        //
        public double GetSmallestFace(string[] partNames)
        {
            double min = double.MaxValue;
            VisualizationData visualization;
            BasePart part;
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is CaeMesh.CompoundGeometryPart) continue;
                //
                visualization = part.Visualization;
                // for each face
                for (int i = 0; i < visualization.FaceAreas.Length; i++)
                {
                    if (visualization.FaceAreas[i] < min) min = visualization.FaceAreas[i];
                }
            }
            return min;
        }
        public int[][] GetSmallestFaces(double minFaceArea, string[] partNames)
        {
            int cellId;
            int[] cell;
            List<int[]> cells = new List<int[]>();
            //
            VisualizationData visualization;
            BasePart part;
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is CompoundGeometryPart) continue;
                //
                visualization = part.Visualization;
                // for each face
                for (int i = 0; i < visualization.FaceAreas.Length; i++)
                {
                    if (visualization.FaceAreas[i] < minFaceArea)
                    {
                        // each edge cell
                        for (int j = 0; j < visualization.CellIdsByFace[i].Length; j++)
                        {
                            cellId = visualization.CellIdsByFace[i][j];
                            cell = visualization.Cells[cellId];
                            cells.Add(cell.ToArray());
                        }
                    }
                }
            }
            return cells.ToArray();
        }
        //
        public double[][] GetVertexCoorWithLargeAngle(string[] partNames, double angleDeg)
        {
            double nodeAngle;
            BasePart part;
            VisualizationData visualization;
            Dictionary<int, List<int[]>> nodeIdEdgeCells;
            List<double[]> nodeCoor = new List<double[]>();
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is CompoundGeometryPart) continue;
                //
                visualization = part.Visualization;
                nodeIdEdgeCells = visualization.GetVertexIdEdgeCells();
                //
                foreach (var entry in nodeIdEdgeCells)
                {
                    if (entry.Value.Count == 1) nodeCoor.Add(_nodes[entry.Key].Coor);
                    else if (entry.Value.Count == 2)
                    {
                        nodeAngle = ComputeAngleInRadFromEdgeCellIndices(entry.Value[0], entry.Value[1], entry.Key) * 180 / Math.PI;
                        if (nodeAngle > angleDeg)
                        {
                            nodeCoor.Add(_nodes[entry.Key].Coor);
                        }
                    }
                }
            }
            //
            return nodeCoor.ToArray();
        }

        // Read - Write
        public void WriteEdgeNodesToFile(GeometryPart part, string fileName)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("int		number of additional edges");
            sb.AppendLine(part.Visualization.EdgeCells.Length.ToString());
            //
            FeNode node1;
            FeNode node2;
            foreach (int[] cell in part.Visualization.EdgeCells)
            {
                if (cell.Length > 2) throw new NotSupportedException();
                node1 = Nodes[cell[0]];
                node2 = Nodes[cell[1]];
                sb.AppendLine(String.Format("{0} {1} {2}", (float)node1.X, (float)node1.Y, (float)node1.Z));
                sb.AppendLine(String.Format("{0} {1} {2}", (float)node2.X, (float)node2.Y, (float)node2.Z));
            }
            //
            File.WriteAllText(fileName, sb.ToString());
        }

        // Transformations
        public string[] TranslateParts(string[] partNames, double[] translateVector, int numberOfCopies,
                                       ICollection<string> reservedPartNames, HashSet<int> reservedPartIds)
        {
            string[] translatedPartNames = partNames;
            List<string> allTranslatedPartNames = new List<string>();
            //
            int count = 1;
            FeNode node;
            Vec3D tv = new Vec3D(translateVector);
            do
            {
                if (numberOfCopies > 0)
                {
                    FeMesh mesh = this.DeepCopy();
                    translatedPartNames = AddPartsFromMesh(mesh, partNames, reservedPartNames, reservedPartIds);
                    allTranslatedPartNames.AddRange(translatedPartNames);
                }
                //
                HashSet<int> nodeLabels = new HashSet<int>();
                foreach (var partName in translatedPartNames) nodeLabels.UnionWith(_parts[partName].NodeLabels);
                // Translate nodes
                foreach (var nodeId in nodeLabels)
                {
                    node = _nodes[nodeId];
                    node.Translate(tv * count);
                    _nodes[nodeId] = node;
                }
                //
                count++;
            }
            while (count <= numberOfCopies);
            // Update node sets
            foreach (var entry in _nodeSets) UpdateNodeSetCenterOfGravity(entry.Value);
            // Update reference points
            foreach (var entry in _referencePoints) UpdateReferencePoint(entry.Value);
            // Update bounding box
            ComputeBoundingBox();
            //
            ComputeVolumeArea();
            //
            if (numberOfCopies > 0) return allTranslatedPartNames.ToArray();
            else return null;
        }
        public static void TranslatePoint(double[] pointCoor, double[] translateVector)
        {
            double[][] translated = new double[][] { pointCoor };
            TranslatePoints(translated, translateVector);
        }
        public static void TranslatePoints(double[][] pointCoor, double[] translateVector)
        {
            for (int i = 0; i < pointCoor.Length; i++)
            {
                pointCoor[i][0] += translateVector[0];
                pointCoor[i][1] += translateVector[1];
                pointCoor[i][2] += translateVector[2];
            }
        }
        //
        public string[] RotateParts(string[] partNames, double[] rotateCenter, double[] rotateAxis, double rotateAngle,
                                    int numberOfCopies, ICollection<string> reservedPartNames, HashSet<int> reservedPartIds)
        {
            string[] rotatedPartNames = partNames;
            List<string> allTranslatedPartNames = new List<string>();
            //
            int count = 1;
            FeNode node;
            Vec3D rc = new Vec3D(rotateCenter);
            do
            {
                if (numberOfCopies > 0)
                {
                    FeMesh mesh = this.DeepCopy();
                    rotatedPartNames = AddPartsFromMesh(mesh, partNames, reservedPartNames, reservedPartIds);
                    allTranslatedPartNames.AddRange(rotatedPartNames);
                }
                //
                HashSet<int> nodeLabels = new HashSet<int>();
                foreach (var partName in rotatedPartNames) nodeLabels.UnionWith(_parts[partName].NodeLabels);
                // Rotate nodes
                double[][] m = RotationMatrix(rotateAxis, rotateAngle * count);
                foreach (var nodeId in nodeLabels)
                {
                    node = _nodes[nodeId];
                    node.Rotate(rc, m);
                    _nodes[nodeId] = node;
                }
                //
                count++;
            }
            while (count <= numberOfCopies);
            // Update node sets
            foreach (var entry in _nodeSets) UpdateNodeSetCenterOfGravity(entry.Value);
            // Update reference points
            foreach (var entry in _referencePoints) UpdateReferencePoint(entry.Value);
            // Update bounding box
            ComputeBoundingBox();
            //
            ComputeVolumeArea();
            //
            if (numberOfCopies > 0) return allTranslatedPartNames.ToArray();
            else return null;
        }
        public static void RotatePoint(double[] point, double[] rotateCenter, double[] rotateAxis, double rotateAngle)
        {
            double[][] rotated = new double[][] { point };
            RotatePoints(rotated, rotateCenter, rotateAxis, rotateAngle);
        }
        public static void RotatePoints(double[][] points, double[] rotateCenter, double[] rotateAxis, double rotateAngle)
        {
            // Matrix
            double[] x;
            double[][] m = RotationMatrix(rotateAxis, rotateAngle);
            for (int i = 0; i < points.Length; i++)
            {
                // Translate to origin
                points[i][0] -= rotateCenter[0];
                points[i][1] -= rotateCenter[1];
                points[i][2] -= rotateCenter[2];
                // Copy
                 x = points[i].ToArray();
                // Rotate
                points[i][0] = m[0][0] * x[0] + m[0][1] * x[1] + m[0][2] * x[2];
                points[i][1] = m[1][0] * x[0] + m[1][1] * x[1] + m[1][2] * x[2];
                points[i][2] = m[2][0] * x[0] + m[2][1] * x[1] + m[2][2] * x[2];
                // Translate to rotation center
                points[i][0] += rotateCenter[0];
                points[i][1] += rotateCenter[1];
                points[i][2] += rotateCenter[2];
            }
        }
        private static double[][] RotationMatrix(double[] rotateAxis, double rotateAngle)
        {
            //https://stackoverflow.com/questions/6721544/circular-rotation-around-an-arbitrary-axis
            //https://en.wikipedia.org/wiki/Rotation_matrix#Rotation_matrix_from_axis_and_angle
            double[][] m = new double[3][];
            m[0] = new double[3];
            m[1] = new double[3];
            m[2] = new double[3];
            //
            Vec3D u = new Vec3D(rotateAxis);
            u.Normalize();
            //
            double cosPhi = Math.Cos(rotateAngle);
            double sinPhi = Math.Sin(rotateAngle);
            //
            m[0][0] = cosPhi + (Math.Pow(u.X, 2) * (1 - cosPhi));
            m[0][1] = u.X * u.Y * (1 - cosPhi) - u.Z * sinPhi;
            m[0][2] = u.X * u.Z * (1 - cosPhi) + u.Y * sinPhi;
            //
            m[1][0] = u.Y * u.X * (1 - cosPhi) + u.Z * sinPhi;
            m[1][1] = cosPhi + (Math.Pow(u.Y, 2) * (1 - cosPhi));
            m[1][2] = u.Y * u.Z * (1 - cosPhi) - u.X * sinPhi;
            //
            m[2][0] = u.Z * u.X * (1 - cosPhi) - u.Y * sinPhi;
            m[2][1] = u.Z * u.Y * (1 - cosPhi) + u.X * sinPhi;
            m[2][2] = cosPhi + (Math.Pow(u.Z, 2) * (1 - cosPhi));
            //
            return m;
        }
        //
        public string[] MirrorParts(string[] partNames, double[] mirrorPoint, double[] mirrorDirection, bool copy,
                                    ICollection<string> reservedPartNames, HashSet<int> reservedPartIds)
        {
            string[] mirroredPartNames = partNames.ToArray();
            //
            if (copy)
            {
                FeMesh mesh = this.DeepCopy();
                // Copy parts and get their names
                mirroredPartNames = AddPartsFromMesh(mesh, mirroredPartNames, reservedPartNames, reservedPartIds);
            }
            //
            HashSet<int> nodeLabels = new HashSet<int>();
            HashSet<int> elementLabels = new HashSet<int>();
            foreach (var partName in mirroredPartNames)
            {
                nodeLabels.UnionWith(_parts[partName].NodeLabels);
                elementLabels.UnionWith(_parts[partName].Labels);
            }
            // Mirror nodes
            FeNode node;
            Vec3D mp = new Vec3D(mirrorPoint);
            Vec3D normal = new Vec3D(mirrorDirection);
            normal.Normalize();
            foreach (var nodeId in nodeLabels)
            {
                node = _nodes[nodeId];
                node.Mirror(mp, normal);
                _nodes[nodeId] = node;
            }
            // Mirror elements
            foreach (var elementId in elementLabels) _elements[elementId].Mirror();
            // Update edge lengths and face areas
            BasePart part;
            List<FeElement1D> edgeElements;
            HashSet<int> vertexNodeIds;
            foreach (var partName in mirroredPartNames)
            {
                part = _parts[partName];
                edgeElements = new List<FeElement1D>(GetLineElementsFromEdges(part));
                vertexNodeIds = new HashSet<int>(part.Visualization.VertexNodeIds);
                // Extract visualization
                ExtractPartVisualization(part, part is GeometryPart gp && gp.IsCADPart, Globals.EdgeAngle);
                // Keep existing edges
                ConvertLineFeElementsToEdges(edgeElements, new string[] { part.Name }, vertexNodeIds);
                // Recompute the areas and lengths
                ComputeEdgeLengths(part);
                ComputeFaceAreas(part);
            }
            // Update node sets
            foreach (var entry in _nodeSets) UpdateNodeSetCenterOfGravity(entry.Value);
            // Update reference points
            foreach (var entry in _referencePoints) UpdateReferencePoint(entry.Value);
            // Update bounding box
            ComputeBoundingBox();
            //
            ComputeVolumeArea();
            // Update visibility
            if (copy) return mirroredPartNames;
            else return null;
        }
        /// <summary>
        /// Fits the mesh of a part mirrored from another cell to the geometry part it now stands for: its model edges
        /// are kept where they lie on an edge of the geometry part, which drops an edge the mirrored cell carried but
        /// this one does not and joins the faces it divided, and its faces and edges are numbered as the geometry
        /// part numbers them, so that a selection on the geometry reaches the same faces of the mesh.
        /// </summary>
        public void FitPartToGeometryPart(BasePart part, BasePart geometryPart, FeMesh geometry)
        {
            VisualizationData geometryVis = geometryPart.Visualization;
            double tolerance = 2E-3 * geometryPart.BoundingBox.GetDiagonal();
            // The edges and the faces of the geometry part
            List<double[][][]> geometryEdges = new List<double[][][]>();
            List<double> geometryEdgeTolerances = new List<double>();
            List<double> geometryEdgeCurvatures = new List<double>();
            for (int edgeId = 0; edgeId < geometryVis.EdgeCellIdsByEdge.Length; edgeId++)
            {
                int[][] edgeCells = geometryVis.EdgeCellIdsByEdge[edgeId].Select(id => geometryVis.EdgeCells[id]).ToArray();
                geometryEdges.Add(edgeCells.Select(cell => new double[][] { geometry.Nodes[cell[0]].Coor,
                                                                            geometry.Nodes[cell[1]].Coor })
                                           .ToArray());
                // A curved edge is drawn by chords, which sag off the curve by up to the curvature times the square
                // of the chord length over 8
                Dictionary<int, List<int[]>> nodeIdCells = new Dictionary<int, List<int[]>>();
                foreach (var cell in edgeCells)
                {
                    foreach (var nodeId in cell)
                    {
                        List<int[]> cells;
                        if (!nodeIdCells.TryGetValue(nodeId, out cells))
                        {
                            cells = new List<int[]>();
                            nodeIdCells.Add(nodeId, cells);
                        }
                        cells.Add(cell);
                    }
                }
                double curvature = 0;
                double sag = 0;
                foreach (var entry in nodeIdCells)
                {
                    if (entry.Value.Count != 2) continue;
                    Vec3D node = new Vec3D(geometry.Nodes[entry.Key].Coor);
                    Vec3D[] directions = entry.Value.Select(cell => new Vec3D(geometry.Nodes[cell[0] == entry.Key ?
                                                                                              cell[1] : cell[0]].Coor) - node)
                                                    .ToArray();
                    double length0 = directions[0].Len;
                    double length1 = directions[1].Len;
                    if (length0 == 0 || length1 == 0) continue;
                    double cos = Vec3D.DotProduct(directions[0], directions[1]) / (length0 * length1);
                    double angle = Math.PI - Math.Acos(Math.Max(-1, Math.Min(1, cos)));
                    double nodeCurvature = 2 * angle / (length0 + length1);
                    curvature = Math.Max(curvature, nodeCurvature);
                    sag = Math.Max(sag, nodeCurvature * Math.Pow(Math.Max(length0, length1), 2) / 8);
                }
                geometryEdgeTolerances.Add(tolerance + 2 * sag);
                geometryEdgeCurvatures.Add(curvature);
            }
            List<double[][][]> geometryFaces = new List<double[][][]>();
            for (int faceId = 0; faceId < geometryVis.CellIdsByFace.Length; faceId++)
            {
                geometryFaces.Add(geometryVis.CellIdsByFace[faceId]
                                             .Select(id => geometryVis.Cells[id].Take(3)
                                                                                .Select(nodeId => geometry.Nodes[nodeId].Coor)
                                                                                .ToArray())
                                             .ToArray());
            }
            // A mesh edge lies on a geometry edge when the end nodes of its cells lie on the curve and the middles of its
            // cells, the midside nodes among them, no further off than a chord of that curve sags
            Func<VisualizationData, int, int> getGeometryEdgeId = (edgeVis, edgeId) =>
            {
                int[][] edgeCells = edgeVis.EdgeCellIdsByEdge[edgeId].Select(id => edgeVis.EdgeCells[id]).ToArray();
                int[] nodeIds = edgeCells.SelectMany(cell => cell.Take(2)).Distinct().ToArray();
                int bestId = -1;
                double bestDistance = double.MaxValue;
                for (int i = 0; i < geometryEdges.Count; i++)
                {
                    double distance = 0;
                    foreach (var nodeId in nodeIds)
                    {
                        distance = Math.Max(distance, SweepSymmetry.DistanceToSegments(_nodes[nodeId].Coor, geometryEdges[i]));
                        if (distance > geometryEdgeTolerances[i]) break;
                    }
                    if (distance > geometryEdgeTolerances[i]) continue;
                    //
                    bool onEdge = true;
                    foreach (var cell in edgeCells)
                    {
                        double length = (new Vec3D(_nodes[cell[1]].Coor) - new Vec3D(_nodes[cell[0]].Coor)).Len;
                        double cellTolerance = geometryEdgeTolerances[i] + 0.2 * geometryEdgeCurvatures[i] * length * length;
                        IEnumerable<double[]> middles = new double[][] { GetMidpoint(cell[0], cell[1]) }
                                                        .Concat(cell.Skip(2).Select(nodeId => _nodes[nodeId].Coor));
                        if (middles.Any(middle => SweepSymmetry.DistanceToSegments(middle, geometryEdges[i]) > cellTolerance))
                        {
                            onEdge = false;
                            break;
                        }
                    }
                    if (onEdge && distance < bestDistance) { bestDistance = distance; bestId = i; }
                }
                return bestId;
            };
            // The model edges of the mesh that lie on an edge of the geometry part
            VisualizationData vis = part.Visualization;
            List<FeElement1D> edgeElements = new List<FeElement1D>();
            HashSet<int> vertexNodeIds = new HashSet<int>();
            for (int edgeId = 0; edgeId < vis.EdgeCellIdsByEdge.Length; edgeId++)
            {
                int[] edgeCellIds = vis.EdgeCellIdsByEdge[edgeId];
                if (edgeCellIds.Length == 0) continue;
                if (getGeometryEdgeId(vis, edgeId) < 0) continue;
                //
                foreach (var edgeCellId in edgeCellIds)
                    edgeElements.Add(new LinearBeamElement(edgeElements.Count, vis.EdgeCells[edgeCellId]));
                vertexNodeIds.UnionWith(vis.GetVertexNodeIdsForEdgeId(edgeId));
            }
            ExtractPartVisualization(part, false, Globals.EdgeAngle);
            ConvertLineFeElementsToEdges(edgeElements, new string[] { part.Name }, vertexNodeIds);
            // The faces in the order of the geometry part
            vis = part.Visualization;
            Dictionary<int, HashSet<int>> faceIdNodeIds = vis.GetSurfaceIdNodeIds();
            // A face is paired with the geometry face its nodes and the middles of its cells lie on best, the pairs being
            // made one to one from the closest. The middle of a single cell of a coarse mesh on a curved face can lie
            // nearer to a neighbouring face, so no one sample decides
            List<Tuple<double, int, int>> pairs = new List<Tuple<double, int, int>>();
            for (int faceId = 0; faceId < vis.CellIdsByFace.Length; faceId++)
            {
                int[] cellIds = vis.CellIdsByFace[faceId];
                List<double[]> samples = new List<double[]>();
                int step = Math.Max(1, cellIds.Length / 50);
                for (int i = 0; i < cellIds.Length; i += step)
                {
                    int[] cell = vis.Cells[cellIds[i]];
                    samples.Add(GetMidpoint(cell));
                    samples.AddRange(cell.Select(nodeId => _nodes[nodeId].Coor));
                }
                for (int i = 0; i < geometryFaces.Count; i++)
                {
                    double sum = 0;
                    foreach (var sample in samples)
                    {
                        double distance = double.MaxValue;
                        foreach (var triangle in geometryFaces[i])
                            distance = Math.Min(distance, SweepSymmetry.DistanceToTriangle(sample, triangle[0], triangle[1],
                                                                                          triangle[2]));
                        sum += distance;
                    }
                    pairs.Add(new Tuple<double, int, int>(sum / samples.Count, faceId, i));
                }
            }
            Dictionary<int, HashSet<int>> surfaceIdNodeIds = new Dictionary<int, HashSet<int>>();
            HashSet<int> pairedFaceIds = new HashSet<int>();
            foreach (var pair in pairs.OrderBy(pair => pair.Item1))
            {
                if (pairedFaceIds.Contains(pair.Item2) || surfaceIdNodeIds.ContainsKey(pair.Item3)) continue;
                pairedFaceIds.Add(pair.Item2);
                surfaceIdNodeIds.Add(pair.Item3, new HashSet<int>(faceIdNodeIds[pair.Item2]));
            }
            if (surfaceIdNodeIds.Count != vis.CellIdsByFace.Length || surfaceIdNodeIds.Count != geometryFaces.Count)
            {
                // The faces of the part the mirrored mesh does not reach, named the way the interface names them
                string missingSurfaces = string.Join(", ", Enumerable.Range(0, geometryFaces.Count)
                                                                     .Where(id => !surfaceIdNodeIds.ContainsKey(id))
                                                                     .Select(id => "surface " + (id + 1) + " of " +
                                                                                   geometryPart.Name));
                throw new CaeException("The mesh mirrored onto the part " + geometryPart.Name + " does not have the faces " +
                                       "of the part: its " + vis.CellIdsByFace.Length + " faces lie on " +
                                       surfaceIdNodeIds.Count + " of the " + geometryFaces.Count + " faces of the " +
                                       "part" + (missingSurfaces.Length > 0 ? ", and it misses " + missingSurfaces : "") +
                                       ". Set the symmetry of the sweep mesh setup item to Off.");
            }
            RenumberVisualizationSurfaces(part, surfaceIdNodeIds);
            if (geometryVis.FaceKernelIds != null && geometryVis.FaceKernelIds.Length == vis.CellIdsByFace.Length)
                vis.FaceKernelIds = geometryVis.FaceKernelIds.ToArray();
            // The edges in the order of the geometry part
            Dictionary<int, HashSet<int>> edgeIdNodeIds = new Dictionary<int, HashSet<int>>();
            for (int edgeId = 0; edgeId < vis.EdgeCellIdsByEdge.Length; edgeId++)
            {
                int geometryEdgeId = getGeometryEdgeId(vis, edgeId);
                if (geometryEdgeId < 0) continue;
                HashSet<int> nodeIds;
                if (!edgeIdNodeIds.TryGetValue(geometryEdgeId, out nodeIds))
                {
                    nodeIds = new HashSet<int>();
                    edgeIdNodeIds.Add(geometryEdgeId, nodeIds);
                }
                nodeIds.UnionWith(vis.GetNodeIdsForEdgeId(edgeId));
            }
            RenumberPartVisualizationEdges(part, edgeIdNodeIds);
            if (geometryVis.EdgeKernelIds != null && geometryVis.EdgeKernelIds.Length == vis.EdgeCellIdsByEdge.Length)
                vis.EdgeKernelIds = geometryVis.EdgeKernelIds.ToArray();
            //
            ComputeEdgeLengths(part);
            ComputeFaceAreas(part);
        }
        private double[] GetMidpoint(params int[] nodeIds)
        {
            double[] midpoint = new double[3];
            foreach (var nodeId in nodeIds)
            {
                double[] coor = _nodes[nodeId].Coor;
                for (int i = 0; i < 3; i++) midpoint[i] += coor[i] / nodeIds.Length;
            }
            return midpoint;
        }
        public static void MirrorPoint(double[] point, double[] mirrorPoint, double[] mirrorDirection)
        {
            double[][] mirror = new double[][] { point };
            MirrorPoints(mirror, mirrorPoint, mirrorDirection);
        }
        public static void MirrorPoints(double[][] points, double[] mirrorPoint, double[] mirrorDirection)
        {
            double d;
            Vec3D x;
            Vec3D p = new Vec3D(mirrorPoint);
            Vec3D n = new Vec3D(mirrorDirection);
            n.Normalize();
            //
            for (int i = 0; i < points.Length; i++)
            {
                x = new Vec3D(points[i]);
                d = Vec3D.DotProduct(x - p, n);
                points[i] = new Vec3D(x - 2 * d * n).Coor;
            }
        }
        //
        public void ScaleAllParts(double scale)
        {
            string[] partNames = _parts.Keys.ToArray();
            double[] scaleCenter = new double[] { 0, 0, 0 };
            double[] scaleFactors = new double[] { scale, scale, scale };
            //
            ScaleParts(partNames, scaleCenter, scaleFactors, false, null, null);
        }
        public string[] ScaleParts(string[] partNames, double[] scaleCenter, double[] scaleFactors, bool copy,
                                   ICollection<string> reservedPartNames, HashSet<int> reservedPartIds)
        {
            string[] scaledPartNames = partNames.ToArray();
            //
            if (copy)
            {
                FeMesh mesh = this.DeepCopy();
                scaledPartNames = AddPartsFromMesh(mesh, scaledPartNames, reservedPartNames, reservedPartIds);
            }
            //
            HashSet<int> nodeLabels = new HashSet<int>();
            foreach (var partName in scaledPartNames) nodeLabels.UnionWith(_parts[partName].NodeLabels);
            // Scale nodes
            FeNode node;
            Vec3D sc = new Vec3D(scaleCenter);
            foreach (var nodeId in nodeLabels)
            {
                node = _nodes[nodeId];
                node.Scale(sc, scaleFactors);
                _nodes[nodeId] = node;
            }
            // Update edge lengths and face areas
            BasePart part;
            foreach (var partName in scaledPartNames)
            {
                part = _parts[partName];
                // Recompute the areas and lengths
                ComputeEdgeLengths(part);
                ComputeFaceAreas(part);
            }
            // Update node sets
            foreach (var entry in _nodeSets) UpdateNodeSetCenterOfGravity(entry.Value);
            // Update reference points
            foreach (var entry in _referencePoints) UpdateReferencePoint(entry.Value);
            // Update bounding box
            ComputeBoundingBox();
            //
            ComputeVolumeArea();
            // Update visibility
            if (copy) return scaledPartNames;
            else return null;
        }
        public static void ScalePoint(double[] point, double[] scaleCenter, double[] scaleFactors)
        {
            double[][] scaled = new double[][] { point };
            ScalePoints(scaled, scaleCenter, scaleFactors);
        }
        public static void ScalePoints(double[][] points, double[] scaleCenter, double[] scaleFactors)
        {
            for (int i = 0; i < points.Length; i++)
            {
                points[i][0] = scaleCenter[0] + (points[i][0] - scaleCenter[0]) * scaleFactors[0];
                points[i][1] = scaleCenter[1] + (points[i][1] - scaleCenter[1]) * scaleFactors[1];
                points[i][2] = scaleCenter[2] + (points[i][2] - scaleCenter[2]) * scaleFactors[2];
            }
        }
        // Tools
        public string[] CreatePrismaticBoundaryLayer(int[] geometrySurfaceIds, double thickness, bool preview,
                                                     out FeNode[] inPressedNodes)
        {
            inPressedNodes = null;
            // The new nodes are numbered above the node ids of the reference points
            _maxNodeId = GetMaxNodeIdWithReferencePoints();
            // GeometryId = itemId * 100000 + typeId * 10000 + partId
            List<string> errors = new List<string>();
            int cellId;
            int partId;
            int[] cell;
            int[] surfaceCellIds;
            int[] itemTypePartIds;
            Vec3D normal;
            MeshPart part;
            VisualizationData vis;           
            List<Vec3D> normalsList;
            Dictionary<int, List<Vec3D>> nodeIdNormals;
            HashSet<int> surfaceIds;
            Dictionary<int, HashSet<int>> partIdSelectedSurfaceIds = new Dictionary<int, HashSet<int>>();
            // Get surface ids by part
            foreach (var geometrySurfaceId in geometrySurfaceIds)
            {
                itemTypePartIds = GetItemTypePartIdsFromGeometryId(geometrySurfaceId);
                // Use only solid geometry surface ids
                if (itemTypePartIds[1] == (int)GeometryType.SolidSurface)
                {
                    if (partIdSelectedSurfaceIds.TryGetValue(itemTypePartIds[2], out surfaceIds))
                        surfaceIds.Add(itemTypePartIds[0]);
                    else partIdSelectedSurfaceIds.Add(itemTypePartIds[2], new HashSet<int>() { itemTypePartIds[0] });
                }
            }
            //
            HashSet<int[]> modifiedCells;
            Dictionary<int, HashSet<int>> edgeIdNodeIds;
            Dictionary<int, HashSet<int>> surfaceIdNodeIds;
            HashSet<int> nodeSurfaceIds;
            Dictionary<int, HashSet<int>> nodeIdSelectedSurfaceIds;
            // Create new layer for each part
            foreach (var partIdSelectedSurfaceIdEntry in partIdSelectedSurfaceIds)
            {
                modifiedCells = new HashSet<int[]>();
                nodeIdSelectedSurfaceIds = new Dictionary<int, HashSet<int>>();
                nodeIdNormals = new Dictionary<int, List<Vec3D>>();
                //
                partId = partIdSelectedSurfaceIdEntry.Key;
                part = (MeshPart)GetPartFromId(partId);
                if (part == null) continue;
                if (part.PartType == PartType.Solid)
                {
                    vis = part.Visualization;
                    edgeIdNodeIds = vis.GetEdgeIdNodeIds();
                    surfaceIdNodeIds = vis.GetSurfaceIdNodeIds();
                    // Check that all selected surfaces are connected over edge                                                     
                    if (partIdSelectedSurfaceIdEntry.Value.Count > 1)
                    {
                        bool connected = vis.AreSurfacesConnected(partIdSelectedSurfaceIdEntry.Value.ToArray());
                        //
                        if (!connected)
                        {
                            string partName = GetPartNamesFromPartIds(new int[] { partIdSelectedSurfaceIdEntry.Key })[0];
                            errors.Add("The surfaces selected on part '" + partName + "' are not connected." +
                                       " Boundary layer cannot be created.");
                            continue;
                        }
                    }                    
                    // Collect all node normals                                                                                     
                    foreach (var surfaceId in partIdSelectedSurfaceIdEntry.Value)
                    {
                        surfaceCellIds = vis.CellIdsByFace[surfaceId];
                        foreach (var surfaceCellId in surfaceCellIds)
                        {
                            cell = vis.Cells[surfaceCellId];
                            cellId = vis.CellIds[surfaceCellId];
                            modifiedCells.Add(cell);
                            normal = -1 * new Vec3D(ComputeNormalFromFaceCellIndices(cell).Coor);// only first three nodes are used
                            //
                            foreach (var nodeId in cell)
                            {
                                if (nodeIdNormals.TryGetValue(nodeId, out normalsList)) normalsList.Add(normal);
                                else nodeIdNormals.Add(nodeId, new List<Vec3D>() { normal });
                                // Save surface id for each node - edge and vertex nodes can have multiple surface ids
                                if (nodeIdSelectedSurfaceIds.TryGetValue(nodeId, out nodeSurfaceIds))
                                    nodeSurfaceIds.Add(surfaceId);
                                else nodeIdSelectedSurfaceIds.Add(nodeId, new HashSet<int>() { surfaceId });
                            }
                        }
                    }
                    // Collect nodeIds and compute their average normals                                                            
                    int count = 0;
                    int[] nodeIds = new int[nodeIdNormals.Count];
                    Vec3D[] normals = new Vec3D[nodeIdNormals.Count];
                    Vec3D[] allNodeNormals;
                    List<FeNode> inPressedNodesList = new List<FeNode>();
                    double alpha;
                    double maxAlpha;
                    double factor;
                    foreach (var entry in nodeIdNormals)
                    {
                        maxAlpha = 0;
                        allNodeNormals = entry.Value.ToArray();
                        for (int i = 0; i < allNodeNormals.Length - 1; i++)
                        {
                            for (int j = i + 1; j < allNodeNormals.Length; j++)
                            {
                                alpha = Math.Abs(Vec3D.DotProduct(allNodeNormals[i], allNodeNormals[j]));
                                alpha = alpha > 1 ? 1 : Math.Acos(alpha);
                                if (alpha > maxAlpha) maxAlpha = alpha;
                            }
                        }
                        factor = Math.Abs(Math.Cos(maxAlpha / 2));
                        factor = factor < 0.001 ? 1 : 1 / factor;
                        //
                        nodeIds[count] = entry.Key;
                        //
                        normal = new Vec3D();
                        foreach (var nodeNormal in entry.Value) normal += nodeNormal;
                        //normals[count] = normal * (1.0 / entry.Value.Count());
                        normal.Normalize();
                        normals[count] = normal * factor;
                        count++;
                    }
                    // Add new nodes pressed-into the part                                                                          
                    int oldNodeId;
                    FeNode node;
                    Vec3D newPosition;
                    Dictionary<int, int> oldNewNodeIds = new Dictionary<int, int>();
                    for (int i = 0; i < nodeIds.Length; i++)
                    {
                        _maxNodeId++;
                        oldNodeId = nodeIds[i];
                        newPosition = new Vec3D(_nodes[oldNodeId].Coor) + thickness * normals[i];
                        node = new FeNode(_maxNodeId, newPosition.Coor);
                        inPressedNodesList.Add(node);
                        oldNewNodeIds.Add(oldNodeId, node.Id);
                    }
                    inPressedNodes = inPressedNodesList.ToArray();
                    if (preview) return errors.ToArray();
                    // Add inPressed nodes to the mesh
                    foreach (var inPressedNode in inPressedNodesList)
                    {
                        _nodes.Add(inPressedNode.Id, inPressedNode);
                    }
                    // Replace old element nodes for the nodes pressed-into the part                                                
                    HashSet<int> modifiedElementNodeIds = new HashSet<int>();
                    int newNodeId;
                    FeElement element;
                    foreach (var entry in _elements)
                    {
                        element = entry.Value;
                        if (element.PartId == part.PartId)
                        {
                            modifiedElementNodeIds.Clear();
                            for (int i = 0; i < element.NodeIds.Length; i++)
                            {
                                if (oldNewNodeIds.TryGetValue(element.NodeIds[i], out newNodeId))
                                {
                                    element.NodeIds[i] = newNodeId;
                                    modifiedElementNodeIds.Add(newNodeId);
                                }
                            }
                            if (element.NodeIds.Length >= 10 && modifiedElementNodeIds.Count > 0)
                            {
                                RepositionMidNodes(element, modifiedElementNodeIds);
                            }
                        }
                    }
                    // Create and add new wedge elements                                                                            
                    FeElement3D element3D;
                    Dictionary<int, FeElement> newElements = new Dictionary<int, FeElement>();
                    List<int[]> newElementCells = new List<int[]>();
                    int[] elNodeIds;
                    HashSet<Type> newElementTypes = new HashSet<Type>();
                    FeNode midNode;
                    Dictionary<(int, int), FeNode> midNodes = new Dictionary<(int, int), FeNode>();
                    foreach (var modifiedCell in modifiedCells)
                    {
                        _maxElementId++;
                        if (modifiedCell.Length == 3)
                        {
                            // Linear wedge element
                            elNodeIds = new int[6];
                            elNodeIds[0] = oldNewNodeIds[modifiedCell[0]];
                            elNodeIds[1] = oldNewNodeIds[modifiedCell[1]];
                            elNodeIds[2] = oldNewNodeIds[modifiedCell[2]];
                            elNodeIds[3] = modifiedCell[0];
                            elNodeIds[4] = modifiedCell[1];
                            elNodeIds[5] = modifiedCell[2];
                            element3D = new LinearWedgeElement(_maxElementId, partId, elNodeIds);
                        }
                        else if (modifiedCell.Length == 4)
                        {
                            // Linear hexahedron element
                            elNodeIds = new int[8];
                            elNodeIds[0] = oldNewNodeIds[modifiedCell[0]];
                            elNodeIds[1] = oldNewNodeIds[modifiedCell[1]];
                            elNodeIds[2] = oldNewNodeIds[modifiedCell[2]];
                            elNodeIds[3] = oldNewNodeIds[modifiedCell[3]];
                            elNodeIds[4] = modifiedCell[0];
                            elNodeIds[5] = modifiedCell[1];
                            elNodeIds[6] = modifiedCell[2];
                            elNodeIds[7] = modifiedCell[3];
                            element3D = new LinearHexaElement(_maxElementId, partId, elNodeIds);
                        }
                        else if (modifiedCell.Length == 6)
                        {
                            // Parabolic wedge element
                            elNodeIds = new int[15];
                            elNodeIds[0] = oldNewNodeIds[modifiedCell[0]];
                            elNodeIds[1] = oldNewNodeIds[modifiedCell[1]];
                            elNodeIds[2] = oldNewNodeIds[modifiedCell[2]];
                            elNodeIds[3] = modifiedCell[0];
                            elNodeIds[4] = modifiedCell[1];
                            elNodeIds[5] = modifiedCell[2];
                            elNodeIds[6] = oldNewNodeIds[modifiedCell[3]];
                            elNodeIds[7] = oldNewNodeIds[modifiedCell[4]];
                            elNodeIds[8] = oldNewNodeIds[modifiedCell[5]];
                            elNodeIds[9] = modifiedCell[3];
                            elNodeIds[10] = modifiedCell[4];
                            elNodeIds[11] = modifiedCell[5];
                            midNode = GetOrCreateMidNode(_nodes[elNodeIds[0]], _nodes[elNodeIds[3]],
                                                         ref midNodes, ref _maxNodeId);
                            elNodeIds[12] = midNode.Id;
                            midNode = GetOrCreateMidNode(_nodes[elNodeIds[1]], _nodes[elNodeIds[4]],
                                                         ref midNodes, ref _maxNodeId);
                            elNodeIds[13] = midNode.Id;
                            midNode = GetOrCreateMidNode(_nodes[elNodeIds[2]], _nodes[elNodeIds[5]],
                                                         ref midNodes, ref _maxNodeId);
                            elNodeIds[14] = midNode.Id;
                            //
                            element3D = new ParabolicWedgeElement(_maxElementId, partId, elNodeIds);
                        }
                        else if (modifiedCell.Length == 8)
                        {
                            // Parabolic wedge element
                            elNodeIds = new int[20];
                            elNodeIds[0] = oldNewNodeIds[modifiedCell[0]];
                            elNodeIds[1] = oldNewNodeIds[modifiedCell[1]];
                            elNodeIds[2] = oldNewNodeIds[modifiedCell[2]];
                            elNodeIds[3] = oldNewNodeIds[modifiedCell[3]];
                            elNodeIds[4] = modifiedCell[0];
                            elNodeIds[5] = modifiedCell[1];
                            elNodeIds[6] = modifiedCell[2];
                            elNodeIds[7] = modifiedCell[3];

                            elNodeIds[8] = oldNewNodeIds[modifiedCell[4]];
                            elNodeIds[9] = oldNewNodeIds[modifiedCell[5]];
                            elNodeIds[10] = oldNewNodeIds[modifiedCell[6]];
                            elNodeIds[11] = oldNewNodeIds[modifiedCell[7]];

                            elNodeIds[12] = modifiedCell[4];
                            elNodeIds[13] = modifiedCell[5];
                            elNodeIds[14] = modifiedCell[6];
                            elNodeIds[15] = modifiedCell[7];

                            midNode = GetOrCreateMidNode(_nodes[elNodeIds[0]], _nodes[elNodeIds[4]],
                                                         ref midNodes, ref _maxNodeId);
                            elNodeIds[16] = midNode.Id;
                            midNode = GetOrCreateMidNode(_nodes[elNodeIds[1]], _nodes[elNodeIds[5]],
                                                         ref midNodes, ref _maxNodeId);
                            elNodeIds[17] = midNode.Id;
                            midNode = GetOrCreateMidNode(_nodes[elNodeIds[2]], _nodes[elNodeIds[6]],
                                                         ref midNodes, ref _maxNodeId);
                            elNodeIds[18] = midNode.Id;
                            midNode = GetOrCreateMidNode(_nodes[elNodeIds[3]], _nodes[elNodeIds[7]],
                                                         ref midNodes, ref _maxNodeId);
                            elNodeIds[19] = midNode.Id;
                            //
                            element3D = new ParabolicHexaElement(_maxElementId, partId, elNodeIds);
                        }
                        else throw new NotSupportedException();
                        // Add elements
                        newElements.Add(element3D.Id, element3D);
                        _elements.Add(element3D.Id, element3D);
                        newElementTypes.Add(element3D.GetType());
                    }
                    // Add mid nodes to the nodes collection
                    foreach (var entry in midNodes) _nodes.Add(entry.Value.Id, entry.Value);

                    //

                    // Find outside node ids of all selected surfaces                                                               
                    Dictionary<int, int[]> edgeIdEdgeCount = new Dictionary<int, int[]>();
                    int[] edgeCount;
                    HashSet<int> selectedEdgeIds = new HashSet<int>();
                    foreach (var surfaceId in partIdSelectedSurfaceIdEntry.Value)
                    {
                        foreach (var edgeId in vis.FaceEdgeIds[surfaceId])
                        {
                            if (edgeIdEdgeCount.TryGetValue(edgeId, out edgeCount)) edgeCount[0]++;
                            else edgeIdEdgeCount.Add(edgeId, new int[] { 1 });
                            //
                            selectedEdgeIds.Add(edgeId);
                        }
                    }
                    HashSet<int> outsideNodeIds = new HashSet<int>();
                    foreach (var entry in edgeIdEdgeCount)
                    {
                        if (entry.Value[0] == 1)
                        {
                            foreach (var edgeCellId in vis.EdgeCellIdsByEdge[entry.Key])
                                outsideNodeIds.UnionWith(vis.EdgeCells[edgeCellId]);
                        }
                    }
                    //
                    int[] neighbouringNodeIds;
                    List<Tuple<int, int>> neighSurfIdsCount;
                    Dictionary<int, List<Tuple<int, int>>> outsideNodeIdNeighSurfId = 
                        new Dictionary<int, List<Tuple<int, int>>>();
                    for (int i = 0; i < vis.CellIdsByFace.Length; i++)
                    {
                        // Skip selected surfaces
                        if (!partIdSelectedSurfaceIdEntry.Value.Contains(i))
                        {
                            // Get common nodes
                            neighbouringNodeIds = surfaceIdNodeIds[i].Intersect(outsideNodeIds).ToArray();
                            foreach (var neighNodeId in neighbouringNodeIds)
                            {
                                if (outsideNodeIdNeighSurfId.TryGetValue(neighNodeId, out neighSurfIdsCount))
                                    neighSurfIdsCount.Add(new Tuple<int, int>(i, neighbouringNodeIds.Length));
                                else
                                {
                                    neighSurfIdsCount = new List<Tuple<int, int>>();
                                    neighSurfIdsCount.Add(new Tuple<int, int>(i, neighbouringNodeIds.Length));
                                    outsideNodeIdNeighSurfId.Add(neighNodeId, neighSurfIdsCount);
                                }
                            }
                        }
                    }
                    // Modify the existing edge and surface node ids for the visualization extraction                               
                    // Add new node ids or remove old id from appropriate surfaces and edges
                    HashSet<int> allVertexNodes = new HashSet<int>(vis.VertexNodeIds);
                    int[] sortedNodeIds;
                    HashSet<int> newNodeIds = new HashSet<int>();
                    CompareIntArray comparer = new CompareIntArray();
                    HashSet<int[]> newEdgeNodeIds = new HashSet<int[]>(comparer);
                    Dictionary<int, HashSet<int>> neighEdgeNodeIds = new Dictionary<int, HashSet<int>>();
                    foreach (var nodeId in outsideNodeIds)
                    {
                        // The node lies on the selected surface - edge or vertex node
                        // Edge or vertex node: add it to the neighbouring surfaces
                        // Vertex node: add it to the neighbouring edge
                        newNodeId = oldNewNodeIds[nodeId];
                        // It is a vertex node
                        if (allVertexNodes.Contains(nodeId))
                        {
                            // Correct EDGES
                            // Count the neighbouring edges connected to the vertex
                            neighEdgeNodeIds.Clear();
                            foreach (var entry in edgeIdNodeIds)
                            {
                                // Neighbouring edge is not on selected edge
                                if (selectedEdgeIds.Contains(entry.Key)) continue;
                                //
                                if (entry.Value.Contains(nodeId)) neighEdgeNodeIds.Add(entry.Key, entry.Value);
                            }
                            //
                            foreach (var entry in neighEdgeNodeIds)
                            {
                                // Only one not selected edge is connected to the vertex
                                if (neighEdgeNodeIds.Count == 1)
                                {
                                    // Add node
                                    entry.Value.Add(newNodeId);
                                    // Add midside node
                                    if (midNodes.Count > 0) entry.Value.Add(midNodes[(nodeId, newNodeId)].Id);
                                }
                                // More than only one not selected edge is connected to the vertex
                                // -> create new vertex and new edge
                                else if (neighEdgeNodeIds.Count > 1)
                                {
                                    // Add node
                                    entry.Value.Add(newNodeId);
                                    // Remove the old node from the edge
                                    entry.Value.Remove(nodeId);
                                    // Create and add the new edge
                                    newNodeIds.Clear();
                                    newNodeIds.Add(nodeId);
                                    newNodeIds.Add(newNodeId);
                                    if (midNodes.Count > 0) newNodeIds.Add(midNodes[(nodeId, newNodeId)].Id);
                                    sortedNodeIds = newNodeIds.ToArray();
                                    Array.Sort(sortedNodeIds);
                                    newEdgeNodeIds.Add(sortedNodeIds);
                                }
                            }
                            // Correct SURFACES
                            if (outsideNodeIdNeighSurfId.TryGetValue(nodeId, out neighSurfIdsCount))
                            {
                                foreach (var neighSurfIdCount in neighSurfIdsCount)
                                {
                                    // Selection shares an edge
                                    if (neighSurfIdCount.Item2 > 1)
                                    {
                                        // Add node
                                        surfaceIdNodeIds[neighSurfIdCount.Item1].Add(newNodeId);
                                        // Add midside node - it exists only on element edges
                                        if (midNodes.TryGetValue((nodeId, newNodeId), out node))
                                            surfaceIdNodeIds[neighSurfIdCount.Item1].Add(node.Id);
                                    }
                                    // Selection shares only a node
                                    else if (neighSurfIdCount.Item2 == 1)
                                    {
                                        // Remove the old node from the surface sharing only one node
                                        surfaceIdNodeIds[neighSurfIdCount.Item1].Remove(nodeId);
                                    }
                                }
                            }
                            else if (Debugger.IsAttached) Debugger.Break();
                        }
                        // It is an edge node
                        else
                        {
                            if (outsideNodeIdNeighSurfId.TryGetValue(nodeId, out neighSurfIdsCount))
                            {
                                foreach (var neighSurfIdCount in neighSurfIdsCount)
                                {
                                    // Selection shares an edge
                                    if (neighSurfIdCount.Item2 > 1)
                                    {
                                        // Add node
                                        surfaceIdNodeIds[neighSurfIdCount.Item1].Add(newNodeId);
                                        // Add midside node - it exists only on element edges
                                        if (midNodes.TryGetValue((nodeId, newNodeId), out node))
                                            surfaceIdNodeIds[neighSurfIdCount.Item1].Add(node.Id);
                                    }
                                    // Selection shares only a node
                                    else if (neighSurfIdCount.Item2 == 1) throw new NotSupportedException();
                                }
                            }
                            else if (Debugger.IsAttached) Debugger.Break();
                        }
                    }
                    // Create new visualization 
                    HashSet<int> newPartNodeIds = new HashSet<int>(part.NodeLabels);
                    newPartNodeIds.UnionWith(oldNewNodeIds.Values);
                    foreach (var entry in midNodes) newPartNodeIds.Add(entry.Value.Id);
                    part.NodeLabels = newPartNodeIds.ToArray();
                    Array.Sort(part.NodeLabels);
                    //
                    part.Labels = part.Labels.Union(newElements.Keys).ToArray();
                    Array.Sort(part.Labels);
                    //
                    part.AddElementTypes(newElementTypes.ToArray());
                    part.Visualization.ExtractVisualizationCellsFromElements3D(_elements, part.Labels);
                    // This creates part.Visualization.CellNeighboursOverCellEdge;
                    ExtractEdgesFromShellByAngle(part, -1);
                    // Add new created edges
                    foreach (var edgeNodeIds in newEdgeNodeIds)
                        edgeIdNodeIds.Add(edgeIdNodeIds.Count, new HashSet<int>(edgeNodeIds));
                    // This calls SplitVisualizationEdgesAndFaces(part);
                    ConvertEdgeNodesToEdges(part, edgeIdNodeIds);
                    RenumberVisualizationSurfaces(part, surfaceIdNodeIds);
                    RenumberPartVisualizationEdges(part, edgeIdNodeIds);
                    //
                    ComputeVolumeArea(part);
                }
                else
                {
                    errors.Add("The part '" + part.Name + "' is not a solid part.");
                }
            }
            //
            if (!preview) UpdateNodeIdElementIds();
            //
            return errors.ToArray();
        }
        private void RepositionMidNodes(FeElement element, HashSet<int> modifiedElNodeIds)
        {
            if (modifiedElNodeIds == null) modifiedElNodeIds = new HashSet<int>();
            int[] n = element.NodeIds;
            if (element is ParabolicTetraElement)
            {
                if (!modifiedElNodeIds.Contains(n[4]))
                    _nodes[n[4]] = new FeNode(n[4], GetMidNodeCoor(_nodes[n[0]], _nodes[n[1]]));
                if (!modifiedElNodeIds.Contains(n[5]))
                    _nodes[n[5]] = new FeNode(n[5], GetMidNodeCoor(_nodes[n[1]], _nodes[n[2]]));
                if (!modifiedElNodeIds.Contains(n[6]))
                    _nodes[n[6]] = new FeNode(n[6], GetMidNodeCoor(_nodes[n[2]], _nodes[n[0]]));
                if (!modifiedElNodeIds.Contains(n[7]))
                    _nodes[n[7]] = new FeNode(n[7], GetMidNodeCoor(_nodes[n[0]], _nodes[n[3]]));
                if (!modifiedElNodeIds.Contains(n[8]))
                    _nodes[n[8]] = new FeNode(n[8], GetMidNodeCoor(_nodes[n[1]], _nodes[n[3]]));
                if (!modifiedElNodeIds.Contains(n[9]))
                    _nodes[n[9]] = new FeNode(n[9], GetMidNodeCoor(_nodes[n[2]], _nodes[n[3]]));
            }
            else if (element is ParabolicWedgeElement)
            {
                if (!modifiedElNodeIds.Contains(n[6]))
                    _nodes[n[6]] = new FeNode(n[6], GetMidNodeCoor(_nodes[n[0]], _nodes[n[1]]));
                if (!modifiedElNodeIds.Contains(n[7]))
                    _nodes[n[7]] = new FeNode(n[7], GetMidNodeCoor(_nodes[n[1]], _nodes[n[2]]));
                if (!modifiedElNodeIds.Contains(n[8]))
                    _nodes[n[8]] = new FeNode(n[8], GetMidNodeCoor(_nodes[n[2]], _nodes[n[0]]));
                if (!modifiedElNodeIds.Contains(n[9]))
                    _nodes[n[9]] = new FeNode(n[9], GetMidNodeCoor(_nodes[n[3]], _nodes[n[4]]));
                if (!modifiedElNodeIds.Contains(n[10]))
                    _nodes[n[10]] = new FeNode(n[10], GetMidNodeCoor(_nodes[n[4]], _nodes[n[5]]));
                if (!modifiedElNodeIds.Contains(n[11]))
                    _nodes[n[11]] = new FeNode(n[11], GetMidNodeCoor(_nodes[n[5]], _nodes[n[3]]));
                if (!modifiedElNodeIds.Contains(n[12]))
                    _nodes[n[12]] = new FeNode(n[12], GetMidNodeCoor(_nodes[n[0]], _nodes[n[3]]));
                if (!modifiedElNodeIds.Contains(n[13]))
                    _nodes[n[13]] = new FeNode(n[13], GetMidNodeCoor(_nodes[n[1]], _nodes[n[4]]));
                if (!modifiedElNodeIds.Contains(n[14]))
                    _nodes[n[14]] = new FeNode(n[14], GetMidNodeCoor(_nodes[n[2]], _nodes[n[5]]));
            }
            else if (element is ParabolicHexaElement)
            {
                if (!modifiedElNodeIds.Contains(n[8]))
                    _nodes[n[8]] = new FeNode(n[8], GetMidNodeCoor(_nodes[n[0]], _nodes[n[1]]));
                if (!modifiedElNodeIds.Contains(n[9]))
                    _nodes[n[9]] = new FeNode(n[9], GetMidNodeCoor(_nodes[n[1]], _nodes[n[2]]));
                if (!modifiedElNodeIds.Contains(n[10]))
                    _nodes[n[10]] = new FeNode(n[10], GetMidNodeCoor(_nodes[n[2]], _nodes[n[3]]));
                if (!modifiedElNodeIds.Contains(n[11]))
                    _nodes[n[11]] = new FeNode(n[11], GetMidNodeCoor(_nodes[n[3]], _nodes[n[0]]));
                if (!modifiedElNodeIds.Contains(n[12]))
                    _nodes[n[12]] = new FeNode(n[12], GetMidNodeCoor(_nodes[n[4]], _nodes[n[5]]));
                if (!modifiedElNodeIds.Contains(n[13]))
                    _nodes[n[13]] = new FeNode(n[13], GetMidNodeCoor(_nodes[n[5]], _nodes[n[6]]));
                if (!modifiedElNodeIds.Contains(n[14]))
                    _nodes[n[14]] = new FeNode(n[14], GetMidNodeCoor(_nodes[n[6]], _nodes[n[7]]));
                if (!modifiedElNodeIds.Contains(n[15]))
                    _nodes[n[15]] = new FeNode(n[15], GetMidNodeCoor(_nodes[n[7]], _nodes[n[4]]));
                if (!modifiedElNodeIds.Contains(n[16]))
                    _nodes[n[16]] = new FeNode(n[16], GetMidNodeCoor(_nodes[n[0]], _nodes[n[4]]));
                if (!modifiedElNodeIds.Contains(n[17]))
                    _nodes[n[17]] = new FeNode(n[17], GetMidNodeCoor(_nodes[n[1]], _nodes[n[5]]));
                if (!modifiedElNodeIds.Contains(n[18]))
                    _nodes[n[18]] = new FeNode(n[18], GetMidNodeCoor(_nodes[n[2]], _nodes[n[6]]));
                if (!modifiedElNodeIds.Contains(n[19]))
                    _nodes[n[19]] = new FeNode(n[19], GetMidNodeCoor(_nodes[n[3]], _nodes[n[7]]));
            }
            else throw new NotSupportedException();
        }
        public static string GetThickenShellMeshOrientationError(BasePart part)
        {
            if (part == null || part.PartType != PartType.Shell || part.Visualization == null) return null;
            if (!part.Visualization.HasInconsistentCellOrientation()) return null;
            //
            return "The part " + part.Name + " contains inconsistently oriented faces. The thicken shell mesh " +
                   "offset is measured in the direction of the face normals, so all faces must be oriented " +
                   "consistently. Flip the orientation of the inconsistently oriented faces and try again.";
        }
        public string[] ThickenShellMesh(string[] partNames, Dictionary<int, Vec3D> nodeIdNormal,
                                         double thickness, int numberOfLayers, double offset,
                                         bool preview, out double[][][] connectedEdges)
        {
            List<string> errors = new List<string>();
            // The offset cannot be resolved on a part with inconsistently oriented faces
            string orientationError;
            foreach (string partName in partNames)
            {
                orientationError = GetThickenShellMeshOrientationError(_parts[partName]);
                if (orientationError != null)
                {
                    errors.Add(orientationError);
                    connectedEdges = new double[0][][];
                    return errors.ToArray();
                }
            }
            //
            int elementId;
            int numberOfLayers2 = numberOfLayers * 2;
            int[] nodeIds;
            int[] edgeNodeIds;
            FeElement element;
            BasePart shellPart;
            BasePart solidPart;
            List<double[][]> connectedEdgesList = new List<double[][]>();
            CompareIntArray comparer = new CompareIntArray();
            HashSet<int[]> edgeKeys = new HashSet<int[]>(comparer);
            HashSet<int> newNodeIds = new HashSet<int>();
            Vec3D tmp;
            Vec3D normal;
            //
            int nodeId;
            int elementCount;
            int delta = _maxNodeId + 1;
            int delta2 = 2 * delta;
            FeNode node;
            Dictionary<int, FeNode> newNodes = new Dictionary<int, FeNode>();
            Dictionary<int, FeElement> newElements = new Dictionary<int, FeElement>();
            Dictionary<int, int[]> midNodeIdNeighbours = new Dictionary<int, int[]>();
            FeMesh mesh;
            string[] importedPartNames;
            // New nodes are created for:                  
            //      main layers: nodeId + i * delta2       
            //      mid layers: nodeId + i * delta2 + delta
            foreach (string partName in partNames)
            {
                shellPart = _parts[partName];
                if (shellPart.PartType != PartType.Shell) continue;
                //
                elementCount = 1;
                newNodeIds.Clear();
                newNodes.Clear();
                newElements.Clear();
                edgeKeys.Clear();
                // Create solid elements
                for (int i = 0; i < shellPart.Labels.Length; i++)
                {
                    elementId = shellPart.Labels[i];
                    element = _elements[elementId];
                    // Create solid elements
                    for (int j = 0; j < numberOfLayers; j++)
                    {
                        if (element is LinearTriangleElement)
                        {
                            nodeIds = new int[] { element.NodeIds[0] + j * delta2,
                                                  element.NodeIds[1] + j * delta2,
                                                  element.NodeIds[2] + j * delta2,
                                                  //
                                                  element.NodeIds[0] + (j + 1) * delta2,
                                                  element.NodeIds[1] + (j + 1) * delta2,
                                                  element.NodeIds[2] + (j + 1) * delta2};
                            newNodeIds.UnionWith(nodeIds);
                            newElements.Add(elementCount, new LinearWedgeElement(elementCount, nodeIds));
                        }
                        else if (element is ParabolicTriangleElement)
                        {
                            nodeIds = new int[] { element.NodeIds[0] + j * delta2,
                                                  element.NodeIds[1] + j * delta2,
                                                  element.NodeIds[2] + j * delta2,
                                                  //
                                                  element.NodeIds[0] + (j + 1) * delta2,
                                                  element.NodeIds[1] + (j + 1) * delta2,
                                                  element.NodeIds[2] + (j + 1) * delta2,
                                                  //
                                                  element.NodeIds[3] + j * delta2,
                                                  element.NodeIds[4] + j * delta2,
                                                  element.NodeIds[5] + j * delta2,
                                                  //
                                                  element.NodeIds[3] + (j + 1) * delta2,
                                                  element.NodeIds[4] + (j + 1) * delta2,
                                                  element.NodeIds[5] + (j + 1) * delta2,
                                                  // Mid nodes
                                                  element.NodeIds[0] + j * delta2 + delta,
                                                  element.NodeIds[1] + j * delta2 + delta,
                                                  element.NodeIds[2] + j * delta2 + delta};
                            newNodeIds.UnionWith(nodeIds);
                            newElements.Add(elementCount, new ParabolicWedgeElement(elementCount, nodeIds));
                            //
                            midNodeIdNeighbours[element.NodeIds[3]] = new int[] { element.NodeIds[0], element.NodeIds[1] };
                            midNodeIdNeighbours[element.NodeIds[4]] = new int[] { element.NodeIds[1], element.NodeIds[2] };
                            midNodeIdNeighbours[element.NodeIds[5]] = new int[] { element.NodeIds[2], element.NodeIds[0] };
                        }
                        else if (element is LinearQuadrilateralElement)
                        {
                            nodeIds = new int[] { element.NodeIds[0] + j * delta2,
                                                  element.NodeIds[1] + j * delta2,
                                                  element.NodeIds[2] + j * delta2,
                                                  element.NodeIds[3] + j * delta2,
                                                  //
                                                  element.NodeIds[0] + (j + 1) * delta2,
                                                  element.NodeIds[1] + (j + 1) * delta2,
                                                  element.NodeIds[2] + (j + 1) * delta2,
                                                  element.NodeIds[3] + (j + 1) * delta2};
                            newNodeIds.UnionWith(nodeIds);
                            newElements.Add(elementCount, new LinearHexaElement(elementCount, nodeIds));
                        }
                        else if (element is ParabolicQuadrilateralElement)
                        {
                            nodeIds = new int[] { element.NodeIds[0] + j * delta2,
                                                  element.NodeIds[1] + j * delta2,
                                                  element.NodeIds[2] + j * delta2,
                                                  element.NodeIds[3] + j * delta2,
                                                  //
                                                  element.NodeIds[0] + (j + 1) * delta2,
                                                  element.NodeIds[1] + (j + 1) * delta2,
                                                  element.NodeIds[2] + (j + 1) * delta2,
                                                  element.NodeIds[3] + (j + 1) * delta2,
                                                  //
                                                  element.NodeIds[4] + j * delta2,
                                                  element.NodeIds[5] + j * delta2,
                                                  element.NodeIds[6] + j * delta2,
                                                  element.NodeIds[7] + j * delta2,
                                                  //
                                                  element.NodeIds[4] + (j + 1) * delta2,
                                                  element.NodeIds[5] + (j + 1) * delta2,
                                                  element.NodeIds[6] + (j + 1) * delta2,
                                                  element.NodeIds[7] + (j + 1) * delta2,
                                                  //
                                                  element.NodeIds[0] + j * delta2 + delta,
                                                  element.NodeIds[1] + j * delta2 + delta,
                                                  element.NodeIds[2] + j * delta2 + delta,
                                                  element.NodeIds[3] + j * delta2 + delta};
                            newNodeIds.UnionWith(nodeIds);
                            newElements.Add(elementCount, new ParabolicHexaElement(elementCount, nodeIds));
                            //
                            midNodeIdNeighbours[element.NodeIds[4]] = new int[] { element.NodeIds[0], element.NodeIds[1] };
                            midNodeIdNeighbours[element.NodeIds[5]] = new int[] { element.NodeIds[1], element.NodeIds[2] };
                            midNodeIdNeighbours[element.NodeIds[6]] = new int[] { element.NodeIds[2], element.NodeIds[3] };
                            midNodeIdNeighbours[element.NodeIds[7]] = new int[] { element.NodeIds[3], element.NodeIds[0] };
                        }
                        else throw new NotSupportedException();
                        //
                        elementCount++;
                    }
                }
                // Create line elements from vertices
                foreach (var vertexNodeId in shellPart.Visualization.VertexNodeIds)
                {
                    for (int i = 0; i < numberOfLayers; i++)
                    {
                        nodeId = vertexNodeId + i * delta2;
                        if (newNodeIds.Contains(nodeId + delta))
                        {
                            // Parabolic mesh
                            nodeIds = new int[] { nodeId, nodeId + delta };
                            newElements.Add(elementCount, new LinearBeamElement(elementCount, nodeIds));
                            edgeKeys.Add(nodeIds);
                            elementCount++;
                            //
                            nodeIds = new int[] { nodeId + delta, nodeId + delta2 };
                            newElements.Add(elementCount, new LinearBeamElement(elementCount, nodeIds));
                            edgeKeys.Add(nodeIds);
                            elementCount++;
                        }
                        else
                        {
                            // Linear mesh
                            nodeIds = new int[] { nodeId, nodeId + delta2 };
                            newElements.Add(elementCount, new LinearBeamElement(elementCount, nodeIds));
                            edgeKeys.Add(nodeIds);
                            elementCount++;
                        }
                    }
                }
                // Create line elements from edges
                foreach (var edgeCell in shellPart.Visualization.EdgeCells)
                {
                    if (edgeCell.Length == 2) edgeNodeIds = edgeCell;
                    else edgeNodeIds = new int[] { edgeCell[0], edgeCell[2], edgeCell[1] };
                    //
                    for (int i = 0; i < edgeNodeIds.Length - 1; i++)
                    {
                        // Bottom layer
                        nodeIds = new int[] { edgeNodeIds[i], edgeNodeIds[i + 1] };
                        newElements.Add(elementCount, new LinearBeamElement(elementCount, nodeIds));
                        edgeKeys.Add(nodeIds);
                        elementCount++;
                        // Top layer
                        nodeIds = new int[] { edgeNodeIds[i] + numberOfLayers * delta2,
                                            edgeNodeIds[i + 1] + numberOfLayers * delta2 };
                        newElements.Add(elementCount, new LinearBeamElement(elementCount, nodeIds));
                        edgeKeys.Add(nodeIds);
                        elementCount++;
                    }
                }
                // Fix node normals
                if (true)
                {
                    foreach (var entry in midNodeIdNeighbours)
                    {
                        normal = new Vec3D();
                        normal += nodeIdNormal[entry.Value[0]];
                        normal += nodeIdNormal[entry.Value[1]];
                        normal *= 0.5;
                        //
                        nodeIdNormal[entry.Key] = normal;
                    }
                }
                // Create new nodes
                foreach (var entry in nodeIdNormal)
                {
                    normal = entry.Value;
                    for (int i = 0; i < numberOfLayers2 + 1; i++)
                    {
                        nodeId = entry.Key + i * delta;
                        if (newNodeIds.Contains(nodeId))
                        {
                            tmp = new Vec3D(_nodes[entry.Key].Coor) +
                                (offset - thickness / 2 + i * (thickness / numberOfLayers2)) * normal;
                            //
                            node = new FeNode(entry.Key + i * delta, tmp.Coor);
                            newNodes.Add(node.Id, node);
                        }
                    }
                }
                //
                if (preview)
                {
                    foreach (var edgeKey in edgeKeys)
                    {
                        connectedEdgesList.Add(new double[][] { newNodes[edgeKey[0]].Coor,
                                                                newNodes[edgeKey[1]].Coor });
                    }
                }
                else
                {
                    RemoveParts(new string[] { shellPart.Name }, out string[] removedParts, true);
                    //
                    mesh = new FeMesh(newNodes, newElements, _meshRepresentation, ImportOptions.DetectEdges);
                    mesh.ConvertLineFeElementsToEdges();
                    mesh.RemoveElementsByType<FeElement1D>();
                    // Add the part
                    importedPartNames = AddMesh(mesh, _parts.Keys, null);
                    // Fix the name
                    solidPart = (MeshPart)_parts[importedPartNames[0]];
                    solidPart.Name = shellPart.Name;
                    _parts.Replace(importedPartNames[0], solidPart.Name, solidPart);
                    // Fix the part id
                    if (solidPart.PartId != shellPart.PartId)
                    {
                        solidPart.PartId = shellPart.PartId;
                        foreach (var solidElementId in solidPart.Labels) _elements[solidElementId].PartId = solidPart.PartId;
                    }
                    // Fix other properties
                    solidPart.Color = shellPart.Color;
                    solidPart.Offset = shellPart.Offset;
                    solidPart.SmoothShaded = shellPart.SmoothShaded;
                    //
                    ComputeVolumeArea(solidPart);
                }
            }
            //
            connectedEdges = connectedEdgesList.ToArray();
            //
            return errors.ToArray();
        }
        public Dictionary<int, Vec3D> GetNodeNormals(string[] partNames, FeMesh mesh, bool keepModelEdges,
                                                     Func<GeometryPart, FeMesh, Dictionary<int, List<Vec3D>>>
                                                     GetNodeNormalsFromGeometry)
        {
            BasePart part;
            List<Vec3D> normals;
            Dictionary<int, Vec3D> nodeIdNormal;
            Dictionary<int, List<Vec3D>> nodeIdNormals;
            Dictionary<int, List<Vec3D>> allNodeIdNormals = new Dictionary<int, List<Vec3D>>();
            //
            foreach (var partName in partNames)
            {
                part = _parts[partName];
                if (part is GeometryPart gp && GetNodeNormalsFromGeometry != null)
                {
                    nodeIdNormals = GetNodeNormalsFromGeometry(gp, mesh);
                    CheckNodeNormalsFromGeometry(gp, mesh, nodeIdNormals);
                }
                else if (part is MeshPart)
                {
                    nodeIdNormals = GetNodeNormalsFromMesh(part, mesh, keepModelEdges);
                }
                else throw new NotSupportedException();
                // Average normals inside part
                nodeIdNormal = AverageNormals(nodeIdNormals, mesh, keepModelEdges);
                // Combine part normals
                foreach (var entry in nodeIdNormal)
                {
                    if (allNodeIdNormals.TryGetValue(entry.Key, out normals)) normals.Add(entry.Value);
                    else allNodeIdNormals.Add(entry.Key, new List<Vec3D> { entry.Value });
                }
            }
            // Average normals over all parts
            nodeIdNormal = AverageNormals(allNodeIdNormals, mesh, keepModelEdges);
            //
            return nodeIdNormal;
        }
        private Dictionary<int, List<Vec3D>> GetNodeNormalsFromMesh(BasePart part, FeMesh mesh, bool keepModelEdges)
        {
            int elementId;
            double[] faceNormal;
            FeElement element;
            List<Vec3D> nodeNormals;
            Dictionary<int, Vec3D> nodeIdNormal;
            Dictionary<int, List<Vec3D>> faceNodeIdNormals = new Dictionary<int, List<Vec3D>>();
            Dictionary<int, List<Vec3D>> allNodeIdNormals = new Dictionary<int, List<Vec3D>>();
            //
            if (part.PartType != PartType.Shell) return null;
            //
            VisualizationData vis = part.Visualization;
            for (int i = 0; i < vis.FaceCount; i++)
            {
                faceNodeIdNormals.Clear();
                //
                for (int j = 0; j < vis.CellIdsByFace[i].Length; j++)
                {
                    elementId = vis.CellIds[vis.CellIdsByFace[i][j]];
                    element = _elements[elementId];
                    GetElementFaceCenterAndNormal(element, FeFaceName.S2, out _, out faceNormal, out _);
                    // Collect all node normals
                    for (int k = 0; k < element.NodeIds.Length; k++)
                    {
                        if (faceNodeIdNormals.TryGetValue(element.NodeIds[k], out nodeNormals))
                            nodeNormals.Add(new Vec3D(faceNormal));
                        else
                            faceNodeIdNormals.Add(element.NodeIds[k], new List<Vec3D>() { new Vec3D(faceNormal) });
                    }
                }
                // Average face normals
                nodeIdNormal = AverageNormals(faceNodeIdNormals, mesh, keepModelEdges);
                // Add face normals to all normals
                foreach (var entry in nodeIdNormal)
                {
                    if (allNodeIdNormals.TryGetValue(entry.Key, out nodeNormals)) nodeNormals.Add(entry.Value);
                    else allNodeIdNormals.Add(entry.Key, new List<Vec3D>() { entry.Value });
                }
            }
            //
            return allNodeIdNormals;
        }
        private void CheckNodeNormalsFromGeometry(BasePart geometryPart, FeMesh mesh,
                                                  Dictionary<int, List<Vec3D>> nodeIdNormals)
        {
            if (nodeIdNormals == null || nodeIdNormals.Count == 0)
                throw new CaeException("The geometry normals of the part " + geometryPart.Name +
                                       " could not be computed.");
            BasePart meshPart;
            if (!mesh.Parts.TryGetValue(geometryPart.Name, out meshPart)) return;
            //
            double minDirectionCos = 0.5;       // 60 deg between the geometry normal and the mesh normal
            double minNormalLen = 1E-6;         // a shorter sum means the collected normals cancel out
            List<Vec3D> normals;
            Vec3D geometryNormal;
            Vec3D meshNormal;
            List<int> unmappedNodeIds = new List<int>();
            Dictionary<int, double> nodeIdDot = new Dictionary<int, double>();
            Dictionary<int, Vec3D> nodeIdMeshNormal = mesh.GetNodeNormalSumsFromCells(meshPart);
            foreach (var entry in nodeIdMeshNormal)
            {
                if (!nodeIdNormals.TryGetValue(entry.Key, out normals) || normals.Count == 0)
                {
                    unmappedNodeIds.Add(entry.Key);
                    continue;
                }
                //
                geometryNormal = new Vec3D();
                foreach (var normal in normals) geometryNormal += normal;
                meshNormal = entry.Value;
                // A node where the normals cancel out is resolved by the plane intersection in AverageNormals
                if (geometryNormal.Len < minNormalLen || meshNormal.Len < minNormalLen) continue;
                //
                geometryNormal.Normalize();
                meshNormal.Normalize();
                nodeIdDot.Add(entry.Key, Vec3D.DotProduct(geometryNormal, meshNormal));
            }
            // The geometry normals of a part can be uniformly opposite to its mesh normals, so only a node
            // that disagrees with the direction the rest of the part agrees on is a failed mapping
            int positiveCount = 0;
            foreach (var entry in nodeIdDot)
            {
                if (entry.Value > 0) positiveCount++;
            }
            double sign = 2 * positiveCount < nodeIdDot.Count ? -1 : 1;
            List<int> wrongNodeIds = new List<int>();
            foreach (var entry in nodeIdDot)
            {
                if (sign * entry.Value < minDirectionCos) wrongNodeIds.Add(entry.Key);
            }
            //
            if (unmappedNodeIds.Count == 0 && wrongNodeIds.Count == 0) return;
            //
            int nodeId = wrongNodeIds.Count > 0 ? wrongNodeIds[0] : unmappedNodeIds[0];
            FeNode node = mesh.Nodes[nodeId];
            throw new CaeException("The geometry normals of the part " + geometryPart.Name + " could not be mapped " +
                                   "to " + (unmappedNodeIds.Count + wrongNodeIds.Count) + " of " +
                                   nodeIdMeshNormal.Count + " mesh nodes, the first one at (" +
                                   Math.Round(node.X, 5) + ", " + Math.Round(node.Y, 5) + ", " +
                                   Math.Round(node.Z, 5) + "). The mesh faces do not match the geometry faces.");
        }
        private Dictionary<int, Vec3D> GetNodeNormalSumsFromCells(BasePart part)
        {
            Vec3D normalSum;
            double[] faceNormal;
            FeElement element;
            VisualizationData vis = part.Visualization;
            Dictionary<int, Vec3D> nodeIdNormalSum = new Dictionary<int, Vec3D>();
            if (vis == null || vis.Cells == null) return nodeIdNormalSum;
            //
            for (int i = 0; i < vis.Cells.Length; i++)
            {
                element = _elements[vis.CellIds[i]];
                GetElementFaceCenterAndNormal(element, FeFaceName.S2, out _, out faceNormal, out _);
                if (faceNormal == null) continue;
                //
                foreach (var nodeId in vis.Cells[i])
                {
                    if (nodeIdNormalSum.TryGetValue(nodeId, out normalSum))
                        nodeIdNormalSum[nodeId] = normalSum + new Vec3D(faceNormal);
                    else nodeIdNormalSum.Add(nodeId, new Vec3D(faceNormal));
                }
            }
            return nodeIdNormalSum;
        }
        private Dictionary<int, Vec3D> AverageNormals(Dictionary<int, List<Vec3D>> nodeIdNormals, FeMesh mesh, bool keepEdges)
        {
            BasePart part;
            VisualizationData vis;
            int[] nodeIds;
            int[] edgeCellBaseCellIds;
            HashSet<int> freeEdgeNodeIds;
            HashSet<int> freeVertexNodeIds;
            //
            int elementId;
            double[] faceNormal;
            FeElement element;
            Vec3D edgeTangent;
            Vec3D[] edgeTangentCellNormal;
            List<Vec3D[]> edgeTangentCellNormalList;
            Dictionary<int, List<Vec3D[]>> vertexNodeIdFreeEdgeTangentCellNormal = new Dictionary<int, List<Vec3D[]>>();
            // Find vertex node, its edge tangent vector and the element normal the edge belongs to
            foreach (var entry in mesh.Parts)
            {
                part = entry.Value;
                if (part is CompoundGeometryPart) continue;     // it has no geometry
                //
                vis = part.Visualization;
                // The array contains a cell id for each edge cell (it contains -1 for an internal edge cell)
                edgeCellBaseCellIds = vis.GetAllEdgeCellBaseCellIds();
                //
                freeEdgeNodeIds = vis.GetFreeEdgeNodeIds();
                freeVertexNodeIds = freeEdgeNodeIds.Intersect(vis.VertexNodeIds).ToHashSet();
                //
                for (int i = 0; i < edgeCellBaseCellIds.Length; i++)
                {
                    // Is edge cell a free edge cell
                    if (edgeCellBaseCellIds[i] > -1)
                    {
                        // Get edge cell node ids
                        nodeIds = vis.EdgeCells[i];
                        // Check all 
                        for (int j = 0; j < 2; j++) // the third node id cannot be a vertex
                        {
                            // Is edge node a vertex and is node on the part for which normals are being averaged
                            if (freeVertexNodeIds.Contains(nodeIds[j]) && nodeIdNormals.ContainsKey(nodeIds[j]))
                            {
                                if (j == 0) edgeTangent = new Vec3D(mesh.Nodes[nodeIds[1]].Coor) -
                                                          new Vec3D(mesh.Nodes[nodeIds[0]].Coor);
                                else edgeTangent = new Vec3D(mesh.Nodes[nodeIds[0]].Coor) -
                                                   new Vec3D(mesh.Nodes[nodeIds[1]].Coor);
                                edgeTangent.Normalize();
                                //
                                elementId = vis.CellIds[edgeCellBaseCellIds[i]];
                                element = mesh.Elements[elementId];
                                GetElementFaceCenterAndNormal(mesh, element, FeFaceName.S2, out _, out faceNormal, out _);
                                //
                                edgeTangentCellNormal = new Vec3D[] { edgeTangent, new Vec3D(faceNormal) };
                                //
                                if (vertexNodeIdFreeEdgeTangentCellNormal.TryGetValue(nodeIds[j], out edgeTangentCellNormalList))
                                    edgeTangentCellNormalList.Add(edgeTangentCellNormal);
                                else
                                    vertexNodeIdFreeEdgeTangentCellNormal.Add(nodeIds[j],
                                                                              new List<Vec3D[]> { edgeTangentCellNormal });
                            }
                        }
                        
                    }
                }
            }
            // Merge normals with the same direction
            double angleDeg = 5;
            Dictionary<int, List<Vec3D>> nodeIdMergedNormals = new Dictionary<int, List<Vec3D>>();
            foreach (var entry in nodeIdNormals)
            {
                nodeIdMergedNormals.Add(entry.Key, Vec3D.MergeCloseVectors(entry.Value, angleDeg));
            }
            nodeIdNormals = nodeIdMergedNormals;
            //
            double dot;
            Vec3D normalAvg;
            List<double> normalLengthsList = new List<double>();
            Vec3D p1;
            Vec3D[] normals;
            double[] offsets;
            Dictionary<int, Vec3D> nodeIdNormal = new Dictionary<int, Vec3D>();
            // Average normals
            foreach (var entry in nodeIdNormals)
            {
                if (entry.Value.Count == 1) nodeIdNormal.Add(entry.Key, entry.Value[0]);
                else
                {
                    // Changed in version 2.4.7
                    normals = null;
                    offsets = null;
                    normalAvg = null;
                    normalLengthsList.Clear();
                    // Is it a free vertex node: offset both element face planes and intersect them first with the          
                    // shell edge face 1 and secondly with the shell edge face 2; at the end average the resulting points   
                    if (vertexNodeIdFreeEdgeTangentCellNormal.TryGetValue(entry.Key, out edgeTangentCellNormalList))
                    {
                        p1 = new Vec3D(mesh.Nodes[entry.Key].Coor);
                        normals = new Vec3D[4];
                        offsets = new double[4];
                        normals[0] = edgeTangentCellNormalList[0][1];   // 0 ... first entry; 1 ... cell normal
                        normals[1] = edgeTangentCellNormalList[1][1];   // 1 ... second entry; 1 ... cell norma
                        // A normal of the plane through edge 1 and both element normals
                        normals[2] = Vec3D.CrossProduct(edgeTangentCellNormalList[0][0], edgeTangentCellNormalList[0][1]);
                        // A plane through edge 2 and both element normals
                        normals[3] = Vec3D.CrossProduct(edgeTangentCellNormalList[1][0], edgeTangentCellNormalList[1][1]);
                        //
                        offsets[0] = Vec3D.DotProduct(normals[0], p1 + normals[0]);
                        offsets[1] = Vec3D.DotProduct(normals[1], p1 + normals[1]);
                        offsets[2] = Vec3D.DotProduct(normals[2], p1);
                        offsets[3] = Vec3D.DotProduct(normals[3], p1);
                        //
                        Vec3D.TryIntersectPlanesLeastSquares(p1, normals, offsets, out normalAvg);
                    }
                    // Find intersection point of of all offset planes - check all combinations of 3 offset planes and  
                    // at the end average the resulting points                                                          
                    else if (entry.Value.Count > 2)
                    {
                        p1 = new Vec3D(mesh.Nodes[entry.Key].Coor);
                        normals = entry.Value.ToArray();
                        offsets = new double[normals.Length];
                        for (int i = 0; i < normals.Length; i++) offsets[i] = Vec3D.DotProduct(normals[i], p1 + normals[i]);
                        Vec3D.TryIntersectPlanesLeastSquares(p1, normals, offsets, out normalAvg);
                    }
                    // If none of the above cases is true compute the average of the normals
                    if (normalAvg == null)
                    {
                        normalAvg = new Vec3D();
                        foreach (var vector in entry.Value) normalAvg += vector;
                        normalAvg *= 1.0 / entry.Value.Count;
                    }
                    //
                    if (keepEdges)
                    {
                        // Is it a free vertex node - compute the normal scaling factor only from the edge face normals
                        if (vertexNodeIdFreeEdgeTangentCellNormal.TryGetValue(entry.Key, out edgeTangentCellNormalList))
                            normals = new Vec3D[] { edgeTangentCellNormalList[0][1], edgeTangentCellNormalList[1][1] };
                        else normals = entry.Value.ToArray();
                        //
                        dot = 0;
                        foreach (var normal in normals) dot += Vec3D.DotProduct(normalAvg, normal);
                        dot /= normals.Length;
                        //
                        if (dot != 0) normalAvg *= 1 / dot;
                    }
                    //
                    nodeIdNormal.Add(entry.Key, normalAvg);
                }
            }
            //
            return nodeIdNormal;
        }
        //
        public void ComputeVolumeArea()
        {
            foreach (var entry in _parts) ComputeVolumeArea(entry.Value);
        }
        public void ComputeVolumeArea(BasePart part)
        {
            PartMassProperties partMassProperties = part.MassProperties;
            PartMassProperties massProperties = ComputeVolumeArea(part, _nodes);
            //
            if (massProperties.Volume != 0) partMassProperties.Volume = massProperties.Volume;
            if (massProperties.Area != 0) partMassProperties.Area = massProperties.Area;
            if (massProperties.CenterOfMass != null) partMassProperties.CenterOfMass = massProperties.CenterOfMass;
            // The inertia matrices are only ever read from the CAD metadata and are never computed from a mesh,
            // so they no longer describe a part whose measurements were taken from the nodes again
            partMassProperties.InertiaMatrixCG = null;
            partMassProperties.InertiaMatrixOrigin = null;
            //
            part.MassProperties = partMassProperties;
        }
        public PartMassProperties ComputeVolumeArea(BasePart part, Dictionary<int, FeNode> nodes)
        {
            double elementSize;
            double size = 0;
            double[] cgEl;
            double[] cg = new double[3];
            FeElement element;
            //
            foreach (int elementId in part.Labels)
            {
                element = _elements[elementId];
                cgEl = element.GetCG(nodes, out elementSize);
                //
                size += elementSize;
                cg[0] += cgEl[0] * elementSize;
                cg[1] += cgEl[1] * elementSize;
                cg[2] += cgEl[2] * elementSize;
            }
            cg[0] /= size;
            cg[1] /= size;
            cg[2] /= size;
            //
            bool addCG = true;
            PartMassProperties massProperties = new PartMassProperties();
            // Solid
            if (part.PartType == PartType.Solid || part.PartType == PartType.SolidAsShell || part.PartType == PartType.Compound)
            {
                // Stl solid
                if (part is GeometryPart gp && !gp.IsCADPart) addCG = false;
                // Other solids
                else massProperties.Volume = size; 
            }
            // Shell
            else if (part.PartType == PartType.Shell)
                massProperties.Area = size;
            // Wire
            else if (part.PartType == PartType.Wire) { }
            else if (Debugger.IsAttached) Debugger.Break();
            //
            if (addCG) massProperties.CenterOfMass = cg;
            //
            return massProperties;
        }
        public Dictionary<int, double> ComputeVolumeArea(Dictionary<int, FeElement> elements, Dictionary<int, FeNode> nodes,
                                                         Type elementFilter)
        {
            double size;
            double[] cg = new double[3];
            FeElement element;
            Dictionary<int, double> elementIdSize = new Dictionary<int, double>();
            //
            foreach (var entry in elements)
            {
                element = entry.Value;
                if (element.GetType().IsSubclassOf(elementFilter))
                {
                    element.GetCG(nodes, out size);
                    elementIdSize.Add(element.Id, size);
                }
            }
            //
            return elementIdSize;
        }
        // Clone
        public FeMesh DeepCopy()
        {
            try
            {
                FeMesh mesh = this.DeepClone();
                //
                using (MemoryStream ms = new MemoryStream())
                {
                    using (BinaryWriter bw = new BinaryWriter(ms))
                    {
                        WriteToBinaryWriter(this, bw);
                        //
                        bw.Flush();
                        bw.BaseStream.Seek(0, SeekOrigin.Begin);
                        using (BinaryReader br = new BinaryReader(bw.BaseStream))
                        {
                            ReadFromBinaryReader(mesh, br, -1);
                        }
                    }
                }
                //
                return mesh;
            }
            catch
            {
                return null;
            }
        }
    }
}
