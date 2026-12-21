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
    /// Finds the plane faces of one loop that PatchPartition splits by cuts into patches.
    /// </summary>
    public static class PatchFaceDetector
    {
        // Variables
        private const double EdgeImageTolerance = 2E-3;
        private const double MaxStripCornerAngleDeg = 135;
        private const double MinStripFlatAngleDeg = 100;
        private const double MinStripAngleGapDeg = 10;
        private const double StripTangentShare = 0.02;


        // Methods
        public static PatchFace[] Detect(FeMesh mesh, BasePart part, IEnumerable<int> faceIds)
        {
            VisualizationData vis = part.Visualization;
            if (vis == null || vis.FaceCount == 0 || vis.FaceEdgeIds == null || vis.CellIdsByFace == null ||
                vis.FaceTypes == null) return new PatchFace[0];
            //
            Dictionary<int, int[]> edgeIdVertexIds = new Dictionary<int, int[]>();
            List<PatchFace> patchFaces = new List<PatchFace>();
            foreach (var faceId in faceIds)
            {
                PatchFace patchFace = DetectFace(mesh, vis, faceId, edgeIdVertexIds);
                if (patchFace != null) patchFaces.Add(patchFace);
            }
            return patchFaces.ToArray();
        }
        private static PatchFace DetectFace(FeMesh mesh, VisualizationData vis, int faceId,
                                            Dictionary<int, int[]> edgeIdVertexIds)
        {
            if (faceId >= vis.FaceTypes.Length) return null;
            if (vis.FaceEdgeIds[faceId] == null || faceId >= vis.CellIdsByFace.Length) return null;
            bool charted = vis.FaceTypes[faceId] != GeomFaceType.Plane;
            int[][] loopsEdgeIds;
            int[][] loopsVertexIds;
            double[][] frame;
            bool mirrored;
            PatchChart chart = null;
            double[][][][] loops = charted ?
                PatchChart.GetChartLoops(mesh, vis, faceId, edgeIdVertexIds, out loopsEdgeIds, out loopsVertexIds,
                                         out frame, out mirrored, out chart) :
                GetPlaneLoops(mesh, vis, faceId, edgeIdVertexIds, out loopsEdgeIds, out loopsVertexIds, out frame,
                              out mirrored);
            if (loops == null) return null;
            PatchPlan plan = PatchPartition.Partition(loops);
            // A face its own lattice covers without a cut is left to the detectors of such faces
            if (plan == null || plan.Cuts.Length == 0) return null;
            int[] edgeImages = plan.MirrorLine != null ? GetEdgeImages(loops, plan.MirrorLine) : null;
            double[][] anglesDeg = chart != null ? loops.Select(GetLoopAnglesDeg).ToArray() : null;
            return GetPatchFace(faceId, loopsEdgeIds, loopsVertexIds, frame, mirrored, plan, edgeImages, chart,
                                chart != null && loops.Length == 1 ? GetStripCorners(anglesDeg[0]) : null,
                                anglesDeg?.SelectMany(angles => angles).ToArray());
        }
        /// <summary>
        /// The angle on the face at every vertex of the loop, which runs with the face on its left: vertex k between
        /// the edges k - 1 and k, measured between their tangents.
        /// </summary>
        private static double[] GetLoopAnglesDeg(double[][][] loop)
        {
            int n = loop.Length;
            double[] anglesDeg = new double[n];
            for (int k = 0; k < n; k++)
            {
                double[][] before = loop[(k + n - 1) % n];
                double[][] after = loop[k];
                double[] vertex = after[0];
                double[] a = PatchPiece.PointAt(before, (1 - StripTangentShare) * PatchPiece.GetLength(before));
                double[] b = PatchPiece.PointAt(after, StripTangentShare * PatchPiece.GetLength(after));
                double[] u = new double[] { a[0] - vertex[0], a[1] - vertex[1] };
                double[] w = new double[] { b[0] - vertex[0], b[1] - vertex[1] };
                double angle = Math.Atan2(w[0] * u[1] - w[1] * u[0], u[0] * w[0] + u[1] * w[1]) * 180 / Math.PI;
                anglesDeg[k] = angle < 0 ? angle + 360 : angle;
            }
            return anglesDeg;
        }
        /// <summary>
        /// The four vertices of the loop, in its order, whose angles are the four smallest, when each is below
        /// MaxStripCornerAngleDeg and every other vertex is at least MinStripFlatAngleDeg and MinStripAngleGapDeg above
        /// them, so that a grid flattens the others; null otherwise.
        /// </summary>
        private static int[] GetStripCorners(double[] anglesDeg)
        {
            int n = anglesDeg.Length;
            if (n < 4) return null;
            int[] order = Enumerable.Range(0, n).OrderBy(k => anglesDeg[k]).ToArray();
            double largestCorner = anglesDeg[order[3]];
            if (largestCorner >= MaxStripCornerAngleDeg) return null;
            if (n > 4 && (anglesDeg[order[4]] < MinStripFlatAngleDeg ||
                          anglesDeg[order[4]] < largestCorner + MinStripAngleGapDeg)) return null;
            return order.Take(4).OrderBy(k => k).ToArray();
        }
        /// <summary>
        /// The index over all loops of the image of every edge across the mirror line: the edge that starts where the
        /// image of its end lies, ends where that of its start lies and passes the image of its middle. Null when an
        /// edge has no image.
        /// </summary>
        private static int[] GetEdgeImages(double[][][][] loops, double[][] line)
        {
            double[][][] polylines = loops.SelectMany(loop => loop).ToArray();
            double[][] points = polylines.SelectMany(polyline => polyline).ToArray();
            double size = Math.Max(points.Max(point => point[0]) - points.Min(point => point[0]),
                                   points.Max(point => point[1]) - points.Min(point => point[1]));
            double tolerance = EdgeImageTolerance * size;
            int numOfEdges = polylines.Length;
            double[][] middles = polylines.Select(polyline => PatchPiece.PointAt(polyline,
                                                              0.5 * PatchPiece.GetLength(polyline))).ToArray();
            int[] images = new int[numOfEdges];
            for (int e = 0; e < numOfEdges; e++)
            {
                double[] start = PatchSymmetry.Reflect(line, polylines[e][0]);
                double[] end = PatchSymmetry.Reflect(line, polylines[e][polylines[e].Length - 1]);
                double[] middle = PatchSymmetry.Reflect(line, middles[e]);
                images[e] = -1;
                for (int i = 0; i < numOfEdges && images[e] < 0; i++)
                {
                    if (PatchPiece.GetDistance(polylines[i][0], end) <= tolerance &&
                        PatchPiece.GetDistance(polylines[i][polylines[i].Length - 1], start) <= tolerance &&
                        PatchPiece.GetDistance(middles[i], middle) <= tolerance) images[e] = i;
                }
                if (images[e] < 0) return null;
            }
            return images;
        }
        /// <summary>
        /// The face split by the plan; on a chart, the cut ends and the pieces of the edges sit at shares of the lengths
        /// of the edges in space, and the cuts are measured lifted onto the surface.
        /// </summary>
        private static PatchFace GetPatchFace(int faceId, int[][] loopsEdgeIds, int[][] loopsVertexIds,
                                              double[][] frame, bool mirrored, PatchPlan plan, int[] edgeImages,
                                              PatchChart chart, int[] stripCorners, double[] vertexAnglesDeg)
        {
            PatchGraph graph = plan.Graph;
            double[] lengths = graph.CadLengths;
            Func<double[], double[]> unmirror = point => new double[] { point[0], mirrored ? -point[1] : point[1] };
            Func<int, double, double> getShare = (edge, along) =>
                chart == null ? along / lengths[edge] :
                                chart.GetArcShare(graph.CadPolylines[edge].Select(unmirror).ToArray(), along);
            int numOfCuts = plan.Cuts.Length;
            int[] startVertices = new int[numOfCuts];
            int[] startEdges = new int[numOfCuts];
            double[] startShares = new double[numOfCuts];
            int[] endVertices = new int[numOfCuts];
            int[] endEdges = new int[numOfCuts];
            double[] endShares = new double[numOfCuts];
            for (int c = 0; c < numOfCuts; c++)
            {
                PatchPoint start = plan.Cuts[c].Start;
                PatchPoint end = plan.Cuts[c].End;
                startVertices[c] = start.Vertex;
                startEdges[c] = start.CadEdge;
                startShares[c] = start.IsVertex ? 0 : getShare(start.CadEdge, start.Along);
                endVertices[c] = end.Vertex;
                endEdges[c] = end.CadEdge;
                endShares[c] = end.IsVertex ? 0 : getShare(end.CadEdge, end.Along);
            }
            int numOfPatches = plan.Regions.Length;
            bool[] annuli = new bool[numOfPatches];
            int[][] kinds = new int[numOfPatches][];
            int[][] ids = new int[numOfPatches][];
            double[][] fromShares = new double[numOfPatches][];
            double[][] toShares = new double[numOfPatches][];
            int[][] directions = new int[numOfPatches][];
            int[][] edgeTurns = new int[numOfPatches][];
            int[][] cycles = new int[numOfPatches][];
            for (int p = 0; p < numOfPatches; p++)
            {
                PatchRegion region = plan.Regions[p];
                PatchEvaluation evaluation = plan.Evaluations[p];
                annuli[p] = evaluation.IsAnnulus;
                List<PatchPiece> pieces = region.Outer.ToList();
                List<int> pieceCycles = region.Outer.Select(piece => 0).ToList();
                if (annuli[p])
                {
                    pieces.AddRange(region.Holes[0]);
                    pieceCycles.AddRange(region.Holes[0].Select(piece => 1));
                }
                kinds[p] = pieces.Select(piece => piece.Kind).ToArray();
                ids[p] = pieces.Select(piece => piece.Id).ToArray();
                fromShares[p] = pieces.Select(piece => piece.IsCut ? 0 : getShare(piece.Id, piece.From)).ToArray();
                toShares[p] = pieces.Select(piece => piece.IsCut ? 1 : getShare(piece.Id, piece.To)).ToArray();
                directions[p] = annuli[p] ? new int[pieces.Count] : evaluation.Directions.ToArray();
                edgeTurns[p] = annuli[p] ? new int[pieces.Count] : evaluation.EdgeTurns.ToArray();
                cycles[p] = pieceCycles.ToArray();
            }
            double[] frameValues = new double[] { frame[0][0], frame[0][1], frame[0][2], frame[1][0], frame[1][1],
                                                  frame[1][2], frame[2][0], frame[2][1], frame[2][2], frame[3][0],
                                                  frame[3][1], frame[3][2] };
            double[] cutLengths = plan.Cuts.Select(cut => PatchPiece.GetDistance(graph.GetPoint(cut.Start),
                                                                                 graph.GetPoint(cut.End))).ToArray();
            double[] cutTurnsDeg = null;
            if (chart != null)
            {
                cutTurnsDeg = new double[numOfCuts];
                for (int c = 0; c < numOfCuts; c++)
                {
                    chart.Lift(unmirror(graph.GetPoint(plan.Cuts[c].Start)), unmirror(graph.GetPoint(plan.Cuts[c].End)),
                               out cutLengths[c], out cutTurnsDeg[c]);
                }
            }
            return new PatchFace(faceId, loopsEdgeIds, loopsVertexIds, frameValues, mirrored, startVertices,
                                 startEdges, startShares, endVertices, endEdges, endShares, cutLengths, annuli, kinds,
                                 ids, fromShares, toShares, directions, edgeTurns, cycles, edgeImages, chart != null,
                                 cutTurnsDeg, stripCorners, vertexAnglesDeg);
        }
        /// <summary>
        /// The loops of the face in the plane of its outer loop, each a list of the polylines of its edges, the outer
        /// loop first and counterclockwise, the holes clockwise, with the edge and vertex ids of every loop in that
        /// order: vertex k starts edge k. Null when the edges do not form loops.
        /// </summary>
        public static double[][][][] GetPlaneLoops(FeMesh mesh, VisualizationData vis, int faceId,
                                                   Dictionary<int, int[]> edgeIdVertexIds, out int[][] loopsEdgeIds,
                                                   out int[][] loopsVertexIds, out double[][] frame, out bool mirrored)
        {
            loopsEdgeIds = null;
            loopsVertexIds = null;
            frame = null;
            mirrored = false;
            List<int[]> edgeIdLoops;
            List<int[]> vertexIdLoops;
            if (!SubmapFaceDetector.GetBoundaryLoops(vis, TransfiniteFaceDetector.GetBoundaryEdgeIds(vis, faceId),
                                                     edgeIdVertexIds, out edgeIdLoops, out vertexIdLoops)) return null;
            int numOfLoops = edgeIdLoops.Count;
            if (numOfLoops == 0 || edgeIdLoops.Sum(loop => loop.Length) > PatchPartition.MaxNumOfLoopEdges) return null;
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
            // The outer loop is the one of the largest area in the plane of all points
            frame = SubmapFaceDetector.GetPlaneFrame(polylines.SelectMany(loop => loop)
                                                               .SelectMany(polyline => polyline).ToList());
            if (frame == null) return null;
            double[][] planeFrame = frame;
            double[][][][] planeLoops = polylines.Select(loop => loop.Select(polyline => polyline.Select(point =>
                SubmapFaceDetector.ToPlane(planeFrame, point)).ToArray()).ToArray()).ToArray();
            return OrderLoops(planeLoops, edgeIdLoops, vertexIdLoops, out loopsEdgeIds, out loopsVertexIds,
                              out mirrored);
        }
        /// <summary>
        /// The loops in the plane ordered and turned: the outer loop, of the largest area, first and counterclockwise,
        /// the holes clockwise, all mirrored when the outer loop runs clockwise as given.
        /// </summary>
        internal static double[][][][] OrderLoops(double[][][][] planeLoops, List<int[]> edgeIdLoops,
                                                  List<int[]> vertexIdLoops, out int[][] loopsEdgeIds,
                                                  out int[][] loopsVertexIds, out bool mirrored)
        {
            int numOfLoops = planeLoops.Length;
            double[] areas = planeLoops.Select(GetSignedArea).ToArray();
            int outer = Enumerable.Range(0, numOfLoops).OrderByDescending(l => Math.Abs(areas[l])).First();
            double sign = areas[outer] < 0 ? -1 : 1;
            mirrored = sign < 0;
            int[] order = new int[] { outer }.Concat(Enumerable.Range(0, numOfLoops).Where(l => l != outer)).ToArray();
            double[][][][] loops = new double[numOfLoops][][][];
            loopsEdgeIds = new int[numOfLoops][];
            loopsVertexIds = new int[numOfLoops][];
            for (int o = 0; o < numOfLoops; o++)
            {
                int l = order[o];
                double[][][] loop = planeLoops[l];
                int[] edgeIds = edgeIdLoops[l];
                int[] vertexIds = vertexIdLoops[l];
                if (sign < 0) loop = loop.Select(polyline => polyline.Select(p => new double[] { p[0], -p[1] })
                                                                     .ToArray()).ToArray();
                double area = sign * areas[l];
                if ((o == 0) != (area > 0))
                {
                    int n = loop.Length;
                    loop = Enumerable.Range(0, n).Select(k => loop[n - 1 - k].Reverse().ToArray()).ToArray();
                    edgeIds = Enumerable.Range(0, n).Select(k => edgeIds[n - 1 - k]).ToArray();
                    vertexIds = Enumerable.Range(0, n).Select(k => vertexIds[(n - k) % n]).ToArray();
                }
                loops[o] = loop;
                loopsEdgeIds[o] = edgeIds;
                loopsVertexIds[o] = vertexIds;
            }
            return loops;
        }
        private static double GetSignedArea(double[][][] loop)
        {
            double area = 0;
            foreach (var polyline in loop)
            {
                for (int i = 1; i < polyline.Length; i++)
                    area += polyline[i - 1][0] * polyline[i][1] - polyline[i - 1][1] * polyline[i][0];
            }
            return area / 2;
        }
    }
}
