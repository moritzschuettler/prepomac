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
using System.Text.RegularExpressions;
using CaeGlobals;
using GmshCommon;

namespace CaeMesh
{
    /// <summary>
    /// Meshes a submapped face by SubmapMapping, the structured mapping every mesher shares, the way
    /// GmshThreeBlockMesher meshes a three-sided face: gmsh supplies the nodes its edges carry, their parameters on
    /// the surface and the evaluation of the surface, and the elements gmsh meshed on the face are replaced. A grid
    /// that cannot be made or folds leaves the face as gmsh meshed it. The minimum scaled Jacobian must be at least
    /// SubmapFaceDetector.MinScaledJacobian. A NaN also fails this check. The grid of a curved surface, its rings
    /// included, is first smoothed and judged on the surface itself, in space (GmshQuadSurface.SmoothGrid).
    /// On request the grid of a plane face keeps its lattice
    /// lines straight where that gives a good grid (SubmapMapping), and at right angles where it has no round hole
    /// and its boundary nodes lie on such lines. The straight lines pass through the ring of a round hole, and only
    /// the nodes at the ring are then moved: those the ring is laid on and the inner nodes within a quarter of the
    /// elements along a side of the square of the hole, less one, from that square. A circle the ring is laid on that
    /// starts across the lines passing beside the hole is first pulled towards the hole until no quad folds
    /// (PullRingsInsideLines). The straight lines end on the
    /// ring of a hole without corners, which stays where it is laid, as the edges of the face are spaced to face its
    /// nodes (GmshShellSubmapSpacing). If the straight-grid attempt for a ring fails or
    /// gives straight lines with quality below SubmapMapping.MinStraightGridQuality, the whole grid is also tried
    /// with smoothing. Of the valid grids, the one with the higher minimum scaled Jacobian is kept, with ties
    /// keeping the first grid. An edge that turns in its middle is split at its middle node into the two logical
    /// edges of the face, so it needs an even number of elements. An edge with two turns splits into three logical
    /// edges at its quarter and three-quarter nodes, so it needs a multiple of four. The nodes of each hole are read
    /// in loop order as on the outer loop. SubmapHolePlacement uses their parameters to place each hole in the lattice;
    /// a hole for which no place is found leaves the face as gmsh meshed it. The nodes of a round hole are read around
    /// it and split from the node SubmapHolePlacement.GetRoundLoopOrder finds. A closed circular edge pinned to
    /// 4k+2 intervals uses k and k+1 on alternating sides. Otherwise the count around the hole is a multiple of four.
    /// A round hole with room beside it is meshed with a ring of elements around it: the grid is laid around a
    /// circle that lies a ring thickness outside the hole, node for node, and the ring joins the nodes of the hole to
    /// those of the circle. The nodes of the hole are then all shared by two elements, and the four corners of the
    /// square of the hole in the lattice, where five elements meet, lie on the circle and not on the hole. The ring is
    /// as thick as its elements are long along the hole, and no thicker than half of what lies between the hole and
    /// the nearest other loop of the face, a third towards a round hole, which may carry a ring of its own; where
    /// less than MinRingRoom of the element length lies there the hole is meshed without a ring. Clearance is measured
    /// between the trimmed CAD edges. If the grid with all proposed rings fails, each ring is omitted in turn.
    /// The first valid grid is kept. If single omissions fail, the bare grid is tried. With three or more proposed
    /// rings and a valid bare grid, rings are added back in loop order whenever the resulting grid passes.
    /// On a rectangular plate, a small rotated square can use a four-sided ring aligned with the plate. On a planar
    /// single-loop face, a poorly shaped quad at a convex fillet can take an inset patch tied to its original edges.
    /// A smoothed grid of a plane face whose worst corner stays below RaisedCornerQuality has its worst corners raised
    /// by moving its inner nodes.
    /// </summary>
    public static class GmshSubmapMesher
    {
        // Variables
        /// <summary>
        /// The least distance between a round hole and the other loops of its face, as a share of the length of the
        /// elements along the hole, with which the hole is meshed with a ring.
        /// </summary>
        public const double MinRingRoom = 1.5;
        private const int RingZoneDivisor = 4;
        private static readonly double[] RingPullShares = new double[] { 0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3 };
        /// <summary>
        /// The worst corner of the smoothed grid of a plane face below which its inner nodes are moved to raise it.
        /// </summary>
        private const double RaisedCornerQuality = 0.5;
        /// <summary>
        /// The corners the raising of the worst corners aims at.
        /// </summary>
        private const double TargetCornerQuality = 0.7;
        private const int NumOfRaiseSweeps = 8;
        private const int NumOfRefineRings = 2;
        private const int NumOfRelaxSweeps = 20;
        private const double InsetShare = 0.4;
        /// <summary>
        /// How far from a straight angle the vertices of a loop without corners may lie.
        /// </summary>
        public const double SmoothLoopToleranceDeg = 5;
        /// <summary>
        /// The thickest ring along a loop without corners, as a share of the radius of a bend of the loop towards the
        /// face: the ring narrows the bend by its thickness.
        /// </summary>
        public const double MaxRingRadiusShare = 0.5;
        /// <summary>
        /// The thinnest ring along a loop without corners, as a share of the mean length of its elements along the
        /// loop; a loop whose bends allow no thicker one has no ring.
        /// </summary>
        public const double MinRingThicknessShare = 0.5;
        /// <summary>
        /// The thinnest of the two rings around a round hole, as a share of the length of its elements; where the room
        /// beside the hole leaves them thinner the hole gets a single ring.
        /// </summary>
        public const double MinRingHeightShare = 1.0 / 3;
        /// <summary>
        /// How far the two rings along a loop without corners reach, as a share of the length of its elements: two full
        /// lengths push the loop past a lattice row that passes beside a bend of it, and the straight lattice lines of
        /// a filleted hole then no longer cross.
        /// </summary>
        public const double TwoRingThicknessShare = 1.5;
        private static readonly Regex LoopEdge = new Regex(@"(?<![A-Za-z])[Ee]dge(s?) (\d+)(?: and (\d+))?",
                                                           RegexOptions.Compiled);
        private static Dictionary<long, double> _edgeDistances;


