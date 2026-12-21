// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using CaeGlobals;
using CaeMesh;
using CaeMesh.Sweep;
using GmshCommon;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CaeMesh
{
    public class GmshAPI
    {
        // Variables                                                                                                                
        private GmshData _gmshData;
        private Action<string> _writeOutput;
        private List<SweepBlock> _sweepBlocks;
        private HashSet<int> _freeMeshedSurfaceIds = new HashSet<int>();
        private HashSet<int> _transfiniteSurfaceIds = new HashSet<int>();
        private List<TransfiniteFace> _shellSpacingFaces;
        // The three-sided faces of a shell meshed as three blocks of quads once gmsh has meshed the surfaces
        private List<TransfiniteFace> _threeBlockFaces = new List<TransfiniteFace>();
        // The four-sided faces of a shell with a pole of their surface at a corner, meshed by GmshLensMesher before
        // gmsh meshes the surfaces
        private List<TransfiniteFace> _poleFourSidedFaces = new List<TransfiniteFace>();
        // The submapped faces of a shell whose counts are balanced, meshed by SubmapMapping once gmsh has meshed the
        // surfaces
        private List<SubmapFace> _submapFaces = new List<SubmapFace>();
        // The ring faces of a shell whose counts are balanced, meshed by RingMapping once gmsh has meshed the surfaces
        private List<RingFace> _ringFaces = new List<RingFace>();
        private List<PatchFace> _patchFaces = new List<PatchFace>();
        private Dictionary<int, PatchFace> _patchSources = new Dictionary<int, PatchFace>();
        // The counts the sweep settled before its curved patch sources and its sources submapped with turns found by
        // search joined (SolveCurvedSweepSources), null before; the edges of the curved patch sources held at them, shared
        // by two such sources or of one given up; and the row side of every transition strip source with the counts of its
        // other two sides, held as they were when it became one
        private Dictionary<int, int> _preCurvedSweepCounts;
        private HashSet<int> _heldCurvedSweepEdgeIds = new HashSet<int>();
        private Dictionary<int, int> _stripSweepRowSides = new Dictionary<int, int>();
        private Dictionary<int, int> _stripSweepHeldCounts = new Dictionary<int, int>();
        // The count variables of the faces split into patches that are no edges count down from here
        private const int PatchVariableBase = -1000000000;
        // The least share of the count it had before the curved faces split into patches joined that a cut or a moved
        // edge of such a face keeps
        private const double MinCurvedPatchCountShare = 0.75;
        // The tube faces of a shell whose counts are balanced, meshed by GmshTubeMesher once gmsh has meshed the surfaces,
        // and the number of elements of the seam of each
        private List<TubeFace> _tubeFaces = new List<TubeFace>();
        private Dictionary<int, int> _tubeSeamNumOfElements = new Dictionary<int, int>();
        // The cap faces of a shell whose counts are balanced, meshed by GmshCapMesher once gmsh has meshed the surfaces,
        // the number of elements of the seam of each and the number round each
        private List<CapFace> _capFaces = new List<CapFace>();
        private Dictionary<int, int> _capSeamNumOfElements = new Dictionary<int, int>();
        private Dictionary<int, int> _capNumOfElementsRound = new Dictionary<int, int>();
        // The lens faces of a shell whose counts are balanced, meshed by GmshLensMesher before gmsh meshes the
        // surfaces, and the submapped faces with two corners that are meshed by it when their grid is refused, by their
        // surface
        private List<LensFace> _lensFaces = new List<LensFace>();
        private Dictionary<int, LensFace> _lensFallbackFaces = new Dictionary<int, LensFace>();
        // The lens faces of a shell whose grid, laid on the face alone, was refused before the balance
        private HashSet<int> _refusedLensFaceIds = new HashSet<int>();
        private Dictionary<int, string> _quadDominantOddTotalReasons = new Dictionary<int, string>();
        // The planes a shell is its own mirror image across, with the mesh sizes set on it, which its element counts
        // and its nodes are mirrored across
        private List<GmshMirrorPlane> _mirrorPlanes = new List<GmshMirrorPlane>();
        // The regions of faces a shell is meshed across, when its item merges the faces
        private GmshFaceMerger _faceMerger;
        // The numbers of elements of the pieces of the edges that are split for these planes
        private Dictionary<int, int> _mirrorPieceCounts = new Dictionary<int, int>();
        // A face both submapped and a lens face keeps its submapped grid when the worst corner of it is this good
        private const double _minKeptSubmapLensScaledJacobian = 0.5;
        // and takes its lens grid in place of a poorer one only when no element of it is longer than this times the
        // maximum element size: the lens grid of a rectangle with small fillets stretches its elements across it
        private const double _maxChosenLensEdgeSizeFactor = 1.5;
        // The five-faced transfinite volumes whose three-sided caps are meshed as three blocks of quads, and the
        // volumes by hexahedra between them
        private List<GmshThreeBlockPrism> _threeBlockPrisms = new List<GmshThreeBlockPrism>();
        private GmshSweepSources _sources = new GmshSweepSources();
        // How the three-sided faces are structured, and the corner a polar grid collapses on each of them
        private TransfiniteThreeSidedEnum _transfiniteThreeSided;
        private Dictionary<int, int> _surfaceIdPolarCornerIndex = new Dictionary<int, int>();
        private bool _sweepRecombine;
        private bool _sweepQuadDominant;
        private const int _intervalTimeoutSeconds = 20;
        private SweepCountConflictException _intervalConflict;
        private const double _chosenCountWeight = 1000;
        private const double _quadWildDownWeight = 100;
        private HashSet<int> _userPinnedEdgeIds;
        // The numbers of elements the element sizes the user set on edges ask for
        private Dictionary<int, int> _sizedEdgeIdNumElements = new Dictionary<int, int>();
        private HashSet<int> _quadWildSourceIds = new HashSet<int>();
        private HashSet<int> _fullQuadSourceIds = new HashSet<int>();
        private HashSet<int> _tetrahedralSurfaceIds = new HashSet<int>();
        private List<TransfiniteFace> _tetrahedralStructuredFaces = new List<TransfiniteFace>();
        private HashSet<int> _tetrahedralTransfiniteSurfaceIds = new HashSet<int>();
        private List<SweepQuadWildGroup> _quadWildGroups;
        private List<SweepRevolvedBlock> _revolvedBlocks = new List<SweepRevolvedBlock>();
        private Dictionary<SweepRevolvedBlock, int[]> _revolvedLayerCounts = new Dictionary<SweepRevolvedBlock, int[]>();
        private List<Tuple<int[], int>> _quadWildRevolvedChains = new List<Tuple<int[], int>>();
        private Dictionary<SweepRevolvedBlock, double[]> _revolvedLevels = new Dictionary<SweepRevolvedBlock, double[]>();
        private const int _maxQuadWildRounds = 4;
        private const double _sideTranslationTolerance = 0.02;
        private const double _countIntegrationPrecision = 1E-6;
        private const double _ringConnectorMinAngleDeg = 70;
        private static readonly Regex _entityProgress =
            new Regex(@"Meshing (curve|surface|volume) \d+", RegexOptions.Compiled);
        private static readonly Regex _entityReference =
            new Regex(@"(?<![A-Za-z])(Surface|surface|Curve|curve|Edge|edge|Point|point)\s+(\d+)", RegexOptions.Compiled);
        // What a gmsh entity is in the model, so that a message of the mesher can name it the way the
        // interface does. Empty until the geometry has been renumbered, and empty for a part with no CAD
        private Dictionary<int, int> _gmshPointIdTopologyId = new Dictionary<int, int>();
        private Dictionary<int, int> _gmshCurveIdTopologyId = new Dictionary<int, int>();
        private Dictionary<int, int> _gmshSurfaceIdTopologyId = new Dictionary<int, int>();
        // A face of the model with an edge or a point inside it is the surface of gmsh round whose edges lie some of
        // its vertices only, and whose area is its own within this share of it
        private const double _embeddedFaceAreaTolerance = 0.01;
        private HashSet<int> _scaffoldEdgeIds;
        private bool _isOCC;
        private string _error;
        private Thread _thread;
        private int _currentLogLine;
        private int _parameterizationULineCount;
        private int _parameterizationVLineCount;
        private const int _parameterizationLinePointCount = 11;
        private const int _parameterizationLineSubdivisionCount = 2;
        private const int _numStraightEdgeSamples = 9;
        private const int _numSurfaceParameterSamples = 16;
        private const int _numLayerEdgeSamples = 256;
        private const double _cornerAngleToleranceDeg = 0.1;
        private const string _submapRowPrefix = "Submapped Surface ";
        /// <summary>
        /// The fewest elements along a rounded corner the two rows of a strip are laid inside (GmshArcStrip): two rows
        /// of the element size fit inside the curve of a quarter circle that carries four.
        /// </summary>
        private const int MinRoundedStripCount = 4;
        private const string _ringRowPrefix = "Ring Surface ";
        private const string _lensRowPrefix = "Lens Surface ";
        private const string _patchRowPrefix = "Patch Surface ";
        private bool _graded;
        private double _gradingMaxSize;
        private GmshSizeGrading _sizeGrading;


        // Properties                                                                                                               
        public GmshData GmshData { get { return _gmshData; } }
        public GmshAPI(GmshData gmshData, Action<string> writeOutput)
        {
            _gmshData = gmshData;
            _writeOutput = writeOutput;
            //
            if (_gmshData.MeshFileName != null) _isOCC = false;
            if (_gmshData.GeometryFileName != null)
            {
                if (_gmshData.GeometryFileName.EndsWith("brep")) _isOCC = true;
                else if (_gmshData.GeometryFileName.EndsWith("stl")) _isOCC = false;
                else throw new NotSupportedException();
            }
        }
        public string CreateMesh()
        {
            return RunInBackground(CreateMeshBackground);
        }
        public string GetOccNormals()
        {
            return RunInBackground(GetOccNormalsBackground);
        }
        public string ProjectNodesToOccGeometry()
        {
            return RunInBackground(ProjectNodesToOccGeometryBackground);
        }
        public string GetElementQualities()
        {
            return RunInBackground(GetElementQualitiesBackground);
        }
        public string Defeature()
        {
            return RunInBackground(DefeatureBackground);
        }
        public string GetCoordinatesFromParameterization()
        {
            return GetCoordinatesFromParameterization(3, 3);
        }
        public string GetCoordinatesFromParameterization(int uLineCount, int vLineCount)
        {
            if (uLineCount < 1) throw new ArgumentOutOfRangeException("uLineCount");
            if (vLineCount < 1) throw new ArgumentOutOfRangeException("vLineCount");
            _parameterizationULineCount = uLineCount;
            _parameterizationVLineCount = vLineCount;
            //
            return RunInBackground(GetCoordinatesFromParameterizationBackground);
        }
        //
        private string RunInBackground(Action action)
        {
            try
            {
                Gmsh.Initialize();
                Gmsh.Model.Add("Model-1");
                GmshSubmapMesher.KeepEdgeDistances(true);
                Gmsh.Logger.Start();
                _currentLogLine = 0;
                // Common options
                Gmsh.Option.SetNumber("Geometry.OCCScaling", 1);
                // Every message gmsh writes reaches the output twice, once printed by gmsh itself and once
                // read back from its log, and only the second can be named and filtered on its way out
                Gmsh.Option.SetNumber("General.Terminal", 0);
                //
                _thread = new Thread(new ThreadStart(() => action()));
                _thread.Start();
                //
                int count = 0;
                while (_thread.ThreadState == System.Threading.ThreadState.Running)
                {
                    if (count++ % 10 == 0) WriteLog();
                    Application.DoEvents();
                    Thread.Sleep(100);
                }
                // Wait for the worker thread to finish
                _thread.Join();
                //
                WriteLog();
                //
                return _error;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                _writeOutput?.Invoke(_error);
                _thread?.Abort();
                //
                return _error;
            }
            finally
            {
                GmshSubmapMesher.KeepEdgeDistances(false);
                Gmsh.Logger.Stop();
                Gmsh.FinalizeAll();
                // Check if the thread was not aborted on error
                if (_error != null && _gmshData.InpFileName != null && File.Exists(_gmshData.InpFileName))
                    File.Delete(_gmshData.InpFileName);
            }
        }
        // Meshing                                                                                                                  
        private void CreateMeshBackground()
        {
            try
            {
                if (_gmshData.GmshSetupItems.Length != 1)
                    throw new CaeException("Currently, for a single part, only one active mesh setup item of the type: " +
                        "Shell gmsh, Tetrahedral gmsh, Transfinite mesh, Sweep mesh or Revolve mesh is possible.");
                //
                MeshSetupItem meshSetupItem = _gmshData.GmshSetupItems[0];
                //
                if (meshSetupItem is GmshSetupItem gsi)
                {
                    Tuple<int, int>[] outDimTags;
                    if (_isOCC) Gmsh.Model.OCC.ImportShapes(_gmshData.GeometryFileName, out outDimTags, false, "");
                    else
                    {   // Discrete stl geometry
                        double angleDeg = _gmshData.StlFeatureAngleDeg;
                        if (angleDeg < 0) angleDeg = 0;
                        double angleRad = angleDeg * Math.PI / 180;
                        Gmsh.Merge(_gmshData.GeometryFileName);
                        Gmsh.Model.Mesh.RemoveDuplicateNodes();
                        Gmsh.Model.Mesh.ClassifySurfaces(angleRad, true, true, angleRad, true);
                        Gmsh.Model.Mesh.CreateGeometry();
                        Gmsh.Model.GetEntities(out outDimTags, 2);
                        int[] surfaceIds = new int[outDimTags.Length];
                        for (int i = 0; i < outDimTags.Length; i++) surfaceIds[i] = outDimTags[i].Item2;
                        int volumeId = Gmsh.Model.Geo.AddSurfaceLoop(surfaceIds);
                        Gmsh.Model.Geo.AddVolume(new int[] { volumeId });
                    }
                    //
                    Synchronize(); // must be here
                    // Renumber Gmsh items
                    RenumberGmshDataByCoor();
                    if (gsi is SweepMesh symmetricSweep && symmetricSweep.HasSymmetry) RemoveMirroredCells(symmetricSweep);
                    if (gsi is SweepMesh unusedSymmetrySweep && unusedSymmetrySweep.SymmetryNotUsedReasons != null)
                    {
                        foreach (var reason in unusedSymmetrySweep.SymmetryNotUsedReasons)
                            _writeOutput?.Invoke("Sweep: " + reason);
                    }
                    if (gsi is SweepMesh unsweptCellsSweep && unsweptCellsSweep.UnsweptCellReasons != null)
                    {
                        foreach (var reason in unsweptCellsSweep.UnsweptCellReasons)
                            _writeOutput?.Invoke("Sweep: " + reason);
                    }
                    // PrepareData
                    PrepareData(gsi);
                    if (gsi is SweepMesh sweepSetupItem) PrepareSweepBlocks(sweepSetupItem);
                    // Mesh size
                    SetMeshSizes(gsi);
                    PinShortStraightCurves(gsi);
                    // 2D meshing algorithm
                    Gmsh.Option.SetNumber("Mesh.Algorithm", (int)GetAlgorithmMesh2D(gsi));
                    // 3D meshing algorithm
                    Gmsh.Option.SetNumber("Mesh.Algorithm3D", (int)gsi.AlgorithmMesh3D);
                    // Recombine algorithm
                    GmshAlgorithmRecombineEnum algorithmRecombine = GetAlgorithmRecombine(gsi);
                    bool recombine = algorithmRecombine != GmshAlgorithmRecombineEnum.None;
                    if (recombine)
                    {
                        Gmsh.Option.SetNumber("Mesh.RecombinationAlgorithm",
                                              GetGmshRecombinationAlgorithm(algorithmRecombine, gsi));
                        Gmsh.Option.SetNumber("Mesh.RecombineMinimumQuality", gsi.RecombineMinQuality);
                    }
                    // Transfinite
                    _transfiniteThreeSided = gsi.TransfiniteThreeSided;
                    bool transfiniteVolume = gsi is TransfiniteMesh && gsi.IsTransfiniteThreeSided &&
                                             gsi.TransfiniteFourSided;
                    bool sweepMesh = _gmshData.EdgeIdsBySweepLayer != null;
                    // A shell is structured on the faces the one definition all meshers follow found. The quasi-structured
                    // quad algorithm meshes the edges coarser and refines the whole mesh, which a cap meshed before the
                    // surfaces cannot follow, and lays its own quads round a pole, so the caps and the lens faces are
                    // left to it
                    bool quasiStructured = GetAlgorithmMesh2D(gsi) == GmshAlgorithmMesh2DEnum.QuasiStructuredQuad;
                    // A shell whose faces are merged is meshed region by region, and a region is no face a grid is
                    // known for, so none of its faces is structured
                    bool mergeFaces = _isOCC && gsi is ShellGmsh mergeItem && mergeItem.MergeFaces;
                    _faceMerger = null;
                    if (mergeFaces) { }
                    else if (_isOCC && gsi is ShellGmsh && _gmshData.TransfiniteFaces != null)
                        SetTransfiniteShellFaces(_gmshData.TransfiniteFaces, _gmshData.SubmapFaces ?? new SubmapFace[0],
                                                 _gmshData.RingFaces ?? new RingFace[0],
                                                 _gmshData.TubeFaces ?? new TubeFace[0],
                                                 quasiStructured ? new CapFace[0] : _gmshData.CapFaces ?? new CapFace[0],
                                                 quasiStructured ? new LensFace[0] :
                                                                   _gmshData.LensFaces ?? new LensFace[0],
                                                 IsFullQuad(algorithmRecombine),
                                                 algorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant,
                                                 !quasiStructured);
                    else if (_isOCC && (gsi.IsTransfiniteThreeSided || gsi.TransfiniteFourSided || sweepMesh))
                        //Gmsh.Mesh.SetTransfiniteAutomatic(gsi.TransfiniteAngleRad, recombine);
                        SetTransfiniteSurfaces(gsi.IsTransfiniteThreeSided, gsi.TransfiniteFourSided, transfiniteVolume,
                                               gsi.TransfiniteAngleDeg, recombine, algorithmRecombine);
                    // gmsh's own tetrahedron optimization stays on whatever optimizer is chosen: without it the
                    // tetrahedral mesh keeps zero volume slivers. It leaves transfinite and extruded volumes alone
                    Gmsh.Option.SetNumber("Mesh.Optimize", 1);
                    //
                    if (mergeFaces) MergeShellFaces((ShellGmsh)gsi);
                    if (gsi is ShellGmsh)
                        ShellGmsh(gsi, _gmshData.Preview);
                    else if (gsi is TetrahedralGmsh)
                        TetrahedralGmsh(gsi, _gmshData.Preview);
                    else if (gsi is TransfiniteMesh)
                        TransfiniteMesh(_gmshData.Preview);
                    else if (gsi is SweepMesh sm)
                        SweepMesh(sm, _gmshData.PartMeshingParameters, _gmshData.Preview);
                    else throw new NotSupportedException("MeshSetupItemTypeException");
                }
                else throw new NotSupportedException("MeshSetupItemTypeException");
                // Element order
                if (!_gmshData.Preview && _gmshData.PartMeshingParameters.SecondOrder)
                {
                    if (!_gmshData.PartMeshingParameters.MidsideNodesOnGeometry) 
                        Gmsh.Option.SetNumber("Mesh.SecondOrderLinear", 1);     // first
                    // Create incomplete second order elements: 8-node quads, 20-node hexas, etc.
                    Gmsh.Option.SetNumber("Mesh.SecondOrderIncomplete", 1);     // second
                    // gmsh leaves the order alone, saying nothing, once an error was logged while meshing and errors
                    // abort, which the API sets: the bore walls the quasi-structured quad algorithm makes transfinite on
                    // its own log one each, the sweep meshes them again, and sweep_51 came out linear
                    double abortOnError = Gmsh.Option.GetNumber("General.AbortOnError");
                    Gmsh.Option.SetNumber("General.AbortOnError", 0);
                    try
                    {
                        Gmsh.Model.Mesh.SetOrder(2);                            // third
                        // Optimize high order
                        if (gsi.OptimizeHighOrder != GmshOptimizeHighOrderEnum.None)
                        {
                            Tuple<int, int>[] dimTags = new Tuple<int, int>[0];
                            Gmsh.Model.Mesh.Optimize(gsi.OptimizeHighOrder.ToString(), false, 1, dimTags);
                        }
                    }
                    finally
                    {
                        Gmsh.Option.SetNumber("General.AbortOnError", abortOnError);
                    }
                }
                // Quality of the mesh that is about to be written, for every setup item type
                if (!_gmshData.Preview) ReportMeshQuality();
                // The mesh parts of a compound are read in the order of their lowest element ids, so the elements must
                // follow the order of the volumes. Setting the second order renumbers them, the first order keeps the
                // volumes a sweep meshes first ahead of the others
                Gmsh.Model.Mesh.RenumberElements();
                // Output
                Gmsh.Write(_gmshData.InpFileName);
                if (_intervalConflict != null) WriteSweepCountConflict(_intervalConflict);
                //Gmsh.Write(@"c:\Temp\mesh.mesh");
                //
                _writeOutput?.Invoke("Meshing done.");
                _writeOutput?.Invoke("");
                double elapsedTime = Gmsh.Option.GetNumber("Mesh.CpuTime");
                _writeOutput?.Invoke("Elapsed time [s]: " + Math.Round(elapsedTime, 5));
                _writeOutput?.Invoke("");
                //
                _error = null;
            }
            catch (Exception ex)
            {
                _error = NameGmshEntities(ex.Message);
            }
        }
        /// <summary>
        /// How much coarser than asked for the mesh is made, the quasi-structured quad algorithm subdividing
        /// what it meshes.
        /// </summary>
        private static double GetMeshSizeFactor(GmshAlgorithmMesh2DEnum algorithm2D)
        {
            return algorithm2D == GmshAlgorithmMesh2DEnum.QuasiStructuredQuad ? 2 : 1;
        }
        /// <summary>
        /// The global sizes, twice as coarse for the quasi-structured quad algorithm, which subdivides what
        /// it meshes. Set again whenever the algorithm changes, or the mesh stays as coarse as the algorithm
        /// that is no longer running asked for.
        /// </summary>
        private void SetGlobalMeshSizes(GmshAlgorithmMesh2DEnum algorithm2D)
        {
            double sf = GetMeshSizeFactor(algorithm2D);
            Gmsh.Option.SetNumber("Mesh.MeshSizeMin", _gmshData.PartMeshingParameters.MinH * sf);
            Gmsh.Option.SetNumber("Mesh.MeshSizeMax", _gmshData.PartMeshingParameters.MaxH * sf);
            Gmsh.Option.SetNumber("Mesh.MeshSizeFromCurvature",
                                  2 * Math.PI * _gmshData.PartMeshingParameters.ElementsPerCurve / sf);
            _gradingMaxSize = _gmshData.PartMeshingParameters.MaxH * sf;
            _graded = algorithm2D != GmshAlgorithmMesh2DEnum.QuasiStructuredQuad;
            if (!_graded) RemoveSizeGrading();
        }
        /// <summary>
        /// Grades the sizes of every curve, surface and volume gmsh meshes from here on by the user's grading, the way
        /// Netgen grades them (GmshSizeGrading). gmsh would otherwise mesh each curve on its own and carry the curve sizes
        /// across the surfaces: a flat face bounded by curves fine for their curvature stays as fine inside, and a long
        /// edge beside fine ones stays at the maximum size, the surface between them going from one to the other at once.
        /// The sizes it grades from are those of a curve mesh made without the grading, the first time it is applied:
        /// the curve mesh there is, or one made for it and cleared again. The edges along a sweep are left out: their length
        /// is the length of the sweep, a thin plate's thickness, and graded from them its source would be meshed as finely.
        ///
        /// The quasi-structured quad algorithm, which meshes with sizes of its own, is not graded.
        /// </summary>
        private void SetSizeGrading()
        {
            if (_sizeGrading == null)
            {
                Gmsh.Model.Mesh.RemoveSizeCallback();
                Tuple<int, int>[] curveDimTags;
                Gmsh.Model.GetEntities(out curveDimTags, 1);
                int[] elementTypes;
                IntPtr[][] elementTags;
                IntPtr[][] nodeTags;
                bool meshed = curveDimTags.Any(dimTag =>
                {
                    Gmsh.Model.Mesh.GetElements(out elementTypes, out elementTags, out nodeTags, 1, dimTag.Item2);
                    return elementTags.Any(tags => tags != null && tags.Length > 0);
                });
                if (!meshed) GenerateAtCountPrecision(() => Gmsh.Model.Mesh.Generate(1));
                HashSet<int> sweepLayerEdgeIds = _gmshData.EdgeIdsBySweepLayer == null ? null :
                    new HashSet<int>(_gmshData.EdgeIdsBySweepLayer.SelectMany(layer => layer));
                _sizeGrading = GmshSizeGrading.FromCurveMesh(_gmshData.PartMeshingParameters.Grading, _gradingMaxSize,
                                                             sweepLayerEdgeIds, _gmshData.LocalSizePointCoor,
                                                             _gmshData.LocalSizePointSizes);
                if (!meshed) Gmsh.Model.Mesh.Clear();
            }
            Gmsh.Option.SetNumber("Mesh.MeshSizeExtendFromBoundary", 0);
            Gmsh.Model.Mesh.SetSizeCallback(_sizeGrading.GetSize);
        }
        private void RemoveSizeGrading()
        {
            Gmsh.Model.Mesh.RemoveSizeCallback();
            Gmsh.Option.SetNumber("Mesh.MeshSizeExtendFromBoundary", 1);
        }
        /// <summary>
        /// The algorithm the surfaces are meshed with. A sweep whose sources QuadWild meshes has gmsh mesh only its
        /// walls, which are structured grids, the targets, which are thrown away, and the triangulation QuadWild
        /// starts from, so the quasi-structured quad algorithm - which meshes the curves of the surfaces again with
        /// sizes of its own - is replaced by the Frontal-Delaunay one.
        /// </summary>
        private static GmshAlgorithmMesh2DEnum GetAlgorithmMesh2D(GmshSetupItem gmshSetupItem)
        {
            if (gmshSetupItem is SweepMesh sweepMesh && sweepMesh.SourceMesher == SweepSourceMesherEnum.QuadWild &&
                sweepMesh.AlgorithmMesh2D == GmshAlgorithmMesh2DEnum.QuasiStructuredQuad)
                return GmshAlgorithmMesh2DEnum.FrontalDelaunay;
            return gmshSetupItem.AlgorithmMesh2D;
        }
        /// <summary>
        /// The recombination the item is meshed with. A sweep whose sources QuadWild meshes has no recombination of
        /// its own to choose - the dialog hides it - and recombines what gmsh meshes for it, the sources QuadWild leaves
        /// to gmsh and the structured grids, quad-dominant, into quads only: a Blossom recombination chosen while gmsh
        /// meshed the sources stayed in the item, hidden, and the sweep failed with it.
        /// </summary>
        private static GmshAlgorithmRecombineEnum GetAlgorithmRecombine(GmshSetupItem gmshSetupItem)
        {
            if (gmshSetupItem is SweepMesh sweepMesh && sweepMesh.SourceMesher == SweepSourceMesherEnum.QuadWild)
                return GmshAlgorithmRecombineEnum.QuadDominant;
            return gmshSetupItem.AlgorithmRecombine;
        }
        private void SetMeshSizes(GmshSetupItem gmshSetupItem)
        {
            GmshAlgorithmMesh2DEnum algorithm2D = GetAlgorithmMesh2D(gmshSetupItem);
            // Mesh size
            //Tuple<int, int>[] surfaceDimTags;
            //Gmsh.GetEntities(out surfaceDimTags, 2);
            //foreach (var surfaceDimTag in surfaceDimTags) Gmsh.Mesh.SetSizeFromBoundary(2, surfaceDimTag.Item2, 0);
            //
            double sf = GetMeshSizeFactor(algorithm2D);
            SetGlobalMeshSizes(algorithm2D);
            // A vertex with no size of its own is given one by gmsh from the edges at it, so the end of a short edge along
            // a sweep - a thin plate's thickness - would mesh its source as finely. A sweep gives such vertices the maximum
            if (_isOCC && gmshSetupItem is SweepMesh)
            {
                Tuple<int, int>[] vertexDimTags;
                Gmsh.Model.GetEntities(out vertexDimTags, 0);
                vertexDimTags = vertexDimTags.Where(dimTag => !_gmshData.VertexNodeIdMeshSize.ContainsKey(dimTag.Item2))
                                             .ToArray();
                if (vertexDimTags.Length > 0)
                    Gmsh.Model.OCC.SetSize(vertexDimTags, _gmshData.PartMeshingParameters.MaxH * sf);
            }
            // Local vertex mesh size
            Tuple<int, int>[] dimTags = new Tuple<int, int>[1];
            foreach (var entry in _gmshData.VertexNodeIdMeshSize)
            {
                dimTags[0] = new Tuple<int, int>(0, entry.Key);
                Gmsh.Model.OCC.SetSize(dimTags, entry.Value);
            }
            // Local edge mesh size
            int edgeId;
            int numOfElements;
            // Get all edges
            Gmsh.Model.GetEntities(out dimTags, 1);
            // Check all edges
            Dictionary<int, int> edgeIdNumberOfElements = new Dictionary<int, int>();
            foreach (var entry in dimTags)
            {
                edgeId = entry.Item2;
                //
                if (_gmshData.EdgeIdNumElements.TryGetValue(edgeId, out numOfElements))
                {
                    numOfElements = (int)(numOfElements / sf);
                    edgeIdNumberOfElements[edgeId] = numOfElements;
                    if (!IsFixedEdgeCount(edgeId)) _sizedEdgeIdNumElements[edgeId] = numOfElements;
                    // Sweep edge sizes. A layer whose sweep lines are cut into several edges is left to the
                    // sweep, which shares a count pinned on one piece out over the levels of the line in
                    // PrepareWallEdges; copied onto the full-length edges of such a layer the count would be
                    // shared out over their levels as well and override the pin on the piece it was set on
                    if (_gmshData.EdgeIdsBySweepLayer != null)
                    {
                        foreach (var edgeIds in _gmshData.EdgeIdsBySweepLayer)
                        {
                            if (IsSweepLineCutIntoEdges(edgeIds)) continue;
                            if (edgeIds.Contains(edgeId))
                            {
                                foreach (var sweepEdgeId in edgeIds)
                                {
                                    edgeIdNumberOfElements[sweepEdgeId] = numOfElements;
                                }
                            }
                        }
                    }
                }
            }
            MakeFullQuadEdgeCountsEven(GetFullQuadRecombinedSurfaceIds(gmshSetupItem), edgeIdNumberOfElements);
            // Overwrite all edge sizes
            int numOfNodes;
            foreach (var entry in edgeIdNumberOfElements)
            {
                edgeId = entry.Key;
                numOfElements = entry.Value;
                //
                _gmshData.EdgeIdNumElements[edgeId] = numOfElements;
                //
                numOfNodes = numOfElements + 1;
                Gmsh.Model.Mesh.SetTransfiniteCurve(edgeId, numOfNodes);
            }
            //
            Synchronize(); // must be here for mesh refinement
        }
        /// <summary>
        /// gmsh meshes a curve that is not a line, a circle or an ellipse with 2 elements at least (Mesh.MinimumCurveNodes),
        /// however short it is. An edge that is geometrically a segment arrives from an imported file as a spline often
        /// enough, and the thickness of a thin plate then gets 2 elements where a line gets 1, and a sweep through it 2
        /// layers. The curves that run straight and that gmsh meshes with 1 element at the minimum of a line are pinned to 1
        /// element. A curve the user set a count on is left alone, and so are the curves of a full-quad recombination, which
        /// needs even counts.
        /// </summary>
        private void PinShortStraightCurves(GmshSetupItem gmshSetupItem)
        {
            if (!_isOCC || IsFullQuad(GetAlgorithmRecombine(gmshSetupItem))) return;
            //
            int[] vertexIds;
            Tuple<int, int>[] curveDimTags;
            Gmsh.Model.GetEntities(out curveDimTags, 1);
            List<int> straightCurveIds = new List<int>();
            foreach (var curveDimTag in curveDimTags)
            {
                int curveId = curveDimTag.Item2;
                string type = Gmsh.Model.GetType(1, curveId);
                if (type == "Line" || type == "Circle" || type == "Ellipse") continue;
                if (_gmshData.EdgeIdNumElements != null && _gmshData.EdgeIdNumElements.ContainsKey(curveId)) continue;
                Gmsh.Model.GetAdjacencies(1, curveId, out _, out vertexIds);
                if (vertexIds.Length != 2 || vertexIds[0] == vertexIds[1]) continue;
                //
                double[] start = GetVertexCoor(vertexIds[0]);
                Vec3D chord = new Vec3D(GetVertexCoor(vertexIds[1])) - new Vec3D(start);
                if (chord.Len > 0 && IsStraightEdge(curveId, start, chord)) straightCurveIds.Add(curveId);
            }
            if (straightCurveIds.Count == 0) return;
            //
            List<int> singleElementCurveIds;
            double minimumCurveNodes = Gmsh.Option.GetNumber("Mesh.MinimumCurveNodes");
            Gmsh.Option.SetNumber("Mesh.MinimumCurveNodes", 2);
            try
            {
                GenerateCurveMeshForCounts();
                singleElementCurveIds = straightCurveIds.Where(id => SweepWallTopology.GetElementCount(id) == 1).ToList();
            }
            finally
            {
                Gmsh.Model.Mesh.Clear();
                Gmsh.Option.SetNumber("Mesh.MinimumCurveNodes", minimumCurveNodes);
            }
            foreach (var curveId in singleElementCurveIds) Gmsh.Model.Mesh.SetTransfiniteCurve(curveId, 2);
        }
        /// <summary>
        /// Full-quad recombination meshes a surface on every second node of its curves and subdivides the result.
        /// So gmsh refuses a curve with an odd number of elements ("1D mesh cannot be divided by 2"), and a boundary
        /// loop that halves to fewer than 3 segments no longer bounds anything: measured on the hole of
        /// sweep_holes_side, a hole of 2 or 4 elements is left out of the mesh and one of 6 is kept. gmsh sees to both
        /// on the curves it meshes itself, but not on those whose count is pinned, so a pinned odd count on a curve of
        /// a recombined surface is lowered to the even count below it, and to 2 at least, and a loop pinned on all its
        /// curves to fewer than 6 elements is given 2 more on its longest curve until it has 6. The curves changed are
        /// returned.
        ///
        /// A curved curve halves to chords, and gmsh puts the node it dropped from the middle of each chord back on the
        /// curve after the subdivision. On a chord that turns too far the node lands past the elements beside it and the
        /// surface folds: on blind_holes a half circle of 2 elements halves to its diameter, the node goes back a whole
        /// radius and the tetrahedra refuse the surface as "overlapping facets", whatever the 2D algorithm and however
        /// fine the rest of the surface; with the half circles at 4 it meshes. So a pinned curve is given 2 elements for
        /// every 90° it turns, which halves it to chords turning 90° at most.
        ///
        /// The three rules are rows of one interval assignment over the pinned curves, which finds the counts closest to
        /// the pinned ones, lower ones before higher ones.
        /// </summary>
        private List<int> MakeFullQuadEdgeCountsEven(IEnumerable<int> recombinedSurfaceIds,
                                                     Dictionary<int, int> edgeIdNumberOfElements)
        {
            List<int> changedEdgeIds = new List<int>();
            if (recombinedSurfaceIds == null) return changedEdgeIds;
            //
            List<Tuple<int, List<int>>> loops = new List<Tuple<int, List<int>>>();
            foreach (var surfaceId in recombinedSurfaceIds.Distinct().OrderBy(id => id))
            {
                foreach (var loop in GetBoundaryLoops(surfaceId)) loops.Add(new Tuple<int, List<int>>(surfaceId, loop));
            }
            HashSet<int> recombinedEdgeIds = new HashSet<int>(loops.SelectMany(loop => loop.Item2));
            int[] pinnedEdgeIds = edgeIdNumberOfElements.Keys.Where(recombinedEdgeIds.Contains).OrderBy(id => id).ToArray();
            if (pinnedEdgeIds.Length == 0) return changedEdgeIds;
            //
            Dictionary<int, double> edgeIdTurningDeg = pinnedEdgeIds.ToDictionary(id => id, id => GetTurningAngleDeg(id));
            Dictionary<int, int> edgeIdMinimum = pinnedEdgeIds.ToDictionary(id => id, id =>
                Math.Max(2, 2 * (int)Math.Ceiling(edgeIdTurningDeg[id] / 90 - 1E-3)));
            IntervalProblem problem = new IntervalProblem(id => edgeIdNumberOfElements[id]);
            foreach (var edgeId in pinnedEdgeIds)
            {
                problem.SetMinimum(edgeId, edgeIdMinimum[edgeId]);
                problem.AddEvenSum("Edge " + edgeId, IntervalRowTierEnum.Hard, new int[] { edgeId });
            }
            Dictionary<int, int> edgeIdLoopSurfaceId = new Dictionary<int, int>();
            foreach (var loop in loops)
            {
                if (!loop.Item2.All(edgeIdNumberOfElements.ContainsKey)) continue;
                problem.AddAtLeastSum("Surface " + loop.Item1, IntervalRowTierEnum.Hard, loop.Item2.ToArray(), 6, loop.Item1);
                foreach (var edgeId in loop.Item2) edgeIdLoopSurfaceId[edgeId] = loop.Item1;
            }
            IntervalSolution solution = problem.Solve(false, _intervalTimeoutSeconds);
            if (!solution.HasCounts)
                throw new CaeException("HiGHS found no even element counts for the full-quad recombination (" +
                                       solution.StatusName + ").");
            //
            foreach (var edgeId in pinnedEdgeIds)
            {
                int setNumOfElements = edgeIdNumberOfElements[edgeId];
                int numOfElements = solution.EdgeIdNumOfElements[edgeId];
                if (numOfElements == setNumOfElements) continue;
                //
                edgeIdNumberOfElements[edgeId] = numOfElements;
                changedEdgeIds.Add(edgeId);
                string need = "an even number";
                if (edgeIdMinimum[edgeId] > Math.Max(2, setNumOfElements - setNumOfElements % 2))
                    need += " and at least 2 for every 90° the edge turns, which is " +
                            Math.Round(edgeIdTurningDeg[edgeId]) + "°";
                int loopSurfaceId;
                if (numOfElements > Math.Max(edgeIdMinimum[edgeId], setNumOfElements + setNumOfElements % 2) &&
                    edgeIdLoopSurfaceId.TryGetValue(edgeId, out loopSurfaceId))
                    need += " and at least 6 around each boundary loop of Surface " + loopSurfaceId;
                _writeOutput?.Invoke(NameGmshEntities("Warning: Edge " + edgeId + " has " + setNumOfElements +
                                                      " elements set, but full-quad recombination needs " + need + ". " +
                                                      numOfElements + " elements are used."));
            }
            return changedEdgeIds;
        }
        /// <summary>
        /// How far a curve turns from end to end, in degrees: the angles between the chords of points sampled along it,
        /// added up. A straight curve turns 0°, a half circle 180°. The chords of a circle turn by one chord less than
        /// the arc, so the sum is scaled by the number of chords over the number of angles between them.
        /// </summary>
        private static double GetTurningAngleDeg(int edgeId)
        {
            double[] minimum;
            double[] maximum;
            Gmsh.Model.GetParametrizationBounds(1, edgeId, out minimum, out maximum);
            if (minimum.Length < 1 || maximum.Length < 1) return 0;
            //
            int numOfSamples = 49;
            double[] parametricCoor = new double[numOfSamples];
            for (int i = 0; i < numOfSamples; i++)
                parametricCoor[i] = minimum[0] + (maximum[0] - minimum[0]) * i / (numOfSamples - 1.0);
            double[] coor;
            Gmsh.Model.GetValue(1, edgeId, parametricCoor, out coor);
            //
            double turningDeg = 0;
            int numOfChords = 0;
            Vec3D previous = null;
            for (int i = 1; i < numOfSamples; i++)
            {
                Vec3D chord = new Vec3D(coor[3 * i] - coor[3 * i - 3], coor[3 * i + 1] - coor[3 * i - 2],
                                        coor[3 * i + 2] - coor[3 * i - 1]);
                if (chord.Len2 < 1E-24) continue;
                if (previous != null)
                    turningDeg += Math.Acos(Math.Max(-1, Math.Min(1, Vec3D.DotProduct(previous, chord) /
                                                                   (previous.Len * chord.Len)))) * 180 / Math.PI;
                previous = chord;
                numOfChords++;
            }
            if (numOfChords < 2) return 0;
            return turningDeg * numOfChords / (numOfChords - 1);
        }
        /// <summary>
        /// The boundary curves of a surface, one list for each loop they close: the curves joined through the
        /// vertices they share.
        /// </summary>
        private static List<List<int>> GetBoundaryLoops(int surfaceId)
        {
            int[] edgeIds;
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
            Dictionary<int, int> parent = new Dictionary<int, int>();
            Dictionary<int, int> edgeIdVertexId = new Dictionary<int, int>();
            foreach (var edgeId in edgeIds.Select(id => Math.Abs(id)).Distinct())
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                int first = vertexIds.Length > 0 ? vertexIds[0] : -edgeId;
                if (!parent.ContainsKey(first)) parent[first] = first;
                foreach (var vertexId in vertexIds)
                {
                    if (!parent.ContainsKey(vertexId)) parent[vertexId] = vertexId;
                    Unite(parent, first, vertexId);
                }
                edgeIdVertexId[edgeId] = first;
            }
            return edgeIdVertexId.GroupBy(entry => Find(parent, entry.Value))
                                 .Select(group => group.Select(entry => entry.Key).ToList()).ToList();
        }
        /// <summary>
        /// The recombination gmsh is set to. The quad-dominant recombination of a shell is the base its free faces are meshed
        /// with before they are converted to quads only, gmsh's simple one or Blossom; that of a sweep or a tetrahedral
        /// mesh is gmsh's simple one.
        /// </summary>
        private static int GetGmshRecombinationAlgorithm(GmshAlgorithmRecombineEnum algorithmRecombine,
                                                         GmshSetupItem gmshSetupItem)
        {
            if (algorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant)
            {
                GmshAlgorithmRecombineEnum quadDominantShellBase = GmshAlgorithmRecombineEnum.Blossom;
                return (int)(gmshSetupItem is ShellGmsh ? quadDominantShellBase : GmshAlgorithmRecombineEnum.Simple);
            }
            return (int)algorithmRecombine;
        }
        private static bool IsFullQuad(GmshAlgorithmRecombineEnum algorithmRecombine)
        {
            return algorithmRecombine == GmshAlgorithmRecombineEnum.SimpleFullQuad ||
                   algorithmRecombine == GmshAlgorithmRecombineEnum.BlossomFullQuad;
        }
        /// <summary>
        /// The sweep sources gmsh meshes free with a full-quad recombination: the recombined sources QuadWild does
        /// not mesh, other than a four sided one meshed as a structured grid, which is not halved. A four sided
        /// source whose opposite sides were given different counts refuses the meshing later, and counts among them.
        /// </summary>
        private List<int> GetFreeFullQuadSourceIds(Dictionary<int, int> edgeIdNumOfElements)
        {
            List<int> surfaceIds = new List<int>();
            foreach (var surfaceId in _fullQuadSourceIds.OrderBy(id => id))
            {
                if (!_transfiniteSurfaceIds.Contains(surfaceId) || HasUnequalOppositeSides(surfaceId, edgeIdNumOfElements))
                    surfaceIds.Add(surfaceId);
            }
            return surfaceIds;
        }
        private static bool HasUnequalOppositeSides(int surfaceId, Dictionary<int, int> edgeIdNumOfElements)
        {
            int[] edgeIds;
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
            if (edgeIds.Length != 4) return false;
            //
            int[] counts = new int[4];
            int[][] edgeVertexIds = new int[4][];
            for (int i = 0; i < 4; i++)
            {
                edgeIds[i] = Math.Abs(edgeIds[i]);
                if (!edgeIdNumOfElements.TryGetValue(edgeIds[i], out counts[i])) return false;
                Gmsh.Model.GetAdjacencies(1, edgeIds[i], out _, out vertexIds);
                edgeVertexIds[i] = vertexIds;
            }
            int opposite = Enumerable.Range(1, 3).FirstOrDefault(i => !edgeVertexIds[0].Intersect(edgeVertexIds[i]).Any());
            if (opposite == 0) return false;
            int[] others = Enumerable.Range(1, 3).Where(i => i != opposite).ToArray();
            return counts[0] != counts[opposite] || counts[others[0]] != counts[others[1]];
        }
        /// <summary>
        /// The surfaces a full-quad recombination recombines: every surface for a shell or a tetrahedral mesh, which
        /// recombine all of them. Null when no full-quad recombination is made. A sweep, a revolve and a transfinite
        /// mesh are left out, since their curves are counted by the structured grids they build; the sweep, which
        /// builds the revolve mesh as well, evens out its sources itself.
        /// </summary>
        private List<int> GetFullQuadRecombinedSurfaceIds(GmshSetupItem gmshSetupItem)
        {
            if (!IsFullQuad(gmshSetupItem.AlgorithmRecombine)) return null;
            //
            if (gmshSetupItem is ShellGmsh || gmshSetupItem is TetrahedralGmsh)
            {
                Tuple<int, int>[] dimTags;
                Gmsh.Model.GetEntities(out dimTags, 2);
                return dimTags.Select(dimTag => dimTag.Item2).ToList();
            }
            //
            return null;
        }
        //
        private void ShellGmsh(GmshSetupItem gmshSetupItem, bool preview)
        {
            bool recombine = gmshSetupItem.AlgorithmRecombine != GmshAlgorithmRecombineEnum.None;
            string reason;
            // The grid of a cap needs only the nodes of its edges, and gmsh cannot be relied on at a pole - at the apex of
            // a sharp cone it leaves elements invalid, splits the edges of the face or fails - so the caps are meshed
            // first, on the meshed edges, and gmsh then meshes only the surfaces that are still empty. A cap whose grid
            // is refused is among them, meshed free as any other face
            HashSet<int> laidSurfaceIds = new HashSet<int>();
            // So are the lens faces and the three- and four-sided faces with a pole at a corner, but for the
            // quasi-structured quad algorithm, which meshes the edges again; it gets the three-sided faces to mesh,
            // which are replaced after it, and the four-sided ones as transfinite surfaces
            bool quasiStructured = GetAlgorithmMesh2D(gmshSetupItem) == GmshAlgorithmMesh2DEnum.QuasiStructuredQuad;
            HashSet<int> poleThreeBlockSurfaceIds =
                new HashSet<int>(_threeBlockFaces.Where(GmshLensMesher.HasPoleCorner).Select(face => face.FaceId));
            // An edge that is split for a mirror plane gets a node at every split before its faces are meshed
            GmshMirrorSplits mirrorSplits = _mirrorPlanes.Count > 0 ? _mirrorPlanes[0].Splits : null;
            bool placeSplitNodes = mirrorSplits != null && mirrorSplits.NumberOfSplitEdges > 0;
            bool meshEdgesFirst = _capFaces.Count > 0 || _lensFaces.Count > 0 || _poleFourSidedFaces.Count > 0 ||
                                  (poleThreeBlockSurfaceIds.Count > 0 && !quasiStructured) || placeSplitNodes;
            if (meshEdgesFirst)
            {
                // Under the quad-dominant recombination the edges keep the counts its balance measured them with, which
                // gmsh gives a curve that is not transfinite only once the surfaces are recombined
                double recombineAll = Gmsh.Option.GetNumber("Mesh.RecombineAll");
                if (gmshSetupItem.AlgorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant)
                    Gmsh.Option.SetNumber("Mesh.RecombineAll", 1);
                GenerateMesh(1);
                Gmsh.Option.SetNumber("Mesh.RecombineAll", recombineAll);
                if (placeSplitNodes) GmshMirrorNodes.PlaceSplitNodes(mirrorSplits, _mirrorPieceCounts);
            }
            // Recombine all. gmsh refuses a full-quad recombination of a periodic surface ("Full-quad recombination not
            // ready yet for periodic surfaces"), so the tubes, whose mesh GmshTubeMesher replaces, and the caps whose grid
            // was refused are left out of it, and so are the lens faces and the three- and four-sided faces with a pole
            // on a periodic surface, a sphere or a cone, whose grid was refused, on the face alone as well, or that wait
            // for the grid of their submapped face to be refused, and the three-sided, submapped and ring faces on a
            // periodic surface - a cylinder -, whose grid replaces gmsh's mesh after it
            HashSet<int> unrecombinedSurfaceIds = new HashSet<int>();
            bool fullQuad = IsFullQuad(gmshSetupItem.AlgorithmRecombine);
            if (fullQuad)
            {
                unrecombinedSurfaceIds.UnionWith(_tubeFaces.Select(face => face.FaceId));
                unrecombinedSurfaceIds.UnionWith(_capFaces.Select(face => face.FaceId));
                unrecombinedSurfaceIds.UnionWith(_lensFaces.Select(face => face.FaceId).Concat(_lensFallbackFaces.Keys)
                                                           .Concat(_refusedLensFaceIds)
                                                           .Concat(poleThreeBlockSurfaceIds)
                                                           .Concat(_poleFourSidedFaces.Select(face => face.FaceId))
                                                           .Concat(_threeBlockFaces.Select(face => face.FaceId))
                                                           .Concat(_submapFaces.Select(face => face.FaceId))
                                                           .Concat(_ringFaces.Select(face => face.FaceId))
                                                           .Where(IsPeriodicSurface));
            }
            if (recombine) SetShellRecombination(unrecombinedSurfaceIds);
            //
            bool movedEdgeNodes = false;
            List<GmshShellGridQuality> trialGrids = new List<GmshShellGridQuality>();
            bool switchToFaceRecombination = false;
            // The other loops of a submap with a round hole take part; the round loop is transparent to spacing.
            // A face whose turns were found by search has corners on its sides and no straight lattice to match: the
            // nodes of its edges move with the faces beside it, as those of a free face do
            HashSet<int> searchedSubmapIds = new HashSet<int>(
                _submapFaces.Where(face => face.HasSearchedTurns)
                            .Select(face => face.FaceId));
            SubmapFace[] spacingSubmaps = _submapFaces.Where(face => !_lensFallbackFaces.ContainsKey(face.FaceId) &&
                                                                     !searchedSubmapIds.Contains(face.FaceId))
                                                     .ToArray();
            if (_shellSpacingFaces != null || spacingSubmaps.Length > 0)
            {
                Action meshEdges = meshEdgesFirst ? (Action)null : () => GenerateMesh(1);
                // A four-sided face with an edge inside it is laid by GmshThreeBlockMesher and matched as the others
                HashSet<int> blockSurfaceIds = new HashSet<int>(_threeBlockFaces.Where(face => face.NumberOfSides == 4)
                                                                                .Select(face => face.FaceId));
                IEnumerable<TransfiniteFace> spacingFaces =
                    (_shellSpacingFaces ?? new List<TransfiniteFace>()).Where(face => face.NumberOfSides == 4 &&
                                                                 (_transfiniteSurfaceIds.Contains(face.FaceId) ||
                                                                  blockSurfaceIds.Contains(face.FaceId)));
                if (quasiStructured) spacingFaces = spacingFaces.Where(face => !GmshLensMesher.HasPoleCorner(face));
                HashSet<int> fixedSurfaceIds = new HashSet<int>(_capFaces.Select(face => face.FaceId)
                    .Concat(_lensFaces.Select(face => face.FaceId)).Concat(_lensFallbackFaces.Keys)
                    .Concat(_poleFourSidedFaces.Select(face => face.FaceId))
                    .Concat(_threeBlockFaces.Where(face => face.NumberOfSides == 3).Select(face => face.FaceId))
                    .Concat(_submapFaces.Select(face => face.FaceId).Where(id => !searchedSubmapIds.Contains(id)))
                    .Concat(_ringFaces.Select(face => face.FaceId))
                    .Concat(_tubeFaces.Select(face => face.FaceId)));
                Func<int, double> getSurfaceArea = surfaceId =>
                {
                    double area = 0;
                    if (_isOCC) Gmsh.Model.OCC.GetMass(2, surfaceId, out area);
                    return area;
                };
                Func<int, double?> getFreeQuality = null;
                if (!fullQuad && !quasiStructured &&
                    gmshSetupItem.OptimizeFirstOrderShell == GmshOptimizeFirstOrderShellEnum.None)
                {
                    bool quadDominant = gmshSetupItem.AlgorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant;
                    getFreeQuality = surfaceId => TrialFreeShellSurface(surfaceId, quadDominant);
                }
                movedEdgeNodes = GmshShellSideSpacing.Match(spacingFaces, spacingSubmaps, _transfiniteSurfaceIds,
                                                           fixedSurfaceIds, getSurfaceArea, meshEdges, recombine, grid =>
                {
                    // The grid of a face with an edge inside it is laid over its free mesh in any case
                    if (blockSurfaceIds.Contains(grid.FaceId)) return;
                    trialGrids.Add(grid);
                    int surfaceId = grid.FaceId;
                    Gmsh.Model.Mesh.RemoveConstraints(new[] { Tuple.Create(2, surfaceId) });
                    _transfiniteSurfaceIds.Remove(surfaceId);
                    if (fullQuad)
                    {
                        // The native full-quad algorithm can halve the fixed boundary mesh of a free face.
                        switchToFaceRecombination |= unrecombinedSurfaceIds.Count == 0;
                        unrecombinedSurfaceIds.Add(surfaceId);
                    }
                    else if (recombine && !unrecombinedSurfaceIds.Contains(surfaceId))
                        Gmsh.Model.Mesh.SetRecombine(2, surfaceId);
                }, getFreeQuality, mirrorSplits);
                if (switchToFaceRecombination) SetShellRecombination(unrecombinedSurfaceIds);
            }
            if (meshEdgesFirst)
            {
                foreach (var face in _capFaces)
                {
                    if (GmshCapMesher.Mesh(face, _capSeamNumOfElements[face.FaceId],
                                           _capNumOfElementsRound[face.FaceId], recombine, out reason))
                        laidSurfaceIds.Add(face.FaceId);
                    else WriteCapFreeMessage(face.FaceId, reason);
                }
                foreach (var face in _lensFaces)
                {
                    if (GmshLensMesher.Mesh(face, recombine, out reason, _mirrorPlanes))
                        laidSurfaceIds.Add(face.FaceId);
                    else WriteLensFreeMessage(face.FaceId, reason);
                }
                foreach (var face in _threeBlockFaces.Where(face => !quasiStructured &&
                                                                    poleThreeBlockSurfaceIds.Contains(face.FaceId))
                                                     .Concat(_poleFourSidedFaces))
                {
                    if (GmshLensMesher.MeshPoleCornerFace(face, recombine, out reason)) laidSurfaceIds.Add(face.FaceId);
                    else WriteTransfiniteFreeMessage(face.FaceId, reason);
                }
            }
            //
            bool keepExistingMesh = movedEdgeNodes || laidSurfaceIds.Count > 0 || trialGrids.Count > 0;
            try
            {
                if (keepExistingMesh) Gmsh.Option.SetNumber("Mesh.MeshOnlyEmpty", 1);
                if (preview) GenerateMesh(2);
                else GenerateMesh(2);
            }
            finally
            {
                if (keepExistingMesh) Gmsh.Option.SetNumber("Mesh.MeshOnlyEmpty", 0);
            }
            // gmsh keeps the mesh of the faces it merged beside the mesh of their region
            bool merged = _faceMerger != null && _faceMerger.NumberOfRegions > 0;
            if (merged) _faceMerger.ClearReplacedMeshes();
            // The three-sided faces become three blocks of quads around one inner node, split into triangles where the
            // surfaces are not recombined, each left as gmsh meshed it when its grid folds or is poor, on the counts
            // balanced for it
            HashSet<int> structuredSurfaceIds = new HashSet<int>(_transfiniteSurfaceIds);
            foreach (var face in _threeBlockFaces)
            {
                bool laid;
                if (!poleThreeBlockSurfaceIds.Contains(face.FaceId))
                    laid = GmshThreeBlockMesher.Mesh(face, recombine, out reason);
                else if (!quasiStructured) continue;
                else laid = GmshLensMesher.MeshPoleCornerFace(face, recombine, out reason);
                if (laid) structuredSurfaceIds.Add(face.FaceId);
                else WriteTransfiniteFreeMessage(face.FaceId, reason);
            }
            // The submapped faces likewise, each left as gmsh meshed it when its grid folds or is poor, or meshed as a
            // lens face when it is one
            LensFace lensFace;
            string lensReason = null;
            foreach (var face in _submapFaces)
            {
                // A face whose turns were found by search has corners on its sides, which straight lattice lines would
                // shear the whole grid to meet
                bool keepOrthogonal = !_lensFallbackFaces.ContainsKey(face.FaceId) && !face.HasSearchedTurns;
                // A face whose turns were found by search is kept with a grid as good and as even as the search asked
                // for, on the numbers of elements it is given
                if (face.HasSearchedTurns)
                {
                    string searchedReason = GetSearchedGridReason(face, keepOrthogonal);
                    if (searchedReason != null)
                    {
                        WriteSubmapFreeMessage(face.FaceId, searchedReason);
                        continue;
                    }
                }
                if (GmshSubmapMesher.Mesh(face, recombine, out reason, keepOrthogonal))
                    structuredSurfaceIds.Add(face.FaceId);
                else if (_lensFallbackFaces.TryGetValue(face.FaceId, out lensFace) &&
                         GmshLensMesher.Mesh(lensFace, recombine, out lensReason, _mirrorPlanes))
                    structuredSurfaceIds.Add(face.FaceId);
                else
                {
                    WriteSubmapFreeMessage(face.FaceId, reason);
                    if (lensFace != null) WriteLensFreeMessage(face.FaceId, lensReason);
                }
            }
            foreach (var face in _ringFaces)
            {
                if (GmshRingMesher.Mesh(face, recombine, out reason)) structuredSurfaceIds.Add(face.FaceId);
                else WriteRingFreeMessage(face.FaceId, reason);
            }
            foreach (var face in _tubeFaces)
            {
                if (GmshTubeMesher.Mesh(face, _tubeSeamNumOfElements[face.FaceId], recombine, out reason))
                    structuredSurfaceIds.Add(face.FaceId);
                else WriteTubeFreeMessage(face.FaceId, reason);
            }
            // The faces split into patches, each left as gmsh meshed it when its patches fold or are poor. Recombined, the
            // patches must be nearly as good as the free mesh the face keeps without them, turned into quads only under
            // the quad-dominant recombination, which is made first to be measured, as for a sweep source
            bool cleanPatchFaces = _isOCC && gmshSetupItem.AlgorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant;
            foreach (var face in _patchFaces)
            {
                if (structuredSurfaceIds.Contains(face.FaceId) || laidSurfaceIds.Contains(face.FaceId)) continue;
                bool laid;
                double minScaledJacobian = recombine ? GetPatchMinScaledJacobian(face.FaceId, cleanPatchFaces) :
                                                       GmshPatchMesher.MinScaledJacobian;
                try
                {
                    laid = GmshPatchMesher.Mesh(face, recombine, out reason, minScaledJacobian);
                }
                catch (CaeException ex)
                {
                    laid = false;
                    reason = ex.Message;
                }
                if (laid) structuredSurfaceIds.Add(face.FaceId);
                else WritePatchFreeMessage(face.FaceId, reason);
            }
            structuredSurfaceIds.UnionWith(laidSurfaceIds);
            Dictionary<int, string> trialQuadMessages = null;
            // The quad-dominant recombination turns every face meshed free into quads but where they would be worse
            if (merged && gmshSetupItem.AlgorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant)
                _writeOutput?.Invoke("Merge faces: the merged faces are recombined by the Blossom algorithm; the " +
                                     "quad-dominant conversion works face by face and is left out.");
            else if (_isOCC && gmshSetupItem.AlgorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant)
            {
                Tuple<int, int>[] surfaceDimTags;
                Gmsh.Model.GetEntities(out surfaceDimTags, 2);
                if (trialGrids.Count > 0) trialQuadMessages = trialGrids.ToDictionary(grid => grid.FaceId,
                                                                                      grid => (string)null);
                MeshQuadDominantSurfaces(surfaceDimTags.Select(dimTag => dimTag.Item2)
                                                       .Where(surfaceId => !structuredSurfaceIds.Contains(surfaceId)),
                                         trialQuadMessages);
            }
            else if (fullQuad && trialGrids.Count > 0)
            {
                MeshQuadDominantSurfaces(trialGrids.Select(grid => grid.FaceId),
                                         trialGrids.ToDictionary(grid => grid.FaceId, grid => (string)null));
            }
            // Optimize first order
            if (gmshSetupItem.OptimizeFirstOrderShell != GmshOptimizeFirstOrderShellEnum.None)
            {
                Tuple<int, int>[] dimTags = new Tuple<int, int>[0];
                Gmsh.Model.Mesh.Optimize(gmshSetupItem.OptimizeFirstOrderShell.ToString(), false, 10, dimTags);
            }
            //
            foreach (GmshShellGridQuality grid in trialGrids)
            {
                string lean = "the numbers of elements on its sides lean its grid by " +
                              Math.Round(grid.LeanDegrees) + " degrees";
                if (grid.TryRestore(fullQuad))
                {
                    structuredSurfaceIds.Add(grid.FaceId);
                    _writeOutput?.Invoke(NameGmshEntities("Transfinite: Surface " + grid.FaceId + " is meshed with " +
                                                          "its grid - " + lean +
                                                          " and the free mesh is no better."));
                }
                else
                {
                    WriteTransfiniteFreeMessage(grid.FaceId, lean);
                    if (trialQuadMessages != null && trialQuadMessages[grid.FaceId] != null)
                        _writeOutput?.Invoke(trialQuadMessages[grid.FaceId]);
                }
            }
            // The faces meshed free get a row of quads along their edges; Irregular, the default, is a rule of quads
            // and leaves a mesh of triangles as it is. The rows are laid face by face, so merged faces get none
            ShellGmsh shellGmsh = gmshSetupItem as ShellGmsh;
            if (!merged && shellGmsh != null && shellGmsh.BoundaryLayer != GmshBoundaryLayerEnum.None &&
                (recombine || shellGmsh.BoundaryLayer != GmshBoundaryLayerEnum.Irregular))
                InsertBoundaryRows(shellGmsh.BoundaryLayer, structuredSurfaceIds, recombine, !fullQuad,
                                   gmshSetupItem.AlgorithmRecombine == GmshAlgorithmRecombineEnum.QuadDominant);
            MirrorSurfaceNodes(null);
        }
        /// <summary>
        /// Gathers the faces of the shell that join smoothly into regions gmsh meshes as one surface each
        /// (GmshFaceMerger). An edge with a local mesh size stays an edge of the mesh.
        /// </summary>
        private void MergeShellFaces(ShellGmsh shellGmsh)
        {
            double maxSize = shellGmsh.MergeMaxSize;
            if (maxSize <= 0) maxSize = CaeMesh.ShellGmsh.MergeSizeInElementSizes * _gmshData.PartMeshingParameters.MaxH;
            HashSet<int> keptEdgeIds = new HashSet<int>(_gmshData.EdgeIdNumElements.Keys);
            // The size grading is made from a curve mesh that is cleared again. It is made here, on the single edges:
            // made once the regions are set, gmsh would mesh the joined curves, clear them and mesh them a second time,
            // and the mesher did not come back from the first region
            if (_graded) SetSizeGrading();
            _faceMerger = GmshFaceMerger.Merge(shellGmsh.MergeAngleDeg, maxSize, keptEdgeIds);
            if (_faceMerger.NumberOfRegions == 0)
                _writeOutput?.Invoke("Merge faces: no faces join at less than " + shellGmsh.MergeAngleDeg + "°, so " +
                                     "every face is meshed on its own.");
            else
                _writeOutput?.Invoke("Merge faces: " + _faceMerger.NumberOfMergedFaces + " faces are meshed as " +
                                     _faceMerger.NumberOfRegions + " regions no larger than " + Math.Round(maxSize, 3) +
                                     "; " + _faceMerger.NumberOfRemovedEdges + " edges carry no nodes of their own.");
        }
        /// <summary>
        /// Lays a row of quads along the loops the setting asks for on every face that is not structured
        /// (GmshBoundaryRows.Lay), and writes why a face keeps its free mesh. Irregular, the default, also turns the
        /// edges of the structured faces (GmshBoundaryRows.Tidy) and writes one line instead: how many of the faces
        /// that break the boundary rule it changed and how many keep their mesh. Only the faces given are judged, when
        /// they are given.
        /// </summary>
        private void InsertBoundaryRows(GmshBoundaryLayerEnum boundaryLayer, HashSet<int> structuredSurfaceIds,
                                        bool quads, bool triangles, bool quadDominant,
                                        HashSet<int> onlySurfaceIds = null)
        {
            bool irregular = boundaryLayer == GmshBoundaryLayerEnum.Irregular;
            int numOfChanged = 0;
            int numOfKept = 0;
            Tuple<int, int>[] surfaceDimTags;
            Gmsh.Model.GetEntities(out surfaceDimTags, 2);
            if (onlySurfaceIds != null)
                surfaceDimTags = surfaceDimTags.Where(dimTag => onlySurfaceIds.Contains(dimTag.Item2)).ToArray();
            foreach (var surfaceId in surfaceDimTags.Select(dimTag => dimTag.Item2)
                                                    .Where(surfaceId => !structuredSurfaceIds.Contains(surfaceId)))
            {
                string reason;
                bool changed = false;
                try
                {
                    // A face that keeps the boundary rule needs no row of Irregular
                    if (irregular && GmshBoundaryRows.KeepsRule(surfaceId)) continue;
                    GmshBoundaryValences.SetBudget(GmshBoundaryRows.MaxFaceTries);
                    changed = GmshBoundaryRows.Lay(surfaceId, boundaryLayer, quads, triangles, quadDominant,
                                                   out reason);
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    reason = ex.Message.Trim().TrimEnd('.');
                }
                finally
                {
                    GmshBoundaryValences.ClearBudget();
                }
                if (irregular)
                {
                    if (changed) numOfChanged++;
                    else numOfKept++;
                }
                else if (reason != null)
                    _writeOutput?.Invoke(NameGmshEntities("Boundary rows: Surface " + surfaceId + " gets no row - " +
                                                          reason + "."));
            }
            // The structured faces are brought to the boundary rule by turning edges
            if (!irregular) return;
            foreach (var surfaceId in surfaceDimTags.Select(dimTag => dimTag.Item2)
                                                    .Where(surfaceId => structuredSurfaceIds.Contains(surfaceId)))
            {
                bool changed = false;
                try
                {
                    if (GmshBoundaryRows.KeepsRule(surfaceId)) continue;
                    GmshBoundaryValences.SetBudget(GmshBoundaryRows.MaxFaceTries);
                    changed = GmshBoundaryRows.Tidy(surfaceId, quads, triangles, quadDominant, out _);
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    // The face keeps its mesh
                }
                finally
                {
                    GmshBoundaryValences.ClearBudget();
                }
                if (changed) numOfChanged++;
                else numOfKept++;
            }
            if (numOfChanged + numOfKept == 0) return;
            string changedText = numOfChanged + (numOfChanged == 1 ? " face changed" : " faces changed");
            string keptText = numOfKept == 1 ? "1 keeps its mesh" : numOfKept + " keep their mesh";
            _writeOutput?.Invoke("Boundary rows: " +
                                 (numOfKept == 0 ? changedText :
                                  numOfChanged == 0 ? (numOfKept == 1 ? "1 face keeps its mesh" :
                                                                        numOfKept + " faces keep their mesh") :
                                  changedText + ", " + keptText) + ".");
        }
        private double? TrialFreeShellSurface(int surfaceId, bool quadDominant)
        {
            if (IsPeriodicSurface(surfaceId) || Gmsh.Model.GetVisibility(2, surfaceId) != 1) return null;
            Tuple<int, int>[] target = new[] { Tuple.Create(2, surfaceId) };
            Gmsh.Model.GetEntities(out Tuple<int, int>[] surfaces, 2);
            Tuple<int, int>[] hidden = surfaces.Where(surface => surface.Item2 != surfaceId &&
                                                                 Gmsh.Model.GetVisibility(2, surface.Item2) == 1)
                                              .ToArray();
            double onlyVisible = Gmsh.Option.GetNumber("Mesh.MeshOnlyVisible");
            double onlyEmpty = Gmsh.Option.GetNumber("Mesh.MeshOnlyEmpty");
            try
            {
                Gmsh.Model.SetVisibility(hidden, 0);
                Gmsh.Option.SetNumber("Mesh.MeshOnlyVisible", 1);
                Gmsh.Option.SetNumber("Mesh.MeshOnlyEmpty", 1);
                GenerateMesh(2);
                if (quadDominant)
                {
                    try { GmshQuadMesher.Mesh(surfaceId, out _, out _); }
                    catch (Exception ex) when (!(ex is OutOfMemoryException)) { }
                }
                return GmshShellGridQuality.GetFreeQuality(surfaceId, false, out _);
            }
            finally
            {
                try { Gmsh.Model.Mesh.Clear(target); }
                finally
                {
                    Gmsh.Option.SetNumber("Mesh.MeshOnlyEmpty", onlyEmpty);
                    Gmsh.Option.SetNumber("Mesh.MeshOnlyVisible", onlyVisible);
                    Gmsh.Model.SetVisibility(hidden, 1);
                }
            }
        }
        private static void SetShellRecombination(HashSet<int> unrecombinedSurfaceIds)
        {
            bool recombineAll = unrecombinedSurfaceIds.Count == 0;
            Gmsh.Option.SetNumber("Mesh.RecombineAll", recombineAll ? 1 : 0);
            if (recombineAll) return;
            //
            Gmsh.Model.GetEntities(out Tuple<int, int>[] surfaceDimTags, 2);
            foreach (var surfaceDimTag in surfaceDimTags)
            {
                if (!unrecombinedSurfaceIds.Contains(surfaceDimTag.Item2))
                    Gmsh.Model.Mesh.SetRecombine(2, surfaceDimTag.Item2);
            }
        }
        private void TetrahedralGmsh(GmshSetupItem gmshSetupItem, bool preview)
        {
            bool recombine = gmshSetupItem.AlgorithmRecombine != GmshAlgorithmRecombineEnum.None;
            // Recombine all
            if (recombine) Gmsh.Option.SetNumber("Mesh.RecombineAll", 1);
            //
            if (preview) GenerateMesh(1);
            else GenerateMesh(3);
            // Optimize first order
            if (gmshSetupItem.OptimizeFirstOrderSolid != GmshOptimizeFirstOrderSolidEnum.None)
            {
                Tuple<int, int>[] dimTags = new Tuple<int, int>[0];
                Gmsh.Model.Mesh.Optimize(gmshSetupItem.OptimizeFirstOrderSolid.ToString(), false, 10, dimTags);
            }
        }
        private void TransfiniteMesh(bool preview)
        {
            if (preview) GenerateMesh(1);
            else if (_threeBlockPrisms.Count == 0) GenerateMesh(3);
            else
            {
                GenerateMesh(2);
                // The caps are meshed before the other volumes, which may share them
                Dictionary<int, IntPtr[]> capNodeTags = new Dictionary<int, IntPtr[]>();
                Dictionary<int, ThreeBlockGrid> capGrids = new Dictionary<int, ThreeBlockGrid>();
                foreach (var prism in _threeBlockPrisms) prism.MeshCaps(capNodeTags, capGrids);
                // gmsh meshes the other volumes, and the prisms are hidden from it. It must not renumber the nodes,
                // or the tags of the caps no longer hold
                Tuple<int, int>[] volumeDimTags;
                Gmsh.Model.GetEntities(out volumeDimTags, 3);
                HashSet<int> prismVolumeIds = new HashSet<int>(_threeBlockPrisms.Select(prism => prism.VolumeId));
                if (volumeDimTags.Any(dimTag => !prismVolumeIds.Contains(dimTag.Item2)))
                {
                    Tuple<int, int>[] prismDimTags = prismVolumeIds.Select(id => new Tuple<int, int>(3, id)).ToArray();
                    double renumber = Gmsh.Option.GetNumber("Mesh.Renumber");
                    Gmsh.Model.SetVisibility(prismDimTags, 0);
                    Gmsh.Option.SetNumber("Mesh.MeshOnlyVisible", 1);
                    Gmsh.Option.SetNumber("Mesh.Renumber", 0);
                    try
                    {
                        if (_graded) SetSizeGrading();
                        Gmsh.Model.Mesh.Generate(3);
                    }
                    finally
                    {
                        Gmsh.Option.SetNumber("Mesh.Renumber", renumber);
                        Gmsh.Option.SetNumber("Mesh.MeshOnlyVisible", 0);
                        Gmsh.Model.SetVisibility(prismDimTags, 1);
                    }
                }
                foreach (var prism in _threeBlockPrisms) prism.Build(capNodeTags, capGrids);
            }
        }
        /// <summary>
        /// The sweep. The preview of one whose counts no assignment keeps meshes the curves with the counts closest to its
        /// rows instead, and shows them with the surfaces and edges of the rows that cannot be kept.
        /// </summary>
        private void SweepMesh(SweepMesh sweepMesh, MeshingParameters meshingParameters, bool preview)
        {
            try
            {
                MeshSweep(sweepMesh, meshingParameters, preview);
            }
            catch (SweepCountConflictException) when (preview)
            {
                GenerateMesh(1);
            }
        }
        private void MeshSweep(SweepMesh sweepMesh, MeshingParameters meshingParameters, bool preview)
        {
            if (sweepMesh == null) throw new NotSupportedException();
            //
            bool recombine = GetAlgorithmRecombine(sweepMesh) != GmshAlgorithmRecombineEnum.None;
            _sweepRecombine = recombine;
            _sweepQuadDominant = GetAlgorithmRecombine(sweepMesh) == GmshAlgorithmRecombineEnum.QuadDominant;
            // Get surface item ids
            Dictionary<int, int[]> surfaceIdEdgeIds;
            Dictionary<int, int[]> surfaceIdVertexIds;
            GetSurfaceItems(out surfaceIdEdgeIds, out surfaceIdVertexIds);
            // One block per swept volume, in the order in which the blocks feed each other
            List<SweepBlock> blocks = _sweepBlocks ?? GetSweepBlocks(sweepMesh, surfaceIdVertexIds.Keys);
            MarkRingClosingBlocks(blocks);
            //
            List<SweepWall> walls = new List<SweepWall>();
            List<SweepChain> chains = new List<SweepChain>();
            List<int> chainBlockIndices = new List<int>();
            HashSet<int> wallSurfaceIds = new HashSet<int>();
            HashSet<int> targetSurfaceIds = new HashSet<int>();
            _revolvedBlocks = new List<SweepRevolvedBlock>();
            _revolvedLayerCounts = new Dictionary<SweepRevolvedBlock, int[]>();
            _revolvedLevels = new Dictionary<SweepRevolvedBlock, double[]>();
            _quadWildRevolvedChains = new List<Tuple<int[], int>>();
            foreach (var block in blocks)
            {
                // Set source surfaces
                if (recombine)
                {
                    foreach (var sourceSurfaceId in block.SourceSurfaceIds)
                    {
                        if (_quadWildSourceIds.Contains(sourceSurfaceId)) continue;
                        Gmsh.Model.Mesh.SetRecombine(2, sourceSurfaceId);
                        if (IsFullQuad(GetAlgorithmRecombine(sweepMesh))) _fullQuadSourceIds.Add(sourceSurfaceId);
                    }
                }
                // A revolved block has no walls of the sweep between two ends: it builds them itself
                if (block.IsRevolved)
                {
                    _revolvedBlocks.Add(new SweepRevolvedBlock(block));
                    targetSurfaceIds.UnionWith(block.TargetSurfaceIds);
                    continue;
                }
                // Set side surfaces. A wall whose side is built from several edges - which is what a
                // split source face produces - needs its four corners nominated by hand, and needs the
                // element counts on its opposite sides reconciled first. A wall two blocks share is one
                // wall, with the same edges in the same roles seen from either side.
                List<SweepChain> blockChains;
                HashSet<int> directionEdgeIds = GetBlockDirectionEdgeIds(block, surfaceIdEdgeIds, out blockChains);
                chains.AddRange(blockChains);
                for (int i = 0; i < blockChains.Count; i++) chainBlockIndices.Add(blocks.IndexOf(block));
                foreach (var wall in SweepWallTopology.Classify(block.SourceSurfaceIds, block.WallSurfaceIds,
                                                                block.TargetSurfaceIds, surfaceIdEdgeIds, directionEdgeIds))
                {
                    if (wallSurfaceIds.Add(wall.SurfaceId)) walls.Add(wall);
                }
                if (!block.ClosesRing) targetSurfaceIds.UnionWith(block.TargetSurfaceIds);
            }
            int[] tetrahedralVolumeIds = GetTetrahedralVolumeIds(blocks);
            if (GetAlgorithmMesh2D(sweepMesh) == GmshAlgorithmMesh2DEnum.QuasiStructuredQuad)
                MeshTetrahedralSurfacesByTriangles();
            // A count the user pinned on an edge of a source gmsh halves is evened out before the walls are resolved
            // from it; the counts the walls carry to the sources are evened out where they are resolved
            foreach (var edgeId in MakeFullQuadEdgeCountsEven(GetFreeFullQuadSourceIds(_gmshData.EdgeIdNumElements),
                                                              _gmshData.EdgeIdNumElements))
                Gmsh.Model.Mesh.SetTransfiniteCurve(edgeId, _gmshData.EdgeIdNumElements[edgeId] + 1);
            // Whether the walls came out of the 2D pass as the structured grid the sweep needs shows only
            // when that grid is walked, so the whole pass is one attempt that either builds the sweep or
            // fails. The counts the item itself carries are kept, since a second attempt has to resolve its
            // own and not read back what the first one wrote
            Dictionary<int, int> pinnedEdgeIdNumElements = new Dictionary<int, int>(_gmshData.EdgeIdNumElements);
            try
            {
                MeshSweepBlocks(sweepMesh, blocks, walls, chains, targetSurfaceIds, surfaceIdEdgeIds,
                                chainBlockIndices, preview, true);
            }
            catch (CaeException)
            {
                // The quasi-structured quad algorithm meshes the curves of the surfaces it meshes again, with
                // sizes of its own and regardless of the counts pinned on them, so a wall's source side may no
                // longer match its target side, and one column of the wall grid may come out with fewer layers
                // than the next. Measured: neither meshing the sources first nor rebuilding the walls to its
                // counts survives its final pass over every quad surface, so the source is meshed with the
                // Frontal-Delaunay algorithm and recombined instead
                if (GetAlgorithmMesh2D(sweepMesh) != GmshAlgorithmMesh2DEnum.QuasiStructuredQuad) throw;
                _writeOutput?.Invoke("Sweep: the side surfaces could not be meshed with the structured grid the sweep needs " +
                                     "under the quasi-structured quad algorithm. The source surfaces are meshed with the " +
                                     "Frontal-Delaunay algorithm and recombined instead.");
                Gmsh.Option.SetNumber("Mesh.Algorithm", (int)GmshAlgorithmMesh2DEnum.FrontalDelaunay);
                SetGlobalMeshSizes(GmshAlgorithmMesh2DEnum.FrontalDelaunay);
                foreach (var block in blocks)
                {
                    foreach (var sourceSurfaceId in block.SourceSurfaceIds)
                    {
                        Gmsh.Model.Mesh.SetRecombine(2, sourceSurfaceId);
                        if (IsFullQuad(GetAlgorithmRecombine(sweepMesh))) _fullQuadSourceIds.Add(sourceSurfaceId);
                    }
                }
                // The second attempt measures the edges as the other algorithm meshes them. The counts of the
                // first attempt would reach it twice - through the table it wrote and through the transfinite
                // constraints it set, which a fresh 1D mesh would simply reproduce - so both are taken back and
                // the sweep is prepared the way it would have been had this algorithm been chosen from the start
                _gmshData.EdgeIdNumElements.Clear();
                foreach (var entry in pinnedEdgeIdNumElements) _gmshData.EdgeIdNumElements.Add(entry.Key, entry.Value);
                RemoveWallEdgeConstraints(walls);
                MeshSweepBlocks(sweepMesh, blocks, walls, chains, targetSurfaceIds, surfaceIdEdgeIds,
                                chainBlockIndices, preview, false);
            }
            // The edges made by carrying the splits across are scaffolding: their nodes stay, being nodes of
            // the surface meshes, but their line elements would become model edges splitting the faces once
            // the mesh is read - which is what the item asks for when it keeps them
            if (_scaffoldEdgeIds != null && !sweepMesh.KeepImprintEdges)
            {
                foreach (var edgeId in _scaffoldEdgeIds) Gmsh.Model.Mesh.RemoveElements(1, edgeId);
            }
            // The cells no block covers are meshed by tetrahedra on what the sweep left on their boundaries
            if (!preview && tetrahedralVolumeIds.Length > 0)
            {
                string workDirectory = Path.GetDirectoryName(Path.GetFullPath(_gmshData.InpFileName));
                string[] cellNames = tetrahedralVolumeIds.Select(GetVolumePartName).ToArray();
                SweepTetrahedralFill.Fill(tetrahedralVolumeIds, cellNames, _gmshData.NetgenMesherFileName,
                                          _gmshData.NetgenMeshParametersFileName, workDirectory,
                                          message => _writeOutput?.Invoke(NameGmshEntities(message)));
            }
        }
        /// <summary>
        /// The part a volume of a compound was written out of.
        /// </summary>
        private string GetVolumePartName(int volumeId)
        {
            int partId;
            string partName;
            if (GetVolumePartIds().TryGetValue(volumeId, out partId) && _gmshData.PartIdPartName != null &&
                _gmshData.PartIdPartName.TryGetValue(partId, out partName))
                return partName;
            return "the cell of gmsh volume " + volumeId;
        }
        /// <summary>
        /// The id of the part every volume of a compound was written out of, read off the names of its boundary
        /// surfaces. A surface two cells share is named after one of them only, so a surface no other volume shares
        /// names its volume, and a shared surface named after a part no other volume is known to be names it too;
        /// a cell its neighbours enclose on every side may have no surface named after it, and is the part left
        /// over when it is the only volume left. A volume none of these tell is not in the map.
        /// </summary>
        private Dictionary<int, int> GetVolumePartIds()
        {
            int[] volumeIds;
            int topologyId;
            Tuple<int, int>[] volumeDimTags;
            Tuple<int, int>[] surfaceDimTags;
            Gmsh.Model.GetEntities(out volumeDimTags, 3);
            Dictionary<int, List<Tuple<int, int[]>>> volumeIdSurfaces = new Dictionary<int, List<Tuple<int, int[]>>>();
            HashSet<int> allPartIds = new HashSet<int>();
            if (_gmshData.PartIdPartName != null) allPartIds.UnionWith(_gmshData.PartIdPartName.Keys);
            foreach (var volumeDimTag in volumeDimTags)
            {
                List<Tuple<int, int[]>> surfaces = new List<Tuple<int, int[]>>();
                Gmsh.Model.GetBoundary(new Tuple<int, int>[] { volumeDimTag }, out surfaceDimTags, false, false, false);
                foreach (var surfaceDimTag in surfaceDimTags)
                {
                    int surfaceId = Math.Abs(surfaceDimTag.Item2);
                    if (!_gmshSurfaceIdTopologyId.TryGetValue(surfaceId, out topologyId)) continue;
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out volumeIds, out _);
                    int partId = FeMesh.GetPartIdFromGmshTopologyId(topologyId);
                    surfaces.Add(new Tuple<int, int[]>(partId, volumeIds));
                    allPartIds.Add(partId);
                }
                volumeIdSurfaces.Add(volumeDimTag.Item2, surfaces);
            }
            //
            Dictionary<int, int> volumeIdPartId = new Dictionary<int, int>();
            foreach (var entry in volumeIdSurfaces)
            {
                Tuple<int, int[]> unshared = entry.Value.FirstOrDefault(surface => surface.Item2.Length == 1);
                if (unshared != null) volumeIdPartId.Add(entry.Key, unshared.Item1);
            }
            bool found = true;
            while (found)
            {
                found = false;
                HashSet<int> knownPartIds = new HashSet<int>(volumeIdPartId.Values);
                foreach (var entry in volumeIdSurfaces)
                {
                    if (volumeIdPartId.ContainsKey(entry.Key)) continue;
                    Tuple<int, int[]> own = entry.Value.FirstOrDefault(surface => !knownPartIds.Contains(surface.Item1));
                    if (own == null) continue;
                    volumeIdPartId.Add(entry.Key, own.Item1);
                    knownPartIds.Add(own.Item1);
                    found = true;
                }
            }
            int[] unknownVolumeIds = volumeIdSurfaces.Keys.Where(id => !volumeIdPartId.ContainsKey(id)).ToArray();
            int[] unknownPartIds = allPartIds.Where(id => !volumeIdPartId.ContainsValue(id)).ToArray();
            if (unknownVolumeIds.Length == 1 && unknownPartIds.Length == 1)
                volumeIdPartId.Add(unknownVolumeIds[0], unknownPartIds[0]);
            return volumeIdPartId;
        }
        /// <summary>
        /// The volumes of a compound that no sweep block covers: the cells that cannot be swept, which the model side
        /// leaves to tetrahedra rather than refusing the compound.
        /// </summary>
        private static int[] GetTetrahedralVolumeIds(List<SweepBlock> blocks)
        {
            Tuple<int, int>[] volumeDimTags;
            Gmsh.Model.GetEntities(out volumeDimTags, 3);
            HashSet<int> blockVolumeIds = new HashSet<int>(blocks.Select(block => block.VolumeId));
            return volumeDimTags.Select(dimTag => dimTag.Item2).Where(id => !blockVolumeIds.Contains(id)).ToArray();
        }
        /// <summary>
        /// The surfaces that belong to no sweep block and so bound only the cells left to tetrahedra.
        /// </summary>
        private static HashSet<int> GetTetrahedralSurfaceIds(List<SweepBlock> blocks)
        {
            Tuple<int, int>[] surfaceDimTags;
            Gmsh.Model.GetEntities(out surfaceDimTags, 2);
            HashSet<int> surfaceIds = new HashSet<int>(surfaceDimTags.Select(dimTag => dimTag.Item2));
            foreach (var block in blocks)
            {
                surfaceIds.ExceptWith(block.SourceSurfaceIds);
                surfaceIds.ExceptWith(block.WallSurfaceIds);
                surfaceIds.ExceptWith(block.TargetSurfaceIds);
            }
            return surfaceIds;
        }
        /// <summary>
        /// Structures the four-sided faces that bound only the cells left to tetrahedra, as triangles, since Netgen would
        /// stand a pyramid on every quadrilateral. The counts the sweep settled are kept: an edge of a surface of a block,
        /// an edge whose number of elements the user set and, on a part meshed as its own mirror image, every edge is
        /// pinned, and only the edges no block uses are changed to balance the opposite sides. A face whose sides stay
        /// unbalanced keeps the free mesh, and so does every face under the quasi-structured quad algorithm, which meshes
        /// the edges again with counts of its own. A later attempt takes back the faces the earlier one structured first.
        /// </summary>
        private void SetTetrahedralStructuredFaces()
        {
            if (_tetrahedralTransfiniteSurfaceIds.Count > 0)
                Gmsh.Model.Mesh.RemoveConstraints(_tetrahedralTransfiniteSurfaceIds.Select(surfaceId =>
                                                      new Tuple<int, int>(2, surfaceId)).ToArray());
            _tetrahedralTransfiniteSurfaceIds.Clear();
            if (!_isOCC || _tetrahedralStructuredFaces.Count == 0) return;
            if ((int)Gmsh.Option.GetNumber("Mesh.Algorithm") == (int)GmshAlgorithmMesh2DEnum.QuasiStructuredQuad) return;
            //
            Dictionary<int, int[]> surfaceIdEdgeIds;
            Dictionary<int, int[]> surfaceIdVertexIds;
            GetSurfaceItems(out surfaceIdEdgeIds, out surfaceIdVertexIds);
            List<TransfiniteFace> faces = new List<TransfiniteFace>();
            foreach (var face in _tetrahedralStructuredFaces.OrderBy(face => face.FaceId))
            {
                int[] edgeIds;
                if (!surfaceIdEdgeIds.TryGetValue(face.FaceId, out edgeIds)) continue;
                HashSet<int> sideEdgeIds = new HashSet<int>(face.SideEdgeIds.SelectMany(side => side));
                if (!sideEdgeIds.SetEquals(edgeIds.Select(Math.Abs))) continue;
                if (!face.CornerNodeIds.All(surfaceIdVertexIds[face.FaceId].Contains)) continue;
                faces.Add(face);
            }
            if (faces.Count == 0) return;
            IntPtr[] nodeTags;
            foreach (var edgeId in faces.SelectMany(face => face.SideEdgeIds.SelectMany(side => side)).Distinct())
            {
                Gmsh.Model.Mesh.GetNodes(out nodeTags, out _, 1, edgeId, true, false);
                if (nodeTags.Length < 2) return;
            }
            //
            HashSet<int> blockEdgeIds = new HashSet<int>(surfaceIdEdgeIds.Where(entry =>
                                                             !_tetrahedralSurfaceIds.Contains(entry.Key))
                                                         .SelectMany(entry => entry.Value.Select(Math.Abs)));
            HashSet<int> faceIds = new HashSet<int>(faces.Select(face => face.FaceId));
            HashSet<int> freeFaceEdgeIds = new HashSet<int>(_tetrahedralSurfaceIds.Where(surfaceId =>
                                                                !faceIds.Contains(surfaceId) &&
                                                                surfaceIdEdgeIds.ContainsKey(surfaceId))
                                                            .SelectMany(surfaceId =>
                                                                surfaceIdEdgeIds[surfaceId].Select(Math.Abs)));
            Dictionary<int, int> edgeIdCount = faces.SelectMany(face => face.SideEdgeIds.SelectMany(side => side))
                                                    .Distinct()
                                                    .ToDictionary(edgeId => edgeId, SweepWallTopology.GetElementCount);
            HashSet<int> pinnedEdgeIds = new HashSet<int>(edgeIdCount.Keys.Where(edgeId =>
                _mirrorPlanes.Count > 0 || blockEdgeIds.Contains(edgeId) || IsFixedEdgeCount(edgeId)));
            List<TransfiniteSidePair> pairs = new List<TransfiniteSidePair>();
            foreach (var face in faces)
            {
                pairs.Add(new TransfiniteSidePair(face.FaceId, face.SideEdgeIds[0], face.SideEdgeIds[2]));
                pairs.Add(new TransfiniteSidePair(face.FaceId, face.SideEdgeIds[1], face.SideEdgeIds[3]));
            }
            Dictionary<int, int> naturalCounts = new Dictionary<int, int>(edgeIdCount);
            List<TransfiniteSideTriple> unbalancedTriples;
            TransfiniteEdgeCountBalancer.Balance(edgeIdCount, naturalCounts, pinnedEdgeIds, pairs,
                                                 new List<TransfiniteSideTriple>(), out unbalancedTriples, freeFaceEdgeIds,
                                                 GetSizedTrialCounts(edgeIdCount), GetMaxSizeCounts(naturalCounts));
            MeshTrialEdges(edgeIdCount, new HashSet<int>());
            //
            Func<int[], int> getSideCount = side => side.Sum(SweepWallTopology.GetElementCount);
            int numOfFreeFaces = 0;
            foreach (var face in faces)
            {
                if (getSideCount(face.SideEdgeIds[0]) != getSideCount(face.SideEdgeIds[2]) ||
                    getSideCount(face.SideEdgeIds[1]) != getSideCount(face.SideEdgeIds[3]))
                {
                    numOfFreeFaces++;
                    continue;
                }
                Gmsh.Model.Mesh.SetTransfiniteSurface(face.FaceId, "AlternateLeft", face.CornerNodeIds);
                _tetrahedralTransfiniteSurfaceIds.Add(face.FaceId);
            }
            _writeOutput?.Invoke("Sweep: " + _tetrahedralTransfiniteSurfaceIds.Count + " of the " + faces.Count +
                                 " four-sided surface/s that bound only the cells left to tetrahedra are meshed with a " +
                                 "structured grid" + (numOfFreeFaces == 0 ? "." : "; the others are meshed free, since " +
                                 "the numbers of elements the sweep set on their edges leave their opposite sides " +
                                 "unequal."));
        }
        /// <summary>
        /// The quasi-structured quad algorithm meshes every surface it reaches by quadrilaterals, and Netgen would stand
        /// a pyramid on each of them, so the surfaces that bound only tetrahedral cells are meshed by triangles.
        /// </summary>
        private void MeshTetrahedralSurfacesByTriangles()
        {
            foreach (var surfaceId in _tetrahedralSurfaceIds)
                Gmsh.Model.Mesh.SetAlgorithm(2, surfaceId, (int)GmshAlgorithmMesh2DEnum.FrontalDelaunay);
        }
        /// <summary>
        /// Builds the blocks of a sweep item before the mesh sizes are set, and carries the imprints that split
        /// an end of a prismatic block inside its boundary across to its other end, since that changes the
        /// geometry and the sizes and the transfinite constraints have to see the result.
        ///
        /// A target split inside its boundary - by the footprint of a neighbour standing on it - has edges
        /// that belong to no wall of the block. The cap the sweep leaves would not follow them, and the
        /// neighbour's walls start from their nodes, so the mesh would not be conformal there. For a prism the
        /// split is carried across: every edge splitting the target inside is copied and moved onto the
        /// source, every edge splitting the source inside is copied and moved onto the target, and all the
        /// volumes are fragmented with the copies, so that they become real edges, cross where two footprints
        /// overlap and end on vertices where they meet a boundary. A carried edge landing on a face that a
        /// neighbouring prism shares splits that prism's end too, so the rounds repeat until no block has an
        /// edge without its counterpart on the other end. Source and target then carry the same split, piece
        /// for piece, and the sweep lines between a piece and the piece above it are pinned. The fragmentation
        /// renumbers what it touches, so every id held anywhere is matched to its new tag afterwards: the
        /// volumes, the vertices and the unsplit edges by their centre of mass and size, the faces by lying
        /// inside a copy of the face they came from, kept aside for that purpose. The edges the carrying made
        /// exist for the sweep only; their line elements are dropped once the mesh is built. A block that is
        /// not prismatic is left alone; the model side refuses it before it reaches here.
        /// </summary>
        private void PrepareSweepBlocks(SweepMesh sweepMesh)
        {
            Dictionary<int, int[]> surfaceIdEdgeIds;
            Dictionary<int, int[]> surfaceIdVertexIds;
            GetSurfaceItems(out surfaceIdEdgeIds, out surfaceIdVertexIds);
            _sweepBlocks = GetSweepBlocks(sweepMesh, surfaceIdVertexIds.Keys);
            // The translation of every prism, and the faces every block started with
            Dictionary<SweepBlock, int[][]> blockOriginalSurfaceIds = new Dictionary<SweepBlock, int[][]>();
            foreach (var block in _sweepBlocks)
            {
                block.ImprintTranslation = block.IsRevolved ? null : GetPrismTranslation(block, surfaceIdEdgeIds);
                blockOriginalSurfaceIds.Add(block, new int[][] { block.SourceSurfaceIds.ToArray(),
                                                                block.WallSurfaceIds.ToArray(),
                                                                block.TargetSurfaceIds.ToArray() });
            }
            // Every face and every edge stands for itself until a fragmentation changes it
            Tuple<int, int>[] dimTags;
            Dictionary<int, int> surfaceIdOriginalId = new Dictionary<int, int>();
            Dictionary<int, int> edgeIdOriginalId = new Dictionary<int, int>();
            Gmsh.Model.GetEntities(out dimTags, 2);
            foreach (var dimTag in dimTags) surfaceIdOriginalId.Add(dimTag.Item2, dimTag.Item2);
            Gmsh.Model.GetEntities(out dimTags, 1);
            foreach (var dimTag in dimTags) edgeIdOriginalId.Add(dimTag.Item2, dimTag.Item2);
            // A wall running around the whole block as one face is split into walls of four sides first, and again
            // after the imprints are carried, since a carried imprint may split a rim of a wall closed along one seam
            List<Tuple<int, int>> copyDimTags = new List<Tuple<int, int>>();
            bool ringWallsSplit = false;
            int round = 0;
            for (int pass = 0; ; pass++)
            {
                copyDimTags.Clear();
                Dictionary<SweepBlock, HashSet<int>> blockRingWallIds = new Dictionary<SweepBlock, HashSet<int>>();
                foreach (var block in _sweepBlocks)
                {
                    if (block.IsRevolved) continue;
                    HashSet<int> ringWallIds = AddRingWallSplitCurves(block, surfaceIdEdgeIds, copyDimTags);
                    if (ringWallIds.Count == 0) continue;
                    // The layer of the split edges is found through the walls the fragmentation started from
                    blockRingWallIds.Add(block, new HashSet<int>(ringWallIds.Select(
                        id => surfaceIdOriginalId.TryGetValue(id, out int originalId) ? originalId : id)));
                }
                if (copyDimTags.Count > 0)
                {
                    if (pass > _sweepBlocks.Count)
                        throw new CaeException("The sides of the sweep blocks closed along one seam could not be split " +
                                               "into walls of four sides.");
                    ringWallsSplit = true;
                    FragmentVolumesWithCurves(copyDimTags, ref surfaceIdOriginalId, ref edgeIdOriginalId);
                    GetSurfaceItems(out surfaceIdEdgeIds, out surfaceIdVertexIds);
                    foreach (var block in _sweepBlocks)
                        RefreshBlockSurfaces(block, blockOriginalSurfaceIds[block], surfaceIdOriginalId);
                    foreach (var entry in blockRingWallIds)
                        AddRingWallSplitsToLayer(entry.Key, entry.Value, surfaceIdEdgeIds, surfaceIdOriginalId,
                                                 edgeIdOriginalId);
                }
                else if (pass > 0) break;
                //
                int roundOfPass = 0;
                while (true)
                {
                    copyDimTags.Clear();
                    foreach (var block in _sweepBlocks)
                    {
                        CarryUnmatchedImprints(block, surfaceIdEdgeIds,
                                               sweepMesh.SourceMesher == SweepSourceMesherEnum.QuadWild, copyDimTags);
                    }
                    if (copyDimTags.Count == 0) break;
                    if (++roundOfPass > _sweepBlocks.Count + 1)
                        throw new CaeException("The splits of the sweep sources and targets could not be carried across " +
                                               "the volumes.");
                    round++;
                    //
                    FragmentVolumesWithCurves(copyDimTags, ref surfaceIdOriginalId, ref edgeIdOriginalId);
                    GetSurfaceItems(out surfaceIdEdgeIds, out surfaceIdVertexIds);
                    foreach (var block in _sweepBlocks)
                        RefreshBlockSurfaces(block, blockOriginalSurfaceIds[block], surfaceIdOriginalId);
                }
                if (roundOfPass == 0) break;
            }
            // Also for a block that had nothing to carry: its two ends may already be split at matching
            // places, and the lines between them are pinned just the same
            foreach (var block in _sweepBlocks)
            {
                if (!block.IsRevolved) PairImprintEdges(block, surfaceIdEdgeIds);
            }
            if (round > 0 || ringWallsSplit)
                _scaffoldEdgeIds = GetScaffoldEdgeIds(surfaceIdOriginalId, edgeIdOriginalId);
            // A target surface is meshed only to be thrown away, and the counts on its edges are set for the
            // walls, not for it: a structured grid on it would fail as often as not. Taken once the fragmentation
            // has given the faces their final tags - taken before it, the set named faces the renumbering had
            // since given to others, and a target the carrying had renumbered was made a structured grid
            // The target of a block closing a ring is the source the ring started from, and is meshed for real
            MarkRingClosingBlocks(_sweepBlocks);
            foreach (var block in _sweepBlocks)
            {
                if (!block.ClosesRing) _freeMeshedSurfaceIds.UnionWith(block.TargetSurfaceIds);
                // A revolved block meshes its walls itself, so gmsh is not asked for a structured grid on them
                if (block.IsRevolved) _freeMeshedSurfaceIds.UnionWith(block.WallSurfaceIds);
            }
            // A surface of no block bounds only the cells left to tetrahedra, which need no structured grid on it;
            // made one, it would be held to the counts the sweep set on its edges, which its opposite sides need not
            // share, and it would tie the counts of the walls to its own
            _tetrahedralSurfaceIds = GetTetrahedralSurfaceIds(_sweepBlocks);
            // It is structured on its own terms instead, as triangles, where the counts the sweep settles leave its
            // opposite sides balanced (SetTetrahedralStructuredFaces)
            _tetrahedralStructuredFaces = (_gmshData.TransfiniteFaces ?? new TransfiniteFace[0])
                .Where(face => face.NumberOfSides == 4 && _tetrahedralSurfaceIds.Contains(face.FaceId)).ToList();
            // A source QuadWild meshes is triangulated free for it, once the fragmentation has given the faces their
            // final tags. A source that is the target of another block is the cap that block's sweep leaves, and is
            // read back from there; one that is a wall of another block is meshed as the structured grid of that wall
            if (sweepMesh.SourceMesher == SweepSourceMesherEnum.QuadWild)
            {
                foreach (var block in _sweepBlocks) _quadWildSourceIds.UnionWith(block.SourceSurfaceIds);
                foreach (var block in _sweepBlocks)
                {
                    if (!block.ClosesRing) _quadWildSourceIds.ExceptWith(block.TargetSurfaceIds);
                }
                foreach (var block in _sweepBlocks) _quadWildSourceIds.ExceptWith(block.WallSurfaceIds);
                // A submapped, ring, lens or patch source of a block swept between two ends is meshed by gmsh and
                // SubmapMapping, RingMapping, GmshLensMesher or GmshPatchMesher, as a source QuadWild cannot mesh is
                // meshed by gmsh
                if (_gmshData.SubmapFaces != null || _gmshData.RingFaces != null || _gmshData.LensFaces != null ||
                    _gmshData.PatchFaces != null)
                {
                    HashSet<int> sweptSourceIds = new HashSet<int>(_sweepBlocks.Where(block => !block.IsRevolved)
                                                                               .SelectMany(block => block.SourceSurfaceIds));
                    HashSet<int> revolvedSourceIds = new HashSet<int>(_sweepBlocks.Where(block => block.IsRevolved)
                                                                                  .SelectMany(block => block.SourceSurfaceIds));
                    IEnumerable<int> mappedFaceIds = (_gmshData.SubmapFaces ?? new SubmapFace[0]).Select(face => face.FaceId)
                        .Concat((_gmshData.RingFaces ?? new RingFace[0]).Select(face => face.FaceId))
                        .Concat((_gmshData.LensFaces ?? new LensFace[0]).Where(IsLensSweepSourceShape)
                                                                        .Select(face => face.FaceId))
                        .Concat((_gmshData.PatchFaces ?? new PatchFace[0]).Select(face => face.FaceId));
                    foreach (var faceId in mappedFaceIds)
                    {
                        if (sweptSourceIds.Contains(faceId) && !revolvedSourceIds.Contains(faceId))
                            _quadWildSourceIds.Remove(faceId);
                    }
                }
                _freeMeshedSurfaceIds.UnionWith(_quadWildSourceIds);
            }
        }
        /// <summary>
        /// Marks the blocks that close a ring: every target of such a block is the source of a block swept before
        /// it, so the target is meshed before the block is swept and has to be kept, not rebuilt by the sweep.
        /// A ring through revolved blocks is found in the order the blocks are built in, which leaves its blocks
        /// waiting on each other; it is closed by a swept block of it, since a revolved block always builds its
        /// target, and the block it feeds then starts the ring.
        /// </summary>
        private static void MarkRingClosingBlocks(List<SweepBlock> blocks)
        {
            HashSet<int> earlierSourceIds = new HashSet<int>();
            foreach (var block in blocks)
            {
                block.ClosesRing = !block.IsRevolved && block.TargetSurfaceIds.Count > 0 &&
                                   block.TargetSurfaceIds.IsSubsetOf(earlierSourceIds);
                earlierSourceIds.UnionWith(block.SourceSurfaceIds);
            }
            if (!blocks.Any(block => block.IsRevolved)) return;
            //
            List<SweepBlock> pending = new List<SweepBlock>(blocks);
            while (pending.Count > 0)
            {
                SweepBlock next = pending.FirstOrDefault(block => !pending.Any(other => other != block &&
                                                                                         IsBuiltBefore(other, block)));
                if (next != null)
                {
                    pending.Remove(next);
                    continue;
                }
                SweepBlock closing = pending.FirstOrDefault(block => !block.IsRevolved && !block.ClosesRing &&
                    pending.Any(other => other != block && block.TargetSurfaceIds.Overlaps(other.SourceSurfaceIds)));
                if (closing == null) return;
                closing.ClosesRing = true;
            }
        }
        private double[] GetPrismTranslation(SweepBlock block, Dictionary<int, int[]> surfaceIdEdgeIds)
        {
            int[] edgeIds;
            HashSet<int> sourceEdgeIds = new HashSet<int>();
            foreach (var id in block.SourceSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) sourceEdgeIds.UnionWith(edgeIds);
            }
            double[] translation;
            List<SweepChain> chains;
            List<SweepWall> walls = SweepWallTopology.Classify(block.SourceSurfaceIds, block.WallSurfaceIds,
                                                               block.TargetSurfaceIds, surfaceIdEdgeIds,
                                                               GetBlockDirectionEdgeIds(block, surfaceIdEdgeIds, out chains));
            return IsPrismaticBlock(block, walls, sourceEdgeIds, out translation) ? translation : null;
        }
        /// <summary>
        /// The edges of a block that follow the sweep direction, as the chains of edges running from its source
        /// along its walls, among the edges the model recorded as following the sweep direction. A block whose
        /// source no chain leaves - an item without recorded edges, say - gets null, and its walls are sorted
        /// by their source and target edges alone.
        ///
        /// A chain leaves the source from its vertices only, so a ring of walls that starts at vertices splitting
        /// the walls of the ring before it - a band of four walls after a band of two - is reached by the chains on
        /// one side only. A wall with a single edge on the chains takes the edges the model recorded on it as
        /// following the sweep direction, those on the source and the target of the block excepted; without them
        /// its other edge along the sweep would be taken for a side of it, and a wall it shares with another block
        /// would be sided wrongly whenever this block is meshed first.
        ///
        /// A chain stops where the next edge turns by the swallowed wall angle or more, so a band of walls that
        /// leans away from the band before it - a 45 degree chamfer above the walls - is not reached at all. A
        /// layer the model recorded whose edges all lie on the walls of the block, off its source and its target,
        /// is the block's own and is taken whole, as the model sorts the walls by every recorded edge; a layer that
        /// runs on into a neighbouring block is left to the chains. A wall still not reached is sorted by its
        /// source and target edges as before.
        /// </summary>
        private HashSet<int> GetBlockDirectionEdgeIds(SweepBlock block, Dictionary<int, int[]> surfaceIdEdgeIds,
                                                      out List<SweepChain> chains)
        {
            int[] edgeIds;
            HashSet<int> sourceEdgeIds = new HashSet<int>();
            HashSet<int> wallEdgeIds = new HashSet<int>();
            foreach (var id in block.SourceSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) sourceEdgeIds.UnionWith(edgeIds);
            }
            foreach (var id in block.WallSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) wallEdgeIds.UnionWith(edgeIds);
            }
            HashSet<int> allowedEdgeIds = null;
            if (_gmshData.EdgeIdsBySweepLayer != null)
            {
                allowedEdgeIds = new HashSet<int>();
                foreach (var ring in _gmshData.EdgeIdsBySweepLayer) allowedEdgeIds.UnionWith(ring);
            }
            chains = SweepWallTopology.FollowChains(sourceEdgeIds, wallEdgeIds, allowedEdgeIds);
            if (chains.Count == 0) return null;
            //
            HashSet<int> directionEdgeIds = new HashSet<int>();
            foreach (var chain in chains) directionEdgeIds.UnionWith(chain.EdgeIds);
            if (allowedEdgeIds == null) return directionEdgeIds;
            //
            HashSet<int> capEdgeIds = new HashSet<int>(sourceEdgeIds);
            foreach (var id in block.TargetSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) capEdgeIds.UnionWith(edgeIds);
            }
            foreach (var layer in _gmshData.EdgeIdsBySweepLayer)
            {
                if (layer.Count > 0 && layer.All(edgeId => wallEdgeIds.Contains(edgeId) && !capEdgeIds.Contains(edgeId)))
                    directionEdgeIds.UnionWith(layer);
            }
            foreach (var id in block.WallSurfaceIds)
            {
                if (!surfaceIdEdgeIds.TryGetValue(id, out edgeIds) ||
                    edgeIds.Distinct().Count(directionEdgeIds.Contains) != 1) continue;
                //
                int[] recordedEdgeIds = edgeIds.Where(edgeId => allowedEdgeIds.Contains(edgeId) &&
                                                                !capEdgeIds.Contains(edgeId)).Distinct().ToArray();
                if (recordedEdgeIds.Length >= 2) directionEdgeIds.UnionWith(recordedEdgeIds);
            }
            return directionEdgeIds;
        }
        /// <summary>
        /// The edges splitting the source and the target of a block inside their boundaries: the edges of the
        /// end faces that belong to no wall of the block.
        /// </summary>
        private static void GetInteriorEdgeIds(SweepBlock block, Dictionary<int, int[]> surfaceIdEdgeIds,
                                               out HashSet<int> sourceEdgeIds, out HashSet<int> targetEdgeIds)
        {
            int[] edgeIds;
            HashSet<int> wallEdgeIds = new HashSet<int>();
            sourceEdgeIds = new HashSet<int>();
            targetEdgeIds = new HashSet<int>();
            foreach (var id in block.WallSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) wallEdgeIds.UnionWith(edgeIds);
            }
            foreach (var id in block.SourceSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) sourceEdgeIds.UnionWith(edgeIds);
            }
            foreach (var id in block.TargetSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) targetEdgeIds.UnionWith(edgeIds);
            }
            sourceEdgeIds.ExceptWith(wallEdgeIds);
            targetEdgeIds.ExceptWith(wallEdgeIds);
        }
        private static Dictionary<int, double[]> GetEdgeSignatures(IEnumerable<int> edgeIds)
        {
            double x;
            double y;
            double z;
            double length;
            Dictionary<int, double[]> signatures = new Dictionary<int, double[]>();
            foreach (var edgeId in edgeIds)
            {
                Gmsh.Model.OCC.GetCenterOfMass(1, edgeId, out x, out y, out z);
                Gmsh.Model.OCC.GetMass(1, edgeId, out length);
                signatures.Add(edgeId, new double[] { x, y, z, length });
            }
            return signatures;
        }
        /// <summary>
        /// The edge among the candidates that the given edge lands on when moved by the translation, or -1.
        /// </summary>
        private static int FindTranslatedEdge(double[] signature, double[] translation,
                                              Dictionary<int, double[]> candidateSignatures, double tolerance)
        {
            double[] carried = new double[] { signature[0] + translation[0], signature[1] + translation[1],
                                              signature[2] + translation[2] };
            foreach (var entry in candidateSignatures)
            {
                if (GetDistance(carried, entry.Value) > tolerance) continue;
                if (Math.Abs(signature[3] - entry.Value[3]) > 1E-6 * Math.Max(signature[3], 1E-30)) continue;
                return entry.Key;
            }
            return -1;
        }
        /// <summary>
        /// Copies every edge splitting an end of a prismatic block inside that has no counterpart on the other
        /// end, and moves the copy onto that other end. With QuadWild sources, a vertex splitting the target side
        /// of a wall with no vertex opposite it on the source side - a side that is one edge on the source and two
        /// on the target - is carried to the source as a point on the edge opposite it, which the fragmentation
        /// splits there. A wall is meshed as a grid joining the k-th node of one side to the k-th of the other, and
        /// a gmsh source has the node opposite the split moved there by MatchOppositeSideSpacing; the nodes QuadWild
        /// places on a source do not move, so every grid line of the wall would lean towards the split and the
        /// layers of the block follow it. A gmsh source is left unsplit, its own spacing having measured better.
        /// </summary>
        private void CarryUnmatchedImprints(SweepBlock block, Dictionary<int, int[]> surfaceIdEdgeIds,
                                            bool carryTargetSideVertices, List<Tuple<int, int>> copyDimTags)
        {
            if (block.ImprintTranslation == null) return;
            //
            HashSet<int> sourceEdgeIds;
            HashSet<int> targetEdgeIds;
            GetInteriorEdgeIds(block, surfaceIdEdgeIds, out sourceEdgeIds, out targetEdgeIds);
            //
            double[] translation = block.ImprintTranslation;
            double[] back = new double[] { -translation[0], -translation[1], -translation[2] };
            double tolerance = 1E-6 * GetModelDiagonal();
            int numOfCarriedPoints = carryTargetSideVertices
                                     ? CarryUnmatchedSideVertices(block, surfaceIdEdgeIds, translation, tolerance,
                                                                  copyDimTags)
                                     : 0;
            if (sourceEdgeIds.Count == 0 && targetEdgeIds.Count == 0)
            {
                if (numOfCarriedPoints > 0)
                    _writeOutput?.Invoke(NameGmshEntities("Sweep: " + block.GetDescription() + " - " +
                                                          numOfCarriedPoints + " vertex/vertices splitting the target " +
                                                          "side surfaces carried to the source."));
                return;
            }
            Dictionary<int, double[]> sourceSignatures = GetEdgeSignatures(sourceEdgeIds);
            Dictionary<int, double[]> targetSignatures = GetEdgeSignatures(targetEdgeIds);
            List<Tuple<int, int>> toSourceDimTags = new List<Tuple<int, int>>();
            List<Tuple<int, int>> toTargetDimTags = new List<Tuple<int, int>>();
            foreach (var entry in targetSignatures)
            {
                if (FindTranslatedEdge(entry.Value, translation, sourceSignatures, tolerance) < 0)
                    toSourceDimTags.Add(new Tuple<int, int>(1, entry.Key));
            }
            foreach (var entry in sourceSignatures)
            {
                if (FindTranslatedEdge(entry.Value, back, targetSignatures, tolerance) < 0)
                    toTargetDimTags.Add(new Tuple<int, int>(1, entry.Key));
            }
            if (toSourceDimTags.Count == 0 && toTargetDimTags.Count == 0)
            {
                if (numOfCarriedPoints > 0)
                    _writeOutput?.Invoke(NameGmshEntities("Sweep: " + block.GetDescription() + " - " +
                                                          numOfCarriedPoints + " vertex/vertices splitting the target " +
                                                          "side surfaces carried to the source."));
                return;
            }
            //
            Tuple<int, int>[] outDimTags;
            if (toSourceDimTags.Count > 0)
            {
                Gmsh.Model.OCC.Copy(toSourceDimTags.ToArray(), out outDimTags);
                Gmsh.Model.OCC.Translate(outDimTags, translation[0], translation[1], translation[2]);
                copyDimTags.AddRange(outDimTags);
            }
            if (toTargetDimTags.Count > 0)
            {
                Gmsh.Model.OCC.Copy(toTargetDimTags.ToArray(), out outDimTags);
                Gmsh.Model.OCC.Translate(outDimTags, back[0], back[1], back[2]);
                copyDimTags.AddRange(outDimTags);
            }
            _writeOutput?.Invoke(NameGmshEntities("Sweep: " + block.GetDescription() + " - " +
                                                  DescribeCarriedEdges(toSourceDimTags) + " splitting the target carried " +
                                                  "to the source, " + DescribeCarriedEdges(toTargetDimTags) + " splitting " +
                                                  "the source carried to the target" +
                                                  (numOfCarriedPoints > 0
                                                   ? ", " + numOfCarriedPoints + " vertex/vertices splitting the " +
                                                     "target side surfaces carried to the source" : "") + "."));
        }
        /// <summary>
        /// Adds a point on the source of the block for every vertex inside a side of a wall on the target that has no
        /// vertex opposite it on the source, where it lands on an edge of the source, and returns how many it added.
        /// The translation leads from the target to the source.
        /// </summary>
        private int CarryUnmatchedSideVertices(SweepBlock block, Dictionary<int, int[]> surfaceIdEdgeIds,
                                               double[] translation, double tolerance, List<Tuple<int, int>> copyDimTags)
        {
            int[] edgeIds;
            HashSet<int> wallEdgeIds = new HashSet<int>();
            HashSet<int> sourceSideEdgeIds = new HashSet<int>();
            HashSet<int> targetSideEdgeIds = new HashSet<int>();
            foreach (var id in block.WallSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) wallEdgeIds.UnionWith(edgeIds);
            }
            foreach (var id in block.SourceSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) sourceSideEdgeIds.UnionWith(edgeIds);
            }
            foreach (var id in block.TargetSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) targetSideEdgeIds.UnionWith(edgeIds);
            }
            sourceSideEdgeIds.IntersectWith(wallEdgeIds);
            targetSideEdgeIds.IntersectWith(wallEdgeIds);
            if (sourceSideEdgeIds.Count == 0 || targetSideEdgeIds.Count == 0) return 0;
            //
            Dictionary<int, double[]> sourceVertexCoors = GetEdgeVertexCoors(sourceSideEdgeIds);
            Dictionary<int, double[]> targetVertexCoors = GetEdgeVertexCoors(targetSideEdgeIds);
            return AddUnmatchedVertexPoints(targetVertexCoors, translation, sourceVertexCoors, sourceSideEdgeIds,
                                            tolerance, copyDimTags);
        }
        private static Dictionary<int, double[]> GetEdgeVertexCoors(IEnumerable<int> edgeIds)
        {
            int[] vertexIds;
            double[] coor;
            Dictionary<int, double[]> vertexCoors = new Dictionary<int, double[]>();
            foreach (var edgeId in edgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                foreach (var vertexId in vertexIds)
                {
                    if (vertexCoors.ContainsKey(vertexId)) continue;
                    Gmsh.Model.GetValue(0, vertexId, new double[0], out coor);
                    vertexCoors.Add(vertexId, coor);
                }
            }
            return vertexCoors;
        }
        /// <summary>
        /// Adds a point where every vertex lands when moved by the translation, unless a vertex of the other end is
        /// there already or the point lands inside none of the edges of the other end, and returns how many it added.
        /// </summary>
        private static int AddUnmatchedVertexPoints(Dictionary<int, double[]> vertexCoors, double[] translation,
                                                    Dictionary<int, double[]> otherVertexCoors,
                                                    HashSet<int> otherEdgeIds, double tolerance,
                                                    List<Tuple<int, int>> copyDimTags)
        {
            int count = 0;
            double[] closestCoor;
            foreach (var entry in vertexCoors)
            {
                double[] carried = new double[] { entry.Value[0] + translation[0], entry.Value[1] + translation[1],
                                                  entry.Value[2] + translation[2] };
                if (otherVertexCoors.Values.Any(coor => GetDistance(coor, carried) <= tolerance)) continue;
                bool onEdge = false;
                foreach (var edgeId in otherEdgeIds)
                {
                    closestCoor = GetClosestPointOnEdge(edgeId, carried);
                    if (closestCoor == null || GetDistance(carried, closestCoor) > tolerance) continue;
                    onEdge = true;
                    break;
                }
                if (!onEdge) continue;
                //
                int pointId = Gmsh.Model.OCC.AddPoint(carried[0], carried[1], carried[2]);
                copyDimTags.Add(new Tuple<int, int>(0, pointId));
                count++;
            }
            return count;
        }
        /// <summary>
        /// Adds straight curves across every wall of the block that runs around the whole block as one face - a ring
        /// between a loop on the source and a loop on the target, as the end of a tube swept through its wall is -
        /// which the fragmentation makes edges of the face. A face without corners takes no structured grid, and the
        /// pieces are walls of four sides, the side on the source and the side on the target being chains of as many
        /// edges as the loops have between two curves. A curve joins a vertex of the source loop to the nearest vertex
        /// of the target loop when each is the nearest of the other, when it stands across both loops - at the angle
        /// given or more to every loop edge at either end - and when it lies on the face; curves that would cross are
        /// left out. A ring needs two of them, or one when both loops are a single closed edge, which leaves the wall
        /// of a bore with its seam; one with fewer is refused. Returns the walls it splits.
        /// </summary>
        private HashSet<int> AddRingWallSplitCurves(SweepBlock block, Dictionary<int, int[]> surfaceIdEdgeIds,
                                                    List<Tuple<int, int>> curveDimTags)
        {
            HashSet<int> ringWallIds = new HashSet<int>();
            int[] edgeIds;
            HashSet<int> sourceEdgeIds = new HashSet<int>();
            HashSet<int> targetEdgeIds = new HashSet<int>();
            foreach (var id in block.SourceSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) sourceEdgeIds.UnionWith(edgeIds);
            }
            foreach (var id in block.TargetSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) targetEdgeIds.UnionWith(edgeIds);
            }
            foreach (var wallId in block.WallSurfaceIds)
            {
                if (!surfaceIdEdgeIds.TryGetValue(wallId, out edgeIds)) continue;
                edgeIds = edgeIds.Distinct().ToArray();
                int[] wallSourceEdgeIds = edgeIds.Where(sourceEdgeIds.Contains).ToArray();
                int[] wallTargetEdgeIds = edgeIds.Where(targetEdgeIds.Contains).ToArray();
                if (wallSourceEdgeIds.Length == 0 || wallTargetEdgeIds.Length == 0) continue;
                int[] seamEdgeIds = edgeIds.Where(id => !sourceEdgeIds.Contains(id) && !targetEdgeIds.Contains(id))
                                           .ToArray();
                if (seamEdgeIds.Length == 1)
                {
                    if (AddSeamWallSplitCurves(wallId, seamEdgeIds[0], wallSourceEdgeIds, wallTargetEdgeIds,
                                               curveDimTags)) ringWallIds.Add(wallId);
                    continue;
                }
                if (seamEdgeIds.Length != 0) continue;
                int[] sourceVertexIds = GetLoopVertexIds(wallSourceEdgeIds);
                int[] targetVertexIds = GetLoopVertexIds(wallTargetEdgeIds);
                if (sourceVertexIds == null || targetVertexIds == null) continue;
                //
                List<int[]> connectors = GetRingWallConnectors(wallId, wallSourceEdgeIds, wallTargetEdgeIds,
                                                               sourceVertexIds, targetVertexIds);
                int numOfNeeded = wallSourceEdgeIds.Length == 1 && wallTargetEdgeIds.Length == 1 ? 1 : 2;
                if (connectors.Count < numOfNeeded)
                    throw new CaeException("Sweep: the side Surface " + wallId + " runs around the block, and " +
                                           (connectors.Count == 0 ? "no" : "only one") + " straight edge from a " +
                                           "vertex of its source loop to the nearest vertex of its target loop stands " +
                                           "across both loops at " + _ringConnectorMinAngleDeg + " degrees or more " +
                                           "and lies on it; it is split into walls of four sides by " + numOfNeeded +
                                           " such edges or more.");
                foreach (var connector in connectors)
                {
                    int curveId = Gmsh.Model.OCC.AddLine(sourceVertexIds[connector[0]], targetVertexIds[connector[1]]);
                    curveDimTags.Add(new Tuple<int, int>(1, curveId));
                }
                _writeOutput?.Invoke(NameGmshEntities("Sweep: the side Surface " + wallId + " runs around the block " +
                                                      "and is split into " + connectors.Count + " walls of four " +
                                                      "sides."));
                ringWallIds.Add(wallId);
            }
            return ringWallIds;
        }
        /// <summary>
        /// Adds straight curves across a wall closed around itself along one seam - the wall of a bore - whose rims are
        /// not single closed edges, as an exporter leaves a rim split into arcs: from every vertex of a rim but the
        /// seam's to the nearest point of the other rim, where the fragmentation puts a vertex unless one is there. A
        /// periodic face closed along one seam takes a structured grid only with single edges for rims, and the pieces
        /// are walls of four sides. A curve that does not stand across its rim at the angle given or more, or leaves
        /// the face, is refused. Returns whether it split the wall.
        /// </summary>
        private bool AddSeamWallSplitCurves(int wallId, int seamEdgeId, int[] sourceRimEdgeIds, int[] targetRimEdgeIds,
                                            List<Tuple<int, int>> curveDimTags)
        {
            if (sourceRimEdgeIds.Length == 1 && targetRimEdgeIds.Length == 1) return false;
            //
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(1, seamEdgeId, out _, out vertexIds);
            HashSet<int> seamVertexIds = new HashSet<int>(vertexIds);
            double tolerance = 1E-4 * GetModelDiagonal();
            List<double[][]> connectors = new List<double[][]>();
            int numOfCurves = 0;
            foreach (var rims in new int[][][] { new int[][] { sourceRimEdgeIds, targetRimEdgeIds },
                                                 new int[][] { targetRimEdgeIds, sourceRimEdgeIds } })
            {
                HashSet<int> rimVertexIds = new HashSet<int>();
                foreach (var edgeId in rims[0])
                {
                    Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                    rimVertexIds.UnionWith(vertexIds);
                }
                HashSet<int> otherRimVertexIds = new HashSet<int>();
                foreach (var edgeId in rims[1])
                {
                    Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                    otherRimVertexIds.UnionWith(vertexIds);
                }
                foreach (var vertexId in rimVertexIds.OrderBy(id => id))
                {
                    if (seamVertexIds.Contains(vertexId)) continue;
                    double[] start = GetVertexCoor(vertexId);
                    // The nearest point of the other rim, a vertex of it when one is there
                    double[] end = null;
                    double distance = double.PositiveInfinity;
                    foreach (var edgeId in rims[1])
                    {
                        double[] closest = GetClosestPointOnEdge(edgeId, start);
                        if (closest == null || GetDistance(start, closest) >= distance) continue;
                        distance = GetDistance(start, closest);
                        end = closest;
                    }
                    if (end == null) continue;
                    int endVertexId = otherRimVertexIds.FirstOrDefault(id => GetDistance(GetVertexCoor(id), end) <=
                                                                            tolerance);
                    if (endVertexId != 0) end = GetVertexCoor(endVertexId);
                    // A curve from the other rim to this vertex is there already
                    if (connectors.Any(connector => GetDistance(connector[0], end) <= tolerance &&
                                                    GetDistance(connector[1], start) <= tolerance)) continue;
                    double[] across = new double[3];
                    for (int c = 0; c < 3; c++) across[c] = end[c] - start[c];
                    bool onSurface = true;
                    foreach (var fraction in new double[] { 0.25, 0.5, 0.75 })
                    {
                        double[] point = new double[3];
                        for (int c = 0; c < 3; c++) point[c] = start[c] + fraction * across[c];
                        onSurface &= IsPointInsideSurface(wallId, point);
                    }
                    if (!StandsAcrossLoop(across, vertexId, rims[0]) || !onSurface)
                        throw new CaeException("Sweep: the side Surface " + wallId + " is closed along one seam, its " +
                                               "rims are split into several edges, and the straight edge splitting " +
                                               "it from a vertex of one rim to the other would not stand across it " +
                                               "at " + _ringConnectorMinAngleDeg + " degrees or more, or would " +
                                               "leave it.");
                    int endId = endVertexId != 0 ? endVertexId : Gmsh.Model.OCC.AddPoint(end[0], end[1], end[2]);
                    curveDimTags.Add(new Tuple<int, int>(1, Gmsh.Model.OCC.AddLine(vertexId, endId)));
                    connectors.Add(new double[][] { start, end });
                    numOfCurves++;
                }
            }
            if (numOfCurves == 0) return false;
            _writeOutput?.Invoke(NameGmshEntities("Sweep: the side Surface " + wallId + " is closed along one seam " +
                                                  "with its rims split into several edges, and is split into " +
                                                  (numOfCurves + 1) + " walls of four sides."));
            return true;
        }
        /// <summary>
        /// The straight edges splitting a ring wall, as pairs of an index of its source loop and an index of its target
        /// loop, in the order of the source loop; see AddRingWallSplitCurves.
        /// </summary>
        private static List<int[]> GetRingWallConnectors(int wallId, int[] sourceEdgeIds, int[] targetEdgeIds,
                                                         int[] sourceVertexIds, int[] targetVertexIds)
        {
            int n = sourceVertexIds.Length;
            int m = targetVertexIds.Length;
            double[][] sourceCoors = sourceVertexIds.Select(GetVertexCoor).ToArray();
            double[][] targetCoors = targetVertexIds.Select(GetVertexCoor).ToArray();
            int[] nearestTarget = Enumerable.Range(0, n).Select(i => Enumerable.Range(0, m)
                .OrderBy(j => GetDistance(sourceCoors[i], targetCoors[j])).First()).ToArray();
            int[] nearestSource = Enumerable.Range(0, m).Select(j => Enumerable.Range(0, n)
                .OrderBy(i => GetDistance(sourceCoors[i], targetCoors[j])).First()).ToArray();
            List<int[]> candidates = new List<int[]>();
            for (int i = 0; i < n; i++)
            {
                int j = nearestTarget[i];
                if (nearestSource[j] != i) continue;
                double[] across = new double[3];
                for (int c = 0; c < 3; c++) across[c] = targetCoors[j][c] - sourceCoors[i][c];
                if (!StandsAcrossLoop(across, sourceVertexIds[i], sourceEdgeIds) ||
                    !StandsAcrossLoop(across, targetVertexIds[j], targetEdgeIds)) continue;
                bool onSurface = true;
                foreach (var fraction in new double[] { 0.25, 0.5, 0.75 })
                {
                    double[] point = new double[3];
                    for (int c = 0; c < 3; c++) point[c] = sourceCoors[i][c] + fraction * across[c];
                    onSurface &= IsPointInsideSurface(wallId, point);
                }
                if (onSurface) candidates.Add(new int[] { i, j });
            }
            if (candidates.Count <= 2) return candidates;
            // Following the source loop, the target vertices of the edges kept follow the target loop one way round
            List<int[]> best = new List<int[]>();
            foreach (var direction in new int[] { 1, -1 })
            {
                for (int start = 0; start < candidates.Count; start++)
                {
                    List<int[]> kept = new List<int[]>() { candidates[start] };
                    int advanced = 0;
                    for (int k = 1; k < candidates.Count; k++)
                    {
                        int[] candidate = candidates[(start + k) % candidates.Count];
                        int step = ((direction * (candidate[1] - kept[kept.Count - 1][1])) % m + m) % m;
                        if (step == 0 || advanced + step >= m) continue;
                        kept.Add(candidate);
                        advanced += step;
                    }
                    if (kept.Count > best.Count) best = kept;
                }
            }
            return best.OrderBy(connector => connector[0]).ToList();
        }
        /// <summary>
        /// Whether a straight edge leaving a vertex of a loop stands across it, at the angle given or more to every edge
        /// of the loop at the vertex.
        /// </summary>
        private static bool StandsAcrossLoop(double[] direction, int vertexId, int[] loopEdgeIds)
        {
            int[] vertexIds;
            double minimumCosine = Math.Cos(_ringConnectorMinAngleDeg * Math.PI / 180);
            double length = Math.Sqrt(direction[0] * direction[0] + direction[1] * direction[1] +
                                      direction[2] * direction[2]);
            if (length == 0) return false;
            foreach (var edgeId in loopEdgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                if (!vertexIds.Contains(vertexId)) continue;
                double[] tangent = SweepWallTopology.GetEdgeTangent(edgeId, vertexId);
                double tangentLength = Math.Sqrt(tangent[0] * tangent[0] + tangent[1] * tangent[1] +
                                                 tangent[2] * tangent[2]);
                if (tangentLength == 0) continue;
                double cosine = Math.Abs(direction[0] * tangent[0] + direction[1] * tangent[1] +
                                         direction[2] * tangent[2]) / (length * tangentLength);
                if (cosine > minimumCosine) return false;
            }
            return true;
        }
        /// <summary>
        /// Adds the edges that split the ring walls of a block to the layer of the block's sweep lines, so that they
        /// take the layer count of the other walls; a block with no recorded layer gets one of its own.
        /// </summary>
        private void AddRingWallSplitsToLayer(SweepBlock block, HashSet<int> ringWallIds,
                                              Dictionary<int, int[]> surfaceIdEdgeIds,
                                              Dictionary<int, int> surfaceIdOriginalId,
                                              Dictionary<int, int> edgeIdOriginalId)
        {
            int[] surfaceIds;
            int[] edgeIds;
            Tuple<int, int>[] edgeDimTags;
            HashSet<int> splitEdgeIds = new HashSet<int>();
            Gmsh.Model.GetEntities(out edgeDimTags, 1);
            foreach (var dimTag in edgeDimTags)
            {
                if (edgeIdOriginalId.ContainsKey(dimTag.Item2)) continue;
                Gmsh.Model.GetAdjacencies(1, dimTag.Item2, out surfaceIds, out _);
                if (surfaceIds.Length > 0 && surfaceIds.All(id => ringWallIds.Contains(surfaceIdOriginalId[id])))
                    splitEdgeIds.Add(dimTag.Item2);
            }
            if (splitEdgeIds.Count == 0) return;
            //
            HashSet<int> wallEdgeIds = new HashSet<int>();
            foreach (var id in block.WallSurfaceIds)
            {
                if (surfaceIdEdgeIds.TryGetValue(id, out edgeIds)) wallEdgeIds.UnionWith(edgeIds);
            }
            wallEdgeIds.ExceptWith(splitEdgeIds);
            HashSet<int> layer = _gmshData.EdgeIdsBySweepLayer?.FirstOrDefault(ring => ring.Overlaps(wallEdgeIds));
            if (layer != null) layer.UnionWith(splitEdgeIds);
            else if (_gmshData.EdgeIdsBySweepLayer != null)
                _gmshData.EdgeIdsBySweepLayer = _gmshData.EdgeIdsBySweepLayer.Concat(new HashSet<int>[] { splitEdgeIds })
                                                                             .ToArray();
        }
        /// <summary>
        /// The vertices of a closed loop of edges in the order the loop runs, or null when the edges do not form one
        /// loop.
        /// </summary>
        private static int[] GetLoopVertexIds(int[] edgeIds)
        {
            return GetLoopVertexIds(edgeIds, out _);
        }
        /// <summary>
        /// The vertices of a closed loop of edges in the order the loop runs, with the edges in that order, edge k
        /// starting at vertex k, or null when the edges do not form one loop.
        /// </summary>
        private static int[] GetLoopVertexIds(int[] edgeIds, out int[] loopEdgeIds)
        {
            loopEdgeIds = null;
            int[] vertexIds;
            Dictionary<int, List<int>> vertexIdEdgeIds = new Dictionary<int, List<int>>();
            Dictionary<int, int[]> edgeIdVertexIds = new Dictionary<int, int[]>();
            foreach (var edgeId in edgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                edgeIdVertexIds[edgeId] = vertexIds;
                foreach (var vertexId in vertexIds)
                {
                    if (!vertexIdEdgeIds.ContainsKey(vertexId)) vertexIdEdgeIds[vertexId] = new List<int>();
                    vertexIdEdgeIds[vertexId].Add(edgeId);
                }
            }
            if (edgeIds.Length > 1 && vertexIdEdgeIds.Values.Any(list => list.Count != 2)) return null;
            List<int> loop = new List<int>();
            List<int> loopEdges = new List<int>();
            HashSet<int> usedEdgeIds = new HashSet<int>();
            int currentEdgeId = edgeIds[0];
            int currentVertexId = edgeIdVertexIds[currentEdgeId][0];
            while (usedEdgeIds.Add(currentEdgeId))
            {
                loop.Add(currentVertexId);
                loopEdges.Add(currentEdgeId);
                int[] ends = edgeIdVertexIds[currentEdgeId];
                currentVertexId = ends.Length == 2 && ends[0] == currentVertexId ? ends[1] : ends[0];
                int nextEdgeId = vertexIdEdgeIds[currentVertexId].FirstOrDefault(id => !usedEdgeIds.Contains(id));
                if (nextEdgeId == 0) break;
                currentEdgeId = nextEdgeId;
            }
            if (usedEdgeIds.Count != edgeIds.Length || loop.Count != vertexIdEdgeIds.Count) return null;
            loopEdgeIds = loopEdges.ToArray();
            return loop.ToArray();
        }
        private static string DescribeCarriedEdges(List<Tuple<int, int>> edgeDimTags)
        {
            if (edgeDimTags.Count == 0) return "0 edge/s";
            return edgeDimTags.Count + " edge/s (" + string.Join(", ", edgeDimTags.Select(dimTag => "edge " + dimTag.Item2)) +
                   ")";
        }
        /// <summary>
        /// Fragments every volume with the carried curves and points, so that they become real edges of the faces they
        /// lie on and real vertices of the edges they lie on. Every volume goes in, so that a face shared by two blocks
        /// stays one face. The operation renumbers the entities it touches, and OpenCASCADE reports the new tags only
        /// for the inputs, which the volumes are: the faces are matched by lying inside a copy of the face they came
        /// from, kept aside during the operation, and the vertices and the unsplit edges by their centre of mass and
        /// size. The two maps are rewritten to lead from the new tags to the original ones; an edge the fragmentation
        /// made has no entry.
        /// </summary>
        private void FragmentVolumesWithCurves(List<Tuple<int, int>> curveDimTags, ref Dictionary<int, int> surfaceIdOriginalId,
                                               ref Dictionary<int, int> edgeIdOriginalId)
        {
            double diagonal = GetModelDiagonal();
            Dictionary<int, double[]> oldPointSignatures = GetEntitySignatures(0);
            Dictionary<int, double[]> oldEdgeSignatures = GetEntitySignatures(1);
            // The layer edges as polylines, so that one the operation splits can be told by its pieces
            Dictionary<int, double[][]> layerEdgeIdSamples = GetLayerEdgeSamples();
            // The edges of the round holes as polylines too, since a carried curve ending on a hole splits its circle
            Dictionary<int, double[][]> roundHoleEdgeIdSamples = GetRoundHoleEdgeSamples();
            // And the edges of the ring faces, since the splits of the other end of a block split the loops of its source
            Dictionary<int, double[][]> ringEdgeIdSamples = GetRingEdgeSamples();
            // A copy of every face, kept out of the operation, tells afterwards which face a piece came from
            int[] entityCounts = GetEntityCounts();
            Tuple<int, int>[] surfaceDimTags;
            Tuple<int, int>[] surfaceCopyDimTags;
            Gmsh.Model.GetEntities(out surfaceDimTags, 2);
            Gmsh.Model.OCC.Copy(surfaceDimTags, out surfaceCopyDimTags);
            //
            Tuple<int, int>[] volumeDimTags;
            Tuple<int, int>[] outDimTags;
            Tuple<int, int>[][] outDimTagsMap;
            Gmsh.Model.GetEntities(out volumeDimTags, 3);
            Gmsh.Model.OCC.Fragment(volumeDimTags, curveDimTags.ToArray(), out outDimTags, out outDimTagsMap, true, true);
            Gmsh.Model.OCC.Synchronize();
            GmshSubmapMesher.ForgetEdgeDistances();
            RemoveFreeCurves();
            //
            double[] closestCoord;
            double[] parametricCoord;
            double tolerance = 1E-6 * diagonal;
            int topologyId;
            HashSet<int> surfaceCopyIds = new HashSet<int>(surfaceCopyDimTags.Select(dimTag => dimTag.Item2));
            Dictionary<int, int> newSurfaceIdOriginalId = new Dictionary<int, int>();
            Dictionary<int, int> gmshSurfaceIdTopologyId = new Dictionary<int, int>();
            Dictionary<int, List<int>> oldSurfaceIdNewIds = new Dictionary<int, List<int>>();
            Gmsh.Model.GetEntities(out outDimTags, 2);
            foreach (var dimTag in outDimTags)
            {
                if (surfaceCopyIds.Contains(dimTag.Item2)) continue;
                //
                // The inside test projects the point onto the surface first, so the distance to it is checked too
                double[] inside = GetPointInsideSurface(dimTag.Item2);
                int oldSurfaceId = -1;
                for (int i = 0; i < surfaceCopyDimTags.Length; i++)
                {
                    Gmsh.Model.GetClosestPoint(2, surfaceCopyDimTags[i].Item2, inside, out closestCoord, out parametricCoord);
                    if (closestCoord.Length < 3 || GetDistance(inside, closestCoord) > tolerance) continue;
                    if (Gmsh.Model.IsInside(2, surfaceCopyDimTags[i].Item2, inside, false) > 0)
                    {
                        oldSurfaceId = surfaceDimTags[i].Item2;
                        break;
                    }
                }
                if (oldSurfaceId < 0)
                    throw new CaeException("A surface made by carrying the splits of the sweep ends across lies in no surface " +
                                           "that was there before.");
                newSurfaceIdOriginalId.Add(dimTag.Item2, surfaceIdOriginalId[oldSurfaceId]);
                if (!oldSurfaceIdNewIds.ContainsKey(oldSurfaceId)) oldSurfaceIdNewIds[oldSurfaceId] = new List<int>();
                oldSurfaceIdNewIds[oldSurfaceId].Add(dimTag.Item2);
                // A piece of a split face is named after the face the user sees
                if (_gmshSurfaceIdTopologyId.TryGetValue(oldSurfaceId, out topologyId))
                    gmshSurfaceIdTopologyId[dimTag.Item2] = topologyId;
            }
            RemoveSurfaceCopies(surfaceCopyDimTags, entityCounts);
            surfaceIdOriginalId = newSurfaceIdOriginalId;
            //
            Dictionary<int, int> pointIdMap = MatchEntitiesByGeometry(0, oldPointSignatures, diagonal);
            Dictionary<int, int> edgeIdMap = MatchEntitiesByGeometry(1, oldEdgeSignatures, diagonal);
            // The volumes are inputs of the operation, so their new tags are the ones it reports. Matched by centre and
            // size instead, a volume whose face a carried edge split comes out of the integration a few millionths
            // smaller and is lost, although the edge lies exactly on the face
            Dictionary<int, int> volumeIdMap = new Dictionary<int, int>();
            for (int i = 0; i < volumeDimTags.Length && i < outDimTagsMap.Length; i++)
            {
                int[] newVolumeIds = outDimTagsMap[i].Where(dimTag => dimTag.Item1 == 3).Select(dimTag => dimTag.Item2)
                                                    .ToArray();
                if (newVolumeIds.Length == 1) volumeIdMap[volumeDimTags[i].Item2] = newVolumeIds[0];
            }
            //
            int originalId;
            Dictionary<int, int> newEdgeIdOriginalId = new Dictionary<int, int>();
            foreach (var entry in edgeIdMap)
            {
                if (edgeIdOriginalId.TryGetValue(entry.Key, out originalId)) newEdgeIdOriginalId[entry.Value] = originalId;
            }
            edgeIdOriginalId = newEdgeIdOriginalId;
            //
            int newVolumeId;
            foreach (var block in _sweepBlocks)
            {
                if (!volumeIdMap.TryGetValue(block.VolumeId, out newVolumeId))
                    throw new CaeException("The volume of " + block.GetDescription() + " was lost while the splits of " +
                                           "the sweep ends were carried across.");
                block.VolumeId = newVolumeId;
            }
            RemapGmshData(edgeIdMap, pointIdMap, GetSplitEdgePieces(layerEdgeIdSamples, edgeIdMap, diagonal));
            // A structured face the carried splits cut into pieces, or whose edges they split, is structured no more
            if (_gmshData.TransfiniteFaces != null)
            {
                Dictionary<int, int> surfaceIdMap = oldSurfaceIdNewIds.Where(entry => entry.Value.Count == 1)
                                                                      .ToDictionary(entry => entry.Key,
                                                                                    entry => entry.Value[0]);
                _gmshData.TransfiniteFaces = RenumberTransfiniteFaces(_gmshData.TransfiniteFaces, pointIdMap, edgeIdMap,
                                                                      surfaceIdMap);
                if (_gmshData.SubmapFaces != null)
                    _gmshData.SubmapFaces = RenumberSubmapFaces(_gmshData.SubmapFaces, pointIdMap, edgeIdMap, surfaceIdMap,
                                                                GetSplitEdgePieces(roundHoleEdgeIdSamples, edgeIdMap,
                                                                                   diagonal));
                if (_gmshData.RingFaces != null)
                    _gmshData.RingFaces = RenumberRingFaces(_gmshData.RingFaces, pointIdMap, edgeIdMap, surfaceIdMap,
                                                            GetSplitEdgePieces(ringEdgeIdSamples, edgeIdMap, diagonal));
                if (_gmshData.TubeFaces != null)
                    _gmshData.TubeFaces = RenumberTubeFaces(_gmshData.TubeFaces, pointIdMap, edgeIdMap, surfaceIdMap);
                if (_gmshData.CapFaces != null)
                    _gmshData.CapFaces = RenumberCapFaces(_gmshData.CapFaces, pointIdMap, edgeIdMap, surfaceIdMap);
                if (_gmshData.LensFaces != null)
                    _gmshData.LensFaces = RenumberLensFaces(_gmshData.LensFaces, pointIdMap, edgeIdMap, surfaceIdMap);
                if (_gmshData.PatchFaces != null)
                    _gmshData.PatchFaces = RenumberPatchFaces(_gmshData.PatchFaces, pointIdMap, edgeIdMap, surfaceIdMap);
            }
            // The messages name the entities by the tags they carry now. An error above still names them by the
            // tags they carried before, so the names follow only here
            if (_gmshSurfaceIdTopologyId.Count > 0) _gmshSurfaceIdTopologyId = gmshSurfaceIdTopologyId;
            _gmshCurveIdTopologyId = RemapEntityNames(_gmshCurveIdTopologyId, edgeIdMap);
            _gmshPointIdTopologyId = RemapEntityNames(_gmshPointIdTopologyId, pointIdMap);
        }
        /// <summary>
        /// Points along every layer edge of the sweep, taken before a fragmentation.
        /// </summary>
        private Dictionary<int, double[][]> GetLayerEdgeSamples()
        {
            Dictionary<int, double[][]> edgeIdSamples = new Dictionary<int, double[][]>();
            if (_gmshData.EdgeIdsBySweepLayer == null) return edgeIdSamples;
            //
            foreach (var ring in _gmshData.EdgeIdsBySweepLayer)
            {
                foreach (var edgeId in ring)
                {
                    if (!edgeIdSamples.ContainsKey(edgeId)) edgeIdSamples.Add(edgeId, GetEdgeSamples(edgeId));
                }
            }
            return edgeIdSamples;
        }
        /// <summary>
        /// Points along every edge of the round holes of the submapped faces, taken before a fragmentation.
        /// </summary>
        private Dictionary<int, double[][]> GetRoundHoleEdgeSamples()
        {
            Dictionary<int, double[][]> edgeIdSamples = new Dictionary<int, double[][]>();
            if (_gmshData.SubmapFaces == null) return edgeIdSamples;
            //
            foreach (var face in _gmshData.SubmapFaces)
            {
                foreach (var loop in face.Loops)
                {
                    if (!loop.IsRound) continue;
                    foreach (var edgeId in loop.EdgeIds)
                    {
                        if (!edgeIdSamples.ContainsKey(edgeId)) edgeIdSamples.Add(edgeId, GetEdgeSamples(edgeId));
                    }
                }
            }
            return edgeIdSamples;
        }
        /// <summary>
        /// Points along every edge of the ring faces, taken before a fragmentation.
        /// </summary>
        private Dictionary<int, double[][]> GetRingEdgeSamples()
        {
            Dictionary<int, double[][]> edgeIdSamples = new Dictionary<int, double[][]>();
            if (_gmshData.RingFaces == null) return edgeIdSamples;
            //
            foreach (var face in _gmshData.RingFaces)
            {
                foreach (var edgeId in face.AllEdgeIds)
                {
                    if (!edgeIdSamples.ContainsKey(edgeId)) edgeIdSamples.Add(edgeId, GetEdgeSamples(edgeId));
                }
            }
            return edgeIdSamples;
        }
        private static double[][] GetEdgeSamples(int edgeId)
        {
            double[] min;
            double[] max;
            double[] point;
            Gmsh.Model.GetParametrizationBounds(1, edgeId, out min, out max);
            double[][] samples = new double[_numLayerEdgeSamples + 1][];
            for (int i = 0; i <= _numLayerEdgeSamples; i++)
            {
                Gmsh.Model.GetValue(1, edgeId, new double[] { min[0] + (max[0] - min[0]) * i / _numLayerEdgeSamples },
                                    out point);
                samples[i] = point;
            }
            return samples;
        }
        /// <summary>
        /// The pieces of every sampled edge a fragmentation split: the new edges whose two ends and middle lie on
        /// the edge as it was. A curve carried onto the end of one block can end on a layer edge of another -
        /// the end of a block swept along a plate lies in the face that a block swept through the plate has
        /// its layer edges on - and the edge then goes on as two layer edges meeting at the end of the curve.
        /// </summary>
        private static Dictionary<int, List<int>> GetSplitEdgePieces(Dictionary<int, double[][]> edgeIdSamples,
                                                                   Dictionary<int, int> edgeIdMap, double diagonal)
        {
            Dictionary<int, List<int>> edgeIdPieceIds = new Dictionary<int, List<int>>();
            if (edgeIdSamples.Keys.All(edgeIdMap.ContainsKey)) return edgeIdPieceIds;
            //
            double[] min;
            double[] max;
            double[] point;
            Tuple<int, int>[] dimTags;
            HashSet<int> matchedIds = new HashSet<int>(edgeIdMap.Values);
            List<int> newEdgeIds = new List<int>();
            List<double[][]> newEdgePoints = new List<double[][]>();
            Gmsh.Model.GetEntities(out dimTags, 1);
            foreach (var dimTag in dimTags)
            {
                if (matchedIds.Contains(dimTag.Item2)) continue;
                Gmsh.Model.GetParametrizationBounds(1, dimTag.Item2, out min, out max);
                double[][] points = new double[3][];
                for (int i = 0; i < 3; i++)
                {
                    Gmsh.Model.GetValue(1, dimTag.Item2, new double[] { min[0] + (max[0] - min[0]) * i / 2.0 }, out point);
                    points[i] = point;
                }
                newEdgeIds.Add(dimTag.Item2);
                newEdgePoints.Add(points);
            }
            //
            foreach (var entry in edgeIdSamples)
            {
                if (edgeIdMap.ContainsKey(entry.Key)) continue;
                //
                double length = 0;
                for (int i = 1; i < entry.Value.Length; i++) length += GetDistance(entry.Value[i - 1], entry.Value[i]);
                double tolerance = Math.Max(1E-6 * diagonal, 1E-4 * length);
                List<int> pieceIds = new List<int>();
                for (int i = 0; i < newEdgeIds.Count; i++)
                {
                    if (newEdgePoints[i].All(p => GetDistanceToPolyline(p, entry.Value) <= tolerance))
                        pieceIds.Add(newEdgeIds[i]);
                }
                if (pieceIds.Count > 1) edgeIdPieceIds.Add(entry.Key, pieceIds);
            }
            return edgeIdPieceIds;
        }
        private static double GetDistanceToPolyline(double[] point, double[][] polyline)
        {
            double distance = double.MaxValue;
            for (int i = 1; i < polyline.Length; i++)
            {
                double[] a = polyline[i - 1];
                double[] b = polyline[i];
                double[] ab = new double[] { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
                double lengthSquared = ab[0] * ab[0] + ab[1] * ab[1] + ab[2] * ab[2];
                double t = lengthSquared > 0 ? ((point[0] - a[0]) * ab[0] + (point[1] - a[1]) * ab[1] +
                                                (point[2] - a[2]) * ab[2]) / lengthSquared : 0;
                t = Math.Max(0, Math.Min(1, t));
                double[] closest = new double[] { a[0] + t * ab[0], a[1] + t * ab[1], a[2] + t * ab[2] };
                distance = Math.Min(distance, GetDistance(point, closest));
            }
            return distance;
        }
        /// <summary>
        /// Removes the surfaces kept aside, with their edges and vertices. OpenCASCADE warns about an unknown
        /// vertex for every one of them although they are all gone afterwards, so the warnings are kept out of
        /// the log, and the model is checked to hold as many entities as before the copies were made, the
        /// pieces of the split faces and edges apart.
        /// </summary>
        private static void RemoveSurfaceCopies(Tuple<int, int>[] surfaceDimTags, int[] entityCountsBeforeCopies)
        {
            double verbosity = Gmsh.Option.GetNumber("General.Verbosity");
            Gmsh.Option.SetNumber("General.Verbosity", 1);
            try
            {
                Gmsh.Model.OCC.Remove(surfaceDimTags, true);
                Gmsh.Model.OCC.Synchronize();
                GmshSubmapMesher.ForgetEdgeDistances();
            }
            finally
            {
                Gmsh.Option.SetNumber("General.Verbosity", verbosity);
            }
            // A surface copy has no volume; its edges and vertices are counted with those the split made
            int[] entityCounts = GetEntityCounts();
            if (entityCounts[3] != entityCountsBeforeCopies[3] || entityCounts[2] < entityCountsBeforeCopies[2] ||
                entityCounts[2] >= entityCountsBeforeCopies[2] + surfaceDimTags.Length)
                throw new CaeException("The surfaces kept aside while the splits of the sweep ends were carried across " +
                                       "could not be removed again.");
        }
        private static int[] GetEntityCounts()
        {
            Tuple<int, int>[] dimTags;
            int[] counts = new int[4];
            for (int dim = 0; dim < 4; dim++)
            {
                Gmsh.Model.GetEntities(out dimTags, dim);
                counts[dim] = dimTags.Length;
            }
            return counts;
        }
        /// <summary>
        /// A piece of a carried curve that fell outside every face is of no use and would be meshed as a
        /// dangling edge.
        /// </summary>
        private static void RemoveFreeCurves()
        {
            int[] surfaceIds;
            Tuple<int, int>[] edgeDimTags;
            List<Tuple<int, int>> freeDimTags = new List<Tuple<int, int>>();
            Gmsh.Model.GetEntities(out edgeDimTags, 1);
            foreach (var dimTag in edgeDimTags)
            {
                Gmsh.Model.GetAdjacencies(1, dimTag.Item2, out surfaceIds, out _);
                if (surfaceIds.Length == 0) freeDimTags.Add(dimTag);
            }
            if (freeDimTags.Count == 0) return;
            Gmsh.Model.OCC.Remove(freeDimTags.ToArray(), true);
            Gmsh.Model.OCC.Synchronize();
            GmshSubmapMesher.ForgetEdgeDistances();
        }
        /// <summary>
        /// The surfaces with an edge lying inside them (an internal edge): a curve that is not on the boundary of the
        /// surface, although it may bound other surfaces (a rib standing on the edge), and lies inside it. The OCC
        /// import embeds such an edge in its face, and the face must not be meshed as transfinite, which ignores
        /// embedded curves. With skipDegenerateCurves a degenerate curve, the pole of a face beside the surface, which
        /// has no length, is no internal edge.
        /// </summary>
        private static HashSet<int> GetSurfaceIdsWithInternalCurves(Tuple<int, int>[] surfaceDimTags,
                                                                     bool skipDegenerateCurves = false)
        {
            return new HashSet<int>(GetSurfaceInternalCurveIds(surfaceDimTags, skipDegenerateCurves, true).Keys);
        }
        /// <summary>
        /// The edges lying inside every surface that has one (GetSurfaceIdsWithInternalCurves); with firstOnly only
        /// the first one found of each surface.
        /// </summary>
        private static Dictionary<int, int[]> GetSurfaceInternalCurveIds(Tuple<int, int>[] surfaceDimTags,
                                                                         bool skipDegenerateCurves, bool firstOnly)
        {
            Dictionary<int, int[]> surfaceIdsWithInternalCurves = new Dictionary<int, int[]>();
            if (surfaceDimTags.Length == 0) return surfaceIdsWithInternalCurves;
            //
            Tuple<int, int>[] edgeDimTags;
            Gmsh.Model.GetEntities(out edgeDimTags, 1);
            double tolerance = 1E-6 * GetModelDiagonal();
            double[][] curveBoxes = edgeDimTags.Select(dimTag => GetBoundingBox(1, dimTag.Item2)).ToArray();
            foreach (var surfaceDimTag in surfaceDimTags)
            {
                Tuple<int, int>[] boundaryDimTags;
                Gmsh.Model.GetBoundary(new Tuple<int, int>[] { surfaceDimTag }, out boundaryDimTags, false, false, false);
                HashSet<int> boundaryCurveIds = new HashSet<int>(boundaryDimTags.Select(dimTag => Math.Abs(dimTag.Item2)));
                double[] surfaceBox = GetBoundingBox(2, surfaceDimTag.Item2);
                List<int> internalCurveIds = new List<int>();
                for (int i = 0; i < edgeDimTags.Length; i++)
                {
                    int curveId = edgeDimTags[i].Item2;
                    if (boundaryCurveIds.Contains(curveId)) continue;
                    if (skipDegenerateCurves && IsPointBox(curveBoxes[i], tolerance)) continue;
                    // The curve box must lie within the surface box
                    bool inBox = true;
                    for (int k = 0; k < 3 && inBox; k++)
                        inBox = curveBoxes[i][k] >= surfaceBox[k] - tolerance &&
                                curveBoxes[i][k + 3] <= surfaceBox[k + 3] + tolerance;
                    if (!inBox) continue;
                    //
                    if (IsCurveInsideSurface(curveId, surfaceDimTag.Item2))
                    {
                        internalCurveIds.Add(curveId);
                        if (firstOnly) break;
                    }
                }
                if (internalCurveIds.Count > 0)
                    surfaceIdsWithInternalCurves.Add(surfaceDimTag.Item2, internalCurveIds.ToArray());
            }
            return surfaceIdsWithInternalCurves;
        }
        private static double[] GetBoundingBox(int dim, int tag)
        {
            double xMin, yMin, zMin, xMax, yMax, zMax;
            Gmsh.Model.GetBoundingBox(dim, tag, out xMin, out yMin, out zMin, out xMax, out yMax, out zMax);
            return new double[] { xMin, yMin, zMin, xMax, yMax, zMax };
        }
        private static bool IsPeriodicSurface(int surfaceId)
        {
            double[] min;
            double[] max;
            Gmsh.Model.GetParametrizationBounds(2, surfaceId, out min, out max);
            return GmshPoleChart.GetPeriod(surfaceId, 0, min, max) > 0 ||
                   GmshPoleChart.GetPeriod(surfaceId, 1, min, max) > 0;
        }
        private static bool IsPointBox(double[] box, double tolerance)
        {
            return box[3] - box[0] <= tolerance && box[4] - box[1] <= tolerance && box[5] - box[2] <= tolerance;
        }
        /// <summary>
        /// True when three points of the curve lie on the surface and inside it.
        /// </summary>
        private static bool IsCurveInsideSurface(int curveId, int surfaceId)
        {
            double[] coor;
            double[] minimum;
            double[] maximum;
            Gmsh.Model.GetParametrizationBounds(1, curveId, out minimum, out maximum);
            if (minimum.Length < 1 || maximum.Length < 1) return false;
            //
            for (int i = 1; i <= 3; i++)
            {
                double t = minimum[0] + (maximum[0] - minimum[0]) * i / 4.0;
                Gmsh.Model.GetValue(1, curveId, new double[] { t }, out coor);
                if (coor.Length < 3) return false;
                if (!IsPointOnSurface(surfaceId, coor) || Gmsh.Model.IsInside(2, surfaceId, coor, false) <= 0)
                    return false;
            }
            return true;
        }
        /// <summary>
        /// A point strictly inside a surface and lying on it: its centre of mass where that serves, else a
        /// point of its parameter box the inside test accepts. The inside test alone does not say that a point
        /// lies on the surface, since it projects the point onto it first, and the centre of mass of a bore
        /// lies on the axis of the bore rather than on the bore.
        ///
        /// The point also keeps clear of the surface's own boundary. The inside test accepts a point on the
        /// boundary, and such a point lies on the surface across the edge just as well, so the face it is asked
        /// to identify is taken for its neighbour: the parameter box of the L-shaped end of a bent bar puts a
        /// sample on the edge the end shares with a wall, and the end was then swept as a wall of its own
        /// block. A point on the boundary is kept only when the surface offers no other. The margin kept from the
        /// boundary shrinks with a surface narrower than it: the slivers of sweep_43_2, 0.03 wide on a model a
        /// thousand across, had no point clear of a margin set by the model alone, and every one of them was taken
        /// for the cylinder or the slope beside it.
        /// </summary>
        private static double[] GetPointInsideSurface(int surfaceId)
        {
            double x;
            double y;
            double z;
            Gmsh.Model.OCC.GetCenterOfMass(2, surfaceId, out x, out y, out z);
            double[] center = new double[] { x, y, z };
            if (IsPointOnSurface(surfaceId, center) && Gmsh.Model.IsInside(2, surfaceId, center, false) > 0 &&
                IsPointClearOfSurfaceBoundary(surfaceId, center)) return center;
            //
            double[] boundaryCoor = null;
            double[] coor;
            double[] minimum;
            double[] maximum;
            Gmsh.Model.GetParametrizationBounds(2, surfaceId, out minimum, out maximum);
            if (minimum.Length >= 2 && maximum.Length >= 2)
            {
                double[] parametricCoor = new double[2];
                for (int i = 1; i < _numSurfaceParameterSamples; i++)
                {
                    for (int j = 1; j < _numSurfaceParameterSamples; j++)
                    {
                        parametricCoor[0] = minimum[0] + (maximum[0] - minimum[0]) * i / (double)_numSurfaceParameterSamples;
                        parametricCoor[1] = minimum[1] + (maximum[1] - minimum[1]) * j / (double)_numSurfaceParameterSamples;
                        if (Gmsh.Model.IsInside(2, surfaceId, parametricCoor, true) <= 0) continue;
                        //
                        Gmsh.Model.GetValue(2, surfaceId, parametricCoor, out coor);
                        if (coor.Length < 3) continue;
                        if (IsPointClearOfSurfaceBoundary(surfaceId, coor)) return coor;
                        if (boundaryCoor == null) boundaryCoor = coor;
                    }
                }
            }
            if (boundaryCoor != null) return boundaryCoor;
            throw new CaeException("No point inside a surface of the sweep could be found.");
        }
        private static bool IsPointClearOfSurfaceBoundary(int surfaceId, double[] coor)
        {
            int[] curveIds;
            double[] closestCoor;
            double area;
            Gmsh.Model.OCC.GetMass(2, surfaceId, out area);
            double clearance = Math.Min(1E-5 * GetModelDiagonal(), 1E-3 * Math.Sqrt(Math.Max(0, area)));
            Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out curveIds);
            foreach (var curveId in curveIds)
            {
                closestCoor = GetClosestPointOnEdge(Math.Abs(curveId), coor);
                if (closestCoor != null && GetDistance(coor, closestCoor) <= clearance) return false;
            }
            return true;
        }
        /// <summary>
        /// Whether a point lies on the surface a face is cut from. gmsh projects onto that surface unbounded, so a
        /// point beyond the face - in its plane, or on the rest of the cylinder it is a strip of - is on it too.
        /// </summary>
        private static bool IsPointOnSurface(int surfaceId, double[] coor)
        {
            double[] closestCoor;
            Gmsh.Model.GetClosestPoint(2, surfaceId, coor, out closestCoor, out _);
            return closestCoor.Length >= 3 && GetDistance(coor, closestCoor) <= 1E-6 * GetModelDiagonal();
        }
        /// <summary>
        /// Whether a point lies on a face itself, within its boundary.
        /// </summary>
        private static bool IsPointInsideSurface(int surfaceId, double[] coor)
        {
            return IsPointOnSurface(surfaceId, coor) && Gmsh.Model.IsInside(2, surfaceId, coor, false) > 0;
        }
        /// <summary>
        /// The point of an edge nearest the given one, or null. gmsh projects onto the curve the edge is cut from,
        /// unbounded, so a projection past an end of the edge is taken back to the vertex at that end.
        /// </summary>
        private static double[] GetClosestPointOnEdge(int edgeId, double[] coor)
        {
            double[] closest;
            double[] parameters;
            double[] min;
            double[] max;
            Gmsh.Model.GetClosestPoint(1, edgeId, coor, out closest, out _);
            if (closest.Length < 3) return null;
            Gmsh.Model.GetParametrization(1, edgeId, closest, out parameters);
            Gmsh.Model.GetParametrizationBounds(1, edgeId, out min, out max);
            double margin = 1E-9 * Math.Max(1, Math.Abs(max[0] - min[0]));
            if (parameters.Length > 0 && parameters[0] >= min[0] - margin && parameters[0] <= max[0] + margin)
                return closest;
            //
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
            return vertexIds.Select(GetVertexCoor).OrderBy(vertexCoor => GetDistance(vertexCoor, coor)).FirstOrDefault();
        }
        /// <summary>
        /// Reads the faces of a block back after a fragmentation: every current face that came from one of the
        /// faces the block started with.
        /// </summary>
        private static void RefreshBlockSurfaces(SweepBlock block, int[][] originalSurfaceIds,
                                                 Dictionary<int, int> surfaceIdOriginalId)
        {
            HashSet<int> originalSourceIds = new HashSet<int>(originalSurfaceIds[0]);
            HashSet<int> originalWallIds = new HashSet<int>(originalSurfaceIds[1]);
            HashSet<int> originalTargetIds = new HashSet<int>(originalSurfaceIds[2]);
            List<int> sourceSurfaceIds = new List<int>();
            List<int> wallSurfaceIds = new List<int>();
            List<int> targetSurfaceIds = new List<int>();
            foreach (var entry in surfaceIdOriginalId)
            {
                if (originalSourceIds.Contains(entry.Value)) sourceSurfaceIds.Add(entry.Key);
                else if (originalWallIds.Contains(entry.Value)) wallSurfaceIds.Add(entry.Key);
                else if (originalTargetIds.Contains(entry.Value)) targetSurfaceIds.Add(entry.Key);
            }
            block.SetSurfaces(sourceSurfaceIds, wallSurfaceIds, targetSurfaceIds);
        }
        /// <summary>
        /// Pairs every edge splitting the target of a prism inside with the edge of the source below it, which
        /// is what the sweep lines are pinned between. After the carrying every such edge has its counterpart;
        /// one that does not is an error.
        /// </summary>
        private void PairImprintEdges(SweepBlock block, Dictionary<int, int[]> surfaceIdEdgeIds)
        {
            HashSet<int> sourceEdgeIds;
            HashSet<int> targetEdgeIds;
            GetInteriorEdgeIds(block, surfaceIdEdgeIds, out sourceEdgeIds, out targetEdgeIds);
            if (targetEdgeIds.Count == 0) return;
            //
            int sourceEdgeId;
            double tolerance = 1E-6 * GetModelDiagonal();
            Dictionary<int, double[]> sourceSignatures = GetEdgeSignatures(sourceEdgeIds);
            Dictionary<int, double[]> targetSignatures = GetEdgeSignatures(targetEdgeIds);
            Dictionary<int, int> imprintEdgeCopyIds = new Dictionary<int, int>();
            if (block.ImprintTranslation != null)
            {
                foreach (var entry in targetSignatures)
                {
                    sourceEdgeId = FindTranslatedEdge(entry.Value, block.ImprintTranslation, sourceSignatures, tolerance);
                    if (sourceEdgeId < 0)
                        throw new CaeException("The edge " + entry.Key + " splitting the target of " +
                                               block.GetDescription() + " has no counterpart on the source after " +
                                               "the splits were carried across.");
                    imprintEdgeCopyIds.Add(entry.Key, sourceEdgeId);
                }
            }
            else
            {
                // A block that is not a prism has had nothing carried across, so it is pinned only where both
                // of its ends are already split at matching places - as the two tangency lines of a bent plate
                // split its front face and its back face alike. Every edge splitting the target then stands
                // above an edge splitting the source, one for one, or runs between the same walls as one where
                // an end wall cut along a curve makes the two lines of a pair of different lengths; where neither
                // holds the block sweeps unpinned, as it did before, rather than failing
                if (sourceEdgeIds.Count != targetEdgeIds.Count) return;
                foreach (var entry in targetSignatures)
                {
                    sourceEdgeId = FindEdgeUnderTarget(entry.Key, entry.Value, sourceSignatures, tolerance);
                    if (sourceEdgeId < 0 || imprintEdgeCopyIds.ContainsValue(sourceEdgeId))
                    {
                        imprintEdgeCopyIds = PairImprintEdgesByWalls(block, sourceEdgeIds, targetEdgeIds,
                                                                     surfaceIdEdgeIds);
                        if (imprintEdgeCopyIds == null) return;
                        break;
                    }
                    imprintEdgeCopyIds.Add(entry.Key, sourceEdgeId);
                }
            }
            block.ImprintEdgeCopyIds = imprintEdgeCopyIds;
        }
        /// <summary>
        /// The edge splitting the source of every edge splitting the target, paired across the walls their ends
        /// lie on, as the detection pairs them; null when an edge has none.
        /// </summary>
        private static Dictionary<int, int> PairImprintEdgesByWalls(SweepBlock block, HashSet<int> sourceEdgeIds,
                                                                    HashSet<int> targetEdgeIds,
                                                                    Dictionary<int, int[]> surfaceIdEdgeIds)
        {
            int[] edgeIds;
            int[] vertexIds;
            Dictionary<int, HashSet<int>> vertexIdWallIds = new Dictionary<int, HashSet<int>>();
            foreach (var wallId in block.WallSurfaceIds)
            {
                if (!surfaceIdEdgeIds.TryGetValue(wallId, out edgeIds)) continue;
                foreach (var edgeId in edgeIds)
                {
                    Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                    foreach (var vertexId in vertexIds)
                    {
                        if (!vertexIdWallIds.ContainsKey(vertexId)) vertexIdWallIds.Add(vertexId, new HashSet<int>());
                        vertexIdWallIds[vertexId].Add(wallId);
                    }
                }
            }
            Func<int, int[]> getEnds = edgeId =>
            {
                int[] endVertexIds;
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out endVertexIds);
                return endVertexIds.Distinct().ToArray();
            };
            HashSet<int> noWallIds = new HashSet<int>();
            return SweepImprintPairing.PairByWalls(targetEdgeIds.ToDictionary(id => id, getEnds),
                                                   sourceEdgeIds.ToDictionary(id => id, getEnds),
                                                   vertexId => vertexIdWallIds.TryGetValue(vertexId, out HashSet<int> wallIds)
                                                               ? wallIds : noWallIds,
                                                   vertexId =>
                                                   {
                                                       double[] coor;
                                                       Gmsh.Model.GetValue(0, vertexId, new double[3], out coor);
                                                       return coor;
                                                   });
        }
        /// <summary>
        /// The edge splitting the source that the given edge splitting the target stands above, for a block
        /// that is not a prism and so carries no translation of its own: the nearest candidate the target edge
        /// lands on when it is moved by the vector between the two centres of mass, measured on samples of the
        /// curve and not on its centre and its length alone. A pair found this way is a translation of the
        /// other even where the block is not, which is all that pinning the lines between them needs.
        /// </summary>
        private static int FindEdgeUnderTarget(int targetEdgeId, double[] targetSignature,
                                               Dictionary<int, double[]> sourceSignatures, double tolerance)
        {
            double[] samples = GetCurveSamples(targetEdgeId);
            if (samples == null) return -1;
            //
            bool onEdge;
            double distance;
            double[] closestCoor;
            double[] carried = new double[samples.Length];
            int bestEdgeId = -1;
            double bestDistance = double.MaxValue;
            foreach (var entry in sourceSignatures)
            {
                if (Math.Abs(targetSignature[3] - entry.Value[3]) > 1E-6 * Math.Max(targetSignature[3], 1E-30)) continue;
                distance = GetDistance(targetSignature, entry.Value);
                if (distance >= bestDistance) continue;
                //
                for (int i = 0; i < samples.Length; i += 3)
                {
                    for (int k = 0; k < 3; k++) carried[i + k] = samples[i + k] + entry.Value[k] - targetSignature[k];
                }
                onEdge = true;
                for (int i = 0; i < carried.Length && onEdge; i += 3)
                {
                    double[] sample = new double[] { carried[i], carried[i + 1], carried[i + 2] };
                    closestCoor = GetClosestPointOnEdge(entry.Key, sample);
                    onEdge = closestCoor != null && GetDistance(sample, closestCoor) <= tolerance;
                }
                if (!onEdge) continue;
                //
                bestEdgeId = entry.Key;
                bestDistance = distance;
            }
            return bestEdgeId;
        }
        /// <summary>
        /// Points along a curve, at equally spaced parameters strictly inside its bounds.
        /// </summary>
        private static double[] GetCurveSamples(int edgeId)
        {
            double[] minimum;
            double[] maximum;
            Gmsh.Model.GetParametrizationBounds(1, edgeId, out minimum, out maximum);
            if (minimum.Length < 1 || maximum.Length < 1) return null;
            //
            double[] parametricCoor = new double[_numStraightEdgeSamples];
            for (int i = 0; i < _numStraightEdgeSamples; i++)
                parametricCoor[i] = minimum[0] + (maximum[0] - minimum[0]) * (i + 1.0) / (_numStraightEdgeSamples + 1.0);
            //
            double[] coor;
            Gmsh.Model.GetValue(1, edgeId, parametricCoor, out coor);
            return coor;
        }
        /// <summary>
        /// The edges the carrying made: an edge that was not there before and has only pieces of one face on
        /// its sides. A piece of an edge that was there before separates pieces of two different faces.
        /// </summary>
        private static HashSet<int> GetScaffoldEdgeIds(Dictionary<int, int> surfaceIdOriginalId,
                                                       Dictionary<int, int> edgeIdOriginalId)
        {
            int[] surfaceIds;
            Tuple<int, int>[] edgeDimTags;
            HashSet<int> originalIds = new HashSet<int>();
            HashSet<int> scaffoldEdgeIds = new HashSet<int>();
            Gmsh.Model.GetEntities(out edgeDimTags, 1);
            foreach (var dimTag in edgeDimTags)
            {
                if (edgeIdOriginalId.ContainsKey(dimTag.Item2)) continue;
                Gmsh.Model.GetAdjacencies(1, dimTag.Item2, out surfaceIds, out _);
                originalIds.Clear();
                foreach (var surfaceId in surfaceIds) originalIds.Add(surfaceIdOriginalId[surfaceId]);
                if (surfaceIds.Length > 0 && originalIds.Count == 1) scaffoldEdgeIds.Add(dimTag.Item2);
            }
            return scaffoldEdgeIds;
        }
        private void RemapGmshData(Dictionary<int, int> edgeIdMap, Dictionary<int, int> pointIdMap,
                                   Dictionary<int, List<int>> splitLayerEdgeIdPieceIds)
        {
            int newId;
            // An edge that was split has no successor; its pinned count is lost with it
            if (_gmshData.EdgeIdNumElements != null)
            {
                Dictionary<int, int> edgeIdNumElements = new Dictionary<int, int>();
                foreach (var entry in _gmshData.EdgeIdNumElements)
                {
                    if (edgeIdMap.TryGetValue(entry.Key, out newId)) edgeIdNumElements[newId] = entry.Value;
                }
                _gmshData.EdgeIdNumElements = edgeIdNumElements;
            }
            if (_gmshData.FixedCountEdgeIds != null)
            {
                HashSet<int> fixedCountEdgeIds = new HashSet<int>();
                foreach (var edgeId in _gmshData.FixedCountEdgeIds)
                {
                    if (edgeIdMap.TryGetValue(edgeId, out newId)) fixedCountEdgeIds.Add(newId);
                }
                _gmshData.FixedCountEdgeIds = fixedCountEdgeIds;
            }
            // A layer edge follows the sweep. A curve carried onto the end of another block can still split it,
            // and it is then followed on by its pieces
            List<int> pieceIds;
            if (_gmshData.EdgeIdsBySweepLayer != null)
            {
                foreach (var ring in _gmshData.EdgeIdsBySweepLayer)
                {
                    List<int> remapped = new List<int>();
                    foreach (var edgeId in ring)
                    {
                        if (edgeIdMap.TryGetValue(edgeId, out newId)) remapped.Add(newId);
                        else if (splitLayerEdgeIdPieceIds.TryGetValue(edgeId, out pieceIds)) remapped.AddRange(pieceIds);
                        else throw new CaeException("A layer edge of the sweep, edge " + edgeId + ", was lost while the " +
                                                    "splits of the sweep ends were carried across.");
                    }
                    ring.Clear();
                    ring.UnionWith(remapped);
                }
            }
            if (_gmshData.VertexNodeIdMeshSize != null)
            {
                Dictionary<int, double> vertexNodeIdMeshSize = new Dictionary<int, double>();
                foreach (var entry in _gmshData.VertexNodeIdMeshSize)
                {
                    if (pointIdMap.TryGetValue(entry.Key, out newId)) vertexNodeIdMeshSize[newId] = entry.Value;
                }
                _gmshData.VertexNodeIdMeshSize = vertexNodeIdMeshSize;
            }
        }
        /// <summary>
        /// The centre of mass and the size of every entity of a dimension - the coordinates of a point.
        /// </summary>
        private static Dictionary<int, double[]> GetEntitySignatures(int dim)
        {
            double x;
            double y;
            double z;
            double mass;
            double[] coor;
            Tuple<int, int>[] dimTags;
            Dictionary<int, double[]> signatures = new Dictionary<int, double[]>();
            Gmsh.Model.GetEntities(out dimTags, dim);
            foreach (var dimTag in dimTags)
            {
                if (dim == 0)
                {
                    coor = GetVertexCoor(dimTag.Item2);
                    signatures.Add(dimTag.Item2, new double[] { coor[0], coor[1], coor[2], 0 });
                }
                else
                {
                    Gmsh.Model.OCC.GetCenterOfMass(dim, dimTag.Item2, out x, out y, out z);
                    Gmsh.Model.OCC.GetMass(dim, dimTag.Item2, out mass);
                    signatures.Add(dimTag.Item2, new double[] { x, y, z, mass });
                }
            }
            return signatures;
        }
        private static Dictionary<int, int> MatchEntitiesByGeometry(int dim, Dictionary<int, double[]> oldSignatures,
                                                                    double diagonal)
        {
            double tolerance = 1E-6 * diagonal;
            Dictionary<int, double[]> newSignatures = GetEntitySignatures(dim);
            Dictionary<int, int> map = new Dictionary<int, int>();
            foreach (var oldEntry in oldSignatures)
            {
                foreach (var newEntry in newSignatures)
                {
                    if (GetDistance(oldEntry.Value, newEntry.Value) > tolerance) continue;
                    if (Math.Abs(oldEntry.Value[3] - newEntry.Value[3]) >
                        1E-6 * Math.Max(Math.Abs(oldEntry.Value[3]), 1E-30)) continue;
                    //
                    map[oldEntry.Key] = newEntry.Key;
                    break;
                }
            }
            return map;
        }
        private static double GetModelDiagonal()
        {
            BoundingBox bb = new BoundingBox();
            Gmsh.Model.GetBoundingBox(-1, -1, out bb.MinX, out bb.MinY, out bb.MinZ, out bb.MaxX, out bb.MaxY, out bb.MaxZ);
            return bb.GetDiagonal();
        }
        private static double GetDistance(double[] coor1, double[] coor2)
        {
            return Math.Sqrt(Math.Pow(coor1[0] - coor2[0], 2) + Math.Pow(coor1[1] - coor2[1], 2) +
                             Math.Pow(coor1[2] - coor2[2], 2));
        }
        private static double GetBoundingBoxDiagonal(int dim, int tag)
        {
            BoundingBox bb = new BoundingBox();
            Gmsh.Model.GetBoundingBox(dim, tag, out bb.MinX, out bb.MinY, out bb.MinZ, out bb.MaxX, out bb.MaxY, out bb.MaxZ);
            return bb.GetDiagonal();
        }
        /// <summary>
        /// Whether the block is a prism: planar source and target, straight and parallel direction edges. The
        /// translation returned carries a point of the target onto the source.
        /// </summary>
        private static bool IsPrismaticBlock(SweepBlock block, List<SweepWall> walls, HashSet<int> sourceEdgeIds,
                                             out double[] translation)
        {
            translation = null;
            foreach (var id in block.SourceSurfaceIds.Concat(block.TargetSurfaceIds))
            {
                if (!GmshQuadSurface.IsPlane(id)) return false;
            }
            // The vertices on the source side, to orient every direction edge from the target to the source
            int[] vertexIds;
            HashSet<int> sourceVertexIds = new HashSet<int>();
            foreach (var edgeId in sourceEdgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                sourceVertexIds.UnionWith(vertexIds);
            }
            //
            Vec3D reference = null;
            foreach (var wall in walls)
            {
                foreach (var edgeId in wall.DirectionEdgeIds)
                {
                    Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                    if (vertexIds.Length != 2 || vertexIds[0] == vertexIds[1]) return false;
                    int sourceVertexId = sourceVertexIds.Contains(vertexIds[0]) ? vertexIds[0] : vertexIds[1];
                    int targetVertexId = sourceVertexId == vertexIds[0] ? vertexIds[1] : vertexIds[0];
                    if (!sourceVertexIds.Contains(sourceVertexId)) return false;
                    //
                    double[] targetCoor = GetVertexCoor(targetVertexId);
                    Vec3D vector = new Vec3D(GetVertexCoor(sourceVertexId)) - new Vec3D(targetCoor);
                    if (!IsStraightEdge(edgeId, targetCoor, vector)) return false;
                    if (reference == null)
                    {
                        reference = vector;
                        translation = vector.Coor;
                        continue;
                    }
                    if ((vector - reference).Len > 1E-6 * reference.Len) return false;
                }
            }
            return reference != null;
        }
        private static double[] GetVertexCoor(int vertexId)
        {
            double[] coor;
            Gmsh.Model.GetValue(0, vertexId, new double[3], out coor);
            return coor;
        }
        /// <summary>
        /// Whether an edge runs straight between its end vertices, judged by its shape and not by the type the
        /// geometry kernel reports: an edge that is geometrically a segment arrives from an imported file as a
        /// spline often enough, and the model side, which decides whether a block may be swept at all, measures
        /// the same thing on the visualization nodes of the edge.
        /// </summary>
        private static bool IsStraightEdge(int edgeId, double[] start, Vec3D chord)
        {
            double[] minimum;
            double[] maximum;
            Gmsh.Model.GetParametrizationBounds(1, edgeId, out minimum, out maximum);
            if (minimum.Length < 1 || maximum.Length < 1) return false;
            //
            double[] parametricCoor = new double[_numStraightEdgeSamples];
            for (int i = 0; i < _numStraightEdgeSamples; i++)
                parametricCoor[i] = minimum[0] + (maximum[0] - minimum[0]) * (i + 1.0) / (_numStraightEdgeSamples + 1.0);
            //
            double[] coor;
            Gmsh.Model.GetValue(1, edgeId, parametricCoor, out coor);
            double tolerance = 1E-6 * chord.Len * chord.Len;
            for (int i = 0; i < _numStraightEdgeSamples; i++)
            {
                Vec3D offset = new Vec3D(coor[3 * i] - start[0], coor[3 * i + 1] - start[1], coor[3 * i + 2] - start[2]);
                if (Vec3D.CrossProduct(chord, offset).Len > tolerance) return false;
            }
            return true;
        }
        /// <summary>
        /// One attempt at the sweep: the element counts, the 2D mesh, and the sweep built on the grid the
        /// walls came out with. Everything that can tell the attempt apart from a good one raises, so the
        /// caller can take the whole thing back and try another 2D algorithm - the mesh is cleared at the
        /// start of every attempt, so a half built sweep leaves nothing behind.
        /// </summary>
        private void MeshSweepBlocks(SweepMesh sweepMesh, List<SweepBlock> blocks, List<SweepWall> walls,
                                     List<SweepChain> chains, HashSet<int> targetSurfaceIds,
                                     Dictionary<int, int[]> surfaceIdEdgeIds, List<int> chainBlockIndices,
                                     bool preview, bool setTransfiniteWalls)
        {
            // The revolved blocks settle their layer counts first, and the walls of the other blocks read them as
            // pins; the edges of their targets follow what the walls of the other blocks settle there
            PrepareRevolvedLayers();
            if (_quadWildSourceIds.Count > 0)
            {
                PrepareRevolvedEdges(walls);
                MeshQuadWildSourceEdges(sweepMesh, blocks, walls, chains, surfaceIdEdgeIds, chainBlockIndices);
                PinQuadWildRevolvedTargets();
                CheckRevolvedEdgeCounts();
            }
            else
            {
                // Layer counts and the cross-sweep reconciliation, both measured from a 1D mesh
                PrepareWallEdges(walls, chains, chainBlockIndices);
                FreeSourcesWithUnequalSides(blocks, walls, surfaceIdEdgeIds);
                CheckStructuredSourceCounts(walls);
                PrepareRevolvedEdges();
                foreach (var wall in walls) Gmsh.Model.Mesh.SetRecombine(2, wall.SurfaceId);
                // The curves are meshed in a pass of their own. Measured: when the curves and the surfaces are
                // meshed in one call, a wall whose both cross-sweep sides are composite fails the transfinite
                // side check with node counts that are not the ones the constraints above set
                GenerateMesh(1);
                if (_mirrorPlanes.Count > 0 && _mirrorPlanes[0].Splits.NumberOfSplitEdges > 0)
                    GmshMirrorNodes.PlaceSplitNodes(_mirrorPlanes[0].Splits, _mirrorPieceCounts);
                HashSet<int> matchedEdgeIds = MatchSourceSpacing(blocks, walls, targetSurfaceIds);
                MatchOppositeSideSpacing(walls, matchedEdgeIds);
                GmshRingLoopSpacing.Match(blocks.SelectMany(block => block.SourceSurfaceIds.Concat(block.TargetSurfaceIds)),
                                          walls, _mirrorPlanes, matchedEdgeIds);
                CheckRevolvedEdgeCounts();
            }
            // A transfinite surface set a second time would add its corners to the ones gmsh holds, so a
            // later attempt keeps the constraints of the first
            if (setTransfiniteWalls) SetTransfiniteWalls(walls);
            SetTetrahedralStructuredFaces();
            // gmsh reports a wall it could not mesh with a structured grid, meshes it free and carries on, so
            // its log is read for the report. A surface whose corners were nominated it refuses with an exception
            // instead, which is caught for the same report
            int logLength = Gmsh.Logger.Get().Length;
            try
            {
                GenerateMesh(2);
            }
            catch (Exception ex) when (!(ex is CaeException))
            {
                if (!WereWallsRefused(logLength)) throw;
                throw new CaeException(GetRefusedSurfacesMessage(ReportRefusedSurfaces(walls, blocks, surfaceIdEdgeIds,
                                                                                        logLength)));
            }
            if (WereWallsRefused(logLength))
            {
                throw new CaeException(GetRefusedSurfacesMessage(ReportRefusedSurfaces(walls, blocks, surfaceIdEdgeIds,
                                                                                        logLength)));
            }
            // The walls closed along a single seam get the grid of their layers, as many as the walls beside them
            // carry: the quasi-structured quad algorithm splits every quadrilateral in four after the counts are set, so the
            // other walls carry twice the count set on the seam
            int seamCountFactor = GetMeshedCountFactor(walls.Where(wall => !SweepSeamWallMesher.IsSeamWall(wall))
                                                            .SelectMany(wall => wall.DirectionEdgeIds));
            foreach (var wall in walls)
            {
                int seamNumOfElements;
                if (SweepSeamWallMesher.IsSeamWall(wall))
                    SweepSeamWallMesher.Mesh(wall, _gmshData.EdgeIdNumElements.TryGetValue(wall.DirectionEdgeIds[0],
                                                                                            out seamNumOfElements) ?
                                                   seamCountFactor * seamNumOfElements : 0);
            }
            // The structured sources of three, five or six sides mapped become that many blocks of quads around one
            // inner node, as the same faces of a shell do
            foreach (var face in _sources.Structured.Values)
            {
                if (face.NumberOfSides != 4 && !IsPolar(face))
                    GmshThreeBlockMesher.Mesh(face, GetAlgorithmRecombine(sweepMesh) != GmshAlgorithmRecombineEnum.None);
            }
            // The submapped sources likewise; one whose grid folds or is poor keeps the free mesh gmsh laid over it, or
            // the lens grid on the counts it has when it is a lens face as well
            string reason;
            string lensReason;
            bool sourceQuads = GetAlgorithmRecombine(sweepMesh) != GmshAlgorithmRecombineEnum.None;
            LensFace fallbackLensFace;
            foreach (var face in _sources.Submaps.Values.ToArray())
            {
                // As the submapped faces of a shell are: a source whose turns were found by search has corners on its
                // sides, which straight lattice lines would shear the whole grid to meet, and is kept with a grid as
                // good and as even as the search asked for
                bool keepOrthogonal = !_sources.FallbackLenses.ContainsKey(face.FaceId) && !face.HasSearchedTurns;
                if (face.HasSearchedTurns)
                {
                    string searchedReason = GetSearchedGridReason(face, keepOrthogonal);
                    if (searchedReason != null)
                    {
                        FreeSubmapSource(face.FaceId, searchedReason);
                        continue;
                    }
                }
                if (GmshSubmapMesher.Mesh(face, sourceQuads, out reason, keepOrthogonal)) continue;
                if (!_sources.FallbackLenses.TryGetValue(face.FaceId, out fallbackLensFace))
                    FreeSubmapSource(face.FaceId, reason);
                else if (GmshLensMesher.Mesh(fallbackLensFace, sourceQuads, out lensReason, _mirrorPlanes)) continue;
                else
                {
                    FreeSubmapSource(face.FaceId, reason);
                    WriteLensFreeMessage(face.FaceId, lensReason);
                }
            }
            foreach (var face in _sources.Rings.Values.ToArray())
            {
                if (!GmshRingMesher.Mesh(face, sourceQuads, out reason)) FreeRingSource(face.FaceId, reason);
            }
            // The patch sources likewise, each keeping the free mesh gmsh laid over it when its patches fold or are poor,
            // by the rule of the shell faces (GetPatchMinScaledJacobian): a free source is turned into quads only under the
            // quad-dominant recombination, so that alternative is made first to be measured
            bool cleanPatchSources = _isOCC && _sweepQuadDominant;
            foreach (var face in _patchSources.Values.OrderBy(face => face.FaceId).ToArray())
            {
                bool laid;
                double minScaledJacobian = sourceQuads ? GetPatchMinScaledJacobian(face.FaceId, cleanPatchSources) :
                                                         GmshPatchMesher.MinScaledJacobian;
                try
                {
                    laid = GmshPatchMesher.Mesh(face, sourceQuads, out reason, minScaledJacobian);
                }
                catch (CaeException ex)
                {
                    laid = false;
                    reason = ex.Message;
                }
                if (laid) continue;
                _patchSources.Remove(face.FaceId);
                WritePatchFreeMessage(face.FaceId, reason);
            }
            foreach (var face in _sources.Lenses.Values.ToArray())
            {
                if (!GmshLensMesher.Mesh(face, sourceQuads, out reason, _mirrorPlanes))
                    FreeLensSource(face.FaceId, reason);
            }
            // A source meshed free under the quad-dominant recombination is turned into quads only, as a shell face is,
            // so that its block is swept into hexahedra only
            if (_isOCC && _sweepQuadDominant)
            {
                HashSet<int> blockWallSurfaceIds = new HashSet<int>(blocks.SelectMany(block => block.WallSurfaceIds));
                MeshQuadDominantSurfaces(blocks.SelectMany(block => block.SourceSurfaceIds).Distinct().OrderBy(id => id)
                                               .Where(surfaceId => IsFreeSource(surfaceId, blockWallSurfaceIds,
                                                                                targetSurfaceIds)));
            }
            // Remove the volumes and the target surface meshes. A target shared with the next block is
            // rebuilt by the sweep of this block and read back as the source of the next one.
            List<Tuple<int, int>> toRemoveDimTags = new List<Tuple<int, int>>();
            foreach (var block in blocks) toRemoveDimTags.Add(new Tuple<int, int>(3, block.VolumeId));
            foreach (var targetSurfaceId in targetSurfaceIds) toRemoveDimTags.Add(new Tuple<int, int>(2, targetSurfaceId));
            //
            Gmsh.Model.Mesh.Clear(toRemoveDimTags.ToArray());
            // Optimize first order. This reaches the walls as well as the source surfaces, because
            // gmsh ignores the entity list for the 2D relocation methods; Laplace 2D is the only one
            // of the three that leaves a transfinite wall alone.
            if (sweepMesh.OptimizeFirstOrderShell != GmshOptimizeFirstOrderShellEnum.None)
            {
                Tuple<int, int>[] dimTags = new Tuple<int, int>[0];
                Gmsh.Model.Mesh.Optimize(sweepMesh.OptimizeFirstOrderShell.ToString(), false, 10, dimTags);
            }
            // A recombined source that no other block meshes, swept between two ends and not by QuadWild, is brought to the
            // boundary rule as a shell face is under the default Irregular rows (InsertBoundaryRows), after the
            // optimisation: one meshed free gets rows where it breaks the rule, a structured one its edges turned. A source
            // is swept through every layer, so a change is kept only when it keeps the worst corner of the source
            HashSet<int> blockWallIds = new HashSet<int>(blocks.SelectMany(block => block.WallSurfaceIds));
            HashSet<int> revolvedSourceIds = new HashSet<int>(blocks.Where(block => block.IsRevolved)
                                                                    .SelectMany(block => block.SourceSurfaceIds));
            HashSet<int> ruledSourceIds = new HashSet<int>(blocks.SelectMany(block => block.SourceSurfaceIds)
                .Where(surfaceId => !blockWallIds.Contains(surfaceId) && !targetSurfaceIds.Contains(surfaceId) &&
                                    !revolvedSourceIds.Contains(surfaceId) && !_quadWildSourceIds.Contains(surfaceId)));
            if (_isOCC && sourceQuads && ruledSourceIds.Count > 0)
            {
                HashSet<int> structuredSourceIds = new HashSet<int>(ruledSourceIds.Where(surfaceId =>
                    !IsFreeSource(surfaceId, blockWallIds, targetSurfaceIds)));
                try
                {
                    GmshBoundaryRows.HoldWorstCorner(true);
                    InsertBoundaryRows(GmshBoundaryLayerEnum.Irregular, structuredSourceIds, true,
                                       !IsFullQuad(GetAlgorithmRecombine(sweepMesh)), _sweepQuadDominant,
                                       ruledSourceIds);
                }
                finally
                {
                    GmshBoundaryRows.HoldWorstCorner(false);
                }
            }
            // The nodes of the sources and the walls are placed as mirror images across the mirror planes of the part,
            // before the layers of the sweep are built on them
            MirrorSurfaceNodes(blocks.SelectMany(block => block.SourceSurfaceIds.Concat(block.WallSurfaceIds))
                                     .Where(surfaceId => !targetSurfaceIds.Contains(surfaceId)));
            // The QuadWild sources replace what gmsh meshed there, after the optimisation, which would move their nodes
            if (_quadWildGroups != null)
            {
                foreach (var group in _quadWildGroups) SweepQuadWildMesher.AddSurfaceMesh(group);
            }
            // A free source mesh may hold a quadrilateral that is not convex, which no element swept from it survives.
            // A wall keeps the grid of its layers. A structured source keeps the grid of the one definition, and one
            // whose grid folds is refused
            HashSet<int> wallSurfaceIds = new HashSet<int>(blocks.SelectMany(block => block.WallSurfaceIds));
            Dictionary<int, TransfiniteFace> structuredFaces = new Dictionary<int, TransfiniteFace>();
            if (_gmshData.TransfiniteFaces != null)
            {
                foreach (var face in _gmshData.TransfiniteFaces) structuredFaces[face.FaceId] = face;
            }
            int[] meshedSourceIds = blocks.SelectMany(block => block.SourceSurfaceIds).Distinct()
                                          .Where(surfaceId => !wallSurfaceIds.Contains(surfaceId) &&
                                                              !targetSurfaceIds.Contains(surfaceId)).ToArray();
            if (!preview)
            {
                Dictionary<int, int> foldedSurfaceIdCount = SweepSourceRepair.CountNonConvexQuadrilaterals(
                    meshedSourceIds.Where(structuredFaces.ContainsKey));
                if (foldedSurfaceIdCount.Count > 0)
                    throw new CaeException(GetFoldedSourcesMessage(foldedSurfaceIdCount, structuredFaces));
            }
            SweepSourceRepair.SplitNonConvexQuadrilaterals(meshedSourceIds.Where(surfaceId =>
                                                                                 !structuredFaces.ContainsKey(surfaceId)),
                                                           _writeOutput);
            // Debug
            if (Debugger.IsAttached) Gmsh.Write(_gmshData.InpFileName);
            //
            if (preview && _gmshData.PreviewSweepSourceMesh)
            {
                // Remove the side surface mesh
                toRemoveDimTags = new List<Tuple<int, int>>();
                foreach (var block in blocks)
                {
                    foreach (var sideSurfaceId in block.WallSurfaceIds) toRemoveDimTags.Add(new Tuple<int, int>(2, sideSurfaceId));
                }
                //
                Gmsh.Model.Mesh.Clear(toRemoveDimTags.ToArray());
            }
            else if (preview)
            {
                // The preview shows the edge nodes as every constraint of the sweep left them, so the 2D pass that
                // settles them runs and all the surface meshes are then removed
                Tuple<int, int>[] surfaceDimTags;
                Gmsh.Model.GetEntities(out surfaceDimTags, 2);
                Gmsh.Model.Mesh.Clear(surfaceDimTags);
            }
            else
            {
                // A revolved block rebuilds its walls and its target, which the other blocks may read as sources, and
                // reads its source as the block feeding it leaves it, so every block is built after the ones whose
                // target is its source, and a swept block after the revolved blocks whose walls it shares
                HashSet<int> builtWallIds = new HashSet<int>();
                Dictionary<Tuple<IntPtr, int>, IntPtr> wallNodeTags = new Dictionary<Tuple<IntPtr, int>, IntPtr>();
                Dictionary<SweepBlock, SweepRevolvedBlock> blockRevolvedBlock =
                    _revolvedBlocks.ToDictionary(revolvedBlock => revolvedBlock.Block);
                Action<SweepBlock, Dictionary<IntPtr, IntPtr>> buildRevolvedBlock = (block, capNodeOrigins) =>
                {
                    SweepRevolvedBlock revolvedBlock = blockRevolvedBlock[block];
                    int[] layerCounts = _revolvedLayerCounts[revolvedBlock];
                    _writeOutput?.Invoke("Revolved block: " + layerCounts.Sum() + " element layers" +
                                         (layerCounts.Length > 1 ? " (" + string.Join(" + ", layerCounts) + ")" : "") + ".");
                    revolvedBlock.Build(_revolvedLevels[revolvedBlock], layerCounts, builtWallIds, wallNodeTags,
                                        capNodeOrigins);
                };
                SweepMethods.CreateSweepMesh(GetBuildOrder(blocks), sweepMesh.NumberOfGlobalSmoothSteps,
                                             surfaceIdEdgeIds, _writeOutput, buildRevolvedBlock);
            }
        }
        /// <summary>
        /// The layer counts of the revolved blocks, measured on a 1D mesh and pinned on their arcs, so that the walls
        /// of the other blocks read them. The angles the vertices of the blocks stand at are the levels the layers end
        /// on, and every interval between two levels gets a count of its own: the smallest the arcs spanning it
        /// measure, shared out by angle where an arc spans several, since the coarser count is the one the user can
        /// always refine. A count the user pinned on an arc of one interval wins. An interval no arc spans, as none
        /// does when every vertex of the source lies on the axis, turns the source in elements as long as those on its
        /// edges. Blocks turned about one axis through one angle may share walls, so they share their levels and their
        /// counts.
        /// </summary>
        private void PrepareRevolvedLayers()
        {
            if (_revolvedBlocks.Count == 0) return;
            //
            GenerateMesh(1);
            int pinned;
            Dictionary<int, int> edgeIdNumOfElements = new Dictionary<int, int>();
            foreach (var group in GetRevolvedGroups())
            {
                double[] levels = GetRevolvedLevels(group);
                List<Tuple<int, double, double>> arcs = GetRevolvedArcs(group);
                int numIntervals = levels.Length - 1;
                double[] estimates = Enumerable.Repeat(double.MaxValue, numIntervals).ToArray();
                int[] fixedCounts = Enumerable.Repeat(int.MaxValue, numIntervals).ToArray();
                foreach (var arc in arcs)
                {
                    int first = GetLevelIndex(levels, arc.Item2);
                    int last = GetLevelIndex(levels, arc.Item3);
                    bool isPinned = _gmshData.EdgeIdNumElements.TryGetValue(arc.Item1, out pinned);
                    if (isPinned && last - first == 1)
                    {
                        fixedCounts[first] = Math.Min(fixedCounts[first], pinned);
                        continue;
                    }
                    double count = isPinned ? pinned : SweepWallTopology.GetElementCount(arc.Item1);
                    for (int i = first; i < last; i++)
                    {
                        double share = count * (levels[i + 1] - levels[i]) / (arc.Item3 - arc.Item2);
                        estimates[i] = Math.Min(estimates[i], share);
                    }
                }
                int[] counts = new int[numIntervals];
                for (int i = 0; i < numIntervals; i++)
                {
                    if (fixedCounts[i] != int.MaxValue) counts[i] = Math.Max(1, fixedCounts[i]);
                    else if (estimates[i] != double.MaxValue) counts[i] = Math.Max(1, (int)Math.Round(estimates[i]));
                    else
                    {
                        // No edge turns about the axis there, as none does when every vertex of the source lies on it
                        double angle = levels[i + 1] - levels[i];
                        counts[i] = Math.Max(1, (int)Math.Round(group.Min(block => block.GetLayerCountEstimate(angle))));
                    }
                }
                foreach (var revolvedBlock in group)
                {
                    _revolvedLevels[revolvedBlock] = levels;
                    _revolvedLayerCounts[revolvedBlock] = counts;
                }
                foreach (var arc in arcs) edgeIdNumOfElements[arc.Item1] = GetArcCount(levels, counts, arc);
            }
            SetPinnedEdgeCounts(edgeIdNumOfElements);
        }
        /// <summary>
        /// The angles the vertices of the blocks of a group stand at, which every block of the group ends its layers on.
        /// </summary>
        private static double[] GetRevolvedLevels(List<SweepRevolvedBlock> group)
        {
            List<double> levels = new List<double>();
            foreach (var level in group.SelectMany(block => block.Levels))
            {
                if (!levels.Any(existing => Math.Abs(existing - level) <= 1E-6)) levels.Add(level);
            }
            return levels.OrderBy(level => level).ToArray();
        }
        private static List<Tuple<int, double, double>> GetRevolvedArcs(List<SweepRevolvedBlock> group)
        {
            HashSet<int> arcIds = new HashSet<int>();
            List<Tuple<int, double, double>> arcs = new List<Tuple<int, double, double>>();
            foreach (var arc in group.SelectMany(block => block.Arcs))
            {
                if (arcIds.Add(arc.Item1)) arcs.Add(arc);
            }
            return arcs;
        }
        private static int GetLevelIndex(double[] levels, double angle)
        {
            for (int i = 0; i < levels.Length; i++)
            {
                if (Math.Abs(levels[i] - angle) <= 1E-6) return i;
            }
            throw new CaeException("An edge turning about the axis of a revolved sweep block ends at no level of the block.");
        }
        private static int GetArcCount(double[] levels, int[] counts, Tuple<int, double, double> arc)
        {
            int sum = 0;
            for (int i = GetLevelIndex(levels, arc.Item2); i < GetLevelIndex(levels, arc.Item3); i++) sum += counts[i];
            return sum;
        }
        /// <summary>
        /// The counts of the source and the target edges of the revolved blocks, so that the turned source edges fit
        /// the target edges node for node: a chain of source edges turned onto one target edge gives it the sum of
        /// their counts. A count pinned before - by the user, by the walls of the other blocks, or as the target of a
        /// revolved block built before - is kept, and a target edge pinned so takes its count from the chain by
        /// changing a source edge of the chain that is not pinned. A chain with no such edge is refused.
        ///
        /// When QuadWild meshes the sources, the walls of the other blocks are passed. A chain turned from QuadWild
        /// sources - or from the targets of such chains, which a revolved block fed by another reads as its source -
        /// onto a target edge that nothing pins and no wall of another block has on its side is left to QuadWild: it
        /// chooses the counts of the free source edges, and the target edge then takes their sum.
        /// </summary>
        private void PrepareRevolvedEdges(List<SweepWall> quadWildWalls = null)
        {
            if (_revolvedBlocks.Count == 0) return;
            //
            GenerateMesh(1);
            int numOfElements;
            Dictionary<int, int> edgeIdNumOfElements = new Dictionary<int, int>();
            Func<int, bool> isPinned = edgeId => edgeIdNumOfElements.ContainsKey(edgeId) ||
                                                 _gmshData.EdgeIdNumElements.ContainsKey(edgeId);
            Func<int, int> getCount = edgeId =>
                edgeIdNumOfElements.TryGetValue(edgeId, out numOfElements) ? numOfElements :
                _gmshData.EdgeIdNumElements.TryGetValue(edgeId, out numOfElements) ? numOfElements :
                SweepWallTopology.GetElementCount(edgeId);
            // The walls of the other blocks may have given an arc a count of its own, which the layers of the interval
            // it spans follow; an arc spanning several intervals has to agree with them as they are
            foreach (var group in GetRevolvedGroups())
            {
                double[] levels = _revolvedLevels[group[0]];
                int[] counts = _revolvedLayerCounts[group[0]];
                List<Tuple<int, double, double>> arcs = GetRevolvedArcs(group);
                Dictionary<int, int> settledCounts = arcs.ToDictionary(arc => arc.Item1, arc => GetArcCount(levels, counts, arc));
                Dictionary<int, HashSet<int>> intervalCounts = new Dictionary<int, HashSet<int>>();
                List<Tuple<int, double, double>> changedArcs = arcs.Where(arc => getCount(arc.Item1) != settledCounts[arc.Item1])
                                                                   .ToList();
                foreach (var arc in changedArcs)
                {
                    int first = GetLevelIndex(levels, arc.Item2);
                    if (GetLevelIndex(levels, arc.Item3) - first != 1) continue;
                    if (!intervalCounts.ContainsKey(first)) intervalCounts.Add(first, new HashSet<int>());
                    intervalCounts[first].Add(getCount(arc.Item1));
                }
                foreach (var entry in intervalCounts)
                {
                    if (entry.Value.Count > 1)
                        throw new CaeException("The edges " + string.Join(", ", changedArcs.Select(arc => "edge " +
                                               arc.Item1 + " (" + getCount(arc.Item1) + ")")) + " along the revolution of " +
                                               group[0].Block.GetDescription() + " were given different element counts " +
                                               "by the sweep of the blocks beside it, so its layers cannot follow them.");
                    counts[entry.Key] = entry.Value.First();
                }
                foreach (var arc in changedArcs)
                {
                    if (getCount(arc.Item1) != GetArcCount(levels, counts, arc))
                        throw new CaeException("The edge " + arc.Item1 + " along the revolution of " +
                                               group[0].Block.GetDescription() + " was given " + getCount(arc.Item1) +
                                               " elements by the sweep of the blocks beside it, but the layers it spans " +
                                               "carry " + GetArcCount(levels, counts, arc) + ".");
                }
                foreach (var arc in arcs) edgeIdNumOfElements[arc.Item1] = GetArcCount(levels, counts, arc);
            }
            int[] surfaceEdgeIds;
            HashSet<int> quadWildChainEdgeIds = new HashSet<int>();
            HashSet<int> wallSideEdgeIds = new HashSet<int>();
            if (quadWildWalls != null)
            {
                foreach (var surfaceId in _quadWildSourceIds)
                {
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out surfaceEdgeIds);
                    quadWildChainEdgeIds.UnionWith(surfaceEdgeIds.Select(Math.Abs));
                }
                foreach (var wall in quadWildWalls)
                {
                    wallSideEdgeIds.UnionWith(wall.SourceEdgeIds);
                    wallSideEdgeIds.UnionWith(wall.TargetEdgeIds);
                    wallSideEdgeIds.UnionWith(wall.DirectionEdgeIds);
                }
            }
            foreach (var revolvedBlock in GetRevolvedBuildOrder())
            {
                // A source edge may be turned onto several edges, at the levels and on the target, so the edges another
                // block pinned are reconciled first and the source edges take their counts before the free edges follow
                List<Tuple<int[], int>> chains = revolvedBlock.TargetEdgeChains.OrderBy(chain => isPinned(chain.Item2) ? 0 : 1)
                                                                               .ToList();
                foreach (var chain in chains)
                {
                    if (quadWildWalls != null && !isPinned(chain.Item2) && !wallSideEdgeIds.Contains(chain.Item2) &&
                        chain.Item1.All(quadWildChainEdgeIds.Contains))
                    {
                        _quadWildRevolvedChains.Add(chain);
                        quadWildChainEdgeIds.Add(chain.Item2);
                        continue;
                    }
                    int[] counts = chain.Item1.Select(id => Math.Max(1, getCount(id))).ToArray();
                    if (isPinned(chain.Item2))
                    {
                        int difference = getCount(chain.Item2) - counts.Sum();
                        if (difference != 0)
                        {
                            int free = -1;
                            for (int i = 0; i < counts.Length; i++)
                            {
                                if (isPinned(chain.Item1[i]) || counts[i] + difference < 1) continue;
                                if (free < 0 || counts[i] > counts[free]) free = i;
                            }
                            if (free < 0)
                                throw new CaeException("The edge " + chain.Item2 + " carries " + getCount(chain.Item2) +
                                                       " elements, but the edges " + string.Join(", ",
                                                       chain.Item1.Select(id => "edge " + id)) + " of the source of " +
                                                       revolvedBlock.Block.GetDescription() + " turned onto it carry " +
                                                       counts.Sum() + ", and none of them can be changed.");
                            counts[free] += difference;
                        }
                    }
                    for (int i = 0; i < counts.Length; i++) edgeIdNumOfElements[chain.Item1[i]] = counts[i];
                    edgeIdNumOfElements[chain.Item2] = counts.Sum();
                }
                FreeRevolvedSourcesWithUnequalSides(revolvedBlock, getCount);
            }
            SetPinnedEdgeCounts(edgeIdNumOfElements);
        }
        /// <summary>
        /// The counts of the target edges of the revolved chains left to QuadWild: the sum of the counts on the source
        /// edges turned onto each, in the order the blocks are built, so that a target read as the source of the next
        /// block is counted before that block's chains.
        /// </summary>
        private Dictionary<int, int> GetQuadWildRevolvedTargetCounts(Dictionary<int, int> quadWildEdgeIdNumElements)
        {
            int count;
            Dictionary<int, int> targetEdgeIdNumOfElements = new Dictionary<int, int>();
            foreach (var chain in _quadWildRevolvedChains)
            {
                targetEdgeIdNumOfElements[chain.Item2] = chain.Item1.Sum(id =>
                    quadWildEdgeIdNumElements != null && quadWildEdgeIdNumElements.TryGetValue(id, out count) ? count :
                    targetEdgeIdNumOfElements.TryGetValue(id, out count) ? count :
                    Math.Max(1, SweepWallTopology.GetElementCount(id)));
            }
            return targetEdgeIdNumOfElements;
        }
        /// <summary>
        /// Pins the target edges of the revolved chains left to QuadWild where the rounds of QuadWild did not, which is
        /// when no QuadWild group was meshed and the sources are meshed by gmsh.
        /// </summary>
        private void PinQuadWildRevolvedTargets()
        {
            if (_quadWildRevolvedChains.All(chain => _gmshData.EdgeIdNumElements.ContainsKey(chain.Item2))) return;
            //
            GenerateMesh(1);
            SetPinnedEdgeCounts(GetQuadWildRevolvedTargetCounts(null));
            GenerateMesh(1);
        }
        /// <summary>
        /// Meshes free a four sided source of a revolved block whose opposite sides were given different element
        /// counts, which happens when an edge of it had to take its count from the walls of a block beside it.
        /// </summary>
        private void FreeRevolvedSourcesWithUnequalSides(SweepRevolvedBlock revolvedBlock, Func<int, int> getCount)
        {
            int[] upward;
            int[] edgeIds;
            int[] vertexIds;
            foreach (var surfaceId in revolvedBlock.Block.SourceSurfaceIds)
            {
                if (!_transfiniteSurfaceIds.Contains(surfaceId)) continue;
                Gmsh.Model.GetAdjacencies(2, surfaceId, out upward, out edgeIds);
                edgeIds = edgeIds.Select(Math.Abs).Distinct().ToArray();
                if (edgeIds.Length != 4) continue;
                //
                int[][] edgeVertexIds = new int[4][];
                for (int j = 0; j < 4; j++)
                {
                    Gmsh.Model.GetAdjacencies(1, edgeIds[j], out _, out vertexIds);
                    edgeVertexIds[j] = vertexIds;
                }
                int opposite = Enumerable.Range(1, 3).FirstOrDefault(j => !edgeVertexIds[0].Intersect(edgeVertexIds[j]).Any());
                if (opposite == 0) continue;
                int[] others = Enumerable.Range(1, 3).Where(j => j != opposite).ToArray();
                int[] counts = edgeIds.Select(getCount).ToArray();
                if (counts[0] == counts[opposite] && counts[others[0]] == counts[others[1]]) continue;
                //
                Gmsh.Model.Mesh.RemoveConstraints(new Tuple<int, int>[] { new Tuple<int, int>(2, surfaceId) });
                _transfiniteSurfaceIds.Remove(surfaceId);
                Gmsh.Model.Mesh.SetRecombine(2, surfaceId);
                _writeOutput?.Invoke(NameGmshEntities("Sweep: Surface " + surfaceId + ", a source of " +
                                                      revolvedBlock.Block.GetDescription() + ", was given " + counts[0] +
                                                      " and " + counts[opposite] + " elements on one pair of opposite " +
                                                      "sides and " + counts[others[0]] + " and " + counts[others[1]] +
                                                      " on the other, so it is meshed free rather than as a structured grid."));
            }
        }
        /// <summary>
        /// Checks on the 1D mesh that every arc of a revolved block carries its layer count and every target edge as
        /// many elements as the source edges turned onto it, which the counts pinned on them ask for but the walls of
        /// the other blocks may have changed. A revolved block that does not fit is refused, naming the edges.
        /// </summary>
        private void CheckRevolvedEdgeCounts()
        {
            foreach (var revolvedBlock in _revolvedBlocks)
            {
                foreach (var arc in revolvedBlock.Arcs)
                {
                    int count = SweepWallTopology.GetElementCount(arc.Item1);
                    int expected = GetArcCount(_revolvedLevels[revolvedBlock], _revolvedLayerCounts[revolvedBlock], arc);
                    if (count != expected)
                        throw new CaeException(NameGmshEntities("The edge " + arc.Item1 + " along the revolution of " +
                                               revolvedBlock.Block.GetDescription() + " is meshed with " + count +
                                               " elements, but the layers it spans carry " + expected + "."));
                }
                foreach (var chain in revolvedBlock.TargetEdgeChains)
                {
                    int sum = chain.Item1.Sum(id => SweepWallTopology.GetElementCount(id));
                    int count = SweepWallTopology.GetElementCount(chain.Item2);
                    if (count != sum)
                        throw new CaeException(NameGmshEntities("The edge " + chain.Item2 + " is meshed with " + count +
                                               " elements, but the edges " + string.Join(", ", chain.Item1.Select(id =>
                                               "edge " + id)) + " of the source of " + revolvedBlock.Block.GetDescription() +
                                               " turned onto it carry " + sum + "."));
                }
            }
        }
        /// <summary>
        /// The revolved blocks in groups turned about one axis through one angle, which may share walls and so get
        /// one layer count.
        /// </summary>
        private List<List<SweepRevolvedBlock>> GetRevolvedGroups()
        {
            List<List<SweepRevolvedBlock>> groups = new List<List<SweepRevolvedBlock>>();
            foreach (var revolvedBlock in GetRevolvedBuildOrder())
            {
                List<SweepRevolvedBlock> group = groups.FirstOrDefault(g => AreRevolveAxesEqual(g[0].Block.RevolveAxis,
                                                                                             revolvedBlock.Block.RevolveAxis));
                if (group == null) groups.Add(new List<SweepRevolvedBlock>() { revolvedBlock });
                else group.Add(revolvedBlock);
            }
            return groups;
        }
        private void SetPinnedEdgeCounts(Dictionary<int, int> edgeIdNumOfElements)
        {
            Gmsh.Model.Mesh.Clear();    // must clear the mesh before the constraints are changed
            foreach (var entry in edgeIdNumOfElements)
            {
                _gmshData.EdgeIdNumElements[entry.Key] = entry.Value;
                Gmsh.Model.Mesh.SetTransfiniteCurve(entry.Key, entry.Value + 1);
            }
        }
        /// <summary>
        /// The blocks in the order they are built, which keeps the order they were given in wherever nothing
        /// requires another.
        /// </summary>
        private static List<SweepBlock> GetBuildOrder(List<SweepBlock> blocks)
        {
            if (!blocks.Any(block => block.IsRevolved)) return blocks;
            //
            List<SweepBlock> ordered = new List<SweepBlock>();
            List<SweepBlock> pending = new List<SweepBlock>(blocks);
            while (pending.Count > 0)
            {
                SweepBlock next = pending.FirstOrDefault(block => !pending.Any(other => other != block &&
                                                                                         IsBuiltBefore(other, block)));
                if (next == null)
                    throw new CaeException("The order in which the sweep blocks are built could not be determined.");
                ordered.Add(next);
                pending.Remove(next);
            }
            return ordered;
        }
        private static bool IsBuiltBefore(SweepBlock first, SweepBlock second)
        {
            if (!first.ClosesRing && first.TargetSurfaceIds.Overlaps(second.SourceSurfaceIds)) return true;
            // A revolved block meshes its walls again, which gmsh cannot clear once the volume of a swept block uses
            // them, so a swept block standing on a wall of a revolved block reads it as the revolved block leaves it
            return first.IsRevolved && !second.IsRevolved && (first.WallSurfaceIds.Overlaps(second.WallSurfaceIds) ||
                                                              first.WallSurfaceIds.Overlaps(second.SourceSurfaceIds));
        }
        private List<SweepRevolvedBlock> GetRevolvedBuildOrder()
        {
            List<SweepRevolvedBlock> ordered = new List<SweepRevolvedBlock>();
            List<SweepRevolvedBlock> pending = new List<SweepRevolvedBlock>(_revolvedBlocks);
            while (pending.Count > 0)
            {
                SweepRevolvedBlock next = pending.FirstOrDefault(block => !pending.Any(other => other != block &&
                    other.Block.TargetSurfaceIds.Overlaps(block.Block.SourceSurfaceIds)));
                if (next == null)
                    throw new CaeException("The order in which the revolved sweep blocks are built could not be determined.");
                ordered.Add(next);
                pending.Remove(next);
            }
            return ordered;
        }
        private static bool AreRevolveAxesEqual(double[] axis1, double[] axis2)
        {
            double dot = axis1[3] * axis2[3] + axis1[4] * axis2[4] + axis1[5] * axis2[5];
            if (dot < 1 - 1E-6 || Math.Abs(axis1[6] - axis2[6]) > 1E-3) return false;
            //
            double[] offset = new double[] { axis2[0] - axis1[0], axis2[1] - axis1[1], axis2[2] - axis1[2] };
            double along = offset[0] * axis1[3] + offset[1] * axis1[4] + offset[2] * axis1[5];
            double across2 = offset[0] * offset[0] + offset[1] * offset[1] + offset[2] * offset[2] - along * along;
            return across2 <= 1E-8 * Math.Max(1, GetModelDiagonal() * GetModelDiagonal());
        }
        /// <summary>
        /// Settles the counts of the walls and of the source edges QuadWild meshes, and leaves the curves meshed with
        /// them and the nodes of the source edges where QuadWild put them.
        ///
        /// The counts go round in a loop. The walls are settled first, with every free edge of a QuadWild source
        /// measured as gmsh sizes it; the sources are then triangulated and QuadWild meshes them, keeping the nodes
        /// of the fixed edges and choosing the counts of the free ones; the walls are settled again with those
        /// counts pinned. A run stays valid while every edge of its group carries the count it was meshed with. The
        /// settling may change a fixed edge - the target side of a wall beside a free edge whose count moved - or
        /// override the count of a free edge, and the group is then meshed again, with that free edge fixed at the
        /// count the walls gave it. The loop ends on the first round in which every run is valid. Every round starts
        /// from the pins the sweep was given and the counts QuadWild chose, since the counts a round settles would
        /// otherwise stay behind as pins of the next.
        /// </summary>
        private void MeshQuadWildSourceEdges(SweepMesh sweepMesh, List<SweepBlock> blocks, List<SweepWall> walls,
                                             List<SweepChain> chains, Dictionary<int, int[]> surfaceIdEdgeIds,
                                             List<int> chainBlockIndices)
        {
            if (_gmshData.QuadWildDirectory == null || !Directory.Exists(_gmshData.QuadWildDirectory))
                throw new CaeException("The QuadWild folder was not found: " + _gmshData.QuadWildDirectory);
            string workDirectory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_gmshData.InpFileName)),
                                                "SweepQuadWild");
            Directory.CreateDirectory(workDirectory);
            Action<string> writeOutput = message => _writeOutput?.Invoke(NameGmshEntities(message));
            bool recombine = GetAlgorithmRecombine(sweepMesh) != GmshAlgorithmRecombineEnum.None;
            //
            Dictionary<int, int> pinnedEdgeIdNumElements = new Dictionary<int, int>(_gmshData.EdgeIdNumElements);
            _userPinnedEdgeIds = new HashSet<int>(pinnedEdgeIdNumElements.Keys);
            Dictionary<int, int> quadWildEdgeIdNumElements = new Dictionary<int, int>();
            Dictionary<int, int> directionEdgeIdNumOfElements = null;
            for (int round = 1; ; round++)
            {
                if (round > 1)
                {
                    // The target edges of the revolved chains left to QuadWild take the sums of the counts it chose, read
                    // before the mesh of the round before is cleared
                    Dictionary<int, int> revolvedTargetCounts = GetQuadWildRevolvedTargetCounts(quadWildEdgeIdNumElements);
                    _gmshData.EdgeIdNumElements.Clear();
                    foreach (var entry in pinnedEdgeIdNumElements) _gmshData.EdgeIdNumElements[entry.Key] = entry.Value;
                    foreach (var entry in quadWildEdgeIdNumElements) _gmshData.EdgeIdNumElements[entry.Key] = entry.Value;
                    foreach (var entry in revolvedTargetCounts) _gmshData.EdgeIdNumElements[entry.Key] = entry.Value;
                    Gmsh.Model.Mesh.Clear();
                    foreach (var entry in quadWildEdgeIdNumElements)
                        Gmsh.Model.Mesh.SetTransfiniteCurve(entry.Key, entry.Value + 1);
                    foreach (var entry in revolvedTargetCounts)
                        Gmsh.Model.Mesh.SetTransfiniteCurve(entry.Key, entry.Value + 1);
                }
                // QuadWild chooses no count along the sweep, so the layers of the first round hold for every round.
                // Resolved again, from the 1D mesh the counts of the round before shaped, they came out larger each time
                directionEdgeIdNumOfElements = PrepareWallEdges(walls, chains, chainBlockIndices,
                                                                directionEdgeIdNumOfElements);
                if (round == 1)
                {
                    FreeSourcesWithUnequalSides(blocks, walls, surfaceIdEdgeIds);
                    CheckStructuredSourceCounts(walls);
                    foreach (var wall in walls) Gmsh.Model.Mesh.SetRecombine(2, wall.SurfaceId);
                }
                GenerateMesh(1);
                if (round == 1) _quadWildGroups = GetQuadWildGroups(blocks, walls, pinnedEdgeIdNumElements, recombine,
                                                                    sweepMesh.QuadWildFallbackToGmsh);
                // A run whose counts still hold keeps its nodes, and the walls beside them are matched to them
                HashSet<int> fixedNodeEdgeIds = new HashSet<int>();
                foreach (var group in _quadWildGroups)
                {
                    if (group.Mesh == null) continue;
                    //
                    List<int> changedEdgeIds;
                    if (SweepQuadWildMesher.ApplyEdgeNodes(group, out changedEdgeIds))
                    {
                        fixedNodeEdgeIds.UnionWith(group.EdgeIds);
                        continue;
                    }
                    foreach (var edgeId in changedEdgeIds)
                    {
                        if (!quadWildEdgeIdNumElements.ContainsKey(edgeId)) continue;
                        group.FixedEdgeIds.Add(edgeId);
                        quadWildEdgeIdNumElements[edgeId] = SweepWallTopology.GetElementCount(edgeId);
                    }
                    writeOutput("Sweep: the side surfaces changed the element count of " +
                                String.Join(", ", changedEdgeIds.Select(id => "Edge " + id)) + ", so QuadWild meshes " +
                                group.GetDescription() + " again.");
                    group.Mesh = null;
                }
                MatchOppositeSideSpacing(walls, fixedNodeEdgeIds);
                //
                List<SweepQuadWildGroup> groupsToMesh = _quadWildGroups.Where(group => group.Mesh == null).ToList();
                if (groupsToMesh.Count == 0) break;
                if (round == _maxQuadWildRounds)
                    throw new CaeException("The element counts of the sweep side surfaces and of the source surfaces " +
                                           "QuadWild meshes did not settle in " + _maxQuadWildRounds + " rounds.");
                // The triangulation QuadWild starts from
                GenerateMesh(2);
                foreach (var group in groupsToMesh)
                {
                    // A group QuadWild cannot mesh, or meshes without following its edges - a thin wedge between a
                    // feature line and the boundary meeting at a small angle is one - is left to gmsh, as a source is
                    // without QuadWild. Its surfaces touch no other group, so no other run depends on its edges
                    try
                    {
                        group.Mesh = SweepQuadWildMesher.Mesh(group, sweepMesh, _gmshData.QuadWildDirectory,
                                                              workDirectory, writeOutput, _gmshData.TransfiniteFaces,
                                                              sweepMesh.TransfiniteThreeSided ==
                                                              TransfiniteThreeSidedEnum.Polar ?
                                                              GetPolarCornerIndex : (Func<TransfiniteFace, int>)null);
                    }
                    catch (CaeException ex)
                    {
                        if (!sweepMesh.QuadWildFallbackToGmsh)
                            throw new CaeException("Sweep: " + ex.Message + " QuadWild failed to mesh " +
                                                   group.GetDescription() + " and the fallback to gmsh is turned off.");
                        writeOutput("Sweep: " + ex.Message + " Gmsh meshes " + group.GetDescription() + " instead of " +
                                    "QuadWild.");
                        _quadWildGroups.Remove(group);
                        _quadWildSourceIds.ExceptWith(group.SurfaceIds);
                        foreach (var surfaceId in group.SurfaceIds)
                        {
                            if (recombine) Gmsh.Model.Mesh.SetRecombine(2, surfaceId);
                        }
                        foreach (var edgeId in group.EdgeIds) quadWildEdgeIdNumElements.Remove(edgeId);
                        continue;
                    }
                    foreach (var edgeId in group.FreeEdgeIds)
                        quadWildEdgeIdNumElements[edgeId] = group.Mesh.GetNumOfElements(edgeId);
                }
            }
        }
        /// <summary>
        /// The edges of the QuadWild sources whose counts QuadWild may not choose, whatever the surfaces around them:
        /// the pins, the layer edges, the imprint pairs and every wall side they set, the target sides of the walls,
        /// and the runs the walls join through more than one free edge. An edge that bounds a surface which is neither
        /// a QuadWild source nor a wall is fixed as well, which IsQuadWildEdgeFixed adds.
        /// </summary>
        private HashSet<int> GetAlwaysFixedQuadWildEdgeIds(List<SweepBlock> blocks, List<SweepWall> walls,
                                                           Dictionary<int, int> pinnedEdgeIdNumElements)
        {
            HashSet<int> wallSurfaceIds = new HashSet<int>(walls.Select(wall => wall.SurfaceId));
            // Counts no wall derives from another: the pins, the layers and the imprint pairs. A wall's side is set by
            // them when the other side is, so they spread over the walls; the sides no wall derives from them are
            // derived from a source side, and are fixed for QuadWild as target sides, but not in turn
            HashSet<int> setEdgeIds = new HashSet<int>(pinnedEdgeIdNumElements.Keys);
            foreach (var wall in walls) setEdgeIds.UnionWith(wall.DirectionEdgeIds);
            foreach (var block in blocks)
            {
                if (block.ImprintEdgeCopyIds == null) continue;
                foreach (var entry in block.ImprintEdgeCopyIds)
                {
                    setEdgeIds.Add(entry.Key);
                    setEdgeIds.Add(entry.Value);
                }
            }
            bool added = true;
            while (added)
            {
                added = false;
                foreach (var wall in walls)
                {
                    if (wall.SourceEdgeIds.Length == 0 || wall.TargetEdgeIds.Length == 0) continue;
                    if (wall.TargetEdgeIds.All(setEdgeIds.Contains))
                        foreach (var edgeId in wall.SourceEdgeIds) added |= setEdgeIds.Add(edgeId);
                    if (wall.SourceEdgeIds.All(setEdgeIds.Contains))
                        foreach (var edgeId in wall.TargetEdgeIds) added |= setEdgeIds.Add(edgeId);
                }
            }
            HashSet<int> alwaysFixedEdgeIds = new HashSet<int>(setEdgeIds);
            foreach (var wall in walls) alwaysFixedEdgeIds.UnionWith(wall.TargetEdgeIds);
            // A wall with one edge on each side carries one count across, so the walls join edges into runs that carry
            // a single count. A run through two free edges of QuadWild sources - the ends of two cells meeting, over
            // the walls of the cells between, on one edge of the part beside - would have QuadWild choose each of them
            // on its own, and counts no wall can take both of. The edges of such a run keep the count the walls settle.
            // A wall whose two sides are split at corresponding places carries each piece's count to the piece
            // opposite it, and two opposite edges of a source or a target face, both on the sides of walls, are brought
            // to one count as well, so both join the runs too. Left out, a wall split in two on both sides was fed from
            // two QuadWild sources through the face at its far end: QuadWild chose them apart, the face then held the
            // far piece to the other source's count, and every grid line of the wall leaned from one split to the other
            int[] orderedSourceEdgeIds;
            int[] orderedTargetEdgeIds;
            HashSet<int> crossSideEdgeIds = new HashSet<int>();
            Dictionary<int, int> runParent = new Dictionary<int, int>();
            foreach (var wall in walls)
            {
                crossSideEdgeIds.UnionWith(wall.SourceEdgeIds);
                crossSideEdgeIds.UnionWith(wall.TargetEdgeIds);
                if (wall.SourceEdgeIds.Length == 1 && wall.TargetEdgeIds.Length == 1)
                    Unite(runParent, wall.SourceEdgeIds[0], wall.TargetEdgeIds[0]);
                else if (wall.SourceEdgeIds.Length > 1 &&
                         SweepWallTopology.OrderWallSides(wall, out orderedSourceEdgeIds, out orderedTargetEdgeIds))
                {
                    for (int i = 0; i < orderedSourceEdgeIds.Length; i++)
                        Unite(runParent, orderedSourceEdgeIds[i], orderedTargetEdgeIds[i]);
                }
            }
            int[] adjacentFaceIds;
            int[] adjacentVertexIds;
            foreach (var edgeId in crossSideEdgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out adjacentFaceIds, out adjacentVertexIds);
                foreach (var faceId in adjacentFaceIds)
                {
                    int oppositeEdgeId;
                    if (wallSurfaceIds.Contains(faceId) || _quadWildSourceIds.Contains(faceId)) continue;
                    if (TryGetOppositeEdgeId(edgeId, faceId, adjacentVertexIds, out oppositeEdgeId) &&
                        crossSideEdgeIds.Contains(oppositeEdgeId))
                        Unite(runParent, edgeId, oppositeEdgeId);
                }
            }
            int[] surfaceEdgeIds;
            HashSet<int> quadWildEdgeIds = new HashSet<int>();
            foreach (var surfaceId in _quadWildSourceIds)
            {
                Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out surfaceEdgeIds);
                quadWildEdgeIds.UnionWith(surfaceEdgeIds);
            }
            foreach (var run in runParent.Keys.ToArray().GroupBy(id => Find(runParent, id)))
            {
                if (run.Count(id => quadWildEdgeIds.Contains(id) && !alwaysFixedEdgeIds.Contains(id)) > 1)
                    alwaysFixedEdgeIds.UnionWith(run);
            }
            // An edge splitting a target and the edge of the source below it that no pin and no wall gives a count take the
            // count of the edge opposite them in their face, for the face to be a grid. Chosen by QuadWild, that edge
            // moved the split every round, QuadWild chose it again for the split's new count, and the rounds never settled
            HashSet<int> wallSideEdgeIds = new HashSet<int>();
            foreach (var wall in walls)
            {
                wallSideEdgeIds.UnionWith(wall.SourceEdgeIds);
                wallSideEdgeIds.UnionWith(wall.TargetEdgeIds);
                wallSideEdgeIds.UnionWith(wall.DirectionEdgeIds);
            }
            foreach (var block in blocks)
            {
                if (block.ImprintEdgeCopyIds == null) continue;
                foreach (var entry in block.ImprintEdgeCopyIds)
                {
                    int[] pairEdgeIds = new int[] { entry.Key, entry.Value };
                    if (pairEdgeIds.Any(id => pinnedEdgeIdNumElements.ContainsKey(id) || wallSideEdgeIds.Contains(id)))
                        continue;
                    foreach (var pairEdgeId in pairEdgeIds)
                    {
                        Gmsh.Model.GetAdjacencies(1, pairEdgeId, out adjacentFaceIds, out adjacentVertexIds);
                        foreach (var faceId in adjacentFaceIds)
                        {
                            int oppositeEdgeId;
                            if (TryGetOppositeEdgeId(pairEdgeId, faceId, adjacentVertexIds, out oppositeEdgeId))
                                alwaysFixedEdgeIds.Add(oppositeEdgeId);
                        }
                    }
                }
            }
            // A free edge a source whose every edge is fixed is fed from - through the walls of the blocks between, or
            // across a transfinite source - would have QuadWild choose a count that runs on to that source: QuadWild
            // chose 26 where the walls had measured 3, and the source the counts had been evened out for was odd again
            // in the next round. Such an edge keeps the count the walls settle, and the sources it fixes in turn are
            // followed back as well
            HashSet<int> quadWildEdgeIdsOfSources = new HashSet<int>();
            Dictionary<int, int[]> quadWildSourceEdgeIds = new Dictionary<int, int[]>();
            foreach (var surfaceId in _quadWildSourceIds)
            {
                Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out surfaceEdgeIds);
                quadWildSourceEdgeIds[surfaceId] = surfaceEdgeIds.Select(id => Math.Abs(id)).ToArray();
                quadWildEdgeIdsOfSources.UnionWith(quadWildSourceEdgeIds[surfaceId]);
            }
            HashSet<int> targetEdgeIdsOfWalls;
            Dictionary<int, HashSet<int>> edgeIdFeedingEdgeIds =
                GetFeedingEdgeIds(walls, GetTransfiniteSourceTiedEdgeGroups(walls), out targetEdgeIdsOfWalls);
            HashSet<int> followedSourceIds = new HashSet<int>();
            bool fixedMore = true;
            while (fixedMore)
            {
                fixedMore = false;
                foreach (var entry in quadWildSourceEdgeIds)
                {
                    if (followedSourceIds.Contains(entry.Key)) continue;
                    if (!entry.Value.All(id => IsQuadWildEdgeFixed(id, alwaysFixedEdgeIds, wallSurfaceIds))) continue;
                    followedSourceIds.Add(entry.Key);
                    //
                    HashSet<int> feeding;
                    HashSet<int> visited = new HashSet<int>(entry.Value);
                    Queue<int> queue = new Queue<int>(entry.Value);
                    while (queue.Count > 0)
                    {
                        int edgeId = queue.Dequeue();
                        if (quadWildEdgeIdsOfSources.Contains(edgeId) && alwaysFixedEdgeIds.Add(edgeId)) fixedMore = true;
                        if (!edgeIdFeedingEdgeIds.TryGetValue(edgeId, out feeding)) continue;
                        foreach (var feedingEdgeId in feeding)
                        {
                            if (visited.Add(feedingEdgeId)) queue.Enqueue(feedingEdgeId);
                        }
                    }
                }
            }
            return alwaysFixedEdgeIds;
        }
        /// <summary>
        /// Whether the edge carries a count QuadWild chose in an earlier round, rather than one the user set.
        /// </summary>
        private bool IsQuadWildChosenCount(int edgeId)
        {
            return _userPinnedEdgeIds != null && !_userPinnedEdgeIds.Contains(edgeId) &&
                   _gmshData.EdgeIdNumElements.ContainsKey(edgeId);
        }
        private bool IsQuadWildEdgeFixed(int edgeId, HashSet<int> alwaysFixedEdgeIds, HashSet<int> wallSurfaceIds)
        {
            if (alwaysFixedEdgeIds.Contains(edgeId)) return true;
            //
            int[] faceIds;
            Gmsh.Model.GetAdjacencies(1, edgeId, out faceIds, out _);
            // A wall of a revolved block is built by turning the source, so it follows the counts QuadWild chooses
            return faceIds.Any(id => !_quadWildSourceIds.Contains(id) && !wallSurfaceIds.Contains(id) &&
                                     !_revolvedBlocks.Any(revolvedBlock => revolvedBlock.Block.WallSurfaceIds.Contains(id)));
        }
        /// <summary>
        /// The QuadWild sources in groups of surfaces that touch along an edge. An edge is fixed when the user pinned
        /// its count, when it follows the sweep or lies on the target side of a wall, when it is one of a pair of
        /// imprint edges, when it bounds a surface that is neither a QuadWild source nor a wall - another part, a
        /// target, or a source left to gmsh - or when more than two sources meet on it - two cells swept away from
        /// the surface they share, each from its own surface beside it - since one QuadWild run meshes a surface
        /// that has at most two sides at an edge; every other edge is free, and only a free edge or a fixed edge
        /// of two sources joins its surfaces into one group. A surface whose every edge is fixed needs an
        /// even number of elements around it, since every quadrilateral has four sides, so one with an odd number
        /// is left to gmsh, as a source is without QuadWild, and the groups are formed again without it.
        /// </summary>
        private List<SweepQuadWildGroup> GetQuadWildGroups(List<SweepBlock> blocks, List<SweepWall> walls,
                                                           Dictionary<int, int> pinnedEdgeIdNumElements, bool recombine,
                                                           bool fallbackToGmsh)
        {
            HashSet<int> wallSurfaceIds = new HashSet<int>(walls.Select(wall => wall.SurfaceId));
            HashSet<int> alwaysFixedEdgeIds = GetAlwaysFixedQuadWildEdgeIds(blocks, walls, pinnedEdgeIdNumElements);
            //
            int[] edgeIds;
            int[] faceIds;
            int[] vertexIds;
            while (true)
            {
                Dictionary<int, int[]> surfaceIdEdgeIds = new Dictionary<int, int[]>();
                Dictionary<int, int> edgeIdNumOfSources = new Dictionary<int, int>();
                HashSet<int> fixedEdgeIds = new HashSet<int>();
                foreach (var surfaceId in _quadWildSourceIds.OrderBy(id => id))
                {
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                    surfaceIdEdgeIds[surfaceId] = edgeIds;
                    foreach (var edgeId in edgeIds)
                    {
                        int numOfSources;
                        edgeIdNumOfSources.TryGetValue(edgeId, out numOfSources);
                        edgeIdNumOfSources[edgeId] = numOfSources + 1;
                    }
                }
                foreach (var entry in surfaceIdEdgeIds)
                {
                    foreach (var edgeId in entry.Value)
                    {
                        if (edgeIdNumOfSources[edgeId] > 2 ||
                            IsQuadWildEdgeFixed(edgeId, alwaysFixedEdgeIds, wallSurfaceIds)) fixedEdgeIds.Add(edgeId);
                    }
                }
                //
                int oddSurfaceId = 0;
                int numOfElements = 0;
                foreach (var entry in surfaceIdEdgeIds)
                {
                    if (!entry.Value.All(fixedEdgeIds.Contains)) continue;
                    numOfElements = entry.Value.Sum(id => SweepWallTopology.GetElementCount(id));
                    if (numOfElements % 2 == 0) continue;
                    oddSurfaceId = entry.Key;
                    break;
                }
                if (oddSurfaceId != 0)
                {
                    if (!fallbackToGmsh)
                        throw new CaeException("Sweep: every edge of Surface " + oddSurfaceId + " is fixed and they " +
                                               "carry " + numOfElements + " elements together, an odd number no " +
                                               "quadrilateral mesh can have, and the fallback to gmsh is turned off.");
                    _quadWildSourceIds.Remove(oddSurfaceId);
                    if (recombine) Gmsh.Model.Mesh.SetRecombine(2, oddSurfaceId);
                    _writeOutput?.Invoke(NameGmshEntities("Sweep: every edge of Surface " + oddSurfaceId + " is fixed " +
                                                          "and they carry " + numOfElements + " elements together, an " +
                                                          "odd number no quadrilateral mesh can have, so the surface " +
                                                          "is meshed with gmsh instead of QuadWild."));
                    continue;
                }
                // Surfaces sharing an edge no third source meets on are meshed together
                Dictionary<int, int> parent = new Dictionary<int, int>();
                Dictionary<int, int> edgeIdSurfaceId = new Dictionary<int, int>();
                foreach (var entry in surfaceIdEdgeIds)
                {
                    Find(parent, entry.Key);
                    foreach (var edgeId in entry.Value)
                    {
                        if (edgeIdNumOfSources[edgeId] > 2) continue;
                        int otherSurfaceId;
                        if (edgeIdSurfaceId.TryGetValue(edgeId, out otherSurfaceId)) Unite(parent, entry.Key, otherSurfaceId);
                        else edgeIdSurfaceId[edgeId] = entry.Key;
                    }
                }
                List<SweepQuadWildGroup> groups = new List<SweepQuadWildGroup>();
                foreach (var surfaceIds in surfaceIdEdgeIds.Keys.GroupBy(id => Find(parent, id))
                                                                .Select(group => group.OrderBy(id => id).ToArray())
                                                                .OrderBy(ids => ids[0]))
                {
                    SortedSet<int> groupEdgeIds = new SortedSet<int>();
                    foreach (var surfaceId in surfaceIds) groupEdgeIds.UnionWith(surfaceIdEdgeIds[surfaceId]);
                    SortedSet<int> groupVertexIds = new SortedSet<int>();
                    foreach (var edgeId in groupEdgeIds)
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                        groupVertexIds.UnionWith(vertexIds);
                    }
                    groups.Add(new SweepQuadWildGroup(groups.Count + 1, surfaceIds, groupEdgeIds.ToArray(),
                                                      groupVertexIds.ToArray(),
                                                      new HashSet<int>(groupEdgeIds.Where(fixedEdgeIds.Contains))));
                }
                return groups;
            }
        }
        /// <summary>
        /// Matches the node spacing across the four-sided and submapped sources of the blocks, whose edges are meshed,
        /// as GmshShellSideSpacing matches it across shell faces, so that a submapped source whose boundary nodes face
        /// each other takes a right-angled grid. The walls take part by their source and target sides and carry the
        /// spacing along the sweep, through the sources of the blocks above; a wall closed along a seam and one whose
        /// sides are no chains between two vertices keep their edges, as a ring, lens or three-sided source does. The
        /// targets follow. Returns the edges of the chains that moved, which MatchOppositeSideSpacing leaves, or null.
        /// </summary>
        private HashSet<int> MatchSourceSpacing(List<SweepBlock> blocks, List<SweepWall> walls,
                                                HashSet<int> targetSurfaceIds)
        {
            if (!_isOCC) return null;
            HashSet<int> sourceSurfaceIds = new HashSet<int>(blocks.SelectMany(block => block.SourceSurfaceIds));
            // As on a shell, a submapped source whose turns were found by search keeps the spacing of its edges
            SubmapFace[] submapSources =
                _sources.Submaps.Values.Where(face => !_sources.FallbackLenses.ContainsKey(face.FaceId) &&
                                                      !face.HasSearchedTurns).ToArray();
            TransfiniteFace[] sourceFaces = (_gmshData.TransfiniteFaces ?? new TransfiniteFace[0])
                .Where(face => face.NumberOfSides == 4 && sourceSurfaceIds.Contains(face.FaceId) &&
                               _transfiniteSurfaceIds.Contains(face.FaceId)).ToArray();
            if (submapSources.Length == 0 && sourceFaces.Length == 0) return null;
            //
            List<GmshShellSpacingPatch> wallPatches = new List<GmshShellSpacingPatch>();
            HashSet<int> transfiniteSurfaceIds = new HashSet<int>(sourceFaces.Select(face => face.FaceId));
            foreach (var wall in walls)
            {
                wallPatches.AddRange(GetWallSpacingPatches(wall));
                transfiniteSurfaceIds.Add(wall.SurfaceId);
            }
            HashSet<int> followingSurfaceIds =
                new HashSet<int>(targetSurfaceIds.Where(id => !sourceSurfaceIds.Contains(id)));
            HashSet<int> fixedSurfaceIds = new HashSet<int>(sourceSurfaceIds.Concat(targetSurfaceIds)
                .Where(id => !followingSurfaceIds.Contains(id) && !transfiniteSurfaceIds.Contains(id)));
            Func<int, double> getSurfaceArea = surfaceId =>
            {
                double area;
                Gmsh.Model.OCC.GetMass(2, surfaceId, out area);
                return area;
            };
            HashSet<int> matchedEdgeIds = new HashSet<int>();
            GmshShellSideSpacing.MatchSweepSources(sourceFaces, submapSources, wallPatches, transfiniteSurfaceIds,
                                                   fixedSurfaceIds, followingSurfaceIds, getSurfaceArea,
                                                   matchedEdgeIds,
                                                   _mirrorPlanes.Count > 0 ? _mirrorPlanes[0].Splits : null);
            return matchedEdgeIds.Count > 0 ? matchedEdgeIds : null;
        }
        /// <summary>
        /// The source and the target side of a wall for the spacing chains of the sources, the target side running
        /// back from the vertex the edges along the sweep join to the end of the source side. None for a wall whose
        /// edges along the sweep are not two chains, or whose sides are no chains between two vertices.
        /// Sides of as many edges, each meshed with as many nodes as the edge across from it, are paired edge by edge,
        /// as the grid of the wall pairs their nodes: two sides of a different shape, as a fillet of one radius on the
        /// source side and of another on the target side makes them, are not alike as a whole, and the wall would be
        /// left out of the chains, holding the edges of its source side as they were meshed.
        /// </summary>
        private static List<GmshShellSpacingPatch> GetWallSpacingPatches(SweepWall wall)
        {
            List<GmshShellSpacingPatch> patches = new List<GmshShellSpacingPatch>();
            int[][] sideEdgeIds;
            int[][] sideVertexIds;
            if (!TryGetWallSpacingSides(wall, out sideEdgeIds, out sideVertexIds)) return patches;
            int[] sourceEdgeIds = sideEdgeIds[0];
            int[] targetEdgeIds = sideEdgeIds[1];
            int numOfEdges = sourceEdgeIds.Length;
            int[] sourceVertexIds = GetChainVertexIds(sourceEdgeIds, sideVertexIds[0][0]);
            int[] targetVertexIds = GetChainVertexIds(targetEdgeIds, sideVertexIds[1][0]);
            IntPtr[] sourceTags;
            IntPtr[] targetTags;
            bool byEdge = numOfEdges > 1 && targetEdgeIds.Length == numOfEdges;
            for (int k = 0; byEdge && k < numOfEdges; k++)
            {
                Gmsh.Model.Mesh.GetNodes(out sourceTags, out _, 1, sourceEdgeIds[k], false, false);
                Gmsh.Model.Mesh.GetNodes(out targetTags, out _, 1, targetEdgeIds[numOfEdges - 1 - k], false, false);
                byEdge = sourceTags.Length == targetTags.Length;
            }
            if (!byEdge)
            {
                patches.Add(new GmshShellSpacingPatch(wall.SurfaceId, sideEdgeIds, sideVertexIds, false));
                return patches;
            }
            for (int k = 0; k < numOfEdges; k++)
            {
                int across = numOfEdges - 1 - k;
                patches.Add(new GmshShellSpacingPatch(wall.SurfaceId,
                    new int[][] { new int[] { sourceEdgeIds[k] }, new int[] { targetEdgeIds[across] } },
                    new int[][] { new int[] { sourceVertexIds[k], sourceVertexIds[k + 1] },
                                  new int[] { targetVertexIds[across], targetVertexIds[across + 1] } }, true));
            }
            return patches;
        }
        /// <summary>
        /// The vertices of an ordered chain of edges, from its first vertex on.
        /// </summary>
        private static int[] GetChainVertexIds(int[] orderedEdgeIds, int firstVertexId)
        {
            int[] vertexIds;
            int[] chainVertexIds = new int[orderedEdgeIds.Length + 1];
            chainVertexIds[0] = firstVertexId;
            for (int k = 0; k < orderedEdgeIds.Length; k++)
            {
                Gmsh.Model.GetAdjacencies(1, orderedEdgeIds[k], out _, out vertexIds);
                chainVertexIds[k + 1] = vertexIds[0] == chainVertexIds[k] ? vertexIds[1] : vertexIds[0];
            }
            return chainVertexIds;
        }
        private static bool TryGetWallSpacingSides(SweepWall wall, out int[][] sideEdgeIds, out int[][] sideVertexIds)
        {
            sideEdgeIds = null;
            sideVertexIds = null;
            List<int[]> directionSides = GetEdgeChains(wall.DirectionEdgeIds);
            if (directionSides.Count != 2) return false;
            int[] sourceEdgeIds;
            int[] sourceVertexIds;
            int[] targetEdgeIds;
            int[] targetVertexIds;
            int[] directionVertexIds;
            if (!TryOrderEdgeChain(wall.SourceEdgeIds, out sourceEdgeIds, out sourceVertexIds) ||
                !TryOrderEdgeChain(wall.TargetEdgeIds, out targetEdgeIds, out targetVertexIds)) return false;
            int facingVertexId = 0;
            foreach (var directionSide in directionSides)
            {
                if (!TryOrderEdgeChain(directionSide, out _, out directionVertexIds)) return false;
                if (directionVertexIds[0] == sourceVertexIds[1]) facingVertexId = directionVertexIds[1];
                else if (directionVertexIds[1] == sourceVertexIds[1]) facingVertexId = directionVertexIds[0];
            }
            if (facingVertexId == targetVertexIds[1])
            {
                Array.Reverse(targetEdgeIds);
                Array.Reverse(targetVertexIds);
            }
            else if (facingVertexId != targetVertexIds[0]) return false;
            sideEdgeIds = new int[][] { sourceEdgeIds, targetEdgeIds };
            sideVertexIds = new int[][] { sourceVertexIds, targetVertexIds };
            return true;
        }
        /// <summary>
        /// The edges in the order they follow each other from one end vertex of their chain to the other, with the two
        /// end vertices. False when the edges are no single open chain.
        /// </summary>
        private static bool TryOrderEdgeChain(int[] edgeIds, out int[] orderedEdgeIds, out int[] endVertexIds)
        {
            orderedEdgeIds = null;
            endVertexIds = null;
            int[] vertexIds;
            Dictionary<int, int[]> edgeIdVertexIds = new Dictionary<int, int[]>();
            Dictionary<int, List<int>> vertexIdEdgeIds = new Dictionary<int, List<int>>();
            foreach (var edgeId in edgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                if (vertexIds.Length != 2 || vertexIds[0] == vertexIds[1] || edgeIdVertexIds.ContainsKey(edgeId))
                    return false;
                edgeIdVertexIds.Add(edgeId, vertexIds);
                foreach (var vertexId in vertexIds)
                {
                    if (!vertexIdEdgeIds.ContainsKey(vertexId)) vertexIdEdgeIds.Add(vertexId, new List<int>());
                    vertexIdEdgeIds[vertexId].Add(edgeId);
                }
            }
            int[] ends = vertexIdEdgeIds.Where(entry => entry.Value.Count == 1).Select(entry => entry.Key)
                                        .OrderBy(id => id).ToArray();
            if (ends.Length != 2 || vertexIdEdgeIds.Values.Any(ids => ids.Count > 2)) return false;
            //
            orderedEdgeIds = new int[edgeIds.Length];
            int currentVertexId = ends[0];
            int previousEdgeId = 0;
            for (int i = 0; i < orderedEdgeIds.Length; i++)
            {
                List<int> nextEdgeIds = vertexIdEdgeIds[currentVertexId].Where(id => id != previousEdgeId).ToList();
                if (nextEdgeIds.Count != 1) return false;
                previousEdgeId = nextEdgeIds[0];
                orderedEdgeIds[i] = previousEdgeId;
                vertexIds = edgeIdVertexIds[previousEdgeId];
                currentVertexId = vertexIds[0] == currentVertexId ? vertexIds[1] : vertexIds[0];
            }
            if (currentVertexId != ends[1]) return false;
            endVertexIds = ends;
            return true;
        }
        /// <summary>
        /// Places the nodes of the two opposite sides of every wall across from each other. A wall is meshed as a
        /// structured grid, which joins the k-th node of one side to the k-th node of the other, but the two
        /// sides are meshed as curves of their own: a side of several edges carries the density of each of them -
        /// a strip of a neighbouring part a fraction of a millimetre wide keeps the two elements its own walls
        /// need - while a side of one edge spreads the same number of nodes evenly. Past such an edge every grid
        /// line of the wall then leans over by the elements it is ahead, the face beside the wall follows the lean,
        /// and it folds against a hole whose own walls are straight. Both sides are treated alike: a node that
        /// cannot move - a vertex, or a node of an edge another wall uses as well - fixes the position of its
        /// partner on the other side, less the mismatch two fixed partners leave, which is spread evenly between
        /// such pairs. The source and target sides are matched, and so are the two sides along the sweep, but
        /// only on a wall whose one side is the other moved. The edges that split a source and a target inside their
        /// boundaries alike (SweepBlock.ImprintEdgeCopyIds) are matched in the same way.
        /// </summary>
        private void MatchOppositeSideSpacing(List<SweepWall> walls, HashSet<int> fixedEdgeIds)
        {
            int count;
            Dictionary<int, int> edgeIdNumOfUses = new Dictionary<int, int>();
            foreach (var wall in walls)
            {
                foreach (var edgeId in wall.SourceEdgeIds.Concat(wall.TargetEdgeIds).Concat(wall.DirectionEdgeIds))
                {
                    edgeIdNumOfUses.TryGetValue(edgeId, out count);
                    edgeIdNumOfUses[edgeId] = count + 1;
                }
            }
            // The two cross-sweep sides of a wall are matched only where they lie on the source and on the target
            // of a block. A body whose walls stand in rings - a bar cut by the plates it runs through - has walls
            // whose sides are the boundaries between the rings, and the layers of the whole block are placed from
            // its source to its target: matching the last ring's end to the ring boundary above it, rather than to
            // the source, skews every ring in between
            int[] edgeIds;
            HashSet<int> sourceEdgeIds = new HashSet<int>();
            HashSet<int> targetEdgeIds = new HashSet<int>();
            if (_sweepBlocks != null)
            {
                foreach (var block in _sweepBlocks)
                {
                    foreach (var surfaceId in block.SourceSurfaceIds)
                    {
                        Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                        sourceEdgeIds.UnionWith(edgeIds);
                    }
                    foreach (var surfaceId in block.TargetSurfaceIds)
                    {
                        Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                        targetEdgeIds.UnionWith(edgeIds);
                    }
                }
            }
            //
            foreach (var wall in walls)
            {
                if (wall.SourceEdgeIds.All(sourceEdgeIds.Contains) && wall.TargetEdgeIds.All(targetEdgeIds.Contains))
                    MatchSideSpacing(wall.SourceEdgeIds, wall.TargetEdgeIds, true, edgeIdNumOfUses, fixedEdgeIds);
                List<int[]> directionSides = GetEdgeChains(wall.DirectionEdgeIds);
                if (directionSides.Count == 2)
                    MatchSideSpacing(directionSides[0], directionSides[1], false, edgeIdNumOfUses, fixedEdgeIds);
            }
            // An edge that splits the target inside its boundary and the edge of the source it is paired with bound no
            // wall of their block, and their nodes are the two ends of sweep lines all the same: they are matched as
            // the two sides of a wall are, an edge a wall uses as well keeping its nodes
            if (_sweepBlocks == null) return;
            foreach (var block in _sweepBlocks)
            {
                if (block.ImprintEdgeCopyIds == null) continue;
                foreach (var entry in block.ImprintEdgeCopyIds)
                {
                    Dictionary<int, int> pairNumOfUses = new Dictionary<int, int>();
                    foreach (var edgeId in new int[] { entry.Value, entry.Key })
                        pairNumOfUses[edgeId] = edgeIdNumOfUses.TryGetValue(edgeId, out count) ? count + 1 : 1;
                    MatchSideSpacing(new int[] { entry.Value }, new int[] { entry.Key }, true, pairNumOfUses,
                                     fixedEdgeIds);
                }
            }
        }
        /// <summary>
        /// Whether the second side is the first one moved - both ends moved the same way - and whether it runs the
        /// way the first does. Only a wall whose one side is the other moved has a grid whose lines can all run
        /// straight across. A tapering wall, whose one end leans along a chamfer while the other stands upright, has
        /// none, and the even spacing gmsh gives its sides was measured to sweep better than one that follows the
        /// fractions of the other side.
        /// </summary>
        internal static bool IsTranslatedSide(double[] firstStart, double[] firstEnd, double[] secondStart,
                                              double[] secondEnd, out bool sameDirection)
        {
            double along = 0;
            double reversed = 0;
            for (int i = 0; i < 3; i++)
            {
                double d1 = firstEnd[i] - firstStart[i];
                double d2 = secondEnd[i] - secondStart[i];
                along += Math.Pow(d1 - d2, 2);
                reversed += Math.Pow(d1 + d2, 2);
            }
            sameDirection = along <= reversed;
            double[] startOffset = new double[3];
            double[] endOffset = new double[3];
            for (int i = 0; i < 3; i++)
            {
                startOffset[i] = (sameDirection ? secondStart[i] : secondEnd[i]) - firstStart[i];
                endOffset[i] = (sameDirection ? secondEnd[i] : secondStart[i]) - firstEnd[i];
            }
            double sideLength = Math.Min(GetDistance(firstStart, firstEnd),
                                         GetDistance(secondStart, secondEnd));
            return !(GetDistance(startOffset, endOffset) > _sideTranslationTolerance * sideLength);
        }
        private static void MatchSideSpacing(int[] edgeIds1, int[] edgeIds2, bool firstIsSource,
                                             Dictionary<int, int> edgeIdNumOfUses, HashSet<int> fixedEdgeIds)
        {
            Func<int, bool> isMovable = id => edgeIdNumOfUses[id] == 1 &&
                                            (fixedEdgeIds == null || !fixedEdgeIds.Contains(id));
            if (!edgeIds1.Concat(edgeIds2).Any(isMovable)) return;
            SweepSideNodes side1 = SweepSideNodes.Create(edgeIds1);
            SweepSideNodes side2 = SweepSideNodes.Create(edgeIds2);
            if (side1 == null || side2 == null || side1.NumOfNodes != side2.NumOfNodes) return;
            int numOfNodes = side1.NumOfNodes;
            if (!IsTranslatedSide(side1.StartPoint, side1.EndPoint, side2.StartPoint, side2.EndPoint,
                                  out bool sameDirection)) return;
            Func<int, int> partner = k => sameDirection ? k : numOfNodes - 1 - k;
            Func<int, double> fraction2 = k => sameDirection ? side2.GetFraction(partner(k))
                                                              : 1 - side2.GetFraction(partner(k));
            Func<SweepSideNodes, int, bool> isFixed = (side, k) =>
            {
                int edgeId = side.GetEdgeId(k);
                return edgeId == 0 || !isMovable(edgeId);
            };
            // The mismatch between the two sides is what a node that neither side can move leaves behind: a
            // vertex of one side opposite a node the other side shares with another wall. It is spread evenly
            // over the nodes up to the next such pair, and a node that can move is placed at its partner's
            // position plus the mismatch there. A node moved to lie exactly opposite its partner instead would
            // leave the whole mismatch to the one element next to the fixed pair - a sliver, where the even
            // spacing gmsh had given the side was already the best that could be done
            bool[] fixed1 = new bool[numOfNodes];
            bool[] fixed2 = new bool[numOfNodes];
            List<int> hardAnchors = new List<int>();
            for (int k = 0; k < numOfNodes; k++)
            {
                fixed1[k] = isFixed(side1, k);
                fixed2[k] = isFixed(side2, partner(k));
                if (fixed1[k] && fixed2[k]) hardAnchors.Add(k);
            }
            double[] mismatch = new double[numOfNodes];
            foreach (var k in hardAnchors) mismatch[k] = side1.GetFraction(k) - fraction2(k);
            for (int a = 0; a + 1 < hardAnchors.Count; a++)
            {
                int first = hardAnchors[a];
                int last = hardAnchors[a + 1];
                for (int k = first + 1; k < last; k++)
                {
                    double t = (double)(k - first) / (last - first);
                    mismatch[k] = mismatch[first] + (mismatch[last] - mismatch[first]) * t;
                }
            }
            // Where both nodes of a pair can move they keep a grading. Across the sweep it is the grading of the
            // source side: the source surface is meshed from its boundary nodes, and moving them to suit the
            // target - which is only ever projected onto - was measured to give a source mesh of more and worse
            // elements. The two sides along the sweep share the average of theirs
            // A source node moved opposite a node of the target that cannot move takes its neighbours along: the
            // correction it needs is spread evenly towards the next node that cannot move or is moved itself, so
            // that the source keeps an even spacing instead of one short element beside the moved node
            double[] sourceCorrections = new double[numOfNodes];
            if (firstIsSource)
            {
                List<int> correctionAnchors = new List<int>();
                for (int k = 0; k < numOfNodes; k++)
                {
                    if (fixed1[k]) correctionAnchors.Add(k);
                    else if (fixed2[k])
                    {
                        sourceCorrections[k] = fraction2(k) + mismatch[k] - side1.GetFraction(k);
                        correctionAnchors.Add(k);
                    }
                }
                for (int a = 0; a + 1 < correctionAnchors.Count; a++)
                {
                    int first = correctionAnchors[a];
                    int last = correctionAnchors[a + 1];
                    for (int k = first + 1; k < last; k++)
                    {
                        double t = (double)(k - first) / (last - first);
                        sourceCorrections[k] = sourceCorrections[first] +
                                               (sourceCorrections[last] - sourceCorrections[first]) * t;
                    }
                }
            }
            double[] fractions1 = new double[numOfNodes];
            double[] fractions2 = new double[numOfNodes];
            for (int k = 0; k < numOfNodes; k++)
            {
                double own1 = side1.GetFraction(k);
                double own2 = fraction2(k);
                if (fixed1[k] || fixed2[k])
                {
                    fractions1[k] = fixed1[k] ? own1 : own2 + mismatch[k];
                    fractions2[k] = fixed2[k] ? own2 : own1 - mismatch[k];
                }
                else if (firstIsSource)
                {
                    fractions1[k] = own1 + sourceCorrections[k];
                    fractions2[k] = fractions1[k] - mismatch[k];
                }
                else
                {
                    double average = 0.5 * (own1 + own2);
                    fractions1[k] = average + 0.5 * mismatch[k];
                    fractions2[k] = average - 0.5 * mismatch[k];
                }
            }
            // Each side takes its positions for the nodes it can move, an edge at a time, and keeps its own nodes on
            // an edge the positions would not keep in order inside it
            MoveSideNodes(side1, k => k, k => fractions1[k], fixed1);
            MoveSideNodes(side2, k => partner(k), k => sameDirection ? fractions2[k] : 1 - fractions2[k], fixed2);
        }
        private static void MoveSideNodes(SweepSideNodes side, Func<int, int> nodeIndex, Func<int, double> fraction,
                                          bool[] isFixed)
        {
            int numOfNodes = side.NumOfNodes;
            Dictionary<int, List<Tuple<int, double>>> edgeIdMoves = new Dictionary<int, List<Tuple<int, double>>>();
            for (int k = 0; k < numOfNodes; k++)
            {
                if (isFixed[k]) continue;
                int index = nodeIndex(k);
                int edgeId = side.GetEdgeId(index);
                if (!edgeIdMoves.ContainsKey(edgeId)) edgeIdMoves[edgeId] = new List<Tuple<int, double>>();
                edgeIdMoves[edgeId].Add(new Tuple<int, double>(index, fraction(k)));
            }
            foreach (var moves in edgeIdMoves.Values)
            {
                double start;
                double end;
                side.GetEdgeFractions(moves[0].Item1, out start, out end);
                List<Tuple<int, double>> ordered = moves.OrderBy(move => move.Item1).ToList();
                // The nodes only have to stay in order: spacing as tight as the other side's is what the other side
                // already has
                double minGap = 1E-6 * (end - start);
                bool valid = true;
                double previous = start;
                foreach (var move in ordered)
                {
                    if (move.Item2 - previous < minGap) { valid = false; break; }
                    previous = move.Item2;
                }
                if (!valid || end - previous < minGap) continue;
                // A node already where it should be is not set again, which would only move it by the error of
                // measuring the curve. That error is all the tolerance allows for: a twentieth of an element, as it
                // was, kept the uneven spacing QuadWild gives a source off the target beside it, and every grid line
                // of the wall leaned
                double tolerance = 1E-6 * (end - start);
                foreach (var move in ordered)
                {
                    if (Math.Abs(move.Item2 - side.GetFraction(move.Item1)) > tolerance) side.MoveNode(move.Item1, move.Item2);
                }
            }
        }
        /// <summary>
        /// The edges split into the chains they form, the edges of one chain sharing their vertices.
        /// </summary>
        private static List<int[]> GetEdgeChains(int[] edgeIds)
        {
            int[] vertexIds;
            Dictionary<int, int> parent = new Dictionary<int, int>();
            foreach (var edgeId in edgeIds)
            {
                Find(parent, -edgeId);
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                foreach (var vertexId in vertexIds) Unite(parent, -edgeId, vertexId);
            }
            return edgeIds.GroupBy(id => Find(parent, -id)).Select(group => group.ToArray()).ToList();
        }
        /// <summary>
        /// The sweep blocks of the item, in gmsh numbering. An item saved before the blocks were recorded
        /// carries only its side surfaces and describes a single volume, so that block is rebuilt the way
        /// it used to be: the source from the selection and the target as whatever surfaces are left.
        /// </summary>
        private List<SweepBlock> GetSweepBlocks(SweepMesh sweepMesh, IEnumerable<int> allSurfaceIds)
        {
            List<SweepBlock> blocks = new List<SweepBlock>();
            if (sweepMesh.BlockSourceSurfaceIds != null)
            {
                for (int i = 0; i < sweepMesh.BlockSourceSurfaceIds.Length; i++)
                {
                    SweepBlock block = new SweepBlock(sweepMesh.BlockSourceSurfaceIds[i], sweepMesh.BlockSideSurfaceIds[i],
                                                      sweepMesh.BlockTargetSurfaceIds[i]);
                    if (sweepMesh.BlockRevolveAxes != null && i < sweepMesh.BlockRevolveAxes.Length)
                        block.RevolveAxis = sweepMesh.BlockRevolveAxes[i];
                    blocks.Add(block);
                }
            }
            else
            {
                HashSet<int> sourceSurfaceIds = new HashSet<int>();
                for (int i = 0; i < sweepMesh.CreationIds.Length; i++)
                    sourceSurfaceIds.Add(FeMesh.GetItemIdFromGeometryId(sweepMesh.CreationIds[i]) + 1);
                HashSet<int> sideSurfaceIds = new HashSet<int>();
                if (sweepMesh.BlockSideSurfaceIds != null && sweepMesh.BlockSideSurfaceIds.Length > 0)
                    sideSurfaceIds.UnionWith(sweepMesh.BlockSideSurfaceIds[0]);
                HashSet<int> targetSurfaceIds = new HashSet<int>(allSurfaceIds);
                targetSurfaceIds.ExceptWith(sourceSurfaceIds);
                targetSurfaceIds.ExceptWith(sideSurfaceIds);
                blocks.Add(new SweepBlock(sourceSurfaceIds, sideSurfaceIds, targetSurfaceIds));
            }
            //
            foreach (var block in blocks)
            {
                if (block.TargetSurfaceIds.Count < 1)
                    throw new CaeException("No target surface could be determined for " + block.GetDescription() + ".");
                block.VolumeId = GetSweepBlockVolumeId(block);
            }
            //
            return blocks;
        }
        /// <summary>
        /// The volume bounded by the surfaces of a block. A surface shared with a neighbouring block touches
        /// two volumes, so the volume of the block is the one that every one of its surfaces touches.
        /// </summary>
        private static int GetSweepBlockVolumeId(SweepBlock block)
        {
            int[] volumeIds;
            HashSet<int> candidateIds = null;
            IEnumerable<int> surfaceIds = block.SourceSurfaceIds.Concat(block.WallSurfaceIds).Concat(block.TargetSurfaceIds);
            foreach (var surfaceId in surfaceIds)
            {
                Gmsh.Model.GetAdjacencies(2, surfaceId, out volumeIds, out _);
                if (candidateIds == null) candidateIds = new HashSet<int>(volumeIds);
                else candidateIds.IntersectWith(volumeIds);
            }
            if (candidateIds == null || candidateIds.Count != 1)
                throw new CaeException("The volume of " + block.GetDescription() + " could not be determined from its " +
                                       "surfaces.");
            //
            return candidateIds.First();
        }
        //
        /// <summary>
        /// The vertices of every source and target surface of the blocks, surface by surface: the vertices of
        /// one such surface lie on one level of the sweep.
        /// </summary>
        private List<int[]> GetCrossSectionVertexIds(out List<int> groupBlockIndices)
        {
            int[] edgeIds;
            int[] vertexIds;
            List<int[]> groups = new List<int[]>();
            groupBlockIndices = new List<int>();
            if (_sweepBlocks == null) return groups;
            for (int blockIndex = 0; blockIndex < _sweepBlocks.Count; blockIndex++)
            {
                SweepBlock block = _sweepBlocks[blockIndex];
                foreach (var surfaceId in block.SourceSurfaceIds.Concat(block.TargetSurfaceIds))
                {
                    HashSet<int> group = new HashSet<int>();
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                    foreach (var edgeId in edgeIds)
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                        group.UnionWith(vertexIds);
                    }
                    if (group.Count > 1)
                    {
                        groups.Add(group.ToArray());
                        groupBlockIndices.Add(blockIndex);
                    }
                }
            }
            return groups;
        }
        /// <summary>
        /// The classes of edges a transfinite source ties together: the two opposite sides of every four sided
        /// source the pass before the sweep made transfinite, and the two sides of every wall with one edge on
        /// each, carry one count. Only the classes holding an edge of such a source are returned.
        /// </summary>
        private List<int[]> GetTransfiniteSourceTiedEdgeGroups(List<SweepWall> walls)
        {
            List<int[]> groups = new List<int[]>();
            if (_sweepBlocks == null) return groups;
            //
            int[] edgeIds;
            int[] vertexIds;
            Dictionary<int, int> parent = new Dictionary<int, int>();
            HashSet<int> transfiniteSourceEdgeIds = new HashSet<int>();
            HashSet<int> checkedSurfaceIds = new HashSet<int>();
            foreach (var block in _sweepBlocks)
            {
                foreach (var surfaceId in block.SourceSurfaceIds)
                {
                    if (!checkedSurfaceIds.Add(surfaceId) || !_transfiniteSurfaceIds.Contains(surfaceId)) continue;
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                    if (edgeIds.Length != 4) continue;
                    int[][] edgeVertexIds = new int[4][];
                    for (int j = 0; j < 4; j++)
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeIds[j], out _, out vertexIds);
                        edgeVertexIds[j] = vertexIds;
                    }
                    int opposite = -1;
                    for (int j = 1; j < 4; j++)
                    {
                        if (!edgeVertexIds[0].Intersect(edgeVertexIds[j]).Any()) { opposite = j; break; }
                    }
                    if (opposite < 0) continue;
                    int[] others = Enumerable.Range(1, 3).Where(j => j != opposite).ToArray();
                    transfiniteSourceEdgeIds.UnionWith(edgeIds);
                    Unite(parent, edgeIds[0], edgeIds[opposite]);
                    Unite(parent, edgeIds[others[0]], edgeIds[others[1]]);
                }
            }
            // A source edge of a revolved block and the one edge it is turned onto carry one count, which ties the
            // walls of a block feeding the revolved block to the walls of the one it feeds
            HashSet<int> revolvedEdgeIds = new HashSet<int>();
            foreach (var revolvedBlock in _revolvedBlocks)
            {
                foreach (var chain in revolvedBlock.TargetEdgeChains)
                {
                    if (chain.Item1.Length != 1) continue;
                    Unite(parent, chain.Item1[0], chain.Item2);
                    revolvedEdgeIds.Add(chain.Item1[0]);
                    revolvedEdgeIds.Add(chain.Item2);
                }
            }
            if (transfiniteSourceEdgeIds.Count == 0 && revolvedEdgeIds.Count == 0) return groups;
            // A wall with one edge on each side carries one count across
            foreach (var wall in walls)
            {
                if (wall.SourceEdgeIds.Length == 1 && wall.TargetEdgeIds.Length == 1)
                    Unite(parent, wall.SourceEdgeIds[0], wall.TargetEdgeIds[0]);
            }
            //
            foreach (var group in parent.Keys.ToArray().GroupBy(id => Find(parent, id)))
            {
                int[] classEdgeIds = group.OrderBy(id => id).ToArray();
                if (classEdgeIds.Any(id => transfiniteSourceEdgeIds.Contains(id) || revolvedEdgeIds.Contains(id)))
                    groups.Add(classEdgeIds);
            }
            return groups;
        }
        /// <summary>
        /// Whether the user set the number of elements on the edge as a number, rather than by an element size.
        /// </summary>
        private bool IsFixedEdgeCount(int edgeId)
        {
            return _gmshData.EdgeIdNumElements != null && _gmshData.EdgeIdNumElements.ContainsKey(edgeId) &&
                   (_gmshData.FixedCountEdgeIds == null || _gmshData.FixedCountEdgeIds.Contains(edgeId));
        }
        private bool HasPinnedRectangularHole(int[] edges)
        {
            return IsFixedEdgeCount(edges[0]) && SubmapFace.AllowsRectangularHole(edges, _gmshData.EdgeIdNumElements[edges[0]]);
        }
        private bool HasPinnedRingTransition(RingFace face)
        {
            if (!_isOCC || face.OuterEdgeIds.Length != 1 || face.InnerEdgeIds.Length != 1) return false;
            int outer = face.OuterEdgeIds[0];
            int inner = face.InnerEdgeIds[0];
            return IsFixedEdgeCount(outer) && IsFixedEdgeCount(inner) &&
                   GmshRingTransition.TryGetCentres(face, _gmshData.EdgeIdNumElements[outer],
                                                   _gmshData.EdgeIdNumElements[inner], out _, out _);
        }
        private bool HasPinnedTubeTransition(TubeFace face)
        {
            if (!_isOCC || face.FirstRimEdgeIds.Length != 1 || face.SecondRimEdgeIds.Length != 1) return false;
            int a = face.FirstRimEdgeIds[0];
            int b = face.SecondRimEdgeIds[0];
            return IsFixedEdgeCount(a) && IsFixedEdgeCount(b) &&
                   GmshTubeMesher.CanTransition(face, _gmshData.EdgeIdNumElements[a], _gmshData.EdgeIdNumElements[b]);
        }
        private static void Unite(Dictionary<int, int> parent, int a, int b)
        {
            int ra = Find(parent, a);
            int rb = Find(parent, b);
            if (ra != rb) parent[ra] = rb;
        }
        private static int Find(Dictionary<int, int> parent, int id)
        {
            int p;
            if (!parent.TryGetValue(id, out p)) { parent[id] = id; return id; }
            while (p != id)
            {
                id = p;
                p = parent[id];
            }
            return id;
        }
        /// <summary>
        /// Meshes free every structured four sided source whose opposite sides were given different element counts.
        /// The counts on the edges of a source are settled wall by wall, and an edge shared with a neighbouring part
        /// carries the count that part's walls need; the opposite sides were tied before the walls were resolved, so
        /// only counts that cannot move - the ones the user set, or the layer counts of a neighbouring block - can have
        /// pulled them apart. Two opposite edges the user set to different counts refuse the meshing, as on a shell;
        /// otherwise gmsh, which refuses such a surface with an exception rather than meshing it free, has the
        /// constraint taken off and the source is meshed the way a source carrying an imprint is.
        /// </summary>
        private void FreeSourcesWithUnequalSides(List<SweepBlock> blocks, List<SweepWall> walls,
                                                 Dictionary<int, int[]> surfaceIdEdgeIds)
        {
            List<string> lines = new List<string>();
            int[] edgeIds;
            int[] vertexIds;
            HashSet<int> checkedSurfaceIds = new HashSet<int>();
            for (int i = 0; i < blocks.Count; i++)
            {
                foreach (var surfaceId in blocks[i].SourceSurfaceIds)
                {
                    if (!checkedSurfaceIds.Add(surfaceId)) continue;
                    // A source that is the cap of the block before it is meshed free already
                    if (!_transfiniteSurfaceIds.Contains(surfaceId)) continue;
                    if (!surfaceIdEdgeIds.TryGetValue(surfaceId, out edgeIds) || edgeIds.Length != 4) continue;
                    // Every edge must carry a settled count
                    int[] counts = new int[4];
                    bool settled = true;
                    for (int j = 0; j < 4 && settled; j++) settled = _gmshData.EdgeIdNumElements.TryGetValue(edgeIds[j], out counts[j]);
                    if (!settled) continue;
                    // The edge opposite the first is the one sharing no vertex with it; the other two are opposite each other
                    int[][] edgeVertexIds = new int[4][];
                    for (int j = 0; j < 4; j++)
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeIds[j], out _, out vertexIds);
                        edgeVertexIds[j] = vertexIds;
                    }
                    int opposite = -1;
                    for (int j = 1; j < 4; j++)
                    {
                        if (!edgeVertexIds[0].Intersect(edgeVertexIds[j]).Any()) { opposite = j; break; }
                    }
                    if (opposite < 0) continue;
                    int[] others = Enumerable.Range(1, 3).Where(j => j != opposite).ToArray();
                    if (counts[0] == counts[opposite] && counts[others[0]] == counts[others[1]]) continue;
                    //
                    string description = "Sweep: Surface " + surfaceId + ", the structured source of sweep block " +
                                         (i + 1) + ", was given " + counts[0] + " and " + counts[opposite] +
                                         " elements on one pair of opposite sides and " + counts[others[0]] + " and " +
                                         counts[others[1]] + " on the other";
                    Func<int, int, bool> setApart = (a, c) => counts[a] != counts[c] && IsFixedEdgeCount(edgeIds[a]) &&
                                                              IsFixedEdgeCount(edgeIds[c]);
                    if (setApart(0, opposite) || setApart(others[0], others[1]))
                    {
                        lines.Add(description + ". Its edges: " + DescribeEdgeRoles(edgeIds, walls) + ".");
                        continue;
                    }
                    FreeStructuredSource(surfaceId, description + ", so it is meshed free rather than as a structured " +
                                                    "grid. Its edges: " + DescribeEdgeRoles(edgeIds, walls) + ".");
                }
            }
            if (lines.Count == 0) return;
            lines.Add("Change the number of elements set on these edges, or switch off the transfinite meshing of the " +
                      "3-sided and 4-sided surfaces.");
            throw new CaeException(string.Join(Environment.NewLine, lines));
        }
        /// <summary>
        /// Takes back the transfinite constraints the first attempt set on the edges of the walls, so that the
        /// 1D mesh the second attempt measures follows the sizes and not those counts. The surfaces keep their
        /// constraints: a transfinite surface set a second time would add its corners to the ones gmsh holds.
        /// </summary>
        private static void RemoveWallEdgeConstraints(List<SweepWall> walls)
        {
            HashSet<int> edgeIds = new HashSet<int>();
            foreach (var wall in walls)
            {
                edgeIds.UnionWith(wall.SourceEdgeIds);
                edgeIds.UnionWith(wall.TargetEdgeIds);
                edgeIds.UnionWith(wall.DirectionEdgeIds);
            }
            List<Tuple<int, int>> dimTags = new List<Tuple<int, int>>();
            foreach (var edgeId in edgeIds) dimTags.Add(new Tuple<int, int>(1, edgeId));
            Gmsh.Model.Mesh.RemoveConstraints(dimTags.ToArray());
        }
        /// <summary>
        /// How many elements the 2D pass left on an edge for every element set on it, read off the given edges: 2 after the
        /// subdivision of the quasi-structured quad algorithm, else 1.
        /// </summary>
        private int GetMeshedCountFactor(IEnumerable<int> edgeIds)
        {
            int numOfElements;
            foreach (var edgeId in edgeIds)
            {
                if (!_gmshData.EdgeIdNumElements.TryGetValue(edgeId, out numOfElements) || numOfElements < 1) continue;
                int meshed = SweepWallTopology.GetElementCount(edgeId);
                if (meshed > 0 && meshed % numOfElements == 0) return meshed / numOfElements;
            }
            return 1;
        }
        private static bool WereWallsRefused(int logLength)
        {
            return Gmsh.Logger.Get().Skip(logLength).Any(line => line.Contains("cannot be meshed using the transfinite"));
        }
        /// <summary>
        /// Writes, for every surface gmsh refused as a transfinite surface, what the surface is to the sweep and
        /// the edges of each of its sides with the element count the sweep gave the edge and the count the curve
        /// mesh carries, so that the side the counts disagree on can be read off the output instead of guessed
        /// at. A wall is written side by side; a source or a target - constrained by the transfinite pass that
        /// runs before the sweep when it has four sides - is written with the blocks it belongs to and its edges.
        /// The refused surfaces are returned, for the error to name them.
        /// </summary>
        private List<int> ReportRefusedSurfaces(List<SweepWall> walls, List<SweepBlock> blocks,
                                                Dictionary<int, int[]> surfaceIdEdgeIds, int logLength)
        {
            List<int> refusedSurfaceIds = new List<int>();
            Regex refused = new Regex(@"Surface (\d+) cannot be meshed using the transfinite");
            foreach (var line in Gmsh.Logger.Get().Skip(logLength))
            {
                Match match = refused.Match(line);
                if (!match.Success) continue;
                int surfaceId = int.Parse(match.Groups[1].Value);
                if (!refusedSurfaceIds.Contains(surfaceId)) refusedSurfaceIds.Add(surfaceId);
                SweepWall wall = walls.FirstOrDefault(w => w.SurfaceId == surfaceId);
                if (wall != null)
                {
                    _writeOutput?.Invoke(NameGmshEntities("Sweep: Surface " + surfaceId + " is a side surface - source side: " +
                                                          DescribeWallSide(wall.SourceEdgeIds) + "; target side: " +
                                                          DescribeWallSide(wall.TargetEdgeIds) + "; along the sweep: " +
                                                          DescribeWallSide(wall.DirectionEdgeIds) + "."));
                    continue;
                }
                List<string> roles = new List<string>();
                for (int i = 0; i < blocks.Count; i++)
                {
                    if (blocks[i].SourceSurfaceIds.Contains(surfaceId)) roles.Add("the source of sweep block " + (i + 1));
                    if (blocks[i].TargetSurfaceIds.Contains(surfaceId)) roles.Add("the target of sweep block " + (i + 1));
                }
                int[] edgeIds;
                string edges = surfaceIdEdgeIds.TryGetValue(surfaceId, out edgeIds) ? DescribeWallSide(edgeIds) : "unknown";
                _writeOutput?.Invoke(NameGmshEntities("Sweep: Surface " + surfaceId + " is " +
                                                      (roles.Count > 0 ? string.Join(" and ", roles) : "no surface of any sweep block") +
                                                      " - its edges: " + edges + "."));
            }
            return refusedSurfaceIds;
        }
        private static string GetFoldedSourcesMessage(Dictionary<int, int> foldedSurfaceIdCount,
                                                      Dictionary<int, TransfiniteFace> structuredFaces)
        {
            bool threeSided = foldedSurfaceIdCount.Keys.Any(id => structuredFaces[id].NumberOfSides == 3);
            bool fourSided = foldedSurfaceIdCount.Keys.Any(id => structuredFaces[id].NumberOfSides != 3);
            string settings = threeSided && fourSided ? "Transfinite 3-sided faces and Transfinite 4-sided faces" :
                              threeSided ? "Transfinite 3-sided faces" : "Transfinite 4-sided faces";
            return "The structured grid of the sweep source surface/s " +
                   string.Join(", ", foldedSurfaceIdCount.Select(entry => "surface " + entry.Key + " (" + entry.Value +
                                                                          " quadrilateral/s)")) +
                   " folds: a quadrilateral has a corner of 180 degrees or more, and every element swept from it " +
                   "would be inverted. Mesh the surface/s finer, or switch " + settings + " off in the sweep mesh item.";
        }
        private static string GetRefusedSurfacesMessage(List<int> refusedSurfaceIds)
        {
            return "The sweep surface/s " + string.Join(", ", refusedSurfaceIds.Select(id => "surface " + id)) +
                   " could not be meshed with a structured grid. See the gmsh messages above.";
        }
        /// <summary>
        /// The roles of the given edges in the walls: which wall has each of them as its source side, its target
        /// side or one of its edges along the sweep.
        /// </summary>
        private string DescribeEdgeRoles(int[] edgeIds, List<SweepWall> walls)
        {
            List<string> items = new List<string>();
            foreach (var edgeId in edgeIds)
            {
                List<string> roles = new List<string>();
                foreach (var wall in walls)
                {
                    if (wall.SourceEdgeIds.Contains(edgeId)) roles.Add("source side of Surface " + wall.SurfaceId);
                    if (wall.TargetEdgeIds.Contains(edgeId)) roles.Add("target side of Surface " + wall.SurfaceId);
                    if (wall.DirectionEdgeIds.Contains(edgeId)) roles.Add("along the sweep on Surface " + wall.SurfaceId);
                }
                items.Add("Edge " + edgeId + " (" + (roles.Count > 0 ? string.Join(", ", roles) : "on no wall") + ")");
            }
            return string.Join("; ", items);
        }
        private string DescribeWallSide(int[] edgeIds)
        {
            if (edgeIds.Length == 0) return "no edges";
            //
            int given;
            List<string> items = new List<string>();
            foreach (var edgeId in edgeIds)
            {
                string givenText = _gmshData.EdgeIdNumElements.TryGetValue(edgeId, out given) ? given.ToString() : "no";
                items.Add("Edge " + edgeId + " (" + givenText + " element/s given, " +
                          SweepWallTopology.GetElementCount(edgeId) + " meshed)");
            }
            return string.Join(", ", items);
        }
        private static void SetTransfiniteWalls(List<SweepWall> walls)
        {
            foreach (var wall in walls)
            {
                // A wall closed along a single seam is meshed free by gmsh and given its grid afterwards
                if (SweepSeamWallMesher.IsSeamWall(wall)) continue;
                int[] corners = SweepWallTopology.GetCorners(wall);
                if (corners != null) Gmsh.Model.Mesh.SetTransfiniteSurface(wall.SurfaceId, "AlternateLeft", corners);
                else Gmsh.Model.Mesh.SetTransfiniteSurface(wall.SurfaceId, "AlternateLeft");
            }
        }
        private Dictionary<int, int> PrepareWallEdges(List<SweepWall> walls, List<SweepChain> chains,
                                                      List<int> chainBlockIndices,
                                                      Dictionary<int, int> directionEdgeIdNumOfElements = null)
        {
            GenerateMesh(1);
            ChooseSubmapLensSweepSources();
            _preCurvedSweepCounts = null;
            _heldCurvedSweepEdgeIds.Clear();
            _stripSweepRowSides.Clear();
            _stripSweepHeldCounts.Clear();
            foreach (var face in _patchSources.Values) face.IsLaidAsStrip = false;
            IntervalProblem intervalProblem = GetSweepIntervalProblem(walls, chains, chainBlockIndices,
                                                                      directionEdgeIdNumOfElements);
            IntervalSolution solution = SolveSweepIntervals(intervalProblem);
            if (_intervalConflict == null)
                solution = SolveCurvedSweepSources(walls, chains, chainBlockIndices, directionEdgeIdNumOfElements,
                                                   ref intervalProblem, solution);
            if (_intervalConflict == null) solution = CheckSweepElementSizes(intervalProblem, solution);
            Dictionary<int, int> edgeIdNumOfElements = solution.EdgeIdNumOfElements;
            foreach (var id in edgeIdNumOfElements.Keys.Where(IsPatchVariable).ToArray()) edgeIdNumOfElements.Remove(id);
            // The pieces of the edges split for the mirror planes are counted like edges, under negative ids
            _mirrorPieceCounts = edgeIdNumOfElements.Where(entry => entry.Key < 0)
                                                    .ToDictionary(entry => entry.Key, entry => entry.Value);
            foreach (var pieceId in _mirrorPieceCounts.Keys) edgeIdNumOfElements.Remove(pieceId);
            directionEdgeIdNumOfElements = walls.SelectMany(wall => wall.DirectionEdgeIds).Distinct()
                                                .ToDictionary(edgeId => edgeId, edgeId => edgeIdNumOfElements[edgeId]);
            foreach (var entry in edgeIdNumOfElements) _gmshData.EdgeIdNumElements[entry.Key] = entry.Value;
            if (_intervalConflict == null) CheckWallElementCounts(walls, chains, edgeIdNumOfElements);
            SweepIntervalShadow.Report(intervalProblem, edgeIdNumOfElements, null, NameGmshEntities);
            Gmsh.Model.Mesh.Clear();    // must clear the mesh before the constraints are changed
            foreach (var entry in edgeIdNumOfElements) Gmsh.Model.Mesh.SetTransfiniteCurve(entry.Key, entry.Value + 1);
            if (_intervalConflict != null) throw _intervalConflict;
            return directionEdgeIdNumOfElements;
        }
        /// <summary>
        /// The count variables and rows of every patch source (PatchCountLayout), the targets of the variables that are
        /// no edges added to the given ones: the edges aim at the counts their mesh sizes give them. A curved source joins
        /// once the others are settled (SolveCurvedSweepSources), and a transition strip has no layout.
        /// </summary>
        private List<Tuple<PatchFace, PatchCountLayout>> GetSweepPatchLayouts(Dictionary<int, int> targetCounts)
        {
            List<Tuple<PatchFace, PatchCountLayout>> layouts = new List<Tuple<PatchFace, PatchCountLayout>>();
            int nextVariable = PatchVariableBase;
            foreach (var face in _patchSources.Values.Where(face => !face.IsLaidAsStrip &&
                                                                    (!face.IsCharted || _preCurvedSweepCounts != null))
                                                     .OrderBy(face => face.FaceId).ToArray())
            {
                int[] edgeIds = face.LoopEdgeIds.SelectMany(ids => ids).ToArray();
                double length = 0;
                foreach (var edgeId in edgeIds)
                {
                    double edgeLength;
                    Gmsh.Model.OCC.GetMass(1, edgeId, out edgeLength);
                    length += edgeLength;
                }
                double size = length / edgeIds.Sum(edgeId => SweepWallTopology.GetElementCount(edgeId));
                PatchCountLayout layout;
                try
                {
                    layout = new PatchCountLayout(face, e => edgeIds[e], SweepWallTopology.GetElementCount,
                                                  face.CutLengths, size, nextVariable);
                }
                catch (ArgumentException ex)
                {
                    _patchSources.Remove(face.FaceId);
                    WritePatchFreeMessage(face.FaceId, ex.Message);
                    continue;
                }
                nextVariable = layout.LastVirtualId - 1;
                foreach (var entry in layout.Targets) targetCounts[entry.Key] = entry.Value;
                layouts.Add(new Tuple<PatchFace, PatchCountLayout>(face, layout));
            }
            return layouts;
        }
        /// <summary>
        /// The counts of the sweep edges solved in one problem. Counts that cannot keep every hard row - the numbers of
        /// elements the user set on edges against the walls and the levels of the sweep - refuse the meshing with the rows
        /// that conflict, as the relaxed problem finds them, and so does a problem HiGHS finds no counts for in time.
        /// </summary>
        private IntervalSolution SolveSweepIntervals(IntervalProblem problem)
        {
            IntervalSolution solution = problem.Solve(false, _intervalTimeoutSeconds);
            if (solution.HasCounts)
            {
                // A structured source given up keeps a free mesh, unless the user set every count on it: a grid the user
                // asked for with sides that cannot agree is refused. A submapped, ring or lens source given up is
                // meshed free always
                List<IntervalRow> refusedRows = solution.ViolatedRows
                    .Where(row => row.Tier == IntervalRowTierEnum.Structured && !row.Name.StartsWith(_submapRowPrefix) &&
                                  !row.Name.StartsWith(_ringRowPrefix) && !row.Name.StartsWith(_lensRowPrefix) &&
                                  !row.Name.StartsWith(_patchRowPrefix) &&
                                  row.Sides.All(side => side.All(problem.EdgeIdFixedCount.ContainsKey)))
                    .ToList();
                if (refusedRows.Count == 0) return solution;
                return RefuseSweepCounts("Sweep: " + string.Join(Environment.NewLine, refusedRows.Select(row =>
                    string.Join(", ", row.Sides.SelectMany(side => side).Distinct()
                                         .Select(edgeId => "Edge " + edgeId + " (set to " + problem.EdgeIdFixedCount[edgeId] + ")")) +
                    " are tied together by the transfinite source Surface " + row.SurfaceId +
                    " and cannot all carry one number of elements.")) + Environment.NewLine +
                    "Change the number of elements set on these edges, or switch off the transfinite meshing of the " +
                    "3-sided and 4-sided surfaces.", refusedRows, solution);
            }
            if (solution.Status != Highs.Infeasible)
                throw new CaeException("Sweep: HiGHS found no element counts for the sweep (" + solution.StatusName +
                                       " after " + _intervalTimeoutSeconds + " s).");
            //
            IntervalSolution relaxed = problem.Solve(true, _intervalTimeoutSeconds);
            List<IntervalRow> conflicts = relaxed.HasCounts ?
                                          relaxed.ViolatedRows.Where(row => row.Tier == IntervalRowTierEnum.Hard).ToList() :
                                          new List<IntervalRow>();
            Func<int, int> getCount = edgeId => relaxed.EdgeIdNumOfElements[edgeId];
            int[] fixedEdgeIds = conflicts.SelectMany(row => row.Sides.SelectMany(side => side)).Distinct()
                                          .Where(problem.EdgeIdFixedCount.ContainsKey).OrderBy(edgeId => edgeId).ToArray();
            StringBuilder message = new StringBuilder("Sweep: no element counts keep every side surface of the sweep a " +
                                                      "structured grid.");
            if (conflicts.Count > 0)
            {
                message.AppendLine();
                message.Append("These cannot hold together: " +
                               string.Join("; ", conflicts.Select(row => row.Name + " (" + row.DescribeSides(getCount) + ")")) +
                               ".");
            }
            if (fixedEdgeIds.Length > 0)
            {
                message.AppendLine();
                message.Append("The numbers of elements set on " +
                               string.Join(", ", fixedEdgeIds.Select(edgeId => "Edge " + edgeId + " (" +
                                                                               problem.EdgeIdFixedCount[edgeId] + ")")) +
                               " are kept.");
            }
            message.AppendLine();
            message.Append("Change the number of elements set on these edges, or select the source surfaces by hand.");
            return RefuseSweepCounts(message.ToString(), conflicts, relaxed);
        }
        /// <summary>
        /// Refuses the sweep when its counts do not keep an element size the user set on an edge, naming the numbers of
        /// elements set on the edges the rows of the sweep tie it to, which are what it gave way to.
        /// </summary>
        private IntervalSolution CheckSweepElementSizes(IntervalProblem problem, IntervalSolution solution)
        {
            int count;
            int minCount;
            int maxCount;
            Dictionary<int, int> parent = new Dictionary<int, int>();
            foreach (var row in problem.Rows)
            {
                int[] rowEdgeIds = row.Sides.SelectMany(side => side).ToArray();
                for (int i = 1; i < rowEdgeIds.Length; i++) Unite(parent, rowEdgeIds[0], rowEdgeIds[i]);
            }
            List<string> lines = new List<string>();
            List<IntervalRow> conflictRows = new List<IntervalRow>();
            foreach (var entry in _sizedEdgeIdNumElements.OrderBy(entry => entry.Key))
            {
                if (!solution.EdgeIdNumOfElements.TryGetValue(entry.Key, out count)) continue;
                TransfiniteEdgeCountBalancer.GetElementSizeCountRange(entry.Value, out minCount, out maxCount);
                if (count >= minCount && count <= maxCount) continue;
                //
                int root = Find(parent, entry.Key);
                int[] fixedEdgeIds = problem.EdgeIdFixedCount.Keys.Where(edgeId => Find(parent, edgeId) == root)
                                                             .OrderBy(edgeId => edgeId).ToArray();
                List<IntervalRow> rows = problem.Rows.Where(row => row.Sides.Any(side => side.Contains(entry.Key))).ToList();
                conflictRows.AddRange(rows);
                lines.Add("Edge " + entry.Key + " is given " + entry.Value + " elements by its element size, which " +
                          minCount + " to " + maxCount + " elements keep, but the sweep gives it " + count +
                          (fixedEdgeIds.Length > 0 ? ", tied by " + string.Join(", ", rows.Select(row => row.Name)) +
                           " to the numbers of elements set on " +
                           string.Join(", ", fixedEdgeIds.Select(edgeId => "Edge " + edgeId + " (" +
                                                                         problem.EdgeIdFixedCount[edgeId] + ")")) : "") +
                          ".");
            }
            if (lines.Count == 0) return solution;
            //
            return RefuseSweepCounts("Sweep: " + string.Join(Environment.NewLine, lines) + Environment.NewLine +
                                     "Set element sizes and numbers of elements that agree along the sweep, or select " +
                                     "the source surfaces by hand.", conflictRows, solution);
        }
        /// <summary>
        /// Refuses the sweep with the message. A preview keeps the counts closest to the rows that cannot be kept instead,
        /// and remembers the rows, so that it shows those counts with the surfaces and edges of the rows.
        /// </summary>
        private IntervalSolution RefuseSweepCounts(string message, List<IntervalRow> rows, IntervalSolution counts)
        {
            // The error is named by the caller
            if (!_gmshData.Preview || counts == null || !counts.HasCounts) throw new CaeException(message);
            //
            _intervalConflict = new SweepCountConflictException(NameGmshEntities(message),
                rows.Select(row => row.SurfaceId).Where(id => id > 0).Distinct().ToArray(),
                rows.SelectMany(row => row.Sides.SelectMany(side => side)).Distinct().ToArray());
            return counts;
        }
        /// <summary>
        /// Writes the surfaces and the edges of the rows a previewed sweep cannot keep next to the mesh file, one to a line
        /// as SURFACE or EDGE and the id the model knows it by, and the refusal to the output.
        /// </summary>
        private void WriteSweepCountConflict(SweepCountConflictException conflict)
        {
            int topologyId;
            List<string> lines = new List<string>();
            foreach (var surfaceId in conflict.SurfaceIds)
            {
                if (_gmshSurfaceIdTopologyId.TryGetValue(surfaceId, out topologyId)) lines.Add("SURFACE " + topologyId);
            }
            foreach (var edgeId in conflict.EdgeIds)
            {
                if (_gmshCurveIdTopologyId.TryGetValue(edgeId, out topologyId)) lines.Add("EDGE " + topologyId);
            }
            File.WriteAllLines(_gmshData.InpFileName + SweepCountConflictException.FileExtension, lines);
            _writeOutput?.Invoke(conflict.Message);
            _writeOutput?.Invoke("Sweep: the preview shows the element counts closest to these and highlights the surfaces " +
                                 "and edges that cannot hold together.");
        }
        /// <summary>
        /// The interval assignment of the sweep, every rule the counts of its edges follow in one problem, measured while
        /// the 1D mesh is there: the two sides of every wall across and along the sweep, which tie the chains of a block
        /// to one number of layers wall by wall, the imprint copies and the revolved chains, the parity of the sources a full-quad
        /// recombination or QuadWild meshes, and the structured sources, which may still be meshed free. The counts the
        /// user set and the layer counts held from an earlier round are fixed; every other edge aims at the count the
        /// mesh size gives it.
        /// </summary>
        private IntervalProblem GetSweepIntervalProblem(List<SweepWall> walls, List<SweepChain> chains,
                                                        List<int> chainBlockIndices,
                                                        Dictionary<int, int> heldDirectionEdgeIdNumOfElements)
        {
            int count;
            // The edges of a round hole of a submapped source aim at the count of the ring around it
            Dictionary<int, int> ringedHoleTargetCounts = GetRingedHoleTargetCounts(_sources.Submaps.Values,
                                                                                    SweepWallTopology.GetElementCount);
            // The edges of a ring source that is not paired aim at their shares of the total of its other loop, which
            // is the multiple of four a round hole of a submapped source beside it will carry
            Dictionary<int, int> roundHoleCounts = GetExpectedRoundHoleCounts(_sources.Submaps.Values,
                                                                              ringedHoleTargetCounts,
                                                                              SweepWallTopology.GetElementCount);
            int roundHoleCount;
            Dictionary<int, int> ringTargetCounts = GetRingTargetCounts(_sources.Rings.Values, edgeId =>
                roundHoleCounts.TryGetValue(edgeId, out roundHoleCount) ? roundHoleCount :
                                                                          SweepWallTopology.GetElementCount(edgeId));
            int ringTargetCount;
            int pieceTargetCount;
            Dictionary<int, int> pieceTargetCounts = new Dictionary<int, int>();
            // The parts of the edges of a patch source and its cuts are counted under ids below PatchVariableBase
            Dictionary<int, int> patchTargetCounts = new Dictionary<int, int>();
            List<Tuple<PatchFace, PatchCountLayout>> patchLayouts = GetSweepPatchLayouts(patchTargetCounts);
            int patchTargetCount;
            IntervalProblem problem = new IntervalProblem(edgeId =>
                patchTargetCounts.TryGetValue(edgeId, out patchTargetCount) ? patchTargetCount :
                pieceTargetCounts.TryGetValue(edgeId, out pieceTargetCount) ? pieceTargetCount :
                ringTargetCounts.TryGetValue(edgeId, out ringTargetCount) ? ringTargetCount :
                ringedHoleTargetCounts.TryGetValue(edgeId, out ringTargetCount) ? ringTargetCount :
                SweepWallTopology.GetElementCount(edgeId));
            // The walls
            Dictionary<int, int> edgeIdChainIndex = new Dictionary<int, int>();
            for (int c = 0; c < chains.Count; c++)
            {
                foreach (var edgeId in chains[c].EdgeIds) edgeIdChainIndex[edgeId] = c;
            }
            // The vertices the pinned sweep lines run between. A wall whose sides are split at them - the end wall of
            // a bent plate at the tangency lines of its bend - has to carry each piece's count to the piece opposite,
            // or the grid column from the split on one side misses the end of the pinned line on the other, and the
            // elements between the column and the line fold
            int[] wallSideVertexIds;
            HashSet<int> pinnedVertexIds = new HashSet<int>();
            if (_sweepBlocks != null)
            {
                foreach (var block in _sweepBlocks)
                {
                    if (block.ImprintEdgeCopyIds == null) continue;
                    foreach (var entry in block.ImprintEdgeCopyIds)
                    {
                        foreach (var edgeId in new int[] { entry.Key, entry.Value })
                        {
                            Gmsh.Model.GetAdjacencies(1, edgeId, out _, out wallSideVertexIds);
                            pinnedVertexIds.UnionWith(wallSideVertexIds);
                        }
                    }
                }
            }
            HashSet<int> wallEdgeIds = new HashSet<int>();
            foreach (var wall in walls)
            {
                wallEdgeIds.UnionWith(wall.SourceEdgeIds.Concat(wall.TargetEdgeIds).Concat(wall.DirectionEdgeIds));
                if (wall.SourceEdgeIds.Length > 0 && wall.TargetEdgeIds.Length > 0)
                {
                    problem.AddEqualSums("Surface " + wall.SurfaceId + " across the sweep", IntervalRowTierEnum.Hard,
                                         wall.SourceEdgeIds, wall.TargetEdgeIds, wall.SurfaceId);
                    bool splitAtPinnedLine = wall.SourceEdgeIds.Concat(wall.TargetEdgeIds).Any(edgeId =>
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeId, out _, out wallSideVertexIds);
                        return wallSideVertexIds.Any(pinnedVertexIds.Contains);
                    });
                    int[][] segments = GetOppositeSegments(wall.SourceEdgeIds, wall.TargetEdgeIds, splitAtPinnedLine);
                    if (segments != null)
                    {
                        IntervalRowTierEnum segmentTier = splitAtPinnedLine ? IntervalRowTierEnum.Hard
                                                                            : IntervalRowTierEnum.Preferred;
                        for (int i = 0; i < segments[0].Length; i++)
                            problem.AddEqualSums("Surface " + wall.SurfaceId + " segment " + (i + 1), segmentTier,
                                                 new int[] { segments[0][i] }, new int[] { segments[1][i] });
                    }
                }
                int[][] sides = wall.DirectionEdgeIds.GroupBy(edgeId => edgeIdChainIndex.TryGetValue(edgeId, out int c) ? c : -edgeId)
                                                     .Select(group => group.ToArray()).ToArray();
                if (sides.Length == 2)
                    problem.AddEqualSums("Surface " + wall.SurfaceId + " along the sweep", IntervalRowTierEnum.Hard,
                                         sides[0], sides[1], wall.SurfaceId);
                foreach (var edgeId in wall.DirectionEdgeIds) problem.AddEdge(edgeId);
            }
            // The levels along the sweep: every chain carries one count between two levels it runs through
            List<int> crossSectionBlockIndices;
            List<int[]> crossSectionVertexIds = GetCrossSectionVertexIds(out crossSectionBlockIndices);
            List<int[][]> levelPairs = SweepWallTopology.GetLevelSegmentPairs(chains, walls, crossSectionVertexIds,
                                                                             crossSectionBlockIndices, chainBlockIndices);
            for (int i = 0; i < levelPairs.Count; i++)
                problem.AddEqualSums("Level stretch " + (i + 1), IntervalRowTierEnum.Hard, levelPairs[i][0], levelPairs[i][1]);
            SweepIntervalShadow.WriteTopology(chains, chainBlockIndices, walls, crossSectionVertexIds,
                                              crossSectionBlockIndices, _sweepBlocks);
            // The imprint copies and the revolved chains
            if (_sweepBlocks != null)
            {
                foreach (var block in _sweepBlocks)
                {
                    if (block.ImprintEdgeCopyIds == null) continue;
                    foreach (var entry in block.ImprintEdgeCopyIds)
                        problem.AddEqualSums("Imprint Edge " + entry.Key + " of Edge " + entry.Value, IntervalRowTierEnum.Hard,
                                             new int[] { entry.Key }, new int[] { entry.Value });
                }
            }
            foreach (var revolvedBlock in _revolvedBlocks)
            {
                foreach (var chain in revolvedBlock.TargetEdgeChains)
                    problem.AddEqualSums("Revolved onto Edge " + chain.Item2, IntervalRowTierEnum.Hard, chain.Item1,
                                         new int[] { chain.Item2 });
            }
            // The structured sources: four edges the pass before the sweep made transfinite, and the chained and
            // three-sided ones
            int[] edgeIds;
            int[] vertexIds;
            if (_sweepBlocks != null)
            {
                foreach (var surfaceId in _sweepBlocks.SelectMany(block => block.SourceSurfaceIds).Distinct())
                {
                    if (!_transfiniteSurfaceIds.Contains(surfaceId)) continue;
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                    if (edgeIds.Length != 4) continue;
                    edgeIds = edgeIds.Select(id => Math.Abs(id)).ToArray();
                    int[][] edgeVertexIds = new int[4][];
                    for (int j = 0; j < 4; j++)
                    {
                        Gmsh.Model.GetAdjacencies(1, edgeIds[j], out _, out vertexIds);
                        edgeVertexIds[j] = vertexIds;
                    }
                    int opposite = Enumerable.Range(1, 3).FirstOrDefault(j => !edgeVertexIds[0].Intersect(edgeVertexIds[j]).Any());
                    if (opposite == 0) continue;
                    int[] others = Enumerable.Range(1, 3).Where(j => j != opposite).ToArray();
                    problem.AddEqualSums("Structured Surface " + surfaceId + " sides 1-3", IntervalRowTierEnum.Structured,
                                         new int[] { edgeIds[0] }, new int[] { edgeIds[opposite] }, surfaceId);
                    problem.AddEqualSums("Structured Surface " + surfaceId + " sides 2-4", IntervalRowTierEnum.Structured,
                                         new int[] { edgeIds[others[0]] }, new int[] { edgeIds[others[1]] }, surfaceId);
                }
            }
            foreach (var face in _sources.Structured.Values)
            {
                if (face.NumberOfSides == 4)
                {
                    problem.AddEqualSums("Structured Surface " + face.FaceId + " sides 1-3", IntervalRowTierEnum.Structured,
                                         face.SideEdgeIds[0], face.SideEdgeIds[2], face.FaceId);
                    problem.AddEqualSums("Structured Surface " + face.FaceId + " sides 2-4", IntervalRowTierEnum.Structured,
                                         face.SideEdgeIds[1], face.SideEdgeIds[3], face.FaceId);
                }
                else if (IsPolar(face))
                {
                    TransfiniteSidePair pair = face.GetPolarSidePair(GetPolarCornerIndex(face));
                    problem.AddEqualSums("Structured Surface " + face.FaceId + " polar sides", IntervalRowTierEnum.Structured,
                                         pair.SideA, pair.SideB, face.FaceId);
                }
                else
                    problem.AddThreeSided("Structured Surface " + face.FaceId + " " +
                                          GetSideNumberWord(face.NumberOfSides) + " blocks", IntervalRowTierEnum.Structured,
                                          face.SideEdgeIds, face.FaceId);
            }
            // The submapped sources: the edges along each direction against those along the opposite one, and the
            // sides that face each other kept apart, two elements under a full-quad recombination, whose halved counts
            // keep one then; every hole closes on its own and has room with a cell on each side. Given up, a submapped
            // source is meshed free, never refused
            foreach (var face in _sources.Submaps.Values)
            {
                // A source whose turns were found by search joins with the curved patch sources, as such a shell face
                // joins once the others are balanced
                if (face.HasSearchedTurns && _preCurvedSweepCounts == null) continue;
                // As on a shell: the rows along the arcs of a plane face only, a rounded corner with room for them
                // inside its curve, and none for a face whose turns were found by search
                face.WithoutArcStrips = !GmshQuadSurface.IsPlane(face.FaceId) ||
                                        face.GetBalancedArcStripRoundedEdgeIds().Any(edgeId =>
                                            SweepWallTopology.GetElementCount(edgeId) < MinRoundedStripCount) ||
                                        face.HasSearchedTurns;
                int bound = _fullQuadSourceIds.Contains(face.FaceId) ? 2 : 1;
                SubmapFace[] loops = face.Loops;
                for (int l = 0; l < loops.Length; l++)
                {
                    // Every hole closes on its own, as the outer loop does; a round hole has its edges equal unless they
                    // are of unequal length and a multiple of four around it, a multiple of eight where nothing else
                    // asks otherwise, so that a node lies at the corner of its square, and when it is raised no fewer
                    // than its least number
                    string loopName = _submapRowPrefix + face.FaceId + (l == 0 ? "" : " hole of Edge " + loops[l].EdgeIds[0]);
                    TransfiniteSidePair[] pairs = loops[l].GetSidePairs();
                    if (loops[l].IsRound)
                    {
                        foreach (var pair in pairs)
                            problem.AddEqualSums(loopName + " Edge " + pair.SideA[0] + " as Edge " + pair.SideB[0],
                                                 IntervalRowTierEnum.Structured, pair.SideA, pair.SideB, face.FaceId);
                        int[] edges = loops[l].EdgeIds;
                        bool rectangular = HasPinnedRectangularHole(edges);
                        problem.AddEvenSum(loopName + " around", IntervalRowTierEnum.Structured, edges, rectangular ? 2 : 4);
                        if (!rectangular)
                            problem.AddEvenSum(loopName + " even on a side", IntervalRowTierEnum.Preferred, edges, 8);
                        if (_sources.HasRaisedRoundHole(face.FaceId))
                            problem.AddAtLeastSum(loopName + " least around", IntervalRowTierEnum.Structured,
                                                  loops[l].EdgeIds, SubmapFace.MinNumberOfElementsRound, face.FaceId);
                        continue;
                    }
                    for (int p = 0; p < pairs.Length; p++)
                        problem.AddEqualSums(loopName + (pairs.Length == 1 ? " with the rows along its arc" :
                                                         p == 0 ? " along i" : " along j"),
                                             IntervalRowTierEnum.Structured, pairs[p].SideA, pairs[p].SideB,
                                             face.FaceId, pairs[p].Offset);
                }
                double[] lengths = new double[face.EdgeIds.Length];
                for (int k = 0; k < lengths.Length; k++) Gmsh.Model.OCC.GetMass(1, face.EdgeIds[k], out lengths[k]);
                List<SubmapSeparation> separations = face.GetSeparations(lengths, bound);
                if (face.HasHoles)
                    separations.AddRange(face.GetRoomRows(GetLoopVertexPoints(face), 1, GetMaxElementSize(),
                                                          HasPinnedRectangularHole));
                foreach (var separation in separations)
                {
                    string rowName = "between Edge " + separation.FirstSideEdgeId + " and Edge " + separation.SecondSideEdgeId;
                    if (separation.IsCornerRow)
                        rowName = "Edge " + separation.FirstSideEdgeId + " at the corner of the hole of Edge " +
                                  separation.HoleEdgeIds[0];
                    else if (separation.HoleEdgeIds != null)
                        rowName = (separation.IsThinWallRow ? "thin walls beside" : "room for") + " the hole of Edge " +
                                  string.Join(" and Edge ", separation.HoleEdgeIds) + " " + rowName;
                    problem.AddAtLeastDifference(_submapRowPrefix + face.FaceId + " " + rowName,
                                                 IntervalRowTierEnum.Structured, separation.TowardsEdgeIds,
                                                 separation.BackEdgeIds, separation.Bound, face.FaceId);
                }
                // An edge that turns in its middle is split there into two halves of as many elements, and one that turns
                // twice into a quarter, a half and a quarter of them
                foreach (var loop in loops)
                {
                    for (int k = 0; k < loop.EdgeIds.Length; k++)
                    {
                        int turn = Math.Abs(loop.GetEdgeTurn(k));
                        if (turn == 0) continue;
                        problem.AddEvenSum(_submapRowPrefix + face.FaceId + " Edge " + loop.EdgeIds[k] +
                                           (turn == 1 ? " turning in its middle" : " turning twice"),
                                           IntervalRowTierEnum.Structured, new int[] { loop.EdgeIds[k] },
                                           loop.GetEdgeMultiple(k));
                    }
                }
                // A straight edge of a hole and the straight edge of the outer loop across from it ask for as many
                // elements at the weakest tier, so that the rows between them run straight (GetFacingHoleEdgeIds)
                foreach (var facing in GetFacingHoleEdgeIds(new SubmapFace[] { face }))
                    problem.AddEqualSums(_submapRowPrefix + face.FaceId + " Edge " + facing[0][0] + " facing Edge " +
                                         facing[1][0], IntervalRowTierEnum.Preferred, facing[0], facing[1], face.FaceId);
            }
            // The patch sources: the parts of an edge add up to it, the sides of every lattice along a direction to those
            // along the opposite one, and the outer cycle of an annulus to its hole. Given up, a patch source is meshed
            // free, never refused
            foreach (var entry in patchLayouts)
            {
                foreach (var id in entry.Item2.Targets.Keys)
                {
                    problem.AddEdge(id);
                    problem.SetMinimum(id, 1);
                }
                for (int r = 0; r < entry.Item2.Rows.Count; r++)
                    problem.AddEqualSums(_patchRowPrefix + entry.Item1.FaceId + " row " + r, IntervalRowTierEnum.Structured,
                                         entry.Item2.Rows[r][0], entry.Item2.Rows[r][1], entry.Item1.FaceId);
            }
            // The ring sources: every pair of edges that face each other, or the two loops, carry as many elements. Given
            // up, a ring source is meshed free, never refused
            foreach (var face in _sources.Rings.Values)
            {
                if (HasPinnedRingTransition(face)) continue;
                foreach (var pair in face.GetSidePairs())
                {
                    string rowName = face.IsPaired && face.OuterEdgeIds.Length > 1 ?
                                     " Edge " + pair.SideA[0] + " facing Edge " + pair.SideB[0] : " loops";
                    problem.AddEqualSums(_ringRowPrefix + face.FaceId + rowName, IntervalRowTierEnum.Structured, pair.SideA,
                                         pair.SideB, face.FaceId);
                }
            }
            // The lens sources: an even total round the loop, and LensFace.MinNumberOfElementsPerSide on each side of a
            // two-sided one or LensFace.MinNumberOfElementsInLoop round another; a thin one asks for equal sides at the
            // weakest tier. Given up, a lens source is meshed free, never refused
            foreach (var face in _sources.Lenses.Values)
            {
                problem.AddEvenSum(_lensRowPrefix + face.FaceId + " around", IntervalRowTierEnum.Structured,
                                   face.AllEdgeIds);
                int[][] sides = face.SideEdgeIds;
                if (sides.Length == 0)
                    problem.AddAtLeastSum(_lensRowPrefix + face.FaceId + " loop", IntervalRowTierEnum.Structured,
                                          face.AllEdgeIds, LensFace.MinNumberOfElementsInLoop, face.FaceId);
                for (int k = 0; k < sides.Length; k++)
                    problem.AddAtLeastSum(_lensRowPrefix + face.FaceId + " side from Edge " + sides[k][0],
                                          IntervalRowTierEnum.Structured, sides[k], LensFace.MinNumberOfElementsPerSide,
                                          face.FaceId);
                if (sides.Length == 2 && _sources.IsThinLens(face.FaceId))
                    problem.AddEqualSums(_lensRowPrefix + face.FaceId + " thin sides", IntervalRowTierEnum.Preferred,
                                         sides[0], sides[1], face.FaceId);
            }
            // The quad-dominant sources meshed free, which GmshQuadMesher turns into quads only, ask for an even total around
            // them at the weakest tier: such a source keeps a triangle rather than move a count anything else holds. A
            // patch source asks for it too, so that it can still be meshed in quads only when its patches are refused. One
            // with an edge the problem does not count already is left out, so that no edge is pinned for it alone; a seam,
            // which the source meets on both sides, does not count
            if (_sweepQuadDominant && _sweepBlocks != null)
            {
                HashSet<int> sweepWallSurfaceIds = new HashSet<int>(_sweepBlocks.SelectMany(block => block.WallSurfaceIds));
                HashSet<int> sweepTargetSurfaceIds = new HashSet<int>(_sweepBlocks.SelectMany(block => block.TargetSurfaceIds));
                foreach (var surfaceId in _sweepBlocks.SelectMany(block => block.SourceSurfaceIds).Distinct().OrderBy(id => id))
                {
                    bool patchSource = _patchSources.ContainsKey(surfaceId) && !sweepWallSurfaceIds.Contains(surfaceId) &&
                                       !sweepTargetSurfaceIds.Contains(surfaceId);
                    if (_fullQuadSourceIds.Contains(surfaceId) ||
                        (!patchSource && !IsFreeSource(surfaceId, sweepWallSurfaceIds, sweepTargetSurfaceIds))) continue;
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                    int[] loopEdgeIds = GmshQuadMesher.GetParityEdgeIds(surfaceId, edgeIds.Select(id => Math.Abs(id)).ToArray());
                    if (loopEdgeIds == null || loopEdgeIds.Length == 0 ||
                        !loopEdgeIds.All(problem.EdgeIdTarget.ContainsKey)) continue;
                    problem.AddEvenSum("Quad-dominant Surface " + surfaceId, IntervalRowTierEnum.Preferred,
                                       loopEdgeIds);
                }
            }
            // The parity of the sources: a full-quad recombination halves every edge of a source - an edge between two
            // sources as well, which no wall fixes and which gmsh left at 1 element on sweep_43_1 - and QuadWild needs an
            // even total around a source whose every edge the walls fix
            foreach (var surfaceId in _fullQuadSourceIds)
            {
                Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                foreach (var edgeId in edgeIds.Select(id => Math.Abs(id)).Distinct())
                    problem.AddEvenSum("Full-quad Surface " + surfaceId + " Edge " + edgeId, IntervalRowTierEnum.Hard,
                                       new int[] { edgeId });
            }
            if (_quadWildSourceIds.Count > 0 && _sweepBlocks != null)
            {
                // Fixed as QuadWild sees it with only the user's counts pinned: QuadWild chooses every other edge of its
                // sources itself, whatever it chose in an earlier round
                Dictionary<int, int> userPins = _gmshData.EdgeIdNumElements
                    .Where(entry => _userPinnedEdgeIds == null || _userPinnedEdgeIds.Contains(entry.Key))
                    .ToDictionary(entry => entry.Key, entry => entry.Value);
                HashSet<int> wallSurfaceIds = new HashSet<int>(walls.Select(wall => wall.SurfaceId));
                HashSet<int> alwaysFixedEdgeIds = GetAlwaysFixedQuadWildEdgeIds(_sweepBlocks, walls, userPins);
                // A source is meshed again with the edges the walls moved fixed, so a source whose one free edge carries
                // the count QuadWild chose in an earlier round has no free edge left once the walls move it - surface 2
                // of Overlap-7 of SweepQW sweep_66 went from 11 to an odd total - and needs the even total as well; the
                // row holds without a change while the walls leave the edge as QuadWild meshed it
                foreach (var surfaceId in _quadWildSourceIds)
                {
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out _, out edgeIds);
                    edgeIds = edgeIds.Select(id => Math.Abs(id)).Distinct().ToArray();
                    int[] freeEdgeIds = edgeIds.Where(id => !IsQuadWildEdgeFixed(id, alwaysFixedEdgeIds, wallSurfaceIds))
                                               .ToArray();
                    if (freeEdgeIds.Length == 0 || (freeEdgeIds.Length == 1 && IsQuadWildChosenCount(freeEdgeIds[0])))
                        problem.AddEvenSum("QuadWild Surface " + surfaceId, IntervalRowTierEnum.Hard, edgeIds);
                    // QuadWild lays its own patches over the source and has to reach the counts given on its edges with
                    // them; given fewer than gmsh measured, the patches of sweep_30 found no layout at all
                    foreach (var edgeId in edgeIds.Where(problem.EdgeIdTarget.ContainsKey))
                        problem.SetDownWeight(edgeId, _quadWildDownWeight);
                }
            }
            // The counts that do not move, and the ones QuadWild chose in an earlier round, which the walls follow unless
            // a row makes them move: the group is then meshed again with the edge fixed at the solved count
            int[] problemEdgeIds = problem.EdgeIds.Where(id => !IsPatchVariable(id)).ToArray();
            foreach (var edgeId in problemEdgeIds)
            {
                if (heldDirectionEdgeIdNumOfElements != null &&
                    heldDirectionEdgeIdNumOfElements.TryGetValue(edgeId, out count)) problem.FixEdge(edgeId, count);
                else if (IsFixedEdgeCount(edgeId) && (_userPinnedEdgeIds == null || _userPinnedEdgeIds.Contains(edgeId)))
                    problem.FixEdge(edgeId, _gmshData.EdgeIdNumElements[edgeId]);
                else if (_quadWildSourceIds.Count > 0 && _gmshData.EdgeIdNumElements.ContainsKey(edgeId))
                    problem.SetWeight(edgeId, _chosenCountWeight);
            }
            // A curved edge keeps the elements the curvature setting gives it on its 1D mesh: one for every part of a
            // full turn per element it turns by, and no more than its 1D mesh has. A straight edge is no longer sized
            // by the curvature of a face it bounds, so the straight side across a structured source from an arc can
            // be the coarser one, and the arc would take its count: two quadrilaterals across a half circle fold. The
            // sources QuadWild meshes keep their curves by QuadWild's own minimum, which the rounds settle on
            double elementsPerTurn = Gmsh.Option.GetNumber("Mesh.MeshSizeFromCurvature");
            if (elementsPerTurn > 0 && _quadWildSourceIds.Count == 0)
            {
                foreach (var edgeId in problemEdgeIds)
                {
                    int minimum = Math.Min((int)Math.Ceiling(GetTurningAngleDeg(edgeId) * elementsPerTurn / 360 - 1E-6),
                                           SweepWallTopology.GetElementCount(edgeId));
                    if (minimum > 1) problem.SetMinimum(edgeId, minimum);
                }
            }
            // No edge is lowered below the count that keeps its elements within the maximum element size
            foreach (var entry in GetMaxSizeCounts(problemEdgeIds.ToDictionary(edgeId => edgeId,
                                                                               SweepWallTopology.GetElementCount)))
                problem.SetMaxSizeCount(entry.Key, entry.Value);
            if (_preCurvedSweepCounts != null) AddCurvedSweepSourceRows(problem, patchLayouts);
            AddSweepMirrorRows(problem, pieceTargetCounts, patchLayouts);
            return problem;
        }
        /// <summary>
        /// What the curved patch sources and the transition strips ask of the counts once they join, as the curved shell
        /// faces do: an edge two of them share, or of one given up, keeps the count it had before; every other edge and
        /// every cut of a curved source keeps a share of it (GetCurvedPatchMinimumCount), a cut no fewer elements than the
        /// curvature along it asks for; the rows of a strip carry as many elements on either side, the sides of one edge as
        /// many as before and MinNumOfStripRows at least, and its other two sides keep their counts.
        /// </summary>
        private void AddCurvedSweepSourceRows(IntervalProblem problem,
                                              List<Tuple<PatchFace, PatchCountLayout>> patchLayouts)
        {
            int countBefore;
            foreach (var edgeId in _heldCurvedSweepEdgeIds)
            {
                if (!problem.EdgeIdFixedCount.ContainsKey(edgeId) && _preCurvedSweepCounts.TryGetValue(edgeId, out countBefore))
                    problem.FixEdge(edgeId, countBefore);
            }
            double elementsPerTurn = Gmsh.Option.GetNumber("Mesh.MeshSizeFromCurvature");
            foreach (var entry in patchLayouts.Where(entry => entry.Item1.IsCharted))
            {
                foreach (var edgeId in entry.Item1.LoopEdgeIds.SelectMany(ids => ids))
                {
                    if (problem.EdgeIdFixedCount.ContainsKey(edgeId) ||
                        !_preCurvedSweepCounts.TryGetValue(edgeId, out countBefore)) continue;
                    problem.RaiseMinimum(edgeId, GetCurvedPatchMinimumCount(countBefore));
                }
                int[] cutIds = entry.Item2.CutIds;
                for (int c = 0; c < cutIds.Length; c++)
                    problem.RaiseMinimum(cutIds[c], Math.Max(GetCurvedPatchMinimumCount(entry.Item2.Targets[cutIds[c]]),
                                                             entry.Item1.GetCutMinimum(c, elementsPerTurn)));
            }
            foreach (var face in _patchSources.Values.Where(face => face.IsLaidAsStrip).OrderBy(face => face.FaceId))
            {
                int rowSide;
                if (!_stripSweepRowSides.TryGetValue(face.FaceId, out rowSide)) continue;
                int[][] sides = GetStripSideEdgeIds(face);
                for (int side = 0; side < 4; side++)
                {
                    foreach (var edgeId in sides[side])
                    {
                        if (problem.EdgeIdFixedCount.ContainsKey(edgeId)) continue;
                        if (side % 2 != rowSide) problem.FixEdge(edgeId, _stripSweepHeldCounts[edgeId]);
                        else if (_preCurvedSweepCounts.TryGetValue(edgeId, out countBefore))
                            problem.RaiseMinimum(edgeId, sides[side].Length == 1 ?
                                                         Math.Max(GmshPatchMesher.MinNumOfStripRows, countBefore) :
                                                         GetCurvedPatchMinimumCount(countBefore));
                    }
                }
                problem.AddEqualSums(_patchRowPrefix + face.FaceId + " strip rows", IntervalRowTierEnum.Structured,
                                     sides[rowSide], sides[rowSide + 2], face.FaceId);
            }
        }
        /// <summary>
        /// The counts of the sweep once its curved patch sources and its sources submapped with turns found by search have
        /// joined, as the curved shell faces and the searched ones join the balance of a shell last: the counts of the
        /// solution held as the problem shows them (AddCurvedSweepSourceRows), every row of the walls and the levels kept.
        /// A curved source the boundary rule refuses patches for, or whose patches the counts leave unequal, is laid as
        /// its transition strip where it has one and the counts are solved again; one with no strip, or a strip the counts
        /// leave no room, is meshed free and its edges get back the counts they had. Returns the solution of the sweep
        /// without them when they would not hold together, the curved sources then meshed free.
        /// </summary>
        private IntervalSolution SolveCurvedSweepSources(List<SweepWall> walls, List<SweepChain> chains,
                                                         List<int> chainBlockIndices,
                                                         Dictionary<int, int> heldDirectionEdgeIdNumOfElements,
                                                         ref IntervalProblem problem, IntervalSolution solution)
        {
            bool hasSearchedSources = _sources.Submaps.Values.Any(face => face.HasSearchedTurns);
            if (!solution.HasCounts || (!hasSearchedSources && !_patchSources.Values.Any(face => face.IsCharted)))
                return solution;
            _preCurvedSweepCounts = solution.EdgeIdNumOfElements.Where(entry => !IsPatchVariable(entry.Key))
                                            .ToDictionary(entry => entry.Key, entry => entry.Value);
            Func<int, int> getSolvedCount = edgeId => _preCurvedSweepCounts[edgeId];
            // A curved source whose patches would put another number of elements at a point of its boundary than the
            // boundary rule gives it is laid as its transition strip, or meshed free, before it moves any count
            foreach (var face in _patchSources.Values.Where(face => face.IsCharted).OrderBy(face => face.FaceId).ToArray())
            {
                int[] faceEdgeIds = face.LoopEdgeIds.SelectMany(ids => ids).ToArray();
                string smoothReason = face.GetBoundaryCountReason(e => faceEdgeIds[e]);
                if (smoothReason == null) continue;
                if (face.StripCorners == null || !TryLayStripSweepSource(face, getSolvedCount, out _))
                    GiveUpCurvedSweepSource(face, smoothReason);
            }
            // An edge two curved sources share keeps its count, so that the mesher refusing one of them later leaves the
            // other on the counts it had
            foreach (var edgeId in _patchSources.Values.Where(face => face.IsCharted)
                                                .SelectMany(face => face.LoopEdgeIds.SelectMany(ids => ids).Distinct())
                                                .GroupBy(edgeId => edgeId).Where(group => group.Count() > 1)
                                                .Select(group => group.Key))
                _heldCurvedSweepEdgeIds.Add(edgeId);
            int maxNumOfRounds = 2 * _patchSources.Count + 2;
            for (int round = 0; round < maxNumOfRounds; round++)
            {
                IntervalProblem curvedProblem = GetSweepIntervalProblem(walls, chains, chainBlockIndices,
                                                                        heldDirectionEdgeIdNumOfElements);
                IntervalSolution curvedSolution;
                try
                {
                    curvedSolution = SolveSweepIntervals(curvedProblem);
                }
                catch (CaeException)
                {
                    curvedSolution = null;
                }
                if (curvedSolution == null || !curvedSolution.HasCounts || _intervalConflict != null) break;
                Func<int, int> getCount = edgeId => curvedSolution.EdgeIdNumOfElements[edgeId];
                HashSet<int> unequalSurfaceIds = new HashSet<int>(curvedSolution.ViolatedRows
                    .Where(row => row.Name.StartsWith(_patchRowPrefix)).Select(row => row.SurfaceId));
                Dictionary<PatchFace, string> givenUp = new Dictionary<PatchFace, string>();
                bool laidAsStrip = false;
                string reason;
                foreach (var face in _patchSources.Values.Where(face => face.IsCharted).OrderBy(face => face.FaceId)
                                                 .ToArray())
                {
                    reason = null;
                    if (face.IsLaidAsStrip)
                    {
                        reason = unequalSurfaceIds.Contains(face.FaceId) ?
                                 "the numbers of elements set on its edges leave the rows of its transition strip unequal" :
                                 GetStripCountReason(face, _stripSweepRowSides[face.FaceId], getCount);
                        if (reason != null) givenUp.Add(face, reason);
                    }
                    else if (!unequalSurfaceIds.Contains(face.FaceId)) continue;
                    // A curved source whose patches are given up is laid as its transition strip in the next round
                    else if (face.StripCorners != null && TryLayStripSweepSource(face, getCount, out reason))
                        laidAsStrip = true;
                    else givenUp.Add(face, reason ?? "the numbers of elements set on its edges leave the sides of its " +
                                                     "patches unequal");
                }
                if (givenUp.Count == 0 && !laidAsStrip)
                {
                    problem = curvedProblem;
                    return curvedSolution;
                }
                foreach (var entry in givenUp) GiveUpCurvedSweepSource(entry.Key, entry.Value);
            }
            // The curved sources cannot be kept with the others: they are meshed free on the counts settled without them
            _intervalConflict = null;
            foreach (var face in _patchSources.Values.Where(face => face.IsCharted).OrderBy(face => face.FaceId).ToArray())
                GiveUpCurvedSweepSource(face, "its numbers of elements cannot agree with those of the sweep");
            foreach (var face in _sources.Submaps.Values.Where(face => face.HasSearchedTurns).ToArray())
                FreeSubmapSource(face.FaceId, "its numbers of elements cannot agree with those of the sweep");
            _preCurvedSweepCounts = null;
            return solution;
        }
        /// <summary>
        /// Lays the curved source as its transition strip on the counts: the two opposite sides of its strip held at
        /// different numbers of elements are kept, and the other two are its rows. False with the reason when no two
        /// sides are.
        /// </summary>
        private bool TryLayStripSweepSource(PatchFace face, Func<int, int> getCount, out string reason)
        {
            int[][] sides = GetStripSideEdgeIds(face);
            HashSet<int> faceEdgeIds = new HashSet<int>(sides.SelectMany(side => side));
            int rowSide = GetStripRowSide(sides, faceEdgeIds, getCount);
            if (rowSide < 0)
            {
                reason = "its transition strip has no two opposite sides held at different numbers of elements";
                return false;
            }
            reason = null;
            face.IsLaidAsStrip = true;
            _stripSweepRowSides[face.FaceId] = rowSide;
            for (int side = 0; side < 4; side++)
            {
                if (side % 2 == rowSide) continue;
                foreach (var edgeId in sides[side]) _stripSweepHeldCounts[edgeId] = getCount(edgeId);
            }
            return true;
        }
        /// <summary>
        /// Meshes the curved patch source free: its edges get back the counts they had before the curved sources joined.
        /// </summary>
        private void GiveUpCurvedSweepSource(PatchFace face, string reason)
        {
            if (!_patchSources.Remove(face.FaceId)) return;
            face.IsLaidAsStrip = false;
            _stripSweepRowSides.Remove(face.FaceId);
            if (_preCurvedSweepCounts != null)
                _heldCurvedSweepEdgeIds.UnionWith(face.LoopEdgeIds.SelectMany(ids => ids));
            WritePatchFreeMessage(face.FaceId, reason);
        }
        /// <summary>
        /// Finds the mirror planes of the swept part and adds what they ask of the counts to the problem, at the
        /// preferred tier: the same count on a piece of an edge and on its image, and the sums a mirrored grid needs on
        /// the structured sources. The pieces of the edges that are split for the planes join the problem under
        /// negative ids, with the numbers they aim at. The stretches the circles of a flat ring face each other along,
        /// between the points both have, carry as many elements, at the structured tier above the mirror. The sources
        /// QuadWild meshes are not mirrored.
        /// </summary>
        private void AddSweepMirrorRows(IntervalProblem problem, Dictionary<int, int> pieceTargetCounts,
                                        List<Tuple<PatchFace, PatchCountLayout>> patchLayouts)
        {
            _mirrorPlanes = new List<GmshMirrorPlane>();
            if (!_isOCC || _quadWildSourceIds.Count > 0 || _sweepBlocks == null) return;
            HashSet<int> edgeIds = new HashSet<int>(problem.EdgeIds.Where(id => !IsPatchVariable(id)));
            Dictionary<int, int> counts = edgeIds.ToDictionary(edgeId => edgeId, SweepWallTopology.GetElementCount);
            HashSet<int> pinnedEdgeIds = new HashSet<int>(edgeIds.Where(edgeId =>
                IsFixedEdgeCount(edgeId) && (_userPinnedEdgeIds == null || _userPinnedEdgeIds.Contains(edgeId))));
            _mirrorPlanes = GetMirrorPlanes(counts, counts, pinnedEdgeIds);
            IEnumerable<int> structuredSourceIds =
                _sweepBlocks.SelectMany(block => block.SourceSurfaceIds).Where(_transfiniteSurfaceIds.Contains)
                            .Concat(_sources.Structured.Keys).Concat(_sources.Submaps.Keys)
                            .Concat(_sources.Rings.Keys).Distinct().OrderBy(id => id).ToArray();
            MirrorCountRows rows = GetMirrorCountRows(edgeIds, edgeId => problem.EdgeIdTarget[edgeId],
                                                      structuredSourceIds,
                                                      _sources.Lenses.Keys.OrderBy(id => id).ToArray(),
                                                      _sources.Submaps.Values);
            if (rows == null) return;
            foreach (var entry in rows.PieceTargets) pieceTargetCounts[entry.Key] = entry.Value;
            // A patch source split along its own mirror line that a mirror plane of the part maps onto itself the same
            // way is asked for equal counts on the two sides of the line, as such a shell face is
            foreach (var entry in patchLayouts)
            {
                if (IsPatchFaceMirrored(entry.Item1)) rows.EqualSides.AddRange(entry.Item2.MirrorRows);
            }
            for (int i = 0; i < rows.EqualSides.Count; i++)
                problem.AddEqualSums("Mirrored edges " + i, IntervalRowTierEnum.Preferred, rows.EqualSides[i][0],
                                     rows.EqualSides[i][1]);
            for (int i = 0; i < rows.MultipleSides.Count; i++)
                problem.AddEvenSum("Mirrored total " + i, IntervalRowTierEnum.Preferred, rows.MultipleSides[i].Item1,
                                   rows.MultipleSides[i].Item2);
            // The circles of a flat ring carry as many elements between the points both have, the image of a vertex
            // split into one circle among them: a circle its own mirror image would split its count evenly there,
            // where the other circle, not mirrored alike, does not
            GmshMirrorSplits splits = _mirrorPlanes[0].Splits;
            int stretchIndex = 0;
            foreach (var stretch in GmshRingLoopSpacing.GetFacingStretches(
                         _sweepBlocks.SelectMany(block => block.SourceSurfaceIds.Concat(block.TargetSurfaceIds)), splits))
            {
                if (!stretch.Item2.Concat(stretch.Item3).All(id => edgeIds.Contains(splits.GetEdgeId(id)))) continue;
                problem.AddEqualSums(_ringRowPrefix + stretch.Item1 + " stretch " + stretchIndex++,
                                     IntervalRowTierEnum.Structured, stretch.Item2, stretch.Item3, stretch.Item1);
            }
        }
        /// <summary>
        /// The graph of the counts, walked back: the edges of the source sides every edge of a wall's target side is
        /// reached from, and the edges a transfinite source ties to an edge. The target edges are returned as well.
        /// </summary>
        private static Dictionary<int, HashSet<int>> GetFeedingEdgeIds(List<SweepWall> walls, List<int[]> tiedEdgeGroups,
                                                                       out HashSet<int> targetEdgeIds)
        {
            HashSet<int> feeding;
            HashSet<int> targets = new HashSet<int>();
            Dictionary<int, HashSet<int>> edgeIdFeedingEdgeIds = new Dictionary<int, HashSet<int>>();
            Action<int, IEnumerable<int>> addFeeding = (edgeId, feedingEdgeIds) =>
            {
                if (!edgeIdFeedingEdgeIds.TryGetValue(edgeId, out feeding))
                    edgeIdFeedingEdgeIds.Add(edgeId, feeding = new HashSet<int>());
                feeding.UnionWith(feedingEdgeIds.Where(id => id != edgeId));
            };
            foreach (var wall in walls)
            {
                if (wall.SourceEdgeIds.Length == 0 || wall.TargetEdgeIds.Length == 0) continue;
                targets.UnionWith(wall.TargetEdgeIds);
                foreach (var edgeId in wall.TargetEdgeIds) addFeeding(edgeId, wall.SourceEdgeIds);
            }
            if (tiedEdgeGroups != null)
            {
                foreach (var group in tiedEdgeGroups)
                {
                    foreach (var edgeId in group) addFeeding(edgeId, group);
                }
            }
            targetEdgeIds = targets;
            return edgeIdFeedingEdgeIds;
        }
        /// <summary>
        /// The edge lying opposite the given one across one face it bounds - the one sharing neither of its
        /// vertices. A side split into several edges names no single one and gives nothing.
        /// </summary>
        private static bool TryGetOppositeEdgeId(int edgeId, int faceId, int[] edgeVertexIds,
                                                 out int oppositeEdgeId)
        {
            oppositeEdgeId = -1;
            int[] faceEdgeIds;
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(2, faceId, out _, out faceEdgeIds);
            HashSet<int> vertices = new HashSet<int>(edgeVertexIds);
            //
            foreach (var otherEdgeId in faceEdgeIds)
            {
                if (otherEdgeId == edgeId) continue;
                Gmsh.Model.GetAdjacencies(1, otherEdgeId, out _, out vertexIds);
                bool touches = false;
                foreach (var vertexId in vertexIds)
                {
                    if (vertices.Contains(vertexId)) { touches = true; break; }
                }
                if (touches) continue;
                if (oppositeEdgeId >= 0) { oppositeEdgeId = -1; return false; }
                oppositeEdgeId = otherEdgeId;
            }
            return oppositeEdgeId >= 0;
        }
        /// <summary>
        /// Every count in one table, the later tables overriding the earlier.
        /// </summary>
        private static Dictionary<int, int> MergeEdgeElements(params Dictionary<int, int>[] tables)
        {
            Dictionary<int, int> edgeIdNumOfElements = new Dictionary<int, int>();
            foreach (var table in tables)
            {
                foreach (var entry in table) edgeIdNumOfElements[entry.Key] = entry.Value;
            }
            return edgeIdNumOfElements;
        }
        private static int GetSideElementCount(int[] edgeIds, Dictionary<int, int> edgeIdNumOfElements)
        {
            int numOfElements;
            int count = 0;
            foreach (var edgeId in edgeIds)
            {
                if (edgeIdNumOfElements.TryGetValue(edgeId, out numOfElements)) count += numOfElements;
            }
            return count;
        }
        /// <summary>
        /// Checks that every wall is a grid before gmsh is asked to lay one over it: the two sides across the
        /// sweep carry the same number of elements between them, and so do the two sides along it. Gmsh
        /// refuses such a wall with a message naming a surface number and nothing else, and carries on to
        /// fail elsewhere, so the counts are checked here where the wall can still be named by what it is.
        /// </summary>
        private static void CheckWallElementCounts(List<SweepWall> walls, List<SweepChain> chains,
                                                   Dictionary<int, int> edgeIdNumOfElements)
        {
            int numOfElements;
            Dictionary<int, int> edgeIdChainIndex = new Dictionary<int, int>();
            for (int c = 0; c < chains.Count; c++)
            {
                foreach (var edgeId in chains[c].EdgeIds) edgeIdChainIndex[edgeId] = c;
            }
            foreach (var wall in walls)
            {
                // Across the sweep: the source side against the target side
                int sourceCount = GetSideElementCount(wall.SourceEdgeIds, edgeIdNumOfElements);
                int targetCount = GetSideElementCount(wall.TargetEdgeIds, edgeIdNumOfElements);
                if (wall.SourceEdgeIds.Length > 0 && wall.TargetEdgeIds.Length > 0 && sourceCount != targetCount)
                    throw new CaeException(GetWallCountMessage(wall.SurfaceId, "across the sweep direction",
                                                               sourceCount, targetCount, wall.SourceEdgeIds,
                                                               wall.TargetEdgeIds, edgeIdNumOfElements));
                // Along the sweep: the two sides, each of them one chain however many edges it is made of
                int chainIndex;
                List<int> sideEdgeIds;
                Dictionary<int, int> chainIndexCount = new Dictionary<int, int>();
                Dictionary<int, List<int>> chainIndexEdgeIds = new Dictionary<int, List<int>>();
                foreach (var edgeId in wall.DirectionEdgeIds)
                {
                    if (!edgeIdNumOfElements.TryGetValue(edgeId, out numOfElements)) continue;
                    if (!edgeIdChainIndex.TryGetValue(edgeId, out chainIndex)) chainIndex = -edgeId;
                    chainIndexCount.TryGetValue(chainIndex, out int count);
                    chainIndexCount[chainIndex] = count + numOfElements;
                    if (!chainIndexEdgeIds.TryGetValue(chainIndex, out sideEdgeIds))
                    {
                        sideEdgeIds = new List<int>();
                        chainIndexEdgeIds.Add(chainIndex, sideEdgeIds);
                    }
                    sideEdgeIds.Add(edgeId);
                }
                if (chainIndexCount.Count != 2) continue;
                //
                int[] chainIndices = chainIndexCount.Keys.ToArray();
                int firstCount = chainIndexCount[chainIndices[0]];
                int secondCount = chainIndexCount[chainIndices[1]];
                if (firstCount != secondCount)
                    throw new CaeException(GetWallCountMessage(wall.SurfaceId, "along the sweep direction",
                                                               firstCount, secondCount,
                                                               chainIndexEdgeIds[chainIndices[0]].ToArray(),
                                                               chainIndexEdgeIds[chainIndices[1]].ToArray(),
                                                               edgeIdNumOfElements));
            }
        }
        /// <summary>
        /// The message of a wall that is no grid, with the surface and the edges of the two sides named by their
        /// gmsh tags, which the message is renamed from on its way out.
        /// </summary>
        private static string GetWallCountMessage(int surfaceId, string what, int first, int second,
                                                  int[] firstEdgeIds, int[] secondEdgeIds,
                                                  Dictionary<int, int> edgeIdNumOfElements)
        {
            return "The sweep side surface " + surfaceId + " cannot be meshed: its two sides " + what +
                   " were given " + first + " and " + second + " elements (" +
                   DescribeEdgeCounts(firstEdgeIds, edgeIdNumOfElements) + "; " +
                   DescribeEdgeCounts(secondEdgeIds, edgeIdNumOfElements) + "), and a structured grid needs " +
                   "the same number on both. Select the source surfaces by hand, or split the part so that each " +
                   "piece is swept on its own.";
        }
        private static string DescribeEdgeCounts(int[] edgeIds, Dictionary<int, int> edgeIdNumOfElements)
        {
            int numOfElements;
            List<string> items = new List<string>();
            foreach (var edgeId in edgeIds)
            {
                if (!edgeIdNumOfElements.TryGetValue(edgeId, out numOfElements)) continue;
                items.Add("edge " + edgeId + ": " + numOfElements);
            }
            return string.Join(", ", items);
        }
        /// <summary>
        /// Reports the quality of the finished mesh, whatever produced it.
        ///
        /// The measure is gmsh's own minSICN, the signed inverse condition number: 1 for an ideal
        /// element, 0 for a degenerate one and negative for an inverted one. The mesh is only
        /// reported on, whatever produced it, so that the inverted elements can be shown on it.
        /// </summary>
        private void ReportMeshQuality()
        {
            try
            {
                int[] elementTypes;
                IntPtr[][] elementTags;
                IntPtr[][] nodeTags;
                string elementKind = "solid";
                Gmsh.Model.Mesh.GetElements(out elementTypes, out elementTags, out nodeTags, 3, -1);
                if (elementTags.Length == 0)
                {
                    Gmsh.Model.Mesh.GetElements(out elementTypes, out elementTags, out nodeTags, 2, -1);
                    elementKind = "shell";
                }
                //
                int count = 0;
                for (int i = 0; i < elementTags.Length; i++) if (elementTags[i] != null) count += elementTags[i].Length;
                if (count == 0) return;
                //
                int index = 0;
                IntPtr[] allElementTags = new IntPtr[count];
                for (int i = 0; i < elementTags.Length; i++)
                {
                    Array.Copy(elementTags[i], 0, allElementTags, index, elementTags[i].Length);
                    index += elementTags[i].Length;
                }
                //
                double[] qualities;
                Gmsh.Model.Mesh.GetElementQualities(allElementTags, out qualities, "minSICN");
                if (qualities == null || qualities.Length != count) return;
                //
                double sum = 0;
                double minimum = double.MaxValue;
                int numInvalid = 0;
                for (int i = 0; i < qualities.Length; i++)
                {
                    if (qualities[i] < minimum) minimum = qualities[i];
                    sum += qualities[i];
                    if (qualities[i] <= 0) numInvalid++;
                }
                //
                _writeOutput?.Invoke("Number of " + elementKind + " elements: " + count);
                _writeOutput?.Invoke("Element quality (min SICN): min " + Math.Round(minimum, 4) +
                                     ", average " + Math.Round(sum / count, 4));
                if (numInvalid > 0)
                    _writeOutput?.Invoke("Warning: " + numInvalid + " inverted or degenerate element/s.");
            }
            catch (Exception ex)
            {
                _writeOutput?.Invoke("The mesh quality could not be evaluated: " + ex.Message);
            }
        }
        public static void GetSurfaceItems(out Dictionary<int, int[]> surfaceIdEdgeIds,
                                            out Dictionary<int, int[]> surfaceIdVertexIds)
        {
            Tuple<int, int>[] surfaceDimTags = Gmsh.Model.OCC.GetEntities(2);
            //
            int[] edgeIds;
            int[] vertexIds;
            HashSet<int> allVertexIds;
            surfaceIdEdgeIds = new Dictionary<int, int[]>();
            surfaceIdVertexIds = new Dictionary<int, int[]>();
            //
            foreach (var surfaceDimTag in surfaceDimTags)
            {
                Gmsh.Model.GetAdjacencies(2, surfaceDimTag.Item2, out _, out edgeIds);
                surfaceIdEdgeIds.Add(surfaceDimTag.Item2, edgeIds);
                //
                allVertexIds = new HashSet<int>();
                foreach (var edgeId in edgeIds)
                {
                    Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                    allVertexIds.UnionWith(vertexIds);
                }
                surfaceIdVertexIds.Add(surfaceDimTag.Item2, allVertexIds.ToArray());
            }
        }
        private void SetTransfiniteSurfaces(bool transfiniteThreeSided, bool transfiniteFourSided, bool transfiniteVolume,
                                            double transfiniteAngleDeg, bool recombine,
                                            GmshAlgorithmRecombineEnum recombineAlgorithm)
        {
            int[] volumeIds;
            int[] edgeIds;
            int[][] edgeVertexIds;
            int[] vertexIds;
            HashSet<int> surfaceVertexIds = new HashSet<int>();
            //bool invertEdge;
            int edgeDim = 1;
            int edgeId;
            int surfaceDim = 2;
            int surfaceId;
            int volumeId;
            double edgeLength;
            double[] edgeLengths;
            //
            GmshEdge edge;
            GmshEdge existingEdge;
            Dictionary<int, GmshEdge> edgeIdEdge = new Dictionary<int, GmshEdge>();
            GmshSurface surface;
            Dictionary<int, GmshSurface> surfaceIdSurface = new Dictionary<int, GmshSurface>();
            GmshVolume volume;
            GmshVolume existingVolume;
            Dictionary<int, GmshVolume> volumeIdVolume = new Dictionary<int, GmshVolume>();
            //
            Tuple<int, int>[] vertexDimTags;
            Tuple<int, int>[] edgeDimTags;
            Tuple<int, int>[] surfaceDimTags;
            Tuple<int, int>[] volumeDimTags;
            //
            Gmsh.Model.GetEntities(out vertexDimTags, 0);
            Gmsh.Model.GetEntities(out edgeDimTags, 1);
            Gmsh.Model.GetEntities(out surfaceDimTags, 2);
            Gmsh.Model.GetEntities(out volumeDimTags, 3);
            HashSet<int> surfaceIdsWithInternalCurves = GetSurfaceIdsWithInternalCurves(surfaceDimTags);
            // Collect volume faces
            foreach (var surfaceDimTag in surfaceDimTags)
            {
                surfaceId = surfaceDimTag.Item2;
                if (surfaceIdSurface.ContainsKey(surfaceId)) continue;
                //
                Gmsh.Model.GetAdjacencies(surfaceDim, surfaceId, out volumeIds, out edgeIds);
                // Get edge orientations
                //Gmsh.GetBoundary(new Tuple<int, int>[] { new Tuple<int, int>(surfaceDim, surfaceId) },
                //                 out edgeDimTags, false, true, false);
                // Surface
                surfaceVertexIds.Clear();
                edgeVertexIds = new int[edgeIds.Length][];
                edgeLengths = new double[edgeIds.Length];
                for (int j = 0; j < edgeIds.Length; j++)
                {
                    edgeId = edgeIds[j];
                    //
                    Gmsh.Model.GetAdjacencies(edgeDim, edgeId, out _, out vertexIds);
                    //
                    Array.Sort(vertexIds);
                    //
                    if (_isOCC) Gmsh.Model.OCC.GetMass(edgeDim, edgeId, out edgeLength);
                    else edgeLength = 1;
                    edge = new GmshEdge(edgeId, vertexIds, surfaceId, edgeLength);
                    edgeLengths[j] = edgeLength;
                    //
                    if (edgeIdEdge.TryGetValue(edgeId, out existingEdge))
                        existingEdge.SurfaceIds.UnionWith(edge.SurfaceIds);
                    else edgeIdEdge.Add(edge.Id, edge);
                    //
                    edgeVertexIds[j] = edge.VertexIds;
                    surfaceVertexIds.UnionWith(vertexIds);
                }
                //
                for (int i = 0; i < volumeIds.Length; i++)
                {
                    volumeId = volumeIds[i];
                    volume = new GmshVolume(volumeId, surfaceId);
                    //
                    if (volumeIdVolume.TryGetValue(volumeId, out existingVolume))
                        existingVolume.SurfaceIds.UnionWith(volume.SurfaceIds);
                    else volumeIdVolume.Add(volume.Id, volume);
                }
                //
                surface = new GmshSurface(surfaceId, surfaceVertexIds.ToArray(), edgeIds, edgeLengths, edgeVertexIds);
                if (surfaceIdsWithInternalCurves.Contains(surfaceId) || _tetrahedralSurfaceIds.Contains(surfaceId))
                    surface.Transfinite = false;
                surfaceIdSurface.Add(surface.Id, surface);
            }
            // Check if a volume is a transfinite volume                                                                            
            foreach (var entry in volumeIdVolume)
            {
                volumeId = entry.Key;
                volume = entry.Value;
                //
                if (!transfiniteVolume) volume.Transfinite = false;
                else if (volumeId > 0) volume.Transfinite = true;
                else volume.Transfinite = false;
                //
                if (volume.SurfaceIds.Count == 5 || volume.SurfaceIds.Count == 6)
                {
                    foreach (var volSurfaceId in volume.SurfaceIds)
                    {
                        surface = surfaceIdSurface[volSurfaceId];
                        if (surface.Transfinite)
                        {
                            if (surface.ThreeSided && transfiniteThreeSided) volume.TriSurfIds.Add(volSurfaceId);
                            else if (surface.FourSided && transfiniteFourSided) volume.QuadSurfIds.Add(volSurfaceId);
                        }
                        else { volume.Transfinite = false; break; }
                    }
                    if (volume.Transfinite)
                    {
                        if (!(volume.NumQuadSurfaces == 6 || (volume.NumTriSurfaces == 2 && volume.NumQuadSurfaces == 3)))
                            volume.Transfinite = false;
                    }
                }
                else volume.Transfinite = false;
                //
                if (volume.Transfinite)
                {
                    foreach (var volumeSurfaceId in volume.SurfaceIds) surfaceIdSurface[volumeSurfaceId].Recombine = true;
                }
                // Fix 5 sided volumes
                if (volume.Transfinite && volume.SurfaceIds.Count == 5)
                {
                    HashSet<int> connectingEdgeIds = new HashSet<int>();
                    foreach (var quadSurfaceId in volume.QuadSurfIds)
                        connectingEdgeIds.UnionWith(surfaceIdSurface[quadSurfaceId].EdgeIds);
                    foreach (var triSurfaceId in volume.TriSurfIds)
                        connectingEdgeIds.ExceptWith(surfaceIdSurface[triSurfaceId].EdgeIds);
                    //
                    surface = surfaceIdSurface[volume.TriSurfIds[0]];
                    int firstSurfaceVertexId = surface.VertexIds[0];
                    int secondSurfaceVertexId = -1;
                    //
                    foreach (var connectingEdgeId in connectingEdgeIds)
                    {
                        edge = edgeIdEdge[connectingEdgeId];
                        if (edge.VertexIds[0] == firstSurfaceVertexId) { secondSurfaceVertexId = edge.VertexIds[1]; break; }
                        else if (edge.VertexIds[1] == firstSurfaceVertexId) { secondSurfaceVertexId = edge.VertexIds[0]; break; }
                    }
                    //
                    if (secondSurfaceVertexId != -1)
                    {
                        surface = surfaceIdSurface[volume.TriSurfIds[1]];
                        surface.SetFirstVertexId(secondSurfaceVertexId);
                    }
                }
            }
            // Corner angles
            WithdrawTransfiniteOnCornerAngles(surfaceIdSurface, volumeIdVolume, transfiniteThreeSided, transfiniteFourSided,
                                              transfiniteAngleDeg);
            // The sources of a sweep are structured on the faces the one definition all meshers follow finds
            if (_sweepBlocks != null) SetStructuredSweepSources(surfaceIdSurface, surfaceIdsWithInternalCurves);
            // The caps of a five-faced volume mapped are meshed as three blocks of quads, and the volume by hexahedra
            if (transfiniteVolume && recombine && _transfiniteThreeSided == TransfiniteThreeSidedEnum.Mapped)
                SetThreeBlockPrisms(surfaceIdSurface, volumeIdVolume, edgeIdEdge);
            // Edge graph
            Node<GmshEdge> edgeNode;
            Graph<GmshEdge> edgeGraph = new Graph<GmshEdge>();
            Dictionary<int, Node<GmshEdge>> edgeIdNodeEdge = new Dictionary<int, Node<GmshEdge>>();
            // Add opposite edges as connections to graph
            foreach (var entry in surfaceIdSurface)
            {
                surface = entry.Value;
                if (surface.Transfinite)
                {
                    // Add nodes to graph
                    for (int i = 0; i < surface.EdgeIds.Length; i++)
                    {
                        edgeId = surface.EdgeIds[i];
                        if (!edgeIdNodeEdge.ContainsKey(edgeId))
                        {
                            edgeNode = new Node<GmshEdge>(edgeIdEdge[edgeId]);
                            edgeIdNodeEdge.Add(edgeId, edgeNode);
                            edgeGraph.AddNode(edgeNode);
                        }
                    }
                    // Add connections to graph
                    edgeGraph.AddUndirectedEdge(edgeIdNodeEdge[surface.OppositeEdgesA[0]],
                                                edgeIdNodeEdge[surface.OppositeEdgesA[1]]);
                    if (surface.OppositeEdgesB != null)
                    {
                        edgeGraph.AddUndirectedEdge(edgeIdNodeEdge[surface.OppositeEdgesB[0]],
                                                    edgeIdNodeEdge[surface.OppositeEdgesB[1]]);
                    }
                }
                
            }
            // Get groups of connected edges
            List<Graph<GmshEdge>> edgeGroups = edgeGraph.GetConnectedSubgraphs();
            // The sweep shares the numbers of elements pinned on its edges out over its walls itself
            bool sweep = _sweepBlocks != null || _gmshData.EdgeIdsBySweepLayer != null;
            if (!sweep) CheckPinnedTransfiniteEdgeCounts(surfaceIdSurface, transfiniteThreeSided, transfiniteFourSided);
            //
            int min;
            int max;
            int sum;
            int maxByRefinement;
            int numOfElements;
            int numOfNodes;
            int avgNumOfNodes;
            int fixedNumOfNodes;
            List<int> sizedEdgeIds = new List<int>();
            List<string> sizeConflicts = new List<string>();
            IntPtr[] nodeTagsIntPtr;
            double[] coor;
            // Create edge mesh to get the number of nodes for each edge
            GenerateMesh(1);
            //
            Dictionary<int, int> edgeIdNumOfNodes = new Dictionary<int, int>();
            foreach (var edgeGroup in edgeGroups)
            {
                if (edgeGroup.Nodes.Count <= 1) continue;
                //
                min = int.MaxValue;
                max = -int.MaxValue;
                maxByRefinement = -int.MaxValue;
                fixedNumOfNodes = -1;
                sizedEdgeIds.Clear();
                sum = 0;
                //
                foreach (var edgeNodeFromGroup in edgeGroup.Nodes)
                {
                    // Mesh refinement
                    if (_gmshData.EdgeIdNumElements.TryGetValue(edgeNodeFromGroup.Value.Id, out numOfElements)) // must be here
                    {
                        numOfNodes = numOfElements + 1;
                        if (numOfNodes > maxByRefinement) maxByRefinement = numOfNodes;
                        if (IsFixedEdgeCount(edgeNodeFromGroup.Value.Id)) fixedNumOfNodes = numOfNodes;
                        else sizedEdgeIds.Add(edgeNodeFromGroup.Value.Id);
                    }
                    else
                    {
                        // Only consider if there is no refinement found jet
                        if (maxByRefinement < 0)
                        {
                            Gmsh.Model.Mesh.GetNodes(out nodeTagsIntPtr, out coor, 1, edgeNodeFromGroup.Value.Id, true, false);
                            //
                            numOfNodes = nodeTagsIntPtr.Length;      // for 2 nodes there is only 1 element
                            if (numOfNodes < min) min = numOfNodes;
                            if (numOfNodes > max) max = numOfNodes;
                            sum += numOfNodes;
                        }
                    }
                }
                //
                if (maxByRefinement > 0) avgNumOfNodes = maxByRefinement;
                else avgNumOfNodes = (int)Math.Round((double)sum / edgeGroup.Nodes.Count, 0, MidpointRounding.AwayFromZero);
                //avgNumOfNodes = (int)Math.Round((min + max) / 2.0, 0, MidpointRounding.AwayFromZero);
                // A number of elements the user set is kept, and so is an element size, within the range of numbers that
                // keeps it; the sweep keeps both in its own solve
                if (!sweep && maxByRefinement > 0)
                {
                    string conflict = GetGroupCount(edgeGroup.Nodes.Select(node => node.Value.Id).ToArray(), fixedNumOfNodes,
                                                    sizedEdgeIds, surfaceIdSurface, ref avgNumOfNodes);
                    if (conflict != null) sizeConflicts.Add(conflict);
                }
                //
                foreach (var edgeNodeFromGroup in edgeGroup.Nodes)
                {
                    //if (avgNumOfNodes % 2 == 0)
                    //{
                    //    if (avgNumOfNodes >= 3) avgNumOfNodes -= 1;
                    //    else avgNumOfNodes += 1;
                    //}
                    // Change number of elements to an even number
                    if (recombine && (recombineAlgorithm == GmshAlgorithmRecombineEnum.SimpleFullQuad ||
                                      recombineAlgorithm == GmshAlgorithmRecombineEnum.BlossomFullQuad))
                    {
                        if (avgNumOfNodes % 2 == 0) avgNumOfNodes--;
                        if (avgNumOfNodes < 3) avgNumOfNodes = 3;
                    }
                    //
                    Gmsh.Model.Mesh.SetTransfiniteCurve(edgeNodeFromGroup.Value.Id, avgNumOfNodes);
                    edgeIdNumOfNodes[edgeNodeFromGroup.Value.Id] = avgNumOfNodes;
                }
            }
            // The error is named by the caller
            if (sizeConflicts.Count > 0)
                throw new CaeException(string.Join(Environment.NewLine, sizeConflicts) + Environment.NewLine +
                                       "Set element sizes and numbers of elements that agree on these edges, or switch " +
                                       "off the transfinite meshing of the 3-sided and 4-sided surfaces.");
            if (_threeBlockPrisms.Count > 0) BalanceThreeBlockPrismCaps(edgeGroups, edgeIdNumOfNodes);
            // Sweep mesh layers
            int count;
            if (_gmshData.EdgeIdsBySweepLayer != null)
            {
                foreach (var layer in _gmshData.EdgeIdsBySweepLayer)
                {
                    sum = 0;
                    count = 0;
                    foreach (var sweepEdgeId in layer)
                    {
                        if (edgeIdNumOfNodes.TryGetValue(sweepEdgeId, out numOfNodes))
                        {
                            sum += numOfNodes;
                            count++;
                        }
                    }
                    // A sweep line cut into several edges is not one layer, and the average would pin the
                    // same count on a segment of 2 and on a segment of 18. Such a layer is left to the sweep,
                    // which shares every line out over its segments by length in PrepareWallEdges
                    if (IsSweepLineCutIntoEdges(layer)) continue;
                    // A sweep layer whose edges all sit on faces that are neither 3 nor 4 sided -
                    // which is what a split source face produces - contributes nothing here. Without
                    // the guard the average is 0/0, and the resulting node count collapses the whole
                    // sweep direction to a single element. The sweep sets these edges itself later.
                    if (count == 0) continue;
                    avgNumOfNodes = (int)Math.Round((double)sum / count, 0, MidpointRounding.AwayFromZero);
                    //
                    foreach (var sweepEdgeId in layer)
                    {
                        Gmsh.Model.Mesh.SetTransfiniteCurve(sweepEdgeId, avgNumOfNodes);
                    }
                }
            }
            //
            Gmsh.Model.Mesh.Clear(); // must clear the mesh
            //
            foreach (var entry in surfaceIdSurface)
            {
                surface = entry.Value;
                // The source of a block that carries imprints, and every target, is meshed free, whatever its shape
                if (_freeMeshedSurfaceIds.Contains(surface.Id)) continue;
                //
                if (surface.Transfinite)
                {
                    // "Left", "Right", "AlternateLeft" and "AlternateRight"
                    if (surface.ThreeSided && transfiniteThreeSided)
                    {
                        Gmsh.Model.Mesh.SetTransfiniteSurface(surface.Id, "AlternateLeft", surface.VertexIds);
                        _transfiniteSurfaceIds.Add(surface.Id);
                    }
                    else if (surface.FourSided && transfiniteFourSided)
                    {
                        Gmsh.Model.Mesh.SetTransfiniteSurface(surface.Id, "AlternateLeft");
                        _transfiniteSurfaceIds.Add(surface.Id);
                    }
                    //
                    if (recombine && surface.Recombine) Gmsh.Model.Mesh.SetRecombine(2, surface.Id);
                    //
                    //Gmsh.Model.Mesh.SetSmoothing(2, surface.Id, 100);
                }
            }
            // A four-sided source with a side of several edges is given its corners, and a polar three-sided one its
            // corners from the collapsed one; a mapped three-sided one is meshed free first and its three blocks replace
            // that mesh
            foreach (var face in _sources.Structured.Values)
            {
                if (face.NumberOfSides == 4)
                    Gmsh.Model.Mesh.SetTransfiniteSurface(face.FaceId, "AlternateLeft", face.CornerNodeIds);
                else if (IsPolar(face))
                    Gmsh.Model.Mesh.SetTransfiniteSurface(face.FaceId, "AlternateLeft",
                                                          face.GetPolarCornerNodeIds(GetPolarCornerIndex(face)));
                else continue;
                _transfiniteSurfaceIds.Add(face.FaceId);
            }
            //
            foreach (var entry in volumeIdVolume)
            {
                if (entry.Value.Transfinite) Gmsh.Model.Mesh.SetTransfiniteVolume(entry.Key);
                //Gmsh.Mesh.SetOutwardOrientation(volumeDimTag.Item2);
            }
        }
        /// <summary>
        /// The five-faced transfinite volumes become prisms whose caps are meshed as three blocks of quads, like the
        /// three-sided faces of a shell, instead of the triangles gmsh collapses to one corner. The caps leave the edge
        /// graph, which would tie two of their sides together, and the volumes are not given to gmsh; the walls keep
        /// their structured grids.
        /// </summary>
        private void SetThreeBlockPrisms(Dictionary<int, GmshSurface> surfaceIdSurface,
                                         Dictionary<int, GmshVolume> volumeIdVolume, Dictionary<int, GmshEdge> edgeIdEdge)
        {
            Dictionary<int, int[]> edgeIdVertexIds = edgeIdEdge.ToDictionary(entry => entry.Key,
                                                                             entry => entry.Value.VertexIds);
            Func<GmshSurface, int[]> getCapEdgeIds = surface =>
                surface.EdgeIds.Where(edgeId => edgeIdVertexIds[edgeId].Distinct().Count() == 2).ToArray();
            foreach (var volume in volumeIdVolume.Values.OrderBy(volume => volume.Id))
            {
                if (!volume.Transfinite || volume.SurfaceIds.Count != 5 || volume.NumTriSurfaces != 2) continue;
                //
                GmshSurface bottom = surfaceIdSurface[volume.TriSurfIds[0]];
                GmshSurface top = surfaceIdSurface[volume.TriSurfIds[1]];
                Dictionary<int, int[]> wallSurfaceIdEdgeIds = volume.QuadSurfIds.ToDictionary(id => id,
                                                                    id => surfaceIdSurface[id].EdgeIds);
                GmshThreeBlockPrism prism = GmshThreeBlockPrism.Create(volume.Id, bottom.Id, getCapEdgeIds(bottom),
                                                                       top.Id, getCapEdgeIds(top), wallSurfaceIdEdgeIds,
                                                                       edgeIdVertexIds);
                if (prism == null) continue;
                //
                volume.Transfinite = false;
                bottom.Transfinite = false;
                top.Transfinite = false;
                _threeBlockPrisms.Add(prism);
            }
        }
        /// <summary>
        /// The sides of the prism caps balanced to numbers three blocks of quads fill: an even sum, with no side
        /// carrying as many elements as the other two. A side carries the number of the edges the walls tie it to,
        /// which is changed with it. Where the numbers the user set make that impossible, the meshing is refused.
        /// </summary>
        private void BalanceThreeBlockPrismCaps(List<Graph<GmshEdge>> edgeGroups, Dictionary<int, int> edgeIdNumOfNodes)
        {
            Dictionary<int, int[]> edgeIdGroupEdgeIds = new Dictionary<int, int[]>();
            foreach (var edgeGroup in edgeGroups)
            {
                int[] groupEdgeIds = edgeGroup.Nodes.Select(node => node.Value.Id).ToArray();
                foreach (var edgeId in groupEdgeIds) edgeIdGroupEdgeIds[edgeId] = groupEdgeIds;
            }
            Func<int, int[]> getGroupEdgeIds = edgeId =>
                edgeIdGroupEdgeIds.TryGetValue(edgeId, out int[] groupEdgeIds) ? groupEdgeIds : new int[] { edgeId };
            //
            int numOfNodes;
            IntPtr[] nodeTags;
            Dictionary<int, int> edgeIdCount = new Dictionary<int, int>();
            HashSet<int> pinnedEdgeIds = new HashSet<int>();
            List<TransfiniteSidePair> pairs = new List<TransfiniteSidePair>();
            List<TransfiniteSideTriple> triples = new List<TransfiniteSideTriple>();
            foreach (var prism in _threeBlockPrisms)
            {
                triples.Add(new TransfiniteSideTriple(prism.BottomFace.FaceId, prism.BottomFace.SideEdgeIds));
                foreach (var edgeId in prism.BottomFace.SideEdgeIds.SelectMany(side => side))
                {
                    if (edgeIdCount.ContainsKey(edgeId)) continue;
                    if (!edgeIdNumOfNodes.TryGetValue(edgeId, out numOfNodes))
                    {
                        Gmsh.Model.Mesh.GetNodes(out nodeTags, out _, 1, edgeId, true, false);
                        numOfNodes = nodeTags.Length;
                    }
                    edgeIdCount[edgeId] = Math.Max(1, numOfNodes - 1);
                    if (getGroupEdgeIds(edgeId).Any(IsFixedEdgeCount)) pinnedEdgeIds.Add(edgeId);
                }
            }
            // Sides the walls tie together carry one number
            int[] capEdgeIds = edgeIdCount.Keys.OrderBy(id => id).ToArray();
            for (int i = 0; i < capEdgeIds.Length; i++)
            {
                for (int j = i + 1; j < capEdgeIds.Length; j++)
                {
                    if (getGroupEdgeIds(capEdgeIds[i]).Contains(capEdgeIds[j]))
                        pairs.Add(new TransfiniteSidePair(0, new int[] { capEdgeIds[i] }, new int[] { capEdgeIds[j] }));
                }
            }
            //
            Dictionary<int, int> naturalCounts = new Dictionary<int, int>(edgeIdCount);
            List<TransfiniteSideTriple> unbalancedTriples;
            List<TransfiniteSidePair> unbalanced = TransfiniteEdgeCountBalancer.Balance(edgeIdCount, naturalCounts,
                                                                                         pinnedEdgeIds, pairs, triples,
                                                                                         out unbalancedTriples, null, null,
                                                                                         GetMaxSizeCounts(naturalCounts));
            if (unbalanced.Count > 0 || unbalancedTriples.Count > 0)
                throw new CaeException(GetUnbalancedSidesMessage(new List<TransfiniteSidePair>(), unbalancedTriples,
                                                                 edgeIdCount, pinnedEdgeIds,
                                                                 "Change the number of elements set on these edges."));
            //
            foreach (var entry in edgeIdCount)
            {
                if (entry.Value == naturalCounts[entry.Key]) continue;
                foreach (var edgeId in getGroupEdgeIds(entry.Key))
                {
                    Gmsh.Model.Mesh.SetTransfiniteCurve(edgeId, entry.Value + 1);
                    edgeIdNumOfNodes[edgeId] = entry.Value + 1;
                }
            }
        }
        /// <summary>
        /// Which sweep sources are structured: the faces the one definition all meshers follow found, by the
        /// transfinite settings of the sweep, and no others. A source with four sides of one edge each stays in the
        /// edge graph of the opposite edges; one with a side of several edges, or three sides, is kept for the
        /// balancing of its counts against the walls. A source the sweep meshes free, a wall of another block and the
        /// source of a revolved block keep the rules of the sweep. A submapped source is registered by the same rules,
        /// where no structured face takes it, and so is a ring source; one that is both is a ring when its wall is thin
        /// (IsThinRing) and submapped otherwise. A plane lens face is a lens source by the same rules where no
        /// structured face or ring takes it, but for the quasi-structured quad algorithm; one with no straight edge is
        /// never submapped, and one the submapping keeps as well is given the kind whose grid is the better once the
        /// edges are meshed (ChooseSubmapLensSweepSources).
        /// </summary>
        private void SetStructuredSweepSources(Dictionary<int, GmshSurface> surfaceIdSurface,
                                               HashSet<int> surfaceIdsWithInternalCurves)
        {
            _sources = new GmshSweepSources();
            Dictionary<int, TransfiniteFace> faces = new Dictionary<int, TransfiniteFace>();
            if (_gmshData.TransfiniteFaces != null)
            {
                foreach (var face in _gmshData.TransfiniteFaces) faces[face.FaceId] = face;
            }
            Dictionary<int, SubmapFace> submapFaces = new Dictionary<int, SubmapFace>();
            if (_gmshData.SubmapFaces != null)
            {
                foreach (var face in _gmshData.SubmapFaces) submapFaces[face.FaceId] = face;
            }
            Dictionary<int, RingFace> ringFaces = new Dictionary<int, RingFace>();
            if (_gmshData.RingFaces != null)
            {
                foreach (var face in _gmshData.RingFaces) ringFaces[face.FaceId] = face;
            }
            // As in a shell, no lens face is laid under the quasi-structured quad algorithm
            Dictionary<int, LensFace> lensFaces = new Dictionary<int, LensFace>();
            SweepMesh sweepMesh = _gmshData.GmshSetupItems?.OfType<SweepMesh>().FirstOrDefault();
            if (_gmshData.LensFaces != null && sweepMesh != null &&
                GetAlgorithmMesh2D(sweepMesh) != GmshAlgorithmMesh2DEnum.QuasiStructuredQuad)
            {
                foreach (var face in _gmshData.LensFaces.Where(IsLensSweepSourceShape)) lensFaces[face.FaceId] = face;
            }
            HashSet<int> wallSurfaceIds = new HashSet<int>(_sweepBlocks.SelectMany(block => block.WallSurfaceIds));
            GmshSurface surface;
            TransfiniteFace structuredFace;
            foreach (var surfaceId in _sweepBlocks.SelectMany(block => block.SourceSurfaceIds).Distinct())
            {
                if (wallSurfaceIds.Contains(surfaceId) ||
                    _freeMeshedSurfaceIds.Contains(surfaceId) || _tetrahedralSurfaceIds.Contains(surfaceId) ||
                    !surfaceIdSurface.TryGetValue(surfaceId, out surface)) continue;
                //
                if (surfaceIdsWithInternalCurves.Contains(surfaceId))
                {
                    surface.Transfinite = false;
                    continue;
                }
                SubmapFace submapFace;
                RingFace ringFace;
                LensFace lensFace;
                faces.TryGetValue(surfaceId, out structuredFace);
                submapFaces.TryGetValue(surfaceId, out submapFace);
                ringFaces.TryGetValue(surfaceId, out ringFace);
                lensFaces.TryGetValue(surfaceId, out lensFace);
                _sources.Register(surface, structuredFace, submapFace, ringFace, lensFace, IsThinRing);
            }
            // A source of a block swept between two ends that no other kind takes may be split into patches, plane or
            // curved, as a shell face is
            _patchSources = new Dictionary<int, PatchFace>();
            if (_gmshData.PatchFaces == null) return;
            HashSet<int> sweptSourceIds = new HashSet<int>(_sweepBlocks.Where(block => !block.IsRevolved)
                                                                       .SelectMany(block => block.SourceSurfaceIds));
            HashSet<int> revolvedSourceIds = new HashSet<int>(_sweepBlocks.Where(block => block.IsRevolved)
                                                                          .SelectMany(block => block.SourceSurfaceIds));
            foreach (var face in _gmshData.PatchFaces)
            {
                int id = face.FaceId;
                if (!sweptSourceIds.Contains(id) || revolvedSourceIds.Contains(id) || wallSurfaceIds.Contains(id) ||
                    _freeMeshedSurfaceIds.Contains(id) || _tetrahedralSurfaceIds.Contains(id) ||
                    surfaceIdsWithInternalCurves.Contains(id) || !surfaceIdSurface.TryGetValue(id, out surface) ||
                    surface.Transfinite || _sources.Structured.ContainsKey(id) || _sources.Submaps.ContainsKey(id) ||
                    _sources.Rings.ContainsKey(id) || _sources.Lenses.ContainsKey(id)) continue;
                face.IsLaidAsStrip = false;
                _patchSources[id] = face;
            }
        }
        /// <summary>
        /// Whether the lens face may be a sweep source: one with no reentrant vertex, on a plane or on a curved surface,
        /// as the lune of a sphere a hollow slice of a ball is swept from.
        /// </summary>
        private static bool IsLensSweepSourceShape(LensFace face)
        {
            return face.ReentrantIndices.Length == 0;
        }
        /// <summary>
        /// Settles, once the edges carry their first 1D mesh, which two-sided lens sources are thin
        /// (GmshLensMesher.IsThin), which lens sources are laid as such, and the kind of every submapped source that is a
        /// lens face as well, by the trials of the shell faces on their own edges: a lens source whose grid is not kept
        /// (IsLensGridKept) is meshed free, before any row of the interval assignment asks for its counts, and a
        /// submapped one that is better as a lens face (IsBetterAsLensFace) becomes a lens source. The edges meshed for
        /// the trials are meshed again with the counts they had, which the interval assignment then reads.
        /// </summary>
        private void ChooseSubmapLensSweepSources()
        {
            if (!_sources.BeginEdgeTrials()) return;
            ChooseRaisedRoundHoleSweepSources();
            if (_sources.Lenses.Count == 0 && _sources.FallbackLenses.Count == 0) return;
            //
            Dictionary<int, int> naturalCounts = new Dictionary<int, int>();
            foreach (var edgeId in _sources.Lenses.Values.Concat(_sources.FallbackLenses.Values)
                                                   .SelectMany(face => face.AllEdgeIds)
                                                   .Concat(_sources.FallbackLenses.Keys.SelectMany(faceId =>
                                                       _sources.Submaps[faceId].AllEdgeIds)).Distinct())
                naturalCounts[edgeId] = SweepWallTopology.GetElementCount(edgeId);
            _sources.MarkThinLenses(naturalCounts);
            //
            HashSet<int> pinnedEdgeIds = new HashSet<int>(naturalCounts.Keys.Where(edgeId => IsFixedEdgeCount(edgeId)));
            Dictionary<int, int> maxSizeCounts = GetMaxSizeCounts(naturalCounts);
            Func<int, double> getEdgeLength = edgeId =>
            {
                double length;
                Gmsh.Model.OCC.GetMass(1, edgeId, out length);
                return length;
            };
            HashSet<int> trialEdgeIds = new HashSet<int>();
            string reason;
            foreach (var face in _sources.Lenses.Values.OrderBy(face => face.FaceId).ToArray())
            {
                if (!IsLensGridKept(face, _sources.IsThinLens(face.FaceId), naturalCounts, pinnedEdgeIds, maxSizeCounts,
                                    _fullQuadSourceIds.Contains(face.FaceId), trialEdgeIds, out _, out _, out reason))
                    FreeLensSource(face.FaceId, reason);
            }
            foreach (var surfaceId in _sources.FallbackLenses.Keys.OrderBy(id => id).ToArray())
            {
                LensFace lensFace = _sources.FallbackLenses[surfaceId];
                if (!IsBetterAsLensFace(_sources.Submaps[surfaceId], lensFace,
                                        _sources.IsThinLens(surfaceId), naturalCounts, pinnedEdgeIds,
                                        maxSizeCounts, _fullQuadSourceIds.Contains(surfaceId), getEdgeLength,
                                        trialEdgeIds)) continue;
                _sources.TryUseLens(surfaceId);
            }
            MeshTrialEdges(trialEdgeIds.ToDictionary(edgeId => edgeId, edgeId => naturalCounts[edgeId]),
                           new HashSet<int>());
        }
        /// <summary>
        /// Settles, once the edges carry their first 1D mesh, the submapped sources whose round holes are raised
        /// (AreRoundHolesRaised), by the trial of the face on its own edges, which are meshed again with the counts they
        /// had afterwards.
        /// </summary>
        private void ChooseRaisedRoundHoleSweepSources()
        {
            SubmapFace[] faces = _sources.Submaps.Values.Where(face => face.HasHoles &&
                                                                         face.Holes.Any(hole => hole.IsRound))
                                                          .OrderBy(face => face.FaceId).ToArray();
            if (faces.Length == 0) return;
            //
            Dictionary<int, int> naturalCounts = new Dictionary<int, int>();
            foreach (var edgeId in faces.SelectMany(face => face.AllEdgeIds).Distinct())
                naturalCounts[edgeId] = SweepWallTopology.GetElementCount(edgeId);
            HashSet<int> pinnedEdgeIds = new HashSet<int>(naturalCounts.Keys.Where(edgeId => IsFixedEdgeCount(edgeId)));
            Dictionary<int, int> maxSizeCounts = GetMaxSizeCounts(naturalCounts);
            Func<int, double> getEdgeLength = edgeId =>
            {
                double length;
                Gmsh.Model.OCC.GetMass(1, edgeId, out length);
                return length;
            };
            HashSet<int> trialEdgeIds = new HashSet<int>();
            foreach (var face in faces)
            {
                if (AreRoundHolesRaised(face, naturalCounts, pinnedEdgeIds, maxSizeCounts,
                                        _fullQuadSourceIds.Contains(face.FaceId), getEdgeLength, trialEdgeIds))
                    _sources.MarkRaisedRoundHole(face.FaceId);
            }
            MeshTrialEdges(trialEdgeIds.ToDictionary(edgeId => edgeId, edgeId => naturalCounts[edgeId]),
                           new HashSet<int>());
        }
        /// <summary>
        /// Whether the wall of a ring face is thin against the maximum element size (RingFace.IsThinWall).
        /// </summary>
        private static bool IsThinRing(RingFace face)
        {
            return face.IsThinWall(GetMaxElementSize());
        }
        /// <summary>
        /// Meshes a structured sweep source free: its grid constraint is taken off and it is recombined, as a source
        /// carrying an imprint is.
        /// </summary>
        private void FreeStructuredSource(int surfaceId, string message)
        {
            Gmsh.Model.Mesh.RemoveConstraints(new Tuple<int, int>[] { new Tuple<int, int>(2, surfaceId) });
            _transfiniteSurfaceIds.Remove(surfaceId);
            _sources.RemoveStructured(surfaceId);
            if (_sweepRecombine) Gmsh.Model.Mesh.SetRecombine(2, surfaceId);
            _writeOutput?.Invoke(NameGmshEntities(message));
        }
        /// <summary>
        /// Meshes a submapped sweep source free: it keeps the free mesh gmsh lays over it, recombined as every source is.
        /// </summary>
        private void FreeSubmapSource(int surfaceId, string reason)
        {
            _sources.RemoveSubmap(surfaceId);
            WriteSubmapFreeMessage(surfaceId, reason);
        }
        /// <summary>
        /// Meshes a ring sweep source free, as FreeSubmapSource does a submapped one.
        /// </summary>
        private void FreeRingSource(int surfaceId, string reason)
        {
            _sources.RemoveRing(surfaceId);
            WriteRingFreeMessage(surfaceId, reason);
        }
        /// <summary>
        /// Meshes a lens sweep source free, as FreeSubmapSource does a submapped one.
        /// </summary>
        private void FreeLensSource(int surfaceId, string reason)
        {
            _sources.RemoveLens(surfaceId);
            WriteLensFreeMessage(surfaceId, reason);
        }
        /// <summary>
        /// The edges of the two sides of a wall paired across it, in order, when both are chains of as many edges whose
        /// joints lie at the same fraction of their lengths; null otherwise, and for sides of one edge. Joints that end
        /// pinned sweep lines pair in order whatever fractions they lie at: the end wall of a bent plate has its outer
        /// side longer than its inner one by the difference of the two arcs of the bend.
        /// </summary>
        private static int[][] GetOppositeSegments(int[] sideEdgeIds1, int[] sideEdgeIds2, bool pairInOrder = false)
        {
            if (sideEdgeIds1.Length < 2 || sideEdgeIds1.Length != sideEdgeIds2.Length) return null;
            int[] vertexIds1;
            int[] vertexIds2;
            int[] chain1 = OrderEdgeChain(sideEdgeIds1, out vertexIds1);
            int[] chain2 = OrderEdgeChain(sideEdgeIds2, out vertexIds2);
            if (chain1 == null || chain2 == null) return null;
            // The second runs the way the first does
            double[] start1 = GetVertexCoor(vertexIds1[0]);
            double[] end1 = GetVertexCoor(vertexIds1[vertexIds1.Length - 1]);
            double[] start2 = GetVertexCoor(vertexIds2[0]);
            double[] end2 = GetVertexCoor(vertexIds2[vertexIds2.Length - 1]);
            double along = 0;
            for (int i = 0; i < 3; i++) along += (end1[i] - start1[i]) * (end2[i] - start2[i]);
            if (along < 0) Array.Reverse(chain2);
            //
            double[] lengths1 = SweepWallTopology.GetEdgeLengths(chain1);
            double[] lengths2 = SweepWallTopology.GetEdgeLengths(chain2);
            double total1 = lengths1.Sum();
            double total2 = lengths2.Sum();
            if (total1 <= 0 || total2 <= 0) return null;
            double sum1 = 0;
            double sum2 = 0;
            for (int i = 0; i < chain1.Length - 1; i++)
            {
                sum1 += lengths1[i];
                sum2 += lengths2[i];
                if (!pairInOrder && Math.Abs(sum1 / total1 - sum2 / total2) > 0.05) return null;
            }
            return new int[][] { chain1, chain2 };
        }
        /// <summary>
        /// The edges of a chain in order from one end, with the vertices from that end to the other; null when the
        /// edges do not form one open chain.
        /// </summary>
        private static int[] OrderEdgeChain(int[] edgeIds, out int[] chainVertexIds)
        {
            chainVertexIds = null;
            int[] vertexIds;
            Dictionary<int, int[]> edgeIdVertexIds = new Dictionary<int, int[]>();
            Dictionary<int, int> vertexIdNumOfUses = new Dictionary<int, int>();
            foreach (var edgeId in edgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                if (vertexIds.Length != 2) return null;
                edgeIdVertexIds[edgeId] = vertexIds;
                foreach (var vertexId in vertexIds)
                    vertexIdNumOfUses[vertexId] = vertexIdNumOfUses.TryGetValue(vertexId, out int n) ? n + 1 : 1;
            }
            int[] ends = vertexIdNumOfUses.Where(entry => entry.Value == 1).Select(entry => entry.Key).ToArray();
            if (ends.Length != 2) return null;
            List<int> chain = new List<int>();
            List<int> chainVertices = new List<int>() { ends[0] };
            HashSet<int> remaining = new HashSet<int>(edgeIds);
            int vertex = ends[0];
            while (remaining.Count > 0)
            {
                int next = remaining.FirstOrDefault(edgeId => edgeIdVertexIds[edgeId].Contains(vertex));
                if (next == 0 && !remaining.Contains(0)) return null;
                remaining.Remove(next);
                chain.Add(next);
                vertex = edgeIdVertexIds[next][0] == vertex ? edgeIdVertexIds[next][1] : edgeIdVertexIds[next][0];
                chainVertices.Add(vertex);
            }
            chainVertexIds = chainVertices.ToArray();
            return chain.ToArray();
        }
        /// <summary>
        /// Checks the structured sweep sources once the walls are resolved: one with counts its grid cannot have -
        /// opposite sides of a four-sided one that differ, or three sides three blocks of quads cannot fill - refuses
        /// the meshing when the user set them all, and is meshed free otherwise. The counts were balanced before the
        /// walls were resolved, so only the counts the user set, or the layer counts of the neighbouring blocks, can
        /// have pulled them apart. A submapped, ring or lens source whose counts its grid cannot take is meshed free
        /// with a message; a submapped one that is a lens face as well becomes a lens source on the counts it has.
        /// </summary>
        private void CheckStructuredSourceCounts(List<SweepWall> walls)
        {
            int count;
            Func<int[], int> sideCount = side => side.Sum(edgeId => _gmshData.EdgeIdNumElements.TryGetValue(edgeId, out count) ?
                                                                    count : SweepWallTopology.GetElementCount(edgeId));
            List<string> lines = new List<string>();
            foreach (var face in _sources.Structured.Values.OrderBy(face => face.FaceId).ToArray())
            {
                int[] counts = face.SideEdgeIds.Select(sideCount).ToArray();
                TransfiniteSidePair polarPair = IsPolar(face) ? face.GetPolarSidePair(GetPolarCornerIndex(face)) : null;
                bool valid = face.NumberOfSides == 4 ? counts[0] == counts[2] && counts[1] == counts[3] :
                             polarPair != null ? sideCount(polarPair.SideA) == sideCount(polarPair.SideB) :
                                                 TransfiniteSideTriple.AreCountsValid(counts);
                if (valid) continue;
                string description = "Sweep: the walls gave the structured source Surface " + face.FaceId + " " +
                                     string.Join(", ", counts) + " elements on its sides, which its grid cannot have";
                string edges = DescribeEdgeRoles(face.SideEdgeIds.SelectMany(side => side).ToArray(), walls);
                if (face.SideEdgeIds.All(side => side.All(IsFixedEdgeCount)))
                    lines.Add(description + ". Its edges: " + edges + ".");
                else FreeStructuredSource(face.FaceId, description + ", so it is meshed free. Its edges: " + edges + ".");
            }
            // A submapped source whose counts close no valid outline, leave sides that face each other without the
            // cells between them or a hole without room or place, or cannot split an edge that turns or a round hole, is
            // meshed free, whoever set its counts
            string reason;
            foreach (var face in _sources.Submaps.Values.OrderBy(face => face.FaceId).ToArray())
            {
                Dictionary<int, int> edgeIdCount = new Dictionary<int, int>();
                foreach (var edgeId in face.AllEdgeIds) edgeIdCount[edgeId] = sideCount(new int[] { edgeId });
                string indivisibleReason = face.GetIndivisibleCountReason(edgeIdCount);
                double[][][] loopVertexPoints = face.HasHoles ? GetLoopVertexPoints(face) : null;
                if (indivisibleReason != null) reason = indivisibleReason;
                else if (!face.AreCountsValid(edgeIdCount, out reason)) reason = GmshSubmapMesher.NameLoopEdges(face, reason);
                else
                {
                    double[] lengths = new double[face.EdgeIds.Length];
                    for (int k = 0; k < lengths.Length; k++) Gmsh.Model.OCC.GetMass(1, face.EdgeIds[k], out lengths[k]);
                    int bound = _fullQuadSourceIds.Contains(face.FaceId) ? 2 : 1;
                    List<SubmapSeparation> separations = face.GetSeparations(lengths, bound);
                    if (face.HasHoles)
                        separations.AddRange(face.GetRoomRows(loopVertexPoints, 1, GetMaxElementSize(),
                            edges => SubmapFace.AllowsRectangularHole(edges, edgeIdCount[edges[0]])));
                    SubmapSeparation unkept = separations.FirstOrDefault(separation =>
                        sideCount(separation.TowardsEdgeIds) - sideCount(separation.BackEdgeIds) < separation.Bound);
                    if (unkept != null) reason = "the walls leave " + GetSeparationDescription(unkept);
                    else if (!face.HasHoles ||
                             SubmapHolePlacement.TryPlace(face, edgeIdCount, loopVertexPoints, 1, out reason)) continue;
                    else reason = GmshSubmapMesher.NameLoopEdges(face, reason);
                }
                // One that is a lens face as well is a lens source on the counts it has, checked below
                if (!_sources.TryUseLens(face.FaceId)) FreeSubmapSource(face.FaceId, reason);
            }
            // A ring source whose loops, or edges that face each other, the walls leave unequal is meshed free as well
            foreach (var face in _sources.Rings.Values.OrderBy(face => face.FaceId).ToArray())
            {
                Dictionary<int, int> edgeIdCount = new Dictionary<int, int>();
                foreach (var edgeId in face.AllEdgeIds) edgeIdCount[edgeId] = sideCount(new int[] { edgeId });
                reason = HasPinnedRingTransition(face) ? null : face.GetUnequalCountReason(edgeIdCount);
                if (reason != null) FreeRingSource(face.FaceId, reason);
            }
            // A lens source whose total the walls leave odd, or a side or the loop too short, likewise
            foreach (var face in _sources.Lenses.Values.OrderBy(face => face.FaceId).ToArray())
            {
                Dictionary<int, int> edgeIdCount = face.AllEdgeIds.Distinct()
                                                       .ToDictionary(edgeId => edgeId,
                                                                     edgeId => sideCount(new int[] { edgeId }));
                reason = face.GetCountReason(edgeIdCount);
                if (reason != null) FreeLensSource(face.FaceId, reason);
            }
            if (lines.Count == 0) return;
            lines.Add("Change the number of elements set on these edges, or switch off the transfinite meshing of the " +
                      "3-sided and 4-sided surfaces.");
            throw new CaeException(string.Join(Environment.NewLine, lines));
        }
        /// <summary>
        /// Lays a structured grid over the faces of a shell the one definition all meshers follow found. A side is a
        /// chain of edges, so every surface is given its corners. Opposite sides are balanced to the same number of
        /// elements for the coarser mesh, an edge beside a face meshed free lowered only close to its own count; when
        /// the numbers the user set on edges make that impossible, the meshing is refused. Faces linked so that no counts
        /// balance them whatever is set (GetStructurallyUnbalancedFaces) are meshed free with a message instead, and
        /// the balance is made again without them. A three-sided face mapped is
        /// meshed as three blocks of quads around one inner node, which needs an even sum on its sides and no side with
        /// as many elements as the other two; gmsh meshes it free first and the blocks replace that mesh. A polar one
        /// is the grid gmsh collapses at one corner, which needs the two sides meeting there to carry the same number
        /// of elements. A four-sided face with a pole of its surface at a corner is laid by GmshLensMesher before gmsh
        /// meshes the surfaces, unless layPoleCornerFaces is false (the quasi-structured quad algorithm), and is no
        /// transfinite surface of gmsh's then; one whose grid is refused is meshed free with a message.
        /// A submapped face joins the balance by its two pairs of sides, the edges along +i against those along -i and
        /// the edges along +j against those along -j, and by its separations, which keep the sides that face each other
        /// across it apart in its lattice, and is meshed by SubmapMapping once gmsh has meshed it free. It
        /// never makes the meshing fail: one whose pairs the balance leaves unequal, or whose counts do not close a
        /// valid logical outline, is meshed free and the balance is made again without it. A full-quad recombination
        /// meshes the surface gmsh meshes first on every second node of its edges, so its edges are then given even
        /// numbers of elements. An edge that turns in its middle, as a fillet does, is split at its middle node into two
        /// halves, so it is always given an even number; one whose number the user set odd leaves its face free. An edge
        /// that turns twice, a half circle, is given a multiple of four, and so is the sum around a round hole, whose
        /// edges are given equal numbers; a number the user set that does not allow it leaves the face free. The
        /// full-quad recombination subdivides its mesh before SubmapMapping replaces it, so the halves need no more.
        /// A face with holes joins by the pairs of every loop, each closing on its own, and by the rows that leave room
        /// for every hole and a cell on each side (SubmapFace.GetRoomRows), with the corner and thin wall rows of a wall
        /// thinner than the maximum element size; the grid is laid on the full counts, so the room needs one cell under
        /// a full-quad recombination as well. Once balanced, its holes must find a place (SubmapHolePlacement), or it is
        /// meshed free as well.
        /// A ring face joins the balance by the pairs of edges that face each other, or by its two loops, and is meshed by
        /// RingMapping once gmsh has meshed it free; one the balance cannot keep is meshed free in the same way. The edges
        /// of a ring that is not paired aim at their shares of the total of its other loop (GetRingTargetCounts). A face
        /// that is both submapped and a ring keeps its lattice if all loops have sharp corners. Other such faces
        /// use the ring when the wall is thin against the maximum element size (IsThinRing).
        /// A tube face joins the balance as a ring does, by its two rims or the pairs of their edges, and is meshed by
        /// GmshTubeMesher once gmsh has meshed it free; its seam carries the layers, whose number is free or the one set
        /// on it, and is even under a full-quad recombination like the rims.
        /// A cap face joins the balance by its rim, whose total must be even and CapFace.MinNumberOfElementsRound at
        /// least, with the tier of the pairs, and is meshed by GmshCapMesher once gmsh has meshed it free; its seam takes
        /// the number set on it, or the one CapFace.GetSeamNumOfElements chooses for the blocks at its poles, and a cap
        /// with no rim takes the number round GmshCapMesher.GetNumOfElementsRound gives. One the balance cannot keep, or
        /// whose seam set leaves no ring, is meshed free like a tube.
        /// A lens face joins the balance by an even total of its edges and LensFace.MinNumberOfElementsPerSide on each
        /// of its sides, or LensFace.MinNumberOfElementsInLoop on its loop when it has one corner or none, with the
        /// tier of the pairs, and is meshed by GmshLensMesher before gmsh meshes the surfaces; one the balance cannot
        /// keep is meshed free like a cap. A thin two-sided lens face (GmshLensMesher.IsThin) also asks for equal
        /// counts on its two sides, at the weakest tier. A lens face joins only when its grid, laid on the face alone,
        /// is kept (IsLensGridKept); otherwise it is meshed free before it asks for any count, as a thin face whose
        /// sides are too unequal for its grid is. A lens face with no straight edge is not submapped at all. A
        /// lens face the submapping also keeps joins the balance as the kind whose grid, laid on the face alone, is
        /// the better one (IsBetterAsLensFace). One that stays submapped and whose grid the balanced counts refuse
        /// joins one more balance as a lens face, as does one dropped by the balance as a submapped face; a submapped
        /// grid refused at the meshing all the same is replaced by a lens grid on the counts it has. A lens face with a
        /// reentrant vertex that is no pole of its surface is no lens face and is left out without a message.
        /// Under the quad-dominant recombination every other face, which gmsh meshes free and GmshQuadMesher then turns
        /// into quads only, asks for an even number of elements around its boundary, at the weakest tier, so that it
        /// never changes a number the user set or a structured face. Only the edges of such faces whose count the
        /// balance changed are given that count; the others keep the mesh gmsh lays on them.
        /// </summary>
        private void SetTransfiniteShellFaces(TransfiniteFace[] transfiniteFaces, SubmapFace[] submapFaces,
                                              RingFace[] ringFaces, TubeFace[] tubeFaces, CapFace[] capFaces,
                                              LensFace[] lensFaces, bool fullQuad, bool quadDominant,
                                              bool layPoleCornerFaces)
        {
            if (transfiniteFaces.Length == 0 && submapFaces.Length == 0 && ringFaces.Length == 0 && tubeFaces.Length == 0 &&
                capFaces.Length == 0 && lensFaces.Length == 0 && !quadDominant &&
                (_gmshData.PatchFaces == null || _gmshData.PatchFaces.Length == 0)) return;
            // A lens face with a reentrant vertex is split at it only when it is a pole of the surface; a reentrant
            // corner elsewhere leaves the face to gmsh, as it is no lens face
            lensFaces = lensFaces.Where(face => face.ReentrantIndices.Length == 0 ||
                                               GmshLensMesher.HasReentrantPole(face)).ToArray();
            // The submapping lays its grid between straight sides joined by corners, sharp or rounded. A lens face with
            // no straight edge - a disc of arcs, an ellipse, a lens of two arcs - has none, and the counts the
            // submapping would balance for it are not those of its lens grid, so it is a lens face only
            HashSet<int> roundLensFaceIds = new HashSet<int>(lensFaces.Where(GmshLensMesher.HasNoStraightEdge)
                                                                      .Select(face => face.FaceId));
            submapFaces = submapFaces.Where(face => !roundLensFaceIds.Contains(face.FaceId)).ToArray();
            // A face both submapped and a ring is meshed as one of them
            HashSet<int> submapFaceIds = new HashSet<int>(submapFaces.Select(face => face.FaceId));
            HashSet<int> sharpSubmapIds = new HashSet<int>(submapFaces.Where(face => face.AllTurnEdgeIds.Length == 0 &&
                                                                                 face.Loops.All(loop => !loop.IsRound))
                                                                      .Select(face => face.FaceId));
            HashSet<int> ringFaceIds = new HashSet<int>();
            foreach (var face in ringFaces)
            {
                if (!submapFaceIds.Contains(face.FaceId) || (!sharpSubmapIds.Contains(face.FaceId) && IsThinRing(face)))
                    ringFaceIds.Add(face.FaceId);
            }
            ringFaces = ringFaces.Where(face => ringFaceIds.Contains(face.FaceId)).ToArray();
            submapFaces = submapFaces.Where(face => !ringFaceIds.Contains(face.FaceId)).ToArray();
            // An edge embedded in a face would be crossed by the grid, which gmsh then does not follow. The grid of a
            // face is laid by the meshers of this application and then follows the edge (GmshInternalEdgeGrid); a
            // grid gmsh lays itself, for a polar three-sided face, does not, and a face with a pole at a corner is
            // left to gmsh as well
            Tuple<int, int>[] surfaceDimTags;
            Gmsh.Model.GetEntities(out surfaceDimTags, 2);
            Dictionary<int, int[]> surfaceIdInternalCurveIds = GetSurfaceInternalCurveIds(surfaceDimTags, true, false);
            HashSet<int> surfaceIdsWithInternalCurves = new HashSet<int>(surfaceIdInternalCurveIds.Keys);
            GmshInternalEdgeGrid.SetCurves(surfaceIdInternalCurveIds);
            List<TransfiniteFace> faces = new List<TransfiniteFace>();
            foreach (var face in transfiniteFaces)
            {
                if (surfaceIdsWithInternalCurves.Contains(face.FaceId) &&
                    (IsPolar(face) || GmshLensMesher.HasPoleCorner(face)))
                {
                    _writeOutput?.Invoke(NameGmshEntities("Transfinite: Surface " + face.FaceId + " is meshed without " +
                                                          "a structured grid - it carries an edge inside it."));
                }
                else faces.Add(face);
            }
            // The detection tells an edge inside a face from its seam by what the edge joins, and takes the seam of a
            // dome, which ends at a pole, for an edge inside. Gmsh knows the boundary of the surface: a face found
            // with other edges than those is left to gmsh
            const string otherBoundaryReason = "the edges inside it cannot be told from its seam";
            Func<int, IEnumerable<int>, bool> isBounded = (faceId, edgeIds) =>
                !surfaceIdsWithInternalCurves.Contains(faceId) || IsBoundaryOfSurface(faceId, edgeIds);
            foreach (var face in faces.ToArray())
            {
                if (isBounded(face.FaceId, face.SideEdgeIds.SelectMany(side => side))) continue;
                faces.Remove(face);
                _writeOutput?.Invoke(NameGmshEntities("Transfinite: Surface " + face.FaceId + " is meshed free - " +
                                                      otherBoundaryReason + "."));
            }
            List<SubmapFace> submapped = new List<SubmapFace>();
            foreach (var face in submapFaces)
            {
                if (isBounded(face.FaceId, face.AllEdgeIds)) submapped.Add(face);
                else WriteSubmapFreeMessage(face.FaceId, otherBoundaryReason);
            }
            List<RingFace> rings = new List<RingFace>();
            foreach (var face in ringFaces)
            {
                if (isBounded(face.FaceId, face.AllEdgeIds)) rings.Add(face);
                else WriteRingFreeMessage(face.FaceId, otherBoundaryReason);
            }
            List<TubeFace> tubes = new List<TubeFace>();
            foreach (var face in tubeFaces)
            {
                if (isBounded(face.FaceId, face.AllEdgeIds)) tubes.Add(face);
                else WriteTubeFreeMessage(face.FaceId, otherBoundaryReason);
            }
            List<CapFace> caps = new List<CapFace>();
            foreach (var face in capFaces)
            {
                if (isBounded(face.FaceId, face.AllEdgeIds)) caps.Add(face);
                else WriteCapFreeMessage(face.FaceId, otherBoundaryReason);
            }
            // A lens face the submapping keeps is meshed as one only when its grid is refused
            List<LensFace> lenses = new List<LensFace>();
            HashSet<int> submappedFaceIds = new HashSet<int>(submapped.Select(face => face.FaceId));
            foreach (var face in lensFaces)
            {
                if (submappedFaceIds.Contains(face.FaceId)) _lensFallbackFaces[face.FaceId] = face;
                else if (submapFaceIds.Contains(face.FaceId) || ringFaceIds.Contains(face.FaceId)) continue;
                else if (isBounded(face.FaceId, face.AllEdgeIds)) lenses.Add(face);
                else WriteLensFreeMessage(face.FaceId, otherBoundaryReason);
            }
            // The faces split into patches that no other kind takes, which join the balance last
            HashSet<int> otherKindFaceIds = new HashSet<int>(faces.Select(face => face.FaceId)
                                                                  .Concat(submapped.Select(face => face.FaceId))
                                                                  .Concat(rings.Select(face => face.FaceId))
                                                                  .Concat(tubes.Select(face => face.FaceId))
                                                                  .Concat(caps.Select(face => face.FaceId))
                                                                  .Concat(lenses.Select(face => face.FaceId))
                                                                  .Concat(_lensFallbackFaces.Keys));
            HashSet<int> modelSurfaceIds = new HashSet<int>(surfaceDimTags.Select(dimTag => dimTag.Item2));
            List<PatchFace> patchFaces = (_gmshData.PatchFaces ?? new PatchFace[0])
                .Where(face => modelSurfaceIds.Contains(face.FaceId) && !otherKindFaceIds.Contains(face.FaceId) &&
                               !surfaceIdsWithInternalCurves.Contains(face.FaceId)).ToList();
            foreach (var face in patchFaces) face.IsLaidAsStrip = false;
            // The edges around every face that may be meshed free, a seam left out; an edge inside a face is not among
            // them, as the face meets it from both sides
            Dictionary<int, int[]> freeFaceLoopEdgeIds = new Dictionary<int, int[]>();
            if (quadDominant)
            {
                Tuple<int, int>[] loopDimTags;
                foreach (var surfaceDimTag in surfaceDimTags)
                {
                    Gmsh.Model.GetBoundary(new Tuple<int, int>[] { surfaceDimTag }, out loopDimTags, false, false, false);
                    int[] loopEdgeIds = GmshQuadMesher.GetParityEdgeIds(surfaceDimTag.Item2,
                                                                        loopDimTags.Select(dimTag => Math.Abs(dimTag.Item2))
                                                                                   .ToArray());
                    if (loopEdgeIds != null && loopEdgeIds.Length > 0) freeFaceLoopEdgeIds.Add(surfaceDimTag.Item2, loopEdgeIds);
                }
            }
            if (faces.Count == 0 && submapped.Count == 0 && rings.Count == 0 && tubes.Count == 0 && caps.Count == 0 &&
                lenses.Count == 0 && freeFaceLoopEdgeIds.Count == 0 && patchFaces.Count == 0) return;
            // The numbers of elements the mesh size asks for, which the pinned edges already carry
            GenerateCurveMeshForCounts();
            IntPtr[] nodeTags;
            Dictionary<int, int> naturalCounts = new Dictionary<int, int>();
            foreach (var edgeId in faces.SelectMany(face => face.SideEdgeIds.SelectMany(side => side))
                                        .Concat(submapped.SelectMany(face => face.AllEdgeIds))
                                        .Concat(rings.SelectMany(face => face.AllEdgeIds))
                                        .Concat(tubes.SelectMany(face => face.AllEdgeIds))
                                        .Concat(caps.SelectMany(face => face.AllEdgeIds))
                                        .Concat(lenses.SelectMany(face => face.AllEdgeIds))
                                        .Concat(freeFaceLoopEdgeIds.Values.SelectMany(edgeIds => edgeIds))
                                        .Concat(patchFaces.SelectMany(face => face.LoopEdgeIds.SelectMany(ids => ids)))
                                        .Distinct())
            {
                Gmsh.Model.Mesh.GetNodes(out nodeTags, out _, 1, edgeId, true, false);
                naturalCounts[edgeId] = Math.Max(1, nodeTags.Length - 1);
            }
            // The sides of a face of five sides or more are asked for the numbers its blocks need to be even
            SetFanTargetCounts(faces, naturalCounts);
            // An edge inside a face laid as a grid is asked for the number the line of the grid carries along it
            Dictionary<int, int[]> faceIdBoundaryEdgeIds = new Dictionary<int, int[]>();
            foreach (var face in faces)
                faceIdBoundaryEdgeIds[face.FaceId] = face.SideEdgeIds.SelectMany(side => side).ToArray();
            foreach (var face in submapped) faceIdBoundaryEdgeIds[face.FaceId] = face.AllEdgeIds;
            foreach (var face in rings) faceIdBoundaryEdgeIds[face.FaceId] = face.AllEdgeIds;
            foreach (var face in tubes) faceIdBoundaryEdgeIds[face.FaceId] = face.AllEdgeIds;
            foreach (var face in caps) faceIdBoundaryEdgeIds[face.FaceId] = face.AllEdgeIds;
            foreach (var face in lenses) faceIdBoundaryEdgeIds[face.FaceId] = face.AllEdgeIds;
            Dictionary<int, int> internalEdgeCounts = GetInternalEdgeCounts(faceIdBoundaryEdgeIds,
                                                                            surfaceIdInternalCurveIds, naturalCounts);
            foreach (var entry in internalEdgeCounts)
            {
                if (naturalCounts.ContainsKey(entry.Key)) naturalCounts[entry.Key] = entry.Value;
            }
            // A thin lens face asks for equal counts on its sides, so that its line across is no finer than it is long
            HashSet<int> thinLensFaceIds = new HashSet<int>(lenses.Where(face => GmshLensMesher.IsThin(face, naturalCounts))
                                                                  .Select(face => face.FaceId));
            // A recombination other than the simple one makes gmsh mesh every curve that is not transfinite with an even
            // count once the surfaces are recombined, which the edges of the free faces are measured with
            Dictionary<int, int> freeCounts = naturalCounts;
            if (freeFaceLoopEdgeIds.Count > 0 &&
                (int)Gmsh.Option.GetNumber("Mesh.RecombinationAlgorithm") != (int)GmshAlgorithmRecombineEnum.Simple)
            {
                freeCounts = new Dictionary<int, int>(naturalCounts);
                double recombineAll = Gmsh.Option.GetNumber("Mesh.RecombineAll");
                Gmsh.Model.Mesh.Clear();
                Gmsh.Option.SetNumber("Mesh.RecombineAll", 1);
                GenerateCurveMeshForCounts();
                foreach (var edgeId in freeFaceLoopEdgeIds.Values.SelectMany(edgeIds => edgeIds).Distinct())
                {
                    Gmsh.Model.Mesh.GetNodes(out nodeTags, out _, 1, edgeId, true, false);
                    freeCounts[edgeId] = Math.Max(1, nodeTags.Length - 1);
                }
                Gmsh.Option.SetNumber("Mesh.RecombineAll", recombineAll);
            }
            HashSet<int> pinnedEdgeIds = new HashSet<int>();
            int numOfElements;
            foreach (var edgeId in naturalCounts.Keys)
            {
                if (IsFixedEdgeCount(edgeId) && _gmshData.EdgeIdNumElements.TryGetValue(edgeId, out numOfElements))
                    pinnedEdgeIds.Add(edgeId);
            }
            Dictionary<int, int> maxSizeCounts = GetMaxSizeCounts(naturalCounts);
            _mirrorPlanes = GetMirrorPlanes(naturalCounts, freeCounts, pinnedEdgeIds);
            // A cap with no rim takes its number round from the element size of its seam and its longest circle
            Dictionary<int, int> capNumOfElementsRound = new Dictionary<int, int>();
            foreach (var face in caps)
            {
                if (!face.HasRim)
                    capNumOfElementsRound[face.FaceId] = GmshCapMesher.GetNumOfElementsRound(face.FaceId, face.SeamEdgeId,
                                                                                             naturalCounts[face.SeamEdgeId]);
            }
            //
            List<TransfiniteSidePair> pairs = null;
            List<TransfiniteSideTriple> triples = null;
            HashSet<int> transfiniteEdgeIds = null;
            // The sides of a submapped face that face each other across it keep a cell between them, two under a full-quad
            // recombination, whose halved counts keep one then
            int bound = fullQuad ? 2 : 1;
            Dictionary<int, double> edgeIdLength = new Dictionary<int, double>();
            Func<int, double> getEdgeLength = edgeId =>
            {
                double length;
                if (!edgeIdLength.TryGetValue(edgeId, out length))
                {
                    Gmsh.Model.OCC.GetMass(1, edgeId, out length);
                    edgeIdLength.Add(edgeId, length);
                }
                return length;
            };
            // Every face split into patches carries count variables for the parts of its edges and its cuts, which
            // the natural counts take their targets of
            Dictionary<PatchFace, PatchCountLayout> patchLayouts = new Dictionary<PatchFace, PatchCountLayout>();
            // A curved face whose patches cannot be kept may be laid as its transition strip (GmshPatchMesher.LayStrip)
            List<PatchFace> curvedStripFaces = new List<PatchFace>();
            List<PatchFace> transitionStripFaces = new List<PatchFace>();
            int nextPatchVariable = PatchVariableBase;
            double elementsPerTurn = Gmsh.Option.GetNumber("Mesh.MeshSizeFromCurvature");
            foreach (var face in patchFaces.ToArray())
            {
                int[] faceEdgeIds = face.LoopEdgeIds.SelectMany(ids => ids).ToArray();
                double size = faceEdgeIds.Sum(id => getEdgeLength(id)) / faceEdgeIds.Sum(id => naturalCounts[id]);
                // A curved face whose patches would put another number of elements at a point of its boundary than the
                // boundary rule gives it is meshed free before it moves any count
                string smoothReason = face.IsCharted ? face.GetBoundaryCountReason(e => faceEdgeIds[e]) : null;
                if (smoothReason != null)
                {
                    if (face.StripCorners != null) curvedStripFaces.Add(face);
                    else WritePatchFreeMessage(face.FaceId, smoothReason);
                    patchFaces.Remove(face);
                    continue;
                }
                PatchCountLayout layout;
                try
                {
                    layout = new PatchCountLayout(face, e => faceEdgeIds[e], id => naturalCounts[id], face.CutLengths,
                                                  size, nextPatchVariable);
                }
                catch (ArgumentException ex)
                {
                    WritePatchFreeMessage(face.FaceId, ex.Message);
                    patchFaces.Remove(face);
                    continue;
                }
                nextPatchVariable = layout.LastVirtualId - 1;
                patchLayouts.Add(face, layout);
                foreach (var entry in layout.Targets)
                {
                    naturalCounts[entry.Key] = entry.Value;
                    if (!ReferenceEquals(freeCounts, naturalCounts)) freeCounts[entry.Key] = entry.Value;
                }
                // A cut of a curved face takes at least the elements the curvature along it asks for
                for (int c = 0; c < layout.CutIds.Length; c++)
                {
                    int minimum = face.GetCutMinimum(c, elementsPerTurn);
                    if (minimum <= 1) continue;
                    int cutId = layout.CutIds[c];
                    naturalCounts[cutId] = Math.Max(naturalCounts[cutId], minimum);
                    if (!ReferenceEquals(freeCounts, naturalCounts)) freeCounts[cutId] = naturalCounts[cutId];
                    maxSizeCounts[cutId] = minimum;
                }
            }
            // The curved faces split into patches join the balance once all the others are balanced (JoinHeldStage)
            List<PatchFace> curvedPatchFaces = patchFaces.Where(face => face.IsCharted).ToList();
            patchFaces = patchFaces.Except(curvedPatchFaces).ToList();
            // A face both submapped and a lens face is meshed as the kind whose grid, laid on the face alone, is the
            // better one. The edges of the trials are meshed again, so whether a submapped lens face is thin is judged
            // on the mesh before them
            HashSet<int> thinFallbackFaceIds =
                new HashSet<int>(_lensFallbackFaces.Values.Where(face => GmshLensMesher.IsThin(face, naturalCounts))
                                                          .Select(face => face.FaceId));
            // Only a plane face is laid with the rows along its arcs (GmshArcStrip), and its counts balanced for them
            foreach (var face in submapped)
            {
                face.WithoutArcStrips = !GmshQuadSurface.IsPlane(face.FaceId);
                // A rounded corner leaves room for the two rows inside its curve only with MinRoundedStripCount elements
                // along it
                if (face.GetBalancedArcStripRoundedEdgeIds().Any(edgeId => naturalCounts[edgeId] < MinRoundedStripCount))
                    face.WithoutArcStrips = true;
                // A face whose turns were found by search takes the counts the others carry, which leave its rows no room
                if (face.HasSearchedTurns) face.WithoutArcStrips = true;
            }
            HashSet<int> trialEdgeIds = new HashSet<int>();
            // A lens face whose grid, laid on the face alone, is not kept is meshed free before it asks for any count
            string lensReason;
            foreach (var face in lenses.ToArray())
            {
                if (IsLensGridKept(face, thinLensFaceIds.Contains(face.FaceId), naturalCounts, pinnedEdgeIds,
                                   maxSizeCounts, fullQuad, trialEdgeIds, out _, out _, out lensReason)) continue;
                lenses.Remove(face);
                thinLensFaceIds.Remove(face.FaceId);
                _refusedLensFaceIds.Add(face.FaceId);
                WriteLensFreeMessage(face.FaceId, lensReason);
            }
            foreach (var face in submapped.Where(face => _lensFallbackFaces.ContainsKey(face.FaceId)).ToArray())
            {
                LensFace lensFace = _lensFallbackFaces[face.FaceId];
                if (!IsBetterAsLensFace(face, lensFace, thinFallbackFaceIds.Contains(face.FaceId), naturalCounts,
                                        pinnedEdgeIds, maxSizeCounts, fullQuad, getEdgeLength, trialEdgeIds)) continue;
                _lensFallbackFaces.Remove(face.FaceId);
                submapped.Remove(face);
                lenses.Add(lensFace);
                if (thinFallbackFaceIds.Contains(face.FaceId)) thinLensFaceIds.Add(face.FaceId);
            }
            // A face whose round holes carry too few elements for its grid, laid on the face alone, gets more around them
            HashSet<int> raisedRoundHoleFaceIds = new HashSet<int>(
                submapped.Where(face => AreRoundHolesRaised(face, naturalCounts, pinnedEdgeIds, maxSizeCounts, fullQuad,
                                                            getEdgeLength, trialEdgeIds))
                         .Select(face => face.FaceId));
            bool refusedSubmapLensFacesRebalanced = false;
            // A hole needs room in the lattice for itself and a cell on each side, which its place then keeps; the full
            // counts are what SubmapMapping lays the grid on, under a full-quad recombination as well
            Dictionary<SubmapFace, double[][][]> faceLoopVertexPoints = new Dictionary<SubmapFace, double[][][]>();
            foreach (var face in submapped)
            {
                if (face.HasHoles) faceLoopVertexPoints.Add(face, GetLoopVertexPoints(face));
            }
            // The submapped faces the balance cannot keep are meshed free, and the balance is made again without them,
            // until it keeps all that are left; the transfinite faces alone are balanced as without them
            Dictionary<int, int> edgeIdCount;
            Dictionary<int, int> sizedEdgeIdCounts;
            List<TransfiniteSidePair> unbalanced;
            List<TransfiniteSideTriple> unbalancedTriples;
            MirrorCountRows mirrorRows = null;
            List<SubmapFace> searchedFaces = submapped.Where(face => face.HasSearchedTurns).ToList();
            submapped = submapped.Except(searchedFaces).ToList();
            Dictionary<int, int> heldCounts = null;
            HashSet<int> userPinnedEdgeIds = null;
            List<SubmapFace> allBeforeLeavingOut = null;
            List<SubmapFace> leaveOutCandidates = null;
            SubmapFace leftOutFace = null;
            bool leavingOutExhausted = false;
            const int maxNumOfLeftOutFaces = 6;
            const string cannotAgreeReason = "its numbers of elements cannot agree with those of the structured " +
                                             "faces beside it";
            // The faces whose turns were found by search join once the others are balanced, and the curved faces split
            // into patches once those are, all of them in one balance. Each stage takes the numbers the faces kept
            // before it carry: the edges of those faces and the user's keep them, and only an edge no such face meets
            // may change. A face of a stage that is given up leaves the next balance without its rows
            Dictionary<int, int> preCurvedCounts = null;
            bool JoinHeldStage(HashSet<int> keptFaceEdgeIds)
            {
                if (searchedFaces.Count == 0 && curvedPatchFaces.Count == 0 && curvedStripFaces.Count == 0) return false;
                heldCounts = edgeIdCount.Where(entry => keptFaceEdgeIds.Contains(entry.Key))
                                        .ToDictionary(entry => entry.Key, entry => entry.Value);
                if (userPinnedEdgeIds == null) userPinnedEdgeIds = pinnedEdgeIds;
                pinnedEdgeIds = new HashSet<int>(userPinnedEdgeIds.Concat(heldCounts.Keys));
                if (searchedFaces.Count > 0)
                {
                    submapped.AddRange(searchedFaces);
                    searchedFaces = new List<SubmapFace>();
                }
                else
                {
                    preCurvedCounts = new Dictionary<int, int>(edgeIdCount);
                    // An edge two curved faces share keeps its count, so that the mesher refusing one of them later
                    // leaves the other on the counts it had
                    int heldCount;
                    foreach (var edgeId in curvedPatchFaces.Concat(curvedStripFaces)
                                                           .SelectMany(face => face.LoopEdgeIds.SelectMany(ids => ids)
                                                                                   .Distinct())
                                                           .GroupBy(edgeId => edgeId).Where(group => group.Count() > 1)
                                                           .Select(group => group.Key))
                    {
                        if (pinnedEdgeIds.Contains(edgeId)) continue;
                        if (!edgeIdCount.TryGetValue(edgeId, out heldCount)) heldCount = naturalCounts[edgeId];
                        heldCounts[edgeId] = heldCount;
                        pinnedEdgeIds.Add(edgeId);
                    }
                    patchFaces.AddRange(curvedPatchFaces);
                    curvedPatchFaces = new List<PatchFace>();
                    transitionStripFaces.AddRange(curvedStripFaces);
                    curvedStripFaces = new List<PatchFace>();
                }
                return true;
            }
            while (true)
            {
                pairs = new List<TransfiniteSidePair>();
                triples = new List<TransfiniteSideTriple>();
                foreach (var face in faces)
                {
                    if (face.NumberOfSides == 4)
                    {
                        pairs.Add(new TransfiniteSidePair(face.FaceId, face.SideEdgeIds[0], face.SideEdgeIds[2]));
                        pairs.Add(new TransfiniteSidePair(face.FaceId, face.SideEdgeIds[1], face.SideEdgeIds[3]));
                    }
                    else if (IsPolar(face)) pairs.Add(face.GetPolarSidePair(GetPolarCornerIndex(face)));
                    else triples.Add(new TransfiniteSideTriple(face.FaceId, face.SideEdgeIds));
                }
                transfiniteEdgeIds = new HashSet<int>(faces.SelectMany(face => face.SideEdgeIds.SelectMany(side => side)));
                HashSet<int> edgeIds = new HashSet<int>(transfiniteEdgeIds);
                edgeIds.UnionWith(submapped.SelectMany(face => face.AllEdgeIds));
                edgeIds.UnionWith(rings.SelectMany(face => face.AllEdgeIds));
                edgeIds.UnionWith(tubes.SelectMany(face => face.AllEdgeIds));
                edgeIds.UnionWith(caps.SelectMany(face => face.AllEdgeIds));
                edgeIds.UnionWith(lenses.SelectMany(face => face.AllEdgeIds));
                edgeIds.UnionWith(freeFaceLoopEdgeIds.Values.SelectMany(loopEdgeIds => loopEdgeIds));
                // The faces split into patches are balanced together with the structured faces: their edges are mostly
                // shared with them, and counts held for those would leave the rows of the patches no freedom
                IEnumerable<int> patchVariables = patchFaces.SelectMany(face => face.LoopEdgeIds.SelectMany(ids => ids)
                                                                                .Concat(patchLayouts[face].Targets.Keys));
                edgeIds.UnionWith(patchVariables);
                IEnumerable<int> stripEdgeIds = transitionStripFaces.SelectMany(face => face.LoopEdgeIds
                                                                                            .SelectMany(ids => ids));
                edgeIds.UnionWith(stripEdgeIds);
                HashSet<int> loopStructuredEdgeIds = new HashSet<int>(transfiniteEdgeIds);
                loopStructuredEdgeIds.UnionWith(submapped.SelectMany(face => face.AllEdgeIds));
                loopStructuredEdgeIds.UnionWith(rings.SelectMany(face => face.AllEdgeIds));
                loopStructuredEdgeIds.UnionWith(tubes.SelectMany(face => face.AllEdgeIds));
                loopStructuredEdgeIds.UnionWith(caps.SelectMany(face => face.AllEdgeIds));
                loopStructuredEdgeIds.UnionWith(lenses.SelectMany(face => face.AllEdgeIds));
                loopStructuredEdgeIds.UnionWith(patchVariables);
                loopStructuredEdgeIds.UnionWith(stripEdgeIds);
                Dictionary<int, int> targetCounts = new Dictionary<int, int>(naturalCounts);
                foreach (var edgeId in naturalCounts.Keys)
                {
                    if (!loopStructuredEdgeIds.Contains(edgeId)) targetCounts[edgeId] = freeCounts[edgeId];
                }
                edgeIdCount = new Dictionary<int, int>();
                foreach (var edgeId in naturalCounts.Keys)
                {
                    if (!edgeIds.Contains(edgeId)) continue;
                    int heldCount;
                    if (heldCounts != null && heldCounts.TryGetValue(edgeId, out heldCount)) edgeIdCount[edgeId] = heldCount;
                    else if (pinnedEdgeIds.Contains(edgeId))
                        edgeIdCount[edgeId] = Math.Max(1, _gmshData.EdgeIdNumElements[edgeId]);
                    else edgeIdCount[edgeId] = targetCounts[edgeId];
                }
                // The edges of a ring or a tube that is not paired aim at their shares of the total of its other loop
                IEnumerable<int[][]> unpairedLoops = rings.Where(face => !face.IsPaired)
                                                          .Select(face => new int[][] { face.OuterEdgeIds, face.InnerEdgeIds })
                                                          .Concat(tubes.Where(face => !face.IsPaired)
                                                                       .Select(face => new int[][] { face.FirstRimEdgeIds,
                                                                                                     face.SecondRimEdgeIds }));
                foreach (var entry in GetLoopTargetCounts(unpairedLoops, edgeId => edgeIdCount[edgeId]))
                {
                    if (pinnedEdgeIds.Contains(entry.Key)) continue;
                    targetCounts[entry.Key] = entry.Value;
                    edgeIdCount[entry.Key] = entry.Value;
                }
                // The edges of a round hole of a submapped face aim at the count of the ring around it
                foreach (var entry in GetRingedHoleTargetCounts(submapped, edgeId => naturalCounts[edgeId]))
                {
                    if (pinnedEdgeIds.Contains(entry.Key)) continue;
                    targetCounts[entry.Key] = entry.Value;
                    edgeIdCount[entry.Key] = entry.Value;
                }
                Dictionary<TransfiniteSidePair, SubmapFace> submapPairFaces = new Dictionary<TransfiniteSidePair, SubmapFace>();
                List<TransfiniteSidePair> allPairs = new List<TransfiniteSidePair>(pairs);
                foreach (var face in submapped)
                {
                    foreach (var pair in face.GetAllSidePairs())
                    {
                        submapPairFaces.Add(pair, face);
                        allPairs.Add(pair);
                    }
                }
                Dictionary<TransfiniteSidePair, RingFace> ringPairFaces = new Dictionary<TransfiniteSidePair, RingFace>();
                foreach (var face in rings)
                {
                    if (HasPinnedRingTransition(face)) continue;
                    foreach (var pair in face.GetSidePairs())
                    {
                        ringPairFaces.Add(pair, face);
                        allPairs.Add(pair);
                    }
                }
                Dictionary<TransfiniteSidePair, PatchFace> patchPairFaces = new Dictionary<TransfiniteSidePair, PatchFace>();
                foreach (var face in patchFaces)
                {
                    foreach (var row in patchLayouts[face].Rows)
                    {
                        TransfiniteSidePair pair = new TransfiniteSidePair(face.FaceId, row[0], row[1]);
                        patchPairFaces.Add(pair, face);
                        allPairs.Add(pair);
                    }
                }
                // A transition strip runs between its two sides held at different counts, and its other two sides, its
                // rows, are given equal counts
                Dictionary<TransfiniteSidePair, PatchFace> stripPairFaces = new Dictionary<TransfiniteSidePair, PatchFace>();
                Dictionary<PatchFace, int> stripRowSides = new Dictionary<PatchFace, int>();
                foreach (var face in transitionStripFaces)
                {
                    int[][] sides = GetStripSideEdgeIds(face);
                    int rowSide = GetStripRowSide(sides, pinnedEdgeIds, edgeId => edgeIdCount[edgeId]);
                    if (rowSide < 0) continue;
                    stripRowSides.Add(face, rowSide);
                    TransfiniteSidePair pair = new TransfiniteSidePair(face.FaceId, sides[rowSide], sides[rowSide + 2]);
                    stripPairFaces.Add(pair, face);
                    allPairs.Add(pair);
                }
                Dictionary<TransfiniteSidePair, TubeFace> tubePairFaces = new Dictionary<TransfiniteSidePair, TubeFace>();
                foreach (var face in tubes)
                {
                    if (HasPinnedTubeTransition(face)) continue;
                    foreach (var pair in face.GetSidePairs())
                    {
                        tubePairFaces.Add(pair, face);
                        allPairs.Add(pair);
                    }
                }
                HashSet<int> structuredFaceIds = new HashSet<int>(faces.Select(face => face.FaceId)
                                                                       .Concat(submapped.Select(face => face.FaceId))
                                                                       .Concat(rings.Select(face => face.FaceId))
                                                                       .Concat(tubes.Select(face => face.FaceId))
                                                                       .Concat(caps.Select(face => face.FaceId))
                                                                       .Concat(lenses.Select(face => face.FaceId)));
                structuredFaceIds.UnionWith(patchFaces.Select(face => face.FaceId));
                structuredFaceIds.UnionWith(transitionStripFaces.Select(face => face.FaceId));
                HashSet<int> freeFaceEdgeIds = new HashSet<int>();
                Tuple<int, int>[] boundaryDimTags;
                foreach (var surfaceDimTag in surfaceDimTags)
                {
                    if (structuredFaceIds.Contains(surfaceDimTag.Item2)) continue;
                    Gmsh.Model.GetBoundary(new Tuple<int, int>[] { surfaceDimTag }, out boundaryDimTags, false, false, false);
                    freeFaceEdgeIds.UnionWith(boundaryDimTags.Select(dimTag => Math.Abs(dimTag.Item2)));
                }
                sizedEdgeIdCounts = _sizedEdgeIdNumElements.Where(entry => edgeIdCount.ContainsKey(entry.Key))
                                                           .ToDictionary(entry => entry.Key, entry => entry.Value);
                List<int[]> evenSides = freeFaceLoopEdgeIds.Where(entry => !structuredFaceIds.Contains(entry.Key))
                                                           .OrderBy(entry => entry.Key).Select(entry => entry.Value).ToList();
                if (allPairs.Count == 0 && triples.Count == 0 && evenSides.Count == 0 && caps.Count == 0 &&
                    lenses.Count == 0 && (!fullQuad || (rings.Count == 0 && tubes.Count == 0)))
                {
                    unbalanced = new List<TransfiniteSidePair>();
                    unbalancedTriples = new List<TransfiniteSideTriple>();
                    if (JoinHeldStage(loopStructuredEdgeIds)) continue;
                    break;
                }
                // Even counts on every edge under a full-quad recombination, and on the edges that turn in their middle,
                // which are split there into two halves of as many elements; a multiple of four on an edge that turns
                // twice and on the edges of a round hole that must add up to one
                Dictionary<int, int> edgeIdMultiples = new Dictionary<int, int>();
                foreach (var face in submapped)
                {
                    if (fullQuad)
                    {
                        foreach (var edgeId in face.AllEdgeIds) edgeIdMultiples[edgeId] = 2;
                    }
                    foreach (var entry in face.GetAllEdgeMultiples(HasPinnedRectangularHole))
                    {
                        int multiple;
                        if (!edgeIdMultiples.TryGetValue(entry.Key, out multiple) || multiple < entry.Value)
                            edgeIdMultiples[entry.Key] = entry.Value;
                    }
                }
                if (fullQuad)
                {
                    foreach (var edgeId in rings.SelectMany(face => face.AllEdgeIds)
                                                .Concat(tubes.SelectMany(face => face.AllEdgeIds))
                                                .Concat(caps.SelectMany(face => face.AllEdgeIds))
                                                .Concat(lenses.SelectMany(face => face.AllEdgeIds)))
                    {
                        if (!edgeIdMultiples.ContainsKey(edgeId)) edgeIdMultiples[edgeId] = 2;
                    }
                }
                Dictionary<SubmapSeparation, SubmapFace> separationFaces = new Dictionary<SubmapSeparation, SubmapFace>();
                List<SubmapSeparation> separations = new List<SubmapSeparation>();
                foreach (var face in submapped)
                {
                    List<SubmapSeparation> faceSeparations = face.GetSeparations(face.EdgeIds.Select(getEdgeLength).ToArray(),
                                                                                 bound);
                    if (face.HasHoles) faceSeparations.AddRange(face.GetRoomRows(faceLoopVertexPoints[face], 1,
                                                                                    GetMaxElementSize(), HasPinnedRectangularHole));
                    foreach (var separation in faceSeparations)
                    {
                        separationFaces.Add(separation, face);
                        separations.Add(separation);
                    }
                }
                // A mirror plane of the part asks for the same count on a piece of an edge and on its image, and for
                // the sums a mirrored grid needs where it cuts a structured face; the inner lines of a lens grid end
                // at nodes
                mirrorRows = GetMirrorCountRows(edgeIdCount.Keys.Where(id => !IsPatchVariable(id)).ToList(),
                                                edgeId => targetCounts[edgeId],
                                                faces.Select(face => face.FaceId)
                                                     .Concat(submapped.Select(face => face.FaceId))
                                                     .Concat(rings.Select(face => face.FaceId)),
                                                lenses.Select(face => face.FaceId), submapped);
                // A face split along its own mirror line that a mirror plane of the part maps onto itself the same way
                // is asked for equal counts on the two sides of the line as the part is, where the counts allow
                foreach (var face in patchFaces)
                {
                    if (mirrorRows != null && IsPatchFaceMirrored(face))
                        mirrorRows.EqualSides.AddRange(patchLayouts[face].MirrorRows);
                }
                // A cut and a moved edge of a curved face split into patches keep a share of the count they had before the
                // curved faces joined, or the curvature asks for, which leaves with the face
                Dictionary<int, int> curvedMinimumCounts = new Dictionary<int, int>();
                foreach (var face in patchFaces.Where(face => face.IsCharted))
                {
                    int countBefore;
                    foreach (var edgeId in face.LoopEdgeIds.SelectMany(ids => ids))
                    {
                        if (pinnedEdgeIds.Contains(edgeId)) continue;
                        if (preCurvedCounts == null || !preCurvedCounts.TryGetValue(edgeId, out countBefore))
                            countBefore = naturalCounts[edgeId];
                        curvedMinimumCounts[edgeId] = GetCurvedPatchMinimumCount(countBefore);
                    }
                    int[] cutIds = patchLayouts[face].CutIds;
                    for (int c = 0; c < cutIds.Length; c++)
                        curvedMinimumCounts[cutIds[c]] = Math.Max(GetCurvedPatchMinimumCount(naturalCounts[cutIds[c]]),
                                                                  face.GetCutMinimum(c, elementsPerTurn));
                }
                // and a transition strip as many rows as its sides of one edge carried before, MinNumOfStripRows at least
                foreach (var face in transitionStripFaces)
                {
                    int countBefore;
                    int[][] sides = GetStripSideEdgeIds(face);
                    int rowSide;
                    stripRowSides.TryGetValue(face, out rowSide);
                    for (int side = 0; side < 4; side++)
                    {
                        bool rows = stripRowSides.ContainsKey(face) && side % 2 == rowSide;
                        foreach (var edgeId in sides[side])
                        {
                            if (pinnedEdgeIds.Contains(edgeId)) continue;
                            if (preCurvedCounts == null || !preCurvedCounts.TryGetValue(edgeId, out countBefore))
                                countBefore = naturalCounts[edgeId];
                            int minimum = GetCurvedPatchMinimumCount(countBefore);
                            if (rows && sides[side].Length == 1)
                                minimum = Math.Max(GmshPatchMesher.MinNumOfStripRows, countBefore);
                            int current;
                            if (!curvedMinimumCounts.TryGetValue(edgeId, out current) || current < minimum)
                                curvedMinimumCounts[edgeId] = minimum;
                        }
                    }
                }
                List<SubmapSeparation> unbalancedSeparations;
                unbalanced = TransfiniteEdgeCountBalancer.Balance(edgeIdCount, targetCounts, pinnedEdgeIds, allPairs,
                                                                  triples, separations, out unbalancedTriples,
                                                                  out unbalancedSeparations, freeFaceEdgeIds,
                                                                  sizedEdgeIdCounts, maxSizeCounts, edgeIdMultiples, evenSides,
                                                                  caps.Where(face => face.HasRim).Select(face => face.RimEdgeIds)
                                                                      .ToList(),
                                                                  CapFace.MinNumberOfElementsRound,
                                                                  lenses.Select(face => face.AllEdgeIds).ToList(),
                                                                  lenses.SelectMany(face => face.SideEdgeIds).ToList(),
                                                                  LensFace.MinNumberOfElementsPerSide,
                                                                  lenses.Where(face => thinLensFaceIds.Contains(face.FaceId))
                                                                        .Select(face => face.SideEdgeIds)
                                                                        .Concat(GetFacingHoleEdgeIds(submapped)).ToList(),
                                                                  lenses.Where(face => face.NumberOfSides != 2)
                                                                        .Select(face => face.AllEdgeIds).ToList(),
                                                                  LensFace.MinNumberOfElementsInLoop, mirrorRows,
                                                                  GetRoundHoleEdgeIds(submapped),
                                                                  GetRoundHoleEdgeIds(submapped.Where(face =>
                                                                      raisedRoundHoleFaceIds.Contains(face.FaceId))),
                                                                  curvedMinimumCounts);
                //
                Dictionary<SubmapFace, string> dropped = new Dictionary<SubmapFace, string>();
                SubmapFace unbalancedFace;
                // An odd count on an edge that turns in its middle, which only the user sets, also leaves the doubled
                // sums of its face unequal, and is the reason to name, as are a count that is not a multiple of four on
                // an edge that turns twice and on a round hole, and unequal counts on the edges of a round hole
                foreach (var face in submapped)
                {
                    string indivisibleReason = face.GetIndivisibleCountReason(edgeIdCount);
                    if (indivisibleReason != null) dropped.Add(face, indivisibleReason);
                }
                foreach (var pair in unbalanced)
                {
                    if (submapPairFaces.TryGetValue(pair, out unbalancedFace) && !dropped.ContainsKey(unbalancedFace))
                        dropped.Add(unbalancedFace, "the numbers of elements set on its edges leave its sides along " +
                                                    "one direction unequal to those along the opposite one");
                }
                foreach (var separation in unbalancedSeparations)
                {
                    unbalancedFace = separationFaces[separation];
                    if (!dropped.ContainsKey(unbalancedFace))
                        dropped.Add(unbalancedFace, "the numbers of elements set on its edges leave " +
                                                    GetSeparationDescription(separation));
                }
                string reason;
                foreach (var face in submapped)
                {
                    if (dropped.ContainsKey(face)) continue;
                    if (!face.AreCountsValid(edgeIdCount, out reason))
                        dropped.Add(face, GmshSubmapMesher.NameLoopEdges(face, reason));
                    else if (face.HasHoles &&
                             !SubmapHolePlacement.TryPlace(face, edgeIdCount, faceLoopVertexPoints[face], 1, out reason))
                        dropped.Add(face, GmshSubmapMesher.NameLoopEdges(face, reason));
                    else if (fullQuad && face.AllEdgeIds.Any(edgeId => edgeIdCount[edgeId] % 2 != 0))
                    {
                        // The halves of a turn edge set to twice an odd number leave an odd sum to balance
                        int[] oddHalvesEdgeIds = face.AllTurnEdgeIds.Where(edgeId => edgeIdCount[edgeId] % 4 != 0).ToArray();
                        dropped.Add(face, "the full-quad recombination meshes it on every second node of its edges, " +
                                          "and Edge " + face.AllEdgeIds.First(edgeId => edgeIdCount[edgeId] % 2 != 0) +
                                          " carries an odd number of elements" +
                                          (oddHalvesEdgeIds.Length == 0 ? "" :
                                           ", balancing the odd halves of Edge " + oddHalvesEdgeIds[0] +
                                           ", which turns a corner in its middle"));
                    }
                }
                // A ring whose loops, or edges that face each other, are left unequal, or that carries an odd count under a
                // full-quad recombination
                Dictionary<RingFace, string> droppedRings = new Dictionary<RingFace, string>();
                RingFace unbalancedRing;
                foreach (var pair in unbalanced)
                {
                    if (ringPairFaces.TryGetValue(pair, out unbalancedRing) && !droppedRings.ContainsKey(unbalancedRing))
                        droppedRings.Add(unbalancedRing, unbalancedRing.GetUnequalCountReason(edgeIdCount) ??
                                                         "the numbers of elements set on its edges leave its loops unequal");
                }
                foreach (var face in rings)
                {
                    if (droppedRings.ContainsKey(face)) continue;
                    reason = HasPinnedRingTransition(face) ? null : face.GetUnequalCountReason(edgeIdCount);
                    if (reason != null) droppedRings.Add(face, reason);
                    else if (fullQuad && face.AllEdgeIds.Any(edgeId => edgeIdCount[edgeId] % 2 != 0))
                        droppedRings.Add(face, "the full-quad recombination meshes it on every second node of its " +
                                               "edges, and Edge " + face.AllEdgeIds.First(edgeId => edgeIdCount[edgeId] % 2 != 0) +
                                               " carries an odd number of elements");
                }
                // A tube likewise, by its rims and its seam
                Dictionary<TubeFace, string> droppedTubes = new Dictionary<TubeFace, string>();
                TubeFace unbalancedTube;
                foreach (var pair in unbalanced)
                {
                    if (tubePairFaces.TryGetValue(pair, out unbalancedTube) && !droppedTubes.ContainsKey(unbalancedTube))
                        droppedTubes.Add(unbalancedTube, unbalancedTube.GetUnequalCountReason(edgeIdCount) ??
                                                         "the numbers of elements set on its edges leave its rims unequal");
                }
                foreach (var face in tubes)
                {
                    if (droppedTubes.ContainsKey(face)) continue;
                    reason = HasPinnedTubeTransition(face) ? null : face.GetUnequalCountReason(edgeIdCount);
                    if (reason != null) droppedTubes.Add(face, reason);
                    else if (fullQuad && face.AllEdgeIds.Any(edgeId => edgeIdCount[edgeId] % 2 != 0))
                        droppedTubes.Add(face, "the full-quad recombination meshes it on every second node of its " +
                                               "edges, and Edge " + face.AllEdgeIds.First(edgeId => edgeIdCount[edgeId] % 2 != 0) +
                                               " carries an odd number of elements");
                }
                // A cap by its rim and its seam, which takes the number chosen for its blocks when it is not set
                Dictionary<CapFace, string> droppedCaps = new Dictionary<CapFace, string>();
                foreach (var face in caps)
                {
                    int numOfElementsRound = face.HasRim ? face.RimEdgeIds.Sum(edgeId => edgeIdCount[edgeId]) :
                                                           capNumOfElementsRound[face.FaceId];
                    if (!pinnedEdgeIds.Contains(face.SeamEdgeId) && numOfElementsRound % 2 == 0 &&
                        numOfElementsRound >= CapFace.MinNumberOfElementsRound)
                        edgeIdCount[face.SeamEdgeId] = CapFace.GetSeamNumOfElements(naturalCounts[face.SeamEdgeId],
                                                                                    numOfElementsRound, face.NumberOfPoles,
                                                                                    fullQuad);
                    reason = face.GetCountReason(edgeIdCount, numOfElementsRound);
                    if (reason != null) droppedCaps.Add(face, reason);
                    else if (fullQuad && face.AllEdgeIds.Any(edgeId => edgeIdCount[edgeId] % 2 != 0))
                        droppedCaps.Add(face, "the full-quad recombination meshes it on every second node of its " +
                                              "edges, and Edge " + face.AllEdgeIds.First(edgeId => edgeIdCount[edgeId] % 2 != 0) +
                                              " carries an odd number of elements");
                }
                // A lens face by the sum of its edges and the elements of its sides
                Dictionary<LensFace, string> droppedLenses = new Dictionary<LensFace, string>();
                foreach (var face in lenses)
                {
                    reason = face.GetCountReason(edgeIdCount);
                    if (reason != null) droppedLenses.Add(face, reason);
                    else if (fullQuad && face.AllEdgeIds.Any(edgeId => edgeIdCount[edgeId] % 2 != 0))
                        droppedLenses.Add(face, "the full-quad recombination meshes it on every second node of its " +
                                                "edges, and Edge " +
                                                face.AllEdgeIds.First(edgeId => edgeIdCount[edgeId] % 2 != 0) +
                                                " carries an odd number of elements");
                }
                // A face split into patches whose rows are left unequal
                Dictionary<PatchFace, string> droppedPatches = new Dictionary<PatchFace, string>();
                PatchFace unbalancedPatchFace;
                foreach (var pair in unbalanced)
                {
                    if (patchPairFaces.TryGetValue(pair, out unbalancedPatchFace) &&
                        !droppedPatches.ContainsKey(unbalancedPatchFace))
                        droppedPatches.Add(unbalancedPatchFace, "the numbers of elements set on its edges leave the " +
                                                                "sides of its patches unequal");
                }
                foreach (var face in patchFaces.Where(face => face.IsCharted && !droppedPatches.ContainsKey(face)))
                {
                    int[] cutIds = patchLayouts[face].CutIds;
                    for (int c = 0; c < cutIds.Length; c++)
                    {
                        int minimum = face.GetCutMinimum(c, elementsPerTurn);
                        if (edgeIdCount[cutIds[c]] >= minimum) continue;
                        droppedPatches.Add(face, "the numbers of elements of the structured faces beside it leave a cut " +
                                                 "of its patches " + edgeIdCount[cutIds[c]] + " elements, fewer than the " +
                                                 minimum + " the curvature along it asks for");
                        break;
                    }
                }
                // A transition strip whose rows are left unequal, or whose sides leave it no room for its transitions
                Dictionary<PatchFace, string> droppedStrips = new Dictionary<PatchFace, string>();
                PatchFace unbalancedStripFace;
                foreach (var pair in unbalanced)
                {
                    if (stripPairFaces.TryGetValue(pair, out unbalancedStripFace) &&
                        !droppedStrips.ContainsKey(unbalancedStripFace))
                        droppedStrips.Add(unbalancedStripFace, "the numbers of elements set on its edges leave the rows " +
                                                               "of its transition strip unequal");
                }
                foreach (var face in transitionStripFaces)
                {
                    if (droppedStrips.ContainsKey(face)) continue;
                    int rowSide;
                    reason = stripRowSides.TryGetValue(face, out rowSide) ?
                             GetStripCountReason(face, rowSide, edgeId => edgeIdCount[edgeId]) :
                             "its transition strip has no two opposite sides held at different numbers of elements";
                    if (reason != null) droppedStrips.Add(face, reason);
                }
                // A curved face whose patches are given up is laid as its transition strip in the next balance
                PatchFace[] stripCandidates = droppedPatches.Keys.Where(face => face.IsCharted && face.StripCorners != null)
                                                                 .ToArray();
                if (stripCandidates.Length > 0)
                {
                    patchFaces = patchFaces.Except(stripCandidates).ToList();
                    transitionStripFaces.AddRange(stripCandidates);
                    continue;
                }
                // A curved face given up takes along the curved faces it shares a moved edge with, and the moved edges of
                // all of them get back the counts they had before the curved faces joined
                if (preCurvedCounts != null && (droppedPatches.Keys.Any(face => face.IsCharted) || droppedStrips.Count > 0))
                {
                    List<PatchFace> curvedFaces = patchFaces.Where(face => face.IsCharted).Concat(transitionStripFaces)
                                                            .ToList();
                    Func<PatchFace, bool> isGivenUp = face => droppedPatches.ContainsKey(face) ||
                                                              droppedStrips.ContainsKey(face);
                    Queue<PatchFace> givenUp = new Queue<PatchFace>(curvedFaces.Where(isGivenUp));
                    while (givenUp.Count > 0)
                    {
                        PatchFace face = givenUp.Dequeue();
                        HashSet<int> movedEdgeIds = new HashSet<int>(face.LoopEdgeIds.SelectMany(ids => ids)
                                                                         .Where(id => !pinnedEdgeIds.Contains(id)));
                        foreach (var twin in curvedFaces)
                        {
                            if (isGivenUp(twin)) continue;
                            int sharedEdgeId = twin.LoopEdgeIds.SelectMany(ids => ids).FirstOrDefault(movedEdgeIds.Contains);
                            if (sharedEdgeId == 0) continue;
                            string twinReason = "Surface " + face.FaceId + ", which shares Edge " + sharedEdgeId +
                                                " with it, is meshed free";
                            if (transitionStripFaces.Contains(twin)) droppedStrips.Add(twin, twinReason);
                            else droppedPatches.Add(twin, twinReason);
                            givenUp.Enqueue(twin);
                        }
                    }
                    int countBefore;
                    foreach (var edgeId in curvedFaces.Where(isGivenUp)
                                                      .SelectMany(face => face.LoopEdgeIds.SelectMany(ids => ids))
                                                      .Where(id => !pinnedEdgeIds.Contains(id)).ToArray())
                    {
                        if (!preCurvedCounts.TryGetValue(edgeId, out countBefore)) continue;
                        heldCounts[edgeId] = countBefore;
                        pinnedEdgeIds.Add(edgeId);
                    }
                }
                bool transfiniteUnbalanced = unbalancedTriples.Count > 0 ||
                                             unbalanced.Any(pair => !submapPairFaces.ContainsKey(pair) &&
                                                                    !ringPairFaces.ContainsKey(pair) &&
                                                                    !tubePairFaces.ContainsKey(pair) &&
                                                                    !patchPairFaces.ContainsKey(pair) &&
                                                                    !stripPairFaces.ContainsKey(pair));
                // A submapped face left out on trial is the one meshed free when the others agree without it and none
                // of them is given up; otherwise the next one is left out, and after the last all join again
                if (leftOutFace != null)
                {
                    if (!transfiniteUnbalanced && dropped.Count == 0 && droppedRings.Count == 0 &&
                        droppedTubes.Count == 0 && droppedCaps.Count == 0 && droppedLenses.Count == 0 &&
                        droppedPatches.Count == 0 && droppedStrips.Count == 0)
                    {
                        LensFace leftOutLensFace;
                        SubmapFace agreedWithoutFace = leftOutFace;
                        leftOutFace = null;
                        if (_lensFallbackFaces.TryGetValue(agreedWithoutFace.FaceId, out leftOutLensFace))
                        {
                            _lensFallbackFaces.Remove(agreedWithoutFace.FaceId);
                            lenses.Add(leftOutLensFace);
                            if (thinFallbackFaceIds.Contains(agreedWithoutFace.FaceId))
                                thinLensFaceIds.Add(agreedWithoutFace.FaceId);
                            continue;
                        }
                        WriteSubmapFreeMessage(agreedWithoutFace.FaceId, cannotAgreeReason);
                    }
                    else
                    {
                        int nextIndex = leaveOutCandidates.IndexOf(leftOutFace) + 1;
                        leftOutFace = nextIndex < leaveOutCandidates.Count ? leaveOutCandidates[nextIndex] : null;
                        leavingOutExhausted = leftOutFace == null;
                        submapped = allBeforeLeavingOut.Where(face => face != leftOutFace).ToList();
                        continue;
                    }
                }
                // Transfinite faces linked so that no counts balance them, whatever numbers are set, are meshed free
                if (transfiniteUnbalanced)
                {
                    List<TransfiniteFace> blockedFaces = GetStructurallyUnbalancedFaces(faces, pairs, triples, targetCounts);
                    if (blockedFaces.Count > 0)
                    {
                        foreach (var face in blockedFaces)
                        {
                            WriteTransfiniteFreeMessage(face.FaceId, face.NumberOfSides == 4 || IsPolar(face) ?
                                "its opposite sides cannot be given the same number of elements together with those of " +
                                "the structured faces linked to it, whatever the element sizes" :
                                "its " + GetSideNumberWord(face.NumberOfSides) + " sides cannot be given numbers of " +
                                "elements " + GetSideNumberWord(face.NumberOfSides) + " blocks of quads fill together " +
                                "with those of the structured faces linked to it, whatever the element sizes");
                        }
                        faces = faces.Except(blockedFaces).ToList();
                        continue;
                    }
                }
                // A face of five sides or more is laid as blocks because the submapping is on, not because it was asked
                // for, and is meshed free where the numbers of elements leave its blocks none, as a submapped face is
                List<TransfiniteFace> unfilledFanFaces =
                    faces.Where(face => face.NumberOfSides > 4 &&
                                        unbalancedTriples.Any(triple => triple.FaceId == face.FaceId)).ToList();
                if (unfilledFanFaces.Count > 0)
                {
                    foreach (var face in unfilledFanFaces)
                    {
                        WriteTransfiniteFreeMessage(face.FaceId, "its " + GetSideNumberWord(face.NumberOfSides) +
                                                    " sides cannot be given numbers of elements " +
                                                    GetSideNumberWord(face.NumberOfSides) + " blocks of quads fill");
                    }
                    faces = faces.Except(unfilledFanFaces).ToList();
                    continue;
                }
                if (dropped.Count == 0 && droppedRings.Count == 0 && droppedTubes.Count == 0 && droppedCaps.Count == 0 &&
                    droppedLenses.Count == 0 && droppedPatches.Count == 0 && droppedStrips.Count == 0 &&
                    transfiniteUnbalanced &&
                    (submapped.Count > 0 || rings.Count > 0 || tubes.Count > 0 || caps.Count > 0 || lenses.Count > 0 ||
                     patchFaces.Count > 0 || transitionStripFaces.Count > 0))
                {
                    // One submapped face alone may stand in the way: the ones on the edges of the sides left unequal
                    // first, a few are left out in turn before all the faces are given up
                    if (!leavingOutExhausted && submapped.Count > 1)
                    {
                        HashSet<int> unequalEdgeIds =
                            new HashSet<int>(unbalanced.SelectMany(pair => pair.SideA.Concat(pair.SideB)));
                        allBeforeLeavingOut = submapped;
                        leaveOutCandidates =
                            submapped.OrderBy(face => face.AllEdgeIds.Any(unequalEdgeIds.Contains) ? 0 : 1)
                                     .ThenBy(face => face.FaceId).Take(maxNumOfLeftOutFaces).ToList();
                        leftOutFace = leaveOutCandidates[0];
                        submapped = allBeforeLeavingOut.Where(face => face != leftOutFace).ToList();
                        continue;
                    }
                    leavingOutExhausted = false;
                    foreach (var face in patchFaces)
                        droppedPatches.Add(face, cannotAgreeReason);
                    foreach (var face in transitionStripFaces)
                        droppedStrips.Add(face, cannotAgreeReason);
                    foreach (var face in submapped)
                        dropped.Add(face, cannotAgreeReason);
                    foreach (var face in rings)
                        droppedRings.Add(face, "its numbers of elements cannot agree with those of the structured faces " +
                                               "beside it");
                    foreach (var face in tubes)
                        droppedTubes.Add(face, "its numbers of elements cannot agree with those of the structured faces " +
                                               "beside it");
                    foreach (var face in caps)
                        droppedCaps.Add(face, "its numbers of elements cannot agree with those of the structured faces " +
                                              "beside it");
                    foreach (var face in lenses)
                        droppedLenses.Add(face, "its numbers of elements cannot agree with those of the structured " +
                                                "faces beside it");
                }
                if (dropped.Count == 0 && droppedRings.Count == 0 && droppedTubes.Count == 0 && droppedCaps.Count == 0 &&
                    droppedLenses.Count == 0 && droppedPatches.Count == 0 && droppedStrips.Count == 0)
                {
                    // A face whose rows the balanced counts do not lay, as a rounded corner too tight for them, joins one more
                    // balance without them (GmshArcStrip), which the counts made for them would otherwise be laid on
                    List<SubmapFace> refusedStripFaces = submapped.Where(face => face.HasBalancedArcStrip &&
                        !IsSubmapGridKept(face, edgeIdCount, trialEdgeIds)).ToList();
                    if (refusedStripFaces.Count > 0)
                    {
                        foreach (var face in refusedStripFaces)
                        {
                            face.WithoutArcStrips = true;
                            _writeOutput?.Invoke(NameGmshEntities("Submapping: Surface " + face.FaceId + " is laid without " +
                                                                  "the rows along its arc - its grid with them is not kept."));
                        }
                        continue;
                    }
                    // A submapped face that is a lens face and whose grid the balanced counts refuse joins one more
                    // balance as a lens face, which the submapping's counts would otherwise be laid on
                    if (refusedSubmapLensFacesRebalanced)
                    {
                        if (JoinHeldStage(loopStructuredEdgeIds)) continue;
                        break;
                    }
                    refusedSubmapLensFacesRebalanced = true;
                    List<SubmapFace> refusedFaces =
                        submapped.Where(face => _lensFallbackFaces.ContainsKey(face.FaceId) &&
                                                !IsSubmapGridKept(face, edgeIdCount, trialEdgeIds)).ToList();
                    if (refusedFaces.Count == 0)
                    {
                        if (JoinHeldStage(loopStructuredEdgeIds)) continue;
                        break;
                    }
                    foreach (var face in refusedFaces)
                    {
                        lenses.Add(_lensFallbackFaces[face.FaceId]);
                        _lensFallbackFaces.Remove(face.FaceId);
                        if (thinFallbackFaceIds.Contains(face.FaceId)) thinLensFaceIds.Add(face.FaceId);
                    }
                    submapped = submapped.Where(face => !refusedFaces.Contains(face)).ToList();
                    continue;
                }
                // A face that cannot take the counts the rows along its arc ask for joins the next balance without them
                List<SubmapFace> stripFaces = submapped.Where(face => dropped.ContainsKey(face) && face.HasBalancedArcStrip &&
                                                                      face.GetIndivisibleCountReason(edgeIdCount) == null)
                                                       .ToList();
                if (stripFaces.Count > 0)
                {
                    foreach (var face in stripFaces)
                    {
                        face.WithoutArcStrips = true;
                        _writeOutput?.Invoke(NameGmshEntities("Submapping: Surface " + face.FaceId + " is laid without " +
                                                              "the rows along its arc - " + dropped[face] + "."));
                    }
                    continue;
                }
                // A dropped submapped face that is a lens face joins the next balance as one
                LensFace fallbackFace;
                foreach (var face in submapped)
                {
                    if (!dropped.TryGetValue(face, out reason)) continue;
                    if (_lensFallbackFaces.TryGetValue(face.FaceId, out fallbackFace))
                    {
                        _lensFallbackFaces.Remove(face.FaceId);
                        lenses.Add(fallbackFace);
                        if (thinFallbackFaceIds.Contains(face.FaceId)) thinLensFaceIds.Add(face.FaceId);
                    }
                    else WriteSubmapFreeMessage(face.FaceId, reason);
                }
                foreach (var face in rings)
                {
                    if (droppedRings.TryGetValue(face, out reason)) WriteRingFreeMessage(face.FaceId, reason);
                }
                foreach (var face in tubes)
                {
                    if (droppedTubes.TryGetValue(face, out reason)) WriteTubeFreeMessage(face.FaceId, reason);
                }
                foreach (var face in caps)
                {
                    if (droppedCaps.TryGetValue(face, out reason)) WriteCapFreeMessage(face.FaceId, reason);
                }
                foreach (var face in lenses)
                {
                    if (droppedLenses.TryGetValue(face, out reason)) WriteLensFreeMessage(face.FaceId, reason);
                }
                foreach (var entry in droppedPatches) WritePatchFreeMessage(entry.Key.FaceId, entry.Value);
                foreach (var entry in droppedStrips) WritePatchFreeMessage(entry.Key.FaceId, entry.Value);
                patchFaces = patchFaces.Where(face => !droppedPatches.ContainsKey(face)).ToList();
                transitionStripFaces = transitionStripFaces.Where(face => !droppedStrips.ContainsKey(face)).ToList();
                submapped = submapped.Where(face => !dropped.ContainsKey(face)).ToList();
                rings = rings.Where(face => !droppedRings.ContainsKey(face)).ToList();
                tubes = tubes.Where(face => !droppedTubes.ContainsKey(face)).ToList();
                caps = caps.Where(face => !droppedCaps.ContainsKey(face)).ToList();
                lenses = lenses.Where(face => !droppedLenses.ContainsKey(face)).ToList();
            }
            if (leftOutFace != null) WriteSubmapFreeMessage(leftOutFace.FaceId, cannotAgreeReason);
            if (userPinnedEdgeIds != null) pinnedEdgeIds = userPinnedEdgeIds;
            if (unbalanced.Count > 0 || unbalancedTriples.Count > 0)
                throw new CaeException(GetUnbalancedSidesMessage(unbalanced, unbalancedTriples, edgeIdCount,
                                                                 pinnedEdgeIds, null, sizedEdgeIdCounts));
            // What keeps the total around a face meshed free odd, for the message of the quad-dominant conversion
            HashSet<int> finalStructuredFaceIds = new HashSet<int>(faces.Select(face => face.FaceId)
                                                                        .Concat(submapped.Select(face => face.FaceId))
                                                                        .Concat(rings.Select(face => face.FaceId))
                                                                        .Concat(tubes.Select(face => face.FaceId))
                                                                        .Concat(caps.Select(face => face.FaceId))
                                                                        .Concat(lenses.Select(face => face.FaceId)));
            foreach (var entry in freeFaceLoopEdgeIds.OrderBy(entry => entry.Key))
            {
                if (finalStructuredFaceIds.Contains(entry.Key)) continue;
                int total = 0;
                foreach (var edgeId in entry.Value)
                {
                    int edgeCount;
                    total += edgeIdCount.TryGetValue(edgeId, out edgeCount) ? edgeCount : freeCounts[edgeId];
                }
                if (total % 2 != 0)
                    _quadDominantOddTotalReasons[entry.Key] = GetOddTotalReason(entry.Key, freeFaceLoopEdgeIds,
                                                                                pinnedEdgeIds,
                                                                                finalStructuredFaceIds);
            }
            //
            if (mirrorRows != null) _mirrorPieceCounts = new Dictionary<int, int>(mirrorRows.PieceCounts);
            _submapFaces.AddRange(submapped);
            _ringFaces.AddRange(rings);
            _tubeFaces.AddRange(tubes);
            foreach (var face in tubes)
                _tubeSeamNumOfElements[face.FaceId] = edgeIdCount[face.SeamEdgeId];
            _capFaces.AddRange(caps);
            foreach (var face in caps)
            {
                _capSeamNumOfElements[face.FaceId] = edgeIdCount[face.SeamEdgeId];
                _capNumOfElementsRound[face.FaceId] = face.HasRim ? face.RimEdgeIds.Sum(edgeId => edgeIdCount[edgeId]) :
                                                                    capNumOfElementsRound[face.FaceId];
            }
            _lensFaces.AddRange(lenses);
            _patchFaces.AddRange(patchFaces);
            foreach (var face in transitionStripFaces) face.IsLaidAsStrip = true;
            _patchFaces.AddRange(transitionStripFaces);
            Gmsh.Model.Mesh.Clear();
            RestoreTrialEdges(trialEdgeIds);
            HashSet<int> structuredEdgeIds = new HashSet<int>(transfiniteEdgeIds);
            structuredEdgeIds.UnionWith(submapped.SelectMany(face => face.AllEdgeIds));
            structuredEdgeIds.UnionWith(rings.SelectMany(face => face.AllEdgeIds));
            structuredEdgeIds.UnionWith(tubes.SelectMany(face => face.AllEdgeIds));
            structuredEdgeIds.UnionWith(caps.SelectMany(face => face.AllEdgeIds));
            structuredEdgeIds.UnionWith(lenses.SelectMany(face => face.AllEdgeIds));
            structuredEdgeIds.UnionWith(_patchFaces.SelectMany(face => face.LoopEdgeIds.SelectMany(ids => ids)));
            foreach (var entry in edgeIdCount)
            {
                if (IsPatchVariable(entry.Key)) continue;
                if (!structuredEdgeIds.Contains(entry.Key) &&
                    (pinnedEdgeIds.Contains(entry.Key) || entry.Value == freeCounts[entry.Key])) continue;
                Gmsh.Model.Mesh.SetTransfiniteCurve(entry.Key, entry.Value + 1);
            }
            foreach (var entry in internalEdgeCounts)
            {
                int count;
                if (!edgeIdCount.TryGetValue(entry.Key, out count)) count = entry.Value;
                Gmsh.Model.Mesh.SetTransfiniteCurve(entry.Key, count + 1);
            }
            foreach (var face in faces)
            {
                if (IsPolar(face))
                    Gmsh.Model.Mesh.SetTransfiniteSurface(face.FaceId, "AlternateLeft",
                                                          face.GetPolarCornerNodeIds(GetPolarCornerIndex(face)));
                else if (face.NumberOfSides != 4 || surfaceIdsWithInternalCurves.Contains(face.FaceId))
                {
                    _threeBlockFaces.Add(face);
                    if (face.NumberOfSides == 4 && _shellSpacingFaces == null) _shellSpacingFaces = faces;
                    continue;
                }
                else if (layPoleCornerFaces && GmshLensMesher.HasPoleCorner(face))
                {
                    _poleFourSidedFaces.Add(face);
                    continue;
                }
                else
                {
                    Gmsh.Model.Mesh.SetTransfiniteSurface(face.FaceId, "AlternateLeft", face.CornerNodeIds);
                    if (_shellSpacingFaces == null &&
                        (face.SideEdgeIds.Any(side => side.Length > 1) || _submapFaces.Count > 0))
                        _shellSpacingFaces = faces;
                }
                _transfiniteSurfaceIds.Add(face.FaceId);
            }
        }
        /// <summary>
        /// Asks the sides of the faces of five sides or more, laid as that many blocks of quads around one inner
        /// node, for the numbers of elements that make the blocks even. The numbers the element size asks of the
        /// sides follow their lengths, and the inner lines then carry what the sides leave them, one element on one
        /// and many on the next where the sides differ. Here every inner line, from the point that splits its side
        /// to the middle of the corners, is asked for the elements that the mean of its own length and of the two
        /// parts of the sides beside it, which carry the same number, holds at the mean element length of the
        /// boundary, and every side for the two lines beside it, spread over its edges by their lengths. An edge
        /// whose number the user set keeps it.
        /// </summary>
        private void SetFanTargetCounts(IEnumerable<TransfiniteFace> faces, Dictionary<int, int> naturalCounts)
        {
            foreach (var face in faces)
            {
                int n = face.NumberOfSides;
                if (n < 5) continue;
                double[][] sideEdgeLengths = face.SideEdgeIds.Select(side => SweepWallTopology.GetEdgeLengths(side))
                                                             .ToArray();
                double[] sideLengths = sideEdgeLengths.Select(lengths => lengths.Sum()).ToArray();
                double[] shares = TransfiniteSideTriple.GetInnerLineShares(sideLengths);
                if (shares == null || shares.Any(share => !(share > 0))) continue;
                double[][] corners = new double[n][];
                double[] middle = new double[3];
                for (int k = 0; k < n; k++)
                {
                    Gmsh.Model.GetValue(0, face.CornerNodeIds[k], new double[0], out corners[k]);
                    for (int d = 0; d < 3; d++) middle[d] += corners[k][d] / n;
                }
                double elementLength = sideLengths.Sum() /
                                       face.SideEdgeIds.Sum(side => side.Sum(edgeId => naturalCounts[edgeId]));
                int[] lineCounts = new int[n];
                for (int k = 0; k < n; k++)
                {
                    double fraction = shares[(k + n - 1) % n] / sideLengths[k];
                    double[] next = corners[(k + 1) % n];
                    double length = 0;
                    for (int d = 0; d < 3; d++)
                    {
                        double split = corners[k][d] + fraction * (next[d] - corners[k][d]);
                        length += (split - middle[d]) * (split - middle[d]);
                    }
                    // The line and the two parts of the sides that run beside it carry the same number
                    lineCounts[k] = Math.Max(1, (int)Math.Round((Math.Sqrt(length) + 2 * shares[k]) / 3 /
                                                                elementLength));
                }
                for (int k = 0; k < n; k++)
                {
                    int[] side = face.SideEdgeIds[k];
                    if (side.Any(edgeId => IsFixedEdgeCount(edgeId))) continue;
                    int[] counts = RingFaceDetector.GetProportionalCounts(sideEdgeLengths[k],
                        Math.Max(side.Length, lineCounts[(k + n - 1) % n] + lineCounts[(k + 1) % n]));
                    for (int i = 0; i < side.Length; i++) naturalCounts[side[i]] = counts[i];
                }
            }
        }
        /// <summary>
        /// Why the grid of a face whose turns were found by search is not kept, null when it is: its worst corner, the
        /// mean of its corners and the sizes of its elements, judged as the search judges its trial grids
        /// (SubmapFaceDetector.DetectByTurnSearch), now on the numbers of elements the edges carry.
        /// </summary>
        private static string GetSearchedGridReason(SubmapFace face, bool keepOrthogonal)
        {
            double minScaledJacobian;
            double meanCornerSine;
            double areaRatio;
            string reason;
            string prefix = "its grid, with the turns found for it, ";
            if (!GmshSubmapMesher.Evaluate(face, out minScaledJacobian, out reason, keepOrthogonal, out _,
                                           out meanCornerSine, out areaRatio))
                return prefix + "can not be laid: " + (reason ?? "it does not map onto the face");
            if (minScaledJacobian < SubmapFaceDetector.MinSearchedGridQuality)
                return prefix + "has a quad corner of the scaled Jacobian " + Math.Round(minScaledJacobian, 3) +
                       ", below " + SubmapFaceDetector.MinSearchedGridQuality;
            if (meanCornerSine < SubmapFaceDetector.MinSearchedMeanQuality)
                return prefix + "is sheared: the mean sine of its quad corners is " + Math.Round(meanCornerSine, 3) +
                       ", below " + SubmapFaceDetector.MinSearchedMeanQuality;
            double sizeRatio = Math.Sqrt(areaRatio);
            if (sizeRatio > SubmapFaceDetector.MaxSearchedSizeRatio)
                return prefix + "has elements " + Math.Round(sizeRatio, 2) + " times as long as others, more than " +
                       SubmapFaceDetector.MaxSearchedSizeRatio;
            return null;
        }
        /// <summary>
        /// Whether the edges are those gmsh has round the surface, a pole, which has no length, left out.
        /// </summary>
        private static bool IsBoundaryOfSurface(int surfaceId, IEnumerable<int> edgeIds)
        {
            Tuple<int, int>[] boundaryDimTags;
            Gmsh.Model.GetBoundary(new Tuple<int, int>[] { new Tuple<int, int>(2, surfaceId) }, out boundaryDimTags, false,
                                   false, false);
            double tolerance = 1E-6 * GetModelDiagonal();
            HashSet<int> boundaryIds = new HashSet<int>(boundaryDimTags.Select(dimTag => Math.Abs(dimTag.Item2))
                .Where(curveId => !IsPointBox(GetBoundingBox(1, curveId), tolerance)));
            return boundaryIds.SetEquals(edgeIds.Where(curveId => !IsPointBox(GetBoundingBox(1, curveId), tolerance)));
        }
        /// <summary>
        /// The numbers of elements of the edges that lie inside the faces laid as grids: an edge inside takes elements
        /// as long as those on the boundary of its face are in the mean, by the numbers the mesh size asks of them,
        /// and one at least, so that the line of the grid it follows carries as many. An edge whose number the user
        /// set keeps it.
        /// </summary>
        private Dictionary<int, int> GetInternalEdgeCounts(Dictionary<int, int[]> faceIdBoundaryEdgeIds,
                                                           Dictionary<int, int[]> surfaceIdInternalCurveIds,
                                                           Dictionary<int, int> naturalCounts)
        {
            int[] curveIds;
            double length;
            Dictionary<int, int> internalEdgeCounts = new Dictionary<int, int>();
            foreach (var entry in faceIdBoundaryEdgeIds)
            {
                if (!surfaceIdInternalCurveIds.TryGetValue(entry.Key, out curveIds)) continue;
                //
                double boundaryLength = SweepWallTopology.GetEdgeLengths(entry.Value).Sum();
                int numOfElements = entry.Value.Sum(edgeId => naturalCounts[edgeId]);
                foreach (var curveId in curveIds)
                {
                    if (IsFixedEdgeCount(curveId) || internalEdgeCounts.ContainsKey(curveId)) continue;
                    Gmsh.Model.OCC.GetMass(1, curveId, out length);
                    internalEdgeCounts.Add(curveId, Math.Max(1, (int)Math.Round(length * numOfElements / boundaryLength)));
                }
            }
            return internalEdgeCounts;
        }
        /// <summary>
        /// The mirror planes of the part across which what the user set is mirrored too (IsSetupMirrored), with the
        /// edges split for these planes alone. A local mesh size on one side of a plane is thus kept, and the mesh is
        /// not mirrored across that plane.
        /// </summary>
        private List<GmshMirrorPlane> GetMirrorPlanes(Dictionary<int, int> naturalCounts,
                                                      Dictionary<int, int> freeCounts, HashSet<int> pinnedEdgeIds)
        {
            GmshMirrorDetector detector = new GmshMirrorDetector();
            List<GmshMirrorPlane> found = detector.FindPlanes();
            List<GmshMirrorPlane> planes = found.Where(plane => IsSetupMirrored(plane, naturalCounts, freeCounts,
                                                                                pinnedEdgeIds)).ToList();
            if (planes.Count == found.Count) return planes;
            int numOfUnused = found.Count - planes.Count;
            _writeOutput?.Invoke("Mirror: the element sizes and numbers set on the part are not mirrored across " +
                                 numOfUnused + " of its mirror plane/s, so its mesh is not mirrored across " +
                                 (numOfUnused == 1 ? "it." : "them."));
            return detector.SetPieces(planes);
        }
        /// <summary>
        /// Whether what the user set on the edges is mirrored across the plane: an edge and its image carry the same
        /// number of elements set on them, or none - a number set on an edge that is split unlike its image is not
        /// mirrored -, the mesh size asks a piece of an edge and its image for the same number of elements, and the
        /// edges that are not split are meshed with nodes at mirrored places (GmshMirrorNodes.AreEdgeNodesMirrored),
        /// as they are meshed when this is asked. The numbers of a piece and its image are the same when they differ
        /// by no more than one and a half elements or by no more than a quarter: gmsh meshes two edges that are mirror
        /// images with numbers an eighth apart where they end at the pole of a sphere, and a short edge with more
        /// elements than the piece of a long one that is its image, while a mesh size set on one side of the plane
        /// only makes them differ by its ratio.
        /// </summary>
        private bool IsSetupMirrored(GmshMirrorPlane plane, Dictionary<int, int> naturalCounts,
                                     Dictionary<int, int> freeCounts, HashSet<int> pinnedEdgeIds)
        {
            GmshMirrorSplits splits = plane.Splits;
            int imageId;
            int imageCount;
            int sizedCount;
            int imageSizedCount;
            foreach (var entry in naturalCounts)
            {
                bool pinned = pinnedEdgeIds.Contains(entry.Key);
                bool sized = _sizedEdgeIdNumElements.TryGetValue(entry.Key, out sizedCount);
                foreach (var pieceId in splits.GetPieceIds(entry.Key))
                {
                    if (!plane.PieceIdImageId.TryGetValue(pieceId, out imageId) || imageId == pieceId) continue;
                    int imageEdgeId = splits.GetEdgeId(imageId);
                    if (!naturalCounts.TryGetValue(imageEdgeId, out imageCount)) continue;
                    bool whole = pieceId > 0 && imageId > 0;
                    if (pinned != pinnedEdgeIds.Contains(imageEdgeId) ||
                        sized != _sizedEdgeIdNumElements.TryGetValue(imageEdgeId, out imageSizedCount) ||
                        ((pinned || sized) && !whole) ||
                        (pinned &&
                         _gmshData.EdgeIdNumElements[entry.Key] != _gmshData.EdgeIdNumElements[imageEdgeId]) ||
                        (sized && Math.Abs(sizedCount - imageSizedCount) > 1)) return false;
                    double share = splits.GetLengthShare(pieceId);
                    double imageShare = splits.GetLengthShare(imageId);
                    if (!AreMirroredCounts(share * entry.Value, imageShare * imageCount) ||
                        !AreMirroredCounts(share * freeCounts[entry.Key], imageShare * freeCounts[imageEdgeId]))
                        return false;
                }
            }
            return GmshMirrorNodes.AreEdgeNodesMirrored(plane, naturalCounts.Keys);
        }
        private static bool AreMirroredCounts(double count, double imageCount)
        {
            double difference = Math.Abs(count - imageCount);
            return difference <= 1.5 || difference <= 0.25 * Math.Max(count, imageCount);
        }
        /// <summary>
        /// What the mirror planes ask of the balance of the counts of the given edges: the pieces of the split edges
        /// with the numbers they aim at, the same count on a piece and on its image, the sums a mirrored grid needs on
        /// the structured faces and the lens faces a plane cuts, and those of the round holes of the submapped faces.
        /// Null without a plane.
        /// </summary>
        private MirrorCountRows GetMirrorCountRows(ICollection<int> edgeIds, Func<int, int> getTarget,
                                                   IEnumerable<int> structuredFaceIds, IEnumerable<int> lensFaceIds,
                                                   IEnumerable<SubmapFace> submapFaces)
        {
            if (_mirrorPlanes.Count == 0) return null;
            // Only a cut ending on a 4k+2 hole can need incompatible parity. Keep all other mirror cuts on the face.
            Dictionary<int, HashSet<int>> rectangularEdges = new Dictionary<int, HashSet<int>>();
            foreach (var face in submapFaces)
            {
                if (!face.HasHoles) continue;
                foreach (var hole in face.Holes)
                {
                    if (!hole.IsRound || !HasPinnedRectangularHole(hole.EdgeIds)) continue;
                    if (!rectangularEdges.TryGetValue(face.FaceId, out var ids))
                        rectangularEdges.Add(face.FaceId, ids = new HashSet<int>());
                    ids.Add(hole.EdgeIds[0]);
                }
            }
            MirrorCountRows rows = new MirrorCountRows();
            _mirrorPlanes[0].Splits.AddPieceRows(edgeIds, getTarget, rows);
            foreach (var plane in _mirrorPlanes)
            {
                plane.AddEqualCounts(edgeIds, rows);
                foreach (var faceId in structuredFaceIds)
                {
                    rectangularEdges.TryGetValue(faceId, out var skipped);
                    plane.AddCrossingCounts(faceId, false, edgeIds, rows, skipped);
                }
                foreach (var faceId in lensFaceIds) plane.AddCrossingCounts(faceId, true, edgeIds, rows);
                foreach (var face in submapFaces) plane.AddRoundHoleCounts(face, edgeIds, rows, HasPinnedRectangularHole);
            }
            List<Tuple<int[], int>> sides = rows.MultipleSides.GroupBy(side => side.Item2 + ":" +
                                                                               string.Join(",", side.Item1))
                                                .Select(group => group.First()).ToList();
            rows.MultipleSides.Clear();
            rows.MultipleSides.AddRange(sides);
            return rows;
        }
        /// <summary>
        /// Places the nodes of the meshed surfaces as mirror images across the mirror planes of the part, on the
        /// surfaces whose elements are mirror images (GmshMirrorNodes), and says on how many of the given surfaces, all
        /// of the model when none are given: a sweep names its sources and walls, since it builds its targets itself.
        /// </summary>
        private void MirrorSurfaceNodes(IEnumerable<int> surfaceIds)
        {
            if (_mirrorPlanes.Count == 0) return;
            HashSet<int> countedSurfaceIds;
            if (surfaceIds != null) countedSurfaceIds = new HashSet<int>(surfaceIds);
            else
            {
                Tuple<int, int>[] surfaceDimTags;
                Gmsh.Model.GetEntities(out surfaceDimTags, 2);
                countedSurfaceIds = new HashSet<int>(surfaceDimTags.Select(dimTag => dimTag.Item2));
            }
            // A surface whose image across a plane is not among the given ones - a source whose image is a target,
            // which the sweep builds - counts as mirrored across that plane
            HashSet<int> mirroredSurfaceIds = new HashSet<int>(countedSurfaceIds);
            int imageId;
            foreach (var plane in _mirrorPlanes)
            {
                HashSet<int> planeSurfaceIds = new HashSet<int>(GmshMirrorNodes.Place(plane));
                planeSurfaceIds.UnionWith(countedSurfaceIds.Where(
                    surfaceId => plane.SurfaceIdImageId.TryGetValue(surfaceId, out imageId) &&
                                 !countedSurfaceIds.Contains(imageId)));
                mirroredSurfaceIds.IntersectWith(planeSurfaceIds);
            }
            _writeOutput?.Invoke("Mirror: the part is symmetric across " + _mirrorPlanes.Count + " plane/s - the " +
                                 "mesh of " + mirroredSurfaceIds.Count + " of its " + countedSurfaceIds.Count +
                                 (surfaceIds == null ? " surfaces" : " source and side surfaces") + " is mirrored.");
        }
        /// <summary>
        /// Whether a face both submapped and a lens face is meshed as a lens face, by a trial on the face alone: its
        /// submapped grid is laid on the counts the submapping asks for the face balanced alone, and when these cannot
        /// be balanced or the grid is refused it is a lens face; when the worst corner of the grid in space is
        /// _minKeptSubmapLensScaledJacobian at least, and no corner of it on a fine convex arc had to be meshed again,
        /// it stays submapped; otherwise it is a lens face when its lens grid is kept (IsLensGridKept) with a better
        /// worst corner and no element edge longer than _maxChosenLensEdgeSizeFactor times the maximum element size.
        /// The edges are meshed again for each trial, and gathered in trialEdgeIds.
        /// </summary>
        private bool IsBetterAsLensFace(SubmapFace submapFace, LensFace lensFace, bool thin,
                                        Dictionary<int, int> naturalCounts, HashSet<int> pinnedEdgeIds,
                                        Dictionary<int, int> maxSizeCounts, bool fullQuad,
                                        Func<int, double> getEdgeLength, HashSet<int> trialEdgeIds)
        {
            Dictionary<int, int> submapCounts = GetSubmapTrialCounts(submapFace, naturalCounts, pinnedEdgeIds,
                                                                     maxSizeCounts, fullQuad, getEdgeLength);
            if (submapCounts == null) return true;
            MeshTrialEdges(submapCounts, trialEdgeIds);
            double submapMinScaledJacobian;
            string reason;
            bool refinedCorners;
            if (!GmshSubmapMesher.Evaluate(submapFace, out submapMinScaledJacobian, out reason, out refinedCorners))
                return true;
            if (submapMinScaledJacobian >= _minKeptSubmapLensScaledJacobian && !refinedCorners) return false;
            double lensMinScaledJacobian;
            double lensLongestEdgeLength;
            if (!IsLensGridKept(lensFace, thin, naturalCounts, pinnedEdgeIds, maxSizeCounts, fullQuad, trialEdgeIds,
                                out lensMinScaledJacobian, out lensLongestEdgeLength, out reason)) return false;
            double maxSize = GetMaxElementSize();
            if (maxSize > 0 && lensLongestEdgeLength > _maxChosenLensEdgeSizeFactor * maxSize) return false;
            return lensMinScaledJacobian > submapMinScaledJacobian;
        }
        /// <summary>
        /// Whether the lens face is laid as one, by a trial on the face alone before its counts are balanced with the
        /// faces beside it: a thin two-sided face whose sides are too unequal for its grid
        /// (GmshLensMesher.GetUnequalSidesReason) is none, and the grid of another, laid on the counts a lens face asks
        /// for alone, must be kept (GmshLensMesher.Evaluate). Also the worst scaled Jacobian of a quad corner of the grid
        /// and the length of its longest element edge, or the reason it is none. The edges are meshed again for the
        /// trial, and gathered in trialEdgeIds.
        /// </summary>
        private bool IsLensGridKept(LensFace face, bool thin, Dictionary<int, int> naturalCounts,
                                    HashSet<int> pinnedEdgeIds, Dictionary<int, int> maxSizeCounts, bool fullQuad,
                                    HashSet<int> trialEdgeIds, out double minScaledJacobian,
                                    out double longestEdgeLength, out string reason)
        {
            minScaledJacobian = double.NaN;
            longestEdgeLength = double.NaN;
            Dictionary<int, int> lensCounts = GetLensTrialCounts(face, thin, naturalCounts, pinnedEdgeIds, maxSizeCounts,
                                                                 fullQuad, out reason);
            if (lensCounts == null) return false;
            reason = thin ? GmshLensMesher.GetUnequalSidesReason(face, naturalCounts) : null;
            if (reason != null) return false;
            MeshTrialEdges(lensCounts, trialEdgeIds);
            return GmshLensMesher.Evaluate(face, out minScaledJacobian, out longestEdgeLength, out reason);
        }
        /// <summary>
        /// Whether the submapped grid of the face is kept on the given counts of its edges, which are meshed again with
        /// them and gathered in trialEdgeIds.
        /// </summary>
        private bool IsSubmapGridKept(SubmapFace face, Dictionary<int, int> edgeIdCount, HashSet<int> trialEdgeIds)
        {
            MeshTrialEdges(face.AllEdgeIds.Distinct().ToDictionary(edgeId => edgeId, edgeId => edgeIdCount[edgeId]),
                           trialEdgeIds);
            double minScaledJacobian;
            string reason;
            return GmshSubmapMesher.Evaluate(face, out minScaledJacobian, out reason);
        }
        /// <summary>
        /// The counts the edges of the submapped face are balanced to alone, or null when its rows cannot be kept. A face
        /// with holes is balanced only with withHoles, its holes keeping their room and its round holes a multiple of
        /// four around them, and with raiseRoundHoles SubmapFace.MinNumberOfElementsRound at least; a round hole
        /// with a ring around it aims at the count of the ring (GetRingedHoleTargetCounts).
        /// </summary>
        private Dictionary<int, int> GetSubmapTrialCounts(SubmapFace face, Dictionary<int, int> naturalCounts,
                                                          HashSet<int> pinnedEdgeIds,
                                                          Dictionary<int, int> maxSizeCounts, bool fullQuad,
                                                          Func<int, double> getEdgeLength, bool withHoles = false,
                                                          bool raiseRoundHoles = false)
        {
            if (face.HasHoles && !withHoles) return null;
            Dictionary<int, int> ringedHoleTargetCounts =
                GetRingedHoleTargetCounts(new SubmapFace[] { face }, edgeId => naturalCounts[edgeId]);
            if (ringedHoleTargetCounts.Count > 0)
            {
                naturalCounts = new Dictionary<int, int>(naturalCounts);
                foreach (var entry in ringedHoleTargetCounts) naturalCounts[entry.Key] = entry.Value;
            }
            Dictionary<int, int> edgeIdCount = GetTrialStartCounts(face.AllEdgeIds, naturalCounts, pinnedEdgeIds);
            Dictionary<int, int> edgeIdMultiples = new Dictionary<int, int>();
            if (fullQuad)
            {
                foreach (var edgeId in face.AllEdgeIds) edgeIdMultiples[edgeId] = 2;
            }
            foreach (var entry in face.GetAllEdgeMultiples(HasPinnedRectangularHole))
            {
                int multiple;
                if (!edgeIdMultiples.TryGetValue(entry.Key, out multiple) || multiple < entry.Value)
                    edgeIdMultiples[entry.Key] = entry.Value;
            }
            List<SubmapSeparation> separations = face.GetSeparations(face.EdgeIds.Select(getEdgeLength).ToArray(),
                                                                     fullQuad ? 2 : 1);
            double[][][] loopVertexPoints = face.HasHoles ? GetLoopVertexPoints(face) : null;
            if (face.HasHoles)
                separations.AddRange(face.GetRoomRows(loopVertexPoints, 1, GetMaxElementSize(), HasPinnedRectangularHole));
            List<int[]> roundHoles = face.HasHoles ? face.Holes.Where(hole => hole.IsRound)
                                                               .Select(hole => hole.EdgeIds).ToList() : null;
            List<TransfiniteSidePair> unbalanced;
            List<TransfiniteSideTriple> unbalancedTriples;
            List<SubmapSeparation> unbalancedSeparations;
            try
            {
                unbalanced = TransfiniteEdgeCountBalancer.Balance(edgeIdCount, naturalCounts, pinnedEdgeIds,
                                                                  face.GetAllSidePairs(),
                                                                  new List<TransfiniteSideTriple>(), separations,
                                                                  out unbalancedTriples, out unbalancedSeparations,
                                                                  null, GetSizedTrialCounts(edgeIdCount), maxSizeCounts,
                                                                  edgeIdMultiples, roundHoles: roundHoles,
                                                                  raisedRoundHoles: raiseRoundHoles ? roundHoles : null);
            }
            catch (CaeException)
            {
                return null;
            }
            string reason;
            if (unbalanced.Count > 0 || unbalancedSeparations.Count > 0 ||
                face.GetIndivisibleCountReason(edgeIdCount) != null || !face.AreCountsValid(edgeIdCount, out reason) ||
                (fullQuad && edgeIdCount.Values.Any(count => count % 2 != 0)) ||
                (face.HasHoles && !SubmapHolePlacement.TryPlace(face, edgeIdCount, loopVertexPoints, 1, out reason)))
                return null;
            return edgeIdCount;
        }
        /// <summary>
        /// The counts the edges of the round holes of the submapped faces aim at where a ring of quads is laid around
        /// the hole (GmshSubmapMesher.GetRingedNumberOfElements): the count each edge is meshed with, raised so that
        /// the elements of the circle around the ring are of the maximum element size. Ring construction and sizing
        /// use the same clearance between the boundary curves. A hole of arcs of unequal length aims at that count, or
        /// the one it has, made a multiple of four and shared over its arcs by their lengths. A hole with a number of
        /// elements or an element size set on one of its edges keeps its counts.
        /// </summary>
        private Dictionary<int, int> GetRingedHoleTargetCounts(IEnumerable<SubmapFace> faces, Func<int, int> getCount)
        {
            Dictionary<int, int> targetCounts = new Dictionary<int, int>();
            foreach (var face in faces)
            {
                if (!face.HasHoles) continue;
                SubmapFace[] loops = face.Loops;
                for (int l = 1; l < loops.Length; l++)
                {
                    int[] edgeIds = loops[l].EdgeIds.Distinct().ToArray();
                    if (!loops[l].IsRound || edgeIds.Any(edgeId => _gmshData.EdgeIdNumElements.ContainsKey(edgeId)))
                        continue;
                    double total = 0;
                    foreach (var edgeId in edgeIds)
                    {
                        double length;
                        Gmsh.Model.OCC.GetMass(1, edgeId, out length);
                        total += length;
                    }
                    if (!(total > 0)) continue;
                    double radius = total / (2 * Math.PI);
                    double room = GmshSubmapMesher.GetRingRoom(loops, l);
                    int numOfElements = edgeIds.Sum(getCount);
                    double ringed = GmshSubmapMesher.GetRingedNumberOfElements(numOfElements, radius, room,
                                                                               GetMaxElementSize());
                    // The arcs of a circle of unequal arcs share its elements by their lengths, so that its nodes lie
                    // evenly around it whatever number each arc was meshed with
                    if (loops[l].HasUnequalRoundEdges)
                    {
                        int[] counts = GetProportionalRoundCounts(edgeIds, Math.Max(ringed, numOfElements));
                        for (int k = 0; k < edgeIds.Length; k++) targetCounts[edgeIds[k]] = counts[k];
                        continue;
                    }
                    if (!(ringed > numOfElements)) continue;
                    foreach (var edgeId in edgeIds)
                        targetCounts[edgeId] = (int)Math.Round(getCount(edgeId) * ringed / numOfElements);
                }
            }
            return targetCounts;
        }
        /// <summary>
        /// The number of elements around a round hole, made the nearest multiple of four, at least four, shared over
        /// its edges in proportion to their lengths.
        /// </summary>
        private static int[] GetProportionalRoundCounts(int[] edgeIds, double numOfElements)
        {
            double[] lengths = new double[edgeIds.Length];
            for (int k = 0; k < edgeIds.Length; k++) Gmsh.Model.OCC.GetMass(1, edgeIds[k], out lengths[k]);
            int total = Math.Max(4, 4 * (int)Math.Round(numOfElements / 4, MidpointRounding.AwayFromZero));
            return RingFaceDetector.GetProportionalCounts(lengths, total);
        }
        /// <summary>
        /// The counts the edges of the round holes of the submapped faces are expected to end with, as near as can be
        /// told before the balance: what they aim at (GetRingedHoleTargetCounts), or are meshed with, made up to a
        /// multiple of four around the hole and shared over its edges by their lengths. A ring face inside such a hole
        /// aims the edges of its other loop at these (GetRingTargetCounts), so that the nodes of its two loops face
        /// each other all round. A hole with a number of elements or an element size set on one of its edges is left
        /// out.
        /// </summary>
        private Dictionary<int, int> GetExpectedRoundHoleCounts(IEnumerable<SubmapFace> faces,
                                                                Dictionary<int, int> ringedHoleTargetCounts,
                                                                Func<int, int> getCount)
        {
            int target;
            Dictionary<int, int> expectedCounts = new Dictionary<int, int>();
            foreach (var face in faces)
            {
                if (!face.HasHoles) continue;
                foreach (var hole in face.Holes)
                {
                    int[] edgeIds = hole.EdgeIds.Distinct().ToArray();
                    if (!hole.IsRound || edgeIds.Any(edgeId => _gmshData.EdgeIdNumElements.ContainsKey(edgeId)))
                        continue;
                    int numOfElements = 0;
                    foreach (var edgeId in edgeIds)
                        numOfElements += ringedHoleTargetCounts.TryGetValue(edgeId, out target) ? target : getCount(edgeId);
                    int[] counts = GetProportionalRoundCounts(edgeIds, numOfElements);
                    for (int k = 0; k < edgeIds.Length; k++) expectedCounts[edgeIds[k]] = counts[k];
                }
            }
            return expectedCounts;
        }
        /// <summary>
        /// The straight edges of the holes of the submapped faces, each with the straight edge of the outer loop of its
        /// face that faces it: parallel to it, as long, and across from it along the normal of the two, as the side of a
        /// slot faces the side of the plate beside it. The rows of the lattice between two such edges run straight when
        /// the two carry as many elements, which the balance asks for at the preferred tier; with fewer on the outer edge
        /// the rows the hole has more of end on the edges beside it and lean towards them.
        /// </summary>
        private static List<int[][]> GetFacingHoleEdgeIds(IEnumerable<SubmapFace> faces)
        {
            List<int[][]> facingEdgeIds = new List<int[][]>();
            foreach (var face in faces)
            {
                if (!face.HasHoles) continue;
                List<Tuple<int, double[], double[]>> outerEdges = face.EdgeIds.Distinct().Select(GetStraightEdgeEnds)
                                                                      .Where(edge => edge != null).ToList();
                foreach (var hole in face.Holes)
                {
                    foreach (var holeEdge in hole.EdgeIds.Distinct().Select(GetStraightEdgeEnds).Where(edge => edge != null))
                    {
                        foreach (var outerEdge in outerEdges)
                        {
                            if (AreFacingEdges(holeEdge.Item2, holeEdge.Item3, outerEdge.Item2, outerEdge.Item3))
                                facingEdgeIds.Add(new int[][] { new int[] { holeEdge.Item1 }, new int[] { outerEdge.Item1 } });
                        }
                    }
                }
            }
            return facingEdgeIds;
        }
        /// <summary>
        /// The edge with its two end points, or null for an edge that is not straight.
        /// </summary>
        private static Tuple<int, double[], double[]> GetStraightEdgeEnds(int edgeId)
        {
            int[] vertexIds;
            Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
            if (vertexIds.Length != 2 || vertexIds[0] == vertexIds[1]) return null;
            double[] start = GetVertexCoor(vertexIds[0]);
            double[] end = GetVertexCoor(vertexIds[1]);
            Vec3D chord = new Vec3D(end) - new Vec3D(start);
            if (!(chord.Len > 0)) return null;
            if (Gmsh.Model.GetType(1, edgeId) != "Line" && !IsStraightEdge(edgeId, start, chord)) return null;
            return new Tuple<int, double[], double[]>(edgeId, start, end);
        }
        /// <summary>
        /// Whether two straight edges are parallel, as long, and across from each other: the ends of each project onto
        /// the line of the other at the ends of the other, within a thousandth of their length.
        /// </summary>
        private static bool AreFacingEdges(double[] start1, double[] end1, double[] start2, double[] end2)
        {
            Vec3D a = new Vec3D(end1) - new Vec3D(start1);
            Vec3D b = new Vec3D(end2) - new Vec3D(start2);
            double length = a.Len;
            double tolerance = 1E-3 * length;
            if (Math.Abs(b.Len - length) > tolerance) return false;
            Vec3D direction = a * (1 / length);
            double s = Vec3D.DotProduct(new Vec3D(start2) - new Vec3D(start1), direction);
            double e = Vec3D.DotProduct(new Vec3D(end2) - new Vec3D(start1), direction);
            if (Math.Abs(Math.Abs(e - s) - length) > tolerance) return false;
            if (Math.Abs(Math.Min(s, e)) > tolerance || Math.Abs(Math.Max(s, e) - length) > tolerance) return false;
            // Across from each other, not on one line
            Vec3D offset = new Vec3D(start2) - new Vec3D(start1);
            return (offset - direction * Vec3D.DotProduct(offset, direction)).Len > tolerance;
        }
        private static List<int[]> GetRoundHoleEdgeIds(IEnumerable<SubmapFace> faces)
        {
            return faces.Where(face => face.HasHoles).SelectMany(face => face.Holes).Where(hole => hole.IsRound)
                        .Select(hole => hole.EdgeIds).ToList();
        }
        /// <summary>
        /// Whether the round holes of the submapped face are raised to SubmapFace.MinNumberOfElementsRound elements at
        /// least: when the grid of the face alone is refused on the counts it asks for and kept on the raised ones. The
        /// edges are meshed again for each trial, and gathered in trialEdgeIds.
        /// </summary>
        private bool AreRoundHolesRaised(SubmapFace face, Dictionary<int, int> naturalCounts, HashSet<int> pinnedEdgeIds,
                                         Dictionary<int, int> maxSizeCounts, bool fullQuad,
                                         Func<int, double> getEdgeLength, HashSet<int> trialEdgeIds)
        {
            if (!face.HasHoles || !face.Holes.Any(hole => hole.IsRound)) return false;
            Dictionary<int, int> counts = GetSubmapTrialCounts(face, naturalCounts, pinnedEdgeIds, maxSizeCounts, fullQuad,
                                                               getEdgeLength, true);
            if (counts != null && IsSubmapGridKept(face, counts, trialEdgeIds)) return false;
            Dictionary<int, int> raisedCounts = GetSubmapTrialCounts(face, naturalCounts, pinnedEdgeIds, maxSizeCounts,
                                                                     fullQuad, getEdgeLength, true, true);
            if (raisedCounts == null || (counts != null && face.Holes.Where(hole => hole.IsRound)
                                                                     .All(hole => hole.EdgeIds.Sum(id => raisedCounts[id]) ==
                                                                                  hole.EdgeIds.Sum(id => counts[id]))))
                return false;
            return IsSubmapGridKept(face, raisedCounts, trialEdgeIds);
        }
        /// <summary>
        /// The counts the edges of the lens face are balanced to alone, or null, with the reason, when its rows cannot be
        /// kept.
        /// </summary>
        private Dictionary<int, int> GetLensTrialCounts(LensFace face, bool thin, Dictionary<int, int> naturalCounts,
                                                        HashSet<int> pinnedEdgeIds, Dictionary<int, int> maxSizeCounts,
                                                        bool fullQuad, out string reason)
        {
            Dictionary<int, int> edgeIdCount = GetTrialStartCounts(face.AllEdgeIds, naturalCounts, pinnedEdgeIds);
            Dictionary<int, int> edgeIdMultiples = new Dictionary<int, int>();
            if (fullQuad)
            {
                foreach (var edgeId in face.AllEdgeIds) edgeIdMultiples[edgeId] = 2;
            }
            List<int[]> loops = new List<int[]> { face.AllEdgeIds };
            List<TransfiniteSideTriple> unbalancedTriples;
            List<SubmapSeparation> unbalancedSeparations;
            try
            {
                TransfiniteEdgeCountBalancer.Balance(edgeIdCount, naturalCounts, pinnedEdgeIds,
                                                     new List<TransfiniteSidePair>(), new List<TransfiniteSideTriple>(),
                                                     null, out unbalancedTriples, out unbalancedSeparations, null,
                                                     GetSizedTrialCounts(edgeIdCount), maxSizeCounts, edgeIdMultiples,
                                                     null, null, 0, loops, face.SideEdgeIds.ToList(),
                                                     LensFace.MinNumberOfElementsPerSide,
                                                     thin ? new List<int[][]> { face.SideEdgeIds } : null,
                                                     face.NumberOfSides != 2 ? loops : null,
                                                     LensFace.MinNumberOfElementsInLoop);
            }
            catch (CaeException ex)
            {
                reason = GmshLensMesher.ToReason(ex.Message);
                return null;
            }
            reason = face.GetCountReason(edgeIdCount);
            if (reason == null && fullQuad && edgeIdCount.Values.Any(count => count % 2 != 0))
                reason = "the full-quad recombination halves an edge of an odd number of elements";
            return reason == null ? edgeIdCount : null;
        }
        private Dictionary<int, int> GetTrialStartCounts(int[] edgeIds, Dictionary<int, int> naturalCounts,
                                                         HashSet<int> pinnedEdgeIds)
        {
            Dictionary<int, int> edgeIdCount = new Dictionary<int, int>();
            foreach (var edgeId in edgeIds.Distinct())
            {
                if (pinnedEdgeIds.Contains(edgeId))
                    edgeIdCount[edgeId] = Math.Max(1, _gmshData.EdgeIdNumElements[edgeId]);
                else edgeIdCount[edgeId] = naturalCounts[edgeId];
            }
            return edgeIdCount;
        }
        private Dictionary<int, int> GetSizedTrialCounts(Dictionary<int, int> edgeIdCount)
        {
            return _sizedEdgeIdNumElements.Where(entry => edgeIdCount.ContainsKey(entry.Key))
                                          .ToDictionary(entry => entry.Key, entry => entry.Value);
        }
        /// <summary>
        /// Meshes the edges whose 1D mesh carries another count than the given one again with that count, gmsh leaving
        /// the other edges as they are, and gathers them in trialEdgeIds, whose constraints RestoreTrialEdges restores.
        /// </summary>
        private void MeshTrialEdges(Dictionary<int, int> edgeIdCount, HashSet<int> trialEdgeIds)
        {
            IntPtr[] nodeTags;
            List<int> changedEdgeIds = new List<int>();
            foreach (var entry in edgeIdCount.OrderBy(entry => entry.Key))
            {
                Gmsh.Model.Mesh.GetNodes(out nodeTags, out _, 1, entry.Key, true, false);
                if (nodeTags.Length - 1 != entry.Value) changedEdgeIds.Add(entry.Key);
            }
            if (changedEdgeIds.Count == 0) return;
            Gmsh.Model.Mesh.Clear(changedEdgeIds.Select(edgeId => new Tuple<int, int>(1, edgeId)).ToArray());
            foreach (var edgeId in changedEdgeIds)
            {
                Gmsh.Model.Mesh.SetTransfiniteCurve(edgeId, edgeIdCount[edgeId] + 1);
                trialEdgeIds.Add(edgeId);
            }
            Gmsh.Option.SetNumber("Mesh.MeshOnlyEmpty", 1);
            try
            {
                GenerateMesh(1);
            }
            finally
            {
                Gmsh.Option.SetNumber("Mesh.MeshOnlyEmpty", 0);
            }
        }
        /// <summary>
        /// Gives the edges meshed for the trials back the constraints they had: the count set on them, or none.
        /// </summary>
        private void RestoreTrialEdges(HashSet<int> trialEdgeIds)
        {
            int numOfElements;
            foreach (var edgeId in trialEdgeIds.OrderBy(edgeId => edgeId))
            {
                if (_gmshData.EdgeIdNumElements.TryGetValue(edgeId, out numOfElements))
                    Gmsh.Model.Mesh.SetTransfiniteCurve(edgeId, numOfElements + 1);
                else Gmsh.Model.Mesh.RemoveConstraints(new Tuple<int, int>[] { new Tuple<int, int>(1, edgeId) });
            }
        }
        /// <summary>
        /// The fewest elements that keep the elements of each edge within the maximum element size gmsh meshes with, and
        /// no more than the count its 1D mesh has, so that only a count the balance lowers is held up by it.
        /// </summary>
        private static Dictionary<int, int> GetMaxSizeCounts(Dictionary<int, int> edgeIdMeshCount)
        {
            double length;
            double maxSize = Gmsh.Option.GetNumber("Mesh.MeshSizeMax");
            Dictionary<int, int> maxSizeCounts = new Dictionary<int, int>();
            if (maxSize <= 0) return maxSizeCounts;
            foreach (var entry in edgeIdMeshCount)
            {
                Gmsh.Model.OCC.GetMass(1, entry.Key, out length);
                int count = Math.Min(entry.Value, (int)Math.Ceiling(length / maxSize - 1E-6));
                if (count > 1) maxSizeCounts[entry.Key] = count;
            }
            return maxSizeCounts;
        }
        /// <summary>
        /// The numbers of elements the balance aims at on the edges of the ring faces that are not paired: the loop with
        /// fewer elements than the other is given the total of the other, spread over its edges in proportion to their
        /// lengths, no edge below the count it has. The balance keeps only the two totals equal, and every way of making
        /// up the difference costs it the same, so without these it puts all of it on one edge.
        /// </summary>
        private static Dictionary<int, int> GetRingTargetCounts(IEnumerable<RingFace> ringFaces, Func<int, int> getCount)
        {
            return GetLoopTargetCounts(ringFaces.Where(face => !face.IsPaired)
                                                .Select(face => new int[][] { face.OuterEdgeIds, face.InnerEdgeIds }),
                                       getCount);
        }
        /// <summary>
        /// The numbers of elements the balance aims at on the edges of pairs of loops whose totals must be equal, as
        /// GetRingTargetCounts gives them: the loops of the ring faces and the rims of the tube faces that are not paired.
        /// </summary>
        private static Dictionary<int, int> GetLoopTargetCounts(IEnumerable<int[][]> loopPairs, Func<int, int> getCount)
        {
            Dictionary<int, int> targetCounts = new Dictionary<int, int>();
            foreach (var loops in loopPairs)
            {
                int outerTotal = loops[0].Sum(getCount);
                int innerTotal = loops[1].Sum(getCount);
                if (outerTotal == innerTotal) continue;
                int[] edgeIds = outerTotal < innerTotal ? loops[0] : loops[1];
                double[] lengths = new double[edgeIds.Length];
                for (int k = 0; k < edgeIds.Length; k++) Gmsh.Model.OCC.GetMass(1, edgeIds[k], out lengths[k]);
                int[] counts = RingFaceDetector.GetProportionalCounts(lengths, Math.Max(outerTotal, innerTotal));
                for (int k = 0; k < edgeIds.Length; k++)
                {
                    int target = Math.Max(getCount(edgeIds[k]), counts[k]);
                    int current;
                    if (!targetCounts.TryGetValue(edgeIds[k], out current) || current < target) targetCounts[edgeIds[k]] = target;
                }
            }
            return targetCounts;
        }
        /// <summary>
        /// What the counts leave out when a separation of a submapped face is not kept: the cell between the two sides
        /// it keeps apart, the room for the holes between them, or the elements of a corner row.
        /// </summary>
        private static string GetSeparationDescription(SubmapSeparation separation)
        {
            string sides = "between its sides along Edge " + separation.FirstSideEdgeId + " and Edge " +
                           separation.SecondSideEdgeId;
            if (separation.HoleEdgeIds == null) return "no cell " + sides;
            if (separation.IsCornerRow)
                return "too few elements on Edge " + separation.FirstSideEdgeId + " for the corner of the hole of Edge " +
                       separation.HoleEdgeIds[0] + " close to it";
            if (separation.IsThinWallRow)
                return "more than a cell in the thin walls beside the hole of Edge " + separation.HoleEdgeIds[0] + " " +
                       sides;
            return "no room for the hole" + (separation.HoleEdgeIds.Length > 1 ? "s" : "") + " of " +
                   string.Join(" and ", separation.HoleEdgeIds.Select(edgeId => "Edge " + edgeId)) +
                   " and a cell on each side " + sides;
        }
        /// <summary>
        /// The element size the mesh is made to, the maximum one, below which a wall between a hole and the outer loop
        /// of a submapped face is a single cell.
        /// </summary>
        private static double GetMaxElementSize()
        {
            return Gmsh.Option.GetNumber("Mesh.MeshSizeMax");
        }
        /// <summary>
        /// The 2D coordinates of the vertices of every loop of a submapped face, in the plane of the vertices of its outer
        /// loop by Newell's method, turned so that the outer loop runs counter-clockwise in it; of a round hole four
        /// points on its circle instead, as SubmapFace.GetLogicalLoopPoints takes them.
        /// </summary>
        private static double[][][] GetLoopVertexPoints(SubmapFace face)
        {
            SubmapFace[] loops = face.Loops;
            double[][][] loopCoors = new double[loops.Length][][];
            for (int l = 0; l < loops.Length; l++)
                loopCoors[l] = loops[l].VertexNodeIds.Select(vertexId => GetVertexCoor(vertexId)).ToArray();
            double[] normal = new double[3];
            double[] centre = new double[3];
            int n = loopCoors[0].Length;
            for (int i = 0; i < n; i++)
            {
                double[] a = loopCoors[0][i];
                double[] b = loopCoors[0][(i + 1) % n];
                normal[0] += (a[1] - b[1]) * (a[2] + b[2]);
                normal[1] += (a[2] - b[2]) * (a[0] + b[0]);
                normal[2] += (a[0] - b[0]) * (a[1] + b[1]);
                for (int d = 0; d < 3; d++) centre[d] += a[d] / n;
            }
            double normalLength = Math.Sqrt(normal[0] * normal[0] + normal[1] * normal[1] + normal[2] * normal[2]);
            if (normalLength > 0)
            {
                for (int d = 0; d < 3; d++) normal[d] /= normalLength;
            }
            else normal = new double[] { 0, 0, 1 };
            double[] axis1 = Math.Abs(normal[0]) < 0.9 ? new double[] { 1, 0, 0 } : new double[] { 0, 1, 0 };
            double along = axis1[0] * normal[0] + axis1[1] * normal[1] + axis1[2] * normal[2];
            for (int d = 0; d < 3; d++) axis1[d] -= along * normal[d];
            double axis1Length = Math.Sqrt(axis1[0] * axis1[0] + axis1[1] * axis1[1] + axis1[2] * axis1[2]);
            for (int d = 0; d < 3; d++) axis1[d] /= axis1Length;
            double[] axis2 = new double[] { normal[1] * axis1[2] - normal[2] * axis1[1],
                                            normal[2] * axis1[0] - normal[0] * axis1[2],
                                            normal[0] * axis1[1] - normal[1] * axis1[0] };
            // A round hole by four points on its circle: its centre is the centre of mass of its edges and its radius the
            // length around it over 2π
            for (int l = 1; l < loops.Length; l++)
            {
                if (!loops[l].IsRound) continue;
                double total = 0;
                double[] holeCentre = new double[3];
                foreach (var edgeId in loops[l].EdgeIds)
                {
                    double length;
                    double[] edgeCentre = new double[3];
                    Gmsh.Model.OCC.GetMass(1, edgeId, out length);
                    Gmsh.Model.OCC.GetCenterOfMass(1, edgeId, out edgeCentre[0], out edgeCentre[1], out edgeCentre[2]);
                    total += length;
                    for (int d = 0; d < 3; d++) holeCentre[d] += length * edgeCentre[d];
                }
                if (!(total > 0)) continue;
                double radius = total / (2 * Math.PI);
                loopCoors[l] = new double[4][];
                for (int i = 0; i < 4; i++)
                {
                    double[] axis = i % 2 == 0 ? axis1 : axis2;
                    double sign = i < 2 ? 1 : -1;
                    loopCoors[l][i] = new double[3];
                    for (int d = 0; d < 3; d++) loopCoors[l][i][d] = holeCentre[d] / total + sign * radius * axis[d];
                }
            }
            double[][][] loopPoints = new double[loops.Length][][];
            for (int l = 0; l < loops.Length; l++)
            {
                loopPoints[l] = new double[loopCoors[l].Length][];
                for (int i = 0; i < loopCoors[l].Length; i++)
                {
                    double[] r = new double[3];
                    for (int d = 0; d < 3; d++) r[d] = loopCoors[l][i][d] - centre[d];
                    loopPoints[l][i] = new double[] { r[0] * axis1[0] + r[1] * axis1[1] + r[2] * axis1[2],
                                                      r[0] * axis2[0] + r[1] * axis2[1] + r[2] * axis2[2] };
                }
            }
            return loopPoints;
        }
        /// <summary>
        /// Why the balance left an odd total around a face meshed free, as the end of the message that names the total:
        /// the numbers of elements set on its edges and the structured faces beside it hold every edge of it, or the
        /// faces meshed free beside it share all of its edges that could change, so that no count of those makes every
        /// one of them even, or else the lowest numbers of elements the element size allows on its edges.
        /// </summary>
        private static string GetOddTotalReason(int surfaceId, Dictionary<int, int[]> freeFaceLoopEdgeIds,
                                                HashSet<int> pinnedEdgeIds, HashSet<int> structuredFaceIds)
        {
            int[] loopEdgeIds = freeFaceLoopEdgeIds[surfaceId];
            Dictionary<int, List<int>> edgeSurfaceIds = new Dictionary<int, List<int>>();
            foreach (var edgeId in loopEdgeIds)
            {
                int[] faceIds;
                Gmsh.Model.GetAdjacencies(1, edgeId, out faceIds, out _);
                edgeSurfaceIds[edgeId] = faceIds.Where(id => id != surfaceId).Distinct().OrderBy(id => id).ToList();
            }
            List<int> structuredIds = loopEdgeIds.SelectMany(edgeId => edgeSurfaceIds[edgeId])
                                                 .Where(structuredFaceIds.Contains).Distinct().OrderBy(id => id)
                                                 .ToList();
            int[] freeEdgeIds = loopEdgeIds.Where(edgeId => !pinnedEdgeIds.Contains(edgeId) &&
                                                            !edgeSurfaceIds[edgeId].Any(structuredFaceIds.Contains))
                                           .ToArray();
            if (freeEdgeIds.Length == 0)
            {
                if (structuredIds.Count == 0) return "which the numbers of elements set on its edges fix";
                return "which " + (loopEdgeIds.Any(pinnedEdgeIds.Contains) ?
                                   "the numbers of elements set on its edges and " :
                                                                              "") +
                       "the structured faces beside it, " + JoinSurfaceNames(structuredIds) + ", fix";
            }
            List<int> freeIds = freeEdgeIds.SelectMany(edgeId => edgeSurfaceIds[edgeId]).Distinct().OrderBy(id => id)
                                           .ToList();
            if (freeEdgeIds.All(edgeId => edgeSurfaceIds[edgeId].Count > 0))
                return "which the even totals of the faces beside it, " + JoinSurfaceNames(freeIds) +
                       ", sharing every edge of it that could change, leave";
            return "which the balance keeps for the numbers of elements the element size asks for on its edges";
        }
        private static string JoinSurfaceNames(List<int> surfaceIds)
        {
            List<string> names = surfaceIds.Select(id => "Surface " + id).ToList();
            if (names.Count == 1) return names[0];
            return string.Join(", ", names.Take(names.Count - 1)) + " and " + names[names.Count - 1];
        }
        /// <summary>
        /// Turns the quads and triangles gmsh meshed free on each surface into quads only (GmshQuadMesher), and writes why
        /// a surface keeps triangles.
        /// </summary>
        private void MeshQuadDominantSurfaces(IEnumerable<int> surfaceIds,
                                              Dictionary<int, string> deferredMessages = null)
        {
            foreach (var surfaceId in surfaceIds)
            {
                int numOfTriangles;
                string reason;
                try
                {
                    GmshQuadMesher.Mesh(surfaceId, out numOfTriangles, out reason);
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    numOfTriangles = -1;
                    reason = ex.Message.Trim().TrimEnd('.');
                }
                if (numOfTriangles == 0 || reason == null) continue;
                string oddTotalReason;
                if (numOfTriangles == 1 && reason.StartsWith(GmshQuadMesher.OddTotalReason) &&
                    _quadDominantOddTotalReasons.TryGetValue(surfaceId, out oddTotalReason))
                    reason += ", " + oddTotalReason;
                string message = NameGmshEntities("Quad-dominant meshing: Surface " + surfaceId + " keeps " +
                                                  (numOfTriangles < 0 ? "its triangles" : numOfTriangles +
                                                   (numOfTriangles == 1 ? " triangle" : " triangles")) +
                                                  " - " + reason + ".");
                if (deferredMessages != null && deferredMessages.ContainsKey(surfaceId))
                    deferredMessages[surfaceId] = message;
                else _writeOutput?.Invoke(message);
            }
        }
        /// <summary>
        /// Whether a sweep source is meshed free by gmsh: not a wall or a target, not meshed by QuadWild and not structured
        /// by a transfinite grid, three blocks, a lattice, a ring or a lens grid.
        /// </summary>
        private bool IsFreeSource(int surfaceId, HashSet<int> wallSurfaceIds, HashSet<int> targetSurfaceIds)
        {
            return !wallSurfaceIds.Contains(surfaceId) && !targetSurfaceIds.Contains(surfaceId) &&
                   !_quadWildSourceIds.Contains(surfaceId) && !_transfiniteSurfaceIds.Contains(surfaceId) &&
                   !_sources.Contains(surfaceId) && !_patchSources.ContainsKey(surfaceId);
        }
        private void WriteSubmapFreeMessage(int surfaceId, string reason)
        {
            _writeOutput?.Invoke(NameGmshEntities("Submapping: Surface " + surfaceId + " is meshed free - " + reason + "."));
        }
        private void WriteRingFreeMessage(int surfaceId, string reason)
        {
            _writeOutput?.Invoke(NameGmshEntities("Ring mapping: Surface " + surfaceId + " is meshed free - " + reason + "."));
        }
        private static string GetSideNumberWord(int numOfSides)
        {
            return numOfSides == 3 ? "three" : numOfSides.ToString();
        }
        /// <summary>
        /// Whether a mirror plane of the part maps every edge of the face split along its own mirror line onto the
        /// image the face names for it, each edge one piece.
        /// </summary>
        private bool IsPatchFaceMirrored(PatchFace face)
        {
            if (face.EdgeImages == null) return false;
            int[] edgeIds = face.LoopEdgeIds.SelectMany(ids => ids).ToArray();
            int imageId;
            foreach (var plane in _mirrorPlanes)
            {
                bool mapped = true;
                for (int e = 0; e < edgeIds.Length && mapped; e++)
                    mapped = plane.PieceIdImageId != null && plane.PieceIdImageId.TryGetValue(edgeIds[e], out imageId) &&
                             imageId == edgeIds[face.EdgeImages[e]];
                if (mapped) return true;
            }
            return false;
        }
        private static bool IsPatchVariable(int id)
        {
            return id <= PatchVariableBase;
        }
        /// <summary>
        /// The worst scaled Jacobian the recombined patches of a shell face or a sweep source must reach to replace its
        /// free mesh (GmshPatchMesher.GetRecombinedMinScaledJacobian), measured on the free mesh the face keeps when they
        /// are refused: turned into quads only first where the caller turns its free faces so.
        /// </summary>
        private static double GetPatchMinScaledJacobian(int surfaceId, bool cleanFreeMesh)
        {
            try
            {
                if (cleanFreeMesh) GmshQuadMesher.Mesh(surfaceId, out _, out _);
                return GmshPatchMesher.GetRecombinedMinScaledJacobian(surfaceId);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                return GmshPatchMesher.MinRecombinedScaledJacobian;
            }
        }
        /// <summary>
        /// The edges of the four sides of the transition strip of the face, from corner to corner along its loop.
        /// </summary>
        private static int[][] GetStripSideEdgeIds(PatchFace face)
        {
            int[] loopEdgeIds = face.LoopEdgeIds[0];
            int[] corners = face.StripCorners;
            int[][] sides = new int[4][];
            for (int s = 0; s < 4; s++)
            {
                List<int> side = new List<int>();
                for (int e = corners[s]; e != corners[(s + 1) % 4]; e = (e + 1) % loopEdgeIds.Length)
                    side.Add(loopEdgeIds[e]);
                sides[s] = side.ToArray();
            }
            return sides;
        }
        /// <summary>
        /// The first of the two opposite sides of a transition strip that are its rows, 0 or 1: the other two are held
        /// at different numbers of elements. -1 when neither pair is.
        /// </summary>
        private static int GetStripRowSide(int[][] sides, HashSet<int> pinnedEdgeIds, Func<int, int> getCount)
        {
            for (int s = 0; s < 2; s++)
            {
                int[] a = sides[(s + 1) % 4];
                int[] b = sides[(s + 3) % 4];
                if (a.Concat(b).All(pinnedEdgeIds.Contains) && a.Sum(getCount) != b.Sum(getCount)) return s;
            }
            return -1;
        }
        /// <summary>
        /// Why the numbers of elements leave no transition strip (PatchStripPlan): the sides split at the vertices inside
        /// them whose angle on the face the boundary rule gives one element; null when they leave one.
        /// </summary>
        private static string GetStripCountReason(PatchFace face, int rowSide, Func<int, int> getCount)
        {
            int[] loopEdgeIds = face.LoopEdgeIds[0];
            int[] corners = face.StripCorners;
            double[] anglesDeg = face.VertexAnglesDeg;
            int[][] sideSegmentCounts = new int[4][];
            for (int s = 0; s < 4; s++)
            {
                List<int> segments = new List<int>();
                int count = 0;
                for (int e = corners[s]; e != corners[(s + 1) % 4]; e = (e + 1) % loopEdgeIds.Length)
                {
                    if (e != corners[s] && anglesDeg != null && PatchFace.GetCornerCount(anglesDeg[e]) == 1)
                    {
                        segments.Add(count);
                        count = 0;
                    }
                    count += getCount(loopEdgeIds[e]);
                }
                segments.Add(count);
                sideSegmentCounts[s] = segments.ToArray();
            }
            string reason;
            PatchStripPlan.Create(sideSegmentCounts, rowSide, out reason);
            return reason;
        }
        private static int GetCurvedPatchMinimumCount(int countBefore)
        {
            return Math.Max(1, (int)Math.Ceiling(MinCurvedPatchCountShare * countBefore - 1E-9));
        }
        private void WritePatchFreeMessage(int surfaceId, string reason)
        {
            _writeOutput?.Invoke(NameGmshEntities("Patches: Surface " + surfaceId + " is meshed free - " + reason + "."));
        }
        private void WriteTubeFreeMessage(int surfaceId, string reason)
        {
            _writeOutput?.Invoke(NameGmshEntities("Tube mapping: Surface " + surfaceId + " is meshed free - " + reason + "."));
        }
        private void WriteCapFreeMessage(int surfaceId, string reason)
        {
            _writeOutput?.Invoke(NameGmshEntities("Cap mapping: Surface " + surfaceId + " is meshed free - " + reason + "."));
        }
        private void WriteLensFreeMessage(int surfaceId, string reason)
        {
            _writeOutput?.Invoke(NameGmshEntities("Lens mapping: Surface " + surfaceId + " is meshed free - " + reason +
                                                  "."));
        }
        private void WriteTransfiniteFreeMessage(int surfaceId, string reason)
        {
            _writeOutput?.Invoke(NameGmshEntities("Transfinite: Surface " + surfaceId + " is meshed free - " + reason +
                                                  "."));
        }
        /// <summary>
        /// Writes that each structured face of the given faces, by their topology ids, that the renumbering left out -
        /// its surface not found in gmsh, or not by all its edges and vertices - is meshed free, once per face over all
        /// calls with the same set of written faces. The face is named by its topology id, as gmsh has no id for it.
        /// </summary>
        private void WriteUnmappedFaceMessages(string mapping, int[] faceIds, IEnumerable<int> renumberedSurfaceIds,
                                               Dictionary<int, int> netgenFaceIdGmshFaceId, HashSet<int> writtenFaceIds)
        {
            HashSet<int> renumbered = new HashSet<int>(renumberedSurfaceIds);
            int surfaceId;
            foreach (var faceId in faceIds)
            {
                if (netgenFaceIdGmshFaceId.TryGetValue(faceId, out surfaceId) && renumbered.Contains(surfaceId))
                    continue;
                if (!writtenFaceIds.Add(faceId)) continue;
                _writeOutput?.Invoke(mapping + ": " + GetTopologyName("Surface", faceId) + " is meshed free - the " +
                                     "surface gmsh meshes is bounded by other edges than the part shows for it.");
            }
        }
        private bool IsPolar(TransfiniteFace face)
        {
            return face.NumberOfSides == 3 && _transfiniteThreeSided == TransfiniteThreeSidedEnum.Polar;
        }
        /// <summary>
        /// The corner the polar grid of a three-sided face collapses, chosen once per face by the lengths of its sides.
        /// </summary>
        private int GetPolarCornerIndex(TransfiniteFace face)
        {
            int polarCornerIndex;
            if (!_surfaceIdPolarCornerIndex.TryGetValue(face.FaceId, out polarCornerIndex))
            {
                double[] sideLengths = face.SideEdgeIds.Select(side => SweepWallTopology.GetEdgeLengths(side).Sum())
                                                       .ToArray();
                polarCornerIndex = face.GetPolarCornerIndex(sideLengths);
                _surfaceIdPolarCornerIndex.Add(face.FaceId, polarCornerIndex);
            }
            return polarCornerIndex;
        }
        /// <summary>
        /// The transfinite faces whose grids no counts balance however the edges are divided, as when the opposite sides
        /// of a ring of four-sided faces close on a side one edge longer: the faces balanced alone, with no number or
        /// element size the user set, leave rows unequal. The four-sided and polar faces of those rows are returned,
        /// as freeing one of them usually leaves the three-sided faces beside it room, and the three-sided ones only
        /// when no other is left. None when the rows balance, so that a conflict is the numbers the user set.
        /// </summary>
        private List<TransfiniteFace> GetStructurallyUnbalancedFaces(List<TransfiniteFace> faces,
                                                                     List<TransfiniteSidePair> pairs,
                                                                     List<TransfiniteSideTriple> triples,
                                                                     Dictionary<int, int> targetCounts)
        {
            Dictionary<int, int> edgeIdCount = faces.SelectMany(face => face.SideEdgeIds.SelectMany(side => side)).Distinct()
                                                    .ToDictionary(edgeId => edgeId, edgeId => targetCounts[edgeId]);
            List<TransfiniteSideTriple> unbalancedTriples;
            List<TransfiniteSidePair> unbalanced = TransfiniteEdgeCountBalancer.Balance(edgeIdCount,
                                                                                         new Dictionary<int, int>(edgeIdCount),
                                                                                         new HashSet<int>(), pairs, triples,
                                                                                         out unbalancedTriples);
            HashSet<int> faceIds = new HashSet<int>(unbalanced.Count > 0 ? unbalanced.Select(pair => pair.FaceId) :
                                                                           unbalancedTriples.Select(triple => triple.FaceId));
            return faces.Where(face => faceIds.Contains(face.FaceId)).ToList();
        }
        private static string GetUnbalancedSidesMessage(List<TransfiniteSidePair> unbalanced,
                                                        List<TransfiniteSideTriple> unbalancedTriples,
                                                        Dictionary<int, int> edgeIdCount, HashSet<int> pinnedEdgeIds,
                                                        string advice = null,
                                                        Dictionary<int, int> sizedEdgeIdCounts = null)
        {
            double sf = GetMeshSizeFactor((GmshAlgorithmMesh2DEnum)(int)Gmsh.Option.GetNumber("Mesh.Algorithm"));
            Func<int, int> shown = number => (int)Math.Round(number * sf);
            Func<int, string> describeEdge = edgeId =>
            {
                int count;
                int minCount;
                int maxCount;
                if (pinnedEdgeIds.Contains(edgeId)) return "Edge " + edgeId + " (set to " + shown(edgeIdCount[edgeId]) + ")";
                if (sizedEdgeIdCounts == null || !sizedEdgeIdCounts.TryGetValue(edgeId, out count)) return "Edge " + edgeId;
                TransfiniteEdgeCountBalancer.GetElementSizeCountRange(count, out minCount, out maxCount);
                return "Edge " + edgeId + " (given " + shown(count) + " by its element size, which " + shown(minCount) +
                       " to " + shown(maxCount) + " keep)";
            };
            Func<int[], string> describe = side => string.Join(", ", side.Select(describeEdge));
            List<string> lines = new List<string>();
            foreach (var pair in unbalanced)
            {
                // The error is named by the caller
                lines.Add("The opposite sides of Surface " + pair.FaceId + " cannot be given the same number of " +
                          "elements: " + describe(pair.SideA) + " against " + describe(pair.SideB) + ".");
            }
            foreach (var triple in unbalancedTriples)
            {
                lines.Add("The three sides of Surface " + triple.FaceId + " cannot be given numbers of elements three " +
                          "blocks of quads fill - an even sum, with no side carrying as many as the other two: " +
                          string.Join("; ", triple.Sides.Select(describe)) + ".");
            }
            lines.Add(advice ?? "Change the element sizes or the numbers of elements set on these edges, or switch off the " +
                                "transfinite meshing of the 3-sided and 4-sided surfaces.");
            return string.Join(Environment.NewLine, lines);
        }
        /// <summary>
        /// Refuses the meshing when a structured grid cannot keep the numbers of elements the user set on the edges.
        /// The grid divides the opposite sides of a transfinite surface equally, so every edge linked to another
        /// through the opposite sides of the transfinite surfaces gets one number of elements; where the user set
        /// different numbers on two such edges, one of them would be overridden.
        /// </summary>
        private void CheckPinnedTransfiniteEdgeCounts(Dictionary<int, GmshSurface> surfaceIdSurface,
                                                      bool transfiniteThreeSided, bool transfiniteFourSided)
        {
            if (_gmshData.EdgeIdNumElements == null || _gmshData.EdgeIdNumElements.Count < 2) return;
            //
            List<GmshSurface> gridSurfaces = surfaceIdSurface.Values.Where(surface =>
                surface.Transfinite && !_freeMeshedSurfaceIds.Contains(surface.Id) &&
                ((surface.ThreeSided && transfiniteThreeSided) || (surface.FourSided && transfiniteFourSided))).ToList();
            // Union of the opposite edges
            Dictionary<int, int> edgeIdRootId = new Dictionary<int, int>();
            Func<int, int> getRootId = null;
            getRootId = edgeId =>
            {
                int parentId;
                if (!edgeIdRootId.TryGetValue(edgeId, out parentId)) { edgeIdRootId[edgeId] = edgeId; return edgeId; }
                if (parentId == edgeId) return edgeId;
                int rootId = getRootId(parentId);
                edgeIdRootId[edgeId] = rootId;
                return rootId;
            };
            Action<int[]> join = oppositeEdgeIds =>
            {
                if (oppositeEdgeIds == null || oppositeEdgeIds.Length != 2) return;
                edgeIdRootId[getRootId(oppositeEdgeIds[0])] = getRootId(oppositeEdgeIds[1]);
            };
            foreach (var surface in gridSurfaces)
            {
                join(surface.OppositeEdgesA);
                join(surface.OppositeEdgesB);
            }
            // The numbers of elements set on the edges of each group
            int numOfElements;
            Dictionary<int, SortedDictionary<int, List<int>>> rootIdNumOfElementsEdgeIds =
                new Dictionary<int, SortedDictionary<int, List<int>>>();
            foreach (var edgeId in edgeIdRootId.Keys.ToArray())
            {
                if (!IsFixedEdgeCount(edgeId) || !_gmshData.EdgeIdNumElements.TryGetValue(edgeId, out numOfElements))
                    continue;
                //
                int rootId = getRootId(edgeId);
                SortedDictionary<int, List<int>> numOfElementsEdgeIds;
                if (!rootIdNumOfElementsEdgeIds.TryGetValue(rootId, out numOfElementsEdgeIds))
                {
                    numOfElementsEdgeIds = new SortedDictionary<int, List<int>>();
                    rootIdNumOfElementsEdgeIds.Add(rootId, numOfElementsEdgeIds);
                }
                if (!numOfElementsEdgeIds.ContainsKey(numOfElements)) numOfElementsEdgeIds.Add(numOfElements, new List<int>());
                numOfElementsEdgeIds[numOfElements].Add(edgeId);
            }
            //
            double sf = GetMeshSizeFactor((GmshAlgorithmMesh2DEnum)(int)Gmsh.Option.GetNumber("Mesh.Algorithm"));
            List<string> conflicts = new List<string>();
            foreach (var entry in rootIdNumOfElementsEdgeIds)
            {
                if (entry.Value.Count < 2) continue;
                //
                HashSet<int> groupEdgeIds = new HashSet<int>(edgeIdRootId.Keys.ToArray()
                                                                          .Where(id => getRootId(id) == entry.Key));
                int[] surfaceIds = gridSurfaces.Where(surface => surface.EdgeIds.Any(groupEdgeIds.Contains))
                                               .Select(surface => surface.Id).OrderBy(id => id).ToArray();
                string counts = string.Join("; ", entry.Value.Select(numOfEdgeIds =>
                    string.Join(", ", numOfEdgeIds.Value.OrderBy(id => id).Select(id => "Edge " + id)) + " to " +
                    (int)Math.Round(numOfEdgeIds.Key * sf)));
                // The error is named by the caller
                conflicts.Add("The number of elements is set to different values on edges a structured grid divides " +
                              "equally (" + counts + "), which are linked through the opposite sides of " +
                              string.Join(", ", surfaceIds.Select(id => "Surface " + id)) + ".");
            }
            if (conflicts.Count == 0) return;
            //
            throw new CaeException(string.Join(Environment.NewLine, conflicts) + Environment.NewLine +
                                   "Set the same number of elements on these edges, or switch off the transfinite " +
                                   "meshing of the 3-sided and 4-sided surfaces.");
        }
        /// <summary>
        /// Sets the number of nodes of a group of edges a structured grid divides equally by the sizes the user set on
        /// them: the number of elements set on one of them, or else the number the element sizes set on them keep, the
        /// most they ask for where they keep several. Returns the conflict when an element size is not kept, else null.
        /// </summary>
        private string GetGroupCount(int[] groupEdgeIds, int fixedNumOfNodes, List<int> sizedEdgeIds,
                                     Dictionary<int, GmshSurface> surfaceIdSurface, ref int numOfNodes)
        {
            int minCount;
            int maxCount;
            int lowest = 1;
            int highest = int.MaxValue;
            int most = 0;
            foreach (var edgeId in sizedEdgeIds)
            {
                int numOfElements = _gmshData.EdgeIdNumElements[edgeId];
                TransfiniteEdgeCountBalancer.GetElementSizeCountRange(numOfElements, out minCount, out maxCount);
                lowest = Math.Max(lowest, minCount);
                highest = Math.Min(highest, maxCount);
                most = Math.Max(most, numOfElements);
            }
            int count = fixedNumOfNodes > 0 ? fixedNumOfNodes - 1 : Math.Max(lowest, Math.Min(most, highest));
            numOfNodes = count + 1;
            if (sizedEdgeIds.Count == 0 || (count >= lowest && count <= highest)) return null;
            //
            double sf = GetMeshSizeFactor((GmshAlgorithmMesh2DEnum)(int)Gmsh.Option.GetNumber("Mesh.Algorithm"));
            Func<int, int> shown = number => (int)Math.Round(number * sf);
            List<string> items = new List<string>();
            foreach (var edgeId in groupEdgeIds.OrderBy(id => id))
            {
                int numOfElements;
                if (!_gmshData.EdgeIdNumElements.TryGetValue(edgeId, out numOfElements)) continue;
                if (IsFixedEdgeCount(edgeId))
                {
                    items.Add("Edge " + edgeId + " set to " + shown(numOfElements) + " elements");
                    continue;
                }
                TransfiniteEdgeCountBalancer.GetElementSizeCountRange(numOfElements, out minCount, out maxCount);
                items.Add("Edge " + edgeId + " given " + shown(numOfElements) + " elements by its element size, which " +
                          shown(minCount) + " to " + shown(maxCount) + " elements keep");
            }
            int[] surfaceIds = surfaceIdSurface.Values.Where(surface => surface.Transfinite &&
                                                                        surface.EdgeIds.Any(groupEdgeIds.Contains))
                                                      .Select(surface => surface.Id).OrderBy(id => id).ToArray();
            return "The sizes set on edges a structured grid divides equally cannot all be kept (" +
                   string.Join("; ", items) + "), which are linked through the opposite sides of " +
                   string.Join(", ", surfaceIds.Select(id => "Surface " + id)) + ".";
        }
        /// <summary>
        /// Meshes free every face with a corner sharper than 180° minus the threshold angle or flatter than the
        /// threshold angle. The faces of a transfinite volume keep their constraint, since the volume needs all
        /// of them, and so do the side surfaces of a sweep, which carry the structured grid the sweep runs along.
        /// </summary>
        private void WithdrawTransfiniteOnCornerAngles(Dictionary<int, GmshSurface> surfaceIdSurface,
                                                       Dictionary<int, GmshVolume> volumeIdVolume,
                                                       bool transfiniteThreeSided, bool transfiniteFourSided,
                                                       double transfiniteAngleDeg)
        {
            double minAngleDeg = 180 - transfiniteAngleDeg - _cornerAngleToleranceDeg;
            double maxAngleDeg = transfiniteAngleDeg + _cornerAngleToleranceDeg;
            if (minAngleDeg <= 0) return;
            //
            HashSet<int> keptSurfaceIds = new HashSet<int>(_freeMeshedSurfaceIds);
            foreach (var entry in volumeIdVolume)
            {
                if (entry.Value.Transfinite) keptSurfaceIds.UnionWith(entry.Value.SurfaceIds);
            }
            if (_sweepBlocks != null)
            {
                foreach (var block in _sweepBlocks) keptSurfaceIds.UnionWith(block.WallSurfaceIds);
            }
            //
            foreach (var entry in surfaceIdSurface)
            {
                GmshSurface surface = entry.Value;
                if (!surface.Transfinite || keptSurfaceIds.Contains(surface.Id)) continue;
                if (!(surface.ThreeSided && transfiniteThreeSided) && !(surface.FourSided && transfiniteFourSided)) continue;
                //
                Dictionary<int, double> vertexIdAngleDeg = GetCornerAnglesDeg(surface);
                if (!surface.WithdrawTransfiniteOnCornerAngles(vertexIdAngleDeg, minAngleDeg, maxAngleDeg)) continue;
                //
                double worstAngleDeg = vertexIdAngleDeg.Values.OrderByDescending(a => Math.Abs(a - 90)).First();
                _writeOutput?.Invoke(NameGmshEntities("Transfinite: Surface " + surface.Id + " is meshed without the " +
                                                      "transfinite constraint - it has a corner of " +
                                                      Math.Round(worstAngleDeg, 1) + " deg, outside the range from " +
                                                      Math.Round(180 - transfiniteAngleDeg, 1) + " to " +
                                                      Math.Round(transfiniteAngleDeg, 1) + " deg."));
            }
        }
        /// <summary>
        /// The angle between the two edges at each corner of the face, measured between the directions they leave
        /// the corner in on the CAD curves.
        /// </summary>
        private static Dictionary<int, double> GetCornerAnglesDeg(GmshSurface surface)
        {
            Dictionary<int, double> vertexIdAngleDeg = new Dictionary<int, double>();
            foreach (int vertexId in surface.VertexIds)
            {
                int[] cornerEdgeIds = surface.GetCornerEdgeIds(vertexId);
                if (cornerEdgeIds == null) continue;
                //
                double[] tangent1 = SweepWallTopology.GetEdgeTangent(cornerEdgeIds[0], vertexId);
                double[] tangent2 = SweepWallTopology.GetEdgeTangent(cornerEdgeIds[1], vertexId);
                double length1 = Math.Sqrt(tangent1[0] * tangent1[0] + tangent1[1] * tangent1[1] + tangent1[2] * tangent1[2]);
                double length2 = Math.Sqrt(tangent2[0] * tangent2[0] + tangent2[1] * tangent2[1] + tangent2[2] * tangent2[2]);
                if (length1 == 0 || length2 == 0) continue;
                //
                double cos = (tangent1[0] * tangent2[0] + tangent1[1] * tangent2[1] + tangent1[2] * tangent2[2]) /
                             (length1 * length2);
                vertexIdAngleDeg[vertexId] = Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
            }
            return vertexIdAngleDeg;
        }
        /// <summary>
        /// Whether a sweep layer holds a sweep line cut into several edges, which two of its edges meeting at
        /// a vertex say. The direction edges of one ring run alongside each other and share no vertex, so a
        /// shared vertex is always the join of two segments of one line.
        /// </summary>
        private static bool IsSweepLineCutIntoEdges(HashSet<int> layerEdgeIds)
        {
            int[] vertexIds;
            HashSet<int> layerVertexIds = new HashSet<int>();
            foreach (var edgeId in layerEdgeIds)
            {
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                foreach (var vertexId in vertexIds)
                {
                    if (!layerVertexIds.Add(vertexId)) return true;
                }
            }
            return false;
        }
        private void GenerateMesh(int dim)
        {
            if (_graded) SetSizeGrading();
            Gmsh.Model.Mesh.Generate(0);
            if (dim == 1) Gmsh.Model.Mesh.Generate(1);
            if (dim == 2) Gmsh.Model.Mesh.Generate(2);
            if (dim == 3) Gmsh.Model.Mesh.Generate(3);
            return;
        }
        /// <summary>
        /// Meshes the curves for the numbers of elements the mesh sizes ask for, a mesh that is cleared again. gmsh
        /// adds up the sizes along a curve to a billionth of an element, and the graded sizes, which change their slope
        /// wherever another size of the curve mesh becomes the nearest, take it thousands of size evaluations a curve
        /// that way: most of the time of such a pass. A millionth still counts the elements the same. The curve mesh
        /// the sizes are graded from (SetSizeGrading), which is cleared as well, is made to a millionth too: its nodes
        /// move by less than that part of an element, and it took twice the time of a counting pass.
        /// </summary>
        private void GenerateCurveMeshForCounts()
        {
            GenerateAtCountPrecision(() => GenerateMesh(1));
        }
        private static void GenerateAtCountPrecision(Action generate)
        {
            double precision = Gmsh.Option.GetNumber("Mesh.LcIntegrationPrecision");
            Gmsh.Option.SetNumber("Mesh.LcIntegrationPrecision", Math.Max(precision, _countIntegrationPrecision));
            try
            {
                generate();
            }
            finally
            {
                Gmsh.Option.SetNumber("Mesh.LcIntegrationPrecision", precision);
            }
        }
        // Background methods
        private void GetOccNormalsBackground()
        {
            try
            {
                if (_gmshData.FaceIdNodes == null || _gmshData.FaceIdNodes.Count == 0) return;
                //
                Tuple<int, int>[] outDimTags;
                Gmsh.Model.OCC.ImportShapes(_gmshData.GeometryFileName, out outDimTags, false, "");
                //
                Synchronize(); // must be here
                //
                RenumberGmshDataByCoor();
                //
                int faceTag;
                FeNode[] nodes;
                double[] normal;
                double[] concatenatedCoor;
                List<Vec3D> normals;
                Dictionary<int, List<Vec3D>> nodeIdNormals = new Dictionary<int, List<Vec3D>>();
                //
                foreach (var entry in _gmshData.FaceIdNodes)
                {
                    faceTag = entry.Key;
                    nodes = entry.Value;
                    //
                    concatenatedCoor = new double[3 * nodes.Length];
                    for (int i = 0; i < nodes.Length; i++)
                        Array.Copy(nodes[i].Coor, 0, concatenatedCoor, 3 * i, 3);
                    double[] concatenatedParametricCoord;
                    Gmsh.Model.GetParametrization(2, faceTag, concatenatedCoor, out concatenatedParametricCoord);
                    double[] concatenatedNormals;
                    Gmsh.Model.GetNormal(faceTag, concatenatedParametricCoord, out concatenatedNormals);
                    //
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        normal = new double[3];
                        Array.Copy(concatenatedNormals, 3 * i, normal, 0, 3);
                        //
                        if (nodeIdNormals.TryGetValue(nodes[i].Id, out normals)) normals.Add(new Vec3D(normal));
                        else nodeIdNormals.Add(nodes[i].Id, new List<Vec3D>() { new Vec3D(normal) });
                    }
                }
                _gmshData.NodeIdNormals = nodeIdNormals;
                _error = null;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
        }
        private void ProjectNodesToOccGeometryBackground()
        {
            try
            {
                Tuple<int, int>[] outDimTags;
                Gmsh.Model.OCC.ImportShapes(_gmshData.GeometryFileName, out outDimTags, false, "");
                //
                Synchronize(); // must be here
                //
                RenumberGmshDataByCoor();
                //
                double[] closestCoor;
                double[] concatenatedCoor;
                FeNode[] nodes;
                Dictionary<int, double[]> nodeIdProjectedCoor = new Dictionary<int, double[]>();
                //
                if (_gmshData.EdgeIdNodes != null)
                {
                    foreach (var entry in _gmshData.EdgeIdNodes)
                    {
                        foreach (var node in entry.Value)
                        {
                            if (nodeIdProjectedCoor.ContainsKey(node.Id)) continue;
                            closestCoor = GetClosestPointOnEdge(entry.Key, node.Coor);
                            if (closestCoor != null) nodeIdProjectedCoor.Add(node.Id, closestCoor);
                        }
                    }
                }
                if (_gmshData.FaceIdNodes != null)
                {
                    foreach (var entry in _gmshData.FaceIdNodes)
                    {
                        nodes = entry.Value.Where(node => !nodeIdProjectedCoor.ContainsKey(node.Id)).ToArray();
                        if (nodes.Length == 0) continue;
                        //
                        concatenatedCoor = new double[3 * nodes.Length];
                        for (int i = 0; i < nodes.Length; i++) Array.Copy(nodes[i].Coor, 0, concatenatedCoor, 3 * i, 3);
                        Gmsh.Model.GetClosestPoint(2, entry.Key, concatenatedCoor, out closestCoor, out _);
                        if (closestCoor.Length != concatenatedCoor.Length) continue;
                        //
                        for (int i = 0; i < nodes.Length; i++)
                        {
                            double[] coor = new double[3];
                            Array.Copy(closestCoor, 3 * i, coor, 0, 3);
                            nodeIdProjectedCoor.Add(nodes[i].Id, coor);
                        }
                    }
                }
                _gmshData.NodeIdProjectedCoor = nodeIdProjectedCoor;
                _error = null;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
        }
        private void GetElementQualitiesBackground()
        {
            try
            {
                Gmsh.Open(_gmshData.MeshFileName);
                //
                int[] elementTypes;
                IntPtr[][] elementTags;
                IntPtr[][] nodeTags;
                Gmsh.Model.Mesh.GetElements(out elementTypes, out elementTags, out nodeTags, -1, -1);
                // Merge elements of different types
                HashSet<IntPtr> allElementTags = new HashSet<IntPtr> { };
                for (int i = 0; i < elementTags.Length; i++) allElementTags.UnionWith(elementTags[i]);
                // Get quality
                double[] qualities;
                IntPtr[] elementIntPtr = allElementTags.ToArray();
                Gmsh.Model.Mesh.GetElementQualities(elementIntPtr, out qualities, _gmshData.ElementQualityMetric);
                // Create result
                _gmshData.ElementQuality = new Dictionary<int, double>();
                for (int i = 0; i < allElementTags.Count; i++)
                {
                    _gmshData.ElementQuality.Add(elementIntPtr[i].ToInt32(), qualities[i]);
                }
                //
                _error = null;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
        }
        private void DefeatureBackground()
        {
            try
            {
                if (_gmshData.SurfaceIds == null || _gmshData.SurfaceIds.Length == 0) return;
                // With OCCAutoFix on, Gmsh defeatures a ShapeFix_Solid copy that no longer contains the faces to remove
                Gmsh.Option.SetNumber("Geometry.OCCAutoFix", 0);
                //
                Tuple<int, int>[] outDimTags;
                Gmsh.Model.OCC.ImportShapes(_gmshData.GeometryFileName, out outDimTags, false, "");
                //
                Synchronize(); // must be here
                //
                RenumberGmshDataByCoor();
                //
                int[] volumeTags = new int[] { 1 };
                int[] surfaceTags = _gmshData.SurfaceIds;
                //
                Gmsh.Model.OCC.Defeature(volumeTags, surfaceTags, out outDimTags, true);
                //
                Synchronize();
                //
                Gmsh.Write(_gmshData.GeometryFileName);
                //
                _error = null;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
        }
        private void GetCoordinatesFromParameterizationBackground()
        {
            try
            {
                Gmsh.Open(_gmshData.GeometryFileName);
                //
                Tuple<int, int>[] surfaceDimTags;
                Gmsh.Model.GetEntities(out surfaceDimTags, 2);
                //
                int count = 0;
                int tag;
                double[] minBounds;
                double[] maxBounds;
                _gmshData.ParameterizationLinesU = new double[surfaceDimTags.Length][][][];
                _gmshData.ParameterizationLinesV = new double[surfaceDimTags.Length][][][];
                foreach (var entry in surfaceDimTags)
                {
                    tag = entry.Item2;
                    //
                    Gmsh.Model.GetParametrizationBounds(2, tag, out minBounds, out maxBounds);
                    //
                    _gmshData.ParameterizationLinesU[count] =
                        GetParameterizationLines(tag, true, _parameterizationULineCount, minBounds, maxBounds);
                    _gmshData.ParameterizationLinesV[count] =
                        GetParameterizationLines(tag, false, _parameterizationVLineCount, minBounds, maxBounds);
                    count += 1;
                }
                _error = null;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
        }
        private double[][][] GetParameterizationLines(int tag, bool constantU, int lineCount,
                                                      double[] minBounds, double[] maxBounds)
        {
            List<double[][]> lines = new List<double[][]>();
            double fixedMin = constantU ? minBounds[0] : minBounds[1];
            double fixedMax = constantU ? maxBounds[0] : maxBounds[1];
            double variableMin = constantU ? minBounds[1] : minBounds[0];
            double variableMax = constantU ? maxBounds[1] : maxBounds[0];
            double fixedStep = (fixedMax - fixedMin) / (lineCount + 1);
            double variableStep = (variableMax - variableMin) / (_parameterizationLinePointCount - 1);
            //
            double fixedCoor;
            double variableCoor;
            double[] parametricCoor;
            double[] previousParametricCoor;
            bool inside;
            bool previousInside;
            List<double[]> parametricLine;
            for (int lineIndex = 0; lineIndex < lineCount; lineIndex++)
            {
                fixedCoor = fixedMin + fixedStep * (lineIndex + 1);
                previousParametricCoor = null;
                previousInside = false;
                parametricLine = null;
                //
                for (int pointIndex = 0; pointIndex < _parameterizationLinePointCount; pointIndex++)
                {
                    variableCoor = variableMin + variableStep * pointIndex;
                    if (constantU) parametricCoor = new double[] { fixedCoor, variableCoor };
                    else parametricCoor = new double[] { variableCoor, fixedCoor };
                    inside = Gmsh.Model.IsInside(2, tag, parametricCoor, true) > 0;
                    //
                    if (inside)
                    {
                        if (!previousInside)
                        {
                            parametricLine = new List<double[]>();
                            if (previousParametricCoor != null)
                            {
                                parametricLine.Add(GetInsideBoundaryParameterization(tag, parametricCoor,
                                                                                    previousParametricCoor));
                            }
                        }
                        parametricLine.Add(parametricCoor);
                    }
                    else if (previousInside)
                    {
                        parametricLine.Add(GetInsideBoundaryParameterization(tag, previousParametricCoor,
                                                                            parametricCoor));
                        AddParameterizationLine(tag, parametricLine, lines);
                        parametricLine = null;
                    }
                    //
                    previousParametricCoor = parametricCoor;
                    previousInside = inside;
                }
                if (parametricLine != null) AddParameterizationLine(tag, parametricLine, lines);
            }
            return lines.ToArray();
        }
        private double[] GetInsideBoundaryParameterization(int tag, double[] insideCoor, double[] outsideCoor)
        {
            insideCoor = insideCoor.ToArray();
            outsideCoor = outsideCoor.ToArray();
            double[] middleCoor = new double[2];
            for (int i = 0; i < 30; i++)
            {
                middleCoor[0] = 0.5 * (insideCoor[0] + outsideCoor[0]);
                middleCoor[1] = 0.5 * (insideCoor[1] + outsideCoor[1]);
                if (Gmsh.Model.IsInside(2, tag, middleCoor, true) > 0)
                {
                    insideCoor[0] = middleCoor[0];
                    insideCoor[1] = middleCoor[1];
                }
                else
                {
                    outsideCoor[0] = middleCoor[0];
                    outsideCoor[1] = middleCoor[1];
                }
            }
            return insideCoor;
        }
        private void AddParameterizationLine(int tag, List<double[]> parametricLine, List<double[][]> lines)
        {
            if (parametricLine.Count < 2) return;
            //
            int pointCount = (parametricLine.Count - 1) * _parameterizationLineSubdivisionCount + 1;
            double[] parametricCoor = new double[2 * pointCount];
            int count = 0;
            double ratio;
            for (int i = 0; i < parametricLine.Count - 1; i++)
            {
                for (int j = 0; j < _parameterizationLineSubdivisionCount; j++)
                {
                    ratio = j / (double)_parameterizationLineSubdivisionCount;
                    parametricCoor[2 * count] = parametricLine[i][0] * (1 - ratio) +
                                                parametricLine[i + 1][0] * ratio;
                    parametricCoor[2 * count + 1] = parametricLine[i][1] * (1 - ratio) +
                                                    parametricLine[i + 1][1] * ratio;
                    count++;
                }
            }
            parametricCoor[2 * count] = parametricLine[parametricLine.Count - 1][0];
            parametricCoor[2 * count + 1] = parametricLine[parametricLine.Count - 1][1];
            //
            double[] coor1D;
            Gmsh.Model.GetValue(2, tag, parametricCoor, out coor1D);
            //
            double[][] coor = new double[coor1D.Length / 3][];
            for (int i = 0; i < coor.Length; i++)
            {
                coor[i] = new double[] { coor1D[3 * i], coor1D[3 * i + 1], coor1D[3 * i + 2] };
            }
            lines.Add(coor);
        }
        // Tools                                                                                                                    
        private void RenumberGmshDataByCoor()
        {
            Dictionary<int, int> netgenVertexIdGmshVertexId = RenumberVertices();
            Dictionary<int, int> netgenEdgeIdGmshEdgeId = RenumberEdges(netgenVertexIdGmshVertexId);
            Dictionary<int, int> netgenFaceIdGmshFaceId = RenumberFaces(netgenVertexIdGmshVertexId);
            // Read the other way round, so that a gmsh entity in a message can be named
            _gmshPointIdTopologyId = InvertRenumbering(netgenVertexIdGmshVertexId);
            _gmshCurveIdTopologyId = InvertRenumbering(netgenEdgeIdGmshEdgeId);
            _gmshSurfaceIdTopologyId = InvertRenumbering(netgenFaceIdGmshFaceId);
            // Renumber mesh data                                                                                                   
            // Vertex mesh size
            if (_gmshData.VertexNodeIdMeshSize != null)
            {
                int vertexId;
                Dictionary<int, double> vertexIdMeshSize = new Dictionary<int, double>();
                foreach (var entry in _gmshData.VertexNodeIdMeshSize)
                {
                    if (netgenVertexIdGmshVertexId.TryGetValue(entry.Key, out vertexId))
                        vertexIdMeshSize[vertexId] = entry.Value;
                    else if (Debugger.IsAttached) Debugger.Break();
                }
                _gmshData.VertexNodeIdMeshSize = vertexIdMeshSize;
            }
            // Edge mesh size
            if (_gmshData.EdgeIdNumElements != null)
            {
                int edgeId;
                int numOfUnmappedEdges = 0;
                Dictionary<int, int> edgeIdNumElements = new Dictionary<int, int>();
                foreach (var entry in _gmshData.EdgeIdNumElements)
                {
                    if (netgenEdgeIdGmshEdgeId.TryGetValue(entry.Key, out edgeId))
                        edgeIdNumElements[edgeId] = entry.Value;
                    else numOfUnmappedEdges++;  // an edge of a part that is not being meshed
                }
                if (_gmshData.FixedCountEdgeIds != null)
                {
                    HashSet<int> fixedCountEdgeIds = new HashSet<int>();
                    foreach (var fixedEdgeId in _gmshData.FixedCountEdgeIds)
                    {
                        if (netgenEdgeIdGmshEdgeId.TryGetValue(fixedEdgeId, out edgeId)) fixedCountEdgeIds.Add(edgeId);
                    }
                    _gmshData.FixedCountEdgeIds = fixedCountEdgeIds;
                }
                // The unmapped edges are silently dropped, so report the count the user can check against
                if (_gmshData.EdgeIdNumElements.Count > 0)
                {
                    _writeOutput?.Invoke("Local mesh size: " + edgeIdNumElements.Count + " edge/s constrained, " +
                                         numOfUnmappedEdges + " edge/s not on the meshed part.");
                }
                _gmshData.EdgeIdNumElements = edgeIdNumElements;
            }
            // Normals
            if (_gmshData.FaceIdNodes != null)
            {
                int faceId;
                Dictionary<int, FeNode[]> faceIdNodes = new Dictionary<int, FeNode[]>();
                foreach (var entry in _gmshData.FaceIdNodes)
                {
                    if (netgenFaceIdGmshFaceId.TryGetValue(entry.Key, out faceId))
                        faceIdNodes[faceId] = entry.Value;
                    else if (Debugger.IsAttached) Debugger.Break();
                }
                _gmshData.FaceIdNodes = faceIdNodes;
            }
            // Projection
            if (_gmshData.EdgeIdNodes != null)
            {
                int edgeId;
                Dictionary<int, FeNode[]> edgeIdNodes = new Dictionary<int, FeNode[]>();
                foreach (var entry in _gmshData.EdgeIdNodes)
                {
                    if (netgenEdgeIdGmshEdgeId.TryGetValue(entry.Key, out edgeId)) edgeIdNodes[edgeId] = entry.Value;
                }
                _gmshData.EdgeIdNodes = edgeIdNodes;
            }
            // Transfinite faces. A structured face of a shell that gmsh does not have as the part shows it - its
            // surface, one of its edges or one of its vertices not found - is meshed free, and says so
            ShellGmsh shellGmsh = _gmshData.GmshSetupItems?.OfType<ShellGmsh>().FirstOrDefault();
            bool laidFirst = shellGmsh != null &&
                             GetAlgorithmMesh2D(shellGmsh) != GmshAlgorithmMesh2DEnum.QuasiStructuredQuad;
            HashSet<int> unmappedFaceIds = new HashSet<int>();
            if (_gmshData.TransfiniteFaces != null)
            {
                int[] faceIds = _gmshData.TransfiniteFaces.Select(face => face.FaceId).ToArray();
                _gmshData.TransfiniteFaces = RenumberTransfiniteFaces(_gmshData.TransfiniteFaces, netgenVertexIdGmshVertexId,
                                                                      netgenEdgeIdGmshEdgeId, netgenFaceIdGmshFaceId);
                if (shellGmsh != null)
                    WriteUnmappedFaceMessages("Transfinite", faceIds,
                                              _gmshData.TransfiniteFaces.Select(face => face.FaceId),
                                              netgenFaceIdGmshFaceId, unmappedFaceIds);
            }
            if (_gmshData.SubmapFaces != null)
            {
                int[] faceIds = _gmshData.SubmapFaces.Select(face => face.FaceId).ToArray();
                _gmshData.SubmapFaces = RenumberSubmapFaces(_gmshData.SubmapFaces, netgenVertexIdGmshVertexId,
                                                            netgenEdgeIdGmshEdgeId, netgenFaceIdGmshFaceId);
                if (shellGmsh != null)
                    WriteUnmappedFaceMessages("Submapping", faceIds, _gmshData.SubmapFaces.Select(face => face.FaceId),
                                              netgenFaceIdGmshFaceId, unmappedFaceIds);
            }
            if (_gmshData.RingFaces != null)
            {
                int[] faceIds = _gmshData.RingFaces.Select(face => face.FaceId).ToArray();
                _gmshData.RingFaces = RenumberRingFaces(_gmshData.RingFaces, netgenVertexIdGmshVertexId,
                                                        netgenEdgeIdGmshEdgeId, netgenFaceIdGmshFaceId);
                if (shellGmsh != null)
                    WriteUnmappedFaceMessages("Ring mapping", faceIds, _gmshData.RingFaces.Select(face => face.FaceId),
                                              netgenFaceIdGmshFaceId, unmappedFaceIds);
            }
            if (_gmshData.TubeFaces != null)
            {
                int[] faceIds = _gmshData.TubeFaces.Select(face => face.FaceId).ToArray();
                _gmshData.TubeFaces = RenumberTubeFaces(_gmshData.TubeFaces, netgenVertexIdGmshVertexId,
                                                        netgenEdgeIdGmshEdgeId, netgenFaceIdGmshFaceId);
                if (shellGmsh != null)
                    WriteUnmappedFaceMessages("Tube mapping", faceIds, _gmshData.TubeFaces.Select(face => face.FaceId),
                                              netgenFaceIdGmshFaceId, unmappedFaceIds);
            }
            if (_gmshData.CapFaces != null)
            {
                int[] faceIds = _gmshData.CapFaces.Select(face => face.FaceId).ToArray();
                _gmshData.CapFaces = RenumberCapFaces(_gmshData.CapFaces, netgenVertexIdGmshVertexId, netgenEdgeIdGmshEdgeId,
                                                      netgenFaceIdGmshFaceId);
                if (laidFirst)
                    WriteUnmappedFaceMessages("Cap mapping", faceIds, _gmshData.CapFaces.Select(face => face.FaceId),
                                              netgenFaceIdGmshFaceId, unmappedFaceIds);
            }
            if (_gmshData.LensFaces != null)
            {
                int[] faceIds = _gmshData.LensFaces.Select(face => face.FaceId).ToArray();
                _gmshData.LensFaces = RenumberLensFaces(_gmshData.LensFaces, netgenVertexIdGmshVertexId,
                                                        netgenEdgeIdGmshEdgeId, netgenFaceIdGmshFaceId);
                if (laidFirst)
                    WriteUnmappedFaceMessages("Lens mapping", faceIds, _gmshData.LensFaces.Select(face => face.FaceId),
                                              netgenFaceIdGmshFaceId, unmappedFaceIds);
            }
            if (_gmshData.PatchFaces != null)
                _gmshData.PatchFaces = RenumberPatchFaces(_gmshData.PatchFaces, netgenVertexIdGmshVertexId,
                                                          netgenEdgeIdGmshEdgeId, netgenFaceIdGmshFaceId);
            // Defeature
            if (_gmshData.SurfaceIds != null)
            {
                int faceId;
                List<int> surfaceIdsList = new List<int>();
                foreach (var surfaceId in _gmshData.SurfaceIds)
                {
                    if (netgenFaceIdGmshFaceId.TryGetValue(surfaceId, out faceId))
                        surfaceIdsList.Add(faceId);
                    else if (Debugger.IsAttached) Debugger.Break();
                }
                _gmshData.SurfaceIds = surfaceIdsList.ToArray();
            }
            // Sweep data
            if (_gmshData.GmshSetupItems != null)
            {
                foreach (var setupItem in _gmshData.GmshSetupItems)
                {
                    if (setupItem is SweepMesh sw)
                    {
                        RenumberSurfaceIds(sw.BlockSourceSurfaceIds, netgenFaceIdGmshFaceId);
                        RenumberSurfaceIds(sw.BlockSideSurfaceIds, netgenFaceIdGmshFaceId);
                        RenumberSurfaceIds(sw.BlockTargetSurfaceIds, netgenFaceIdGmshFaceId);
                        //
                        int edgeId;
                        for (int i = 0; i < sw.LayerGroupEdgeIds.Length; i++)
                        {
                            for (int j = 0; j < sw.LayerGroupEdgeIds[i].Length; j++)
                            {
                                for (int z = 0; z < sw.LayerGroupEdgeIds[i][j].Length; z++)
                                {
                                    if (netgenEdgeIdGmshEdgeId.TryGetValue(sw.LayerGroupEdgeIds[i][j][z], out edgeId))
                                        sw.LayerGroupEdgeIds[i][j][z] = edgeId;
                                    else if (Debugger.IsAttached) Debugger.Break();
                                }
                            }
                        }
                    }
                }
            }
        }
        /// <summary>
        /// Removes the cells a symmetric sweep mirrors instead of meshing them. The piece that is meshed is the volumes
        /// of its blocks - the volume of a block is the one all of its surfaces bound - and the cells of the piece the
        /// sweep leaves to tetrahedra, which are the cells not named as mirrored. A surface a removed cell shares with
        /// a kept one stays, as an outer surface of the piece, and the counts and sizes of what is removed are dropped.
        /// </summary>
        private void RemoveMirroredCells(SweepMesh sweepMesh)
        {
            int[] volumeIds;
            HashSet<int> keptVolumeIds = new HashSet<int>();
            HashSet<int> mirroredPartIds = new HashSet<int>(sweepMesh.SymmetryPartIds.Select(row => row[0]));
            foreach (var entry in GetVolumePartIds())
            {
                if (!mirroredPartIds.Contains(entry.Value)) keptVolumeIds.Add(entry.Key);
            }
            for (int i = 0; i < sweepMesh.BlockSourceSurfaceIds.Length; i++)
            {
                HashSet<int> candidateIds = null;
                foreach (var surfaceId in sweepMesh.BlockSourceSurfaceIds[i].Concat(sweepMesh.BlockSideSurfaceIds[i])
                                                                          .Concat(sweepMesh.BlockTargetSurfaceIds[i]))
                {
                    Gmsh.Model.GetAdjacencies(2, surfaceId, out volumeIds, out _);
                    if (candidateIds == null) candidateIds = new HashSet<int>(volumeIds);
                    else candidateIds.IntersectWith(volumeIds);
                }
                if (candidateIds != null && candidateIds.Count == 1) keptVolumeIds.Add(candidateIds.First());
            }
            Tuple<int, int>[] volumeDimTags;
            Gmsh.Model.GetEntities(out volumeDimTags, 3);
            Tuple<int, int>[] removedDimTags = volumeDimTags.Where(dimTag => !keptVolumeIds.Contains(dimTag.Item2)).ToArray();
            if (keptVolumeIds.Count == 0 || removedDimTags.Length == 0) return;
            //
            Gmsh.Model.OCC.Remove(removedDimTags, true);
            Synchronize();
            //
            Tuple<int, int>[] dimTags;
            Gmsh.Model.GetEntities(out dimTags, 0);
            HashSet<int> pointIds = new HashSet<int>(dimTags.Select(dimTag => dimTag.Item2));
            Gmsh.Model.GetEntities(out dimTags, 1);
            HashSet<int> curveIds = new HashSet<int>(dimTags.Select(dimTag => dimTag.Item2));
            Gmsh.Model.GetEntities(out dimTags, 2);
            HashSet<int> surfaceIds = new HashSet<int>(dimTags.Select(dimTag => dimTag.Item2));
            if (_gmshData.VertexNodeIdMeshSize != null)
                _gmshData.VertexNodeIdMeshSize = _gmshData.VertexNodeIdMeshSize.Where(entry => pointIds.Contains(entry.Key))
                                                                               .ToDictionary(entry => entry.Key,
                                                                                             entry => entry.Value);
            if (_gmshData.EdgeIdNumElements != null)
                _gmshData.EdgeIdNumElements = _gmshData.EdgeIdNumElements.Where(entry => curveIds.Contains(entry.Key))
                                                                         .ToDictionary(entry => entry.Key,
                                                                                       entry => entry.Value);
            if (_gmshData.FixedCountEdgeIds != null)
                _gmshData.FixedCountEdgeIds = new HashSet<int>(_gmshData.FixedCountEdgeIds.Where(curveIds.Contains));
            if (_gmshData.FaceIdNodes != null)
                _gmshData.FaceIdNodes = _gmshData.FaceIdNodes.Where(entry => surfaceIds.Contains(entry.Key))
                                                             .ToDictionary(entry => entry.Key, entry => entry.Value);
            if (_gmshData.TransfiniteFaces != null)
                _gmshData.TransfiniteFaces = _gmshData.TransfiniteFaces
                                                      .Where(face => surfaceIds.Contains(face.FaceId) &&
                                                                     face.SideEdgeIds.All(side => side.All(curveIds.Contains)))
                                                      .ToArray();
            if (_gmshData.SubmapFaces != null)
                _gmshData.SubmapFaces = _gmshData.SubmapFaces.Where(face => surfaceIds.Contains(face.FaceId) &&
                                                                            face.AllEdgeIds.All(curveIds.Contains)).ToArray();
            if (_gmshData.RingFaces != null)
                _gmshData.RingFaces = _gmshData.RingFaces.Where(face => surfaceIds.Contains(face.FaceId) &&
                                                                        face.AllEdgeIds.All(curveIds.Contains)).ToArray();
            if (_gmshData.TubeFaces != null)
                _gmshData.TubeFaces = _gmshData.TubeFaces.Where(face => surfaceIds.Contains(face.FaceId) &&
                                                                        face.AllEdgeIds.All(curveIds.Contains)).ToArray();
            if (_gmshData.CapFaces != null)
                _gmshData.CapFaces = _gmshData.CapFaces.Where(face => surfaceIds.Contains(face.FaceId) &&
                                                                      face.AllEdgeIds.All(curveIds.Contains)).ToArray();
            if (_gmshData.LensFaces != null)
                _gmshData.LensFaces = _gmshData.LensFaces.Where(face => surfaceIds.Contains(face.FaceId) &&
                                                                        face.AllEdgeIds.All(curveIds.Contains)).ToArray();
            //
            _writeOutput?.Invoke("Sweep: the compound is symmetric across " + sweepMesh.SymmetryPlanes.Length +
                                 " plane/s - " + keptVolumeIds.Count + " of its " + volumeDimTags.Length + " cells are " +
                                 "meshed and the mesh is mirrored onto the other " + removedDimTags.Length + ".");
        }
        // A face whose surface, corners or edges gmsh does not have is not on the meshed part. A face two cells share
        // is one surface in gmsh: listed by both cells - a face both blocks beside it are swept from - it is kept once,
        // as the cell listed last gives it, which is the one gmsh was structured by when both were set, since QuadWild
        // refuses two structured faces in one region
        private static TransfiniteFace[] RenumberTransfiniteFaces(TransfiniteFace[] transfiniteFaces,
                                                                  Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                                  Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                                  Dictionary<int, int> netgenFaceIdGmshFaceId)
        {
            int surfaceId;
            Dictionary<int, int> surfaceIdIndex = new Dictionary<int, int>();
            List<TransfiniteFace> renumbered = new List<TransfiniteFace>();
            foreach (var face in transfiniteFaces)
            {
                if (!netgenFaceIdGmshFaceId.TryGetValue(face.FaceId, out surfaceId)) continue;
                //
                int[] cornerIds = new int[face.CornerNodeIds.Length];
                int[][] sideEdgeIds = new int[face.SideEdgeIds.Length][];
                bool mapped = true;
                for (int i = 0; i < cornerIds.Length && mapped; i++)
                    mapped = netgenVertexIdGmshVertexId.TryGetValue(face.CornerNodeIds[i], out cornerIds[i]);
                for (int i = 0; i < sideEdgeIds.Length && mapped; i++)
                {
                    sideEdgeIds[i] = new int[face.SideEdgeIds[i].Length];
                    for (int j = 0; j < sideEdgeIds[i].Length && mapped; j++)
                        mapped = netgenEdgeIdGmshEdgeId.TryGetValue(face.SideEdgeIds[i][j], out sideEdgeIds[i][j]);
                }
                if (!mapped) continue;
                //
                int index;
                TransfiniteFace renumberedFace = new TransfiniteFace(surfaceId, cornerIds, face.CornerAnglesDeg, sideEdgeIds);
                if (surfaceIdIndex.TryGetValue(surfaceId, out index)) renumbered[index] = renumberedFace;
                else
                {
                    surfaceIdIndex.Add(surfaceId, renumbered.Count);
                    renumbered.Add(renumberedFace);
                }
            }
            return renumbered.ToArray();
        }
        // A submapped face whose surface, vertices or edges gmsh does not have is not on the meshed part. A round hole
        // whose edges a fragmentation split goes on as their pieces
        private static SubmapFace[] RenumberSubmapFaces(SubmapFace[] submapFaces,
                                                        Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                        Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                        Dictionary<int, int> netgenFaceIdGmshFaceId,
                                                        Dictionary<int, List<int>> splitEdgeIdPieceIds = null)
        {
            int surfaceId;
            List<SubmapFace> renumbered = new List<SubmapFace>();
            foreach (var face in submapFaces)
            {
                if (!netgenFaceIdGmshFaceId.TryGetValue(face.FaceId, out surfaceId)) continue;
                //
                SubmapFace[] holes = null;
                if (face.HasHoles)
                {
                    holes = new SubmapFace[face.Holes.Length];
                    for (int h = 0; holes != null && h < holes.Length; h++)
                    {
                        holes[h] = RenumberSubmapLoop(face.Holes[h], surfaceId, null, netgenVertexIdGmshVertexId,
                                                      netgenEdgeIdGmshEdgeId);
                        if (holes[h] == null && face.Holes[h].IsRound && splitEdgeIdPieceIds != null)
                            holes[h] = RenumberSplitRoundHole(face.Holes[h], surfaceId, netgenEdgeIdGmshEdgeId,
                                                              splitEdgeIdPieceIds);
                        if (holes[h] == null) holes = null;
                    }
                    if (holes == null) continue;
                }
                SubmapFace renumberedFace = RenumberSubmapLoop(face, surfaceId, holes, netgenVertexIdGmshVertexId,
                                                               netgenEdgeIdGmshEdgeId);
                if (renumberedFace != null) renumbered.Add(renumberedFace);
            }
            return renumbered.ToArray();
        }
        // A loop of a submapped face with gmsh ids, null when gmsh does not have one of its vertices or edges
        private static SubmapFace RenumberSubmapLoop(SubmapFace loop, int surfaceId, SubmapFace[] holes,
                                                     Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                     Dictionary<int, int> netgenEdgeIdGmshEdgeId)
        {
            int[] vertexIds = new int[loop.VertexNodeIds.Length];
            int[] edgeIds = new int[loop.EdgeIds.Length];
            bool mapped = true;
            for (int i = 0; i < vertexIds.Length && mapped; i++)
                mapped = netgenVertexIdGmshVertexId.TryGetValue(loop.VertexNodeIds[i], out vertexIds[i]);
            for (int i = 0; i < edgeIds.Length && mapped; i++)
                mapped = netgenEdgeIdGmshEdgeId.TryGetValue(loop.EdgeIds[i], out edgeIds[i]);
            if (!mapped) return null;
            return new SubmapFace(surfaceId, vertexIds, edgeIds, loop.EdgeDirections, loop.VertexAnglesDeg, loop.EdgeTurns,
                                  holes, loop.IsRound, loop.HasUnequalRoundEdges)
            { HasSearchedTurns = loop.HasSearchedTurns };
        }
        // A round hole whose edges a fragmentation split, of the pieces in the order the loop runs: every vertex of it
        // lies on the circle, at a straight angle, and pieces of unequal length each carry their own number of
        // elements. Null when an edge is lost or the pieces do not close the loop
        private static SubmapFace RenumberSplitRoundHole(SubmapFace hole, int surfaceId,
                                                         Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                         Dictionary<int, List<int>> splitEdgeIdPieceIds)
        {
            int newId;
            List<int> pieces;
            List<int> edgeIds = new List<int>();
            foreach (var edgeId in hole.EdgeIds)
            {
                if (netgenEdgeIdGmshEdgeId.TryGetValue(edgeId, out newId)) edgeIds.Add(newId);
                else if (splitEdgeIdPieceIds.TryGetValue(edgeId, out pieces)) edgeIds.AddRange(pieces);
                else return null;
            }
            int[] loopEdgeIds;
            int[] vertexIds = GetLoopVertexIds(edgeIds.ToArray(), out loopEdgeIds);
            if (vertexIds == null) return null;
            //
            double[] anglesDeg = Enumerable.Repeat(180.0, vertexIds.Length).ToArray();
            double[] lengths = new double[loopEdgeIds.Length];
            for (int k = 0; k < lengths.Length; k++) Gmsh.Model.OCC.GetMass(1, loopEdgeIds[k], out lengths[k]);
            bool unequal = lengths.Max() - lengths.Min() > SubmapFaceDetector.MaxRoundLengthDeviation * lengths.Max();
            return new SubmapFace(surfaceId, vertexIds, loopEdgeIds, new int[loopEdgeIds.Length], anglesDeg, null, null,
                                  true, unequal);
        }
        // A ring face whose surface, vertices or edges gmsh does not have is not on the meshed part. A ring whose
        // edges a fragmentation split goes on as their pieces, with only the totals of its two loops equal
        private static RingFace[] RenumberRingFaces(RingFace[] ringFaces, Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                    Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                    Dictionary<int, int> netgenFaceIdGmshFaceId,
                                                    Dictionary<int, List<int>> splitEdgeIdPieceIds = null)
        {
            int surfaceId;
            List<RingFace> renumbered = new List<RingFace>();
            foreach (var face in ringFaces)
            {
                if (!netgenFaceIdGmshFaceId.TryGetValue(face.FaceId, out surfaceId)) continue;
                //
                int[] outerVertexIds = RenumberIds(face.OuterVertexNodeIds, netgenVertexIdGmshVertexId);
                int[] outerEdgeIds = RenumberIds(face.OuterEdgeIds, netgenEdgeIdGmshEdgeId);
                int[] innerVertexIds = RenumberIds(face.InnerVertexNodeIds, netgenVertexIdGmshVertexId);
                int[] innerEdgeIds = RenumberIds(face.InnerEdgeIds, netgenEdgeIdGmshEdgeId);
                bool paired = face.IsPaired;
                if (splitEdgeIdPieceIds != null && (outerEdgeIds == null || innerEdgeIds == null))
                {
                    paired = false;
                    outerVertexIds = RenumberSplitRingLoop(face.OuterEdgeIds, netgenEdgeIdGmshEdgeId, splitEdgeIdPieceIds,
                                                           out outerEdgeIds);
                    innerVertexIds = RenumberSplitRingLoop(face.InnerEdgeIds, netgenEdgeIdGmshEdgeId, splitEdgeIdPieceIds,
                                                           out innerEdgeIds);
                }
                if (outerVertexIds == null || outerEdgeIds == null || innerVertexIds == null || innerEdgeIds == null) continue;
                renumbered.Add(new RingFace(surfaceId, outerVertexIds, outerEdgeIds, innerVertexIds, innerEdgeIds,
                                            paired, face.MinLoopDistance, face.MeanLoopDistance));
            }
            return renumbered.ToArray();
        }
        // The vertices of a loop of a ring some of whose edges a fragmentation split, with the edges and the pieces in
        // the order the loop runs. Null when an edge is lost or the pieces do not close the loop
        private static int[] RenumberSplitRingLoop(int[] edgeIds, Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                   Dictionary<int, List<int>> splitEdgeIdPieceIds, out int[] loopEdgeIds)
        {
            loopEdgeIds = null;
            int newId;
            List<int> pieces;
            List<int> newEdgeIds = new List<int>();
            foreach (var edgeId in edgeIds)
            {
                if (netgenEdgeIdGmshEdgeId.TryGetValue(edgeId, out newId)) newEdgeIds.Add(newId);
                else if (splitEdgeIdPieceIds.TryGetValue(edgeId, out pieces)) newEdgeIds.AddRange(pieces);
                else return null;
            }
            return GetLoopVertexIds(newEdgeIds.ToArray(), out loopEdgeIds);
        }
        // A tube face whose surface, vertices or edges gmsh does not have is not on the meshed part
        private static TubeFace[] RenumberTubeFaces(TubeFace[] tubeFaces, Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                    Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                    Dictionary<int, int> netgenFaceIdGmshFaceId)
        {
            int surfaceId;
            int seamEdgeId;
            List<TubeFace> renumbered = new List<TubeFace>();
            foreach (var face in tubeFaces)
            {
                if (!netgenFaceIdGmshFaceId.TryGetValue(face.FaceId, out surfaceId) ||
                    !netgenEdgeIdGmshEdgeId.TryGetValue(face.SeamEdgeId, out seamEdgeId)) continue;
                //
                int[] firstVertexIds = RenumberIds(face.FirstRimVertexNodeIds, netgenVertexIdGmshVertexId);
                int[] firstEdgeIds = RenumberIds(face.FirstRimEdgeIds, netgenEdgeIdGmshEdgeId);
                int[] secondVertexIds = RenumberIds(face.SecondRimVertexNodeIds, netgenVertexIdGmshVertexId);
                int[] secondEdgeIds = RenumberIds(face.SecondRimEdgeIds, netgenEdgeIdGmshEdgeId);
                if (firstVertexIds == null || firstEdgeIds == null || secondVertexIds == null || secondEdgeIds == null) continue;
                renumbered.Add(new TubeFace(surfaceId, seamEdgeId, firstVertexIds, firstEdgeIds, secondVertexIds,
                                            secondEdgeIds, face.IsPaired));
            }
            return renumbered.ToArray();
        }
        // A cap face whose surface, vertices or edges gmsh does not have is not on the meshed part
        private static CapFace[] RenumberCapFaces(CapFace[] capFaces, Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                  Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                  Dictionary<int, int> netgenFaceIdGmshFaceId)
        {
            int surfaceId;
            int seamEdgeId;
            List<CapFace> renumbered = new List<CapFace>();
            foreach (var face in capFaces)
            {
                if (!netgenFaceIdGmshFaceId.TryGetValue(face.FaceId, out surfaceId) ||
                    !netgenEdgeIdGmshEdgeId.TryGetValue(face.SeamEdgeId, out seamEdgeId)) continue;
                //
                int[] rimVertexIds = RenumberIds(face.RimVertexNodeIds, netgenVertexIdGmshVertexId);
                int[] rimEdgeIds = RenumberIds(face.RimEdgeIds, netgenEdgeIdGmshEdgeId);
                int[] poleVertexIds = RenumberIds(face.PoleVertexNodeIds, netgenVertexIdGmshVertexId);
                if (rimVertexIds == null || rimEdgeIds == null || poleVertexIds == null) continue;
                renumbered.Add(new CapFace(surfaceId, seamEdgeId, rimVertexIds, rimEdgeIds, poleVertexIds));
            }
            return renumbered.ToArray();
        }
        // A lens face whose surface, vertices or edges gmsh does not have is not on the meshed part
        private static LensFace[] RenumberLensFaces(LensFace[] lensFaces,
                                                    Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                    Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                    Dictionary<int, int> netgenFaceIdGmshFaceId)
        {
            int surfaceId;
            List<LensFace> renumbered = new List<LensFace>();
            foreach (var face in lensFaces)
            {
                if (!netgenFaceIdGmshFaceId.TryGetValue(face.FaceId, out surfaceId)) continue;
                //
                int[] vertexIds = RenumberIds(face.VertexNodeIds, netgenVertexIdGmshVertexId);
                int[] edgeIds = RenumberIds(face.EdgeIds, netgenEdgeIdGmshEdgeId);
                if (vertexIds == null || edgeIds == null) continue;
                renumbered.Add(new LensFace(surfaceId, vertexIds, edgeIds, face.CornerIndices.ToArray(),
                                            face.ReentrantIndices.ToArray()));
            }
            return renumbered.ToArray();
        }
        // The ids by the map, null when the map does not have one of them
        private static PatchFace[] RenumberPatchFaces(PatchFace[] patchFaces,
                                                      Dictionary<int, int> netgenVertexIdGmshVertexId,
                                                      Dictionary<int, int> netgenEdgeIdGmshEdgeId,
                                                      Dictionary<int, int> netgenFaceIdGmshFaceId)
        {
            int surfaceId;
            List<PatchFace> renumbered = new List<PatchFace>();
            foreach (var face in patchFaces)
            {
                if (!netgenFaceIdGmshFaceId.TryGetValue(face.FaceId, out surfaceId)) continue;
                int[][] edgeIds = face.LoopEdgeIds.Select(ids => RenumberIds(ids, netgenEdgeIdGmshEdgeId)).ToArray();
                int[][] vertexIds = face.LoopVertexIds.Select(ids => RenumberIds(ids, netgenVertexIdGmshVertexId))
                                                      .ToArray();
                if (edgeIds.Any(ids => ids == null) || vertexIds.Any(ids => ids == null)) continue;
                renumbered.Add(face.WithIds(surfaceId, edgeIds, vertexIds));
            }
            return renumbered.ToArray();
        }
        private static int[] RenumberIds(int[] ids, Dictionary<int, int> idMap)
        {
            int[] renumbered = new int[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                if (!idMap.TryGetValue(ids[i], out renumbered[i])) return null;
            }
            return renumbered;
        }
        private static void RenumberSurfaceIds(int[][] surfaceIds, Dictionary<int, int> netgenFaceIdGmshFaceId)
        {
            if (surfaceIds == null) return;
            //
            int faceId;
            for (int i = 0; i < surfaceIds.Length; i++)
            {
                for (int j = 0; j < surfaceIds[i].Length; j++)
                {
                    if (netgenFaceIdGmshFaceId.TryGetValue(surfaceIds[i][j], out faceId)) surfaceIds[i][j] = faceId;
                    else if (Debugger.IsAttached) Debugger.Break();
                }
            }
        }
        private void PrepareData(GmshSetupItem gmshSetupItem)
        {
            // Gather sweep edge ids by layer
            _gmshData.EdgeIdsBySweepLayer = null;
            if (gmshSetupItem is SweepMesh sm)
            {
                List<HashSet<int>> rings = new List<HashSet<int>>();
                for (int i = 0; i < sm.LayerGroupEdgeIds.Length; i++)
                {
                    HashSet<int> ring = new HashSet<int>();
                    for (int j = 0; j < sm.LayerGroupEdgeIds[i].Length; j++) ring.UnionWith(sm.LayerGroupEdgeIds[i][j]);
                    rings.Add(ring);
                }
                // Rings of two blocks that share a direction edge - the wall the blocks have in common -
                // are the same sweep lines, so they are one ring and get one layer count
                MergeOverlappingRings(rings);
                _gmshData.EdgeIdsBySweepLayer = rings.ToArray();
            }
        }
        private static void MergeOverlappingRings(List<HashSet<int>> rings)
        {
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int i = 0; i < rings.Count && !merged; i++)
                {
                    for (int j = i + 1; j < rings.Count; j++)
                    {
                        if (!rings[i].Overlaps(rings[j])) continue;
                        //
                        rings[i].UnionWith(rings[j]);
                        rings.RemoveAt(j);
                        merged = true;
                        break;
                    }
                }
            }
        }
        private Dictionary<int, int> RenumberVertices()
        {
            // Vertices                                                                                                             
            double[] coor;
            Tuple<int, int>[] pointDimTags;
            Gmsh.Model.GetEntities(out pointDimTags, 0);
            Dictionary<int, double[]> pointIdCoor = new Dictionary<int, double[]>();
            foreach (var item in pointDimTags)
            {
                Gmsh.Model.GetValue(item.Item1, item.Item2, new double[3], out coor);
                pointIdCoor.Add(item.Item2, coor);
            }
            int minId;
            double minDistance;
            double dx;
            double dy;
            double dz;
            double[] coorN;
            double[] coorG;
            Dictionary<int, int> netgenVertexIdGmshVertexId = new Dictionary<int, int>();
            foreach (var netGenEntry in _gmshData.VertexNodes)
            {
                minId = -1;
                minDistance = double.MaxValue;
                coorN = netGenEntry.Value.Coor;
                foreach (var gmshEntry in pointIdCoor)
                {
                    coorG = gmshEntry.Value;
                    dx = Math.Abs(coorN[0] - coorG[0]);
                    if (dx <= minDistance)
                    {
                        dy = Math.Abs(coorN[1] - coorG[1]);
                        if (dy <= minDistance)
                        {
                            dz = Math.Abs(coorN[2] - coorG[2]);
                            if (dz <= minDistance)
                            {
                                minDistance = Math.Pow(dx, 2) + Math.Pow(dy, 2) + Math.Pow(dz, 2);
                                minId = gmshEntry.Key;
                                if (minDistance == 0) break;
                            }
                        }
                    }
                }
                //
                netgenVertexIdGmshVertexId.Add(netGenEntry.Key, minId);
            }
            //
            return netgenVertexIdGmshVertexId;
        }
        private Dictionary<int, int> RenumberEdges(Dictionary<int, int> netgenVertexIdGmshVertexId)
        {
            // Edges                                                                                                                
            int[] vertexIds;
            CompareIntArray comparer = new CompareIntArray();
            List<GmshIdLocation> edgeIdDataList;
            Dictionary<int[], List<GmshIdLocation>> edgeVertexNodeIdsEdgeId =
                new Dictionary<int[], List<GmshIdLocation>>(comparer);
            // Renumber edge vertex node ids as keys
            foreach (var entry in _gmshData.EdgeVertexNodeIdsEdgeId)
            {
                vertexIds = new int[entry.Key.Length];
                for (int i = 0; i < vertexIds.Length; i++) vertexIds[i] = netgenVertexIdGmshVertexId[entry.Key[i]];
                Array.Sort(vertexIds);
                //
                if (edgeVertexNodeIdsEdgeId.TryGetValue(vertexIds, out edgeIdDataList)) edgeIdDataList.AddRange(entry.Value);
                else edgeVertexNodeIdsEdgeId.Add(vertexIds, entry.Value.ToList());  // create a copy to ba able to AddRange later
            }
            _gmshData.EdgeVertexNodeIdsEdgeId = edgeVertexNodeIdsEdgeId;
            // Edges - prepare a map of netgen edge id -> gmsh edge id                      
            int edgeId;
            int netgenEdgeId = -1;
            int gmshEdgeId = -1;
            double min;
            double d2;
            double x;
            double y;
            double z;
            double[] center;
            BoundingBox bb = new BoundingBox();
            Vec3D xyz;
            Vec3D cog;
            GmshIdLocation edgeIdData;
            List<GmshIdLocation> idLocationList;
            Tuple<int, int>[] dimTags;
            Gmsh.Model.GetEntities(out dimTags, 1);
            // Prepare Gmsh edge data by vertex ids
            Dictionary<int[], List<GmshIdLocation>> gmshEdgeVertexNodeIdsEdgeId =
                new Dictionary<int[], List<GmshIdLocation>>(comparer);
            foreach (var entry in dimTags)
            {
                edgeId = entry.Item2;
                Gmsh.Model.GetAdjacencies(1, edgeId, out _, out vertexIds);
                Array.Sort(vertexIds);
                //
                if (_isOCC) Gmsh.Model.OCC.GetCenterOfMass(1, edgeId, out x, out y, out z);
                else
                {
                    Gmsh.Model.GetBoundingBox(1, edgeId, out bb.MinX, out bb.MinY, out bb.MinZ,
                                              out bb.MaxX, out bb.MaxY, out bb.MaxZ);
                    center = bb.GetCenter();
                    x = center[0];
                    y = center[1];
                    z = center[2];
                }
                xyz = new Vec3D(x, y, z);
                //
                edgeIdData = new GmshIdLocation() { Id = edgeId, Location = xyz.Coor };
                if (gmshEdgeVertexNodeIdsEdgeId.TryGetValue(vertexIds, out edgeIdDataList)) edgeIdDataList.Add(edgeIdData);
                else gmshEdgeVertexNodeIdsEdgeId.Add(vertexIds, new List<GmshIdLocation>() { edgeIdData });
            }
            // Renumber edge ids
            Dictionary<int, int> netgenEdgeIdGmshEdgeId = new Dictionary<int, int>();
            foreach (var entry in _gmshData.EdgeVertexNodeIdsEdgeId)
            {
                vertexIds = entry.Key;
                //
                foreach (var edgeDataEntry in entry.Value)
                {
                    netgenEdgeId = edgeDataEntry.Id;
                    xyz = new Vec3D(edgeDataEntry.Location);
                    //
                    if (gmshEdgeVertexNodeIdsEdgeId.TryGetValue(vertexIds, out idLocationList))
                    {
                        if (idLocationList.Count() == 1) gmshEdgeId = idLocationList[0].Id;
                        else
                        {
                            min = double.MaxValue;
                            foreach (var idLocation in idLocationList)
                            {
                                cog = new Vec3D(idLocation.Location);
                                d2 = (cog - xyz).Len2;
                                if (d2 < min)
                                {
                                    min = d2;
                                    gmshEdgeId = idLocation.Id;
                                }
                            }
                        }
                        //
                        netgenEdgeIdGmshEdgeId[netgenEdgeId] = gmshEdgeId;
                    }
                }
            }
            return netgenEdgeIdGmshEdgeId;
        }
        private Dictionary<int, int> RenumberFaces(Dictionary<int, int> netgenVertexIdGmshVertexId)
        {
            // Faces                                                                                                                
            int[] vertexIds;
            CompareIntArray comparer = new CompareIntArray();
            List<GmshIdLocation> faceIdDataList;
            Dictionary<int[], List<GmshIdLocation>> faceVertexNodeIdsFaceId =
                new Dictionary<int[], List<GmshIdLocation>>(comparer);
            // Renumber face vertex node ids as keys
            foreach (var entry in _gmshData.FaceVertexNodeIdsFaceId)
            {
                vertexIds = new int[entry.Key.Length];
                for (int i = 0; i < vertexIds.Length; i++) vertexIds[i] = netgenVertexIdGmshVertexId[entry.Key[i]];
                Array.Sort(vertexIds);
                //
                if (faceVertexNodeIdsFaceId.TryGetValue(vertexIds, out faceIdDataList)) faceIdDataList.AddRange(entry.Value);
                else faceVertexNodeIdsFaceId.Add(vertexIds, entry.Value.ToList());  // create a copy to ba able to AddRange later
            }
            _gmshData.FaceVertexNodeIdsFaceId = faceVertexNodeIdsFaceId;
            // Vertices - prepare a map of netgen edge id -> gmsh edge id                      
            int faceId;
            int netgenFaceId = -1;
            int gmshFaceId = -1;
            int[] edgeIds;
            HashSet<int> faceVertexIds;
            double d2;
            double x;
            double y;
            double z;
            double size;
            double[] center;
            BoundingBox bb = new BoundingBox();
            Vec3D xyz;
            Vec3D cog;
            GmshIdLocation faceIdData;
            List<GmshIdLocation> idLocationList;
            Tuple<int, int>[] dimTags;
            Gmsh.Model.GetEntities(out dimTags, 2);
            // Prepare Gmsh edge data by vertex ids
            Dictionary<int[], List<GmshIdLocation>> gmshFaceVertexNodeIdsFaceId =
                new Dictionary<int[], List<GmshIdLocation>>(comparer);
            foreach (var entry in dimTags)
            {
                faceId = entry.Item2;
                faceVertexIds = new HashSet<int>();
                Gmsh.Model.GetAdjacencies(2, faceId, out _, out edgeIds);
                for (int i = 0; i < edgeIds.Length; i++)
                {
                    Gmsh.Model.GetAdjacencies(1, edgeIds[i], out _, out vertexIds);
                    faceVertexIds.UnionWith(vertexIds);
                }
                vertexIds = faceVertexIds.ToArray();
                Array.Sort(vertexIds);
                //
                if (_isOCC) Gmsh.Model.OCC.GetCenterOfMass(2, faceId, out x, out y, out z);
                else
                {
                    Gmsh.Model.GetBoundingBox(2, faceId, out bb.MinX, out bb.MinY, out bb.MinZ,
                                              out bb.MaxX, out bb.MaxY, out bb.MaxZ);
                    center = bb.GetCenter();
                    x = center[0];
                    y = center[1];
                    z = center[2];
                }
                xyz = new Vec3D(x, y, z);
                //
                if (_isOCC) Gmsh.Model.OCC.GetMass(2, faceId, out size);
                else size = -1;
                //
                faceIdData = new GmshIdLocation();
                faceIdData.Id = faceId;
                faceIdData.Size = size;
                faceIdData .Location = xyz.Coor;
                //
                if (gmshFaceVertexNodeIdsFaceId.TryGetValue(vertexIds, out faceIdDataList)) faceIdDataList.Add(faceIdData);
                else gmshFaceVertexNodeIdsFaceId.Add(vertexIds, new List<GmshIdLocation>() { faceIdData });
            }
            // Renumber face ids based on the most simillar of two criteria
            int count;
            int[] locationIdDiff;
            int[] sizeIdDiff;
            double[] locationDiff;
            double[] sizeDiff;
            Dictionary<int, int> netgenFaceIdGmshFaceId = new Dictionary<int, int>();
            foreach (var entry in _gmshData.FaceVertexNodeIdsFaceId)
            {
                vertexIds = entry.Key;
                //
                foreach (var faceDataEntry in entry.Value)
                {
                    netgenFaceId = faceDataEntry.Id;
                    xyz = new Vec3D(faceDataEntry.Location);
                    //
                    if (gmshFaceVertexNodeIdsFaceId.TryGetValue(vertexIds, out idLocationList))
                    {
                        if (idLocationList.Count() == 1) gmshFaceId = idLocationList[0].Id;
                        else
                        {
                            locationIdDiff = new int[idLocationList.Count()];
                            sizeIdDiff = new int[idLocationList.Count()];
                            locationDiff = new double[idLocationList.Count()];
                            sizeDiff = new double[idLocationList.Count()];
                            // Collect all differences
                            count = 0;
                            foreach (var idLocation in idLocationList)
                            {
                                cog = new Vec3D(idLocation.Location);
                                d2 = (cog - xyz).Len2;
                                locationIdDiff[count] = idLocation.Id;
                                locationDiff[count] = d2;
                                //
                                d2 = Math.Abs(faceDataEntry.Size - idLocation.Size);
                                sizeIdDiff[count] = idLocation.Id;
                                sizeDiff[count] = d2;
                                //
                                count++;
                            }
                            // Sort differences
                            Array.Sort(locationDiff, locationIdDiff);
                            Array.Sort(sizeDiff, sizeIdDiff);
                            // If different surfaces are found select by the smallest normalized criteria. Faces of
                            // the same size - the two halves of a cylinder split by its seam, or two mirror images -
                            // leave the size criterion nothing to decide between them: the sort puts either first,
                            // and its normalized difference of zero would beat any location. The location decides
                            // among the faces sharing the best size then
                            double sizeTolerance = 1E-6 * Math.Max(Math.Abs(faceDataEntry.Size), 1E-30);
                            HashSet<int> bestSizeIds = new HashSet<int>();
                            for (int i = 0; i < sizeDiff.Length; i++)
                            {
                                if (sizeDiff[i] - sizeDiff[0] <= sizeTolerance) bestSizeIds.Add(sizeIdDiff[i]);
                            }
                            if (bestSizeIds.Count > 1)
                                gmshFaceId = locationIdDiff.First(id => bestSizeIds.Contains(id));
                            else if (locationIdDiff[0] != sizeIdDiff[0])
                            {
                                // Normalize differences
                                for (int i = 0; i < locationDiff.Length; i++)
                                {
                                    locationDiff[i] /= locationDiff[locationDiff.Length - 1];
                                    sizeDiff[i] /= sizeDiff[locationIdDiff.Length - 1];
                                }
                                //
                                if (locationDiff[0] < sizeDiff[0]) gmshFaceId = locationIdDiff[0];
                                else gmshFaceId = sizeIdDiff[0];
                            }
                            else gmshFaceId = locationIdDiff[0];
                        }
                        //
                        netgenFaceIdGmshFaceId[netgenFaceId] = gmshFaceId;
                    }
                }
            }
            // The OCC import embeds an edge or a point inside a face in its surface, and gmsh does not count it among
            // the edges round the surface: a face left over is the surface of its area, not yet taken, whose vertices
            // are some of its own, the nearest by location
            HashSet<int> takenGmshFaceIds = new HashSet<int>(netgenFaceIdGmshFaceId.Values);
            foreach (var entry in _gmshData.FaceVertexNodeIdsFaceId)
            {
                HashSet<int> netgenVertexIds = new HashSet<int>(entry.Key);
                foreach (var faceDataEntry in entry.Value)
                {
                    if (netgenFaceIdGmshFaceId.ContainsKey(faceDataEntry.Id)) continue;
                    xyz = new Vec3D(faceDataEntry.Location);
                    double areaTolerance = _embeddedFaceAreaTolerance * Math.Abs(faceDataEntry.Size);
                    double minDistance = double.MaxValue;
                    gmshFaceId = -1;
                    foreach (var gmshEntry in gmshFaceVertexNodeIdsFaceId)
                    {
                        if (gmshEntry.Key.Length >= entry.Key.Length || !gmshEntry.Key.All(netgenVertexIds.Contains))
                            continue;
                        foreach (var idLocation in gmshEntry.Value)
                        {
                            if (takenGmshFaceIds.Contains(idLocation.Id) ||
                                !(Math.Abs(idLocation.Size - faceDataEntry.Size) <= areaTolerance)) continue;
                            d2 = (new Vec3D(idLocation.Location) - xyz).Len2;
                            if (d2 < minDistance)
                            {
                                minDistance = d2;
                                gmshFaceId = idLocation.Id;
                            }
                        }
                    }
                    if (gmshFaceId < 0) continue;
                    netgenFaceIdGmshFaceId[faceDataEntry.Id] = gmshFaceId;
                    takenGmshFaceIds.Add(gmshFaceId);
                }
            }
            return netgenFaceIdGmshFaceId;
        }
        private void Synchronize()
        {
            if (_isOCC) Gmsh.Model.OCC.Synchronize();
            else Gmsh.Model.Geo.Synchronize();
            GmshSubmapMesher.ForgetEdgeDistances();
        }
        private void WriteLog()
        {
            if (Gmsh.IsInitialized() == 1)
            {
                string[] loggerLines = Gmsh.Logger.Get();
                if (loggerLines != null && loggerLines.Length > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = _currentLogLine; i < loggerLines.Length; i++)
                    {
                        if (IsEntityProgressLine(loggerLines[i])) continue;
                        sb.AppendLine(NameGmshEntities(loggerLines[i]));
                    }
                    //
                    _currentLogLine = loggerLines.Length;
                    //
                    if (sb.Length > 0) _writeOutput?.Invoke(sb.ToString());
                }
            }
        }
        /// <summary>
        /// One line per curve, surface or volume as the mesher walks them. They say nothing a reader acts
        /// on and there are thousands of them on a compound, which is enough to push everything the sweep
        /// reports about itself out of the output window before the run ends.
        /// </summary>
        private static bool IsEntityProgressLine(string line)
        {
            return _entityProgress.IsMatch(line);
        }
        /// <summary>
        /// Writes a gmsh entity in a message the way the interface names it - "Surface 5 of Solid_part-50"
        /// rather than the tag gmsh gave the imported geometry, which is a number the reader cannot look up
        /// anywhere. An entity the renumbering did not map is left as gmsh wrote it.
        /// </summary>
        private string NameGmshEntities(string line)
        {
            if (_gmshSurfaceIdTopologyId.Count == 0 && _gmshCurveIdTopologyId.Count == 0 &&
                _gmshPointIdTopologyId.Count == 0) return line;
            //
            return _entityReference.Replace(line, match =>
            {
                string word = match.Groups[1].Value;
                int gmshId;
                if (!int.TryParse(match.Groups[2].Value, out gmshId)) return match.Value;
                //
                Dictionary<int, int> map;
                string lower = word.ToLowerInvariant();
                if (lower == "surface") map = _gmshSurfaceIdTopologyId;
                else if (lower == "curve" || lower == "edge") map = _gmshCurveIdTopologyId;
                else map = _gmshPointIdTopologyId;
                //
                int topologyId;
                if (!map.TryGetValue(gmshId, out topologyId)) return match.Value;
                //
                return GetTopologyName(word, topologyId);
            });
        }
        /// <summary>
        /// The name the interface gives the entity of the topology id: the word, its one-based id and its part.
        /// </summary>
        private string GetTopologyName(string word, int topologyId)
        {
            string partName = null;
            int partId = FeMesh.GetPartIdFromGmshTopologyId(topologyId);
            if (_gmshData.PartIdPartName != null) _gmshData.PartIdPartName.TryGetValue(partId, out partName);
            if (partName == null) partName = "part " + partId;
            //
            return word + " " + (FeMesh.GetItemIdFromGmshTopologyId(topologyId) + 1) + " of " + partName;
        }
        private static Dictionary<int, int> InvertRenumbering(Dictionary<int, int> topologyIdGmshId)
        {
            // Two sub-parts share the face between them, so one gmsh entity can stand for several of the
            // model's; the lowest is kept, which makes the name the same from one run to the next
            Dictionary<int, int> gmshIdTopologyId = new Dictionary<int, int>();
            foreach (var entry in topologyIdGmshId)
            {
                int topologyId;
                if (gmshIdTopologyId.TryGetValue(entry.Value, out topologyId) && topologyId <= entry.Key) continue;
                gmshIdTopologyId[entry.Value] = entry.Key;
            }
            return gmshIdTopologyId;
        }
        /// <summary>
        /// The names of the entities a fragmentation kept, under the tags it gave them. A split edge or vertex
        /// is no entity of the model any more and is left without a name.
        /// </summary>
        private static Dictionary<int, int> RemapEntityNames(Dictionary<int, int> gmshIdTopologyId,
                                                             Dictionary<int, int> oldIdNewId)
        {
            int topologyId;
            Dictionary<int, int> newGmshIdTopologyId = new Dictionary<int, int>();
            foreach (var entry in oldIdNewId)
            {
                if (gmshIdTopologyId.TryGetValue(entry.Key, out topologyId)) newGmshIdTopologyId[entry.Value] = topologyId;
            }
            return newGmshIdTopologyId;
        }
    }
}
