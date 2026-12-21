#PrePoMax Python Script
# Writes patch_listings.brep for Test_Model_Meshing_Patch_Listings.py through GmshCommon (OCC kernel): the two plane
# faces of patch_faces.brep, each made several times, one part each, 150 mm apart along x, its loops listed from
# another vertex or the other way round and the face turned or mirrored in its plane. Every curve is made in the
# direction its loop runs it, so the loops of the face start and turn as listed.
#
#  PrePoMax.com -u MM_TON_S_C --script Make_Patch_Listings.py -g No -x Yes -w <work folder>
#  The file goes to the folder in PMX_MODEL_DIR, or to the Models folder above this script when it is not set.
#
#  The rod (a shaft 20 wide and an eye of the radius 15 with a hole of the radius 7), part by part: the outer loop and
#  the hole from their vertex 0 forward; the outer loop from vertex 2 and the hole from vertex 1; the outer loop from
#  vertex 3; both backward; both backward from vertex 1 with the face turned by 90 degrees; the face mirrored
#  across the line x = 50 of its plane, listed as the first.
#  The square of 100 with a semicircular notch of the radius 20: its loop from vertex 0 forward; from vertex 3; backward
#  from vertex 1 with the face mirrored.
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
Y1 = 75 - math.sqrt(15 ** 2 - 10 ** 2)
# A loop: its vertices, each with the middle of the arc to the next one or None for a line
ROD = [[((40, 0), None), ((60, 0), None), ((60, Y1), (50, 90)), ((40, Y1), None)],
       [((57, 75), (50, 82)), ((43, 75), (50, 68))]]
SQUARE = [[((0, 0), None), ((100, 0), None), ((100, 100), None), ((70, 100), (50, 80)), ((30, 100), None),
           ((0, 100), None)]]
# A variant: per loop the vertex it starts at and whether it runs backward, and how the face lies in its plane
ROD_VARIANTS = [([(0, False), (0, False)], "as drawn"), ([(2, False), (1, False)], "as drawn"),
                ([(3, False), (0, False)], "as drawn"), ([(0, True), (0, True)], "as drawn"),
                ([(1, True), (1, True)], "turned"), ([(0, False), (0, False)], "mirrored")]
SQUARE_VARIANTS = [([(0, False)], "as drawn"), ([(3, False)], "as drawn"), ([(1, True)], "mirrored")]


def place(p, placement, dx):
    """The point of the face as drawn, turned by 90 degrees about (50, 50) or mirrored across x = 50, moved by dx."""
    x, y = p
    if placement == "turned": x, y = 100 - y, x
    elif placement == "mirrored": x = 100 - x
    return OCC.AddPoint(dx + x, y, 0.0)


def make(loops, listing, placement, dx):
    curve_loops = []
    for segments, (start, backward) in zip(loops, listing):
        n = len(segments)
        points = [place(vertex, placement, dx) for vertex, _ in segments]
        curves = []
        for k in range(n):
            if not backward:
                i = (start + k) % n
                a, b, middle = i, (i + 1) % n, segments[i][1]
            else:
                i = (start - k) % n
                a, b, middle = i, (i - 1) % n, segments[(i - 1) % n][1]
            if middle is None: curves.append(OCC.AddLine(points[a], points[b]))
            else: curves.append(OCC.AddCircleArc(points[a], place(middle, placement, dx), points[b], False))
        curve_loops.append(OCC.AddCurveLoop(Array[Int32](curves)))
    OCC.AddPlaneSurface(Array[Int32](curve_loops))


Gmsh.Initialize()
Gmsh.Option.SetNumber("General.Terminal", 0)
Gmsh.Model.Add("m")
number = 0
for loops, variants in ((ROD, ROD_VARIANTS), (SQUARE, SQUARE_VARIANTS)):
    for listing, placement in variants:
        make(loops, listing, placement, SPACING * number)
        OCC.Synchronize()
        number += 1
Gmsh.Write(os.path.join(OUT, "patch_listings.brep"))
Gmsh.FinalizeAll()
print("written patch_listings.brep")
