#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the rows of quads the gmsh shell item lays along the edges of the faces it meshes free (boundary_layer): the
#free mesh of a face is pillowed - every node of a boundary loop gets a copy inside the face, which its elements take
#over, every segment of the loop is joined to the copies of its nodes by a quad - and smoothed on the surface. An edge
#inside the face is cut open, each side a loop of its own. The row is left out beside a corner sharper than 50
#degrees, at the free end of an edge inside the face, where a seam leaves the loop and where the face is one element
#thin, with a triangle at each end; a full-quad recombination lays a loop only where none is left out.
#
#  - boundary_row_faces.brep: shell faces side by side, one part each, meshed by the shell item with the quad-dominant
#    recombination at the element size 4:
#      a plate 100 x 60 with a V notch of 40 degrees, a round hole of the radius 8 and a straight edge inside it,
#      a zone of a sphere between the elevations 10 and 60 degrees (two round loops and a seam),
#      a quarter of a cylinder wall with an arc inside it, and
#      a ring segment between the radii 40 and 50, a face two elements thin, and
#      an L with a corner turning 270 degrees into the face.
#    The sphere, the wall, the ring segment and the L are meshed free (no transfinite, submapped or three-sided faces).
#    With 'All' at least 85 % of the nodes on the edges sit in a row (in two quads, four on an edge inside, their edge
#    into the face within 25 degrees of square to it), more than without rows unless the free mesh has that already (the
#    sphere zone); the triangles the rows end in where they are left out are joined into quads, every corner of the
#    faces turning less than 135 degrees lies in one quad, also where the free mesh splits it in two (the ring segment,
#    the L), and the 270 degree corner of the L lies in three. 'Holes' lays the rows of the plate along the hole and the
#    inner edge only. 'Irregular' lays them only along the sides between corners that break the boundary rule - every
#    node of the side in max(1, round(angle / 90)) elements, every other node of their elements in four - and along a
#    side the rows would break, and keeps them only when the mesh earns its place against the free one: a worst
#    scaled Jacobian of 0.5 and 90 % of the free mesh's at least (or the free mesh's when that is lower) and, with
#    elements added or that corner lowered, fewer nodes off the rule. The L gets its rows so (256 quads, worst corner
#    sine 0.664 from 0.71); the plate, whose rows are those of 'All' and would lower its worst corner from 0.602 to
#    0.526, and the wall, whose rows would leave more nodes off the rule, keep their free mesh (the plate had the 551
#    elements of 'All' while 0.45 and 80 % were the floor). 'Irregular' writes one line for the part, that its face
#    was changed or keeps its mesh, and nothing about a single face. 'BlossomFullQuad' lays only the loops
#    with no node left out and keeps quads only. The edges are turned so that the faces keep the rule but for a node at
#    a corner, four at the corners of the wall, and a node at the seam of the sphere zone. No face writes with 'All'
#    or 'Holes' that its rows were refused, the elements, the triangles and the worst corner sine are as
#    recorded, and the item keeps and shows the setting; a new item has 'Irregular'.
#  The model is written by Models/Generators/Make_Boundary_Row_Faces.py.
#
#  PrePoMax.com -f boundary_row_faces.brep -u MM_TON_S_C --script Test_Model_Meshing_Boundary_Rows.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

MAX_SIZE = 4.0
SPACING = 150.0
SHAPES = ["plate", "sphere zone", "wall", "ring segment", "L"]
FREE = {"transfinite_four_sided": False, "transfinite_submapped": False, "transfinite_three_sided": "No"}
# By case: the elements, the triangles and the floor of the worst corner sine; filled from a run with RECORD set
EXPECTED = {("plate", "None", "QuadDominant"): (431, 0, 0.60),
            ("plate", "All", "QuadDominant"): (551, 0, 0.52),
            ("plate", "Holes", "QuadDominant"): (481, 0, 0.54),
            ("plate", "All", "BlossomFullQuad"): (496, 0, 0.45),
            ("sphere zone", "None", "QuadDominant"): (814, 0, 0.72),
            ("wall", "None", "QuadDominant"): (364, 0, 0.68),
            ("wall", "All", "QuadDominant"): (444, 0, 0.62),
            ("L", "Irregular", "QuadDominant"): (256, 0, 0.66),
            ("ring segment", "None", "QuadDominant"): (80, 0, 0.67),
            ("ring segment", "All", "QuadDominant"): (127, 0, 0.58)}
