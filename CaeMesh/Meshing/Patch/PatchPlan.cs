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
    /// A face split by cuts into patches, the regions of its PatchGraph, each with how it is meshed, and the worst and
    /// the area-weighted mean scaled Jacobian of their trial grids (PatchPartition). A face split along a mirror line
    /// of its own, the cuts of one half mirrored onto the other, has that line, as its point and its unit direction.
    /// </summary>
    public class PatchPlan
    {
        // Variables
        private readonly PatchGraph _graph;
        private readonly PatchRegion[] _regions;
        private readonly PatchEvaluation[] _evaluations;
        private readonly double _minQuality;
        private readonly double _meanQuality;
        private readonly double[][] _mirrorLine;


        // Properties
        public PatchGraph Graph { get { return _graph; } }
        public PatchCut[] Cuts { get { return _graph.Cuts.ToArray(); } }
        public PatchRegion[] Regions { get { return _regions; } }
        public PatchEvaluation[] Evaluations { get { return _evaluations; } }
        public double MinQuality { get { return _minQuality; } }
        public double MeanQuality { get { return _meanQuality; } }
        public double[][] MirrorLine { get { return _mirrorLine; } }


        // Constructors
        public PatchPlan(PatchGraph graph, PatchRegion[] regions, PatchEvaluation[] evaluations, double minQuality,
                         double meanQuality, double[][] mirrorLine)
        {
            _graph = graph;
            _regions = regions;
            _evaluations = evaluations;
            _minQuality = minQuality;
            _meanQuality = meanQuality;
            _mirrorLine = mirrorLine;
        }
    }
}
