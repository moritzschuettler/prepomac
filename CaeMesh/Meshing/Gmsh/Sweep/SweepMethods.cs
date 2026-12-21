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

namespace CaeMesh
{
    /// <summary>
    /// Builds the solid mesh of a swept volume from the meshed source and wall surfaces.
    ///
    /// The pipeline for one block is:
    ///
    ///   1. Read the source mesh and walk the structured wall grid to get the exact position of
    ///      every boundary node on every layer.               (SweepMeshData)
    ///   2. Fill the interior of every layer by fitting an affine transform to the layer boundary
    ///      and extending the leftover boundary residual harmonically into the interior, then once
    ///      more with a transform fitted around every node, which is kept only where it is better.
    ///                                        (SweepLayerMorph, SweepLocalFits, SweepLaplacian)
    ///   3. Project the target layer onto the target surfaces and spread the correction back along
    ///      the sweep lines so that no single element layer absorbs it.   (SweepProjector)
    ///   4. Relax the generated nodes, rejecting any move that would degrade an element.
    ///                                                        (SweepSmoother, SweepQuality)
    ///   5. Emit nodes and elements with a verified orientation.          (LayeredMeshBuilder)
    ///
    /// Everything below the top level entry point works on a SweepBlock, so a many-to-one sweep
    /// only has to supply an ordered list of blocks instead of a single one.
    /// </summary>
    public static class SweepMethods
    {
        // Variables
        private const int _maxSolverIterations = 500;
        private const double _solverTolerance = 1E-8;
        private const double _relaxation = 0.5;
        private const double _qualityTolerance = 1E-6;
        private const double _closerShare = 0.9;


