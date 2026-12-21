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
    /// The grid of a plane face of one loop with two rows of quads along every run of its edges that turns on a curve
    /// (SubmapFace.GetArcStrips): a concave arc that turns twice between two shoulders running the same way, as a
    /// notch does, or a run from corner to corner that turns once, against the loop as the side of an L with a filleted
    /// inner corner does or with it as a rounded corner does. Laid on the face alone, the lattice turns at nodes of the
    /// curve, which lie in three quads, or in one at a rounded corner, on a smooth boundary. Here the rows run from corner to corner: their ends are the first two intervals of the edges at
    /// either end, so a corner lies in one quad and the node after it in two, and every node of the run in two. The core
    /// is mapped on the face less the rows: the edges at the ends two intervals shorter and the run one logical edge for
    /// every direction it runs in (SubmapFace.GetStripCoreGroupCounts), so that its turns lie on the outer side of the
    /// rows, where three quads of the core and two of the rows make five, or one of the core and two of the rows three
    /// at a rounded corner. A run that turns twice keeps the counts of the
    /// face; one that turns once needs counts balanced for its rows (SubmapFace.GetSidePairs), and with other counts
    /// the face is laid without the rows. The rows are as thick as the two end intervals at either end, the thickness
    /// passing from one to the other along the run, and each is MinLayerShare of the length of the elements along the
    /// run at least. The grid is kept when no quad folds and no corner falls below SubmapFaceDetector.MinScaledJacobian.
    /// </summary>
    internal static class GmshArcStrip
    {
        // Variables
        /// <summary>
        /// The thinnest row along a run, as a share of the mean length of the elements along it.
        /// </summary>
        public const double MinLayerShare = 1.0 / 3;


        // Methods
        /// <summary>
        /// The grid with the rows along every run of the face, on the nodes of its logical edges: the quads, the inner
        /// nodes, those of the core first, then those on the outer side of the rows and those between them, the worst
        /// scaled Jacobian of a quad corner and the nodes between the rows. False when the face has no such run, the
        /// counts give no core or the grid is not kept.
        /// </summary>
        public static bool TryMap(SubmapFace face, int[] directions, double[][][] edgeXyz, double[][][] edgeUv,
                                  out SubmapGrid grid, out int[][] quads, out double[][] innerUv,
                                  out double[][] innerXyz, out double quality, out int[] middleNodes)
        {
            grid = null;
            quads = null;
            innerUv = null;
            innerXyz = null;
            quality = double.NaN;
            middleNodes = null;
            if (face.WithoutArcStrips) return false;
            int surfaceId = face.FaceId;
            int numOfEdges = edgeUv.Length;
            int[] counts = edgeUv.Select(edge => edge.Length - 1).ToArray();
            List<int[]> runs = face.GetArcStrips();
            if (runs.Count == 0) return false;
            // The face lies on the left of the loop in the parameters where it turns to the left
            double[][] loopUv = edgeUv.SelectMany(edge => edge.Take(edge.Length - 1)).ToArray();
            double faceSide = ThreeBlockMapping.GetSignedArea(loopUv, loopUv.Length) < 0 ? -1 : 1;
            // The edges at the ends lose two intervals to every end of rows on them
            int[] removedAtStart = new int[numOfEdges];
            int[] removedAtEnd = new int[numOfEdges];
            int[] runOfEdge = Enumerable.Repeat(-1, numOfEdges).ToArray();
            var strips = new List<Strip>();
            foreach (var run in runs)
            {
                int[] groupCounts = SubmapFace.GetStripCoreGroupCounts(directions, counts, run[0], run[1]);
                if (groupCounts == null) return false;
                Strip strip = CreateStrip(surfaceId, run[0], run[1], numOfEdges, counts, edgeXyz, edgeUv, faceSide);
                if (strip == null) return false;
                strip.GroupCounts = groupCounts;
                strip.GroupDirections = new List<int>();
                for (int e = run[0]; ; e = (e + 1) % numOfEdges)
                {
                    if (runOfEdge[e] >= 0) return false;
                    runOfEdge[e] = strips.Count;
                    if (strip.GroupDirections.Count == 0 || strip.GroupDirections.Last() != directions[e])
                        strip.GroupDirections.Add(directions[e]);
                    if (e == run[1]) break;
                }
                removedAtEnd[(run[0] + numOfEdges - 1) % numOfEdges] += 2;
                removedAtStart[(run[1] + 1) % numOfEdges] += 2;
                strips.Add(strip);
            }
            for (int e = 0; e < numOfEdges; e++)
            {
                if (runOfEdge[e] < 0 && counts[e] - removedAtStart[e] - removedAtEnd[e] < 1) return false;
            }
            // The loop the core is mapped on, from an edge outside every run: the edges outside the runs, shortened at
            // the ends of the runs, and the runs one logical edge for every direction along the outer side of the rows
            int start = Enumerable.Range(0, numOfEdges).First(e => runOfEdge[e] < 0);
            var coreUv = new List<double[][]>();
            var coreXyz = new List<double[][]>();
            var coreDirections = new List<int>();
            var coreEdges = new List<(int Edge, int Strip, int Offset)>();
            for (int step = 0; step < numOfEdges; step++)
            {
                int e = (start + step) % numOfEdges;
                if (runOfEdge[e] < 0)
                {
                    int first = removedAtStart[e];
                    int length = edgeUv[e].Length - removedAtStart[e] - removedAtEnd[e];
                    coreUv.Add(edgeUv[e].Skip(first).Take(length).ToArray());
                    coreXyz.Add(edgeXyz[e].Skip(first).Take(length).ToArray());
                    coreDirections.Add(directions[e]);
                    coreEdges.Add((e, -1, first));
                    continue;
                }
                Strip strip = strips[runOfEdge[e]];
                if (e != strip.First) continue;
                for (int g = 0, offset = 0; g < strip.GroupCounts.Length; offset += strip.GroupCounts[g], g++)
                {
                    coreUv.Add(strip.OuterUv.Skip(offset).Take(strip.GroupCounts[g] + 1).ToArray());
                    coreXyz.Add(strip.OuterXyz.Skip(offset).Take(strip.GroupCounts[g] + 1).ToArray());
                    coreDirections.Add(strip.GroupDirections[g]);
                    coreEdges.Add((-1, runOfEdge[e], offset));
                }
            }
            SubmapGrid core;
            try
            {
                core = SubmapMapping.Map(new int[][] { coreDirections.ToArray() },
                                         new double[][][][] { coreUv.ToArray() },
                                         new double[][][][] { coreXyz.ToArray() }, new int[0][], uv =>
                                         {
                                             Gmsh.Model.GetValue(2, surfaceId, uv, out double[] coor);
                                             return coor;
                                         }, false, false, null);
            }
            catch (CaeException)
            {
                return false;
            }
            if (core.NumberOfFoldedQuads > 0) return false;
            // The nodes of the final grid: the boundary nodes of the logical edges of the face, the inner nodes of the
            // core, the nodes on the outer side of the rows and those between them
            SubmapGrid boundary = new SubmapGrid(directions, counts, new int[] { numOfEdges }, null, new double[0][],
                                                 new double[0][], new int[0][], 0, 0, false);
            int numOfBoundaryNodes = boundary.NumberOfBoundaryNodes;
            List<double[]> allUv = new List<double[]>(core.InnerUv);
            List<double[]> allXyz = new List<double[]>(core.InnerXyz);
            foreach (var strip in strips)
            {
                int n = strip.N;
                int before = (strip.First + numOfEdges - 1) % numOfEdges;
                int after = (strip.Last + 1) % numOfEdges;
                strip.OuterIds = new int[n + 1];
                strip.MiddleIds = new int[n + 1];
                strip.ChainIds = new int[n + 1];
                strip.OuterIds[0] = boundary.GetBoundaryNodeId(before, counts[before] - 2);
                strip.MiddleIds[0] = boundary.GetBoundaryNodeId(before, counts[before] - 1);
                strip.OuterIds[n] = boundary.GetBoundaryNodeId(after, 2);
                strip.MiddleIds[n] = boundary.GetBoundaryNodeId(after, 1);
                for (int j = 1; j < n; j++)
                {
                    strip.OuterIds[j] = numOfBoundaryNodes + allUv.Count;
                    allUv.Add(strip.OuterUv[j]);
                    allXyz.Add(strip.OuterXyz[j]);
                }
                for (int j = 1; j < n; j++)
                {
                    strip.MiddleIds[j] = numOfBoundaryNodes + allUv.Count;
                    allUv.Add(strip.MiddleUv[j]);
                    allXyz.Add(strip.MiddleXyz[j]);
                }
                for (int j = 0, e = strip.First, i = 0; j <= n; j++, i++)
                {
                    while (i > counts[e] && e != strip.Last)
                    {
                        i -= counts[e];
                        e = (e + 1) % numOfEdges;
                    }
                    strip.ChainIds[j] = boundary.GetBoundaryNodeId(e, i);
                }
            }
            // The core quads on the final nodes
            Func<int, int> toFinal = id =>
            {
                if (id >= core.NumberOfBoundaryNodes) return numOfBoundaryNodes + id - core.NumberOfBoundaryNodes;
                core.TryGetBoundaryNode(id, out int k, out int i);
                var coreEdge = coreEdges[k];
                if (coreEdge.Strip >= 0) return strips[coreEdge.Strip].OuterIds[coreEdge.Offset + i];
                return boundary.GetBoundaryNodeId(coreEdge.Edge, coreEdge.Offset + i);
            };
            List<int[]> allQuads = core.Quads.Select(quad => quad.Select(toFinal).ToArray()).ToList();
            int numOfCoreQuads = allQuads.Count;
            foreach (var strip in strips)
            {
                for (int j = 0; j < strip.N; j++)
                {
                    allQuads.Add(new int[] { strip.ChainIds[j], strip.ChainIds[j + 1], strip.MiddleIds[j + 1],
                                             strip.MiddleIds[j] });
                    allQuads.Add(new int[] { strip.MiddleIds[j], strip.MiddleIds[j + 1], strip.OuterIds[j + 1],
                                             strip.OuterIds[j] });
                }
            }
            // Smoothed together in the frame of the loop, in which lengths and angles are those in space
            double[][] outerUv = loopUv.Concat(new[] { loopUv[0] }).ToArray();
            double[][] outerXyz = edgeXyz.SelectMany(edge => edge.Take(edge.Length - 1)).ToArray();
            outerXyz = outerXyz.Concat(new[] { outerXyz[0] }).ToArray();
            double[][] none = new double[0][];
            double[] w = ThreeBlockMapping.GetMetricFrame(new double[][][] { outerUv, none, none },
                                                          new double[][][] { outerXyz, none, none });
            int numOfNodes = numOfBoundaryNodes + allUv.Count;
            double[][] points = new double[numOfNodes][];
            for (int b = 0; b < numOfBoundaryNodes; b++) points[b] = ThreeBlockMapping.ToFrame(w, loopUv[b]);
            for (int n = 0; n < allUv.Count; n++)
                points[numOfBoundaryNodes + n] = ThreeBlockMapping.ToFrame(w, allUv[n]);
            double orientation = ThreeBlockMapping.GetSignedArea(points, numOfBoundaryNodes) < 0 ? -1 : 1;
            int[][] finalQuads = allQuads.ToArray();
            for (int q = numOfCoreQuads; q < finalQuads.Length; q++)
            {
                if (GetSignedQuadArea(points, finalQuads[q]) * orientation < 0) Array.Reverse(finalQuads[q]);
            }
            int[][] neighbours = ThreeBlockMapping.GetNeighbours(numOfNodes, finalQuads.ToList());
            QuadSmoothing.GetCorners(finalQuads, numOfNodes, numOfBoundaryNodes, out int[] cornerStart,
                                     out int[] cornerQuads, out int[] cornerIndices);
            if (QuadSmoothing.CountFoldedElements(points, finalQuads, orientation) > 0)
                QuadSmoothing.Untangle(points, neighbours, finalQuads, cornerStart, cornerQuads, cornerIndices,
                                       numOfBoundaryNodes, orientation);
            QuadSmoothing.LowerConditionEnergy(points, neighbours, finalQuads, cornerStart, cornerQuads, cornerIndices,
                                               numOfBoundaryNodes, orientation);
            int numOfFoldedQuads = QuadSmoothing.CountFoldedElements(points, finalQuads, orientation);
            quality = QuadSmoothing.GetMinScaledJacobian(points, finalQuads, orientation);
            if (numOfFoldedQuads > 0 || !(quality >= SubmapFaceDetector.MinScaledJacobian)) return false;
            //
            innerUv = new double[allUv.Count][];
            innerXyz = new double[allUv.Count][];
            for (int n = 0; n < allUv.Count; n++)
            {
                innerUv[n] = ThreeBlockMapping.FromFrame(w, points[numOfBoundaryNodes + n]);
                Gmsh.Model.GetValue(2, surfaceId, innerUv[n], out innerXyz[n]);
            }
            quads = finalQuads;
            middleNodes = strips.SelectMany(strip => strip.MiddleIds.Skip(1).Take(strip.N - 1)).ToArray();
            grid = new SubmapGrid(directions, counts, new int[] { numOfEdges }, null, innerUv, innerXyz, quads, 0,
                                  quality, false);
            return true;
        }
        private static double GetSignedQuadArea(double[][] points, int[] quad)
        {
            double area = 0;
            for (int c = 0; c < 4; c++)
            {
                double[] a = points[quad[c]];
                double[] b = points[quad[(c + 1) % 4]];
                area += a[0] * b[1] - b[0] * a[1];
            }
            return 0.5 * area;
        }
        /// <summary>
        /// The rows along the run of logical edges from first to last: the nodes of their outer side, a row thickness
        /// into the face from every node of the run across it, and of the line between them. Null where a row would be
        /// thinner than MinLayerShare of the elements along the run or a node cannot be placed on the surface.
        /// </summary>
        private static Strip CreateStrip(int surfaceId, int first, int last, int numOfEdges, int[] counts,
                                         double[][][] edgeXyz, double[][][] edgeUv, double faceSide)
        {
            int before = (first + numOfEdges - 1) % numOfEdges;
            int after = (last + 1) % numOfEdges;
            List<double[]> chainXyz = new List<double[]>();
            List<double[]> chainUv = new List<double[]>();
            for (int e = first; ; e = (e + 1) % numOfEdges)
            {
                int skip = chainXyz.Count == 0 ? 0 : 1;
                chainXyz.AddRange(edgeXyz[e].Skip(skip));
                chainUv.AddRange(edgeUv[e].Skip(skip));
                if (e == last) break;
            }
            int n = chainXyz.Count - 1;
            double[] cornerFirst = edgeXyz[before][counts[before]];
            double[] cornerLast = edgeXyz[after][0];
            double thicknessFirst = GmshPoleChart.GetDistance(cornerFirst, edgeXyz[before][counts[before] - 2]);
            double thicknessLast = GmshPoleChart.GetDistance(cornerLast, edgeXyz[after][2]);
            double shareFirst = GmshPoleChart.GetDistance(cornerFirst, edgeXyz[before][counts[before] - 1]) /
                                thicknessFirst;
            double shareLast = GmshPoleChart.GetDistance(cornerLast, edgeXyz[after][1]) / thicknessLast;
            double length = 0;
            for (int j = 0; j < n; j++) length += GmshPoleChart.GetDistance(chainXyz[j], chainXyz[j + 1]) / n;
            if (Math.Min(thicknessFirst * Math.Min(shareFirst, 1 - shareFirst),
                         thicknessLast * Math.Min(shareLast, 1 - shareLast)) < MinLayerShare * length) return null;
            //
            Strip strip = new Strip
            {
                First = first,
                Last = last,
                N = n,
                OuterUv = new double[n + 1][],
                OuterXyz = new double[n + 1][],
                MiddleUv = new double[n + 1][],
                MiddleXyz = new double[n + 1][]
            };
            strip.OuterUv[0] = edgeUv[before][counts[before] - 2];
            strip.OuterXyz[0] = edgeXyz[before][counts[before] - 2];
            strip.MiddleUv[0] = edgeUv[before][counts[before] - 1];
            strip.MiddleXyz[0] = edgeXyz[before][counts[before] - 1];
            strip.OuterUv[n] = edgeUv[after][2];
            strip.OuterXyz[n] = edgeXyz[after][2];
            strip.MiddleUv[n] = edgeUv[after][1];
            strip.MiddleXyz[n] = edgeXyz[after][1];
            for (int j = 1; j < n; j++)
            {
                double f = (double)j / n;
                double thickness = (1 - f) * thicknessFirst + f * thicknessLast;
                double share = (1 - f) * shareFirst + f * shareLast;
                double[] previous = chainUv[j - 1];
                double[] next = chainUv[j + 1];
                double tu = next[0] - previous[0];
                double tv = next[1] - previous[1];
                double tangentLength = Math.Sqrt(tu * tu + tv * tv);
                if (!(tangentLength > 0)) return null;
                double[] across = new double[] { -faceSide * tv / tangentLength, faceSide * tu / tangentLength };
                double probe = 1E-3 * tangentLength;
                Gmsh.Model.GetValue(2, surfaceId, new double[] { chainUv[j][0] + probe * across[0],
                                                                 chainUv[j][1] + probe * across[1] },
                                    out double[] probeXyz);
                if (probeXyz.Length != 3) return null;
                double metric = GmshPoleChart.GetDistance(probeXyz, chainXyz[j]) / probe;
                if (!(metric > 0)) return null;
                double step = thickness / metric;
                strip.OuterUv[j] = new double[] { chainUv[j][0] + step * across[0], chainUv[j][1] + step * across[1] };
                strip.MiddleUv[j] = new double[] { chainUv[j][0] + share * step * across[0],
                                                   chainUv[j][1] + share * step * across[1] };
                Gmsh.Model.GetValue(2, surfaceId, strip.OuterUv[j], out strip.OuterXyz[j]);
                Gmsh.Model.GetValue(2, surfaceId, strip.MiddleUv[j], out strip.MiddleXyz[j]);
                if (strip.OuterXyz[j].Length != 3 || strip.MiddleXyz[j].Length != 3) return null;
            }
            return strip;
        }
        private class Strip
        {
            public int First;
            public int Last;
            public int N;
            public double[][] OuterUv;
            public double[][] OuterXyz;
            public double[][] MiddleUv;
            public double[][] MiddleXyz;
            public int[] GroupCounts;
            public List<int> GroupDirections;
            public int[] OuterIds;
            public int[] MiddleIds;
            public int[] ChainIds;
        }
    }
}
