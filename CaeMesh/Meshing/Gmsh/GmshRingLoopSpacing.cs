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
using CaeMesh.Sweep;
using GmshCommon;

namespace CaeMesh
{
    /// <summary>
    /// Places the nodes of the two circles of a flat ring at the same angles. A ring between two circles about one centre
    /// is meshed as a grid that joins the k-th node of one circle to the k-th node of the other, but each circle is meshed
    /// as curves of its own, evenly between its own vertices: a vertex one circle has where the other has none leaves every
    /// line of the ring between them leaning. A node that cannot move - a vertex, a node at a mirror split, a node across
    /// a wall from either, or one at the mirror image of any of them - fixes the angle of its partner on the other
    /// circle, and the nodes between two such pairs are spread evenly. Two partners that are both fixed keep their
    /// mismatch, which is spread over the pairs up to the next two. The circles keep their nodes when the smallest
    /// element would fall under MinIntervalShare of the mean one and under the smallest one they have. The edges of a
    /// circle may be curves of any type: the far end of a swept ring carries its circles as splines.
    /// </summary>
    internal static class GmshRingLoopSpacing
    {
        // Variables                                                                                                                
        private const double MinIntervalShare = 0.5;
        private const double CircleTolerance = 1E-6;
        private const int NumOfCircleSamples = 9;
        private const double FixedNodeShare = 0.01;
        private const double AngleTolerance = 1E-6;
        private const double BreakAngleTolerance = 1E-4;