        // Methods                                                                                                                  
        /// <summary>
        /// The face carries gmsh ids: its surface, its vertices and its edges, those of its holes as well. Without quads,
        /// as for a surface that is not recombined, every quad is split into two triangles. False, with the reason, when
        /// the face is left as gmsh meshed it.
        /// </summary>
        public static bool Mesh(SubmapFace face, bool quads, out string reason)
        {
            return Mesh(face, quads, out reason, false);
        }
        internal static bool Mesh(SubmapFace face, bool quads, out string reason, bool keepOrthogonal)
        {
            SubmapGrid grid;
            List<IntPtr>[][] loopTags;
            double[][][][] loopXyz;
            double[][][][] loopUv;
            int[][] gridQuads;
            double[][] innerUv;
            double[][] innerXyz;
            if (!Map(face, keepOrthogonal, out grid, out loopTags, out loopXyz, out loopUv, out gridQuads, out innerUv,
                     out innerXyz, out int[] middleNodes, out _, out reason)) return false;
            double[][] mappedUv = innerUv;
            double[][] mappedXyz = innerXyz;
            if (!grid.HasStraightLines && GmshQuadSurface.IsPlane(face.FaceId))
                RaiseWorstCorners(face.FaceId, grid, loopUv, gridQuads, middleNodes, ref innerUv, ref innerXyz);
            // The tags of the boundary nodes of all loops in loop order, and the parameters of the outer loop, which
            // tell the way the grid turns
            IntPtr[] boundaryNodeTags = new IntPtr[grid.NumberOfBoundaryNodes];
            double[][] outerUv = new double[grid.NumberOfOuterBoundaryNodes][];
            int edge = 0;
            for (int l = 0; l < loopTags.Length; l++)
            {
                for (int k = 0; k < loopTags[l].Length; k++, edge++)
                {
                    for (int i = 0; i < grid.EdgeCounts[edge]; i++)
                    {
                        int nodeId = grid.GetBoundaryNodeId(edge, i);
                        boundaryNodeTags[nodeId] = loopTags[l][k][i];
                        if (l == 0) outerUv[nodeId] = loopUv[l][k][i];
                    }
                }
            }
            // A grid whose raised corners do not follow the curves inside the face is tried as it was mapped
            IntPtr[] followedTags = boundaryNodeTags;
            int[][] followedQuads = gridQuads;
            if (!GmshInternalEdgeGrid.TryFollow(face.FaceId, ref followedTags, ref followedQuads, ref innerUv,
                                                ref innerXyz, out reason))
            {
                if (ReferenceEquals(innerUv, mappedUv)) return false;
                innerUv = mappedUv;
                innerXyz = mappedXyz;
                followedTags = boundaryNodeTags;
                followedQuads = gridQuads;
                if (!GmshInternalEdgeGrid.TryFollow(face.FaceId, ref followedTags, ref followedQuads, ref innerUv,
                                                    ref innerXyz, out reason)) return false;
            }
            boundaryNodeTags = followedTags;
            gridQuads = followedQuads;
            GmshThreeBlockMesher.ReplaceSurfaceMesh(face.FaceId, boundaryNodeTags, outerUv, gridQuads, innerUv,
                                                    innerXyz, quads);
            return true;
        }
        /// <summary>
        /// Whether the grid of the face, which carries gmsh ids and whose edges gmsh has meshed, would be kept, and its
        /// worst scaled Jacobian of a quad corner in space against the normal of the surface, at a pole against the
        /// normal of its own quad, as GmshLensMesher judges a lens grid. Nothing is written into the surface.
        /// </summary>
        public static bool Evaluate(SubmapFace face, out double minScaledJacobian, out string reason)
        {
            return Evaluate(face, out minScaledJacobian, out reason, false);
        }
        internal static bool Evaluate(SubmapFace face, out double minScaledJacobian, out string reason,
                                      bool keepOrthogonal)
        {
            return Evaluate(face, out minScaledJacobian, out reason, keepOrthogonal, out _);
        }
        internal static bool Evaluate(SubmapFace face, out double minScaledJacobian, out string reason,
                                      bool keepOrthogonal, out bool hasStraightLines)
        {
            return Evaluate(face, out minScaledJacobian, out reason, keepOrthogonal, out hasStraightLines, out _, out _);
        }
        /// <summary>
        /// Evaluate, with the mean sine of the corners of the quads in space, which tells a grid sheared throughout
        /// from one sheared at its worst corner only, and the ratio of the largest quad to the smallest by their
        /// areas, the square of how much longer the largest elements are.
        /// </summary>
        internal static bool Evaluate(SubmapFace face, out double minScaledJacobian, out string reason,
                                      bool keepOrthogonal, out bool hasStraightLines, out double meanCornerSine,
                                      out double areaRatio)
        {
            return Evaluate(face, out minScaledJacobian, out reason, keepOrthogonal, out hasStraightLines,
                            out meanCornerSine, out areaRatio, out _);
        }
        /// <summary>
        /// Evaluate, with whether a corner of the grid on a fine convex arc had to be meshed again
        /// (RefineFilletCorners).
        /// </summary>
        internal static bool Evaluate(SubmapFace face, out double minScaledJacobian, out string reason,
                                      out bool refinedCorners)
        {
            return Evaluate(face, out minScaledJacobian, out reason, false, out _, out _, out _, out refinedCorners);
        }
        private static bool Evaluate(SubmapFace face, out double minScaledJacobian, out string reason,
                                     bool keepOrthogonal, out bool hasStraightLines, out double meanCornerSine,
                                     out double areaRatio, out bool refinedCorners)
        {
            refinedCorners = false;
            minScaledJacobian = double.NaN;
            meanCornerSine = 0;
            areaRatio = double.PositiveInfinity;
            hasStraightLines = false;
            SubmapGrid grid;
            List<IntPtr>[][] loopTags;
            double[][][][] loopXyz;
            double[][][][] loopUv;
            int[][] gridQuads;
            double[][] innerUv;
            double[][] innerXyz;
            if (!Map(face, keepOrthogonal, out grid, out loopTags, out loopXyz, out loopUv, out gridQuads, out innerUv,
                     out innerXyz, out _, out refinedCorners, out reason)) return false;
            hasStraightLines = grid.HasStraightLines;
            // The inner nodes are keyed by negative tags, which no node of gmsh carries
            IntPtr[] nodeTags = new IntPtr[grid.NumberOfBoundaryNodes + innerUv.Length];
            Dictionary<IntPtr, double[]> tagXyz = new Dictionary<IntPtr, double[]>();
            Dictionary<IntPtr, double[]> tagUv = new Dictionary<IntPtr, double[]>();
            List<double[]> cornerXyz = new List<double[]>();
            int edge = 0;
            for (int l = 0; l < loopTags.Length; l++)
            {
                for (int k = 0; k < loopTags[l].Length; k++, edge++)
                {
                    cornerXyz.Add(loopXyz[l][k][0]);
                    for (int i = 0; i < grid.EdgeCounts[edge]; i++)
                    {
                        int nodeId = grid.GetBoundaryNodeId(edge, i);
                        nodeTags[nodeId] = loopTags[l][k][i];
                        tagXyz[nodeTags[nodeId]] = loopXyz[l][k][i];
                        tagUv[nodeTags[nodeId]] = loopUv[l][k][i];
                    }
                }
            }
            for (int n = 0; n < innerUv.Length; n++)
            {
                IntPtr tag = new IntPtr(-1 - n);
                nodeTags[grid.NumberOfBoundaryNodes + n] = tag;
                tagXyz[tag] = innerXyz[n];
                tagUv[tag] = innerUv[n];
            }
            IntPtr[] quadNodeTags = gridQuads.SelectMany(quad => quad.Select(nodeId => nodeTags[nodeId])).ToArray();
            int numOfFoldedQuads;
            minScaledJacobian = GmshSeamGridMesher.GetMinScaledJacobian(face.FaceId, quadNodeTags, tagXyz, tagUv,
                                                                        GetPoleTags(face.FaceId, loopTags, cornerXyz),
                                                                        out numOfFoldedQuads);
            if (numOfFoldedQuads > 0)
            {
                reason = numOfFoldedQuads + " of the " + gridQuads.Length + " quads of its grid fold in space";
                return false;
            }
            double minArea = double.MaxValue;
            double maxArea = 0;
            for (int q = 0; q < gridQuads.Length; q++)
            {
                double[][] corners = gridQuads[q].Select(nodeId => tagXyz[nodeTags[nodeId]]).ToArray();
                double area = 0;
                for (int c = 0; c < 4; c++)
                {
                    double[] p = corners[c];
                    double[] u = Subtract(corners[(c + 1) % 4], p);
                    double[] v = Subtract(corners[(c + 3) % 4], p);
                    double cross = Length(Cross(u, v));
                    meanCornerSine += cross / (Length(u) * Length(v)) / (4 * gridQuads.Length);
                    area += 0.25 * cross;
                }
                minArea = Math.Min(minArea, area);
                maxArea = Math.Max(maxArea, area);
            }
            if (minArea > 0) areaRatio = maxArea / minArea;
            return true;
        }
        private static double[] Subtract(double[] a, double[] b)
        {
            return new double[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        }
        private static double[] Cross(double[] a, double[] b)
        {
            return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
        private static double Length(double[] a)
        {
            return Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
        }
        /// <summary>
        /// The tags of the nodes at the start of the logical edges, cornerXyz, that are poles of the surface.
        /// </summary>
        private static HashSet<IntPtr> GetPoleTags(int surfaceId, List<IntPtr>[][] loopTags, List<double[]> cornerXyz)
        {
            HashSet<IntPtr> poleTags = new HashSet<IntPtr>();
            double[] low = new double[] { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] high = new double[] { double.MinValue, double.MinValue, double.MinValue };
            foreach (var point in cornerXyz)
            {
                for (int c = 0; c < 3; c++)
                {
                    low[c] = Math.Min(low[c], point[c]);
                    high[c] = Math.Max(high[c], point[c]);
                }
            }
            double size = GmshPoleChart.GetDistance(low, high);
            int p;
            double poleV;
            double farV;
            int corner = 0;
            for (int l = 0; l < loopTags.Length; l++)
            {
                for (int k = 0; k < loopTags[l].Length; k++, corner++)
                {
                    if (GmshPoleChart.FindPole(surfaceId, cornerXyz[corner], size, out p, out poleV, out farV))
                        poleTags.Add(loopTags[l][k][0]);
                }
            }
            return poleTags;
        }
        /// <summary>
        /// The grid of the face on the nodes gmsh meshed on its edges, with the tags, coordinates and parameters of the
        /// nodes of its logical edges loop by loop. False, with the reason, when the grid cannot be made, folds or has
        /// a quad corner below SubmapFaceDetector.MinScaledJacobian. The quads and the inner nodes are those of the
        /// grid, and with a ring around a round hole those of the ring as well: the boundary nodes of the grid along
        /// the hole are the nodes of the hole, and the nodes of the circle the grid is laid around are inner nodes that
        /// follow those of the grid.
        /// </summary>
        private static bool Map(SubmapFace face, bool keepOrthogonal, out SubmapGrid grid,
                                out List<IntPtr>[][] loopTags, out double[][][][] loopXyz,
                                out double[][][][] loopUv, out int[][] quads, out double[][] innerUv,
                                out double[][] innerXyz, out int[] middleNodes, out bool refinedCorners,
                                out string reason)
        {
            middleNodes = null;
            refinedCorners = false;
            grid = null;
            quads = null;
            innerUv = null;
            innerXyz = null;
            // A run of edges that turns on a curve is followed by two rows of quads (GmshArcStrip)
            reason = null;
            if (face.Loops.Length == 1 && face.GetArcStrips().Count > 0 &&
                GmshQuadSurface.IsPlane(face.FaceId) &&
                GetLogicalEdgeNodes(face.FaceId, face, out var stripTags, out var stripXyz, out var stripUv, out _) &&
                GmshArcStrip.TryMap(face, face.LogicalEdgeDirections, stripXyz.ToArray(), stripUv.ToArray(),
                                    out grid, out quads, out innerUv, out innerXyz, out _, out middleNodes))
            {
                loopTags = new List<IntPtr>[][] { stripTags.ToArray() };
                loopXyz = new double[][][][] { stripXyz.ToArray() };
                loopUv = new double[][][][] { stripUv.ToArray() };
                return true;
            }
            grid = null;
            quads = null;
            innerUv = null;
            innerXyz = null;
            middleNodes = null;
            bool placed = TryPlaceHoles(face, out var tags, out var xyz, out var uv, out _, out int[][] holeOffsets, out reason);
            loopTags = tags;
            loopXyz = xyz;
            loopUv = uv;
            if (!placed) return false;
            SubmapFace[] loops = face.Loops;
            int[][] loopDirections = face.LoopLogicalEdgeDirections;
            bool curved = !GmshQuadSurface.IsPlane(face.FaceId);
            bool keepStraight = keepOrthogonal && !curved;
            keepOrthogonal = keepStraight && loops.All(loop => !loop.IsRound);
            GetRingLoops(face.FaceId, loops, xyz, uv, out var ringXyz, out var ringUv, out double[] ringSplits);
            bool[] rings = new bool[loops.Length];
            for (int l = 0; l < loops.Length; l++) rings[l] = !ReferenceEquals(ringUv[l], uv[l]);
            //
            (SubmapGrid Grid, int[][] Quads, double[][] Uv, double[][] Xyz, double Quality, int[] Middles,
            bool Refined) selected =
                default;
            string failure = null;
            bool TryRings()
            {
                double[][][][] gridXyz = (double[][][][])xyz.Clone();
                double[][][][] gridUv = (double[][][][])uv.Clone();
                for (int l = 0; l < rings.Length; l++)
                {
                    if (!rings[l]) continue;
                    gridXyz[l] = ringXyz[l];
                    gridUv[l] = ringUv[l];
                }
                var candidate = MapGrid(face, loopDirections, holeOffsets, tags, xyz, uv, gridXyz, gridUv, rings,
                                        ringSplits, curved, keepOrthogonal, keepStraight, out string trialReason);
                if (keepStraight && rings.Contains(true) && (candidate.Grid == null ||
                    (candidate.Grid.HasStraightLines && candidate.Quality < SubmapMapping.MinStraightGridQuality)))
                {
                    var smoothed = MapGrid(face, loopDirections, holeOffsets, tags, xyz, uv, gridXyz, gridUv, rings,
                                           ringSplits, curved, false, false, out trialReason);
                    if (smoothed.Grid != null && (candidate.Grid == null || smoothed.Quality > candidate.Quality))
                        candidate = smoothed;
                }
                if (candidate.Grid != null) selected = candidate;
                else if (failure == null) failure = trialReason;
                return candidate.Grid != null;
            }
            if (!TryRingChoices(rings, TryRings))
            {
                reason = failure;
                return false;
            }
            grid = selected.Grid;
            quads = selected.Quads;
            innerUv = selected.Uv;
            innerXyz = selected.Xyz;
            middleNodes = selected.Middles;
            refinedCorners = selected.Refined;
            return true;
        }
        // First try omitting just one ring. If several must be omitted, start with the bare grid and put back
        // each ring the face can carry. A failed trial never replaces the last accepted grid.
        private static bool TryRingChoices(bool[] rings, Func<bool> tryGrid)
        {
            if (tryGrid()) return true;
            int[] proposed = Enumerable.Range(0, rings.Length).Where(l => rings[l]).ToArray();
            foreach (int l in proposed)
            {
                rings[l] = false;
                if (tryGrid()) return true;
                rings[l] = true;
            }
            if (proposed.Length < 2) return false;
            Array.Clear(rings, 0, rings.Length);
            if (!tryGrid()) return false;
            if (proposed.Length > 2)
            {
                foreach (int l in proposed)
                {
                    rings[l] = true;
                    if (!tryGrid()) rings[l] = false;
                }
            }
            return true;
        }
        private static (SubmapGrid Grid, int[][] Quads, double[][] Uv, double[][] Xyz, double Quality, int[] Middles,
            bool Refined)
            MapGrid(SubmapFace face, int[][] loopDirections, int[][] holeOffsets, List<IntPtr>[][] loopTags,
                    double[][][][] loopXyz, double[][][][] loopUv, double[][][][] gridXyz, double[][][][] gridUv,
                    bool[] ringLoops, double[] ringSplits, bool curved, bool keepOrthogonal, bool keepStraight,
                    out string reason)
        {
            reason = null;
            int surfaceId = face.FaceId;
            bool[] fixedRings = ringLoops.Select((ring, l) => ring && l > 0 && !face.Loops[l].IsRound &&
                                                              IsSmoothLoop(face.Loops[l])).ToArray();
            bool[] freeLoops = ringLoops.Select((ring, l) => ring && !fixedRings[l]).ToArray();
            SubmapGrid grid;
            try
            {
                grid = SubmapMapping.Map(loopDirections, gridUv, gridXyz, holeOffsets, uv =>
                {
                    Gmsh.Model.GetValue(2, surfaceId, uv, out double[] coor);
                    return coor;
                }, keepOrthogonal, keepStraight, freeLoops);
            }
            catch (CaeException ex)
            {
                reason = NameLoopEdges(face, ex.Message);
                return default;
            }
            int numOfFoldedQuads = grid.NumberOfFoldedQuads;
            double minScaledJacobian = grid.MinScaledJacobian;
            AddRings(surfaceId, grid, loopXyz, loopUv, gridXyz, gridUv, fixedRings, ringSplits, out int[][] quads,
                     out double[][] innerUv, out double[][] innerXyz, out int[] middleNodes, ref numOfFoldedQuads,
                     ref minScaledJacobian);
            bool refined = !curved && numOfFoldedQuads == 0 &&
                           minScaledJacobian < SubmapFaceDetector.MinScaledJacobian &&
                           RefineFilletCorners(face, grid, loopUv, loopXyz, ref quads, ref innerUv, ref innerXyz,
                                               middleNodes, ref minScaledJacobian);
            // The grid of a curved surface, with its rings, is smoothed and judged on the surface itself; a pole of the
            // surface at a corner has no normal there
            if (curved)
            {
                HashSet<IntPtr> poleTags = GetPoleTags(surfaceId, loopTags, loopXyz.SelectMany(loop => loop)
                                                                                   .Select(side => side[0]).ToList());
                HashSet<int> poleNodes = new HashSet<int>();
                double[][] boundaryXyz = new double[grid.NumberOfBoundaryNodes][];
                double[][] boundaryUv = new double[grid.NumberOfBoundaryNodes][];
                int edge = 0;
                for (int l = 0; l < loopUv.Length; l++)
                {
                    for (int k = 0; k < loopUv[l].Length; k++, edge++)
                    {
                        if (poleTags.Contains(loopTags[l][k][0])) poleNodes.Add(grid.GetBoundaryNodeId(edge, 0));
                        for (int i = 0; i < grid.EdgeCounts[edge]; i++)
                        {
                            boundaryXyz[grid.GetBoundaryNodeId(edge, i)] = loopXyz[l][k][i];
                            boundaryUv[grid.GetBoundaryNodeId(edge, i)] = loopUv[l][k][i];
                        }
                    }
                }
                innerXyz = (double[][])innerXyz.Clone();
                innerUv = (double[][])innerUv.Clone();
                GmshQuadSurface.SmoothGrid(surfaceId, boundaryXyz, boundaryUv, innerXyz, innerUv, quads, poleNodes,
                                           ref numOfFoldedQuads, ref minScaledJacobian);
            }
            if (numOfFoldedQuads > 0)
            {
                reason = numOfFoldedQuads + " of the " + quads.Length + " quads of its grid fold";
                return default;
            }
            if (!(minScaledJacobian >= SubmapFaceDetector.MinScaledJacobian))
            {
                reason = "its grid has a quad corner of the scaled Jacobian " + Math.Round(minScaledJacobian, 3) +
                         ", below " + SubmapFaceDetector.MinScaledJacobian;
                return default;
            }
            return (grid, quads, innerUv, innerXyz, minScaledJacobian, middleNodes, refined);
        }
        /// <summary>
        /// Raises the worst corners of the kept grid of a plane face that ends below RaisedCornerQuality by moving its
        /// inner nodes in the parameter plane towards TargetCornerQuality, its boundary held, and keeps the moved grid
        /// only when its worst corner rose and nothing folds. It runs after the grid is chosen and accepted, so that no
        /// choice between grids or fallback to another mesher sees the raised corners. The middle nodes of two rings
        /// stay where they are: a corner measure moves them onto the nodes of the loop, as a short edge costs no angle.
        /// </summary>
        private static void RaiseWorstCorners(int surfaceId, SubmapGrid grid, double[][][][] loopUv, int[][] quads,
                                              int[] middleNodes, ref double[][] innerUv, ref double[][] innerXyz)
        {
            int numOfBoundaryNodes = grid.NumberOfBoundaryNodes;
            double[][] points = new double[numOfBoundaryNodes + innerUv.Length][];
            int edge = 0;
            for (int l = 0; l < loopUv.Length; l++)
            {
                for (int k = 0; k < loopUv[l].Length; k++, edge++)
                {
                    for (int i = 0; i < grid.EdgeCounts[edge]; i++)
                        points[grid.GetBoundaryNodeId(edge, i)] = (double[])loopUv[l][k][i].Clone();
                }
            }
            if (points.Take(numOfBoundaryNodes).Any(point => point == null)) return;
            for (int n = 0; n < innerUv.Length; n++) points[numOfBoundaryNodes + n] = (double[])innerUv[n].Clone();
            double orientation = QuadSmoothing.GetMinScaledJacobian(points, quads, 1) >=
                                 QuadSmoothing.GetMinScaledJacobian(points, quads, -1) ? 1 : -1;
            double before = QuadSmoothing.GetMinScaledJacobian(points, quads, orientation);
            if (!(before < RaisedCornerQuality) || QuadSmoothing.CountFoldedElements(points, quads, orientation) > 0)
                return;
            HashSet<int> heldNodes = new HashSet<int>(middleNodes ?? new int[0]);
            int[] innerNodes = Enumerable.Range(numOfBoundaryNodes, innerUv.Length).Where(n => !heldNodes.Contains(n))
                                         .ToArray();
            double after = QuadSmoothing.SmoothRegion(points, quads, innerNodes, orientation, NumOfRaiseSweeps,
                                                      TargetCornerQuality);
            if (!(after > before) || QuadSmoothing.CountFoldedElements(points, quads, orientation) > 0) return;
            double[][] movedUv = Enumerable.Range(numOfBoundaryNodes, innerUv.Length).Select(n => points[n]).ToArray();
            double[][] movedXyz = new double[movedUv.Length][];
            for (int n = 0; n < movedUv.Length; n++)
            {
                Gmsh.Model.GetValue(2, surfaceId, movedUv[n], out double[] coor);
                movedXyz[n] = coor;
            }
            innerUv = movedUv;
            innerXyz = movedXyz;
        }
        // A fine convex arc turns at its middle in the lattice. Both boundary chords there belong to one quad, its
        // corner on the arc nearly straight. The quad is merged with the three others around its inner corner, and the
        // block of four is meshed again with six quads, in which each node of the arc has a line of its own going
        // inwards; where the block is not one of four quads, a four-sided patch is inserted inside the cell instead.
        // The inner nodes of NumOfRefineRings rings of quads around are then moved. The arc may be one of the outer
        // loop of a face with holes, as the end of an eye around its slot
        private static bool RefineFilletCorners(SubmapFace face, SubmapGrid grid, double[][][][] loopUv,
                                                double[][][][] loopXyz, ref int[][] quads, ref double[][] innerUv,
                                                ref double[][] innerXyz, int[] middleNodes, ref double quality)
        {
            HashSet<int> corners = new HashSet<int>();
            int side = 0;
            for (int k = 0; k < face.EdgeIds.Length; k++)
            {
                int turn = face.GetEdgeTurn(k);
                for (int j = 1; j <= turn; j++) corners.Add(grid.GetBoundaryNodeId(side + j, 0));
                side += 1 + Math.Abs(turn);
            }
            if (corners.Count == 0) return false;
            int numOfBoundaryNodes = grid.NumberOfBoundaryNodes;
            // The boundary nodes are numbered loop by loop, the outer loop first, each edge without its last node
            double[][] boundaryUv = loopUv.SelectMany(loop => loop).SelectMany(edge => edge.Take(edge.Length - 1)).ToArray();
            if (boundaryUv.Length != numOfBoundaryNodes) return false;
            double[] frame = ThreeBlockMapping.GetMetricFrame(loopUv[0], loopXyz[0]);
            double[][] points = boundaryUv.Concat(innerUv).Select(point => ThreeBlockMapping.ToFrame(frame, point))
                                          .ToArray();
            double orientation = Math.Sign(ThreeBlockMapping.GetSignedArea(points, grid.NumberOfOuterBoundaryNodes));
            List<int[]> poorCorners = new List<int[]>();
            for (int q = 0; q < quads.Length; q++)
            {
                for (int c = 0; c < 4; c++)
                {
                    if (corners.Contains(quads[q][c]) && QuadSmoothing.GetElementScaledJacobian(points, quads[q], c,
                        orientation) < SubmapFaceDetector.MinScaledJacobian) poorCorners.Add(new int[] { q, c });
                }
            }
            if (poorCorners.Count == 0) return false;
            HashSet<int> heldNodes = new HashSet<int>(middleNodes ?? new int[0]);
            int[][] candidate;
            double[][] candidatePoints;
            int[] seedNodes;
            double minimum = -1;
            if (TryRemeshFilletBlocks(quads, poorCorners, numOfBoundaryNodes, heldNodes, points, out candidate,
                                      out candidatePoints, out seedNodes))
                minimum = SmoothRefinedRegion(candidate, candidatePoints, seedNodes, numOfBoundaryNodes, heldNodes,
                                              orientation, out seedNodes);
            if (!(minimum >= SubmapFaceDetector.MinScaledJacobian))
            {
                SplitFilletCells(quads, poorCorners, points, out candidate, out candidatePoints, out seedNodes);
                minimum = SmoothRefinedRegion(candidate, candidatePoints, seedNodes, numOfBoundaryNodes, heldNodes,
                                              orientation, out seedNodes);
            }
            if (!(minimum >= SubmapFaceDetector.MinScaledJacobian)) return false;
            double[][] newUv = new double[candidatePoints.Length - numOfBoundaryNodes][];
            double[][] newXyz = new double[newUv.Length][];
            Array.Copy(innerUv, newUv, innerUv.Length);
            Array.Copy(innerXyz, newXyz, innerXyz.Length);
            HashSet<int> placedNodes = new HashSet<int>(seedNodes);
            placedNodes.UnionWith(Enumerable.Range(numOfBoundaryNodes + innerUv.Length, newUv.Length - innerUv.Length));
            foreach (int node in placedNodes)
            {
                double[] nodeUv = ThreeBlockMapping.FromFrame(frame, candidatePoints[node]);
                Gmsh.Model.GetValue(2, face.FaceId, nodeUv, out double[] coor);
                newUv[node - numOfBoundaryNodes] = nodeUv;
                newXyz[node - numOfBoundaryNodes] = coor;
            }
            quads = candidate;
            innerUv = newUv;
            innerXyz = newXyz;
            quality = minimum;
            return true;
        }
        // The quad of a poor corner B on the arc, B2, I and B1 in its order, and the quads around its inner corner I,
        // B1 I X1 Y1 along the arc before it, I B2 Y2 X2 after it and X1 I X2 Z inside, are meshed again as Y1 B1 m1 X1,
        // B1 B m2 m1, B B2 m3 m2, B2 Y2 X2 m3, X1 m1 m2 Z and Z m2 m3 X2: B, B1 and B2 then each have two quads, and
        // the irregular nodes m1, m3 and Z lie inside. The node m2 takes the place of I
        private static bool TryRemeshFilletBlocks(int[][] quads, List<int[]> poorCorners, int numOfBoundaryNodes,
                                                  HashSet<int> heldNodes, double[][] points, out int[][] candidate,
                                                  out double[][] candidatePoints, out int[] seedNodes)
        {
            candidate = null;
            candidatePoints = null;
            seedNodes = null;
            Dictionary<int, List<int>> nodeQuads = new Dictionary<int, List<int>>();
            for (int q = 0; q < quads.Length; q++)
            {
                foreach (int node in quads[q])
                {
                    if (!nodeQuads.TryGetValue(node, out List<int> list)) nodeQuads.Add(node, list = new List<int>());
                    list.Add(q);
                }
            }
            List<double[]> newPoints = new List<double[]>(points);
            List<int[]> cells = new List<int[]>();
            List<int> seeds = new List<int>();
            HashSet<int> replaced = new HashSet<int>();
            foreach (int[] poorCorner in poorCorners)
            {
                int[] cell = quads[poorCorner[0]];
                int c = poorCorner[1];
                int b = cell[c];
                int b2 = cell[(c + 1) % 4];
                int i = cell[(c + 2) % 4];
                int b1 = cell[(c + 3) % 4];
                if (i < numOfBoundaryNodes || heldNodes.Contains(i) || nodeQuads[i].Count != 4) return false;
                int[] around = nodeQuads[i].Where(q => q != poorCorner[0]).ToArray();
                int[] before = around.Select(q => quads[q]).FirstOrDefault(quad => FollowsInQuad(quad, b1, i));
                int[] after = around.Select(q => quads[q]).FirstOrDefault(quad => FollowsInQuad(quad, i, b2));
                if (before == null || after == null) return false;
                int x1 = NextInQuad(before, i);
                int y1 = NextInQuad(before, x1);
                int y2 = NextInQuad(after, b2);
                int x2 = NextInQuad(after, y2);
                int[] inside = around.Select(q => quads[q]).FirstOrDefault(quad => quad != before && quad != after);
                if (inside == null || !FollowsInQuad(inside, x1, i) || !FollowsInQuad(inside, i, x2)) return false;
                int z = NextInQuad(inside, x2);
                foreach (int q in nodeQuads[i])
                    if (!replaced.Add(q)) return false;
                int m1 = newPoints.Count;
                int m3 = m1 + 1;
                int m2 = i;
                newPoints.Add(Interpolate(points[i], points[b1], InsetShare));
                newPoints.Add(Interpolate(points[i], points[b2], InsetShare));
                newPoints[m2] = Interpolate(points[i], points[b], InsetShare);
                cells.Add(new int[] { y1, b1, m1, x1 });
                cells.Add(new int[] { b1, b, m2, m1 });
                cells.Add(new int[] { b, b2, m3, m2 });
                cells.Add(new int[] { b2, y2, x2, m3 });
                cells.Add(new int[] { x1, m1, m2, z });
                cells.Add(new int[] { z, m2, m3, x2 });
                seeds.AddRange(new int[] { m1, m2, m3 });
            }
            candidate = quads.Where((quad, q) => !replaced.Contains(q)).Concat(cells).ToArray();
            if (candidate.Any(quad => quad.Distinct().Count() != 4)) return false;
            candidatePoints = newPoints.ToArray();
            seedNodes = seeds.ToArray();
            return true;
        }
        // A four-sided patch inside the quad of each poor corner, a fifth of the way in from each of its corners
        private static void SplitFilletCells(int[][] quads, List<int[]> poorCorners, double[][] points,
                                             out int[][] candidate, out double[][] candidatePoints,
                                             out int[] seedNodes)
        {
            HashSet<int> refined = new HashSet<int>(poorCorners.Select(poorCorner => poorCorner[0]));
            List<double[]> newPoints = new List<double[]>(points);
            List<int[]> cells = new List<int[]>();
            List<int> seeds = new List<int>();
            for (int q = 0; q < quads.Length; q++)
            {
                int[] quad = quads[q];
                if (!refined.Contains(q))
                {
                    cells.Add(quad);
                    continue;
                }
                int first = newPoints.Count;
                for (int c = 0; c < 4; c++)
                {
                    int next = (c + 1) % 4;
                    newPoints.Add(InsetCorner(points, quad, c));
                    seeds.Add(first + c);
                    cells.Add(new int[] { quad[c], quad[next], first + next, first + c });
                }
                cells.Add(new int[] { first, first + 1, first + 2, first + 3 });
            }
            candidate = cells.ToArray();
            candidatePoints = newPoints.ToArray();
            seedNodes = seeds.ToArray();
        }
        // The inner nodes of NumOfRefineRings rings of quads around the seed nodes, none held, are relaxed towards the
        // mean of their neighbours and their worst corners raised; the moved nodes are kept when nothing folds and no
        // corner is below the limit, otherwise the points as they were. Returns the worst scaled Jacobian of the kept
        // points, with the nodes that were moved
        private static double SmoothRefinedRegion(int[][] candidate, double[][] candidatePoints, int[] seedNodes,
                                                  int numOfBoundaryNodes, HashSet<int> heldNodes, double orientation,
                                                  out int[] movedNodes)
        {
            HashSet<int> region = new HashSet<int>(seedNodes);
            for (int ring = 0; ring < NumOfRefineRings; ring++)
                region.UnionWith(candidate.Where(cell => cell.Any(region.Contains)).SelectMany(cell => cell).ToArray());
            int[] freeNodes = region.Where(n => n >= numOfBoundaryNodes && !heldNodes.Contains(n)).ToArray();
            double[][] movedPoints = QuadSmoothing.CopyPoints(candidatePoints);
            RelaxRegion(movedPoints, candidate, freeNodes);
            double moved = QuadSmoothing.SmoothRegion(movedPoints, candidate, freeNodes, orientation, NumOfRaiseSweeps,
                                                      TargetCornerQuality);
            if (moved >= SubmapFaceDetector.MinScaledJacobian &&
                QuadSmoothing.CountFoldedElements(movedPoints, candidate, orientation) == 0)
            {
                Array.Copy(movedPoints, candidatePoints, movedPoints.Length);
                movedNodes = freeNodes;
                return moved;
            }
            movedNodes = new int[0];
            if (QuadSmoothing.CountFoldedElements(candidatePoints, candidate, orientation) > 0) return -1;
            return QuadSmoothing.GetMinScaledJacobian(candidatePoints, candidate, orientation);
        }
        private static bool FollowsInQuad(int[] quad, int node, int next)
        {
            int index = Array.IndexOf(quad, node);
            return index >= 0 && quad[(index + 1) % 4] == next;
        }
        private static int NextInQuad(int[] quad, int node)
        {
            return quad[(Array.IndexOf(quad, node) + 1) % 4];
        }
        private static double[] Interpolate(double[] from, double[] to, double share)
        {
            return new double[] { from[0] + share * (to[0] - from[0]), from[1] + share * (to[1] - from[1]) };
        }
        // Each free node moved to the mean of the nodes it shares an edge with, for NumOfRelaxSweeps sweeps
        private static void RelaxRegion(double[][] points, int[][] quads, int[] freeNodes)
        {
            HashSet<int> free = new HashSet<int>(freeNodes);
            Dictionary<int, HashSet<int>> neighbours = freeNodes.ToDictionary(n => n, n => new HashSet<int>());
            foreach (int[] quad in quads)
            {
                for (int c = 0; c < 4; c++)
                {
                    if (!free.Contains(quad[c])) continue;
                    neighbours[quad[c]].Add(quad[(c + 1) % 4]);
                    neighbours[quad[c]].Add(quad[(c + 3) % 4]);
                }
            }
            for (int sweep = 0; sweep < NumOfRelaxSweeps; sweep++)
            {
                foreach (int node in freeNodes)
                {
                    double[] mean = new double[2];
                    foreach (int neighbour in neighbours[node])
                    {
                        mean[0] += points[neighbour][0];
                        mean[1] += points[neighbour][1];
                    }
                    points[node] = new double[] { mean[0] / neighbours[node].Count, mean[1] / neighbours[node].Count };
                }
            }
        }
        private static double[] InsetCorner(double[][] values, int[] quad, int corner)
        {
            // The bilinear cell at one fifth of the distance along both logical directions.
            double[] value = new double[values[quad[corner]].Length];
            for (int d = 0; d < value.Length; d++)
                value[d] = (16 * values[quad[corner]][d] + 4 * (values[quad[(corner + 1) % 4]][d] +
                            values[quad[(corner + 3) % 4]][d]) + values[quad[(corner + 2) % 4]][d]) / 25;
            return value;
        }
        /// <summary>
        /// The number of elements a round hole of the radius aims at, given the number its edges are meshed with and
        /// the room beside it: with a ring around the hole the grid meets the circle a ring thickness outside it,
        /// which is longer, so the hole takes as many elements as keep those of that circle at elementSize, the
        /// length of the elements the grid beside the hole is made of. With sized = 2 pi radius / elementSize the
        /// two rings, each as thick as its elements are long (GetRingLoops), give n = sized (1 + 2 pi / n)^2, and
        /// where they would be thicker than half of the room, the thickest there is, n = sized (1 + room / (2 radius)).
        /// Never fewer than the hole is meshed with, which its curvature may have raised already, and that number where
        /// the room is less than MinRingRoom of elementSize: the rows more elements on the hole ask of the grid are
        /// then worse than the longer elements.
        /// </summary>
        public static double GetRingedNumberOfElements(int numOfElements, double radius, double room,
                                                       double elementSize)
        {
            if (!(elementSize > 0) || room < MinRingRoom * elementSize) return numOfElements;
            double sized = 2 * Math.PI * radius / elementSize;
            double low = sized;
            double high = 4 * sized + 64;
            for (int i = 0; i < 60; i++)
            {
                double middle = 0.5 * (low + high);
                double growth = 1 + 2 * Math.PI / middle;
                if (sized * growth * growth > middle) low = middle;
                else high = middle;
            }
            double ringed = low;
            double thickness = radius * (Math.Pow(1 + 2 * Math.PI / ringed, 2) - 1);
            if (thickness > 0.5 * room) ringed = sized * (1 + 0.5 * room / radius);
            return Math.Max(numOfElements, ringed);
        }
        // OCC measures between the trimmed edges, including their ends, independently of the boundary mesh.
        internal static double GetRingRoom(SubmapFace[] loops, int hole)
        {
            double room = double.MaxValue;
            // Across an outer loop without corners its ring lies on both sides; the ring of a hole lies outside it
            if (hole == 0 && IsSmoothLoop(loops[hole]))
            {
                int[] edgeIds = loops[hole].EdgeIds;
                int n = edgeIds.Length;
                for (int a = 0; a < n; a++)
                {
                    for (int b = a + 2; b < n; b++)
                    {
                        if (a == 0 && b == n - 1) continue;
                        double distance = GetEdgeDistance(edgeIds[a], edgeIds[b]);
                        if (!(distance >= 0) || double.IsInfinity(distance)) return 0;
                        room = Math.Min(room, 0.5 * distance);
                    }
                }
            }
            foreach (int edgeId in loops[hole].EdgeIds)
            {
                for (int l = 0; l < loops.Length; l++)
                {
                    if (l == hole) continue;
                    double share = loops[l].IsRound || (l > 0 && IsSmoothLoop(loops[l])) ? 2.0 / 3 : 1;
                    foreach (int otherEdgeId in loops[l].EdgeIds)
                    {
                        double distance = GetEdgeDistance(edgeId, otherEdgeId);
                        if (!(distance >= 0) || double.IsInfinity(distance)) return 0;
                        room = Math.Min(room, share * distance);
                    }
                }
            }
            return room;
        }
        /// <summary>
        /// The distance OCC measures from one edge to another. While KeepEdgeDistances has them kept, a distance is
        /// measured once: the counts, the trial grids and the spacing of a face all ask for the room of its holes, and
        /// OCC takes its time over every pair of edges.
        /// </summary>
        private static double GetEdgeDistance(int edgeId, int otherEdgeId)
        {
            double distance;
            if (_edgeDistances == null)
            {
                Gmsh.Model.OCC.GetDistance(1, edgeId, 1, otherEdgeId, out distance);
                return distance;
            }
            long key = ((long)edgeId << 32) | (uint)otherEdgeId;
            if (!_edgeDistances.TryGetValue(key, out distance))
            {
                Gmsh.Model.OCC.GetDistance(1, edgeId, 1, otherEdgeId, out distance);
                _edgeDistances.Add(key, distance);
            }
            return distance;
        }
        /// <summary>
        /// Has the distances between the edges kept from here on, or no longer. Only the caller knows how long the
        /// edges stay the same ones: it forgets the distances with ForgetEdgeDistances whenever the geometry changes,
        /// and stops keeping them when it is done with the geometry.
        /// </summary>
        internal static void KeepEdgeDistances(bool keep)
        {
            _edgeDistances = keep ? new Dictionary<long, double>() : null;
        }
        internal static void ForgetEdgeDistances()
        {
            if (_edgeDistances != null) _edgeDistances.Clear();
        }
        /// <summary>
        /// The same four interface corners for both edge spacing and meshing. If their surface parameters cannot be
        /// recovered, both passes keep the original hole outline.
        /// </summary>
        internal static bool TryGetSquarePatch(int surfaceId, SubmapFace[] loops, double[][][] outer, double[][][] hole,
                                               out Vec3D[] corners, out double[][] cornerUv)
        {
            corners = null;
            cornerUv = null;
            if (!GmshQuadSurface.IsPlane(surfaceId) ||
                !SubmapSquareHole.TryGetPatch(outer, hole, loops[0].EdgeDirections[0], loops[1].EdgeDirections[0], out corners))
                return false;
            try
            {
                cornerUv = GmshThreeBlockMesher.GetParametricCoordinates(surfaceId, corners.Select(p => p.Coor).ToList());
                return true;
            }
            catch (CaeException)
            {
                return false;
            }
        }
        /// <summary>
        /// The nodes the grid of the face is laid on: those of its loops, and for a round hole that is meshed with a
        /// ring those of the circle a ring thickness outside it, each on the line from the centre of the hole through
        /// its node of the hole and put on the surface. A round hole gets two rings, the inner as thick as the elements
        /// along the hole are long and the outer as those along the circle between them, both thinned alike to half of
        /// the room beside the hole; its split is the share of the inner ring in the thickness. Where that leaves a
        /// ring thinner than MinRingHeightShare of its element length, the hole gets a single ring, split 0, as thick
        /// as its elements are long and no thicker than half of the room.
        /// </summary>
        internal static void GetRingLoops(int surfaceId, SubmapFace[] loops, double[][][][] loopXyz,
                                         double[][][][] loopUv, out double[][][][] gridXyz,
                                         out double[][][][] gridUv, out double[] ringSplits)
        {
            int numOfLoops = loops.Length;
            ringSplits = new double[numOfLoops];
            gridXyz = (double[][][][])loopXyz.Clone();
            gridUv = (double[][][][])loopUv.Clone();
            if (numOfLoops == 2 && !loops[1].IsRound &&
                TryGetSquarePatch(surfaceId, loops, loopXyz[0], loopXyz[1], out Vec3D[] corners, out double[][] cornerUv))
            {
                double[][][] patch = new double[4][][];
                double[][][] parameters = new double[4][][];
                for (int k = 0; k < 4; k++)
                {
                    double[][] side = loopXyz[1][k];
                    patch[k] = new double[side.Length][];
                    parameters[k] = new double[side.Length][];
                    int next = (k + 1) % 4;
                    double length = GmshPoleChart.GetDistance(side[0], side[side.Length - 1]);
                    for (int i = 0; i < side.Length; i++)
                    {
                        double f = GmshPoleChart.GetDistance(side[0], side[i]) / length;
                        patch[k][i] = ((1 - f) * corners[k] + f * corners[next]).Coor;
                        parameters[k][i] = new double[] { (1 - f) * cornerUv[k][0] + f * cornerUv[next][0],
                                                          (1 - f) * cornerUv[k][1] + f * cornerUv[next][1] };
                    }
                }
                gridXyz[1] = patch;
                gridUv[1] = parameters;
            }
            // The face lies on the left of every loop in the parameters where the outer loop turns to the left
            double[][] outerLoopUv = loopUv[0].SelectMany(edge => edge.Take(edge.Length - 1)).ToArray();
            double faceSide = ThreeBlockMapping.GetSignedArea(outerLoopUv, outerLoopUv.Length) < 0 ? -1 : 1;
            for (int l = 0; l < numOfLoops; l++)
            {
                if (l == 0 && ReferenceEquals(gridXyz[0], loopXyz[0]) && IsSmoothLoop(loops[0]) &&
                    TryGetOffsetLoop(surfaceId, loopXyz[0], loopUv[0], faceSide, GetRingRoom(loops, 0), true,
                                     out double[][][] outerOffsetXyz, out double[][][] outerOffsetUv,
                                     out double outerSplit))
                {
                    gridXyz[0] = outerOffsetXyz;
                    gridUv[0] = outerOffsetUv;
                    ringSplits[0] = outerSplit;
                }
                if (l == 0) continue;
                if (!loops[l].IsRound)
                {
                    if (IsSmoothLoop(loops[l]) &&
                        TryGetOffsetLoop(surfaceId, loopXyz[l], loopUv[l], faceSide, GetRingRoom(loops, l), true,
                                         out double[][][] offsetXyz, out double[][][] offsetUv, out double offsetSplit))
                    {
                        gridXyz[l] = offsetXyz;
                        gridUv[l] = offsetUv;
                        ringSplits[l] = offsetSplit;
                    }
                    continue;
                }
                double[][] nodes = loopXyz[l].SelectMany(edge => edge.Take(edge.Length - 1)).ToArray();
                double[] centre = new double[3];
                double length = 0;
                for (int n = 0; n < nodes.Length; n++)
                {
                    for (int d = 0; d < 3; d++) centre[d] += nodes[n][d] / nodes.Length;
                    length += GmshPoleChart.GetDistance(nodes[n], nodes[(n + 1) % nodes.Length]) / nodes.Length;
                }
                double radius = nodes.Average(node => GmshPoleChart.GetDistance(centre, node));
                double room = GetRingRoom(loops, l);
                if (room < MinRingRoom * length || !(radius > 0)) continue;
                double innerThickness = length;
                double outerThickness = length * (radius + length) / radius;
                double share = Math.Min(1, 0.5 * room / (innerThickness + outerThickness));
                double thickness = Math.Min(length, 0.5 * room);
                double split = 0;
                if (share >= MinRingHeightShare)
                {
                    thickness = share * (innerThickness + outerThickness);
                    split = innerThickness / (innerThickness + outerThickness);
                }
                int numOfEdges = loopXyz[l].Length;
                double[][][] ringXyz = new double[numOfEdges][][];
                double[][][] ringUv = new double[numOfEdges][][];
                bool placed = true;
                for (int k = 0; k < numOfEdges && placed; k++)
                {
                    int numOfNodes = loopXyz[l][k].Length;
                    ringXyz[k] = new double[numOfNodes][];
                    ringUv[k] = new double[numOfNodes][];
                    for (int i = 0; i < numOfNodes && placed; i++)
                    {
                        if (i == 0 && k > 0)
                        {
                            ringXyz[k][0] = ringXyz[k - 1][ringXyz[k - 1].Length - 1];
                            ringUv[k][0] = ringUv[k - 1][ringUv[k - 1].Length - 1];
                            continue;
                        }
                        if (i == numOfNodes - 1 && k == numOfEdges - 1)
                        {
                            ringXyz[k][i] = ringXyz[0][0];
                            ringUv[k][i] = ringUv[0][0];
                            continue;
                        }
                        double[] node = loopXyz[l][k][i];
                        double distance = GmshPoleChart.GetDistance(centre, node);
                        double[] point = new double[3];
                        for (int d = 0; d < 3; d++)
                            point[d] = node[d] + thickness * (node[d] - centre[d]) / distance;
                        double[] closest;
                        double[] parameters;
                        Gmsh.Model.GetClosestPoint(2, surfaceId, point, out closest, out _);
                        placed = closest.Length == 3;
                        if (!placed) break;
                        Gmsh.Model.GetParametrization(2, surfaceId, closest, out parameters);
                        placed = parameters.Length == 2;
                        if (!placed) break;
                        Gmsh.Model.GetValue(2, surfaceId, parameters, out closest);
                        ringXyz[k][i] = closest;
                        ringUv[k][i] = parameters;
                    }
                }
                if (!placed) continue;
                gridXyz[l] = ringXyz;
                gridUv[l] = ringUv;
                ringSplits[l] = split;
            }
        }
        /// <summary>
        /// Whether the loop has no corner: every vertex of it lies at a straight angle within SmoothLoopToleranceDeg,
        /// as those of a slot or of a hole rounded at every corner do. A ring of elements can follow such a loop all the
        /// way round, as one follows a round hole.
        /// </summary>
        internal static bool IsSmoothLoop(SubmapFace loop)
        {
            return loop.VertexAnglesDeg != null && loop.VertexAnglesDeg.Length > 1 &&
                   loop.VertexAnglesDeg.All(angleDeg => Math.Abs(angleDeg - 180) <= SmoothLoopToleranceDeg);
        }
        /// <summary>
        /// The nodes of a loop without corners moved a ring thickness into the face, each across the loop: in the
        /// parameters of the surface, at a right angle to the chord from the node before to the node after, to the
        /// side the face lies on, by the step that moves it that far in space. The ring is as thick as the elements
        /// along the loop are long in the mean and no thicker than half of the room beside the loop; false where
        /// less than MinRingRoom of that length lies there, or a node cannot be placed on the surface. With two rings
        /// asked for, the loop is moved by TwoRingThicknessShare of that length, again no farther than half of the
        /// room, and the split is a half; where that leaves a ring thinner than MinRingHeightShare of the length, the
        /// loop is moved by one thickness and the split is 0.
        /// </summary>
        internal static bool TryGetOffsetLoop(int surfaceId, double[][][] loopXyz, double[][][] loopUv, double faceSide,
                                              double room, bool twoRings, out double[][][] offsetXyz,
                                              out double[][][] offsetUv, out double split)
        {
            offsetXyz = null;
            offsetUv = null;
            split = 0;
            double[][] nodes = loopXyz.SelectMany(edge => edge.Take(edge.Length - 1)).ToArray();
            double[][] nodesUv = loopUv.SelectMany(edge => edge.Take(edge.Length - 1)).ToArray();
            int n = nodes.Length;
            if (n < 3) return false;
            double length = 0;
            for (int i = 0; i < n; i++) length += GmshPoleChart.GetDistance(nodes[i], nodes[(i + 1) % n]) / n;
            if (room < MinRingRoom * length) return false;
            double thickness = Math.Min(length, 0.5 * room);
            double twoRingThickness = Math.Min(TwoRingThicknessShare * length, 0.5 * room);
            // The way across the loop at every node, in the parameters and in space, and the length in space of a step
            // in the parameters
            double[][] acrossUv = new double[n][];
            double[] metrics = new double[n];
            for (int i = 0; i < n; i++)
            {
                double[] before = nodesUv[(i + n - 1) % n];
                double[] after = nodesUv[(i + 1) % n];
                double tu = after[0] - before[0];
                double tv = after[1] - before[1];
                double tangentLength = Math.Sqrt(tu * tu + tv * tv);
                if (!(tangentLength > 0)) return false;
                acrossUv[i] = new double[] { -faceSide * tv / tangentLength, faceSide * tu / tangentLength };
                double probe = 1E-3 * tangentLength;
                double[] probeUv = new double[] { nodesUv[i][0] + probe * acrossUv[i][0],
                                                  nodesUv[i][1] + probe * acrossUv[i][1] };
                Gmsh.Model.GetValue(2, surfaceId, probeUv, out double[] probeXyz);
                if (probeXyz.Length != 3) return false;
                metrics[i] = GmshPoleChart.GetDistance(probeXyz, nodes[i]) / probe;
                if (!(metrics[i] > 0)) return false;
                // Where the loop bends towards the face, as a rounded corner of the outer loop does, the ring narrows
                // towards the centre of the bend: no thicker than MaxRingRadiusShare of its radius there
                double[] towards = new double[3];
                for (int d = 0; d < 3; d++) towards[d] = (probeXyz[d] - nodes[i][d]) / (probe * metrics[i]);
                double radius = GetBendRadius(nodes[(i + n - 1) % n], nodes[i], nodes[(i + 1) % n], towards);
                thickness = Math.Min(thickness, MaxRingRadiusShare * radius);
                twoRingThickness = Math.Min(twoRingThickness, MaxRingRadiusShare * radius);
            }
            if (twoRings && twoRingThickness >= 2 * MinRingHeightShare * length)
            {
                thickness = twoRingThickness;
                split = 0.5;
            }
            if (thickness < MinRingThicknessShare * length) return false;
            double[][] movedXyz = new double[n][];
            double[][] movedUv = new double[n][];
            for (int i = 0; i < n; i++)
            {
                double step = thickness / metrics[i];
                movedUv[i] = new double[] { nodesUv[i][0] + step * acrossUv[i][0],
                                            nodesUv[i][1] + step * acrossUv[i][1] };
                Gmsh.Model.GetValue(2, surfaceId, movedUv[i], out movedXyz[i]);
                if (movedXyz[i].Length != 3) return false;
            }
            // Edge by edge as the loop, the last node of an edge the first of the next
            offsetXyz = new double[loopXyz.Length][][];
            offsetUv = new double[loopXyz.Length][][];
            int node = 0;
            for (int k = 0; k < loopXyz.Length; k++)
            {
                int numOfNodes = loopXyz[k].Length;
                offsetXyz[k] = new double[numOfNodes][];
                offsetUv[k] = new double[numOfNodes][];
                for (int i = 0; i < numOfNodes; i++)
                {
                    offsetXyz[k][i] = movedXyz[(node + i) % n];
                    offsetUv[k][i] = movedUv[(node + i) % n];
                }
                node += numOfNodes - 1;
            }
            return true;
        }
        /// <summary>
        /// The radius of the circle through the three points where the bend at the middle one turns towards the given
        /// direction, its centre on that side; infinity where it turns away from it or does not bend.
        /// </summary>
        private static double GetBendRadius(double[] a, double[] b, double[] c, double[] towards)
        {
            double[] u = new double[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
            double[] v = new double[] { c[0] - b[0], c[1] - b[1], c[2] - b[2] };
            double[] bisector = new double[] { u[0] + v[0], u[1] + v[1], u[2] + v[2] };
            if (bisector[0] * towards[0] + bisector[1] * towards[1] + bisector[2] * towards[2] <= 0)
                return double.PositiveInfinity;
            double uu = u[0] * u[0] + u[1] * u[1] + u[2] * u[2];
            double vv = v[0] * v[0] + v[1] * v[1] + v[2] * v[2];
            double[] w = new double[] { a[0] - c[0], a[1] - c[1], a[2] - c[2] };
            double ww = w[0] * w[0] + w[1] * w[1] + w[2] * w[2];
            double[] cross = new double[] { u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2],
                                            u[0] * v[1] - u[1] * v[0] };
            double area2 = Math.Sqrt(cross[0] * cross[0] + cross[1] * cross[1] + cross[2] * cross[2]);
            if (!(area2 > 0)) return double.PositiveInfinity;
            return Math.Sqrt(uu * vv * ww) / (2 * area2);
        }
        /// <summary>
        /// The quads and the inner nodes of the grid with the rings of its round holes: where the grid was laid on
        /// other nodes than those of a loop, gridUv against loopUv, its quads are joined to those nodes, which follow
        /// its inner nodes, and a ring of quads, turning as the quads of the grid, joins them to the nodes of the loop;
        /// two rings where the loop has a split (GetRingLoops), with their middle nodes at that share of the way from
        /// the loop to the nodes the grid was laid on, so that no element at the loop has a node of five elements.
        /// The inner nodes, those the grid was laid on and the middle nodes among them, are then moved together by the
        /// condition energy descent SubmapMapping ends with, in the frame of the outer loop, so that the five elements
        /// at a corner of the square of a hole share its angle; in a grid of straight lattice lines
        /// (SubmapGrid.HasStraightLines) only the nodes the grid was laid on, the middle nodes and the inner nodes near
        /// the square of the hole are moved, so the lines stay straight away from the hole, and none at the fixed
        /// rings, those of holes without corners. The number of folded quads and the worst scaled Jacobian of a quad
        /// corner are then those of all the quads in that frame; without a ring they are left as given.
        /// </summary>
        /// <summary>
        /// The straight lattice lines that pass beside a round hole are placed by the spacing of the edges and may lie
        /// nearer to the hole than the circle its grid is laid on, which then starts across them with folded quads.
        /// The nodes of the circle and the middle nodes are pulled towards the hole, all by the same share of their
        /// way from it, the largest of RingPullShares that leaves no quad folded, so that the descent starts from a
        /// valid grid and only evens it out. Nothing moves where the grid does not fold or no share unfolds it.
        /// </summary>
        private static void PullRingsInsideLines(double[][] points, int[][] quads, double orientation,
                                                 Dictionary<int, int> ringNodeIds, Dictionary<int, int> middleNodeIds,
                                                 List<bool> fixedRingNodes, int firstRingNode)
        {
            if (QuadSmoothing.CountFoldedElements(points, quads, orientation) == 0) return;
            List<int[]> pulled = new List<int[]>();
            foreach (var entry in ringNodeIds)
            {
                if (fixedRingNodes[entry.Value - firstRingNode]) continue;
                pulled.Add(new int[] { entry.Key, entry.Value });
                if (middleNodeIds.TryGetValue(entry.Key, out int middle)) pulled.Add(new int[] { entry.Key, middle });
            }
            if (pulled.Count == 0) return;
            double[][] start = pulled.Select(pair => points[pair[1]]).ToArray();
            foreach (double share in RingPullShares)
            {
                for (int n = 0; n < pulled.Count; n++)
                {
                    double[] hole = points[pulled[n][0]];
                    points[pulled[n][1]] = new double[] { hole[0] + share * (start[n][0] - hole[0]),
                                                          hole[1] + share * (start[n][1] - hole[1]) };
                }
                if (QuadSmoothing.CountFoldedElements(points, quads, orientation) == 0) return;
            }
            for (int n = 0; n < pulled.Count; n++) points[pulled[n][1]] = start[n];
        }
        private static void AddRings(int surfaceId, SubmapGrid grid, double[][][][] loopXyz, double[][][][] loopUv,
                                     double[][][][] gridXyz, double[][][][] gridUv, bool[] fixedRings,
                                     double[] ringSplits, out int[][] quads,
                                     out double[][] innerUv, out double[][] innerXyz, out int[] middleNodes,
                                     ref int numOfFoldedQuads, ref double minScaledJacobian)
        {
            middleNodes = new int[0];
            quads = grid.Quads;
            innerUv = grid.InnerUv;
            innerXyz = grid.InnerXyz;
            if (Enumerable.Range(0, loopUv.Length).All(l => ReferenceEquals(loopUv[l], gridUv[l]))) return;
            List<double[]> allInnerUv = new List<double[]>(innerUv);
            List<double[]> allInnerXyz = new List<double[]>(innerXyz);
            Dictionary<int, int> ringNodeIds = new Dictionary<int, int>();
            List<bool> fixedRingNodes = new List<bool>();
            List<int[]> ringSides = new List<int[]>();
            int edge = 0;
            for (int l = 0; l < loopUv.Length; l++)
            {
                for (int k = 0; k < loopUv[l].Length; k++, edge++)
                {
                    if (ReferenceEquals(loopUv[l], gridUv[l])) continue;
                    for (int i = 0; i < grid.EdgeCounts[edge]; i++)
                    {
                        ringNodeIds.Add(grid.GetBoundaryNodeId(edge, i), grid.NumberOfBoundaryNodes + allInnerUv.Count);
                        allInnerUv.Add(gridUv[l][k][i]);
                        allInnerXyz.Add(gridXyz[l][k][i]);
                        fixedRingNodes.Add(fixedRings[l]);
                        ringSides.Add(new int[] { grid.GetBoundaryNodeId(edge, i),
                                                  grid.GetBoundaryNodeId(edge, i + 1) });
                    }
                }
            }
            // The nodes between the two rings around a hole, at the split of the way from the hole to its circle
            Dictionary<int, int> middleNodeIds = new Dictionary<int, int>();
            edge = 0;
            for (int l = 0; l < loopUv.Length; l++)
            {
                for (int k = 0; k < loopUv[l].Length; k++, edge++)
                {
                    if (ReferenceEquals(loopUv[l], gridUv[l]) || !(ringSplits[l] > 0)) continue;
                    double split = ringSplits[l];
                    for (int i = 0; i < grid.EdgeCounts[edge]; i++)
                    {
                        double[] hole = loopUv[l][k][i];
                        double[] circle = gridUv[l][k][i];
                        double[] middleUv = new double[] { (1 - split) * hole[0] + split * circle[0],
                                                           (1 - split) * hole[1] + split * circle[1] };
                        Gmsh.Model.GetValue(2, surfaceId, middleUv, out double[] middleXyz);
                        middleNodeIds.Add(grid.GetBoundaryNodeId(edge, i),
                                          grid.NumberOfBoundaryNodes + allInnerUv.Count);
                        allInnerUv.Add(middleUv);
                        allInnerXyz.Add(middleXyz);
                        fixedRingNodes.Add(fixedRings[l]);
                    }
                }
            }
            middleNodes = middleNodeIds.Values.ToArray();
            HashSet<Tuple<int, int>> gridSides = new HashSet<Tuple<int, int>>();
            List<int[]> allQuads = new List<int[]>();
            int ringNodeId;
            foreach (var quad in grid.Quads)
            {
                for (int c = 0; c < 4; c++) gridSides.Add(new Tuple<int, int>(quad[c], quad[(c + 1) % 4]));
                int[] joined = new int[4];
                for (int c = 0; c < 4; c++)
                    joined[c] = ringNodeIds.TryGetValue(quad[c], out ringNodeId) ? ringNodeId : quad[c];
                allQuads.Add(joined);
            }
            foreach (var side in ringSides)
            {
                int first = side[0];
                int second = side[1];
                if (!gridSides.Contains(new Tuple<int, int>(first, second)))
                {
                    first = side[1];
                    second = side[0];
                }
                if (middleNodeIds.TryGetValue(first, out int firstMiddle) &&
                    middleNodeIds.TryGetValue(second, out int secondMiddle))
                {
                    allQuads.Add(new int[] { ringNodeIds[second], ringNodeIds[first], firstMiddle, secondMiddle });
                    allQuads.Add(new int[] { secondMiddle, firstMiddle, first, second });
                }
                else allQuads.Add(new int[] { ringNodeIds[second], ringNodeIds[first], first, second });
            }
            quads = allQuads.ToArray();
            innerUv = allInnerUv.ToArray();
            // The frame of the outer loop, in which lengths and angles are those in space
            int numOfBoundaryNodes = grid.NumberOfBoundaryNodes;
            int numOfOuterNodes = grid.NumberOfOuterBoundaryNodes;
            int numOfNodes = numOfBoundaryNodes + innerUv.Length;
            double[][] boundaryUv = new double[numOfBoundaryNodes][];
            double[][] boundaryXyz = new double[numOfBoundaryNodes][];
            edge = 0;
            for (int l = 0; l < loopUv.Length; l++)
            {
                for (int k = 0; k < loopUv[l].Length; k++, edge++)
                {
                    for (int i = 0; i < grid.EdgeCounts[edge]; i++)
                    {
                        boundaryUv[grid.GetBoundaryNodeId(edge, i)] = loopUv[l][k][i];
                        boundaryXyz[grid.GetBoundaryNodeId(edge, i)] = loopXyz[l][k][i];
                    }
                }
            }
            double[][] outerUv = new double[numOfOuterNodes + 1][];
            double[][] outerXyz = new double[numOfOuterNodes + 1][];
            for (int b = 0; b <= numOfOuterNodes; b++)
            {
                outerUv[b] = boundaryUv[b % numOfOuterNodes];
                outerXyz[b] = boundaryXyz[b % numOfOuterNodes];
            }
            double[][] none = new double[0][];
            double[] w = ThreeBlockMapping.GetMetricFrame(new double[][][] { outerUv, none, none },
                                                          new double[][][] { outerXyz, none, none });
            double[][] points = new double[numOfNodes][];
            for (int b = 0; b < numOfBoundaryNodes; b++) points[b] = ThreeBlockMapping.ToFrame(w, boundaryUv[b]);
            for (int n = 0; n < innerUv.Length; n++)
                points[numOfBoundaryNodes + n] = ThreeBlockMapping.ToFrame(w, innerUv[n]);
            double orientation = ThreeBlockMapping.GetSignedArea(points, numOfOuterNodes) < 0 ? -1 : 1;
            // In a grid of straight lattice lines only the nodes at a ring move: those the grid was laid on, and the
            // inner nodes no farther from the square of the hole than its side, less one, divided by RingZoneDivisor.
            // They are numbered after the others for that
            int numOfFixedNodes = numOfBoundaryNodes;
            double[][] movedPoints = points;
            int[][] movedQuads = quads;
            if (grid.HasStraightLines)
            {
                PullRingsInsideLines(points, quads, orientation, ringNodeIds, middleNodeIds, fixedRingNodes,
                                     numOfBoundaryNodes + grid.NumberOfInnerNodes);
                bool[] moves = new bool[numOfNodes];
                for (int n = numOfBoundaryNodes + grid.NumberOfInnerNodes; n < numOfNodes; n++)
                    moves[n] = !fixedRingNodes[n - numOfBoundaryNodes - grid.NumberOfInnerNodes];
                int[][] logical = grid.LogicalCoordinates;
                edge = 0;
                for (int l = 0; l < loopUv.Length; l++)
                {
                    int minI = int.MaxValue;
                    int maxI = int.MinValue;
                    int minJ = int.MaxValue;
                    int maxJ = int.MinValue;
                    for (int k = 0; k < loopUv[l].Length; k++, edge++)
                    {
                        int[] corner = logical[grid.GetBoundaryNodeId(edge, 0)];
                        minI = Math.Min(minI, corner[0]);
                        maxI = Math.Max(maxI, corner[0]);
                        minJ = Math.Min(minJ, corner[1]);
                        maxJ = Math.Max(maxJ, corner[1]);
                    }
                    if (ReferenceEquals(loopUv[l], gridUv[l]) || fixedRings[l]) continue;
                    int zone = (Math.Max(maxI - minI, maxJ - minJ) - 1) / RingZoneDivisor;
                    for (int n = numOfBoundaryNodes; n < numOfBoundaryNodes + grid.NumberOfInnerNodes; n++)
                        moves[n] |= logical[n][0] >= minI - zone && logical[n][0] <= maxI + zone &&
                                    logical[n][1] >= minJ - zone && logical[n][1] <= maxJ + zone;
                }
                int[] order = Enumerable.Range(0, numOfNodes).OrderBy(n => moves[n]).ToArray();
                int[] places = new int[numOfNodes];
                movedPoints = new double[numOfNodes][];
                for (int n = 0; n < numOfNodes; n++)
                {
                    places[order[n]] = n;
                    movedPoints[n] = points[order[n]];
                }
                movedQuads = quads.Select(quad => quad.Select(n => places[n]).ToArray()).ToArray();
                numOfFixedNodes = moves.Count(move => !move);
            }
            int[][] neighbours = ThreeBlockMapping.GetNeighbours(numOfNodes, movedQuads.ToList());
            int[] cornerStart;
            int[] cornerQuads;
            int[] cornerIndices;
            QuadSmoothing.GetCorners(movedQuads, numOfNodes, numOfFixedNodes, out cornerStart, out cornerQuads,
                                     out cornerIndices);
            if (QuadSmoothing.CountFoldedElements(movedPoints, movedQuads, orientation) > 0)
                QuadSmoothing.Untangle(movedPoints, neighbours, movedQuads, cornerStart, cornerQuads, cornerIndices,
                                       numOfFixedNodes, orientation);
            QuadSmoothing.LowerConditionEnergy(movedPoints, neighbours, movedQuads, cornerStart, cornerQuads,
                                               cornerIndices, numOfFixedNodes, orientation);
            numOfFoldedQuads = QuadSmoothing.CountFoldedElements(points, quads, orientation);
            minScaledJacobian = QuadSmoothing.GetMinScaledJacobian(points, quads, orientation);
            double[] flatUv = new double[2 * innerUv.Length];
            for (int n = 0; n < innerUv.Length; n++)
            {
                innerUv[n] = ThreeBlockMapping.FromFrame(w, points[numOfBoundaryNodes + n]);
                flatUv[2 * n] = innerUv[n][0];
                flatUv[2 * n + 1] = innerUv[n][1];
            }
            double[] flatXyz;
            Gmsh.Model.GetValue(2, surfaceId, flatUv, out flatXyz);
            innerXyz = new double[innerUv.Length][];
            for (int n = 0; n < innerUv.Length; n++)
                innerXyz[n] = new double[] { flatXyz[3 * n], flatXyz[3 * n + 1], flatXyz[3 * n + 2] };
        }
        internal static bool TryPlaceHoles(SubmapFace face, out List<IntPtr>[][] loopTags, out double[][][][] loopXyz,
                                           out double[][][][] loopUv, out double[][][] loopNodeUv,
                                           out int[][] holeOffsets, out string reason)
        {
            reason = null;
            holeOffsets = null;
            int surfaceId = face.FaceId;
            SubmapFace[] loops = face.Loops;
            int numOfLoops = loops.Length;
            int[][] loopDirections = face.LoopLogicalEdgeDirections;
            loopTags = new List<IntPtr>[numOfLoops][];
            loopXyz = new double[numOfLoops][][][];
            loopUv = new double[numOfLoops][][][];
            loopNodeUv = new double[numOfLoops][][];
            int[][] loopCounts = new int[numOfLoops][];
            for (int l = 0; l < numOfLoops; l++)
            {
                List<List<IntPtr>> logicalTags;
                List<double[][]> logicalXyz;
                List<double[][]> logicalUv;
                if (!GetLogicalEdgeNodes(surfaceId, loops[l], out logicalTags, out logicalXyz, out logicalUv, out reason))
                    return false;
                loopTags[l] = logicalTags.ToArray();
                loopXyz[l] = logicalXyz.ToArray();
                loopUv[l] = logicalUv.ToArray();
                loopCounts[l] = new int[logicalUv.Count];
                List<double[]> nodeUv = new List<double[]>();
                for (int k = 0; k < logicalUv.Count; k++)
                {
                    loopCounts[l][k] = logicalUv[k].Length - 1;
                    for (int i = 0; i < loopCounts[l][k]; i++) nodeUv.Add(logicalUv[k][i]);
                }
                loopNodeUv[l] = nodeUv.ToArray();
                if (loops[l].IsRound)
                {
                    int[] counts = loopCounts[l];
                    for (int k = 1; k < counts.Length; k++)
                    {
                        if (counts[k] == counts[0] || loops[l].HasUnequalRoundEdges) continue;
                        reason = "Edge " + loops[l].EdgeIds[0] + " and Edge " + loops[l].EdgeIds[k] + " of a round hole carry " +
                                 counts[0] + " and " + counts[k] + " elements, which must be equal";
                        return false;
                    }
                    if (nodeUv.Count == 0 ||
                        (nodeUv.Count % 4 != 0 && !SubmapFace.AllowsRectangularHole(loops[l].EdgeIds, nodeUv.Count)))
                    {
                        reason = SubmapFace.GetRoundCountReason(loops[l].EdgeIds, nodeUv.Count);
                        return false;
                    }
                    loopCounts[l] = SubmapFace.GetRoundSideCounts(nodeUv.Count);
                }
            }
            // Orient and place each hole on the same grid, then carry that ordering to the boundary nodes of its four sides.
            int[][] roundOrders;
            bool[] roundLoops = Array.ConvertAll(loops, loop => loop.IsRound);
            if (!SubmapHolePlacement.TryPlace(loopDirections, loopCounts, loopNodeUv, 1, roundLoops,
                                              out holeOffsets, out roundOrders, out reason))
            {
                reason = NameLoopEdges(face, reason);
                return false;
            }
            for (int l = 1; l < numOfLoops; l++)
            {
                int[] order = roundOrders[l];
                if (order == null) continue;
                IntPtr[] tags = loopTags[l].SelectMany(side => side.Take(side.Count - 1)).ToArray();
                double[][] xyz = loopXyz[l].SelectMany(side => side.Take(side.Length - 1)).ToArray();
                double[][] uv = loopNodeUv[l];
                loopTags[l] = SubmapHolePlacement.GetRoundSides(tags, order).Select(side => side.ToList()).ToArray();
                loopXyz[l] = SubmapHolePlacement.GetRoundSides(xyz, order);
                loopUv[l] = SubmapHolePlacement.GetRoundSides(uv, order);
                loopNodeUv[l] = order.Select(p => uv[p]).ToArray();
            }
            return true;
        }
        /// <summary>
        /// The nodes gmsh meshed on the logical edges of one loop of a face, by their tags, coordinates and parameters
        /// on the surface. A turn edge is split at its middle node into its two halves. False, with the reason, when the
        /// nodes cannot be read or a turn edge carries an odd number of elements.
        /// </summary>
        private static bool GetLogicalEdgeNodes(int surfaceId, SubmapFace loop, out List<List<IntPtr>> logicalTags,
                                                out List<double[][]> logicalXyz, out List<double[][]> logicalUv,
                                                out string reason)
        {
            reason = null;
            logicalTags = new List<List<IntPtr>>();
            logicalXyz = new List<double[][]>();
            logicalUv = new List<double[][]>();
            int numOfEdges = loop.EdgeIds.Length;
            List<IntPtr>[] edgeTags = new List<IntPtr>[numOfEdges];
            double[][][] edgeXyz = new double[numOfEdges][][];
            double[][][] edgeUv = new double[numOfEdges][][];
            try
            {
                for (int k = 0; k < numOfEdges; k++)
                {
                    List<double[]> xyz;
                    GmshThreeBlockMesher.GetSideNodes(surfaceId, loop.VertexNodeIds[k],
                                                      loop.VertexNodeIds[(k + 1) % numOfEdges],
                                                      new int[] { loop.EdgeIds[k] }, out edgeTags[k], out xyz);
                    edgeXyz[k] = xyz.ToArray();
                    edgeUv[k] = GmshThreeBlockMesher.GetParametricCoordinates(surfaceId, xyz);
                }
            }
            catch (CaeException ex)
            {
                reason = ToReason(ex.Message);
                return false;
            }
            // A turn edge is split at its middle node into its two halves, and an edge that turns twice at the nodes at a
            // quarter and three quarters of it into three pieces
            for (int k = 0; k < numOfEdges; k++)
            {
                int turn = Math.Abs(loop.GetEdgeTurn(k));
                if (turn == 0)
                {
                    logicalTags.Add(edgeTags[k]);
                    logicalXyz.Add(edgeXyz[k]);
                    logicalUv.Add(edgeUv[k]);
                    continue;
                }
                int count = edgeXyz[k].Length - 1;
                if (turn == 1 && count % 2 != 0)
                {
                    reason = "Edge " + loop.EdgeIds[k] + " turns a corner in its middle and carries an odd number of " +
                             "elements";
                    return false;
                }
                if (turn == 2 && count % 4 != 0)
                {
                    reason = "Edge " + loop.EdgeIds[k] + " turns twice and carries " + count + " elements, not a " +
                             "multiple of four";
                    return false;
                }
                int[] splits = turn == 1 ? new int[] { 0, count / 2, count } :
                                           new int[] { 0, count / 4, 3 * count / 4, count };
                for (int p = 0; p < splits.Length - 1; p++)
                {
                    int length = splits[p + 1] - splits[p] + 1;
                    logicalTags.Add(edgeTags[k].GetRange(splits[p], length));
                    logicalXyz.Add(GetRange(edgeXyz[k], splits[p], length));
                    logicalUv.Add(GetRange(edgeUv[k], splits[p], length));
                }
            }
            return true;
        }
        /// <summary>
        /// A reason SubmapMapping gives, which names the edges of the face by their places in all its loops one after
        /// another, with the edges named by their gmsh ids, as a clause that follows a dash.
        /// </summary>
        internal static string NameLoopEdges(SubmapFace face, string reason)
        {
            reason = LoopEdge.Replace(reason, match =>
            {
                string text = match.Groups[1].Value.Length > 0 ? "Edges " : "Edge ";
                text += GetEdgeId(face, match.Groups[2].Value);
                if (match.Groups[3].Success) text += " and " + GetEdgeId(face, match.Groups[3].Value);
                return text;
            });
            return ToReason(reason);
        }
        private static string GetEdgeId(SubmapFace face, string loopIndex)
        {
            int index = int.Parse(loopIndex);
            int[] logicalEdgeIds = face.AllLogicalEdgeIds;
            return index >= 0 && index < logicalEdgeIds.Length ? logicalEdgeIds[index].ToString() : loopIndex;
        }
        private static double[][] GetRange(double[][] array, int start, int length)
        {
            double[][] range = new double[length][];
            Array.Copy(array, start, range, 0, length);
            return range;
        }
        private static string ToReason(string message)
        {
            message = message.Trim().TrimEnd('.');
            if (message.StartsWith("The ")) message = "the " + message.Substring(4);
            return message;
        }
    }
}
