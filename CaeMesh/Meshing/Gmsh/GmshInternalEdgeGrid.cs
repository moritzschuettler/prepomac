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
    /// Makes the structured grid of a face follow the edges that lie inside it, such as the edge a rib stands on. The
    /// grid is laid between the boundary loops of the face as if the edges were not there. Every edge inside then takes
    /// the line of the grid nearest to it: from the node the edge shares with the grid, or from the inner node nearest
    /// to its first end when it shares none, the line leaves towards the neighbour that lies, in the grid as it was
    /// laid, most nearly the way the edge runs, within MaxLineAngleDeg of it, and then goes on, at every node to the
    /// neighbour that shares no element with the node before,
    /// and its nodes become the nodes gmsh meshed on the edge. An edge that ends on a node of the grid must reach it
    /// with its last element. The other inner nodes move with them, each by the mean of the shifts of its neighbours
    /// in the parameters of the surface, and are then smoothed on the surface. The grid
    /// is kept when no element folds and its worst scaled Jacobian in space is not below
    /// GmshShellGridQuality.MinScaledJacobian, or not below what it was before where it was lower already; otherwise
    /// the face stays as gmsh meshed it, which follows the edges inside it.
    /// </summary>
    internal static class GmshInternalEdgeGrid
    {
        // Variables
        private const int NumOfSmoothingSweeps = 50;
        private const int MaxNumOfShiftSweeps = 5000;
        /// <summary>
        /// The widest angle between an edge and the line of the grid that becomes it, where the line leaves a node:
        /// short of the 45 degrees at which an edge lies between two lines of a square grid and belongs to neither.
        /// </summary>
        public const double MaxLineAngleDeg = 40;
        private const double ShiftTolerance = 1E-5;
        private const double QualityTolerance = 1E-9;
        private static Dictionary<int, int[]> _surfaceIdCurveIds = new Dictionary<int, int[]>();


        // Methods
        /// <summary>
        /// The edges that lie inside the surfaces of the model being meshed, by surface; null for none.
        /// </summary>
        public static void SetCurves(Dictionary<int, int[]> surfaceIdCurveIds)
        {
            _surfaceIdCurveIds = surfaceIdCurveIds ?? new Dictionary<int, int[]>();
        }
        public static bool HasCurves(int surfaceId)
        {
            return _surfaceIdCurveIds.ContainsKey(surfaceId);
        }
        /// <summary>
        /// The grid of the surface, whose nodes are the nodes of the given tags followed by the inner nodes, with the
        /// nodes of the edges inside the surface among the tagged ones. A surface with no edge inside it keeps its grid.
        /// False, with the reason, when the grid cannot follow the edges.
        /// </summary>
        public static bool TryFollow(int surfaceId, ref IntPtr[] nodeTags, ref int[][] elements, ref double[][] innerUv,
                                     ref double[][] innerXyz, out string reason)
        {
            double[][] taggedXyz;
            return TryFollow(surfaceId, ref nodeTags, ref elements, ref innerUv, ref innerXyz, out taggedXyz, out reason);
        }
        /// <summary>
        /// TryFollow for the grid of a mesher that keys its nodes by tag: the quads by the tags of their corners, the
        /// new nodes with the tags, coordinates and parameters they are to get, and the coordinates of all nodes by
        /// tag. The new nodes that become nodes of an edge inside the surface leave the new ones.
        /// </summary>
        public static bool TryFollow(int surfaceId, ref IntPtr[] quadNodeTags, List<IntPtr> newTags, List<double> newXyz,
                                     List<double> newUv, Dictionary<IntPtr, double[]> tagXyz, out string reason)
        {
            reason = null;
            if (!_surfaceIdCurveIds.ContainsKey(surfaceId)) return true;
            //
            Dictionary<IntPtr, int> tagNode = new Dictionary<IntPtr, int>();
            HashSet<IntPtr> newTagSet = new HashSet<IntPtr>(newTags);
            List<IntPtr> tagged = new List<IntPtr>();
            foreach (var tag in quadNodeTags)
            {
                if (newTagSet.Contains(tag) || tagNode.ContainsKey(tag)) continue;
                tagNode.Add(tag, tagged.Count);
                tagged.Add(tag);
            }
            for (int i = 0; i < newTags.Count; i++) tagNode[newTags[i]] = tagged.Count + i;
            IntPtr[] nodeTags = tagged.ToArray();
            int[][] elements = new int[quadNodeTags.Length / 4][];
            for (int q = 0; q < elements.Length; q++)
            {
                elements[q] = new int[4];
                for (int c = 0; c < 4; c++) elements[q][c] = tagNode[quadNodeTags[4 * q + c]];
            }
            double[][] innerUv = new double[newTags.Count][];
            double[][] innerXyz = new double[newTags.Count][];
            for (int i = 0; i < newTags.Count; i++)
            {
                innerUv[i] = new double[] { newUv[2 * i], newUv[2 * i + 1] };
                innerXyz[i] = new double[] { newXyz[3 * i], newXyz[3 * i + 1], newXyz[3 * i + 2] };
            }
            double[][] taggedXyz;
            if (!TryFollow(surfaceId, ref nodeTags, ref elements, ref innerUv, ref innerXyz, out taggedXyz, out reason))
                return false;
            // The nodes left over keep the first of the new tags
            IntPtr[] freeTags = newTags.Take(innerUv.Length).ToArray();
            newTags.Clear();
            newXyz.Clear();
            newUv.Clear();
            for (int i = 0; i < nodeTags.Length; i++) tagXyz[nodeTags[i]] = taggedXyz[i];
            for (int i = 0; i < freeTags.Length; i++)
            {
                newTags.Add(freeTags[i]);
                newXyz.AddRange(innerXyz[i]);
                newUv.AddRange(innerUv[i]);
                tagXyz[freeTags[i]] = innerXyz[i];
            }
            int numOfTagged = nodeTags.Length;
            quadNodeTags = elements.SelectMany(element => element.Select(node => node < numOfTagged ?
                                                                         nodeTags[node] : freeTags[node - numOfTagged]))
                                   .ToArray();
            return true;
        }
        private static bool TryFollow(int surfaceId, ref IntPtr[] nodeTags, ref int[][] elements, ref double[][] innerUv,
                                      ref double[][] innerXyz, out double[][] taggedXyz, out string reason)
        {
            reason = null;
            taggedXyz = null;
            int[] curveIds;
            if (!_surfaceIdCurveIds.TryGetValue(surfaceId, out curveIds)) return true;
            //
            int numOfTagged = nodeTags.Length;
            int numOfNodes = numOfTagged + innerUv.Length;
            IntPtr[] tags = new IntPtr[numOfNodes];
            double[][] xyz = new double[numOfNodes][];
            double[][] uv = new double[numOfNodes][];
            Dictionary<IntPtr, int> tagNode = new Dictionary<IntPtr, int>();
            try
            {
                Dictionary<IntPtr, double[]> tagXyz = GetSurfaceNodes(surfaceId);
                for (int i = 0; i < numOfTagged; i++)
                {
                    tags[i] = nodeTags[i];
                    if (!tagXyz.TryGetValue(tags[i], out xyz[i]))
                    {
                        reason = "a node of its boundary is not on the surface";
                        return false;
                    }
                    tagNode[tags[i]] = i;
                }
                double[][] taggedUv = GmshThreeBlockMesher.GetParametricCoordinates(surfaceId,
                                                                                    xyz.Take(numOfTagged).ToList());
                for (int i = 0; i < numOfTagged; i++) uv[i] = taggedUv[i];
            }
            catch (CaeException ex)
            {
                reason = GmshLensMesher.ToReason(ex.Message);
                return false;
            }
            for (int i = 0; i < innerUv.Length; i++)
            {
                xyz[numOfTagged + i] = innerXyz[i];
                uv[numOfTagged + i] = innerUv[i];
            }
            int numOfFoldedBefore;
            double before = GmshQuadSurface.Judge(surfaceId, xyz, uv, elements, null, out numOfFoldedBefore);
            // The neighbours of every node along the sides of the elements
            HashSet<int>[] neighbours = new HashSet<int>[numOfNodes];
            for (int i = 0; i < numOfNodes; i++) neighbours[i] = new HashSet<int>();
            foreach (var element in elements)
            {
                for (int c = 0; c < element.Length; c++)
                {
                    int a = element[c];
                    int b = element[(c + 1) % element.Length];
                    neighbours[a].Add(b);
                    neighbours[b].Add(a);
                }
            }
            HashSet<long> elementPairs = new HashSet<long>();
            foreach (var element in elements)
            {
                foreach (var a in element)
                {
                    foreach (var b in element) elementPairs.Add(((long)a << 32) | (uint)b);
                }
            }
            // The edges that start on a node of the grid first, since an edge may start on another edge. The way a line
            // runs is that of the grid as it was laid, since a node moved onto an edge may lie beyond the next one
            double[][] gridXyz = (double[][])xyz.Clone();
            bool[] isFixed = new bool[numOfNodes];
            for (int i = 0; i < numOfTagged; i++) isFixed[i] = true;
            List<int> pending = new List<int>(curveIds);
            List<IntPtr> chain = null;
            List<double[]> points = null;
            while (pending.Count > 0)
            {
                int curveId = -1;
                bool floating = false;
                for (int pass = 0; pass < 2 && curveId < 0; pass++)
                {
                    foreach (var pendingId in pending)
                    {
                        if (!GetChain(surfaceId, pendingId, out chain, out points, out reason)) return false;
                        if (pass == 1 || tagNode.ContainsKey(chain[0]) || tagNode.ContainsKey(chain[chain.Count - 1]))
                        {
                            curveId = pendingId;
                            floating = pass == 1;
                            break;
                        }
                    }
                }
                pending.Remove(curveId);
                if (!floating && !tagNode.ContainsKey(chain[0]))
                {
                    chain.Reverse();
                    points.Reverse();
                }
                int current;
                if (floating)
                {
                    current = GetNearest(Enumerable.Range(numOfTagged, numOfNodes - numOfTagged)
                                                   .Where(node => !isFixed[node]), xyz, points[0]);
                    if (current < 0)
                    {
                        reason = "its grid has no inner node for Edge " + curveId + " inside it";
                        return false;
                    }
                    Pin(current, chain[0], points[0], tags, xyz, isFixed, tagNode);
                }
                else current = tagNode[chain[0]];
                //
                HashSet<int> line = new HashSet<int> { current };
                int previous = -1;
                for (int s = 1; s < chain.Count; s++)
                {
                    int next;
                    int end;
                    int behind = previous;
                    previous = current;
                    IEnumerable<int> ahead = neighbours[current].Where(node => !line.Contains(node) && (behind < 0 ||
                        !elementPairs.Contains(((long)behind << 32) | (uint)node)));
                    if (tagNode.TryGetValue(chain[s], out end))
                    {
                        if (s != chain.Count - 1 || !ahead.Contains(end))
                        {
                            reason = "no line of its grid runs along Edge " + curveId + " inside it with the " +
                                     (chain.Count - 1) + " elements of the edge";
                            return false;
                        }
                        next = end;
                    }
                    else
                    {
                        next = GetMostAligned(ahead.Where(node => !isFixed[node]), gridXyz, current, points[s - 1],
                                              points[s]);
                        if (next < 0)
                        {
                            reason = "no line of its grid runs along Edge " + curveId + " inside it with the " +
                                     (chain.Count - 1) + " elements of the edge";
                            return false;
                        }
                        Pin(next, chain[s], points[s], tags, xyz, isFixed, tagNode);
                    }
                    line.Add(next);
                    current = next;
                }
            }
            // The nodes of the edges lie on the surface where gmsh put them; the others are smoothed around them
            int[] pinned = Enumerable.Range(numOfTagged, numOfNodes - numOfTagged).Where(node => isFixed[node]).ToArray();
            int[] free = Enumerable.Range(numOfTagged, numOfNodes - numOfTagged).Where(node => !isFixed[node]).ToArray();
            try
            {
                double[][] pinnedUv = GmshThreeBlockMesher.GetParametricCoordinates(surfaceId,
                                                                                    pinned.Select(node => xyz[node])
                                                                                          .ToList());
                Shift(surfaceId, neighbours, pinned, pinnedUv, free, uv, xyz);
            }
            catch (CaeException ex)
            {
                reason = GmshLensMesher.ToReason(ex.Message);
                return false;
            }
            GmshQuadSurface.Smooth(surfaceId, xyz, uv, elements, free, null, NumOfSmoothingSweeps,
                                   GmshShellGridQuality.MinScaledJacobian);
            int numOfFolded;
            double after = GmshQuadSurface.Judge(surfaceId, xyz, uv, elements, null, out numOfFolded);
            if (numOfFolded > 0)
            {
                reason = numOfFolded + " of the " + elements.Length + " elements of its grid fold where it follows the " +
                         "edge/s inside it";
                return false;
            }
            double floor = numOfFoldedBefore > 0 ? GmshShellGridQuality.MinScaledJacobian :
                                                   Math.Min(GmshShellGridQuality.MinScaledJacobian, before);
            if (after < floor - QualityTolerance)
            {
                reason = "its grid has a corner of the scaled Jacobian " + Math.Round(after, 3) + ", below " +
                         Math.Round(floor, 3) + ", where it follows the edge/s inside it";
                return false;
            }
            // The nodes of the edges join the tagged nodes
            int[] newIds = new int[numOfNodes];
            for (int i = 0; i < numOfTagged; i++) newIds[i] = i;
            for (int i = 0; i < pinned.Length; i++) newIds[pinned[i]] = numOfTagged + i;
            for (int i = 0; i < free.Length; i++) newIds[free[i]] = numOfTagged + pinned.Length + i;
            nodeTags = tags.Take(numOfTagged).Concat(pinned.Select(node => tags[node])).ToArray();
            taggedXyz = xyz.Take(numOfTagged).Concat(pinned.Select(node => xyz[node])).ToArray();
            elements = elements.Select(element => element.Select(node => newIds[node]).ToArray()).ToArray();
            innerUv = free.Select(node => uv[node]).ToArray();
            innerXyz = free.Select(node => xyz[node]).ToArray();
            return true;
        }
        /// <summary>
        /// Moves the nodes of the lines onto their edges and the free nodes with them: the shift of the parameters of
        /// a free node is the mean of the shifts of its neighbours, none on the boundary and the given one on a line,
        /// so the grid keeps its spacing away from the edges and gives way near them without folding.
        /// </summary>
        private static void Shift(int surfaceId, HashSet<int>[] neighbours, int[] pinned, double[][] pinnedUv, int[] free,
                                  double[][] uv, double[][] xyz)
        {
            // Across the seam of a closed surface the parameters of a node and of the place it moves to may lie a
            // period apart
            double[] min;
            double[] max;
            Gmsh.Model.GetParametrizationBounds(2, surfaceId, out min, out max);
            double[][] shifts = new double[uv.Length][];
            for (int i = 0; i < shifts.Length; i++) shifts[i] = new double[2];
            double largest = 0;
            for (int i = 0; i < pinned.Length; i++)
            {
                for (int d = 0; d < 2; d++)
                {
                    shifts[pinned[i]][d] = pinnedUv[i][d] - uv[pinned[i]][d];
                    double period = max[d] - min[d];
                    if (Math.Abs(shifts[pinned[i]][d]) > 0.5 * period)
                        shifts[pinned[i]][d] -= Math.Sign(shifts[pinned[i]][d]) * period;
                    largest = Math.Max(largest, Math.Abs(shifts[pinned[i]][d]));
                }
                uv[pinned[i]] = new double[] { uv[pinned[i]][0] + shifts[pinned[i]][0],
                                               uv[pinned[i]][1] + shifts[pinned[i]][1] };
            }
            if (free.Length == 0 || !(largest > 0)) return;
            //
            for (int sweep = 0; sweep < MaxNumOfShiftSweeps; sweep++)
            {
                double change = 0;
                foreach (var node in free)
                {
                    for (int d = 0; d < 2; d++)
                    {
                        double mean = 0;
                        foreach (var neighbour in neighbours[node]) mean += shifts[neighbour][d];
                        mean /= neighbours[node].Count;
                        change = Math.Max(change, Math.Abs(mean - shifts[node][d]));
                        shifts[node][d] = mean;
                    }
                }
                if (change < ShiftTolerance * largest) break;
            }
            double[] parameters = new double[2 * free.Length];
            for (int i = 0; i < free.Length; i++)
            {
                uv[free[i]] = new double[] { uv[free[i]][0] + shifts[free[i]][0], uv[free[i]][1] + shifts[free[i]][1] };
                parameters[2 * i] = uv[free[i]][0];
                parameters[2 * i + 1] = uv[free[i]][1];
            }
            double[] coor;
            Gmsh.Model.GetValue(2, surfaceId, parameters, out coor);
            if (coor.Length != 3 * free.Length)
                throw new CaeException("The nodes of the grid of Surface " + surfaceId + " could not be placed on it.");
            for (int i = 0; i < free.Length; i++)
                xyz[free[i]] = new double[] { coor[3 * i], coor[3 * i + 1], coor[3 * i + 2] };
        }
        private static void Pin(int node, IntPtr tag, double[] point, IntPtr[] tags, double[][] xyz, bool[] isFixed,
                                Dictionary<IntPtr, int> tagNode)
        {
            tags[node] = tag;
            xyz[node] = point;
            isFixed[node] = true;
            tagNode[tag] = node;
        }
        /// <summary>
        /// The node that lies from the given node most nearly the way the edge runs from one point to the next; -1
        /// when there is none within MaxLineAngleDeg of that way.
        /// </summary>
        private static int GetMostAligned(IEnumerable<int> nodes, double[][] xyz, int from, double[] point, double[] next)
        {
            int best = -1;
            double bestCosine = Math.Cos(MaxLineAngleDeg * Math.PI / 180);
            double[] way = new double[] { next[0] - point[0], next[1] - point[1], next[2] - point[2] };
            double wayLength = Math.Sqrt(way[0] * way[0] + way[1] * way[1] + way[2] * way[2]);
            foreach (var node in nodes)
            {
                double dot = 0;
                double length = 0;
                for (int d = 0; d < 3; d++)
                {
                    double delta = xyz[node][d] - xyz[from][d];
                    dot += delta * way[d];
                    length += delta * delta;
                }
                double cosine = dot / (Math.Sqrt(length) * wayLength);
                if (cosine > bestCosine)
                {
                    bestCosine = cosine;
                    best = node;
                }
            }
            return best;
        }
        private static int GetNearest(IEnumerable<int> nodes, double[][] xyz, double[] point)
        {
            int nearest = -1;
            double nearestDistance = double.MaxValue;
            foreach (var node in nodes)
            {
                double distance = 0;
                for (int d = 0; d < 3; d++) distance += (xyz[node][d] - point[d]) * (xyz[node][d] - point[d]);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = node;
                }
            }
            return nearest;
        }
        /// <summary>
        /// The nodes gmsh meshed on an edge inside the surface, from its first vertex to its last. False for a closed
        /// edge, which starts and ends at one vertex, and for an edge gmsh has not meshed.
        /// </summary>
        private static bool GetChain(int surfaceId, int curveId, out List<IntPtr> tags, out List<double[]> xyz,
                                     out string reason)
        {
            reason = null;
            tags = null;
            xyz = null;
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(1, curveId, out _, out vertexIds);
            if (vertexIds.Length != 2 || vertexIds[0] == vertexIds[1])
            {
                reason = "Edge " + curveId + " inside it is closed";
                return false;
            }
            try
            {
                GmshThreeBlockMesher.GetSideNodes(surfaceId, vertexIds[0], vertexIds[1], new int[] { curveId }, out tags,
                                                  out xyz);
            }
            catch (CaeException ex)
            {
                reason = GmshLensMesher.ToReason(ex.Message);
                return false;
            }
            return true;
        }
        /// <summary>
        /// The coordinates of the nodes of the surface and of its boundary, by tag.
        /// </summary>
        private static Dictionary<IntPtr, double[]> GetSurfaceNodes(int surfaceId)
        {
            IntPtr[] tags;
            double[] coor;
            Gmsh.Model.Mesh.GetNodes(out tags, out coor, 2, surfaceId, true, false);
            Dictionary<IntPtr, double[]> tagXyz = new Dictionary<IntPtr, double[]>();
            for (int i = 0; i < tags.Length; i++)
                tagXyz[tags[i]] = new double[] { coor[3 * i], coor[3 * i + 1], coor[3 * i + 2] };
            return tagXyz;
        }
    }
}
