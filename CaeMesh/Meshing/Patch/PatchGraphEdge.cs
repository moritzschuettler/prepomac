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
    /// An edge of a PatchGraph between two of its nodes: the part of a CAD edge between two distances along it, in the
    /// direction the loop of the face runs, or a straight cut.
    /// </summary>
    public class PatchGraphEdge
    {
        // Variables
        private readonly int _start;
        private readonly int _end;
        private readonly int _cadEdge;
        private readonly double _from;
        private readonly double _to;
        private readonly int _cut;
        private readonly double[][] _points;


        // Properties
        public int Start { get { return _start; } }
        public int End { get { return _end; } }
        /// <summary>
        /// The index of the CAD edge over all loops, -1 for a cut.
        /// </summary>
        public int CadEdge { get { return _cadEdge; } }
        public double From { get { return _from; } }
        public double To { get { return _to; } }
        /// <summary>
        /// The index of the cut, -1 for a part of a CAD edge.
        /// </summary>
        public int Cut { get { return _cut; } }
        public double[][] Points { get { return _points; } }
        public bool IsCut { get { return _cut >= 0; } }


        // Constructors
        public PatchGraphEdge(int start, int end, int cadEdge, double from, double to, int cut, double[][] points)
        {
            _start = start;
            _end = end;
            _cadEdge = cadEdge;
            _from = from;
            _to = to;
            _cut = cut;
            _points = points;
        }
    }
}
