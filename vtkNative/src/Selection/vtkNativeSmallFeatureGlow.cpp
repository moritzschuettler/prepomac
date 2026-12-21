// PrePoMax - Copyright (C) 2016-2026 Matej Borovinsek
//
// The glow of the small selected items (vtkNativeSmallFeatureGlow.h): one point per glowing item, drawn as a
// point sprite whose shader cuts it to a disc of one transparency.
#include "vtkNativeSmallFeatureGlow.h"

#include <vtkCamera.h>
#include <vtkCellArray.h>
#include <vtkCellType.h>
#include <vtkIdList.h>
#include <vtkMapper.h>
#include <vtkMath.h>
#include <vtkMatrix4x4.h>
#include <vtkNew.h>
#include <vtkOpenGLShaderProperty.h>
#include <vtkPlane.h>
#include <vtkPlaneCollection.h>
#include <vtkPointData.h>
#include <vtkPolyDataMapper.h>
#include <vtkProperty.h>

#include <algorithm>
#include <cmath>
#include <map>
#include <string>
#include <utility>

namespace vtkn
{
    namespace
    {
        vtkIdType FindRoot(std::vector<vtkIdType>& parents, vtkIdType id)
        {
            while (parents[id] != id)
            {
                parents[id] = parents[parents[id]];
                id = parents[id];
            }
            return id;
        }

        struct Box
        {
            double Min[3] = { VTK_DOUBLE_MAX, VTK_DOUBLE_MAX, VTK_DOUBLE_MAX };
            double Max[3] = { -VTK_DOUBLE_MAX, -VTK_DOUBLE_MAX, -VTK_DOUBLE_MAX };
            void Add(const double point[3])
            {
                for (int i = 0; i < 3; i++)
                {
                    Min[i] = std::min(Min[i], point[i]);
                    Max[i] = std::max(Max[i], point[i]);
                }
            }
            bool Contains(const Box& box, double tolerance) const
            {
                for (int i = 0; i < 3; i++)
                    if (box.Min[i] < Min[i] - tolerance || box.Max[i] > Max[i] + tolerance) return false;
                return true;
            }
        };
    }

    SmallFeatureGlow::SmallFeatureGlow(vtkRenderer* renderer, float diameter)
        : Renderer(renderer), SpotRadius(0.5 * diameter)
    {
        SpotPoints = vtkSmartPointer<vtkPoints>::New();
        SpotColors = vtkSmartPointer<vtkUnsignedCharArray>::New();
        SpotColors->SetNumberOfComponents(4);
        Spots = vtkSmartPointer<vtkPolyData>::New();
        Spots->SetPoints(SpotPoints);
        Spots->GetPointData()->SetScalars(SpotColors);
        // A spot is a disc of one transparency with a smoothed rim, drawn as two point sprites: the disc and the
        // rim. Both are blended, but drawn with the opaque geometry so that they write their depth, at the far end
        // of the depth range so that the halos of the layer cover them. Each disc is behind the discs before it and
        // the rims are behind all discs, so where spots overlap one disc is drawn, their transparencies do not add
        // up and no rim shows inside a disc
        std::string rimStart = std::to_string(1.0 - RimWidth / SpotRadius);
        std::string opacity = std::to_string(GlowOpacity);
        Actor = CreateSpotActor(Spots, diameter,
            "  if (glowDistance > " + rimStart + ") { discard; }\n"
            "  gl_FragData[0].a *= " + opacity + ";\n", "65536");
        RimActor = CreateSpotActor(Spots, diameter,
            "  if (glowDistance <= " + rimStart + " || glowDistance > 1.0) { discard; }\n"
            "  gl_FragData[0].a *= " + opacity + " * (1.0 - smoothstep(" + rimStart + ", 1.0, glowDistance));\n",
            "32768");
        RendererCommand = vtkSmartPointer<vtkCallbackCommand>::New();
        RendererCommand->SetClientData(this);
        RendererCommand->SetCallback(OnRendererStart);
        RendererObserverTag = Renderer->AddObserver(vtkCommand::StartEvent, RendererCommand);
        Renderer->AddActor(Actor);
        Renderer->AddActor(RimActor);
    }

