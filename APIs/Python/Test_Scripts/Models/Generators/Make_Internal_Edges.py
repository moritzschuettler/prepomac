#PrePoMax Python Script
# Writes internal_edges.brep for Test_Model_Meshing_Internal_Edges.py through GmshCommon (OCC kernel): plane shell
# faces side by side, one part each, 150 mm apart along x, every one with an edge or two lying inside it.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Internal_Edges.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
#   0  a plate 100 x 40 with an edge from (30, 0) to (30, 12), which leaves a side at a right angle
#   1  the plate with an edge from (30, 20) to (70, 20), which touches no side
#   2  the plate with a rib 40 x 15 standing on the line from (30, 20) to (70, 20)
#   3  the plate with an edge from (30, 0) to (45, 15), which leaves a side at 45 degrees
#   4  an L of the legs 100 x 40 and 40 x 100 with an edge from (70, 0) to (70, 12)
#   5  an annulus of r 30 and r 15 with an edge from (30, 0) to (22, 0)
#   6  the plate with an edge from (30, 0) to (30, 12) and one from there to (50, 12)
#   7  a triangle of the corners (0, 0), (100, 0) and (50, 80) with an edge from (50, 0) to (50, 12)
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
PLATE = [(0, 0), (100, 0), (100, 40), (0, 40)]


def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def polygon(index, points):
    x0 = index * SPACING
    ids = [OCC.AddPoint(x0 + p[0], p[1], 0.0 if len(p) < 3 else p[2]) for p in points]
    lines = [OCC.AddLine(ids[i], ids[(i + 1) % len(ids)]) for i in range(len(ids))]
    return OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines))]))


def chain(index, points):
    x0 = index * SPACING
    ids = [OCC.AddPoint(x0 + x, y, 0.0) for x, y in points]
    return [OCC.AddLine(ids[i], ids[i + 1]) for i in range(len(ids) - 1)]


def closed_circle(cx, cy, r):
    point = OCC.AddPoint(cx - r, cy, 0.0)
    out = OCC.Revolve(dimtags(0, [point]), cx, cy, 0.0, 0.0, 0.0, 1.0, 2 * math.pi, None, Array[Int32]([]),
                      Array[Double]([]), False)
    return [t.Item2 for t in out if t.Item1 == 1]


def embed(face, lines):
    OCC.Fragment(dimtags(2, [face]), dimtags(1, lines), None, None, True, True)


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
embed(polygon(0, PLATE), chain(0, [(30, 0), (30, 12)]))
embed(polygon(1, PLATE), chain(1, [(30, 20), (70, 20)]))
plate = polygon(2, PLATE)
rib = polygon(2, [(30, 20, 0), (70, 20, 0), (70, 20, 15), (30, 20, 15)])
OCC.Fragment(dimtags(2, [plate]), dimtags(2, [rib]), None, None, True, True)
embed(polygon(3, PLATE), chain(3, [(30, 0), (45, 15)]))
embed(polygon(4, [(0, 0), (100, 0), (100, 40), (40, 40), (40, 100), (0, 100)]), chain(4, [(70, 0), (70, 12)]))
outer = OCC.AddCurveLoop(Array[Int32](closed_circle(5 * SPACING, 0.0, 30.0)))
inner = OCC.AddCurveLoop(Array[Int32](closed_circle(5 * SPACING, 0.0, 15.0)))
embed(OCC.AddPlaneSurface(Array[Int32]([outer, inner])), chain(5, [(30, 0), (22, 0)]))
embed(polygon(6, PLATE), chain(6, [(30, 0), (30, 12), (50, 12)]))
embed(polygon(7, [(0, 0), (100, 0), (50, 80)]), chain(7, [(50, 0), (50, 12)]))
OCC.Synchronize()
Gmsh.Write(os.path.join(OUT, "internal_edges.brep"))
Gmsh.FinalizeAll()
print("written internal_edges.brep")
