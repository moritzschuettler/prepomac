// PrePoMax - Copyright (C) 2016-2026 Matej Borovinsek
//
// Render and RenderSSAO of vtkSSAOPass in VTK 9.7.1, with the mipmap level of a sample taken from its distance in
// pixels (vtkNativeOcclusionPass.h).
#include "vtkNativeOcclusionPass.h"

#include <vtkMatrix4x4.h>
#include <vtkObjectFactory.h>
#include <vtkOpenGLCamera.h>
#include <vtkOpenGLError.h>
#include <vtkOpenGLFramebufferObject.h>
#include <vtkOpenGLQuadHelper.h>
#include <vtkOpenGLRenderUtilities.h>
#include <vtkOpenGLRenderWindow.h>
#include <vtkOpenGLShaderCache.h>
#include <vtkOpenGLState.h>
#include <vtkRenderState.h>
#include <vtkRenderer.h>
#include <vtkShaderProgram.h>
#include <vtkTextureObject.h>
#include <vtk_glad.h>

#include <sstream>
#include <string>

namespace vtkn
{
    namespace
    {
        // A texel of the level a sample reads is at most 1/32 of the distance of the sample from its pixel. The
        // coarsest level read averages 16 by 16 pixels; a sample further away than that keeps it, which is only
        // more exact than the fraction asks
        const double levelsBelowSampleDistance = 5.0;
        const double coarsestSampleLevel = 4.0;
    }

    vtkStandardNewMacro(OcclusionPass);

    void OcclusionPass::Render(const vtkRenderState* state)
    {
        vtkOpenGLClearErrorMacro();
        //
        this->NumberOfRenderedProps = 0;
        vtkRenderer* renderer = state->GetRenderer();
        vtkOpenGLRenderWindow* renderWindow = static_cast<vtkOpenGLRenderWindow*>(renderer->GetRenderWindow());
        vtkOpenGLState* openGLState = renderWindow->GetState();
        vtkOpenGLState::ScopedglEnableDisable blendSaver(openGLState, GL_BLEND);
        vtkOpenGLState::ScopedglEnableDisable depthSaver(openGLState, GL_DEPTH_TEST);
        if (this->DelegatePass == nullptr)
        {
            vtkWarningMacro("no delegate in vtkn::OcclusionPass.");
            return;
        }
        //
        int x = 0;
        int y = 0;
        int width;
        int height;
        vtkFrameBufferObjectBase* frameBuffer = state->GetFrameBuffer();
        if (frameBuffer != nullptr) frameBuffer->GetLastSize(width, height);
        else renderer->GetTiledSizeAndOrigin(&width, &height, &x, &y);
        //
        this->InitializeGraphicsResources(renderWindow, width, height);
        this->ColorTexture->Resize(width, height);
        this->PositionTexture->Resize(width, height);
        this->NormalTexture->Resize(width, height);
        this->SSAOTexture->Resize(width, height);
        this->DepthTexture->Resize(width, height);
        //
        openGLState->vtkglViewport(0, 0, width, height);
        openGLState->vtkglScissor(0, 0, width, height);
        this->RenderDelegate(state, width, height);
        openGLState->vtkglDisable(GL_BLEND);
        openGLState->vtkglDisable(GL_DEPTH_TEST);
        //
        this->PositionTexture->Bind();
        glGenerateMipmap(GL_TEXTURE_2D);
        //
        vtkOpenGLCamera* camera = static_cast<vtkOpenGLCamera*>(renderer->GetActiveCamera());
        vtkMatrix4x4* projection = camera->GetProjectionTransformMatrix(renderer->GetTiledAspectRatio(), -1, 1);
        projection->Transpose();
        RenderOcclusion(renderWindow, projection, width, height);
        //
        openGLState->vtkglViewport(x, y, width, height);
        openGLState->vtkglScissor(x, y, width, height);
        this->RenderCombine(renderWindow);
        //
        vtkOpenGLCheckErrorMacro("failed after Render");
    }

