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
    /// A square cutout turned away from a rectangular plate's axes gets an interface aligned with the plate.
    /// The four physical corners and every node along the hole remain on the CAD edges.
    /// </summary>
    internal static class SubmapSquareHole
    {
        // Methods                                                                                                                  
        internal static bool TryGetPatch(IReadOnlyList<double[]>[] outer, IReadOnlyList<double[]>[] hole,
                                         int outerDirection, int holeDirection, out Vec3D[] corners)
        {
            corners = null;
            if (!GetRectangle(outer, out Vec3D[] axes, out double[] lengths) ||
                !GetRectangle(hole, out Vec3D[] holeAxes, out double[] sides)) return false;
            double side = sides[0];
            if (Math.Abs(side - sides[1]) > 1E-5 * side || sides.Sum() >= RingFaceDetector.MinLengthRatio * lengths.Sum())
                return false;
            int k = (holeDirection - outerDirection + 4) % 4;
            Vec3D u = axes[k];
            Vec3D v = axes[(k + 3) % 4];
            double alignment = Vec3D.DotProduct(holeAxes[0], u);
            if (alignment < Math.Cos(Math.PI / 4) - 1E-5 ||
                alignment >= Math.Cos(SubmapFaceDetector.MaxHoleTurnDeviationDeg * Math.PI / 180)) return false;
            Vec3D centre = 0.5 * (new Vec3D(hole[0][0]) + new Vec3D(hole[2][0]));
            Vec3D origin = new Vec3D(outer[0][0]);
            double x = Vec3D.DotProduct(centre - origin, axes[0]);
            double y = Vec3D.DotProduct(centre - origin, axes[1]);
            double room = Math.Min(Math.Min(x, lengths[0] - x), Math.Min(y, lengths[1] - y));
            // Give the cutout a patch 2.5 side lengths across, reserving at least a quarter of the distance from
            // its centre to the nearest plate edge for the surrounding grid.
            double half = Math.Min(1.25 * side, 0.75 * room);
            if (half <= side / Math.Sqrt(2)) return false;
            corners = new Vec3D[] { centre - half * (u + v), centre + half * (u - v),
                                    centre + half * (u + v), centre + half * (v - u) };
            return true;
        }
        private static bool GetRectangle(IReadOnlyList<double[]>[] edges, out Vec3D[] axes, out double[] lengths)
        {
            axes = null;
            lengths = null;
            if (edges.Length != 4) return false;
            axes = new Vec3D[4];
            lengths = new double[4];
            for (int i = 0; i < 4; i++)
            {
                var edge = edges[i];
                axes[i] = Vec3D.GetDirVec(edge[0], edge[edge.Count - 1]);
                lengths[i] = axes[i].Normalize();
                if (!(lengths[i] > 0)) return false;
                for (int p = 1; p < edge.Count - 1; p++)
                    if (Vec3D.CrossProduct(Vec3D.GetDirVec(edge[0], edge[p]), axes[i]).Len > 1E-5 * lengths[i]) return false;
            }
            return Math.Abs(Vec3D.DotProduct(axes[0], axes[1])) <= 1E-5 &&
                   (axes[0] + axes[2]).Len <= 1E-5 && (axes[1] + axes[3]).Len <= 1E-5;
        }
    }
}