    vtkSmartPointer<vtkActor> SmallFeatureGlow::CreateSpotActor(vtkPolyData* spots, float diameter,
                                                                const std::string& shape,
                                                                const std::string& depthSteps)
    {
        vtkNew<vtkPolyDataMapper> mapper;
        mapper->SetInputData(spots);
        mapper->ScalarVisibilityOn();
        mapper->SetScalarModeToUsePointData();
        mapper->SetColorModeToDirectScalars();
        vtkSmartPointer<vtkActor> actor = vtkSmartPointer<vtkActor>::New();
        actor->SetMapper(mapper);
        actor->PickableOff();
        actor->UseBoundsOff();
        actor->ForceOpaqueOn();
        actor->VisibilityOff();
        vtkProperty* property = actor->GetProperty();
        property->SetLighting(false);
        property->SetAmbient(1);
        property->SetDiffuse(0);
        property->SetSpecular(0);
        property->SetPointSize(diameter);
        vtkOpenGLShaderProperty* shaderProperty = vtkOpenGLShaderProperty::SafeDownCast(actor->GetShaderProperty());
        if (shaderProperty == nullptr) return actor;
        shaderProperty->AddFragmentShaderReplacement("//VTK::Light::Impl", true,
            "//VTK::Light::Impl\n"
            "  float glowDistance = length(2.0 * gl_PointCoord - vec2(1.0));\n" + shape, false);
        shaderProperty->AddFragmentShaderReplacement("//VTK::Depth::Impl", true,
            "//VTK::Depth::Impl\n"
            "  gl_FragDepth = 1.0 - 1.2e-7 * float(" + depthSteps + " - min(gl_PrimitiveID, 32767));\n", false);
        return actor;
    }

    SmallFeatureGlow::~SmallFeatureGlow()
    {
        Renderer->RemoveObserver(RendererObserverTag);
        Renderer->RemoveActor(Actor);
        Renderer->RemoveActor(RimActor);
    }

