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

namespace CaeMesh
{
    /// <summary>
    /// The relaxation and the evening of GmshShellSideSpacing for a whole chain, with the steps of a relaxation taken at
    /// once. A relaxation step moves every node towards the weighted mean its pairs ask for, so the nodes that pairs join
    /// - one line of the lattice across its faces - move on their own, and their steps are the powers of one small matrix.
    /// The sum of the powers over the steps is what a relaxation that runs to its limit of steps does, and the last power
    /// tells whether the relaxation would still be moving the nodes at that limit. The powers settle on what is left of
    /// a line that nothing holds, which the steps slide as a whole; the sum without it is what a relaxation that settles
    /// does. A chain of a thousand edges whose pairs cannot all agree took a million steps over all its nodes, twenty
    /// minutes, for what these sums give in seconds. They do not give the fractions of the steps to the last digit,
    /// and where the steps ran to their limit with intervals held at the minimum only nearly.
    /// The minimum intervals of an edge, which a step keeps by pooling its nodes, are kept by holding the intervals that
    /// fall short at the minimum and letting go those that pull apart. The evening is that of GmshShellSpacingEdge.
    /// A chain with more than MaxSetNodes nodes on one line is left to the steps.
    /// </summary>
    internal class GmshShellSpacingRelaxation
    {
        // Variables                                                                                                                
        private const int MaxSetNodes = 400;
        private const int MaxDoublings = 24;
        private const int MaxGapRounds = 30;
        private const int MaxClusterGaps = 400;
        private const double SettledPowerTolerance = 1E-14;
        private const double FreeLineSteps = 1 << 25;
        private const double GapTolerance = 1E-13;
        private const double PivotTolerance = 1E-12;
        //
        private readonly GmshShellSpacingEdge[] _edges;
        private readonly int[] _edgeStarts;
        private readonly int[] _nodeEdges;
        private readonly bool[] _nodeMovable;
        private readonly double[] _fractions;
        private readonly double[] _meshedFractions;
        //
        private readonly int[] _pairFirsts;
        private readonly int[] _pairSeconds;
        private readonly double[] _pairFirstOffsets;
        private readonly double[] _pairFirstScales;
        private readonly double[] _pairSecondOffsets;
        private readonly double[] _pairSecondScales;
        private readonly int[] _targetNodes;
        private readonly double[] _targetOffsets;
        private readonly double[] _targetScales;
        private readonly double[] _targetValues;
        private readonly bool _hasTargetLists;
        private readonly int _stepDoublings;
        private readonly double _relaxationTolerance;
        private readonly double _targetWeight;
        // The nodes that pairs join, set by set, with what a relaxation does to them
        private bool[] _edgeHasRequests;
        private double[] _weights;
        private int[] _nodeSets;
        private int[] _nodeSetIndices;
        private int[][] _setNodes;
        private double[][] _setCappedResponses;
        private double[][] _setSettledResponses;
        private double[][] _setFreeResponses;
        private double[][] _setLastSteps;
        private double[][] _setErrors;
        private double[][] _setMoves;
        private double[] _setLastStepSizes;
        private bool[] _setErrorsKnown;
        private bool[] _setLastStepSizesKnown;
        private bool[] _setMovesKnown;
        private bool[] _setMovesCapped;
        private int _cappingSet;
        private bool _capped;
        // The intervals held at the minimum; an interval has the index of its first node
        private readonly bool[] _gapHeld;
        private readonly double[] _gapForces;
        private readonly List<int> _heldGaps = new List<int>();
        private readonly HashSet<int> _releasedGaps = new HashSet<int>();
        private bool _heldGapsChanged;
        private int[][] _clusterGaps;
        private double[][] _clusterFactors;
        private readonly Dictionary<string, double[]> _clusterCache = new Dictionary<string, double[]>();
        //
        private readonly double[] _errors;
        private readonly double[] _freeMoves;
        private readonly double[] _moves;
        private readonly double[] _levels;
        private readonly int[] _blockSizes;
        private readonly double[] _indices;
        // The fractions the last evening made of those of an edge, which it makes again of the same fractions
        private readonly double[] _evenedFractions;
        private readonly bool[] _edgeEvened;
        private readonly bool[] _edgeUnchanged;


