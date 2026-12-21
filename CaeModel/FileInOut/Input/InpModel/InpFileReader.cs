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
using System.IO;
using CaeMesh;
using CaeGlobals;
using CaeModel;
using FileInOut.Output.Calculix;

namespace FileInOut.Input
{
    [PmxType(3038)]
    static public class InpFileReader
    {
        // Variables                                                                                                                
        private delegate FeElement ElementReader(ref int lineId, string[] lines, string[] splitter);
        // Keep the supported element type names and their readers in one place so that exact and fallback matching
        // cannot get out of sync with element creation.
        private static readonly Dictionary<string, ElementReader> _elementReaders =
            new Dictionary<string, ElementReader>(StringComparer.Ordinal)
            {
                // Linear beam
                { "T3D2", GetLinearBeamElement },
                // Linear triangle
                { "S3", GetLinearTriangleElement },
                { "S3R", GetLinearTriangleElement },
                { "M3D3", GetLinearTriangleElement },
                { "CPS3", GetLinearTriangleElement },
                { "CPE3", GetLinearTriangleElement },
                { "CAX3", GetLinearTriangleElement },
                // Linear quadrilateral
                { "S4", GetLinearQuadrilateralElement },
                { "S4R", GetLinearQuadrilateralElement },
                { "M3D4", GetLinearQuadrilateralElement },
                { "M3D4R", GetLinearQuadrilateralElement },
                { "CPS4", GetLinearQuadrilateralElement },
                { "CPS4R", GetLinearQuadrilateralElement },
                { "CPE4", GetLinearQuadrilateralElement },
                { "CPE4R", GetLinearQuadrilateralElement },
                { "CAX4", GetLinearQuadrilateralElement },
                { "CAX4R", GetLinearQuadrilateralElement },
                // Linear tetrahedron
                { "C3D4", GetLinearTetraElement },
                { "DC3D4", GetLinearTetraElement },
                // Linear pyramid
                { "C3D5", GetLinearPyramidElement },
                { "C3D5I", GetLinearPyramidElement },
                { "C3D5R", GetLinearPyramidElement },
                // Linear wedge
                { "C3D6", GetLinearWedgeElement },
                { "DC3D6", GetLinearWedgeElement },
                // Linear hexahedron
                { "C3D8", GetLinearHexaElement },
                { "C3D8R", GetLinearHexaElement },
                { "C3D8I", GetLinearHexaElement },
                { "DC3D8", GetLinearHexaElement },
                // Parabolic beam
                { "T3D3", GetParabolicBeamElement },
                // Parabolic triangle
                { "S6", GetParabolicTriangleElement },
                { "M3D6", GetParabolicTriangleElement },
                { "CPS6", GetParabolicTriangleElement },
                { "CPE6", GetParabolicTriangleElement },
                { "CAX6", GetParabolicTriangleElement },
                // Parabolic quadrilateral
                { "S8", GetParabolicQuadrilateralElement },
                { "S8R", GetParabolicQuadrilateralElement },
                { "M3D8", GetParabolicQuadrilateralElement },
                { "M3D8R", GetParabolicQuadrilateralElement },
                { "CPS8", GetParabolicQuadrilateralElement },
                { "CPS8R", GetParabolicQuadrilateralElement },
                { "CPE8", GetParabolicQuadrilateralElement },
                { "CPE8R", GetParabolicQuadrilateralElement },
                { "CAX8", GetParabolicQuadrilateralElement },
                { "CAX8R", GetParabolicQuadrilateralElement },
                // Parabolic tetrahedron
                { "C3D10", GetParabolicTetraElement },
                { "C3D10T", GetParabolicTetraElement },
                { "DC3D10", GetParabolicTetraElement },
                // Parabolic wedge
                { "C3D15", GetParabolicWedgeElement },
                { "DC3D15", GetParabolicWedgeElement },
                // Parabolic pyramid
                { "C3D13", GetParabolicPyramidElement },
                { "C3D13I", GetParabolicPyramidElement },
                { "C3D13R", GetParabolicPyramidElement },
                // Parabolic hexahedron
                { "C3D20", GetParabolicHexaElement },
                { "C3D20R", GetParabolicHexaElement },
                { "DC3D20", GetParabolicHexaElement }
            };
        private static List<string> _errors;
        private static List<string> _warnings;
        private static string[] _splitterComma = new string[] { "," };
        private static string[] _splitterEqual = new string[] { "=" };
        private static string[] _splitter = new string[] { " ", ",", "\t" };
        private static HashSet<string> _knownKeywords = new HashSet<string> { "*HEADING",
                                                                              "*INCLUDE",
                                                                              "*NODE",
                                                                              "*ELEMENT",
                                                                              "*NSET",
                                                                              "*ELSET",
                                                                              "*SURFACE",
                                                                              "*RIGID BODY",
                                                                              "*MATERIAL",
                                                                              "*DENSITY",
                                                                              "*ELASTIC",
                                                                              "*PLASTIC",
                                                                              "*SOLID SECTION",
                                                                              "*SHELL SECTION",
                                                                              "*STEP",
                                                                              "*STATIC",
                                                                              "*FREQUENCY",
                                                                              "*BUCKLE",
                                                                              "*HEAT TRANSFER",
                                                                              "*END STEP",
                                                                              "*BOUNDARY",
                                                                              "*CLOAD",
                                                                              "*DLOAD",
                                                                              "*NODE FILE",
                                                                              "*EL FILE",
                                                                              "*CONTACT FILE",
                                                                              "*NODE PRINT",
                                                                              "*EL PRINT",
                                                                              "*CONTACT PRINT"
        };
        private static HashSet<string> _materialKeywords = new HashSet<string> { "*CONDUCTIVITY",
                                                                                 "*CREEP",
                                                                                 "*CYCLIC HARDENING",
                                                                                 "*DAMPING",
                                                                                 "*DEFORMATION PLASTICITY",
                                                                                 "*DENSITY",
                                                                                 "*DEPVAR",
                                                                                 "*ELASTIC",
                                                                                 "*ELECTRICAL CONDUCTIVITY",
                                                                                 "*EXPANSION",
                                                                                 "*FLUID CONSTANTS",
                                                                                 "*HYPER ELASTIC",
                                                                                 "*HYPERFOAM",
                                                                                 "*MAGNETIC PERMEABILITY",
                                                                                 "*PLASTIC",

                                                                                 "*MOHR COULOMB",
                                                                                 "*MOHR COULOMB HARDENING",

                                                                                 "*SLIP WEAR",
                                                                                 "*SPECIFIC GAS CONSTANT",
                                                                                 "*SPECIFIC HEAT",
                                                                                 "*USER MATERIAL"
        };
        private static HashSet<string> _surfaceInteractionKeywords = new HashSet<string> { "*FRICTION",
                                                                                           "*GAP CONDUCTANCE",
                                                                                           "*GAP HEAT GENERATION",
                                                                                           "*SURFACE BEHAVIOR"
        };

        // Callbacks                                                                                                                
        private static Action<string> WriteDataToOutputStatic;


        // Properties                                                                                                               
        static public List<string> Errors { get { return _errors; } }
        static public List<string> Warnings { get { return _warnings; } }


