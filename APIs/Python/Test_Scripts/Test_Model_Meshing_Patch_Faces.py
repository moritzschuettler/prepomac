#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the plane shell faces that no single grid covers and that are split by straight cuts into patches, each laid
#as a lattice or as an annulus around one hole: a face that is its own mirror image is cut along its mirror line
#first and its halves are split alike; a hole gets spokes to the edges around it, a concave arc spokes along its
#normals. Of the plans that are as good, the one whose lattices take no turn along an edge is taken, since a turn
#there leaves a node of a smooth edge in one or three elements: the shaft lattices of the rod turn at the ends of the
#cuts, not along the hole. The cuts and the parts of the edges they split
#get their numbers of elements in the one balance of the counts of the shell.
#
#  - patch_faces.brep: plane faces side by side, one part each, meshed by the shell item with the quad-dominant
#    recombination at the element size 3:
#      a rod of a shaft 20 wide and an eye of the radius 15 with a hole of the radius 7, and a square of 100 with a
#      semicircular notch of the radius 20 in its top side.
#    Every face is quadrilaterals only, as many as recorded, every inner node in four of them, with a worst corner
#    sine as recorded and no message. The mesh of the rod is its own mirror image across the axis of the rod: the
#    parts of its edges and its cuts carry the same numbers of elements on both sides of it.
#    With 9 elements set on the bottom edge of the rod, which its axis crosses, the two sides cannot carry the same
#    numbers: the edge keeps its 9 elements and the rod is still meshed by its patches, quadrilaterals only with every
#    inner node in four of them and no message, the mirrored numbers being asked for only where the counts allow.
#  The model is written by Models/Generators/Make_Patch_Faces.py.
#
#  PrePoMax.com -f patch_faces.brep -u MM_TON_S_C --script Test_Model_Meshing_Patch_Faces.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
import sys
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

MAX_SIZE = 3.0
SPACING = 150.0
SHAPES = ["rod", "notched square"]
# By shape: the elements and the floor of the worst corner sine; filled from a run of the script with RECORD set to 1
EXPECTED = {"rod": (278, 0.70),
            "notched square": (1140, 0.76)}
# By shape: the valences of the inner nodes that are not in four elements. The rod has none, and every node of its hole
# in two elements (242 elements with two nodes of the hole in three of them, before its plan was chosen whatever way
# its loops are listed). The notch is followed by two rows of
# quads from lip to lip (GmshArcStrip), its two turns nodes of five on their outer side (1084 elements, both turns
# nodes of three on the arc, before)
IRREGULAR = {"notched square": [5, 5]}
# The shapes whose mesh is its own mirror image across the line x = the middle of the part, and how far a node may lie
# from the image of another one
MIRRORED = ["rod"]
MIRROR_TOLERANCE = 1e-3
SHAFT_WIDTH = 20.0
PINNED_COUNT = 9
RECORD = os.environ.get("PMX_PATCH_RECORD") == "1"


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


def messages(part_name):
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    lines = list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    return [line.strip() for line in lines[starts[-1]:] if "meshed free" in line or "meshed without" in line]


def mesh(part, pins=()):
    """Meshes the part by a shell item; pins are (edge id, number of elements)."""
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Patch_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                 [part.id]),
                                 relative_size=False, max_size=MAX_SIZE, min_size=MAX_SIZE / 10)
    names = ["PyTest_Patch", "PyTest_Patch_Size"]
    for edge_id, count in pins:
        names.append("PyTest_Patch_Pin_" + str(edge_id))
        items.add_local_mesh_size(names[-1], pmx.create.selection_by_ids('geometry', 'geometry', 'edges',
                                                                         {part.id: [edge_id]}),
                                  number_of_elements=count)
    items.add_shell_gmsh("PyTest_Patch", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine="QuadDominant")
    try:
        report = pmx.model.mesh.generate(part.name)
    finally:
        items.remove(names)
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])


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

    def irregular_valences(self):
        uses = {}
        valence = {}
        for element in self.elements:
            for k in range(len(element)):
                edge = tuple(sorted((element[k], element[(k + 1) % len(element)])))
                uses[edge] = uses.get(edge, 0) + 1
                valence[element[k]] = valence.get(element[k], 0) + 1
        boundary = set(node for edge, count in uses.items() if count == 1 for node in edge)
        return sorted(valence[node] for node in valence if node not in boundary and valence[node] != 4)

    def mirror_deviation(self):
        """The largest distance of the image of a node across the line x = the middle of the part to the nearest node."""
        points = list(self.xyz.values())
        middle = 0.5 * (min(p[0] for p in points) + max(p[0] for p in points))
        worst = 0.0
        for p in points:
            image = (2 * middle - p[0], p[1], p[2])
            worst = max(worst, min(sum((q[i] - image[i]) ** 2 for i in range(3)) for q in points))
        return math.sqrt(worst)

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


