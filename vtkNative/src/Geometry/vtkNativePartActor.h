// PrePoMax - Copyright (C) 2016-2026 Matej Borovinsek
//
// An actor as vtkMaxActor draws it, in any layer: the surface cells PrePoMax extracted, triangulated with smooth
// point normals, the element edges and the model edges as their own actors, the colors and the visibility rules of
// the edges mode; or the nodes of a geometry as vertices; or the output of a symbol pipeline. Port of vtkMaxActor
// (CreatePolyFromData, CreateNodalActor, AddCellDataToPoly, UpdateColor) and of the ApplyEdgeVisibility* and
// ApplySelectionFormattingToActor methods of vtkControl.
#pragma once

#include "vtkNative.h"

#include <vtkActor.h>
#include <vtkAlgorithmOutput.h>
#include <vtkCellLocator.h>
#include <vtkFloatArray.h>
#include <vtkLookupTable.h>
#include <vtkPlane.h>
#include <vtkTransform.h>
#include <vtkPolyData.h>
#include <vtkUnstructuredGrid.h>
#include <vtkRenderer.h>
#include <vtkSmartPointer.h>

#include <array>
#include <cstdint>
#include <string>
#include <vector>

namespace vtkn
{
    // The colors vtkControl formats the selection layer with
    struct HighlightColors
    {
        double Primary[3] = { 30 / 255.0, 144 / 255.0, 1 };
        double Secondary[3] = { 1, 0, 0 };
    };

    class PartActor
    {
    public:
        PartActor(const vtkn_part_style& style, const vtkn_mesh& geometry, const vtkn_mesh* modelEdges,
                  const vtkn_mesh* modelEdgesToDraw);
        // An actor drawing a poly data or the output of a pipeline, as vtkMaxActor(data, mapper)
        PartActor(const vtkn_part_style& style, vtkPolyData* polyData);
        PartActor(const vtkn_part_style& style, vtkAlgorithmOutput* output);
        // A transformed copy, as vtkMaxActor(actor) followed by TransformMaxActor: its own transformed data, the
        // properties of the source, not picked
        PartActor(const PartActor& source, vtkTransform* transform);
        // A section actor: its faces, element edges and outline, and the result extremes of the part it cuts
        PartActor(const vtkn_part_style& style, vtkPolyData* faces, vtkPolyData* elementEdges,
                  vtkPolyData* modelEdges, const PartActor& part);

        ~PartActor();

        void AddTo(vtkRenderer* renderer);
        void RemoveFrom(vtkRenderer* renderer);
        void SetGlobalLighting(double ambient, double diffuse);
        void ApplyEdgesVisibility(vtkn_edges_visibility edgesVisibility);
        // ApplyEdgeVisibilityAndBackfaceCullingToActor and ...ToActorEdges for the given layer
        void ApplyEdgesVisibility(vtkn_edges_visibility edgesVisibility, vtkn_layer layer, bool sectionViewActive);
        void ApplySelectionFormatting(const HighlightColors& colors);
        // How much smaller a selected node dot is drawn, to leave room for its halo within its size
        static constexpr float SelectionNodeHaloSize = 2;

        vtkActor* GetGeometry() { return Geometry; }
        vtkActor* GetElementEdges() { return ElementEdges; }
        vtkActor* GetModelEdges() { return ModelEdges; }
        vtkActor* GetSectionViewHatch() { return SectionViewHatch; }
        // The input of the geometry mapper
        vtkPolyData* GetPolyData();
        // The model edges a part is highlighted by: the ones it owns, also when it draws fewer
        vtkPolyData* GetModelEdgesForHighlight();
        bool Owns(vtkProp* prop) const;
        // The locator of the surface cells, whose global ids are the element ids; null for a part that cannot be
        // picked, as vtkMaxActor.CellLocator
        vtkCellLocator* GetCellLocator() { return CellLocator; }
        // GetPickPoint picks every part opaque; UpdateColor puts the opacity back
        void SetPickOpacity();
        void UpdateColor();
        void DrawPointsAsFlatRoundDots();
        void SetColor(const double* rgba)
        {
            for (int i = 0; i < 4; i++) Style.color[i] = rgba[i];
            UpdateColor();
        }

