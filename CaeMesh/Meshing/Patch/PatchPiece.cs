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
    /// A piece of the boundary of a region of a PatchGraph, a polyline in the plane of the face with the region on its
    /// left: the part of a CAD edge between two distances along it, or a cut, run from its start to its end or back.
    /// </summary>
    public class PatchPiece
    {
        // Variables
        private readonly int _kind;
        private readonly int _id;
        private readonly int _graphEdge;
        private readonly int _startNode;
        private readonly int _endNode;
        private readonly double _from;
        private readonly double _to;
        private readonly double[][] _points;
        private readonly double _length;
        public const int EdgePart = 0;
        public const int ForwardCut = 1;
        public const int ReversedCut = 2;


        // Properties
        public int Kind { get { return _kind; } }
        /// <summary>
        /// The index of the CAD edge over all loops, or of the cut.
        /// </summary>
        public int Id { get { return _id; } }
        public int GraphEdge { get { return _graphEdge; } }
        public int StartNode { get { return _startNode; } }
        public int EndNode { get { return _endNode; } }
        public double From { get { return _from; } }
        public double To { get { return _to; } }
        public double[][] Points { get { return _points; } }
        public double[] Start { get { return _points[0]; } }
        public double[] End { get { return _points[_points.Length - 1]; } }
        public double Length { get { return _length; } }
        public bool IsCut { get { return _kind != EdgePart; } }
        public double[] StartTangent { get { return GetTangent(_points, false); } }
        public double[] EndTangent { get { return GetTangent(_points, true); } }
        /// <summary>
        /// The angle by which the polyline turns to the left along its length, in degrees.
        /// </summary>
        public double TurnDeg { get { return GetTurnDeg(_points); } }


        // Constructors
        public PatchPiece(int kind, int id, int graphEdge, int startNode, int endNode, double from, double to,
                          double[][] points)
        {
            _kind = kind;
            _id = id;
            _graphEdge = graphEdge;
            _startNode = startNode;
            _endNode = endNode;
            _from = from;
            _to = to;
            _points = points;
            _length = GetLength(points);
        }


        // Methods
        /// <summary>
        /// The points at equal steps of the length of the polyline, its two ends included.
        /// </summary>
        public double[][] Resample(int divisions)
        {
            return Resample(_points, divisions);
        }
        public static double[][] Resample(double[][] polyline, int divisions)
        {
            double length = GetLength(polyline);
            double[][] points = new double[divisions + 1][];
            points[0] = polyline[0];
            points[divisions] = polyline[polyline.Length - 1];
            int segment = 1;
            double travelled = 0;
            double segmentLength = GetDistance(polyline[0], polyline[1]);
            for (int i = 1; i < divisions; i++)
            {
                double distance = length * i / divisions;
                while (travelled + segmentLength < distance && segment < polyline.Length - 1)
                {
                    travelled += segmentLength;
                    segment++;
                    segmentLength = GetDistance(polyline[segment - 1], polyline[segment]);
                }
                points[i] = Interpolate(polyline[segment - 1], polyline[segment], travelled, segmentLength, distance);
            }
            return points;
        }
        /// <summary>
        /// The part of the polyline between two distances along it.
        /// </summary>
        public static double[][] GetPart(double[][] polyline, double from, double to)
        {
            List<double[]> part = new List<double[]>();
            double travelled = 0;
            for (int i = 1; i < polyline.Length; i++)
            {
                double segment = GetDistance(polyline[i - 1], polyline[i]);
                double next = travelled + segment;
                if (part.Count == 0 && next >= from)
                    part.Add(Interpolate(polyline[i - 1], polyline[i], travelled, segment, from));
                if (part.Count > 0)
                {
                    if (next >= to || i == polyline.Length - 1)
                    {
                        part.Add(Interpolate(polyline[i - 1], polyline[i], travelled, segment, Math.Min(to, next)));
                        break;
                    }
                    part.Add(polyline[i]);
                }
                travelled = next;
            }
            if (part.Count == 0) part.Add(polyline[polyline.Length - 1]);
            if (part.Count == 1) part.Add(part[0]);
            return part.ToArray();
        }
        public static double[] PointAt(double[][] polyline, double distance)
        {
            double travelled = 0;
            for (int i = 1; i < polyline.Length; i++)
            {
                double segment = GetDistance(polyline[i - 1], polyline[i]);
                if (travelled + segment >= distance || i == polyline.Length - 1)
                    return Interpolate(polyline[i - 1], polyline[i], travelled, segment, distance);
                travelled += segment;
            }
            return polyline[polyline.Length - 1];
        }
        private static double[] Interpolate(double[] a, double[] b, double travelled, double segment, double distance)
        {
            double t = segment > 0 ? Math.Max(0, Math.Min(1, (distance - travelled) / segment)) : 0;
            return new double[] { a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]) };
        }
        public static double GetLength(double[][] polyline)
        {
            double length = 0;
            for (int i = 1; i < polyline.Length; i++) length += GetDistance(polyline[i - 1], polyline[i]);
            return length;
        }
        public static double GetTurnDeg(double[][] polyline)
        {
            double turn = 0;
            double[] previous = null;
            for (int i = 1; i < polyline.Length; i++)
            {
                if (!(GetDistance(polyline[i - 1], polyline[i]) > 0)) continue;
                double[] direction = GetDirection(polyline[i - 1], polyline[i]);
                if (previous != null)
                    turn += Math.Atan2(previous[0] * direction[1] - previous[1] * direction[0],
                                       previous[0] * direction[0] + previous[1] * direction[1]);
                previous = direction;
            }
            return turn * 180 / Math.PI;
        }
        private static double[] GetTangent(double[][] polyline, bool atEnd)
        {
            int n = polyline.Length;
            for (int i = 1; i < n; i++)
            {
                double[] a = atEnd ? polyline[n - 1 - i] : polyline[i - 1];
                double[] b = atEnd ? polyline[n - i] : polyline[i];
                if (GetDistance(a, b) > 0) return GetDirection(a, b);
            }
            return new double[] { 1, 0 };
        }
        public static double GetDistance(double[] a, double[] b)
        {
            double x = b[0] - a[0];
            double y = b[1] - a[1];
            return Math.Sqrt(x * x + y * y);
        }
        public static double[] GetDirection(double[] start, double[] end)
        {
            double length = GetDistance(start, end);
            return new double[] { (end[0] - start[0]) / length, (end[1] - start[1]) / length };
        }
    }
}
