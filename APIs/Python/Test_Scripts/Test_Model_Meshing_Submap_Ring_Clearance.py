#PrePoMax Python Script
#Checks the emitted submapped quads of a two-hole OCC plate with prescribed boundary counts.
#The closest point on its bottom edge lies halfway between two mesh nodes.
#A second plate has room for both rings, and its graded grid passes with two rings of quads around both holes (it
#passed with the smaller hole unringed only, before the rings were two).
#
#  PrePoMax.com -u MM_TON_S_C --script Test_Model_Meshing_Submap_Ring_Clearance.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
from collections import Counter

import clr
clr.AddReference('CaeMesh')
clr.AddReference('GmshCommon')
from CaeMesh import GmshSubmapMesher, SubmapFace, SubmapFaceDetector
from GmshCommon import Gmsh
from System import Array, Int32


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def curve_nodes(curves):
    nodes = {}
    for curve in curves:
        tags, xyz = Gmsh.Model.Mesh.GetNodes(None, None, 1, curve, True, False)
        nodes.update((tag.ToInt64(), tuple(xyz[3 * i + d] for d in range(3))) for i, tag in enumerate(tags))
    return nodes


def plate(width, height, nx, ny, circles, grading=(1., 1., 1., 1.)):
    occ = Gmsh.Model.OCC
    outer = [occ.AddPoint(x, y, 0.) for x, y in [(0, 0), (width, 0), (width, height), (0, height)]]
    edges = [occ.AddLine(outer[i], outer[(i + 1) % 4]) for i in range(4)]
    loops = [occ.AddCurveLoop(Array[Int32](edges))]
    hole_edges = []
    hole_vertices = []
    for x, y, r, count in circles:
        centre = occ.AddPoint(x, y, 0.)
        vertices = [occ.AddPoint(x + dx, y + dy, 0.) for dx, dy in [(r, 0), (0, r), (-r, 0), (0, -r)]]
        arcs = [occ.AddCircleArc(vertices[i], centre, vertices[(i + 1) % 4], True) for i in range(4)]
        loops.append(occ.AddCurveLoop(Array[Int32](arcs)))
        hole_vertices.append(vertices)
        hole_edges.append(arcs)
    surface = occ.AddPlaneSurface(Array[Int32](loops))
    occ.Synchronize()
    holes = []
    for vertices, arcs, (_, _, _, count) in zip(hole_vertices, hole_edges, circles):
        holes.append(SubmapFace(surface, vertices, arcs, [0] * 4, [180.] * 4, None, None, True))
        for arc in arcs:
            Gmsh.Model.Mesh.SetTransfiniteCurve(arc, count // 4 + 1)
    for edge, count, ratio in zip(edges, [nx, ny, nx, ny], grading):
        Gmsh.Model.Mesh.SetTransfiniteCurve(edge, count + 1, "Progression", ratio)
    Gmsh.Model.Mesh.Generate(1)
    face = SubmapFace(surface, outer, edges, [0, 1, 2, 3], [90.] * 4, None, Array[SubmapFace](holes))
    return face, edges, hole_edges


def check_mesh(face, edges, hole_edges, expected_rings, expected_quads):
    curves = edges + [arc for hole in hole_edges for arc in hole]
    boundary = curve_nodes(curves)
    ok, corner_quality, reason = GmshSubmapMesher.Evaluate(face, 0., None)
    check(ok and corner_quality >= SubmapFaceDetector.MinScaledJacobian, "grid evaluation: %s (%s)" % (corner_quality, reason))
    ok, reason = GmshSubmapMesher.Mesh(face, True, None)
    check(ok, "the submapped grid was refused: " + str(reason))
    types, tags, nodes = Gmsh.Model.Mesh.GetElements(None, None, None, 2, face.FaceId)
    check(list(types) == [3], "the face must contain only four-node quads")
    valence = Counter(tag.ToInt64() for tag in nodes[0])
    for arcs, ring in zip(hole_edges, expected_rings):
        incident = Counter(valence[node] for node in curve_nodes(arcs))
        if ring:
            check(set(incident) == {2}, "expected a ring, got boundary valences " + str(incident))
        else:
            check(set(incident) == {2, 3} and incident[3] == 4, "expected four unringed corners, got " + str(incident))
    check(len(tags[0]) == expected_quads, "unexpected quad count: " + str(len(tags[0])))
    check(curve_nodes(curves) == boundary, "the boundary node tags or coordinates changed")
    quality = min(Gmsh.Model.Mesh.GetElementQualities(tags[0], None, "minSJ"))
    check(quality >= SubmapFaceDetector.MinScaledJacobian, "minimum scaled Jacobian " + str(quality))
    print("%d quads, worst corner %.4f, Gmsh minSJ %.4f" % (expected_quads, corner_quality, quality))


def midpoint():
    circles = [(10., 4.1, 2., 8), (30., 12., 2., 8)]
    face, edges, holes = plate(40, 24, 10, 6, circles)
    bottom = sorted(xyz[0] for xyz in curve_nodes([edges[0]]).values())
    left, right = max(x for x in bottom if x < 10), min(x for x in bottom if x > 10)
    check(abs((left + right) / 2 - 10) < 1.e-7, "closest point must bisect a boundary interval")
    node_room = math.hypot(10 - left, 4.1) - 2
    threshold = GmshSubmapMesher.MinRingRoom * 4 * math.sin(math.pi / 8)
    check(4.1 - 2 < threshold < node_room, "the curve and node measurements must give opposite ring decisions")
    check_mesh(face, edges, holes, [False, True], 68)


def retry(reverse):
    circles = [(9., 10., 4., 16), (30., 12., 2., 8)]
    # Both circles are closer to the plate edges than to one another, even with the one-third thickness allowance.
    for room, (_, _, r, n) in zip([5., 8.], circles):
        check(room > GmshSubmapMesher.MinRingRoom * 2 * r * math.sin(math.pi / n), "both rings must be eligible")
    if reverse:
        circles.reverse()
    face, edges, holes = plate(40, 24, 8, 9, circles, (1., 0.9, 0.85, 1.1))
    check_mesh(face, edges, holes, [True, True], 100)


Gmsh.Initialize()
try:
    Gmsh.Option.SetNumber("General.Terminal", 0)
    Gmsh.Model.Add("midpoint")
    midpoint()
    for reverse in (False, True):
        Gmsh.Clear()
        Gmsh.Model.Add("graded")
        retry(reverse)
finally:
    Gmsh.FinalizeAll()
print("TEST PASSED")
