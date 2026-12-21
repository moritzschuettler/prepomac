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

namespace CaeMesh
{
    /// <summary>
    /// A flat chart of a curved face: its triangulation laid in the plane by the least squares conformal map, which keeps
    /// the angles of the triangles as far as the surface lets it, two of its boundary vertices pinned, and scaled to the
    /// area of the face. A chart is kept only when the triangulation is a disc with holes, no triangle turns over in it,
    /// its triangles keep their shape within MaxAngleDistortion and their sizes within MaxScaleRatio. A point of the
    /// triangulation goes to the chart and back by its barycentric coordinates in the triangle it lies in.
    /// </summary>
    public class PatchChart
    {
        // Variables
        public const double MaxAngleDistortion = 1.5;
        public const double MaxScaleRatio = 2.0;
        public const int MaxNumOfTriangles = 40000;
        private const double DegenerateAreaShare = 1E-8;
        private const double SolverTolerance = 1E-11;
        private readonly double[][] _xyz;
        private readonly double[][] _uv;
        private readonly int[][] _triangles;
        private readonly Dictionary<Tuple<double, double, double>, int> _vertexIdsByXyz;
        private double _angleDistortion;
        private double _scaleRatio;
        private double[] _gridMin;
        private double _gridCellSize;
        private int _gridNumOfColumns;
        private int _gridNumOfRows;
        private List<int>[] _gridTriangles;
        private double[][] _vertexNormals;


        // Properties
        public double AngleDistortion { get { return _angleDistortion; } }
        public double ScaleRatio { get { return _scaleRatio; } }


        // Constructors
        private PatchChart(double[][] xyz, double[][] uv, int[][] triangles)
        {
            _xyz = xyz;
            _uv = uv;
            _triangles = triangles;
            _vertexIdsByXyz = new Dictionary<Tuple<double, double, double>, int>();
            for (int i = 0; i < xyz.Length; i++) _vertexIdsByXyz[GetKey(xyz[i])] = i;
        }


