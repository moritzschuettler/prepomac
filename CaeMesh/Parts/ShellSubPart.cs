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
using System.Drawing;
using System.Linq;
using CaeGlobals;

namespace CaeMesh
{
    /// <summary>
    /// A group of faces of a shell geometry part that is meshed with the part but becomes a mesh part of its own. The
    /// faces are kept by their kernel ids, or by their visualization ids when the part has none, so they stay the same
    /// faces when the CAD of the part is imported again. A part with sub parts is shown as a compound of them: each sub
    /// part is hidden, shown and colored on its own.
    /// </summary>
    [PmxType(2154)]
    public class ShellSubPart : NamedClass
    {
        // Variables
        [PmxKey(1)] private int _partId;
        [PmxKey(2)] private Color _color;
        [PmxKey(3)] private int[] _faceKeys;


        // Properties
        public int PartId { get { return _partId; } set { _partId = value; } }
        public Color Color { get { return _color; } set { _color = value; } }
        public int[] FaceKeys { get { return _faceKeys; } set { _faceKeys = value; } }


        // Constructors
        public ShellSubPart(string name, int partId, Color color, int[] faceKeys)
            : base(name)
        {
            _partId = partId;
            _color = color;
            _faceKeys = faceKeys;
        }
        public ShellSubPart(ShellSubPart shellSubPart)
            : this(shellSubPart.Name, shellSubPart._partId, shellSubPart._color, shellSubPart._faceKeys?.ToArray())
        {
            _visible = shellSubPart._visible;
        }


        // Methods
        public ShellSubPart DeepCopy()
        {
            return new ShellSubPart(this);
        }
    }
}