    // The pieces of the data are its cells joined by the points they share
    void SmallFeatureGlow::Add(vtkDataSet* data, vtkActor* source, const double color[3], bool wholeOnly)
    {
        if (data == nullptr || data->GetNumberOfPoints() == 0 || data->GetNumberOfCells() == 0) return;
        vtkIdType pointCount = data->GetNumberOfPoints();
        std::vector<vtkIdType> parents(static_cast<size_t>(pointCount));
        for (vtkIdType i = 0; i < pointCount; i++) parents[i] = i;
        std::vector<bool> used(static_cast<size_t>(pointCount), false);
        vtkNew<vtkIdList> pointIds;
        for (vtkIdType i = 0; i < data->GetNumberOfCells(); i++)
        {
            data->GetCellPoints(i, pointIds);
            if (pointIds->GetNumberOfIds() == 0) continue;
            vtkIdType root = FindRoot(parents, pointIds->GetId(0));
            used[pointIds->GetId(0)] = true;
            for (vtkIdType j = 1; j < pointIds->GetNumberOfIds(); j++)
            {
                used[pointIds->GetId(j)] = true;
                parents[FindRoot(parents, pointIds->GetId(j))] = root;
            }
        }
        Box whole;
        std::vector<Box> pieces;
        std::vector<int> pieceOfRoot(static_cast<size_t>(pointCount), -1);
        bool tooManyPieces = false;
        double point[3];
        for (vtkIdType i = 0; i < pointCount; i++)
        {
            if (!used[i]) continue;
            data->GetPoint(i, point);
            whole.Add(point);
            if (tooManyPieces) continue;
            vtkIdType root = FindRoot(parents, i);
            if (pieceOfRoot[root] == -1)
            {
                if (static_cast<int>(pieces.size()) == MaxPieceCount)
                {
                    tooManyPieces = true;
                    continue;
                }
                pieceOfRoot[root] = static_cast<int>(pieces.size());
                pieces.push_back(Box());
            }
            pieces[pieceOfRoot[root]].Add(point);
        }
        if (pieces.empty()) return;
        // A piece inside the box of another one, as the edge of a hole is inside the edge of its surface, belongs to
        // it: the surface glows when it is small, not each of its holes
        std::vector<int> mergedPieces(pieces.size());
        if (!tooManyPieces)
        {
            double tolerance = 1e-6 * std::sqrt(vtkMath::Distance2BetweenPoints(whole.Min, whole.Max));
            std::vector<int> containers(pieces.size());
            for (size_t i = 0; i < pieces.size(); i++)
            {
                containers[i] = static_cast<int>(i);
                for (size_t j = 0; j < pieces.size(); j++)
                {
                    if (j == i || !pieces[j].Contains(pieces[i], tolerance)) continue;
                    if (pieces[i].Contains(pieces[j], tolerance) && j > i) continue;
                    containers[i] = static_cast<int>(j);
                    break;
                }
            }
            std::vector<Box> merged;
            std::vector<int> mergedOfContainer(pieces.size(), -1);
            for (size_t i = 0; i < pieces.size(); i++)
            {
                int container = static_cast<int>(i);
                for (size_t step = 0; step < pieces.size() && containers[container] != container; step++)
                    container = containers[container];
                if (mergedOfContainer[container] == -1)
                {
                    mergedOfContainer[container] = static_cast<int>(merged.size());
                    merged.push_back(pieces[container]);
                }
                mergedPieces[i] = mergedOfContainer[container];
            }
            pieces = merged;
        }
        auto toSphere = [](const Box& box) {
            Sphere sphere;
            for (int i = 0; i < 3; i++) sphere.Center[i] = 0.5 * (box.Min[i] + box.Max[i]);
            sphere.Radius = 0.5 * std::sqrt(vtkMath::Distance2BetweenPoints(box.Min, box.Max));
            return sphere;
        };
        Item item;
        item.Whole = toSphere(whole);
        if (!wholeOnly && !tooManyPieces && pieces.size() > 1)
            for (const Box& piece : pieces) item.Pieces.push_back(toSphere(piece));
        item.Source = source;
        for (int i = 0; i < 3; i++)
            item.Color[i] = static_cast<unsigned char>(std::min(std::max(color[i], 0.0), 1.0) * 255 + 0.5);
        //
        item.Data = data;
        std::vector<bool> outlined(static_cast<size_t>(pointCount), false);
        auto addToOutline = [&](vtkIdType id1, vtkIdType id2) {
            item.Outline.push_back(id1);
            item.Outline.push_back(id2);
            if (!item.Pieces.empty()) item.OutlinePieces.push_back(mergedPieces[pieceOfRoot[FindRoot(parents, id1)]]);
        };
        for (vtkIdType i = 0; i < data->GetNumberOfCells(); i++)
        {
            data->GetCellPoints(i, pointIds);
            vtkIdType count = pointIds->GetNumberOfIds();
            int cellType = data->GetCellType(i);
            if (cellType == VTK_QUADRATIC_EDGE && count == 3)
            {
                addToOutline(pointIds->GetId(0), pointIds->GetId(2));
                addToOutline(pointIds->GetId(2), pointIds->GetId(1));
            }
            else if (cellType == VTK_LINE || cellType == VTK_POLY_LINE)
            {
                for (vtkIdType j = 1; j < count; j++) addToOutline(pointIds->GetId(j - 1), pointIds->GetId(j));
            }
            else
            {
                for (vtkIdType j = 0; j < count; j++)
                {
                    vtkIdType id = pointIds->GetId(j);
                    if (outlined[id]) continue;
                    outlined[id] = true;
                    addToOutline(id, id);
                }
            }
        }
        Items.push_back(item);
        ItemsVersion++;
    }

    void SmallFeatureGlow::Clear()
    {
        Items.clear();
        ItemsVersion++;
        Actor->VisibilityOff();
        RimActor->VisibilityOff();
    }

