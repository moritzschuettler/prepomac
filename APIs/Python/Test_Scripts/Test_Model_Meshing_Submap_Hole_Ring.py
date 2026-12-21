#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the ring of quads around a round hole of a submapped face, on a plane and on a curved face, as a shell and as
#the source of a sweep. A hole whose loop is a circle in its own plane is round (SubmapFaceDetector.IsRoundLoop): the
#rim of a hole drilled along a radius into a cylinder is a circle in the plane normal to the drill, though not in the
#plane of the outer loop of its face. With room beside it a round hole is meshed with rings of quads around it
#(GmshSubmapMesher.GetRingLoops): every node of the hole is a node of two quads, and the four corners of its square
#in the lattice, inner nodes of five quads, lie on the outer side of the rings, so they are the only inner nodes
#without four quads.
#
#  - written by gmsh into a temporary folder as a BREP, one part each, 300 apart along x:
#      0  a band, the quarter of a thick cylinder of r 80 to 100, 100 high, from -45 to 45 degrees about the z axis,
#         with a hole of r 12 drilled radially through it 22 below its top, -15 degrees off its middle, its rims four
#         quarter circles, swept from its inner face (Test_Model_Meshing_Sweep_Shell_Parity); the rim lies 2.3 % of
#         its radius off the circle fitted in the plane of the outer loop of the face, which left it not round;
#      1  the inner face of the band alone, a shell;
#      2  a plate 60 x 40 with a centred round hole of r 10, its rim four quarter circles, a shell;
#      3  the plate extruded by 10, swept from its bottom;
#      4  a plate 60 x 40 with a round hole of r 10 whose rim lies 1 from its left side, a shell: no room for a ring;
#      5  the inner face of the band with its hole 2 below its top, a shell: a face whose grid leaves the hole no
#         room as a circle, whose rim is then classified by its turns as before it was taken as round: four
#         edges turning at their middles, a square laid between those middles;
#      6  the face 5 with a second hole of r 12, its rim one closed edge, drilled 10 degrees off the middle of the band
#         the other way, 40 above its bottom: a hole of one closed edge has no turns, so where the face has no grid
#         with its holes round only the hole not round in the plane of the outer loop is classified by its turns. The
#         closed edge has no ring: it is round to the detection in the plane of the outer loop as before.
#  - the plates are meshed at the element size 4 and the band at 4, with the quad-dominant recombination;
#  - every face is quadrilaterals only without a message, of as many nodes as recorded and a worst scaled Jacobian of
#    the floor recorded at least, every swept solid hexahedra only;
#  - every node of a ringed hole is a node of two quads, every other node of a quad at the hole a node of four, and
#    the face has four inner nodes without four quads; the hole too close to the side has no ring: four of its nodes
#    are nodes of three quads;
#  - the centred plate, as a shell and as the source, is its own mirror image across both of its middle lines;
#  - the band: its shell face and the source of its sweep are the same quads, up to 1 % of the element size.
#
#  PrePoMax.com --script Test_Model_Meshing_Submap_Hole_Ring.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
import shutil
import tempfile
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Double, Int32, Tuple

SPACING = 300.0
SIZE = 4.0
NODE_TOLERANCE = 0.01
# By part: the nodes of the meshed face and the floor of its worst scaled Jacobian, of the quads of a face and of the
# hexahedra of a sweep
EXPECTED = {"plate": (210, 0.9), "plate source": (210, 0.85), "band source": (985, 0.75), "band shell": (985, 0.75),
            "near side": (167, 0.8), "tight band": (833, 0.7), "two holes": (856, 0.7)}
