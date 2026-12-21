// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using CaeGlobals;
using DynamicTypeDescriptor;

namespace CaeMesh
{
    // The linear and the parabolic elements of a shape are one shape. The values start at 1, so that the flags editor
    // keeps at least one shape
    [Flags]
    [PmxType(2155)]
    public enum ElementShapeEnum
    {
        [StandardValue("Triangle", DisplayName = "Triangles")]
        Triangle = 1,
        [StandardValue("Quadrilateral", DisplayName = "Quadrilaterals")]
        Quadrilateral = 2,
        [StandardValue("Tetrahedron", DisplayName = "Tetrahedra")]
        Tetrahedron = 4,
        [StandardValue("Pyramid", DisplayName = "Pyramids")]
        Pyramid = 8,
        [StandardValue("Wedge", DisplayName = "Wedges")]
        Wedge = 16,
        [StandardValue("Hexahedron", DisplayName = "Hexahedra")]
        Hexahedron = 32,
    }
}
