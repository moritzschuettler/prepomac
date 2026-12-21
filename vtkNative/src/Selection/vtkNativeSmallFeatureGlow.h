// PrePoMax - Copyright (C) 2016-2026 Matej Borovinsek
//
// The glow of the small selected items: a selected edge, face or part that takes only a few pixels of the screen is
// hard to find, so a round spot of its highlight color, fading out to its rim, is drawn around it. The spots are
// drawn on the halo layer, over the parts and under the selection they surround. An item with a large selected item
// of the same glow beside it is found by that one, so it does not glow.
#pragma once

#include <vtkActor.h>
#include <vtkCallbackCommand.h>
#include <vtkDataSet.h>
#include <vtkPoints.h>
#include <vtkPolyData.h>
#include <vtkRenderer.h>
#include <vtkSmartPointer.h>
#include <vtkUnsignedCharArray.h>

#include <string>
#include <vector>

namespace vtkn
{
    class SmallFeatureGlow
    {
    public:
        // The radius on the screen up to which an item glows in full and the one from which it does not glow, in
        // pixels, the opacity of the spot, and the distance on the screen under which two spots are drawn as one
        static constexpr double FullGlowRadius = 6;
        static constexpr double NoGlowRadius = 12;
        static constexpr double GlowOpacity = 0.35;
        static constexpr double SameSpotDistance = 6;
        // The width of the smoothed rim of a spot, in pixels
        static constexpr double RimWidth = 1.5;
        // A highlight of more connected pieces than this glows only as a whole
        static constexpr int MaxPieceCount = 64;

        // The spots of a glow are drawn over those of the glows made before it
        SmallFeatureGlow(vtkRenderer* renderer, float diameter);
        ~SmallFeatureGlow();
        SmallFeatureGlow(const SmallFeatureGlow&) = delete;
        SmallFeatureGlow& operator=(const SmallFeatureGlow&) = delete;

        // The selected data in the color of its highlight. It is followed in the position, the visibility and the
        // clipping planes of the source actor. With wholeOnly its pieces do not glow on their own
        void Add(vtkDataSet* data, vtkActor* source, const double color[3], bool wholeOnly);
        void Clear();

    private:
        struct Sphere
        {
            double Center[3];
            double Radius;
        };
        // The bounding sphere of the whole highlight and of each of its connected pieces, when it has more than one
        struct Item
        {
            Sphere Whole;
            std::vector<Sphere> Pieces;
            vtkSmartPointer<vtkActor> Source;
            unsigned char Color[3];
            // What a neighbor is tested against: the lines of the data as pairs of point ids, and the points of its
            // other cells as pairs of one id; and the piece of each pair, when the item has pieces
            vtkSmartPointer<vtkDataSet> Data;
            std::vector<vtkIdType> Outline;
            std::vector<int> OutlinePieces;
        };
        // An item as the camera shows it now: the centers as its actor places them and the radii in pixels
        struct ShownItem
        {
            bool Visible = false;
            double Center[3];
            double Radius;
            double Strength;
            std::vector<double> PieceCenters;
            std::vector<double> PieceRadii;
            std::vector<double> PieceStrengths;
            bool HasLargeGeometry = false;
        };
        // The plane of the screen in the model: its axes and the pixels of a model length
        struct ScreenPlane
        {
            double Right[3];
            double Up[3];
            double PixelsPerLength;
        };
        static void OnRendererStart(vtkObject* caller, unsigned long eventId, void* clientData, void* callData);
        void Update();
        vtkMTimeType GetShownState();
        bool Place(const Item& item, const Sphere& sphere, double center[3], double& radius);
        static double GetGlowStrength(double radius);
        bool GetScreenPlane(ScreenPlane& plane);
        bool HasLargeNeighbor(const double center[3], const std::vector<ShownItem>& shown, const ScreenPlane& plane);
        static vtkSmartPointer<vtkActor> CreateSpotActor(vtkPolyData* spots, float diameter, const std::string& shape,
                                                         const std::string& depthSteps);
        void AddSpot(const Item& item, const double center[3], double strength);
        double GetRadiusOnScreen(const double center[3], double radius);

        vtkRenderer* Renderer;
        double SpotRadius;
        vtkMTimeType ItemsVersion = 0;
        vtkMTimeType ShownState = 0;
        vtkSmartPointer<vtkCallbackCommand> RendererCommand;
        unsigned long RendererObserverTag = 0;
        vtkSmartPointer<vtkPoints> SpotPoints;
        vtkSmartPointer<vtkUnsignedCharArray> SpotColors;
        vtkSmartPointer<vtkPolyData> Spots;
        vtkSmartPointer<vtkActor> Actor;
        vtkSmartPointer<vtkActor> RimActor;
        std::vector<Item> Items;
    };
}
