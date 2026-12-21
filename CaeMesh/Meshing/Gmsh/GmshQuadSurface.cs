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
using CaeGlobals;
using GmshCommon;

namespace CaeMesh
{
    /// <summary>
    /// A surface of the gmsh model as the surface a mesh is smoothed on in space: a node is moved onto it by the closest
    /// point of the surface and takes the normal of the surface there, and its parameters when those of the nodes
    /// were given. A closest point farther from the node than the node moved is none, as a move in the tangent plane
    /// leaves the surface by far less than its own length, and neither is one the parameters of the surface do not
    /// give back to a millionth of the size of the mesh, as a point beside the face.
    /// </summary>
    internal class GmshQuadSurface : IQuadSurface
    {
        // Variables                                                                                                    
        private const int NumOfGridSmoothingSweeps = 50;
        private const double ParameterTolerance = 1E-6;
        private const double ParameterStep = 1E-6;
        private const int NumOfPlaneSamples = 5;
        private const double PlaneTolerance = 1E-9;
        private readonly int _surfaceId;
        private readonly double[][] _uv;
        private readonly double _size;


        // Properties                                                                                                   
        public double[][] Uv { get { return _uv; } }


        // Constructors                                                                                                 
        public GmshQuadSurface(int surfaceId, double[][] uv, double size)
        {
            _surfaceId = surfaceId;
            _uv = uv;
            _size = size;
        }