    void OcclusionPass::RenderOcclusion(vtkOpenGLRenderWindow* renderWindow, vtkMatrix4x4* projection, int width,
                                        int height)
    {
        if (this->SSAOQuadHelper != nullptr && this->SSAOQuadHelper->ShaderChangeValue < this->GetMTime())
        {
            delete this->SSAOQuadHelper;
            this->SSAOQuadHelper = nullptr;
        }
        if (this->SSAOQuadHelper == nullptr)
        {
            this->ComputeKernel();
            std::string fragmentShader = vtkOpenGLRenderUtilities::GetFullScreenQuadFragmentShaderTemplate();
            std::stringstream declarations;
            declarations << "uniform sampler2D texPosition;\n"
                            "uniform sampler2D texNormal;\n"
                            "uniform sampler2D texNoise;\n"
                            "uniform sampler2D texDepth;\n"
                            "uniform float kernelRadius;\n"
                            "uniform float kernelBias;\n"
                            "uniform vec3 samples["
                         << this->KernelSize
                         << "];\n"
                            "uniform mat4 matProjection;\n"
                            "uniform ivec2 size;\n";
            vtkShaderProgram::Substitute(fragmentShader, "//VTK::FSQ::Decl", declarations.str());
            //
            std::stringstream implementation;
            implementation
                << std::scientific
                << "\n"
                   "  float occlusion = 0.0;\n"
                   "  float depth = texture(texDepth, texCoord).r;\n"
                   "  if (depth > 0.0 && depth < 1.0)\n"
                   "  {\n"
                   "    vec3 fragPosVC = texture(texPosition, texCoord).xyz;\n"
                   "    vec4 fragPosDC = matProjection * vec4(fragPosVC, 1.0);\n"
                   "    fragPosDC.xyz /= fragPosDC.w;\n"
                   "    fragPosDC.xyz = fragPosDC.xyz * 0.5 + 0.5;\n"
                   "    if (fragPosDC.z - depth < 0.0001)\n"
                   "    {\n"
                   "      vec3 normal = texture(texNormal, texCoord).rgb;\n"
                   "      vec2 tilingShift = vec2(size) / vec2(textureSize(texNoise, 0));\n"
                   "      float randomAngle = 6.283185 * texture(texNoise, texCoord * tilingShift).r;\n"
                   "      vec3 randomVec = vec3(cos(randomAngle), sin(randomAngle), 0.0);\n"
                   "      vec3 tangent = normalize(randomVec - normal * dot(randomVec, normal));\n"
                   "      vec3 bitangent = cross(normal, tangent);\n"
                   "      mat3 TBN = mat3(tangent, bitangent, normal);\n"
                   "      const int kernelSize = "
                << this->KernelSize
                << ";\n"
                   "      for (int i = 0; i < kernelSize; i++)\n"
                   "      {\n"
                   "        vec3 sampleVC = TBN * samples[i];\n"
                   "        sampleVC = fragPosVC + sampleVC * kernelRadius;\n"
                   "        vec4 sampleDC = matProjection * vec4(sampleVC, 1.0);\n"
                   "        sampleDC.xyz /= sampleDC.w;\n"
                   "        sampleDC.xyz = sampleDC.xyz * 0.5 + 0.5;\n"
                   "        if (any(lessThan(sampleDC.xy, vec2(0.0))) || any(greaterThan(sampleDC.xy, vec2(1.0)))) "
                   "continue;\n"
                   "        float samplePixels = length((sampleDC.xy - fragPosDC.xy) * vec2(size));\n"
                   "        float sampleLevel = clamp(log2(max(samplePixels, 1.0)) - "
                << levelsBelowSampleDistance << ", 0.0, " << coarsestSampleLevel
                << ");\n"
                   "        float sampleDepth = textureLod(texPosition, sampleDC.xy, sampleLevel).z;\n"
                   "        float rangeCheck = smoothstep(0.0, 1.0, kernelRadius / abs(fragPosVC.z - sampleDepth));\n"
                   "        occlusion += (sampleDepth >= sampleVC.z + kernelBias ? 1.0 : 0.0) * rangeCheck;\n"
                   "      }\n"
                   "      occlusion = occlusion / float(kernelSize);\n"
                   "    }\n"
                   "  }\n"
                   "  gl_FragData[0] = vec4(vec3(1.0 - clamp((occlusion - ("
                << this->IntensityShift << ")) * (" << this->IntensityScale << "), 0.0, 1.0)), 1.0);\n";
            vtkShaderProgram::Substitute(fragmentShader, "//VTK::FSQ::Impl", implementation.str());
            //
            this->SSAOQuadHelper = new vtkOpenGLQuadHelper(
                renderWindow, vtkOpenGLRenderUtilities::GetFullScreenQuadVertexShader().c_str(),
                fragmentShader.c_str(), "");
            this->SSAOQuadHelper->ShaderChangeValue = this->GetMTime();
        }
        else renderWindow->GetShaderCache()->ReadyShaderProgram(this->SSAOQuadHelper->Program);
        if (this->SSAOQuadHelper->Program == nullptr || !this->SSAOQuadHelper->Program->GetCompiled())
        {
            vtkErrorMacro("Couldn't build the SSAO shader program.");
            return;
        }
        //
        vtkShaderProgram* program = this->SSAOQuadHelper->Program;
        this->PositionTexture->Activate();
        this->NormalTexture->Activate();
        this->DepthTexture->Activate();
        program->SetUniformi("texPosition", this->PositionTexture->GetTextureUnit());
        program->SetUniformi("texNormal", this->NormalTexture->GetTextureUnit());
        program->SetUniform3fv("samples", this->KernelSize, this->Kernel.data());
        program->SetUniformi("texNoise", renderWindow->GetNoiseTextureUnit());
        program->SetUniformi("texDepth", this->DepthTexture->GetTextureUnit());
        program->SetUniformf("kernelRadius", this->Radius);
        program->SetUniformf("kernelBias", this->Bias);
        program->SetUniformMatrix("matProjection", projection);
        int size[2] = { width, height };
        program->SetUniform2i("size", size);
        //
        this->FrameBufferObject->GetContext()->GetState()->PushFramebufferBindings();
        this->FrameBufferObject->Bind();
        this->FrameBufferObject->AddColorAttachment(0, this->SSAOTexture);
        this->FrameBufferObject->ActivateDrawBuffers(1);
        this->FrameBufferObject->StartNonOrtho(width, height);
        this->SSAOQuadHelper->Render();
        this->FrameBufferObject->RemoveColorAttachments(1);
        this->FrameBufferObject->GetContext()->GetState()->PopFramebufferBindings();
        //
        this->DepthTexture->Deactivate();
        this->PositionTexture->Deactivate();
        this->NormalTexture->Deactivate();
    }
}