EXPECTED_HEXAHEDRON_QUALITY = {"plate source": 0.85, "band source": 0.75}
RECORD = os.environ.get("PMX_HOLE_RING_RECORD") is not None
OCC = Gmsh.Model.OCC
HEXAHEDRON_FACES = [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


def check(condition, message):
    if not condition:
        if RECORD:
            print("CHECK FAILED: " + message)
            return
        raise Exception("TEST FAILED: " + message)


# Model ----------------------------------------------------------------------------------------------------------------
def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def no_ints():
    return Array[Int32]([])


def no_doubles():
    return Array[Double]([])


def entities(dim):
    OCC.Synchronize()
    return [t.Item2 for t in OCC.GetEntities(dim)]


def make_plate(x0, cx, extrude):
    corners = [OCC.AddPoint(x0 + x, y, 0) for x, y in [(0, 0), (60, 0), (60, 40), (0, 40)]]
    lines = [OCC.AddLine(corners[k], corners[(k + 1) % 4]) for k in range(4)]
    centre = OCC.AddPoint(x0 + cx, 20, 0)
    rim = [OCC.AddPoint(x0 + cx + dx, 20 + dy, 0) for dx, dy in [(10, 0), (0, 10), (-10, 0), (0, -10)]]
    arcs = [OCC.AddCircleArc(rim[k], centre, rim[(k + 1) % 4], True) for k in range(4)]
    face = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines)),
                                             OCC.AddCurveLoop(Array[Int32](arcs))]))
    if extrude:
        OCC.Extrude(dimtags(2, [face]), 0.0, 0.0, 10.0, None, no_ints(), no_doubles(), False)


def point(r, angle_deg, z):
    a = math.radians(angle_deg)
    return OCC.AddPoint(r * math.cos(a), r * math.sin(a), z)


def make_bore(angle_deg, centre_z, quarters):
    """A cylinder of r 12 along the radius at the angle, from r 20 to r 140, its rim four quarter circles or one closed
    edge."""
    a = math.radians(angle_deg)
    d = [math.cos(a), math.sin(a), 0.0]
    start = [20 * d[0], 20 * d[1], centre_z]
    rim = OCC.AddPoint(start[0], start[1], start[2] + 12)
    arcs = []
    for _ in range(4 if quarters else 1):
        out = OCC.Revolve(dimtags(0, [rim]), start[0], start[1], start[2], d[0], d[1], d[2],
                          math.pi / 2 if quarters else 2 * math.pi, None, no_ints(), no_doubles(), False)
        arcs += [t.Item2 for t in out if t.Item1 == 1]
        rim = [t.Item2 for t in out if t.Item1 == 0][0]
    disc = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](arcs))]))
    out = OCC.Extrude(dimtags(2, [disc]), 120 * d[0], 120 * d[1], 0.0, None, no_ints(), no_doubles(), False)
    return [t.Item2 for t in out if t.Item1 == 3][0]


def make_band(x0, bores, keep_solid):
    """The band at the origin drilled by the bores, given as (angle, height, quarters), its inner face copied to x0."""
    corners = [point(80, -45, 0), point(100, -45, 0), point(100, -45, 100), point(80, -45, 100)]
    lines = [OCC.AddLine(corners[k], corners[(k + 1) % 4]) for k in range(4)]
    face = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines))]))
    out = OCC.Revolve(dimtags(2, [face]), 0.0, 0.0, 0.0, 0.0, 0.0, 1.0, math.radians(90), None, no_ints(),
                      no_doubles(), False)
    band = [t.Item2 for t in out if t.Item1 == 3][0]
    tools = [make_bore(*bore) for bore in bores]
    OCC.Fragment(dimtags(3, [band]), dimtags(3, tools), None, None, True, True)
    volumes = entities(3)
    keep = max(volumes, key=lambda tag: OCC.GetMass(3, tag, 0.0))
    OCC.Remove(dimtags(3, [tag for tag in volumes if tag != keep]), True)
    OCC.Synchronize()
    inner = [tag for tag in entities(2) if Gmsh.Model.GetType(2, tag) == "Cylinder" and
             10000 < OCC.GetMass(2, tag, 0.0) < 13000 and Gmsh.Model.GetBoundingBox(2, tag)[0] < SPACING / 2][0]
    out = OCC.Copy(dimtags(2, [inner]), None)
    OCC.Translate(dimtags(2, [t.Item2 for t in out]), x0, 0.0, 0.0)
    if not keep_solid: OCC.Remove(dimtags(3, [keep]), True)
    OCC.Synchronize()


