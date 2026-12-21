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
    /// The layout of a face laid as one transition strip between four corners (GmshPatchMesher.LayStrip). Two opposite
    /// sides, the rows, carry as many elements, which is the number of rows; the node lines run from the start side to the
    /// end side opposite it, line 0 on the start side and the last line on the end side. A side may have corners inside
    /// it, vertices the boundary rule gives one element, which split it into segments. A start side with such corners
    /// is followed by CollarDepth collar rows that turn at every corner with one corner quad, so that the corner keeps
    /// one element: every collar row loses one element of each segment at every corner it turns at, and the last collar
    /// line has a node of five elements at every corner, a join. The transition line, the last collar line or line 1
    /// without a collar, and the line after it hold the transitions of three elements to one that the difference left
    /// to the end side asks for, forward when the transition line has more elements and in reverse when it has fewer,
    /// spread evenly, symmetrically and away from the feet and the joins, so that no irregular node is a node of an
    /// element on the boundary. The other lines carry the elements of the end side.
    /// </summary>
    public class PatchStripPlan
    {
        // Variables
        public const int CollarDepth = 2;
        public const int TransitionMargin = 2;
        private int _startSide;
        private int _numOfRows;
        private int _numOfCollarRows;
        private int[][] _collarSegmentCounts;
        private int[][] _collarJoins;
        private int _transitionLine;
        private int _endCount;
        private bool _reversed;
        private int[] _transitionStarts;


        // Properties
        public int StartSide { get { return _startSide; } }
        public int NumOfRows { get { return _numOfRows; } }
        public int NumOfCollarRows { get { return _numOfCollarRows; } }
        /// <summary>
        /// The counts of the segments of the start side on every collar line, line 0 the start side itself.
        /// </summary>
        public int[][] CollarSegmentCounts { get { return _collarSegmentCounts; } }
        /// <summary>
        /// The nodes of every collar line, from the end of line 0 at the first foot, where its segments meet.
        /// </summary>
        public int[][] CollarJoins { get { return _collarJoins; } }
        public int TransitionLine { get { return _transitionLine; } }
        public int TransitionLineCount { get { return _collarSegmentCounts[_numOfCollarRows].Sum(); } }
        public int EndCount { get { return _endCount; } }
        /// <summary>
        /// Whether the transitions run in reverse, one element of the transition line to three of the line after it.
        /// </summary>
        public bool IsReversed { get { return _reversed; } }
        /// <summary>
        /// The first node on the transition line of every transition: of its one element in reverse, of its three
        /// elements forward.
        /// </summary>
        public int[] TransitionStarts { get { return _transitionStarts; } }


        // Constructors
        private PatchStripPlan()
        {
        }


        // Methods
        /// <summary>
        /// The plan for the counts of the segments of the four sides, side k from corner k to corner k + 1 along the
        /// loop, rowSide and rowSide + 2 the rows; null with the reason when the counts leave no strip.
        /// </summary>
        public static PatchStripPlan Create(int[][] sideSegmentCounts, int rowSide, out string reason)
        {
            reason = null;
            int[] rows = new int[] { rowSide, rowSide + 2 };
            if (rows.Any(side => sideSegmentCounts[side].Length != 1))
            {
                reason = "a row of its transition strip has a corner inside it";
                return null;
            }
            int numOfRows = sideSegmentCounts[rowSide][0];
            if (sideSegmentCounts[rowSide + 2][0] != numOfRows)
            {
                reason = "the rows of its transition strip, " + numOfRows + " and " + sideSegmentCounts[rowSide + 2][0] +
                         ", are not equal";
                return null;
            }
            int a = rowSide + 1;
            int b = (rowSide + 3) % 4;
            if (sideSegmentCounts[a].Length > 1 && sideSegmentCounts[b].Length > 1)
            {
                reason = "both sides between the rows of its transition strip have corners inside them";
                return null;
            }
            PatchStripPlan plan = new PatchStripPlan();
            plan._numOfRows = numOfRows;
            if (sideSegmentCounts[a].Length > 1) plan._startSide = a;
            else if (sideSegmentCounts[b].Length > 1) plan._startSide = b;
            else plan._startSide = sideSegmentCounts[a][0] >= sideSegmentCounts[b][0] ? a : b;
            int[] startCounts = sideSegmentCounts[plan._startSide];
            int numOfSegments = startCounts.Length;
            plan._numOfCollarRows = numOfSegments > 1 ? CollarDepth : 0;
            plan._collarSegmentCounts = new int[plan._numOfCollarRows + 1][];
            plan._collarJoins = new int[plan._numOfCollarRows + 1][];
            for (int j = 0; j <= plan._numOfCollarRows; j++)
            {
                plan._collarSegmentCounts[j] = new int[numOfSegments];
                for (int s = 0; s < numOfSegments; s++)
                {
                    int lost = j * ((s > 0 ? 1 : 0) + (s < numOfSegments - 1 ? 1 : 0));
                    plan._collarSegmentCounts[j][s] = startCounts[s] - lost;
                }
                if (plan._collarSegmentCounts[j].Min() < 1)
                {
                    reason = "a segment of the side of its transition strip with corners is too short for its collar";
                    return null;
                }
                plan._collarJoins[j] = new int[numOfSegments - 1];
                for (int s = 0, sum = 0; s < numOfSegments - 1; s++)
                {
                    sum += plan._collarSegmentCounts[j][s];
                    plan._collarJoins[j][s] = sum;
                }
            }
            plan._endCount = sideSegmentCounts[(plan._startSide + 2) % 4].Sum();
            int transitionCount = plan._collarSegmentCounts[plan._numOfCollarRows].Sum();
            int difference = plan._endCount - transitionCount;
            if (difference % 2 != 0)
            {
                reason = "its transition strip leaves an odd difference of " + Math.Abs(difference) + " elements";
                return null;
            }
            plan._transitionLine = Math.Max(plan._numOfCollarRows, 1);
            plan._reversed = difference > 0;
            int numOfTransitions = Math.Abs(difference) / 2;
            // Every irregular node lies on a line at least two away from the start and the end side: the joins, and the
            // nodes of five elements of a transition, on the transition line in reverse and on the next one forward
            List<int> irregularLines = new List<int>();
            if (plan._numOfCollarRows > 0) irregularLines.Add(plan._numOfCollarRows);
            if (numOfTransitions > 0) irregularLines.Add(plan._transitionLine + (plan._reversed ? 0 : 1));
            if (irregularLines.Any(line => line < 2 || line > numOfRows - 2))
            {
                reason = "its transition strip of " + numOfRows + " rows has no room to keep its irregular nodes off " +
                         "the elements on its boundary";
                return null;
            }
            int[] blocked = plan._numOfCollarRows > 0 ? plan._collarJoins[plan._numOfCollarRows] : new int[0];
            plan._transitionStarts = GetTransitionStarts(transitionCount, plan._reversed ? 1 : 3, blocked,
                                                         numOfTransitions);
            if (plan._transitionStarts == null)
            {
                reason = "its transition strip has no room for " + numOfTransitions + " transitions on a line of " +
                         transitionCount + " elements";
                return null;
            }
            return plan;
        }
        /// <summary>
        /// The quads of the strip on the nodes of its four sides, given by their indices: the start side and the end side
        /// both from the start of the second side to its end, the second side and the fourth both from the start side to
        /// the end side, and the nodes of the start side at its ends and its corners. The new nodes are numbered from
        /// firstNewNode in the order of newNodes, which says where each lies: the node lines first, then the inner nodes
        /// of the transitions. The quads turn the way the sides are listed with the start side first.
        /// </summary>
        public List<int[]> Build(int[] start, int[] end, int[] startSide, int[] endSide, int[] startCorners,
                                 int firstNewNode, out List<PatchStripNode> newNodes)
        {
            List<PatchStripNode> nodes = new List<PatchStripNode>();
            Func<PatchStripNode, int> add = node =>
            {
                nodes.Add(node);
                return firstNewNode + nodes.Count - 1;
            };
            int m = end.Length - 1;
            int[][] lines = new int[_numOfRows + 1][];
            lines[0] = start;
            lines[_numOfRows] = end;
            int lastStartLine = Math.Max(_numOfCollarRows, 1);
            for (int j = 1; j < _numOfRows; j++)
            {
                List<int> line = new List<int>() { startSide[j] };
                if (j <= lastStartLine && _numOfCollarRows > 0)
                {
                    int[] segmentCounts = _collarSegmentCounts[j];
                    for (int segment = 0; segment < segmentCounts.Length; segment++)
                    {
                        int count = segmentCounts[segment];
                        for (int i = 1; i <= count; i++)
                        {
                            if (segment == segmentCounts.Length - 1 && i == count) break;
                            line.Add(add(PatchStripNode.OnCollar(j, segment, (double)i / count)));
                        }
                    }
                }
                else if (j <= lastStartLine)
                {
                    for (int i = 1; i < start.Length - 1; i++) line.Add(add(PatchStripNode.OnStartLine(j, i)));
                }
                else
                {
                    for (int i = 1; i < m; i++) line.Add(add(PatchStripNode.OnEndLine(j, i)));
                }
                line.Add(endSide[j]);
                lines[j] = line.ToArray();
            }
            List<int[]> quads = new List<int[]>();
            Action<int, int, int, int> addQuad = (a, b, c, d) => quads.Add(new int[] { a, b, c, d });
            // The collar rows: the segments straight, joined at every corner by one corner quad
            for (int j = 0; j < _numOfCollarRows; j++)
            {
                int[] above = lines[j];
                int[] below = lines[j + 1];
                int[] aboveJoins = new int[] { 0 }.Concat(j == 0 ? startCorners.Skip(1).Take(startCorners.Length - 2) :
                                                                    _collarJoins[j])
                                                   .Concat(new int[] { above.Length - 1 }).ToArray();
                int[] belowJoins = new int[] { 0 }.Concat(_collarJoins[j + 1])
                                                   .Concat(new int[] { below.Length - 1 }).ToArray();
                int numOfSegments = aboveJoins.Length - 1;
                for (int segment = 0; segment < numOfSegments; segment++)
                {
                    int from = aboveJoins[segment] + (segment > 0 ? 1 : 0);
                    int to = aboveJoins[segment + 1] - (segment < numOfSegments - 1 ? 1 : 0);
                    int belowFrom = belowJoins[segment];
                    if (to - from != belowJoins[segment + 1] - belowFrom)
                        throw new CaeException("The collar of a transition strip does not close.");
                    for (int i = 0; i < to - from; i++)
                        addQuad(above[from + i], above[from + i + 1], below[belowFrom + i + 1], below[belowFrom + i]);
                    if (segment < numOfSegments - 1)
                    {
                        int join = aboveJoins[segment + 1];
                        addQuad(above[join - 1], above[join], above[join + 1], below[belowJoins[segment + 1]]);
                    }
                }
            }
            // Without a collar the first row runs straight along the start side
            if (_numOfCollarRows == 0)
            {
                for (int i = 0; i < start.Length - 1; i++)
                    addQuad(lines[0][i], lines[0][i + 1], lines[1][i + 1], lines[1][i]);
            }
            // The transitions between the transition line and the next
            int[] low = lines[_transitionLine];
            int[] high = lines[_transitionLine + 1];
            HashSet<int> startSet = new HashSet<int>(_transitionStarts);
            int ih = 0;
            for (int il = 0; il < low.Length - 1;)
            {
                if (!startSet.Contains(il))
                {
                    addQuad(low[il], low[il + 1], high[ih + 1], high[ih]);
                    il++;
                    ih++;
                    continue;
                }
                if (_reversed)
                {
                    int b0 = low[il];
                    int b1 = low[il + 1];
                    int t0 = high[ih];
                    int t1 = high[ih + 1];
                    int t2 = high[ih + 2];
                    int t3 = high[ih + 3];
                    int p1 = add(PatchStripNode.InTransition(t1, b0, b1, true));
                    int p2 = add(PatchStripNode.InTransition(t2, b0, b1, false));
                    addQuad(b0, b1, p2, p1);
                    addQuad(b0, p1, t1, t0);
                    addQuad(p1, p2, t2, t1);
                    addQuad(p2, b1, t3, t2);
                    il += 1;
                    ih += 3;
                }
                else
                {
                    int t0 = low[il];
                    int t1 = low[il + 1];
                    int t2 = low[il + 2];
                    int t3 = low[il + 3];
                    int b0 = high[ih];
                    int b1 = high[ih + 1];
                    int p1 = add(PatchStripNode.InTransition(t1, b0, b1, true));
                    int p2 = add(PatchStripNode.InTransition(t2, b0, b1, false));
                    addQuad(t0, t1, p1, b0);
                    addQuad(t1, t2, p2, p1);
                    addQuad(t2, t3, b1, p2);
                    addQuad(p1, p2, b1, b0);
                    il += 3;
                    ih += 1;
                }
            }
            if (ih != high.Length - 1)
                throw new CaeException("The transitions of a strip end at the " + ih + "th of " + (high.Length - 1) +
                                       " elements.");
            // The rows of the end side
            for (int j = _transitionLine + 1; j < _numOfRows; j++)
            {
                for (int i = 0; i < m; i++) addQuad(lines[j][i], lines[j][i + 1], lines[j + 1][i + 1], lines[j + 1][i]);
            }
            newNodes = nodes;
            return quads;
        }
        /// <summary>
        /// The first nodes of the given number of groups of width elements on a line of n elements, each nearest to the
        /// even spread, TransitionMargin away from the ends of the line and from the blocked nodes, the groups more than
        /// one element apart; a tie goes toward the middle of the line. Null when they do not fit.
        /// </summary>
        public static int[] GetTransitionStarts(int n, int width, int[] blocked, int count)
        {
            if (count == 0) return new int[0];
            List<int> allowed = new List<int>();
            for (int i = TransitionMargin; i + width <= n - TransitionMargin; i++)
            {
                if (blocked.All(node => i + width <= node - TransitionMargin || i >= node + TransitionMargin))
                    allowed.Add(i);
            }
            List<int> chosen = new List<int>();
            for (int t = 0; t < count; t++)
            {
                double centre = (t + 0.5) * n / count;
                int[] free = allowed.Where(i => chosen.All(c => Math.Abs(i - c) >= width + 1)).ToArray();
                if (free.Length == 0) return null;
                chosen.Add(free.OrderBy(i => Math.Abs(i + 0.5 * width - centre))
                               .ThenBy(i => Math.Abs(i + 0.5 * width - 0.5 * n)).First());
            }
            return chosen.OrderBy(i => i).ToArray();
        }
    }
}
