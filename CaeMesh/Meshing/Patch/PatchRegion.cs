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
    /// A region of a PatchGraph: its outer cycle of pieces running counterclockwise and the cycles of the holes inside
    /// it, which run clockwise, each with the region on the left of its pieces.
    /// </summary>
    public class PatchRegion
    {
        // Variables
        private readonly PatchPiece[] _outer;
        private readonly List<PatchPiece[]> _holes;
        private readonly double _area;
        private readonly string _key;


        // Properties
        public PatchPiece[] Outer { get { return _outer; } }
        public List<PatchPiece[]> Holes { get { return _holes; } }
        public IEnumerable<PatchPiece[]> Cycles
        {
            get
            {
                yield return _outer;
                foreach (var hole in _holes) yield return hole;
            }
        }
        public IEnumerable<PatchPiece> Pieces { get { return Cycles.SelectMany(cycle => cycle); } }
        /// <summary>
        /// The area inside the outer cycle less the areas of the holes.
        /// </summary>
        public double Area { get { return _area; } }
        /// <summary>
        /// Whether a cut runs along the outer cycle both ways: a region joined by one cut only to a hole is no patch.
        /// </summary>
        public bool HasSlit
        {
            get
            {
                HashSet<int> cuts = new HashSet<int>();
                foreach (var piece in Pieces)
                {
                    if (piece.IsCut && !cuts.Add(piece.Id)) return true;
                }
                return false;
            }
        }
        /// <summary>
        /// The graph edges of the region in order, which tell regions of graphs with the same cuts apart.
        /// </summary>
        public string Key { get { return _key; } }


        // Constructors
        public PatchRegion(PatchPiece[] outer, List<PatchPiece[]> holes)
        {
            _outer = outer;
            _holes = holes;
            _area = GetSignedArea(outer) + holes.Sum(hole => GetSignedArea(hole));
            _key = string.Join(",", Pieces.Select(piece => piece.Start[0].ToString("G9") + ":" +
                                                           piece.Start[1].ToString("G9") + ":" +
                                                           piece.End[0].ToString("G9") + ":" + piece.End[1].ToString("G9"))
                                          .OrderBy(text => text, StringComparer.Ordinal));
        }


        // Methods
        public static double GetSignedArea(PatchPiece[] cycle)
        {
            double area = 0;
            foreach (var piece in cycle)
            {
                double[][] points = piece.Points;
                for (int i = 1; i < points.Length; i++)
                    area += points[i - 1][0] * points[i][1] - points[i - 1][1] * points[i][0];
            }
            return area / 2;
        }
        public static bool Contains(PatchPiece[] cycle, double[] point)
        {
            bool inside = false;
            foreach (var piece in cycle)
            {
                double[][] points = piece.Points;
                for (int i = 1; i < points.Length; i++)
                {
                    double[] a = points[i - 1];
                    double[] b = points[i];
                    if ((a[1] > point[1]) != (b[1] > point[1]) &&
                        point[0] < a[0] + (point[1] - a[1]) * (b[0] - a[0]) / (b[1] - a[1])) inside = !inside;
                }
            }
            return inside;
        }
    }
}
