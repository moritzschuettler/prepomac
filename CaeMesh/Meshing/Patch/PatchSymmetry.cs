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
    /// The mirror lines of a plane face in its plane, and the cuts along one: a line through the centre of the area of
    /// the face is a mirror line when the image of every point of the loops, sampled along them, lies on the loops.
    /// The candidates run through a vertex, through the middle of two vertices as far from the centre, or along or
    /// across a straight edge.
    /// </summary>
    public static class PatchSymmetry
    {
        // Variables
        private const int NumOfSamples = 256;
        private const double Tolerance = 2E-3;
        private const double AngleToleranceDeg = 0.5;


        // Methods
        /// <summary>
        /// The mirror lines of the face, each as its point and its unit direction, the one crossing the face along the
        /// shortest length first.
        /// </summary>
        public static List<double[][]> FindLines(double[][][][] loops)
        {
            List<double[][]> lines = new List<double[][]>();
            double[] centre = GetCentre(loops);
            if (centre == null) return lines;
            List<double[]> vertices = loops.SelectMany(loop => loop.Select(polyline => polyline[0])).ToList();
            double size = GetSize(loops);
            double tolerance = Tolerance * size;
            // The candidate directions, by their angles modulo 180 degrees
            List<double> anglesDeg = new List<double>();
            foreach (var vertex in vertices)
            {
                double distance = PatchPiece.GetDistance(vertex, centre);
                if (distance > tolerance) anglesDeg.Add(GetAngleDeg(vertex[0] - centre[0], vertex[1] - centre[1]));
            }
            for (int i = 0; i < vertices.Count; i++)
            {
                double di = PatchPiece.GetDistance(vertices[i], centre);
                for (int j = i + 1; j < vertices.Count; j++)
                {
                    double dj = PatchPiece.GetDistance(vertices[j], centre);
                    if (Math.Abs(di - dj) > tolerance) continue;
                    double x = vertices[j][0] - vertices[i][0];
                    double y = vertices[j][1] - vertices[i][1];
                    if (Math.Sqrt(x * x + y * y) > tolerance) anglesDeg.Add(GetAngleDeg(-y, x));
                }
            }
            foreach (var polyline in loops.SelectMany(loop => loop))
            {
                if (Math.Abs(PatchPiece.GetTurnDeg(polyline)) > 1) continue;
                double[] a = polyline[0];
                double[] b = polyline[polyline.Length - 1];
                anglesDeg.Add(GetAngleDeg(b[0] - a[0], b[1] - a[1]));
                anglesDeg.Add(GetAngleDeg(a[1] - b[1], b[0] - a[0]));
            }
            List<double> tested = new List<double>();
            List<double[][]> samples = GetSamples(loops);
            foreach (var angleDeg in anglesDeg)
            {
                if (tested.Any(other => Math.Abs(Math.IEEERemainder(other - angleDeg, 180)) < AngleToleranceDeg)) continue;
                tested.Add(angleDeg);
                double angle = angleDeg * Math.PI / 180;
                double[] direction = new double[] { Math.Cos(angle), Math.Sin(angle) };
                if (IsMirrorLine(samples, loops, centre, direction, tolerance))
                    lines.Add(new double[][] { centre, direction });
            }
            return lines.OrderBy(line => GetCrossingLength(loops, line)).ToList();
        }
        public static double[] Reflect(double[][] line, double[] point)
        {
            double[] centre = line[0];
            double[] direction = line[1];
            double x = point[0] - centre[0];
            double y = point[1] - centre[1];
            double along = x * direction[0] + y * direction[1];
            return new double[] { centre[0] + 2 * along * direction[0] - x, centre[1] + 2 * along * direction[1] - y };
        }
        /// <summary>
        /// The cuts along the line: one for every stretch of it inside the face, between two points on the loops.
        /// </summary>
        public static List<PatchCut> GetCuts(PatchGraph graph, double[][][][] loops, double[][] line)
        {
            double size = GetSize(loops);
            double tolerance = Tolerance * size;
            double[] centre = line[0];
            double[] direction = line[1];
            List<Tuple<double, PatchPoint>> crossings = new List<Tuple<double, PatchPoint>>();
            int first = 0;
            foreach (var loop in loops)
            {
                for (int k = 0; k < loop.Length; k++)
                {
                    double[][] polyline = loop[k];
                    double along = 0;
                    for (int i = 1; i < polyline.Length; i++)
                    {
                        double[] a = polyline[i - 1];
                        double[] b = polyline[i];
                        double segment = PatchPiece.GetDistance(a, b);
                        double sa = (a[0] - centre[0]) * direction[1] - (a[1] - centre[1]) * direction[0];
                        double sb = (b[0] - centre[0]) * direction[1] - (b[1] - centre[1]) * direction[0];
                        bool last = i == polyline.Length - 1;
                        if ((sa <= 0 && sb > 0) || (sa >= 0 && sb < 0) || (sa == 0 && sb == 0 && !last))
                        {
                            double t = sa == sb ? 0 : sa / (sa - sb);
                            double[] point = new double[] { a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]) };
                            double position = (point[0] - centre[0]) * direction[0] + (point[1] - centre[1]) * direction[1];
                            PatchPoint patchPoint = Locate(graph, loops, point, tolerance);
                            if (patchPoint == null) patchPoint = new PatchPoint(first + k, along + t * segment);
                            if (!crossings.Any(crossing => Math.Abs(crossing.Item1 - position) < tolerance))
                                crossings.Add(new Tuple<double, PatchPoint>(position, patchPoint));
                        }
                        along += segment;
                    }
                }
                first += loop.Length;
            }
            crossings = crossings.OrderBy(crossing => crossing.Item1).ToList();
            List<PatchCut> cuts = new List<PatchCut>();
            List<double[][][]> allLoops = loops.ToList();
            for (int i = 0; i + 1 < crossings.Count; i++)
            {
                double middle = 0.5 * (crossings[i].Item1 + crossings[i + 1].Item1);
                double[] point = new double[] { centre[0] + middle * direction[0], centre[1] + middle * direction[1] };
                if (IsInside(loops, point)) cuts.Add(new PatchCut(crossings[i].Item2, crossings[i + 1].Item2));
            }
            return cuts;
        }
        /// <summary>
        /// The image of the cut across the line, its ends located on the loops; null when an end lies on no loop.
        /// </summary>
        public static PatchCut Mirror(PatchGraph graph, double[][][][] loops, double[][] line, PatchCut cut)
        {
            double tolerance = 2 * Tolerance * GetSize(loops);
            PatchPoint start = Locate(graph, loops, Reflect(line, graph.GetPoint(cut.Start)), tolerance);
            PatchPoint end = Locate(graph, loops, Reflect(line, graph.GetPoint(cut.End)), tolerance);
            if (start == null || end == null) return null;
            return new PatchCut(start, end);
        }
        /// <summary>
        /// The vertex at the point, or the edge and the distance along it of the point; null when it lies on no loop.
        /// </summary>
        private static PatchPoint Locate(PatchGraph graph, double[][][][] loops, double[] point, double tolerance)
        {
            for (int v = 0; v < graph.NumberOfVertices; v++)
            {
                if (PatchPiece.GetDistance(graph.CadPolylines[v][0], point) <= tolerance) return new PatchPoint(v);
            }
            int bestEdge = -1;
            double bestAlong = 0;
            double bestDistance = tolerance;
            for (int e = 0; e < graph.CadPolylines.Length; e++)
            {
                double[][] polyline = graph.CadPolylines[e];
                double along = 0;
                for (int i = 1; i < polyline.Length; i++)
                {
                    double[] a = polyline[i - 1];
                    double[] b = polyline[i];
                    double segment = PatchPiece.GetDistance(a, b);
                    if (segment > 0)
                    {
                        double t = ((point[0] - a[0]) * (b[0] - a[0]) + (point[1] - a[1]) * (b[1] - a[1])) /
                                   (segment * segment);
                        t = Math.Max(0, Math.Min(1, t));
                        double[] closest = new double[] { a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]) };
                        double distance = PatchPiece.GetDistance(closest, point);
                        if (distance <= bestDistance)
                        {
                            bestDistance = distance;
                            bestEdge = e;
                            bestAlong = along + t * segment;
                        }
                    }
                    along += segment;
                }
            }
            if (bestEdge < 0) return null;
            return new PatchPoint(bestEdge, bestAlong);
        }
        private static bool IsMirrorLine(List<double[][]> samples, double[][][][] loops, double[] centre,
                                         double[] direction, double tolerance)
        {
            double[][] line = new double[][] { centre, direction };
            List<double[][]> polylines = loops.SelectMany(loop => loop).ToList();
            foreach (var sampleLoop in samples)
            {
                foreach (var point in sampleLoop)
                {
                    double[] image = Reflect(line, point);
                    if (GetDistanceToLoops(polylines, image, tolerance) > tolerance) return false;
                }
            }
            return true;
        }
        private static double GetDistanceToLoops(List<double[][]> polylines, double[] point, double tolerance)
        {
            double best = double.MaxValue;
            foreach (var polyline in polylines)
            {
                for (int i = 1; i < polyline.Length; i++)
                {
                    double[] a = polyline[i - 1];
                    double[] b = polyline[i];
                    double x = b[0] - a[0];
                    double y = b[1] - a[1];
                    double lengthSquared = x * x + y * y;
                    double t = lengthSquared > 0 ? ((point[0] - a[0]) * x + (point[1] - a[1]) * y) / lengthSquared : 0;
                    t = Math.Max(0, Math.Min(1, t));
                    double dx = a[0] + t * x - point[0];
                    double dy = a[1] + t * y - point[1];
                    double distance = Math.Sqrt(dx * dx + dy * dy);
                    if (distance < best)
                    {
                        best = distance;
                        if (best <= tolerance) return best;
                    }
                }
            }
            return best;
        }
        private static List<double[][]> GetSamples(double[][][][] loops)
        {
            double total = loops.Sum(loop => loop.Sum(polyline => PatchPiece.GetLength(polyline)));
            List<double[][]> samples = new List<double[][]>();
            foreach (var loop in loops)
            {
                foreach (var polyline in loop)
                {
                    int divisions = Math.Max(2, (int)Math.Ceiling(NumOfSamples * PatchPiece.GetLength(polyline) / total));
                    samples.Add(PatchPiece.Resample(polyline, divisions));
                }
            }
            return samples;
        }
        /// <summary>
        /// The centre of the area inside the outer loop less the holes.
        /// </summary>
        private static double[] GetCentre(double[][][][] loops)
        {
            double area = 0;
            double x = 0;
            double y = 0;
            foreach (var polyline in loops.SelectMany(loop => loop))
            {
                for (int i = 1; i < polyline.Length; i++)
                {
                    double[] a = polyline[i - 1];
                    double[] b = polyline[i];
                    double cross = a[0] * b[1] - a[1] * b[0];
                    area += cross;
                    x += (a[0] + b[0]) * cross;
                    y += (a[1] + b[1]) * cross;
                }
            }
            if (!(Math.Abs(area) > 0)) return null;
            return new double[] { x / (3 * area), y / (3 * area) };
        }
        private static double GetSize(double[][][][] loops)
        {
            double[] min = new double[] { double.MaxValue, double.MaxValue };
            double[] max = new double[] { double.MinValue, double.MinValue };
            foreach (var point in loops.SelectMany(loop => loop).SelectMany(polyline => polyline))
            {
                for (int d = 0; d < 2; d++)
                {
                    min[d] = Math.Min(min[d], point[d]);
                    max[d] = Math.Max(max[d], point[d]);
                }
            }
            return Math.Sqrt((max[0] - min[0]) * (max[0] - min[0]) + (max[1] - min[1]) * (max[1] - min[1]));
        }
        private static double GetCrossingLength(double[][][][] loops, double[][] line)
        {
            double length = 0;
            double[] centre = line[0];
            double[] direction = line[1];
            double size = GetSize(loops);
            const int numOfSteps = 400;
            for (int i = 0; i < numOfSteps; i++)
            {
                double position = size * ((i + 0.5) / numOfSteps - 0.5) * 2;
                double[] point = new double[] { centre[0] + position * direction[0], centre[1] + position * direction[1] };
                if (IsInside(loops, point)) length += 2 * size / numOfSteps;
            }
            return length;
        }
        /// <summary>
        /// Whether the point lies inside the outer loop and outside every hole, by the parity of crossings.
        /// </summary>
        private static bool IsInside(double[][][][] loops, double[] point)
        {
            bool inside = false;
            foreach (var polyline in loops.SelectMany(loop => loop))
            {
                for (int i = 1; i < polyline.Length; i++)
                {
                    double[] a = polyline[i - 1];
                    double[] b = polyline[i];
                    if ((a[1] > point[1]) != (b[1] > point[1]) &&
                        point[0] < a[0] + (point[1] - a[1]) * (b[0] - a[0]) / (b[1] - a[1])) inside = !inside;
                }
            }
            return inside;
        }
        private static double GetAngleDeg(double x, double y)
        {
            return Math.Atan2(y, x) * 180 / Math.PI;
        }
    }
}
