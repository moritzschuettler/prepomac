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
using CaeMesh.Sweep;
using GmshCommon;

namespace CaeMesh
{
    /// <summary>
    /// Lays one row of quads along the boundary loops of a face gmsh meshed free, so that every element touching an
    /// edge of the face is a quad with a side on it. The nodes on the edges of the face and their numbers stay as they
    /// are; only inner nodes are added. The mesh gmsh made is pillowed (Insert): every node of a loop gets a copy a
    /// short step into the face, which the elements of the node take over, and every segment of the loop is joined to
    /// the copies of its nodes by a quad. A corner turning less than CornerMergeMaxAngleDeg in one quad keeps one quad:
    /// the nodes beside it share one copy; a corner turning more than FanMinAngleDeg into the face fans out into three
    /// quads. The inner nodes and the copies are then smoothed on the surface (GmshQuadSurface.Smooth), which grows the
    /// row to the size of the elements beside it and shrinks the free mesh inside it. The edges inside the face are cut
    /// open first (GmshQuadMesher.CutAlongEmbeddedEdges), so that each of their sides is a loop of its own. A node gets
    /// no copy, and the row is left out beside it, where the face turns sharper than MinCornerAngleDeg or wider than
    /// MaxCornerAngleDeg (the free end of an edge inside the face), where a seam leaves the loop, and where the face is
    /// one element thin: an element of the node reaches a node of the boundary that is not one of its next ones along
    /// its loop. A segment with one node left out gets a triangle, one with both none. Straighten then squares the rows
    /// of the final mesh to the boundary, and Lay keeps them only where the worst corner of the face stays above
    /// LaidMinScaledJacobian and LaidWorstCornerShare of that of the free mesh, or above that of the free mesh when it
    /// is lower. Under Irregular a changed mesh must earn its place against the original one of the face
    /// (EarnsItsPlace). The elements are read turned one way round (TurnOneWay), so that the rows do not follow the
    /// way the loop of the face is listed.
    /// </summary>
    public static class GmshBoundaryRows
    {
        // Variables                                                                                                                
        public const double MinCornerAngleDeg = 50;
        public const double MaxCornerAngleDeg = 300;
        public const double MinScaledJacobian = 0.3;
        private const double StartThicknessShare = 0.25;
        private const double StartClearanceShare = 0.5;
        private const int NumOfPlacementAttempts = 4;
        private const int NumOfLoopNeighbours = 2;
        private const int NumOfSmoothingSweeps = 100;
        private const int NumOfEvenOutPasses = 2;
        private const double StraightenedShare = 0.9;
        private const double StraightenedMinScaledJacobian = 0.6;
        private const int NumOfLayRounds = 4;
        public const double CornerMergeMaxAngleDeg = 135;
        public const double FanMinAngleDeg = 225;
        public const double LaidMinScaledJacobian = 0.45;
        private const double LaidWorstCornerShare = 0.8;
        private const double EarnedMinScaledJacobian = 0.5;
        private const double EarnedWorstCornerShare = 0.9;
        private const int NumOfLeftOutRings = 2;
        public const double SideCornerTurnDeg = 30;
        private const double SideTipTurnDeg = 90;
        private const int RegularValence = 4;
        private const double BoundaryWeight = 100;
        private const double FirstRowWeight = 10;
        private const double HalfwayTolerance = 0.1;
        private const int NumOfTidyRows = 2;
        private const int NumOfSmoothedRings = 2;
        private const int NumOfJoinedRings = 4;
        public const int MaxFaceTries = 400;
        private const int MaxNumOfWholeFaceElements = 3000;
        private const int FaceTries = 40;
        private const int TriesPerBrokenNode = 6;
        private const double MaxLaidAspect = 10;
        private const double LaidAspectShare = 2;
        private const double WindingMinAreaShare = 1E-6;
        private const double WindingAxisShare = 1E-3;
        // Whether a changed mesh must keep the worst corner of the original one (HoldWorstCorner)
        [ThreadStatic] private static bool _worstCornerHeld;


        /// <summary>
        /// The mesh of a face as the rows see it: the fixed nodes - on the edges of the face, cut open along the edges
        /// inside it - followed by the inner ones, its elements, the loops of its boundary with the face on their left
        /// and those of them that get rows.
        /// </summary>
        private class RowFace
        {
            public int SurfaceId;
            public List<IntPtr> NodeTags;
            public int NumOfFixedNodes;
            public double[][] Xyz;
            public double[][] Uv;
            public int[][] Elements;
            public bool Reversed;
            public List<int>[] NodeElements;
            public List<List<int>> Loops;
            public List<int> RowLoops;
            public Dictionary<int, int> NodeLoop;
            public Dictionary<int, int> NodePosition;
            public HashSet<IntPtr> SeamTags;
            public HashSet<IntPtr> VertexTags;
            public double[][] Normals;
            public double Orientation;
        }


        /// <summary>
        /// A corner of a loop that turns into the face and fans out: the elements around it on either side of its edge
        /// into the face to the far node, and the ways into the face square to the segments before and after it, along
        /// which its two copies go.
        /// </summary>
        private class RowFan
        {
            public List<int> FirstElements;
            public List<int> SecondElements;
            public int Far;
            public double[] FirstWay;
            public double[] SecondWay;
            public int FirstCopy;
            public int SecondCopy;
        }


