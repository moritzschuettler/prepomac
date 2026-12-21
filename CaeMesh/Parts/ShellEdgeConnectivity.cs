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
using CaeGlobals;

namespace CaeMesh
{
    /// <summary>
    /// The edges of the surface cells of shell parts by the number of cells that meet at them: one cell at a free
    /// edge and three or more at a junction, while two cells make the ordinary edge that connects two faces. The
    /// parts of a mesh are connected by the nodes they share. The sub parts of a compound geometry part are each
    /// tessellated on their own, so they are connected by the model edges the compound finds on more than one of them.
    /// </summary>
    public static class ShellEdgeConnectivity
    {
        // Methods                                                                                                                  
        public static Dictionary<int[], int> GetCellEdgeCounts(IEnumerable<BasePart> parts)
        {
            int count;
            int[] key;
            Dictionary<int[], int> cellEdgeCounts = new Dictionary<int[], int>(new CompareIntArray());
            //
            foreach (BasePart part in parts)
            {
                if (part.Visualization == null || part.Visualization.Cells == null) continue;
                //
                foreach (int[] cell in part.Visualization.Cells)
                {
                    foreach (int[] cellEdge in FeMesh.GetVisualizationEdgeCells(cell, ElementFaceType.Face))
                    {
                        key = GetCellEdgeKey(cellEdge);
                        if (key == null) continue;
                        //
                        cellEdgeCounts.TryGetValue(key, out count);
                        cellEdgeCounts[key] = count + 1;
                    }
                }
            }
            return cellEdgeCounts;
        }
        /// <summary>
        /// The cells of the other sub parts of a compound part that meet at the cell edges of a sub part, which lie
        /// on the model edges the sub part shares with them. The counts of the sub parts are kept by their names.
        /// </summary>
        public static Dictionary<int[], int> GetCellEdgeCountsOfOtherSubParts(
            CompoundGeometryPart compoundPart, BasePart subPart, FeMesh mesh,
            Dictionary<string, Dictionary<int[], int>> cellEdgeCountsByPartName)
        {
            Dictionary<int, string[]> subPartNamesByEdgeId;
            Dictionary<int, int[]> subPartEdgeIdsByEdgeId;
            if (!compoundPart.GetSharedEdges(mesh).GetSubPartsOfSharedEdges(subPart.Name, out subPartNamesByEdgeId,
                                                                           out subPartEdgeIdsByEdgeId)) return null;
            //
            int count;
            int[] key;
            int[] subPartEdgeIds;
            BasePart otherSubPart;
            Dictionary<int[], int> otherCellEdgeCounts = new Dictionary<int[], int>(new CompareIntArray());
            //
            foreach (var entry in subPartNamesByEdgeId)
            {
                count = 0;
                subPartEdgeIds = subPartEdgeIdsByEdgeId[entry.Key];
                for (int i = 0; i < entry.Value.Length; i++)
                {
                    if (entry.Value[i] == subPart.Name || !mesh.Parts.TryGetValue(entry.Value[i], out otherSubPart)) continue;
                    //
                    count += GetModelEdgeCellCount(otherSubPart, subPartEdgeIds[i],
                                                   GetCellEdgeCounts(otherSubPart, cellEdgeCountsByPartName));
                }
                if (count == 0) continue;
                //
                foreach (int edgeCellId in subPart.Visualization.EdgeCellIdsByEdge[entry.Key])
                {
                    key = GetCellEdgeKey(subPart.Visualization.EdgeCells[edgeCellId]);
                    if (key != null) otherCellEdgeCounts[key] = count;
                }
            }
            return otherCellEdgeCounts;
        }
        public static Dictionary<int[], int> GetCellEdgeCounts(
            BasePart part, Dictionary<string, Dictionary<int[], int>> cellEdgeCountsByPartName)
        {
            Dictionary<int[], int> cellEdgeCounts;
            if (!cellEdgeCountsByPartName.TryGetValue(part.Name, out cellEdgeCounts))
            {
                cellEdgeCounts = GetCellEdgeCounts(new BasePart[] { part });
                cellEdgeCountsByPartName.Add(part.Name, cellEdgeCounts);
            }
            return cellEdgeCounts;
        }
        /// <summary>
        /// The free and the junction edges of a part with the visualization cell each is an edge of: the only cell of
        /// a free edge and the first cell of a junction edge.
        /// </summary>
        public static void GetFreeAndJunctionEdges(BasePart part, Dictionary<int[], int> cellEdgeCounts,
                                                   Dictionary<int[], int> otherCellEdgeCounts,
                                                   out int[][] freeEdges, out int[] freeEdgeCellIds,
                                                   out int[][] junctionEdges, out int[] junctionEdgeCellIds)
        {
            int count;
            int otherCount;
            int[] key;
            int[][] cells = part.Visualization.Cells;
            List<int[]> freeEdgeList = new List<int[]>();
            List<int> freeEdgeCellIdList = new List<int>();
            List<int[]> junctionEdgeList = new List<int[]>();
            List<int> junctionEdgeCellIdList = new List<int>();
            HashSet<int[]> addedEdges = new HashSet<int[]>(new CompareIntArray());
            //
            for (int i = 0; i < cells.Length; i++)
            {
                foreach (int[] cellEdge in FeMesh.GetVisualizationEdgeCells(cells[i], ElementFaceType.Face))
                {
                    key = GetCellEdgeKey(cellEdge);
                    if (key == null || !cellEdgeCounts.TryGetValue(key, out count)) continue;
                    //
                    if (otherCellEdgeCounts != null && otherCellEdgeCounts.TryGetValue(key, out otherCount))
                        count += otherCount;
                    if (count == 2 || !addedEdges.Add(key)) continue;
                    //
                    if (count == 1)
                    {
                        freeEdgeList.Add(cellEdge);
                        freeEdgeCellIdList.Add(i);
                    }
                    else
                    {
                        junctionEdgeList.Add(cellEdge);
                        junctionEdgeCellIdList.Add(i);
                    }
                }
            }
            freeEdges = freeEdgeList.ToArray();
            freeEdgeCellIds = freeEdgeCellIdList.ToArray();
            junctionEdges = junctionEdgeList.ToArray();
            junctionEdgeCellIds = junctionEdgeCellIdList.ToArray();
        }
        /// <summary>
        /// The model edge cells of a part that lie on the given edges.
        /// </summary>
        public static HashSet<int> GetEdgeCellIds(BasePart part, int[][] freeEdges, int[][] junctionEdges)
        {
            int[] key;
            HashSet<int> edgeCellIds = new HashSet<int>();
            int[][] edgeCells = part.Visualization.EdgeCells;
            if (edgeCells == null) return edgeCellIds;
            //
            HashSet<int[]> edges = new HashSet<int[]>(new CompareIntArray());
            foreach (int[][] edgeGroup in new int[][][] { freeEdges, junctionEdges })
            {
                foreach (int[] edge in edgeGroup)
                {
                    key = GetCellEdgeKey(edge);
                    if (key != null) edges.Add(key);
                }
            }
            for (int i = 0; i < edgeCells.Length; i++)
            {
                key = GetCellEdgeKey(edgeCells[i]);
                if (key != null && edges.Contains(key)) edgeCellIds.Add(i);
            }
            return edgeCellIds;
        }
        private static int GetModelEdgeCellCount(BasePart part, int edgeId, Dictionary<int[], int> cellEdgeCounts)
        {
            int count;
            int maxCount = 0;
            int[] key;
            foreach (int edgeCellId in part.Visualization.EdgeCellIdsByEdge[edgeId])
            {
                key = GetCellEdgeKey(part.Visualization.EdgeCells[edgeCellId]);
                if (key != null && cellEdgeCounts.TryGetValue(key, out count) && count > maxCount) maxCount = count;
            }
            return maxCount;
        }
        // A collapsed cell has an edge of a single node, which is no edge
        private static int[] GetCellEdgeKey(int[] cellEdge)
        {
            int[] key = (int[])cellEdge.Clone();
            Array.Sort(key);
            if (key[0] == key[1] || (key.Length == 3 && key[1] == key[2])) return null;
            return key;
        }
    }
}
