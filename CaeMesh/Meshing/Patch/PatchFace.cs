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
    /// A plane face split by straight cuts into patches (PatchPartition), as GmshPatchMesher meshes it. The loops run
    /// with the face on their left in its plane: the outer loop first, then the holes; vertex k of a loop starts its edge
    /// k, and the edges are numbered over all loops in that order. A point of the plane has the coordinates
    /// ToPlane gives in the frame, the second of them negated when the frame is mirrored.
    /// A cut runs between two points on the loops, each a vertex, by its index over all loops, or a point inside an edge
    /// at a share of the length of the edge from the vertex it starts at. A patch is a lattice of SubmapMapping or an
    /// annulus between its outer cycle and one hole; its pieces run with it on their left: parts of edges between two
    /// shares of their length, or cuts, forward from their start or reversed. A lattice gives every piece the direction
    /// of its first logical side, 0, 1, 2 and 3 for +i, +j, -i and -j, and the quarter turns it takes along the piece,
    /// where the piece splits into that many more logical sides of as many elements.
    /// A face split along a mirror line of its own names the image of every edge across that line, which runs
    /// against it. A curved face of one loop with four corners that stand out may name them as the corners of the
    /// transition strip it is laid as when its patches cannot be kept (GmshPatchMesher.LayStrip).
    /// </summary>
    [PmxType(2156)]
    public class PatchFace
    {
        // Variables
        private const double ShareTolerance = 1E-6;
        private const double CornerCountTolerance = 0.1;
        [PmxKey(0)] private int _faceId;
        [PmxKey(1)] private int[][] _loopEdgeIds;
        [PmxKey(2)] private int[][] _loopVertexIds;
        [PmxKey(3)] private double[] _frame;
        [PmxKey(4)] private bool _mirrored;
        [PmxKey(5)] private int[] _cutStartVertices;
        [PmxKey(6)] private int[] _cutStartEdges;
        [PmxKey(7)] private double[] _cutStartShares;
        [PmxKey(8)] private int[] _cutEndVertices;
        [PmxKey(9)] private int[] _cutEndEdges;
        [PmxKey(10)] private double[] _cutEndShares;
        [PmxKey(11)] private bool[] _annuli;
        [PmxKey(12)] private int[][] _pieceKinds;
        [PmxKey(13)] private int[][] _pieceIds;
        [PmxKey(14)] private double[][] _pieceFromShares;
        [PmxKey(15)] private double[][] _pieceToShares;
        [PmxKey(16)] private int[][] _pieceDirections;
        [PmxKey(17)] private int[][] _pieceEdgeTurns;
        [PmxKey(18)] private int[][] _pieceCycles;
        [PmxKey(19)] private double[] _cutLengths;
        [PmxKey(21)] private int[] _edgeImages;
        [PmxKey(22)] private bool _charted;
        [PmxKey(23)] private double[] _cutTurnsDeg;
        [PmxKey(24)] private int[] _stripCorners;
        [PmxKey(25)] private double[] _vertexAnglesDeg;
        [NonSerialized] private bool _laidAsStrip;


        // Properties
        public int FaceId { get { return _faceId; } }
        public int[][] LoopEdgeIds { get { return _loopEdgeIds; } }
        public int[][] LoopVertexIds { get { return _loopVertexIds; } }
        /// <summary>
        /// The centre, the normal and the two axes of the plane of the face, three coordinates each.
        /// </summary>
        public double[] Frame { get { return _frame; } }
        public bool IsMirrored { get { return _mirrored; } }
        /// <summary>
        /// A curved face, whose plane is its chart (PatchChart), made again from the mesh gmsh lays on it; its frame is
        /// not used.
        /// </summary>
        public bool IsCharted { get { return _charted; } }
        /// <summary>
        /// The angle the normal of a curved face turns through along every cut, every turn added whichever way it goes,
        /// in degrees; null for a plane face.
        /// </summary>
        public double[] CutTurnsDeg { get { return _cutTurnsDeg; } }
        /// <summary>
        /// The vertices of the outer loop, in its order, that are the four corners of the transition strip; null when the
        /// face has none.
        /// </summary>
        public int[] StripCorners { get { return _stripCorners; } }
        /// <summary>
        /// The angle on the face at every vertex over all loops, in degrees; null when it is not known.
        /// </summary>
        public double[] VertexAnglesDeg { get { return _vertexAnglesDeg; } }
        /// <summary>
        /// Whether the face is laid as its transition strip instead of its patches.
        /// </summary>
        public bool IsLaidAsStrip { get { return _laidAsStrip; } set { _laidAsStrip = value; } }
        public int NumberOfCuts { get { return _cutStartVertices.Length; } }
        public int[] CutStartVertices { get { return _cutStartVertices; } }
        public int[] CutStartEdges { get { return _cutStartEdges; } }
        public double[] CutStartShares { get { return _cutStartShares; } }
        public int[] CutEndVertices { get { return _cutEndVertices; } }
        public int[] CutEndEdges { get { return _cutEndEdges; } }
        public double[] CutEndShares { get { return _cutEndShares; } }
        public double[] CutLengths { get { return _cutLengths; } }
        public int NumberOfPatches { get { return _annuli.Length; } }
        public bool[] Annuli { get { return _annuli; } }
        public int[][] PieceKinds { get { return _pieceKinds; } }
        /// <summary>
        /// The index of the edge over all loops of every part of an edge, and of the cut of every cut.
        /// </summary>
        public int[][] PieceIds { get { return _pieceIds; } }
        public double[][] PieceFromShares { get { return _pieceFromShares; } }
        public double[][] PieceToShares { get { return _pieceToShares; } }
        public int[][] PieceDirections { get { return _pieceDirections; } }
        public int[][] PieceEdgeTurns { get { return _pieceEdgeTurns; } }
        /// <summary>
        /// The cycle of every piece of an annulus: 0 for the outer one, 1 for the hole.
        /// </summary>
        public int[][] PieceCycles { get { return _pieceCycles; } }
        /// <summary>
        /// The index over all loops of the mirror image of every edge, of an edge the mirror line crosses its own;
        /// null when the face was not split along a mirror line.
        /// </summary>
        public int[] EdgeImages { get { return _edgeImages; } }


        // Constructors
        public PatchFace(int faceId, int[][] loopEdgeIds, int[][] loopVertexIds, double[] frame, bool mirrored,
                         int[] cutStartVertices, int[] cutStartEdges, double[] cutStartShares, int[] cutEndVertices,
                         int[] cutEndEdges, double[] cutEndShares, double[] cutLengths, bool[] annuli, int[][] pieceKinds, int[][] pieceIds,
                         double[][] pieceFromShares, double[][] pieceToShares, int[][] pieceDirections,
                         int[][] pieceEdgeTurns, int[][] pieceCycles, int[] edgeImages = null, bool charted = false,
                         double[] cutTurnsDeg = null, int[] stripCorners = null, double[] vertexAnglesDeg = null)
        {
            _faceId = faceId;
            _loopEdgeIds = loopEdgeIds;
            _loopVertexIds = loopVertexIds;
            _frame = frame;
            _mirrored = mirrored;
            _cutStartVertices = cutStartVertices;
            _cutStartEdges = cutStartEdges;
            _cutStartShares = cutStartShares;
            _cutEndVertices = cutEndVertices;
            _cutEndEdges = cutEndEdges;
            _cutEndShares = cutEndShares;
            _cutLengths = cutLengths;
            _annuli = annuli;
            _pieceKinds = pieceKinds;
            _pieceIds = pieceIds;
            _pieceFromShares = pieceFromShares;
            _pieceToShares = pieceToShares;
            _pieceDirections = pieceDirections;
            _pieceEdgeTurns = pieceEdgeTurns;
            _pieceCycles = pieceCycles;
            _edgeImages = edgeImages;
            _charted = charted;
            _cutTurnsDeg = cutTurnsDeg;
            _stripCorners = stripCorners;
            _vertexAnglesDeg = vertexAnglesDeg;
        }


        // Methods
        /// <summary>
        /// The same face with other ids of its face and edges.
        /// </summary>
        public PatchFace WithIds(int faceId, Func<int, int> getEdgeId)
        {
            return new PatchFace(faceId, _loopEdgeIds.Select(loop => loop.Select(getEdgeId).ToArray()).ToArray(),
                                 _loopVertexIds, _frame, _mirrored, _cutStartVertices, _cutStartEdges,
                                 _cutStartShares, _cutEndVertices, _cutEndEdges, _cutEndShares, _cutLengths, _annuli, _pieceKinds,
                                 _pieceIds, _pieceFromShares, _pieceToShares, _pieceDirections, _pieceEdgeTurns,
                                 _pieceCycles, _edgeImages, _charted, _cutTurnsDeg,
                                 _stripCorners, _vertexAnglesDeg);
        }
        /// <summary>
        /// The same face with other ids of its face, edges and vertices.
        /// </summary>
        public PatchFace WithIds(int faceId, int[][] loopEdgeIds, int[][] loopVertexIds)
        {
            return new PatchFace(faceId, loopEdgeIds, loopVertexIds, _frame, _mirrored, _cutStartVertices,
                                 _cutStartEdges, _cutStartShares, _cutEndVertices, _cutEndEdges, _cutEndShares, _cutLengths, _annuli,
                                 _pieceKinds, _pieceIds, _pieceFromShares, _pieceToShares, _pieceDirections,
                                 _pieceEdgeTurns, _pieceCycles, _edgeImages, _charted, _cutTurnsDeg,
                                 _stripCorners, _vertexAnglesDeg);
        }
        /// <summary>
        /// The fewest elements a cut takes for the elements per full turn of the normal that the curvature of the surface
        /// asks for; one when it asks for none or the face is plane.
        /// </summary>
        public int GetCutMinimum(int cut, double elementsPerTurn)
        {
            if (_cutTurnsDeg == null || !(elementsPerTurn > 0)) return 1;
            return Math.Max(1, (int)Math.Ceiling(_cutTurnsDeg[cut] * elementsPerTurn / 360 - 1E-6));
        }
        /// <summary>
        /// Why the patches would put another number of elements at a point of the boundary than the boundary rule gives
        /// it (GetCornerCount): two at a point inside an edge, and at a vertex as many as its angle asks for, when the
        /// angles are known; null when they put the right number everywhere. A lattice corner that turns by t quarters
        /// takes 2 - t elements, an annulus two at every point of its cycles.
        /// </summary>
        public string GetBoundaryCountReason(Func<int, int> getEdgeId)
        {
            int[] loopStarts = new int[_loopEdgeIds.Length];
            int[] edgeLoops = new int[_loopEdgeIds.Sum(loop => loop.Length)];
            for (int l = 0, first = 0; l < _loopEdgeIds.Length; first += _loopEdgeIds[l].Length, l++)
            {
                loopStarts[l] = first;
                for (int k = 0; k < _loopEdgeIds[l].Length; k++) edgeLoops[first + k] = l;
            }
            Func<int, int> getEndVertex = edge =>
            {
                int l = edgeLoops[edge];
                return loopStarts[l] + (edge - loopStarts[l] + 1) % _loopEdgeIds[l].Length;
            };
            Func<int, int, double, string> getKey = (vertex, edge, share) =>
                vertex >= 0 ? "v" + vertex : share > 1 - ShareTolerance ? "v" + getEndVertex(edge) :
                share < ShareTolerance ? "v" + edge : "e" + edge + ":" + Math.Round(share / ShareTolerance);
            Dictionary<string, int> counts = new Dictionary<string, int>();
            Dictionary<string, int> keyEdges = new Dictionary<string, int>();
            for (int p = 0; p < NumberOfPatches; p++)
            {
                int m = _pieceKinds[p].Length;
                for (int i = 0; i < m; i++)
                {
                    int turn = _pieceEdgeTurns[p][i];
                    int id = _pieceIds[p][i];
                    if (_pieceKinds[p][i] == PatchPiece.EdgePart && turn != 0)
                        return "a lattice of its patches turns along Edge " + getEdgeId(id) + ", leaving " +
                               (2 - Math.Sign(turn)) + " elements at a point inside the edge";
                    int j = i + 1;
                    if (j == m || _pieceCycles[p][j] != _pieceCycles[p][i])
                        j = Enumerable.Range(0, m).First(k => _pieceCycles[p][k] == _pieceCycles[p][i]);
                    int numOfElements = 2;
                    if (!_annuli[p])
                    {
                        int junctionTurn = ((_pieceDirections[p][j] - _pieceDirections[p][i] - turn) % 4 + 4) % 4;
                        numOfElements = 2 - (junctionTurn == 3 ? -1 : junctionTurn);
                    }
                    string key;
                    int keyEdge;
                    if (_pieceKinds[p][i] == PatchPiece.EdgePart)
                    {
                        key = getKey(-1, id, _pieceToShares[p][i]);
                        keyEdge = id;
                    }
                    else if (_pieceKinds[p][i] == PatchPiece.ForwardCut)
                    {
                        key = getKey(_cutEndVertices[id], _cutEndEdges[id], _cutEndShares[id]);
                        keyEdge = _cutEndEdges[id];
                    }
                    else
                    {
                        key = getKey(_cutStartVertices[id], _cutStartEdges[id], _cutStartShares[id]);
                        keyEdge = _cutStartEdges[id];
                    }
                    int count;
                    counts.TryGetValue(key, out count);
                    counts[key] = count + numOfElements;
                    keyEdges[key] = keyEdge;
                }
            }
            foreach (var entry in counts)
            {
                if (entry.Key[0] == 'e')
                {
                    if (entry.Value != 2)
                        return "its patches leave " + entry.Value + " elements at a point inside Edge " +
                               getEdgeId(keyEdges[entry.Key]);
                    continue;
                }
                if (_vertexAnglesDeg == null) continue;
                int vertex = int.Parse(entry.Key.Substring(1));
                int expected = GetCornerCount(_vertexAnglesDeg[vertex]);
                if (entry.Value != expected)
                    return "its patches leave " + entry.Value + " elements at the vertex where Edge " + getEdgeId(vertex) +
                           " starts, whose angle of " + _vertexAnglesDeg[vertex].ToString("0.#") + " deg asks for " +
                           expected;
            }
            return null;
        }
        /// <summary>
        /// The number of elements the boundary rule gives a point of the boundary with the given angle on the face: the
        /// nearest number of quarter turns, one at least, and the larger of the two within CornerCountTolerance of half
        /// way.
        /// </summary>
        public static int GetCornerCount(double angleDeg)
        {
            double quarters = angleDeg / 90;
            if (Math.Abs(quarters - Math.Floor(quarters) - 0.5) < CornerCountTolerance)
                return (int)Math.Ceiling(quarters);
            return Math.Max(1, (int)Math.Round(quarters));
        }
        /// <summary>
        /// The point in the plane of the face.
        /// </summary>
        public double[] ToPlane(double[] point)
        {
            double[] r = new double[] { point[0] - _frame[0], point[1] - _frame[1], point[2] - _frame[2] };
            double u = r[0] * _frame[6] + r[1] * _frame[7] + r[2] * _frame[8];
            double v = r[0] * _frame[9] + r[1] * _frame[10] + r[2] * _frame[11];
            return new double[] { u, _mirrored ? -v : v };
        }
        /// <summary>
        /// The point in space of the point in the plane of the face.
        /// </summary>
        public double[] FromPlane(double[] uv)
        {
            double v = _mirrored ? -uv[1] : uv[1];
            return new double[] { _frame[0] + uv[0] * _frame[6] + v * _frame[9],
                                  _frame[1] + uv[0] * _frame[7] + v * _frame[10],
                                  _frame[2] + uv[0] * _frame[8] + v * _frame[11] };
        }
    }
}
