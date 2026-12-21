#PrePoMax Python Script
# Writes patch_faces.brep for Test_Model_Meshing_Patch_Faces.py through GmshCommon (OCC kernel): plane shell faces
# that no single grid covers, side by side, one part each, 150 mm apart along x.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Patch_Faces.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
#   0  a rod: a shaft 20 wide and 60 long ending in a round eye of the radius 15 with a hole of the radius 7
#   1  a square of 100 with a semicircular notch of the radius 20 in the middle of its top side
import math
import os
import sys
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32

OUT = os.environ.get("PMX_MODEL_DIR") or os.path.dirname(os.path.dirname(os.path.abspath(sys.argv[0])))
OCC = Gmsh.Model.OCC
SPACING = 150.0


def point(x0, p):
    return OCC.AddPoint(x0 + p[0], p[1], 0.0)


def surface(loops):
    return OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](curves)) for curves in loops]))


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
# The rod
x0 = 0.0
y1 = 75 - math.sqrt(15 ** 2 - 10 ** 2)
p = [point(x0, q) for q in [(40, 0), (60, 0), (60, y1), (40, y1)]]
top = point(x0, (50, 90))
outer = [OCC.AddLine(p[0], p[1]), OCC.AddLine(p[1], p[2]), OCC.AddCircleArc(p[2], top, p[3], False),
         OCC.AddLine(p[3], p[0])]
h = [point(x0, q) for q in [(57, 75), (50, 82), (43, 75), (50, 68)]]
hole = [OCC.AddCircleArc(h[0], h[1], h[2], False), OCC.AddCircleArc(h[2], h[3], h[0], False)]
surface([outer, hole])
# The notched square
x0 = SPACING
p = [point(x0, q) for q in [(0, 0), (100, 0), (100, 100), (70, 100), (30, 100), (0, 100)]]
bottom = point(x0, (50, 80))
surface([[OCC.AddLine(p[0], p[1]), OCC.AddLine(p[1], p[2]), OCC.AddLine(p[2], p[3]),
          OCC.AddCircleArc(p[3], bottom, p[4], False), OCC.AddLine(p[4], p[5]), OCC.AddLine(p[5], p[0])]])
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "patch_faces.brep"))
Gmsh.FinalizeAll()
print("written patch_faces.brep")
