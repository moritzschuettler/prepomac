#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the submapped faces with round holes and with edges that turn twice. A hole whose loop is a circle - one
#closed edge, two half circles or four quarters, every vertex tangent and the edges of the same length - is round: in
#the lattice a loop of several equal edges has four equal sides, equal counts per edge and a multiple of four
#intervals in total. A single closed edge pinned to 4k+2 uses alternating k and k+1 sides. In both cases
#SubmapHolePlacement selects the corner nodes closest to the diagonals about the centre of the hole in the
#lattice. An edge that turns by about 180 degrees, a half circle, turns twice: three logical edges of a quarter, a
#half and a quarter of its elements, so it carries a multiple of four. A round hole with room beside it - one and a
#half lengths of its elements to the nearest other loop - is meshed with rings of quads around it
#(GmshSubmapMesher.MinRingRoom): every node of the hole is a node of two quads, and the corners of its square, inner
#nodes of five quads, lie on the outer side of the rings, two where the room allows each a third of the length of its
#elements (GmshSubmapMesher.MinRingHeightShare), so that no quad at the hole has a node of five. So is a slot, a hole
#whose loop has no corner (GmshSubmapMesher.IsSmoothLoop).
#
#  - submap_round.brep: plane faces side by side, one part each - a rectangle 60 x 40 with a centred round hole of
#    r 10 as one closed edge, the same hole of two half circles whose vertices lie on the axis of the plate, of two half
#    circles turned by 30 degrees and of four quarters, the rectangle with an off-centre hole of r 8, a plate 80 x 60
#    with four bolt holes of r 5, an L with a round hole in its long leg, a rectangle 80 x 40 with a slot along it (two
#    lines and two half circles of r 6), a rectangle 80 x 50 with a slot across it, a slot-shaped plate (a 40 x 20
#    rectangle with half circle ends of r 10), a rectangle 90 x 50 with a round and a rectangular hole, the rectangle
#    sheared by 15 degrees with a round hole, a disc, an annulus, a rectangle with an elliptic hole of one closed edge,
#    a rectangle with a round hole of r 13 that leaves walls of 7 mm, and a disc of two half circles.
#    At the element size 5 every face but the discs, the annulus and the elliptic hole is detected with its round holes
#    and its edges that turn twice, and every one but the slot-shaped plate is meshed as quadrilaterals only with four
#    quads around every inner node but the four corners of every ring, no folded quad, a worst scaled Jacobian of 0.2
#    at least, as many quads as recorded and a ring around the round holes recorded. The slot-shaped plate, a face with no corner, is a lens face as well; its submapped grid, laid inside
#    a ring of quads along its outline, has a worst corner of 0.82, better than its lens grid, so it is that grid (four
#    inner nodes of three quads at the corners of the ring, 0.5 at least, as many quads as recorded, no message; a lens
#    grid of 60 quads before the ring). Every round hole carries a
#    multiple of four elements, as many on each edge, and its four corner nodes, the boundary nodes of three quads or
#    with a ring the inner nodes of five, lie within half a node spacing of the 45 degree directions about its centre. The two half circles turned by 30
#    degrees give the mesh of the two on the axis, up to the spacing of the nodes. The discs, the annulus and the
#    elliptic hole are not detected: a round outer loop is left free, and an ellipse is not round. The disc of one
#    closed edge and the disc of two half circles, faces with no corner, are meshed as lens faces
#    (Test_Model_Meshing_Lens_Planar: quads only, four inner nodes of three quads and no other inner node without four,
#    no message), and the annulus and the elliptic hole, faces of two loops, as rings (Test_Model_Meshing_Ring) of as
#    many quads as recorded.
#  - The slot-shaped plate at the element size 1.5: its half circles carry 20 elements or more, the quad at either end
#    of a half circle turns by 180 degrees less 180 degrees over that count, below the floor, so its submapped grid is
#    refused, while the detection, which leaves those corners out, still takes it; it is a lens grid, without a
#    message.
#  - The round hole that leaves walls of 7 mm at the element size 10 keeps a cell between it and the border.
#    The centred round-hole plate keeps its baseline nodes and elements.
#  - A round hole takes a multiple of eight elements where nothing else asks otherwise, so that a node lies at every
#    corner of its square: the off-centre hole carries 16, not 12, and each bolt hole 8.
#  - Pinned counts: 10 or 14 intervals on the closed bore preserve the entire plate boundary. An odd bore or
#    10 intervals on a slot half circle leaves the face free; 6 elements on one half circle of the
#    round hole are carried to the other, 3 on a quarter to the other three.
#  - A full-quad recombination meshes the round hole and the slot submapped, and second order elements keep the round
#    hole submapped.
#  - submap_round_sweep.brep: a plate with a round hole, an L bracket with a bolt hole, a plate with a slot, a plate
#    with four bolt holes and a block with a round and a square hole, extruded by 30 mm and swept: hexahedra only, the
#    source a grid with four quads around every inner node but the corners of its rings, the hexahedra a multiple of
#    its quads.
#  The models were made by gmsh's OCC kernel through GmshCommon: plane surfaces of lines and circle arcs in z = 0 with
#  their holes as further curve loops, a closed circle by revolving a point and the ellipse a rational B-spline of one
#  closed edge, the solids extruded by 30 mm.
#  With the environment variable PMX_SUBMAP_PLOT_DIR set, the meshes are written into that folder as PNG images.
#
#  PrePoMax.com -f submap_round.brep -u MM_TON_S_C --script Test_Model_Meshing_Submap_Round.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import hashlib
import math
import os
import sys
import clr
clr.AddReference('CaeMesh')
clr.AddReference('System.Drawing')
from CaeMesh import SubmapFaceDetector
from System import Array
from System.Drawing import Bitmap, Brushes, Color, Font, Graphics, Pen, PointF, SolidBrush
from System.Drawing.Imaging import ImageFormat
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

