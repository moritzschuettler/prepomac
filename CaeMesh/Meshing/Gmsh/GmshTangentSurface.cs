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

namespace CaeMesh
{
    /// <summary>
    /// A surface whose projection leaves the nodes where they are, in the tangent planes they moved in, and their
    /// normals as they were: the projection is made once after the sweeps (GmshQuadSurface.SmoothOnTangents).
    /// </summary>
    internal class GmshTangentSurface : IQuadSurface
    {
        // Methods                                                                                                                  
        public void Project(double[][] xyz, double[][] normals, IList<int> nodes, double[][] previousXyz)
        {
        }
    }
}
