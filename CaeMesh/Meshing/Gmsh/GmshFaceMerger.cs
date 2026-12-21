// PrePoMax for macOS - meshing a shell across the boundaries of its faces.
//
// A shell made from a solid keeps every line of the CAD model, and a mesher that meshes face by face puts nodes on
// all of them: a sliver face becomes sliver elements, a short edge a small element. Here the faces that join smoothly
// are gathered into regions, each given to gmsh as a compound surface, which gmsh meshes as one surface: the lines
// inside a region no longer carry nodes.
//
// What the trials on a bicycle frame of 709 faces showed, and what the rules below come from:
//  - A region must be a disc, or gmsh cannot flatten it, and it must stay small against the part: with no limit a
//    region of 238 faces took four minutes and came out worse than the faces meshed one by one, limited to about 36
//    element sizes the mesh took eight seconds and the number of poor elements fell from 414 to 109.
//  - gmsh puts the elements of a region back on the CAD faces by default (Mesh.CompoundClassify 1). That step left
//    elements with deleted nodes from time to time and crashed the second order, so it is turned off: the elements
//    stay on the surface gmsh made for the region, and the mesh of the faces and lines the region replaces is cleared.
//  - The boundary curves of a region are joined into one curve only where every face beside them belongs to a
//    region. A face meshed on its own keeps the nodes of the single curves, and a joined curve beside it left the seam
//    between the two open.

using System;
using System.Collections.Generic;
using System.Linq;
using GmshCommon;

namespace CaeMesh
{
    internal class GmshFaceMerger
    {
        // Variables
        private readonly List<int[]> _regions = new List<int[]>();
        private readonly List<int[]> _chains = new List<int[]>();
        private readonly HashSet<int> _replacedSurfaceIds = new HashSet<int>();
        private readonly HashSet<int> _replacedEdgeIds = new HashSet<int>();
        private readonly HashSet<int> _replacedVertexIds = new HashSet<int>();


        // Properties
        public int NumberOfRegions { get { return _regions.Count; } }
        public int NumberOfMergedFaces { get { return _replacedSurfaceIds.Count; } }
        public int NumberOfRemovedEdges { get { return _replacedEdgeIds.Count; } }
        public HashSet<int> ReplacedSurfaceIds { get { return _replacedSurfaceIds; } }