MODELS = os.path.join(os.path.dirname(os.path.abspath(sys.argv[0])), "Models")
PLOT_DIR = os.environ.get("PMX_SUBMAP_PLOT_DIR")
MAX_SIZE = 5.0
SPACING = 150.0
SHEAR = math.tan(math.radians(15))
SHELLS = ["round hole", "two halves", "turned halves", "four quarters", "off-centre round", "four bolt holes",
          "L with round hole", "slot along", "slot across", "slot plate", "round and rectangle", "sheared round",
          "disc", "annulus", "elliptic hole", "coarse border", "disc of halves"]
FREE = []
LENSES = ["disc", "disc of halves"]
# The faces detected as submapped that are lens faces as well, by their quads: the slot plate a grid inside a ring
# along its outline, better than its lens grid (60 quads before the ring)
SUBMAPPED_LENSES = {"slot plate": 112}
# The faces no lattice can take that are meshed as rings (Test_Model_Meshing_Ring), by their quads
RINGS = {"annulus": 78, "elliptic hole": 240}
SOLIDS = ["plate round", "L bracket", "plate slot", "plate four holes", "round and square"]
# The round holes of every shape by centre and radius in the coordinates of the shape
ROUND_HOLES = {"round hole": [(30, 20, 10)], "two halves": [(30, 20, 10)], "turned halves": [(30, 20, 10)],
               "four quarters": [(30, 20, 10)], "off-centre round": [(20, 25, 8)],
               "four bolt holes": [(15, 15, 5), (65, 15, 5), (65, 45, 5), (15, 45, 5)],
               "L with round hole": [(42, 10, 5)], "round and rectangle": [(25, 25, 10)],
               "sheared round": [(30 + SHEAR * 20, 20, 8)], "coarse border": [(30, 20, 13)]}
# By shape: the number of holes, the number of round ones, the turns of the edges that turn twice, and the quads at the
# element size 5 (10 for the coarse border)
# (96, 96, 96, 96, 96, 208, 140, 164, 164 and 108 with one ring around every hole)
EXPECTED = {"round hole": (1, 1, [], 112), "two halves": (1, 1, [], 112), "turned halves": (1, 1, [], 112),
            "four quarters": (1, 1, [], 112), "off-centre round": (1, 1, [], 112), "four bolt holes": (4, 4, [], 256),
            "L with round hole": (1, 1, [], 72), "slot along": (1, 0, [-2, -2], 162),
            "slot across": (1, 0, [-2, -2], 180),
            "round and rectangle": (2, 1, [], 176), "sheared round": (1, 1, [], 124), "coarse border": (1, 1, [], 32)}
# The hexahedra of the swept solids at the element size 5; the plate with the slot on the counts of a sweep mirrored
# across its three planes (588 before), and 1064 with two rings of quads around the slot (854 with one, 644 before);
# 576, 612, 1152 and 984 for the others with one ring around every hole
# The round holes with a ring of quads around them, by shape and by swept solid: every one but the hole of the L,
# which lies 5 mm from the border with elements of 3.9 mm around it, and the one of the coarse border
RINGED = {"round hole": 1, "two halves": 1, "turned halves": 1, "four quarters": 1, "off-centre round": 1,
          "four bolt holes": 4, "round and rectangle": 1, "sheared round": 1}
SOURCE_RINGS = {"plate round": 1, "L bracket": 1, "plate four holes": 4, "round and square": 1, "plate slot": 1}
# The slot holes with a ring of quads around them (118 and 148 quads without, and 112 under the full-quad recombination)
SLOT_RINGS = {"slot along": 1, "slot across": 1}
EXPECTED_HEXAHEDRA = {"plate round": 672, "L bracket": 708, "plate slot": 1064, "plate four holes": 1536,
                      "round and square": 1080}


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


# Model access ---------------------------------------------------------------------------------------------------------
def parts_by_x(names, known=()):
    """The geometry parts not in known by the shape they were made from, told apart by where they lie along x."""
    parts = {}
    for part in pmx.model.geometry.parts:
        if part.name in known:
            continue
        xs = [c[0] for c in part.get_vertex_data().coordinates]
        parts[names[int(round(min(xs) / SPACING))]] = part
    check(sorted(parts) == sorted(names), "the parts were not all found: " + str(sorted(parts)))
    return parts


def offset(part):
    """Where the shape of the part starts along x: its index times the spacing."""
    xs = [c[0] for c in part.get_vertex_data().coordinates]
    return SPACING * int(round(min(xs) / SPACING))


