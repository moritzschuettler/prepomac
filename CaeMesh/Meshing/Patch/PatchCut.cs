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
    /// A straight cut of a face between two points on its loops.
    /// </summary>
    public class PatchCut
    {
        // Variables
        private readonly PatchPoint _start;
        private readonly PatchPoint _end;


        // Properties
        public PatchPoint Start { get { return _start; } }
        public PatchPoint End { get { return _end; } }


        // Constructors
        public PatchCut(PatchPoint start, PatchPoint end)
        {
            _start = start;
            _end = end;
        }


        // Methods
        public override string ToString()
        {
            return _start + "-" + _end;
        }
    }
}