def write_model(path):
    Gmsh.Initialize()
    try:
        Gmsh.Option.SetNumber("General.Terminal", 0)
        Gmsh.Model.Add("submap_hole_ring")
        make_band(5 * SPACING, [(-15, 86.0, True)], False)
        make_band(6 * SPACING, [(-15, 86.0, True), (10, 40.0, False)], False)
        make_band(SPACING, [(-15, 78.0, True)], True)
        make_plate(2 * SPACING, 30.0, False)
        make_plate(3 * SPACING, 30.0, True)
        make_plate(4 * SPACING, 11.0, False)
        OCC.Synchronize()
        Gmsh.Write(path)
    finally:
        Gmsh.FinalizeAll()


def parts_by_x():
    parts = {}
    for part in pmx.model.geometry.parts:
        xs = [c[0] for c in part.get_vertex_data().coordinates]
        parts[int((0.5 * (min(xs) + max(xs)) + 0.5 * SPACING) // SPACING)] = part
    check(sorted(parts) == [0, 1, 2, 3, 4, 5, 6], "the parts were not all found: " + str(sorted(parts)))
    return parts


# Meshes ---------------------------------------------------------------------------------------------------------------
def elements_of(mesh_part):
    data = pmx.model.elements.get_data()
    offsets = [int(i) for i in data.offsets]
    connectivity = [int(i) for i in data.connectivity]
    node_counts = [int(n) for n in data.node_counts]
    index = dict((int(element_id), i) for i, element_id in enumerate(data.ids))
    elements = []
    for element_id in mesh_part.get_element_ids():
        i = index[int(element_id)]
        corners = {8: 8, 20: 8, 6: 6, 15: 6, 4: 4, 10: 4, 5: 5, 13: 5, 3: 3}[node_counts[i]]
        elements.append(connectivity[offsets[i]:offsets[i] + corners])
    return elements


def edges_by_centroid(part):
    data = part.get_edge_data()
    return [(int(i), int(g), [float(c) for c in centroid])
            for i, g, centroid in zip(data.ids, data.geometry_ids, data.centroids)]


def generate(part, sweep_source_id=None, pins=()):
    """Meshes the part, a shell or a sweep from the given face, with the numbers of elements pinned on the edges as
    given by (edge id, number), and returns its elements and its nodes."""
    items = pmx.model.mesh.setup_items
    names = ["PyTest_Hole_Ring_Size", "PyTest_Hole_Ring"]
    items.add_meshing_parameters(names[0], pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]),
                                 relative_size=False, max_size=SIZE, min_size=SIZE / 10, second_order=False)
    for k, (edge_id, count) in enumerate(pins):
        names.append("PyTest_Hole_Ring_Edge_%d" % k)
        items.add_local_mesh_size(names[-1], pmx.create.selection_by_ids('geometry', 'geometry', 'edges',
                                                                         {part.id: [edge_id]}),
                                  number_of_elements=count)
    if sweep_source_id is None:
        items.add_shell_gmsh(names[1], pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                             algorithm_recombine="QuadDominant")
    else:
        items.add_sweep_mesh(names[1], pmx.create.selection_by_ids('geometry', 'geometry', 'surfaces',
                                                                   {part.id: [sweep_source_id]}),
                             algorithm_recombine="QuadDominant")
    try:
        report = pmx.model.mesh.generate([part.name])
    finally:
        items.remove(names)
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])
    meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part.name]
    check(len(meshed) == 1, "the part " + part.name + " was not meshed")
    xyz = dict(zip([int(i) for i in meshed[0].get_node_ids()], [list(c) for c in meshed[0].get_node_coordinates()]))
    return elements_of(meshed[0]), xyz