def controller():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return form.GetType().GetField("_controller", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form)


def submapping_messages(part_name):
    """The submapping lines the last meshing of the part wrote to the output window, read off the main form."""
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    lines = list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    return [line[line.index("Submapping:"):] for line in lines[starts[-1]:] if "Submapping:" in line]


def detected_faces(part):
    """The faces of the part SubmapFaceDetector finds, read off the geometry of the model."""
    geometry = controller().Model.Geometry
    return list(SubmapFaceDetector.Detect(geometry, geometry.Parts[part.name], 135.0))


def edges_by_length(part):
    data = part.get_edge_data()
    result = {}
    for edge_id, geometry_id, length in zip([int(i) for i in data.ids], [int(i) for i in data.geometry_ids],
                                            [float(l) for l in data.lengths]):
        result.setdefault(round(length, 3), []).append((edge_id, geometry_id))
    return result


def edge_nodes(geometry_id):
    return pmx.create.selection_by_ids('femodel', 'nodes', 'geometry', [geometry_id]).preview().count


def mesh(part, recombine="Simple", second_order=False, max_size=MAX_SIZE, pins=()):
    """Meshes the part by a shell item; pins are (edge id, number of elements)."""
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Round_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                  [part.id]),
                                 relative_size=False, max_size=max_size, min_size=max_size / 10,
                                 second_order=second_order)
    names = ["PyTest_Round_Size"]
    for edge_id, count in pins:
        name = "PyTest_Round_Pin_" + str(edge_id)
        items.add_local_mesh_size(name, pmx.create.selection_by_ids('geometry', 'geometry', 'edges',
                                                                    {part.id: [edge_id]}), number_of_elements=count)
        names.append(name)
    items.add_shell_gmsh("PyTest_Round", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine=recombine)
    names.append("PyTest_Round")
    try:
        report = pmx.model.mesh.generate(part.name)
    finally:
        items.remove(names)
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])


# Mesh access ----------------------------------------------------------------------------------------------------------
class FaceMesh(object):
    """The elements of a meshed part by their corner nodes, with the coordinates of the nodes in the plane z = 0."""

    def __init__(self, part_name):
        meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part_name]
        check(len(meshed) == 1, "the part " + part_name + " was not meshed")
        self.xyz = dict(zip([int(i) for i in meshed[0].get_node_ids()],
                            [list(c) for c in meshed[0].get_node_coordinates()]))
        data = pmx.model.elements.get_data()
        offsets = [int(i) for i in data.offsets]
        connectivity = [int(i) for i in data.connectivity]
        node_counts = [int(n) for n in data.node_counts]
        index = dict((int(element_id), i) for i, element_id in enumerate(data.ids))
        self.elements = []
        self.node_counts = []
        for element_id in meshed[0].get_element_ids():
            i = index[int(element_id)]
            corners = 4 if node_counts[i] in (4, 8) else 3
            self.elements.append(connectivity[offsets[i]:offsets[i] + corners])
            self.node_counts.append(node_counts[i])
        self.uv = dict((node, (self.xyz[node][0], self.xyz[node][1])) for element in self.elements for node in element)

    def kinds(self):
        result = {}
        for element in self.elements:
            kind = "quadrilateral" if len(element) == 4 else "triangle"
            result[kind] = result.get(kind, 0) + 1
        return result


def boundary_nodes(quads):
    uses = {}
    for quad in quads:
        for k in range(len(quad)):
            edge = tuple(sorted((quad[k], quad[(k + 1) % len(quad)])))
            uses[edge] = uses.get(edge, 0) + 1
    return set(node for edge, count in uses.items() if count == 1 for node in edge)


def valences(quads):
    valence = {}
    for quad in quads:
        for node in quad:
            valence[node] = valence.get(node, 0) + 1
    return valence


def irregular_inner_nodes(quads):
    valence = valences(quads)
    boundary = boundary_nodes(quads)
    return [node for node, count in valence.items() if node not in boundary and count != 4]


def min_scaled_jacobian(quads, uv):
    """The smallest sine of a quad corner in the plane, the quads turned the way most of them turn; negative where a
    quad folds."""
    sines = []
    signs = 0
    for quad in quads:
        if len(quad) != 4:
            continue
        for c in range(4):
            p, a, b = uv[quad[c]], uv[quad[(c + 1) % 4]], uv[quad[(c + 3) % 4]]
            e1, e2 = (a[0] - p[0], a[1] - p[1]), (b[0] - p[0], b[1] - p[1])
            length = math.hypot(*e1) * math.hypot(*e2)
            sine = (e1[0] * e2[1] - e1[1] * e2[0]) / length if length > 0 else 0
            sines.append(sine)
            signs += 1 if sine > 0 else -1
    if not sines:
        return None
    return min(s if signs > 0 else -s for s in sines)


