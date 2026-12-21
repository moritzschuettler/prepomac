#PrePoMax Python Script
# Writes curved_patch_faces.brep for Test_Model_Meshing_Curved_Patch_Faces.py through GmshCommon (OCC kernel): curved
# shell faces that no single grid covers, side by side, one part each, 300 mm apart along x: segments of surfaces of
# revolution about an axis along z through x = 300 i, from -45 to 45 degrees, and a B-spline sheet, each with a round
# notch or hole cut by a cylinder.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Curved_Patch_Faces.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
#   0  a cylinder of r 80, 100 high, with a notch of the radius 20 in the middle of its top rim
#   1  a cylinder of r 80, 100 high, with a hole of the radius 12 whose centre is 22 below its top rim, -15 degrees off
#      its middle
#   2  a cone frustum of r 80 at z 0 and r 50 at z 100 with a hole of the radius 12 at the height 65, 15 degrees off
#      its middle
#   3  a sphere of r 80 from -30 to 30 degrees of latitude with a hole of the radius 10 at 12 degrees of latitude,
#      -15 degrees off its middle
#   4  a bicubic B-spline sheet of 4 x 4 poles over 120 x 100 arched up to 60 along z, with a hole of the radius
#      12 along z through (42, 28), 22 from its side
#   5  to 7  the faces 1 to 3 with the rim of the hole made of four edges, quarter circles, instead of one
import math
import os
import sys
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32, Double, Tuple

OUT = os.environ.get("PMX_MODEL_DIR") or os.path.dirname(os.path.dirname(os.path.abspath(sys.argv[0])))
OCC = Gmsh.Model.OCC
SPACING = 300.0
HALF_ANGLE = math.radians(45)


def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def no_ints():
    return Array[Int32]([])


def no_doubles():
    return Array[Double]([])


def surfaces():
    OCC.Synchronize()
    return set(t.Item2 for t in OCC.GetEntities(2))


def point(cx, r, z):
    """The point at the radius r and the height z in the plane of the angle -45 degrees about the axis at cx."""
    return OCC.AddPoint(cx + r * math.cos(-HALF_ANGLE), r * math.sin(-HALF_ANGLE), z)


def revolve(cx, curve):
    out = OCC.Revolve(dimtags(1, [curve]), cx, 0.0, 0.0, 0.0, 0.0, 1.0, 2 * HALF_ANGLE, None, no_ints(), no_doubles(),
                      False)
    return [t.Item2 for t in out if t.Item1 == 2][0]


def cut(face, start, d, radius, num_of_rim_edges=1):
    """Cuts from the face the round hole a cylinder of the radius makes that runs from the start 120 along the unit
    direction d, its rim of as many arcs as asked, and keeps the largest piece."""
    existing = surfaces() - set([face])
    other = [0.0, 0.0, 1.0] if abs(d[2]) < 0.9 else [1.0, 0.0, 0.0]
    radial = [d[1] * other[2] - d[2] * other[1], d[2] * other[0] - d[0] * other[2], d[0] * other[1] - d[1] * other[0]]
    rl = math.sqrt(sum(c * c for c in radial))
    rim = OCC.AddPoint(*[start[k] + radius * radial[k] / rl for k in range(3)])
    curves = []
    for _ in range(num_of_rim_edges):
        out = OCC.Revolve(dimtags(0, [rim]), start[0], start[1], start[2], d[0], d[1], d[2],
                          2 * math.pi / num_of_rim_edges, None, no_ints(), no_doubles(), False)
        curves += [t.Item2 for t in out if t.Item1 == 1]
        rim = [t.Item2 for t in out if t.Item1 == 0][0]
    disc = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](curves))]))
    tool = OCC.Extrude(dimtags(2, [disc]), 120 * d[0], 120 * d[1], 120 * d[2], None, no_ints(), no_doubles(), False)
    volumes = [t.Item2 for t in tool if t.Item1 == 3]
    OCC.Fragment(dimtags(2, [face]), dimtags(3, volumes), None, None, True, True)
    OCC.Synchronize()
    OCC.Remove(dimtags(3, [t.Item2 for t in OCC.GetEntities(3)]), True)
    new = [tag for tag in surfaces() if tag not in existing]
    keep = max(new, key=lambda tag: OCC.GetMass(2, tag, 0.0))
    OCC.Remove(dimtags(2, [tag for tag in new if tag != keep]), True)
    OCC.Synchronize()


def cut_radially(cx, face, azimuth_deg, z, radius, num_of_rim_edges=1):
    """Cuts the hole of a cylinder that runs from the axis at the height z out along the azimuth."""
    a = math.radians(azimuth_deg)
    d = [math.cos(a), math.sin(a), 0.0]
    cut(face, [cx + 20 * d[0], 20 * d[1], z], d, radius, num_of_rim_edges)


def cylinder(cx):
    return revolve(cx, OCC.AddLine(point(cx, 80, 0), point(cx, 80, 100)))


def cylinder_notch(cx):
    cut_radially(cx, cylinder(cx), 0.0, 100.0, 20.0)


def cylinder_hole(cx, num_of_rim_edges=1):
    cut_radially(cx, cylinder(cx), -15.0, 78.0, 12.0, num_of_rim_edges)


def cone_hole(cx, num_of_rim_edges=1):
    face = revolve(cx, OCC.AddLine(point(cx, 80, 0), point(cx, 50, 100)))
    cut_radially(cx, face, 15.0, 65.0, 12.0, num_of_rim_edges)


def sphere_hole(cx, num_of_rim_edges=1):
    lat = math.radians(30)
    arc = OCC.AddCircleArc(point(cx, 80 * math.cos(lat), -80 * math.sin(lat)), OCC.AddPoint(cx, 0.0, 0.0),
                           point(cx, 80 * math.cos(lat), 80 * math.sin(lat)), True)
    face = revolve(cx, arc)
    a, e = math.radians(-15), math.radians(12)
    d = [math.cos(e) * math.cos(a), math.cos(e) * math.sin(a), math.sin(e)]
    cut(face, [cx + 20 * d[0], 20 * d[1], 20 * d[2]], d, 10.0, num_of_rim_edges)


def bspline_hole(cx):
    bumps = [[0, 5, -5, 0], [50, 60, 45, 40], [45, 55, 60, 45], [0, -10, 5, 0]]
    poles = [OCC.AddPoint(cx + 40 * i, -50 + 100.0 * j / 3, bumps[i][j]) for j in range(4) for i in range(4)]
    face = OCC.AddBSplineSurface(Array[Int32](poles), 4, -1, 3, 3, Array[Double]([]))
    cut(face, [cx + 42, 28.0, -60.0], [0.0, 0.0, 1.0], 12.0)


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
SHAPES = [cylinder_notch, cylinder_hole, cone_hole, sphere_hole, bspline_hole,
          lambda cx: cylinder_hole(cx, 4), lambda cx: cone_hole(cx, 4), lambda cx: sphere_hole(cx, 4)]
for i, make in enumerate(SHAPES):
    make(SPACING * i)
OCC.Synchronize()
for t in OCC.GetEntities(2):
    print("surface", t.Item2, Gmsh.Model.GetType(2, t.Item2), "area", round(OCC.GetMass(2, t.Item2, 0.0), 2))
Gmsh.Write(os.path.join(OUT, "curved_patch_faces.brep"))
Gmsh.FinalizeAll()
print("written curved_patch_faces.brep")