        // Methods
        /// <summary>
        /// Gathers the faces that join at less than the angle into regions no larger than the size and tells gmsh to
        /// mesh each as one surface. The edges to keep stay boundaries of their faces - the edges the user gave a
        /// number of elements or an element size.
        /// </summary>
        public static GmshFaceMerger Merge(double angleDeg, double maxSize, HashSet<int> keptEdgeIds)
        {
            GmshFaceMerger merger = new GmshFaceMerger();
            if (keptEdgeIds == null) keptEdgeIds = new HashSet<int>();
            double cosAngle = Math.Cos(angleDeg * Math.PI / 180);
            //
            Tuple<int, int>[] dimTags;
            Gmsh.Model.GetEntities(out dimTags, 2);
            int[] surfaceIds = dimTags.Select(dimTag => dimTag.Item2).ToArray();
            // The edges of each face, an edge a face meets on both sides - a seam - listed twice
            Dictionary<int, int[]> surfaceIdEdgeIds = new Dictionary<int, int[]>();
            Dictionary<int, List<int>> edgeIdSurfaceIds = new Dictionary<int, List<int>>();
            Dictionary<int, double[]> surfaceIdBox = new Dictionary<int, double[]>();
            foreach (int surfaceId in surfaceIds)
            {
                Tuple<int, int>[] boundary;
                Gmsh.Model.GetBoundary(new[] { Tuple.Create(2, surfaceId) }, out boundary, false, false, false);
                int[] edgeIds = boundary.Select(dimTag => Math.Abs(dimTag.Item2)).ToArray();
                surfaceIdEdgeIds[surfaceId] = edgeIds;
                foreach (int edgeId in edgeIds)
                {
                    List<int> faces;
                    if (!edgeIdSurfaceIds.TryGetValue(edgeId, out faces)) edgeIdSurfaceIds[edgeId] = faces = new List<int>();
                    faces.Add(surfaceId);
                }
                double x1, y1, z1, x2, y2, z2;
                Gmsh.Model.GetBoundingBox(2, surfaceId, out x1, out y1, out z1, out x2, out y2, out z2);
                surfaceIdBox[surfaceId] = new double[] { x1, y1, z1, x2, y2, z2 };
            }
            Dictionary<int, int[]> edgeIdVertexIds = new Dictionary<int, int[]>();
            foreach (int edgeId in edgeIdSurfaceIds.Keys)
            {
                int[] vertexIds;
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                edgeIdVertexIds[edgeId] = vertexIds.Select(id => Math.Abs(id)).ToArray();
            }
            // The edges two faces join smoothly at, the longest first, so that the regions grow along the long lines
            List<Tuple<double, int>> smoothEdges = new List<Tuple<double, int>>();
            foreach (var entry in edgeIdSurfaceIds)
            {
                if (entry.Value.Count != 2 || entry.Value[0] == entry.Value[1] || keptEdgeIds.Contains(entry.Key)) continue;
                if (!IsSmooth(entry.Key, entry.Value[0], entry.Value[1], cosAngle)) continue;
                double length = 0;
                try { Gmsh.Model.OCC.GetMass(1, entry.Key, out length); } catch { }
                smoothEdges.Add(Tuple.Create(length, entry.Key));
            }
            // Regions
            Dictionary<int, HashSet<int>> surfaceIdRegion = surfaceIds.ToDictionary(id => id, id => new HashSet<int> { id });
            foreach (var smoothEdge in smoothEdges.OrderByDescending(edge => edge.Item1).ThenBy(edge => edge.Item2))
            {
                List<int> faces = edgeIdSurfaceIds[smoothEdge.Item2];
                HashSet<int> region1 = surfaceIdRegion[faces[0]];
                HashSet<int> region2 = surfaceIdRegion[faces[1]];
                if (region1 == region2) continue;
                HashSet<int> union = new HashSet<int>(region1);
                union.UnionWith(region2);
                if (maxSize > 0 && GetDiagonal(union, surfaceIdBox) > maxSize) continue;
                if (!IsDisc(union, surfaceIdEdgeIds, edgeIdVertexIds)) continue;
                // An edge to keep must not end up inside a region
                if (keptEdgeIds.Any(edgeId => edgeIdSurfaceIds.TryGetValue(edgeId, out List<int> keptFaces) &&
                                              keptFaces.All(union.Contains))) continue;
                foreach (int surfaceId in union) surfaceIdRegion[surfaceId] = union;
            }
            HashSet<int>[] regions = surfaceIdRegion.Values.Distinct().Where(region => region.Count > 1)
                                                    .OrderBy(region => region.Min()).ToArray();
            if (regions.Length == 0) return merger;
            // The edges inside a region, which the region replaces, and the edges between the regions
            HashSet<int> boundaryEdgeIds = new HashSet<int>();
            foreach (var entry in edgeIdSurfaceIds)
            {
                List<int> faces = entry.Value;
                bool inside = faces.Count == 2 && surfaceIdRegion[faces[0]] == surfaceIdRegion[faces[1]] &&
                              surfaceIdRegion[faces[0]].Count > 1;
                if (inside) merger._replacedEdgeIds.Add(entry.Key);
                else boundaryEdgeIds.Add(entry.Key);
            }
            // The boundary edges that continue each other between the same two regions are joined into one curve
            Dictionary<int, List<int>> vertexIdBoundaryEdgeIds = new Dictionary<int, List<int>>();
            foreach (int edgeId in boundaryEdgeIds)
            {
                foreach (int vertexId in edgeIdVertexIds[edgeId].Distinct())
                {
                    List<int> edges;
                    if (!vertexIdBoundaryEdgeIds.TryGetValue(vertexId, out edges))
                        vertexIdBoundaryEdgeIds[vertexId] = edges = new List<int>();
                    edges.Add(edgeId);
                }
            }
            Func<int, bool> canJoin = edgeId => !keptEdgeIds.Contains(edgeId) && edgeIdVertexIds[edgeId].Distinct().Count() == 2 &&
                                                edgeIdSurfaceIds[edgeId].All(surfaceId => surfaceIdRegion[surfaceId].Count > 1);
            Dictionary<int, int> parent = boundaryEdgeIds.ToDictionary(id => id, id => id);
            foreach (var entry in vertexIdBoundaryEdgeIds)
            {
                if (entry.Value.Count != 2 || entry.Value[0] == entry.Value[1]) continue;
                int edge1 = entry.Value[0];
                int edge2 = entry.Value[1];
                if (!canJoin(edge1) || !canJoin(edge2)) continue;
                if (!SameRegions(edgeIdSurfaceIds[edge1], edgeIdSurfaceIds[edge2], surfaceIdRegion)) continue;
                if (!ContinuesAt(entry.Key, edge1, edge2, cosAngle)) continue;
                parent[Find(parent, edge1)] = Find(parent, edge2);
            }
            int[][] chains = boundaryEdgeIds.GroupBy(id => Find(parent, id)).Where(group => group.Count() > 1)
                                            .Select(group => group.OrderBy(id => id).ToArray())
                                            .OrderBy(chain => chain[0]).ToArray();
            // gmsh
            Gmsh.Option.SetNumber("Mesh.CompoundClassify", 0);
            foreach (HashSet<int> region in regions)
            {
                int[] ids = region.OrderBy(id => id).ToArray();
                Gmsh.Model.Mesh.SetCompound(2, ids);
                merger._regions.Add(ids);
                merger._replacedSurfaceIds.UnionWith(ids);
            }
            foreach (int[] chain in chains)
            {
                Gmsh.Model.Mesh.SetCompound(1, chain);
                merger._chains.Add(chain);
                merger._replacedEdgeIds.UnionWith(chain);
            }
            // The vertices no edge is left at: those inside a region and those inside a joined curve
            HashSet<int> keptVertexIds = new HashSet<int>(edgeIdVertexIds.Where(entry => !merger._replacedEdgeIds.Contains(entry.Key))
                                                                         .SelectMany(entry => entry.Value));
            foreach (int edgeId in merger._replacedEdgeIds)
            {
                foreach (int vertexId in edgeIdVertexIds[edgeId])
                {
                    if (!keptVertexIds.Contains(vertexId)) merger._replacedVertexIds.Add(vertexId);
                }
            }
            return merger;
        }
        /// <summary>
        /// Clears the mesh of the faces and the edges the regions replace. gmsh meshes them first, to flatten each
        /// region, and keeps that mesh beside the mesh of the region.
        /// </summary>
        public void ClearReplacedMeshes()
        {
            if (_replacedSurfaceIds.Count == 0) return;
            Gmsh.Model.Mesh.Clear(_replacedSurfaceIds.OrderBy(id => id).Select(id => Tuple.Create(2, id)).ToArray());
            if (_replacedEdgeIds.Count > 0)
                Gmsh.Model.Mesh.Clear(_replacedEdgeIds.OrderBy(id => id).Select(id => Tuple.Create(1, id)).ToArray());
            if (_replacedVertexIds.Count > 0)
                Gmsh.Model.Mesh.Clear(_replacedVertexIds.OrderBy(id => id).Select(id => Tuple.Create(0, id)).ToArray());
        }
        // Two faces join smoothly at an edge when their normals differ by less than the angle all along it
        private static bool IsSmooth(int edgeId, int surfaceId1, int surfaceId2, double cosAngle)
        {
            try
            {
                double[] minimum;
                double[] maximum;
                Gmsh.Model.GetParametrizationBounds(1, edgeId, out minimum, out maximum);
                if (minimum.Length < 1 || maximum.Length < 1) return false;
                foreach (double fraction in new double[] { 0.2, 0.5, 0.8 })
                {
                    double[] coor;
                    Gmsh.Model.GetValue(1, edgeId, new double[] { minimum[0] + fraction * (maximum[0] - minimum[0]) }, out coor);
                    double[] normal1 = GetNormal(surfaceId1, coor);
                    double[] normal2 = GetNormal(surfaceId2, coor);
                    if (normal1 == null || normal2 == null) return false;
                    // The two faces may be oriented either way
                    double dot = Math.Abs(normal1[0] * normal2[0] + normal1[1] * normal2[1] + normal1[2] * normal2[2]);
                    if (dot < cosAngle) return false;
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
        private static double[] GetNormal(int surfaceId, double[] coor)
        {
            double[] parametricCoor;
            double[] normal;
            Gmsh.Model.GetParametrization(2, surfaceId, coor, out parametricCoor);
            Gmsh.Model.GetNormal(surfaceId, parametricCoor, out normal);
            if (normal == null || normal.Length < 3) return null;
            double length = Math.Sqrt(normal[0] * normal[0] + normal[1] * normal[1] + normal[2] * normal[2]);
            if (length < 1E-12) return null;
            return new double[] { normal[0] / length, normal[1] / length, normal[2] / length };
        }
        // Faces that hang together are a disc when vertices - edges + faces is 1: one boundary loop and no handle
        private static bool IsDisc(HashSet<int> surfaceIds, Dictionary<int, int[]> surfaceIdEdgeIds,
                                   Dictionary<int, int[]> edgeIdVertexIds)
        {
            HashSet<int> edgeIds = new HashSet<int>();
            foreach (int surfaceId in surfaceIds) edgeIds.UnionWith(surfaceIdEdgeIds[surfaceId]);
            HashSet<int> vertexIds = new HashSet<int>();
            foreach (int edgeId in edgeIds) vertexIds.UnionWith(edgeIdVertexIds[edgeId]);
            return vertexIds.Count - edgeIds.Count + surfaceIds.Count == 1;
        }
        private static double GetDiagonal(HashSet<int> surfaceIds, Dictionary<int, double[]> surfaceIdBox)
        {
            double[] box = null;
            foreach (int surfaceId in surfaceIds)
            {
                double[] b = surfaceIdBox[surfaceId];
                if (box == null) box = (double[])b.Clone();
                else
                {
                    for (int i = 0; i < 3; i++) box[i] = Math.Min(box[i], b[i]);
                    for (int i = 3; i < 6; i++) box[i] = Math.Max(box[i], b[i]);
                }
            }
            if (box == null) return 0;
            return Math.Sqrt(Math.Pow(box[3] - box[0], 2) + Math.Pow(box[4] - box[1], 2) + Math.Pow(box[5] - box[2], 2));
        }
        private static bool SameRegions(List<int> surfaceIds1, List<int> surfaceIds2,
                                        Dictionary<int, HashSet<int>> surfaceIdRegion)
        {
            HashSet<HashSet<int>> regions1 = new HashSet<HashSet<int>>(surfaceIds1.Select(id => surfaceIdRegion[id]));
            HashSet<HashSet<int>> regions2 = new HashSet<HashSet<int>>(surfaceIds2.Select(id => surfaceIdRegion[id]));
            return surfaceIds1.Count == surfaceIds2.Count && regions1.SetEquals(regions2);
        }
        // Two edges continue each other at a vertex when their directions there differ by less than the angle
        private static bool ContinuesAt(int vertexId, int edgeId1, int edgeId2, double cosAngle)
        {
            try
            {
                double[] vertexCoor;
                Gmsh.Model.GetValue(0, vertexId, new double[0], out vertexCoor);
                double[] direction1 = GetDirectionAt(edgeId1, vertexCoor);
                double[] direction2 = GetDirectionAt(edgeId2, vertexCoor);
                if (direction1 == null || direction2 == null) return false;
                double dot = Math.Abs(direction1[0] * direction2[0] + direction1[1] * direction2[1] +
                                      direction1[2] * direction2[2]);
                return dot >= cosAngle;
            }
            catch
            {
                return false;
            }
        }
        private static double[] GetDirectionAt(int edgeId, double[] vertexCoor)
        {
            double[] minimum;
            double[] maximum;
            Gmsh.Model.GetParametrizationBounds(1, edgeId, out minimum, out maximum);
            if (minimum.Length < 1 || maximum.Length < 1) return null;
            double range = maximum[0] - minimum[0];
            double[] start;
            double[] end;
            Gmsh.Model.GetValue(1, edgeId, new double[] { minimum[0] }, out start);
            Gmsh.Model.GetValue(1, edgeId, new double[] { maximum[0] }, out end);
            bool atStart = Distance2(start, vertexCoor) <= Distance2(end, vertexCoor);
            double[] near;
            Gmsh.Model.GetValue(1, edgeId, new double[] { atStart ? minimum[0] + 0.02 * range : maximum[0] - 0.02 * range },
                                out near);
            double[] at = atStart ? start : end;
            double[] direction = new double[] { near[0] - at[0], near[1] - at[1], near[2] - at[2] };
            double length = Math.Sqrt(direction[0] * direction[0] + direction[1] * direction[1] + direction[2] * direction[2]);
            if (length < 1E-12) return null;
            return new double[] { direction[0] / length, direction[1] / length, direction[2] / length };
        }
        private static double Distance2(double[] a, double[] b)
        {
            return Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2) + Math.Pow(a[2] - b[2], 2);
        }
        private static int Find(Dictionary<int, int> parent, int id)
        {
            while (parent[id] != id)
            {
                parent[id] = parent[parent[id]];
                id = parent[id];
            }
            return id;
        }
    }
}