def plot(name, title, elements, uv, marks=()):
    """The elements as a PNG image, quads blue, triangles orange, inner nodes without four quads red, and the marked
    nodes green."""
    if not PLOT_DIR:
        return
    if not os.path.isdir(PLOT_DIR):
        os.makedirs(PLOT_DIR)
    us = [p[0] for p in uv.values()]
    vs = [p[1] for p in uv.values()]
    scale = 560.0 / max(max(us) - min(us), max(vs) - min(vs))
    width, height = int((max(us) - min(us)) * scale + 40), int((max(vs) - min(vs)) * scale + 70)
    bitmap = Bitmap(width, height)
    graphics = Graphics.FromImage(bitmap)
    graphics.Clear(Color.White)
    pen = Pen(Color.FromArgb(29, 60, 90), 1.0)
    quad_brush = SolidBrush(Color.FromArgb(219, 233, 246))
    triangle_brush = SolidBrush(Color.FromArgb(246, 217, 200))

    def at(node):
        return PointF(float(20 + (uv[node][0] - min(us)) * scale), float(height - 20 - (uv[node][1] - min(vs)) * scale))

    for element in elements:
        points = Array[PointF]([at(n) for n in element])
        graphics.FillPolygon(quad_brush if len(element) == 4 else triangle_brush, points)
        graphics.DrawPolygon(pen, points)
    for node in irregular_inner_nodes([e for e in elements if len(e) == 4]):
        p = at(node)
        graphics.FillEllipse(Brushes.Firebrick, p.X - 3, p.Y - 3, 6.0, 6.0)
    for node in marks:
        p = at(node)
        graphics.FillEllipse(Brushes.ForestGreen, p.X - 4, p.Y - 4, 8.0, 8.0)
    graphics.DrawString(title, Font("Arial", 11.0), Brushes.Black, 12.0, 8.0)
    bitmap.Save(os.path.join(PLOT_DIR, name + ".png"), ImageFormat.Png)
    graphics.Dispose()
    bitmap.Dispose()


def check_submapped(face, name, rings=0):
    """Quadrilaterals only, four quads around every inner node but the four of five quads at the corners of the ring
    around each round hole that has one, and no quad corner below the floor or folded."""
    kinds = face.kinds()
    check(list(kinds.keys()) == ["quadrilateral"], name + " must be quadrilaterals only: " + str(kinds))
    irregular = irregular_inner_nodes(face.elements)
    valence = valences(face.elements)
    check(len(irregular) == 4 * rings and all(valence[node] == 5 for node in irregular),
          name + " has " + str(len(irregular)) + " inner nodes without four quads, of " +
          str(sorted(valence[node] for node in irregular)) + " quads, instead of " + str(4 * rings) + " of five")
    quality = min_scaled_jacobian(face.elements, face.uv)
    check(quality is not None and quality >= 0.2, name + " has a quad corner of the scaled Jacobian " + str(quality))
    return quality


def is_free(face):
    return "triangle" in face.kinds() or len(irregular_inner_nodes([e for e in face.elements if len(e) == 4])) > 0


def is_ring(face):
    """Quadrilaterals only, every inner node in four quads and every boundary node in two: the grid of a ring."""
    if is_free(face):
        return False
    valence = valences(face.elements)
    return all(valence[node] == 2 for node in boundary_nodes(face.elements))


# Checks ---------------------------------------------------------------------------------------------------------------
def describe(face):
    """The loops of a detected face: the number of holes, of round holes, and the turns of the edges that turn twice."""
    holes = [] if face.Holes is None else list(face.Holes)
    round_holes = sum(1 for hole in holes if hole.IsRound)
    turns = [int(t) for loop in [face] + holes if loop.EdgeTurns is not None for t in loop.EdgeTurns if abs(t) == 2]
    return len(holes), round_holes, turns


def round_hole_corners(face, centre, radius):
    """The nodes on a round hole, its corner nodes, the angles of both about its centre, and whether a ring of quads
    lies around it. Without a ring the corners are the nodes of the hole of three quads; with one every node of the
    hole is a node of two quads, and the corners are the inner nodes of five quads within four rings of the hole."""
    valence = valences(face.elements)

    def distance(node):
        return math.hypot(face.xyz[node][0] - centre[0], face.xyz[node][1] - centre[1])

    on_hole = [node for node in valence if abs(distance(node) - radius) < 1E-3 * radius]
    ringed = len(on_hole) > 0 and all(valence[node] == 2 for node in on_hole)
    if ringed:
        reach = radius + 4 * 2 * math.pi * radius / len(on_hole)
        corners = [node for node in irregular_inner_nodes(face.elements) if valence[node] == 5 and
                   distance(node) < reach]
    else:
        corners = [node for node in on_hole if valence[node] == 3]
    angles = dict((node, math.degrees(math.atan2(face.xyz[node][1] - centre[1], face.xyz[node][0] - centre[0])))
                  for node in on_hole + corners)
    return on_hole, corners, angles, ringed


def check_round_holes(name, part, face):
    """Every round hole: a multiple of four nodes on it, and four corner nodes within half a node spacing of the 45
    degree directions. Returns the corner nodes, and the nodes, the corner angles and the ring of every hole."""
    dx = offset(part)
    marks = []
    found = []
    for cx, cy, r in ROUND_HOLES.get(name, []):
        on_hole, corners, angles, ringed = round_hole_corners(face, (cx + dx, cy), r)
        n = len(on_hole)
        check(n > 0 and n % 4 == 0,
              "a round hole of the " + name + " carries " + str(n) + " nodes, not a multiple of 4")
        spacing = 360.0 / n
        deviations = sorted(min(abs((angles[c] - d + 180) % 360 - 180) for d in (45, 135, -135, -45)) for c in corners)
        check(len(corners) == 4 and deviations[-1] <= 0.5 * spacing + 1E-6,
              "the corners of a round hole of the " + name + " are not near 45 degrees: " + str(len(corners)) +
              " corners off by " + str([round(d, 2) for d in deviations]) + " degrees, the spacing " +
              str(round(spacing, 2)))
        marks.extend(corners)
        found.append((n, sorted(round(angles[c], 1) for c in corners), ringed))
    return marks, found


