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
    /// Moves the irregular nodes of a quad mesh of a face away from its boundary by turning edges: two quads sharing an
    /// inner edge are split the other way, along one of the two other diagonals of the six nodes around them, which
    /// takes an element from each end of the shared edge and gives one to each end of the new diagonal. Every node has
    /// an ideal number of elements and a weight; a turn is made when it lowers the sum of the weighted differences from
    /// the ideals, the best one first, or a run of up to MaxNumOfLinkedTurns turns when they lower it together, and
    /// each turn is kept only when, after the nodes around it are smoothed on the surface, no element of them folds and
    /// their worst corner does not fall below that before or MinKeptScaledJacobian, whichever is lower. A node in two
    /// elements is never made inside the face, a node of the boundary keeps one element at least, and a frozen node
    /// keeps its elements.
    /// </summary>
    internal static class GmshBoundaryValences
    {
        // Variables                                                                                                                
        public const double MinKeptScaledJacobian = 0.45;
        private const int NumOfLocalSmoothingSweeps = 20;
        private const int MaxNumOfTurnsPerNode = 4;
        private const int NumOfPairStarts = 30;
        private const int MaxNumOfLinkedTurns = 3;
        private const int NumOfBranches = 12;
        private const int NumOfSeedRings = 2;
        private const int MaxNumOfTriedTurns = 100;
        [ThreadStatic] private static int _budget;
        [ThreadStatic] private static bool _hasBudget;


        /// <summary>
        /// A turn of the edge shared by two quads: the quads, the six nodes around them and the diagonal j of these it
        /// turns to, a key of the edge and the diagonal, the fall of the cost and, once applied, the quads it replaced.
        /// </summary>
        private class Turn
        {
            public int First;
            public int Second;
            public int[] Hexagon;
            public int J;
            public long Key;
            public double Gain;
            public int[] KeptFirst;
            public int[] KeptSecond;
        }


        /// <summary>
        /// What puts a kept turn back: the turn as applied and the coordinates, parameters and normals of the nodes the
        /// smoothing moved.
        /// </summary>
        private class TurnUndo
        {
            public Turn Applied;
            public Dictionary<int, double[]> Xyz;
            public Dictionary<int, double[]> Uv;
            public Dictionary<int, double[]> Normals;
        }


        // Methods                                                                                                                  
        /// <summary>
        /// Sets the budget of a face: the number of turns that may be tried on it in all, smoothing included. It is a
        /// number and not a time, so that a face is meshed the same on a busy machine. Without a budget set the turns
        /// are bound by MaxNumOfTriedTurns alone.
        /// </summary>
        public static void SetBudget(int numOfTries)
        {
            _budget = numOfTries;
            _hasBudget = true;
        }
        /// <summary>
        /// Takes one try from the budget of the face; false when it is spent.
        /// </summary>
        public static bool Spend()
        {
            if (!_hasBudget) return true;
            if (_budget <= 0) return false;
            _budget--;
            return true;
        }
        /// <summary>
        /// Whether the budget of the face is spent.
        /// </summary>
        public static bool IsSpent()
        {
            return _hasBudget && _budget <= 0;
        }
        /// <summary>
        /// Clears the budget of the face.
        /// </summary>
        public static void ClearBudget()
        {
            _hasBudget = false;
        }
        /// <summary>
        /// Turns edges of the elements - quads and triangles, numbered into xyz and uv, the nodes below numOfFixedNodes
        /// staying where they are - while the cost falls: for each node weights[node] times the difference between its
        /// number of elements and ideals[node]. When no single turn lowers it, up to MaxNumOfLinkedTurns turns in a row
        /// are searched that lower it together (Search), around the nodes off their ideals with a weight above 1, and
        /// the best NumOfPairStarts of them are tried in turn; such a run is kept only when all its turns hold. The
        /// elements, coordinates and parameters are changed in place; normals, the unit normals of the surface at the
        /// nodes, follow the moved ones. A turn is kept down to minKeptScaledJacobian in place of MinKeptScaledJacobian
        /// when given. At most MaxNumOfTriedTurns turns are tried, each try smoothing on the surface. Returns the
        /// number of turns made.
        /// </summary>
        public static int Improve(int surfaceId, int[][] elements, double[][] xyz, double[][] uv, double[][] normals,
                                  double orientation, int numOfFixedNodes, int[] ideals, double[] weights,
                                  ICollection<int> boundaryNodes, ICollection<int> frozenNodes,
                                  double minKeptScaledJacobian = MinKeptScaledJacobian)
        {
            int numOfNodes = xyz.Length;
            List<int>[] nodeElements = GetNodeElements(elements, numOfNodes);
            HashSet<long> refused = new HashSet<long>();
            HashSet<string> refusedPairs = new HashSet<string>();
            int numOfTurns = 0;
            int numOfTried = 0;
            int maxNumOfTurns = MaxNumOfTurnsPerNode * Math.Max(1, ideals.Count(ideal => ideal > 0));
            Func<int, bool> isIrregular = node => weights[node] > 0 && nodeElements[node] != null &&
                                                  nodeElements[node].Count != ideals[node];
            // The nodes within NumOfSeedRings rings of elements of the boundary seed the turns
            HashSet<int> near = new HashSet<int>(boundaryNodes.Where(node => node < numOfNodes &&
                                                                             nodeElements[node] != null));
            for (int ring = 0; ring < NumOfSeedRings; ring++)
            {
                foreach (var node in near.ToArray())
                {
                    foreach (var e in nodeElements[node]) near.UnionWith(elements[e]);
                }
            }
            while (numOfTurns < maxNumOfTurns && numOfTried < MaxNumOfTriedTurns)
            {
                List<int> irregular = Enumerable.Range(0, numOfNodes).Where(node => isIrregular(node) &&
                                                                                    (weights[node] > 1 ||
                                                                                     near.Contains(node))).ToList();
                if (irregular.Count == 0) break;
                // The single turns around the nodes off their ideals, the best one first
                List<Turn> turns = GetTurns(irregular, elements, nodeElements, ideals, weights, boundaryNodes,
                                            frozenNodes);
                bool turned = false;
                foreach (var turn in turns.Where(t => t.Gain > 0 && !refused.Contains(t.Key))
                                          .OrderByDescending(t => t.Gain))
                {
                    if (++numOfTried > MaxNumOfTriedTurns || !Spend()) break;
                    if (TryTurn(surfaceId, elements, xyz, uv, normals, orientation, numOfFixedNodes, nodeElements,
                                turn, minKeptScaledJacobian) != null)
                    {
                        turned = true;
                        numOfTurns++;
                        break;
                    }
                    refused.Add(turn.Key);
                }
                if (turned) continue;
                if (numOfTried >= MaxNumOfTriedTurns) break;
                // Up to MaxNumOfLinkedTurns turns in a row that lower the cost together
                HashSet<int> region = new HashSet<int>(irregular.Where(node => weights[node] > 1));
                for (int ring = 0; ring < 2; ring++)
                {
                    foreach (var node in region.ToArray())
                    {
                        foreach (var e in nodeElements[node]) region.UnionWith(elements[e]);
                    }
                }
                List<Tuple<double, List<Turn>>> sequences = new List<Tuple<double, List<Turn>>>();
                Search(region, new List<Turn>(), 0, elements, nodeElements, ideals, weights, boundaryNodes,
                       frozenNodes, refusedPairs, sequences);
                foreach (var sequence in sequences.OrderByDescending(t => t.Item1).Take(NumOfPairStarts))
                {
                    if (numOfTried >= MaxNumOfTriedTurns || IsSpent()) break;
                    List<TurnUndo> undos = new List<TurnUndo>();
                    foreach (var turn in sequence.Item2)
                    {
                        numOfTried++;
                        if (!Spend()) break;
                        TurnUndo undo = TryTurn(surfaceId, elements, xyz, uv, normals, orientation, numOfFixedNodes,
                                                nodeElements, turn, minKeptScaledJacobian);
                        if (undo == null) break;
                        undos.Add(undo);
                    }
                    if (undos.Count == sequence.Item2.Count)
                    {
                        turned = true;
                        numOfTurns += undos.Count;
                        break;
                    }
                    for (int k = undos.Count - 1; k >= 0; k--)
                        Undo(elements, nodeElements, xyz, uv, normals, undos[k]);
                    refusedPairs.Add(GetSequenceKey(sequence.Item2));
                }
                if (!turned) break;
            }
            return numOfTurns;
        }
        /// <summary>
        /// Adds to sequences every run of up to MaxNumOfLinkedTurns turns that lowers the cost, with its fall: the
        /// first turn around the nodes of the region, each next one around the nodes the one before changed, the
        /// NumOfBranches best of them at each step. The turns are applied while searched and put back after.
        /// </summary>
        private static void Search(IEnumerable<int> nodes, List<Turn> sequence, double gain, int[][] elements,
                                   List<int>[] nodeElements, int[] ideals, double[] weights,
                                   ICollection<int> boundaryNodes, ICollection<int> frozenNodes,
                                   HashSet<string> refused, List<Tuple<double, List<Turn>>> sequences)
        {
            List<Turn> turns = GetTurns(nodes, elements, nodeElements, ideals, weights, boundaryNodes, frozenNodes)
                               .Where(turn => !double.IsNegativeInfinity(turn.Gain))
                               .OrderByDescending(turn => turn.Gain).Take(NumOfBranches).ToList();
            foreach (var turn in turns)
            {
                double total = gain + turn.Gain;
                Turn applied = Apply(elements, nodeElements, turn);
                sequence.Add(turn);
                if (total > 0 && sequence.Count > 1 && !refused.Contains(GetSequenceKey(sequence)))
                    sequences.Add(Tuple.Create(total, new List<Turn>(sequence)));
                if (sequence.Count < MaxNumOfLinkedTurns)
                {
                    HashSet<int> next = new HashSet<int>(turn.Hexagon);
                    foreach (var node in turn.Hexagon)
                    {
                        foreach (var e in nodeElements[node]) next.UnionWith(elements[e]);
                    }
                    Search(next, sequence, total, elements, nodeElements, ideals, weights, boundaryNodes, frozenNodes,
                           refused, sequences);
                }
                sequence.RemoveAt(sequence.Count - 1);
                Unapply(elements, nodeElements, applied);
            }
        }
        private static string GetSequenceKey(List<Turn> sequence)
        {
            return string.Join("/", sequence.Select(turn => turn.Key));
        }
        /// <summary>
        /// The turns of the edges of the elements of the nodes, each with its gain - negative infinity when it is not
        /// allowed.
        /// </summary>
        private static List<Turn> GetTurns(IEnumerable<int> nodes, int[][] elements, List<int>[] nodeElements,
                                           int[] ideals, double[] weights, ICollection<int> boundaryNodes,
                                           ICollection<int> frozenNodes)
        {
            List<Turn> turns = new List<Turn>();
            HashSet<long> seen = new HashSet<long>();
            foreach (var node in nodes)
            {
                if (nodeElements[node] == null) continue;
                foreach (var e in nodeElements[node])
                {
                    int[] element = elements[e];
                    for (int k = 0; k < element.Length; k++)
                    {
                        int a = element[k];
                        int b = element[(k + 1) % element.Length];
                        if (!seen.Add(GetEdgeKey(a, b))) continue;
                        int first;
                        int second;
                        if (!TryGetQuadPair(a, b, elements, nodeElements, out first, out second)) continue;
                        int[] hexagon = GetHexagon(elements[first], elements[second], a, b);
                        if (hexagon == null) continue;
                        for (int j = 1; j <= 2; j++)
                        {
                            Turn turn = new Turn();
                            turn.First = first;
                            turn.Second = second;
                            turn.Hexagon = hexagon;
                            turn.J = j;
                            turn.Key = GetEdgeKey(a, b) * 4 + j;
                            turn.Gain = GetGain(a, b, hexagon[j], hexagon[j + 3], ideals, weights, nodeElements,
                                                boundaryNodes, frozenNodes, elements);
                            turns.Add(turn);
                        }
                    }
                }
            }
            return turns;
        }
        /// <summary>
        /// The fall of the cost when the edge from a to b gives way to the diagonal from c to d, or negative infinity
        /// when the turn is not allowed.
        /// </summary>
        private static double GetGain(int a, int b, int c, int d, int[] ideals, double[] weights,
                                      List<int>[] nodeElements, ICollection<int> boundaryNodes,
                                      ICollection<int> frozenNodes, int[][] elements)
        {
            if (frozenNodes.Contains(a) || frozenNodes.Contains(b) || frozenNodes.Contains(c) ||
                frozenNodes.Contains(d)) return double.NegativeInfinity;
            double gain = 0;
            if (!AddGain(a, -1, ideals, weights, nodeElements, boundaryNodes, ref gain) ||
                !AddGain(b, -1, ideals, weights, nodeElements, boundaryNodes, ref gain) ||
                !AddGain(c, 1, ideals, weights, nodeElements, boundaryNodes, ref gain) ||
                !AddGain(d, 1, ideals, weights, nodeElements, boundaryNodes, ref gain)) return double.NegativeInfinity;
            // The diagonal must not be an edge already
            foreach (var e in nodeElements[c])
            {
                if (Array.IndexOf(elements[e], d) >= 0) return double.NegativeInfinity;
            }
            return gain;
        }
        /// <summary>
        /// Adds to gain the fall of the cost of the node when its number of elements changes by change; false when
        /// the node would be left in too few.
        /// </summary>
        private static bool AddGain(int node, int change, int[] ideals, double[] weights, List<int>[] nodeElements,
                                    ICollection<int> boundaryNodes, ref double gain)
        {
            int count = nodeElements[node].Count;
            int changed = count + change;
            if (changed < (boundaryNodes.Contains(node) ? 1 : 3)) return false;
            gain += weights[node] * (Math.Abs(count - ideals[node]) - Math.Abs(changed - ideals[node]));
            return true;
        }
        /// <summary>
        /// Splits the two quads of the turn along its diagonal, with no smoothing; returns the turn with the quads it
        /// replaced, for Unapply.
        /// </summary>
        private static Turn Apply(int[][] elements, List<int>[] nodeElements, Turn turn)
        {
            Turn applied = new Turn();
            applied.First = turn.First;
            applied.Second = turn.Second;
            applied.J = turn.J;
            applied.Key = turn.Key;
            applied.Hexagon = turn.Hexagon;
            applied.KeptFirst = elements[turn.First];
            applied.KeptSecond = elements[turn.Second];
            int[] firstQuad = Enumerable.Range(turn.J, 4).Select(k => turn.Hexagon[k % 6]).ToArray();
            int[] secondQuad = Enumerable.Range(turn.J + 3, 4).Select(k => turn.Hexagon[k % 6]).ToArray();
            elements[turn.First] = firstQuad;
            elements[turn.Second] = secondQuad;
            Relink(nodeElements, turn.First, applied.KeptFirst, firstQuad);
            Relink(nodeElements, turn.Second, applied.KeptSecond, secondQuad);
            return applied;
        }
        /// <summary>
        /// Puts back the quads an applied turn replaced.
        /// </summary>
        private static void Unapply(int[][] elements, List<int>[] nodeElements, Turn applied)
        {
            Relink(nodeElements, applied.First, elements[applied.First], applied.KeptFirst);
            Relink(nodeElements, applied.Second, elements[applied.Second], applied.KeptSecond);
            elements[applied.First] = applied.KeptFirst;
            elements[applied.Second] = applied.KeptSecond;
        }
        /// <summary>
        /// Splits the two quads of the turn along its diagonal, smooths the free nodes around them and keeps the turn
        /// when it holds. Returns what puts it back (Undo) when it was kept, null otherwise.
        /// </summary>
        private static TurnUndo TryTurn(int surfaceId, int[][] elements, double[][] xyz, double[][] uv,
                                        double[][] normals, double orientation, int numOfFixedNodes,
                                        List<int>[] nodeElements, Turn turn, double minKeptScaledJacobian)
        {
            // The nodes of the hexagon and those next to them
            HashSet<int> around = new HashSet<int>(turn.Hexagon);
            foreach (var node in turn.Hexagon)
            {
                foreach (var e in nodeElements[node]) around.UnionWith(elements[e]);
            }
            HashSet<int> judged = new HashSet<int>(around.SelectMany(node => nodeElements[node]));
            double before = judged.Min(e => GetWorstCorner(elements[e], xyz, normals, orientation));
            int[] freeNodes = around.Where(node => node >= numOfFixedNodes).ToArray();
            TurnUndo undo = new TurnUndo();
            undo.Applied = Apply(elements, nodeElements, turn);
            undo.Xyz = freeNodes.ToDictionary(node => node, node => xyz[node]);
            undo.Uv = freeNodes.ToDictionary(node => node, node => uv[node]);
            undo.Normals = freeNodes.ToDictionary(node => node, node => normals[node]);
            int[][] local = judged.Select(e => elements[e]).ToArray();
            // The two new quads at the nodes where they are; only a turn that does not hold so is smoothed
            double floor = Math.Min(before, minKeptScaledJacobian);
            double fixedWorst = Math.Min(GetWorstCorner(elements[turn.First], xyz, normals, orientation),
                                         GetWorstCorner(elements[turn.Second], xyz, normals, orientation));
            if (fixedWorst > 0 && fixedWorst >= floor) return undo;
            if (freeNodes.Length > 0 &&
                GmshQuadSurface.SmoothOnTangents(surfaceId, xyz, uv, local, freeNodes, NumOfLocalSmoothingSweeps,
                                                 SubmapFaceDetector.MinScaledJacobian))
            {
                double[][] movedNormals = GmshQuadMesher.GetNormals(surfaceId, freeNodes.Select(node => uv[node])
                                                                                        .ToArray());
                for (int k = 0; k < freeNodes.Length; k++)
                {
                    if (movedNormals[k] != null) normals[freeNodes[k]] = movedNormals[k];
                }
            }
            double after = local.Min(element => GetWorstCorner(element, xyz, normals, orientation));
            if (after > 0 && after >= floor) return undo;
            Undo(elements, nodeElements, xyz, uv, normals, undo);
            return null;
        }
        /// <summary>
        /// Puts back a kept turn: its quads and the nodes the smoothing moved.
        /// </summary>
        private static void Undo(int[][] elements, List<int>[] nodeElements, double[][] xyz, double[][] uv,
                                 double[][] normals, TurnUndo undo)
        {
            Unapply(elements, nodeElements, undo.Applied);
            foreach (var entry in undo.Xyz) xyz[entry.Key] = entry.Value;
            foreach (var entry in undo.Uv) uv[entry.Key] = entry.Value;
            foreach (var entry in undo.Normals) normals[entry.Key] = entry.Value;
        }
        /// <summary>
        /// Moves element e from the lists of the nodes of its old connectivity to those of its new one.
        /// </summary>
        private static void Relink(List<int>[] nodeElements, int e, int[] from, int[] to)
        {
            foreach (var node in from) nodeElements[node].Remove(e);
            foreach (var node in to)
            {
                if (nodeElements[node] == null) nodeElements[node] = new List<int>();
                nodeElements[node].Add(e);
            }
        }
        /// <summary>
        /// The two quads that share the edge from a to b and no other element; false when there are not two.
        /// </summary>
        private static bool TryGetQuadPair(int a, int b, int[][] elements, List<int>[] nodeElements, out int first,
                                           out int second)
        {
            first = -1;
            second = -1;
            int numOfBoth = 0;
            foreach (var e in nodeElements[a])
            {
                if (Array.IndexOf(elements[e], b) < 0) continue;
                if (++numOfBoth > 2) break;
                if (numOfBoth == 1) first = e;
                else second = e;
            }
            if (numOfBoth != 2 || elements[first].Length != 4 || elements[second].Length != 4)
            {
                first = -1;
                second = -1;
                return false;
            }
            return true;
        }
        /// <summary>
        /// The six nodes around two quads sharing the edge from a to b, in their order around them, starting at a, so
        /// that b is the fourth; null when they do not join that way.
        /// </summary>
        private static int[] GetHexagon(int[] first, int[] second, int a, int b)
        {
            // The edges of the two quads but the shared one, each from its node to the next
            int[] froms = new int[8];
            int[] tos = new int[8];
            int numOfEdges = 0;
            for (int q = 0; q < 2; q++)
            {
                int[] element = q == 0 ? first : second;
                for (int k = 0; k < 4; k++)
                {
                    int from = element[k];
                    int to = element[(k + 1) % 4];
                    if ((from == a && to == b) || (from == b && to == a)) continue;
                    if (GetNext(froms, tos, numOfEdges, from) != -1) return null;
                    froms[numOfEdges] = from;
                    tos[numOfEdges] = to;
                    numOfEdges++;
                }
            }
            int[] hexagon = new int[6];
            hexagon[0] = a;
            for (int k = 1; k < 6; k++)
            {
                int following = GetNext(froms, tos, numOfEdges, hexagon[k - 1]);
                if (following == -1 || following == a) return null;
                for (int j = 0; j < k; j++)
                {
                    if (hexagon[j] == following) return null;
                }
                hexagon[k] = following;
            }
            if (GetNext(froms, tos, numOfEdges, hexagon[5]) != a || hexagon[3] != b) return null;
            return hexagon;
        }
        private static int GetNext(int[] froms, int[] tos, int numOfEdges, int from)
        {
            for (int k = 0; k < numOfEdges; k++)
            {
                if (froms[k] == from) return tos[k];
            }
            return -1;
        }
        /// <summary>
        /// The elements of each node.
        /// </summary>
        public static List<int>[] GetNodeElements(int[][] elements, int numOfNodes)
        {
            List<int>[] nodeElements = new List<int>[numOfNodes];
            for (int e = 0; e < elements.Length; e++)
            {
                foreach (var node in elements[e])
                {
                    if (nodeElements[node] == null) nodeElements[node] = new List<int>();
                    nodeElements[node].Add(e);
                }
            }
            return nodeElements;
        }
        private static long GetEdgeKey(int a, int b)
        {
            return a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        }
        private static double GetWorstCorner(int[] element, double[][] xyz, double[][] normals, double orientation)
        {
            double worst = 1;
            for (int c = 0; c < element.Length; c++)
                worst = Math.Min(worst, GmshQuadMesher.GetSpaceScaledJacobian(element, c, xyz, normals, orientation));
            return worst;
        }
    }
}
