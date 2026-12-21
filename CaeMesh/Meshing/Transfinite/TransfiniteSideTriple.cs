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
    /// The three sides of a three-sided structured face, each a chain of edges, meshed as three blocks of quads around
    /// one inner node. The inner line from that node to side k carries L(k) elements and side k carries
    /// L(k - 1) + L(k + 1), so the sides need an even sum and every one of them fewer elements than the other two
    /// together: then every inner line carries at least one.
    /// </summary>
    public class TransfiniteSideTriple
    {
        // Variables
        public int FaceId;
        public int[][] Sides;


        // Constructors
        public TransfiniteSideTriple(int faceId, int[][] sides)
        {
            FaceId = faceId;
            Sides = sides;
        }


        // Methods
        /// <summary>
        /// The number of elements on the inner line from the inner node to side k, from the numbers on the sides.
        /// </summary>
        public static int GetInnerLineCount(int[] sideCounts, int k)
        {
            return (sideCounts[(k + 2) % 3] + sideCounts[(k + 1) % 3] - sideCounts[k]) / 2;
        }
        /// <summary>
        /// The parts of the sides the inner lines of a face of three, five, six or seven sides take, by the lengths of
        /// the sides as GetInnerLineCounts gives the numbers by their numbers: side k is split L(k - 1) from corner k.
        /// Null when a ring is of even length.
        /// </summary>
        public static double[] GetInnerLineShares(double[] sideLengths)
        {
            int n = sideLengths.Length;
            double[] lines = new double[n];
            bool[] done = new bool[n];
            for (int start = 0; start < n; start++)
            {
                if (done[start]) continue;
                List<int> ring = new List<int>();
                for (int k = start; !done[k]; k = (k + 2) % n)
                {
                    done[k] = true;
                    ring.Add(k);
                }
                if (ring.Count % 2 == 0) return null;
                double first = 0;
                for (int m = 0; m < ring.Count; m++) first += (m % 2 == 0 ? 1 : -1) * sideLengths[(ring[m] + 1) % n];
                lines[ring[0]] = 0.5 * first;
                for (int m = 0; m + 1 < ring.Count; m++)
                    lines[ring[m + 1]] = sideLengths[(ring[m] + 1) % n] - lines[ring[m]];
            }
            return lines;
        }
        public static bool AreCountsValid(int[] sideCounts)
        {
            return GetInnerLineCounts(sideCounts) != null;
        }
        /// <summary>
        /// The numbers of elements on the inner lines of a face of three, five or six sides meshed as that many
        /// blocks of quads around one inner node, from the numbers on its sides, or null when the sides allow none:
        /// side k carries L(k - 1) + L(k + 1). Going round by two the lines make one ring of five, or two of three for
        /// six sides, and along a ring of odd length the sides between give its first line by their alternating sum,
        /// which must be even, and the others one after the other; every line carries at least one element. A ring
        /// of even length, as four sides give, has no single answer and is none.
        /// </summary>
        public static int[] GetInnerLineCounts(int[] sideCounts)
        {
            int n = sideCounts.Length;
            int[] lines = new int[n];
            bool[] done = new bool[n];
            for (int start = 0; start < n; start++)
            {
                if (done[start]) continue;
                List<int> ring = new List<int>();
                for (int k = start; !done[k]; k = (k + 2) % n)
                {
                    done[k] = true;
                    ring.Add(k);
                }
                if (ring.Count % 2 == 0) return null;
                int sum = 0;
                for (int m = 0; m < ring.Count; m++) sum += (m % 2 == 0 ? 1 : -1) * sideCounts[(ring[m] + 1) % n];
                if (sum % 2 != 0) return null;
                lines[ring[0]] = sum / 2;
                for (int m = 0; m + 1 < ring.Count; m++)
                    lines[ring[m + 1]] = sideCounts[(ring[m] + 1) % n] - lines[ring[m]];
                foreach (var k in ring)
                {
                    if (lines[k] < 1) return null;
                }
            }
            return lines;
        }
    }
}