        // Methods                                                                                                                  
        static public void Read(string fileName, ElementsToImport elementsToImport, FeModel model,
                                Action<string> WriteDataToOutput,
                                out CaeGlobals.OrderedDictionary<int[], CalculixUserKeyword> indexedUserKeywords)
        {
            WriteDataToOutputStatic = WriteDataToOutput;
            _errors = new List<string>();
            _warnings = new List<string>();
            indexedUserKeywords = new CaeGlobals.OrderedDictionary<int[], CalculixUserKeyword>("User Calculix keywords");
            //
            if (fileName != null && File.Exists(fileName))
            {
                string[] lines = Tools.ReadAllLines(fileName);
                lines = ReadIncludes(lines, 0, Path.GetDirectoryName(fileName));
                //
                string[] dataSet;
                string[][] dataSets = GetDataSets(lines);
                //
                Dictionary<int, FeNode> nodes = new Dictionary<int, FeNode>();
                Dictionary<int, FeElement> elements = new Dictionary<int, FeElement>();
                //
                int[] ids;
                string name;
                string keyword;
                Dictionary<string, FeNodeSet> nodeSets = new Dictionary<string, FeNodeSet>();
                List<InpElementSet> inpElementTypeSets = new List<InpElementSet>();
                // Nodes and elements
                for (int i = 0; i < dataSets.Length; i++)
                {
                    dataSet = dataSets[i];
                    keyword = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries)[0].Trim().ToUpper();
                    //
                    if (keyword == "*NODE") // nodes
                    {
                        WriteDataToOutputStatic?.Invoke("Reading keyword line: " + dataSet[0]);
                        AddNodes(dataSet, ref nodes, ref nodeSets);
                    }
                    else if (keyword == "*ELEMENT") // elements
                    {
                        WriteDataToOutputStatic?.Invoke("Reading keyword line: " + dataSet[0]);
                        AddElements(dataSet, ref elements, ref inpElementTypeSets);
                    }
                }
                // Element sets are used to separate elements into parts
                FeMesh mesh = new FeMesh(nodes, elements, MeshRepresentation.Mesh, inpElementTypeSets);
                // Node sets from nodes keyword
                mesh.NodeSets.AddRange(nodeSets);
                // Element sets from element keywords
                int[] labels;
                foreach (var inpElementTypeSet in inpElementTypeSets)
                {
                    if (inpElementTypeSet.Name != null) // name is null when no elset is defined by *Element keyword
                    {
                        labels = inpElementTypeSet.ElementLabels.ToArray();
                        mesh.AddElementSet(new FeElementSet(inpElementTypeSet.Name, labels));
                        //mesh.AddNodeSetFromElementSet(inpElementTypeSet.Name);
                    }
                }
                //
                StringComparer sc = StringComparer.OrdinalIgnoreCase;
                //
                CaeGlobals.OrderedDictionary<string, FeReferencePoint> referencePoints
                    = new CaeGlobals.OrderedDictionary<string, FeReferencePoint>("Reference Points", sc);
                CaeGlobals.OrderedDictionary<string, Material> materials = new CaeGlobals.OrderedDictionary<string, Material>("Materials", sc);
                CaeGlobals.OrderedDictionary<string, Section> sections = new CaeGlobals.OrderedDictionary<string, Section>("Sections", sc);
                CaeGlobals.OrderedDictionary<string, Constraint> constraints = new CaeGlobals.OrderedDictionary<string, Constraint>("Constraints", sc);
                CaeGlobals.OrderedDictionary<string, SurfaceInteraction> surfaceInteractions =
                    new CaeGlobals.OrderedDictionary<string, SurfaceInteraction>("Surface Interactions", sc);
                CaeGlobals.OrderedDictionary<string, ContactPair> contactPairs =
                    new CaeGlobals.OrderedDictionary<string, ContactPair>("Contact Pairs", sc);
                CaeGlobals.OrderedDictionary<string, Amplitude> amplitudes = new CaeGlobals.OrderedDictionary<string, Amplitude>("Amplitudes", sc);
                CaeGlobals.OrderedDictionary<string, Step> steps = new CaeGlobals.OrderedDictionary<string, Step>("Steps", sc);
                List<CalculixUserKeyword> userKeywords = new List<CalculixUserKeyword>();
                //
                for (int i = 0; i < dataSets.Length; i++)
                {
                    dataSet = dataSets[i];
                    keyword = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries)[0].Trim().ToUpper();
                    //
                    WriteDataToOutputStatic?.Invoke("Reading keyword line: " + dataSet[0]);
                    //
                    if (keyword == "*PART")
                    {
                        // Files created in Gmsh containing only one part can have a name
                        string newName = GetPartName(dataSet);
                        if (newName != null && mesh.Parts.Count == 1)
                        {
                            string oldName = mesh.Parts.Keys.First();
                            BasePart part = mesh.Parts[oldName];
                            part.Name = newName;
                            mesh.Parts.Replace(oldName, newName, part);
                        }
                    }
                    else if (keyword == "*NSET")
                    {
                        GetNodeOrElementSet("NSET", dataSet, mesh, out name, out ids);
                        if (NamedClass.CheckNameError(name, null) != null) AddError(NamedClass.CheckNameError(name, null));
                        else if (ids != null) mesh.AddNodeSet(new FeNodeSet(name, ids));
                    }
                    else if (keyword == "*ELSET")
                    {
                        GetNodeOrElementSet("ELSET", dataSet, mesh, out name, out ids);
                        if (NamedClass.CheckNameError(name, null) != null) AddError(NamedClass.CheckNameError(name, null));
                        else if (ids != null) mesh.AddElementSet(new FeElementSet(name, ids));
                    }
                    else if (keyword == "*SURFACE")
                    {
                        FeSurface surface = GetSurface(dataSet, mesh);
                        if (surface != null) mesh.AddSurface(surface);
                    }
                    else if (keyword == "*RIGID BODY")
                    {
                        Constraint constraint = GetRigidBody(dataSet, nodes, constraints, referencePoints);
                        if (constraint != null) constraints.Add(constraint.Name, constraint);
                    }
                    else if (keyword == "*MATERIAL")
                    {
                        Material material = GetMaterial(dataSets, ref i, userKeywords);
                        if (material != null) materials.Add(material.Name, material);
                    }
                    else if (keyword == "*SOLID SECTION")
                    {
                        SolidSection section = GetSolidSection(dataSet, sections);
                        if (section != null) sections.Add(section.Name, section);
                    }
                    else if (keyword == "*SHELL SECTION")
                    {
                        ShellSection section = GetShellSection(dataSet, sections);
                        if (section != null) sections.Add(section.Name, section);
                    }
                    else if (keyword == "*AMPLITUDE")
                    {
                        Amplitude amplitude = GetAmplitudeTabular(dataSet);
                        if (amplitude != null) amplitudes.Add(amplitude.Name, amplitude);
                    }
                    else if (keyword == "*SURFACE INTERACTION")
                    {
                        SurfaceInteraction surfaceInteraction = GetSurfaceInteraction(dataSets, ref i, userKeywords);
                        if (surfaceInteraction != null) surfaceInteractions.Add(surfaceInteraction.Name, surfaceInteraction);
                    }
                    else if (keyword == "*STEP")
                    {
                        Step step = GetStep(dataSets, ref i, mesh, steps, contactPairs, userKeywords);
                        if (step != null) steps.Add(step.Name, step);
                    }
                    else if (!_knownKeywords.Contains(keyword))
                    {
                        // User keyword
                        CalculixUserKeyword userKeyword = new CalculixUserKeyword(dataSet.ToRows(dataSet.Length));
                        userKeyword.Parent = "Model";
                        userKeywords.Add(userKeyword);
                    }
                }
                //
                if (elementsToImport != ElementsToImport.All)
                {
                    if (!elementsToImport.HasFlag(ElementsToImport.Beam)) mesh.RemoveElementsByType<FeElement1D>();
                    if (!elementsToImport.HasFlag(ElementsToImport.Shell)) mesh.RemoveElementsByType<FeElement2D>();
                    if (!elementsToImport.HasFlag(ElementsToImport.Solid)) mesh.RemoveElementsByType<FeElement3D>();
                }
                //
                // Recognize the face and the edge types from the mesh
                mesh.DetectFaceTypes();
                mesh.DetectEdgeTypes();
                //
                model.ImportMesh(mesh, model.GetReservedPartNames(), false, false);
                // Add model items
                foreach (var entry in referencePoints) model.Mesh.ReferencePoints.Add(entry.Key, entry.Value);
                foreach (var entry in materials) model.Materials.Add(entry.Key, entry.Value);
                foreach (var entry in sections) model.Sections.Add(entry.Key, entry.Value);
                foreach (var entry in constraints) model.Constraints.Add(entry.Key, entry.Value);
                foreach (var entry in surfaceInteractions) model.SurfaceInteractions.Add(entry.Key, entry.Value);
                foreach (var entry in contactPairs) model.ContactPairs.Add(entry.Key, entry.Value);
                foreach (var entry in amplitudes) model.Amplitudes.Add(entry.Key, entry.Value);
                foreach (var entry in steps) model.StepCollection.AddStep(entry.Value, false);
                // Group user keywords
                StringBuilder sb;
                CalculixUserKeyword mergedKeyword;
                List<CalculixUserKeyword> keywordsGroup;
                Dictionary<string, List<CalculixUserKeyword>> keywordLineKeywords =
                    new Dictionary<string, List<CalculixUserKeyword>>();
                //
                if (userKeywords.Count > 100)
                {
                    foreach (CalculixUserKeyword userKeyword in userKeywords)
                    {
                        if (keywordLineKeywords.TryGetValue(userKeyword.FirstLine, out keywordsGroup))
                            keywordsGroup.Add(userKeyword);
                        else keywordLineKeywords.Add(userKeyword.FirstLine, new List<CalculixUserKeyword>() { userKeyword });
                    }
                    //
                    userKeywords = new List<CalculixUserKeyword>();
                    foreach (var entry in keywordLineKeywords)
                    {
                        sb = new StringBuilder();
                        foreach (CalculixUserKeyword userKeyword in entry.Value)
                        {
                            sb.Append(userKeyword.GetKeywordString());
                        }
                        mergedKeyword = new CalculixUserKeyword(sb.ToString());
                        mergedKeyword.Parent = entry.Value.First().Parent;
                        userKeywords.Add(mergedKeyword);
                    }
                }
                // Add indices of user keywords
                int[] indices;
                Stack<int> indexStack = new Stack<int>();
                List<CalculixKeyword> keywords =
                    Output.CalculixFileWriter.GetModelKeywords(model, ConvertPyramidsToEnum.Wedges, null, true);
                indexedUserKeywords = new CaeGlobals.OrderedDictionary<int[], CalculixUserKeyword>("User Calculix keywords");
                //
                foreach (CalculixUserKeyword userKeyword in userKeywords)
                {
                    indexStack.Clear();
                    indices = GetKeywordIndices(userKeyword, keywords, indexStack);
                    if (indices != null)
                    {
                        Output.CalculixFileWriter.AddUserKeywordByIndices(keywords, indices, userKeyword);
                        indexedUserKeywords.Add(indices, userKeyword);
                    }
                }



            }
        }
        static public FeMesh ReadMesh(string fileName, ElementsToImport elementsToImport, bool convertToSecondOrder)
        {
            return ReadMesh(fileName, elementsToImport, convertToSecondOrder, null, null);
        }
        static public FeMesh ReadMesh(string fileName, ElementsToImport elementsToImport, bool convertToSecondOrder,
                                      FeMesh geometryMesh, BasePart geometryPart)
        {
            _errors = new List<string>();
            _warnings = new List<string>();
            if (fileName != null && File.Exists(fileName))
            {
                string[] lines = Tools.ReadAllLines(fileName);
                lines = ReadIncludes(lines, 0, Path.GetDirectoryName(fileName));
                //
                string[] dataSet;
                string[][] dataSets = GetDataSets(lines);
                //
                Dictionary<int, FeNode> nodes = new Dictionary<int, FeNode>();
                Dictionary<int, FeElement> elements = new Dictionary<int, FeElement>();
                //
                string keyword;
                Dictionary<string, FeNodeSet> nodeSets = new Dictionary<string, FeNodeSet>();
                List<InpElementSet> inpElementTypeSets = new List<InpElementSet>();
                // Nodes and elements
                for (int i = 0; i < dataSets.Length; i++)
                {
                    dataSet = dataSets[i];
                    keyword = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries)[0].Trim().ToUpper();
                    //
                    if (keyword == "*NODE") // nodes
                    {
                        AddNodes(dataSet, ref nodes, ref nodeSets);
                    }
                    else if (keyword == "*ELEMENT") // elements
                    {
                        AddElements(dataSet, ref elements, ref inpElementTypeSets);
                    }
                }
                // Geometry: itemId, allNodeIds
                Dictionary<int, HashSet<int>> surfaceIdNodeIds = new Dictionary<int, HashSet<int>>();
                Dictionary<int, HashSet<int>> edgeIdNodeIds = new Dictionary<int, HashSet<int>>();
                HashSet<int> vertexNodeIds = new HashSet<int>();
                GetVertexEdgeSurfaceNodeIds(inpElementTypeSets, elements,
                                            out vertexNodeIds, out edgeIdNodeIds, out surfaceIdNodeIds);
                //
                MergeEdgeElements(elements);
                //
                FeMesh mesh;
                if (elementsToImport == ElementsToImport.Solid) // split into parts
                    mesh = new FeMesh(nodes, elements, MeshRepresentation.Mesh, inpElementTypeSets);
                else //if (elementsToImport == ElementsToImport.Shell) // do not split
                    mesh = new FeMesh(nodes, elements, MeshRepresentation.Mesh);
                //else throw new NotSupportedException();
                // Node sets from nodes keyword
                mesh.NodeSets.AddRange(nodeSets);
                //
                mesh.ConvertLineFeElementsToEdges(vertexNodeIds, true);
                //
                mesh.RenumberVisualizationSurfaces(surfaceIdNodeIds);
                mesh.RenumberVisualizationEdges(edgeIdNodeIds);
                //
                if (elementsToImport != ElementsToImport.All)
                {
                    if (!elementsToImport.HasFlag(ElementsToImport.Beam)) mesh.RemoveElementsByType<FeElement1D>();
                    if (!elementsToImport.HasFlag(ElementsToImport.Shell)) mesh.RemoveElementsByType<FeElement2D>();
                    if (!elementsToImport.HasFlag(ElementsToImport.Solid)) mesh.RemoveElementsByType<FeElement3D>();
                }
                //
                if (elementsToImport.HasFlag(ElementsToImport.Shell))
                    mesh.FixShellPartOrientation(geometryMesh, geometryPart);
                //
                // Recognize the face and the edge types from the mesh
                mesh.DetectFaceTypes();
                mesh.DetectEdgeTypes();
                //
                if (_errors.Count == 0) return mesh;
                else return null;
            }
            return null;
        }
        static private void GetVertexEdgeSurfaceNodeIds(List<InpElementSet> inpElementTypeSets, Dictionary<int, FeElement> elements,
                                                        out HashSet<int> vertexNodeIds,
                                                        out Dictionary<int, HashSet<int>> edgeIdNodeIds,
                                                        out Dictionary<int, HashSet<int>> surfaceIdNodeIds)
        {
            string name;
            HashSet<int> nodeIds;
            int mainNodeCount;
            int[] mainNodeIds;
            FeElement element;
            vertexNodeIds = new HashSet<int>();
            edgeIdNodeIds = new Dictionary<int, HashSet<int>>();
            surfaceIdNodeIds = new Dictionary<int, HashSet<int>>();
            //
            foreach (var inpElementSet in inpElementTypeSets)
            {
                name = inpElementSet.Name.ToUpper().Substring(0, 4);
                if (name == "LINE")
                {
                    nodeIds = new HashSet<int>();
                    foreach (int elementId in inpElementSet.ElementLabels) nodeIds.UnionWith(elements[elementId].NodeIds);
                    edgeIdNodeIds.Add(edgeIdNodeIds.Count, nodeIds);
                }
                else if (name == "SURF")
                {
                    nodeIds = new HashSet<int>();
                    foreach (int elementId in inpElementSet.ElementLabels)
                    {
                        element = elements[elementId];
                        // Get only main nodes for the surface recognition
                        if (element.NodeIds.Length > 4) mainNodeCount = element.NodeIds.Length / 2;
                        else mainNodeCount = element.NodeIds.Length;
                        //
                        mainNodeIds = new int[mainNodeCount];
                        Array.Copy(element.NodeIds, 0, mainNodeIds, 0, mainNodeCount);
                        nodeIds.UnionWith(mainNodeIds);
                    }
                    surfaceIdNodeIds.Add(surfaceIdNodeIds.Count, nodeIds);
                }
            }
            //
            Dictionary<int, int> nodeIdCount = new Dictionary<int, int>();
            foreach (var entry in edgeIdNodeIds)
            {
                foreach (var nodeId in entry.Value)
                {
                    if (nodeIdCount.ContainsKey(nodeId)) nodeIdCount[nodeId]++;
                    else nodeIdCount.Add(nodeId, 1);
                }
            }
            //
            foreach (var entry in nodeIdCount)
            {
                if (entry.Value > 1) vertexNodeIds.Add(entry.Key);
            }
        }

        static public void ReadCel(string fileName,
                                   out Dictionary<int, FeElement> uniqueElements,
                                   out Dictionary<string, FeElementSet> elementSets)
        {
            _errors = new List<string>();
            _warnings = new List<string>();
            uniqueElements = null;
            elementSets = null;
            //
            if (fileName != null && File.Exists(fileName))
            {
                string[] lines = Tools.ReadAllLines(fileName);
                //
                string[] dataSet;
                string[][] dataSets = GetDataSets(lines);
                //
                Dictionary<int, FeElement> elements = new Dictionary<int, FeElement>();
                //
                string keyword;
                List<InpElementSet> inpElementTypeSets = new List<InpElementSet>();
                // Elements
                for (int i = 0; i < dataSets.Length; i++)
                {
                    dataSet = dataSets[i];
                    keyword = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries)[0].Trim().ToUpper();
                    //
                    if (keyword == "*ELEMENT") // elements
                    {
                        //if (elements.Count >= 1) continue;
                        AddElements(dataSet, ref elements, ref inpElementTypeSets);
                    }
                }
                // Remove duplicate elements
                RemoveDuplicateElements(elements, inpElementTypeSets, out uniqueElements, out elementSets);
            }
        }

        static public void ReadNam(string fileName, out string[] nodeSetNames, out int[][] nodeIds)
        {
            nodeSetNames = null;
            nodeIds = null;
            List<string> nodeSetNamesList = new List<string>();
            List<int[]> nodeIdsLists = new List<int[]>();
            _errors = new List<string>();
            _warnings = new List<string>();
            //
            if (fileName != null && File.Exists(fileName))
            {
                string[] lines = Tools.ReadAllLines(fileName, true);
                //
                string[] dataSet;
                string[][] dataSets = GetDataSets(lines);
                //
                int[] ids;
                string name;
                string keyword;
                FeMesh mesh = new FeMesh(MeshRepresentation.Results);
                //
                for (int i = 0; i < dataSets.Length; i++)
                {
                    dataSet = dataSets[i];
                    keyword = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries)[0].Trim().ToUpper();
                    //
                    if (keyword == "*NSET")
                    {
                        GetNodeOrElementSet("NSET", dataSet, mesh, out name, out ids);
                        if (NamedClass.CheckNameError(name, null) != null) AddError(NamedClass.CheckNameError(name, null));
                        else if (ids != null)
                        {
                            nodeSetNamesList.Add(name);
                            nodeIdsLists.Add(ids);
                        }
                    }
                }
            }
            //
            nodeSetNames = nodeSetNamesList.ToArray();
            nodeIds = nodeIdsLists.ToArray();
        }
        private static void RemoveDuplicateElements(Dictionary<int, FeElement> elements,
                                                    List<InpElementSet> inpElementTypeSets,
                                                    out Dictionary<int, FeElement> uniqueElements,
                                                    out Dictionary<string, FeElementSet> elementSets)
        {
            uniqueElements = new Dictionary<int, FeElement>();
            elementSets = new Dictionary<string, FeElementSet>();
            //
            CompareIntArray comparer = new CompareIntArray();
            HashSet<int[]> elementNodeLabels = new HashSet<int[]>(comparer);
            FeElement element;
            List<int> labels = new List<int>();
            FeElementSet elementSet;
            int newId = int.MaxValue;
            //
            foreach (var entry in elements)
            {
                if (entry.Value.Id < newId) newId = entry.Value.Id;
            }
            //
            foreach (var inpElementSet in inpElementTypeSets)
            {
                labels.Clear();
                elementNodeLabels.Clear();
                //
                foreach (var elementId in inpElementSet.ElementLabels)
                {
                    element = elements[elementId];
                    if (!elementNodeLabels.Contains(element.NodeIds))
                    {
                        element.Id = newId;
                        uniqueElements.Add(element.Id, element);
                        labels.Add(element.Id);
                        elementNodeLabels.Add(element.NodeIds);
                        newId++;
                    }
                }
                elementSet = new FeElementSet(inpElementSet.Name, labels.ToArray());
                elementSets.Add(elementSet.Name, elementSet);
            }
        }
        private static string[] ReadIncludes(string[] lines, int firstLine, string workDirectoryName)
        {
            int includeRowNumber = -1;
            string[] includeLines = null;
            //
            for (int i = firstLine; i < lines.Length; i++)
            {
                if (lines[i].Length > 1 && lines[i][0] == '*' && lines[i][1] != '*')            // keyword line
                {
                    if (lines[i].ToUpper().StartsWith("*INCLUDE"))
                    {
                        string[] record1 = lines[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                        if (record1.Length == 2)
                        {
                            string fileName = record1[1].Trim();
                            if (!File.Exists(fileName)) fileName = Path.Combine(workDirectoryName, fileName);
                            if (File.Exists(fileName))
                            {
                                includeRowNumber = i;
                                includeLines = Tools.ReadAllLines(fileName);
                                break;
                            }
                            else _errors.Add("Line " + i + ": The include file does not exist.");
                        }
                        else _errors.Add("Line " + i + ": Unsupported line formatting for the include keyword");
                    }
                }
            }
            //
            if (includeRowNumber != -1)
            {
                int count = 0;
                string[] allLines;
                allLines = new string[lines.Length - 1 + includeLines.Length];
                for (int i = 0; i < includeRowNumber; i++) allLines[count++] = lines[i];
                for (int i = 0; i < includeLines.Length; i++) allLines[count++] = includeLines[i];
                for (int i = includeRowNumber + 1; i < lines.Length; i++) allLines[count++] = lines[i];
                lines = allLines;
                //
                lines = ReadIncludes(lines, includeRowNumber + 1, workDirectoryName);
            }
            return lines;
        }
        private static string[][] GetDataSets(string[] lines)
        {
            List<string> dataSet = null;
            List<string[]> dataSets = new List<string[]>();
            //
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;                                             // empty line
                if (lines[i].Length > 1 && lines[i][0] == '*' && lines[i][1] == '*') continue;  // comment line
                //
                if (lines[i].Length > 1 && lines[i][0] == '*' && lines[i][1] != '*')            // keyword line
                {
                    // First keyword
                    if (dataSet != null) dataSets.Add(dataSet.ToArray());
                    dataSet = new List<string>();
                }
                if (dataSet != null) dataSet.Add(lines[i]);                                     // other lines
            }
            // Add last data set
            if (dataSet != null) dataSets.Add(dataSet.ToArray());
            //
            return dataSets.ToArray();
        }
        //
        private static int[] GetKeywordIndices(CalculixUserKeyword userKeyword, List<CalculixKeyword> calculixKeywords,
                                               Stack<int> stackIndices)
        {
            int i = 0;
            int count;
            int[] indices;
            foreach (var keyword in calculixKeywords)
            {
                stackIndices.Push(i);
                //
                if (userKeyword.Parent.ToString() == "Model" && keyword is CalStepHeader)
                {
                    userKeyword.Parent = null;
                    while (stackIndices.Peek() == 0) stackIndices.Pop();
                    return stackIndices.ToArray().Reverse().ToArray();
                }
                else if ((keyword is CalMaterial calMat && calMat.GetBase == userKeyword.Parent) ||
                         (keyword is CalSurfaceInteraction calSI && calSI.GetBase == userKeyword.Parent))
                {
                    userKeyword.Parent = null;
                    count = keyword.Keywords.Count();
                    stackIndices.Push(count);
                    return stackIndices.ToArray().Reverse().ToArray();
                }
                else if (keyword is CalStepHeader calS && calS.GetBase == userKeyword.Parent)
                {
                    userKeyword.Parent = null;
                    count = keyword.Keywords.Count();
                    stackIndices.Push(count - 1);   // Last one in *End step
                    return stackIndices.ToArray().Reverse().ToArray();
                }
                else
                {
                    indices = GetKeywordIndices(userKeyword, keyword.Keywords, stackIndices);
                    if (indices != null) return indices;
                }
                //
                stackIndices.Pop();
                i++;
            }
            return null;
        }

        //
        private static void AddNodes(string[] lines, ref Dictionary<int, FeNode> nodes, ref Dictionary<string, FeNodeSet> nodeSets)
        {
            //*NODE, NSET = Nall
            int id;
            HashSet<int> ids = new HashSet<int>();
            FeNode node;
            string nodeSetName = null;
            string[] record1;
            string[] record2;
            string[] splitter = new string[] { " ", ",", "\t" };
            // Line 0 - keyword
            record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rec in record1)
            {
                record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "NSET") nodeSetName = record2[1].Trim();
                }
            }
            // Lines from 1 to end
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("*")) continue;
                //
                record1 = lines[i].Split(splitter, StringSplitOptions.RemoveEmptyEntries);
                //
                id = int.Parse(record1[0]);
                node = new FeNode();
                node.Id = id;
                node.X = double.Parse(record1[1]);
                node.Y = double.Parse(record1[2]);
                if (record1.Length == 4) node.Z = double.Parse(record1[3]);
                //
                ids.Add(id);
                nodes.Add(id, node);
            }
            //
            if (nodeSetName != null && ids.Count > 0)
            {
                FeNodeSet nodeSet;
                if (nodeSets.TryGetValue(nodeSetName, out nodeSet))
                {
                    ids.UnionWith(nodeSet.Labels);
                    nodeSet.Labels = ids.ToArray();
                }
                else
                {
                    nodeSet = new FeNodeSet(nodeSetName, ids.ToArray());
                    nodeSets.Add(nodeSetName, nodeSet);
                }
            }

        }
        private static void AddElements(string[] lines, ref Dictionary<int, FeElement> elements,
                                        ref List<InpElementSet> inpElementTypeSets)
        {
            try
            {
                FeElement element;
                //
                string elementType = null;
                string elementSetName = null;
                string[] record1;
                string[] record2;
                // *Element, type=C3D4, ELSET=PART1
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 2)
                    {
                        if (record2[0].Trim().ToUpper() == "TYPE") elementType = record2[1].Trim().ToUpper();
                        else if (record2[0].Trim().ToUpper() == "ELSET") elementSetName = record2[1].Trim();
                    }
                }
                if (elementType == null) return;
                // Use an exact match whenever possible. For unsupported formulations, use the longest supported
                // prefix so, for example, C3D20RH resolves to C3D20R rather than C3D20.
                string originalElementType = elementType;
                ElementReader elementReader;
                if (!TryGetElementReader(elementType, out elementType, out elementReader))
                    throw new Exception("The element type '" + originalElementType + "' is not supported.");
                // Notify once per *ELEMENT block while allowing the compatible element topology to be imported.
                if (elementType != originalElementType)
                {
                    AddWarning("The element type '" + originalElementType + "' is not directly supported and was imported as '" +
                               elementType + "'. Formulation-specific behavior may be lost.");
                }
                //
                List<int> elementIds = new List<int>();
                // Line 0 is the line with the keyword
                for (int i = 1; i < lines.Length; i++)
                {
                    if (lines[i].StartsWith("*")) continue;
                    //
                    element = elementReader(ref i, lines, _splitter);
                    elementIds.Add(element.Id);
                    elements.Add(element.Id, element);
                }
                // Find element set
                InpElementSet inpSet = null;
                foreach (var entry in inpElementTypeSets)
                {
                    if (entry.Name == elementSetName)   // both names can be null - must be like this for sets without names
                    {
                        inpSet = entry;
                        break;
                    }
                }
                // Create new set
                if (inpSet == null)
                {
                    inpSet = new InpElementSet(elementSetName, new HashSet<string>(), new HashSet<int>());
                    inpElementTypeSets.Add(inpSet);
                }
                // Add type and labels
                inpSet.InpElementTypeNames.Add(elementType);
                inpSet.ElementLabels.UnionWith(elementIds);
            }
            catch (Exception ex)
            {
                AddError(ex.Message);
            }
        }
        private static bool TryGetElementReader(string elementType, out string supportedElementType,
                                                out ElementReader elementReader)
        {
            supportedElementType = elementType;
            if (_elementReaders.TryGetValue(elementType, out elementReader)) return true;
            // Find the most specific supported prefix. Dictionary enumeration order is not relied upon.
            supportedElementType = null;
            elementReader = null;
            foreach (var entry in _elementReaders)
            {
                if (elementType.StartsWith(entry.Key, StringComparison.Ordinal) &&
                    (supportedElementType == null || entry.Key.Length > supportedElementType.Length))
                {
                    supportedElementType = entry.Key;
                    elementReader = entry.Value;
                }
            }
            return supportedElementType != null;
        }
        // Part name
        private static string GetPartName(string[] lines)
        {
            if (lines.Length > 0)
            {
                string[] tmp = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var keyword in tmp)
                {
                    if (keyword.Trim().ToUpper().StartsWith("NAME="))
                    {
                        tmp = tmp[1].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                        if (tmp.Length == 2) return tmp[1].Trim();
                    }
                }
            }
            return null;
        }
        // Node/Element set
        private static void GetNodeOrElementSet(string keywordName, string[] lines, FeMesh mesh, out string name, out int[] ids)
        {
            name = null;
            ids = null;
            //
            try
            {
                bool generate = false;
                string[] record1;
                string[] record2;
                // *NSET,NSET=SET1,GENERATE
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 1)
                    {
                        if (record2[0].Trim().ToUpper() == "GENERATE") generate = true;
                    }
                    else if (record2.Length == 2)
                    {
                        if (record2[0].Trim().ToUpper() == keywordName.ToUpper()) name = record2[1].Trim();
                    }
                }
                if (name == null) WriteDataToOutputStatic("There is a set name missing in the line: " + lines[0]);
                //
                List<int> setIds = new List<int>();
                if (generate)   // can be written in more than one line
                {
                    // Line 0 is the line with the keyword
                    for (int i = 1; i < lines.Length; i++)
                    {
                        record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                        //
                        if (record1.Length <= 3)
                        {
                            int start = int.Parse(record1[0]);
                            int end = int.Parse(record1[1]);
                            int step = 1;
                            if (record1.Length == 3) step = int.Parse(record1[2]);

                            for (int j = start; j <= end; j += step) setIds.Add(j);
                        }
                        else throw new CaeGlobals.CaeException("When node set is defined using GENERATE parameter at most three node ids are expected.");
                    }
                    ids = setIds.ToArray();
                }
                else
                {
                    int intId;
                    string setName;
                    FeNodeSet nodeSet;
                    FeElementSet elementSet;
                    BasePart part;
                    //
                    for (int i = 1; i < lines.Length; i++)
                    {
                        record1 = lines[i].Split(_splitter, StringSplitOptions.RemoveEmptyEntries);
                        foreach (string id in record1)
                        {
                            if (int.TryParse(id, out intId)) setIds.Add(intId);
                            else
                            {
                                setName = id;
                                if (keywordName == "NSET" && mesh.NodeSets.TryGetValue(setName, out nodeSet))
                                {
                                    setIds.AddRange(nodeSet.Labels);
                                }
                                else if (keywordName == "ELSET" && mesh.ElementSets.TryGetValue(setName, out elementSet))
                                {
                                    setIds.AddRange(elementSet.Labels);
                                }
                                else if (keywordName == "ELSET" && mesh.Parts.TryGetValue(setName, out part))
                                {
                                    setIds.AddRange(part.Labels);
                                }
                                else WriteDataToOutputStatic("The set named '" + setName + "' was not found.");
                            }
                        }
                    }
                    ids = setIds.ToArray();
                    Array.Sort(ids);
                }
            }
            catch (Exception ex)
            {
                WriteDataToOutputStatic(ex.Message);
            }
        }
        // Surface
        private static FeSurface GetSurface(string[] lines, FeMesh mesh)
        {
            // *Surface, name=Surface-2, type=Element
            // internal-2_Surface-2_S2, S2
            // internal-3_Surface-2_S6, S6
            // 15, S5
            // 81, S5
            //
            // *Surface, type = NODE, name = _T0_Part - 1 - 1_SN, internal
            // _T0_Part-1-1_SN
            string name = null;
            FeSurfaceType type = FeSurfaceType.Element;
            string[] record1;
            string[] record2;
            //
            try
            {
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 2)
                    {
                        if (record2[0].Trim().ToUpper() == "NAME") name = record2[1].Trim();
                        else if (record2[0].Trim().ToUpper() == "TYPE")
                        {
                            if (record2[1].Trim().ToUpper() == "ELEMENT") type = FeSurfaceType.Element;
                            else if (record2[1].Trim().ToUpper() == "NODE") type = FeSurfaceType.Node;
                            else
                            {
                                _errors.Add("Surface type is not defined: " + lines[0]);
                                return null;
                            }
                        }
                    }
                }
                if (name == null)
                {
                    _errors.Add("Surface name is not defined: " + lines[0]);
                    return null;
                }
                //
                FeSurface surface = new FeSurface(name);
                surface.Type = type;
                //
                if (type == FeSurfaceType.Element)
                {
                    surface.CreatedFrom = FeSurfaceCreatedFrom.Faces;
                    // Line 0 is the line with the keyword
                    int elementId;
                    FeFaceName faceName;
                    List<string> faceRegions;
                    Dictionary<FeFaceName, List<string>> faceNameRegions = new Dictionary<FeFaceName, List<string>>();
                    for (int i = 1; i < lines.Length; i++)
                    {
                        record1 = lines[i].Split(_splitter, StringSplitOptions.RemoveEmptyEntries);
                        //
                        if (record1.Length == 2)
                        {
                            faceName = FeFaceName.Empty;
                            Enum.TryParse<FeFaceName>(record1[1].ToUpper(), out faceName);
                            if (faceName == FeFaceName.Empty)
                            {
                                _errors.Add("The face type '" + record1[1] + "' of the surface '" + name +
                                            "' is not supported: " + lines[0]);
                                return null;
                            }
                            //
                            if (!faceNameRegions.TryGetValue(faceName, out faceRegions))
                            {
                                faceRegions = new List<string>();
                                faceNameRegions.Add(faceName, faceRegions);
                            }
                            faceRegions.Add(record1[0]);
                        }
                        else
                        {
                            _errors.Add("When surface face is defined an element set name and face type are expected: " + lines[0]);
                            return null;
                        }
                    }
                    // A surface keeps one element set for each face type: an element set that has its face type to itself
                    // is kept, while elements given by their ids and element sets sharing a face type are collected
                    foreach (var entry in faceNameRegions)
                    {
                        if (entry.Value.Count == 1 && !int.TryParse(entry.Value[0], out elementId))
                        {
                            if (!mesh.ElementSets.ContainsKey(entry.Value[0]))
                                _errors.Add("The element set '" + entry.Value[0] + "' of the surface '" + name +
                                            "' was not found.");
                            surface.AddElementFace(entry.Key, entry.Value[0]);
                        }
                        else surface.AddElementFace(entry.Key, AddSurfaceElementSet(name, entry.Key, entry.Value, mesh));
                    }
                }
                else if (type == FeSurfaceType.Node)
                {
                    surface.CreatedFrom = FeSurfaceCreatedFrom.NodeSet;
                    //
                    if (lines.Length != 2)
                    {
                        _errors.Add("When surface with type NODE is defined one node set name is expected: " + lines[0]);
                        return null;
                    }
                    // Line 0 is the line with the keyword    
                    record1 = lines[1].Split(_splitter, StringSplitOptions.RemoveEmptyEntries);
                    if (record1.Length == 1)
                    {
                        surface.CreatedFromNodeSetName = record1[0];
                    }
                    else
                    {
                        _errors.Add("When surface with type NODE is defined one node set name is expected: " + lines[0]);
                        return null;
                    }
                }
                //
                return surface;
            }
            catch
            {
                if (name != null) name = " '" + name + "'";
                else name = "";
                _errors.Add("Failed to import surface" + name + ": " + lines[0]);
                return null;
            }
        }
        private static string AddSurfaceElementSet(string surfaceName, FeFaceName faceName, List<string> regions, FeMesh mesh)
        {
            int elementId;
            bool allFound = true;
            FeElementSet elementSet;
            HashSet<int> elementIds = new HashSet<int>();
            //
            foreach (string region in regions)
            {
                if (int.TryParse(region, out elementId))
                {
                    if (mesh.Elements.ContainsKey(elementId)) elementIds.Add(elementId);
                    else
                    {
                        allFound = false;
                        _errors.Add("The element " + elementId + " of the surface '" + surfaceName + "' was not found.");
                    }
                }
                else if (mesh.ElementSets.TryGetValue(region, out elementSet)) elementIds.UnionWith(elementSet.Labels);
                else
                {
                    allFound = false;
                    _errors.Add("The element set '" + region + "' of the surface '" + surfaceName + "' was not found.");
                }
            }
            //
            string elementSetName = FeMesh.GetNextFreeInternalName(mesh.ElementSets, surfaceName + "_" + faceName);
            if (elementIds.Count > 0)
            {
                mesh.AddElementSet(new FeElementSet(elementSetName, elementIds.ToArray()));
                // A surface that lost a part of its faces must not pass for a complete one
                if (!allFound) mesh.ElementSets[elementSetName].Valid = false;
            }
            return elementSetName;
        }
        // Rigid body
        private static Constraint GetRigidBody(string[] lines, Dictionary<int, FeNode> nodes,
                                               CaeGlobals.OrderedDictionary<string, Constraint> constraints,
                                               CaeGlobals.OrderedDictionary<string, FeReferencePoint> referencePoints)
        {
            try
            {
                if (lines.Length > 1)
                {
                    _errors.Add("Only one line expected for the rigid body: " + lines[0]);
                    return null;
                }
                //
                string nodeSetName;
                int nodeId1 = -1;
                int nodeId2 = -1;
                string[] record1;
                string[] record2;
                //*Rigid body, Nset=internal-2_Element-Selection, Ref node=57885, Rot node=57886
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length != 4)
                {
                    _errors.Add("Unsupported line formatting for the rigid body: " + lines[0]);
                    return null;
                }
                //
                record2 = record1[1].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                nodeSetName = record2[1];
                //
                record2 = record1[2].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                nodeId1 = int.Parse(record2[1]);
                //
                record2 = record1[3].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                nodeId2 = int.Parse(record2[1]);
                // Check for existing reference point
                string referencePointName = null;
                foreach (var entry in referencePoints)
                {
                    if (entry.Value.CreatedFromRefNodeId1 == nodeId1)
                    {
                        referencePointName = entry.Key;
                        break;
                    }
                }
                // Create a new reference point if it was not found
                if (referencePointName == null)
                {
                    referencePointName = referencePoints.GetNextNumberedKey("RP");
                    FeNode node = nodes[nodeId1];
                    FeReferencePoint referencePoint = new FeReferencePoint(referencePointName, node, nodeId2);
                    referencePoints.Add(referencePointName, referencePoint);
                }
                //
                string rigidBodyName = constraints.GetNextNumberedKey("Constraint");
                RigidBody rigidBody = new RigidBody(rigidBodyName, referencePointName, nodeSetName,
                                                    RegionTypeEnum.NodeSetName, false);
                return rigidBody;                
            }
            catch
            {
                _errors.Add("Failed to import rigid body: " + lines[0]);
                return null;
            }
        }
        // Material
        private static Material GetMaterial(string[][] dataSets, ref int dataSetId, List<CalculixUserKeyword> userKeywords)
        {
            // *Material, Name=S235
            Material material = null;
            string name = null;
            string[] record1;
            string[] record2;
            string[] dataSet = null;
            //
            try
            {
                dataSet = dataSets[dataSetId];
                record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 2)
                    {
                        if (record2[0].Trim().ToUpper() == "NAME")
                        {
                            name = record2[1].Trim();
                            break;
                        }
                    }
                }
                dataSetId++;
                //
                if (name != null)
                {
                    string keyword;
                    bool temperatureDependent;
                    material = new Material(name);
                    //
                    for (int i = dataSetId; i < dataSets.Length; i++)
                    {
                        dataSetId = i;
                        dataSet = dataSets[dataSetId];
                        keyword = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries)[0].Trim().ToUpper();
                        //
                        if (keyword == "*DENSITY")
                        {
                            Density density = GetMaterialDensity(dataSet, out temperatureDependent);
                            if (density != null) material.AddProperty(density);
                            if (temperatureDependent) material.TemperatureDependent = true;
                        }
                        else if (keyword == "*SLIP WEAR")
                        {
                            SlipWear slipWear = GetMaterialSlipWear(dataSet, out temperatureDependent);
                            if (slipWear != null) material.AddProperty(slipWear);
                            if (temperatureDependent) material.TemperatureDependent = true;
                        }
                        else if (keyword == "*ELASTIC")
                        {
                            string elasticityType = GetMaterialElasticityType(dataSet[0]);
                            if (elasticityType == null || elasticityType == "ISO")
                            {
                                Elastic elastic = GetMaterialElasticity(dataSet, out temperatureDependent);
                                if (elastic != null) material.AddProperty(elastic);
                                if (temperatureDependent) material.TemperatureDependent = true;
                            }
                            else if (elasticityType == "ENGINEERINGCONSTANTS")
                            {
                                ElasticEngineeringConstants elastic =
                                    GetMaterialElasticEngineeringConstants(dataSet, out temperatureDependent);
                                if (elastic != null) material.AddProperty(elastic);
                                if (temperatureDependent) material.TemperatureDependent = true;
                            }
                            else if (elasticityType == "LAMINA")
                            {
                                ElasticLamina elastic = GetMaterialElasticLamina(dataSet, out temperatureDependent);
                                if (elastic != null) material.AddProperty(elastic);
                                if (temperatureDependent) material.TemperatureDependent = true;
                            }
                            else
                            {
                                CalculixUserKeyword userKeyword = new CalculixUserKeyword(dataSet.ToRows(dataSet.Length));
                                userKeyword.Parent = material;
                                userKeywords.Add(userKeyword);
                            }
                        }
                        else if (keyword == "*PLASTIC")
                        {
                            Plastic plastic = GetMaterialPlasticity(dataSet, out temperatureDependent);
                            if (plastic != null) material.AddProperty(plastic);
                            if (temperatureDependent) material.TemperatureDependent = true;
                        }
                        else if (keyword == "*HYPERELASTIC")
                        {
                            HyperelasticModel model;
                            int order;
                            if (TryGetMaterialHyperelasticModel(dataSet[0], out model, out order))
                            {
                                Hyperelastic hyperelastic = GetMaterialHyperelasticity(dataSet, model, order,
                                                                                       out temperatureDependent);
                                if (hyperelastic != null) material.AddProperty(hyperelastic);
                                if (temperatureDependent) material.TemperatureDependent = true;
                            }
                            else
                            {
                                CalculixUserKeyword userKeyword = new CalculixUserKeyword(dataSet.ToRows(dataSet.Length));
                                userKeyword.Parent = material;
                                userKeywords.Add(userKeyword);
                            }
                        }
                        // Thermal
                        else if (keyword == "*EXPANSION")
                        {
                            ThermalExpansion thermalExpansion = GetMaterialThermalExpansion(dataSet, out temperatureDependent);
                            if (thermalExpansion != null) material.AddProperty(thermalExpansion);
                            if (temperatureDependent) material.TemperatureDependent = true;
                        }
                        else if (keyword == "*CONDUCTIVITY")
                        {
                            ThermalConductivity thermalConductivity =
                                GetMaterialThermalConductivity(dataSet, out temperatureDependent);
                            if (thermalConductivity != null) material.AddProperty(thermalConductivity);
                            if (temperatureDependent) material.TemperatureDependent = true;
                        }
                        else if (keyword == "*SPECIFIC HEAT")
                        {
                            SpecificHeat specificHeat = GetMaterialSpecificHeat(dataSet, out temperatureDependent);
                            if (specificHeat != null) material.AddProperty(specificHeat);
                            if (temperatureDependent) material.TemperatureDependent = true;
                        }
                        else if (_materialKeywords.Contains(keyword))
                        {
                            // User keyword
                            CalculixUserKeyword userKeyword = new CalculixUserKeyword(dataSet.ToRows(dataSet.Length));
                            userKeyword.Parent = material;
                            userKeywords.Add(userKeyword);
                        }
                        else
                        {
                            dataSetId--;
                            break;
                        }
                    }
                }
                else _errors.Add("Material name not found: " + dataSet[0]);
                //
                return material;
            }
            catch
            {
                if (name != null) name = " '" + name + "'";
                else name = "";
                _errors.Add("Failed to import material" + name + ": " + (dataSet != null ? dataSet.ToRows() : ""));
                return null;
            }
        }
        private static Density GetMaterialDensity(string[] lines, out bool temperatureDependent)
        {
            // *Density     
            // 7.85E-09, 0  
            // 7.80E-09, 100
            string[] record1;
            temperatureDependent = false;
            try
            {
                double rho;
                double T;
                double[][] densityTemp = new double[lines.Length - 1][];
                for (int i = 1; i < lines.Length; i++)
                {
                    record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    rho = double.Parse(record1[0]);
                    T = 0;
                    if (record1.Length == 2)
                    {
                        T = double.Parse(record1[1]);
                        temperatureDependent = true;
                    }
                    densityTemp[i - 1] = new double[] { rho, T };
                }
                //
                Density density = new Density(densityTemp);
                return density;
            }
            catch
            {
                _errors.Add("Failed to import density: " + lines.ToRows());
                return null;
            }
        }
        private static SlipWear GetMaterialSlipWear(string[] lines, out bool temperatureDependent)
        {
            // *Slip wear     
            // 60, 0.01
            string[] record1;
            temperatureDependent = false;
            try
            {
                double hardness = 0;
                double wearCoefficient = 0;
                for (int i = 1; i < lines.Length; i++)
                {
                    record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    hardness = double.Parse(record1[0]);
                    wearCoefficient = double.Parse(record1[1]);
                }
                //
                SlipWear slipWear = new SlipWear(hardness, wearCoefficient);
                return slipWear;
            }
            catch
            {
                _errors.Add("Failed to import slip wear: " + lines.ToRows());
                return null;
            }
        }
        private static string GetMaterialElasticityType(string keywordLine)
        {
            string[] records = keywordLine.Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < records.Length; i++)
            {
                string[] parameter = records[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (parameter.Length == 2 && parameter[0].Trim().ToUpper() == "TYPE")
                    return parameter[1].Trim().Replace(" ", "").ToUpper();
            }
            return null;
        }
        private static Elastic GetMaterialElasticity(string[] lines, out bool temperatureDependent)
        {
            // *Elastic        
            // 210000, 0.3, 0  
            // 180000, 0.3, 100
            string[] record1;
            temperatureDependent = false;
            try
            {
                double E;
                double v;
                double T;
                double[][] youngsPoissonsTemp = new double[lines.Length - 1][];
                //
                for (int i = 1; i < lines.Length; i++)
                {
                    record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    //
                    E = double.Parse(record1[0]);
                    v = double.Parse(record1[1]);
                    T = 0;
                    if (record1.Length == 3)
                    {
                        T = double.Parse(record1[2]);
                        temperatureDependent = true;
                    }
                    //
                    youngsPoissonsTemp[i - 1] = new double[] { E, v, T };
                }
                //
                Elastic elastic = new Elastic(youngsPoissonsTemp);
                return elastic;
            }
            catch
            {
                _errors.Add("Failed to import elasticity: " + lines.ToRows());
                return null;
            }
        }
        private static ElasticEngineeringConstants GetMaterialElasticEngineeringConstants(string[] lines,
                                                                                           out bool temperatureDependent)
        {
            // *Elastic, Type=Engineering constants
            // E1, E2, E3, v12, v13, v23, G12, G13
            // G23, T
            temperatureDependent = false;
            try
            {
                int dataLineCount = lines.Length - 1;
                if (dataLineCount == 0 || dataLineCount % 2 != 0)
                    throw new FormatException("Engineering constants must be defined by pairs of data lines.");
                //
                int dataPointCount = dataLineCount / 2;
                bool? hasTemperature = null;
                double[][] engineeringConstantsTemp = new double[dataPointCount][];
                for (int i = 0; i < dataPointCount; i++)
                {
                    string[] record1 = lines[1 + 2 * i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    string[] record2 = lines[2 + 2 * i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    if (record1.Length != 8 || record2.Length < 1 || record2.Length > 2)
                        throw new FormatException("An engineering constants data point must contain 9 constants and an " +
                                                  "optional temperature.");
                    //
                    engineeringConstantsTemp[i] = new double[ElasticEngineeringConstants.NumberOfValues];
                    for (int j = 0; j < 8; j++) engineeringConstantsTemp[i][j] = double.Parse(record1[j]);
                    engineeringConstantsTemp[i][ElasticEngineeringConstants.ShearModulus23Id] = double.Parse(record2[0]);
                    bool rowHasTemperature = record2.Length == 2;
                    if (hasTemperature.HasValue && hasTemperature.Value != rowHasTemperature)
                        throw new FormatException("All engineering constants data points must use the same temperature format.");
                    //
                    hasTemperature = rowHasTemperature;
                    if (rowHasTemperature)
                    {
                        engineeringConstantsTemp[i][ElasticEngineeringConstants.TemperatureId] = double.Parse(record2[1]);
                        temperatureDependent = true;
                    }
                }
                //
                ElasticEngineeringConstants elastic = new ElasticEngineeringConstants(engineeringConstantsTemp);
                if (temperatureDependent) elastic.CheckTemperatures();
                return elastic;
            }
            catch
            {
                _errors.Add("Failed to import elasticity using engineering constants: " + lines.ToRows());
                return null;
            }
        }
        private static ElasticLamina GetMaterialElasticLamina(string[] lines, out bool temperatureDependent)
        {
            // *Elastic, Type=Lamina
            // E1, E2, v12, G12, G13, G23, T
            temperatureDependent = false;
            try
            {
                int dataPointCount = lines.Length - 1;
                if (dataPointCount == 0) throw new FormatException("At least one lamina data point must be defined.");
                //
                bool? hasTemperature = null;
                double[][] laminaConstantsTemp = new double[dataPointCount][];
                for (int i = 0; i < dataPointCount; i++)
                {
                    string[] record = lines[i + 1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    if (record.Length < 6 || record.Length > 7)
                        throw new FormatException("A lamina data point must contain 6 constants and an optional temperature.");
                    //
                    laminaConstantsTemp[i] = new double[ElasticLamina.NumberOfValues];
                    for (int j = 0; j < 6; j++) laminaConstantsTemp[i][j] = double.Parse(record[j]);
                    bool rowHasTemperature = record.Length == 7;
                    if (hasTemperature.HasValue && hasTemperature.Value != rowHasTemperature)
                        throw new FormatException("All lamina data points must use the same temperature format.");
                    //
                    hasTemperature = rowHasTemperature;
                    if (rowHasTemperature)
                    {
                        laminaConstantsTemp[i][ElasticLamina.TemperatureId] = double.Parse(record[6]);
                        temperatureDependent = true;
                    }
                }
                //
                ElasticLamina elastic = new ElasticLamina(laminaConstantsTemp);
                if (temperatureDependent) elastic.CheckTemperatures();
                return elastic;
            }
            catch
            {
                _errors.Add("Failed to import lamina elasticity: " + lines.ToRows());
                return null;
            }
        }
        private static bool TryGetMaterialHyperelasticModel(string keywordLine, out HyperelasticModel model,
                                                            out int order)
        {
            // *Hyperelastic, Ogden, N=2
            model = HyperelasticModel.Polynomial;
            order = 1;
            string[] records = keywordLine.Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < records.Length; i++)
            {
                string[] parameter = records[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                string name = parameter[0].Trim().Replace(" ", "").Replace("-", "").ToUpper();
                if (parameter.Length == 2 && name == "N")
                {
                    if (!int.TryParse(parameter[1].Trim(), out order) || order < 1 || order > Hyperelastic.MaxOrder)
                        return false;
                }
                else if (parameter.Length == 1 && name == "ARRUDABOYCE") model = HyperelasticModel.ArrudaBoyce;
                else if (parameter.Length == 1 && name == "MOONEYRIVLIN") model = HyperelasticModel.MooneyRivlin;
                else if (parameter.Length == 1 && name == "NEOHOOKE") model = HyperelasticModel.NeoHooke;
                else if (parameter.Length == 1 && name == "OGDEN") model = HyperelasticModel.Ogden;
                else if (parameter.Length == 1 && name == "POLYNOMIAL") model = HyperelasticModel.Polynomial;
                else if (parameter.Length == 1 && name == "REDUCEDPOLYNOMIAL")
                    model = HyperelasticModel.ReducedPolynomial;
                else if (parameter.Length == 1 && name == "YEOH") model = HyperelasticModel.Yeoh;
                else return false;
            }
            if (!Hyperelastic.HasOrder(model)) order = 1;
            return true;
        }
        private static Hyperelastic GetMaterialHyperelasticity(string[] lines, HyperelasticModel model, int order,
                                                               out bool temperatureDependent)
        {
            // *Hyperelastic, Polynomial, N=3
            // C10, C01, C20, C11, C02, C30, C21, C12
            // C03, D1, D2, D3, T
            temperatureDependent = false;
            try
            {
                int coefficientCount = Hyperelastic.GetCoefficientNames(model, order).Length;
                int linesPerDataPoint = coefficientCount > 8 ? 2 : 1;
                int dataLineCount = lines.Length - 1;
                if (dataLineCount == 0 || dataLineCount % linesPerDataPoint != 0)
                    throw new FormatException("Hyperelastic data points must be defined by " + linesPerDataPoint +
                                              " data lines.");
                //
                int dataPointCount = dataLineCount / linesPerDataPoint;
                bool? hasTemperature = null;
                double[][] coefficientsTemp = new double[dataPointCount][];
                for (int i = 0; i < dataPointCount; i++)
                {
                    List<string> records = new List<string>();
                    for (int j = 0; j < linesPerDataPoint; j++)
                        records.AddRange(lines[1 + i * linesPerDataPoint + j].Split(_splitterComma,
                                                                                    StringSplitOptions.RemoveEmptyEntries));
                    if (records.Count != coefficientCount && records.Count != coefficientCount + 1)
                        throw new FormatException("A hyperelastic data point must contain " + coefficientCount +
                                                  " constants and an optional temperature.");
                    //
                    bool rowHasTemperature = records.Count == coefficientCount + 1;
                    if (hasTemperature.HasValue && hasTemperature.Value != rowHasTemperature)
                        throw new FormatException("All hyperelastic data points must use the same temperature format.");
                    hasTemperature = rowHasTemperature;
                    //
                    coefficientsTemp[i] = new double[coefficientCount + 1];
                    for (int j = 0; j < records.Count; j++) coefficientsTemp[i][j] = double.Parse(records[j]);
                    if (rowHasTemperature) temperatureDependent = true;
                }
                //
                Hyperelastic hyperelastic = new Hyperelastic(model, order, coefficientsTemp);
                if (temperatureDependent) hyperelastic.CheckTemperatures();
                return hyperelastic;
            }
            catch
            {
                _errors.Add("Failed to import hyperelasticity: " + lines.ToRows());
                return null;
            }
        }
        private static Plastic GetMaterialPlasticity(string[] lines, out bool temperatureDependent)
        {
            // *Plastic, Hardening=Kinematic
            // 235, 0,   0  
            // 400, 0.2, 0  
            // 200, 0,   100
            // 350, 0.2, 100
            string[] record1;
            temperatureDependent = false;
            try
            {
                PlasticHardening hardening = PlasticHardening.Isotropic;
                double stress;
                double strain;
                double T;
                double[][] stressStrainTemp = new double[lines.Length - 1][];
                //
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length > 1)
                {
                    record1 = record1[1].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    hardening = (PlasticHardening)Enum.Parse(typeof(PlasticHardening), record1[1].Replace(" ", ""), true);
                }
                //
                for (int i = 1; i < lines.Length; i++)
                {
                    record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    stress = double.Parse(record1[0]);
                    strain = double.Parse(record1[1]);
                    T = 0;
                    if (record1.Length == 3)
                    {
                        T = double.Parse(record1[2]);
                        temperatureDependent = true;
                    }
                    stressStrainTemp[i - 1] = new double[] { stress, strain, T };
                }
                //
                Plastic plastic = new Plastic(stressStrainTemp);
                plastic.Hardening = hardening;
                return plastic;
            }
            catch
            {
                _errors.Add("Failed to import plasticity: " + lines.ToRows());
                return null;
            }
        }
        // Thermal
        private static ThermalExpansion GetMaterialThermalExpansion(string[] lines, out bool temperatureDependent)
        {
            // *Expansion, Zero=20
            // 4.E-6,-1300
            // 12.E-6,-100
            // 20.E-6,1100
            // 28.E-6,2300
            string[] record1;
            string[] record2;
            temperatureDependent = false;
            try
            {
                double exp;
                double T;
                // Calculix takes the reference temperature as 0 when the keyword line does not give it
                double zeroTemperature = 0;
                double[][] thermalExpansionTemp = new double[lines.Length - 1][];
                //
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 2 && record2[0].Trim().ToUpper() == "ZERO") zeroTemperature = double.Parse(record2[1]);
                }
                //
                for (int i = 1; i < lines.Length; i++)
                {
                    record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    exp = double.Parse(record1[0]);
                    T = 0;
                    if (record1.Length == 2)
                    {
                        T = double.Parse(record1[1]);
                        temperatureDependent = true;
                    }
                    thermalExpansionTemp[i - 1] = new double[] { exp, T };
                }
                //
                ThermalExpansion thermalExpansion = new ThermalExpansion(thermalExpansionTemp);
                thermalExpansion.ZeroTemperature = new EquationContainer(typeof(StringTemperatureConverter), zeroTemperature);
                return thermalExpansion;
            }
            catch
            {
                _errors.Add("Failed to import thermal expansion: " + lines.ToRows());
                return null;
            }
        }
        private static ThermalConductivity GetMaterialThermalConductivity(string[] lines, out bool temperatureDependent)
        {
            // *Conductivity
            // 14, 0
            // 20, 100
            string[] record1;
            temperatureDependent = false;
            try
            {
                double con;
                double T;
                double[][] thermalConductivityTemp = new double[lines.Length - 1][];
                for (int i = 1; i < lines.Length; i++)
                {
                    record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    con = double.Parse(record1[0]);
                    T = 0;
                    if (record1.Length == 2)
                    {
                        T = double.Parse(record1[1]);
                        temperatureDependent = true;
                    }
                    thermalConductivityTemp[i - 1] = new double[] { con, T };
                }
                //
                ThermalConductivity thermalConductivity = new ThermalConductivity(thermalConductivityTemp);
                return thermalConductivity;
            }
            catch
            {
                _errors.Add("Failed to import thermal conductivity: " + lines.ToRows());
                return null;
            }
        }
        private static SpecificHeat GetMaterialSpecificHeat(string[] lines, out bool temperatureDependent)
        {
            // *Specific heat
            // 440000000, 0
            // 460000000, 100
            string[] record1;
            temperatureDependent = false;
            try
            {
                double sh;
                double T;
                double[][] specificHeatTemp = new double[lines.Length - 1][];
                for (int i = 1; i < lines.Length; i++)
                {
                    record1 = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    sh = double.Parse(record1[0]);
                    T = 0;
                    if (record1.Length == 2)
                    {
                        T = double.Parse(record1[1]);
                        temperatureDependent = true;
                    }
                    specificHeatTemp[i - 1] = new double[] { sh, T };
                }
                //
                SpecificHeat specificHeat = new SpecificHeat(specificHeatTemp);
                return specificHeat;
            }
            catch
            {
                _errors.Add("Failed to import specific heat: " + lines.ToRows());
                return null;
            }
        }
        // Section
        private static SolidSection GetSolidSection(string[] dataSet, CaeGlobals.OrderedDictionary<string, Section> sections)
        {
            // Solid section can exist in two (2) formats as shown below:
            // *Solid Section, ELSET=STEEL_A, MATERIAL=STEEL_A
            // *Solid Section, MATERIAL=STEEL_A, ELSET=STEEL_A
            string regionName = null;
            string materialName = null;
            try
            {
                string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                foreach (var rec in record1)
                {
                    string[] record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length != 2) continue;
                    else if (record2[0].Trim().ToUpper() == "ELSET") regionName = record2[1].Trim();
                    else if (record2[0].Trim().ToUpper() == "MATERIAL") materialName = record2[1].Trim();
                }
                // Thickness for 2D
                double thickness = 1;
                if (dataSet.Length == 2)
                {
                    double.TryParse(dataSet[1], out thickness);
                    if (thickness <= 0) thickness = 1;
                }
                //
                string name = sections.GetNextNumberedKey("Section");
                var section = new SolidSection(name, materialName, regionName, RegionTypeEnum.ElementSetName, thickness, false);
                //
                return section;
            }
            catch
            {
                _errors.Add("Failed to import section: " + dataSet.ToRows());
                return null;
            }
        }
        private static ShellSection GetShellSection(string[] dataSet, CaeGlobals.OrderedDictionary<string, Section> sections)
        {
            // *Shell section, Elset=S4R, Material=Material-1, Offset=0
            // 5
            string regionName = null;
            string materialName = null;
            double offset = 0;
            bool composite = false;
            try
            {
                string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                foreach (var rec in record1)
                {
                    string[] record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 1 && record2[0].Trim().ToUpper() == "COMPOSITE") composite = true;
                    if (record2.Length != 2) continue;
                    else if (record2[0].Trim().ToUpper() == "ELSET") regionName = record2[1].Trim();
                    else if (record2[0].Trim().ToUpper() == "MATERIAL") materialName = record2[1].Trim();
                    else if (record2[0].Trim().ToUpper() == "OFFSET") offset = double.Parse(record2[1]);
                }
                // *Shell section, Elset=Plate, Composite
                // 0.25, , CFRP, Orientation-1      (thickness, integration points, material, orientation)
                if (composite)
                {
                    List<CompositeLayer> layers = new List<CompositeLayer>();
                    for (int i = 1; i < dataSet.Length; i++)
                    {
                        record1 = dataSet[i].Split(_splitterComma, StringSplitOptions.None);
                        if (record1.Length < 3) throw new Exception();
                        // The orientations of the layers are not imported, so every layer starts with angle 0
                        layers.Add(new CompositeLayer(record1[2].Trim(), double.Parse(record1[0]), 0));
                    }
                    if (layers.Count == 0) throw new Exception();
                    //
                    string compositeName = sections.GetNextNumberedKey("Section");
                    CompositeShellSection compositeSection =
                        new CompositeShellSection(compositeName, regionName, RegionTypeEnum.ElementSetName, layers, false);
                    compositeSection.Offset.SetEquationFromValue(offset);
                    return compositeSection;
                }
                //
                if (dataSet.Length == 2)
                {
                    record1 = dataSet[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    double thickness = double.Parse(record1[0]);
                    //
                    string name = sections.GetNextNumberedKey("Section");
                    ShellSection section = new ShellSection(name, materialName, regionName, RegionTypeEnum.ElementSetName,
                                                            thickness, false);
                    section.Offset.SetEquationFromValue(offset);
                    //
                    return section;
                }
                else throw new Exception();
            }
            catch
            {
                _errors.Add("Failed to import section: " + dataSet.ToRows());
                return null;
            }
        }
        // Surface interaction
        private static SurfaceInteraction GetSurfaceInteraction(string[][] dataSets, ref int dataSetId,
                                                                List<CalculixUserKeyword> userKeywords)
        {
            // *Surface interaction, Name=Surface_interaction-1
            SurfaceInteraction surfaceInteraction = null;
            string name = null;
            string[] record1;
            string[] record2;
            string[] dataSet = null;
            //
            try
            {
                dataSet = dataSets[dataSetId];
                record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 2)
                    {
                        if (record2[0].Trim().ToUpper() == "NAME")
                        {
                            name = record2[1].Trim();
                            break;
                        }
                    }
                }                
                dataSetId++;
                //
                if (name != null)
                {
                    string keyword;
                    surfaceInteraction = new SurfaceInteraction(name);
                    //
                    for (int i = dataSetId; i < dataSets.Length; i++)
                    {
                        dataSetId = i;
                        dataSet = dataSets[i];
                        keyword = dataSet[0].Split(_splitter, StringSplitOptions.RemoveEmptyEntries)[0].Trim().ToUpper();
                        //
                        if (_surfaceInteractionKeywords.Contains(keyword))
                        {
                            // User keyword
                            CalculixUserKeyword userKeyword = new CalculixUserKeyword(dataSet.ToRows(dataSet.Length));
                            userKeyword.Parent = surfaceInteraction;
                            userKeywords.Add(userKeyword);
                        }
                        else
                        {
                            dataSetId--;
                            break;
                        }                        
                    }
                }
                else _errors.Add("Surface interaction name not found: " + dataSet.ToRows());
                //
                return surfaceInteraction;
            }
            catch
            {
                if (name != null) name = " '" + name + "'";
                else name = "";
                _errors.Add("Failed to import surface interaction" + name + ": " + (dataSet != null ? dataSet.ToRows() : ""));
                return null;
            }
        }
        // Amplitude
        private static AmplitudeTabular GetAmplitudeTabular(string[] dataSet)
        {
            //*Amplitude, name=Amp-1
            string amplitudeName = null;
            bool totalTime = false;
            double shiftX = 0;
            double shiftY = 0;
            try
            {
                string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                string[] record2;
                //
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length != 2) continue;
                    else if (record2[0].Trim().ToUpper() == "NAME") amplitudeName = record2[1].Trim();
                    else if (record2[0].Trim().ToUpper() == "TIME") totalTime = true;
                    else if (record2[0].Trim().ToUpper() == "SHIFTX") shiftX = double.Parse(record2[1].Trim());
                    else if (record2[0].Trim().ToUpper() == "SHIFTY") shiftY = double.Parse(record2[1].Trim());
                }
                // Read amplitude points
                List<double> values = new List<double>();
                for (int i = 1; i < dataSet.Length; i++)
                {
                    record1 = dataSet[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var rec in record1) values.Add(double.Parse(rec));
                }
                if (values.Count % 2 != 0) throw new Exception("There is an odd number of values defined for the amplitude.");
                //
                int count = 0;
                double[][] timeAmplitude = new double[values.Count / 2][];
                foreach (var value in values)
                {
                    if (count % 2 == 0)
                    {
                        timeAmplitude[count / 2] = new double[] { value, 0 };
                    }
                    else
                    {
                        timeAmplitude[count / 2][1] = value;
                    }
                    count++;
                }
                //
                AmplitudeTabular amplitude = new AmplitudeTabular(amplitudeName, timeAmplitude);
                if (totalTime) amplitude.TimeSpan = AmplitudeTimeSpanEnum.TotalTime;
                if (shiftX != 0) amplitude.ShiftX = shiftX;
                if (shiftY != 0) amplitude.ShiftY = shiftY;
                //
                return amplitude;
            }
            catch
            {
                _errors.Add("Failed to import amplitude: " + dataSet.ToRows());
                return null;
            }
        }
        // Step
        private static Step GetStep(string[][] dataSets, ref int dataSetId, FeMesh mesh, CaeGlobals.OrderedDictionary<string, Step> steps,
                                    CaeGlobals.OrderedDictionary<string, ContactPair> contactPairs, List<CalculixUserKeyword> userKeywords)
        {
            // *STEP, NAME=STEP-1, NLGEOM=NO, PERTURBATION -- ABAQUS
            //
            // *STEP, NLGEOM,INC = 1000 -- CALCULIX
            bool nlgeom = false;
            int frequency;
            int? maxIncrements = null;
            bool perturbation = false;
            string[] dataSet = null;
            try
            {
                dataSet = dataSets[dataSetId];
                string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                string[] record2;
                // Capture the options on the step line
                foreach (var rec in record1)
                {
                    record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2.Length == 2) 
                    {
                        if (record2[0].Trim().ToUpper() == "NLGEOM")    // Look for ABAQUS Style "NLGEOM = YES"
                        {
                            if (record2[1].Trim().ToUpper() == "YES") nlgeom = true;
                        }
                        else if (record2[0].Trim().ToUpper() == "INC")
                        {
                            maxIncrements = int.Parse(record2[1].Trim());
                        }
                    }
                    else if (record2.Length == 1) 
                    {
                        if (record2[0] == "NLGEOM") nlgeom = true;      // Look for Calculix stye "NLGEOM"
                        else if (record2[0] == "PERTURBATION") perturbation = true;
                    }
                }
                // Go to the next keyword in Step
                dataSetId++;
                // Get step type first
                Step step = null;
                int prevDataSetId = dataSetId;
                while (dataSetId < dataSets.Length)
                {
                    dataSet = dataSets[dataSetId];
                    //
                    record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    string keyword = record1[0].Trim().ToUpper();
                    // *Static, Solver=Spooles, Direct
                    if (keyword == "*STATIC") step = GetStaticStep(dataSet);
                    else if (keyword == "*FREQUENCY") step = GetFrequencyStep(dataSet);
                    else if (keyword == "*BUCKLE") step = GetBuckleStep(dataSet);
                    else if (keyword == "*DYNAMIC") step = GetDynamicStep(dataSet);
                    else if (keyword == "*HEAT TRANSFER") step = GetHeatTransferStep(dataSet);
                    else if (keyword == "*UNCOUPLED TEMPERATURE-DISPLACEMENT") step = GetUncoupledTempDispStep(dataSet);
                    else if (keyword == "*COUPLED TEMPERATURE-DISPLACEMENT") step = GetCoupledTempDispStep(dataSet);
                    else if (keyword == "*END STEP") break;
                    //
                    dataSetId++;
                }
                step.FieldOutputs.Clear();              // Clear default field outputs
                step.Name = steps.GetNextNumberedKey("Step");
                // Get step features
                dataSetId = prevDataSetId;              // Go back to the beginning of the step
                dataSetId++;
                //
                while (dataSetId < dataSets.Length)
                {
                    dataSet = dataSets[dataSetId];      // Next keyword                    
                    //
                    record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    string keyword = record1[0].Trim().ToUpper();
                    //
                    if (keyword == "*OUTPUT" && record1.Length > 1)
                    {
                        record2 = record1[1].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                        if (record2.Length > 1)
                        {
                            frequency = int.Parse(record2[1].Trim());
                            step.OutputFrequency = frequency;
                        }
                    }
                    else if (keyword == "*BOUNDARY") AddStepBoundaryCondition(step, dataSet, mesh);
                    else if (keyword == "*CLOAD") AddStepCLoad(step, mesh, dataSet);
                    else if (keyword == "*DLOAD") AddStepDLoad(step, dataSet);
                    //
                    else if (keyword == "*NODE FILE") AddStepNodalFieldOutput(step, dataSet);
                    else if (keyword == "*EL FILE") AddStepElementFieldOutput(step, dataSet);
                    else if (keyword == "*CONTACT FILE") AddStepContactFieldOutput(step, dataSet);
                    //
                    else if (keyword == "*NODE PRINT") AddStepNodalHistoryOutput(step, dataSet);
                    else if (keyword == "*EL PRINT") AddStepElementHistoryOutput(step, dataSet);
                    else if (keyword == "*CONTACT PRINT") AddStepContactHistoryOutput(step, dataSet, contactPairs);
                    else if (keyword == "*END STEP") break;
                    else
                    {
                        // User keyword
                        CalculixUserKeyword userKeyword = new CalculixUserKeyword(dataSet.ToRows(dataSet.Length));
                        userKeyword.Parent = step;
                        userKeywords.Add(userKeyword);
                    }
                    //
                    dataSetId++;
                }
                step.Nlgeom = nlgeom;
                if (maxIncrements != null) step.MaxIncrements = (int)maxIncrements;
                step.Perturbation = perturbation;
                //
                return step;
            }
            catch
            {
                _errors.Add("Failed to import step: " + (dataSet != null ? dataSet.ToRows() : ""));
                return null;
            }
        }
        private static StaticStep GetStaticStep(string[] dataSet)
        {
            string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            StaticStep staticStep = new StaticStep("Static");
            //
            for (int i = 1; i < record1.Length; i++)
            {
                record2 = record1[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "SOLVER") staticStep.SolverType = GetSolverType(record2[1]);
                }
                else if (record2.Length == 1)
                {
                    if (record2[0].Trim().ToUpper() == "DIRECT") staticStep.Direct = true;
                    if (record2[0].Trim().ToUpper() == "STABILIZE") staticStep.Stabilize = true;
                }
            }
            if (dataSet.Length == 2)
            {
                // If the second line exists the incrementation is Direct or Automatic
                if (!staticStep.Direct) staticStep.IncrementationType = IncrementationTypeEnum.Automatic;
                //
                record2 = dataSet[1].Split(_splitterComma, StringSplitOptions.None); // must be none
                //
                if (record2.Length > 0 && record2[0].Trim().Length > 0)
                    staticStep.InitialTimeIncrement = double.Parse(record2[0]);
                if (record2.Length > 1 && record2[1].Trim().Length > 0)
                    staticStep.TimePeriod = double.Parse(record2[1]);
                if (record2.Length > 2 && record2[2].Trim().Length > 0)
                    staticStep.MinTimeIncrement = double.Parse(record2[2]);
                if (record2.Length > 3 && record2[3].Trim().Length > 0)
                    staticStep.MaxTimeIncrement = double.Parse(record2[3]);
            }
            //
            return staticStep;
        }
        private static FrequencyStep GetFrequencyStep(string[] dataSet)
        {
            string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            FrequencyStep frequencyStep = new FrequencyStep("Frequency");
            //
            for (int i = 1; i < record1.Length; i++)
            {
                record2 = record1[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "SOLVER")
                        frequencyStep.SolverType = GetSolverType(record2[1]);
                    else if (record2[0].Trim().ToUpper() == "STORAGE" && record2[1].Trim().ToUpper() == "YES")
                        frequencyStep.Storage = true;
                }
            }
            if (dataSet.Length == 2)
            {
                record2 = dataSet[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                if (record2.Length > 0) frequencyStep.NumOfFrequencies = int.Parse(record2[0]);
            }
            //
            return frequencyStep;
        }
        private static BuckleStep GetBuckleStep(string[] dataSet)
        {
            string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            BuckleStep buckleStep = new BuckleStep("Buckle");
            //
            for (int i = 1; i < record1.Length; i++)
            {
                record2 = record1[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "SOLVER") buckleStep.SolverType = GetSolverType(record2[1]);
                }
            }
            if (dataSet.Length == 2)
            {
                record2 = dataSet[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                if (record2.Length > 0) buckleStep.NumOfBucklingFactors = int.Parse(record2[0]);
            }
            //
            return buckleStep;
        }
        private static DynamicStep GetDynamicStep(string[] dataSet)
        {
            //*Dynamic, Solver = Pardiso, Alpha = -0.06, Explicit = 1, Relative to absolute
            //0.1, 1, 1E-05, 0.1
            string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            DynamicStep dynamicStep = new DynamicStep("Dynamic");
            //
            for (int i = 1; i < record1.Length; i++)
            {
                record2 = record1[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "SOLVER") dynamicStep.SolverType = GetSolverType(record2[1]);
                    else if (record2[0].Trim().ToUpper() == "ALPHA") dynamicStep.Alpha = double.Parse(record2[1]);
                    else if (record2[0].Trim().ToUpper() == "EXPLICIT")
                        dynamicStep.SolutionProcedure = (SolutionProcedureEnum)int.Parse(record2[1]);
                }
                else if (record2.Length == 1)
                {
                    if (record2[0].Trim().ToUpper() == "DIRECT") dynamicStep.Direct = true;
                    else if (record2[0].Trim().ToUpper().StartsWith("RELATIVE"))
                        dynamicStep.RelativeToAbsolute = true;
                }
            }
            if (dataSet.Length == 2)
            {
                // If the second line exists the incrementation is Direct or Automatic
                if (!dynamicStep.Direct) dynamicStep.IncrementationType = IncrementationTypeEnum.Automatic;
                //
                record2 = dataSet[1].Split(_splitterComma, StringSplitOptions.None); // must be none
                //
                if (record2.Length > 0 && record2[0].Trim().Length > 0)
                    dynamicStep.InitialTimeIncrement = double.Parse(record2[0]);
                if (record2.Length > 1 && record2[1].Trim().Length > 0)
                    dynamicStep.TimePeriod = double.Parse(record2[1]);
                if (record2.Length > 2 && record2[2].Trim().Length > 0)
                    dynamicStep.MinTimeIncrement = double.Parse(record2[2]);
                if (record2.Length > 3 && record2[3].Trim().Length > 0)
                    dynamicStep.MaxTimeIncrement = double.Parse(record2[3]);
            }
            //
            return dynamicStep;
        }
        private static HeatTransferStep GetHeatTransferStep(string[] dataSet)
        {
            string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            HeatTransferStep heatTransferStep = new HeatTransferStep("Heat");
            heatTransferStep.SteadyState = false;
            //
            for (int i = 1; i < record1.Length; i++)
            {
                record2 = record1[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "SOLVER")
                        heatTransferStep.SolverType = GetSolverType(record2[1]);
                    else if (record2[0].Trim().ToUpper() == "DELTMX")
                        heatTransferStep.Deltmx = double.Parse(record2[1]);
                }
                else if (record2.Length == 1)
                {
                    if (record2[0].Trim().ToUpper() == "DIRECT") heatTransferStep.Direct = true;
                    else if (record2[0].Trim().ToUpper() == "STEADY STATE") heatTransferStep.SteadyState = true;
                }
            }
            if (dataSet.Length == 2)
            {
                // If the second line exists the incrementation is Direct or Automatic
                if (!heatTransferStep.Direct) heatTransferStep.IncrementationType = IncrementationTypeEnum.Automatic;
                //
                record2 = dataSet[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                if (record2.Length > 0) heatTransferStep.InitialTimeIncrement = double.Parse(record2[0]);
                if (record2.Length > 1) heatTransferStep.TimePeriod = double.Parse(record2[1]);
                if (record2.Length > 2) heatTransferStep.MinTimeIncrement = double.Parse(record2[2]);
                if (record2.Length > 3) heatTransferStep.MaxTimeIncrement = double.Parse(record2[3]);
            }
            //
            return heatTransferStep;
        }
        private static UncoupledTempDispStep GetUncoupledTempDispStep(string[] dataSet)
        {
            //                                                                                                                      
            // This method was added by Frank Ebing                                                                                 
            //                                                                                                                      
            string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            UncoupledTempDispStep uncoupledTempDispStep = new UncoupledTempDispStep("UncoupledTempDispStep");
            uncoupledTempDispStep.SteadyState = false;
            //
            for (int i = 1; i < record1.Length; i++)
            {
                record2 = record1[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "SOLVER")
                        uncoupledTempDispStep.SolverType = GetSolverType(record2[1]);
                    else if (record2[0].Trim().ToUpper() == "DELTMX")
                        uncoupledTempDispStep.Deltmx = double.Parse(record2[1]);
                }
                if (record2.Length == 1)
                {
                    if (record2[0].Trim().ToUpper() == "DIRECT") uncoupledTempDispStep.Direct = true;
                    else if (record2[0].Trim().ToUpper() == "STEADY STATE") uncoupledTempDispStep.SteadyState = true;
                }
            }
            if (dataSet.Length == 2)
            {
                // If the second line exists the incrementation is Direct or Automatic
                if (!uncoupledTempDispStep.Direct) uncoupledTempDispStep.IncrementationType = IncrementationTypeEnum.Automatic;
                //
                record2 = dataSet[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                if (record2.Length > 0) uncoupledTempDispStep.InitialTimeIncrement = double.Parse(record2[0]);
                if (record2.Length > 1) uncoupledTempDispStep.TimePeriod = double.Parse(record2[1]);
                if (record2.Length > 2) uncoupledTempDispStep.MinTimeIncrement = double.Parse(record2[2]);
                if (record2.Length > 3) uncoupledTempDispStep.MaxTimeIncrement = double.Parse(record2[3]);
            }
            //
            return uncoupledTempDispStep;
        }
        private static CoupledTempDispStep GetCoupledTempDispStep(string[] dataSet)
        {
            //                                                                                                                      
            // This method was added by Frank Ebing                                                                                 
            //                                                                                                                      
            string[] record1 = dataSet[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            CoupledTempDispStep coupledTempDispStep = new CoupledTempDispStep("CoupledTempDispStep");
            coupledTempDispStep.SteadyState = false;
            //
            for (int i = 1; i < record1.Length; i++)
            {
                record2 = record1[i].Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length == 2)
                {
                    if (record2[0].Trim().ToUpper() == "SOLVER")
                        coupledTempDispStep.SolverType = GetSolverType(record2[1]);
                    else if (record2[0].Trim().ToUpper() == "DELTMX")
                        coupledTempDispStep.Deltmx = double.Parse(record2[1]);
                }
                if (record2.Length == 1)
                {
                    if (record2[0].Trim().ToUpper() == "DIRECT") coupledTempDispStep.Direct = true;
                    else if (record2[0].Trim().ToUpper() == "STEADY STATE") coupledTempDispStep.SteadyState = true;
                }
            }
            if (dataSet.Length == 2)
            {
                // If the second line exists the incrementation is Direct or Automatic
                if (!coupledTempDispStep.Direct) coupledTempDispStep.IncrementationType = IncrementationTypeEnum.Automatic;
                //
                record2 = dataSet[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                //
                if (record2.Length > 0) coupledTempDispStep.InitialTimeIncrement = double.Parse(record2[0]);
                if (record2.Length > 1) coupledTempDispStep.TimePeriod = double.Parse(record2[1]);
                if (record2.Length > 2) coupledTempDispStep.MinTimeIncrement = double.Parse(record2[2]);
                if (record2.Length > 3) coupledTempDispStep.MaxTimeIncrement = double.Parse(record2[3]);
            }
            //
            return coupledTempDispStep;
        }
        private static SolverTypeEnum GetSolverType(string solverName)
        {
            SolverTypeEnum solverType = (SolverTypeEnum)Enum.Parse(typeof(SolverTypeEnum), solverName.Replace(" ", ""), true);
            return solverType;
        }
        // BCs
        private static void AddStepBoundaryCondition(Step step, string[] lines, FeMesh mesh)
        {
            // *Boundary, Amplitude=Amp-1
            // Set_1, 2, 2
            // Set_1, 3, 3, 0.001
            // Set_1, 1, 3, 0
            try
            {
                string name;
                string nodeSetName;
                int dof;
                int nodeId;
                double value;
                Dictionary<string, FeNodeSet> nodeSets = new Dictionary<string, FeNodeSet>();
                Dictionary<string, BoundaryCondition> boundaryConditions = new Dictionary<string, BoundaryCondition>();
                HashSet<string> allBCNames = new HashSet<string>(step.BoundaryConditions.Keys);
                // Amplitude
                string amplitudeName = GetAmplitudeName(lines[0]);
                //
                for (var i = 1; i < lines.Length; i++)
                {
                    string[] recordBC = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    // Create Boundary Condition
                    // Get regionName
                    string regionName = recordBC[0].Trim();
                    // Create new internal node set if it does not exist
                    if (!mesh.NodeSets.Keys.Contains(regionName) && int.TryParse(regionName, out nodeId))
                    {
                        nodeSetName = FeMesh.GetNextFreeInternalName(nodeSets, regionName);
                        FeNodeSet nodeSet = new FeNodeSet(nodeSetName, new int[] { nodeId });
                        nodeSets.Add(nodeSet.Name, nodeSet);
                        //
                        regionName = nodeSetName;
                    }
                    // Abaqus
                    if (recordBC[1].Trim().ToUpper() == "ENCASTRE")
                    {
                        name = allBCNames.GetNextNumberedKey("Displacement_rotation");
                        DisplacementRotation dispRotBC = new DisplacementRotation(name, regionName, RegionTypeEnum.NodeSetName,
                                                                                  false, false, 0);
                        dispRotBC.U1.SetEquationFromValue(0);
                        dispRotBC.U2.SetEquationFromValue(0);
                        dispRotBC.U3.SetEquationFromValue(0);
                        dispRotBC.UR1.SetEquationFromValue(0);
                        dispRotBC.UR2.SetEquationFromValue(0);
                        dispRotBC.UR3.SetEquationFromValue(0);
                        // Add
                        boundaryConditions.Add(name, dispRotBC);
                    }
                    else
                    {
                        // Get the prescribed displacement
                        int dofStart = int.Parse(recordBC[1]);
                        int dofEnd = dofStart;
                        if (recordBC.Length > 2 && int.TryParse(recordBC[2], out dof)) dofEnd = dof;
                        double dofValue = 0;
                        if (recordBC.Length == 4 && double.TryParse(recordBC[3], out value)) dofValue = value;
                        //
                        if (dofStart == 11)
                        {
                            name = allBCNames.GetNextNumberedKey("Temperature");
                            TemperatureBC tempBC = new TemperatureBC(name, regionName, RegionTypeEnum.NodeSetName, dofValue, false);
                            // Amplitude
                            if (amplitudeName != null) tempBC.AmplitudeName = amplitudeName;
                            // Add
                            boundaryConditions.Add(name, tempBC);
                        }
                        else
                        {
                            name = allBCNames.GetNextNumberedKey("Displacement_rotation");
                            DisplacementRotation dispRotBC = new DisplacementRotation(name, regionName, RegionTypeEnum.NodeSetName,
                                                                                      false, false, 0);
                            // Amplitude
                            if (amplitudeName != null) dispRotBC.AmplitudeName = amplitudeName;
                            // Assign DOF prescribed displacement
                            for (var j = dofStart; j <= dofEnd; j++)
                            {
                                switch (j)
                                {
                                    case 1:
                                        dispRotBC.U1.SetEquationFromValue(dofValue);
                                        break;
                                    case 2:
                                        dispRotBC.U2.SetEquationFromValue(dofValue);
                                        break;
                                    case 3:
                                        dispRotBC.U3.SetEquationFromValue(dofValue);
                                        break;
                                    case 4:
                                        dispRotBC.UR1.SetEquationFromValue(dofValue);
                                        break;
                                    case 5:
                                        dispRotBC.UR2.SetEquationFromValue(dofValue);
                                        break;
                                    case 6:
                                        dispRotBC.UR3.SetEquationFromValue(dofValue);
                                        break;
                                }
                            }
                            // Add
                            boundaryConditions.Add(name, dispRotBC);
                        }
                    }
                    allBCNames.Add(name);
                }
                //
                //MergeStepBoudaryConditions(boundaryConditions, nodeSets, step, mesh);
                //
                foreach (var entry in boundaryConditions) step.AddBoundaryCondition(entry.Value);
                foreach (var entry in nodeSets) mesh.AddNodeSet(entry.Value);
            }
            catch
            {
                _errors.Add("Failed to import boundary condition: " + lines.ToRows());
            }
        }
        // Loads
        private static void AddStepCLoad(Step step, FeMesh mesh, string[] lines)
        {
            // *CLoad, Amplitude=Amp-1
            // LD_BRTIP, 2, 10000 - Concentrated Force (f1,f2,f3)
            // 6623, 1, 22.99137  - Concentrated Force (f1,f2,f3)
            // LD_BRTIP, 6, 10000 - Moment (m1,m2,m3)
            try
            {
                // CLoad can either be a concentrated force or moment
                string nameCF;
                string nameMom;
                int nodeId;
                FeNodeSet nodeSet;
                // Amplitude
                string amplitudeName = GetAmplitudeName(lines[0]);
                //
                for (var i = 1; i < lines.Length; i++)
                {
                    nameCF = step.Loads.GetNextNumberedKey("Concentrated_force");
                    nameMom = step.Loads.GetNextNumberedKey("Moment");
                    //
                    string[] recordCL = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    // Get regionName name or nodeId
                    nodeId = -1;
                    string regionName = recordCL[0].Trim();
                    if (!mesh.NodeSets.ContainsKey(regionName)) int.TryParse(regionName, out nodeId);
                    if (nodeId != -1)
                    {
                        regionName = mesh.NodeSets.GetNextNumberedKey("Auto_created");
                        nodeSet = new FeNodeSet(regionName, new int[] { nodeId });
                        mesh.NodeSets.Add(regionName, nodeSet);
                    }
                    // Get degree of freedom and value
                    int dof = int.Parse(recordCL[1]); ;
                    double dofValue = double.Parse(recordCL[2]);
                    CLoad cfLoad = new CLoad(nameCF, regionName, RegionTypeEnum.NodeSetName, 0, 0, 0, false, false, 0);
                    MomentLoad momentLoad = new MomentLoad(nameMom, regionName, RegionTypeEnum.NodeSetName, 0, 0, 0,
                                                           false, false, 0);
                    // Amplitude
                    if (amplitudeName != null)
                    {
                        cfLoad.AmplitudeName = amplitudeName;
                        momentLoad.AmplitudeName = amplitudeName;
                    }
                    // Values
                    switch (dof)
                    {
                        case 1:
                            cfLoad.F1.SetEquationFromValue(dofValue, true);
                            step.AddLoad(cfLoad);
                            break;
                        case 2:
                            cfLoad.F2.SetEquationFromValue(dofValue, true);
                            step.AddLoad(cfLoad);
                            break;
                        case 3:
                            cfLoad.F3.SetEquationFromValue(dofValue, true);
                            step.AddLoad(cfLoad);
                            break;
                        case 4:
                            momentLoad.M1.SetEquationFromValue(dofValue, true);
                            step.AddLoad(momentLoad);
                            break;
                        case 5:
                            momentLoad.M2.SetEquationFromValue(dofValue, true);
                            step.AddLoad(momentLoad);
                            break;
                        case 6:
                            momentLoad.M3.SetEquationFromValue(dofValue, true);
                            step.AddLoad(momentLoad);
                            break;
                        default:
                            _errors.Add("Failed to import load: " + lines.ToRows());
                            break;
                    }
                }
            }
            catch
            {
                _errors.Add("Failed to import load: " + lines.ToRows());
            }
        }
        private static void AddStepDLoad(Step step, string[] lines)
        {
            // *DLoad, Amplitude=Amp-1
            // Eall, GRAV, 9.81, 0, 0, -1
            try
            {
                // DLoad as gravity force is the only force covered at this point
                string[] recordDL;
                string regionName;
                string loadingType;
                double gValue;
                string name;
                // Amplitude
                string amplitudeName = GetAmplitudeName(lines[0]);
                //
                for (var i = 1; i < lines.Length; i++)
                {
                    recordDL = lines[i].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                    // Get regionName
                    regionName = recordDL[0].Trim();
                    // Get loading type
                    loadingType = recordDL[1].Trim();
                    if (loadingType.ToUpper() == "GRAV")
                    {
                        // Get Gravity value
                        gValue = double.Parse(recordDL[2]);
                        name = step.Loads.GetNextNumberedKey("Grav");
                        //
                        GravityLoad gLoad = new GravityLoad(name, regionName, RegionTypeEnum.ElementSetName,
                                                            0, 0, 0, false, false, 0);
                        //
                        gLoad.F1.SetEquationFromValue(double.Parse(recordDL[3]) * gValue, true);
                        gLoad.F2.SetEquationFromValue(double.Parse(recordDL[4]) * gValue, true);
                        gLoad.F3.SetEquationFromValue(double.Parse(recordDL[5]) * gValue, true);
                        //
                        step.AddLoad(gLoad);
                    }
                    else _errors.Add("Failed to import distributed load: " + lines.ToRows());
                }
            }
            catch
            {
                _errors.Add("Failed to import gravity load: " + lines.ToRows());
            }
        }
        private static string GetAmplitudeName(string line)
        {
            //
            string amplitudeName = null;
            string[] record1 = line.Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
            string[] record2;
            //
            foreach (var rec in record1)
            {
                record2 = rec.Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                if (record2.Length != 2) continue;
                else if (record2[0].Trim().ToUpper() == "AMPLITUDE") amplitudeName = record2[1].Trim();
            }
            //
            return amplitudeName;
        }
        // Field output
        private static void AddStepNodalFieldOutput(Step step, string[] lines)
        {
            // *Node file, Frequency=2
            // U, RF, NT
            try
            {
                string name = step.FieldOutputs.GetNextNumberedKey("NF-Output");
                NodalFieldVariable variables;
                int? frequency = null;
                string[] record1;
                string[] record2;
                // Line 1
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rec in record1)
                {
                    record2 = rec.Trim().Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2[0].ToUpper().StartsWith("FREQUENCY"))
                    {
                        frequency = int.Parse(record2[1]);
                    }
                }
                // Line 2
                record1 = lines[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length > 0)
                {
                    variables = (NodalFieldVariable)Enum.Parse(typeof(NodalFieldVariable), record1[0].Replace(" ", ""), true);
                    for (int i = 1; i < record1.Length; i++)
                    {
                        variables |= (NodalFieldVariable)Enum.Parse(typeof(NodalFieldVariable), record1[i].Replace(" ", ""), true);
                    }
                    NodalFieldOutput nodalFieldOutput = new NodalFieldOutput(name, variables);
                    // Add to step
                    step.FieldOutputs.Add(name, nodalFieldOutput);
                }
            }
            catch
            {
                _errors.Add("Failed to import nodal field output: " + lines.ToRows());
            }
        }
        private static void AddStepElementFieldOutput(Step step, string[] lines)
        {
            // *Element file, Frequency=2
            // S, E
            try
            {
                string name = step.FieldOutputs.GetNextNumberedKey("EF-Output");
                ElementFieldVariable variables;
                int? frequency = null;
                string[] record1;
                string[] record2;
                // Line 1
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rec in record1)
                {
                    record2 = rec.Trim().Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2[0].ToUpper().StartsWith("FREQUENCY"))
                    {
                        frequency = int.Parse(record2[1]);
                    }
                }
                // Line 2
                record1 = lines[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length > 0)
                {
                    variables = (ElementFieldVariable)Enum.Parse(typeof(ElementFieldVariable), record1[0].Replace(" ", ""), true);
                    for (int i = 1; i < record1.Length; i++)
                    {
                        record1[i] = record1[i].Trim().ToUpper();
                        if (record1[i] != "NOE")
                            variables |= (ElementFieldVariable)Enum.Parse(typeof(ElementFieldVariable),
                                                                          record1[i].Replace(" ", ""), true);
                    }
                    ElementFieldOutput elementFieldOutput = new ElementFieldOutput(name, variables);
                    // Add to step
                    step.FieldOutputs.Add(name, elementFieldOutput);
                }
            }
            catch
            {
                _errors.Add("Failed to import element field output: " + lines.ToRows());
            }
        }
        private static void AddStepContactFieldOutput(Step step, string[] lines)
        {
            // *Contact file, Frequency=2
            // CDIS, CSTR
            try
            {
                string name = step.FieldOutputs.GetNextNumberedKey("CF-Output");
                ContactFieldVariable variables;
                int? frequency = null;
                string[] record1;
                string[] record2;
                // Line 1
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rec in record1)
                {
                    record2 = rec.Trim().Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2[0].ToUpper().StartsWith("FREQUENCY"))
                    {
                        frequency = int.Parse(record2[1]);
                    }
                }
                // Line 2
                record1 = lines[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length > 0)
                {
                    variables = (ContactFieldVariable)Enum.Parse(typeof(ContactFieldVariable), record1[0].Replace(" ", ""), true);
                    for (int i = 1; i < record1.Length; i++)
                    {
                        variables |= (ContactFieldVariable)Enum.Parse(typeof(ContactFieldVariable),
                                                                      record1[i].Replace(" ", ""), true);
                    }
                    ContactFieldOutput contactFieldOutput = new ContactFieldOutput(name, variables);
                    // Add to step
                    step.FieldOutputs.Add(name, contactFieldOutput);
                }
            }
            catch
            {
                _errors.Add("Failed to import contact field output: " + lines.ToRows());
            }
        }
        // History output
        private static void AddStepNodalHistoryOutput(Step step, string[] lines)
        {
            //*Node print, Nset=Internal_Selection-7_Fz, Totals=Only, Totals=Yes
            // U, RF, NT
            try
            {
                string name = step.HistoryOutputs.GetNextNumberedKey("NH-Output");
                NodalHistoryVariable variables;
                string regionName = null;
                int? frequency = null;
                RegionTypeEnum regionType = RegionTypeEnum.None;
                TotalsTypeEnum totalsType = TotalsTypeEnum.No;
                string[] record1;
                string[] record2;
                // Line 1
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rec in record1)
                {
                    record2 = rec.Trim().Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2[0].ToUpper().StartsWith("NSET"))
                    {
                        regionName = record2[1];
                        regionType = RegionTypeEnum.NodeSetName;
                    }
                    else if (record2[0].ToUpper().StartsWith("TOTALS"))
                    {
                        totalsType = (TotalsTypeEnum)Enum.Parse(typeof(TotalsTypeEnum), record2[1].Replace(" ", ""), true);
                    }
                    else if (record2[0].ToUpper().StartsWith("FREQUENCY"))
                    {
                        frequency = int.Parse(record2[1]);
                    }
                }
                // Line 2
                record1 = lines[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length > 0)
                {
                    variables = (NodalHistoryVariable)Enum.Parse(typeof(NodalHistoryVariable), record1[0].Replace(" ", ""), true);
                    for (int i = 1; i < record1.Length; i++)
                    {
                        variables |= (NodalHistoryVariable)Enum.Parse(typeof(NodalHistoryVariable),
                                                                      record1[i].Replace(" ", ""), true);
                    }
                    if (regionName != null)
                    {
                        NodalHistoryOutput nodalHistoryOutput = new NodalHistoryOutput(name, variables, regionName, regionType);
                        if (totalsType != TotalsTypeEnum.No) nodalHistoryOutput.TotalsType = totalsType;
                        // Add to step
                        step.HistoryOutputs.Add(name, nodalHistoryOutput);
                    }
                }
            }
            catch
            {
                _errors.Add("Failed to import nodal history output: " + lines.ToRows());
            }
        }
        private static void AddStepElementHistoryOutput(Step step, string[] lines)
        {
            //*El print, Elset=Internal_Selection-7_Fz, Totals=Only, Totals=Yes
            // S, E, ME, PEEQ
            try
            {
                string name = step.HistoryOutputs.GetNextNumberedKey("EH-Output");
                ElementHistoryVariable variables;
                string regionName = null;
                int? frequency = null;
                RegionTypeEnum regionType = RegionTypeEnum.None;
                TotalsTypeEnum totalsType = TotalsTypeEnum.No;
                string[] record1;
                string[] record2;
                // Line 1
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rec in record1)
                {
                    record2 = rec.Trim().Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2[0].ToUpper().StartsWith("ELSET"))
                    {
                        regionName = record2[1];
                        regionType = RegionTypeEnum.ElementSetName;
                    }
                    else if (record2[0].ToUpper().StartsWith("TOTALS"))
                    {
                        totalsType = (TotalsTypeEnum)Enum.Parse(typeof(TotalsTypeEnum), record2[1].Replace(" ", ""), true);
                    }
                    else if (record2[0].ToUpper().StartsWith("FREQUENCY"))
                    {
                        frequency = int.Parse(record2[1]);
                    }
                }
                // Line 2
                record1 = lines[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length > 0)
                {
                    variables = (ElementHistoryVariable)Enum.Parse(typeof(ElementHistoryVariable),
                                                                   record1[0].Replace(" ", ""), true);
                    for (int i = 1; i < record1.Length; i++)
                    {
                        variables |= (ElementHistoryVariable)Enum.Parse(typeof(ElementHistoryVariable),
                                                                        record1[i].Replace(" ", ""), true);
                    }
                    if (regionName != null)
                    {
                        ElementHistoryOutput elementHistoryOutput = new ElementHistoryOutput(name, variables, regionName,
                                                                                             regionType);
                        if (totalsType != TotalsTypeEnum.No) elementHistoryOutput.TotalsType = totalsType;
                        // Add to step
                        step.HistoryOutputs.Add(name, elementHistoryOutput);
                    }
                }
            }
            catch
            {
                _errors.Add("Failed to import element history output: " + lines.ToRows());
            }
        }
        private static void AddStepContactHistoryOutput(Step step, string[] lines,
                                                        CaeGlobals.OrderedDictionary<string, ContactPair> contactPairs)
        {
            //*Contact print, Elset=Internal_Selection-7_Fz, Totals=Only, Totals=Yes
            // S, E, ME, PEEQ
            try
            {
                string name = step.HistoryOutputs.GetNextNumberedKey("CH-Output");
                ContactHistoryVariable variables;
                string masterName = null;
                string slaveName = null;
                int? frequency = null;
                TotalsTypeEnum totalsType = TotalsTypeEnum.No;
                string[] record1;
                string[] record2;
                // Line 1
                record1 = lines[0].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                foreach (var rec in record1)
                {
                    record2 = rec.Trim().Split(_splitterEqual, StringSplitOptions.RemoveEmptyEntries);
                    if (record2[0].ToUpper().StartsWith("MASTER"))
                    {
                        masterName = record2[1];
                        //regionType = RegionTypeEnum.ElementSetName;
                    }
                    else if (record2[0].ToUpper().StartsWith("SLAVE"))
                    {
                        slaveName = record2[1];
                        //regionType = RegionTypeEnum.ElementSetName;
                    }
                    else if (record2[0].ToUpper().StartsWith("TOTALS"))
                    {
                        totalsType = (TotalsTypeEnum)Enum.Parse(typeof(TotalsTypeEnum), record2[1].Replace(" ", ""), true);
                    }
                    else if (record2[0].ToUpper().StartsWith("FREQUENCY"))
                    {
                        frequency = int.Parse(record2[1]);
                    }
                }
                // Line 2
                record1 = lines[1].Split(_splitterComma, StringSplitOptions.RemoveEmptyEntries);
                if (record1.Length > 0)
                {
                    variables = (ContactHistoryVariable)Enum.Parse(typeof(ContactHistoryVariable),
                                                                   record1[0].Replace(" ", ""), true);
                    for (int i = 1; i < record1.Length; i++)
                    {
                        variables |= (ContactHistoryVariable)Enum.Parse(typeof(ContactHistoryVariable),
                                                                        record1[i].Replace(" ", ""), true);
                    }
                    // Find the contact pair
                    if (masterName != null && slaveName != null)
                    {
                        string contactPairName = null;
                        foreach (var entry in contactPairs)
                        {
                            if (entry.Value.MasterRegionName == masterName && entry.Value.SlaveRegionName == slaveName)
                            {
                                contactPairName = entry.Key;
                                break;
                            }
                        }
                        if (contactPairName != null)
                        {
                            ContactHistoryOutput contactHistoryOutput = new ContactHistoryOutput(name, variables, contactPairName);
                            if (totalsType != TotalsTypeEnum.No) contactHistoryOutput.TotalsType = totalsType;
                            // Add to step
                            step.HistoryOutputs.Add(name, contactHistoryOutput);
                        }
                    }
                }
            }
            catch
            {
                _errors.Add("Failed to import contact history output: " + lines.ToRows());
            }
        }
        private static void MergeEdgeElements(Dictionary<int, FeElement> elements)
        {
            int[] key;
            FeElement[] elementsToRemove;
            List<FeElement> elementsToMerge;
            CompareIntArray comparer = new CompareIntArray();
            Dictionary<int[], List<FeElement>> nodeIdsElements = new Dictionary<int[], List<FeElement>>(comparer);
            foreach (var entry in elements)
            {
                if (entry.Value is FeElement1D edgeElement)
                {
                    key = edgeElement.NodeIds;
                    Array.Sort(key);
                    if (nodeIdsElements.TryGetValue(key, out elementsToMerge)) elementsToMerge.Add(edgeElement);
                    else nodeIdsElements.Add(key, new List<FeElement>() { edgeElement });
                }
            }
            //
            foreach (var entry in nodeIdsElements)
            {
                if (entry.Value.Count > 1)
                {
                    elementsToRemove = entry.Value.ToArray();
                    for (int i = 1; i < elementsToRemove.Length; i++)
                    {
                        elements.Remove(elementsToRemove[i].Id);
                    }
                }
            }
        }


        //  LINEAR ELEMENTS                                                                                                         
        private static LinearBeamElement GetLinearBeamElement(ref int lineId, string[] lines, string[] splitter)
        {
            // 1, 598, 1368
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(2, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new LinearBeamElement(id, nodeIds);
        }
        private static LinearTriangleElement GetLinearTriangleElement(ref int lineId, string[] lines, string[] splitter)
        {
            // 1, 598, 1368, 1306
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(3, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new LinearTriangleElement(id, nodeIds);
        }
        private static LinearQuadrilateralElement GetLinearQuadrilateralElement(ref int lineId, string[] lines, string[] splitter)
        {
            // 1, 598, 1368, 1306, 16
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(4, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new LinearQuadrilateralElement(id, nodeIds);
        }
        private static LinearTetraElement GetLinearTetraElement(ref int lineId, string[] lines, string[] splitter)
        {
            // 1, 598, 1368, 1306, 1291
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(4, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new LinearTetraElement(id, nodeIds);
        }
        private static LinearPyramidElement GetLinearPyramidElement(ref int lineId, string[] lines, string[] splitter)
        {
            // 1, 598, 1368, 1306, 1291, 3
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(5, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new LinearPyramidElement(id, nodeIds);
        }
        private static LinearWedgeElement GetLinearWedgeElement(ref int lineId, string[] lines, string[] splitter)
        {
            // 1,  132,  133,  495,  646,  647, 1009
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(6, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new LinearWedgeElement(id, nodeIds);
        }
        private static LinearHexaElement GetLinearHexaElement(ref int lineId, string[] lines, string[] splitter)
        {
            // 1, 598, 1368, 1306, 1291, 3, 4, 5, 6
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(8, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new LinearHexaElement(id, nodeIds);
        }


        //  PARABOLIC ELEMENTS                                                                                                      
        private static ParabolicBeamElement GetParabolicBeamElement(ref int lineId, string[] lines, string[] splitter)
        {
            // *ELEMENT, TYPE = T3D3
            // 1, 598, 1368, 1306
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(3, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new ParabolicBeamElement(id, nodeIds);
        }
        private static ParabolicTriangleElement GetParabolicTriangleElement(ref int lineId, string[] lines, string[] splitter)
        {
            // *ELEMENT, TYPE = S6
            // 1, 598, 1368, 1306, 1291, 15 ,16
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(6, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new ParabolicTriangleElement(id, nodeIds);
        }
        private static ParabolicQuadrilateralElement GetParabolicQuadrilateralElement(ref int lineId, string[] lines,
                                                                                      string[] splitter)
        {
            // *ELEMENT, TYPE = S8
            // 1, 5518, 5519, 4794, 5898, 19815, 19819, 19817, 19816
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(8, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new ParabolicQuadrilateralElement(id, nodeIds);
        }
        private static ParabolicTetraElement GetParabolicTetraElement(ref int lineId, string[] lines, string[] splitter)
        {
            // *ELEMENT, TYPE = C3D10
            // 1,1,10,47,19,37,57,78,72,9,45
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(10, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new ParabolicTetraElement(id, nodeIds);
        }
        private static ParabolicPyramidElement GetParabolicPyramidElement(ref int lineId, string[] lines, string[] splitter)
        {
            // *ELEMENT, TYPE = C3D13
            // 1,1,10,47,19,37,57,78,72,9,45,
            // 46,20,56
            int id;
            int[] gmshNodeIds;
            GetElementIdAndNodeIds(13, ref lineId, lines, splitter, out id, out gmshNodeIds);
            //
            int[] nodeIds = new int[gmshNodeIds.Length];
            Array.Copy(gmshNodeIds, nodeIds, 6);
            //
            nodeIds[8] = gmshNodeIds[6];
            nodeIds[9] = gmshNodeIds[7];
            nodeIds[6] = gmshNodeIds[8];
            //
            nodeIds[10] = gmshNodeIds[9];
            nodeIds[7] = gmshNodeIds[10];
            nodeIds[11] = gmshNodeIds[11];
            nodeIds[12] = gmshNodeIds[12];
            //
            return new ParabolicPyramidElement(id, nodeIds);
        }
        private static ParabolicWedgeElement GetParabolicWedgeElement(ref int lineId, string[] lines, string[] splitter)
        {
            // *ELEMENT, TYPE = C3D15
            // 1,1,10,47,19,37,57,78,72,9,45,
            // 46,20,56,76,77
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(15, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new ParabolicWedgeElement(id, nodeIds);
        }
        private static ParabolicHexaElement GetParabolicHexaElement(ref int lineId, string[] lines, string[] splitter)
        {
            // *ELEMENT, TYPE = C3D20R
            // 1,1,10,47,19,37,57,78,72,9,45,
            // 46,20,56,76,77,73,38,55,75,70
            int id;
            int[] nodeIds;
            GetElementIdAndNodeIds(20, ref lineId, lines, splitter, out id, out nodeIds);
            //
            return new ParabolicHexaElement(id, nodeIds);
        }
        private static void GetElementIdAndNodeIds(int numOfNodes, ref int lineId, string[] lines,
                                                   string[] splitter, out int elementId, out int[] nodeIds)
        {
            int numOfRecords = numOfNodes + 1;
            string[] splitStrings = new string[numOfRecords];
            //
            int count = 0;
            string[] record;
            while (count < numOfRecords)
            {
                record = lines[lineId].Split(splitter, StringSplitOptions.RemoveEmptyEntries);
                //
                for (int i = 0; i < record.Length; i++)
                {
                    splitStrings[count++] = record[i];
                }
                lineId++;
            }
            lineId--;   // set the lineId to the last line
            // Element id
            elementId = int.Parse(splitStrings[0]);
            // Node ids
            nodeIds = new int[numOfNodes];
            for (int i = 1; i < splitStrings.Length; i++) nodeIds[i - 1] = int.Parse(splitStrings[i]);
        }
        //
        private static void AddError(string error)
        {
            Errors.Add(error);
            if (WriteDataToOutputStatic != null) WriteDataToOutputStatic(error);
        }
        private static void AddWarning(string warning)
        {
            Warnings.Add(warning);
            if (WriteDataToOutputStatic != null) WriteDataToOutputStatic(warning);
        }










    }
}
