#PrePoMax Python Script
# Writes patch_corners.brep for Test_Model_Meshing_Patch_Corners.py through GmshCommon (OCC kernel): the faces of
# the solids of revolve_split_cells.brep as one shell, the solids removed. Its plane face 38 is a web of the revolved
# bracket: ten edges round a hole of four arcs that comes within 0.9 of the vertex where two long shallow arcs meet.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Patch_Corners.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
import os
import sys
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32, Tuple

MODELS = os.path.dirname(os.path.dirname(os.path.abspath(sys.argv[0])))
OUT = os.environ.get("PMX_MODEL_DIR") or MODELS
OCC = Gmsh.Model.OCC

Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
OCC.ImportShapes(os.path.join(MODELS, "revolve_split_cells.brep"), None, True, "")
OCC.Synchronize()
volumes = [t.Item2 for t in OCC.GetEntities(3)]
OCC.Remove(Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](3, t) for t in volumes]), False)
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "patch_corners.brep"))
Gmsh.FinalizeAll()
print("written patch_corners.brep")
