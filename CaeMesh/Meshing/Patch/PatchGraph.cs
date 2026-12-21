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

namespace CaeMesh
{
    /// <summary>
    /// The loops of a plane face and the straight cuts across it as a planar graph in the plane of the face: its nodes
    /// are the vertices of the loops and the ends of the cuts, its edges the parts of the CAD edges between the nodes on
    /// them and the cuts. The regions are the cycles of the graph with the face on their left, each outer cycle with the
    /// holes it holds. The loops are given with the face on the left of every edge: the outer loop counterclockwise,
    /// the holes clockwise; vertex k of a loop starts its edge k, and vertices and edges are numbered over all loops.
    /// </summary>
    public class PatchGraph
    {
        // Variables
        private readonly double[][][] _cadPolylines;
        private readonly double[] _cadLengths;
        private readonly int[] _cadEndVertices;
        private readonly List<double[]> _nodePoints;
        private readonly List<PatchGraphEdge> _edges;
        private readonly List<PatchCut> _cuts;
        private const double NodeTolerance = 1E-9;


        // Properties
        public int NumberOfVertices { get { return _cadPolylines.Length; } }
        public double[][][] CadPolylines { get { return _cadPolylines; } }
        public double[] CadLengths { get { return _cadLengths; } }
        public List<double[]> NodePoints { get { return _nodePoints; } }
        public List<PatchGraphEdge> Edges { get { return _edges; } }
        public List<PatchCut> Cuts { get { return _cuts; } }


        // Constructors
        public PatchGraph(double[][][][] loops)
        {
            int numOfEdges = loops.Sum(loop => loop.Length);
            _cadPolylines = new double[numOfEdges][][];
            _cadLengths = new double[numOfEdges];
            _cadEndVertices = new int[numOfEdges];
            _nodePoints = new List<double[]>();
            _edges = new List<PatchGraphEdge>();
            _cuts = new List<PatchCut>();
            int first = 0;
            foreach (var loop in loops)
            {
                for (int k = 0; k < loop.Length; k++)
                {
                    _cadPolylines[first + k] = loop[k];
                    _cadLengths[first + k] = PatchPiece.GetLength(loop[k]);
                    _cadEndVertices[first + k] = first + (k + 1) % loop.Length;
                    _nodePoints.Add(loop[k][0]);
                }
                first += loop.Length;
            }
            for (int e = 0; e < numOfEdges; e++)
                _edges.Add(new PatchGraphEdge(e, _cadEndVertices[e], e, 0, _cadLengths[e], -1, _cadPolylines[e]));
        }
        private PatchGraph(PatchGraph graph)
        {
            _cadPolylines = graph._cadPolylines;
            _cadLengths = graph._cadLengths;
            _cadEndVertices = graph._cadEndVertices;
            _nodePoints = new List<double[]>(graph._nodePoints);
            _edges = new List<PatchGraphEdge>(graph._edges);
            _cuts = new List<PatchCut>(graph._cuts);
        }