def number_of_rings(name, part, face):
    dx = offset(part)
    return sum(1 for cx, cy, r in ROUND_HOLES.get(name, []) if round_hole_corners(face, (cx + dx, cy), r)[3])


def check_shells(parts):
    results = {}
    for name in SHELLS:
        part = parts[name]
        faces = detected_faces(part)
        size = 10.0 if name == "coarse border" else MAX_SIZE
        if name in RINGS:
            check(len(faces) == 0, "the " + name + " must not be detected")
            mesh(part)
            face = FaceMesh(part.name)
            quality = min_scaled_jacobian(face.elements, face.uv)
            check(is_ring(face) and len(face.elements) == RINGS[name] and quality >= 0.2 and
                  len(submapping_messages(part.name)) == 0,
                  "the " + name + " must be meshed as a ring of " + str(RINGS[name]) + " quads without a message: " +
                  str(face.kinds()))
            print(name + ": not detected, a ring of", len(face.elements), "quads, worst scaled Jacobian",
                  round(quality, 3))
            plot("round_" + name.replace(" ", "_"), name + ": a ring of " + str(len(face.elements)) + " quads",
                 face.elements, face.uv)
            continue
        if name in FREE:
            check(len(faces) == 0, "the " + name + " must not be detected")
            mesh(part)
            face = FaceMesh(part.name)
            check(is_free(face) and len(submapping_messages(part.name)) == 0,
                  "the " + name + " must be meshed free without a message: " + str(face.kinds()))
            print(name + ": not detected, free", face.kinds())
            plot("round_" + name.replace(" ", "_"), name + ": free " + str(face.kinds()), face.elements, face.uv)
            continue
        if name in SUBMAPPED_LENSES:
            check(len(faces) == 1, "the " + name + " must be detected as submapped: " + str(len(faces)) + " faces")
            mesh(part)
            face = FaceMesh(part.name)
            irregular = irregular_inner_nodes(face.elements)
            valence = valences(face.elements)
            quality = min_scaled_jacobian(face.elements, face.uv)
            check("triangle" not in face.kinds() and len(irregular) == 4 and
                  all(valence[node] == 3 for node in irregular) and len(submapping_messages(part.name)) == 0 and
                  quality >= 0.5 and len(face.elements) == SUBMAPPED_LENSES[name],
                  "the " + name + " must be meshed as a lens grid of " + str(SUBMAPPED_LENSES[name]) + " quads " +
                  "without a message: " + str(face.kinds()) + ", " + str(len(irregular)) + " irregular inner " +
                  "nodes, worst scaled Jacobian " + str(quality))
            print(name + ": detected, a lens grid", face.kinds(), "worst scaled Jacobian", round(quality, 3))
            plot("round_" + name.replace(" ", "_"), name + ": a lens grid " + str(face.kinds()), face.elements,
                 face.uv)
            continue
        if name in LENSES:
            check(len(faces) == 0, "the " + name + " must not be detected")
            mesh(part)
            face = FaceMesh(part.name)
            irregular = irregular_inner_nodes(face.elements)
            valence = valences(face.elements)
            check("triangle" not in face.kinds() and len(irregular) == 4 and
                  all(valence[node] == 3 for node in irregular) and len(submapping_messages(part.name)) == 0,
                  "the " + name + " must be meshed as a lens face without a message: " + str(face.kinds()))
            print(name + ": not detected, a lens face", face.kinds())
            plot("round_" + name.replace(" ", "_"), name + ": a lens face " + str(face.kinds()), face.elements,
                 face.uv)
            continue
        check(len(faces) == 1, "the " + name + " must be detected as submapped: " + str(len(faces)) + " faces")
        holes, round_holes, turns = describe(faces[0])
        mesh(part, max_size=size)
        face = FaceMesh(part.name)
        messages = submapping_messages(part.name)
        print(name + ": holes", holes, "round", round_holes, "double turns", turns, "elements", face.kinds(),
              "messages", messages)
        rings = number_of_rings(name, part, face)
        check(rings == RINGED.get(name, 0), "the " + name + " has a ring around " + str(rings) + " of its round " +
              "holes instead of " + str(RINGED.get(name, 0)))
        quality = check_submapped(face, "the " + name, rings + SLOT_RINGS.get(name, 0))
        check(len(messages) == 0, "the submapped " + name + " wrote: " + str(messages))
        marks, found = check_round_holes(name, part, face)
        print("   quads", len(face.elements), "worst scaled Jacobian", round(quality, 3), "round holes (nodes, corner "
              "angles)", found)
        if name in EXPECTED:
            expected_holes, expected_round, expected_turns, expected_quads = EXPECTED[name]
            check(holes == expected_holes and round_holes == expected_round and sorted(turns) == sorted(expected_turns),
                  "the " + name + " is classified with " + str(holes) + " holes, " + str(round_holes) + " round, and " +
                  "the double turns " + str(turns) + " against " + str(EXPECTED[name][:3]))
            check(len(face.elements) == expected_quads, "the " + name + " has " + str(len(face.elements)) +
                  " quads instead of " + str(expected_quads))
        plot("round_" + name.replace(" ", "_"), name + ": " + str(len(face.elements)) + " quads, worst scaled " +
             "Jacobian " + str(round(quality, 3)), face.elements, face.uv, marks)
        results[name] = face
    return results