def check_pinned_odd_bottom(part):
    """The rod with an odd number of elements set on the edge its mirror line crosses keeps its patches."""
    data = part.get_edge_data()
    bottom = [int(i) for i, length in zip(data.ids, data.lengths) if abs(float(length) - SHAFT_WIDTH) < 1e-6]
    check(len(bottom) == 1, "the bottom edge of the rod was not found: " + str(bottom))
    mesh(part, pins=[(bottom[0], PINNED_COUNT)])
    face = FaceMesh(part.name)
    lowest = min(p[1] for p in face.xyz.values())
    count = len([1 for element in face.elements for k in range(len(element))
                 if all(abs(face.xyz[n][1] - lowest) < 1e-6 for n in (element[k - 1], element[k]))])
    triangles = face.triangles()
    irregular = face.irregular_valences()
    written = messages(part.name)
    print("rod with", PINNED_COUNT, "elements set on its bottom edge:", count, "elements on the edge,",
          len(face.elements), "elements,", triangles, "triangles, irregular inner nodes", irregular,
          "worst corner sine", round(face.min_corner_sine(), 3), "largest mirror deviation",
          round(face.mirror_deviation(), 3), "messages", written)
    check(count == PINNED_COUNT, "the bottom edge of the rod carries " + str(count) + " elements instead of the " +
          str(PINNED_COUNT) + " set on it")
    check(triangles == 0 and not written, "the rod with an odd bottom edge has triangles or wrote: " + str(written))
    check(irregular == [], "the rod with an odd bottom edge has the irregular inner nodes " + str(irregular) +
          ": it is not meshed by its patches")


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = parts_by_x(SHAPES)
    for name in SHAPES:
        mesh(parts[name])
        face = FaceMesh(parts[name].name)
        elements = len(face.elements)
        triangles = face.triangles()
        irregular = face.irregular_valences()
        quality = round(face.min_corner_sine(), 3)
        written = messages(parts[name].name)
        print(name + ":", elements, "elements,", triangles, "triangles, irregular inner nodes", irregular,
              "worst corner sine", quality, "messages", written)
        check(triangles == 0 and not written, "the " + name + " has triangles or wrote: " + str(written))
        check(irregular == IRREGULAR.get(name, []), "the " + name + " has the irregular inner nodes " + str(irregular))
        if name in MIRRORED:
            deviation = face.mirror_deviation()
            print(name + ": largest mirror deviation", round(deviation, 6))
            check(deviation <= MIRROR_TOLERANCE, "the mesh of the " + name + " is no mirror image of itself: a node " +
                  "lies " + str(round(deviation, 4)) + " from the image of the nearest one")
        expected = EXPECTED[name]
        if expected is None:
            check(False, "no values are recorded for the " + name)
            continue
        check(elements == expected[0], "the " + name + " has " + str(elements) + " elements instead of " +
              str(expected[0]))
        check(quality >= expected[1], "the " + name + " has a corner of the sine " + str(quality) + ", below " +
              str(expected[1]))
    check_pinned_odd_bottom(parts["rod"])
    print("TEST RECORDED" if RECORD else "TEST PASSED")


main()
