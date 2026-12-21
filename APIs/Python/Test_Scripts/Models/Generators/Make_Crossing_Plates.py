#PrePoMax Python Script
# Generates crossing_plates.brep through GmshCommon (OCC kernel): two flat plates that cross along a line, a plate in
# z = 0 spanning x 0..100 and y 0..60, and a plate in y = 30 spanning x 0..100 and z -20..20.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Crossing_Plates.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
import os
import sys
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32

OUT = os.environ.get("PMX_MODEL_DIR") or os.path.dirname(os.path.dirname(os.path.abspath(sys.argv[0])))
OCC = Gmsh.Model.OCC


def plate(points):
    ids = [OCC.AddPoint(x, y, z) for x, y, z in points]
    lines = [OCC.AddLine(ids[i], ids[(i + 1) % len(ids)]) for i in range(len(ids))]
    loop = OCC.AddCurveLoop(Array[Int32](lines))
    return OCC.AddPlaneSurface(Array[Int32]([loop]))


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
plate([(0, 0, 0), (100, 0, 0), (100, 60, 0), (0, 60, 0)])
plate([(0, 30, -20), (100, 30, -20), (100, 30, 20), (0, 30, 20)])
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "crossing_plates.brep"))
Gmsh.FinalizeAll()
print("written crossing_plates.brep")