# By case: the most irregular nodes on the boundary and in the first row of elements at it; those left are a node at
# a corner and the ends of the rows of the sphere zone at its seam
VALENCES = {("plate", "All"): (0, 1), ("sphere zone", "All"): (0, 1),
            ("wall", "All"): (0, 4), ("ring segment", "All"): (0, 0), ("L", "All"): (0, 1)}
# The faces whose rows would lower the worst corner below max(0.45, 80 %) of that of the free mesh
REFUSED = []
RECORD = os.environ.get("PMX_ROWS_RECORD") is not None
MIN_RING_SHARE = 0.85


def check(condition, message):
    if not condition:
        if RECORD:
            print("CHECK FAILED: " + message)
            return
        raise Exception("TEST FAILED: " + message)


def parts_by_x(shapes):
    parts = {}
    for part in pmx.model.geometry.parts:
        xs = [c[0] for c in part.get_vertex_data().coordinates]
        parts[shapes[int((0.5 * (min(xs) + max(xs)) + 0.5 * SPACING) // SPACING)]] = part
    check(sorted(parts) == sorted(shapes), "the parts were not all found: " + str(sorted(parts)))
    return parts


def output_lines():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))


def mesh(part, layer, recombine, free):
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Rows_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                [part.id]),
                                 relative_size=False, max_size=MAX_SIZE, min_size=MAX_SIZE / 10)
    arguments = dict(FREE) if free else {}
    arguments["boundary_layer"] = "None" if layer is None else layer
    items.add_shell_gmsh("PyTest_Rows", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine=recombine, **arguments)
    try:
        report = pmx.model.mesh.generate(part.name)
    finally:
        items.remove(["PyTest_Rows", "PyTest_Rows_Size"])
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])
    # The output window keeps a limited number of lines: those after the last start of this meshing
    lines = output_lines()
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part.name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part.name)
    return [line.strip() for line in lines[starts[-1]:] if "Boundary rows:" in line]