        // Methods                                                                                                                  
        /// <summary>
        /// Matches the circles of every flat ring among the meshed surfaces, the edges of the walls telling which
        /// vertices face a circle across a wall. The nodes of the fixed edges stay. Returns the edges whose nodes moved.
        /// </summary>
        public static HashSet<int> Match(IEnumerable<int> surfaceIds, IEnumerable<SweepWall> walls,
                                         List<GmshMirrorPlane> mirrorPlanes, HashSet<int> fixedEdgeIds)
        {
            Dictionary<int, HashSet<int>> edgeIdFacingEdgeIds = new Dictionary<int, HashSet<int>>();
            foreach (var wall in walls)
            {
                int[] wallEdgeIds = wall.SourceEdgeIds.Concat(wall.TargetEdgeIds).ToArray();
                foreach (var edgeId in wallEdgeIds)
                {
                    if (!edgeIdFacingEdgeIds.ContainsKey(edgeId)) edgeIdFacingEdgeIds.Add(edgeId, new HashSet<int>());
                    edgeIdFacingEdgeIds[edgeId].UnionWith(wallEdgeIds);
                }
            }
            GmshMirrorSplits mirrorSplits = mirrorPlanes != null && mirrorPlanes.Count > 0 ? mirrorPlanes[0].Splits : null;
            List<Ring> rings = new List<Ring>();
            foreach (var surfaceId in surfaceIds.Distinct().OrderBy(id => id))
            {
                Ring ring = Ring.Create(surfaceId, edgeIdFacingEdgeIds, mirrorSplits);
                if (ring != null) rings.Add(ring);
            }
            // A point that is fixed on one circle is fixed on every circle that is its mirror image
            if (mirrorPlanes != null)
            {
                for (int pass = 0; pass < mirrorPlanes.Count; pass++)
                {
                    foreach (var plane in mirrorPlanes)
                    {
                        foreach (var ring in rings)
                        {
                            foreach (var image in rings) ring.AddMirroredFixedPoints(image, plane);
                        }
                    }
                }
            }
            HashSet<int> movedEdgeIds = new HashSet<int>();
            foreach (var ring in rings)
            {
                LoopNodes first = ring.GetLoopNodes(0, fixedEdgeIds);
                LoopNodes second = ring.GetLoopNodes(1, fixedEdgeIds);
                if (first == null || second == null || first.Count != second.Count || first.Count < 4) continue;
                if (!TryGetAngles(first, second, out double[] firstAngles, out double[] secondAngles)) continue;
                movedEdgeIds.UnionWith(first.Move(firstAngles, ring.GetPoint));
                movedEdgeIds.UnionWith(second.Move(secondAngles, ring.GetPoint));
            }
            return movedEdgeIds;
        }
        /// <summary>
        /// The stretches of the two circles of every flat ring among the surfaces that face each other, each as the
        /// pieces of its edges, with the surface. A stretch runs between two points both circles have at one angle, a
        /// vertex or a mirror split on each: the two stretches carry as many elements, or the nodes of the circles cannot
        /// face each other there, as a point that cannot move on each pins one node of either. A ring with fewer than two
        /// such points has none.
        /// </summary>
        public static List<Tuple<int, int[], int[]>> GetFacingStretches(IEnumerable<int> surfaceIds,
                                                                        GmshMirrorSplits mirrorSplits)
        {
            List<Tuple<int, int[], int[]>> stretches = new List<Tuple<int, int[], int[]>>();
            Dictionary<int, HashSet<int>> noFacingEdges = new Dictionary<int, HashSet<int>>();
            foreach (var surfaceId in surfaceIds.Distinct().OrderBy(id => id))
            {
                Ring ring = Ring.Create(surfaceId, noFacingEdges, null);
                if (ring == null) continue;
                foreach (var pair in ring.GetFacingStretches(mirrorSplits))
                    stretches.Add(new Tuple<int, int[], int[]>(surfaceId, pair[0], pair[1]));
            }
            return stretches;
        }
        /// <summary>
        /// The angles of the nodes of the two circles, node k of the first facing node k of the second. False when no
        /// node is fixed, when nothing moves or when the elements would become too short.
        /// </summary>
        private static bool TryGetAngles(LoopNodes first, LoopNodes second, out double[] firstAngles,
                                         out double[] secondAngles)
        {
            firstAngles = null;
            secondAngles = null;
            int n = first.Count;
            second.TurnTo(first);
            // The mismatch two fixed partners leave, spread over the pairs between them; one such pair alone leaves
            // none on the far side of the ring
            double[] mismatch = new double[n];
            List<int> hardAnchors = new List<int>();
            for (int k = 0; k < n; k++)
            {
                if (!first.IsFixed(k) || !second.IsFixed(k)) continue;
                hardAnchors.Add(k);
                mismatch[k] = Wrap(first.GetAngle(k) - second.GetAngle(k));
            }
            if (hardAnchors.Count == 1 && n > 1)
            {
                int opposite = (hardAnchors[0] + n / 2) % n;
                hardAnchors.Add(opposite);
                hardAnchors.Sort();
            }
            for (int a = 0; a < hardAnchors.Count; a++)
            {
                int start = hardAnchors[a];
                int numOfSteps = (hardAnchors[(a + 1) % hardAnchors.Count] - start + n) % n;
                if (numOfSteps == 0) numOfSteps = n;
                double end = mismatch[(start + numOfSteps) % n];
                for (int s = 1; s < numOfSteps; s++)
                    mismatch[(start + s) % n] = mismatch[start] + (end - mismatch[start]) * s / numOfSteps;
            }
            // The angles of the second circle where either partner is fixed, and evenly between
            double[] angles = new double[n];
            List<int> anchors = new List<int>();
            for (int k = 0; k < n; k++)
            {
                if (second.IsFixed(k)) angles[k] = second.GetAngle(k);
                else if (first.IsFixed(k)) angles[k] = first.GetAngle(k) - mismatch[k];
                else continue;
                anchors.Add(k);
            }
            if (anchors.Count == 0) return false;
            for (int a = 0; a < anchors.Count; a++)
            {
                int start = anchors[a];
                int numOfSteps = (anchors[(a + 1) % anchors.Count] - start + n) % n;
                if (numOfSteps == 0) numOfSteps = n;
                double span = Wrap(angles[(start + numOfSteps) % n] - angles[start]);
                if (span <= 0) span += 2 * Math.PI;
                for (int s = 1; s < numOfSteps; s++) angles[(start + s) % n] = angles[start] + span * s / numOfSteps;
            }
            firstAngles = new double[n];
            secondAngles = new double[n];
            bool moved = false;
            for (int k = 0; k < n; k++)
            {
                firstAngles[k] = first.IsFixed(k) ? first.GetAngle(k) : angles[k] + mismatch[k];
                secondAngles[k] = second.IsFixed(k) ? second.GetAngle(k) : angles[k];
                if (Math.Abs(Wrap(firstAngles[k] - first.GetAngle(k))) > AngleTolerance ||
                    Math.Abs(Wrap(secondAngles[k] - second.GetAngle(k))) > AngleTolerance) moved = true;
            }
            if (!moved) return false;
            double minInterval = Math.Min(MinIntervalShare * 2 * Math.PI / n,
                                          Math.Min(first.GetMinInterval(), second.GetMinInterval()));
            return GetMinInterval(firstAngles) >= minInterval && GetMinInterval(secondAngles) >= minInterval;
        }
        private static double GetMinInterval(double[] angles)
        {
            double min = double.MaxValue;
            for (int k = 0; k < angles.Length; k++)
                min = Math.Min(min, Wrap(angles[(k + 1) % angles.Length] - angles[k]));
            return min;
        }
        /// <summary>
        /// The two loops of a surface with two of them, each as its edges. Null for any other surface.
        /// </summary>
        private static List<int[]> GetCircleLoops(int surfaceId)
        {
            int[] edgeIds;
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
            if (edgeIds.Length < 2) return null;
            Dictionary<int, int> vertexIdLoop = new Dictionary<int, int>();
            List<List<int>> loops = new List<List<int>>();
            foreach (var edgeId in edgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                int[] loopIds = vertexIds.Where(vertexIdLoop.ContainsKey).Select(id => vertexIdLoop[id]).Distinct()
                                         .OrderBy(id => id).ToArray();
                int loopId;
                if (loopIds.Length == 0)
                {
                    loopId = loops.Count;
                    loops.Add(new List<int>());
                }
                else
                {
                    loopId = loopIds[0];
                    foreach (var otherId in loopIds.Skip(1))
                    {
                        loops[loopId].AddRange(loops[otherId]);
                        loops[otherId].Clear();
                        foreach (var vertexId in vertexIdLoop.Keys.ToArray())
                        {
                            if (vertexIdLoop[vertexId] == otherId) vertexIdLoop[vertexId] = loopId;
                        }
                    }
                }
                loops[loopId].Add(edgeId);
                foreach (var vertexId in vertexIds) vertexIdLoop[vertexId] = loopId;
            }
            List<int[]> result = loops.Where(loop => loop.Count > 0).Select(loop => loop.ToArray()).ToList();
            return result.Count == 2 ? result : null;
        }
        /// <summary>
        /// The circle all the edges of a loop lie on, whatever curves they are, with two axes of its plane. False when
        /// they lie on none.
        /// </summary>
        private static bool TryGetCircle(int[] edgeIds, out double[] centre, out double[] axis1, out double[] axis2,
                                         out double radius)
        {
            centre = null;
            axis1 = null;
            axis2 = null;
            radius = 0;
            foreach (var edgeId in edgeIds)
            {
                Gmsh.Model.GetParametrizationBounds(1, edgeId, out double[] min, out double[] max);
                double[] parameters = new double[NumOfCircleSamples];
                for (int i = 0; i < parameters.Length; i++)
                    parameters[i] = min[0] + (max[0] - min[0]) * i / parameters.Length;
                Gmsh.Model.GetValue(1, edgeId, parameters, out double[] xyz);
                if (xyz.Length != 3 * parameters.Length) return false;
                int third = 3 * (parameters.Length / 3);
                int twoThirds = 2 * third;
                double[] a = new double[] { xyz[third] - xyz[0], xyz[third + 1] - xyz[1], xyz[third + 2] - xyz[2] };
                double[] b = new double[] { xyz[twoThirds] - xyz[0], xyz[twoThirds + 1] - xyz[1],
                                            xyz[twoThirds + 2] - xyz[2] };
                double[] normal = Cross(a, b);
                double normalLength2 = Dot(normal, normal);
                if (!(normalLength2 > 0)) return false;
                // The circumcentre of the three points
                double[] toCentre = Cross(Add(Scale(b, Dot(a, a)), Scale(a, -Dot(b, b))), normal);
                double[] edgeCentre = new double[3];
                for (int i = 0; i < 3; i++) edgeCentre[i] = xyz[i] + toCentre[i] / (2 * normalLength2);
                double edgeRadius = GetDistance(edgeCentre, new double[] { xyz[0], xyz[1], xyz[2] });
                for (int i = 1; i < parameters.Length; i++)
                {
                    double distance = GetDistance(edgeCentre, new double[] { xyz[3 * i], xyz[3 * i + 1], xyz[3 * i + 2] });
                    if (Math.Abs(distance - edgeRadius) > CircleTolerance * edgeRadius) return false;
                }
                if (centre == null)
                {
                    centre = edgeCentre;
                    radius = edgeRadius;
                    axis1 = Scale(a, 1 / Math.Sqrt(Dot(a, a)));
                    axis2 = Cross(Scale(normal, 1 / Math.Sqrt(normalLength2)), axis1);
                }
                else if (GetDistance(centre, edgeCentre) > CircleTolerance * radius ||
                         Math.Abs(edgeRadius - radius) > CircleTolerance * radius) return false;
            }
            return centre != null;
        }
        private static double Wrap(double angle)
        {
            angle %= 2 * Math.PI;
            if (angle > Math.PI) angle -= 2 * Math.PI;
            else if (angle <= -Math.PI) angle += 2 * Math.PI;
            return angle;
        }
        private static double[] Cross(double[] a, double[] b)
        {
            return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
        private static double Dot(double[] a, double[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }
        private static double[] Add(double[] a, double[] b)
        {
            return new double[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
        }
        private static double[] Scale(double[] a, double factor)
        {
            return new double[] { a[0] * factor, a[1] * factor, a[2] * factor };
        }
        private static double GetDistance(double[] a, double[] b)
        {
            return Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2) + Math.Pow(a[2] - b[2], 2));
        }


        // Classes                                                                                                                  
        /// <summary>
        /// A flat surface between two circles about one centre, with the points of each circle whose nodes stay: its
        /// vertices, its mirror splits, and those of the edges that face it across a wall.
        /// </summary>
        private class Ring
        {
            // Variables                                                                                                            
            private int[][] _loopEdgeIds;
            private double[] _radii;
            private double[] _centre;
            private double[] _axis1;
            private double[] _axis2;
            private List<double[]>[] _fixedPoints;


            // Methods                                                                                                              
            public static Ring Create(int surfaceId, Dictionary<int, HashSet<int>> edgeIdFacingEdgeIds,
                                      GmshMirrorSplits mirrorSplits)
            {
                List<int[]> loops = GetCircleLoops(surfaceId);
                if (loops == null) return null;
                Ring ring = new Ring();
                ring._loopEdgeIds = loops.ToArray();
                ring._radii = new double[2];
                if (!TryGetCircle(loops[0], out ring._centre, out ring._axis1, out ring._axis2, out ring._radii[0]) ||
                    !TryGetCircle(loops[1], out double[] centre, out _, out _, out ring._radii[1])) return null;
                double size = Math.Max(ring._radii[0], ring._radii[1]);
                if (GetDistance(ring._centre, centre) > CircleTolerance * size ||
                    Math.Abs(ring._radii[0] - ring._radii[1]) < CircleTolerance * size ||
                    !GmshQuadSurface.IsPlane(surfaceId)) return null;
                //
                int[] vertexIds;
                double[] coor;
                ring._fixedPoints = new List<double[]>[] { new List<double[]>(), new List<double[]>() };
                for (int l = 0; l < 2; l++)
                {
                    HashSet<int> edgeIds = new HashSet<int>(loops[l]);
                    foreach (var edgeId in loops[l])
                    {
                        if (edgeIdFacingEdgeIds.TryGetValue(edgeId, out HashSet<int> facing)) edgeIds.UnionWith(facing);
                    }
                    foreach (var edgeId in edgeIds.OrderBy(id => id))
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                        foreach (var vertexId in vertexIds)
                        {
                            Gmsh.Model.GetValue(0, vertexId, new double[0], out coor);
                            ring.AddFixedPoint(l, coor);
                        }
                        if (mirrorSplits == null) continue;
                        foreach (var point in mirrorSplits.GetSplitPoints(edgeId)) ring.AddFixedPoint(l, point);
                    }
                }
                return ring;
            }
            public double GetAngle(double[] point)
            {
                double x = 0;
                double y = 0;
                for (int i = 0; i < 3; i++)
                {
                    x += (point[i] - _centre[i]) * _axis1[i];
                    y += (point[i] - _centre[i]) * _axis2[i];
                }
                return Math.Atan2(y, x);
            }
            public double[] GetPoint(double radius, double angle)
            {
                double[] point = new double[3];
                for (int i = 0; i < 3; i++)
                    point[i] = _centre[i] + radius * (Math.Cos(angle) * _axis1[i] + Math.Sin(angle) * _axis2[i]);
                return point;
            }
            /// <summary>
            /// Takes the fixed points of the ring that is the mirror image of this one across the plane, mirrored.
            /// </summary>
            public void AddMirroredFixedPoints(Ring image, GmshMirrorPlane plane)
            {
                double size = Math.Max(_radii[0], _radii[1]);
                if (GetDistance(plane.Mirror(image._centre), _centre) > CircleTolerance * size) return;
                for (int l = 0; l < 2; l++)
                {
                    for (int m = 0; m < 2; m++)
                    {
                        if (Math.Abs(_radii[l] - image._radii[m]) > CircleTolerance * size) continue;
                        foreach (var point in image._fixedPoints[m].ToArray()) AddFixedPoint(l, plane.Mirror(point));
                    }
                }
            }
            private void AddFixedPoint(int loop, double[] point)
            {
                double angle = GetAngle(point);
                if (_fixedPoints[loop].Any(other => Math.Abs(Wrap(GetAngle(other) - angle)) < AngleTolerance)) return;
                _fixedPoints[loop].Add(point);
            }
            /// <summary>
            /// The pairs of stretches of the two circles between the points both have at one angle, the vertices and the
            /// mirror splits of their edges, each as the pieces along it.
            /// </summary>
            public List<int[][]> GetFacingStretches(GmshMirrorSplits mirrorSplits)
            {
                List<double>[] breakAngles = new List<double>[2];
                List<int>[] pieceIds = new List<int>[2];
                List<double>[] pieceAngles = new List<double>[2];
                int[] vertexIds;
                double[] coor;
                double first;
                double last;
                for (int l = 0; l < 2; l++)
                {
                    breakAngles[l] = new List<double>();
                    pieceIds[l] = new List<int>();
                    pieceAngles[l] = new List<double>();
                    foreach (var edgeId in _loopEdgeIds[l])
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                        foreach (var vertexId in vertexIds)
                        {
                            Gmsh.Model.GetValue(0, vertexId, new double[0], out coor);
                            AddBreakAngle(breakAngles[l], GetAngle(coor));
                        }
                        if (mirrorSplits != null)
                        {
                            foreach (var point in mirrorSplits.GetSplitPoints(edgeId))
                                AddBreakAngle(breakAngles[l], GetAngle(point));
                        }
                        int[] edgePieceIds = mirrorSplits != null ? mirrorSplits.GetPieceIds(edgeId) : new int[] { edgeId };
                        foreach (var pieceId in edgePieceIds)
                        {
                            if (pieceId > 0)
                            {
                                Gmsh.Model.GetParametrizationBounds(1, edgeId, out double[] min, out double[] max);
                                first = min[0];
                                last = max[0];
                            }
                            else mirrorSplits.GetSpan(pieceId, out first, out last);
                            Gmsh.Model.GetValue(1, edgeId, new double[] { 0.5 * (first + last) }, out coor);
                            if (coor.Length != 3) return new List<int[][]>();
                            pieceIds[l].Add(pieceId);
                            pieceAngles[l].Add(GetAngle(coor));
                        }
                    }
                }
                double[] shared = breakAngles[0].Where(angle => breakAngles[1].Any(other =>
                    Math.Abs(Wrap(other - angle)) < BreakAngleTolerance)).OrderBy(angle => angle).ToArray();
                List<int[][]> stretches = new List<int[][]>();
                if (shared.Length < 2) return stretches;
                for (int i = 0; i < shared.Length; i++)
                {
                    double start = shared[i];
                    double span = Turn(shared[(i + 1) % shared.Length] - start);
                    int[][] pair = new int[2][];
                    for (int l = 0; l < 2; l++)
                    {
                        pair[l] = Enumerable.Range(0, pieceIds[l].Count)
                                            .Where(k => Turn(pieceAngles[l][k] - start) < span)
                                            .Select(k => pieceIds[l][k]).ToArray();
                    }
                    if (pair[0].Length > 0 && pair[1].Length > 0) stretches.Add(pair);
                }
                return stretches;
            }
            private static void AddBreakAngle(List<double> angles, double angle)
            {
                if (!angles.Any(other => Math.Abs(Wrap(other - angle)) < BreakAngleTolerance)) angles.Add(angle);
            }
            /// <summary>
            /// The angle turned forward, from 0 up to a full turn.
            /// </summary>
            private static double Turn(double angle)
            {
                angle %= 2 * Math.PI;
                return angle < 0 ? angle + 2 * Math.PI : angle;
            }
            public LoopNodes GetLoopNodes(int loop, HashSet<int> fixedEdgeIds)
            {
                return LoopNodes.Create(_loopEdgeIds[loop], _radii[loop], GetAngle,
                                        _fixedPoints[loop].Select(GetAngle).ToArray(), fixedEdgeIds);
            }
        }
        /// <summary>
        /// The nodes around one circle in the order of their angles, each with the edge it lies inside, 0 for a vertex.
        /// </summary>
        private class LoopNodes
        {
            // Variables                                                                                                            
            private double _radius;
            private IntPtr[] _tags;
            private int[] _edgeIds;
            private double[] _angles;
            private bool[] _fixed;


