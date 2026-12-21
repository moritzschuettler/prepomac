#PrePoMax Python Script
# Writes boundary_row_faces.brep for Test_Model_Meshing_Boundary_Rows.py through GmshCommon (OCC kernel): shell faces
# side by side, one part each, 150 mm apart along x, whose free meshes get rows of quads along their edges.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Boundary_Row_Faces.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
#   0  a plate 100 x 60 with a V notch of 40 degrees in its top side, a round hole of the radius 8 and a straight edge
#      inside it from (60, 15) to (85, 35)
#   1  a zone of a sphere of the radius 50 between the elevations 10 and 60 degrees: two round loops and a seam
#   2  a quarter of a cylinder wall of the radius 50 and the height 60 about z, with an arc inside it at the height 30
#      from 25 to 65 degrees
#   3  a ring segment between the radii 40 and 50 turning through 120 degrees, a face two elements thin
#   4  an L of 60 x 60 with a square of 30 cut from one corner: a corner turning 270 degrees into the face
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


def dim_tags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def point(index, p):
    return OCC.AddPoint(index * SPACING + p[0], p[1], p[2] if len(p) > 2 else 0.0)


def polar(index, r, angle_deg, z):
    a = math.radians(angle_deg)
    return point(index, (r * math.cos(a), r * math.sin(a), z))


def revolve(index, curve, angle_deg):
    """The surface the curve sweeps round the axis along z through the origin of the shape."""
    out = OCC.Revolve(dim_tags(1, [curve]), index * SPACING, 0.0, 0.0, 0.0, 0.0, 1.0, math.radians(angle_deg), None,
                      Array[Int32]([]), Array[Double]([]), False)
    return [t.Item2 for t in out if t.Item1 == 2][0]


def surface(loops):
    return OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](curves)) for curves in loops]))


def embed(face, curves):
    OCC.Fragment(dim_tags(2, [face]), dim_tags(1, curves), None, None, True, True)


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
# The plate
p = [point(0, q) for q in [(0, 0), (100, 0), (100, 60), (40, 60), (30, 60 - 10 / math.tan(math.radians(20))),
                           (20, 60), (0, 60)]]
outer = [OCC.AddLine(p[i], p[(i + 1) % len(p)]) for i in range(len(p))]
c = [point(0, q) for q in [(33, 22), (25, 30), (17, 22), (25, 14)]]
centre = point(0, (25, 22))
hole = [OCC.AddCircleArc(c[0], centre, c[1], True), OCC.AddCircleArc(c[1], centre, c[2], True),
        OCC.AddCircleArc(c[2], centre, c[3], True), OCC.AddCircleArc(c[3], centre, c[0], True)]
embed(surface([outer, hole]), [OCC.AddLine(point(0, (60, 15)), point(0, (85, 35)))])
# The zone of a sphere


def on_sphere(index, r, angle_deg, elevation_deg):
    e = math.radians(elevation_deg)
    return polar(index, r * math.cos(e), angle_deg, r * math.sin(e))


revolve(1, OCC.AddCircleArc(on_sphere(1, 50, 0, 10), on_sphere(1, 50, 0, 35), on_sphere(1, 50, 0, 60), False), 360)
# The quarter of a cylinder wall with an arc inside it
wall = revolve(2, OCC.AddLine(polar(2, 50, 0, 0), polar(2, 50, 0, 60)), 90)
embed(wall, [OCC.AddCircleArc(polar(2, 50, 25, 30), polar(2, 50, 45, 30), polar(2, 50, 65, 30), False)])
# The thin ring segment
q = [polar(3, r, a, 0) for r, a in [(50, 30), (50, 150), (40, 150), (40, 30)]]
centre = point(3, (0, 0))
surface([[OCC.AddCircleArc(q[0], centre, q[1], True), OCC.AddLine(q[1], q[2]),
          OCC.AddCircleArc(q[2], centre, q[3], True), OCC.AddLine(q[3], q[0])]])
# The L
p = [point(4, q) for q in [(0, 0), (60, 0), (60, 30), (30, 30), (30, 60), (0, 60)]]
surface([[OCC.AddLine(p[i], p[(i + 1) % len(p)]) for i in range(len(p))]])
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "boundary_row_faces.brep"))
Gmsh.FinalizeAll()
print("written boundary_row_faces.brep")