class FaceMesh(object):
    """The elements of a meshed part by their corner nodes, and the coordinates of its nodes."""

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
        for element_id in meshed[0].get_element_ids():
            i = index[int(element_id)]
            corners = 4 if node_counts[i] in (4, 8) else 3
            self.elements.append(connectivity[offsets[i]:offsets[i] + corners])

    def triangles(self):
        return len([element for element in self.elements if len(element) == 3])

    def min_corner_sine(self):
        worst = 1.0
        for element in self.elements:
            n = len(element)
            for k in range(n):
                p, a, b = self.xyz[element[k]], self.xyz[element[(k + 1) % n]], self.xyz[element[k - 1]]
                u = [a[i] - p[i] for i in range(3)]
                v = [b[i] - p[i] for i in range(3)]
                cross = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]]
                worst = min(worst, math.sqrt(sum(c * c for c in cross)) /
                            (math.sqrt(sum(c * c for c in u)) * math.sqrt(sum(c * c for c in v))))
        return worst

    def irregular_counts(self):
        """The nodes on the boundary not in max(1, round(angle / 90 degrees)) elements, the angle their elements fill,
        and the inner nodes not in four elements on an element that touches the boundary."""
        boundary = set(node for edge, elements in self.edge_uses().items() if len(elements) == 1 for node in edge)
        angles = {}
        counts = {}
        for element in self.elements:
            n = len(element)
            for k in range(n):
                p, a, b = self.xyz[element[k]], self.xyz[element[(k + 1) % n]], self.xyz[element[k - 1]]
                u = [a[i] - p[i] for i in range(3)]
                v = [b[i] - p[i] for i in range(3)]
                cosine = sum(u[i] * v[i] for i in range(3)) / math.sqrt(sum(c * c for c in u) * sum(c * c for c in v))
                angles[element[k]] = angles.get(element[k], 0.0) + math.degrees(math.acos(max(-1.0, min(1.0, cosine))))
                counts[element[k]] = counts.get(element[k], 0) + 1
        on_boundary = [node for node in boundary if counts[node] != max(1, int(round(angles[node] / 90.0)))]
        first_row = set(node for element in self.elements if any(other in boundary for other in element)
                        for node in element if node not in boundary and counts[node] != 4)
        return len(on_boundary), len(first_row)

    def corner_elements(self):
        """The number of elements at each node of the boundary where the angles of its elements add up to less than
        135 degrees."""
        boundary = set(node for edge, elements in self.edge_uses().items() if len(elements) == 1 for node in edge)
        angles = {}
        counts = {}
        for element in self.elements:
            n = len(element)
            for k in range(n):
                if element[k] not in boundary: continue
                p, a, b = self.xyz[element[k]], self.xyz[element[(k + 1) % n]], self.xyz[element[k - 1]]
                u = [a[i] - p[i] for i in range(3)]
                v = [b[i] - p[i] for i in range(3)]
                cosine = sum(u[i] * v[i] for i in range(3)) / math.sqrt(sum(c * c for c in u) * sum(c * c for c in v))
                angles[element[k]] = angles.get(element[k], 0.0) + math.degrees(math.acos(max(-1.0, min(1.0, cosine))))
                counts[element[k]] = counts.get(element[k], 0) + 1
        return [counts[node] for node in angles if angles[node] < 135.0]

    def edge_uses(self):
        uses = {}
        for element in self.elements:
            n = len(element)
            for k in range(n):
                edge = tuple(sorted((element[k], element[(k + 1) % n])))
                uses.setdefault(edge, []).append(element)
        return uses

    def ring_share(self, on_loop=None, on_curve=None):
        """The share of the nodes on the boundary - edges of one element - and on the edge inside the face the second
        function picks that sit in a row: in two quads and no other element, or in four quads on an edge inside, and
        every other edge of theirs leaving the boundary within 25 degrees of its normal, as a row of quads leaves them.
        A node where the boundary turns by more than 30 degrees, an end of the edge inside and a node the first
        function, when given, does not pick are not counted."""
        uses = self.edge_uses()
        self.edge_set = set(uses)
        boundary = set(edge for edge, elements in uses.items() if len(elements) == 1)
        inside = set(edge for edge, elements in uses.items() if on_curve is not None and len(elements) == 2 and
                     on_curve(self.xyz[edge[0]]) and on_curve(self.xyz[edge[1]]))
        node_edges = {}
        for edge in boundary | inside:
            for node in edge:
                node_edges.setdefault(node, []).append(edge)
        node_elements = {}
        for element in self.elements:
            for node in element:
                node_elements.setdefault(node, []).append(element)
        counted = 0
        rows = 0
        for node, edges in node_edges.items():
            if len(edges) != 2 or (on_loop is not None and not on_loop(self.xyz[node])): continue
            a, b = [self.xyz[edge[0] if edge[1] == node else edge[1]] for edge in edges]
            p = self.xyz[node]
            u = [a[i] - p[i] for i in range(3)]
            v = [p[i] - b[i] for i in range(3)]
            cosine = sum(u[i] * v[i] for i in range(3)) / math.sqrt(sum(c * c for c in u) * sum(c * c for c in v))
            if cosine < math.cos(math.radians(30)): continue
            counted += 1
            elements = node_elements[node]
            wanted = 4 if edges[0] in inside else 2
            if len(elements) != wanted or any(len(element) != 4 for element in elements): continue
            tangent = [a[i] - b[i] for i in range(3)]
            others = set(other for element in elements for other in element if other != node and
                         tuple(sorted((node, other))) in self.edge_set and
                         tuple(sorted((node, other))) not in edges)
            straight = True
            for other in others:
                w = [self.xyz[other][i] - p[i] for i in range(3)]
                cosine = abs(sum(tangent[i] * w[i] for i in range(3))) / math.sqrt(sum(c * c for c in tangent) *
                                                                                    sum(c * c for c in w))
                straight = straight and cosine <= math.sin(math.radians(25))
            if straight: rows += 1
        return rows / float(counted) if counted else 0.0