        // Methods
        public PatchGraph Clone()
        {
            return new PatchGraph(this);
        }
        /// <summary>
        /// The node at the point, which is added and splits the edge of the graph it lies on when it is no node yet;
        /// -1 when the point lies on no CAD edge.
        /// </summary>
        public int GetNode(PatchPoint point)
        {
            if (point.IsVertex) return point.Vertex;
            int cadEdge = point.CadEdge;
            double along = point.Along;
            double tolerance = NodeTolerance * Math.Max(1, _cadLengths[cadEdge]);
            for (int i = 0; i < _edges.Count; i++)
            {
                PatchGraphEdge edge = _edges[i];
                if (edge.CadEdge != cadEdge || along < edge.From - tolerance || along > edge.To + tolerance) continue;
                if (along - edge.From <= tolerance) return edge.Start;
                if (edge.To - along <= tolerance) return edge.End;
                int node = _nodePoints.Count;
                _nodePoints.Add(PatchPiece.PointAt(_cadPolylines[cadEdge], along));
                _edges[i] = new PatchGraphEdge(edge.Start, node, cadEdge, edge.From, along, -1,
                                               PatchPiece.GetPart(_cadPolylines[cadEdge], edge.From, along));
                _edges.Add(new PatchGraphEdge(node, edge.End, cadEdge, along, edge.To, -1,
                                              PatchPiece.GetPart(_cadPolylines[cadEdge], along, edge.To)));
                return node;
            }
            return -1;
        }
        /// <summary>
        /// Adds the straight cut between the points, false when a point lies on no CAD edge or the cut joins one node.
        /// </summary>
        public bool AddCut(PatchCut cut)
        {
            int start = GetNode(cut.Start);
            int end = GetNode(cut.End);
            if (start < 0 || end < 0 || start == end) return false;
            _edges.Add(new PatchGraphEdge(start, end, -1, 0, 0, _cuts.Count,
                                          new double[][] { _nodePoints[start], _nodePoints[end] }));
            _cuts.Add(cut);
            return true;
        }
        public double[] GetPoint(PatchPoint point)
        {
            if (point.IsVertex) return _cadPolylines[point.Vertex][0];
            return PatchPiece.PointAt(_cadPolylines[point.CadEdge], point.Along);
        }
        /// <summary>
        /// The regions of the graph: the cycles of pieces with the face on their left, every edge of a CAD edge run in
        /// its own direction and every cut both ways; an outer cycle runs counterclockwise and takes the clockwise
        /// cycles inside it, smallest first, as its holes.
        /// </summary>
        public List<PatchRegion> GetRegions()
        {
            List<PatchPiece> halfEdges = new List<PatchPiece>();
            for (int i = 0; i < _edges.Count; i++)
            {
                PatchGraphEdge edge = _edges[i];
                if (edge.IsCut)
                {
                    double length = PatchPiece.GetLength(edge.Points);
                    halfEdges.Add(new PatchPiece(PatchPiece.ForwardCut, edge.Cut, i, edge.Start, edge.End, 0, length,
                                                 edge.Points));
                    halfEdges.Add(new PatchPiece(PatchPiece.ReversedCut, edge.Cut, i, edge.End, edge.Start, 0, length,
                                                 edge.Points.Reverse().ToArray()));
                }
                else halfEdges.Add(new PatchPiece(PatchPiece.EdgePart, edge.CadEdge, i, edge.Start, edge.End, edge.From,
                                                  edge.To, edge.Points));
            }
            Dictionary<int, List<int>> outgoing = new Dictionary<int, List<int>>();
            for (int h = 0; h < halfEdges.Count; h++)
            {
                List<int> list;
                if (!outgoing.TryGetValue(halfEdges[h].StartNode, out list))
                {
                    list = new List<int>();
                    outgoing.Add(halfEdges[h].StartNode, list);
                }
                list.Add(h);
            }
            // The next piece of a cycle at a node is the first piece out of it clockwise from the way back
            bool[] used = new bool[halfEdges.Count];
            List<PatchPiece[]> outers = new List<PatchPiece[]>();
            List<PatchPiece[]> holes = new List<PatchPiece[]>();
            for (int h = 0; h < halfEdges.Count; h++)
            {
                if (used[h]) continue;
                List<PatchPiece> cycle = new List<PatchPiece>();
                int current = h;
                while (!used[current])
                {
                    used[current] = true;
                    PatchPiece piece = halfEdges[current];
                    cycle.Add(piece);
                    List<int> candidates;
                    if (!outgoing.TryGetValue(piece.EndNode, out candidates)) break;
                    double[] back = piece.EndTangent;
                    double backAngle = Math.Atan2(-back[1], -back[0]);
                    int next = -1;
                    double bestAngle = double.MaxValue;
                    foreach (var candidate in candidates)
                    {
                        PatchPiece other = halfEdges[candidate];
                        bool twin = other.GraphEdge == piece.GraphEdge && other.EndNode == piece.StartNode;
                        double[] tangent = other.StartTangent;
                        double clockwise = backAngle - Math.Atan2(tangent[1], tangent[0]);
                        while (clockwise <= 1E-12) clockwise += 2 * Math.PI;
                        while (clockwise > 2 * Math.PI) clockwise -= 2 * Math.PI;
                        if (twin) clockwise = 2 * Math.PI + 1;
                        if (clockwise < bestAngle)
                        {
                            bestAngle = clockwise;
                            next = candidate;
                        }
                    }
                    if (next < 0) break;
                    current = next;
                }
                if (cycle.Count == 0 || cycle[cycle.Count - 1].EndNode != cycle[0].StartNode) continue;
                PatchPiece[] pieces = cycle.ToArray();
                if (PatchRegion.GetSignedArea(pieces) > 0) outers.Add(pieces);
                else holes.Add(pieces);
            }
            List<PatchRegion> regions = new List<PatchRegion>();
            List<List<PatchPiece[]>> regionHoles = outers.Select(outer => new List<PatchPiece[]>()).ToList();
            double[] areas = outers.Select(PatchRegion.GetSignedArea).ToArray();
            foreach (var hole in holes)
            {
                double[] point = GetInnerTestPoint(hole);
                int owner = -1;
                for (int o = 0; o < outers.Count; o++)
                {
                    if (PatchRegion.Contains(outers[o], point) && (owner < 0 || areas[o] < areas[owner])) owner = o;
                }
                if (owner >= 0) regionHoles[owner].Add(hole);
            }
            for (int o = 0; o < outers.Count; o++) regions.Add(new PatchRegion(outers[o], regionHoles[o]));
            return regions;
        }
        private static double[] GetInnerTestPoint(PatchPiece[] cycle)
        {
            double[][] points = cycle[0].Points;
            if (points.Length > 2) return points[1];
            return new double[] { 0.5 * (points[0][0] + points[1][0]), 0.5 * (points[0][1] + points[1][1]) };
        }
        /// <summary>
        /// The CAD edge and the distance along it of the node, or its vertex.
        /// </summary>
        public PatchPoint GetPatchPoint(int node)
        {
            if (node < NumberOfVertices) return new PatchPoint(node);
            foreach (var edge in _edges)
            {
                if (edge.IsCut) continue;
                if (edge.Start == node) return new PatchPoint(edge.CadEdge, edge.From);
                if (edge.End == node) return new PatchPoint(edge.CadEdge, edge.To);
            }
            return null;
        }
    }
}