        // Methods
        public static void CreateSweepMesh(HashSet<int> sourceSurfaceIds, HashSet<int> sideSurfaceIds,
                                           HashSet<int> targetSurfaceIds, int numGlobalSmoothSteps,
                                           Dictionary<int, int[]> surfaceIdEdgeIds, int volumeId,
                                           Action<string> writeOutput)
        {
            SweepBlock block = new SweepBlock(sourceSurfaceIds, sideSurfaceIds, targetSurfaceIds);
            block.VolumeId = volumeId;
            CreateSweepMesh(new SweepBlock[] { block }, numGlobalSmoothSteps, surfaceIdEdgeIds, writeOutput);
        }
        /// <summary>
        /// Sweeps an ordered list of blocks. A one-to-one sweep is the single block case; a
        /// many-to-one sweep passes the blocks in the order they stack along the sweep direction.
        /// </summary>
        /// <summary>
        /// The blocks of a ring are swept one after another, each from the cap the one before it left, so every
        /// cap is a copy of the source the ring started from. The node every interior cap node was copied from is
        /// kept, back to the meshed source, and the block closing the ring ends its sweep lines on those nodes.
        /// A revolved block in the list is built by buildRevolvedBlock where it stands, so that the blocks it feeds
        /// read what it leaves and the ones feeding it are built before it; it keeps the origins of its target nodes
        /// as a swept block does, so that a ring through it can be closed.
        /// </summary>
        public static void CreateSweepMesh(IList<SweepBlock> blocks, int numGlobalSmoothSteps,
                                           Dictionary<int, int[]> surfaceIdEdgeIds, Action<string> writeOutput,
                                           Action<SweepBlock, Dictionary<IntPtr, IntPtr>> buildRevolvedBlock = null)
        {
            Dictionary<IntPtr, IntPtr> capNodeOrigins = new Dictionary<IntPtr, IntPtr>();
            int numSweptBlocks = blocks.Count(block => !block.IsRevolved);
            int count = 0;
            foreach (var block in blocks)
            {
                if (block.IsRevolved)
                {
                    buildRevolvedBlock(block, capNodeOrigins);
                    continue;
                }
                count++;
                if (numSweptBlocks > 1) writeOutput?.Invoke("Sweep block " + count + " of " + numSweptBlocks + ".");
                CreateBlockMesh(block, numGlobalSmoothSteps, surfaceIdEdgeIds, capNodeOrigins, writeOutput);
            }
        }
        private static void CreateBlockMesh(SweepBlock block, int numGlobalSmoothSteps,
                                            Dictionary<int, int[]> surfaceIdEdgeIds,
                                            Dictionary<IntPtr, IntPtr> capNodeOrigins, Action<string> writeOutput)
        {
            // The nodes are laid twice: by the transform fitted to the whole boundary of every layer, and by the
            // transforms fitted around every node, which follow a layer that moves differently from place to place
            // but can fold one whose boundary is far from any affine image of the source. The second is kept only when
            // it inverts fewer elements or, inverting as many, raises the worst one, or keeps it and ends clearly closer
            // to the target surfaces: the worst element of a block often lies where the two agree
            SweepMeshData data = null;
            TargetProjection projection = null;
            double maxDistance = 0;
            bool flip = false;
            double minimum = 0;
            double maximum = 0;
            int numInverted = 0;
            foreach (bool localFits in new bool[] { false, true })
            {
                SweepMeshData trial = SweepMeshData.Create(block, surfaceIdEdgeIds);
                TargetProjection trialProjection;
                double trialDistance;
                bool trialFlip;
                double trialMinimum;
                double trialMaximum;
                int trialInverted;
                LayNodes(trial, block, localFits, numGlobalSmoothSteps, capNodeOrigins, out trialProjection,
                         out trialDistance, out trialFlip, out trialMinimum, out trialMaximum, out trialInverted);
                if (data == null || trialInverted < numInverted ||
                    (trialInverted == numInverted &&
                     (trialMinimum > minimum + _qualityTolerance ||
                      (trialMinimum >= minimum - _qualityTolerance && trialDistance < _closerShare * maxDistance))))
                {
                    data = trial;
                    projection = trialProjection;
                    maxDistance = trialDistance;
                    flip = trialFlip;
                    minimum = trialMinimum;
                    maximum = trialMaximum;
                    numInverted = trialInverted;
                }
            }
            writeOutput?.Invoke("Sweep lines: " + data.NumNodes + ", element layers: " + (data.NumLayers - 1) + ".");
            double edgeLength = data.GetAverageSourceEdgeLength();
            if (edgeLength > 0)
            {
                writeOutput?.Invoke("Largest target surface correction: " + Math.Round(maxDistance / edgeLength, 3) +
                                    " average source element edges.");
            }
            // Report before emitting anything
            writeOutput?.Invoke("Scaled Jacobian: min " + Math.Round(minimum, 4) + ", max " + Math.Round(maximum, 4) +
                                ".");
            // The mesh is kept, so that the inverted elements can be shown on it
            if (numInverted > 0)
            {
                writeOutput?.Invoke("Sweeping " + block.GetDescription() + " produced " + numInverted +
                                    " inverted or degenerate element/s. Try a coarser or more regular source " +
                                    "surface mesh, fewer element layers, or split the volume so that each part is " +
                                    "swept separately.");
            }
            //
            LayeredMeshBuilder.Build(data, block, projection, flip);
            //
            if (!block.ClosesRing) KeepCapNodeOrigins(data, capNodeOrigins);
        }
        private static void LayNodes(SweepMeshData data, SweepBlock block, bool localFits, int numGlobalSmoothSteps,
                                     Dictionary<IntPtr, IntPtr> capNodeOrigins, out TargetProjection projection,
                                     out double maxDistance, out bool flip, out double minimum, out double maximum,
                                     out int numInverted)
        {
            // Interior of every layer
            SweepLaplacian laplacian = SweepLaplacian.Create(data);
            SweepLayerMorph.MorphLayers(data, laplacian, _maxSolverIterations, _solverTolerance, localFits);
            if (data.BlendPinnedLines())
                SweepLayerMorph.MorphLayers(data, laplacian, _maxSolverIterations, _solverTolerance, localFits);
            // Target layer onto the geometry, correction spread back along the sweep lines. A block closing a ring
            // ends on the meshed source the ring started from, node for node, and leaves no cap of its own
            projection = null;
            if (block.ClosesRing)
            {
                maxDistance = SweepProjector.CloseOnMeshedTarget(data, block, capNodeOrigins);
            }
            else
            {
                projection = SweepProjector.ProjectTargetLayer(data, block.TargetSurfaceIds);
                maxDistance = projection.MaxDistance;
            }
            // Orientation is measured, not assumed
            flip = SweepQuality.ComputeOrientationFlip(data);
            // Optional relaxation. The morph already leaves the layer interiors smooth, so this only
            // has something to add where the target surface is strongly inclined or curved and the
            // orthogonal projection bunched the target layer up; it defaults to off.
            SweepSmoother.Smooth(data, projection, flip, numGlobalSmoothSteps, _relaxation);
            SweepQuality.GetQualityRange(data, flip, out minimum, out maximum, out numInverted);
        }
        private static void KeepCapNodeOrigins(SweepMeshData data, Dictionary<IntPtr, IntPtr> capNodeOrigins)
        {
            IntPtr origin;
            IntPtr sourceTag;
            int targetLayer = data.NumLayers - 1;
            foreach (var node in data.InteriorNodes)
            {
                sourceTag = data.NodeTags[data.Index(0, node)];
                if (!capNodeOrigins.TryGetValue(sourceTag, out origin)) origin = sourceTag;
                capNodeOrigins[data.NodeTags[data.Index(targetLayer, node)]] = origin;
            }
        }
    }
}
