#PrePoMax Python Script
# Writes internal_edges_curved.brep for Test_Model_Meshing_Internal_Edges.py through GmshCommon (OCC kernel): curved
# shell faces and a disc side by side, one part each, 150 mm apart along x, every one with an edge lying inside it.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Internal_Edges_Curved.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
#   0  a quarter of a cylinder of r 50, 60 high, with an edge 12 long that leaves its lower rim along the axis
#   1  the quarter with an arc from 20 to 60 degrees at the height 30, which touches no side
#   2  the quarter with a rib 30 x 15 standing on a line along the axis from the height 15 to 45
#   3  a full cylinder of r 30, 60 high, with an edge 12 long that leaves its lower rim along the axis, away from
#      its seam
#   4  a hemisphere of r 40 with an edge that leaves its rim along a meridian by 15 degrees, away from its seam
#   5  a quarter of a cone frustum of r 50 and r 30, 60 high, with an edge 12 long that leaves its lower rim along
#      the slope
#   6  a plane disc of r 30 with an edge 8 long that leaves its circle towards the centre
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


def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def revolve(index, curve, angle_deg):
    """The surface the curve sweeps round the axis along z through the centre of the shape."""
    out = OCC.Revolve(dimtags(1, [curve]), index * SPACING, 0.0, 0.0, 0.0, 0.0, 1.0, math.radians(angle_deg), None,
                      Array[Int32]([]), Array[Double]([]), False)
    return [t.Item2 for t in out if t.Item1 == 2][0]


def point(index, r, angle_deg, z):
    a = math.radians(angle_deg)
    return OCC.AddPoint(index * SPACING + r * math.cos(a), r * math.sin(a), z)


def line(index, start, end):
    return OCC.AddLine(point(index, *start), point(index, *end))


def embed(face, curves):
    OCC.Fragment(dimtags(2, [face]), dimtags(1, curves), None, None, True, True)


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
embed(revolve(0, line(0, (50, 0, 0), (50, 0, 60)), 90), [line(0, (50, 40, 0), (50, 40, 12))])
embed(revolve(1, line(1, (50, 0, 0), (50, 0, 60)), 90),
      [OCC.AddCircleArc(point(1, 50, 20, 30), point(1, 50, 40, 30), point(1, 50, 60, 30), False)])
wall = revolve(2, line(2, (50, 0, 0), (50, 0, 60)), 90)
corners = [point(2, 50, 40, 15), point(2, 50, 40, 45), point(2, 65, 40, 45), point(2, 65, 40, 15)]
loop = OCC.AddCurveLoop(Array[Int32]([OCC.AddLine(corners[i], corners[(i + 1) % 4]) for i in range(4)]))
OCC.Fragment(dimtags(2, [wall]), dimtags(2, [OCC.AddPlaneSurface(Array[Int32]([loop]))]), None, None, True, True)
embed(revolve(3, line(3, (30, 0, 0), (30, 0, 60)), 360), [line(3, (30, 120, 0), (30, 120, 12))])


def on_sphere(index, r, angle_deg, elevation_deg):
    e = math.radians(elevation_deg)
    return point(index, r * math.cos(e), angle_deg, r * math.sin(e))


arc = OCC.AddCircleArc(on_sphere(4, 40, 0, 0), on_sphere(4, 40, 0, 45), on_sphere(4, 40, 0, 90), False)
meridian = OCC.AddCircleArc(on_sphere(4, 40, 120, 0), on_sphere(4, 40, 120, 7.5), on_sphere(4, 40, 120, 15), False)
embed(revolve(4, arc, 360), [meridian])
embed(revolve(5, line(5, (50, 0, 0), (30, 0, 60)), 90),
      [line(5, (50, 40, 0), (50 - 20 * 12 / math.hypot(20, 60), 40, 60 * 12 / math.hypot(20, 60)))])
circle = OCC.Revolve(dimtags(0, [point(6, 30, 180, 0)]), 6 * SPACING, 0.0, 0.0, 0.0, 0.0, 1.0, 2 * math.pi, None,
                     Array[Int32]([]), Array[Double]([]), False)
disc = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32]([t.Item2 for t in circle if t.Item1 == 1]))]))
embed(disc, [line(6, (30, 0, 0), (22, 0, 0))])
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "internal_edges_curved.brep"))
Gmsh.FinalizeAll()
print("written internal_edges_curved.brep")