    void SmallFeatureGlow::OnRendererStart(vtkObject*, unsigned long, void* clientData, void*)
    {
        static_cast<SmallFeatureGlow*>(clientData)->Update();
    }

    // Before the layer is drawn: a spot on every item that is small on the screen as the camera shows it now. A
    // selection that is small as a whole glows as one, else each of its small pieces glows; while the glow of the
    // whole fades in, those of the pieces fade out. An item whose spot a large item of the glow reaches into does not
    // glow: what is beside it shows where it is
    void SmallFeatureGlow::Update()
    {
        if (Items.empty()) return;
        vtkMTimeType shownState = GetShownState();
        if (shownState == ShownState) return;
        ShownState = shownState;
        SpotPoints->Reset();
        SpotColors->Reset();
        ScreenPlane plane;
        bool hasPlane = GetScreenPlane(plane);
        std::vector<ShownItem> shown(Items.size());
        bool anySmall = false;
        for (size_t i = 0; i < Items.size() && hasPlane; i++)
        {
            const Item& item = Items[i];
            ShownItem& shownItem = shown[i];
            if (!item.Source->GetVisibility()) continue;
            shownItem.Visible = true;
            shownItem.Strength = Place(item, item.Whole, shownItem.Center, shownItem.Radius)
                                 ? GetGlowStrength(shownItem.Radius) : 0;
            bool wholeIsLarge = shownItem.Radius >= NoGlowRadius;
            shownItem.HasLargeGeometry = wholeIsLarge && item.Pieces.empty();
            anySmall = anySmall || shownItem.Strength > 0;
            shownItem.PieceCenters.resize(3 * item.Pieces.size());
            shownItem.PieceRadii.resize(item.Pieces.size());
            shownItem.PieceStrengths.resize(item.Pieces.size());
            for (size_t j = 0; j < item.Pieces.size(); j++)
            {
                bool placed = Place(item, item.Pieces[j], &shownItem.PieceCenters[3 * j], shownItem.PieceRadii[j]);
                shownItem.PieceStrengths[j] = (1 - shownItem.Strength) * GetGlowStrength(shownItem.PieceRadii[j]);
                if (!placed) shownItem.PieceStrengths[j] = 0;
                if (shownItem.PieceRadii[j] >= NoGlowRadius) shownItem.HasLargeGeometry = true;
                anySmall = anySmall || shownItem.PieceStrengths[j] > 0;
            }
        }
        for (size_t i = 0; i < Items.size() && anySmall; i++)
        {
            const ShownItem& shownItem = shown[i];
            if (!shownItem.Visible) continue;
            if (shownItem.Strength > 0 && !HasLargeNeighbor(shownItem.Center, shown, plane))
                AddSpot(Items[i], shownItem.Center, shownItem.Strength);
            for (size_t j = 0; j < shownItem.PieceStrengths.size(); j++)
            {
                const double* center = &shownItem.PieceCenters[3 * j];
                if (shownItem.PieceStrengths[j] > 0 && !HasLargeNeighbor(center, shown, plane))
                    AddSpot(Items[i], center, shownItem.PieceStrengths[j]);
            }
        }
        // The strongest spots are drawn first. Of the spots that fall on one place of the screen, as those of the
        // faces and of the edges of one item do, only the first one is drawn: the smoothed rim of a spot that is a
        // little off would show inside the other one
        vtkIdType count = SpotPoints->GetNumberOfPoints();
        std::vector<vtkIdType> order(count);
        for (vtkIdType i = 0; i < count; i++) order[i] = i;
        std::stable_sort(order.begin(), order.end(), [this](vtkIdType first, vtkIdType second) {
            return SpotColors->GetValue(4 * first + 3) > SpotColors->GetValue(4 * second + 3);
        });
        std::map<std::pair<int, int>, std::vector<std::pair<double, double>>> drawn;
        vtkNew<vtkCellArray> vertices;
        for (vtkIdType i = 0; i < count; i++)
        {
            double point[3];
            SpotPoints->GetPoint(order[i], point);
            Renderer->SetWorldPoint(point[0], point[1], point[2], 1);
            Renderer->WorldToDisplay();
            double display[3];
            Renderer->GetDisplayPoint(display);
            int column = static_cast<int>(std::floor(display[0] / SameSpotDistance));
            int row = static_cast<int>(std::floor(display[1] / SameSpotDistance));
            bool isDrawn = false;
            for (int j = -1; j <= 1 && !isDrawn; j++)
            {
                for (int k = -1; k <= 1 && !isDrawn; k++)
                {
                    auto cell = drawn.find({ column + j, row + k });
                    if (cell == drawn.end()) continue;
                    for (const std::pair<double, double>& other : cell->second)
                    {
                        if (std::hypot(other.first - display[0], other.second - display[1]) < SameSpotDistance)
                            isDrawn = true;
                    }
                }
            }
            if (isDrawn) continue;
            drawn[{ column, row }].push_back({ display[0], display[1] });
            vertices->InsertNextCell(1, &order[i]);
        }
        Spots->SetVerts(vertices);
        SpotPoints->Modified();
        SpotColors->Modified();
        Spots->Modified();
        Actor->SetVisibility(count > 0 ? 1 : 0);
        RimActor->SetVisibility(Actor->GetVisibility());
    }

