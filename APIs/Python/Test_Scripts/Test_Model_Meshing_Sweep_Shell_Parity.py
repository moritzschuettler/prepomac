#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that a curved sweep source is meshed by the rules of a curved shell face: the same face meshed as a shell with
#the numbers of elements the sweep gave its edges is laid by the same mapper and gets the same mesh, the same
#quadrilaterals between nodes at the same places, as the source of the sweep, or both are declined for the same reason.
#
#  - written by gmsh into a temporary folder as a BREP, one part each, 300 apart along x:
#      0  a band, the quarter of a thick cylinder of r 80 to 100, 100 high, from -45 to 45 degrees about the z axis,
#         with a hole of the radius 12 drilled radially through it 22 below its top, -15 degrees off its middle, the rim
#         of the hole four quarter circles: swept from its inner face, a curved face submapped round its hole, to its
#         outer one;
#      1  the inner face of the band alone, a shell;
#      2  a band face of gmsh's component8.step (vendored with the gmsh SDK), the curved face of seven corners the
#         transition strip of Test_Model_Meshing_Curved_Strip.py is laid on, extruded 2 along its mean normal:
#         swept from that face to its copy;
#      3  the band face of component8 alone, a shell.
#  - the band is swept at the element size 4 and the prism of component8 at 1.64, with the quad-dominant
#    recombination; each shell face is meshed with the quad-dominant recombination at the same element size, every edge
#    set to the number of elements the sweep gave the edge it is a copy of;
#  - every sweep is hexahedra only, of a worst scaled Jacobian as recorded;
#  - the band: the source and the shell face are the same quadrilaterals, their nodes within 1 % of the element size,
#    with the same number of elements at every node of their boundaries and the same worst corner sine;
#  - component8 on the counts of its element size: no patches fit, nor does a transition strip, so the source and the
#    shell face are both meshed free with the same message;
#  - component8 with the edges of its crown set to 6, 13, 14 and 6 elements, its arc to 33 and its feet to 4, the counts
#    its twin shell faces carry: the source and the shell face are both its transition strip with a crown collar, the
#    same quadrilaterals as for the band;
#  - the band with the four edges of the rim of the hole of its outer face, the target, set to 3, 9, 3 and 9 elements,
#    which the sweep carries to its source and which leave its grid an odd count on an edge turning in its middle, is
#    still swept into hexahedra only, its source meshed free with the message why.
#
#  PrePoMax.com --script Test_Model_Meshing_Sweep_Shell_Parity.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import json
import math
import os
import shutil
import sys
import tempfile
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Double, Int32, Tuple
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

HERE = os.path.dirname(os.path.abspath(sys.argv[0]))
COMPONENT8 = os.path.join(HERE, "..", "..", "..", "ThirdParty", "gmsh-4.13.0-Windows64-sdk", "share", "doc", "gmsh",
                          "examples", "boolean", "component8.step")
SPACING = 300.0
BAND_SIZE = 4.0
STRIP_SIZE = 1.64
STRIP_AREA = 305.33
STRIP_THICKNESS = 2.0
CROWN_ARC_FEET = [6, 13, 14, 6, 33, 4, 4]
CONSTRAINED_RIM = [3, 9, 3, 9]
NODE_TOLERANCE = 0.01
# By sweep: the floor of the worst scaled Jacobian of the hexahedra; filled from a run of the script with RECORD set
EXPECTED = {"band": 0.75, "declined": 0.5, "strip": 0.65}
RECORD = os.environ.get("PMX_PARITY_RECORD") is not None
# A folder that gets <name>.json, the corners of the quadrilaterals of the source and of the shell face, for pictures
DUMP = os.environ.get("PMX_PARITY_DUMP")
OCC = Gmsh.Model.OCC


def check(condition, message):
    if not condition:
        if RECORD:
            print("CHECK FAILED: " + message)
            return
        raise Exception("TEST FAILED: " + message)


