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
    /// Where a new node of a transition strip lies (PatchStripPlan.Build): on node line Line, at a fraction of a segment
    /// of a collar line, at the node Index of the start side or of the end side carried over to the line, or inside a
    /// transition, by the node of its three elements and the two of its one, toward the first or the second of them.
    /// </summary>
    public class PatchStripNode
    {
        // Variables
        public const int CollarKind = 0;
        public const int StartLineKind = 1;
        public const int EndLineKind = 2;
        public const int TransitionKind = 3;
        private int _kind;
        private int _line;
        private int _segment;
        private double _fraction;
        private int _index;
        private int _three;
        private int _one0;
        private int _one1;
        private bool _towardFirst;


        // Properties
        public int Kind { get { return _kind; } }
        public int Line { get { return _line; } }
        public int Segment { get { return _segment; } }
        public double Fraction { get { return _fraction; } }
        public int Index { get { return _index; } }
        public int Three { get { return _three; } }
        public int One0 { get { return _one0; } }
        public int One1 { get { return _one1; } }
        public bool TowardFirst { get { return _towardFirst; } }


        // Constructors
        private PatchStripNode(int kind)
        {
            _kind = kind;
        }


        // Methods
        public static PatchStripNode OnCollar(int line, int segment, double fraction)
        {
            return new PatchStripNode(CollarKind) { _line = line, _segment = segment, _fraction = fraction };
        }
        public static PatchStripNode OnStartLine(int line, int index)
        {
            return new PatchStripNode(StartLineKind) { _line = line, _index = index };
        }
        public static PatchStripNode OnEndLine(int line, int index)
        {
            return new PatchStripNode(EndLineKind) { _line = line, _index = index };
        }
        public static PatchStripNode InTransition(int three, int one0, int one1, bool towardFirst)
        {
            return new PatchStripNode(TransitionKind) { _three = three, _one0 = one0, _one1 = one1,
                                                        _towardFirst = towardFirst };
        }
    }
}
