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

namespace CaeMesh.Sweep
{
    /// <summary>
    /// The affine transform of every source node onto a layer, fitted to the boundary nodes around it.
    ///
    /// One affine transform for the whole layer matches a layer that is moved, turned, scaled or sheared as a
    /// whole, and leaves the rest to the harmonic correction, which cannot carry a displacement that bends along
    /// the boundary: a layer through the thickness of a bent plate shrinks the bend about its axis and moves the
    /// flat part over, and the correction drew the nodes in the middle of the bend towards its far end. Every node
    /// therefore takes the transform fitted, by weighted least squares, to the NumOfNeighbours boundary nodes
    /// nearest to it in the source, weighted by the inverse fourth power of their distance, softened by a fraction
    /// of an element, and tapered to nothing at the distance of the next nearest one, so that the transform does
    /// not jump between two nodes whose nearest boundary nodes differ. A layer that is the affine image of the source around a node is matched there exactly, the
    /// bend shrunk about its axis included, and a layer that is the affine image of the source as a whole gets
    /// that transform everywhere, as before. The directions the neighbours do not span - the normal of a plane
    /// source - take the transform of the whole layer. A boundary far from any affine image of the source can fold
    /// the transforms of its nodes, so SweepMethods keeps a block laid this way only where it is better.
    /// </summary>
    internal class SweepLocalFits
    {
        // Variables                                                                                                    
        private const int NumOfNeighbours = 16;
        private const double SofteningEdgeFraction = 0.25;
        private const double Regularization = 1E-6;
        private readonly int[][] _neighbours;
        private readonly double[][] _weights;
        private readonly double[][] _sourceCenters;
        private readonly double[][] _inverses;
        private readonly double[] _lambdas;


        // Constructors                                                                                                 
        private SweepLocalFits(int[][] neighbours, double[][] weights, double[][] sourceCenters, double[][] inverses,
                               double[] lambdas)
        {
            _neighbours = neighbours;
            _weights = weights;
            _sourceCenters = sourceCenters;
            _inverses = inverses;
            _lambdas = lambdas;
        }