        const vtkn_part_style& GetStyle() const { return Style; }
        vtkn_layer GetLayer() const { return static_cast<vtkn_layer>(Style.layer); }
        bool IsAPart() const { return Style.is_a_part != 0; }
        bool IsVisible() const { return Style.visible != 0; }
        // vtkMaxActor.VtkMaxActorVisible
        void SetVisible(bool visible);
        const std::string& GetParentName() const { return ParentName; }
        void SetParentName(const std::string& parentName) { ParentName = parentName; }
        // Results (G3): the point values and extreme nodes, the cell values with their color table, the coloring by
        // the lookup table of the results
        void SetPointScalars(const float* values, int count, const vtkn_extreme_nodes* extremes);
        bool HasExtremes() const { return HasExtremeNodes; }
        const vtkn_extreme_nodes& GetExtremes() const { return Extremes; }
        bool HasPointScalars() const { return PointScalars != nullptr; }
        void SetCellColors(const float* values, int count, const double* rgb, int rgbCount);
        bool GetColorContours() const { return Style.color_contours != 0; }
        void SetColorContours(bool colorContours) { Style.color_contours = colorContours ? 1 : 0; }
        // The part of UpdateScalarFormatting for one actor: the scalars are shown with color contours, else hidden
        void ApplyScalarVisibility();
        void SetResultLookupTable(vtkLookupTable* lookupTable, const double range[2]);
        // Section view (G4)
        void AddClippingPlane(vtkPlane* plane);
        void RemoveAllClippingPlanes();
        void SetSectionViewData(vtkUnstructuredGrid* volumeGrid, const double* sectionColor, int hatchIndex,
                                bool hasVolumeCells);
        vtkUnstructuredGrid* GetVolumeGrid() { return VolumeGrid; }
        const double* GetSectionColor() const { return SectionColor; }
        int GetHatchIndex() const { return HatchIndex; }
        bool GetHasVolumeCells() const { return HasVolumeCells; }
        void SetSectionViewHatch(vtkPolyData* hatch, vtkRenderer* renderer);
        // Animation (G5): the frames of InitializeAnimation and the frame shown
        void AddAnimationFrame(const float* coordinates, int pointCount, const float* values, int valueCount,
                               const vtkn_extreme_nodes* extremes, const float* modelEdgeCoordinates,
                               int modelEdgePointCount);
        bool IsAnimated() const { return !AnimationFrames.empty(); }
        void SetAnimationFrame(int frameNumber);
        // A frame between two frames, weighted toward the next one
        void SetAnimationFrame(int frameNumber, int nextFrameNumber, double weight);
        // SetExplodedViewActorPosition
        void SetPosition(const double position[3]);
        // The points of a symbol, which SetPoints moves instead of the glyphs it draws
        void SetSymbolInput(vtkPolyData* input) { SymbolInput = input; }
        bool IsSymbol() const { return SymbolInput != nullptr; }
        // The highlight of a whole part glows only when the part is small, not around each of its small edges
        void SetIsPartHighlight(bool isPartHighlight) { PartHighlight = isPartHighlight; }
        bool IsPartHighlight() const { return PartHighlight; }
        // UpdateMeasurementActor: the points move and the cells stay; normals (or null) move with a symbol
        void SetPoints(const double* coordinates, int count, const double* normals);
        bool GetGeometryHiddenBySectionView() const { return GeometryHiddenBySectionView; }
        void SetGeometryHiddenBySectionView(bool hidden) { GeometryHiddenBySectionView = hidden; }
        // A surface drawn on the parts leaves its mesh lines to the parts, which draw theirs over every face
        void SetElementEdgesDrawnByParts(bool drawnByParts) { ElementEdgesDrawnByParts = drawnByParts; }
        // A part of the base layer with element edges draws the nodes of its surface as dots, applied with the edges
        void SetNodesVisible(bool nodesVisible) { NodesVisible = nodesVisible; }
        // The element-wise section view draws the faces of the remaining elements of a part, whose vertices are its
        // nodes, so they draw the nodes as the part would
        void SetDrawsNodesOfPart(bool drawsNodesOfPart) { DrawsNodesOfPart = drawsNodesOfPart; }
        // The cut of a volume grid meets the clipped part surface at other vertices, which leaves a crack of pixels
        // between them, so without edges its outline is drawn as the section itself
        void SetOutlineFillsSectionCrack(bool fills) { OutlineFillsSectionCrack = fills; }
        // An actor that is cleared and added again as it was is not built again (View::AddActor). The key of what
        // it was built from, with none of zeros
        typedef std::array<std::uint64_t, 2> SourceKey;
        const SourceKey& GetSourceKey() const { return Source; }
        void SetSourceKey(const SourceKey& key) { Source = key; }
        bool HasSourceKey() const { return Source[0] != 0 || Source[1] != 0; }
        // Whether nothing changed what the actor draws since it was marked: every such change goes through a setter
        // of VTK, which modifies its object only when the value changes. Marked once it is added to a view
        void MarkAsAdded();
        bool IsAsAdded();
        bool IsEdgesVisibilityApplied(vtkn_edges_visibility edgesVisibility, bool sectionViewActive,
                                      bool elementEdgesDrawnByParts) const
        {
            return AppliedEdgesVisibility == edgesVisibility && AppliedSectionViewActive == sectionViewActive &&
                   ElementEdgesDrawnByParts == elementEdgesDrawnByParts;
        }