        // Methods                                                                                                                  
        /// <summary>
        /// Lays the rows the setting asks for on the face of the gmsh surface (Insert), after turning edges of the free
        /// mesh so that the copies of the boundary nodes come out regular (PrepareValences), joins the triangles at
        /// their ends into quads under the quad-dominant recombination on a patch around them (JoinRowEndTriangles),
        /// squares them to the boundary (Straighten), puts the corners back into one quad (KeepCornersInOneQuad) and
        /// turns edges once more to move the irregular nodes the cleanup left at the boundary a row in
        /// (PushIrregularNodesInward). The face keeps the rows only when nothing folds and its worst corner does not
        /// fall below LaidMinScaledJacobian and LaidWorstCornerShare of the worst one of the free mesh, or below that
        /// one when it is lower; otherwise the free mesh is put back, the nodes of the loops within NumOfLeftOutRings
        /// rings of elements of each element whose worst corner is lower get no copy, and the rows are laid again, at
        /// most NumOfLayRounds times. Rows Insert refuses for their worst corners are laid again in the same way
        /// without the nodes near those. Under Irregular the nodes of the regular sides of the free mesh
        /// (GetRegularSideTags) get no copy and are not squared; when the rows break the boundary rule at a side that
        /// kept it, the free mesh is put back and the rows are laid again with that side among them; the rows are
        /// kept only when the mesh earns its place against the free one (EarnsItsPlace), whose floor of the worst
        /// corner (GetEarnedFloor) then stands for the one above, and are otherwise laid once more along every side.
        /// Returns whether the face has rows; reason, when it has none for that, why.
        /// </summary>
        public static bool Lay(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, bool quads, bool triangles,
                               bool quadDominant, out string reason)
        {
            if (boundaryLayer != GmshBoundaryLayerEnum.Irregular)
                return Lay(surfaceId, boundaryLayer, quads, triangles, quadDominant, null, null, null, out reason);
            RowFace original;
            if (!TryReadFace(surfaceId, boundaryLayer, out original, out reason)) return false;
            try
            {
                return LayIrregular(original, quads, triangles, quadDominant, out reason);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Write(original, original.Elements, original.Xyz, original.Uv, quads);
                throw;
            }
        }
        /// <summary>
        /// Lays the rows of Irregular on the face read as original, which is put back whenever they are not kept.
        /// </summary>
        private static bool LayIrregular(RowFace original, bool quads, bool triangles, bool quadDominant,
                                         out string reason)
        {
            int surfaceId = original.SurfaceId;
            GmshBoundaryLayerEnum boundaryLayer = GmshBoundaryLayerEnum.Irregular;
            SetBudget(GetViolationCount(original));
            int numOfFolded;
            double floor = GetEarnedFloor(GmshQuadSurface.Judge(surfaceId, original.Xyz, original.Uv,
                                                                original.Elements, null, out numOfFolded));
            List<HashSet<IntPtr>> cleanSides = GetCleanSides(original);
            HashSet<IntPtr> rowedTags = new HashSet<IntPtr>();
            for (int attempt = 0; attempt <= cleanSides.Count; attempt++)
            {
                if (!Lay(surfaceId, boundaryLayer, quads, triangles, quadDominant, null, rowedTags, floor, out reason))
                    return false;
                RowFace laid;
                if (!TryReadFace(surfaceId, boundaryLayer, out laid, out reason))
                {
                    Write(original, original.Elements, original.Xyz, original.Uv, quads);
                    reason = "its mesh with the rows cannot be read back" + (reason == null ? "" : " - " + reason);
                    return false;
                }
                List<HashSet<IntPtr>> laidCleanSides = GetCleanSides(laid);
                List<HashSet<IntPtr>> broken = cleanSides.Where(side => !side.IsSubsetOf(rowedTags) &&
                                                                         !laidCleanSides.Any(side.SetEquals))
                                                         .ToList();
                if (broken.Count == 0)
                {
                    // Rows that do not earn their place are not kept; they are laid once more along every side first
                    if (EarnsItsPlace(original, laid, out reason)) return true;
                    Write(original, original.Elements, original.Xyz, original.Uv, quads);
                    List<HashSet<IntPtr>> unrowed = cleanSides.Where(side => !side.IsSubsetOf(rowedTags)).ToList();
                    if (unrowed.Count == 0) return false;
                    foreach (var side in unrowed) rowedTags.UnionWith(side);
                    continue;
                }
                Write(original, original.Elements, original.Xyz, original.Uv, quads);
                foreach (var side in broken) rowedTags.UnionWith(side);
            }
            reason = "the rows break the boundary rule at sides that keep it however they are laid";
            return false;
        }
        /// <summary>
        /// Holds the worst corner of the original mesh as the floor of a changed one (GetEarnedFloor) until it is
        /// released: a sweep source is swept through every layer, and its worst corner is that of its elements.
        /// </summary>
        public static void HoldWorstCorner(bool held)
        {
            _worstCornerHeld = held;
        }
        /// <summary>
        /// The lowest worst corner the mesh of a face Irregular changed may have: EarnedWorstCornerShare of that of
        /// its original mesh and EarnedMinScaledJacobian, or that of its original mesh when it is lower or held.
        /// </summary>
        private static double GetEarnedFloor(double originalWorst)
        {
            if (_worstCornerHeld) return originalWorst;
            return Math.Min(originalWorst,
                            Math.Max(EarnedMinScaledJacobian, EarnedWorstCornerShare * originalWorst));
        }
        /// <summary>
        /// Whether the mesh Irregular changed a face to may take the place of its original one, as gmsh or the
        /// structured mesher left it, however many times it was changed in between: nothing folds, its worst corner
        /// (GmshQuadSurface.Judge) is not below the floor of the original one (GetEarnedFloor) and, when that corner is
        /// lower than the original one or elements were added, fewer of its nodes break the boundary rule
        /// (GetViolationCount) than did. A mesh that cannot be judged does not; reason says what failed.
        /// </summary>
        private static bool EarnsItsPlace(RowFace original, RowFace changed, out string reason)
        {
            reason = null;
            int numOfFolded;
            double originalWorst = GmshQuadSurface.Judge(original.SurfaceId, original.Xyz, original.Uv,
                                                         original.Elements, null, out numOfFolded);
            double worst = GmshQuadSurface.Judge(changed.SurfaceId, changed.Xyz, changed.Uv, changed.Elements, null,
                                                 out numOfFolded);
            double floor = GetEarnedFloor(originalWorst);
            if (numOfFolded > 0 || double.IsNaN(worst) || double.IsNaN(originalWorst))
            {
                reason = numOfFolded > 0 ? numOfFolded + " of its elements would fold" :
                                           "its worst corner cannot be measured";
                return false;
            }
            if (worst < floor)
            {
                reason = "its worst corner would fall from the scaled Jacobian " + GetFallText(originalWorst, worst) +
                         ", below the " + Math.Round(floor, 3) + " it may fall to";
                return false;
            }
            int numOfOriginalBreaks = GetViolationCount(original);
            int numOfBreaks = GetViolationCount(changed);
            bool added = changed.Elements.Length > original.Elements.Length;
            if ((worst < originalWorst || added) && numOfBreaks >= numOfOriginalBreaks)
            {
                reason = numOfBreaks + " of its nodes would break the boundary rule, no fewer than the " +
                         numOfOriginalBreaks + " that do, " +
                         (added ? "with " + (changed.Elements.Length - original.Elements.Length) + " elements more" :
                                  "with its worst corner falling from the scaled Jacobian " +
                                  GetFallText(originalWorst, worst));
                return false;
            }
            return true;
        }
        /// <summary>
        /// The two values as 'from to', rounded to three digits or to as many more as tell them apart.
        /// </summary>
        private static string GetFallText(double from, double to)
        {
            int digits = 3;
            while (digits < 15 && from != to && Math.Round(from, digits) == Math.Round(to, digits)) digits++;
            return Math.Round(from, digits) + " to " + Math.Round(to, digits);
        }
        /// <summary>
        /// Lays the rows as above, the nodes of keptTags getting no copy and kept as they are, like the regular sides
        /// under Irregular, and the sides whose nodes are all among rowedTags counted as irregular. The worst corner
        /// may fall to earnedFloor, when given, in place of the floor of LaidMinScaledJacobian and
        /// LaidWorstCornerShare.
        /// </summary>
        private static bool Lay(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, bool quads, bool triangles,
                                bool quadDominant, IEnumerable<IntPtr> keptTags, HashSet<IntPtr> rowedTags,
                                double? earnedFloor, out string reason)
        {
            RowFace original;
            if (!TryReadFace(surfaceId, boundaryLayer, out original, out reason)) return false;
            int numOfFolded;
            double originalWorst = GmshQuadSurface.Judge(surfaceId, original.Xyz, original.Uv, original.Elements, null,
                                                         out numOfFolded);
            HashSet<IntPtr> regularTags = boundaryLayer == GmshBoundaryLayerEnum.Irregular ?
                                          GetRegularSideTags(original, rowedTags) : new HashSet<IntPtr>();
            if (keptTags != null) regularTags.UnionWith(keptTags);
            HashSet<IntPtr> leftOutTags = new HashSet<IntPtr>(regularTags);
            double floor = earnedFloor ?? Math.Min(originalWorst, Math.Max(LaidMinScaledJacobian,
                                                                           LaidWorstCornerShare * originalWorst));
            double worst = originalWorst;
            string refusal = null;
            double originalAspect = GetWorstAspect(original);
            int originalTriangles = original.Elements.Count(element => element.Length == 3);
            bool thin = false;
            bool mergeCorners = true;
            int round = 0;
            HashSet<IntPtr> badTags = new HashSet<IntPtr>();
            while (round < NumOfLayRounds)
            {
                if (!Insert(surfaceId, boundaryLayer, quads, triangles, mergeCorners, leftOutTags, badTags, out _,
                            out reason))
                {
                    if (reason == null)
                    {
                        if (round == 0) return false;
                        break;
                    }
                    // Rows refused with the corners merged are laid once more without
                    if (mergeCorners)
                    {
                        mergeCorners = false;
                        continue;
                    }
                    int numOfLeftOutTags = leftOutTags.Count;
                    leftOutTags.UnionWith(badTags);
                    if (leftOutTags.Count == numOfLeftOutTags || ++round == NumOfLayRounds) return false;
                    continue;
                }
                RowFace laid = null;
                try
                {
                    if (quadDominant) JoinRowEndTriangles(surfaceId, boundaryLayer, quads);
                    Straighten(surfaceId, boundaryLayer, quads, regularTags);
                    KeepCornersInOneQuad(surfaceId, boundaryLayer, quads);
                    PushIrregularNodesInward(surfaceId, boundaryLayer, quads);
                    if (TryReadFace(surfaceId, boundaryLayer, out laid, out reason))
                    {
                        worst = GmshQuadSurface.Judge(surfaceId, laid.Xyz, laid.Uv, laid.Elements, null,
                                                      out numOfFolded);
                        // No triangle the free mesh did not have
                        if (laid.Elements.Count(element => element.Length == 3) > originalTriangles)
                            worst = double.NegativeInfinity;
                        if (numOfFolded == 0 && worst >= floor &&
                            GetWorstAspect(laid) <= Math.Max(MaxLaidAspect, LaidAspectShare * originalAspect))
                            return true;
                        if (numOfFolded == 0 && worst >= floor) thin = true;
                        refusal = double.IsNegativeInfinity(worst) ?
                                  "the triangles its rows end in cannot all be joined into quads" :
                                  numOfFolded > 0 ? numOfFolded + " of its elements fold with the rows" :
                                  "the rows would lower its worst corner from the scaled Jacobian " +
                                  GetFallText(originalWorst, worst) + ", below the " + Math.Round(floor, 3) +
                                  " it may fall to";
                    }
                    else refusal = "its mesh with the rows cannot be read back" + (reason == null ? "" : " - " + reason);
                }
                finally
                {
                    if (laid == null || numOfFolded > 0 || worst < floor || thin)
                        Write(original, original.Elements, original.Xyz, original.Uv, quads);
                }
                if (thin)
                {
                    reason = "its rows would make a quad " + Math.Round(GetWorstAspect(laid), 1) +
                             " times as long as wide, more than " + MaxLaidAspect + " and " + LaidAspectShare +
                             " times the free mesh's";
                    return false;
                }
                if (laid == null || !AddLeftOutTags(laid, floor, leftOutTags)) break;
                round++;
            }
            reason = refusal;
            return false;
        }
        /// <summary>
        /// Turns edges of the free mesh of the face before the rows are laid (GmshBoundaryValences), so that every node
        /// of a loop that gets rows lies in max(1, round(angle / 90 degrees)) elements, the angle its elements fill
        /// around it: the copies of the nodes on a smooth edge then lie in four elements. With the corners merged, the
        /// node across from a corner turning less than CornerMergeMaxAngleDeg in one quad is to lie in three, so that
        /// it becomes the shared copy of the corner and lies in four with the rows. The nodes of the loops that get no
        /// rows or no copy, of seams and fixed inside the face keep their elements. The face is updated in place.
        /// </summary>
        private static void PrepareValences(RowFace face, HashSet<IntPtr> leftOutTags, bool mergeCorners)
        {
            int numOfNodes = face.NodeTags.Count;
            HashSet<int> rowNodes = new HashSet<int>(face.RowLoops.SelectMany(l => face.Loops[l])
                                                         .Where(node => !leftOutTags.Contains(face.NodeTags[node])));
            HashSet<int> frozen = GetFrozenNodes(face, rowNodes);
            int[] ideals = Enumerable.Repeat(RegularValence, numOfNodes).ToArray();
            double[] weights = Enumerable.Repeat(1.0, numOfNodes).ToArray();
            foreach (var node in rowNodes)
            {
                ideals[node] = GetIdealCount(node, face);
                weights[node] = BoundaryWeight;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                if (mergeCorners)
                {
                    foreach (var node in rowNodes)
                    {
                        List<int> nodeElements = face.NodeElements[node];
                        if (nodeElements.Count != 1 || face.Elements[nodeElements[0]].Length != 4 ||
                            GetFanAngleDeg(node, face) > CornerMergeMaxAngleDeg) continue;
                        int[] element = face.Elements[nodeElements[0]];
                        int far = element[(Array.IndexOf(element, node) + 2) % 4];
                        if (far < face.NumOfFixedNodes || frozen.Contains(far)) continue;
                        ideals[far] = RegularValence - 1;
                        weights[far] = FirstRowWeight;
                    }
                }
                if (GmshBoundaryValences.Improve(face.SurfaceId, face.Elements, face.Xyz, face.Uv, face.Normals,
                                                 face.Orientation, face.NumOfFixedNodes, ideals, weights,
                                                 new HashSet<int>(face.NodeLoop.Keys), frozen) == 0) break;
                face.NodeElements = GmshBoundaryValences.GetNodeElements(face.Elements, numOfNodes);
            }
        }
        /// <summary>
        /// Turns edges of the final mesh of the face (GmshBoundaryValences) so that the nodes of its loops that get
        /// rows lie in max(1, round(angle / 90 degrees)) elements and the inner nodes of the elements at them in four,
        /// the irregular ones moving a row in. The result is kept like that of Straighten. Returns whether an edge
        /// turned.
        /// </summary>
        private static bool PushIrregularNodesInward(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, bool quads)
        {
            RowFace face;
            string reason;
            if (!TryReadFace(surfaceId, boundaryLayer, out face, out reason)) return false;
            int numOfNodes = face.NodeTags.Count;
            HashSet<int> rowNodes = new HashSet<int>(face.RowLoops.SelectMany(l => face.Loops[l]));
            HashSet<int> frozen = GetFrozenNodes(face, rowNodes);
            int[] ideals = Enumerable.Repeat(RegularValence, numOfNodes).ToArray();
            double[] weights = Enumerable.Repeat(1.0, numOfNodes).ToArray();
            foreach (var node in rowNodes)
            {
                ideals[node] = GetIdealCount(node, face);
                weights[node] = BoundaryWeight;
                foreach (var e in face.NodeElements[node])
                {
                    foreach (var other in face.Elements[e])
                    {
                        if (!face.NodeLoop.ContainsKey(other)) weights[other] = FirstRowWeight;
                    }
                }
            }
            int numOfFolded;
            double before = GmshQuadSurface.Judge(surfaceId, face.Xyz, face.Uv, face.Elements, null, out numOfFolded);
            int[][] elements = face.Elements.Select(element => (int[])element.Clone()).ToArray();
            double[][] xyz = face.Xyz.Select(point => (double[])point.Clone()).ToArray();
            double[][] uv = face.Uv.Select(point => (double[])point.Clone()).ToArray();
            double[][] normals = face.Normals.Select(normal => normal == null ? null : (double[])normal.Clone())
                                             .ToArray();
            if (GmshBoundaryValences.Improve(surfaceId, elements, xyz, uv, normals, face.Orientation,
                                             face.NumOfFixedNodes, ideals, weights,
                                             new HashSet<int>(face.NodeLoop.Keys), frozen) == 0) return false;
            double after = GmshQuadSurface.Judge(surfaceId, xyz, uv, elements, null, out numOfFolded);
            double floor = Math.Max(Math.Min(before, MinScaledJacobian), StraightenedShare * before);
            if (numOfFolded > 0 || after < floor) return false;
            Write(face, elements, xyz, uv, quads);
            return true;
        }
        /// <summary>
        /// Brings the mesh of a face laid structured - submapped, transfinite, a patch, a lens, a ring - to the
        /// boundary rule by turning edges (GmshBoundaryValences), the mesh as laid being the baseline: every node of a
        /// loop lies in max(1, round(angle / 90 degrees)) elements, the angle the elements fill around it, and every
        /// other node of the elements of the nodes of the loops in four. A face that already keeps the rule is left as
        /// it is. The sides - a loop between two corners (IsSideCorner), or a whole loop without one - with nodes that
        /// break it are treated; the result is kept only when none of them breaks it any more, no other side breaks it
        /// more than before, it adds no more irregular inner nodes than it puts nodes at the edges right
        /// (AddsIrregularNodes) and the mesh earns its place against the one as laid (EarnsItsPlace), which is put back
        /// otherwise. When the turns cannot clear every treated side, they are made once more with the sides they
        /// could not clear left as they are. Returns whether the mesh changed; reason, when it did not for a side that
        /// breaks the rule, why.
        /// </summary>
        public static bool Tidy(int surfaceId, bool quads, bool triangles, bool quadDominant, out string reason)
        {
            RowFace face;
            // A face the rows cannot read, as one with a degenerate edge, is left as laid without a word
            if (!TryReadFace(surfaceId, GmshBoundaryLayerEnum.All, out face, out reason))
            {
                reason = null;
                return false;
            }
            try
            {
                return Tidy(face, quads, triangles, quadDominant, out reason);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Write(face, face.Elements, face.Xyz, face.Uv, quads);
                throw;
            }
        }
        /// <summary>
        /// Tidy on the face as read.
        /// </summary>
        private static bool Tidy(RowFace face, bool quads, bool triangles, bool quadDominant, out string reason)
        {
            reason = null;
            int surfaceId = face.SurfaceId;
            int numOfNodes = face.NodeTags.Count;
            HashSet<int> loopNodes = new HashSet<int>(face.NodeLoop.Keys);
            int[] ideals = Enumerable.Repeat(RegularValence, numOfNodes).ToArray();
            foreach (var node in loopNodes) ideals[node] = GetIdealCount(node, face);
            List<List<int>> sides = GetSides(face);
            int[] before = GetSideViolations(face, face.Elements, sides, ideals);
            if (before.All(count => count == 0)) return false;
            SetBudget(before.Sum());
            int numOfFolded;
            double laidWorst = GmshQuadSurface.Judge(surfaceId, face.Xyz, face.Uv, face.Elements, null,
                                                     out numOfFolded);
            double floor = GetEarnedFloor(laidWorst);
            HashSet<int> treated = new HashSet<int>(Enumerable.Range(0, sides.Count).Where(s => before[s] > 0));
            int[] after = null;
            for (int attempt = 0; attempt < 2 && treated.Count > 0; attempt++)
            {
                // The nodes of the sides not treated and of their elements keep their elements
                HashSet<int> frozen = GetFrozenNodes(face, loopNodes);
                for (int s = 0; s < sides.Count; s++)
                {
                    if (treated.Contains(s)) continue;
                    foreach (var node in sides[s])
                    {
                        frozen.Add(node);
                        foreach (var e in face.NodeElements[node]) frozen.UnionWith(face.Elements[e]);
                    }
                }
                double[] weights = Enumerable.Repeat(1.0, numOfNodes).ToArray();
                foreach (var node in loopNodes)
                {
                    weights[node] = BoundaryWeight;
                    foreach (var e in face.NodeElements[node])
                    {
                        foreach (var other in face.Elements[e])
                        {
                            if (!loopNodes.Contains(other)) weights[other] = FirstRowWeight;
                        }
                    }
                }
                int[][] elements = face.Elements.Select(element => (int[])element.Clone()).ToArray();
                double[][] xyz = face.Xyz.Select(point => (double[])point.Clone()).ToArray();
                double[][] uv = face.Uv.Select(point => (double[])point.Clone()).ToArray();
                double[][] normals = face.Normals.Select(normal => normal == null ? null : (double[])normal.Clone())
                                                 .ToArray();
                if (GmshBoundaryValences.Improve(surfaceId, elements, xyz, uv, normals, face.Orientation,
                                                 face.NumOfFixedNodes, ideals, weights, loopNodes, frozen,
                                                 floor) == 0) break;
                after = GetSideViolations(face, elements, sides, ideals);
                double worst = GmshQuadSurface.Judge(surfaceId, xyz, uv, elements, null, out numOfFolded);
                bool cleared = treated.All(s => after[s] == 0);
                bool kept = Enumerable.Range(0, sides.Count).All(s => treated.Contains(s) || after[s] <= before[s]);
                bool trailing = cleared && kept && AddsIrregularNodes(face, face.Elements, face, elements, ideals);
                if (cleared && kept && numOfFolded == 0 && worst >= floor && !trailing)
                {
                    Write(face, elements, xyz, uv, quads);
                    return KeepsEarnedOrRestores(face, quads, out reason);
                }
                if (trailing)
                {
                    reason = "the turns of edges that clear its sides would leave more irregular nodes inside than " +
                             "nodes at its edges they put right";
                    return false;
                }
                if (numOfFolded > 0 || worst < floor || !kept) break;
                treated.RemoveWhere(s => after[s] > 0);
            }
            int[] left = after ?? before;
            // A loop without a corner the turns cannot clear gets a row all round, which has no ends, and a second one
            // when a node of it in another number of elements leaves its copy off the rule
            List<int> closed = Enumerable.Range(0, sides.Count)
                                         .Where(s => before[s] > 0 && left[s] > 0 &&
                                                     face.Loops.Any(loop => loop.Count == sides[s].Count &&
                                                                            loop[0] == sides[s][0])).ToList();
            if (closed.Count > 0)
            {
                HashSet<int> rowed = new HashSet<int>(closed.SelectMany(s => sides[s]));
                List<IntPtr> keptTags = loopNodes.Where(node => !rowed.Contains(node))
                                                 .Select(node => face.NodeTags[node]).ToList();
                string rowReason = null;
                int numOfLeft = -1;
                for (int row = 0; row < NumOfTidyRows; row++)
                {
                    if (!Lay(surfaceId, GmshBoundaryLayerEnum.All, quads, triangles, quadDominant, keptTags, null,
                             floor, out rowReason))
                    {
                        rowReason = rowReason ?? "it gets none";
                        break;
                    }
                    RowFace laid;
                    string laidReason;
                    if (!TryReadFace(surfaceId, GmshBoundaryLayerEnum.All, out laid, out laidReason))
                    {
                        rowReason = "its mesh with the rows cannot be read back";
                        break;
                    }
                    int[] laidIdeals = Enumerable.Repeat(RegularValence, laid.NodeTags.Count).ToArray();
                    foreach (var node in laid.NodeLoop.Keys) laidIdeals[node] = GetIdealCount(node, laid);
                    List<List<int>> laidSides = GetSides(laid);
                    int[] rowedAfter = GetSideViolations(laid, laid.Elements, laidSides, laidIdeals);
                    // The sides keep their order, their nodes the fixed ones they were
                    if (laidSides.Count != sides.Count ||
                        Enumerable.Range(0, sides.Count).Any(s => !closed.Contains(s) && rowedAfter[s] > left[s]))
                    {
                        rowReason = "the rows break the rule at another side";
                        break;
                    }
                    numOfLeft = closed.Sum(s => rowedAfter[s]);
                    if (numOfLeft == 0)
                    {
                        if (AddsIrregularNodes(face, face.Elements, laid, laid.Elements, null))
                            rowReason = "the rows leave more irregular nodes inside than nodes at its edges they put " +
                                        "right";
                        else if (EarnsItsPlace(face, laid, out rowReason)) return true;
                        break;
                    }
                }
                Write(face, face.Elements, face.Xyz, face.Uv, quads);
                reason = "a loop without a corner keeps nodes off the boundary rule after the turns of edges, and " +
                         (numOfLeft > 0 && rowReason == null ? NumOfTidyRows + " rows all round leave " + numOfLeft :
                                                               "a row all round is refused - " + rowReason);
                return false;
            }
            reason = "the turns of edges cannot clear " +
                     Enumerable.Range(0, sides.Count).Count(s => before[s] > 0 && left[s] > 0) + " of its " +
                     before.Count(count => count > 0) + " sides with nodes off the boundary rule";
            return false;
        }
        /// <summary>
        /// Whether the mesh the face has now, read back from gmsh, earns its place against the original one
        /// (EarnsItsPlace), which is put back when it does not or cannot be read.
        /// </summary>
        private static bool KeepsEarnedOrRestores(RowFace original, bool quads, out string reason)
        {
            bool earned = false;
            try
            {
                RowFace changed;
                if (TryReadFace(original.SurfaceId, GmshBoundaryLayerEnum.All, out changed, out reason))
                    earned = EarnsItsPlace(original, changed, out reason);
                else reason = "its changed mesh cannot be read back" + (reason == null ? "" : " - " + reason);
            }
            finally
            {
                if (!earned) Write(original, original.Elements, original.Xyz, original.Uv, quads);
            }
            return earned;
        }
        /// <summary>
        /// The number of nodes of the face that break the boundary rule (GetSideViolations), each counted once.
        /// </summary>
        private static int GetViolationCount(RowFace face)
        {
            int[] ideals = Enumerable.Repeat(RegularValence, face.NodeTags.Count).ToArray();
            foreach (var node in face.NodeLoop.Keys) ideals[node] = GetIdealCount(node, face);
            List<int> whole = face.Loops.SelectMany(loop => loop).ToList();
            return GetSideViolations(face, face.Elements, new List<List<int>> { whole }, ideals)[0];
        }
        /// <summary>
        /// The largest ratio of the longest to the shortest side of a quad of the face.
        /// </summary>
        private static double GetWorstAspect(RowFace face)
        {
            double worst = 1;
            foreach (var element in face.Elements.Where(element => element.Length == 4))
            {
                double[] lengths = Enumerable.Range(0, 4).Select(k => GetDistance(face.Xyz[element[k]],
                                                                                  face.Xyz[element[(k + 1) % 4]]))
                                             .ToArray();
                if (lengths.Min() > 0) worst = Math.Max(worst, lengths.Max() / lengths.Min());
            }
            return worst;
        }
        /// <summary>
        /// The tags of the nodes of each side of the face (GetSides) that keeps the boundary rule.
        /// </summary>
        private static List<HashSet<IntPtr>> GetCleanSides(RowFace face)
        {
            int[] ideals = Enumerable.Repeat(RegularValence, face.NodeTags.Count).ToArray();
            foreach (var node in face.NodeLoop.Keys) ideals[node] = GetIdealCount(node, face);
            List<List<int>> sides = GetSides(face);
            int[] violations = GetSideViolations(face, face.Elements, sides, ideals);
            return Enumerable.Range(0, sides.Count).Where(s => violations[s] == 0)
                             .Select(s => new HashSet<IntPtr>(sides[s].Select(node => face.NodeTags[node]))).ToList();
        }
        /// <summary>
        /// Joins the triangles the rows end in into quads by the cleanup of quad meshes (QuadCleanup) on a patch of the
        /// face alone: the triangles and NumOfJoinedRings rings of elements around them, the nodes on the edge of the
        /// patch and the fixed nodes of the face held, the free ones moved on the surface. The patch is kept only when
        /// the cleanup joins every triangle and no element folds; the cleanup moves the nodes on the tangent planes of
        /// the surface and they are put onto it once, after. Otherwise the patch grows to twice the rings and then to
        /// the whole face, a face of more than MaxNumOfWholeFaceElements elements left out, while the patch is larger
        /// than the one before. A patch with a part of an odd number of triangles is not cleaned (HasOddPart).
        /// A face whose triangles are left keeps its free mesh (Lay). Returns whether the face has no triangle left.
        /// </summary>
        private static bool JoinRowEndTriangles(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, bool quads)
        {
            RowFace face;
            string reason;
            if (!TryReadFace(surfaceId, boundaryLayer, out face, out reason)) return false;
            List<int> triangles = Enumerable.Range(0, face.Elements.Length).Where(e => face.Elements[e].Length == 3)
                                            .ToList();
            if (triangles.Count == 0) return true;
            // The patch grows when the cleanup cannot join every triangle in it, up to the whole face
            int numOfTriedElements = 0;
            foreach (var numOfRings in new int[] { NumOfJoinedRings, 2 * NumOfJoinedRings, int.MaxValue })
            {
                if (numOfRings == int.MaxValue && face.Elements.Length > MaxNumOfWholeFaceElements) return false;
                if (TryJoinTriangles(surfaceId, face, triangles, quads, numOfRings, ref numOfTriedElements))
                    return true;
            }
            return false;
        }
        /// <summary>
        /// Whether a part of the patch - its elements joined through the edges they share - holds an odd number of
        /// triangles, which no cleanup that keeps the edges of the patch can join into quads: the corners of the
        /// elements of a part, three for a triangle and four for a quad, count every inner edge twice and every edge on
        /// its boundary once, so its triangles and its boundary edges are both odd or both even in number, and with its
        /// boundary kept a part of an odd number of triangles keeps one.
        /// </summary>
        private static bool HasOddPart(RowFace face, HashSet<int> patch)
        {
            HashSet<int> reached = new HashSet<int>();
            foreach (var start in patch.OrderBy(e => e))
            {
                if (!reached.Add(start)) continue;
                int numOfTriangles = 0;
                Queue<int> queue = new Queue<int>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int[] element = face.Elements[queue.Dequeue()];
                    if (element.Length == 3) numOfTriangles++;
                    for (int k = 0; k < element.Length; k++)
                    {
                        int a = element[k];
                        int b = element[(k + 1) % element.Length];
                        foreach (var other in face.NodeElements[a])
                        {
                            if (patch.Contains(other) && Array.IndexOf(face.Elements[other], b) >= 0 &&
                                reached.Add(other)) queue.Enqueue(other);
                        }
                    }
                }
                if (numOfTriangles % 2 == 1) return true;
            }
            return false;
        }
        /// <summary>
        /// The cleanup of the patch of JoinRowEndTriangles; returns whether every triangle was joined and the face
        /// written.
        /// </summary>
        private static bool TryJoinTriangles(int surfaceId, RowFace face, List<int> triangles, bool quads,
                                             int numOfRings, ref int numOfTriedElements)
        {
            // The patch: the triangles and the rings of elements around them
            HashSet<int> patch = new HashSet<int>(triangles);
            for (int ring = 0; ring < numOfRings && patch.Count < face.Elements.Length; ring++)
            {
                foreach (var e in patch.ToArray())
                {
                    foreach (var node in face.Elements[e]) patch.UnionWith(face.NodeElements[node]);
                }
            }
            // A patch no larger than the one tried before is the same patch
            if (patch.Count <= numOfTriedElements) return false;
            numOfTriedElements = patch.Count;
            if (HasOddPart(face, patch)) return false;
            int[] patchElements = patch.OrderBy(e => e).ToArray();
            int[] nodes = patchElements.SelectMany(e => face.Elements[e]).Distinct().ToArray();
            Dictionary<int, int> local = new Dictionary<int, int>();
            for (int k = 0; k < nodes.Length; k++) local[nodes[k]] = k;
            int[][] elements = patchElements.Select(e => face.Elements[e].Select(node => local[node]).ToArray())
                                            .ToArray();
            // Held: the fixed nodes of the face and the nodes on the edge of the patch
            bool[] fixedNodes = nodes.Select(node => node < face.NumOfFixedNodes ||
                                                     face.SeamTags.Contains(face.NodeTags[node]) ||
                                                     face.NodeElements[node].Any(e => !patch.Contains(e)))
                                     .ToArray();
            double[][] xyz = nodes.Select(node => (double[])face.Xyz[node].Clone()).ToArray();
            double[][] normals = nodes.Select(node => face.Normals[node] == null ? null :
                                                      (double[])face.Normals[node].Clone()).ToArray();
            QuadCleanupResult result;
            try
            {
                // On the tangent planes; the nodes are put onto the surface once, after
                result = QuadCleanup.Clean(xyz, normals, face.Orientation, new GmshTangentSurface(), elements,
                                           fixedNodes, true, true);
            }
            catch (CaeException)
            {
                return false;
            }
            if (result == null || result.NumberOfTriangles > 0 || result.NumberOfFoldedElements > 0) return false;
            // The nodes of the face: those the cleanup dropped out, those it added after the others
            List<double[]> addedXyz = new List<double[]>();
            Dictionary<int, int> added = new Dictionary<int, int>();
            for (int i = nodes.Length; i < result.Points.Length; i++)
            {
                if (!result.IsNodeUsed[i]) continue;
                added[i] = face.NodeTags.Count + addedXyz.Count;
                addedXyz.Add(result.Points[i]);
            }
            HashSet<int> dropped = new HashSet<int>(Enumerable.Range(0, nodes.Length)
                                                              .Where(k => !result.IsNodeUsed[k] && !fixedNodes[k])
                                                              .Select(k => nodes[k]));
            List<int> moved = Enumerable.Range(0, nodes.Length).Where(k => result.IsNodeUsed[k] && !fixedNodes[k])
                                        .ToList();
            // The moved nodes onto the surface by their parameters (GmshQuadSurface.PlaceByParameters), the added
            // ones and those this cannot place by the parameters of their points
            double[][] placedXyz = Enumerable.Range(0, nodes.Length).Select(k => result.Points[k]).ToArray();
            double[][] placedUv = nodes.Select(node => (double[])face.Uv[node].Clone()).ToArray();
            double[][] placedNormals = nodes.Select(node => face.Normals[node]).ToArray();
            List<int> unplaced = GmshQuadSurface.PlaceByParameters(surfaceId, placedXyz, placedUv, placedNormals,
                                                                   moved, face.Xyz.Length == 0 ? null :
                                                                   nodes.Select(node => face.Xyz[node]).ToArray());
            List<double[]> searched = unplaced.Select(k => placedXyz[k]).Concat(addedXyz).ToList();
            double[] flatUv = new double[0];
            double[] flatXyz = new double[0];
            if (searched.Count > 0)
            {
                Gmsh.Model.GetParametrization(2, surfaceId, searched.SelectMany(point => point).ToArray(),
                                              out flatUv);
                if (flatUv == null || flatUv.Length != 2 * searched.Count) return false;
                Gmsh.Model.GetValue(2, surfaceId, flatUv, out flatXyz);
                if (flatXyz == null || flatXyz.Length != 3 * searched.Count) return false;
            }
            for (int i = 0; i < unplaced.Count; i++)
            {
                placedXyz[unplaced[i]] = new double[] { flatXyz[3 * i], flatXyz[3 * i + 1], flatXyz[3 * i + 2] };
                placedUv[unplaced[i]] = new double[] { flatUv[2 * i], flatUv[2 * i + 1] };
            }
            int numOfAll = face.NodeTags.Count + addedXyz.Count;
            double[][] allXyz = new double[numOfAll][];
            double[][] allUv = new double[numOfAll][];
            Array.Copy(face.Xyz, allXyz, face.NodeTags.Count);
            Array.Copy(face.Uv, allUv, face.NodeTags.Count);
            foreach (var k in moved)
            {
                allXyz[nodes[k]] = placedXyz[k];
                allUv[nodes[k]] = placedUv[k];
            }
            for (int i = 0; i < addedXyz.Count; i++)
            {
                int j = unplaced.Count + i;
                allXyz[face.NodeTags.Count + i] = new double[] { flatXyz[3 * j], flatXyz[3 * j + 1],
                                                                 flatXyz[3 * j + 2] };
                allUv[face.NodeTags.Count + i] = new double[] { flatUv[2 * j], flatUv[2 * j + 1] };
            }
            Func<int, int> toFace = i => i < nodes.Length ? nodes[i] : added[i];
            List<int[]> newElements = Enumerable.Range(0, face.Elements.Length).Where(e => !patch.Contains(e))
                                                .Select(e => face.Elements[e]).ToList();
            newElements.AddRange(result.Elements.Select(element => element.Select(toFace).ToArray()));
            // The dropped nodes are taken out and the nodes after them move up
            int[] index = new int[numOfAll];
            int count = 0;
            for (int node = 0; node < numOfAll; node++) index[node] = dropped.Contains(node) ? -1 : count++;
            int[][] keptElements = newElements.Select(element => element.Select(node => index[node]).ToArray())
                                              .ToArray();
            double[][] keptXyz = Enumerable.Range(0, numOfAll).Where(node => index[node] >= 0)
                                           .Select(node => allXyz[node]).ToArray();
            double[][] keptUv = Enumerable.Range(0, numOfAll).Where(node => index[node] >= 0)
                                          .Select(node => allUv[node]).ToArray();
            Write(face, keptElements, keptXyz, keptUv, quads);
            return true;
        }
        /// <summary>
        /// Whether a repair of a structured face adds more irregular inner nodes - not in four elements - than it takes
        /// nodes of the loops in a wrong number of elements away: each of those may become one irregular inner node,
        /// moved in from the edge, but the repair may make no more of them. The meshes before and after are given as
        /// faces and elements; ideals, the numbers of elements of the nodes of the loops, are taken from the face after
        /// when none are given.
        /// </summary>
        private static bool AddsIrregularNodes(RowFace before, int[][] beforeElements, RowFace after,
                                               int[][] afterElements, int[] ideals)
        {
            int beforeWrong;
            int beforeInner;
            int afterWrong;
            int afterInner;
            CountIrregularNodes(before, beforeElements, ideals, out beforeWrong, out beforeInner);
            CountIrregularNodes(after, afterElements, ideals, out afterWrong, out afterInner);
            return afterInner - beforeInner > beforeWrong - afterWrong;
        }
        /// <summary>
        /// The nodes of the loops of the face in another number of elements than ideals (GetIdealCount without ideals),
        /// and its inner nodes not in four elements.
        /// </summary>
        private static void CountIrregularNodes(RowFace face, int[][] elements, int[] ideals, out int numOfWrong,
                                                out int numOfInner)
        {
            List<int>[] nodeElements = GmshBoundaryValences.GetNodeElements(elements, face.NodeTags.Count);
            numOfWrong = 0;
            numOfInner = 0;
            for (int node = 0; node < face.NodeTags.Count; node++)
            {
                if (nodeElements[node] == null) continue;
                int count = nodeElements[node].Count;
                if (face.NodeLoop.ContainsKey(node))
                {
                    int ideal = ideals != null && node < ideals.Length ? ideals[node] : GetIdealCount(node, face);
                    if (count != ideal) numOfWrong++;
                }
                else if (node >= face.NumOfFixedNodes && count != RegularValence) numOfInner++;
            }
        }
        /// <summary>
        /// The sides of the loops: from a corner (IsSideCorner) to the next one, its nodes in order along the loop, or
        /// a whole loop without a corner.
        /// </summary>
        private static List<List<int>> GetSides(RowFace face)
        {
            List<List<int>> sides = new List<List<int>>();
            foreach (var loop in face.Loops)
            {
                int count = loop.Count;
                List<int> corners = Enumerable.Range(0, count).Where(i => IsSideCorner(loop[i], face)).ToList();
                if (corners.Count == 0) sides.Add(loop);
                for (int k = 0; k < corners.Count; k++)
                {
                    int end = k + 1 < corners.Count ? corners[k + 1] : corners[0] + count;
                    sides.Add(Enumerable.Range(corners[k], end - corners[k] + 1).Select(i => loop[i % count])
                                        .ToList());
                }
            }
            return sides;
        }
        /// <summary>
        /// For each side the number of nodes that break the boundary rule with the elements: a node of the side not in
        /// ideals[node] elements, or a node off the loops of an element of a node of the side not in ideals[node].
        /// </summary>
        private static int[] GetSideViolations(RowFace face, int[][] elements, List<List<int>> sides, int[] ideals)
        {
            List<int>[] nodeElements = GmshBoundaryValences.GetNodeElements(elements, face.NodeTags.Count);
            int[] counts = new int[sides.Count];
            for (int s = 0; s < sides.Count; s++)
            {
                HashSet<int> broken = new HashSet<int>();
                foreach (var node in sides[s])
                {
                    if (nodeElements[node] == null) continue;
                    if (nodeElements[node].Count != ideals[node]) broken.Add(node);
                    foreach (var e in nodeElements[node])
                    {
                        foreach (var other in elements[e])
                        {
                            if (face.NodeLoop.ContainsKey(other) || other < face.NumOfFixedNodes) continue;
                            if (nodeElements[other].Count != ideals[other]) broken.Add(other);
                        }
                    }
                }
                counts[s] = broken.Count;
            }
            return counts;
        }
        /// <summary>
        /// Smooths the inner nodes - from numOfFixedNodes on, but the held ones - within NumOfSmoothedRings rings of
        /// elements of the given nodes, on the tangent planes of the surface with one projection after
        /// (GmshQuadSurface.SmoothOnTangents), and on the surface itself (GmshQuadSurface.Smooth) when that does not
        /// hold.
        /// </summary>
        private static void SmoothAround(int surfaceId, double[][] xyz, double[][] uv, int[][] elements,
                                         int numOfFixedNodes, IEnumerable<int> seeds, ICollection<int> held = null)
        {
            List<int>[] nodeElements = GmshBoundaryValences.GetNodeElements(elements, xyz.Length);
            HashSet<int> reached = new HashSet<int>(seeds);
            for (int ring = 0; ring < NumOfSmoothedRings; ring++)
            {
                foreach (var node in reached.ToArray())
                {
                    if (nodeElements[node] == null) continue;
                    foreach (var e in nodeElements[node]) reached.UnionWith(elements[e]);
                }
            }
            int[] freeNodes = reached.Where(node => node >= numOfFixedNodes && (held == null || !held.Contains(node)))
                                     .ToArray();
            if (freeNodes.Length == 0) return;
            int[][] around = freeNodes.SelectMany(node => nodeElements[node] ?? new List<int>()).Distinct()
                                      .Select(e => elements[e]).ToArray();
            if (GmshQuadSurface.SmoothOnTangents(surfaceId, xyz, uv, around, freeNodes, NumOfSmoothingSweeps,
                                                 SubmapFaceDetector.MinScaledJacobian)) return;
            // The nodes of the elements alone, for the smoothing on the surface
            int[] nodes = around.SelectMany(element => element).Distinct().ToArray();
            Dictionary<int, int> index = new Dictionary<int, int>();
            for (int k = 0; k < nodes.Length; k++) index[nodes[k]] = k;
            double[][] localXyz = nodes.Select(node => xyz[node]).ToArray();
            double[][] localUv = nodes.Select(node => uv[node]).ToArray();
            if (!GmshQuadSurface.Smooth(surfaceId, localXyz, localUv,
                                        around.Select(element => element.Select(node => index[node]).ToArray())
                                              .ToArray(),
                                        freeNodes.Select(node => index[node]).ToArray(), null, NumOfSmoothingSweeps,
                                        SubmapFaceDetector.MinScaledJacobian)) return;
            foreach (var node in freeNodes)
            {
                xyz[node] = localXyz[index[node]];
                uv[node] = localUv[index[node]];
            }
        }
        /// <summary>
        /// Whether the mesh of the face of the gmsh surface keeps the boundary rule, read from the elements and the
        /// nodes gmsh has, without the parameters or the normals of the surface: every node on an edge of the mesh - an
        /// edge of one element - in max(1, round(angle / 90 degrees)) elements, the angle its elements fill (either
        /// number within HalfwayTolerance of half way), and every other node of their elements in four. An edge inside
        /// the face and a seam have elements on both sides, so their nodes count as inner ones. False as well for a
        /// face with other elements than linear triangles and quads, or a node gmsh gives no coordinates for.
        /// </summary>
        public static bool KeepsRule(int surfaceId)
        {
            int[] elementTypes;
            IntPtr[][] elementTags;
            IntPtr[][] elementNodeTags;
            Gmsh.Model.Mesh.GetElements(out elementTypes, out elementTags, out elementNodeTags, 2, surfaceId);
            List<long[]> elements = new List<long[]>();
            for (int t = 0; t < elementTypes.Length; t++)
            {
                int n = elementTypes[t] == (int)GmshElementType.LinearTriangle ? 3 :
                        elementTypes[t] == (int)GmshElementType.LinearQuadrilateral ? 4 : 0;
                if (n == 0) return false;
                for (int e = 0; e < elementTags[t].Length; e++)
                    elements.Add(Enumerable.Range(0, n).Select(k => (long)elementNodeTags[t][e * n + k]).ToArray());
            }
            if (elements.Count == 0) return true;
            IntPtr[] tags;
            double[] coor;
            Gmsh.Model.Mesh.GetNodes(out tags, out coor, 2, surfaceId, true, false);
            Dictionary<long, double[]> xyz = new Dictionary<long, double[]>();
            for (int i = 0; i < tags.Length; i++)
                xyz[(long)tags[i]] = new double[] { coor[3 * i], coor[3 * i + 1], coor[3 * i + 2] };
            Dictionary<Tuple<long, long>, int> edgeUses = new Dictionary<Tuple<long, long>, int>();
            Dictionary<long, int> counts = new Dictionary<long, int>();
            foreach (var element in elements)
            {
                for (int k = 0; k < element.Length; k++)
                {
                    long a = element[k];
                    long b = element[(k + 1) % element.Length];
                    if (!xyz.ContainsKey(a)) return false;
                    Tuple<long, long> edge = a < b ? Tuple.Create(a, b) : Tuple.Create(b, a);
                    int uses;
                    edgeUses.TryGetValue(edge, out uses);
                    edgeUses[edge] = uses + 1;
                    int count;
                    counts.TryGetValue(a, out count);
                    counts[a] = count + 1;
                }
            }
            HashSet<long> boundary = new HashSet<long>(edgeUses.Where(entry => entry.Value == 1)
                                                               .SelectMany(entry => new long[] { entry.Key.Item1,
                                                                                                 entry.Key.Item2 }));
            Dictionary<long, double> angles = new Dictionary<long, double>();
            foreach (var element in elements)
            {
                int n = element.Length;
                for (int k = 0; k < n; k++)
                {
                    if (!boundary.Contains(element[k])) continue;
                    double[] u = Subtract(xyz[element[(k + 1) % n]], xyz[element[k]]);
                    double[] v = Subtract(xyz[element[(k + n - 1) % n]], xyz[element[k]]);
                    double lengths = Math.Sqrt(Dot(u, u) * Dot(v, v));
                    if (!(lengths > 0)) continue;
                    double angle;
                    angles.TryGetValue(element[k], out angle);
                    angles[element[k]] = angle + Math.Acos(Math.Max(-1, Math.Min(1, Dot(u, v) / lengths))) * 180 /
                                         Math.PI;
                }
            }
            foreach (var node in boundary)
            {
                double quarters;
                angles.TryGetValue(node, out quarters);
                quarters /= 90;
                int count = counts[node];
                bool halfway = Math.Abs(quarters - Math.Floor(quarters) - 0.5) < HalfwayTolerance &&
                               (count == Math.Max(1, (int)Math.Floor(quarters)) ||
                                count == (int)Math.Ceiling(quarters));
                if (!halfway && count != Math.Max(1, (int)Math.Round(quarters))) return false;
            }
            foreach (var element in elements)
            {
                if (!element.Any(boundary.Contains)) continue;
                if (element.Any(node => !boundary.Contains(node) && counts[node] != RegularValence)) return false;
            }
            return true;
        }
        /// <summary>
        /// Sets the budget of turns of the face (GmshBoundaryValences.SetBudget): FaceTries and TriesPerBrokenNode for
        /// every node off the boundary rule, at most MaxFaceTries.
        /// </summary>
        private static void SetBudget(int numOfBrokenNodes)
        {
            GmshBoundaryValences.SetBudget(Math.Min(MaxFaceTries, FaceTries + TriesPerBrokenNode * numOfBrokenNodes));
        }
        /// <summary>
        /// The nodes whose elements the turns of edges keep: the nodes of the loops but the given ones, the nodes of
        /// the seams and the fixed nodes off the loops.
        /// </summary>
        private static HashSet<int> GetFrozenNodes(RowFace face, HashSet<int> rowNodes)
        {
            HashSet<int> frozen = new HashSet<int>(face.NodeLoop.Keys.Where(node => !rowNodes.Contains(node)));
            for (int node = 0; node < face.NodeTags.Count; node++)
            {
                if (face.SeamTags.Contains(face.NodeTags[node]) ||
                    (node < face.NumOfFixedNodes && !face.NodeLoop.ContainsKey(node))) frozen.Add(node);
            }
            return frozen;
        }
        /// <summary>
        /// The number of elements a node of a loop should lie in: max(1, round(angle / 90 degrees)), the angle its
        /// elements fill around it. Within HalfwayTolerance of half way between two numbers, as at 135 degrees, either
        /// one will do, and the number it lies in now is kept.
        /// </summary>
        private static int GetIdealCount(int node, RowFace face)
        {
            double quarters = GetFanAngleDeg(node, face) / 90;
            int count = face.NodeElements[node] == null ? 0 : face.NodeElements[node].Count;
            if (Math.Abs(quarters - Math.Floor(quarters) - 0.5) < HalfwayTolerance &&
                (count == Math.Max(1, (int)Math.Floor(quarters)) || count == (int)Math.Ceiling(quarters)))
                return count;
            return Math.Max(1, (int)Math.Round(quarters));
        }
        /// <summary>
        /// Adds the tags of the nodes of the loops that get rows within NumOfLeftOutRings rings of elements of every
        /// element whose worst corner is below the floor. Returns whether a tag was added.
        /// </summary>
        private static bool AddLeftOutTags(RowFace face, double floor, HashSet<IntPtr> leftOutTags)
        {
            return AddLeftOutTags(face, face.Elements, face.Xyz, face.Normals, null, floor, leftOutTags);
        }
        /// <summary>
        /// Adds the tags as above for the elements laid on the face, each node of them standing for the node of the
        /// face at the same index of sources, or for itself without sources.
        /// </summary>
        private static bool AddLeftOutTags(RowFace face, int[][] elements, double[][] xyz, double[][] normals,
                                           int[] sources, double floor, HashSet<IntPtr> leftOutTags)
        {
            HashSet<int> rowNodes = new HashSet<int>(face.RowLoops.SelectMany(l => face.Loops[l]));
            HashSet<int> reached = new HashSet<int>();
            foreach (var element in elements)
            {
                double worst = 1;
                for (int c = 0; c < element.Length; c++)
                    worst = Math.Min(worst, GmshQuadMesher.GetSpaceScaledJacobian(element, c, xyz, normals,
                                                                                  face.Orientation));
                if (worst < floor) reached.UnionWith(sources == null ? element : element.Select(node => sources[node]));
            }
            for (int ring = 0; ring < NumOfLeftOutRings; ring++)
            {
                foreach (var node in reached.ToArray())
                {
                    foreach (var e in face.NodeElements[node]) reached.UnionWith(face.Elements[e]);
                }
            }
            int count = leftOutTags.Count;
            foreach (var node in reached.Where(rowNodes.Contains)) leftOutTags.Add(face.NodeTags[node]);
            return leftOutTags.Count > count;
        }
        /// <summary>
        /// Lays the rows on the face of the gmsh surface, no copy given to the nodes of the left out tags. Without
        /// triangles, as a full-quad mesh needs, a loop gets its row only where every node of it gets a copy. Returns
        /// whether its elements were replaced; numOfRowElements is the number of elements in its rows, and reason, when
        /// the rows were refused, why. Rows refused for folding or for their worst corners give badTags the tags
        /// AddLeftOutTags would add for them.
        /// </summary>
        private static bool Insert(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, bool quads, bool triangles,
                                   bool mergeCorners, HashSet<IntPtr> leftOutTags, HashSet<IntPtr> badTags,
                                   out int numOfRowElements, out string reason)
        {
            numOfRowElements = 0;
            badTags.Clear();
            RowFace face;
            if (!TryReadFace(surfaceId, boundaryLayer, out face, out reason)) return false;
            int numOfNodes = face.NodeTags.Count;
            int numOfFolded;
            double gmshMinScaledJacobian = GmshQuadSurface.Judge(surfaceId, face.Xyz, face.Uv, face.Elements, null,
                                                                 out numOfFolded);
            PrepareValences(face, leftOutTags, mergeCorners);
            // The nodes that get a copy, the way into the face from each and the length of the first step
            Dictionary<int, double[]> nodeDirection = new Dictionary<int, double[]>();
            Dictionary<int, double> nodeStep = new Dictionary<int, double>();
            Dictionary<int, int[]> corners = new Dictionary<int, int[]>();
            Dictionary<int, int[]> cornerJoinedQuads = new Dictionary<int, int[]>();
            HashSet<int> mergedNodes = new HashSet<int>();
            Dictionary<int, RowFan> fans = new Dictionary<int, RowFan>();
            foreach (var l in face.RowLoops.ToArray())
            {
                List<int> loop = face.Loops[l];
                for (int i = 0; i < loop.Count; i++)
                {
                    int node = loop[i];
                    if (leftOutTags.Contains(face.NodeTags[node])) continue;
                    double angleDeg = GetFanAngleDeg(node, face);
                    if (angleDeg < MinCornerAngleDeg || angleDeg > MaxCornerAngleDeg) continue;
                    if (IsThin(node, l, face)) continue;
                    double[] direction;
                    double spread;
                    double reach;
                    if (!GetWayIn(face, l, i, out direction, out spread, out reach)) continue;
                    double clearance = GetClearance(node, face);
                    double step = Math.Min(StartThicknessShare * reach / spread, StartClearanceShare * clearance);
                    if (!(step > 0)) continue;
                    nodeDirection.Add(node, direction);
                    nodeStep.Add(node, step);
                }
                // A corner turning less than CornerMergeMaxAngleDeg, in one quad of the free mesh with the nodes beside
                // it or in two quads split along an edge into the face, keeps one quad: the rows on either side share
                // the copy of their last nodes and the corner gets no copy
                for (int i = 0; i < loop.Count && mergeCorners; i++)
                {
                    int node = loop[i];
                    int previous = loop[(i + loop.Count - 1) % loop.Count];
                    int next = loop[(i + 1) % loop.Count];
                    int[] mergedElements;
                    int far;
                    bool farShared;
                    int[] joinedQuad;
                    if (leftOutTags.Contains(face.NodeTags[node]) || face.SeamTags.Contains(face.NodeTags[node]) ||
                        !nodeDirection.ContainsKey(previous) || !nodeDirection.ContainsKey(next) ||
                        mergedNodes.Contains(previous) || mergedNodes.Contains(next) ||
                        corners.ContainsKey(previous) || corners.ContainsKey(next) ||
                        GetFanAngleDeg(node, face) > CornerMergeMaxAngleDeg ||
                        !TryGetCornerElements(face, node, previous, next, out mergedElements, out far, out farShared,
                                              out joinedQuad) ||
                        corners.Values.Any(corner => corner[2] == far ||
                                                     corner.Skip(4).Intersect(mergedElements).Any())) continue;
                    corners.Add(node, new int[] { previous, next, far, farShared ? 1 : 0 }.Concat(mergedElements)
                                                                                         .ToArray());
                    if (joinedQuad != null) cornerJoinedQuads.Add(node, joinedQuad);
                    mergedNodes.Add(previous);
                    mergedNodes.Add(next);
                    nodeDirection.Remove(node);
                    nodeStep.Remove(node);
                }
                // A corner turning more than FanMinAngleDeg into the face fans out: the elements around it on either
                // side of its edge into the face nearest the way in take a copy square to the segment on their side,
                // and a quad joins the corner, those copies and the far node of that edge
                for (int i = 0; i < loop.Count; i++)
                {
                    int node = loop[i];
                    int previous = loop[(i + loop.Count - 1) % loop.Count];
                    int next = loop[(i + 1) % loop.Count];
                    RowFan fan;
                    if (!nodeDirection.ContainsKey(node) || mergedNodes.Contains(node) ||
                        cornerJoinedQuads.Values.Any(joinedQuad => joinedQuad.Contains(node)) ||
                        GetFanAngleDeg(node, face) < FanMinAngleDeg ||
                        !TryGetFan(face, l, i, previous, next, nodeDirection[node], out fan)) continue;
                    fans.Add(node, fan);
                }
                if (triangles || loop.All(node => nodeDirection.ContainsKey(node) || corners.ContainsKey(node)))
                    continue;
                foreach (var node in loop)
                {
                    nodeDirection.Remove(node);
                    nodeStep.Remove(node);
                    fans.Remove(node);
                    int[] corner;
                    if (!corners.TryGetValue(node, out corner)) continue;
                    mergedNodes.Remove(corner[0]);
                    mergedNodes.Remove(corner[1]);
                    corners.Remove(node);
                    cornerJoinedQuads.Remove(node);
                }
                face.RowLoops.Remove(l);
            }
            if (nodeDirection.Count == 0) return false;
            // The copies follow the inner nodes, the copies shared at the corners follow them
            int[] copies = Enumerable.Repeat(-1, numOfNodes).ToArray();
            List<int> copiedNodes = nodeDirection.Keys.Where(node => !mergedNodes.Contains(node) &&
                                                                     !fans.ContainsKey(node))
                                                 .OrderBy(node => node).ToList();
            for (int k = 0; k < copiedNodes.Count; k++) copies[copiedNodes[k]] = numOfNodes + k;
            List<int> cornerNodes = corners.Keys.Where(node => corners[node][3] == 0).OrderBy(node => node).ToList();
            for (int k = 0; k < cornerNodes.Count; k++)
            {
                int[] corner = corners[cornerNodes[k]];
                copies[corner[0]] = copies[corner[1]] = numOfNodes + copiedNodes.Count + k;
            }
            foreach (var corner in corners.Values.Where(corner => corner[3] == 1))
                copies[corner[0]] = copies[corner[1]] = corner[2];
            List<int> fanNodes = fans.Keys.OrderBy(node => node).ToList();
            Dictionary<int, int> elementFanCopy = new Dictionary<int, int>();
            for (int k = 0; k < fanNodes.Count; k++)
            {
                RowFan fan = fans[fanNodes[k]];
                fan.FirstCopy = numOfNodes + copiedNodes.Count + cornerNodes.Count + 2 * k;
                fan.SecondCopy = fan.FirstCopy + 1;
                foreach (var e in fan.FirstElements) elementFanCopy[e] = fan.FirstCopy;
                foreach (var e in fan.SecondElements) elementFanCopy[e] = fan.SecondCopy;
            }
            int numOfAllNodes = numOfNodes + copiedNodes.Count + cornerNodes.Count + 2 * fanNodes.Count;
            int[] sources = Enumerable.Range(0, numOfAllNodes).ToArray();
            for (int k = 0; k < copiedNodes.Count; k++) sources[numOfNodes + k] = copiedNodes[k];
            for (int k = 0; k < cornerNodes.Count; k++) sources[numOfNodes + copiedNodes.Count + k] = cornerNodes[k];
            foreach (var node in fanNodes) sources[fans[node].FirstCopy] = sources[fans[node].SecondCopy] = node;
            HashSet<int> cornerElements = new HashSet<int>(corners.Values.SelectMany(corner => corner.Skip(4)));
            List<int[]> newElements = new List<int[]>();
            for (int e = 0; e < face.Elements.Length; e++)
            {
                if (cornerElements.Contains(e)) continue;
                int fanCopy;
                newElements.Add(face.Elements[e].Select(node => fans.ContainsKey(node) &&
                                                                elementFanCopy.TryGetValue(e, out fanCopy) ? fanCopy :
                                                                copies[node] >= 0 ? copies[node] : node).ToArray());
            }
            foreach (var joinedQuad in cornerJoinedQuads.Values)
                newElements.Add(joinedQuad.Select(node => copies[node] >= 0 ? copies[node] : node).ToArray());
            foreach (var l in face.RowLoops)
            {
                List<int> loop = face.Loops[l];
                for (int i = 0; i < loop.Count; i++)
                {
                    int a = loop[i];
                    int b = loop[(i + 1) % loop.Count];
                    int[] corner;
                    RowFan fan;
                    if (corners.ContainsKey(a)) continue;
                    int copyA = fans.TryGetValue(a, out fan) ? fan.SecondCopy : copies[a];
                    int copyB = fans.TryGetValue(b, out fan) ? fan.FirstCopy : copies[b];
                    if (corners.TryGetValue(b, out corner)) newElements.Add(new int[] { a, b, corner[1], copyA });
                    else if (copyA >= 0 && copyB >= 0) newElements.Add(new int[] { a, b, copyB, copyA });
                    else if (copyA >= 0) newElements.Add(new int[] { a, b, copyA });
                    else if (copyB >= 0) newElements.Add(new int[] { a, b, copyB });
                    else continue;
                    numOfRowElements++;
                }
            }
            foreach (var node in fanNodes)
            {
                RowFan fan = fans[node];
                newElements.Add(new int[] { node, fan.SecondCopy, fan.Far, fan.FirstCopy });
                numOfRowElements++;
            }
            int[][] rowElements = newElements.ToArray();
            double[][] rowXyz = new double[numOfAllNodes][];
            double[][] rowUv = new double[numOfAllNodes][];
            Array.Copy(face.Xyz, rowXyz, numOfNodes);
            Array.Copy(face.Uv, rowUv, numOfNodes);
            // The shared copy of a corner halfway between the middle of the nodes beside it and the far node of its
            // quad, or the inner end of the edge splitting its two quads
            Dictionary<int, double[]> cornerDirection = new Dictionary<int, double[]>();
            Dictionary<int, double> cornerStep = new Dictionary<int, double>();
            foreach (var node in cornerNodes)
            {
                int[] corner = corners[node];
                int far = corner[2];
                double[] target = new double[3];
                for (int d = 0; d < 3; d++)
                    target[d] = 0.25 * (face.Xyz[corner[0]][d] + face.Xyz[corner[1]][d]) + 0.5 * face.Xyz[far][d];
                double[] way = Subtract(target, face.Xyz[node]);
                cornerStep.Add(node, Math.Sqrt(Dot(way, way)));
                if (!Normalize(way)) return false;
                cornerDirection.Add(node, way);
            }
            if (cornerNodes.Count > 0 &&
                !PlaceCopies(surfaceId, cornerNodes, cornerDirection, cornerStep, face.Xyz,
                             numOfNodes + copiedNodes.Count, rowXyz, rowUv))
            {
                reason = "the copies of its boundary nodes could not be placed on its surface";
                numOfRowElements = 0;
                return false;
            }
            // The copies a step into the face, the steps halved while an element folds
            double share = 1;
            bool placed = false;
            for (int attempt = 0; attempt < NumOfPlacementAttempts && !placed; attempt++, share *= 0.5)
            {
                Dictionary<int, double> steps = copiedNodes.ToDictionary(node => node, node => share * nodeStep[node]);
                bool fansPlaced = true;
                foreach (var node in fanNodes)
                {
                    RowFan fan = fans[node];
                    List<int> one = new List<int> { node };
                    Dictionary<int, double> step = new Dictionary<int, double> { { node, share * nodeStep[node] } };
                    fansPlaced &= PlaceCopies(surfaceId, one, new Dictionary<int, double[]> { { node, fan.FirstWay } },
                                              step, face.Xyz, fan.FirstCopy, rowXyz, rowUv) &&
                                  PlaceCopies(surfaceId, one, new Dictionary<int, double[]> { { node, fan.SecondWay } },
                                              step, face.Xyz, fan.SecondCopy, rowXyz, rowUv);
                }
                if (!fansPlaced ||
                    !PlaceCopies(surfaceId, copiedNodes, nodeDirection, steps, face.Xyz, numOfNodes, rowXyz, rowUv))
                {
                    reason = "the copies of its boundary nodes could not be placed on its surface";
                    numOfRowElements = 0;
                    return false;
                }
                GmshQuadSurface.Judge(surfaceId, rowXyz, rowUv, rowElements, null, out numOfFolded);
                placed = numOfFolded == 0;
            }
            // The shared copies at the corners may fold the elements they take over until the smoothing untangles them
            double floor = Math.Min(gmshMinScaledJacobian, MinScaledJacobian);
            if (!placed && corners.Count == 0)
            {
                reason = "its rows fold however thin they are laid";
                numOfRowElements = 0;
                AddLeftOutTags(face, rowElements, rowXyz, GmshQuadMesher.GetNormals(surfaceId, rowUv), sources, floor,
                               badTags);
                return false;
            }
            SmoothAround(surfaceId, rowXyz, rowUv, rowElements, face.NumOfFixedNodes,
                         Enumerable.Range(numOfNodes, numOfAllNodes - numOfNodes));
            double minScaledJacobian = GmshQuadSurface.Judge(surfaceId, rowXyz, rowUv, rowElements, null,
                                                             out numOfFolded);
            if (numOfFolded > 0 || minScaledJacobian < floor)
            {
                reason = numOfFolded > 0 ? numOfFolded + " of the elements fold" :
                         "the rows would have a corner of the scaled Jacobian " + Math.Round(minScaledJacobian, 3) +
                         ", below " + Math.Round(floor, 3);
                numOfRowElements = 0;
                AddLeftOutTags(face, rowElements, rowXyz, GmshQuadMesher.GetNormals(surfaceId, rowUv), sources, floor,
                               badTags);
                return false;
            }
            Write(face, rowElements, rowXyz, rowUv, quads);
            return true;
        }
        /// <summary>
        /// Squares the rows of the face of the gmsh surface to its boundary. A node of a loop that gets rows and lies
        /// in two quads only has one edge into the face, along a row; the inner node at its other end is moved onto the
        /// way into the face from the node, so that the row is as thick, across the segments beside the node, as it is
        /// there, evened out along the loop and no thicker than those segments are long in the mean. The free mesh
        /// inside is then smoothed again with those nodes held. The result is kept only when no element folds and its
        /// worst corner is not below StraightenedShare of the worst one before and below the floor of Insert; otherwise
        /// the face is left as it was. Returns whether its nodes were moved.
        /// </summary>
        private static bool Straighten(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, bool quads,
                                       HashSet<IntPtr> regularTags)
        {
            RowFace face;
            string reason;
            if (!TryReadFace(surfaceId, boundaryLayer, out face, out reason)) return false;
            int numOfNodes = face.NodeTags.Count;
            Dictionary<int, int> partners = new Dictionary<int, int>();
            Dictionary<int, double[]> nodeDirection = new Dictionary<int, double[]>();
            Dictionary<int, double> nodeSpread = new Dictionary<int, double>();
            Dictionary<int, double> nodeThickness = new Dictionary<int, double>();
            // A node two loop nodes lead to, as the shared copy at a corner, is left where it is
            Dictionary<int, int> partnerUses = new Dictionary<int, int>();
            foreach (var l in face.RowLoops)
            {
                List<int> loop = face.Loops[l];
                int count = loop.Count;
                for (int i = 0; i < count; i++)
                {
                    int partner;
                    if (!TryGetRowPartner(face, loop[i], loop[(i + count - 1) % count], loop[(i + 1) % count],
                                          out partner)) continue;
                    int uses;
                    partnerUses.TryGetValue(partner, out uses);
                    partnerUses[partner] = uses + 1;
                }
            }
            foreach (var l in face.RowLoops)
            {
                List<int> loop = face.Loops[l];
                int count = loop.Count;
                for (int i = 0; i < count; i++)
                {
                    int node = loop[i];
                    int partner;
                    if (regularTags.Contains(face.NodeTags[node]) ||
                        !TryGetRowPartner(face, node, loop[(i + count - 1) % count], loop[(i + 1) % count],
                                          out partner) || partnerUses[partner] > 1) continue;
                    double[] direction;
                    double spread;
                    double reach;
                    if (!GetWayIn(face, l, i, out direction, out spread, out reach)) continue;
                    double thickness = Dot(Subtract(face.Xyz[partner], face.Xyz[node]), direction) * spread;
                    if (!(thickness > 0)) continue;
                    partners.Add(node, partner);
                    nodeDirection.Add(node, direction);
                    nodeSpread.Add(node, spread);
                    nodeThickness.Add(node, Math.Min(thickness, reach));
                }
            }
            if (partners.Count == 0) return false;
            Dictionary<int, double> thicknesses = new Dictionary<int, double>(nodeThickness);
            for (int pass = 0; pass < NumOfEvenOutPasses; pass++)
            {
                Dictionary<int, double> evened = new Dictionary<int, double>(thicknesses);
                foreach (var l in face.RowLoops)
                {
                    List<int> loop = face.Loops[l];
                    int count = loop.Count;
                    for (int i = 0; i < count; i++)
                    {
                        int node = loop[i];
                        if (!thicknesses.ContainsKey(node)) continue;
                        double sum = 2 * thicknesses[node];
                        double weight = 2;
                        foreach (var other in new int[] { loop[(i + count - 1) % count], loop[(i + 1) % count] })
                        {
                            double thickness;
                            if (!thicknesses.TryGetValue(other, out thickness)) continue;
                            sum += thickness;
                            weight += 1;
                        }
                        evened[node] = sum / weight;
                    }
                }
                thicknesses = evened;
            }
            // The partners on their ways in, the other inner nodes smoothed around them
            int numOfFolded;
            double before = GmshQuadSurface.Judge(surfaceId, face.Xyz, face.Uv, face.Elements, null, out numOfFolded);
            double[][] xyz = face.Xyz.Select(point => (double[])point.Clone()).ToArray();
            double[][] uv = face.Uv.Select(point => (double[])point.Clone()).ToArray();
            List<int> rowNodes = partners.Keys.OrderBy(node => node).ToList();
            Dictionary<int, double> steps = rowNodes.ToDictionary(node => node, node => thicknesses[node] /
                                                                                       nodeSpread[node]);
            double[][] placedXyz = new double[rowNodes.Count][];
            double[][] placedUv = new double[rowNodes.Count][];
            if (!PlaceCopies(surfaceId, rowNodes, nodeDirection, steps, face.Xyz, 0, placedXyz, placedUv)) return false;
            double[][] placedNormals = GmshQuadMesher.GetNormals(surfaceId, placedUv);
            double[][] normals = face.Normals.Select(normal => (double[])normal.Clone()).ToArray();
            // A node is moved only when the worst corner of its elements stays above StraightenedMinScaledJacobian or
            // does not fall
            HashSet<int> held = new HashSet<int>();
            for (int k = 0; k < rowNodes.Count; k++)
            {
                int partner = partners[rowNodes[k]];
                double worstBefore = GetWorstCorner(partner, face, xyz, normals);
                double[] keptXyz = xyz[partner];
                double[] keptUv = uv[partner];
                double[] keptNormal = normals[partner];
                xyz[partner] = placedXyz[k];
                uv[partner] = placedUv[k];
                normals[partner] = placedNormals[k];
                if (GetWorstCorner(partner, face, xyz, normals) >= Math.Min(worstBefore, StraightenedMinScaledJacobian))
                {
                    held.Add(partner);
                    continue;
                }
                xyz[partner] = keptXyz;
                uv[partner] = keptUv;
                normals[partner] = keptNormal;
            }
            if (held.Count == 0) return false;
            SmoothAround(surfaceId, xyz, uv, face.Elements, face.NumOfFixedNodes, held, held);
            double after = GmshQuadSurface.Judge(surfaceId, xyz, uv, face.Elements, null, out numOfFolded);
            double floor = Math.Max(Math.Min(before, MinScaledJacobian), StraightenedShare * before);
            if (numOfFolded > 0 || after < floor) return false;
            Write(face, face.Elements, xyz, uv, quads);
            return true;
        }
        /// <summary>
        /// Puts every corner of the loops that get rows turning less than CornerMergeMaxAngleDeg, left by the cleanup
        /// in two quads that share an edge into the face, back into one quad. The six nodes around the two quads are
        /// split the other way, along the diagonal that leaves the corner and the nodes beside it in one quad; when the
        /// inner end of the shared edge lies in only one more quad, which would leave it in two quads sharing two
        /// edges, the six nodes around all three are split so and that node is dropped. Of the two such diagonals the
        /// one giving the quad of the corner the better worst corner is taken, only when that is above the worse of the
        /// quads before or MinScaledJacobian. The inner nodes are then smoothed; the result is kept like that of
        /// Straighten. Returns whether a corner was put back.
        /// </summary>
        private static bool KeepCornersInOneQuad(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, bool quads)
        {
            RowFace face;
            string reason;
            if (!TryReadFace(surfaceId, boundaryLayer, out face, out reason)) return false;
            int[][] elements = face.Elements.Select(element => (int[])element.Clone()).ToArray();
            HashSet<int> changed = new HashSet<int>();
            HashSet<int> droppedElements = new HashSet<int>();
            HashSet<int> droppedNodes = new HashSet<int>();
            foreach (var l in face.RowLoops)
            {
                foreach (var node in face.Loops[l])
                {
                    List<int> nodeElements = face.NodeElements[node];
                    if (nodeElements.Count != 2 || nodeElements.Any(changed.Contains) ||
                        nodeElements.Any(e => elements[e].Length != 4) ||
                        GetFanAngleDeg(node, face) > CornerMergeMaxAngleDeg) continue;
                    int[] shared = elements[nodeElements[0]].Intersect(elements[nodeElements[1]])
                                                            .Where(other => other != node).ToArray();
                    if (shared.Length != 1 || shared[0] < face.NumOfFixedNodes) continue;
                    // The quads around the corner and, for a shared node in three quads, the third one
                    List<int> merged = new List<int>(nodeElements);
                    List<int> sharedElements = face.NodeElements[shared[0]];
                    bool dropShared = sharedElements.Count == 3;
                    if (dropShared) merged.AddRange(sharedElements.Where(e => !nodeElements.Contains(e)));
                    if (merged.Any(changed.Contains) || merged.Any(e => elements[e].Length != 4)) continue;
                    int[] hexagon = GetBoundaryCycle(merged.Select(e => elements[e]).ToList(), node, (a, b) =>
                        dropShared ? a == shared[0] || b == shared[0] :
                                     (a == node && b == shared[0]) || (a == shared[0] && b == node));
                    if (hexagon == null) continue;
                    double before = merged.Min(e => GetWorstCorner(elements[e], face.Xyz, face.Normals,
                                                                   face.Orientation));
                    int[][] best = null;
                    double bestWorst = Math.Min(before, MinScaledJacobian);
                    // The hexagon starts at the corner; the quad of the corner takes the two nodes after it or the two
                    // before it, and the smoothing then places the inner nodes
                    foreach (var start in new int[] { 5, 4 })
                    {
                        int[] cornerQuad = Enumerable.Range(start, 4).Select(k => hexagon[k % 6]).ToArray();
                        int[] otherQuad = Enumerable.Range(start + 3, 4).Select(k => hexagon[k % 6]).ToArray();
                        if (face.NodeElements[otherQuad[0]].Any(e => elements[e].Contains(otherQuad[3])))
                            continue;
                        double worst = GetWorstCorner(cornerQuad, face.Xyz, face.Normals, face.Orientation);
                        if (worst <= bestWorst) continue;
                        best = new int[][] { cornerQuad, otherQuad };
                        bestWorst = worst;
                    }
                    if (best == null) continue;
                    elements[merged[0]] = best[0];
                    elements[merged[1]] = best[1];
                    if (dropShared)
                    {
                        droppedElements.Add(merged[2]);
                        droppedNodes.Add(shared[0]);
                    }
                    changed.UnionWith(merged);
                }
            }
            if (changed.Count == 0) return false;
            // The dropped node is taken out and the nodes after it move up
            int[] index = new int[face.NodeTags.Count];
            int count = 0;
            for (int node = 0; node < index.Length; node++) index[node] = droppedNodes.Contains(node) ? -1 : count++;
            int[][] keptElements = Enumerable.Range(0, elements.Length).Where(e => !droppedElements.Contains(e))
                                             .Select(e => elements[e].Select(node => index[node]).ToArray())
                                             .ToArray();
            double[][] xyz = Enumerable.Range(0, index.Length).Where(node => index[node] >= 0)
                                       .Select(node => (double[])face.Xyz[node].Clone()).ToArray();
            double[][] uv = Enumerable.Range(0, index.Length).Where(node => index[node] >= 0)
                                      .Select(node => (double[])face.Uv[node].Clone()).ToArray();
            int numOfFolded;
            double faceBefore = GmshQuadSurface.Judge(surfaceId, face.Xyz, face.Uv, face.Elements, null,
                                                      out numOfFolded);
            SmoothAround(surfaceId, xyz, uv, keptElements, face.NumOfFixedNodes,
                         changed.Where(e => !droppedElements.Contains(e))
                                .SelectMany(e => keptElements[e - droppedElements.Count(d => d < e)]));
            double after = GmshQuadSurface.Judge(surfaceId, xyz, uv, keptElements, null, out numOfFolded);
            double floor = Math.Max(Math.Min(faceBefore, MinScaledJacobian), StraightenedShare * faceBefore);
            if (numOfFolded > 0 || after < floor) return false;
            Write(face, keptElements, xyz, uv, quads);
            return true;
        }
        /// <summary>
        /// The six nodes around the quads, in their order around them, starting at the node: the edges of the quads but
        /// the skipped ones form one cycle. Null when they do not.
        /// </summary>
        private static int[] GetBoundaryCycle(List<int[]> quads, int node, Func<int, int, bool> skip)
        {
            Dictionary<int, int> next = new Dictionary<int, int>();
            foreach (var element in quads)
            {
                for (int k = 0; k < element.Length; k++)
                {
                    int a = element[k];
                    int b = element[(k + 1) % element.Length];
                    if (skip(a, b)) continue;
                    if (next.ContainsKey(a)) return null;
                    next[a] = b;
                }
            }
            List<int> cycle = new List<int> { node };
            while (cycle.Count <= next.Count)
            {
                int following;
                if (!next.TryGetValue(cycle[cycle.Count - 1], out following)) return null;
                if (following == node) break;
                cycle.Add(following);
            }
            return cycle.Count == 6 && next.Count == 6 && cycle.Distinct().Count() == 6 ? cycle.ToArray() : null;
        }
        /// <summary>
        /// The worst scaled Jacobian of the corners of the element.
        /// </summary>
        private static double GetWorstCorner(int[] element, double[][] xyz, double[][] normals, double orientation)
        {
            double worst = 1;
            for (int c = 0; c < element.Length; c++)
                worst = Math.Min(worst, GmshQuadMesher.GetSpaceScaledJacobian(element, c, xyz, normals, orientation));
            return worst;
        }
        /// <summary>
        /// Reads the mesh of the face from gmsh, cuts it open along the edges inside it and finds the loops of its
        /// boundary and those that get rows: all of them, or for the holes all but the outer loop, the longest one on
        /// the edges of the face. False, with the reason when the face cannot take rows, when it has none to take.
        /// </summary>
        private static bool TryReadFace(int surfaceId, GmshBoundaryLayerEnum boundaryLayer, out RowFace face,
                                        out string reason)
        {
            face = null;
            reason = null;
            if (boundaryLayer == GmshBoundaryLayerEnum.None) return false;
            // The elements gmsh meshed
            int[] elementTypes;
            IntPtr[][] elementTags;
            IntPtr[][] elementNodeTags;
            Gmsh.Model.Mesh.GetElements(out elementTypes, out elementTags, out elementNodeTags, 2, surfaceId);
            List<IntPtr[]> gmshElements = new List<IntPtr[]>();
            for (int t = 0; t < elementTypes.Length; t++)
            {
                int n = elementTypes[t] == (int)GmshElementType.LinearTriangle ? 3 :
                        elementTypes[t] == (int)GmshElementType.LinearQuadrilateral ? 4 : 0;
                if (n == 0)
                {
                    reason = "it has elements other than linear triangles and quads";
                    return false;
                }
                for (int e = 0; e < elementTags[t].Length; e++)
                {
                    IntPtr[] nodes = new IntPtr[n];
                    Array.Copy(elementNodeTags[t], e * n, nodes, 0, n);
                    gmshElements.Add(nodes);
                }
            }
            if (gmshElements.Count == 0) return false;
            // The edges of the face; a seam is named twice around it
            int[] edgeIds;
            Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
            List<int> uniqueEdgeIds = new List<int>();
            List<int> seamEdgeIds = new List<int>();
            foreach (var signedEdgeId in edgeIds)
            {
                int edgeId = Math.Abs(signedEdgeId);
                if (!uniqueEdgeIds.Contains(edgeId)) uniqueEdgeIds.Add(edgeId);
                else if (!seamEdgeIds.Contains(edgeId)) seamEdgeIds.Add(edgeId);
                else
                {
                    reason = "Edge " + edgeId + " runs more than twice around it";
                    return false;
                }
            }
            double faceSize = GmshQuadMesher.GetFaceSize(surfaceId);
            if (uniqueEdgeIds.Any(edgeId => GmshQuadMesher.IsDegenerateEdge(edgeId, faceSize)))
            {
                reason = "it has a degenerate edge";
                return false;
            }
            HashSet<IntPtr> boundaryTags = new HashSet<IntPtr>();
            HashSet<IntPtr> seamTags = new HashSet<IntPtr>();
            IntPtr[] tags;
            double[] coor;
            HashSet<IntPtr> edgeInnerTags = new HashSet<IntPtr>();
            foreach (var edgeId in uniqueEdgeIds)
            {
                Gmsh.Model.Mesh.GetNodes(out tags, out coor, 1, edgeId, true, false);
                foreach (var tag in tags)
                {
                    boundaryTags.Add(tag);
                    if (seamEdgeIds.Contains(edgeId)) seamTags.Add(tag);
                }
                Gmsh.Model.Mesh.GetNodes(out tags, out coor, 1, edgeId, false, false);
                edgeInnerTags.UnionWith(tags);
            }
            Gmsh.Model.Mesh.GetNodes(out tags, out coor, 2, surfaceId, false, false);
            HashSet<IntPtr> innerTags = new HashSet<IntPtr>(tags);
            Gmsh.Model.Mesh.GetNodes(out tags, out coor, 2, surfaceId, true, false);
            Dictionary<IntPtr, double[]> tagXyz = new Dictionary<IntPtr, double[]>();
            for (int i = 0; i < tags.Length; i++)
                tagXyz[tags[i]] = new double[] { coor[3 * i], coor[3 * i + 1], coor[3 * i + 2] };
            // The nodes on an edge or a point inside the face stay where they are
            HashSet<IntPtr> fixedTags = new HashSet<IntPtr>(boundaryTags);
            foreach (var element in gmshElements)
            {
                foreach (var tag in element)
                {
                    if (!boundaryTags.Contains(tag) && !innerTags.Contains(tag)) fixedTags.Add(tag);
                }
            }
            bool embedded = fixedTags.Count > boundaryTags.Count;
            if (embedded && seamEdgeIds.Count > 0)
            {
                reason = "it carries an edge or a point inside it and is closed along a seam";
                return false;
            }
            if (embedded)
            {
                Gmsh.Model.Mesh.GetNodes(out tags, out coor, -1, -1, false, false);
                for (int i = 0; i < tags.Length; i++)
                {
                    if (fixedTags.Contains(tags[i]) && !tagXyz.ContainsKey(tags[i]))
                        tagXyz[tags[i]] = new double[] { coor[3 * i], coor[3 * i + 1], coor[3 * i + 2] };
                }
            }
            // The fixed nodes first and then the inner ones, each in the order the elements meet them
            List<IntPtr> nodeTags = new List<IntPtr>();
            Dictionary<IntPtr, int> tagIndex = new Dictionary<IntPtr, int>();
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var element in gmshElements)
                {
                    foreach (var tag in element)
                    {
                        if (tagIndex.ContainsKey(tag) || fixedTags.Contains(tag) != (pass == 0)) continue;
                        tagIndex.Add(tag, nodeTags.Count);
                        nodeTags.Add(tag);
                    }
                }
            }
            int numOfFixedNodes = nodeTags.Count(fixedTags.Contains);
            double[][] xyz = new double[nodeTags.Count][];
            double[] flatXyz = new double[3 * nodeTags.Count];
            for (int i = 0; i < nodeTags.Count; i++)
            {
                if (!tagXyz.TryGetValue(nodeTags[i], out xyz[i]))
                {
                    reason = "a node of its elements was not found";
                    return false;
                }
                for (int d = 0; d < 3; d++) flatXyz[3 * i + d] = xyz[i][d];
            }
            int[][] elements = gmshElements.Select(element => element.Select(tag => tagIndex[tag]).ToArray()).ToArray();
            double[] flatUv;
            Gmsh.Model.GetParametrization(2, surfaceId, flatXyz, out flatUv);
            if (flatUv == null || flatUv.Length != 2 * nodeTags.Count)
            {
                reason = "its nodes could not be placed on its surface";
                return false;
            }
            double[][] uv = new double[nodeTags.Count][];
            for (int i = 0; i < uv.Length; i++) uv[i] = new double[] { flatUv[2 * i], flatUv[2 * i + 1] };
            if (embedded)
            {
                HashSet<long> embeddedEdges = GmshQuadMesher.GetEmbeddedEdges(uniqueEdgeIds, elements, tagIndex);
                GmshQuadMesher.CutAlongEmbeddedEdges(embeddedEdges, ref numOfFixedNodes, nodeTags, ref xyz, ref uv,
                                                     elements);
            }
            bool reversed = TurnOneWay(numOfFixedNodes, nodeTags, ref xyz, ref uv, ref elements);
            int numOfNodes = nodeTags.Count;
            // The loops of the boundary, each segment in the order of its element, so that the face lies on the left
            List<int[]> segments = GmshQuadMesher.GetBoundarySegments(elements);
            Dictionary<int, int> nextNode = new Dictionary<int, int>();
            foreach (var segment in segments)
            {
                if (nextNode.ContainsKey(segment[0]))
                {
                    reason = "its boundary meets itself at a node";
                    return false;
                }
                nextNode.Add(segment[0], segment[1]);
            }
            List<List<int>> loops = new List<List<int>>();
            HashSet<int> visited = new HashSet<int>();
            foreach (var segment in segments)
            {
                if (visited.Contains(segment[0])) continue;
                List<int> loop = new List<int>();
                int node = segment[0];
                while (visited.Add(node))
                {
                    loop.Add(node);
                    if (!nextNode.TryGetValue(node, out node))
                    {
                        reason = "its boundary is not closed";
                        return false;
                    }
                }
                if (node != loop[0])
                {
                    reason = "its boundary is not closed";
                    return false;
                }
                loops.Add(loop);
            }
            if (loops.Count == 0) return false;
            double[] loopLengths = loops.Select(loop => Enumerable.Range(0, loop.Count)
                                                                .Sum(i => GetDistance(xyz[loop[i]],
                                                                                      xyz[loop[(i + 1) % loop.Count]])))
                                        .ToArray();
            // The outer loop is the longest one on the edges of the face; the sides of an edge inside it may be longer
            bool[] onEdges = loops.Select(loop => loop.Any(node => boundaryTags.Contains(nodeTags[node]))).ToArray();
            int outerLoop = -1;
            for (int l = 0; l < loops.Count; l++)
            {
                if ((onEdges[l] || !onEdges.Any(on => on)) &&
                    (outerLoop < 0 || loopLengths[l] > loopLengths[outerLoop])) outerLoop = l;
            }
            List<int> rowLoops = Enumerable.Range(0, loops.Count)
                                           .Where(l => boundaryLayer != GmshBoundaryLayerEnum.Holes || l != outerLoop)
                                           .ToList();
            if (rowLoops.Count == 0) return false;
            //
            face = new RowFace();
            face.SurfaceId = surfaceId;
            face.NodeTags = nodeTags;
            face.NumOfFixedNodes = numOfFixedNodes;
            face.Xyz = xyz;
            face.Uv = uv;
            face.Elements = elements;
            face.Reversed = reversed;
            face.Loops = loops;
            face.RowLoops = rowLoops;
            face.SeamTags = seamTags;
            face.VertexTags = new HashSet<IntPtr>(boundaryTags.Where(tag => !edgeInnerTags.Contains(tag)));
            face.NodeLoop = new Dictionary<int, int>();
            face.NodePosition = new Dictionary<int, int>();
            for (int l = 0; l < loops.Count; l++)
            {
                for (int i = 0; i < loops[l].Count; i++)
                {
                    face.NodeLoop[loops[l][i]] = l;
                    face.NodePosition[loops[l][i]] = i;
                }
            }
            face.NodeElements = new List<int>[numOfNodes];
            for (int e = 0; e < elements.Length; e++)
            {
                foreach (var node in elements[e])
                {
                    if (face.NodeElements[node] == null) face.NodeElements[node] = new List<int>();
                    face.NodeElements[node].Add(e);
                }
            }
            face.Orientation = GmshQuadMesher.GetSpaceOrientation(surfaceId, elements, xyz, uv);
            face.Normals = GmshQuadMesher.GetNormals(surfaceId, uv);
            return true;
        }
        /// <summary>
        /// The way into the face from node i of loop l: the unit vector in the tangent plane halfway between those
        /// square to the segments beside the node; the spread, the cosine of the angle between it and either of those,
        /// by which a row as thick as the step along it times the spread lies across both segments; and the reach, the
        /// mean length of the segments. False at a node on a seam, where the copy would leave the seam, and where the
        /// way is not defined.
        /// </summary>
        private static bool GetWayIn(RowFace face, int l, int i, out double[] direction, out double spread,
                                     out double reach)
        {
            List<int> loop = face.Loops[l];
            int count = loop.Count;
            int previous = loop[(i + count - 1) % count];
            int node = loop[i];
            int next = loop[(i + 1) % count];
            direction = null;
            spread = 0;
            reach = 0;
            if (face.SeamTags.Contains(face.NodeTags[node])) return false;
            double[] normal = Scale(face.Normals[node], face.Orientation);
            double[] inPrevious = Cross(normal, Subtract(face.Xyz[node], face.Xyz[previous]));
            double[] inNext = Cross(normal, Subtract(face.Xyz[next], face.Xyz[node]));
            if (!Normalize(inPrevious) || !Normalize(inNext)) return false;
            direction = Add(inPrevious, inNext);
            if (!Normalize(direction)) return false;
            spread = Math.Max(0.5, Math.Min(Dot(direction, inPrevious), Dot(direction, inNext)));
            reach = 0.5 * (GetDistance(face.Xyz[node], face.Xyz[previous]) +
                           GetDistance(face.Xyz[node], face.Xyz[next]));
            return reach > 0;
        }
        /// <summary>
        /// The fan of node i of loop l: its elements in turn from the segment before it to the one after it, split at
        /// the edge into the face whose far node lies nearest the way in, all of them quads or triangles. False where
        /// the node has a single element or an edge into the face cannot be found.
        /// </summary>
        private static bool TryGetFan(RowFace face, int l, int i, int previous, int next, double[] wayIn,
                                      out RowFan fan)
        {
            fan = null;
            int node = face.Loops[l][i];
            List<int> nodeElements = face.NodeElements[node];
            if (nodeElements == null || nodeElements.Count < 2) return false;
            // In turn from the element of the segment before the node
            List<int> order = new List<int>();
            List<int> fars = new List<int>();
            int current = nodeElements.FirstOrDefault(e => face.Elements[e].Contains(previous));
            if (!face.Elements[current].Contains(previous)) return false;
            int from = previous;
            while (true)
            {
                order.Add(current);
                int[] element = face.Elements[current];
                int c = Array.IndexOf(element, node);
                int before = element[(c + element.Length - 1) % element.Length];
                int after = element[(c + 1) % element.Length];
                int other = before == from ? after : after == from ? before : -1;
                if (other < 0) return false;
                if (other == next) break;
                int following = nodeElements.FirstOrDefault(e => e != current && !order.Contains(e) &&
                                                                 face.Elements[e].Contains(other));
                if (!nodeElements.Contains(following) || following == current || order.Contains(following) ||
                    !face.Elements[following].Contains(other))
                    return false;
                fars.Add(other);
                from = other;
                current = following;
            }
            if (order.Count != nodeElements.Count || fars.Count == 0) return false;
            // The edge nearest the way in
            int split = -1;
            double best = double.MinValue;
            for (int k = 0; k < fars.Count; k++)
            {
                double[] way = Subtract(face.Xyz[fars[k]], face.Xyz[node]);
                if (!Normalize(way)) continue;
                double alignment = Dot(way, wayIn);
                if (alignment > best)
                {
                    best = alignment;
                    split = k;
                }
            }
            if (split < 0 || fars[split] < face.NumOfFixedNodes) return false;
            double[] normal = Scale(face.Normals[node], face.Orientation);
            double[] firstWay = Cross(normal, Subtract(face.Xyz[node], face.Xyz[previous]));
            double[] secondWay = Cross(normal, Subtract(face.Xyz[next], face.Xyz[node]));
            if (!Normalize(firstWay) || !Normalize(secondWay)) return false;
            fan = new RowFan();
            fan.FirstElements = order.Take(split + 1).ToList();
            fan.SecondElements = order.Skip(split + 1).ToList();
            fan.Far = fars[split];
            fan.FirstWay = firstWay;
            fan.SecondWay = secondWay;
            return true;
        }
        /// <summary>
        /// The elements of a corner node of a loop that one quad can take the place of: its one element when it is a
        /// quad that holds the nodes before and after it on the loop as well, far being the node across from it; or its
        /// two quads, one with the node before it and one with the node after it, that share an edge into the face, far
        /// being the inner end of that edge and joinedQuad what is left of them once the corner quad is cut off, the
        /// nodes before and after it and itself standing for the shared copy as the node before it. A far node in only
        /// two elements besides the one quad becomes the shared copy itself (farShared): those two elements, one with
        /// the node before the corner and one with the node after it, join into joinedQuad without it. The elements of
        /// the nodes before and after the corner left besides these must share no node but far.
        /// </summary>
        private static bool TryGetCornerElements(RowFace face, int node, int previous, int next,
                                                 out int[] cornerElements, out int far, out bool farShared,
                                                 out int[] joinedQuad)
        {
            cornerElements = null;
            far = -1;
            farShared = false;
            joinedQuad = null;
            List<int> nodeElements = face.NodeElements[node];
            if (nodeElements == null || nodeElements.Any(e => face.Elements[e].Length != 4)) return false;
            if (nodeElements.Count == 1)
            {
                int[] element = face.Elements[nodeElements[0]];
                if (!element.Contains(previous) || !element.Contains(next)) return false;
                far = element[(Array.IndexOf(element, node) + 2) % 4];
                List<int> farElements = face.NodeElements[far].Where(e => e != nodeElements[0]).ToList();
                if (farElements.Count < 2) return false;
                if (farElements.Count == 2)
                {
                    if (far < face.NumOfFixedNodes || farElements.Any(e => face.Elements[e].Length != 4)) return false;
                    int[] firstFarElement = face.Elements[farElements[0]];
                    int[] secondFarElement = face.Elements[farElements[1]];
                    if (!firstFarElement.Contains(previous))
                    {
                        int[] swap = firstFarElement;
                        firstFarElement = secondFarElement;
                        secondFarElement = swap;
                    }
                    if (!firstFarElement.Contains(previous) || !secondFarElement.Contains(next)) return false;
                    int[] firstRotated = GetRotated(firstFarElement, previous);
                    int[] secondRotated = GetRotated(secondFarElement, next);
                    if (firstRotated[2] != secondRotated[2]) return false;
                    if (firstRotated[3] == far && secondRotated[1] == far)
                        joinedQuad = new int[] { previous, firstRotated[1], firstRotated[2], secondRotated[3] };
                    else if (firstRotated[1] == far && secondRotated[3] == far)
                        joinedQuad = new int[] { previous, secondRotated[1], secondRotated[2], firstRotated[3] };
                    else return false;
                    if (joinedQuad.Distinct().Count() != 4) return false;
                    farShared = true;
                    cornerElements = new int[] { nodeElements[0] }.Concat(farElements).ToArray();
                    return true;
                }
                cornerElements = new int[] { nodeElements[0] };
                return AreApart(face, previous, next, cornerElements, far);
            }
            if (nodeElements.Count != 2) return false;
            int first = face.Elements[nodeElements[0]].Contains(previous) ? nodeElements[0] : nodeElements[1];
            int second = first == nodeElements[0] ? nodeElements[1] : nodeElements[0];
            int[] firstElement = face.Elements[first];
            int[] secondElement = face.Elements[second];
            if (!firstElement.Contains(previous) || firstElement.Contains(next) || !secondElement.Contains(next) ||
                secondElement.Contains(previous)) return false;
            int[] shared = firstElement.Intersect(secondElement).Where(other => other != node).ToArray();
            if (shared.Length != 1 || shared[0] < face.NumOfFixedNodes) return false;
            // Each quad loses its corner and the loop node in it, the triangles left join along their shared edge
            int[] firstTriangle = GetCollapsed(firstElement, previous, node, next);
            int[] secondTriangle = GetCollapsed(secondElement, previous, node, next);
            if (firstTriangle.Length != 3 || secondTriangle.Length != 3) return false;
            if (secondTriangle[2] == firstTriangle[1])
                joinedQuad = new int[] { previous, secondTriangle[1], secondTriangle[2], firstTriangle[2] };
            else if (firstTriangle[2] == secondTriangle[1])
                joinedQuad = new int[] { previous, firstTriangle[1], firstTriangle[2], secondTriangle[2] };
            else return false;
            if (joinedQuad.Distinct().Count() != 4 || face.NodeElements[shared[0]].Count < 4) return false;
            cornerElements = new int[] { first, second };
            far = shared[0];
            return AreApart(face, previous, next, cornerElements, far);
        }
        /// <summary>
        /// Whether the elements of the nodes before and after a corner node of a loop, besides the corner elements,
        /// share no node but far.
        /// </summary>
        private static bool AreApart(RowFace face, int previous, int next, int[] cornerElements, int far)
        {
            HashSet<int> previousNodes = new HashSet<int>(face.NodeElements[previous].Except(cornerElements)
                                                              .SelectMany(e => face.Elements[e]));
            return !face.NodeElements[next].Except(cornerElements).SelectMany(e => face.Elements[e])
                        .Any(other => other != far && previousNodes.Contains(other));
        }
        /// <summary>
        /// The element starting at the node.
        /// </summary>
        private static int[] GetRotated(int[] element, int node)
        {
            int start = Array.IndexOf(element, node);
            return element.Skip(start).Concat(element.Take(start)).ToArray();
        }
        /// <summary>
        /// The element with the nodes before and after a corner node of a loop and the corner node itself all put in
        /// place of the node before it, repeated nodes dropped, starting at that node.
        /// </summary>
        private static int[] GetCollapsed(int[] element, int previous, int node, int next)
        {
            int[] mapped = element.Select(other => other == node || other == next ? previous : other).ToArray();
            List<int> collapsed = new List<int>();
            for (int k = 0; k < mapped.Length; k++)
            {
                if (mapped[k] != mapped[(k + mapped.Length - 1) % mapped.Length]) collapsed.Add(mapped[k]);
            }
            int start = collapsed.IndexOf(previous);
            if (start < 0) return collapsed.ToArray();
            return collapsed.Skip(start).Concat(collapsed.Take(start)).ToArray();
        }
        /// <summary>
        /// The inner node at the other end of the one edge into the face of a node of a loop in two quads and no other
        /// element: the node both quads share besides it.
        /// </summary>
        private static bool TryGetRowPartner(RowFace face, int node, int previous, int next, out int partner)
        {
            partner = -1;
            List<int> nodeElements = face.NodeElements[node];
            if (nodeElements == null || nodeElements.Count != 2) return false;
            List<int>[] neighbours = new List<int>[2];
            for (int k = 0; k < 2; k++)
            {
                int[] element = face.Elements[nodeElements[k]];
                if (element.Length != 4) return false;
                int c = Array.IndexOf(element, node);
                neighbours[k] = new List<int> { element[(c + 1) % 4], element[(c + 3) % 4] };
            }
            int[] shared = neighbours[0].Intersect(neighbours[1]).Where(other => other != previous && other != next)
                                        .ToArray();
            if (shared.Length != 1 || shared[0] < face.NumOfFixedNodes) return false;
            partner = shared[0];
            return true;
        }
        /// <summary>
        /// Replaces the elements of the face: the fixed nodes stay, the others are written as new nodes.
        /// </summary>
        private static void Write(RowFace face, int[][] elements, double[][] xyz, double[][] uv, bool quads)
        {
            IntPtr[] fixedNodeTags = face.NodeTags.Take(face.NumOfFixedNodes).ToArray();
            double[][] innerUv = uv.Skip(face.NumOfFixedNodes).ToArray();
            double[][] innerXyz = xyz.Skip(face.NumOfFixedNodes).ToArray();
            GmshThreeBlockMesher.ReplaceSurfaceElements(face.SurfaceId, fixedNodeTags, elements, innerUv, innerXyz,
                                                        face.Reversed, quads);
        }
        /// <summary>
        /// Turns the elements read from gmsh one way round whatever the way the loop of the face is listed, which
        /// turns the normal of its surface and with it the elements a structured mesher lays: when the sum of their
        /// area vectors points against the first axis it has a share of above WindingAxisShare, every element is
        /// listed backwards and the nodes are numbered again in the order the elements then meet them, the fixed ones
        /// first, so that the mesh reads as that of the face listed the other way. A mesh whose area vectors cancel,
        /// as on a closed face, is left as it is. Returns whether the elements were turned, for Write to turn them
        /// back.
        /// </summary>
        private static bool TurnOneWay(int numOfFixedNodes, List<IntPtr> nodeTags, ref double[][] xyz,
                                       ref double[][] uv, ref int[][] elements)
        {
            int numOfNodes = nodeTags.Count;
            double[][] points = xyz;
            double[] area = new double[3];
            double absoluteArea = 0;
            foreach (var element in elements)
            {
                double[] elementArea = new double[3];
                for (int c = 1; c + 1 < element.Length; c++)
                    elementArea = Add(elementArea, Cross(Subtract(points[element[c]], points[element[0]]),
                                                         Subtract(points[element[c + 1]], points[element[0]])));
                area = Add(area, elementArea);
                absoluteArea += Math.Sqrt(Dot(elementArea, elementArea));
            }
            double areaLength = Math.Sqrt(Dot(area, area));
            if (!(areaLength > WindingMinAreaShare * absoluteArea)) return false;
            if (area[Enumerable.Range(0, 3).First(d => Math.Abs(area[d]) > WindingAxisShare * areaLength)] >= 0)
                return false;
            int[][] turned = elements.Select(element => element.Reverse().ToArray()).ToArray();
            int[] index = Enumerable.Repeat(-1, numOfNodes).ToArray();
            List<int> order = new List<int>();
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var node in turned.SelectMany(element => element))
                {
                    if (index[node] >= 0 || (node < numOfFixedNodes) != (pass == 0)) continue;
                    index[node] = order.Count;
                    order.Add(node);
                }
            }
            if (order.Count != numOfNodes) return false;
            IntPtr[] orderedTags = order.Select(node => nodeTags[node]).ToArray();
            nodeTags.Clear();
            nodeTags.AddRange(orderedTags);
            double[][] parameters = uv;
            xyz = order.Select(node => points[node]).ToArray();
            uv = order.Select(node => parameters[node]).ToArray();
            elements = turned.Select(element => element.Select(node => index[node]).ToArray()).ToArray();
            return true;
        }
        /// <summary>
        /// Places the copies of the nodes their steps into the face along their ways, on the surface, from index
        /// firstIndex of the given arrays on.
        /// </summary>
        private static bool PlaceCopies(int surfaceId, List<int> copiedNodes, Dictionary<int, double[]> nodeDirection,
                                        Dictionary<int, double> nodeStep, double[][] xyz, int firstIndex,
                                        double[][] rowXyz, double[][] rowUv)
        {
            double[] points = new double[3 * copiedNodes.Count];
            for (int k = 0; k < copiedNodes.Count; k++)
            {
                int node = copiedNodes[k];
                for (int d = 0; d < 3; d++) points[3 * k + d] = xyz[node][d] + nodeStep[node] * nodeDirection[node][d];
            }
            double[] closest;
            double[] parameters = null;
            double verbosity = Gmsh.Option.GetNumber("General.Verbosity");
            Gmsh.Option.SetNumber("General.Verbosity", 1);
            try
            {
                Gmsh.Model.GetClosestPoint(2, surfaceId, points, out closest, out _);
                if (closest != null && closest.Length == points.Length)
                    Gmsh.Model.GetParametrization(2, surfaceId, closest, out parameters);
            }
            finally
            {
                Gmsh.Option.SetNumber("General.Verbosity", verbosity);
            }
            if (closest == null || closest.Length != points.Length || parameters == null ||
                parameters.Length != 2 * copiedNodes.Count) return false;
            for (int k = 0; k < copiedNodes.Count; k++)
            {
                rowXyz[firstIndex + k] = new double[] { closest[3 * k], closest[3 * k + 1], closest[3 * k + 2] };
                rowUv[firstIndex + k] = new double[] { parameters[2 * k], parameters[2 * k + 1] };
                if (rowXyz[firstIndex + k].Any(double.IsNaN) || rowUv[firstIndex + k].Any(double.IsNaN)) return false;
            }
            return true;
        }
        /// <summary>
        /// The worst scaled Jacobian in space of the corners of the elements of a node.
        /// </summary>
        private static double GetWorstCorner(int node, RowFace face, double[][] xyz, double[][] normals)
        {
            double worst = 1;
            foreach (var e in face.NodeElements[node])
            {
                int[] element = face.Elements[e];
                for (int c = 0; c < element.Length; c++)
                    worst = Math.Min(worst, GmshQuadMesher.GetSpaceScaledJacobian(element, c, xyz, normals,
                                                                                  face.Orientation));
            }
            return worst;
        }
        /// <summary>
        /// The angle the elements of a boundary node fill around it, in space: the sum of their corner angles there.
        /// </summary>
        private static double GetFanAngleDeg(int node, RowFace face)
        {
            double angle = 0;
            foreach (var e in face.NodeElements[node])
            {
                int[] element = face.Elements[e];
                int n = element.Length;
                int c = Array.IndexOf(element, node);
                double[] a = Subtract(face.Xyz[element[(c + 1) % n]], face.Xyz[node]);
                double[] b = Subtract(face.Xyz[element[(c + n - 1) % n]], face.Xyz[node]);
                double lengths = Math.Sqrt(Dot(a, a) * Dot(b, b));
                if (!(lengths > 0)) continue;
                angle += Math.Acos(Math.Max(-1, Math.Min(1, Dot(a, b) / lengths)));
            }
            return angle * 180 / Math.PI;
        }
        /// <summary>
        /// The tags of the nodes of the loops that get rows on a regular side of the free mesh, a corner between a
        /// regular side and another one included. A side runs along a loop from a corner to the next one, or is the
        /// whole loop without a corner. It is regular when it keeps the boundary rule (GetSideViolations): every node
        /// of it lies in max(1, round(angle / 90 degrees)) elements and every other node of their elements in four.
        /// </summary>
        private static HashSet<IntPtr> GetRegularSideTags(RowFace face, HashSet<IntPtr> rowedTags)
        {
            HashSet<IntPtr> regularTags = new HashSet<IntPtr>();
            int[] ideals = Enumerable.Repeat(RegularValence, face.NodeTags.Count).ToArray();
            foreach (var node in face.NodeLoop.Keys) ideals[node] = GetIdealCount(node, face);
            foreach (var l in face.RowLoops)
            {
                List<int> loop = face.Loops[l];
                int count = loop.Count;
                List<int> corners = Enumerable.Range(0, count).Where(i => IsSideCorner(loop[i], face)).ToList();
                List<List<int>> sides = new List<List<int>>();
                if (corners.Count == 0) sides.Add(loop);
                for (int k = 0; k < corners.Count; k++)
                {
                    int end = k + 1 < corners.Count ? corners[k + 1] : corners[0] + count;
                    sides.Add(Enumerable.Range(corners[k], end - corners[k] + 1).Select(i => loop[i % count])
                                        .ToList());
                }
                int[] violations = GetSideViolations(face, face.Elements, sides, ideals);
                bool[] regular = Enumerable.Range(0, sides.Count)
                                           .Select(k => violations[k] == 0 &&
                                                        (rowedTags == null ||
                                                         !sides[k].All(node => rowedTags.Contains(
                                                                                  face.NodeTags[node]))))
                                           .ToArray();
                for (int k = 0; k < sides.Count; k++)
                {
                    if (!regular[k]) continue;
                    foreach (var node in sides[k]) regularTags.Add(face.NodeTags[node]);
                    // A row ending at a corner of a regular side ends NumOfLoopNeighbours nodes before it, so that the
                    // triangle at its end and the quad it is joined into stay off the quad of the free mesh at the
                    // corner
                    if (corners.Count == 0) continue;
                    for (int j = 1; j <= NumOfLoopNeighbours; j++)
                    {
                        if (!regular[(k + sides.Count - 1) % sides.Count])
                            regularTags.Add(face.NodeTags[loop[(corners[k] + count - j) % count]]);
                        if (!regular[(k + 1) % sides.Count])
                            regularTags.Add(face.NodeTags[loop[(corners[(k + 1) % corners.Count] + j) % count]]);
                    }
                }
            }
            return regularTags;
        }
        /// <summary>
        /// Whether a node of a loop is a corner that ends sides: the loop turns there by more than SideCornerTurnDeg at
        /// a point of the edges of the face, or by more than SideTipTurnDeg anywhere, as at the end of an edge inside
        /// the face.
        /// </summary>
        private static bool IsSideCorner(int node, RowFace face)
        {
            double turnDeg = Math.Abs(GetFanAngleDeg(node, face) - 180);
            return turnDeg > SideTipTurnDeg ||
                   (turnDeg > SideCornerTurnDeg && face.VertexTags.Contains(face.NodeTags[node]));
        }
        /// <summary>
        /// Whether the face is one element thin at a node of a loop: an element of the node has a node on a loop that
        /// is not one of the NumOfLoopNeighbours next nodes along its own loop on either side.
        /// </summary>
        private static bool IsThin(int node, int loop, RowFace face)
        {
            int count = face.Loops[loop].Count;
            int position = face.NodePosition[node];
            int otherLoop;
            foreach (var e in face.NodeElements[node])
            {
                foreach (var other in face.Elements[e])
                {
                    if (other == node || !face.NodeLoop.TryGetValue(other, out otherLoop)) continue;
                    if (otherLoop != loop) return true;
                    int steps = Math.Abs(face.NodePosition[other] - position);
                    if (Math.Min(steps, count - steps) > NumOfLoopNeighbours) return true;
                }
            }
            return false;
        }
        /// <summary>
        /// The distance from a node to the nearest side of its elements that does not end at it.
        /// </summary>
        private static double GetClearance(int node, RowFace face)
        {
            double clearance = double.MaxValue;
            foreach (var e in face.NodeElements[node])
            {
                int[] element = face.Elements[e];
                int n = element.Length;
                for (int c = 0; c < n; c++)
                {
                    int a = element[c];
                    int b = element[(c + 1) % n];
                    if (a == node || b == node) continue;
                    clearance = Math.Min(clearance, GetSegmentDistance(face.Xyz[node], face.Xyz[a], face.Xyz[b]));
                }
            }
            return clearance;
        }
        private static double GetSegmentDistance(double[] p, double[] a, double[] b)
        {
            double[] ab = Subtract(b, a);
            double[] ap = Subtract(p, a);
            double length2 = Dot(ab, ab);
            double t = length2 > 0 ? Math.Max(0, Math.Min(1, Dot(ap, ab) / length2)) : 0;
            double[] closest = new double[] { a[0] + t * ab[0], a[1] + t * ab[1], a[2] + t * ab[2] };
            return GetDistance(p, closest);
        }
        private static double GetDistance(double[] a, double[] b)
        {
            double[] ab = Subtract(b, a);
            return Math.Sqrt(Dot(ab, ab));
        }
        private static double[] Subtract(double[] a, double[] b)
        {
            return new double[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        }
        private static double[] Add(double[] a, double[] b)
        {
            return new double[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
        }
        private static double[] Scale(double[] a, double factor)
        {
            return new double[] { factor * a[0], factor * a[1], factor * a[2] };
        }
        private static double Dot(double[] a, double[] b)
        {
            return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        }
        private static double[] Cross(double[] a, double[] b)
        {
            return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
        private static bool Normalize(double[] a)
        {
            double length = Math.Sqrt(Dot(a, a));
            if (!(length > 1E-12)) return false;
            for (int d = 0; d < 3; d++) a[d] /= length;
            return true;
        }
    }
}