def on_plate_hole(p):
    return abs(math.hypot(p[0] - 25.0, p[1] - 22.0) - 8.0) < 1E-3


def on_plate_edge_inside(p):
    # The straight edge from (60, 15) to (85, 35)
    dx, dy = 25.0, 20.0
    t = ((p[0] - 60.0) * dx + (p[1] - 15.0) * dy) / (dx * dx + dy * dy)
    return -1E-6 <= t <= 1 + 1E-6 and abs((p[0] - 60.0) * dy - (p[1] - 15.0) * dx) / math.hypot(dx, dy) < 1E-3


def on_wall_arc(p):
    # The arc inside the cylinder wall of the radius 50 about the z axis through (300, 0), at the height 30
    x, y = p[0] - 2 * SPACING, p[1]
    angle = math.degrees(math.atan2(y, x))
    return abs(math.hypot(x, y) - 50.0) < 1E-3 and 25.0 - 1E-6 <= angle <= 65.0 + 1E-6 and abs(p[2] - 30.0) < 1E-3


def run_case(parts, shape, layer, recombine, free, on_curve=None, refusable=False):
    written = mesh(parts[shape], layer, recombine, free)
    face = FaceMesh(parts[shape].name)
    elements = len(face.elements)
    triangles = face.triangles()
    quality = round(face.min_corner_sine(), 3)
    share = round(face.ring_share(None, on_curve), 3)
    print(shape, layer, recombine + ":", elements, "elements,", triangles, "triangles, worst corner sine", quality,
          "ring share", share, "messages", written)
    # Irregular writes one line for the part: whether its face was changed or keeps its mesh
    if layer == "Irregular":
        check(len(written) == 1 and written[0].endswith(("Boundary rows: 1 face changed.",
                                                         "Boundary rows: 1 face keeps its mesh.")),
              "the " + shape + " with Irregular wrote: " + str(written))
        refused = len(written) == 1 and "keeps its mesh" in written[0]
        check(refused == refusable, "the " + shape + " with Irregular wrote: " + str(written))
    else:
        refused = refusable and len(written) == 1 and "gets no row" in written[0]
        check(not written or refused, "the " + shape + " wrote: " + str(written))
    if refused: return face, None
    expected = EXPECTED.get((shape, layer or "None", recombine))
    if expected is not None:
        check(elements == expected[0], "the " + shape + " with " + str(layer) + " has " + str(elements) +
              " elements instead of " + str(expected[0]))
        check(triangles == expected[1], "the " + shape + " with " + str(layer) + " has " + str(triangles) +
              " triangles instead of " + str(expected[1]))
        check(quality >= expected[2], "the " + shape + " with " + str(layer) + " has a corner of the sine " +
              str(quality) + ", below " + str(expected[2]))
    return face, share


def check_valences(face, shape, layer):
    on_boundary, first_row = face.irregular_counts()
    limits = VALENCES.get((shape, layer))
    print(shape, layer, "irregular nodes on the boundary", on_boundary, "and in the first row", first_row)
    if limits is None: return
    check(on_boundary <= limits[0] and first_row <= limits[1], "the " + shape + " with " + layer + " has " +
          str(on_boundary) + " irregular nodes on the boundary and " + str(first_row) + " in the first row, more " +
          "than " + str(limits))