    // What the spots follow from: the items, the camera, the size of the window, and the actors of the items with
    // their clipping planes. While none of them changes, the spots stay as they are
    vtkMTimeType SmallFeatureGlow::GetShownState()
    {
        vtkMTimeType state = ItemsVersion;
        auto add = [&state](vtkMTimeType value) { state = state * 1099511628211ULL + value; };
        add(Renderer->GetActiveCamera()->GetMTime());
        add(static_cast<vtkMTimeType>(Renderer->GetSize()[0]));
        add(static_cast<vtkMTimeType>(Renderer->GetSize()[1]));
        for (const Item& item : Items)
        {
            add(item.Source->GetMTime());
            vtkPlaneCollection* planes = item.Source->GetMapper()->GetClippingPlanes();
            if (planes == nullptr) continue;
            add(planes->GetMTime());
            for (int i = 0; i < planes->GetNumberOfItems(); i++) add(planes->GetItem(i)->GetMTime());
        }
        return state;
    }

    // The center of an item as its actor places it and its radius on the screen; false for an item that is cut away
    bool SmallFeatureGlow::Place(const Item& item, const Sphere& sphere, double center[3], double& radius)
    {
        double placed[4] = { sphere.Center[0], sphere.Center[1], sphere.Center[2], 1 };
        item.Source->GetMatrix()->MultiplyPoint(placed, placed);
        std::copy(placed, placed + 3, center);
        radius = GetRadiusOnScreen(center, sphere.Radius);
        vtkPlaneCollection* planes = item.Source->GetMapper()->GetClippingPlanes();
        if (planes != nullptr)
        {
            for (int i = 0; i < planes->GetNumberOfItems(); i++)
                if (planes->GetItem(i)->EvaluateFunction(center) < 0) return false;
        }
        return true;
    }

    // From one for an item that glows in full to zero for one that is too large on the screen
    double SmallFeatureGlow::GetGlowStrength(double radius)
    {
        if (radius >= NoGlowRadius) return 0;
        return radius <= FullGlowRadius ? 1 : (NoGlowRadius - radius) / (NoGlowRadius - FullGlowRadius);
    }

    bool SmallFeatureGlow::GetScreenPlane(ScreenPlane& plane)
    {
        vtkCamera* camera = Renderer->GetActiveCamera();
        double direction[3];
        double viewUp[3];
        camera->GetDirectionOfProjection(direction);
        camera->GetViewUp(viewUp);
        vtkMath::Cross(direction, viewUp, plane.Right);
        if (vtkMath::Normalize(plane.Right) == 0) return false;
        vtkMath::Cross(plane.Right, direction, plane.Up);
        vtkMath::Normalize(plane.Up);
        double focalPoint[3];
        camera->GetFocalPoint(focalPoint);
        plane.PixelsPerLength = GetRadiusOnScreen(focalPoint, 1);
        return plane.PixelsPerLength < VTK_DOUBLE_MAX;
    }

