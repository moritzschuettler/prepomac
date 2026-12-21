// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.Windows.Forms;
using CaeMesh;

namespace PrePoMax.Forms
{
    static class SymbolItemPick
    {
        // Methods                                                                                                                  
        public static string GetCoordinateSystemNameAfterPick(string currentName, string pickedName, Keys modifierKeys)
        {
            bool remove = modifierKeys.HasFlag(Keys.Control) ||
                          (pickedName == currentName && !modifierKeys.HasFlag(Keys.Shift));
            if (!remove) return pickedName;
            else if (pickedName == currentName) return CoordinateSystem.DefaultCoordinateSystemName;
            else return currentName;
        }
    }
}
