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
    /// An interior band absorbs two excess intervals at each transition. Regular rows along both CAD rims keep
    /// every original boundary node and give it two incident quads.
    /// </summary>
    internal static class GmshRingTransition
    {
        // Methods                                                                                                                  
        internal static bool TryGetCentres(RingFace face, int outerCount, int innerCount, out Vec3D outerCentre,
                                           out Vec3D innerCentre)
        {
            outerCentre = innerCentre = null;
            if (!CanTransition(outerCount, innerCount) ||
                face.OuterEdgeIds.Length != 1 || face.InnerEdgeIds.Length != 1 || !GmshQuadSurface.IsPlane(face.FaceId))
                return false;
            int outer = face.OuterEdgeIds[0];
            int inner = face.InnerEdgeIds[0];
            if (Gmsh.Model.GetType(1, outer) != "Circle" || Gmsh.Model.GetType(1, inner) != "Circle") return false;
            outerCentre = GetCircleCentre(outer, out double outerRadius);
            innerCentre = GetCircleCentre(inner, out double innerRadius);
            return (outerCentre - innerCentre).Len + innerRadius < outerRadius;
        }
        internal static bool CanTransition(int a, int b)
        {
            int difference = Math.Abs(a - b);
            int smaller = Math.Min(a, b);
            return difference > 0 && difference % 2 == 0 && smaller >= 6 && difference <= smaller / 2;
        }
        private static Vec3D GetCircleCentre(int edge, out double radius)
        {
            // A closed circle's seam and its half-period point are opposite ends of a diameter.
            Gmsh.Model.GetParametrizationBounds(1, edge, out double[] min, out double[] max);
            Gmsh.Model.GetValue(1, edge, new double[] { min[0], (min[0] + max[0]) / 2 }, out double[] xyz);
            Vec3D a = new Vec3D(xyz[0], xyz[1], xyz[2]);
            Vec3D b = new Vec3D(xyz[3], xyz[4], xyz[5]);
            radius = 0.5 * (b - a).Len;
            return a + 0.5 * (b - a);
        }
        internal static bool Mesh(int faceId, Vec3D outerCentre, Vec3D innerCentre, List<IntPtr> outerTags, List<IntPtr> innerTags,
                                  List<double[]> outerXyz, List<double[]> innerXyz, double[][] outerUv, double[][] innerUv,
                                  bool quads, out string reason)
        {
            bool fineOutside = outerTags.Count > innerTags.Count;
            List<double[]> fine = fineOutside ? outerXyz : innerXyz;
            List<double[]> coarse = fineOutside ? innerXyz : outerXyz;
            int n = fine.Count;
            int m = coarse.Count;
            int[] first = GetGroupStarts(n, m);
            Vec3D fineCentre = fineOutside ? outerCentre : innerCentre;
            Vec3D coarseCentre = fineOutside ? innerCentre : outerCentre;
            Vec3D offsetVector = coarseCentre - fineCentre;
            double[][] aligned = coarse.Select(point => (new Vec3D(point) - offsetVector).Coor).ToArray();
            // Locate the fine node facing the first coarse node, then align the group centres across both seams.
            int nearest = 0;
            for (int i = 1; i < n; i++)
                if (Vec3D.GetDirVec(fine[i], aligned[0]).Len2 < Vec3D.GetDirVec(fine[nearest], aligned[0]).Len2) nearest = i;
            int shift = nearest;
            double best = double.PositiveInfinity;
            for (int offset = -2; offset <= 2; offset++)
            {
                int trial = (nearest + offset + n) % n;
                double score = 0;
                for (int j = 0; j < m; j++)
                    score += Vec3D.GetDirVec(fine[(trial + (first[j] + first[j + 1] - 1) / 2) % n], aligned[j]).Len2;
                if (score < best) { best = score; shift = trial; }
            }
            //
            double fineRadius = (new Vec3D(fine[0]) - fineCentre).Len;
            double coarseRadius = (new Vec3D(coarse[0]) - coarseCentre).Len;
            double width = coarseRadius - fineRadius;
            double pitch = Math.PI * (fineRadius / n + coarseRadius / m);
            // Reserve about three circumferential pitches across the transition. A wider annulus adds regular
            // circular rows on either side. Inside the band the 0.45 and 0.82 rows straddle the closing quads;
            // moving the centre of each triple back to 0.12 opens its otherwise nearly straight corner.
            int extraRows = Math.Max(0, (int)Math.Round((Math.Abs(width) / pitch - 3) / 2));
            double band = 3.0 / (3 + 2 * extraRows);
            double start = (1 - band) / 2;
            List<double[]> interior = new List<double[]>();
            List<int[]> cells = new List<int[]>();
            int[] fineRow = new int[n];
            int[] coarseRow = new int[m];
            bool[] middle = GetTripleCentres(first);
            for (int i = 0; i < n; i++) fineRow[i] = (fineOutside ? 0 : m) + (i + shift) % n;
            for (int j = 0; j < m; j++) coarseRow[j] = (fineOutside ? n : 0) + j;
            for (int layer = 1; layer <= extraRows + 1; layer++)
            {
                bool transition = layer > extraRows;
                int[] nextFine = new int[n];
                int[] nextCoarse = new int[m];
                for (int i = 0; i < n; i++)
                {
                    // Bow the middle of each triple toward the fine rim to give the closing quad four convex corners.
                    double t = transition ? start + band * (middle[i] ? 0.12 : 0.45) : (double)layer / (2 * extraRows + 3);
                    nextFine[i] = n + m + interior.Count;
                    Vec3D radial = new Vec3D(fine[(i + shift) % n]) - fineCentre;
                    interior.Add((fineCentre + t * offsetVector + (1 + t * width / fineRadius) * radial).Coor);
                }
                for (int j = 0; j < m; j++)
                {
                    double t = transition ? band * 0.18 + start : (double)layer / (2 * extraRows + 3);
                    nextCoarse[j] = n + m + interior.Count;
                    Vec3D radial = new Vec3D(coarse[j]) - coarseCentre;
                    interior.Add((coarseCentre - t * offsetVector + (1 - t * width / coarseRadius) * radial).Coor);
                }
                JoinRows(fineRow, nextFine, cells);
                JoinRows(nextCoarse, coarseRow, cells);
                fineRow = nextFine;
                coarseRow = nextCoarse;
            }
            cells.AddRange(JoinTransition(fineRow, coarseRow, first));
            if (!fineOutside)
                foreach (var cell in cells) Array.Reverse(cell);
            int[][] elements = cells.ToArray();
            double[][] uv = GmshThreeBlockMesher.GetParametricCoordinates(faceId, interior);
            double quality = GmshQuadSurface.Judge(faceId, outerXyz.Concat(innerXyz).Concat(interior).ToArray(),
                                                   outerUv.Concat(innerUv).Concat(uv).ToArray(), elements, null, out int folds);
            if (folds != 0 || !(quality >= SubmapFaceDetector.MinScaledJacobian))
            {
                reason = "its ring transition has " + folds + " folded quads and a minimum scaled Jacobian of " +
                         Math.Round(quality, 3);
                return false;
            }
            GmshThreeBlockMesher.ReplaceSurfaceMesh(faceId, outerTags.Concat(innerTags).ToArray(), outerUv, elements,
                                                    uv, interior.ToArray(), quads);
            reason = null;
            return true;
        }
        internal static int[] GetGroupStarts(int n, int m)
        {
            int events = (n - m) / 2;
            int[] first = new int[m + 1];
            for (int j = 0; j <= m; j++)
                first[j] = j + 2 * (int)Math.Floor((double)j * events / m + 0.5);
            return first;
        }
        internal static bool[] GetTripleCentres(int[] starts)
        {
            bool[] middle = new bool[starts[starts.Length - 1]];
            for (int j = 0; j < starts.Length - 1; j++)
                if (starts[j + 1] - starts[j] == 3) middle[starts[j] + 1] = true;
            return middle;
        }
        internal static IEnumerable<T[]> JoinTransition<T>(T[] fineRow, T[] coarseRow, int[] first)
        {
            for (int j = 0; j < coarseRow.Length; j++)
            {
                int k = first[j];
                int last = first[j + 1] - 1;
                if (last != k) yield return new T[] { fineRow[k], fineRow[k + 1], fineRow[last], coarseRow[j] };
                yield return new T[] { fineRow[last], fineRow[(last + 1) % fineRow.Length],
                                       coarseRow[(j + 1) % coarseRow.Length], coarseRow[j] };
            }
        }
        private static void JoinRows(int[] a, int[] b, List<int[]> cells)
        {
            for (int i = 0; i < a.Length; i++)
            {
                int next = (i + 1) % a.Length;
                cells.Add(new int[] { a[i], a[next], b[next], b[i] });
            }
        }
    }
}