def check_turned(parts, faces):
    """The two half circles turned by 30 degrees give the mesh of the two on the axis up to the node spacing: as many
    quads, and every node of one within half an element of a node of the other."""
    a, b = faces["two halves"], faces["turned halves"]
    da, db = offset(parts["two halves"]), offset(parts["turned halves"])
    pa = [(p[0] - da, p[1]) for p in a.uv.values()]
    pb = [(p[0] - db, p[1]) for p in b.uv.values()]
    worst = max(min(math.hypot(p[0] - q[0], p[1] - q[1]) for q in pb) for p in pa)
    print("turned halves: quads", len(a.elements), "and", len(b.elements), "nodes off by", round(worst, 3), "at most")
    check(len(a.elements) == len(b.elements) and worst <= 0.5 * MAX_SIZE,
          "the turned half circles give another mesh: " + str((len(a.elements), len(b.elements), worst)))


def check_coarse_border(part, face):
    """The walls of 7 mm beside the hole of r 13 at the element size 10 keep a cell between the hole and the border."""
    dx = offset(part)
    hole = [n for n, p in face.xyz.items() if abs(math.hypot(p[0] - dx - 30, p[1] - 20) - 13) < 1E-3]
    border = [n for n, p in face.xyz.items() if abs(p[1]) < 1E-6 or abs(p[1] - 40) < 1E-6]
    shared = [q for q in face.elements if any(n in hole for n in q) and any(n in border for n in q)]
    check(len(shared) > 0, "the coarse border has no quad between the hole and the border")
    print("coarse border: quads", len(face.elements), ", quads on both the hole and the border", len(shared))


def check_slot_plate_fine(parts):
    part = parts["slot plate"]
    mesh(part, max_size=1.5)
    face = FaceMesh(part.name)
    messages = submapping_messages(part.name)
    irregular = irregular_inner_nodes(face.elements)
    valence = valences(face.elements)
    print("slot plate at the element size 1.5:", face.kinds(), "irregular", len(irregular), messages)
    check(len(detected_faces(part)) == 1, "the slot plate must be detected")
    check("triangle" not in face.kinds() and len(irregular) == 4 and all(valence[node] == 3 for node in irregular) and
          len(messages) == 0, "the fine slot plate must be a lens grid without a message: " +
          str(face.kinds()) + ", " + str(len(irregular)) + " irregular inner nodes, " + str(messages))
    plot("round_slot_plate_fine", "slot plate at 1.5: a lens face " + str(face.kinds()), face.elements, face.uv)