        // Methods
        /// <summary>
        /// The loops of a curved face in the chart of its triangulation, as PatchFaceDetector.GetPlaneLoops gives those
        /// of a plane face; the frame is that of the plane of the loops, which the chart does not use. Null when the
        /// face has a seam, an edge it meets from both sides, or no chart.
        /// </summary>
        public static double[][][][] GetChartLoops(FeMesh mesh, VisualizationData vis, int faceId,
                                                   Dictionary<int, int[]> edgeIdVertexIds, out int[][] loopsEdgeIds,
                                                   out int[][] loopsVertexIds, out double[][] frame, out bool mirrored,
                                                   out PatchChart chart)
        {
            loopsEdgeIds = null;
            loopsVertexIds = null;
            frame = null;
            mirrored = false;
            chart = null;
            List<int[]> edgeIdLoops;
            List<int[]> vertexIdLoops;
            if (!SubmapFaceDetector.GetBoundaryLoops(vis, TransfiniteFaceDetector.GetBoundaryEdgeIds(vis, faceId),
                                                     edgeIdVertexIds, out edgeIdLoops, out vertexIdLoops)) return null;
            int numOfLoops = edgeIdLoops.Count;
            if (numOfLoops == 0 || edgeIdLoops.Sum(loop => loop.Length) > PatchPartition.MaxNumOfLoopEdges) return null;
            int[] loopEdgeIds = edgeIdLoops.SelectMany(loop => loop).ToArray();
            if (loopEdgeIds.Distinct().Count() != loopEdgeIds.Length) return null;
            List<double[]>[][] polylines = new List<double[]>[numOfLoops][];
            for (int l = 0; l < numOfLoops; l++)
            {
                polylines[l] = new List<double[]>[edgeIdLoops[l].Length];
                for (int k = 0; k < polylines[l].Length; k++)
                {
                    polylines[l][k] = TransfiniteFaceDetector.GetEdgePoints(mesh, vis, edgeIdLoops[l][k],
                                                                            vertexIdLoops[l][k]);
                    if (polylines[l][k] == null || polylines[l][k].Count < 2) return null;
                }
            }
            // The triangles of the face on the nodes of the mesh
            Dictionary<int, int> nodeIndices = new Dictionary<int, int>();
            List<double[]> points = new List<double[]>();
            List<int[]> triangles = new List<int[]>();
            foreach (var cellId in vis.CellIdsByFace[faceId])
            {
                int[] cell = vis.Cells[cellId];
                int numOfCorners = cell.Length == 4 || cell.Length == 8 ? 4 : 3;
                if (cell.Length < 3) return null;
                int[] corners = new int[numOfCorners];
                for (int c = 0; c < numOfCorners; c++)
                {
                    if (!nodeIndices.TryGetValue(cell[c], out corners[c]))
                    {
                        corners[c] = points.Count;
                        nodeIndices.Add(cell[c], corners[c]);
                        points.Add(mesh.Nodes[cell[c]].Coor);
                    }
                }
                triangles.Add(new int[] { corners[0], corners[1], corners[2] });
                if (numOfCorners == 4) triangles.Add(new int[] { corners[0], corners[2], corners[3] });
            }
            string reason;
            PatchChart faceChart = Create(points.ToArray(), triangles.ToArray(), out reason);
            if (faceChart == null) return null;
            frame = SubmapFaceDetector.GetPlaneFrame(polylines.SelectMany(loop => loop)
                                                               .SelectMany(polyline => polyline).ToList());
            if (frame == null) return null;
            double[][][][] chartLoops = polylines.Select(loop => loop.Select(polyline =>
                polyline.Select(faceChart.ToPlane).ToArray()).ToArray()).ToArray();
            double[][][][] orderedLoops = PatchFaceDetector.OrderLoops(chartLoops, edgeIdLoops, vertexIdLoops,
                                                                       out loopsEdgeIds, out loopsVertexIds,
                                                                       out mirrored);
            List<List<double[]>> pointLoops = orderedLoops.Select(loop => loop.SelectMany(polyline =>
                polyline.Take(polyline.Length - 1)).ToList()).ToList();
            if (!AreLoopsValid(pointLoops, out reason)) return null;
            chart = faceChart;
            return orderedLoops;
        }
        /// <summary>
        /// The chart of the triangulation, or null with the reason when it is no disc with holes or flattens too
        /// unevenly.
        /// </summary>
        public static PatchChart Create(double[][] points, int[][] triangles, out string reason)
        {
            reason = null;
            if (triangles.Length == 0)
            {
                reason = "the face has no triangles";
                return null;
            }
            if (triangles.Length > MaxNumOfTriangles)
            {
                reason = "the face has more than " + MaxNumOfTriangles + " triangles";
                return null;
            }
            // Only the vertices of the triangles, renumbered
            Dictionary<int, int> newIds = new Dictionary<int, int>();
            List<double[]> xyzList = new List<double[]>();
            int[][] tris = new int[triangles.Length][];
            for (int t = 0; t < triangles.Length; t++)
            {
                tris[t] = new int[3];
                for (int c = 0; c < 3; c++)
                {
                    int newId;
                    if (!newIds.TryGetValue(triangles[t][c], out newId))
                    {
                        newId = xyzList.Count;
                        newIds.Add(triangles[t][c], newId);
                        xyzList.Add(points[triangles[t][c]]);
                    }
                    tris[t][c] = newId;
                }
            }
            double[][] xyz = xyzList.ToArray();
            int numOfVertices = xyz.Length;
            // A disc with holes: every edge in one or two triangles, which run along it in opposite ways, and as many
            // boundary cycles as the Euler characteristic leaves
            Dictionary<long, int> edgeUses = new Dictionary<long, int>();
            Dictionary<int, int> boundaryNext = new Dictionary<int, int>();
            foreach (var tri in tris)
            {
                for (int c = 0; c < 3; c++)
                {
                    int a = tri[c];
                    int b = tri[(c + 1) % 3];
                    if (a == b)
                    {
                        reason = "the triangulation of the face has a collapsed triangle";
                        return null;
                    }
                    long key = (long)a * numOfVertices + b;
                    if (edgeUses.ContainsKey(key))
                    {
                        reason = "the triangles of the face do not turn alike";
                        return null;
                    }
                    edgeUses.Add(key, 1);
                }
            }
            int numOfEdges = 0;
            foreach (var key in edgeUses.Keys)
            {
                int a = (int)(key / numOfVertices);
                int b = (int)(key % numOfVertices);
                long reverse = (long)b * numOfVertices + a;
                if (!edgeUses.ContainsKey(reverse))
                {
                    numOfEdges += 2;
                    if (boundaryNext.ContainsKey(a))
                    {
                        reason = "the boundary of the face touches itself";
                        return null;
                    }
                    boundaryNext.Add(a, b);
                }
                else numOfEdges += 1;
            }
            numOfEdges /= 2;
            List<int[]> cycles = new List<int[]>();
            HashSet<int> visited = new HashSet<int>();
            foreach (var start in boundaryNext.Keys)
            {
                if (visited.Contains(start)) continue;
                List<int> cycle = new List<int>();
                int current = start;
                while (visited.Add(current))
                {
                    cycle.Add(current);
                    if (!boundaryNext.TryGetValue(current, out current))
                    {
                        reason = "the boundary of the face is not closed";
                        return null;
                    }
                }
                if (current != start)
                {
                    reason = "the boundary of the face is not closed";
                    return null;
                }
                cycles.Add(cycle.ToArray());
            }
            if (cycles.Count == 0 || numOfVertices - numOfEdges + tris.Length != 2 - cycles.Count)
            {
                reason = "the face is no disc with holes";
                return null;
            }
            // The local frames of the triangles and their areas
            int numOfTriangles = tris.Length;
            double[][] gradients = new double[numOfTriangles][];
            double[] areas = new double[numOfTriangles];
            double[][][] localPoints = new double[numOfTriangles][][];
            double totalArea = 0;
            for (int t = 0; t < numOfTriangles; t++)
            {
                localPoints[t] = GetLocalPoints(xyz[tris[t][0]], xyz[tris[t][1]], xyz[tris[t][2]]);
                areas[t] = 0.5 * GetCross(localPoints[t]);
                totalArea += areas[t];
            }
            if (!(totalArea > 0))
            {
                reason = "the face has no area";
                return null;
            }
            bool[] solid = new bool[numOfTriangles];
            for (int t = 0; t < numOfTriangles; t++)
            {
                solid[t] = areas[t] > DegenerateAreaShare * totalArea;
                if (!solid[t]) continue;
                double[][] p = localPoints[t];
                double d = 2 * areas[t];
                gradients[t] = new double[6];
                for (int k = 0; k < 3; k++)
                {
                    double[] p1 = p[(k + 1) % 3];
                    double[] p2 = p[(k + 2) % 3];
                    gradients[t][2 * k] = (p1[1] - p2[1]) / d;
                    gradients[t][2 * k + 1] = (p2[0] - p1[0]) / d;
                }
            }
            // The pins: two boundary vertices far apart in space
            int[] boundary = cycles.SelectMany(cycle => cycle).ToArray();
            int pinA = boundary.OrderByDescending(i => GetDistance(xyz[i], xyz[boundary[0]])).First();
            int pinB = boundary.OrderByDescending(i => GetDistance(xyz[i], xyz[pinA])).First();
            double pinDistance = GetDistance(xyz[pinA], xyz[pinB]);
            if (pinA == pinB || !(pinDistance > 0))
            {
                reason = "the boundary of the face has no length";
                return null;
            }
            // A start in the plane of the points, turned and scaled onto the pins
            double[][] uv = GetStart(xyz, pinA, pinB, pinDistance);
            // The least squares conformal map: per triangle the Cauchy-Riemann residuals u_x - v_y and u_y + v_x, the
            // square root of its area as weight; the unknowns are u of every vertex, then v
            int numOfUnknowns = 2 * numOfVertices;
            bool[] pinned = new bool[numOfUnknowns];
            pinned[pinA] = pinned[pinA + numOfVertices] = true;
            pinned[pinB] = pinned[pinB + numOfVertices] = true;
            double[] x = new double[numOfUnknowns];
            for (int i = 0; i < numOfVertices; i++)
            {
                x[i] = uv[i][0];
                x[i + numOfVertices] = uv[i][1];
            }
            Dictionary<int, double>[] rows = new Dictionary<int, double>[numOfUnknowns];
            for (int i = 0; i < numOfUnknowns; i++) rows[i] = new Dictionary<int, double>();
            double[] rhs = new double[numOfUnknowns];
            int[] indices = new int[6];
            double[] coefficients = new double[6];
            for (int t = 0; t < numOfTriangles; t++)
            {
                if (!solid[t]) continue;
                double w = Math.Sqrt(areas[t]);
                for (int residual = 0; residual < 2; residual++)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        double gx = gradients[t][2 * k];
                        double gy = gradients[t][2 * k + 1];
                        indices[k] = tris[t][k];
                        indices[k + 3] = tris[t][k] + numOfVertices;
                        coefficients[k] = w * (residual == 0 ? gx : gy);
                        coefficients[k + 3] = w * (residual == 0 ? -gy : gx);
                    }
                    double pinnedValue = 0;
                    for (int j = 0; j < 6; j++)
                    {
                        if (pinned[indices[j]]) pinnedValue += coefficients[j] * x[indices[j]];
                    }
                    for (int i = 0; i < 6; i++)
                    {
                        if (pinned[indices[i]]) continue;
                        rhs[indices[i]] -= coefficients[i] * pinnedValue;
                        Dictionary<int, double> row = rows[indices[i]];
                        for (int j = 0; j < 6; j++)
                        {
                            if (pinned[indices[j]]) continue;
                            double value;
                            row.TryGetValue(indices[j], out value);
                            row[indices[j]] = value + coefficients[i] * coefficients[j];
                        }
                    }
                }
            }
            for (int i = 0; i < numOfUnknowns; i++)
            {
                if (pinned[i]) rows[i][i] = 1;
                else if (rows[i].Count == 0) rows[i][i] = 1;
            }
            if (!SolveConjugateGradients(rows, rhs, pinned, x))
            {
                reason = "the conformal map of the face did not converge";
                return null;
            }
            for (int i = 0; i < numOfVertices; i++) uv[i] = new double[] { x[i], x[i + numOfVertices] };
            // Scaled to the area of the face
            double chartArea = 0;
            for (int t = 0; t < numOfTriangles; t++)
                chartArea += 0.5 * GetCross(new double[][] { uv[tris[t][0]], uv[tris[t][1]], uv[tris[t][2]] });
            if (!(chartArea > 0))
            {
                reason = "the chart of the face turns over";
                return null;
            }
            double scale = Math.Sqrt(totalArea / chartArea);
            for (int i = 0; i < numOfVertices; i++) uv[i] = new double[] { scale * uv[i][0], scale * uv[i][1] };
            // The distortion of the shapes and the sizes of the triangles
            double maxAngleDistortion = 1;
            double minScale = double.MaxValue;
            double maxScale = 0;
            for (int t = 0; t < numOfTriangles; t++)
            {
                if (!solid[t]) continue;
                double[][] chartPoints = new double[][] { uv[tris[t][0]], uv[tris[t][1]], uv[tris[t][2]] };
                if (!(GetCross(chartPoints) > 0))
                {
                    reason = "a triangle of the face turns over in its chart";
                    return null;
                }
                double sigmaMax;
                double sigmaMin;
                GetSingularValues(localPoints[t], chartPoints, out sigmaMax, out sigmaMin);
                if (!(sigmaMin > 0))
                {
                    reason = "a triangle of the face collapses in its chart";
                    return null;
                }
                maxAngleDistortion = Math.Max(maxAngleDistortion, sigmaMax / sigmaMin);
                double triangleScale = Math.Sqrt(sigmaMax * sigmaMin);
                minScale = Math.Min(minScale, triangleScale);
                maxScale = Math.Max(maxScale, triangleScale);
            }
            PatchChart chart = new PatchChart(xyz, uv, tris);
            chart._angleDistortion = maxAngleDistortion;
            chart._scaleRatio = maxScale / minScale;
            if (!(chart._angleDistortion <= MaxAngleDistortion))
            {
                reason = "its chart changes the shape of a triangle by " + chart._angleDistortion.ToString("0.###") +
                         ", above " + MaxAngleDistortion;
                return null;
            }
            if (!(chart._scaleRatio <= MaxScaleRatio))
            {
                reason = "its chart changes the sizes of the triangles by up to " + chart._scaleRatio.ToString("0.###") +
                         ", above " + MaxScaleRatio;
                return null;
            }
            chart.BuildGrid();
            return chart;
        }
        /// <summary>
        /// The chart of the surface from the triangles and quads gmsh meshed on it, turned so that the loops of the face
        /// run with it on their left: the outer loop counterclockwise, the holes clockwise.
        /// </summary>
        public static PatchChart FromGmshSurface(PatchFace face, out string reason)
        {
            reason = null;
            int surfaceId = face.FaceId;
            IntPtr[] nodeTags;
            double[] coor;
            GmshCommon.Gmsh.Model.Mesh.GetNodes(out nodeTags, out coor, 2, surfaceId, true, false);
            Dictionary<IntPtr, int> tagIndex = new Dictionary<IntPtr, int>();
            double[][] points = new double[nodeTags.Length][];
            for (int i = 0; i < nodeTags.Length; i++)
            {
                tagIndex[nodeTags[i]] = i;
                points[i] = new double[] { coor[3 * i], coor[3 * i + 1], coor[3 * i + 2] };
            }
            int[] elementTypes;
            IntPtr[][] elementTags;
            IntPtr[][] elementNodeTags;
            GmshCommon.Gmsh.Model.Mesh.GetElements(out elementTypes, out elementTags, out elementNodeTags, 2, surfaceId);
            List<int[]> triangles = new List<int[]>();
            for (int t = 0; t < elementTypes.Length; t++)
            {
                int numOfNodes;
                int numOfCorners;
                if (!GetElementSize(elementTypes[t], out numOfNodes, out numOfCorners))
                {
                    reason = "gmsh meshed it with elements of the type " + elementTypes[t];
                    return null;
                }
                IntPtr[] tags = elementNodeTags[t];
                for (int e = 0; e < tags.Length / numOfNodes; e++)
                {
                    int[] corners = new int[numOfCorners];
                    for (int c = 0; c < numOfCorners; c++)
                    {
                        if (!tagIndex.TryGetValue(tags[e * numOfNodes + c], out corners[c]))
                        {
                            reason = "a node of its mesh is not among its nodes";
                            return null;
                        }
                    }
                    triangles.Add(new int[] { corners[0], corners[1], corners[2] });
                    if (numOfCorners == 4) triangles.Add(new int[] { corners[0], corners[2], corners[3] });
                }
            }
            string chartReason;
            PatchChart chart = Create(points, triangles.ToArray(), out chartReason);
            if (chart == null)
            {
                reason = "its chart failed: " + chartReason;
                return null;
            }
            // The loops of more than one edge vote for the way the chart turns, by their areas
            double vote = 0;
            List<List<double[]>> loops = new List<List<double[]>>();
            for (int l = 0; l < face.LoopEdgeIds.Length; l++)
            {
                int[] edgeIds = face.LoopEdgeIds[l];
                int[] vertexIds = face.LoopVertexIds[l];
                int n = edgeIds.Length;
                List<double[]> loop = new List<double[]>();
                for (int k = 0; k < n; k++)
                {
                    List<IntPtr> tags;
                    List<double[]> xyz;
                    GmshThreeBlockMesher.GetSideNodes(surfaceId, vertexIds[k], vertexIds[(k + 1) % n],
                                                      new int[] { edgeIds[k] }, out tags, out xyz);
                    loop.AddRange(xyz.Take(xyz.Count - 1).Select(chart.ToPlane));
                }
                loops.Add(loop);
                if (n < 2) continue;
                double area = GetSignedArea(loop);
                vote += l == 0 ? area : -area;
            }
            if (vote < 0)
            {
                chart.Mirror();
                foreach (var loop in loops)
                {
                    for (int i = 0; i < loop.Count; i++) loop[i] = new double[] { loop[i][0], -loop[i][1] };
                }
            }
            // A closed edge runs along its parameter, which may turn against its loop; with holes, triangles that keep
            // their turn do not yet make the chart one to one
            for (int l = 0; l < loops.Count; l++)
            {
                if (face.LoopEdgeIds[l].Length == 1 && (GetSignedArea(loops[l]) > 0) != (l == 0)) loops[l].Reverse();
            }
            string loopReason;
            if (!AreLoopsValid(loops, out loopReason))
            {
                reason = loopReason;
                return null;
            }
            return chart;
        }
        /// <summary>
        /// The point of the chart of a point of the triangulation, exact at its vertices.
        /// </summary>
        public double[] ToPlane(double[] point)
        {
            int vertexId;
            if (_vertexIdsByXyz.TryGetValue(GetKey(point), out vertexId))
                return new double[] { _uv[vertexId][0], _uv[vertexId][1] };
            // The nearest point of the triangulation
            double best = double.MaxValue;
            double[] result = null;
            foreach (var tri in _triangles)
            {
                double[] weights = GetClosestWeights(_xyz[tri[0]], _xyz[tri[1]], _xyz[tri[2]], point);
                double[] closest = Interpolate(tri, weights, _xyz);
                double distance = GetDistance(closest, point);
                if (distance < best)
                {
                    best = distance;
                    result = Interpolate(tri, weights, _uv);
                }
            }
            return result;
        }
        /// <summary>
        /// The point on the triangulation of a point of the chart; a point outside the chart is taken to its nearest
        /// point.
        /// </summary>
        public double[] FromPlane(double[] uv)
        {
            double[] weights;
            int[] tri = FindContainingTriangle(uv, out weights);
            return Interpolate(tri, weights, _xyz);
        }
        /// <summary>
        /// The unit normal of the triangulation at a point of the chart, interpolated between the normals of the
        /// vertices of the triangle it lies in.
        /// </summary>
        public double[] GetNormal(double[] uv)
        {
            if (_vertexNormals == null) _vertexNormals = GetVertexNormals();
            double[] weights;
            int[] tri = FindContainingTriangle(uv, out weights);
            double[] normal = Interpolate(tri, weights, _vertexNormals);
            double length = Math.Sqrt(Dot(normal, normal));
            return length > 0 ? normal.Select(value => value / length).ToArray() : normal;
        }
        /// <summary>
        /// The straight segment of the chart between two points lifted onto the triangulation: its length in space and
        /// the angle the normal of the surface turns through along it, every turn added whichever way it goes, in
        /// degrees.
        /// </summary>
        public void Lift(double[] a, double[] b, out double length, out double turnDeg)
        {
            int numOfSamples = Math.Max(8, Math.Min(4000, (int)Math.Ceiling(4 * GetDistance(a, b) / _gridCellSize)));
            length = 0;
            turnDeg = 0;
            double[] previousPoint = null;
            double[] previousNormal = null;
            for (int i = 0; i <= numOfSamples; i++)
            {
                double t = (double)i / numOfSamples;
                double[] uv = new double[] { a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]) };
                double[] point = FromPlane(uv);
                double[] normal = GetNormal(uv);
                if (previousPoint != null)
                {
                    length += GetDistance(previousPoint, point);
                    double cos = Math.Max(-1, Math.Min(1, Dot(previousNormal, normal)));
                    turnDeg += Math.Acos(cos) * 180 / Math.PI;
                }
                previousPoint = point;
                previousNormal = normal;
            }
        }
        /// <summary>
        /// The length in space along a polyline of the chart whose points are vertices of the triangulation, up to the
        /// given length along it in the chart, over its whole length in space.
        /// </summary>
        public double GetArcShare(double[][] chartPolyline, double chartAlong)
        {
            double chartLength = 0;
            double spaceLength = 0;
            double spaceAlong = -1;
            for (int i = 1; i < chartPolyline.Length; i++)
            {
                double chartSegment = GetDistance(chartPolyline[i - 1], chartPolyline[i]);
                double spaceSegment = GetDistance(FromPlane(chartPolyline[i - 1]), FromPlane(chartPolyline[i]));
                if (spaceAlong < 0 && chartLength + chartSegment >= chartAlong)
                {
                    double t = chartSegment > 0 ? (chartAlong - chartLength) / chartSegment : 0;
                    spaceAlong = spaceLength + Math.Max(0, Math.Min(1, t)) * spaceSegment;
                }
                chartLength += chartSegment;
                spaceLength += spaceSegment;
            }
            if (spaceAlong < 0) spaceAlong = spaceLength;
            return spaceLength > 0 ? spaceAlong / spaceLength : 0;
        }
        /// <summary>
        /// Whether the loops of a face in a chart bound it one to one: the outer loop, first, counterclockwise, the
        /// holes clockwise and inside it, and no two loops or parts of one crossing or touching. Every loop is the
        /// closed polygon of its points.
        /// </summary>
        public static bool AreLoopsValid(List<List<double[]>> loops, out string reason)
        {
            reason = null;
            for (int l = 0; l < loops.Count; l++)
            {
                if (loops[l].Count < 3 || (GetSignedArea(loops[l]) > 0) != (l == 0))
                {
                    reason = (l == 0 ? "its outer loop" : "its hole " + l) + " turns the wrong way in its chart";
                    return false;
                }
            }
            for (int l = 1; l < loops.Count; l++)
            {
                if (!IsInside(loops[0], loops[l][0]))
                {
                    reason = "its hole " + l + " lies outside its outer loop in its chart";
                    return false;
                }
            }
            // The segments by their smallest first coordinate, each tested against those that start before it ends
            List<double[][]> segments = new List<double[][]>();
            List<int[]> segmentIds = new List<int[]>();
            for (int l = 0; l < loops.Count; l++)
            {
                int n = loops[l].Count;
                for (int i = 0; i < n; i++)
                {
                    segments.Add(new double[][] { loops[l][i], loops[l][(i + 1) % n] });
                    segmentIds.Add(new int[] { l, i, n });
                }
            }
            int[] order = Enumerable.Range(0, segments.Count)
                                    .OrderBy(s => Math.Min(segments[s][0][0], segments[s][1][0])).ToArray();
            for (int i = 0; i < order.Length; i++)
            {
                double[][] first = segments[order[i]];
                double maxX = Math.Max(first[0][0], first[1][0]);
                for (int j = i + 1; j < order.Length; j++)
                {
                    double[][] second = segments[order[j]];
                    if (Math.Min(second[0][0], second[1][0]) > maxX) break;
                    int[] a = segmentIds[order[i]];
                    int[] b = segmentIds[order[j]];
                    bool adjacent = a[0] == b[0] && ((a[1] + 1) % a[2] == b[1] || (b[1] + 1) % b[2] == a[1]);
                    if (adjacent || !DoSegmentsMeet(first[0], first[1], second[0], second[1])) continue;
                    reason = a[0] == b[0] ? "a loop of it crosses itself in its chart" :
                                            "two of its loops cross in its chart";
                    return false;
                }
            }
            return true;
        }
        private static bool IsInside(List<double[]> polygon, double[] point)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                double[] a = polygon[i];
                double[] b = polygon[j];
                if ((a[1] > point[1]) != (b[1] > point[1]) &&
                    point[0] < (b[0] - a[0]) * (point[1] - a[1]) / (b[1] - a[1]) + a[0]) inside = !inside;
            }
            return inside;
        }
        private static bool DoSegmentsMeet(double[] a, double[] b, double[] c, double[] d)
        {
            double d1 = Orient(c, d, a);
            double d2 = Orient(c, d, b);
            double d3 = Orient(a, b, c);
            double d4 = Orient(a, b, d);
            if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0))) return true;
            return (d1 == 0 && IsOnSegment(c, d, a)) || (d2 == 0 && IsOnSegment(c, d, b)) ||
                   (d3 == 0 && IsOnSegment(a, b, c)) || (d4 == 0 && IsOnSegment(a, b, d));
        }
        private static double Orient(double[] a, double[] b, double[] c)
        {
            return (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
        }
        private static bool IsOnSegment(double[] a, double[] b, double[] p)
        {
            return Math.Min(a[0], b[0]) <= p[0] && p[0] <= Math.Max(a[0], b[0]) &&
                   Math.Min(a[1], b[1]) <= p[1] && p[1] <= Math.Max(a[1], b[1]);
        }
        private int[] FindContainingTriangle(double[] uv, out double[] weights)
        {
            int column = Math.Max(0, Math.Min(_gridNumOfColumns - 1, (int)((uv[0] - _gridMin[0]) / _gridCellSize)));
            int row = Math.Max(0, Math.Min(_gridNumOfRows - 1, (int)((uv[1] - _gridMin[1]) / _gridCellSize)));
            int[] tri = FindTriangle(_gridTriangles[row * _gridNumOfColumns + column], uv, out weights);
            if (tri == null || weights.Min() < -1E-6) tri = FindTriangle(Enumerable.Range(0, _triangles.Length), uv,
                                                                          out weights);
            return tri;
        }
        private double[][] GetVertexNormals()
        {
            double[][] normals = new double[_xyz.Length][];
            for (int i = 0; i < normals.Length; i++) normals[i] = new double[3];
            foreach (var tri in _triangles)
            {
                double[] a = _xyz[tri[0]];
                double[] b = _xyz[tri[1]];
                double[] c = _xyz[tri[2]];
                double[] u = new double[] { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
                double[] v = new double[] { c[0] - a[0], c[1] - a[1], c[2] - a[2] };
                double[] cross = new double[] { u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2],
                                                u[0] * v[1] - u[1] * v[0] };
                foreach (var vertex in tri)
                {
                    for (int d = 0; d < 3; d++) normals[vertex][d] += cross[d];
                }
            }
            return normals;
        }
        /// <summary>
        /// The inner nodes of the patches, laid in the chart, on the surface: their points in space and their
        /// parameters, with the number of quads that fold and the smallest scaled Jacobian of a quad corner, both
        /// measured in space against the normal of the surface, and the largest angle the normal turns through along
        /// an edge of a quad. Null with the reason when the nodes cannot be placed.
        /// </summary>
        public double[][] MapToSurface(int surfaceId, double[][] points, int numOfBoundaryNodes, int[][] quads,
                                       out double[][] innerUv, out int numOfFolded, out double minScaledJacobian,
                                       out double maxCellTurnDeg, out string reason)
        {
            reason = null;
            innerUv = null;
            numOfFolded = 0;
            minScaledJacobian = 0;
            maxCellTurnDeg = 0;
            int numOfNodes = points.Length;
            int numOfInnerNodes = numOfNodes - numOfBoundaryNodes;
            double[][] xyz = new double[numOfNodes][];
            double[][] uv = new double[numOfNodes][];
            List<double[]> boundaryXyz = new List<double[]>();
            for (int n = 0; n < numOfBoundaryNodes; n++)
            {
                xyz[n] = FromPlane(points[n]);
                boundaryXyz.Add(xyz[n]);
            }
            double[][] boundaryUv = GmshThreeBlockMesher.GetParametricCoordinates(surfaceId, boundaryXyz);
            for (int n = 0; n < numOfBoundaryNodes; n++) uv[n] = boundaryUv[n];
            innerUv = new double[numOfInnerNodes][];
            double[][] innerXyz = new double[numOfInnerNodes][];
            if (numOfInnerNodes > 0)
            {
                double[] flat = new double[3 * numOfInnerNodes];
                for (int i = 0; i < numOfInnerNodes; i++)
                {
                    double[] onTriangles = FromPlane(points[numOfBoundaryNodes + i]);
                    for (int d = 0; d < 3; d++) flat[3 * i + d] = onTriangles[d];
                }
                double[] closest;
                GmshCommon.Gmsh.Model.GetClosestPoint(2, surfaceId, flat, out closest, out _);
                if (closest.Length != 3 * numOfInnerNodes)
                {
                    reason = "the nodes of its patches could not be placed on its surface";
                    return null;
                }
                for (int i = 0; i < numOfInnerNodes; i++)
                    innerXyz[i] = new double[] { closest[3 * i], closest[3 * i + 1], closest[3 * i + 2] };
                // The parameters the closest point gives are not those of the point
                innerUv = GmshThreeBlockMesher.GetParametricCoordinates(surfaceId, innerXyz.ToList());
                for (int i = 0; i < numOfInnerNodes; i++)
                {
                    xyz[numOfBoundaryNodes + i] = innerXyz[i];
                    uv[numOfBoundaryNodes + i] = innerUv[i];
                }
            }
            double[][] normals = GmshQuadMesher.GetNormals(surfaceId, uv);
            double sum = 0;
            foreach (var quad in quads)
            {
                for (int c = 0; c < quad.Length; c++) sum += GmshQuadMesher.GetSpaceScaledJacobian(quad, c, xyz, normals, 1);
            }
            double orientation = sum < 0 ? -1 : 1;
            double min = 1;
            foreach (var quad in quads)
            {
                bool folded = false;
                for (int c = 0; c < quad.Length; c++)
                {
                    double scaledJacobian = GmshQuadMesher.GetSpaceScaledJacobian(quad, c, xyz, normals, orientation);
                    folded |= !(scaledJacobian > 0);
                    min = Math.Min(min, scaledJacobian);
                }
                if (folded) numOfFolded++;
                for (int c = 0; c < quad.Length; c++)
                {
                    double[] a = normals[quad[c]];
                    double[] b = normals[quad[(c + 1) % quad.Length]];
                    double length = Math.Sqrt(Dot(a, a) * Dot(b, b));
                    if (!(length > 0)) continue;
                    double cos = Math.Max(-1, Math.Min(1, Dot(a, b) / length));
                    maxCellTurnDeg = Math.Max(maxCellTurnDeg, Math.Acos(cos) * 180 / Math.PI);
                }
            }
            minScaledJacobian = min;
            return innerXyz;
        }
        private void Mirror()
        {
            for (int i = 0; i < _uv.Length; i++) _uv[i] = new double[] { _uv[i][0], -_uv[i][1] };
            for (int t = 0; t < _triangles.Length; t++)
                _triangles[t] = new int[] { _triangles[t][0], _triangles[t][2], _triangles[t][1] };
            BuildGrid();
        }
        private void BuildGrid()
        {
            double[] min = new double[] { double.MaxValue, double.MaxValue };
            double[] max = new double[] { double.MinValue, double.MinValue };
            foreach (var point in _uv)
            {
                for (int d = 0; d < 2; d++)
                {
                    min[d] = Math.Min(min[d], point[d]);
                    max[d] = Math.Max(max[d], point[d]);
                }
            }
            double width = Math.Max(max[0] - min[0], 1E-12);
            double height = Math.Max(max[1] - min[1], 1E-12);
            int numOfCells = Math.Max(1, _triangles.Length / 2);
            _gridCellSize = Math.Sqrt(width * height / numOfCells);
            _gridNumOfColumns = Math.Max(1, Math.Min(1000, (int)Math.Ceiling(width / _gridCellSize)));
            _gridNumOfRows = Math.Max(1, Math.Min(1000, (int)Math.Ceiling(height / _gridCellSize)));
            _gridCellSize = Math.Max(width / _gridNumOfColumns, height / _gridNumOfRows);
            _gridMin = min;
            _gridTriangles = new List<int>[_gridNumOfColumns * _gridNumOfRows];
            for (int i = 0; i < _gridTriangles.Length; i++) _gridTriangles[i] = new List<int>();
            for (int t = 0; t < _triangles.Length; t++)
            {
                double[] a = _uv[_triangles[t][0]];
                double[] b = _uv[_triangles[t][1]];
                double[] c = _uv[_triangles[t][2]];
                int c0 = GetCell(Math.Min(a[0], Math.Min(b[0], c[0])), min[0], _gridNumOfColumns);
                int c1 = GetCell(Math.Max(a[0], Math.Max(b[0], c[0])), min[0], _gridNumOfColumns);
                int r0 = GetCell(Math.Min(a[1], Math.Min(b[1], c[1])), min[1], _gridNumOfRows);
                int r1 = GetCell(Math.Max(a[1], Math.Max(b[1], c[1])), min[1], _gridNumOfRows);
                for (int r = r0; r <= r1; r++)
                {
                    for (int col = c0; col <= c1; col++) _gridTriangles[r * _gridNumOfColumns + col].Add(t);
                }
            }
        }
        private int GetCell(double value, double min, int numOfCells)
        {
            return Math.Max(0, Math.Min(numOfCells - 1, (int)((value - min) / _gridCellSize)));
        }
        /// <summary>
        /// Of the triangles, the one the point lies in, or else the one it lies nearest to, with the barycentric
        /// coordinates of the point in it.
        /// </summary>
        private int[] FindTriangle(IEnumerable<int> triangleIds, double[] uv, out double[] weights)
        {
            weights = null;
            int[] best = null;
            double bestMin = double.MinValue;
            foreach (var t in triangleIds)
            {
                int[] tri = _triangles[t];
                double[] w = GetBarycentric(_uv[tri[0]], _uv[tri[1]], _uv[tri[2]], uv);
                if (w == null) continue;
                double minWeight = Math.Min(w[0], Math.Min(w[1], w[2]));
                if (minWeight > bestMin)
                {
                    bestMin = minWeight;
                    best = tri;
                    weights = w;
                    if (minWeight >= 0) break;
                }
            }
            if (best != null && bestMin < 0)
            {
                // Outside every triangle: the nearest point of the nearest triangle
                weights = GetClosestWeights(_uv[best[0]], _uv[best[1]], _uv[best[2]], uv);
            }
            return best;
        }
        private static double[] Interpolate(int[] tri, double[] weights, double[][] values)
        {
            int dimension = values[tri[0]].Length;
            double[] result = new double[dimension];
            for (int k = 0; k < 3; k++)
            {
                for (int d = 0; d < dimension; d++) result[d] += weights[k] * values[tri[k]][d];
            }
            return result;
        }
        private static double[] GetBarycentric(double[] a, double[] b, double[] c, double[] p)
        {
            double det = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1]);
            if (det == 0) return null;
            double wb = ((p[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (p[1] - a[1])) / det;
            double wc = ((b[0] - a[0]) * (p[1] - a[1]) - (p[0] - a[0]) * (b[1] - a[1])) / det;
            return new double[] { 1 - wb - wc, wb, wc };
        }
        /// <summary>
        /// The barycentric coordinates of the point of the triangle nearest to the point, in any dimension.
        /// </summary>
        private static double[] GetClosestWeights(double[] a, double[] b, double[] c, double[] p)
        {
            int dimension = a.Length;
            double[] ab = new double[dimension];
            double[] ac = new double[dimension];
            double[] ap = new double[dimension];
            for (int d = 0; d < dimension; d++)
            {
                ab[d] = b[d] - a[d];
                ac[d] = c[d] - a[d];
                ap[d] = p[d] - a[d];
            }
            double d1 = Dot(ab, ap);
            double d2 = Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return new double[] { 1, 0, 0 };
            double[] bp = new double[dimension];
            for (int d = 0; d < dimension; d++) bp[d] = p[d] - b[d];
            double d3 = Dot(ab, bp);
            double d4 = Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return new double[] { 0, 1, 0 };
            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0)
            {
                double v = d1 / (d1 - d3);
                return new double[] { 1 - v, v, 0 };
            }
            double[] cp = new double[dimension];
            for (int d = 0; d < dimension; d++) cp[d] = p[d] - c[d];
            double d5 = Dot(ab, cp);
            double d6 = Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return new double[] { 0, 0, 1 };
            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0)
            {
                double w = d2 / (d2 - d6);
                return new double[] { 1 - w, 0, w };
            }
            double va = d3 * d6 - d5 * d4;
            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0)
            {
                double w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                return new double[] { 0, 1 - w, w };
            }
            double denominator = va + vb + vc;
            if (!(Math.Abs(denominator) > 0)) return new double[] { 1, 0, 0 };
            double vv = vb / denominator;
            double ww = vc / denominator;
            return new double[] { 1 - vv - ww, vv, ww };
        }
        private static double Dot(double[] a, double[] b)
        {
            double sum = 0;
            for (int d = 0; d < a.Length; d++) sum += a[d] * b[d];
            return sum;
        }
        /// <summary>
        /// The points of the triangle in a frame of its plane, the first at the origin and the second on the first axis.
        /// </summary>
        private static double[][] GetLocalPoints(double[] p0, double[] p1, double[] p2)
        {
            double[] e1 = new double[] { p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2] };
            double[] f = new double[] { p2[0] - p0[0], p2[1] - p0[1], p2[2] - p0[2] };
            double length = Math.Sqrt(Dot(e1, e1));
            if (!(length > 0)) return new double[][] { new double[2], new double[2], new double[2] };
            for (int d = 0; d < 3; d++) e1[d] /= length;
            double along = Dot(f, e1);
            double[] across = new double[] { f[0] - along * e1[0], f[1] - along * e1[1], f[2] - along * e1[2] };
            double height = Math.Sqrt(Dot(across, across));
            return new double[][] { new double[] { 0, 0 }, new double[] { length, 0 }, new double[] { along, height } };
        }
        private static double GetCross(double[][] p)
        {
            return (p[1][0] - p[0][0]) * (p[2][1] - p[0][1]) - (p[2][0] - p[0][0]) * (p[1][1] - p[0][1]);
        }
        /// <summary>
        /// The singular values of the linear map that takes the local points of a triangle to its points in the chart.
        /// </summary>
        private static void GetSingularValues(double[][] local, double[][] chart, out double sigmaMax,
                                              out double sigmaMin)
        {
            double a11 = local[1][0] - local[0][0];
            double a21 = local[1][1] - local[0][1];
            double a12 = local[2][0] - local[0][0];
            double a22 = local[2][1] - local[0][1];
            double det = a11 * a22 - a12 * a21;
            double b11 = chart[1][0] - chart[0][0];
            double b21 = chart[1][1] - chart[0][1];
            double b12 = chart[2][0] - chart[0][0];
            double b22 = chart[2][1] - chart[0][1];
            // J = B A^-1
            double i11 = a22 / det;
            double i12 = -a12 / det;
            double i21 = -a21 / det;
            double i22 = a11 / det;
            double j11 = b11 * i11 + b12 * i21;
            double j12 = b11 * i12 + b12 * i22;
            double j21 = b21 * i11 + b22 * i21;
            double j22 = b21 * i12 + b22 * i22;
            double e = 0.5 * (j11 + j22);
            double f = 0.5 * (j11 - j22);
            double g = 0.5 * (j21 + j12);
            double h = 0.5 * (j21 - j12);
            double q = Math.Sqrt(e * e + h * h);
            double r = Math.Sqrt(f * f + g * g);
            sigmaMax = q + r;
            sigmaMin = Math.Abs(q - r);
        }
        /// <summary>
        /// The points projected on the plane of their two widest principal directions, turned and scaled so that the
        /// first pin lies at the origin and the second on the first axis at the given distance.
        /// </summary>
        private static double[][] GetStart(double[][] xyz, int pinA, int pinB, double pinDistance)
        {
            double[][] frame = SubmapFaceDetector.GetPlaneFrame(xyz.ToList());
            double[][] uv = new double[xyz.Length][];
            for (int i = 0; i < xyz.Length; i++)
            {
                uv[i] = frame == null ? new double[] { xyz[i][0], xyz[i][1] } :
                                        SubmapFaceDetector.ToPlane(frame, xyz[i]);
            }
            double dx = uv[pinB][0] - uv[pinA][0];
            double dy = uv[pinB][1] - uv[pinA][1];
            double length2 = dx * dx + dy * dy;
            if (!(length2 > 0)) return uv.Select(p => new double[] { 0.0, 0.0 }).ToArray();
            // z' = (z - zA) * d / (zB - zA), in complex numbers
            double cr = pinDistance * dx / length2;
            double ci = -pinDistance * dy / length2;
            double[] origin = uv[pinA];
            double[][] start = new double[xyz.Length][];
            for (int i = 0; i < xyz.Length; i++)
            {
                double x = uv[i][0] - origin[0];
                double y = uv[i][1] - origin[1];
                start[i] = new double[] { x * cr - y * ci, x * ci + y * cr };
            }
            start[pinA] = new double[] { 0, 0 };
            start[pinB] = new double[] { pinDistance, 0 };
            return start;
        }
        /// <summary>
        /// Solves the symmetric positive definite system by conjugate gradients preconditioned by its diagonal, the
        /// pinned unknowns kept; x holds the start and the solution.
        /// </summary>
        private static bool SolveConjugateGradients(Dictionary<int, double>[] rows, double[] rhs, bool[] pinned,
                                                    double[] x)
        {
            int n = rhs.Length;
            int[][] columns = rows.Select(row => row.Keys.ToArray()).ToArray();
            double[][] values = rows.Select(row => row.Values.ToArray()).ToArray();
            double[] diagonal = new double[n];
            for (int i = 0; i < n; i++)
            {
                double value;
                diagonal[i] = rows[i].TryGetValue(i, out value) && value > 0 ? value : 1;
            }
            Func<double[], double[]> multiply = vector =>
            {
                double[] result = new double[n];
                for (int i = 0; i < n; i++)
                {
                    if (pinned[i]) continue;
                    double sum = 0;
                    int[] cols = columns[i];
                    double[] vals = values[i];
                    for (int k = 0; k < cols.Length; k++) sum += vals[k] * vector[cols[k]];
                    result[i] = sum;
                }
                return result;
            };
            double[] free = new double[n];
            for (int i = 0; i < n; i++) free[i] = pinned[i] ? 0 : x[i];
            double[] ax = multiply(free);
            double[] r = new double[n];
            double rhsNorm = 0;
            for (int i = 0; i < n; i++)
            {
                if (pinned[i]) continue;
                r[i] = rhs[i] - ax[i];
                rhsNorm += rhs[i] * rhs[i];
            }
            rhsNorm = Math.Sqrt(rhsNorm);
            if (!(rhsNorm > 0)) rhsNorm = 1;
            double[] z = new double[n];
            for (int i = 0; i < n; i++) z[i] = pinned[i] ? 0 : r[i] / diagonal[i];
            double[] p = (double[])z.Clone();
            double rz = Dot(r, z);
            int maxIterations = Math.Max(1000, 4 * n);
            for (int iteration = 0; iteration < maxIterations; iteration++)
            {
                if (Math.Sqrt(Dot(r, r)) <= SolverTolerance * rhsNorm) break;
                double[] ap = multiply(p);
                double pap = Dot(p, ap);
                if (!(pap > 0)) return false;
                double alpha = rz / pap;
                for (int i = 0; i < n; i++)
                {
                    if (pinned[i]) continue;
                    free[i] += alpha * p[i];
                    r[i] -= alpha * ap[i];
                }
                for (int i = 0; i < n; i++) z[i] = pinned[i] ? 0 : r[i] / diagonal[i];
                double rzNew = Dot(r, z);
                double beta = rzNew / rz;
                rz = rzNew;
                for (int i = 0; i < n; i++) p[i] = pinned[i] ? 0 : z[i] + beta * p[i];
            }
            for (int i = 0; i < n; i++)
            {
                if (!pinned[i]) x[i] = free[i];
            }
            return Math.Sqrt(Dot(r, r)) <= 1E-6 * rhsNorm;
        }
        private static bool GetElementSize(int elementType, out int numOfNodes, out int numOfCorners)
        {
            switch (elementType)
            {
                case 2: numOfNodes = 3; numOfCorners = 3; return true;
                case 3: numOfNodes = 4; numOfCorners = 4; return true;
                case 9: numOfNodes = 6; numOfCorners = 3; return true;
                case 10: numOfNodes = 9; numOfCorners = 4; return true;
                case 16: numOfNodes = 8; numOfCorners = 4; return true;
                default: numOfNodes = 0; numOfCorners = 0; return false;
            }
        }
        private static Tuple<double, double, double> GetKey(double[] point)
        {
            return new Tuple<double, double, double>(point[0], point[1], point[2]);
        }
        private static double GetDistance(double[] a, double[] b)
        {
            double sum = 0;
            for (int d = 0; d < a.Length; d++) sum += (b[d] - a[d]) * (b[d] - a[d]);
            return Math.Sqrt(sum);
        }
        private static double GetSignedArea(List<double[]> polygon)
        {
            double area = 0;
            for (int i = 0; i < polygon.Count; i++)
            {
                double[] a = polygon[i];
                double[] b = polygon[(i + 1) % polygon.Count];
                area += a[0] * b[1] - b[0] * a[1];
            }
            return 0.5 * area;
        }
    }
}