            // Properties                                                                                                           
            public int Count { get { return _tags.Length; } }


            // Methods                                                                                                              
            public static LoopNodes Create(int[] edgeIds, double radius, Func<double[], double> getAngle,
                                           double[] fixedAngles, HashSet<int> fixedEdgeIds)
            {
                IntPtr[] tags;
                double[] coor;
                int[] vertexIds;
                List<IntPtr> nodeTags = new List<IntPtr>();
                List<int> nodeEdgeIds = new List<int>();
                List<double> nodeAngles = new List<double>();
                List<bool> nodeFixed = new List<bool>();
                HashSet<int> loopVertexIds = new HashSet<int>();
                foreach (var edgeId in edgeIds)
                {
                    Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                    foreach (var vertexId in vertexIds)
                    {
                        if (!loopVertexIds.Add(vertexId)) continue;
                        Gmsh.Model.Mesh.GetNodes(out tags, out coor, 0, vertexId, false, false);
                        if (tags.Length != 1) return null;
                        nodeTags.Add(tags[0]);
                        nodeEdgeIds.Add(0);
                        nodeAngles.Add(getAngle(coor));
                        nodeFixed.Add(true);
                    }
                    Gmsh.Model.Mesh.GetNodes(out tags, out coor, 1, edgeId, false, false);
                    bool fixedEdge = fixedEdgeIds != null && fixedEdgeIds.Contains(edgeId);
                    for (int i = 0; i < tags.Length; i++)
                    {
                        double angle = getAngle(new double[] { coor[3 * i], coor[3 * i + 1], coor[3 * i + 2] });
                        nodeTags.Add(tags[i]);
                        nodeEdgeIds.Add(edgeId);
                        nodeAngles.Add(angle);
                        nodeFixed.Add(fixedEdge);
                    }
                }
                // A node placed across a wall from a vertex lies there only as closely as the wall was measured
                double tolerance = FixedNodeShare * 2 * Math.PI / nodeTags.Count;
                for (int i = 0; i < nodeTags.Count; i++)
                {
                    if (!nodeFixed[i])
                        nodeFixed[i] = fixedAngles.Any(angle => Math.Abs(Wrap(angle - nodeAngles[i])) < tolerance);
                }
                int[] order = Enumerable.Range(0, nodeTags.Count).OrderBy(i => nodeAngles[i]).ToArray();
                LoopNodes loop = new LoopNodes();
                loop._radius = radius;
                loop._tags = order.Select(i => nodeTags[i]).ToArray();
                loop._edgeIds = order.Select(i => nodeEdgeIds[i]).ToArray();
                loop._angles = order.Select(i => nodeAngles[i]).ToArray();
                loop._fixed = order.Select(i => nodeFixed[i]).ToArray();
                return loop;
            }
            public bool IsFixed(int k)
            {
                return _fixed[k];
            }
            public double GetAngle(int k)
            {
                return _angles[k];
            }
            public double GetMinInterval()
            {
                return GmshRingLoopSpacing.GetMinInterval(_angles);
            }
            /// <summary>
            /// Starts the loop at the node that leaves the smallest sum of the squared angles between the nodes of the
            /// two loops that face each other.
            /// </summary>
            public void TurnTo(LoopNodes other)
            {
                int n = Count;
                int bestShift = 0;
                double bestSum = double.MaxValue;
                for (int shift = 0; shift < n; shift++)
                {
                    double sum = 0;
                    for (int k = 0; k < n && sum < bestSum; k++)
                        sum += Math.Pow(Wrap(_angles[(k + shift) % n] - other._angles[k]), 2);
                    if (sum < bestSum)
                    {
                        bestSum = sum;
                        bestShift = shift;
                    }
                }
                if (bestShift == 0) return;
                _tags = Enumerable.Range(0, n).Select(k => _tags[(k + bestShift) % n]).ToArray();
                _edgeIds = Enumerable.Range(0, n).Select(k => _edgeIds[(k + bestShift) % n]).ToArray();
                _angles = Enumerable.Range(0, n).Select(k => _angles[(k + bestShift) % n]).ToArray();
                _fixed = Enumerable.Range(0, n).Select(k => _fixed[(k + bestShift) % n]).ToArray();
            }
            /// <summary>
            /// Moves the nodes that are not fixed to the given angles, on their edges. Returns the edges of the nodes moved.
            /// </summary>
            public HashSet<int> Move(double[] angles, Func<double, double, double[]> getPoint)
            {
                HashSet<int> movedEdgeIds = new HashSet<int>();
                for (int k = 0; k < Count; k++)
                {
                    if (_fixed[k] || Math.Abs(Wrap(angles[k] - _angles[k])) <= AngleTolerance) continue;
                    double[] point = getPoint(_radius, angles[k]);
                    Gmsh.Model.GetParametrization(1, _edgeIds[k], point, out double[] parameters);
                    if (parameters.Length != 1) continue;
                    Gmsh.Model.GetValue(1, _edgeIds[k], parameters, out double[] onCurve);
                    if (onCurve.Length != 3 || GetDistance(onCurve, point) > CircleTolerance * _radius) continue;
                    Gmsh.Model.Mesh.SetNode(_tags[k], onCurve, parameters);
                    _angles[k] = angles[k];
                    movedEdgeIds.Add(_edgeIds[k]);
                }
                return movedEdgeIds;
            }
        }
    }
}