def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def no_ints():
    return Array[Int32]([])


def no_doubles():
    return Array[Double]([])


def entities(dim):
    OCC.Synchronize()
    return [t.Item2 for t in OCC.GetEntities(dim)]


def copy(dim, tag, dx):
    out = OCC.Copy(dimtags(dim, [tag]), None)
    tags = [t.Item2 for t in out if t.Item1 == dim]
    OCC.Translate(dimtags(dim, tags), dx, 0.0, 0.0)
    OCC.Synchronize()
    return tags[0]


def point(r, angle_deg, z):
    a = math.radians(angle_deg)
    return OCC.AddPoint(r * math.cos(a), r * math.sin(a), z)


def make_band():
    """The band with its hole at x = 0 and its inner face at x = 300."""
    corners = [point(80, -45, 0), point(100, -45, 0), point(100, -45, 100), point(80, -45, 100)]
    lines = [OCC.AddLine(corners[k], corners[(k + 1) % 4]) for k in range(4)]
    face = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](lines))]))
    out = OCC.Revolve(dimtags(2, [face]), 0.0, 0.0, 0.0, 0.0, 0.0, 1.0, math.radians(90), None, no_ints(),
                      no_doubles(), False)
    band = [t.Item2 for t in out if t.Item1 == 3][0]
    # the hole: a cylinder of four quarter circles along the radius at -15 degrees, from r 20 to r 140
    a = math.radians(-15)
    d = [math.cos(a), math.sin(a), 0.0]
    start = [20 * d[0], 20 * d[1], 78.0]
    rim = OCC.AddPoint(start[0], start[1], start[2] + 12)
    arcs = []
    for _ in range(4):
        out = OCC.Revolve(dimtags(0, [rim]), start[0], start[1], start[2], d[0], d[1], d[2], math.pi / 2, None,
                          no_ints(), no_doubles(), False)
        arcs += [t.Item2 for t in out if t.Item1 == 1]
        rim = [t.Item2 for t in out if t.Item1 == 0][0]
    disc = OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](arcs))]))
    out = OCC.Extrude(dimtags(2, [disc]), 120 * d[0], 120 * d[1], 0.0, None, no_ints(), no_doubles(), False)
    tool = [t.Item2 for t in out if t.Item1 == 3][0]
    OCC.Fragment(dimtags(3, [band]), dimtags(3, [tool]), None, None, True, True)
    volumes = entities(3)
    keep = max(volumes, key=lambda tag: OCC.GetMass(3, tag, 0.0))
    OCC.Remove(dimtags(3, [tag for tag in volumes if tag != keep]), True)
    OCC.Synchronize()
    inner = [tag for tag in entities(2) if Gmsh.Model.GetType(2, tag) == "Cylinder" and
             11000 < OCC.GetMass(2, tag, 0.0) < 13000][0]
    copy(2, inner, SPACING)


def make_strip():
    """The prism of the band face of component8 at x = 600 and the face alone at x = 900."""
    before2 = set(entities(2))
    before3 = set(entities(3))
    OCC.ImportShapes(os.path.abspath(COMPONENT8), None, True, "")
    OCC.Synchronize()
    imported3 = [tag for tag in entities(3) if tag not in before3]
    imported2 = [tag for tag in entities(2) if tag not in before2]
    band = min([tag for tag in imported2 if abs(OCC.GetMass(2, tag, 0.0) - STRIP_AREA) < 0.5])
    # the mean normal of the face over its parameters
    umin, umax = Gmsh.Model.GetParametrizationBounds(2, band)
    uv = []
    for i in range(9):
        for j in range(9):
            uv += [umin[0] + (umax[0] - umin[0]) * (i + 0.5) / 9, umin[1] + (umax[1] - umin[1]) * (j + 0.5) / 9]
    normals = list(Gmsh.Model.GetNormal(band, Array[Double](uv)))
    mean = [sum(normals[3 * k + c] for k in range(81)) for c in range(3)]
    length = math.sqrt(sum(c * c for c in mean))
    mean = [c / length for c in mean]
    lowest = min(sum(normals[3 * k + c] * mean[c] for c in range(3)) for k in range(81))
    print("component8 band: surface", band, "mean normal", [round(c, 3) for c in mean], "least cosine to it",
          round(lowest, 3))
    prism_face = copy(2, band, 2 * SPACING)
    shell_face = copy(2, band, 3 * SPACING)
    OCC.Remove(dimtags(3, imported3), True)
    OCC.Remove(dimtags(2, [tag for tag in imported2 if tag in entities(2)]), True)
    OCC.Extrude(dimtags(2, [prism_face]), STRIP_THICKNESS * mean[0], STRIP_THICKNESS * mean[1],
                STRIP_THICKNESS * mean[2], None, no_ints(), no_doubles(), False)
    OCC.Synchronize()