def source_faces(elements, on_source):
    faces = []
    for element in elements:
        check(len(element) == 8, "a swept solid is not hexahedra only")
        for face in HEXAHEDRON_FACES:
            corners = [element[k] for k in face]
            if all(on_source(node) for node in corners): faces.append(corners)
    return faces


def flat(xyz, cylinder):
    """The nodes in the plane of their face: a plate as it lies, the band unrolled at r 80."""
    if not cylinder: return dict((n, (p[0], p[1])) for n, p in xyz.items())
    return dict((n, (80 * math.atan2(p[1], p[0]), p[2])) for n, p in xyz.items())


def worst_quad_scaled_jacobian(points, quads):
    values = []
    for quad in quads:
        for k in range(4):
            p, a, b = points[quad[k]], points[quad[(k + 1) % 4]], points[quad[k - 1]]
            u = (a[0] - p[0], a[1] - p[1])
            v = (b[0] - p[0], b[1] - p[1])
            values.append((u[0] * v[1] - u[1] * v[0]) / (math.hypot(*u) * math.hypot(*v)))
    sign = 1 if sum(1 for v in values if v > 0) * 2 >= len(values) else -1
    return min(sign * v for v in values)


def worst_hexahedron_scaled_jacobian(elements, xyz):
    values = []
    for element in elements:
        p = [xyz[n] for n in element]
        for c in range(8):
            k = c % 4
            if c < 4: ends = (p[(k + 1) % 4], p[(k + 3) % 4], p[c + 4])
            else: ends = (p[4 + (k + 3) % 4], p[4 + (k + 1) % 4], p[k])
            e = [[end[i] - p[c][i] for i in range(3)] for end in ends]
            n = [e[0][1] * e[1][2] - e[0][2] * e[1][1], e[0][2] * e[1][0] - e[0][0] * e[1][2],
                 e[0][0] * e[1][1] - e[0][1] * e[1][0]]
            lengths = math.sqrt(sum(x * x for x in e[0]) * sum(x * x for x in e[1]) * sum(x * x for x in e[2]))
            values.append(sum(n[i] * e[2][i] for i in range(3)) / lengths if lengths > 0 else -1)
    return min(values)


def valences(quads):
    """The quads at every node, and the nodes on the boundary of the face."""
    uses = {}
    count = {}
    for quad in quads:
        for k in range(4):
            edge = tuple(sorted((quad[k], quad[(k + 1) % 4])))
            uses[edge] = uses.get(edge, 0) + 1
            count[quad[k]] = count.get(quad[k], 0) + 1
    boundary = set(node for edge, n in uses.items() if n == 1 for node in edge)
    return count, boundary


def check_face(name, quads, points, holes):
    """holes: (centre, radius, ringed) of every round hole of the face."""
    nodes = set(n for quad in quads for n in quad)
    check(all(len(quad) == 4 for quad in quads), "the " + name + " face is not quadrilaterals only")
    count, boundary = valences(quads)
    irregular = set(n for n in count if n not in boundary and count[n] != 4)
    by_boundary = set(n for quad in quads if any(m in boundary for m in quad) for n in quad if n in irregular)
    quality = round(worst_quad_scaled_jacobian(points, quads), 3)
    print("%s: %d nodes, %d quads, worst scaled Jacobian %.3f, %d inner nodes not in four, %d of them on a quad at "
          "the boundary" % (name, len(nodes), len(quads), quality, len(irregular), len(by_boundary)))
    expected_nodes, floor = EXPECTED[name]
    check(len(nodes) == expected_nodes, "the " + name + " face has " + str(len(nodes)) + " nodes, not " +
          str(expected_nodes))
    check(quality >= floor, "the " + name + " face has a quad corner of the scaled Jacobian " + str(quality) +
          ", below " + str(floor))
    corners = 0
    for centre, radius, ringed in holes:
        rim = [n for n in boundary if abs(math.hypot(points[n][0] - centre[0], points[n][1] - centre[1]) - radius) <
               0.1 * radius]
        off_two = sorted(count[n] for n in rim if count[n] != 2)
        print("  hole at %s: %d rim nodes, in quads other than two: %s" % (str(centre), len(rim), str(off_two)))
        check(len(rim) >= 8, "the " + name + " face has no rim of the hole at " + str(centre))
        if ringed:
            corners += 4
            check(not off_two, "the hole at " + str(centre) + " of the " + name + " face has rim nodes not in two quads")
        else:
            check(off_two == [3, 3, 3, 3], "the hole at " + str(centre) + " of the " + name + " face does not have "
                  "four rim nodes in three quads")
    check(not by_boundary, "the " + name + " face has inner nodes not in four quads on a quad at its boundary")
    check(len(irregular) == corners and all(count[n] == 5 for n in irregular), "the inner nodes of the " + name +
          " face not in four quads are not the corners of the squares of its ringed holes, in five quads each")
    return nodes


