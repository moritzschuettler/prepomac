#PrePoMax Python Script
# Writes local_size_sweep.brep for Test_Model_Meshing_Local_Size_Sweep.py through GmshCommon (OCC kernel): a block of
# 15 x 10 x 24 with a pocket of 4 x 4 x 5 in the middle of its top face, a small block filling the pocket, and a plate
# of 15 x 2 x 24 under the block. The solids share the faces they touch. The plate can be swept, the block with the
# pocket cannot.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Local_Size_Sweep.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
import os
import sys
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32, Double, Tuple

OUT = os.environ.get("PMX_MODEL_DIR") or os.path.dirname(os.path.dirname(os.path.abspath(sys.argv[0])))
OCC = Gmsh.Model.OCC


def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def box(x, y, z, dx, dy, dz):
    corners = [OCC.AddPoint(x + px, y + py, z) for px, py in [(0, 0), (dx, 0), (dx, dy), (0, dy)]]
    lines = [OCC.AddLine(corners[k], corners[(k + 1) % 4]) for k in range(4)]
    base = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines))]))
    extruded = OCC.Extrude(dimtags(2, [base]), 0.0, 0.0, dz, None, Array[Int32]([]), Array[Double]([]), False)
    return [t.Item2 for t in extruded if t.Item1 == 3][0]


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
block = box(-7.5, -5.0, -12.0, 15.0, 10.0, 24.0)
pocket = box(-2.0, 1.0, -2.5, 4.0, 4.0, 5.0)
plate = box(-7.5, -7.0, -12.0, 15.0, 2.0, 24.0)
OCC.Fragment(dimtags(3, [block]), dimtags(3, [pocket, plate]), None, None, True, True)
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "local_size_sweep.brep"))
Gmsh.FinalizeAll()
print("written local_size_sweep.brep")