def check_corners(face, shape, number):
    counts = face.corner_elements()
    print(shape, "corners below 135 degrees in", counts, "elements")
    check(len(counts) == number and all(count == 1 for count in counts), "the corners of the " + shape +
          " lie in " + str(counts) + " elements, not " + str(number) + " in one quad each")


def check_settings(parts):
    items = pmx.model.mesh.setup_items
    selection = pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [parts["plate"].id])
    item = items.add_shell_gmsh("PyTest_Rows_Settings", selection, algorithm_recombine="QuadDominant",
                                boundary_layer="Holes")
    try:
        settings = item.get_settings()
        check(settings.get("boundary_layer") == "Holes", "get_settings shows the boundary layer as " +
              str(settings.get("boundary_layer")))
        item = items.replace_shell_gmsh("PyTest_Rows_Settings", algorithm_2d="FrontalDelaunay")
        check(item.get_settings().get("boundary_layer") == "Holes", "replace_shell_gmsh lost the boundary layer")
        item = items.replace_shell_gmsh("PyTest_Rows_Settings", boundary_layer="Irregular")
        check(item.get_settings().get("boundary_layer") == "Irregular", "get_settings shows the boundary layer as " +
              str(item.get_settings().get("boundary_layer")) + " instead of Irregular")
        refused = False
        try:
            items.replace_shell_gmsh("PyTest_Rows_Settings", boundary_layer="Corners")
        except Exception as e:
            refused = "boundary_layer" in str(e)
        check(refused, "an unknown boundary layer was not refused naming boundary_layer")
        default = items.add_shell_gmsh("PyTest_Rows_Default", selection)
        check(default.get_settings().get("boundary_layer") == "Irregular", "a new item has the boundary layer " +
              str(default.get_settings().get("boundary_layer")) + " instead of Irregular")
        item = items.replace_shell_gmsh("PyTest_Rows_Default", boundary_layer="None")
        check(item.get_settings().get("boundary_layer") == "None", "get_settings shows the boundary layer as " +
              str(item.get_settings().get("boundary_layer")) + " instead of None")
    finally:
        items.remove([name for name in ["PyTest_Rows_Settings", "PyTest_Rows_Default"]
                      if name in [i.name for i in items]])


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = parts_by_x(SHAPES)
    check_settings(parts)
    # The plate: without rows, with all of them, and with those of the hole and the inner edge only
    outer = lambda p: not on_plate_hole(p)
    face, share_none = run_case(parts, "plate", None, "QuadDominant", False, on_plate_edge_inside)
    none_elements = len(face.elements)
    hole_none = face.ring_share(on_plate_hole)
    outer_none = face.ring_share(outer)
    face, share_all = run_case(parts, "plate", "All", "QuadDominant", False, on_plate_edge_inside)
    check_corners(face, "plate", 6)
    check_valences(face, "plate", "All")
    hole_all = face.ring_share(on_plate_hole)
    outer_all = face.ring_share(outer)
    all_elements = len(face.elements)
    face, share_holes = run_case(parts, "plate", "Holes", "QuadDominant", False, on_plate_edge_inside)
    hole_holes = face.ring_share(on_plate_hole)
    outer_holes = face.ring_share(outer)
    print("plate ring shares - hole: None %.3f, All %.3f, Holes %.3f; outer loop: None %.3f, All %.3f, Holes %.3f" %
          (hole_none, hole_all, hole_holes, outer_none, outer_all, outer_holes))
    check(share_all >= MIN_RING_SHARE, "the rows of the plate cover " + str(share_all) + " of its edges")
    check(share_all > share_none + 0.1, "the plate with rows covers hardly more of its edges than without")
    check(hole_all > hole_none and hole_holes > hole_none, "the hole of the plate has no more row with rows")
    check(outer_all > outer_none + 0.1, "the outer loop of the plate has no more row with All")
    check(len(face.elements) < all_elements - 40, "the plate with Holes has rows along its outer loop too")
    # Irregular: every side of this free mesh breaks the boundary rule, so its rows are those of All, which lower
    # the worst corner by more than a tenth: the plate keeps its free mesh and the line says so
    face, share = run_case(parts, "plate", "Irregular", "QuadDominant", False, on_plate_edge_inside, True)
    check(share is None and len(face.elements) == none_elements,
          "the plate with Irregular was expected to keep its free mesh")
    check_corners(face, "plate with Irregular", 6)
    # A full-quad recombination keeps quads only: the outer loop, with the notch, and the inner edge, with its free
    # ends, are left out and the hole gets its row
    face, _ = run_case(parts, "plate", "All", "BlossomFullQuad", False, on_plate_edge_inside)
    check(face.triangles() == 0, "the full-quad plate has triangles")
    check(face.ring_share(on_plate_hole) > hole_none, "the hole of the full-quad plate has no row")
    # The curved faces and the thin one, meshed free, without rows and with them
    # A face whose worst corner the rows would lower too far keeps its free mesh and says so
    for shape, on_curve, corners in [("sphere zone", None, 0), ("wall", on_wall_arc, 4), ("ring segment", None, 4)]:
        face_none, share_none = run_case(parts, shape, None, "QuadDominant", True, on_curve)
        face, share = run_case(parts, shape, "All", "QuadDominant", True, on_curve, shape in REFUSED)
        if shape not in REFUSED:
            check_corners(face, shape, corners)
            check_valences(face, shape, "All")
        if shape in REFUSED:
            check(share is None and len(face.elements) == len(face_none.elements),
                  "the " + shape + " was expected to keep its free mesh")
            continue
        check(share >= MIN_RING_SHARE and (share > share_none or share_none >= MIN_RING_SHARE),
              "the rows of the " + shape + " cover " + str(share) + " of its edges, " + str(share_none) +
              " without rows")
    # Irregular: every way of laying the rows of the wall leaves more nodes at its edges off the boundary rule than
    # its free mesh, counted on both sides of its arc, so it keeps the free mesh and says so
    face, share = run_case(parts, "wall", "Irregular", "QuadDominant", True, on_wall_arc, True)
    check(share is None, "the wall with Irregular was expected to keep its free mesh")
    check_corners(face, "wall with Irregular", 4)
    # The L: its corner turning 270 degrees into the face fans out into three quads, one of them joining the copies
    # on either side of it to an inner node
    _, share_none = run_case(parts, "L", None, "QuadDominant", True)
    face, share = run_case(parts, "L", "All", "QuadDominant", True)
    check(share >= MIN_RING_SHARE and share > share_none, "the rows of the L cover " + str(share) + " of its edges, " +
          str(share_none) + " without rows")
    check_corners(face, "L", 5)
    check_valences(face, "L", "All")
    corner = [node for node, p in face.xyz.items() if abs(p[0] - 4 * SPACING - 30) < 1E-6 and abs(p[1] - 30) < 1E-6]
    around = [element for element in face.elements if corner and corner[0] in element]
    check(len(corner) == 1 and len(around) == 3 and all(len(element) == 4 for element in around),
          "the corner of the L lies in " + str([len(element) for element in around]) + " elements, not three quads")
    # Irregular: the rows of the L earn their place and are kept, fewer of them than with All
    all_elements = len(face.elements)
    face, share = run_case(parts, "L", "Irregular", "QuadDominant", True)
    check(share is not None and all_elements >= len(face.elements) > 212,
          "the L with Irregular was expected to get rows, no more than with All: " + str(len(face.elements)))
    check_corners(face, "L with Irregular", 5)
    print("TEST PASSED")


main()