def check_mirror(name, quads, points, cx, cy):
    """The quads mirrored across x = cx and across y = cy are quads of the face, their nodes within NODE_TOLERANCE of
    the element size."""
    tolerance = NODE_TOLERANCE * SIZE
    nodes = set(n for quad in quads for n in quad)
    cells = {}
    for n in nodes:
        cells.setdefault((int(math.floor(points[n][0] / tolerance)), int(math.floor(points[n][1] / tolerance))),
                         []).append(n)
    def node_at(x, y):
        i, j = int(math.floor(x / tolerance)), int(math.floor(y / tolerance))
        near = [n for di in (-1, 0, 1) for dj in (-1, 0, 1) for n in cells.get((i + di, j + dj), [])
                if math.hypot(points[n][0] - x, points[n][1] - y) < tolerance]
        return near[0] if len(near) == 1 else None
    faces = set(frozenset(quad) for quad in quads)
    for mirror in [lambda p: (2 * cx - p[0], p[1]), lambda p: (p[0], 2 * cy - p[1])]:
        images = dict((n, node_at(*mirror(points[n]))) for n in nodes)
        off = [n for n, image in images.items() if image is None]
        check(not off, "the " + name + " face is not its own mirror image: " + str(len(off)) + " nodes")
        if off: return
        mirrored = set(frozenset(images[n] for n in quad) for quad in quads)
        check(mirrored == faces, "the quads of the " + name + " face are not their own mirror image")


def source_id(part, pick):
    data = part.get_face_data()
    return int(data.ids[min(range(data.count), key=lambda i: pick(data, i))])


