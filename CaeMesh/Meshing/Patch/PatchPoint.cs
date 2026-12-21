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

namespace CaeMesh
{
    /// <summary>
    /// An end of a cut on the loops of a face: a vertex, by its index over all loops, or a point inside a CAD edge, by
    /// the index of the edge over all loops and the distance along it in the direction its loop runs.
    /// </summary>
    public class PatchPoint
    {
        // Variables
        private readonly int _vertex;
        private readonly int _cadEdge;
        private readonly double _along;


        // Properties
        public int Vertex { get { return _vertex; } }
        public int CadEdge { get { return _cadEdge; } }
        public double Along { get { return _along; } }
        public bool IsVertex { get { return _vertex >= 0; } }


        // Constructors
        public PatchPoint(int vertex)
        {
            _vertex = vertex;
            _cadEdge = -1;
            _along = 0;
        }
        public PatchPoint(int cadEdge, double along)
        {
            _vertex = -1;
            _cadEdge = cadEdge;
            _along = along;
        }


        // Methods
        public override string ToString()
        {
            return IsVertex ? "v" + _vertex : "e" + _cadEdge + "@" + _along.ToString("G6");
        }
    }
}
