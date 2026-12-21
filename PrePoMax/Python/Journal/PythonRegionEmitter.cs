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

namespace PrePoMax.Python.Journal
{
    // Produces the region argument a model item takes. The rule this exists for: an item added from a
    // selection does not read back as a selection. The controller converts it into an internal set at
    // add time, so the item names something like Internal_Selection-1_Load-1 with the region type of
    // that set. Emitting that name would write a script depending on a set the script never creates, so
    // the selection the item was created with is emitted instead.
    public static class PythonRegionEmitter
    {
        // Methods                                                                                                                  
        public static string Emit(PythonJournalWriter writer, string regionName, RegionTypeEnum regionType,
                                  Selection creationData)
        {
            if (creationData != null && creationData.Nodes != null && creationData.Nodes.Count > 0)
                return PythonSelectionEmitter.Emit(writer, creationData);
            //
            if (regionType == RegionTypeEnum.WholeModel)
                return PythonJournalWriter.Join("pmx.create.region", PythonValueFormatter.Text(regionType.ToString()));
            //
            if (IsInternal(regionName, regionType))
                throw new NotSupportedException("the item points at the internal region '" + regionName +
                                                "' but carries no selection to rebuild it from");
            //
            if (regionType == RegionTypeEnum.None || regionType == RegionTypeEnum.Selection ||
                string.IsNullOrEmpty(regionName))
                throw new NotSupportedException("the item carries neither a named region nor a selection");
            //
            return PythonJournalWriter.Join("pmx.create.region", PythonValueFormatter.Text(regionType.ToString()),
                                            PythonValueFormatter.Text(regionName));
        }
        // A replace keeps the region it is not given, so a named region a rename or a remove took away earlier in
        // the history is left out, as a null, rather than named
        public static string EmitKept(PythonJournalWriter writer, string regionName, RegionTypeEnum regionType,
                                      Selection creationData, bool replace)
        {
            if (replace && IsRemoved(writer, regionName, regionType, creationData)) return null;
            //
            return Emit(writer, regionName, regionType, creationData);
        }
        public static bool IsRemoved(PythonJournalWriter writer, string regionName, RegionTypeEnum regionType,
                                     Selection creationData)
        {
            if (creationData != null && creationData.Nodes != null && creationData.Nodes.Count > 0) return false;
            //
            return writer.IsRemoved(GetCollection(regionType), regionName);
        }
        // A part is not followed: meshing and the geometry operations make parts under names the journal never writes
        private static string GetCollection(RegionTypeEnum regionType)
        {
            switch (regionType)
            {
                case RegionTypeEnum.NodeSetName: return "pmx.model.node_sets";
                case RegionTypeEnum.ElementSetName: return "pmx.model.element_sets";
                case RegionTypeEnum.SurfaceName: return "pmx.model.surfaces";
                case RegionTypeEnum.ReferencePointName: return "pmx.model.reference_points";
                default: return null;
            }
        }
        // A gravity, a centrifugal and a body flux load and the expansion region of a cyclic symmetry are picked as
        // parts, which is all the API takes for them, so a selection of another target an older API recorded would
        // only be refused when the journal replays
        public static void RefuseSelectionOtherThanParts(Selection creationData, string regionDescription)
        {
            if (creationData == null || creationData.Nodes == null || creationData.Nodes.Count == 0) return;
            if (creationData.SelectItem == vtkSelectItem.Part) return;
            //
            throw new NotSupportedException(regionDescription + " was recorded as a selection of " +
                                            creationData.SelectItem + " items, which only an older API took; the " +
                                            "API takes the parts the dialog picks, so the selection has no API form");
        }
        // The command keeps the name of the region only, and the set itself may be gone by the time the journal is
        // written, so the name decides: a user set or surface is refused the start of it (FeMesh.GetReservedNameError).
        // A reference point, a part and a mass section are never made from a selection, whatever they are called
        public static bool IsInternal(string regionName, RegionTypeEnum regionType)
        {
            if (regionType != RegionTypeEnum.NodeSetName && regionType != RegionTypeEnum.ElementSetName &&
                regionType != RegionTypeEnum.SurfaceName) return false;
            //
            return regionName != null && regionName.StartsWith(CaeMesh.Globals.InternalSelectionName);
        }
    }
}