        // Constructor                                                                                                              
        private GmshShellSpacingRelaxation(List<GmshShellSpacingPatch> chain, GmshShellSpacingEdge[] chainEdges,
                                           Dictionary<GmshShellSpacingEdge, int> edgeIndices, int stepDoublings,
                                           double relaxationTolerance, double targetWeight)
        {
            _edges = chainEdges;
            _stepDoublings = stepDoublings;
            _relaxationTolerance = relaxationTolerance;
            _targetWeight = targetWeight;
            //
            int maxNodes = 0;
            _edgeStarts = new int[chainEdges.Length + 1];
            for (int e = 0; e < chainEdges.Length; e++)
            {
                _edgeStarts[e + 1] = _edgeStarts[e] + chainEdges[e].NumOfNodes;
                maxNodes = Math.Max(maxNodes, chainEdges[e].NumOfNodes);
            }
            int numOfNodes = _edgeStarts[chainEdges.Length];
            _nodeEdges = new int[numOfNodes];
            _nodeMovable = new bool[numOfNodes];
            _fractions = new double[numOfNodes];
            _meshedFractions = new double[numOfNodes];
            for (int e = 0; e < chainEdges.Length; e++)
            {
                GmshShellSpacingEdge edge = chainEdges[e];
                int last = edge.NumOfNodes - 1;
                for (int k = 0; k <= last; k++)
                {
                    int node = _edgeStarts[e] + k;
                    _nodeEdges[node] = e;
                    _nodeMovable[node] = edge.IsMovable && k > 0 && k < last && !edge.IsHeld(k);
                    _fractions[node] = edge.GetFraction(k);
                    _meshedFractions[node] = edge.GetMeshedFraction(k);
                }
            }
            //
            int numOfPairs = 0;
            int numOfTargets = 0;
            foreach (GmshShellSpacingPatch patch in chain)
            {
                numOfPairs += patch.Pairs.Count;
                if (patch.Targets == null) continue;
                _hasTargetLists = true;
                numOfTargets += patch.Targets.Count;
            }
            _pairFirsts = new int[numOfPairs];
            _pairSeconds = new int[numOfPairs];
            _pairFirstOffsets = new double[numOfPairs];
            _pairFirstScales = new double[numOfPairs];
            _pairSecondOffsets = new double[numOfPairs];
            _pairSecondScales = new double[numOfPairs];
            _targetNodes = new int[numOfTargets];
            _targetOffsets = new double[numOfTargets];
            _targetScales = new double[numOfTargets];
            _targetValues = new double[numOfTargets];
            int pairIndex = 0;
            int targetIndex = 0;
            foreach (GmshShellSpacingPatch patch in chain)
            {
                foreach (var pair in patch.Pairs)
                {
                    _pairFirsts[pairIndex] = _edgeStarts[edgeIndices[pair.First.Edge]] + pair.First.Index;
                    _pairFirstOffsets[pairIndex] = pair.First.Offset;
                    _pairFirstScales[pairIndex] = pair.First.Scale;
                    _pairSeconds[pairIndex] = _edgeStarts[edgeIndices[pair.Second.Edge]] + pair.Second.Index;
                    _pairSecondOffsets[pairIndex] = pair.Second.Offset;
                    _pairSecondScales[pairIndex] = pair.Second.Scale;
                    pairIndex++;
                }
                if (patch.Targets == null) continue;
                foreach (var target in patch.Targets)
                {
                    _targetNodes[targetIndex] = _edgeStarts[edgeIndices[target.Node.Edge]] + target.Node.Index;
                    _targetOffsets[targetIndex] = target.Node.Offset;
                    _targetScales[targetIndex] = target.Node.Scale;
                    _targetValues[targetIndex] = target.Target;
                    targetIndex++;
                }
            }
            //
            _gapHeld = new bool[numOfNodes];
            _gapForces = new double[numOfNodes];
            _errors = new double[numOfNodes];
            _freeMoves = new double[numOfNodes];
            _moves = new double[numOfNodes];
            _levels = new double[maxNodes];
            _blockSizes = new int[maxNodes];
            _indices = new double[maxNodes];
            _evenedFractions = new double[numOfNodes];
            _edgeEvened = new bool[chainEdges.Length];
            _edgeUnchanged = new bool[chainEdges.Length];
        }


