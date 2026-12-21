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
using System.Text;
using System.Threading.Tasks;
using CaeMesh;
using CaeGlobals;
using System.ComponentModel;
using DynamicTypeDescriptor;

namespace PrePoMax.Forms
{
    [PmxType(10335)]
    public class ViewShellGmsh : ViewGmshSetupItem
    {
        // Variables                                                                                                                
        [PmxKey(0)] private ShellGmsh _shellGmsh;


        // Properties                                                                                                               
        [CategoryAttribute("Mesh settings")]
        [OrderedDisplayName(9, 20, "Boundary layer")]
        [DescriptionAttribute("One row of quads along the edges of the faces meshed free, so that the elements at an " +
                              "edge follow it; the structured faces have such rows already. Holes puts the row along " +
                              "every boundary loop of a face but the outer one and along the edges inside it; All " +
                              "edges puts it along every edge; Irregular sides puts it along the sides between the " +
                              "corners of a face that break the boundary rule - a node at the side not in one " +
                              "element per 90 degrees of its angle, or another node of their elements not in four - " +
                              "and leaves the sides that keep it as they are; it also turns edges of the structured " +
                              "faces until they keep the rule. A face keeps its free mesh where the rows would lower " +
                              "its worst corner below 0.45 and 80 % of the free mesh's. With Irregular sides a face " +
                              "keeps its mesh unless the changed one holds 0.5 and 90 % of its worst corner and, " +
                              "where it adds elements or lowers that corner, leaves fewer nodes off the rule; the " +
                              "output says how many faces were changed and how many keep their mesh.")]
        [Id(9, 3)]
        public GmshBoundaryLayerEnum BoundaryLayer
        {
            get { return _shellGmsh.BoundaryLayer; }
            set { _shellGmsh.BoundaryLayer = value; }
        }
        //
        [CategoryAttribute("Mesh settings")]
        [OrderedDisplayName(10, 20, "Merge faces")]
        [DescriptionAttribute("Mesh the faces that join smoothly as one surface, so that the edges between them carry " +
                              "no nodes: a sliver face or a short edge of the CAD model no longer forces a poor element. " +
                              "An edge with a local mesh size stays an edge of the mesh. Merged faces are not structured.")]
        [Id(10, 3)]
        public bool MergeFaces
        {
            get { return _shellGmsh.MergeFaces; }
            set { _shellGmsh.MergeFaces = value; UpdateVisibility(); }
        }
        //
        [CategoryAttribute("Mesh settings")]
        [OrderedDisplayName(11, 20, "Merge angle")]
        [DescriptionAttribute("Two faces are merged when their normals differ by less than this angle all along " +
                              "the edge they share. Edges with a larger angle stay edges of the mesh.")]
        [TypeConverter(typeof(StringAngleDegConverter))]
        [Id(11, 3)]
        public double MergeAngleDeg
        {
            get { return _shellGmsh.MergeAngleDeg; }
            set { _shellGmsh.MergeAngleDeg = value; }
        }
        //
        [CategoryAttribute("Mesh settings")]
        [OrderedDisplayName(12, 20, "Merge region size")]
        [DescriptionAttribute("The largest size of a region of merged faces. Enter 0 for the automatic size, " +
                              "36 times the maximum element size. Large regions take long to mesh and distort.")]
        [TypeConverter(typeof(StringLengthConverter))]
        [Id(12, 3)]
        public double MergeMaxSize
        {
            get { return _shellGmsh.MergeMaxSize; }
            set { _shellGmsh.MergeMaxSize = value; }
        }


        // Constructors                                                                                                             
        public ViewShellGmsh(ShellGmsh shellGmsh)
        {
            _shellGmsh = shellGmsh;
            SetBase(_shellGmsh);
            //
            _dctd.GetProperty(nameof(AlgorithmMesh3D)).SetIsBrowsable(false);
            //
            _dctd.GetProperty(nameof(OptimizeFirstOrderSolid)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(OptimizeHighOrder)).SetIsBrowsable(false);
            //
            _dctd.GetProperty(nameof(ElementSizeType)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(ElementScaleFactor)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(NumberOfElements)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(NormalizedLayerSizes)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(NumOfElementsPerLayer)).SetIsBrowsable(false);
            //
            _dctd.RenameBooleanPropertyToYesNo(nameof(MergeFaces));
            //
            UpdateVisibility();
        }


        // Methods                                                                                                                  
        public override MeshSetupItem GetBase()
        {
            return _shellGmsh;
        }
        public override void UpdateVisibility()
        {
            // The base is set before the item of this class
            if (_shellGmsh == null)
            {
                base.UpdateVisibility();
                return;
            }
            // Merged faces are meshed free, so the structured faces are not offered with them
            bool merge = _shellGmsh.MergeFaces;
            _dctd.GetProperty(nameof(TransfiniteThreeSided)).SetIsBrowsable(!merge);
            _dctd.GetProperty(nameof(TransfiniteFourSided)).SetIsBrowsable(!merge);
            _dctd.GetProperty(nameof(TransfiniteSubmapped)).SetIsBrowsable(!merge);
            base.UpdateVisibility();
            if (merge) _dctd.GetProperty(nameof(TransfiniteMinAngleDeg)).SetIsBrowsable(false);
            _dctd.GetProperty(nameof(BoundaryLayer)).SetIsBrowsable(!merge);
            _dctd.GetProperty(nameof(MergeAngleDeg)).SetIsBrowsable(merge);
            _dctd.GetProperty(nameof(MergeMaxSize)).SetIsBrowsable(merge);
        }
    }
}