    // Whether a line or a point of an item, or of a piece of one, that is too large to glow lies on the screen
    // within the spot around the center
    bool SmallFeatureGlow::HasLargeNeighbor(const double center[3], const std::vector<ShownItem>& shown,
                                            const ScreenPlane& plane)
    {
        auto toScreen = [&](const double point[3], double onScreen[2]) {
            double offset[3] = { point[0] - center[0], point[1] - center[1], point[2] - center[2] };
            onScreen[0] = vtkMath::Dot(offset, plane.Right) * plane.PixelsPerLength;
            onScreen[1] = vtkMath::Dot(offset, plane.Up) * plane.PixelsPerLength;
        };
        double spotRadius2 = SpotRadius * SpotRadius;
        for (size_t i = 0; i < Items.size(); i++)
        {
            const Item& item = Items[i];
            const ShownItem& shownItem = shown[i];
            if (!shownItem.Visible || !shownItem.HasLargeGeometry) continue;
            double itemCenter[2];
            toScreen(shownItem.Center, itemCenter);
            double reach = shownItem.Radius + SpotRadius;
            if (itemCenter[0] * itemCenter[0] + itemCenter[1] * itemCenter[1] > reach * reach) continue;
            //
            vtkMatrix4x4* matrix = item.Source->GetMatrix();
            bool moved = !matrix->IsIdentity();
            auto getPoint = [&](vtkIdType id, double onScreen[2]) {
                double point[4];
                item.Data->GetPoint(id, point);
                if (moved)
                {
                    point[3] = 1;
                    matrix->MultiplyPoint(point, point);
                }
                toScreen(point, onScreen);
            };
            for (size_t j = 0; j < item.Outline.size(); j += 2)
            {
                bool inSmallPiece = !item.OutlinePieces.empty() &&
                                    shownItem.PieceRadii[item.OutlinePieces[j / 2]] < NoGlowRadius;
                if (inSmallPiece) continue;
                double a[2];
                getPoint(item.Outline[j], a);
                double distance2 = a[0] * a[0] + a[1] * a[1];
                if (distance2 > spotRadius2 && item.Outline[j + 1] != item.Outline[j])
                {
                    double b[2];
                    getPoint(item.Outline[j + 1], b);
                    double ab[2] = { b[0] - a[0], b[1] - a[1] };
                    double length2 = ab[0] * ab[0] + ab[1] * ab[1];
                    double t = length2 > 0 ? -(a[0] * ab[0] + a[1] * ab[1]) / length2 : 0;
                    t = std::min(std::max(t, 0.0), 1.0);
                    double closest[2] = { a[0] + t * ab[0], a[1] + t * ab[1] };
                    distance2 = closest[0] * closest[0] + closest[1] * closest[1];
                }
                if (distance2 <= spotRadius2) return true;
            }
        }
        return false;
    }

    void SmallFeatureGlow::AddSpot(const Item& item, const double center[3], double strength)
    {
        SpotPoints->InsertNextPoint(center);
        SpotColors->InsertNextTuple4(item.Color[0], item.Color[1], item.Color[2], 255 * strength);
    }

    double SmallFeatureGlow::GetRadiusOnScreen(const double center[3], double radius)
    {
        vtkCamera* camera = Renderer->GetActiveCamera();
        double halfHeight = camera->GetParallelScale();
        if (!camera->GetParallelProjection())
        {
            double position[3];
            double direction[3];
            camera->GetPosition(position);
            camera->GetDirectionOfProjection(direction);
            double distance = 0;
            for (int i = 0; i < 3; i++) distance += (center[i] - position[i]) * direction[i];
            halfHeight = distance * std::tan(vtkMath::RadiansFromDegrees(0.5 * camera->GetViewAngle()));
        }
        if (halfHeight <= 0) return VTK_DOUBLE_MAX;
        return radius * 0.5 * Renderer->GetSize()[1] / halfHeight;
    }
}