def check_pins(parts):
    # 10 elements on the closed edge of the round hole
    part = parts["round hole"]
    edges = edges_by_length(part)[round(2 * math.pi * 10, 3)]
    check(len(edges) == 1, "the round hole has not one closed edge: " + str(edges))
    for count, quads in [(10, 100), (14, 112)]:
        mesh(part, pins=[(edges[0][0], count)])
        face = FaceMesh(part.name)
        messages = submapping_messages(part.name)
        quality = check_submapped(face, "round bore with " + str(count) + " intervals", 1)
        outer = {(x, y) for x in range(0, 61, 5) for y in (0, 40)} | {(x, y) for x in (0, 60) for y in range(0, 41, 5)}
        bore = {(round(30 + 10 * math.cos(2 * math.pi * i / count), 6),
                 round(20 + 10 * math.sin(2 * math.pi * i / count), 6)) for i in range(count)}
        actual = {tuple(round(c, 6) for c in face.uv[n]) for n in boundary_nodes(face.elements)}
        check(actual == outer | bore and len(face.elements) == quads and not messages,
              "the round bore changed the plate boundary or topology: " + str(messages))
        print("round bore", count, "quads", quads, "minimum scaled Jacobian", quality)
    # The 3 x 2 lattice hole needs one cell of material on every side, so its smallest outer grid is 5 x 4.
    plate_edges = edges_by_length(part)
    for nx, ny in [(5, 4), (4, 5)]:
        pins = [(edge, nx) for edge, _ in plate_edges[60]] + [(edge, ny) for edge, _ in plate_edges[40]]
        mesh(part, pins=pins + [(edges[0][0], 10)])
        face = FaceMesh(part.name)
        messages = submapping_messages(part.name)
        if nx == 5:
            check_submapped(face, "bore with one cell on every side", 1)
            check(len(face.elements) == 24 and not messages, "the tight 5 x 4 bore was refused: " + str(messages))
        else:
            check(is_free(face) and any("no room for the hole" in line for line in messages),
                  "the 4 x 5 bore must fall back at the width check: " + str(messages))
    mesh(part, pins=[(edges[0][0], 11)])
    messages = submapping_messages(part.name)
    check(any("round hole of Edge" in line and "is meshed free" in line for line in messages),
          "odd bore count fallback: " + str(messages))
    # 10 elements on a half circle of the slot
    part = parts["slot along"]
    edges = edges_by_length(part)[round(math.pi * 6, 3)]
    check(len(edges) == 2, "the slot has not two half circles: " + str(edges))
    mesh(part, pins=[(edges[0][0], 10)])
    face = FaceMesh(part.name)
    messages = submapping_messages(part.name)
    print("slot with 10 elements on a half circle:", face.kinds(), messages)
    check(is_free(face) and len(messages) == 1 and "turns twice" in messages[0] and
          "not a multiple of four" in messages[0], "10 elements on a half circle must leave the slot free with a " +
          "message: " + str(messages))
    # 6 elements on one half circle of the round hole are carried to the other
    part = parts["two halves"]
    edges = edges_by_length(part)[round(math.pi * 10, 3)]
    check(len(edges) == 2, "the round hole has not two half circles: " + str(edges))
    mesh(part, pins=[(edges[0][0], 6)])
    face = FaceMesh(part.name)
    counts = [edge_nodes(g) - 1 for _, g in edges]
    quality = check_submapped(face, "the round hole of two halves with 6 elements on one", 1)
    check(counts == [6, 6] and len(submapping_messages(part.name)) == 0,
          "6 elements on a half circle are not carried to the other: " + str(counts))
    print("two halves with 6 elements on one: the other carries", counts[1], "quads", len(face.elements),
          "worst scaled Jacobian", round(quality, 3))
    plot("round_two_halves_pinned_6", "Two halves, 6 elements on one: " + str(len(face.elements)) + " quads",
         face.elements, face.uv)
    # 3 elements on a quarter are carried to the other three
    part = parts["four quarters"]
    edges = edges_by_length(part)[round(math.pi * 5, 3)]
    check(len(edges) == 4, "the round hole has not four quarters: " + str(edges))
    mesh(part, pins=[(edges[0][0], 3)])
    face = FaceMesh(part.name)
    counts = [edge_nodes(g) - 1 for _, g in edges]
    check_submapped(face, "the round hole of four quarters with 3 elements on one", 1)
    check(counts == [3, 3, 3, 3] and len(submapping_messages(part.name)) == 0,
          "3 elements on a quarter are not carried to the others: " + str(counts))
    print("four quarters with 3 elements on one: the others carry", counts[1:], "quads", len(face.elements))


def check_variants(parts):
    for name in ["round hole", "slot along"]:
        part = parts[name]
        mesh(part, recombine="SimpleFullQuad")
        face = FaceMesh(part.name)
        messages = submapping_messages(part.name)
        print(name + " with the full-quad recombination:", face.kinds(), messages)
        quality = check_submapped(face, "the " + name + " with the full-quad recombination",
                                  number_of_rings(name, part, face) + SLOT_RINGS.get(name, 0))
        check(len(messages) == 0, "the full-quad " + name + " wrote: " + str(messages))
        check_round_holes(name, part, face)
        print("   submapped, worst scaled Jacobian", round(quality, 3))
        plot("round_" + name.replace(" ", "_") + "_full_quad", name + ", full-quad: " + str(len(face.elements)) +
             " quads", face.elements, face.uv)
    part = parts["round hole"]
    mesh(part, second_order=True)
    face = FaceMesh(part.name)
    check(all(count == 8 for count in face.node_counts), "the second order round hole has elements of other than 8 " +
          "nodes: " + str(set(face.node_counts)))
    check_submapped(face, "the second order round hole", 1)
    print("round hole: second order submapped,", len(face.elements), "quads of 8 nodes")


# Sweep ----------------------------------------------------------------------------------------------------------------
class SweptMesh(object):
    """The elements of a meshed part by their corner nodes, with the node coordinates."""

    def __init__(self, part_name):
        data = pmx.model.elements.get_data()
        offsets = [int(i) for i in data.offsets]
        connectivity = [int(i) for i in data.connectivity]
        node_counts = [int(n) for n in data.node_counts]
        index = dict((int(element_id), i) for i, element_id in enumerate(data.ids))
        meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part_name]
        check(len(meshed) == 1, "the part " + part_name + " was not meshed")
        self.xyz = dict(zip([int(i) for i in meshed[0].get_node_ids()],
                            [list(c) for c in meshed[0].get_node_coordinates()]))
        self.elements = []
        self.node_counts = []
        for element_id in meshed[0].get_element_ids():
            i = index[int(element_id)]
            corners = {8: 8, 20: 8, 6: 6, 15: 6, 4: 4, 10: 4, 5: 5, 13: 5}[node_counts[i]]
            self.elements.append(connectivity[offsets[i]:offsets[i] + corners])
            self.node_counts.append(node_counts[i])

    def kinds(self):
        names = {8: "hexahedron", 20: "hexahedron", 6: "wedge", 15: "wedge", 4: "tetrahedron", 10: "tetrahedron",
                 5: "pyramid", 13: "pyramid"}
        result = {}
        for count in self.node_counts:
            result[names[count]] = result.get(names[count], 0) + 1
        return result

    def source(self):
        """The quads of the hexahedra faces whose four nodes all lie in z = 0."""
        quads = []
        for element in self.elements:
            if len(element) != 8:
                continue
            for face in [(0, 1, 2, 3), (4, 5, 6, 7)]:
                nodes = [element[k] for k in face]
                if all(abs(self.xyz[node][2]) < 1E-6 for node in nodes):
                    quads.append(nodes)
        return quads


