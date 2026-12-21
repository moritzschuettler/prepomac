// PrePoMax - Copyright (C) 2016-2026 Matej Borovinsek
//
// The screen space ambient occlusion of the base layer: vtkSSAOPass with a sampling of the depth that does not change
// with the zoom. vtkSSAOPass reads the depth of a sample from a mipmap level of 40 times the distance of the sample
// from its pixel as a fraction of the screen, so zooming in on a part read its depth from coarser and coarser levels,
// which average up to hundreds of pixels, and the occlusion moved and spread with the zoom. Here the level is the one
// whose texel is a fixed fraction of the distance of the sample in pixels, which is the same fraction of its distance
// in the world at any zoom, so the occlusion stays on the geometry. A sample off the screen read the depth of the
// border pixel, which darkened a band along the borders of a zoomed in view; such a sample is left unoccluded here, as
// nothing is known of what it would hit. Everything else is the pass of VTK.
#pragma once

#include <vtkSSAOPass.h>

class vtkMatrix4x4;
class vtkOpenGLRenderWindow;

namespace vtkn
{
    class OcclusionPass : public vtkSSAOPass
    {
    public:
        static OcclusionPass* New();
        vtkTypeMacro(OcclusionPass, vtkSSAOPass);

        void Render(const vtkRenderState* state) override;

    protected:
        OcclusionPass() = default;
        ~OcclusionPass() override = default;

    private:
        void RenderOcclusion(vtkOpenGLRenderWindow* renderWindow, vtkMatrix4x4* projection, int width, int height);

        OcclusionPass(const OcclusionPass&) = delete;
        void operator=(const OcclusionPass&) = delete;
    };
}