def write_model(path):
    Gmsh.Initialize()
    try:
        Gmsh.Option.SetNumber("General.Terminal", 0)
        Gmsh.Model.Add("sweep_shell_parity")
        make_band()
        make_strip()
        OCC.Synchronize()
        Gmsh.Write(path)
    finally:
        Gmsh.FinalizeAll()


def output_lines():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))


def parts_by_x():
    parts = {}
    for part in pmx.model.geometry.parts:
        xs = [c[0] for c in part.get_vertex_data().coordinates]
        parts[int((0.5 * (min(xs) + max(xs)) + 0.5 * SPACING) // SPACING)] = part
    check(sorted(parts) == [0, 1, 2, 3], "the parts were not all found: " + str(sorted(parts)))
    return parts


def edge_selection(part, edge_ids):
    return pmx.create.selection_by_ids('geometry', 'geometry', 'edges', {part.id: edge_ids})


def edges_by_centroid(part):
    data = part.get_edge_data()
    return [(int(i), int(g), [float(c) for c in centroid], float(length))
            for i, g, centroid, length in zip(data.ids, data.geometry_ids, data.centroids, data.lengths)]


def find_edge(edges, centroid, dx):
    """The edge whose centroid lies nearest the centroid moved by dx along x."""
    return min(edges, key=lambda e: sum((e[2][k] - centroid[k] - (dx if k == 0 else 0)) ** 2 for k in range(3)))


def source_face(part, area):
    data = part.get_face_data()
    k = min(range(data.count), key=lambda i: abs(float(data.areas[i]) - area))
    return int(data.ids[k]), [float(c) for c in data.centroids[k]]


def meshed_part(name):
    meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == name]
    check(len(meshed) == 1, "the part " + name + " was not meshed")
    return meshed[0]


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


def coordinates(mesh_part):
    return dict(zip([int(i) for i in mesh_part.get_node_ids()], [list(c) for c in mesh_part.get_node_coordinates()]))


def face_node_ids(mesh_part, centroid):
    """The nodes of the face of the meshed part whose centroid lies nearest the given one."""
    data = mesh_part.get_face_data()
    k = min(range(data.count), key=lambda i: sum((float(data.centroids[i][c]) - centroid[c]) ** 2 for c in range(3)))
    return set(int(i) for i in pmx.create.selection_by_ids('femodel', 'nodes', 'geometry',
                                                           [int(data.geometry_ids[k])]).preview().ids)


def hexahedron_faces_on(elements, nodes):
    faces = []
    for element in elements:
        if len(element) != 8: continue
        for face in [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]:
            corners = [element[k] for k in face]
            if all(node in nodes for node in corners): faces.append(corners)
    return faces


def worst_hexahedron_scaled_jacobian(elements, xyz):
    values = []
    for element in elements:
        if len(element) != 8: continue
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
    sign = 1 if sum(1 for v in values if v > 0) * 2 >= len(values) else -1
    return min(sign * v for v in values)


def min_corner_sine(xyz, elements):
    worst = 1.0
    for element in elements:
        n = len(element)
        for k in range(n):
            p, a, b = xyz[element[k]], xyz[element[(k + 1) % n]], xyz[element[k - 1]]
            u = [a[i] - p[i] for i in range(3)]
            v = [b[i] - p[i] for i in range(3)]
            cross = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]]
            worst = min(worst, math.sqrt(sum(c * c for c in cross)) /
                        (math.sqrt(sum(c * c for c in u)) * math.sqrt(sum(c * c for c in v))))
    return worst


