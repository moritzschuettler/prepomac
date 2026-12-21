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
using System.ComponentModel;
using System.Globalization;

namespace CaeResults
{
    public static class FrdFileReader
    {
        static Dictionary<string, string> componentNameMap = new Dictionary<string, string>()
        {
            { "D1", FOComponentNames.U1},
            { "D2", FOComponentNames.U2},
            { "D3", FOComponentNames.U3},
            //
            { "SXX", FOComponentNames.S11},
            { "SYY", FOComponentNames.S22},
            { "SZZ", FOComponentNames.S33},
            { "SXY", FOComponentNames.S12},
            { "SYZ", FOComponentNames.S23},
            { "SZX", FOComponentNames.S13},
            //
            { "MEXX", FOComponentNames.ME11},
            { "MEYY", FOComponentNames.ME22},
            { "MEZZ", FOComponentNames.ME33},
            { "MEXY", FOComponentNames.ME12},
            { "MEYZ", FOComponentNames.ME23},
            { "MEZX", FOComponentNames.ME13},
            //
            { "EXX", FOComponentNames.E11},
            { "EYY", FOComponentNames.E22},
            { "EZZ", FOComponentNames.E33},
            { "EXY", FOComponentNames.E12},
            { "EYZ", FOComponentNames.E23},
            { "EZX", FOComponentNames.E13},
            //
            { "TEM(%)", "TEM"},
            { "STR(%)", "STR"}
        };
        private static readonly string _materialName = "MATERIAL_";
        private static readonly string _gapMaterialName = "MATERIAL_GAP";
        private static readonly string _springMaterialName = "MATERIAL_SPRING";
        private static readonly string _massMaterialName = "MATERIAL_MASS";
        //
        private static readonly int _gapMaterialId = -1;
        private static readonly int _springMaterialId = -2;
        private static readonly int _massMaterialId = -3;
        //
        private static readonly string _gapElementsPartName = "Gap_elements";
        private static readonly int _lastGapElementsPartId = 9899;
        private static readonly int _maxNumberOfGapElementPatches = 1000;
        //
        private static HashSet<int[]> _bemaNodeIds;
        // CalculiX writes the reaction heat flux of an axisymmetric model for its 2 degree segment, while the loads, the
        // concentrated heat fluxes and the forces of the results file are given for the full revolution
        private const float _axisymmetricSegmentsPerRevolution = 180;
        private static readonly string[] _axisymmetricSegmentFieldNames = new string[] { FOFieldNames.Rfl };
        // The modes of a frequency step are normalized to the mass of the segment, 1/180 of the mass of the revolution,
        // and the buckling modes to its stiffness, 1/180 of the stiffness of the revolution. The responses of the dynamic
        // steps are not modes, and neither is the base state a buckling step writes at time 0
        private static readonly StepTypeEnum[] _massNormalizedModeStepTypes = new StepTypeEnum[]
        {
            StepTypeEnum.Frequency,
            StepTypeEnum.ComplexFrequency
        };
        private static readonly string[] _axisymmetricModeFieldNames = new string[]
        {
            FOFieldNames.Disp,
            FOFieldNames.Stress,
            FOFieldNames.ZZStr,
            FOFieldNames.ToStrain,
            FOFieldNames.MeStrain,
            FOFieldNames.Forc,
            FOFieldNames.Contact
        };
        private static readonly string[] _axisymmetricModeEnergyFieldNames = new string[]
        {
            FOFieldNames.Ener,
            FOFieldNames.Cels
        };