        // Methods                                                                                                      
        /// <summary>
        /// Whether the surface is a plane with parameters that keep straight lines straight: a plane of the CAD kernel,
        /// or a surface of another kind - a spline surface of the first degree over four poles, as a split leaves the
        /// end of a plate - whose points over its parameter box are those of the plane through three of its corners,
        /// placed in proportion to the parameters, within PlaneTolerance of the size of the box. The frame fitted over
        /// the parameters of such a surface (ThreeBlockMapping.GetMetricFrame) is the plane itself, as that of a plane.
        /// </summary>
        public static bool IsPlane(int surfaceId)
        {
            if (Gmsh.Model.GetType(2, surfaceId) == "Plane") return true;
            double[] min;
            double[] max;
            Gmsh.Model.GetParametrizationBounds(2, surfaceId, out min, out max);
            if (min == null || max == null || min.Length != 2 || max.Length != 2) return false;
            for (int c = 0; c < 2; c++)
            {
                if (double.IsNaN(min[c]) || double.IsInfinity(min[c]) || double.IsNaN(max[c]) ||
                    double.IsInfinity(max[c]) || !(max[c] > min[c])) return false;
            }
            int n = NumOfPlaneSamples;
            double[] uv = new double[2 * n * n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    uv[2 * (i * n + j)] = min[0] + (max[0] - min[0]) * i / (n - 1);
                    uv[2 * (i * n + j) + 1] = min[1] + (max[1] - min[1]) * j / (n - 1);
                }
            }
            double[] xyz;
            Gmsh.Model.GetValue(2, surfaceId, uv, out xyz);
            if (xyz == null || xyz.Length != 3 * n * n) return false;
            // The corner at the least parameters and the steps to the corners beside it
            int alongU = 3 * (n - 1) * n;
            int alongV = 3 * (n - 1);
            double size = 0;
            for (int c = 0; c < 3; c++) size += Math.Abs(xyz[alongU + c] - xyz[c]) + Math.Abs(xyz[alongV + c] - xyz[c]);
            if (!(size > 0)) return false;
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    double s = (double)i / (n - 1);
                    double t = (double)j / (n - 1);
                    for (int c = 0; c < 3; c++)
                    {
                        double expected = xyz[c] + s * (xyz[alongU + c] - xyz[c]) + t * (xyz[alongV + c] - xyz[c]);
                        double value = xyz[3 * (i * n + j) + c];
                        if (double.IsNaN(value) || Math.Abs(value - expected) > PlaneTolerance * size) return false;
                    }
                }
            }
            return true;
        }
        /// <summary>
        /// Smooths the free nodes of the quads and triangles of a surface in space (QuadSmoothing.SmoothRegionInSpace),
        /// every other node staying where it is, and gives them their new coordinates and parameters. A corner at a
        /// pole node, where the surface has no normal, is measured against the normal of its own element. The
        /// smoothed mesh is kept only when its worst scaled Jacobian in space is not lower than before; otherwise
        /// nothing changes. Returns whether it was kept.
        /// </summary>
        public static bool Smooth(int surfaceId, double[][] xyz, double[][] uv, int[][] elements, int[] freeNodes,
                                  ICollection<int> poleNodes, int maxNumOfSweeps, double target)
        {
            if (freeNodes.Length == 0 || elements.Length == 0) return false;
            double orientation;
            double[][] normals = GetUnitNormals(surfaceId, xyz, uv, elements, poleNodes, out orientation);
            double before = QuadSmoothing.GetSpaceMinScaledJacobian(xyz, normals, elements, orientation);
            double[][] smoothedXyz = (double[][])xyz.Clone();
            GmshQuadSurface surface = new GmshQuadSurface(surfaceId, (double[][])uv.Clone(), GetSize(xyz));
            double after = QuadSmoothing.SmoothRegionInSpace(smoothedXyz, normals, elements, freeNodes, orientation,
                                                             maxNumOfSweeps, target, surface);
            if (!(after >= before)) return false;
            foreach (var node in freeNodes)
            {
                xyz[node] = smoothedXyz[node];
                uv[node] = surface.Uv[node];
            }
            return true;
        }
        /// <summary>
        /// Smooths the free nodes of the elements like Smooth, but the nodes move in the tangent planes of the surface
        /// at them during the sweeps and are put onto the surface once, in one batch, when the sweeps end: the
        /// elements are judged again in space after that and the result is kept only when nothing folds and their
        /// worst scaled Jacobian is not lower than before. Only the nodes of the given elements are looked at, so the
        /// arrays may hold more. Returns whether the nodes moved.
        /// </summary>
        public static bool SmoothOnTangents(int surfaceId, double[][] xyz, double[][] uv, int[][] elements,
                                            int[] freeNodes, int maxNumOfSweeps, double target)
        {
            if (freeNodes.Length == 0 || elements.Length == 0) return false;
            // The nodes of the elements alone, numbered anew
            int[] nodes = elements.SelectMany(element => element).Distinct().ToArray();
            Dictionary<int, int> index = new Dictionary<int, int>();
            for (int k = 0; k < nodes.Length; k++) index[nodes[k]] = k;
            double[][] localXyz = nodes.Select(node => (double[])xyz[node].Clone()).ToArray();
            double[][] localUv = nodes.Select(node => (double[])uv[node].Clone()).ToArray();
            int[][] localElements = elements.Select(element => element.Select(node => index[node]).ToArray())
                                            .ToArray();
            int[] localFree = freeNodes.Where(index.ContainsKey).Select(node => index[node]).ToArray();
            if (localFree.Length == 0) return false;
            double orientation;
            double[][] normals = GetUnitNormals(surfaceId, localXyz, localUv, localElements, null, out orientation);
            double before = QuadSmoothing.GetSpaceMinScaledJacobian(localXyz, normals, localElements, orientation);
            double[][] originalXyz = localXyz.Select(point => (double[])point.Clone()).ToArray();
            QuadSmoothing.SmoothRegionInSpace(localXyz, normals, localElements, localFree, orientation, maxNumOfSweeps,
                                              target, new GmshTangentSurface());
            List<int> moved = localFree.Where(k => !localXyz[k].SequenceEqual(originalXyz[k])).ToList();
            if (moved.Count == 0) return false;
            List<int> unplaced = PlaceByParameters(surfaceId, localXyz, localUv, normals, moved, originalXyz);
            GmshQuadSurface surface = new GmshQuadSurface(surfaceId, localUv, GetSize(localXyz));
            if (unplaced.Count > 0)
                surface.Project(localXyz, normals, unplaced, unplaced.Select(k => originalXyz[k]).ToArray());
            double after = QuadSmoothing.GetSpaceMinScaledJacobian(localXyz, normals, localElements, orientation);
            if (!(after > 0) || !(after >= before)) return false;
            foreach (var k in moved)
            {
                xyz[nodes[k]] = localXyz[k];
                uv[nodes[k]] = surface.Uv[k];
            }
            return true;
        }
        /// <summary>
        /// Puts the nodes moved in the tangent planes back onto the surface by their parameters: the derivatives of the
        /// surface at the parameters of each node, from its points ParameterStep of the parameter range away, turn its
        /// move into a step of its parameters, and the surface there gives its new coordinates, parameters and normal.
        /// The surface is only evaluated, never searched for the closest point. Returns the nodes this cannot place -
        /// where the derivatives do not span a plane, as at a pole, or the surface gives no point - which are left
        /// where they are.
        /// </summary>
        internal static List<int> PlaceByParameters(int surfaceId, double[][] xyz, double[][] uv, double[][] normals,
                                                   List<int> nodes, double[][] originalXyz)
        {
            double[] low;
            double[] high;
            Gmsh.Model.GetParametrizationBounds(2, surfaceId, out low, out high);
            if (low == null || high == null || low.Length < 2 || high.Length < 2) return nodes;
            double du = ParameterStep * (high[0] - low[0]);
            double dv = ParameterStep * (high[1] - low[1]);
            if (!(du > 0) || !(dv > 0)) return nodes;
            int count = nodes.Count;
            double[] shifted = new double[4 * count];
            for (int i = 0; i < count; i++)
            {
                double[] p = uv[nodes[i]];
                shifted[4 * i] = p[0] + du;
                shifted[4 * i + 1] = p[1];
                shifted[4 * i + 2] = p[0];
                shifted[4 * i + 3] = p[1] + dv;
            }
            double[] values;
            Gmsh.Model.GetValue(2, surfaceId, shifted, out values);
            if (values == null || values.Length != 6 * count) return nodes;
            double[] steps = new double[2 * count];
            bool[] valid = new bool[count];
            for (int i = 0; i < count; i++)
            {
                int node = nodes[i];
                double[] ju = new double[3];
                double[] jv = new double[3];
                double[] move = new double[3];
                for (int d = 0; d < 3; d++)
                {
                    ju[d] = (values[6 * i + d] - originalXyz[node][d]) / du;
                    jv[d] = (values[6 * i + 3 + d] - originalXyz[node][d]) / dv;
                    move[d] = xyz[node][d] - originalXyz[node][d];
                }
                double a = Dot(ju, ju);
                double b = Dot(ju, jv);
                double c = Dot(jv, jv);
                double determinant = a * c - b * b;
                if (!(determinant > 1E-12 * a * c)) continue;
                double ru = Dot(ju, move);
                double rv = Dot(jv, move);
                steps[2 * i] = uv[node][0] + (c * ru - b * rv) / determinant;
                steps[2 * i + 1] = uv[node][1] + (a * rv - b * ru) / determinant;
                valid[i] = !double.IsNaN(steps[2 * i]) && !double.IsNaN(steps[2 * i + 1]);
            }
            double[] placed;
            double[] flatNormals;
            Gmsh.Model.GetValue(2, surfaceId, steps, out placed);
            Gmsh.Model.GetNormal(surfaceId, steps, out flatNormals);
            List<int> unplaced = new List<int>();
            for (int i = 0; i < count; i++)
            {
                int node = nodes[i];
                if (!valid[i] || placed == null || placed.Length != 3 * count || flatNormals == null ||
                    flatNormals.Length != 3 * count)
                {
                    unplaced.Add(node);
                    continue;
                }
                double[] point = new double[] { placed[3 * i], placed[3 * i + 1], placed[3 * i + 2] };
                double[] normal = new double[] { flatNormals[3 * i], flatNormals[3 * i + 1], flatNormals[3 * i + 2] };
                double length = Math.Sqrt(Dot(normal, normal));
                if (point.Any(double.IsNaN) || !(length > 0))
                {
                    unplaced.Add(node);
                    continue;
                }
                xyz[node] = point;
                uv[node] = new double[] { steps[2 * i], steps[2 * i + 1] };
                normals[node] = normal.Select(value => value / length).ToArray();
            }
            return unplaced;
        }
        /// <summary>
        /// The unit normals of the surface at the nodes, null at a pole node and where the surface has none, and the
        /// way the elements turn against them.
        /// </summary>
        internal static double[][] GetUnitNormals(int surfaceId, double[][] xyz, double[][] uv, int[][] elements,
                                                 ICollection<int> poleNodes, out double orientation)
        {
            double[][] normals = GmshQuadMesher.GetNormals(surfaceId, uv);
            for (int i = 0; i < normals.Length; i++)
            {
                double length = Math.Sqrt(normals[i][0] * normals[i][0] + normals[i][1] * normals[i][1] +
                                          normals[i][2] * normals[i][2]);
                if ((poleNodes != null && poleNodes.Contains(i)) || !(length > 0)) normals[i] = null;
                else for (int d = 0; d < 3; d++) normals[i][d] /= length;
            }
            double energy;
            double sum = 0;
            foreach (var element in elements)
            {
                for (int c = 0; c < element.Length; c++)
                {
                    if (normals[element[c]] != null)
                        sum += QuadSmoothing.GetSpaceCornerQuality(xyz, normals, element, c, 1, out energy);
                }
            }
            orientation = sum < 0 ? -1 : 1;
            return normals;
        }
        /// <summary>
        /// The worst scaled Jacobian in space of the corners of the quads and triangles of a surface, at a pole node
        /// against the normal of its own element, and the number of elements with a corner that turns the other way
        /// or has no area.
        /// </summary>
        public static double Judge(int surfaceId, double[][] xyz, double[][] uv, int[][] elements,
                                   ICollection<int> poleNodes, out int numOfFoldedElements)
        {
            double orientation;
            double[][] normals = GetUnitNormals(surfaceId, xyz, uv, elements, poleNodes, out orientation);
            double energy;
            double min = 1;
            numOfFoldedElements = 0;
            foreach (var element in elements)
            {
                double elementMin = 1;
                for (int c = 0; c < element.Length; c++)
                    elementMin = Math.Min(elementMin, QuadSmoothing.GetSpaceCornerQuality(xyz, normals, element, c,
                                                                                         orientation, out energy));
                if (!(elementMin > 0)) numOfFoldedElements++;
                min = Math.Min(min, elementMin);
            }
            return min;
        }
        /// <summary>
        /// Smooths the inner nodes of a grid a mesher laid and smoothed in a plane frame of the parameters of the
        /// surface, whose nodes are the boundary nodes followed by the inner ones, in space: the frame keeps the
        /// lengths and angles of a curved surface only in the mean, so the grid that is best in it is not the best on
        /// the surface. The frame of a plane is the plane itself, where nothing is left to do. Returns whether the
        /// inner nodes were moved.
        /// </summary>
        public static bool SmoothGrid(int surfaceId, double[][] boundaryXyz, double[][] boundaryUv, double[][] innerXyz,
                                      double[][] innerUv, int[][] elements, ICollection<int> poleNodes = null)
        {
            if (innerUv.Length == 0 || GmshQuadSurface.IsPlane(surfaceId)) return false;
            int numOfBoundaryNodes = boundaryXyz.Length;
            double[][] xyz = boundaryXyz.Concat(innerXyz).ToArray();
            double[][] uv = boundaryUv.Concat(innerUv).ToArray();
            int[] freeNodes = Enumerable.Range(numOfBoundaryNodes, innerUv.Length).ToArray();
            if (!Smooth(surfaceId, xyz, uv, elements, freeNodes, poleNodes, NumOfGridSmoothingSweeps,
                        SubmapFaceDetector.MinScaledJacobian)) return false;
            for (int n = 0; n < innerUv.Length; n++)
            {
                innerXyz[n] = xyz[numOfBoundaryNodes + n];
                innerUv[n] = uv[numOfBoundaryNodes + n];
            }
            return true;
        }
        /// <summary>
        /// SmoothGrid for a grid that is yet to be judged: on a curved surface the grid is smoothed in space whatever
        /// the frame made of it, and the number of its folded quads and its worst scaled Jacobian become those it has
        /// in space (Judge), since a grid the frame folds or squeezes may lie well on the surface and one it likes may
        /// not. On a plane both stay as the frame gave them. Returns whether the grid was judged in space.
        /// </summary>
        public static bool SmoothGrid(int surfaceId, double[][] boundaryXyz, double[][] boundaryUv, double[][] innerXyz,
                                      double[][] innerUv, int[][] elements, ICollection<int> poleNodes,
                                      ref int numOfFoldedElements, ref double minScaledJacobian)
        {
            if (GmshQuadSurface.IsPlane(surfaceId)) return false;
            SmoothGrid(surfaceId, boundaryXyz, boundaryUv, innerXyz, innerUv, elements, poleNodes);
            minScaledJacobian = Judge(surfaceId, boundaryXyz.Concat(innerXyz).ToArray(),
                                      boundaryUv.Concat(innerUv).ToArray(), elements, poleNodes,
                                      out numOfFoldedElements);
            return true;
        }
        private static double Dot(double[] a, double[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }
        /// <summary>
        /// The length of the diagonal of the box around the nodes.
        /// </summary>
        public static double GetSize(double[][] xyz)
        {
            double[] low = new double[] { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] high = new double[] { double.MinValue, double.MinValue, double.MinValue };
            foreach (var point in xyz)
            {
                for (int d = 0; d < 3; d++)
                {
                    low[d] = Math.Min(low[d], point[d]);
                    high[d] = Math.Max(high[d], point[d]);
                }
            }
            double size2 = 0;
            for (int d = 0; d < 3; d++) size2 += (high[d] - low[d]) * (high[d] - low[d]);
            return xyz.Length > 0 ? Math.Sqrt(size2) : 0;
        }
        public void Project(double[][] xyz, double[][] normals, IList<int> nodes, double[][] previousXyz)
        {
            if (nodes.Count == 0) return;
            double[] coor = new double[3 * nodes.Count];
            for (int i = 0; i < nodes.Count; i++) Array.Copy(xyz[nodes[i]], 0, coor, 3 * i, 3);
            double[] closest;
            double[] parameters = null;
            double[] flatNormals = null;
            double[] values = null;
            // A point beside the face has no parameters on it, of which gmsh warns point by point
            double verbosity = Gmsh.Option.GetNumber("General.Verbosity");
            Gmsh.Option.SetNumber("General.Verbosity", 1);
            bool valid;
            try
            {
                Gmsh.Model.GetClosestPoint(2, _surfaceId, coor, out closest, out _);
                valid = closest != null && closest.Length == coor.Length;
                if (valid)
                {
                    Gmsh.Model.GetParametrization(2, _surfaceId, closest, out parameters);
                    valid = parameters != null && parameters.Length == 2 * nodes.Count;
                }
                if (valid)
                {
                    Gmsh.Model.GetNormal(_surfaceId, parameters, out flatNormals);
                    Gmsh.Model.GetValue(2, _surfaceId, parameters, out values);
                    valid = flatNormals != null && flatNormals.Length == coor.Length && values != null &&
                            values.Length == coor.Length;
                }
            }
            finally
            {
                Gmsh.Option.SetNumber("General.Verbosity", verbosity);
            }
            double tolerance2 = ParameterTolerance * _size * ParameterTolerance * _size;
            for (int i = 0; i < nodes.Count; i++)
            {
                int node = nodes[i];
                bool taken = valid;
                double distance2 = 0;
                double move2 = 0;
                double normal2 = 0;
                double error2 = 0;
                for (int d = 0; d < 3 && taken; d++)
                {
                    double c = closest[3 * i + d];
                    double n = flatNormals[3 * i + d];
                    if (double.IsNaN(c) || double.IsInfinity(c) || double.IsNaN(n)) taken = false;
                    distance2 += (c - xyz[node][d]) * (c - xyz[node][d]);
                    if (previousXyz != null)
                        move2 += (xyz[node][d] - previousXyz[i][d]) * (xyz[node][d] - previousXyz[i][d]);
                    normal2 += n * n;
                    error2 += (values[3 * i + d] - c) * (values[3 * i + d] - c);
                }
                if (!taken || (previousXyz != null && distance2 > move2) || !(normal2 > 0) || !(error2 <= tolerance2))
                {
                    if (previousXyz != null) xyz[node] = previousXyz[i];
                    continue;
                }
                double length = Math.Sqrt(normal2);
                xyz[node] = new double[] { closest[3 * i], closest[3 * i + 1], closest[3 * i + 2] };
                normals[node] = new double[] { flatNormals[3 * i] / length, flatNormals[3 * i + 1] / length,
                                               flatNormals[3 * i + 2] / length };
                if (_uv != null) _uv[node] = new double[] { parameters[2 * i], parameters[2 * i + 1] };
            }
        }
    }
}