def main():
    if not pmx.model.is_open() or str(pmx.model.properties.model_space) in ("Undefined", "None"):
        pmx.model.properties.model_space = "ThreeD"
        pmx.model.properties.unit_system = "MM_TON_S_C"
    folder = tempfile.mkdtemp(prefix="pytest_submap_hole_ring_")
    try:
        path = os.path.join(folder, "submap_hole_ring.brep")
        write_model(path)
        pmx.import_file(path)
    finally:
        shutil.rmtree(folder, ignore_errors=True)
    parts = parts_by_x()
    # The centred plate as a shell and as the source of a sweep
    elements, xyz = generate(parts[2])
    points = flat(xyz, False)
    nodes = check_face("plate", elements, points, [((2 * SPACING + 30, 20), 10, True)])
    check_mirror("plate", elements, points, 2 * SPACING + 30, 20)
    elements, xyz = generate(parts[3], source_id(parts[3], lambda data, i: float(data.centroids[i][2])))
    hexahedron_quality = round(worst_hexahedron_scaled_jacobian(elements, xyz), 3)
    print("plate sweep:", len(elements), "hexahedra, worst scaled Jacobian", hexahedron_quality)
    check(hexahedron_quality >= EXPECTED_HEXAHEDRON_QUALITY["plate source"], "the plate sweep has a hexahedron of " +
          "the scaled Jacobian " + str(hexahedron_quality))
    quads = source_faces(elements, lambda n: abs(xyz[n][2]) < 1E-6)
    points = flat(xyz, False)
    nodes = check_face("plate source", quads, points, [((3 * SPACING + 30, 20), 10, True)])
    check_mirror("plate source", quads, points, 3 * SPACING + 30, 20)
    # The band swept from its inner face, and that face alone
    elements, xyz = generate(parts[0], source_id(parts[0], lambda data, i: abs(float(data.areas[i]) - 12114.0)))
    hexahedron_quality = round(worst_hexahedron_scaled_jacobian(elements, xyz), 3)
    print("band sweep:", len(elements), "hexahedra, worst scaled Jacobian", hexahedron_quality)
    check(hexahedron_quality >= EXPECTED_HEXAHEDRON_QUALITY["band source"], "the band sweep has a hexahedron of " +
          "the scaled Jacobian " + str(hexahedron_quality))
    source = source_faces(elements, lambda n: abs(math.hypot(xyz[n][0], xyz[n][1]) - 80) < 1E-3)
    centre = (80 * math.radians(-15), 78)
    check_face("band source", source, flat(xyz, True), [(centre, 12, True)])
    # The shell face with every edge given the number of elements the sweep gave the edge it is a copy of
    source_nodes = set(n for quad in source for n in quad)
    swept = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == parts[0].name][0]
    shell_edges = edges_by_centroid(parts[1])
    pins = []
    for edge_id, geometry_id, centroid in edges_by_centroid(swept):
        edge_nodes = set(int(i) for i in pmx.create.selection_by_ids('femodel', 'nodes', 'geometry',
                                                                     [geometry_id]).preview().ids)
        if not edge_nodes <= source_nodes: continue
        twin = min(shell_edges, key=lambda e: sum((e[2][k] - centroid[k] - (SPACING if k == 0 else 0)) ** 2
                                                  for k in range(3)))
        pins.append((twin[0], len(edge_nodes) - 1))
    shell, shell_xyz = generate(parts[1], pins=pins)
    shifted = dict((n, [p[0] - SPACING, p[1], p[2]]) for n, p in shell_xyz.items())
    check_face("band shell", shell, flat(shifted, True), [(centre, 12, True)])
    source_nodes = sorted(source_nodes)
    node_map = {}
    worst_distance = 0.0
    for node in set(n for quad in shell for n in quad):
        p = shifted[node]
        nearest = min(source_nodes, key=lambda n: sum((xyz[n][k] - p[k]) ** 2 for k in range(3)))
        node_map[node] = nearest
        worst_distance = max(worst_distance, math.sqrt(sum((xyz[nearest][k] - p[k]) ** 2 for k in range(3))))
    mapped = set(frozenset(node_map[n] for n in quad) for quad in shell)
    check(mapped == set(frozenset(quad) for quad in source), "the band shell face and the source of its sweep are " +
          "not the same quads")
    check(worst_distance < NODE_TOLERANCE * SIZE, "a node of the band shell face lies " + str(worst_distance) +
          " from that of the source")
    # The hole too close to the side of its plate
    elements, xyz = generate(parts[4])
    check_face("near side", elements, flat(xyz, False), [((4 * SPACING + 11, 20), 10, False)])
    # The band with its hole close to its top
    elements, xyz = generate(parts[5])
    shifted = dict((n, [p[0] - 5 * SPACING, p[1], p[2]]) for n, p in xyz.items())
    check_face("tight band", elements, flat(shifted, True), [((80 * math.radians(-15), 86), 12, False)])
    # The band with the tight hole and a hole of one closed edge
    elements, xyz = generate(parts[6])
    shifted = dict((n, [p[0] - 6 * SPACING, p[1], p[2]]) for n, p in xyz.items())
    check_face("two holes", elements, flat(shifted, True), [((80 * math.radians(-15), 86), 12, False),
                                                            ((80 * math.radians(10), 40), 12, True)])
    print("TEST RECORDED" if RECORD else "TEST PASSED")


main()