        // Methods                                                                                                                  
        /// <summary>
        /// Null for a chain that is left to the steps: one with more nodes on a line of its lattice than the matrices are
        /// worth, a limit of steps that is not a power of two, or a pair on an edge outside the chain.
        /// </summary>
        public static GmshShellSpacingRelaxation Create(List<GmshShellSpacingPatch> chain,
                                                        GmshShellSpacingEdge[] chainEdges, int maxRelaxationSteps,
                                                        double relaxationTolerance, double targetWeight)
        {
            int stepDoublings = 0;
            while ((1 << stepDoublings) < maxRelaxationSteps) stepDoublings++;
            if ((1 << stepDoublings) != maxRelaxationSteps || stepDoublings < 1 || stepDoublings > MaxDoublings)
                return null;
            //
            Dictionary<GmshShellSpacingEdge, int> edgeIndices = new Dictionary<GmshShellSpacingEdge, int>();
            for (int e = 0; e < chainEdges.Length; e++)
            {
                if (chainEdges[e] == null || edgeIndices.ContainsKey(chainEdges[e])) return null;
                edgeIndices.Add(chainEdges[e], e);
            }
            foreach (GmshShellSpacingPatch patch in chain)
            {
                foreach (var pair in patch.Pairs)
                {
                    if (!edgeIndices.ContainsKey(pair.First.Edge) || !edgeIndices.ContainsKey(pair.Second.Edge))
                        return null;
                }
                if (patch.Targets == null) continue;
                foreach (var target in patch.Targets)
                {
                    if (!edgeIndices.ContainsKey(target.Node.Edge)) return null;
                }
            }
            GmshShellSpacingRelaxation relaxation =
                new GmshShellSpacingRelaxation(chain, chainEdges, edgeIndices, stepDoublings, relaxationTolerance,
                                               targetWeight);
            if (!relaxation.Build(true)) return null;
            return relaxation;
        }
        /// <summary>
        /// Relaxes and evens the nodes the way GmshShellSideSpacing does with its steps, and gives the edges their
        /// fractions.
        /// </summary>
        public void RelaxAndEven(int maxEveningSteps, double eveningTolerance)
        {
            double[] previous = new double[_fractions.Length];
            for (int evening = 0; evening <= maxEveningSteps; evening++)
            {
                Relax(true);
                double evened = evening == 0 ? double.MaxValue : 0;
                for (int e = 0; e < _edges.Length; e++)
                {
                    bool unchanged = evening > 0;
                    for (int i = _edgeStarts[e]; i < _edgeStarts[e + 1]; i++)
                    {
                        if (_fractions[i] == previous[i]) continue;
                        evened = Math.Max(evened, Math.Abs(_fractions[i] - previous[i]));
                        previous[i] = _fractions[i];
                        unchanged = false;
                    }
                    _edgeUnchanged[e] = unchanged;
                }
                if (evened <= eveningTolerance || evening == maxEveningSteps) break;
                Even();
            }
            // A target a paired node cannot follow leaves the pair a little apart
            if (_hasTargetLists)
            {
                if (_targetNodes.Length > 0) Build(false);
                Relax(false);
            }
            //
            for (int e = 0; e < _edges.Length; e++)
            {
                if (!_edges[e].IsMovable) continue;
                int last = _edges[e].NumOfNodes - 1;
                for (int k = 1; k < last; k++) _edges[e].SetFraction(k, _fractions[_edgeStarts[e] + k]);
            }
        }
        /// <summary>
        /// Gathers the nodes that pairs join into sets and prepares what a relaxation does to each set. False when a set
        /// is too large.
        /// </summary>
        private bool Build(bool withTargets)
        {
            int numOfNodes = _fractions.Length;
            _weights = new double[numOfNodes];
            int[] parents = new int[numOfNodes];
            for (int i = 0; i < numOfNodes; i++) parents[i] = i;
            for (int i = 0; i < _pairFirsts.Length; i++)
            {
                int first = _pairFirsts[i];
                int second = _pairSeconds[i];
                bool firstAsks = _nodeMovable[first] && _pairFirstScales[i] != 0;
                bool secondAsks = _nodeMovable[second] && _pairSecondScales[i] != 0;
                if (firstAsks) _weights[first] += _pairFirstScales[i] * _pairFirstScales[i];
                if (secondAsks) _weights[second] += _pairSecondScales[i] * _pairSecondScales[i];
                if (firstAsks && secondAsks) parents[GetRoot(parents, first)] = GetRoot(parents, second);
            }
            if (withTargets)
            {
                for (int i = 0; i < _targetNodes.Length; i++)
                {
                    int node = _targetNodes[i];
                    if (_nodeMovable[node] && _targetScales[i] != 0)
                        _weights[node] += _targetWeight * _targetScales[i] * _targetScales[i];
                }
            }
            // A node of an asked edge that no pair holds gives way to its neighbours as a set of its own
            _edgeHasRequests = new bool[_edges.Length];
            for (int e = 0; e < _edges.Length; e++)
            {
                double sum = 0;
                int count = 0;
                for (int node = _edgeStarts[e]; node < _edgeStarts[e + 1]; node++)
                {
                    if (!(_weights[node] > 0)) continue;
                    sum += _weights[node];
                    count++;
                }
                if (count == 0) continue;
                _edgeHasRequests[e] = true;
                for (int node = _edgeStarts[e] + 1; node < _edgeStarts[e + 1] - 1; node++)
                {
                    if (_nodeMovable[node] && !(_weights[node] > 0)) _weights[node] = sum / count;
                }
            }
            //
            Dictionary<int, List<int>> rootNodes = new Dictionary<int, List<int>>();
            List<List<int>> sets = new List<List<int>>();
            _nodeSets = new int[numOfNodes];
            _nodeSetIndices = new int[numOfNodes];
            for (int node = 0; node < numOfNodes; node++)
            {
                _nodeSets[node] = -1;
                if (!(_weights[node] > 0)) continue;
                int root = GetRoot(parents, node);
                List<int> nodes;
                if (!rootNodes.TryGetValue(root, out nodes))
                {
                    nodes = new List<int>();
                    rootNodes.Add(root, nodes);
                    sets.Add(nodes);
                }
                _nodeSetIndices[node] = nodes.Count;
                nodes.Add(node);
            }
            int numOfSets = sets.Count;
            _setNodes = new int[numOfSets][];
            int maxSetNodes = 0;
            for (int s = 0; s < numOfSets; s++)
            {
                _setNodes[s] = sets[s].ToArray();
                maxSetNodes = Math.Max(maxSetNodes, _setNodes[s].Length);
            }
            if (maxSetNodes > MaxSetNodes) return false;
            for (int s = 0; s < numOfSets; s++)
            {
                foreach (int node in _setNodes[s]) _nodeSets[node] = s;
            }
            //
            _setCappedResponses = new double[numOfSets][];
            _setSettledResponses = new double[numOfSets][];
            _setFreeResponses = new double[numOfSets][];
            _setLastSteps = new double[numOfSets][];
            _setErrors = new double[numOfSets][];
            _setMoves = new double[numOfSets][];
            _setLastStepSizes = new double[numOfSets];
            _setErrorsKnown = new bool[numOfSets];
            _setLastStepSizesKnown = new bool[numOfSets];
            _cappingSet = 0;
            _setMovesKnown = new bool[numOfSets];
            _setMovesCapped = new bool[numOfSets];
            double[][] setMatrices = new double[numOfSets][];
            for (int s = 0; s < numOfSets; s++)
            {
                int n = _setNodes[s].Length;
                setMatrices[s] = new double[n * n];
                _setErrors[s] = new double[n];
                _setMoves[s] = new double[n];
            }
            for (int i = 0; i < _pairFirsts.Length; i++)
            {
                int first = _pairFirsts[i];
                int second = _pairSeconds[i];
                bool firstAsks = _nodeMovable[first] && _pairFirstScales[i] != 0;
                bool secondAsks = _nodeMovable[second] && _pairSecondScales[i] != 0;
                if (firstAsks) AddToSetMatrix(setMatrices, first, first, _pairFirstScales[i] * _pairFirstScales[i]);
                if (secondAsks) AddToSetMatrix(setMatrices, second, second, _pairSecondScales[i] * _pairSecondScales[i]);
                if (!firstAsks || !secondAsks) continue;
                AddToSetMatrix(setMatrices, first, second, -_pairFirstScales[i] * _pairSecondScales[i]);
                AddToSetMatrix(setMatrices, second, first, -_pairFirstScales[i] * _pairSecondScales[i]);
            }
            if (withTargets)
            {
                for (int i = 0; i < _targetNodes.Length; i++)
                {
                    int node = _targetNodes[i];
                    if (_nodeMovable[node] && _targetScales[i] != 0)
                        AddToSetMatrix(setMatrices, node, node, _targetWeight * _targetScales[i] * _targetScales[i]);
                }
            }
            for (int s = 0; s < numOfSets; s++) BuildSetResponses(s, setMatrices[s]);
            //
            _capped = false;
            _clusterCache.Clear();
            _heldGapsChanged = true;
            return true;
        }
        private static int GetRoot(int[] parents, int node)
        {
            while (parents[node] != node)
            {
                parents[node] = parents[parents[node]];
                node = parents[node];
            }
            return node;
        }
        private void AddToSetMatrix(double[][] setMatrices, int rowNode, int columnNode, double value)
        {
            int set = _nodeSets[rowNode];
            int n = _setNodes[set].Length;
            setMatrices[set][_nodeSetIndices[rowNode] * n + _nodeSetIndices[columnNode]] += value;
        }
        /// <summary>
        /// A step moves the nodes of a set by half their errors over their weights, which in the coordinates scaled by
        /// the roots of the weights is the matrix I - A / 2, A being the scaled matrix of the pairs. The sum of its powers
        /// is doubled with the power: S(2k) = S(k) + P(k) S(k), P(2k) = P(k) P(k). A power that no longer changes is what
        /// is left of a set that nothing holds, which every further step leaves alone: the sum without k times it is the
        /// sum of all the steps of a relaxation that settles, which does not slide such a set. An interval held at its
        /// minimum does slide it, before it bends the pairs, as the pooling of the nodes does over the steps: the set
        /// gives way to it as to FreeLineSteps steps.
        /// </summary>
        private void BuildSetResponses(int set, double[] matrix)
        {
            int[] nodes = _setNodes[set];
            int n = nodes.Length;
            double[] scales = new double[n];
            for (int i = 0; i < n; i++) scales[i] = 1 / Math.Sqrt(_weights[nodes[i]]);
            double[] power = new double[n * n];
            double[] sum = new double[n * n];
            double[] product = new double[n * n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                    power[i * n + j] = (i == j ? 1 : 0) - 0.5 * matrix[i * n + j] * scales[i] * scales[j];
                sum[i * n + i] = 1;
            }
            double steps = 1;
            for (int doubling = 1; doubling <= MaxDoublings; doubling++)
            {
                Multiply(power, sum, product, n);
                for (int i = 0; i < product.Length; i++) sum[i] += product[i];
                Multiply(power, power, product, n);
                steps *= 2;
                double change = 0;
                for (int i = 0; i < product.Length; i++) change = Math.Max(change, Math.Abs(product[i] - power[i]));
                double[] swap = power;
                power = product;
                product = swap;
                if (doubling == _stepDoublings)
                {
                    _setCappedResponses[set] = GetUnscaled(sum, scales, n, 0.5);
                    _setLastSteps[set] = GetUnscaled(power, scales, n, 0.5);
                }
                if (doubling >= _stepDoublings && change <= SettledPowerTolerance) break;
            }
            double largest = 0;
            for (int i = 0; i < power.Length; i++)
            {
                sum[i] -= steps * power[i];
                largest = Math.Max(largest, Math.Abs(power[i]));
            }
            _setSettledResponses[set] = GetUnscaled(sum, scales, n, 0.5);
            _setFreeResponses[set] = largest > SettledPowerTolerance ? GetUnscaled(power, scales, n, 0.5 * FreeLineSteps) : null;
        }
        private static double[] GetUnscaled(double[] matrix, double[] scales, int n, double factor)
        {
            double[] unscaled = new double[n * n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) unscaled[i * n + j] = factor * matrix[i * n + j] * scales[i] * scales[j];
            }
            return unscaled;
        }
        /// <summary>
        /// The product of two symmetric matrices that commute, which is symmetric: its upper triangle, mirrored.
        /// </summary>
        private static void Multiply(double[] a, double[] b, double[] product, int n)
        {
            Array.Clear(product, 0, product.Length);
            for (int i = 0; i < n; i++)
            {
                int row = i * n;
                for (int k = 0; k < n; k++)
                {
                    double value = a[row + k];
                    if (value == 0) continue;
                    int other = k * n;
                    for (int j = i; j < n; j++) product[row + j] += value * b[other + j];
                }
                for (int j = i + 1; j < n; j++) product[j * n + i] = product[row + j];
            }
        }
        /// <summary>
        /// One relaxation: the nodes go where the steps of the relaxation would take them, within the minimum intervals
        /// of their edges.
        /// </summary>
        private void Relax(bool withTargets)
        {
            AddErrors(withTargets);
            for (int s = 0; s < _setNodes.Length; s++)
            {
                int[] nodes = _setNodes[s];
                double[] errors = _setErrors[s];
                bool same = _setErrorsKnown[s];
                for (int i = 0; i < nodes.Length; i++)
                {
                    double error = _errors[nodes[i]];
                    _errors[nodes[i]] = 0;
                    if (errors[i] == error) continue;
                    errors[i] = error;
                    same = false;
                }
                if (same) continue;
                _setErrorsKnown[s] = true;
                _setLastStepSizesKnown[s] = false;
                _setMovesKnown[s] = false;
            }
            // Whether the relaxation would still be moving the nodes at its last step, and so run to its limit. The set
            // that told so the last time is asked first, and the others only when it no longer does
            double lastStepSize = 0;
            for (int i = 0; i < _setNodes.Length && !(lastStepSize > _relaxationTolerance); i++)
            {
                int s = i == 0 ? _cappingSet : i <= _cappingSet ? i - 1 : i;
                if (!_setLastStepSizesKnown[s])
                {
                    _setLastStepSizes[s] = GetLargestProduct(_setLastSteps[s], _setErrors[s], _setNodes[s].Length);
                    _setLastStepSizesKnown[s] = true;
                }
                if (!(_setLastStepSizes[s] > lastStepSize)) continue;
                lastStepSize = _setLastStepSizes[s];
                if (lastStepSize > _relaxationTolerance) _cappingSet = s;
            }
            bool capped = lastStepSize > _relaxationTolerance;
            if (capped != _capped)
            {
                _capped = capped;
                _heldGapsChanged = true;
            }
            for (int s = 0; s < _setNodes.Length; s++)
            {
                int[] nodes = _setNodes[s];
                int n = nodes.Length;
                double[] moves = _setMoves[s];
                if (!_setMovesKnown[s] || _setMovesCapped[s] != capped)
                {
                    double[] response = capped ? _setCappedResponses[s] : _setSettledResponses[s];
                    double[] errors = _setErrors[s];
                    for (int i = 0; i < n; i++)
                    {
                        int row = i * n;
                        double sum = 0;
                        for (int k = 0; k < n; k++) sum += response[row + k] * errors[k];
                        moves[i] = sum;
                    }
                    _setMovesKnown[s] = true;
                    _setMovesCapped[s] = capped;
                }
                for (int i = 0; i < n; i++) _freeMoves[nodes[i]] = moves[i];
            }
            //
            HoldGaps();
            //
            for (int e = 0; e < _edges.Length; e++)
            {
                if (!_edgeHasRequests[e]) continue;
                int start = _edgeStarts[e];
                int last = _edgeStarts[e + 1] - start - 1;
                double minimumInterval = GmshShellSpacingEdge.MinimumIntervalFactor / last;
                for (int a = 0, b; a < last; a = b)
                {
                    b = GetSegmentEnd(e, a, last);
                    int blocks = 0;
                    for (int k = a + 1; k < b; k++)
                        blocks = AddLevel(blocks, k, _fractions[start + k] + _moves[start + k], minimumInterval);
                    SetLevels(blocks, start, a, b, minimumInterval);
                }
            }
        }
        /// <summary>
        /// The next node of the edge after the given one that stays where it is: one held inside it or its last.
        /// </summary>
        private int GetSegmentEnd(int e, int first, int last)
        {
            int end = first + 1;
            while (end < last && !_edges[e].IsHeld(end)) end++;
            return end;
        }
        private static double GetLargestProduct(double[] matrix, double[] vector, int n)
        {
            double largest = 0;
            for (int i = 0; i < n; i++)
            {
                int row = i * n;
                double sum = 0;
                for (int k = 0; k < n; k++) sum += matrix[row + k] * vector[k];
                largest = Math.Max(largest, Math.Abs(sum));
            }
            return largest;
        }
        private void AddErrors(bool withTargets)
        {
            for (int i = 0; i < _pairFirsts.Length; i++)
            {
                int first = _pairFirsts[i];
                int second = _pairSeconds[i];
                double error = (_pairSecondOffsets[i] + _pairSecondScales[i] * _fractions[second]) -
                               (_pairFirstOffsets[i] + _pairFirstScales[i] * _fractions[first]);
                if (_nodeMovable[first]) _errors[first] += _pairFirstScales[i] * error;
                if (_nodeMovable[second]) _errors[second] -= _pairSecondScales[i] * error;
            }
            if (!withTargets) return;
            for (int i = 0; i < _targetNodes.Length; i++)
            {
                int node = _targetNodes[i];
                if (!_nodeMovable[node]) continue;
                double coordinate = _targetOffsets[i] + _targetScales[i] * _fractions[node];
                _errors[node] += _targetWeight * _targetScales[i] * (_targetValues[i] - coordinate);
            }
        }
        /// <summary>
        /// Sets the moves from the free ones with the intervals that would fall short held at the minimum. The intervals
        /// that fall short are held first; with none left, those held that pull apart are let go, each once only.
        /// </summary>
        private void HoldGaps()
        {
            _releasedGaps.Clear();
            for (int round = 0; ; round++)
            {
                ApplyHeldGaps();
                if (round == MaxGapRounds) break;
                //
                bool changed = false;
                for (int e = 0; e < _edges.Length; e++)
                {
                    if (!_edgeHasRequests[e]) continue;
                    int start = _edgeStarts[e];
                    int last = _edgeStarts[e + 1] - start - 1;
                    double minimumInterval = GmshShellSpacingEdge.MinimumIntervalFactor / last;
                    for (int gap = start; gap < start + last; gap++)
                    {
                        if (_gapHeld[gap]) continue;
                        double interval = (_fractions[gap + 1] + _moves[gap + 1]) - (_fractions[gap] + _moves[gap]);
                        if (!(interval - minimumInterval < -GapTolerance)) continue;
                        _gapHeld[gap] = true;
                        _heldGaps.Add(gap);
                        changed = true;
                    }
                }
                if (!changed)
                {
                    for (int i = _heldGaps.Count - 1; i >= 0; i--)
                    {
                        int gap = _heldGaps[i];
                        if (_gapForces[gap] < 0 || _releasedGaps.Contains(gap)) continue;
                        _releasedGaps.Add(gap);
                        _gapHeld[gap] = false;
                        _heldGaps.RemoveAt(i);
                        changed = true;
                    }
                }
                if (!changed) break;
                _heldGapsChanged = true;
            }
        }
        private void ApplyHeldGaps()
        {
            Array.Copy(_freeMoves, _moves, _moves.Length);
            if (_heldGaps.Count == 0) return;
            foreach (int gap in _heldGaps) _gapForces[gap] = 0;
            UpdateClusters();
            for (int c = 0; c < _clusterGaps.Length; c++)
            {
                int[] gaps = _clusterGaps[c];
                int q = gaps.Length;
                double[] forces = new double[q];
                for (int i = 0; i < q; i++)
                {
                    int gap = gaps[i];
                    int last = _edges[_nodeEdges[gap]].NumOfNodes - 1;
                    forces[i] = (_fractions[gap + 1] + _freeMoves[gap + 1]) - (_fractions[gap] + _freeMoves[gap]) -
                                GmshShellSpacingEdge.MinimumIntervalFactor / last;
                }
                Solve(_clusterFactors[c], q, forces);
                for (int i = 0; i < q; i++)
                {
                    int gap = gaps[i];
                    _gapForces[gap] = forces[i];
                    if (forces[i] == 0) continue;
                    AddResponse(gap + 1, -forces[i]);
                    AddResponse(gap, forces[i]);
                }
            }
        }
        private void AddResponse(int node, double force)
        {
            int set = _nodeSets[node];
            if (set < 0) return;
            int[] nodes = _setNodes[set];
            int n = nodes.Length;
            double[] response = _capped ? _setCappedResponses[set] : _setSettledResponses[set];
            int row = _nodeSetIndices[node] * n;
            for (int i = 0; i < n; i++) _moves[nodes[i]] += force * response[row + i];
            if (_capped || _setFreeResponses[set] == null) return;
            response = _setFreeResponses[set];
            for (int i = 0; i < n; i++) _moves[nodes[i]] += force * response[row + i];
        }
        private double GetResponse(int node, int other)
        {
            int set = _nodeSets[node];
            if (set < 0 || set != _nodeSets[other]) return 0;
            int index = _nodeSetIndices[node] * _setNodes[set].Length + _nodeSetIndices[other];
            if (_capped) return _setCappedResponses[set][index];
            double response = _setSettledResponses[set][index];
            if (_setFreeResponses[set] != null) response += _setFreeResponses[set][index];
            return response;
        }
        /// <summary>
        /// The held intervals that act on each other through the sets of their nodes, cluster by cluster, each with the
        /// factored matrix of what one held interval does to the others.
        /// </summary>
        private void UpdateClusters()
        {
            if (!_heldGapsChanged) return;
            _heldGapsChanged = false;
            _heldGaps.Sort();
            int[] parents = new int[_setNodes.Length];
            for (int i = 0; i < parents.Length; i++) parents[i] = i;
            foreach (int gap in _heldGaps)
            {
                int first = _nodeSets[gap];
                int second = _nodeSets[gap + 1];
                if (first >= 0 && second >= 0) parents[GetRoot(parents, first)] = GetRoot(parents, second);
            }
            Dictionary<int, List<int>> rootGaps = new Dictionary<int, List<int>>();
            List<List<int>> clusters = new List<List<int>>();
            foreach (int gap in _heldGaps)
            {
                int root = GetRoot(parents, _nodeSets[gap] >= 0 ? _nodeSets[gap] : _nodeSets[gap + 1]);
                List<int> gaps;
                if (!rootGaps.TryGetValue(root, out gaps))
                {
                    gaps = new List<int>();
                    rootGaps.Add(root, gaps);
                    clusters.Add(gaps);
                }
                gaps.Add(gap);
            }
            if (_clusterCache.Count > 20000) _clusterCache.Clear();
            _clusterGaps = new int[clusters.Count][];
            _clusterFactors = new double[clusters.Count][];
            for (int c = 0; c < clusters.Count; c++)
            {
                // A cluster is solved for no more intervals than this; the minimum intervals of the others are kept by
                // the pooling of the nodes alone
                if (clusters[c].Count > MaxClusterGaps) clusters[c].RemoveRange(MaxClusterGaps, clusters[c].Count - MaxClusterGaps);
                int[] gaps = clusters[c].ToArray();
                _clusterGaps[c] = gaps;
                string key = (_capped ? "c" : "s") + string.Join(",", gaps);
                double[] factor;
                if (!_clusterCache.TryGetValue(key, out factor))
                {
                    int q = gaps.Length;
                    factor = new double[q * q];
                    for (int i = 0; i < q; i++)
                    {
                        for (int j = 0; j <= i; j++)
                        {
                            double value = GetResponse(gaps[i] + 1, gaps[j] + 1) - GetResponse(gaps[i] + 1, gaps[j]) -
                                           GetResponse(gaps[i], gaps[j] + 1) + GetResponse(gaps[i], gaps[j]);
                            factor[i * q + j] = value;
                            factor[j * q + i] = value;
                        }
                    }
                    Factorize(factor, q);
                    _clusterCache.Add(key, factor);
                }
                _clusterFactors[c] = factor;
            }
        }
        /// <summary>
        /// The Cholesky factor in the lower triangle. A held interval the others already decide has no pivot and is
        /// marked with NaN, and gets no force.
        /// </summary>
        private static void Factorize(double[] matrix, int n)
        {
            for (int j = 0; j < n; j++)
            {
                double original = matrix[j * n + j];
                double sum = original;
                for (int k = 0; k < j; k++)
                {
                    if (!double.IsNaN(matrix[k * n + k])) sum -= matrix[j * n + k] * matrix[j * n + k];
                }
                if (!(sum > PivotTolerance * original))
                {
                    matrix[j * n + j] = double.NaN;
                    for (int i = j + 1; i < n; i++) matrix[i * n + j] = 0;
                    continue;
                }
                double diagonal = Math.Sqrt(sum);
                matrix[j * n + j] = diagonal;
                for (int i = j + 1; i < n; i++)
                {
                    sum = matrix[i * n + j];
                    for (int k = 0; k < j; k++)
                    {
                        if (!double.IsNaN(matrix[k * n + k])) sum -= matrix[i * n + k] * matrix[j * n + k];
                    }
                    matrix[i * n + j] = sum / diagonal;
                }
            }
        }
        private static void Solve(double[] factor, int n, double[] values)
        {
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(factor[i * n + i]))
                {
                    values[i] = 0;
                    continue;
                }
                double sum = values[i];
                for (int k = 0; k < i; k++) sum -= factor[i * n + k] * values[k];
                values[i] = sum / factor[i * n + i];
            }
            for (int i = n - 1; i >= 0; i--)
            {
                if (double.IsNaN(factor[i * n + i]))
                {
                    values[i] = 0;
                    continue;
                }
                double sum = values[i];
                for (int k = i + 1; k < n; k++) sum -= factor[k * n + i] * values[k];
                values[i] = sum / factor[i * n + i];
            }
        }
        /// <summary>
        /// The evening step of GmshShellSpacingEdge on every movable edge.
        /// </summary>
        private void Even()
        {
            for (int e = 0; e < _edges.Length; e++)
            {
                if (!_edges[e].IsMovable) continue;
                int start = _edgeStarts[e];
                int last = _edgeStarts[e + 1] - start - 1;
                if (_edgeEvened[e] && _edgeUnchanged[e])
                {
                    Array.Copy(_evenedFractions, start, _fractions, start, last + 1);
                    continue;
                }
                double minimumInterval = GmshShellSpacingEdge.MinimumIntervalFactor / last;
                // The interval of a node is looked for from that of the node before it while the fractions grow
                int interval = 0;
                for (int k = 0; k <= last; k++)
                {
                    double fraction = _fractions[start + k];
                    if (interval > 0 && !(fraction > _meshedFractions[start + interval])) interval = 0;
                    while (interval < last - 1 && fraction > _meshedFractions[start + interval + 1]) interval++;
                    double intervalStart = _meshedFractions[start + interval];
                    _indices[k] = interval + (fraction - intervalStart) /
                                             (_meshedFractions[start + interval + 1] - intervalStart);
                }
                interval = 0;
                for (int a = 0, b; a < last; a = b)
                {
                    b = GetSegmentEnd(e, a, last);
                    int blocks = 0;
                    for (int k = a + 1; k < b; k++)
                    {
                        double index = 0.5 * _indices[k] + 0.25 * (_indices[k - 1] + _indices[k + 1]);
                        while (interval < last - 1 && index > interval + 1) interval++;
                        double intervalStart = _meshedFractions[start + interval];
                        blocks = AddLevel(blocks, k, intervalStart + (index - interval) *
                                                     (_meshedFractions[start + interval + 1] - intervalStart),
                                          minimumInterval);
                    }
                    SetLevels(blocks, start, a, b, minimumInterval);
                }
                Array.Copy(_fractions, start, _evenedFractions, start, last + 1);
                _edgeEvened[e] = true;
            }
        }
        private int AddLevel(int blocks, int k, double fraction, double minimumInterval)
        {
            _levels[blocks] = fraction - k * minimumInterval;
            _blockSizes[blocks] = 1;
            blocks++;
            while (blocks > 1 && _levels[blocks - 2] > _levels[blocks - 1])
            {
                blocks--;
                int size = _blockSizes[blocks - 1] + _blockSizes[blocks];
                _levels[blocks - 1] = (_levels[blocks - 1] * _blockSizes[blocks - 1] +
                                       _levels[blocks] * _blockSizes[blocks]) / size;
                _blockSizes[blocks - 1] = size;
            }
            return blocks;
        }
        private void SetLevels(int blocks, int start, int first, int end, double minimumInterval)
        {
            double lower = _fractions[start + first] - first * minimumInterval;
            double upper = _fractions[start + end] - end * minimumInterval;
            int node = first + 1;
            for (int b = 0; b < blocks; b++)
            {
                double level = Math.Max(lower, Math.Min(upper, _levels[b]));
                for (int n = 0; n < _blockSizes[b]; n++, node++) _fractions[start + node] = level + node * minimumInterval;
            }
        }
    }
}