def boundary_incidence(elements):
    uses = {}
    count = {}
    for element in elements:
        for k in range(len(element)):
            edge = tuple(sorted((element[k], element[(k + 1) % len(element)])))
            uses[edge] = uses.get(edge, 0) + 1
            count[element[k]] = count.get(element[k], 0) + 1
    boundary = set(node for edge, n in uses.items() if n == 1 for node in edge)
    return dict((node, count[node]) for node in boundary)


def generate(part_name):
    """Meshes the part and returns the reasons the output window gives for the faces meshed free."""
    report = pmx.model.mesh.generate([part_name])
    check(report[part_name] == "", "meshing " + part_name + " reported: " + report[part_name])
    lines = output_lines()
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    return [line.strip().split(" - ")[-1] for line in lines[starts[-1]:] if "meshed free" in line]


def sweep(solid, source_id, size, pins):
    items = pmx.model.mesh.setup_items
    names = ["PyTest_Parity_Size", "PyTest_Parity_Sweep"]
    items.add_meshing_parameters(names[0], pmx.create.selection_by_ids('geometry', 'parts', 'parts', [solid.id]),
                                 relative_size=False, max_size=size, min_size=size / 10, second_order=False)
    for k, (edge_id, count) in enumerate(pins):
        names.append("PyTest_Parity_Edge_%d" % k)
        items.add_local_mesh_size(names[-1], edge_selection(solid, [edge_id]), number_of_elements=count)
    items.add_sweep_mesh(names[1], pmx.create.selection_by_ids('geometry', 'geometry', 'surfaces',
                                                               {solid.id: [source_id]}),
                         algorithm_recombine="QuadDominant")
    try:
        return generate(solid.name)
    finally:
        items.remove(names)


def mesh_shell(shell, size, pins):
    items = pmx.model.mesh.setup_items
    names = ["PyTest_Parity_Shell_Size", "PyTest_Parity_Shell"]
    items.add_meshing_parameters(names[0], pmx.create.selection_by_ids('geometry', 'parts', 'parts', [shell.id]),
                                 relative_size=False, max_size=size, min_size=size / 10, second_order=False)
    for k, (edge_id, count) in enumerate(pins):
        names.append("PyTest_Parity_Shell_Edge_%d" % k)
        items.add_local_mesh_size(names[-1], edge_selection(shell, [edge_id]), number_of_elements=count)
    items.add_shell_gmsh(names[1], pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [shell.id]),
                         algorithm_recombine="QuadDominant")
    try:
        return generate(shell.name)
    finally:
        items.remove(names)


