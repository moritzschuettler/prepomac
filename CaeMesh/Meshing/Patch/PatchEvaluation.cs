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
    /// How a region of a PatchGraph is meshed and the quality of its trial grid: a lattice laid by SubmapMapping over a
    /// region without holes, with the direction of its lattice at the start of every piece of the outer cycle and the
    /// number of quarter turns the lattice takes along the piece, or an annulus between the outer cycle and its one
    /// hole, joined by straight radial lines.
    /// </summary>
    public class PatchEvaluation
    {
        // Variables
        private readonly bool _annulus;
        private readonly int[] _directions;
        private readonly int[] _edgeTurns;
        private readonly double _minQuality;
        private readonly double _meanQuality;
        private readonly double _sizeRatio;


        // Properties
        public bool IsAnnulus { get { return _annulus; } }
        public int[] Directions { get { return _directions; } }
        public int[] EdgeTurns { get { return _edgeTurns; } }
        public double MinQuality { get { return _minQuality; } }
        public double MeanQuality { get { return _meanQuality; } }
        /// <summary>
        /// The ratio of the largest to the smallest quad of the trial grid by their areas.
        /// </summary>
        public double SizeRatio { get { return _sizeRatio; } }


        // Constructors
        public PatchEvaluation(bool annulus, int[] directions, int[] edgeTurns, double minQuality, double meanQuality,
                               double sizeRatio)
        {
            _annulus = annulus;
            _directions = directions;
            _edgeTurns = edgeTurns;
            _minQuality = minQuality;
            _meanQuality = meanQuality;
            _sizeRatio = sizeRatio;
        }
    }
}
