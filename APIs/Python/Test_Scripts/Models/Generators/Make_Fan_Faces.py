#PrePoMax Python Script
# Writes fan_faces.brep for Test_Model_Meshing_Fan_Faces.py through GmshCommon (OCC kernel): plane shell faces of five
# and six sides side by side, one part each, 150 mm apart along x.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Fan_Faces.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
#   0  a regular pentagon of the radius 40
#   1  a regular hexagon of the radius 40
#   2  a house: a rectangle 60 x 40 under a roof with its ridge 25 above
#   3  a hexagon stretched to 100 x 50, its two long sides 60 long
#   4  a pentagon with one side an arc: a square of 60 with one corner cut by a quarter circle of the radius 30
#   5  a hexagon with a side 4 long, which leaves the two blocks beside it no room
import math
import os
import sys
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32, Double, Tuple

OUT = os.environ.get("PMX_MODEL_DIR") or os.path.dirname(os.path.dirname(os.path.abspath(sys.argv[0])))
OCC = Gmsh.Model.OCC
SPACING = 150.0


def polygon(index, points):
    x0 = index * SPACING
    ids = [OCC.AddPoint(x0 + x, y, 0.0) for x, y in points]
    lines = [OCC.AddLine(ids[i], ids[(i + 1) % len(ids)]) for i in range(len(ids))]
    return OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines))]))


def regular(n, r):
    return [(50 + r * math.cos(2 * math.pi * k / n + math.pi / 2), 40 + r * math.sin(2 * math.pi * k / n + math.pi / 2))
            for k in range(n)]


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
polygon(0, regular(5, 40))
polygon(1, regular(6, 40))
polygon(2, [(0, 0), (60, 0), (60, 40), (30, 65), (0, 40)])
polygon(3, [(20, 0), (80, 0), (100, 25), (80, 50), (20, 50), (0, 25)])
x0 = 4 * SPACING
ids = [OCC.AddPoint(x0 + x, y, 0.0) for x, y in [(0, 0), (60, 0), (60, 30), (30, 60), (0, 60)]]
middle = OCC.AddPoint(x0 + 60 - 30 * math.cos(math.pi / 4), 60 - 30 * math.sin(math.pi / 4), 0.0)
curves = [OCC.AddLine(ids[0], ids[1]), OCC.AddLine(ids[1], ids[2]), OCC.AddCircleArc(ids[2], middle, ids[3], False),
          OCC.AddLine(ids[3], ids[4]), OCC.AddLine(ids[4], ids[0])]
OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](curves))]))
polygon(5, [(0, 0), (60, 0), (62, 3.46), (60, 50), (0, 50), (-20, 25)])
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "fan_faces.brep"))
Gmsh.FinalizeAll()
print("written fan_faces.brep")