def compare(name, solid, shell, source_id, source_centroid, size, pins, expected_hexahedron_quality, declined):
    written = sweep(solid, source_id, size, pins)
    swept = meshed_part(solid.name)
    elements = elements_of(swept)
    xyz = coordinates(swept)
    hexahedra = len([element for element in elements if len(element) == 8])
    quality = round(worst_hexahedron_scaled_jacobian(elements, xyz), 3)
    nodes = face_node_ids(swept, source_centroid)
    source = hexahedron_faces_on(elements, nodes)
    # the numbers of elements the sweep gave the edges of the source, set on the copies of the edges in the shell
    swept_edges = edges_by_centroid(swept)
    shell_edges = edges_by_centroid(shell)
    shell_pins = []
    for edge_id, geometry_id, centroid, length in swept_edges:
        edge_nodes = set(int(i) for i in pmx.create.selection_by_ids('femodel', 'nodes', 'geometry',
                                                                     [geometry_id]).preview().ids)
        if not edge_nodes <= nodes: continue
        twin = find_edge(shell_edges, centroid, SPACING)
        shell_pins.append((twin[0], len(edge_nodes) - 1))
    shell_written = mesh_shell(shell, size, sorted(shell_pins))
    meshed = meshed_part(shell.name)
    shell_elements = elements_of(meshed)
    shell_xyz = coordinates(meshed)
    # every node of the shell face against the nearest node of the source
    source_nodes = sorted(set(node for face in source for node in face))
    node_map = {}
    worst_distance = 0.0
    for node in set(n for element in shell_elements for n in element):
        p = shell_xyz[node]
        q = [p[0] - SPACING, p[1], p[2]]
        nearest = min(source_nodes, key=lambda n: sum((xyz[n][k] - q[k]) ** 2 for k in range(3)))
        node_map[node] = nearest
        worst_distance = max(worst_distance, math.sqrt(sum((xyz[nearest][k] - q[k]) ** 2 for k in range(3))))
    mapped = set(frozenset(node_map[n] for n in element) for element in shell_elements)
    swept_faces = set(frozenset(face) for face in source)
    incidence = boundary_incidence(source)
    shell_incidence = dict((node_map[node], count) for node, count in boundary_incidence(shell_elements).items())
    source_sine = round(min_corner_sine(xyz, source), 3)
    shell_sine = round(min_corner_sine(shell_xyz, shell_elements), 3)
    triangles = len([element for element in shell_elements if len(element) == 3])
    print(name + ": sweep", len(elements), "elements,", hexahedra, "hexahedra, worst scaled Jacobian", quality,
          "source", len(source), "quadrilaterals, worst corner sine", source_sine, "messages", written)
    print(name + ": shell", len(shell_elements), "elements,", triangles, "triangles, worst corner sine", shell_sine,
          "messages", shell_written, "edges set", sorted(c for _, c in shell_pins))
    print(name + ": the same quadrilaterals", len(mapped & swept_faces), "of", len(swept_faces), "and",
          len(mapped), ", the nodes up to", round(worst_distance, 6), "apart, boundary incidence equal",
          incidence == shell_incidence)
    if DUMP:
        with open(os.path.join(DUMP, name + ".json"), "w") as stream:
            json.dump({"source": [[xyz[n] for n in face] for face in source],
                       "shell": [[[shell_xyz[n][0] - SPACING] + shell_xyz[n][1:] for n in element]
                                 for element in shell_elements]}, stream)
    check(hexahedra == len(elements), "the " + name + " sweep is not hexahedra only")
    check(quality >= expected_hexahedron_quality, "the " + name + " sweep has a hexahedron of the scaled Jacobian " +
          str(quality) + ", below " + str(expected_hexahedron_quality))
    check(triangles == 0, "the " + name + " shell face has triangles")
    # A face both decline is meshed free, by gmsh on the sizes its neighbours give it, which differ
    if declined:
        check(len(written) == 1 and written == shell_written, "the " + name + " source and shell face are not " +
              "declined alike: " + str(written) + " " + str(shell_written))
        return
    check(not written and not shell_written, "the " + name + " wrote: " + str(written) + " " + str(shell_written))
    check(mapped == swept_faces, "the " + name + " shell face and the source are not the same quadrilaterals")
    check(worst_distance < NODE_TOLERANCE * size, "a node of the " + name + " shell face lies " +
          str(worst_distance) + " from that of the source")
    check(incidence == shell_incidence, "the " + name + " shell face and the source differ at their boundaries")
    check(abs(source_sine - shell_sine) <= 0.005, "the " + name + " worst corner sines differ: " + str(source_sine) +
          " and " + str(shell_sine))


