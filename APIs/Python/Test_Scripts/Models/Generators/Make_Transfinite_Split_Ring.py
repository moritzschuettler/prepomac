#PrePoMax Python Script
# Writes transfinite_split_ring.brep for Test_Model_Meshing_Transfinite_Split_Ring.py, through GmshCommon (OCC
# kernel): an open shell of four walls standing in a ring around a square of side A, and a triangle on top of the
# front wall.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Transfinite_Split_Ring.py -g No -x Yes -w <work folder>
#  The files go to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
# The front wall (y = 0) and the left wall (x = 0) are A high, the right wall (x = A) 2A, and the back wall (y = A)
# slopes from 2A down to A. The triangle stands on the front wall and leans on the right wall, whose front side is
# split at the height A into the edge it shares with the front wall and the one it shares with the triangle. Going
# round the ring, the opposite sides of the walls ask the front side of the right wall for as many elements as its
# lower edge alone carries, so its upper edge would be left with none.
import os
import sys
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32, Tuple

OUT = os.environ.get("PMX_MODEL_DIR") or os.path.dirname(os.path.dirname(os.path.abspath(sys.argv[0])))
OCC = Gmsh.Model.OCC
A = 20.0


def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def polygon(points):
    ids = [OCC.AddPoint(x * A, y * A, z * A) for x, y, z in points]
    lines = [OCC.AddLine(ids[i], ids[(i + 1) % len(ids)]) for i in range(len(ids))]
    return OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines))]))


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
faces = [polygon([(0, 0, 0), (1, 0, 0), (1, 0, 1), (0, 0, 1)]),
         polygon([(0, 0, 1), (1, 0, 1), (1, 0, 2)]),
         polygon([(1, 0, 0), (1, 1, 0), (1, 1, 2), (1, 0, 2), (1, 0, 1)]),
         polygon([(1, 1, 0), (0, 1, 0), (0, 1, 1), (1, 1, 2)]),
         polygon([(0, 1, 0), (0, 0, 0), (0, 0, 1), (0, 1, 1)])]
OCC.Fragment(dimtags(2, faces[:1]), dimtags(2, faces[1:]), None, None, True, True)
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "transfinite_split_ring.brep"))
Gmsh.FinalizeAll()
print("written transfinite_split_ring.brep")
