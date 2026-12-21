// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;

namespace CaeMesh
{
    /// <summary>
    /// Locates successive hole nodes in the mapped outer grid. Each leaf bounds one cell including the margin
    /// allowed for extrapolation. The leaves follow the grid's cell order and each parent bounds its two children.
    /// </summary>
    internal class SubmapCellLocator
    {
        // Variables                                                                                                                
        private const int MaxCellIterations = 8;
        private readonly SubmapGrid _grid;
        private readonly double[][] _points;
        private readonly (double MinX, double MaxX, double MinY, double MaxY)[] _bounds;
        private int _previousCell;


        // Constructor                                                                                                              
        public SubmapCellLocator(SubmapGrid grid, double[][] points)
        {
            _grid = grid;
            _points = points;
            _previousCell = -1;
            int cells = grid.Quads.Length;
            _bounds = new (double, double, double, double)[2 * cells];
            for (int i = 0; i < cells; i++)
            {
                int[] quad = grid.Quads[i];
                double[] a = points[quad[0]];
                double[] b = points[quad[1]];
                double[] c = points[quad[2]];
                double[] d = points[quad[3]];
                double minX = Math.Min(Math.Min(a[0], b[0]), Math.Min(c[0], d[0]));
                double maxX = Math.Max(Math.Max(a[0], b[0]), Math.Max(c[0], d[0]));
                double minY = Math.Min(Math.Min(a[1], b[1]), Math.Min(c[1], d[1]));
                double maxY = Math.Max(Math.Max(a[1], b[1]), Math.Max(c[1], d[1]));
                double margin = Math.Max(maxX - minX, maxY - minY);
                _bounds[cells + i] = (minX - margin, maxX + margin, minY - margin, maxY + margin);
            }
            for (int i = cells - 1; i > 0; i--)
            {
                var left = _bounds[2 * i];
                var right = _bounds[2 * i + 1];
                _bounds[i] = (Math.Min(left.MinX, right.MinX), Math.Max(left.MaxX, right.MaxX),
                              Math.Min(left.MinY, right.MinY), Math.Max(left.MaxY, right.MaxY));
            }
        }


        // Methods                                                                                                                  
        public double[][] GetPositions(double[][] nodes)
        {
            _previousCell = -1;
            double[][] positions = new double[nodes.Length][];
            for (int p = 0; p < nodes.Length; p++)
            {
                positions[p] = GetPosition(nodes[p]);
                if (positions[p] == null) return null;
            }
            return positions;
        }
        public double[] GetPosition(double[] point)
        {
            int cells = _grid.Quads.Length;
            if (cells == 0) return null;
            double least = double.PositiveInfinity;
            double bestS = 0;
            double bestT = 0;
            int bestCell = -1;
            // Start at the previous leaf and visit the sibling subtrees on its path back to the root.
            int node = _previousCell < 0 ? 1 : cells + _previousCell;
            Visit(node);
            while (node > 1)
            {
                Visit(node ^ 1);
                node /= 2;
            }
            _previousCell = bestCell;
            if (bestCell < 0) return null;
            int[] origin = _grid.LogicalCoordinates[0];
            int[] corner = _grid.LogicalCoordinates[_grid.Quads[bestCell][0]];
            return new double[] { corner[0] - origin[0] + bestS, corner[1] - origin[1] + bestT };
            //
            void Visit(int index)
            {
                var bounds = _bounds[index];
                if (point[0] < bounds.MinX || point[0] > bounds.MaxX || point[1] < bounds.MinY || point[1] > bounds.MaxY) return;
                if (index < cells)
                {
                    Visit(2 * index);
                    Visit(2 * index + 1);
                    return;
                }
                int cell = index - cells;
                InvertCell(cell, point, out double s, out double t);
                double distance = Math.Max(Math.Abs(s - 0.5), Math.Abs(t - 0.5));
                // Preserve the exhaustive scan's first cell on an exact tie, regardless of the starting leaf.
                if (distance < least || (distance == least && cell < bestCell))
                {
                    least = distance;
                    bestCell = cell;
                    bestS = s;
                    bestT = t;
                }
            }
        }
        private void InvertCell(int cell, double[] point, out double s, out double t)
        {
            int[] quad = _grid.Quads[cell];
            double[] a = _points[quad[0]];
            double[] b = _points[quad[1]];
            double[] c = _points[quad[2]];
            double[] d = _points[quad[3]];
            s = 0.5;
            t = 0.5;
            for (int iteration = 0; iteration < MaxCellIterations; iteration++)
            {
                double fx = (1 - s) * (1 - t) * a[0] + s * (1 - t) * b[0] + s * t * c[0] + (1 - s) * t * d[0] -
                            point[0];
                double fy = (1 - s) * (1 - t) * a[1] + s * (1 - t) * b[1] + s * t * c[1] + (1 - s) * t * d[1] -
                            point[1];
                double xs = (1 - t) * (b[0] - a[0]) + t * (c[0] - d[0]);
                double ys = (1 - t) * (b[1] - a[1]) + t * (c[1] - d[1]);
                double xt = (1 - s) * (d[0] - a[0]) + s * (c[0] - b[0]);
                double yt = (1 - s) * (d[1] - a[1]) + s * (c[1] - b[1]);
                double determinant = xs * yt - xt * ys;
                s -= (fx * yt - fy * xt) / determinant;
                t -= (fy * xs - fx * ys) / determinant;
            }
        }
    }
}