        // Methods                                                                                                      
        public static SweepLocalFits Create(SweepMeshData data)
        {
            int n = data.NumNodes;
            double[] coords = data.Coords;
            bool[] isBoundary = data.IsBoundaryNode;
            List<int> boundaryList = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (isBoundary[i]) boundaryList.Add(i);
            }
            int[] boundary = boundaryList.ToArray();
            double softening = SofteningEdgeFraction * data.GetAverageSourceEdgeLength();
            double softening2 = softening * softening;
            int numOfNeighbours = Math.Min(NumOfNeighbours, boundary.Length);
            //
            int[][] neighbours = new int[n][];
            double[][] weights = new double[n][];
            double[][] sourceCenters = new double[n][];
            double[][] inverses = new double[n][];
            double[] lambdas = new double[n];
            int[] axes;
            int[] tree = BuildTree(coords, boundary, out axes);
            bool tapered = boundary.Length > numOfNeighbours;
            int[] found = new int[tapered ? numOfNeighbours + 1 : numOfNeighbours];
            double[] foundDistances = new double[found.Length];
            double[,] c = new double[3, 3];
            double[,] inverse = new double[3, 3];
            for (int i = 0; i < n; i++)
            {
                int numFound = 0;
                FindNearest(coords, tree, axes, 0, tree.Length, 3 * i, found, foundDistances, ref numFound);
                int[] nodeNeighbours = new int[numOfNeighbours];
                double[] nodeWeights = new double[numOfNeighbours];
                double sum = 0;
                double[] center = new double[3];
                double reach = tapered ? foundDistances[numOfNeighbours] : 0;
                for (int k = 0; k < numOfNeighbours; k++)
                {
                    nodeNeighbours[k] = found[k];
                    double w = 1 / Math.Pow(foundDistances[k] + softening2, 2);
                    if (reach > 0) w *= Math.Pow(1 - foundDistances[k] / reach, 2);
                    nodeWeights[k] = w;
                    sum += w;
                    int t = 3 * found[k];
                    center[0] += w * coords[t];
                    center[1] += w * coords[t + 1];
                    center[2] += w * coords[t + 2];
                }
                if (!(sum > 0))
                {
                    sum = numOfNeighbours;
                    for (int k = 0; k < numOfNeighbours; k++)
                    {
                        int t = 3 * found[k];
                        nodeWeights[k] = 1;
                        for (int d = 0; d < 3; d++) center[d] += coords[t + d];
                    }
                }
                for (int k = 0; k < numOfNeighbours; k++) nodeWeights[k] /= sum;
                for (int d = 0; d < 3; d++) center[d] /= sum;
                //
                Array.Clear(c, 0, 9);
                for (int k = 0; k < numOfNeighbours; k++)
                {
                    int t = 3 * nodeNeighbours[k];
                    double w = nodeWeights[k];
                    for (int r = 0; r < 3; r++)
                    {
                        for (int q = 0; q < 3; q++)
                            c[r, q] += w * (coords[t + r] - center[r]) * (coords[t + q] - center[q]);
                    }
                }
                double lambda = Regularization * (c[0, 0] + c[1, 1] + c[2, 2]);
                if (lambda <= 0) lambda = 1E-30;
                for (int d = 0; d < 3; d++) c[d, d] += lambda;
                double[] flat = new double[9];
                if (SweepLayerMorph.Invert3x3(c, inverse))
                {
                    for (int r = 0; r < 3; r++)
                    {
                        for (int q = 0; q < 3; q++) flat[3 * r + q] = inverse[r, q];
                    }
                }
                else flat = null;
                //
                neighbours[i] = nodeNeighbours;
                weights[i] = nodeWeights;
                sourceCenters[i] = center;
                inverses[i] = flat;
                lambdas[i] = lambda;
            }
            //
            return new SweepLocalFits(neighbours, weights, sourceCenters, inverses, lambdas);
        }
        /// <summary>
        /// The boundary nodes ordered as a k-d tree: the node in the middle of every range splits it along the axis
        /// the range extends furthest in, held in axes at the place of the node, the nodes before it lying below it
        /// on that axis and the ones after above.
        /// </summary>
        private static int[] BuildTree(double[] coords, int[] nodes, out int[] axes)
        {
            int[] tree = (int[])nodes.Clone();
            axes = new int[tree.Length];
            Stack<Tuple<int, int>> ranges = new Stack<Tuple<int, int>>();
            ranges.Push(new Tuple<int, int>(0, tree.Length));
            while (ranges.Count > 0)
            {
                Tuple<int, int> range = ranges.Pop();
                int start = range.Item1;
                int end = range.Item2;
                if (end - start < 2) continue;
                int axis = GetSplitAxis(coords, tree, start, end);
                int middle = (start + end) / 2;
                axes[middle] = axis;
                double[] keys = new double[end - start];
                int[] items = new int[end - start];
                for (int k = start; k < end; k++)
                {
                    keys[k - start] = coords[3 * tree[k] + axis];
                    items[k - start] = tree[k];
                }
                Array.Sort(keys, items);
                Array.Copy(items, 0, tree, start, items.Length);
                ranges.Push(new Tuple<int, int>(start, middle));
                ranges.Push(new Tuple<int, int>(middle + 1, end));
            }
            return tree;
        }
        private static int GetSplitAxis(double[] coords, int[] tree, int start, int end)
        {
            double[] min = { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] max = { double.MinValue, double.MinValue, double.MinValue };
            for (int k = start; k < end; k++)
            {
                for (int d = 0; d < 3; d++)
                {
                    double value = coords[3 * tree[k] + d];
                    if (value < min[d]) min[d] = value;
                    if (value > max[d]) max[d] = value;
                }
            }
            int axis = 0;
            for (int d = 1; d < 3; d++)
            {
                if (max[d] - min[d] > max[axis] - min[axis]) axis = d;
            }
            return axis;
        }
        /// <summary>
        /// Gathers into found the nodes of the tree range nearest to the point at offset s of coords, sorted by their
        /// squared distances, which foundDistances holds.
        /// </summary>
        private static void FindNearest(double[] coords, int[] tree, int[] axes, int start, int end, int s, int[] found,
                                        double[] foundDistances, ref int numFound)
        {
            if (end <= start) return;
            int middle = (start + end) / 2;
            int node = tree[middle];
            int t = 3 * node;
            double dx = coords[t] - coords[s];
            double dy = coords[t + 1] - coords[s + 1];
            double dz = coords[t + 2] - coords[s + 2];
            double distance = dx * dx + dy * dy + dz * dz;
            if (numFound < found.Length || distance < foundDistances[numFound - 1])
            {
                int k = numFound < found.Length ? numFound++ : numFound - 1;
                while (k > 0 && foundDistances[k - 1] > distance)
                {
                    found[k] = found[k - 1];
                    foundDistances[k] = foundDistances[k - 1];
                    k--;
                }
                found[k] = node;
                foundDistances[k] = distance;
            }
            if (end - start == 1) return;
            int axis = axes[middle];
            double offset = coords[s + axis] - coords[t + axis];
            int nearStart = offset < 0 ? start : middle + 1;
            int nearEnd = offset < 0 ? middle : end;
            int farStart = offset < 0 ? middle + 1 : start;
            int farEnd = offset < 0 ? end : middle;
            FindNearest(coords, tree, axes, nearStart, nearEnd, s, found, foundDistances, ref numFound);
            if (numFound < found.Length || offset * offset < foundDistances[numFound - 1])
                FindNearest(coords, tree, axes, farStart, farEnd, s, found, foundDistances, ref numFound);
        }
        /// <summary>
        /// The position of every source node on the layer under the transform fitted around it, given the transform of
        /// the whole layer for the directions its neighbours leave open.
        /// </summary>
        public void Predict(SweepMeshData data, int layer, double[,] globalTransform, double[] prediction)
        {
            int n = data.NumNodes;
            double[] coords = data.Coords;
            double[] layerCenter = new double[3];
            double[,] d = new double[3, 3];
            double[,] a = new double[3, 3];
            for (int i = 0; i < n; i++)
            {
                int[] nodeNeighbours = _neighbours[i];
                double[] nodeWeights = _weights[i];
                double[] center = _sourceCenters[i];
                double[] inverse = _inverses[i];
                layerCenter[0] = layerCenter[1] = layerCenter[2] = 0;
                for (int k = 0; k < nodeNeighbours.Length; k++)
                {
                    int t = 3 * data.Index(layer, nodeNeighbours[k]);
                    double w = nodeWeights[k];
                    layerCenter[0] += w * coords[t];
                    layerCenter[1] += w * coords[t + 1];
                    layerCenter[2] += w * coords[t + 2];
                }
                if (inverse == null)
                {
                    for (int r = 0; r < 3; r++)
                    {
                        for (int q = 0; q < 3; q++) a[r, q] = globalTransform[r, q];
                    }
                }
                else
                {
                    double lambda = _lambdas[i];
                    for (int r = 0; r < 3; r++)
                    {
                        for (int q = 0; q < 3; q++) d[r, q] = lambda * globalTransform[r, q];
                    }
                    for (int k = 0; k < nodeNeighbours.Length; k++)
                    {
                        int u = 3 * nodeNeighbours[k];
                        int t = 3 * data.Index(layer, nodeNeighbours[k]);
                        double w = nodeWeights[k];
                        for (int r = 0; r < 3; r++)
                        {
                            double v = w * (coords[t + r] - layerCenter[r]);
                            for (int q = 0; q < 3; q++) d[r, q] += v * (coords[u + q] - center[q]);
                        }
                    }
                    for (int r = 0; r < 3; r++)
                    {
                        for (int q = 0; q < 3; q++)
                            a[r, q] = d[r, 0] * inverse[q] + d[r, 1] * inverse[3 + q] + d[r, 2] * inverse[6 + q];
                    }
                }
                int s = 3 * i;
                double dx = coords[s] - center[0];
                double dy = coords[s + 1] - center[1];
                double dz = coords[s + 2] - center[2];
                for (int r = 0; r < 3; r++)
                    prediction[s + r] = a[r, 0] * dx + a[r, 1] * dy + a[r, 2] * dz + layerCenter[r];
            }
        }
    }
}