        // Methods                                                                                                                  
        static public void ScaleAxisymmetricSegmentFields(FeResults results)
        {
            foreach (var fieldName in _axisymmetricSegmentFieldNames)
                results.ScaleFieldValues(fieldName, _axisymmetricSegmentsPerRevolution);
        }
        static public void ScaleAxisymmetricModesToRevolution(FeResults results)
        {
            float factor = (float)(1 / Math.Sqrt(_axisymmetricSegmentsPerRevolution));
            foreach (var fieldName in _axisymmetricModeFieldNames)
                results.ScaleFieldValues(fieldName, factor, IsAxisymmetricMode);
            foreach (var fieldName in _axisymmetricModeEnergyFieldNames)
                results.ScaleFieldValues(fieldName, factor * factor, IsAxisymmetricMode);
        }
        static private bool IsAxisymmetricMode(FieldData fieldData)
        {
            if (fieldData.StepType == StepTypeEnum.Buckling) return fieldData.Time != 0;
            return _massNormalizedModeStepTypes.Contains(fieldData.StepType);
        }
        static public void ReadHeading(string fileName, out string hashName, out string modelSpace)
        {
            hashName = null;
            modelSpace = null;
            if (fileName == null || !File.Exists(fileName)) return;
            //
            string line;
            List<string> lines = new List<string>();
            using (StreamReader reader = new StreamReader(fileName))
            {
                while ((line = reader.ReadLine()) != null && !line.StartsWith("    2C", StringComparison.Ordinal))
                    lines.Add(line);
            }
            hashName = GetHashName(lines.ToArray());
            modelSpace = GetModelSpace(lines.ToArray());
        }
        static public FeResults Read(string fileName)
        {
            if (fileName != null && File.Exists(fileName))
            {
                if (fileName.ToUpper().Contains("RESULTSFORLASTITERATIONS.FRD"))
                {
                    CompareIntArray comparer = new CompareIntArray();
                    _bemaNodeIds = new HashSet<int[]>(comparer);
                }
                //
                List<FrdDataSet> dataSets = GetDataSets(fileName);
                if (dataSets == null) return null;
                //
                string setID;
                Dictionary<int, FeNode> nodes = null;
                Dictionary<int, int> nodeIdsLookUp = null;
                Dictionary<int, FeElement> elements = null;
                HashSet<int> gapMaterialIds = null;
                HashSet<int> springMaterialIds = null;
                HashSet<int> massMaterialIds = null;
                Dictionary<int, string> materialIdMaterialName = null;
                Dictionary<int, List<int>> materialIdElementIds = null;
                //
                FeResults result = new FeResults(fileName, null);
                Field field;
                FieldData fieldData = null;
                FieldData prevFieldData = null;
                //
                bool constantWidth = true;
                //
                foreach (FrdDataSet dataSet in dataSets)
                {
                    setID = dataSet.Lines[0];
                    if (setID.StartsWith("    1C", StringComparison.Ordinal))  // Data
                    {
                        result.HashName = GetHashName(dataSet.Lines);
                        result.ModelSpace = GetModelSpace(dataSet.Lines);
                        result.DateTime = GetDateTime(dataSet.Lines);
                        result.UnitSystem = GetUnitSystem(dataSet.Lines); // calls SetConverterUnits on the UnitSystem
                        GetMaterialIdsAndNames(dataSet.Lines, out materialIdMaterialName, out gapMaterialIds,
                                               out springMaterialIds, out massMaterialIds);
                    }
                    else if (setID.StartsWith("    2C", StringComparison.Ordinal)) // Nodes
                    {
                        if (dataSet.IsBinary) nodes = GetNodesBinary(dataSet, out nodeIdsLookUp);
                        else
                        {
                            constantWidth = IsConstantWidth(dataSet.Lines);
                            nodes = GetNodes(dataSet.Lines, constantWidth, out nodeIdsLookUp);
                        }
                    }
                    else if (setID.StartsWith("    3C", StringComparison.Ordinal)) // Elements
                    {
                        if (dataSet.IsBinary)
                            elements = GetElementsBinary(dataSet, gapMaterialIds, springMaterialIds, massMaterialIds,
                                                         out materialIdElementIds);
                        else
                            elements = GetElements(dataSet.Lines, gapMaterialIds, springMaterialIds, massMaterialIds,
                                                   out materialIdElementIds);
                    }
                    else if (setID.StartsWith("    1PSTEP", StringComparison.Ordinal)) // Fields
                    {
                        GetField(dataSet, constantWidth, prevFieldData, nodeIdsLookUp, out fieldData, out field);
                        result.AddField(fieldData, field);
                        prevFieldData = fieldData.DeepClone();
                    }
                }
                //
                result.Preprocess();
                //
                if (nodes != null && elements != null)
                {
                    RemoveErrorElements(nodes, ref elements);
                    //
                    int[] gapElementIds = GetGapElementIds(elements, gapMaterialIds, materialIdElementIds);
                    List<int[]> gapElementPatches = GetGapElementPatches(nodes, elements, gapElementIds);
                    for (int i = 0; i < gapElementPatches.Count; i++)
                    {
                        foreach (var elementId in gapElementPatches[i])
                            elements[elementId].PartId = GetGapElementsPartId(i, gapElementPatches.Count);
                    }
                    //
                    FeMesh mesh = new FeMesh(nodes, elements, MeshRepresentation.Results);
                    if (gapElementPatches.Count > 0) RenameGapElementsParts(mesh, gapElementPatches.Count);                    mesh.ResetPartsColor();
                    result.SetMesh(mesh, nodeIdsLookUp);
                    // Material element sets
                    FeElementSet elementSet;
                    if (materialIdMaterialName != null && materialIdElementIds != null)
                    {
                        foreach (var entry in materialIdMaterialName)
                        {
                            if (materialIdElementIds.ContainsKey(entry.Key))
                            {
                                elementSet = new FeElementSet(entry.Value, materialIdElementIds[entry.Key].ToArray());
                                result.Mesh.AddElementSet(elementSet);
                            }
                        }
                    }
                    // Gap element sets
                    if (gapElementIds.Length > 0)
                    {
                        elementSet = new FeElementSet(_gapMaterialName, gapElementIds);
                        result.Mesh.AddElementSet(elementSet);
                    }
                    // Spring element sets - *SPRING elements are not written into the frd file - this is always empty
                    if (springMaterialIds.Count > 0 && materialIdElementIds.ContainsKey(_springMaterialId))
                    {
                        elementSet = new FeElementSet(_springMaterialName, materialIdElementIds[_springMaterialId].ToArray());
                        result.Mesh.AddElementSet(elementSet);
                    }
                    // Mass element sets - *MASS elements are not written into the frd file - this is always empty
                    if (massMaterialIds.Count > 0 && materialIdElementIds.ContainsKey(_massMaterialId))
                    {
                        elementSet = new FeElementSet(_massMaterialName, materialIdElementIds[_massMaterialId].ToArray());
                        result.Mesh.AddElementSet(elementSet);
                    }
                    // Recognize the face and the edge types from the mesh
                    result.Mesh.DetectFaceTypes();
                    result.Mesh.DetectEdgeTypes();
                    //
                    return result;
                }
            }
            //
            return null;
        }
        static bool IsConstantWidth(string[] lines)
        {
            // sample frd lines
            // ccx 2.12 mkl
            // -1         1-1.35800E+03-3.18000E+02-9.99201E-13
            // -1      1300 7.15000E+02-3.19150E+02 8.66850E+02
            //
            // ccx 2.10 kwip
            // -1         1-1.35800E+03-3.18000E+02-9.99201E-13
            //
            // ccx 2.12 kwip
            // -1         1-1.35800E+03-3.18000E+02-9.99201E-13
            // -1      1300 7.15000E+02-3.19150E+02 8.66850E+02
            //
            // ccx 2.13 kwip
            // -1         1-1.35800E+03-3.18000E+02-9.99201E-13
            // -1      1300 7.15000E+02-3.19150E+02 8.66850E+02
            //
            // ccx 2.10 CalculiX-GE-OSS-2.10-win-x64
            // -1         1-1.35800E+003-3.18000E+002-9.99201E-013
            // -1      13007.15000E+002-3.19150E+0028.66850E+002
            // -1     160327.95006E+0024.15000E+0021.50000E+002
            //
            // line 0 is the line with the SetID, number of nodes ...
            //

            int len = lines[1].Length;
            for (int i = 2; i < lines.Length; i++)
            {
                if (lines[i].Length != len)
                    return false;
            }
            return true;


            int start = 13;
            string values = lines[1].Substring(start, lines[1].Length - start);
            if (values.Contains(' ')) return true;
            if (values[0] == ' ' && values[12] == ' ' && values[24] == ' ') return true;
            return false;
        }
        static private DateTime GetDateTime(string[] lines)
        {
            DateTime dateTime = new DateTime();
            DateTime time = new DateTime();
            string[] tmp;
            //
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("1UDATE"))
                {
                    tmp = lines[i].Split(new string[] { " " }, StringSplitOptions.RemoveEmptyEntries);
                    dateTime = DateTime.Parse(tmp[1]);
                }
                else if (lines[i].Contains("1UTIME"))
                {
                    tmp = lines[i].Split(new string[] { " " }, StringSplitOptions.RemoveEmptyEntries);
                    time = DateTime.Parse(tmp[1]);
                }
            }
            //
            dateTime = dateTime.AddHours(time.Hour);
            dateTime = dateTime.AddMinutes(time.Minute);
            dateTime = dateTime.AddSeconds(time.Second);
            //
            return dateTime;
        }
        static private string GetHashName(string[] lines)
        {
            string[] tmp;
            //
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].ToUpper().Contains("HASH"))
                {
                    tmp = lines[i].Split(new string[] { "," }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var part in tmp)
                    {
                        if (part.ToUpper().Contains("HASH"))
                        {
                            tmp = part.Split(new string[] { ":" }, StringSplitOptions.RemoveEmptyEntries);
                            return tmp[1].Trim();
                        }
                    }
                
                }
            }
            //
            return Tools.GetRandomString(8);
        }
        static private string GetModelSpace(string[] lines)
        {
            //    1UModel space: Axisymmetric
            string key = "Model space:";
            int index;
            string modelSpace;
            for (int i = 0; i < lines.Length; i++)
            {
                index = lines[i].IndexOf(key, StringComparison.OrdinalIgnoreCase);
                if (index < 0) continue;
                //
                modelSpace = lines[i].Substring(index + key.Length).Split(',')[0].Trim();
                return modelSpace.Length > 0 ? modelSpace : null;
            }
            return null;
        }
        static private UnitSystem GetUnitSystem(string[] lines)
        {
            string[] tmp;
            UnitSystemType unitSystemType = UnitSystemType.Undefined;
            //
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].ToUpper().Contains("UNIT SYSTEM"))
                {
                    tmp = lines[i].Split(new string[] { "Unit system:" }, StringSplitOptions.RemoveEmptyEntries);
                    if (tmp.Length == 2) Enum.TryParse(tmp[1], out unitSystemType);
                }
            }
            //
            return new UnitSystem(unitSystemType);
        }
        static private void GetMaterialIdsAndNames(string[] lines, out Dictionary<int, string> materialIdMaterialName,
                                                   out HashSet<int> gapMaterialIds, out HashSet<int> springMaterialIds,
                                                   out HashSet<int> massMaterialIds)
        {
            //    1UMAT    1S235
            //    1UMAT    2SPRING
            //    1UMAT    3GAP
            int matCount = 1;
            int idTextLen = 5;
            int materialId;
            string materialName;
            string[] tmp;
            materialIdMaterialName = new Dictionary<int, string>();
            gapMaterialIds = new HashSet<int>();
            springMaterialIds = new HashSet<int>();
            massMaterialIds = new HashSet<int>();
            //
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].ToUpper().Contains("1UMAT"))
                {
                    tmp = lines[i].Split(new string[] { "1UMAT" }, StringSplitOptions.RemoveEmptyEntries);
                    if (tmp.Length == 2)
                    {
                        if (matCount == 100000) idTextLen = 6;
                        else if (matCount == 1000000) idTextLen = 7;
                        else if (matCount == 10000000) idTextLen = 8;
                        //
                        materialId = int.Parse(tmp[1].Substring(0, idTextLen));
                        materialName = _materialName + tmp[1].Substring(idTextLen, tmp[1].Length - idTextLen).Trim();
                        //
                        if (materialName == _gapMaterialName) gapMaterialIds.Add(materialId);
                        else if (materialName == _springMaterialName) springMaterialIds.Add(materialId);
                        else if (materialName == _massMaterialName) massMaterialIds.Add(materialId);
                        else materialIdMaterialName.Add(materialId, materialName);
                    }
                    matCount++;
                }
            }
        }
        static private List<FrdDataSet> GetDataSets(string fileName)
        {
            // The blocks written by *NODE OUTPUT, *ELEMENT OUTPUT and *CONTACT OUTPUT keep their header lines but store
            // the records in binary without line breaks or the closing " -3" line; a file may mix both kinds of blocks
            if (!Tools.WaitForFileToUnlock(fileName, 5000)) return null;
            //
            string line;
            int binaryFormat;
            List<string> dataSet = new List<string>();
            List<FrdDataSet> dataSets = new List<FrdDataSet>();
            //
            using (FileStream fileStream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                FrdStreamReader reader = new FrdStreamReader(fileStream);
                while ((line = reader.ReadLine()) != null)
                {
                    if (line == " -3")
                    {
                        if (dataSet.Count > 0) dataSets.Add(new FrdDataSet(dataSet.ToArray()));
                        dataSet = new List<string>();
                    }
                    // Fast check for lines starting with: "    2C" or "    3C"
                    else if (line.Length > 5 &&
                             line[5] == 'C' &&
                             (line[4] == '2' || line[4] == '3') &&
                             line[3] == ' ' && line[2] == ' ' && line[1] == ' ' && line[0] == ' ')
                    {
                        if (dataSet.Count > 0) dataSets.Add(new FrdDataSet(dataSet.ToArray()));
                        dataSet = new List<string>() { line };
                        //
                        binaryFormat = GetNodesOrElementsBinaryFormat(line);
                        if (binaryFormat > 0)
                        {
                            byte[] data;
                            if (line[4] == '2') data = ReadBinaryNodes(reader, line, binaryFormat);
                            else data = ReadBinaryElements(reader, line);
                            // As an ASCII block without its closing line, a block the solver is still writing is skipped
                            if (data == null) break;
                            dataSets.Add(new FrdDataSet(dataSet.ToArray(), binaryFormat, data));
                            dataSet = new List<string>();
                        }
                    }
                    // Fast check for lines starting with: "  100C"
                    else if (line.Length > 74 && line[5] == 'C' && line[4] == '0' && line[3] == '0' && line[2] == '1' &&
                             (binaryFormat = GetResultsBinaryFormat(line)) > 0)
                    {
                        dataSet.Add(line);
                        byte[] data = ReadBinaryResults(reader, line, binaryFormat, dataSet);
                        if (data == null) break;
                        dataSets.Add(new FrdDataSet(dataSet.ToArray(), binaryFormat, data));
                        dataSet = new List<string>();
                    }
                    else
                        dataSet.Add(line);
                }
            }
            //
            return dataSets;
        }
        static private int GetNodesOrElementsBinaryFormat(string line)
        {
            //    2C                            36                                     1
            //    2C                            36                                     3
            int format;
            if (line.Length > 36 && int.TryParse(line.Substring(36), out format) && (format == 2 || format == 3))
                return format;
            return 0;
        }
        static private int GetResultsBinaryFormat(string line)
        {
            //  100CL  101 149855.6204         111                     2    1MODAL      1
            //  100CL  101 149855.6204         111                     2    1MODAL      2
            int format;
            if (int.TryParse(line.Substring(73, 2), out format) && (format == 2 || format == 3)) return format;
            return 0;
        }
        static private int GetBinaryValueSize(int binaryFormat)
        {
            return binaryFormat == 3 ? sizeof(double) : sizeof(float);
        }
        static private byte[] ReadBinaryNodes(FrdStreamReader reader, string headerLine, int binaryFormat)
        {
            int numOfNodes = int.Parse(headerLine.Substring(6, 30));
            return reader.ReadBytes(numOfNodes * (sizeof(int) + 3 * GetBinaryValueSize(binaryFormat)));
        }
        static private byte[] ReadBinaryElements(FrdStreamReader reader, string headerLine)
        {
            // Element id, type, group and material id followed by the element node ids
            int numOfElements = int.Parse(headerLine.Substring(6, 30));
            int headerSize = 4 * sizeof(int);
            int recordSize;
            int numOfNodes;
            byte[] record = new byte[headerSize + 20 * sizeof(int)];
            using (MemoryStream data = new MemoryStream(numOfElements * (headerSize + 10 * sizeof(int))))
            {
                for (int i = 0; i < numOfElements; i++)
                {
                    if (reader.ReadBytes(record, 0, headerSize) < headerSize) return null;
                    numOfNodes = GetNumberOfElementNodes((FrdFeDescriptorId)BitConverter.ToInt32(record, sizeof(int)));
                    recordSize = headerSize + numOfNodes * sizeof(int);
                    if (reader.ReadBytes(record, headerSize, recordSize - headerSize) < recordSize - headerSize) return null;
                    data.Write(record, 0, recordSize);
                }
                return data.ToArray();
            }
        }
        static private byte[] ReadBinaryResults(FrdStreamReader reader, string headerLine, int binaryFormat,
                                                List<string> dataSet)
        {
            // -4  DISP        4    1
            // -5  D1          1    2    1    0
            // -5  ALL         1    2    0    0    1ALL
            int numOfComponents;
            string line = reader.ReadLine();
            if (line == null || line.Length < 18 || !int.TryParse(line.Substring(13, 5), out numOfComponents)) return null;
            dataSet.Add(line);
            //
            int numOfStoredComponents = 0;
            for (int i = 0; i < numOfComponents; i++)
            {
                line = reader.ReadLine();
                if (line == null) return null;
                dataSet.Add(line);
                if (IsResultsComponentStored(line)) numOfStoredComponents++;
            }
            //
            int numOfValues = int.Parse(headerLine.Substring(24, 12));
            return reader.ReadBytes(numOfValues * (sizeof(int) + numOfStoredComponents * GetBinaryValueSize(binaryFormat)));
        }
        static private bool IsResultsComponentStored(string componentLine)
        {
            // A component with a nonzero existence flag, as ALL, is computed by the reader and not stored
            int exists;
            if (componentLine.Length <= 34) return true;
            return !(int.TryParse(componentLine.Substring(33, Math.Min(5, componentLine.Length - 33)), out exists) &&
                     exists != 0);
        }
        static private int GetNumberOfElementNodes(FrdFeDescriptorId feDescriptorId)
        {
            switch (feDescriptorId)
            {
                case FrdFeDescriptorId.SolidLinearHexahedron: return 8;
                case FrdFeDescriptorId.SolidLinearWedge: return 6;
                case FrdFeDescriptorId.SolidLinearTetrahedron: return 4;
                case FrdFeDescriptorId.SolidParabolicHexahedron: return 20;
                case FrdFeDescriptorId.SolidParabolicWedge: return 15;
                case FrdFeDescriptorId.SolidParabolicTetrahedron: return 10;
                case FrdFeDescriptorId.ShellLinearTriangle: return 3;
                case FrdFeDescriptorId.ShellParabolicTriangle: return 6;
                case FrdFeDescriptorId.ShellLinearQuadrilateral: return 4;
                case FrdFeDescriptorId.ShellParabolicQuadrilateral: return 8;
                case FrdFeDescriptorId.BeamLinear: return 2;
                default: throw new Exception("The element type " + feDescriptorId.ToString() + " is not supported.");
            }
        }
        static private Dictionary<int, FeNode> GetNodes(string[] lines, bool constantWidth, out Dictionary<int, int> nodeIdsLookUp)
        {
            Dictionary<int, FeNode> nodes = new Dictionary<int, FeNode>();
            nodeIdsLookUp = new Dictionary<int, int>();
            int id;
            FeNode node;
            int width;
            string[] splitter = new string[] { " " };

            int start;

            if (constantWidth)
            {
                width = 12;
                // line 0 is the line with the SetID, number of nodes ...
                for (int i = 1; i < lines.Length; i++)
                {
                    start = 3;
                    id = int.Parse(lines[i].Substring(start, 10));
                    start += 10;
                    node = new FeNode();
                    node.Id = id;
                    node.X = double.Parse(lines[i].Substring(start, width));
                    start += width;
                    node.Y = double.Parse(lines[i].Substring(start, width));
                    start += width;
                    node.Z = double.Parse(lines[i].Substring(start, width));

                    nodes.Add(id, node);
                    nodeIdsLookUp.Add(id, i - 1);
                }
            }
            else
            {
                // line 0 is the line with the SetID, number of nodes ...
                for (int i = 1; i < lines.Length; i++)
                {
                    start = 3;
                    id = int.Parse(lines[i].Substring(start, 10));
                    start += 10;
                    node = new FeNode();
                    node.Id = id;

                    if (lines[i][start] == '-') width = 13;
                    else width = 12;
                    node.X = double.Parse(lines[i].Substring(start, width));
                    start += width;

                    if (lines[i][start] == '-') width = 13;
                    else width = 12;
                    node.Y = double.Parse(lines[i].Substring(start, width));
                    start += width;

                    if (lines[i][start] == '-') width = 13;
                    else width = 12;
                    node.Z = double.Parse(lines[i].Substring(start, width));

                    nodes.Add(id, node);
                    nodeIdsLookUp.Add(id, i - 1);
                }
            }


            return nodes;
        }
        static private Dictionary<int, FeNode> GetNodesBinary(FrdDataSet dataSet, out Dictionary<int, int> nodeIdsLookUp)
        {
            // Node id followed by the coordinates
            byte[] data = dataSet.BinaryData;
            int valueSize = GetBinaryValueSize(dataSet.BinaryFormat);
            int recordSize = sizeof(int) + 3 * valueSize;
            int numOfNodes = data.Length / recordSize;
            Dictionary<int, FeNode> nodes = new Dictionary<int, FeNode>(numOfNodes);
            nodeIdsLookUp = new Dictionary<int, int>(numOfNodes);
            int id;
            int position;
            FeNode node;
            //
            for (int i = 0; i < numOfNodes; i++)
            {
                position = i * recordSize;
                id = BitConverter.ToInt32(data, position);
                position += sizeof(int);
                node = new FeNode();
                node.Id = id;
                node.X = GetBinaryValue(data, position, valueSize);
                node.Y = GetBinaryValue(data, position + valueSize, valueSize);
                node.Z = GetBinaryValue(data, position + 2 * valueSize, valueSize);
                //
                nodes.Add(id, node);
                nodeIdsLookUp.Add(id, i);
            }
            //
            return nodes;
        }
        static private double GetBinaryValue(byte[] data, int position, int valueSize)
        {
            if (valueSize == sizeof(double)) return BitConverter.ToDouble(data, position);
            else return BitConverter.ToSingle(data, position);
        }
        static private Dictionary<int, FeElement> GetElements(string[] lines, HashSet<int> gapMaterialIds,
                                                              HashSet<int> springMaterialIds,
                                                              HashSet<int> massMaterialIds,
                                                              out Dictionary<int, List<int>> materialIdElementIds)
        {
            //        el.id   type       ?   mat.id
            // -1      1413      3       0        1
            //           n1        n1        n3        n4
            // -2       483       489       481       482
            Dictionary<int, FeElement> elements = new Dictionary<int, FeElement>();
            materialIdElementIds = new Dictionary<int, List<int>>();
            int id;
            FrdFeDescriptorId feDescriptorId;
            int materialID;
            int numOfNodes;
            int[] frdNodeIds;
            string[] record1;
            string[] record2;
            string[] splitter = new string[] { " " };
            // Line 0 is the line with the SetID, number of elements
            for (int i = 1; i < lines.Length; i++)
            {
                record1 = lines[i].Split(splitter, StringSplitOptions.RemoveEmptyEntries);
                id = int.Parse(record1[1]);
                feDescriptorId = (FrdFeDescriptorId)int.Parse(record1[2]);
                if (record1.Length == 5) materialID = int.Parse(record1[4]);    // ResultsForLastIterations has different output
                else materialID = -1;
                // A line holds up to 10 element nodes
                numOfNodes = GetNumberOfElementNodes(feDescriptorId);
                record1 = lines[++i].Split(splitter, StringSplitOptions.RemoveEmptyEntries);
                if (numOfNodes > 10) record2 = lines[++i].Split(splitter, StringSplitOptions.RemoveEmptyEntries);
                else record2 = null;
                //
                if (feDescriptorId == FrdFeDescriptorId.BeamLinear)
                {
                    if (!TryGetBeamNodeIds(record1, out frdNodeIds)) continue;
                }
                else frdNodeIds = GetNodeIds(record1, record2, numOfNodes);
                if (IsReferencePointResultElement(feDescriptorId, frdNodeIds)) continue;
                //
                AddMaterialElementId(id, materialID, gapMaterialIds, springMaterialIds, massMaterialIds, materialIdElementIds);
                AddElement(elements, GetElement(id, feDescriptorId, frdNodeIds));
            }
            //
            return elements;
        }
        static private Dictionary<int, FeElement> GetElementsBinary(FrdDataSet dataSet, HashSet<int> gapMaterialIds,
                                                                    HashSet<int> springMaterialIds,
                                                                    HashSet<int> massMaterialIds,
                                                                    out Dictionary<int, List<int>> materialIdElementIds)
        {
            // Element id, type, group and material id followed by the element node ids
            Dictionary<int, FeElement> elements = new Dictionary<int, FeElement>();
            materialIdElementIds = new Dictionary<int, List<int>>();
            byte[] data = dataSet.BinaryData;
            int id;
            FrdFeDescriptorId feDescriptorId;
            int materialID;
            int[] frdNodeIds;
            int position = 0;
            //
            while (position < data.Length)
            {
                id = BitConverter.ToInt32(data, position);
                feDescriptorId = (FrdFeDescriptorId)BitConverter.ToInt32(data, position + sizeof(int));
                materialID = BitConverter.ToInt32(data, position + 3 * sizeof(int));
                position += 4 * sizeof(int);
                //
                frdNodeIds = new int[GetNumberOfElementNodes(feDescriptorId)];
                Buffer.BlockCopy(data, position, frdNodeIds, 0, frdNodeIds.Length * sizeof(int));
                position += frdNodeIds.Length * sizeof(int);
                if (IsReferencePointResultElement(feDescriptorId, frdNodeIds)) continue;
                //
                AddMaterialElementId(id, materialID, gapMaterialIds, springMaterialIds, massMaterialIds, materialIdElementIds);
                AddElement(elements, GetElement(id, feDescriptorId, frdNodeIds));
            }
            //
            return elements;
        }
        static private bool IsReferencePointResultElement(FrdFeDescriptorId feDescriptorId, int[] frdNodeIds)
        {
            // The input file gives the node of a point mass on a moved reference point a spring to itself, which is no
            // element of the mesh
            return feDescriptorId == FrdFeDescriptorId.BeamLinear && frdNodeIds.Length == 2 && frdNodeIds[0] == frdNodeIds[1];
        }
        static private void AddMaterialElementId(int elementId, int materialID, HashSet<int> gapMaterialIds,
                                                 HashSet<int> springMaterialIds, HashSet<int> massMaterialIds,
                                                 Dictionary<int, List<int>> materialIdElementIds)
        {
            List<int> elementIds;
            if (gapMaterialIds.Count > 0 && gapMaterialIds.Contains(materialID)) materialID = _gapMaterialId;
            else if (springMaterialIds.Count > 0 && springMaterialIds.Contains(materialID)) materialID = _springMaterialId;
            else if (massMaterialIds.Count > 0 && massMaterialIds.Contains(materialID)) materialID = _massMaterialId;
            //
            if (materialIdElementIds.TryGetValue(materialID, out elementIds)) elementIds.Add(elementId);
            else materialIdElementIds.Add(materialID, new List<int> { elementId });
        }
        static private void AddElement(Dictionary<int, FeElement> elements, FeElement element)
        {
            if (element is LinearBeamElement && _bemaNodeIds != null)
            {
                int[] nodeIds = element.NodeIds;
                Array.Sort(nodeIds);
                if (_bemaNodeIds.Contains(nodeIds)) return;
                else _bemaNodeIds.Add(nodeIds);
            }
            elements.Add(element.Id, element);
        }
        static private int[] GetGapElementIds(Dictionary<int, FeElement> elements, HashSet<int> gapMaterialIds,
                                              Dictionary<int, List<int>> materialIdElementIds)
        {
            if (gapMaterialIds == null || gapMaterialIds.Count == 0 || materialIdElementIds == null ||
                !materialIdElementIds.TryGetValue(_gapMaterialId, out List<int> gapElementIds)) return new int[0];
            //
            return gapElementIds.Where(elements.ContainsKey).ToArray();
        }
        static private List<int[]> GetGapElementPatches(Dictionary<int, FeNode> nodes, Dictionary<int, FeElement> elements,
                                                        int[] gapElementIds)
        {
            List<int[]> patches = new List<int[]>();
            if (gapElementIds.Length == 0) return patches;
            // The second node of a gap element lies at its surface node and the first one too when there is no offset
            HashSet<int> gapElementIdsHash = new HashSet<int>(gapElementIds);
            HashSet<int> gapNodeIds = new HashSet<int>();
            Dictionary<(double, double, double), int> coorSurfaceNodeId = new Dictionary<(double, double, double), int>();
            foreach (var elementId in gapElementIds)
            {
                foreach (var nodeId in elements[elementId].NodeIds)
                {
                    gapNodeIds.Add(nodeId);
                    coorSurfaceNodeId[GetCoorKey(nodes[nodeId])] = -1;
                }
            }
            (double, double, double) coorKey;
            foreach (var entry in nodes)
            {
                if (gapNodeIds.Contains(entry.Key)) continue;
                coorKey = GetCoorKey(entry.Value);
                if (coorSurfaceNodeId.TryGetValue(coorKey, out int surfaceNodeId) && surfaceNodeId == -1)
                    coorSurfaceNodeId[coorKey] = entry.Key;
            }
            //
            int[] gapSurfaceNodeIds = new int[gapElementIds.Length];
            Dictionary<int, int> surfaceNodeIdParent = new Dictionary<int, int>();
            for (int i = 0; i < gapElementIds.Length; i++)
            {
                int[] nodeIds = elements[gapElementIds[i]].NodeIds;
                gapSurfaceNodeIds[i] = coorSurfaceNodeId[GetCoorKey(nodes[nodeIds[nodeIds.Length - 1]])];
                if (gapSurfaceNodeIds[i] == -1) gapSurfaceNodeIds[i] = coorSurfaceNodeId[GetCoorKey(nodes[nodeIds[0]])];
                if (gapSurfaceNodeIds[i] != -1) surfaceNodeIdParent[gapSurfaceNodeIds[i]] = gapSurfaceNodeIds[i];
            }
            // Supported faces that no other element shares connect their surface nodes into a patch
            CompareIntArray comparer = new CompareIntArray();
            Dictionary<int[], int> supportedFaceCount = new Dictionary<int[], int>(comparer);
            List<int[]> elementFaces = new List<int[]>();
            int numOfSupportedNodes;
            foreach (var entry in elements)
            {
                if (gapElementIdsHash.Contains(entry.Key)) continue;
                //
                numOfSupportedNodes = 0;
                foreach (var nodeId in entry.Value.NodeIds)
                {
                    if (surfaceNodeIdParent.ContainsKey(nodeId)) numOfSupportedNodes++;
                }
                if (numOfSupportedNodes < 2) continue;
                //
                elementFaces.Clear();
                foreach (var cell in entry.Value.GetAllVtkCells())
                {
                    if (!cell.All(surfaceNodeIdParent.ContainsKey)) continue;
                    int[] face = (int[])cell.Clone();
                    Array.Sort(face);
                    if (!elementFaces.Any(elementFace => comparer.Equals(elementFace, face))) elementFaces.Add(face);
                }
                foreach (var face in elementFaces)
                {
                    supportedFaceCount.TryGetValue(face, out int count);
                    supportedFaceCount[face] = count + 1;
                }
            }
            foreach (var entry in supportedFaceCount)
            {
                if (entry.Value != 1) continue;
                for (int i = 1; i < entry.Key.Length; i++) JoinRoots(surfaceNodeIdParent, entry.Key[0], entry.Key[i]);
            }
            // Patches in the order of their first gap element - gap elements without a surface node form the last one
            Dictionary<int, List<int>> rootPatch = new Dictionary<int, List<int>>();
            List<List<int>> patchElementIds = new List<List<int>>();
            List<int> unmatchedElementIds = new List<int>();
            List<int> elementIds;
            int root;
            for (int i = 0; i < gapElementIds.Length; i++)
            {
                if (gapSurfaceNodeIds[i] == -1)
                {
                    unmatchedElementIds.Add(gapElementIds[i]);
                    continue;
                }
                root = GetRoot(surfaceNodeIdParent, gapSurfaceNodeIds[i]);
                if (!rootPatch.TryGetValue(root, out elementIds))
                {
                    elementIds = new List<int>();
                    rootPatch.Add(root, elementIds);
                    patchElementIds.Add(elementIds);
                }
                elementIds.Add(gapElementIds[i]);
            }
            if (unmatchedElementIds.Count > 0) patchElementIds.Add(unmatchedElementIds);
            //
            if (patchElementIds.Count > _maxNumberOfGapElementPatches) patches.Add(gapElementIds);
            else foreach (var patch in patchElementIds) patches.Add(patch.ToArray());
            return patches;
        }
        static private (double, double, double) GetCoorKey(FeNode node)
        {
            return (node.X, node.Y, node.Z);
        }
        static private int GetRoot(Dictionary<int, int> parent, int nodeId)
        {
            int root = nodeId;
            while (parent[root] != root) root = parent[root];
            //
            int next;
            while (parent[nodeId] != root)
            {
                next = parent[nodeId];
                parent[nodeId] = root;
                nodeId = next;
            }
            return root;
        }
        static private void JoinRoots(Dictionary<int, int> parent, int nodeId1, int nodeId2)
        {
            int root1 = GetRoot(parent, nodeId1);
            int root2 = GetRoot(parent, nodeId2);
            if (root1 != root2) parent[Math.Max(root1, root2)] = Math.Min(root1, root2);
        }
        static private int GetGapElementsPartId(int patchIndex, int numOfPatches)
        {
            return _lastGapElementsPartId - numOfPatches + 1 + patchIndex;
        }
        static private void RenameGapElementsParts(FeMesh mesh, int numOfPatches)
        {
            int firstGapElementsPartId = GetGapElementsPartId(0, numOfPatches);
            List<BasePart> gapElementsParts = new List<BasePart>();
            int maxOtherPartId = 0;
            foreach (var entry in mesh.Parts)
            {
                if (entry.Value.PartId >= firstGapElementsPartId && entry.Value.PartId <= _lastGapElementsPartId)
                    gapElementsParts.Add(entry.Value);
                else if (entry.Value.PartId > maxOtherPartId) maxOtherPartId = entry.Value.PartId;
            }
            gapElementsParts.Sort((part1, part2) => part1.PartId.CompareTo(part2.PartId));
            //
            string oldPartName;
            for (int i = 0; i < gapElementsParts.Count; i++)
            {
                oldPartName = gapElementsParts[i].Name;
                mesh.ChangePartId(oldPartName, maxOtherPartId + 1 + i);
                gapElementsParts[i].Name = gapElementsParts.Count == 1 ? _gapElementsPartName :
                                                                          _gapElementsPartName + "-" + (i + 1);
                mesh.Parts.Replace(oldPartName, gapElementsParts[i].Name, gapElementsParts[i]);
            }
        }
        static private void RemoveErrorElements(Dictionary<int, FeNode> nodes, ref Dictionary<int, FeElement> elements)
        {
            List<int> elementsIdsToRemove = new List<int>();
            foreach (var entry in elements)
            {
                foreach (var nodeId in entry.Value.NodeIds)
                {
                    if (!nodes.ContainsKey(nodeId))
                    {
                        elementsIdsToRemove.Add(entry.Key);
                        break;
                    }
                }
            }
            foreach (var elementId in elementsIdsToRemove) elements.Remove(elementId);
        }
        static private void GetField(FrdDataSet dataSet, bool constantWidth, FieldData prevFieldData,
                                     Dictionary<int, int> nodeIdsLookUp, out FieldData fieldData, out Field field)
        {
            int lineNum = 0;
            int numOfVal;
            List<string> components;
            float[][] values;
            //
            GetFieldHeaderData(dataSet.Lines, ref lineNum, prevFieldData, out fieldData, out numOfVal);
            if (dataSet.IsBinary)
                values = GetFieldValuesDataBinary(dataSet, lineNum, numOfVal, nodeIdsLookUp, out components);
            else
                values = GetFieldValuesData(dataSet.Lines, ref lineNum, constantWidth, numOfVal, nodeIdsLookUp, out components);
            //
            field = new Field(fieldData.Name);
            for (int i = 0; i < components.Count; i++)
            {
                field.AddComponent(components[i], values[i]);
            }
        }

        static private void GetFieldHeaderData(string[] lines, ref int lineNum, FieldData prevFieldData,
                                               out FieldData fieldData, out int numOfVal)
        {
            {

                // STATIC STEP

                // 1. Record:
                // Format:(1X,' 100','C',6A1,E12.5,I12,20A1,I2,I5,10A1,I2)
                // Values: KEY,CODE,SETNAME,VALUE,NUMNOD,TEXT,ICTYPE,NUMSTP,ANALYS,
                //         FORMAT
                // Where: KEY    = 100
                //        CODE   = C
                //        SETNAME= Name (not used)
                //        VALUE  = Could be frequency, time or any numerical value
                //        NUMNOD = Number of nodes in this nodal results block
                //        TEXT   = Any text
                //        ICTYPE = Analysis type
                //                 0  static
                //                 1  time step
                //                 2  frequency
                //                 3  load step
                //                 4  user named
                //        NUMSTP = Step number
                //        ANALYS = Type of analysis (description)
                //        FORMAT = Format indicator
                //                 0  short format
                //                 1  long format 
                //                 2  binary format 


                //                              field#  stepIncrement#       step#            - COMMENTS
                //    1PSTEP                        25               1           2           
                //                    time numOfvalues              methodId increment#       - COMMENTS
                //  100CL  107 2.000000000         613                     0          7     1

                //    1PSTEP                        25           1           2               
                //  100CL  107 2.000000000         613                     0    7           1
                // -4  DISP        4    1                                                    
                // -5  D1          1    2    1    0                                          
                // -5  D2          1    2    2    0                                          
                // -5  D3          1    2    3    0                                          
                // -5  ALL         1    2    0    0    1ALL                                  
                // -1         1-9.27159E-04 1.48271E-04-1.46752E-04                          

                // FREQUENCY STEP

                //    1PSTEP                         5           1           2               
                //    1PGM                1.000000E+00                                       
                //    1PGK                7.155923E+05                                       
                //    1PHID                         -1                                       
                //    1PSUBC                         0                                       
                //    1PMODE                         1                            - frequency
                //  100CL  102 1.34633E+02        1329                     2    2MODAL      1
                // -4  DISP        4    1                                                    
                // -5  D1          1    2    1    0                                          
                // -5  D2          1    2    2    0                                          
                // -5  D3          1    2    3    0                                          
                // -5  ALL         1    2    0    0    1ALL                                  

                // BUCKLING STEP

                //                              field#  stepIncrement#       step#            - COMMENTS
                //    1PSTEP                         4           1           1               
                //  100CL  104  93.9434614        1329                     4    4           1
                //  -4  DISP        4    1                                                   
                //  -5  D1          1    2    1    0                                         
                //  -5  D2          1    2    2    0                                         
                //  -5  D3          1    2    3    0                                         
                //  -5  ALL         1    2    0    0    1ALL                                 

                // STEADY STATE DYNAMICS STEP

                //    1PSTEP                         3           0           2               
                //  100CL  103 0.00000E+00          21                     1    3           1
                // -4  DISP        4    1                                                    
                // -5  D1          1    2    1    0                                          
                // -5  D2          1    2    2    0                                          
                // -5  D3          1    2    3    0                                          
                // -5  ALL         1    2    0    0    1ALL                                  

                // LAST ITERATIONS

                //    1PSTEP              STP 2INC  12                                       
                //                                                     iteration#             - COMMENTS
                //  100CL  1051.0000000000        2251                     3    5           1
                // -4  DISP        4    1                                                    
                // -5  D1          1    2    1    0                                          
                // -5  D2          1    2    2    0                                          
                // -5  D3          1    2    3    0                                          
                // -5  ALL         1    2    0    0    1ALL                                  

                // FREQUENCY SENSITIVITY

                //    1PSTEP                         3           1           2               
                //  100CL  115 0.00000E+00        1393                     3   15           1
                // -4  SENFREQ     2    1                                                    
                // -5  DFDN        1    1    1    0                                          
                // -5  DFDNFIL     1    1    2    0                                          

                // COMPLEX FREQUENCY

                //    1PSTEP                         7           0           2
                //    1PGM                1.000000E+00
                //    1PGK                3.000308E+08
                //    1PHID                         -1
                //    1PSUBC                         0
                //    1PMODE                         1
                //  100CL  107 2756.785988         162                     3    7           1
                // -4  DISP        4    1

            }
            //
            string line;
            string[] record;
            string[] splitter = new string[] { " " };
            //
            string name;
            int globalIncrementId = -1;
            int modeNumber = -1;
            int nodalDiameter = -1;
            StepTypeEnum type = StepTypeEnum.Static;
            float time;
            int stepId;
            int stepIncrementId = -1;
            int methodId;
            //
            record = lines[lineNum++].Split(splitter, StringSplitOptions.RemoveEmptyEntries);       // 1PSTEP
            // Last iterations
            if (record[2].Contains("INC"))
            {
                type = StepTypeEnum.LastIterations;
                stepId = int.Parse(record[record.Length - 1]);
            }
            else
            {
                stepIncrementId = int.Parse(record[2]);
                stepId = int.Parse(record[3]);
            }
            // Find 100C line - user field data
            while (!lines[lineNum].TrimStart().StartsWith("100C", StringComparison.Ordinal))
            {
                record = lines[lineNum].Split(splitter, StringSplitOptions.RemoveEmptyEntries);
                if (record.Length > 1)
                {
                    if (record[0] == "1PHID" && int.TryParse(record[1], out int parsedNodalDiameter))
                        nodalDiameter = parsedNodalDiameter;
                    else if (record[0] == "1PMODE" && int.TryParse(record[1], out int parsedModeNumber))
                        modeNumber = parsedModeNumber;
                }
                lineNum++;
            }
            //
            line = lines[lineNum++];
            int position = line.IndexOf("CL") + 2;                                                  // +2 for CL
            line = line.Insert(position + 5, " ");                                                  // +5 for block id
            line = line.Insert(position, " ");
            //
            record = line.Split(splitter, StringSplitOptions.RemoveEmptyEntries);                   // 100CL
            globalIncrementId = int.Parse(record[1]) - 100;
            time = float.Parse(record[2]);
            numOfVal = int.Parse(record[3]);
            methodId = int.Parse(record[4]);
            // Steady state dynamics
            if (methodId == 1 && stepIncrementId == 0)
                type = StepTypeEnum.SteadyStateDynamics;
            // Complex frequency and sensitivity
            if (type == StepTypeEnum.Static && methodId == 3)   // method 3 is also used for last iterations type
            {
                // A complex frequency block is a mode shape and carries its mode number, a sensitivity block does not
                if (modeNumber >= 0) type = StepTypeEnum.ComplexFrequency;
                // A frequency step without field outputs leaves no field before the sensitivity ones
                else if (prevFieldData == null || prevFieldData.StepType == StepTypeEnum.Frequency ||
                         prevFieldData.StepType == StepTypeEnum.FrequencySensitivity)
                    type = StepTypeEnum.FrequencySensitivity;
            }
            //
            if (methodId == 4) type = StepTypeEnum.Buckling;                                            // buckling switch
            //
            if (type == StepTypeEnum.Buckling)
                GetStepAndStepIncrementIds(type, 1, globalIncrementId, prevFieldData, out stepId, out stepIncrementId);
            else if (type == StepTypeEnum.SteadyStateDynamics)
                GetStepAndStepIncrementIds(type, 1, globalIncrementId, prevFieldData, out stepId, out stepIncrementId);
            else if (type == StepTypeEnum.FrequencySensitivity)
                GetStepAndStepIncrementIds(type, 0, globalIncrementId, prevFieldData, out stepId, out stepIncrementId);
            else if (type == StepTypeEnum.ComplexFrequency)
                stepIncrementId = GetModeIncrementId(type, modeNumber, stepId, globalIncrementId, prevFieldData);
            // Check for modal analysis
            else if (record.Length > 5 && record[5].Contains("MODAL"))
            {
                type = StepTypeEnum.Frequency;
                if (modeNumber < 0)
                {
                    record = lines[lineNum - 2].Split(splitter, StringSplitOptions.RemoveEmptyEntries); // 1PMODE
                    modeNumber = int.Parse(record[1]);
                }
                stepIncrementId = GetModeIncrementId(type, modeNumber, stepId, globalIncrementId, prevFieldData);
            }
            else if (type == StepTypeEnum.LastIterations)
            {
                stepIncrementId = int.Parse(record[5]);
            }
            //
            record = lines[lineNum++].Split(splitter, StringSplitOptions.RemoveEmptyEntries);       // -4  DISP
            name = record[1];
            //
            fieldData = new FieldData(name);
            fieldData.GlobalIncrementId = globalIncrementId;
            fieldData.ModeNumber = modeNumber;
            fieldData.NodalDiameter = nodalDiameter;
            fieldData.StepType = type;
            fieldData.Time = time;
            fieldData.MethodId = methodId;
            fieldData.StepId = stepId;
            fieldData.StepIncrementId = stepIncrementId;
        }
        static private void GetStepAndStepIncrementIds(StepTypeEnum type, int startIncrementId, int globalIncrementId,
                                                       FieldData prevFieldData, out int stepId, out int stepIncrementId)
        {
            if (prevFieldData == null) // this is the first step
            {
                stepId = 1;
                stepIncrementId = startIncrementId;
            }
            else if (prevFieldData.StepType != type)   // this is the first increment in the new type step
            {
                stepId = prevFieldData.StepId + 1;
                stepIncrementId = startIncrementId;
            }
            else if (globalIncrementId != prevFieldData.GlobalIncrementId)    // this is the new increment in the new type step
            {
                stepId = prevFieldData.StepId;
                stepIncrementId = prevFieldData.StepIncrementId + 1;
            }
            else // this is the same increment
            {
                stepId = prevFieldData.StepId;
                stepIncrementId = prevFieldData.StepIncrementId;
            }
        }
        static private int GetModeIncrementId(StepTypeEnum type, int modeNumber, int stepId, int globalIncrementId,
                                              FieldData prevFieldData)
        {
            // For cyclic frequency analyses PMODE restarts for every PHID. Use the
            // globally increasing FRD increment to continue the numbering across
            // PHIDs, while retaining PMODE for the first mode of each frequency step.
            if (prevFieldData != null && prevFieldData.StepType == type && prevFieldData.StepId == stepId)
                return prevFieldData.StepIncrementId + globalIncrementId - prevFieldData.GlobalIncrementId;
            else return modeNumber;
        }
        static private float[][] GetFieldValuesData(string[] lines, ref int lineNum, bool constantWidth, int numOfVal,
                                                    Dictionary<int, int> nodeIdsLookUp, out List<string> components)
        {
            string[] record;
            string[] splitter = new string[] { " " };
            // -4  DISP        4    1
            // -5  D1          1    2    1    0                                          
            // -5  D2          1    2    2    0                                          
            // -5  D3          1    2    3    0                                          
            // -5  ALL         1    2    0    0    1ALL                                  
            string componentName;
            string componentRename;
            components = new List<string>();
            while (lineNum < lines.Length)
            {
                record = lines[lineNum].Split(splitter, StringSplitOptions.RemoveEmptyEntries);
                //
                if (record[0] == "-5") 
                {
                    componentName = record[1];
                    if (componentNameMap.TryGetValue(componentName, out componentRename)) componentName = componentRename;
                    components.Add(componentName);
                } 
                else break;
                //
                lineNum++;
            }
            // Check if the line number equals the number of lines
            if (lines.Length - lineNum < numOfVal) numOfVal = lines.Length - lineNum;
            //
            float[][] values = new float[components.Count][];
            for (int i = 0; i < values.Length; i++) values[i] = new float[nodeIdsLookUp.Count];
            //
            bool directIds = nodeIdsLookUp.Count == numOfVal;
            int width;
            int lineNumInt = lineNum;
            int componentsCount = components.Count;
            //
            if (constantWidth)
            {
                // -1         1-2.70834E-01-1.05325E-01-1.05325E-01 6.25207E-02 1.80015E-08-1.33740E-02
                // -1         2-2.80622E-01-9.91633E-02-7.35318E-02-5.78751E-02-1.60376E-03-2.20396E-03
                // -1         3 2.28310E-01 8.87877E-02 8.87877E-02 4.85675E-02-3.63429E-08-2.93555E-03
                // -1         4 2.24848E-01 8.74410E-02 8.74410E-02-4.91735E-02 3.93390E-08-6.85921E-03
                //
                // -1         1 1.00000E+00 1.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -1         2 1.00000E+00 1.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00
                // -2           0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00 0.00000E+00

                // Are there multiple data lines for one node
                int numDataLines = 0;
                if (numOfVal < lines.Length - lineNumInt)
                {
                    for (int i = lineNumInt; i < lines.Length; i++)
                    {
                        if (numDataLines == 0 && lines[i].Trim().StartsWith("-1", StringComparison.Ordinal)) numDataLines = 1;
                        else if (numDataLines >= 1 && lines[i].Trim().StartsWith("-2", StringComparison.Ordinal)) numDataLines++;
                        else if (numDataLines >= 1 && lines[i].Trim().StartsWith("-1", StringComparison.Ordinal)) break;
                    }
                }
                else numDataLines = 1;
                //
                width = 12;
                //
                //for (int i = 0; i < numOfVal; i++)
                Parallel.For(0, numOfVal, i =>  
                {
                    int lineId;
                    int nodeId;
                    int nodeValueId;
                    int start;
                    string line;
                    string substring;
                    float value;
                    //
                    lineId = lineNumInt + i * numDataLines;
                    line = lines[lineId];
                    // Node id
                    if (directIds) nodeValueId = i;
                    else
                    {
                        start = 3;
                        nodeId = int.Parse(line.Substring(start, 10));
                        if (!nodeIdsLookUp.TryGetValue(nodeId, out nodeValueId)) nodeValueId = -1;
                    }
                    // Values
                    start = 13;
                    for (int j = 0; j < componentsCount; j++)
                    {
                        // Is line to short - do results continue in the next line?
                        if (start + width > line.Length)
                        {
                            if (lines.Length > lineId + 1 && lines[lineId + 1].Trim().StartsWith("-2", StringComparison.Ordinal))
                            {
                                i++;
                                lineId++;
                                line = lines[lineId];
                                start = 13;
                            }
                            // No continuation found
                            else continue;
                        }
                        //
                        if (nodeValueId != -1)
                        {
                            substring = line.Substring(start, width);
                            if (!float.TryParse(substring, out value)) value = float.NaN;
                            // Try/catch version is a little faster
                            //try { value = float.Parse(substring); }
                            //catch { value = float.NaN; }
                            //
                            values[j][nodeValueId] = value;
                        }
                        start += width;
                    }
                }
                );
            }
            else
            {
                // -1         12.55297E-0036.74788E-003-2.86735E-001
                // -1         29.68149E-0045.40225E-003-2.82345E-001
                // -1         32.35261E-0031.24270E-002-2.97771E-001
                // -1         4-9.84216E-0035.62909E-003-2.73047E-001
                // -1         53.91981E-0031.22846E-002-2.98849E-001
                // -1         6-1.16413E-0027.22403E-003-2.74940E-001
                int lineId;
                int nodeId;
                int nodeValueId;
                int start;
                string line;
                //
                for (int i = 0; i < numOfVal; i++)
                {
                    lineId = i + lineNum;
                    line = lines[lineId];
                    // Node id
                    if (directIds) nodeValueId = i;
                    else
                    {
                        start = 3;
                        nodeId = int.Parse(line.Substring(start, 10));
                        if (!nodeIdsLookUp.TryGetValue(nodeId, out nodeValueId)) nodeValueId = -1;
                    }
                    // Values
                    start = 13;
                    for (int j = 0; j < components.Count; j++)
                    {
                        if (start >= line.Length) continue;
                        //
                        if (line[start] == '-') width = 13;
                        else width = 12;
                        //
                        if (start + width > line.Length) continue;
                        //
                        if (nodeValueId != -1) values[j][nodeValueId] = float.Parse(line.Substring(start, width));
                        start += width;
                    }
                }
            }
            return values;
        }
        static private float[][] GetFieldValuesDataBinary(FrdDataSet dataSet, int lineNum, int numOfVal,
                                                          Dictionary<int, int> nodeIdsLookUp, out List<string> components)
        {
            // -4  DISP        4    1
            // -5  D1          1    2    1    0
            // -5  ALL         1    2    0    0    1ALL
            // Each record is the node id followed by the values of the stored components
            string[] lines = dataSet.Lines;
            string componentName;
            string componentRename;
            List<int> storedComponentIds = new List<int>();
            components = new List<string>();
            for (int i = lineNum; i < lines.Length; i++)
            {
                componentName = lines[i].Substring(5, Math.Min(8, lines[i].Length - 5)).Trim();
                if (componentNameMap.TryGetValue(componentName, out componentRename)) componentName = componentRename;
                if (IsResultsComponentStored(lines[i])) storedComponentIds.Add(components.Count);
                components.Add(componentName);
            }
            //
            float[][] values = new float[components.Count][];
            for (int i = 0; i < values.Length; i++) values[i] = new float[nodeIdsLookUp.Count];
            //
            byte[] data = dataSet.BinaryData;
            int valueSize = GetBinaryValueSize(dataSet.BinaryFormat);
            int recordSize = sizeof(int) + storedComponentIds.Count * valueSize;
            //
            bool directIds = nodeIdsLookUp.Count == numOfVal;
            int nodeValueId;
            int position;
            for (int i = 0; i < numOfVal; i++)
            {
                position = i * recordSize;
                if (directIds) nodeValueId = i;
                else if (!nodeIdsLookUp.TryGetValue(BitConverter.ToInt32(data, position), out nodeValueId)) continue;
                position += sizeof(int);
                //
                for (int j = 0; j < storedComponentIds.Count; j++)
                {
                    values[storedComponentIds[j]][nodeValueId] = (float)GetBinaryValue(data, position, valueSize);
                    position += valueSize;
                }
            }
            return values;
        }


        static private bool TryGetBeamNodeIds(string[] record, out int[] nodeIds)
        {
            nodeIds = new int[2];
            if (record.Length < 3) return false;
            for (int i = 0; i < nodeIds.Length; i++)
            {
                if (!int.TryParse(record[i + 1], out nodeIds[i])) return false;
            }
            return true;
        }
        static private int[] GetNodeIds(string[] record1, string[] record2, int numOfNodes)
        {
            int[] nodeIds = new int[numOfNodes];
            int numOfNodes1 = Math.Min(numOfNodes, 10);
            for (int i = 0; i < numOfNodes1; i++) nodeIds[i] = int.Parse(record1[i + 1]);
            for (int i = numOfNodes1; i < numOfNodes; i++) nodeIds[i] = int.Parse(record2[i - numOfNodes1 + 1]);
            return nodeIds;
        }
        static private FeElement GetElement(int id, FrdFeDescriptorId feDescriptorId, int[] frdNodeIds)
        {
            int[] nodes;
            switch (feDescriptorId)
            {
                // LINEAR ELEMENTS
                case FrdFeDescriptorId.BeamLinear: return new LinearBeamElement(id, frdNodeIds);
                case FrdFeDescriptorId.ShellLinearTriangle: return new LinearTriangleElement(id, frdNodeIds);
                case FrdFeDescriptorId.ShellLinearQuadrilateral: return new LinearQuadrilateralElement(id, frdNodeIds);
                case FrdFeDescriptorId.SolidLinearTetrahedron: return new LinearTetraElement(id, frdNodeIds);
                case FrdFeDescriptorId.SolidLinearWedge: return new LinearWedgeElement(id, frdNodeIds);
                case FrdFeDescriptorId.SolidLinearHexahedron: return new LinearHexaElement(id, frdNodeIds);
                // PARABOLIC ELEMENTS
                case FrdFeDescriptorId.ShellParabolicTriangle: return new ParabolicTriangleElement(id, frdNodeIds);
                case FrdFeDescriptorId.ShellParabolicQuadrilateral: return new ParabolicQuadrilateralElement(id, frdNodeIds);
                case FrdFeDescriptorId.SolidParabolicTetrahedron: return new ParabolicTetraElement(id, frdNodeIds);
                case FrdFeDescriptorId.SolidParabolicWedge:
                    nodes = new int[15];
                    // First 9 nodes are OK
                    Array.Copy(frdNodeIds, nodes, 9);
                    // Swap last 3 nodes with forelast 3 nodes
                    nodes[9] = frdNodeIds[12];
                    nodes[10] = frdNodeIds[13];
                    nodes[11] = frdNodeIds[14];
                    nodes[12] = frdNodeIds[9];
                    nodes[13] = frdNodeIds[10];
                    nodes[14] = frdNodeIds[11];
                    return new ParabolicWedgeElement(id, nodes);
                case FrdFeDescriptorId.SolidParabolicHexahedron:
                    nodes = new int[20];
                    // First 12 nodes are OK
                    Array.Copy(frdNodeIds, nodes, 12);
                    // Swap last 4 nodes with forelast 4 nodes
                    nodes[12] = frdNodeIds[16];
                    nodes[13] = frdNodeIds[17];
                    nodes[14] = frdNodeIds[18];
                    nodes[15] = frdNodeIds[19];
                    //
                    nodes[16] = frdNodeIds[12];
                    nodes[17] = frdNodeIds[13];
                    nodes[18] = frdNodeIds[14];
                    nodes[19] = frdNodeIds[15];
                    return new ParabolicHexaElement(id, nodes);
                default:
                    throw new Exception("The element type " + feDescriptorId.ToString() + " is not supported.");
            }
        }

        //                                                                                                          


    }
}
