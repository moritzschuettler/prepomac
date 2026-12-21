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
    [PmxType(2027)]
    public enum FeFaceName
    {
        Empty,
        S1,
        S2,
        S3,
        S4,
        S5,
        S6
    }


    [PmxType(2028)]
    public abstract class FeElement
    {
        // Properties                                                                                                               
        [PmxKey(0)] public int Id;
        [PmxKey(1)] public int PartId;
        [PmxKey(2)] public int[] NodeIds;
        public abstract int Dimension { get; }


        // Constructors                                                                                                             
        public FeElement(int id, int[] nodeIds)
            : this(id, -1, nodeIds)
        {
        }
        public FeElement(int id, int partId, int[] nodeIds)
        {
            Id = id;
            PartId = partId;
            NodeIds = nodeIds;
        }
       

        // Methods                                                                                                                  
        // An element of no shape, such as a beam, a spring or a gap, returns zero
        public static ElementShapeEnum GetShape(FeElement element)
        {
            if (element is LinearTriangleElement || element is ParabolicTriangleElement)
                return ElementShapeEnum.Triangle;
            else if (element is LinearQuadrilateralElement || element is ParabolicQuadrilateralElement)
                return ElementShapeEnum.Quadrilateral;
            else if (element is LinearTetraElement || element is ParabolicTetraElement)
                return ElementShapeEnum.Tetrahedron;
            else if (element is LinearPyramidElement || element is ParabolicPyramidElement)
                return ElementShapeEnum.Pyramid;
            else if (element is LinearWedgeElement || element is ParabolicWedgeElement)
                return ElementShapeEnum.Wedge;
            else if (element is LinearHexaElement || element is ParabolicHexaElement)
                return ElementShapeEnum.Hexahedron;
            else return 0;
        }
        public static bool IsParabolic(FeElement element)
        {
            return element is ParabolicBeamElement ||
                   element is ParabolicTriangleElement ||
                   element is ParabolicQuadrilateralElement ||
                   element is ParabolicTetraElement ||
                   element is ParabolicPyramidElement ||
                   element is ParabolicWedgeElement ||
                   element is ParabolicHexaElement; 
        }
        public static bool IsParabolic(Type elementType)
        {
            return elementType == typeof(ParabolicBeamElement) ||
                   elementType == typeof(ParabolicTriangleElement) ||
                   elementType == typeof(ParabolicQuadrilateralElement) ||
                   elementType == typeof(ParabolicTetraElement) ||
                   elementType == typeof(ParabolicPyramidElement) ||
                   elementType == typeof(ParabolicWedgeElement) ||
                   elementType == typeof(ParabolicHexaElement);
        }
        //
        public static int VtkCellIdFromFaceName(FeFaceName faceName)
        {
            return (int)faceName - 1;
        }
        public static FeFaceName FaceNameFromVtkCellId(int vtkCellId)
        {
            return (FeFaceName)(vtkCellId + 1);
        }


        // Abstract methods                                                                                                         
        
        public abstract int[] GetVtkNodeIds();
        public abstract int[] GetGmshNodeIds();
        public abstract int GetVtkCellType();
        public abstract FeFaceName GetFaceNameFromSortedNodeIds(int[] nodeIds);
        public abstract int[] GetNodeIdsFromFaceName(FeFaceName faceName);
        public abstract int[] GetVtkCellFromFaceName(FeFaceName faceName);
        public abstract int[][] GetAllVtkCells();
        public abstract Dictionary<FeFaceName, double> GetFaceNamesAndAreasFromNodeSet(HashSet<int> nodeSet,
                                                                                       Dictionary<int, FeNode> nodes,
                                                                                       bool edgeFaces);
        public abstract double[] GetEquivalentForcesFromFaceName(FeFaceName faceName);
        public abstract double[] GetEquivalentForcesFromFaceName(FeFaceName faceName, double[] nodalValues);
        protected double[] GetEquivalentForces(Type elementType, double[] nodalValues)
        {
            double[] n = nodalValues;
            if (elementType == typeof(LinearBeamElement))
            {
                double a = 1.0 / 6.0;
                return new double[] { a * (2 * n[0] + n[1]),
                                      a * (n[0] + 2 * n[1])};
            }
            else if (elementType == typeof(ParabolicBeamElement))
            {
                double a = 1.0 / 30.0;
                double b = 1.0 / 15.0;
                return new double[] { a * (4 * n[0] - n[1] + 2 * n[2]),
                                      a * (-n[0] + 4 * n[1] + 2 * n[2]),
                                      b * (n[0] + n[1] + 8 * n[2])};
            }
            else if (elementType == typeof(LinearTriangleElement))
            {
                double a = 1.0 / 12.0;
                return new double[] { a * (2 * n[0] + n[1] + n[2]),
                                      a * (n[0] + 2 * n[1] + n[2]),
                                      a * (n[0] + n[1] + 2 * n[2])};
            }
            else if (elementType == typeof(ParabolicTriangleElement))
            {
                double a = 1.0 / 180;
                double b = 1.0 / 45;
                return new double[] { a * (6 * n[0] - n[1] - n[2] - 4 * n[4]),
                                      a * (- n[0] + 6 * n[1] - n[2] - 4 * n[5]),
                                      a * (- n[0] - n[1] + 6 * n[2] - 4 * n[3]),
                                      b * (- n[2] + 8 * n[3] + 4 * n[4] + 4 * n[5]),
                                      b * (- n[0] + 4 * n[3] + 8 * n[4] + 4 * n[5]),
                                      b * (- n[1] + 4 * n[3] + 4 * n[4] + 8 * n[5])};
            }
            else if (elementType == typeof(LinearQuadrilateralElement))
            {
                double a = 1.0 / 36.0;
                return new double[] { a * (4 * n[0] + 2 * n[1] + 1 * n[2] + 2 * n[3]),
                                      a * (2 * n[0] + 4 * n[1] + 2 * n[2] + 1 * n[3]),
                                      a * (1 * n[0] + 2 * n[1] + 4 * n[2] + 2 * n[3]),
                                      a * (2 * n[0] + 1 * n[1] + 2 * n[2] + 4 * n[3])};
            }
            else if (elementType == typeof(ParabolicQuadrilateralElement))
            {
                double a = 1.0 / 180;
                double b = 1.0 / 90;
                return new double[] {
                    a * (6 * n[0] + 2 * n[1] + 3 * n[2] + 2 * n[3] - 6 * n[4] - 8 * n[5] - 8 * n[6] - 6 * n[7]),
                    a * (2 * n[0] + 6 * n[1] + 2 * n[2] + 3 * n[3] - 6 * n[4] - 6 * n[5] - 8 * n[6] - 8 * n[7]),
                    a * (3 * n[0] + 2 * n[1] + 6 * n[2] + 2 * n[3] - 8 * n[4] - 6 * n[5] - 6 * n[6] - 8 * n[7]),
                    a * (2 * n[0] + 3 * n[1] + 2 * n[2] + 6 * n[3] - 8 * n[4] - 8 * n[5] - 6 * n[6] - 6 * n[7]),
                    b * (-3 * n[0] -3 * n[1] -4 * n[2] -4 * n[3] + 16 * n[4] + 10 * n[5] +  8 * n[6] + 10 * n[7]),
                    b * (-4 * n[0] -3 * n[1] -3 * n[2] -4 * n[3] + 10 * n[4] + 16 * n[5] + 10 * n[6] +  8 * n[7]),
                    b * (-4 * n[0] -4 * n[1] -3 * n[2] -3 * n[3] +  8 * n[4] + 10 * n[5] + 16 * n[6] + 10 * n[7]),
                    b * (-3 * n[0] -4 * n[1] -4 * n[2] -3 * n[3] + 10 * n[4] +  8 * n[5] + 10 * n[6] + 16 * n[7])};
            }
            else if (elementType == typeof(LinearTetraElement))
            {
                double a = 1.0 / 120.0;
                return new double[] { a * (2 * n[0] + 1 * n[1] + 1 * n[2] + 1 * n[3]),
                                      a * (1 * n[0] + 2 * n[1] + 1 * n[2] + 1 * n[3]),
                                      a * (1 * n[0] + 1 * n[1] + 2 * n[2] + 1 * n[3]),
                                      a * (1 * n[0] + 1 * n[1] + 1 * n[2] + 2 * n[3])};
            }
            else if (elementType == typeof(ParabolicTetraElement))
            {
                double a = 1.0 / 2520;
                double b = 1.0 / 1260;
                return new double[] {
                    -(6*n[8]+4*n[7]+4*n[6]+6*n[5]+4*n[4]-n[3]-n[2]-n[1]+6*n[9]-6*n[0])*a,
                    -(4*n[8]+6*n[7]+6*n[6]+4*n[5]+4*n[4]-n[3]-n[2]-6*n[1]+6*n[9]-n[0])*a,
                    -(6*n[8]+6*n[7]+4*n[6]+4*n[5]+6*n[4]-n[3]-6*n[2]-n[1]+4*n[9]-n[0])*a,
                    -(4*n[8]+4*n[7]+6*n[6]+6*n[5]+6*n[4]-6*n[3]-n[2]-n[1]+4*n[9]-n[0])*a,
                    (8*n[8]+8*n[7]+8*n[6]+8*n[5]+16*n[4]-3*n[3]-3*n[2]-2*n[1]+4*n[9]-2*n[0])*b,
                    (8*n[8]+4*n[7]+8*n[6]+16*n[5]+8*n[4]-3*n[3]-2*n[2]-2*n[1]+8*n[9]-3*n[0])*b,
                    (4*n[8]+8*n[7]+16*n[6]+8*n[5]+8*n[4]-3*n[3]-2*n[2]-3*n[1]+8*n[9]-2*n[0])*b,
                    (8*n[8]+16*n[7]+8*n[6]+4*n[5]+8*n[4]-2*n[3]-3*n[2]-3*n[1]+8*n[9]-2*n[0])*b,
                    (16*n[8]+8*n[7]+4*n[6]+8*n[5]+8*n[4]-2*n[3]-3*n[2]-2*n[1]+8*n[9]-3*n[0])*b,
                    (8*n[8]+8*n[7]+8*n[6]+8*n[5]+4*n[4]-2*n[3]-2*n[2]-3*n[1]+16*n[9]-3*n[0])*b};
            }
            else throw new NotSupportedException();
        }
        public abstract double GetArea(FeFaceName faceName, Dictionary<int, FeNode> nodes);
        public abstract double[] GetFaceCG(FeFaceName faceName, Dictionary<int, FeNode> nodes, out double area);
        virtual public double[] GetCG(Dictionary<int, FeNode> nodes, out double elementSize)
        {
            FeNode node;
            double[] cg = new double[3];
            //
            for (int i = 0; i < NodeIds.Length; i++)
            {
                node = nodes[NodeIds[i]];
                cg[0] += node.X;
                cg[1] += node.Y;
                cg[2] += node.Z;
            }
            //
            cg[0] /= NodeIds.Length;
            cg[1] /= NodeIds.Length;
            cg[2] /= NodeIds.Length;
            //
            elementSize = double.NaN;
            return cg;
        }
        public abstract double Integrate(Dictionary<int, FeNode> nodes, Dictionary<int, double> nodalValues);
        // Out-of-plane scaled integral. Elements that support 2D scaling (planar 2D and beam
        // elements) override this; for all other elements only the unscaled integral is meaningful.
        public virtual double Integrate(Dictionary<int, FeNode> nodes, Dictionary<int, double> nodalValues,
                                        IntegrationScale scale)
        {
            if (scale.IsUnity) return Integrate(nodes, nodalValues);
            else throw new NotSupportedException();
        }
        //
        public abstract void Mirror();
        //
        public abstract FeElement DeepCopy();
    }
}