def check_sweeps():
    known = set(part.name for part in pmx.model.geometry.parts)
    pmx.import_file(os.path.join(MODELS, "submap_round_sweep.brep"))
    parts = parts_by_x(SOLIDS, known)
    items = pmx.model.mesh.setup_items
    for name, pin in [(name, None) for name in SOLIDS] + [("plate round", 10), ("plate round", 14)]:
        part = parts[name]
        selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id])
        items.add_meshing_parameters("PyTest_Round_Size", selection, relative_size=False, max_size=MAX_SIZE,
                                     min_size=MAX_SIZE / 10)
        items.add_sweep_mesh("PyTest_Round_Sweep", pmx.create.selection_by_ids('geometry', 'geometry', 'parts',
                                                                               [part.id]))
        names = ["PyTest_Round_Sweep", "PyTest_Round_Size"]
        if pin:
            rims = edges_by_length(part)[round(2 * math.pi * 10, 3)]
            for edge_id, geometry_id in rims:
                item = "PyTest_Round_Pin_" + str(edge_id)
                items.add_local_mesh_size(item, pmx.create.selection_by_ids('geometry', 'geometry', 'edges',
                                                                           {part.id: [edge_id]}), number_of_elements=pin)
                names.append(item)
        try:
            report = pmx.model.mesh.generate(part.name)
        finally:
            items.remove(names)
        check(report[part.name] == "", "sweeping the " + name + " reported: " + report[part.name])
        mesh_ = SweptMesh(part.name)
        kinds = mesh_.kinds()
        messages = submapping_messages(part.name)
        source = mesh_.source()
        print("swept " + name + ":", kinds, messages, "source quads", len(source))
        check(list(kinds.keys()) == ["hexahedron"] and len(messages) == 0,
              "the swept " + name + " must be hexahedra only: " + str(kinds) + " " + str(messages))
        uv = dict((node, (mesh_.xyz[node][0], mesh_.xyz[node][1])) for quad in source for node in quad)
        irregular = irregular_inner_nodes(source)
        valence = valences(source)
        quality = min_scaled_jacobian(source, uv)
        check(len(irregular) == 4 * SOURCE_RINGS.get(name, 0) and all(valence[node] == 5 for node in irregular) and
              quality >= 0.2, "the source of the swept " + name + " has " + str(len(irregular)) + " inner nodes " +
              "without four quads instead of " + str(4 * SOURCE_RINGS.get(name, 0)) + " of five, and a worst scaled " +
              "Jacobian of " + str(quality))
        check(len(source) > 0 and len(mesh_.elements) % len(source) == 0,
              "the hexahedra of the " + name + " are not a multiple of its " + str(len(source)) + " source quads")
        if pin:
            # Each quadratic rim has one corner and one midside node per pinned interval.
            check(set(mesh_.node_counts) == {20} and len(rims) == 2 and all(edge_nodes(g) == 2 * pin for _, g in rims),
                  "the sweep changed a pinned bore")
            check(len(source) == {10: 100, 14: 112}[pin] and len(mesh_.elements) == 6 * len(source),
                  "the sweep lost a layer of the pinned bore")
        elif name in EXPECTED_HEXAHEDRA:
            check(len(mesh_.elements) == EXPECTED_HEXAHEDRA[name], "the swept " + name + " has " +
                  str(len(mesh_.elements)) + " hexahedra instead of " + str(EXPECTED_HEXAHEDRA[name]))
        print("   hexahedra", len(mesh_.elements), "source", len(source), "quads x",
              len(mesh_.elements) // len(source), "layers, worst scaled Jacobian of the source", round(quality, 3))
        plot("round_source_" + name.replace(" ", "_"), "Source of the swept " + name + ": " + str(len(source)) +
             " quads", source, uv)


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = parts_by_x(SHELLS)
    faces = check_shells(parts)
    face = faces["round hole"]
    nodes = sorted(tuple(float(c).hex() for c in p) for p in face.xyz.values())
    connectivity = sorted(tuple(sorted(tuple(face.xyz[n]) for n in e)) for e in face.elements)
    fingerprint = hashlib.sha256(repr((nodes, connectivity)).encode("ascii")).hexdigest()
    print("round hole: fingerprint", fingerprint)
    check(fingerprint == "72cec81dbb1c955c35af555552847018da2bb482d0b46b5476f6ce0e77adc5d0",
          "the submapped plate with a round hole changed from its baseline mesh")
    check_turned(parts, faces)
    check_coarse_border(parts["coarse border"], faces["coarse border"])
    check_slot_plate_fine(parts)
    check_pins(parts)
    check_variants(parts)
    check_sweeps()
    print("TEST PASSED")


main()
