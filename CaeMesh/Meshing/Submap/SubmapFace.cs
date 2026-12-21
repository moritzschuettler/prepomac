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
    /// A face of a geometry part that is meshed by SubmapMapping: its one boundary loop as the vertices and the edges
    /// in the order the loop runs, every edge with the logical direction it runs in. Edge k runs from vertex k to
    /// vertex k + 1, and the directions turn left at an end, keep their way at a side and turn right at a corner, so
    /// that the logical loop is counter-clockwise.
    /// An edge may also turn in its middle, as a fillet does: such a turn edge is two logical edges, its first half in
    /// the direction of the edge and its second half turned by the turn of the edge, each with half its elements, so
    /// it needs an even number of them. An edge that turns by about 180°, a half circle, turns twice, at a quarter and
    /// at three quarters of its length: three logical edges of a quarter, a half and a quarter of its elements, so it
    /// needs a multiple of four. The logical loop, in which every turn edge is replaced by its pieces, is the one
    /// SubmapMapping maps; the edges are counted, balanced and named by their geometric ids. The sums over the sides
    /// of a loop list every logical edge as many times as its share of a common denominator: 1 without turn edges, 2
    /// with single turns only and 4 with a double turn, a whole edge then listed four times, a half twice and a quarter
    /// once, so that the sums stay integral.
    /// A face may have holes with corners: every hole is a SubmapFace of the same face id with its own vertices, edges,
    /// angles and edge turns and no holes of its own, traversed with the face on the same side as the outer loop, so
    /// that its logical loop is clockwise. Its directions are those of the logical frame of the outer loop. Every
    /// member of the logical view works on one loop; the members named All work on all loops, the outer one first.
    /// A hole may be round, a circle of one closed edge or of edges of equal length: its directions are not used, and
    /// in the lattice it is a square of a quarter of its elements on each side, its logical loop -j, -i, +j, +i from
    /// the corner SubmapHolePlacement finds once the counts are known. Its elements must be a multiple of four and
    /// evenly spread, so all its edges carry as many. A circle whose edges are of unequal length, as a sweep splits it
    /// at the vertices of the other end, spreads them evenly by giving every edge its own share, and only the number
    /// around it is a multiple of four.
    /// </summary>
    [PmxType(2148)]
    public class SubmapFace
    {
        // Variables                                                                                                                
        [PmxKey(0)] private int _faceId;
        [PmxKey(1)] private int[] _vertexNodeIds;
        [PmxKey(2)] private int[] _edgeIds;
        [PmxKey(3)] private int[] _edgeDirections;
        [PmxKey(4)] private double[] _vertexAnglesDeg;
        [PmxKey(5)] private int[] _edgeTurns;
        [PmxKey(6)] private SubmapFace[] _holes;
        [PmxKey(7)] private bool _isRound;
        [PmxKey(8)] private bool _hasUnequalRoundEdges;
        [PmxKey(9)] private bool _hasSearchedTurns;
        [NonSerialized] private bool _withoutArcStrips;
        /// <summary>
        /// How far from a right angle a corner a strip of rows ends at may lie, and from a straight one a vertex along
        /// the strip.
        /// </summary>
        private const double StripCornerToleranceDeg = 30;
        private const double StripSmoothToleranceDeg = 10;
        private const double SeparationTolerance = 1E-3;
        /// <summary>
        /// The fewest elements around a round hole: a square of four elements on each side in the lattice, so that the
        /// grid does not crowd into a hole of a few elements.
        /// </summary>
        public const int MinNumberOfElementsRound = 16;
        /// <summary>
        /// How much longer than the distance of a close hole corner along it an element at an end of the outer loop may
        /// be: the corner of the cell at the hole corner then keeps a scaled Jacobian of about 0.3.
        /// </summary>
        public const double CornerElementFactor = 1.7;
        private static readonly int[] DirectionX = new int[] { 1, 0, -1, 0 };
        private static readonly int[] DirectionY = new int[] { 0, 1, 0, -1 };


        // Properties                                                                                                               
        public int FaceId { get { return _faceId; } }
        /// <summary>
        /// The vertex node ids of the loop: vertex k is where edge k - 1 ends and edge k starts.
        /// </summary>
        public int[] VertexNodeIds { get { return _vertexNodeIds; } }
        public int[] EdgeIds { get { return _edgeIds; } }
        /// <summary>
        /// The logical direction of every edge: 0, 1, 2 and 3 for +i, +j, -i and -j; of a turn edge that of its first
        /// half.
        /// </summary>
        public int[] EdgeDirections { get { return _edgeDirections; } }
        /// <summary>
        /// The interior angle of the face at every vertex.
        /// </summary>
        public double[] VertexAnglesDeg { get { return _vertexAnglesDeg; } }
        /// <summary>
        /// The turn every edge makes in its middle: 1 to the left, -1 to the right and 0 for none; 2 and -2 for an edge
        /// that turns twice; null for none at all.
        /// </summary>
        public int[] EdgeTurns { get { return _edgeTurns; } }
        public bool HasTurnEdges
        {
            get
            {
                if (_edgeTurns == null) return false;
                foreach (var turn in _edgeTurns)
                {
                    if (turn != 0) return true;
                }
                return false;
            }
        }
        /// <summary>
        /// Whether the loop is a round hole, whose logical loop SubmapHolePlacement starts.
        /// </summary>
        public bool IsRound { get { return _isRound; } }
        /// <summary>
        /// Whether the turns of the face were found by search (SubmapFaceDetector.DetectByTurnSearch) and not told by
        /// the angles of its vertices. Such a face takes the numbers of elements the structured faces beside it carry,
        /// is kept with a grid of SubmapFaceDetector.MinSearchedGridQuality, and its edges are not matched across.
        /// </summary>
        public bool HasSearchedTurns { get { return _hasSearchedTurns; } set { _hasSearchedTurns = value; } }
        /// <summary>
        /// Whether the loop is a round hole whose edges are of unequal length, each carrying its own number of elements.
        /// </summary>
        public bool HasUnequalRoundEdges { get { return _hasUnequalRoundEdges; } }
        /// <summary>
        /// The ids of the edges that turn in their middle, in loop order.
        /// </summary>
        public int[] TurnEdgeIds
        {
            get
            {
                List<int> turnEdgeIds = new List<int>();
                for (int k = 0; k < _edgeIds.Length; k++)
                {
                    if (GetEdgeTurn(k) != 0) turnEdgeIds.Add(_edgeIds[k]);
                }
                return turnEdgeIds.ToArray();
            }
        }
        /// <summary>
        /// The direction of every logical edge, a turn edge giving one for each of its pieces; -j, -i, +j and +i for a
        /// round hole.
        /// </summary>
        public int[] LogicalEdgeDirections
        {
            get
            {
                if (_isRound) return new int[] { 3, 2, 1, 0 };
                List<int> directions = new List<int>();
                for (int k = 0; k < _edgeIds.Length; k++)
                {
                    int step = Math.Sign(GetEdgeTurn(k));
                    for (int p = 0; p < GetNumberOfPieces(k); p++) directions.Add((_edgeDirections[k] + p * step + 4) % 4);
                }
                return directions.ToArray();
            }
        }
        /// <summary>
        /// The id of the edge every logical edge is, or is a piece of; the first edge for the four of a round hole.
        /// </summary>
        public int[] LogicalEdgeIds
        {
            get
            {
                if (_isRound) return new int[] { _edgeIds[0], _edgeIds[0], _edgeIds[0], _edgeIds[0] };
                List<int> edgeIds = new List<int>();
                for (int k = 0; k < _edgeIds.Length; k++)
                {
                    for (int p = 0; p < GetNumberOfPieces(k); p++) edgeIds.Add(_edgeIds[k]);
                }
                return edgeIds.ToArray();
            }
        }
        /// <summary>
        /// The holes of the face, null for none.
        /// </summary>
        public SubmapFace[] Holes { get { return _holes; } }
        public bool HasHoles { get { return _holes != null && _holes.Length > 0; } }
        /// <summary>
        /// The loops of the face: the face itself as its outer loop, followed by its holes.
        /// </summary>
        public SubmapFace[] Loops
        {
            get
            {
                List<SubmapFace> loops = new List<SubmapFace> { this };
                if (_holes != null) loops.AddRange(_holes);
                return loops.ToArray();
            }
        }
        /// <summary>
        /// The ids of the edges of all loops.
        /// </summary>
        public int[] AllEdgeIds
        {
            get
            {
                List<int> edgeIds = new List<int>();
                foreach (var loop in Loops) edgeIds.AddRange(loop.EdgeIds);
                return edgeIds.ToArray();
            }
        }
        /// <summary>
        /// The ids of the logical edges of all loops, by which SubmapMapping names them.
        /// </summary>
        public int[] AllLogicalEdgeIds
        {
            get
            {
                List<int> edgeIds = new List<int>();
                foreach (var loop in Loops) edgeIds.AddRange(loop.LogicalEdgeIds);
                return edgeIds.ToArray();
            }
        }
        /// <summary>
        /// The ids of the edges of all loops that turn in their middle.
        /// </summary>
        public int[] AllTurnEdgeIds
        {
            get
            {
                List<int> edgeIds = new List<int>();
                foreach (var loop in Loops) edgeIds.AddRange(loop.TurnEdgeIds);
                return edgeIds.ToArray();
            }
        }
        /// <summary>
        /// The edges of all loops whose numbers of elements must be a multiple of more than one, by their ids, with the
        /// multiple (GetEdgeMultiple).
        /// </summary>
        public Dictionary<int, int> AllEdgeMultiples
        {
            get { return GetAllEdgeMultiples(null); }
        }
        internal Dictionary<int, int> GetAllEdgeMultiples(Func<int[], bool> rectangularHole)
        {
            Dictionary<int, int> edgeIdMultiple = new Dictionary<int, int>();
            foreach (var loop in Loops)
            {
                for (int k = 0; k < loop._edgeIds.Length; k++)
                {
                    int multiple = loop.IsRound && rectangularHole != null && rectangularHole(loop.EdgeIds) ?
                                   2 : loop.GetEdgeMultiple(k);
                    int current;
                    if (multiple > 1 && !(edgeIdMultiple.TryGetValue(loop._edgeIds[k], out current) &&
                                          current >= multiple)) edgeIdMultiple[loop._edgeIds[k]] = multiple;
                }
            }
            return edgeIdMultiple;
        }
        /// <summary>
        /// The directions of the logical edges of every loop.
        /// </summary>
        public int[][] LoopLogicalEdgeDirections
        {
            get
            {
                SubmapFace[] loops = Loops;
                int[][] directions = new int[loops.Length][];
                for (int l = 0; l < loops.Length; l++) directions[l] = loops[l].LogicalEdgeDirections;
                return directions;
            }
        }


        /// <summary>
        /// Whether the face is laid without the rows along its arcs (GetArcStrips), as when the counts of its edges
        /// cannot take them; the balance of the counts sets it.
        /// </summary>
        public bool WithoutArcStrips { get { return _withoutArcStrips; } set { _withoutArcStrips = value; } }
        /// <summary>
        /// Whether the counts of the face are balanced for the rows along an arc that turns once (GetArcStrips):
        /// such a strip takes two elements from the edge at either end of it, so its sides no longer balance as those
        /// of the face without it.
        /// </summary>
        public bool HasBalancedArcStrip { get { return !_withoutArcStrips && GetBalancedArcStrip() != null; } }


        // Constructors                                                                                                             
        public SubmapFace(int faceId, int[] vertexNodeIds, int[] edgeIds, int[] edgeDirections, double[] vertexAnglesDeg,
                          int[] edgeTurns)
            : this(faceId, vertexNodeIds, edgeIds, edgeDirections, vertexAnglesDeg, edgeTurns, null)
        {
        }
        public SubmapFace(int faceId, int[] vertexNodeIds, int[] edgeIds, int[] edgeDirections, double[] vertexAnglesDeg,
                          int[] edgeTurns, SubmapFace[] holes)
            : this(faceId, vertexNodeIds, edgeIds, edgeDirections, vertexAnglesDeg, edgeTurns, holes, false)
        {
        }
        public SubmapFace(int faceId, int[] vertexNodeIds, int[] edgeIds, int[] edgeDirections, double[] vertexAnglesDeg,
                          int[] edgeTurns, SubmapFace[] holes, bool isRound)
            : this(faceId, vertexNodeIds, edgeIds, edgeDirections, vertexAnglesDeg, edgeTurns, holes, isRound, false)
        {
        }
        public SubmapFace(int faceId, int[] vertexNodeIds, int[] edgeIds, int[] edgeDirections, double[] vertexAnglesDeg,
                          int[] edgeTurns, SubmapFace[] holes, bool isRound, bool hasUnequalRoundEdges)
        {
            _faceId = faceId;
            _vertexNodeIds = vertexNodeIds;
            _edgeIds = edgeIds;
            _edgeDirections = edgeDirections;
            _vertexAnglesDeg = vertexAnglesDeg;
            _edgeTurns = edgeTurns;
            _holes = holes != null && holes.Length > 0 ? holes : null;
            _isRound = isRound;
            _hasUnequalRoundEdges = isRound && hasUnequalRoundEdges;
        }


        // Methods                                                                                                                  
        /// <summary>
        /// The turn edge k makes in its middle.
        /// </summary>
        public int GetEdgeTurn(int k)
        {
            return _edgeTurns == null ? 0 : _edgeTurns[k];
        }
        /// <summary>
        /// The number of logical edges edge k is: one, two for an edge that turns once and three for one that turns
        /// twice.
        /// </summary>
        private int GetNumberOfPieces(int k)
        {
            return 1 + Math.Abs(GetEdgeTurn(k));
        }
        /// <summary>
        /// The number the elements of edge k must be a multiple of: 2 for an edge that turns once, 4 for one that turns
        /// twice, and for an edge of a round hole of m edges of equal length 4 over the greatest common divisor of 4 and
        /// m. A single closed circle can carry an even pin. Otherwise the number around a hole
        /// of unequal edges is made a multiple of four by its own row.
        /// </summary>
        public int GetEdgeMultiple(int k)
        {
            if (_isRound)
            {
                if (_hasUnequalRoundEdges) return 1;
                int m = _edgeIds.Length;
                return m % 4 == 0 ? 1 : m % 2 == 0 ? 2 : 4;
            }
            int turn = Math.Abs(GetEdgeTurn(k));
            return turn == 0 ? 1 : turn == 1 ? 2 : 4;
        }
        /// <summary>
        /// The common denominator of the sums of the loop: 4 for a round hole or a loop with an edge that turns twice,
        /// 2 for one with edges that turn once, and 1 for one without turn edges.
        /// </summary>
        public int GetDenominator()
        {
            if (_isRound) return 4;
            int denominator = 1;
            for (int k = 0; k < _edgeIds.Length; k++)
            {
                int turn = Math.Abs(GetEdgeTurn(k));
                if (turn == 2) return 4;
                if (turn == 1) denominator = 2;
            }
            return denominator;
        }
        /// <summary>
        /// The common denominator of the sums over all loops: the largest of GetDenominator.
        /// </summary>
        private int GetAllDenominator()
        {
            int denominator = 1;
            foreach (var loop in Loops) denominator = Math.Max(denominator, loop.GetDenominator());
            return denominator;
        }
        /// <summary>
        /// The runs of logical edges of a face of one loop that two rows of quads follow (GmshArcStrip), each by its
        /// first and its last logical edge: from a corner of about 90 degrees to the next along vertices of about 180
        /// degrees, so that every turn of the run lands on a curve, turning once, against the loop as the inner fillet of
        /// an L does or with it as a rounded corner does, or twice against it between two ends that run the same way, as
        /// a notch does. Every run leaves room for the edges at its ends.
        /// </summary>
        public List<int[]> GetArcStrips()
        {
            List<int[]> strips = new List<int[]>();
            if (_isRound || HasHoles || _edgeTurns == null || _vertexAnglesDeg == null) return strips;
            int[] directions = LogicalEdgeDirections;
            int n = directions.Length;
            // The kind of the vertex at the start of every logical edge: 1 a corner, 0 a straight one, -1 another
            int[] kinds = new int[n];
            for (int k = 0, e = 0; k < _edgeIds.Length; k++)
            {
                for (int piece = 0; piece < GetNumberOfPieces(k); piece++, e++)
                {
                    if (piece > 0) kinds[e] = 0;
                    else if (Math.Abs(_vertexAnglesDeg[k] - 90) <= StripCornerToleranceDeg) kinds[e] = 1;
                    else if (Math.Abs(_vertexAnglesDeg[k] - 180) <= StripSmoothToleranceDeg) kinds[e] = 0;
                    else kinds[e] = -1;
                }
            }
            for (int first = 0; first < n; first++)
            {
                if (kinds[first] != 1) continue;
                int length = 1;
                while (length < n && kinds[(first + length) % n] == 0) length++;
                if (length > n - 2 || kinds[(first + length) % n] != 1) continue;
                int last = (first + length - 1) % n;
                List<int> groups = GetStripGroupDirections(directions, first, last);
                bool turnsRight = true;
                bool turnsLeft = true;
                for (int g = 1; g < groups.Count; g++)
                {
                    turnsRight &= (groups[g] + 1) % 4 == groups[g - 1];
                    turnsLeft &= (groups[g - 1] + 1) % 4 == groups[g];
                }
                // A rounded corner that is a whole run, its arc meeting the corners, leaves its core no straight side
                if (groups.Count == 2 && turnsLeft && length < 3) continue;
                if ((groups.Count == 2 && (turnsRight || turnsLeft)) ||
                    (groups.Count == 3 && turnsRight && directions[(first + n - 1) % n] == directions[(last + 1) % n]))
                    strips.Add(new int[] { first, last });
            }
            return strips;
        }
        /// <summary>
        /// The single strip that turns once (GetArcStrips), the one whose rows the counts of the face must make room for,
        /// or null when there is none or more than one.
        /// </summary>
        private int[] GetBalancedArcStrip()
        {
            int[] directions = LogicalEdgeDirections;
            List<int[]> turningOnce = GetArcStrips().Where(strip =>
                GetStripGroupDirections(directions, strip[0], strip[1]).Count == 2).ToList();
            return turningOnce.Count == 1 ? turningOnce[0] : null;
        }
        /// <summary>
        /// The edges of the strip that turns once (GetBalancedArcStrip) that turn with the loop, the rounded corners whose
        /// rows lie inside their curve; none without such a strip.
        /// </summary>
        public int[] GetBalancedArcStripRoundedEdgeIds()
        {
            int[] strip = _withoutArcStrips ? null : GetBalancedArcStrip();
            if (strip == null) return new int[0];
            int[] logicalEdgeIds = LogicalEdgeIds;
            int n = logicalEdgeIds.Length;
            HashSet<int> runEdgeIds = new HashSet<int>();
            for (int e = strip[0]; ; e = (e + 1) % n)
            {
                runEdgeIds.Add(logicalEdgeIds[e]);
                if (e == strip[1]) break;
            }
            List<int> rounded = new List<int>();
            for (int k = 0; k < _edgeIds.Length; k++)
                if (GetEdgeTurn(k) > 0 && runEdgeIds.Contains(_edgeIds[k])) rounded.Add(_edgeIds[k]);
            return rounded.ToArray();
        }
        private static List<int> GetStripGroupDirections(int[] directions, int first, int last)
        {
            int n = directions.Length;
            List<int> groups = new List<int>();
            for (int e = first; ; e = (e + 1) % n)
            {
                if (groups.Count == 0 || groups[groups.Count - 1] != directions[e]) groups.Add(directions[e]);
                if (e == last) break;
            }
            return groups;
        }
        /// <summary>
        /// The counts of the logical edges of the core a strip of two rows leaves (GmshArcStrip), its run of logical
        /// edges replaced by one logical edge for every direction it runs in, the edges at either end two elements
        /// shorter. Along a strip that turns once the counts close the core by themselves; along one that turns twice the
        /// middle one does, and of the two that run back, the first loses the two elements of the rows. Null where the
        /// counts leave a logical edge of the core without an element or the strip without the total of its run.
        /// </summary>
        public static int[] GetStripCoreGroupCounts(int[] directions, int[] counts, int first, int last)
        {
            int n = directions.Length;
            List<int> groups = GetStripGroupDirections(directions, first, last);
            int before = (first + n - 1) % n;
            int after = (last + 1) % n;
            if (counts[before] < 3 || counts[after] < 3) return null;
            long rx = 0;
            long ry = 0;
            int total = 0;
            int[] groupOriginal = new int[groups.Count];
            for (int e = 0; e < n; e++)
            {
                int offset = (e - first + n) % n;
                if (offset <= (last - first + n) % n)
                {
                    total += counts[e];
                    groupOriginal[groups.IndexOf(directions[e])] += counts[e];
                    continue;
                }
                int count = counts[e] - (e == before ? 2 : 0) - (e == after ? 2 : 0);
                rx += count * DirectionX[directions[e]];
                ry += count * DirectionY[directions[e]];
            }
            int[] result = new int[groups.Count];
            if (groups.Count == 2)
            {
                for (int g = 0; g < 2; g++)
                    result[g] = (int)-(rx * DirectionX[groups[g]] + ry * DirectionY[groups[g]]);
            }
            else
            {
                result[1] = (int)-(rx * DirectionX[groups[1]] + ry * DirectionY[groups[1]]);
                result[0] = groupOriginal[0] - 2;
                result[2] = total - result[1] - result[0];
            }
            if (result.Any(count => count < 1) || result.Sum() != total) return null;
            return result;
        }
        /// <summary>
        /// The directions and the counts of the logical edges of the core of the face with its strip that turns once
        /// (GetBalancedArcStrip), in loop order from the edge after the strip; null without such a strip or where the
        /// counts give no core.
        /// </summary>
        private int[][] GetStripCore(Dictionary<int, int> edgeIdCount)
        {
            int[] strip = GetBalancedArcStrip();
            if (strip == null) return null;
            int[] directions = LogicalEdgeDirections;
            int[] counts = GetLogicalEdgeCounts(edgeIdCount);
            int n = directions.Length;
            int[] groupCounts = GetStripCoreGroupCounts(directions, counts, strip[0], strip[1]);
            if (groupCounts == null) return null;
            List<int> groups = GetStripGroupDirections(directions, strip[0], strip[1]);
            List<int> coreDirections = new List<int>();
            List<int> coreCounts = new List<int>();
            int before = (strip[0] + n - 1) % n;
            int after = (strip[1] + 1) % n;
            for (int e = after; e != strip[0]; e = (e + 1) % n)
            {
                coreDirections.Add(directions[e]);
                coreCounts.Add(counts[e] - (e == before ? 2 : 0) - (e == after ? 2 : 0));
            }
            coreDirections.AddRange(groups);
            coreCounts.AddRange(groupCounts);
            return new int[][] { coreDirections.ToArray(), coreCounts.ToArray() };
        }
        /// <summary>
        /// The two pairs of sides whose numbers of elements must be equal for the logical outline to close: the edges
        /// along +i against those along -i, and the edges along +j against those along -j. Every logical edge is listed
        /// in its side as many times as its share of the denominator of the loop (GetDenominator): without turn edges
        /// once, with single turns every edge that does not turn twice and every half once, and with a double turn
        /// every whole edge four times, a half twice and a quarter once. A round hole, which closes whatever its count,
        /// gives instead a pair for every two edges that follow each other, which carry as many elements, and none when
        /// its edges are of unequal length.
        /// </summary>
        public TransfiniteSidePair[] GetSidePairs()
        {
            int[] strip = _withoutArcStrips ? null : GetBalancedArcStrip();
            if (strip != null) return new TransfiniteSidePair[] { GetStripSidePair(strip) };
            if (_isRound)
            {
                if (_hasUnequalRoundEdges) return new TransfiniteSidePair[0];
                TransfiniteSidePair[] roundPairs = new TransfiniteSidePair[_edgeIds.Length - 1];
                for (int k = 0; k < roundPairs.Length; k++)
                    roundPairs[k] = new TransfiniteSidePair(_faceId, new int[] { _edgeIds[k] }, new int[] { _edgeIds[k + 1] });
                return roundPairs;
            }
            int[] directions = LogicalEdgeDirections;
            int[] edgeIds = LogicalEdgeIds;
            int[] multiplicities = GetLogicalMultiplicities(GetDenominator());
            TransfiniteSidePair[] pairs = new TransfiniteSidePair[2];
            for (int axis = 0; axis < 2; axis++)
            {
                List<int> forward = new List<int>();
                List<int> backward = new List<int>();
                for (int k = 0; k < edgeIds.Length; k++)
                {
                    for (int m = 0; m < multiplicities[k]; m++)
                    {
                        if (directions[k] == axis) forward.Add(edgeIds[k]);
                        else if (directions[k] == axis + 2) backward.Add(edgeIds[k]);
                    }
                }
                pairs[axis] = new TransfiniteSidePair(_faceId, forward.ToArray(), backward.ToArray());
            }
            return pairs;
        }
        /// <summary>
        /// The one pair of sides of a face with a strip that turns once (GetBalancedArcStrip), from directions a and b
        /// between the edges E1 and E2 at its ends: the core keeps the run of the strip as many elements as it has and
        /// closes on its own with E1 and E2 two elements shorter, which leaves one sum. Every logical edge outside the
        /// run counts by the projection -D.(Da + Db) of its direction, every edge of the run against them, and the first
        /// side carries 2 (DE1 + DE2).(Da + Db) less than the second, all as many times as the denominator asks.
        /// </summary>
        private TransfiniteSidePair GetStripSidePair(int[] strip)
        {
            int[] directions = LogicalEdgeDirections;
            int[] edgeIds = LogicalEdgeIds;
            int denominator = GetDenominator();
            int[] multiplicities = GetLogicalMultiplicities(denominator);
            int n = directions.Length;
            List<int> groups = GetStripGroupDirections(directions, strip[0], strip[1]);
            int sx = DirectionX[groups[0]] + DirectionX[groups[1]];
            int sy = DirectionY[groups[0]] + DirectionY[groups[1]];
            int before = (strip[0] + n - 1) % n;
            int after = (strip[1] + 1) % n;
            int ends = 2 * ((DirectionX[directions[before]] + DirectionX[directions[after]]) * sx +
                            (DirectionY[directions[before]] + DirectionY[directions[after]]) * sy);
            List<int> sideA = new List<int>();
            List<int> sideB = new List<int>();
            for (int e = 0; e < n; e++)
            {
                bool inRun = (e - strip[0] + n) % n <= (strip[1] - strip[0] + n) % n;
                int projection = inRun ? -1 : -(DirectionX[directions[e]] * sx + DirectionY[directions[e]] * sy);
                for (int m = 0; m < multiplicities[e]; m++)
                {
                    if (projection > 0) sideA.Add(edgeIds[e]);
                    else if (projection < 0) sideB.Add(edgeIds[e]);
                }
            }
            return new TransfiniteSidePair(_faceId, sideA.ToArray(), sideB.ToArray(), -denominator * ends);
        }
        /// <summary>
        /// The pairs of GetSidePairs of every loop, each loop closing on its own: those of the outer loop first.
        /// </summary>
        public List<TransfiniteSidePair> GetAllSidePairs()
        {
            List<TransfiniteSidePair> pairs = new List<TransfiniteSidePair>();
            foreach (var loop in Loops) pairs.AddRange(loop.GetSidePairs());
            return pairs;
        }
        /// <summary>
        /// The pairs of parallel sides that face each other across the face and must keep at least the bound of lattice
        /// cells between them, a side being a run of logical edges in one direction. Two sides are such a pair when, in
        /// the ideal outline the edge lengths draw (SubmapFaceDetector.GetIdealOutline), they lie apart and their
        /// extents along them overlap, both beyond a tolerance relative to the size of the outline. edgeLengths holds
        /// the length of every edge in loop order, a half having half the length of its edge. The pairs do not prove
        /// the lattice outline simple; they keep the order of the sides the face has. With turn edges the sums and the
        /// bound are multiplied by the denominator of the loop as in GetSidePairs.
        /// </summary>
        public List<SubmapSeparation> GetSeparations(double[] edgeLengths, int bound)
        {
            List<SubmapSeparation> separations = new List<SubmapSeparation>();
            int[] directions = LogicalEdgeDirections;
            int[] edgeIds = LogicalEdgeIds;
            int denominator = GetDenominator();
            int[] multiplicities = GetLogicalMultiplicities(denominator);
            double[] lengths = GetLogicalEdgeLengths(edgeLengths);
            bound *= denominator;
            double[][] outline = SubmapFaceDetector.GetIdealOutline(directions, lengths);
            if (outline == null) return separations;
            //
            int n = edgeIds.Length;
            List<int> sideStarts = new List<int>();
            for (int k = 0; k < n; k++)
            {
                if (directions[k] != directions[(k + n - 1) % n]) sideStarts.Add(k);
            }
            double minX = double.MaxValue;
            double maxX = double.MinValue;
            double minY = double.MaxValue;
            double maxY = double.MinValue;
            foreach (var point in outline)
            {
                minX = Math.Min(minX, point[0]);
                maxX = Math.Max(maxX, point[0]);
                minY = Math.Min(minY, point[1]);
                maxY = Math.Max(maxY, point[1]);
            }
            double tolerance = SeparationTolerance * Math.Max(maxX - minX, maxY - minY);
            // Every side by its axis, its coordinate across and its extent along
            int numOfSides = sideStarts.Count;
            int[] axes = new int[numOfSides];
            double[] across = new double[numOfSides];
            double[] alongMin = new double[numOfSides];
            double[] alongMax = new double[numOfSides];
            for (int s = 0; s < numOfSides; s++)
            {
                int start = sideStarts[s];
                int end = sideStarts[(s + 1) % numOfSides];
                axes[s] = directions[start] % 2;
                across[s] = outline[start][1 - axes[s]];
                alongMin[s] = Math.Min(outline[start][axes[s]], outline[end][axes[s]]);
                alongMax[s] = Math.Max(outline[start][axes[s]], outline[end][axes[s]]);
            }
            //
            for (int a = 0; a < numOfSides; a++)
            {
                for (int b = a + 1; b < numOfSides; b++)
                {
                    if (axes[a] != axes[b] || Math.Abs(across[b] - across[a]) <= tolerance) continue;
                    if (Math.Min(alongMax[a], alongMax[b]) - Math.Max(alongMin[a], alongMin[b]) <= tolerance) continue;
                    //
                    int first = across[a] < across[b] ? a : b;
                    int second = first == a ? b : a;
                    // The lattice coordinate across grows along +j for sides along i and along +i for sides along j
                    int towards = axes[a] == 0 ? 1 : 0;
                    List<int> towardsEdgeIds = new List<int>();
                    List<int> backEdgeIds = new List<int>();
                    for (int k = sideStarts[first]; k != sideStarts[second]; k = (k + 1) % n)
                    {
                        for (int m = 0; m < multiplicities[k]; m++)
                        {
                            if (directions[k] == towards) towardsEdgeIds.Add(edgeIds[k]);
                            else if (directions[k] == towards + 2) backEdgeIds.Add(edgeIds[k]);
                        }
                    }
                    separations.Add(new SubmapSeparation(_faceId, towardsEdgeIds.ToArray(), backEdgeIds.ToArray(), bound,
                                                         edgeIds[sideStarts[first]], edgeIds[sideStarts[second]]));
                }
            }
            return separations;
        }
        /// <summary>
        /// The numbers of elements of the edges in loop order, read from the counts of the edges by their ids.
        /// </summary>
        public int[] GetEdgeCounts(Dictionary<int, int> edgeIdCount)
        {
            int[] counts = new int[_edgeIds.Length];
            for (int k = 0; k < _edgeIds.Length; k++) counts[k] = edgeIdCount[_edgeIds[k]];
            return counts;
        }
        internal static bool AllowsRectangularHole(int[] edges, int count)
        {
            return edges.Length == 1 && count >= 6 && count % 4 == 2;
        }
        internal static string GetRoundCountReason(int[] edges, int count)
        {
            string expected = edges.Length == 1 ? "it needs an even count of at least four" : "not a multiple of four";
            return "the round hole of Edge " + edges[0] + " carries " + count + " elements around it, " + expected;
        }
        internal static int[] GetRoundSideCounts(int n)
        {
            int shortSide = n / 4;
            int longSide = n / 2 - shortSide;
            return new int[] { shortSide, longSide, shortSide, longSide };
        }
        /// <summary>
        /// The numbers of elements of the logical edges, a turn edge giving half its count to each half, the larger
        /// half second when the count is odd, and an edge that turns twice a quarter to its first and its last piece
        /// and the rest to its middle one. A round hole gives a quarter of the elements around it to each side.
        /// </summary>
        public int[] GetLogicalEdgeCounts(Dictionary<int, int> edgeIdCount)
        {
            List<int> counts = new List<int>();
            if (_isRound)
            {
                int total = 0;
                foreach (var edgeId in _edgeIds) total += edgeIdCount[edgeId];
                return GetRoundSideCounts(total);
            }
            for (int k = 0; k < _edgeIds.Length; k++)
            {
                int count = edgeIdCount[_edgeIds[k]];
                int turn = Math.Abs(GetEdgeTurn(k));
                if (turn == 0) counts.Add(count);
                else if (turn == 1)
                {
                    counts.Add(count / 2);
                    counts.Add(count - count / 2);
                }
                else
                {
                    counts.Add(count / 4);
                    counts.Add(count - 2 * (count / 4));
                    counts.Add(count / 4);
                }
            }
            return counts.ToArray();
        }
        /// <summary>
        /// The numbers of elements of the logical edges of every loop, as GetLogicalEdgeCounts gives them.
        /// </summary>
        public int[][] GetLoopLogicalEdgeCounts(Dictionary<int, int> edgeIdCount)
        {
            SubmapFace[] loops = Loops;
            int[][] counts = new int[loops.Length][];
            for (int l = 0; l < loops.Length; l++) counts[l] = loops[l].GetLogicalEdgeCounts(edgeIdCount);
            return counts;
        }
        /// <summary>
        /// Whether the counts close every loop into a simple lattice outline on its own, the outer one counter-clockwise
        /// and every hole clockwise (SubmapMapping.AreCountsValid), the reason naming the logical edges of all loops by
        /// their places.
        /// </summary>
        public bool AreCountsValid(Dictionary<int, int> edgeIdCount, out string reason)
        {
            if (HasBalancedArcStrip)
            {
                int[][] core = GetStripCore(edgeIdCount);
                if (core != null)
                    return SubmapMapping.AreCountsValid(new int[][] { core[0] }, new int[][] { core[1] }, null,
                                                        out reason);
            }
            return SubmapMapping.AreCountsValid(LoopLogicalEdgeDirections, GetLoopLogicalEdgeCounts(edgeIdCount), null,
                                                out reason);
        }
        /// <summary>
        /// Why the counts cannot be split into the logical edges of all loops, naming the first edge that cannot: a turn
        /// edge with an odd number of elements, an edge that turns twice with a number that is not a multiple of four,
        /// a round hole of edges of equal length whose edges carry unequal numbers, or a round hole with a number around
        /// it that is not a multiple of four. Null when
        /// all can be split.
        /// </summary>
        public string GetIndivisibleCountReason(Dictionary<int, int> edgeIdCount)
        {
            foreach (var loop in Loops)
            {
                if (loop._isRound)
                {
                    int first = edgeIdCount[loop._edgeIds[0]];
                    int total = 0;
                    for (int k = 0; k < loop._edgeIds.Length; k++)
                    {
                        int count = edgeIdCount[loop._edgeIds[k]];
                        if (count != first && !loop._hasUnequalRoundEdges)
                            return "Edge " + loop._edgeIds[0] + " and Edge " + loop._edgeIds[k] + " of a round hole carry " +
                                   first + " and " + count + " elements, which must be equal";
                        total += count;
                    }
                    if (total % 4 != 0 && !AllowsRectangularHole(loop._edgeIds, total))
                        return GetRoundCountReason(loop._edgeIds, total);
                    continue;
                }
                for (int k = 0; k < loop._edgeIds.Length; k++)
                {
                    int count = edgeIdCount[loop._edgeIds[k]];
                    int turn = Math.Abs(loop.GetEdgeTurn(k));
                    if (turn == 1 && count % 2 != 0)
                        return "Edge " + loop._edgeIds[k] + " turns a corner in its middle and carries an odd number of " +
                               "elements";
                    if (turn == 2 && count % 4 != 0)
                        return "Edge " + loop._edgeIds[k] + " turns twice and carries " + count + " elements, not a " +
                               "multiple of four";
                }
            }
            return null;
        }
        /// <summary>
        /// The 2D points of the logical vertices of every loop in the logical frame of the outer loop: logical +i along
        /// x and +j along y. loopVertexPoints holds the 2D coordinates of the vertices of every loop in any frame of
        /// the plane in which the outer loop runs counter-clockwise; the frame is turned by the length-weighted circular
        /// mean of the angle of every outer edge, its chord against its direction, a turn edge counting half its turn.
        /// The middle of a turn edge is the corner its two halves would meet at; an edge that turns twice has its two
        /// corners out from its ends by half its chord, as a half circle bulges by its radius. A round hole is given by
        /// points on its circle, as many as wanted, whose mean is its centre and whose mean distance from it its radius:
        /// its logical points are the four corners of its square in the lattice, on the circle at 45° to the frame,
        /// the +i +j one first and clockwise, followed by the four points where the circle reaches furthest along +i,
        /// -j, -i and +j, so that the points span the circle. Null when the outer loop gives no frame.
        /// </summary>
        public double[][][] GetLogicalLoopPoints(double[][][] loopVertexPoints)
        {
            SubmapFace[] loops = Loops;
            if (loopVertexPoints == null || loopVertexPoints.Length != loops.Length) return null;
            double sumSin = 0;
            double sumCos = 0;
            int n = _edgeIds.Length;
            for (int k = 0; k < n; k++)
            {
                double[] a = loopVertexPoints[0][k];
                double[] b = loopVertexPoints[0][(k + 1) % n];
                double dx = b[0] - a[0];
                double dy = b[1] - a[1];
                double length = Math.Sqrt(dx * dx + dy * dy);
                if (length == 0) continue;
                double angle = Math.Atan2(dy, dx) - 0.5 * Math.PI * (_edgeDirections[k] + 0.5 * GetEdgeTurn(k));
                sumSin += length * Math.Sin(angle);
                sumCos += length * Math.Cos(angle);
            }
            if (sumSin == 0 && sumCos == 0) return null;
            double frameAngle = Math.Atan2(sumSin, sumCos);
            double cos = Math.Cos(frameAngle);
            double sin = Math.Sin(frameAngle);
            //
            double[][][] logicalPoints = new double[loops.Length][][];
            for (int l = 0; l < loops.Length; l++)
            {
                SubmapFace loop = loops[l];
                int numOfVertices = loop._isRound ? (loopVertexPoints[l] == null ? 0 : loopVertexPoints[l].Length) :
                                                    loop._edgeIds.Length;
                if (loopVertexPoints[l] == null || loopVertexPoints[l].Length != numOfVertices || numOfVertices == 0)
                    return null;
                double[][] vertices = new double[numOfVertices][];
                for (int k = 0; k < numOfVertices; k++)
                {
                    double[] p = loopVertexPoints[l][k];
                    vertices[k] = new double[] { cos * p[0] + sin * p[1], -sin * p[0] + cos * p[1] };
                }
                if (loop._isRound)
                {
                    logicalPoints[l] = GetRoundLoopPoints(vertices);
                    continue;
                }
                List<double[]> points = new List<double[]>();
                for (int k = 0; k < numOfVertices; k++)
                {
                    double[] a = vertices[k];
                    double[] b = vertices[(k + 1) % numOfVertices];
                    points.Add(a);
                    int turn = loop.GetEdgeTurn(k);
                    if (turn == 0) continue;
                    if (Math.Abs(turn) == 1)
                    {
                        if (loop._edgeDirections[k] % 2 == 0) points.Add(new double[] { b[0], a[1] });
                        else points.Add(new double[] { a[0], b[1] });
                        continue;
                    }
                    int direction = loop._edgeDirections[k];
                    double depth = 0.5 * Distance(a, b);
                    points.Add(new double[] { a[0] + depth * DirectionX[direction], a[1] + depth * DirectionY[direction] });
                    points.Add(new double[] { b[0] + depth * DirectionX[direction], b[1] + depth * DirectionY[direction] });
                }
                logicalPoints[l] = points.ToArray();
            }
            return logicalPoints;
        }
        /// <summary>
        /// The logical points of a round hole of GetLogicalLoopPoints from points on its circle in the logical frame.
        /// </summary>
        private static double[][] GetRoundLoopPoints(double[][] circlePoints)
        {
            double[] centre = new double[2];
            foreach (var point in circlePoints)
            {
                centre[0] += point[0] / circlePoints.Length;
                centre[1] += point[1] / circlePoints.Length;
            }
            double radius = 0;
            foreach (var point in circlePoints) radius += Distance(centre, point) / circlePoints.Length;
            double diagonal = radius * Math.Sqrt(0.5);
            return new double[][]
            {
                new double[] { centre[0] + diagonal, centre[1] + diagonal },
                new double[] { centre[0] + diagonal, centre[1] - diagonal },
                new double[] { centre[0] - diagonal, centre[1] - diagonal },
                new double[] { centre[0] - diagonal, centre[1] + diagonal },
                new double[] { centre[0] + radius, centre[1] }, new double[] { centre[0], centre[1] - radius },
                new double[] { centre[0] - radius, centre[1] }, new double[] { centre[0], centre[1] + radius }
            };
        }
        /// <summary>
        /// The rows that leave room in the lattice for every hole and a bound of cells on each side of it: for every
        /// pair of parallel sides of the outer loop that lie on opposite sides of a hole and whose extents along them
        /// overlap that of the hole, the path along the outer loop from the first side to the second, which is how far
        /// apart they lie in the lattice, less the width of the hole, the sum of its logical edges running across,
        /// must be at least twice the bound; with two holes between them that follow each other across, less both
        /// widths, at least three times. A side is a run of logical edges in one direction; where the sides and the
        /// holes lie is read off loopVertexPoints, the 2D coordinates of the vertices of every loop in any frame of the
        /// plane in which the outer loop runs counter-clockwise (GetLogicalLoopPoints). The sums and the bound are
        /// multiplied by the largest denominator of the loops (GetDenominator), 4 with a round hole, whose width is a
        /// quarter of its elements across both axes: each of its edges is listed once at the denominator 4. None without
        /// holes.
        /// With elementSize above 0, a hole whose walls to both sides are thinner than elementSize is also held to a
        /// cell on each side, the path less the width at most twice the bound, so that the hole follows the counts of
        /// the outer loop; and the corner rows: a corner of a hole closer than elementSize to an end of the
        /// outer loop in both directions leaves a single cell between them, all four of its nodes on the boundary, which
        /// is a dart unless the elements along the two edges at the end are shorter than CornerElementFactor times the
        /// distance of the hole corner along them; each such edge must then carry at least as many elements.
        /// </summary>
        public List<SubmapSeparation> GetRoomRows(double[][][] loopVertexPoints, int bound, double elementSize)
        {
            return GetRoomRows(loopVertexPoints, bound, elementSize, null);
        }
        internal List<SubmapSeparation> GetRoomRows(double[][][] loopVertexPoints, int bound, double elementSize,
                                                    Func<int[], bool> rectangularHole)
        {
            List<SubmapSeparation> rows = new List<SubmapSeparation>();
            if (!HasHoles) return rows;
            double[][][] points = GetLogicalLoopPoints(loopVertexPoints);
            if (points == null) return rows;
            SubmapFace[] loops = Loops;
            int denominator = GetAllDenominator();
            bound *= denominator;
            //
            int[] directions = LogicalEdgeDirections;
            int[] edgeIds = LogicalEdgeIds;
            int[] multiplicities = GetLogicalMultiplicities(denominator);
            int n = edgeIds.Length;
            double[][] outer = points[0];
            List<int> sideStarts = new List<int>();
            for (int k = 0; k < n; k++)
            {
                if (directions[k] != directions[(k + n - 1) % n]) sideStarts.Add(k);
            }
            double minX = double.MaxValue;
            double maxX = double.MinValue;
            double minY = double.MaxValue;
            double maxY = double.MinValue;
            foreach (var point in outer)
            {
                minX = Math.Min(minX, point[0]);
                maxX = Math.Max(maxX, point[0]);
                minY = Math.Min(minY, point[1]);
                maxY = Math.Max(maxY, point[1]);
            }
            double tolerance = SeparationTolerance * Math.Max(maxX - minX, maxY - minY);
            // Every side by its axis, its coordinate across and its extent along
            int numOfSides = sideStarts.Count;
            int[] axes = new int[numOfSides];
            double[] across = new double[numOfSides];
            double[] alongMin = new double[numOfSides];
            double[] alongMax = new double[numOfSides];
            for (int s = 0; s < numOfSides; s++)
            {
                int start = sideStarts[s];
                int end = sideStarts[(s + 1) % numOfSides];
                axes[s] = directions[start] % 2;
                alongMin[s] = double.MaxValue;
                alongMax[s] = double.MinValue;
                int numOfPoints = 0;
                for (int k = start; ; k = (k + 1) % n)
                {
                    across[s] += outer[k][1 - axes[s]];
                    alongMin[s] = Math.Min(alongMin[s], outer[k][axes[s]]);
                    alongMax[s] = Math.Max(alongMax[s], outer[k][axes[s]]);
                    numOfPoints++;
                    if (k == end) break;
                }
                across[s] /= numOfPoints;
            }
            // Every hole by its extents and its first edge
            int numOfHoles = loops.Length - 1;
            double[][] holeMin = new double[numOfHoles][];
            double[][] holeMax = new double[numOfHoles][];
            for (int h = 0; h < numOfHoles; h++)
            {
                holeMin[h] = new double[] { double.MaxValue, double.MaxValue };
                holeMax[h] = new double[] { double.MinValue, double.MinValue };
                foreach (var point in points[h + 1])
                {
                    for (int c = 0; c < 2; c++)
                    {
                        holeMin[h][c] = Math.Min(holeMin[h][c], point[c]);
                        holeMax[h][c] = Math.Max(holeMax[h][c], point[c]);
                    }
                }
            }
            //
            for (int a = 0; a < numOfSides; a++)
            {
                for (int b = 0; b < numOfSides; b++)
                {
                    if (axes[a] != axes[b] || across[b] - across[a] <= tolerance) continue;
                    int axis = axes[a];
                    double commonMin = Math.Max(alongMin[a], alongMin[b]);
                    double commonMax = Math.Min(alongMax[a], alongMax[b]);
                    if (commonMax - commonMin <= tolerance) continue;
                    // The holes between the two sides within their common extent
                    List<int> between = new List<int>();
                    for (int h = 0; h < numOfHoles; h++)
                    {
                        if (holeMin[h][1 - axis] <= across[a] + tolerance || holeMax[h][1 - axis] >= across[b] - tolerance)
                            continue;
                        if (Math.Min(commonMax, holeMax[h][axis]) - Math.Max(commonMin, holeMin[h][axis]) <= tolerance)
                            continue;
                        between.Add(h);
                    }
                    if (between.Count == 0) continue;
                    // The lattice coordinate across grows along +j for sides along i and along +i for sides along j
                    int towards = axis == 0 ? 1 : 0;
                    List<int> towardsEdgeIds = new List<int>();
                    List<int> backEdgeIds = new List<int>();
                    for (int k = sideStarts[a]; k != sideStarts[b]; k = (k + 1) % n)
                    {
                        for (int m = 0; m < multiplicities[k]; m++)
                        {
                            if (directions[k] == towards) towardsEdgeIds.Add(edgeIds[k]);
                            else if (directions[k] == towards + 2) backEdgeIds.Add(edgeIds[k]);
                        }
                    }
                    foreach (var h in between)
                    {
                        SubmapSeparation row = GetRoomRow(towardsEdgeIds, backEdgeIds, new int[] { h }, towards,
                                                          denominator, 2 * bound, edgeIds[sideStarts[a]],
                                                          edgeIds[sideStarts[b]], rectangularHole);
                        rows.Add(row);
                        // Walls on both sides thinner than an element are a cell each
                        if (elementSize > 0 && holeMin[h][1 - axis] - across[a] < elementSize &&
                            across[b] - holeMax[h][1 - axis] < elementSize)
                        {
                            SubmapSeparation thinRow = new SubmapSeparation(_faceId, row.BackEdgeIds, row.TowardsEdgeIds,
                                                                            -row.Bound, row.FirstSideEdgeId,
                                                                            row.SecondSideEdgeId, row.HoleEdgeIds);
                            thinRow.IsThinWallRow = true;
                            rows.Add(thinRow);
                        }
                    }
                    for (int i = 0; i < between.Count; i++)
                    {
                        for (int j = i + 1; j < between.Count; j++)
                        {
                            int h1 = between[i];
                            int h2 = between[j];
                            if (holeMax[h1][1 - axis] >= holeMin[h2][1 - axis] - tolerance &&
                                holeMax[h2][1 - axis] >= holeMin[h1][1 - axis] - tolerance) continue;
                            double overlapMin = Math.Max(commonMin, Math.Max(holeMin[h1][axis], holeMin[h2][axis]));
                            double overlapMax = Math.Min(commonMax, Math.Min(holeMax[h1][axis], holeMax[h2][axis]));
                            if (overlapMax - overlapMin <= tolerance) continue;
                            rows.Add(GetRoomRow(towardsEdgeIds, backEdgeIds, new int[] { h1, h2 }, towards, denominator,
                                                3 * bound, edgeIds[sideStarts[a]], edgeIds[sideStarts[b]], rectangularHole));
                        }
                    }
                }
            }
            if (elementSize > 0) rows.AddRange(GetCornerRows(points, denominator, elementSize));
            return rows;
        }
        /// <summary>
        /// The corner rows of GetRoomRows over the logical points of the loops in the frame of the outer loop. Only an
        /// end between two edges that do not turn in their middle is a corner of the outer loop, and only the four corners
        /// of its square are corners of a round hole.
        /// </summary>
        private List<SubmapSeparation> GetCornerRows(double[][][] points, int denominator, double elementSize)
        {
            List<SubmapSeparation> rows = new List<SubmapSeparation>();
            int[] directions = LogicalEdgeDirections;
            int[] edgeIds = LogicalEdgeIds;
            int[] edgeTurns = new int[edgeIds.Length];
            for (int k = 0, logical = 0; k < _edgeIds.Length; k++)
            {
                for (int p = 0; p < GetNumberOfPieces(k); p++) edgeTurns[logical++] = GetEdgeTurn(k);
            }
            int unit = denominator;
            int n = edgeIds.Length;
            double[][] outer = points[0];
            Dictionary<int, int> edgeIdBound = new Dictionary<int, int>();
            Dictionary<int, int> edgeIdHole = new Dictionary<int, int>();
            for (int k = 0; k < n; k++)
            {
                int previous = (k + n - 1) % n;
                if ((directions[k] - directions[previous] + 4) % 4 != 1) continue;
                if (edgeTurns[k] != 0 || edgeTurns[previous] != 0) continue;
                double[] corner = outer[k];
                double[] forward = new double[] { DirectionX[directions[k]], DirectionY[directions[k]] };
                double[] backward = new double[] { -DirectionX[directions[previous]], -DirectionY[directions[previous]] };
                double forwardLength = Distance(outer[k], outer[(k + 1) % n]);
                double backwardLength = Distance(outer[previous], outer[k]);
                for (int h = 1; h < points.Length; h++)
                {
                    int numOfCorners = _holes[h - 1]._isRound ? 4 : points[h].Length;
                    for (int c = 0; c < numOfCorners; c++)
                    {
                        double[] point = points[h][c];
                        double dx = point[0] - corner[0];
                        double dy = point[1] - corner[1];
                        double alongForward = dx * forward[0] + dy * forward[1];
                        double alongBackward = dx * backward[0] + dy * backward[1];
                        if (!(alongForward > 0 && alongForward < elementSize && alongBackward > 0 &&
                              alongBackward < elementSize)) continue;
                        AddCornerBound(edgeIdBound, edgeIdHole, edgeIds[k],
                                       (int)Math.Ceiling(forwardLength / (CornerElementFactor * alongForward) - 1E-9),
                                       _holes[h - 1]._edgeIds[0]);
                        AddCornerBound(edgeIdBound, edgeIdHole, edgeIds[previous],
                                       (int)Math.Ceiling(backwardLength / (CornerElementFactor * alongBackward) - 1E-9),
                                       _holes[h - 1]._edgeIds[0]);
                    }
                }
            }
            foreach (var entry in edgeIdBound)
            {
                int[] towardsEdgeIds = new int[unit];
                for (int m = 0; m < unit; m++) towardsEdgeIds[m] = entry.Key;
                SubmapSeparation row = new SubmapSeparation(_faceId, towardsEdgeIds, new int[0], unit * entry.Value,
                                                            entry.Key, entry.Key, new int[] { edgeIdHole[entry.Key] });
                row.IsCornerRow = true;
                rows.Add(row);
            }
            return rows;
        }
        private static void AddCornerBound(Dictionary<int, int> edgeIdBound, Dictionary<int, int> edgeIdHole, int edgeId,
                                           int bound, int holeEdgeId)
        {
            int current;
            if (edgeIdBound.TryGetValue(edgeId, out current) && current >= bound) return;
            edgeIdBound[edgeId] = bound;
            edgeIdHole[edgeId] = holeEdgeId;
        }
        private static double Distance(double[] a, double[] b)
        {
            return Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
        }
        /// <summary>
        /// A row of GetRoomRows: the path between the two sides of the outer loop less the widths of the holes, the
        /// logical edges of each that run in the direction towards, or all edges of a round hole at a quarter of the
        /// denominator.
        /// </summary>
        private SubmapSeparation GetRoomRow(List<int> towardsEdgeIds, List<int> backEdgeIds, int[] holes, int towards,
                                            int denominator, int bound, int firstSideEdgeId, int secondSideEdgeId,
                                            Func<int[], bool> rectangularHole)
        {
            List<int> lessEdgeIds = new List<int>(backEdgeIds);
            int[] holeEdgeIds = new int[holes.Length];
            for (int i = 0; i < holes.Length; i++)
            {
                SubmapFace hole = _holes[holes[i]];
                holeEdgeIds[i] = hole._edgeIds[0];
                if (hole._isRound)
                {
                    // A 4k+2 pin uses k+1 intervals along i and k along j, half an interval from the mean width.
                    if (rectangularHole != null && rectangularHole(hole._edgeIds))
                        bound += towards == 0 ? denominator / 2 : -denominator / 2;
                    foreach (var edgeId in hole._edgeIds)
                    {
                        for (int m = 0; m < denominator / 4; m++) lessEdgeIds.Add(edgeId);
                    }
                    continue;
                }
                int[] directions = hole.LogicalEdgeDirections;
                int[] edgeIds = hole.LogicalEdgeIds;
                int[] multiplicities = hole.GetLogicalMultiplicities(denominator);
                for (int k = 0; k < edgeIds.Length; k++)
                {
                    if (directions[k] != towards) continue;
                    for (int m = 0; m < multiplicities[k]; m++) lessEdgeIds.Add(edgeIds[k]);
                }
            }
            return new SubmapSeparation(_faceId, towardsEdgeIds.ToArray(), lessEdgeIds.ToArray(), bound, firstSideEdgeId,
                                        secondSideEdgeId, holeEdgeIds);
        }
        /// <summary>
        /// The lengths of the logical edges, a half having half the length of its edge and the pieces of an edge that
        /// turns twice a quarter, a half and a quarter; a quarter of the length around a round hole for each of its four.
        /// </summary>
        public double[] GetLogicalEdgeLengths(double[] edgeLengths)
        {
            List<double> lengths = new List<double>();
            if (_isRound)
            {
                double total = 0;
                foreach (var length in edgeLengths) total += length;
                for (int p = 0; p < 4; p++) lengths.Add(0.25 * total);
                return lengths.ToArray();
            }
            for (int k = 0; k < _edgeIds.Length; k++)
            {
                int turn = Math.Abs(GetEdgeTurn(k));
                if (turn == 0) lengths.Add(edgeLengths[k]);
                else if (turn == 1)
                {
                    lengths.Add(0.5 * edgeLengths[k]);
                    lengths.Add(0.5 * edgeLengths[k]);
                }
                else
                {
                    lengths.Add(0.25 * edgeLengths[k]);
                    lengths.Add(0.5 * edgeLengths[k]);
                    lengths.Add(0.25 * edgeLengths[k]);
                }
            }
            return lengths.ToArray();
        }
        /// <summary>
        /// How many times every logical edge is listed in the sums of its sides at the given denominator, 1, 2 or 4 and
        /// at least the one of the loop: an edge that does not turn as many times as the denominator, a half half as
        /// many and of an edge that turns twice the quarters a quarter and the middle a half as many.
        /// </summary>
        private int[] GetLogicalMultiplicities(int denominator)
        {
            List<int> multiplicities = new List<int>();
            for (int k = 0; k < _edgeIds.Length; k++)
            {
                int turn = Math.Abs(GetEdgeTurn(k));
                if (turn == 0) multiplicities.Add(denominator);
                else if (turn == 1)
                {
                    multiplicities.Add(denominator / 2);
                    multiplicities.Add(denominator / 2);
                }
                else
                {
                    multiplicities.Add(denominator / 4);
                    multiplicities.Add(denominator / 2);
                    multiplicities.Add(denominator / 4);
                }
            }
            return multiplicities.ToArray();
        }
    }
}