    private:
        void CreateFromMesh(const vtkn_mesh& geometry, const vtkn_mesh* modelEdges, const vtkn_mesh* modelEdgesToDraw);
        void CreateNodal(const vtkn_mesh& geometry);
        void CreateFromMapper(vtkMapper* mapper);
        void ApplyStyleSizes();
        void ApplyNodesVisibility(vtkn_layer layer);
        bool IsOutlineFillingSectionCrack() const;
        void FormatModelEdges();
        void CullBackNodes(bool cull);
        void FlattenNodeDots(bool flatten);
        // The direction from the model to the camera of the renderer the actor is in
        std::array<float, 3> TowardCamera() const;
        vtkMTimeType GetDrawnTime();

        static constexpr float NodeDotSize = 3;
        static constexpr float SelectionLineWidth = 2;
        static constexpr double SelectionTintOpacity = 0.45;
        static constexpr const char* PointNormalsName = "Normals";

        vtkn_part_style Style;
        std::string ParentName;
        std::vector<int> SourceCells;
        vtkSmartPointer<vtkFloatArray> PointScalars;
        vtkSmartPointer<vtkFloatArray> CellScalars;
        std::vector<std::array<double, 3>> ColorTable;
        vtkn_extreme_nodes Extremes = {};
        bool HasExtremeNodes = false;
        vtkSmartPointer<vtkUnstructuredGrid> VolumeGrid;
        // The point size and line width before the selection formatting, which is applied again with new colors
        float UnformattedPointSize = -1;
        float UnformattedLineWidth = -1;
        // The transformation a transformed copy was made with
        vtkSmartPointer<vtkTransform> CopyTransform;
        double SectionColor[4] = { 0, 0, 0, 1 };
        int HatchIndex = 0;
        bool HasVolumeCells = false;
        vtkSmartPointer<vtkActor> SectionViewHatch;
        vtkSmartPointer<vtkPolyData> SymbolInput;
        struct AnimationFrame
        {
            vtkSmartPointer<vtkPoints> Points;
            vtkSmartPointer<vtkDataArray> PointNormals;
            vtkSmartPointer<vtkPoints> ModelEdgesPoints;
            vtkSmartPointer<vtkFloatArray> Values;
            bool HasExtremes = false;
            vtkn_extreme_nodes Extremes = {};
        };
        std::vector<AnimationFrame> AnimationFrames;
        AnimationFrame BlendedAnimationFrame;
        void ApplyAnimationFrame(const AnimationFrame& frame);
        bool GeometryHiddenBySectionView = false;
        bool ElementEdgesDrawnByParts = false;
        bool NodesVisible = false;
        bool DrawsNodesOfPart = false;
        bool OutlineFillsSectionCrack = false;
        bool BackNodesCulled = false;
        bool PartHighlight = false;
        unsigned long CameraObserverTag = 0;
        vtkRenderer* HostRenderer = nullptr;
        SourceKey Source = { { 0, 0 } };
        vtkn_part_style AddedStyle = {};
        vtkMTimeType AddedTime = 0;
        int AppliedEdgesVisibility = -1;
        bool AppliedSectionViewActive = false;
        vtkSmartPointer<vtkActor> Geometry;
        vtkSmartPointer<vtkActor> ElementEdges;
        vtkSmartPointer<vtkActor> ModelEdges;
        vtkSmartPointer<vtkPolyData> ModelEdgesForHighlight;
        vtkSmartPointer<vtkCellLocator> CellLocator;
    };

    // The legacy cell layout of a vtkn_mesh checked whole: every cell's node count and point indices
    void CheckMesh(const vtkn_mesh& mesh, const char* meshName);
    // The points of an actor that renders them as spheres drawn as flat round dots at the depth of their centers
    void DrawPointsAsFlatRoundDots(vtkActor* actor);
    // Port of AddNodeAndCellDataToPoly: triangles for the surface cells, lines for the edges, vertices, and when
    // asked the unique element edges
    void BuildPolyData(const vtkn_mesh& mesh, bool extractEdges, vtkSmartPointer<vtkPolyData>& polyActor,
                       vtkSmartPointer<vtkPolyData>& polyEdges, std::vector<int>* sourceCells = nullptr);
    // A volume grid from the legacy cell layout of a vtkn_mesh, with the node and element ids as the arrays named
    // below when the mesh has them
    vtkSmartPointer<vtkUnstructuredGrid> BuildUnstructuredGrid(const vtkn_mesh& mesh);
    constexpr const char* SectionViewNodeIdsName = "SectionViewNodeIds";
    constexpr const char* SectionViewElementIdsName = "SectionViewElementIds";
    // The color table indices of the elements, which the faces of a section view take from their part
    constexpr const char* SectionViewCellColorsName = "SectionViewCellColors";
    // The style vtkMaxActor has before any data sets it, as its default constructor leaves it
    vtkn_part_style DefaultStyle();
}