def get_strip_pins(solid, shell):
    """The counts of the twin shell faces of component8 on the edges of the source of the prism, found on the face by
    their lengths: the arc the longest, the feet the shortest, the ends of the crown the next and its middle the rest,
    13 elements on the upper one."""
    edges = sorted(edges_by_centroid(shell), key=lambda e: e[3])
    check(len(edges) == 7, "the component8 face does not have seven edges: " + str(len(edges)))
    feet, ends, middles, arc = edges[0:2], edges[2:4], sorted(edges[4:6], key=lambda e: -e[2][2]), edges[6]
    counts = [(feet[0], CROWN_ARC_FEET[5]), (feet[1], CROWN_ARC_FEET[6]), (ends[0], CROWN_ARC_FEET[0]),
              (ends[1], CROWN_ARC_FEET[3]), (middles[0], CROWN_ARC_FEET[1]), (middles[1], CROWN_ARC_FEET[2]),
              (arc, CROWN_ARC_FEET[4])]
    solid_edges = edges_by_centroid(solid)
    return [(find_edge(solid_edges, edge[2], -SPACING)[0], count) for edge, count in counts]


def constrained(solid, source_id):
    """The band with the four arcs of the rim of the hole of its target, the edges of the hole farthest from the axis,
    set to counts its grid cannot take, in the order they run round the hole."""
    rim = [e for e in edges_by_centroid(solid) if math.hypot(e[2][0], e[2][1]) > 95 and e[3] < 25]
    check(len(rim) == 4, "the rim of the target hole is not four edges: " + str(len(rim)))
    a = math.radians(-15)
    rim = sorted(rim, key=lambda e: math.atan2(e[2][2] - 78, e[2][1] * math.cos(a) - e[2][0] * math.sin(a)))
    written = sweep(solid, source_id, BAND_SIZE, [(rim[k][0], CONSTRAINED_RIM[k]) for k in range(4)])
    swept = meshed_part(solid.name)
    elements = elements_of(swept)
    hexahedra = len([element for element in elements if len(element) == 8])
    quality = round(worst_hexahedron_scaled_jacobian(elements, coordinates(swept)), 3)
    print("constrained band:", len(elements), "elements,", hexahedra, "hexahedra, worst scaled Jacobian", quality,
          "messages", written)
    check(hexahedra == len(elements), "the constrained band is not hexahedra only")
    check(quality > 0, "the constrained band has an inverted hexahedron")
    check(len(written) == 1, "the constrained band does not say why its source is meshed free: " + str(written))


def main():
    if not pmx.model.is_open() or str(pmx.model.properties.model_space) in ("Undefined", "None"):
        pmx.model.properties.model_space = "ThreeD"
        pmx.model.properties.unit_system = "MM_TON_S_C"
    folder = tempfile.mkdtemp(prefix="pytest_sweep_shell_parity_")
    try:
        path = os.path.join(folder, "sweep_shell_parity.brep")
        write_model(path)
        pmx.import_file(path)
    finally:
        shutil.rmtree(folder, ignore_errors=True)
    parts = parts_by_x()
    band_source, band_centroid = source_face(parts[0], 12114.0)
    compare("band", parts[0], parts[1], band_source, band_centroid, BAND_SIZE, [], EXPECTED["band"], False)
    strip_source, strip_centroid = source_face(parts[2], STRIP_AREA)
    compare("declined", parts[2], parts[3], strip_source, strip_centroid, STRIP_SIZE, [], EXPECTED["declined"], True)
    compare("strip", parts[2], parts[3], strip_source, strip_centroid, STRIP_SIZE, get_strip_pins(parts[2], parts[3]),
            EXPECTED["strip"], False)
    constrained(parts[0], band_source)
    print("TEST RECORDED" if RECORD else "TEST PASSED")


main()
