#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that the patches of a plane shell face (PatchPartition) do not depend on how the face is listed: on the vertex
#its loops start at, on the way round they run, and on the face being turned or mirrored in its plane. The lattice of a
#region is found on its cycle listed in one way by its shape alone, a region and its mirror image getting the same
#lattice; the solution of a region is chosen from all that were found, not by the order they were found in; and the
#cut along the normal at a vertex where two arcs meet follows the tangent between its two chords. Before this, the rod
#got three plans by the vertex its outer loop started at: its shaft lattices turning along the hole, which left two
#nodes of the hole in three elements, turning on the outer arc, or cut once more.
#
#  - patch_listings.brep: the two faces of patch_faces.brep, one part each, 150 apart along x.
#      The rod six times: its loops from vertex 0 forward; the outer loop from vertex 2 and the hole from vertex 1; the
#      outer loop from vertex 3; both loops backward; both backward from vertex 1 and the face turned by 90 degrees;
#      the face mirrored.
#      The notched square three times: from vertex 0 forward; from vertex 3; backward from vertex 1 and mirrored.
#  - Meshed by the shell item with the quad-dominant recombination at the element sizes 3 and 2.25, every variant of a
#    shape is quadrilaterals only with no message, has as many elements as the first one and the same inner nodes that
#    are not in four elements, and, moved back to where the first one lies, a node within NODE_TOLERANCE of every
#    node of the first one: the same mesh up to the numbers of its nodes, the smoothing moving a node by up to 0.01
#    with the order of the nodes. Before solutions that are as good were told apart by their cuts, the rod listed
#    backward took the spokes of its upper patches from the middle of the arcs of the hole instead of from its
#    vertices, and at the size 2.25 its hole 18 and 26 elements on its two edges instead of 22 and 22.
#  The model is written by Models/Generators/Make_Patch_Listings.py.
#
#  PrePoMax.com -f patch_listings.brep -u MM_TON_S_C --script Test_Model_Meshing_Patch_Listings.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

SIZES = [3.0, 2.25]
SPACING = 150.0
# By shape: how each of its variants lies in its plane
SHAPES = [("rod", ["as drawn", "as drawn", "as drawn", "as drawn", "turned", "mirrored"]),
          ("notched square", ["as drawn", "as drawn", "mirrored"])]
NODE_TOLERANCE = 0.05


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def parts_by_number():
    parts = {}
    for part in pmx.model.geometry.parts:
        xs = [c[0] for c in part.get_vertex_data().coordinates]
        parts[int(min(xs) // SPACING)] = part
    number = sum(len(placements) for _, placements in SHAPES)
    check(sorted(parts) == list(range(number)), "the parts were not all found: " + str(sorted(parts)))
    return parts


def messages(part_name):
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    lines = list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    return [line.strip() for line in lines[starts[-1]:] if "meshed free" in line or "meshed without" in line]


def mesh(part, size):
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Listing_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                   [part.id]),
                                 relative_size=False, max_size=size, min_size=size / 10)
    items.add_shell_gmsh("PyTest_Listing", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine="QuadDominant")
    try:
        report = pmx.model.mesh.generate(part.name)
    finally:
        items.remove(["PyTest_Listing", "PyTest_Listing_Size"])
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])


def as_drawn(point, placement, dx):
    """The point of a variant where the face as drawn has it: the inverse of the placement of the generator."""
    x, y = point[0] - dx, point[1]
    if placement == "turned": x, y = y, 100 - x
    elif placement == "mirrored": x = 100 - x
    return (x, y)


class FaceMesh(object):
    """The elements of a meshed part by their corner nodes, and its nodes where the face as drawn has them."""

    def __init__(self, part_name, placement, dx):
        meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part_name]
        check(len(meshed) == 1, "the part " + part_name + " was not meshed")
        self.points = [as_drawn(c, placement, dx) for c in meshed[0].get_node_coordinates()]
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

    def deviation_from(self, other):
        """The largest distance of a node of the other mesh to the nearest node of this one."""
        cells = {}
        for p in self.points:
            cells.setdefault((int(math.floor(p[0])), int(math.floor(p[1]))), []).append(p)
        worst = 0.0
        for p in other.points:
            i, j = int(math.floor(p[0])), int(math.floor(p[1]))
            near = [q for a in (i - 1, i, i + 1) for b in (j - 1, j, j + 1) for q in cells.get((a, b), [])]
            if not near: return float("inf")
            worst = max(worst, min((q[0] - p[0]) ** 2 + (q[1] - p[1]) ** 2 for q in near))
        return math.sqrt(worst)


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = parts_by_number()
    number = 0
    for shape, placements in SHAPES:
        for size in SIZES:
            first = None
            for variant, placement in enumerate(placements):
                part = parts[number + variant]
                mesh(part, size)
                face = FaceMesh(part.name, placement, SPACING * (number + variant))
                written = messages(part.name)
                case = "variant " + str(variant) + " of the " + shape + " at the size " + str(size)
                check(face.triangles() == 0 and not written, case + " has triangles or wrote: " + str(written))
                if first is None:
                    first = face
                    print(shape, "at the size", size, ":", len(face.elements), "elements, irregular inner nodes",
                          face.irregular_valences())
                    continue
                deviation = max(first.deviation_from(face), face.deviation_from(first))
                print("  variant", variant, "(" + placement + "):", len(face.elements), "elements,",
                      "irregular inner nodes", face.irregular_valences(), "largest node deviation", round(deviation, 6))
                check(len(face.elements) == len(first.elements), case + " has " + str(len(face.elements)) +
                      " elements instead of the " + str(len(first.elements)) + " of the first variant")
                check(face.irregular_valences() == first.irregular_valences(), case +
                      " has other irregular inner nodes than the first variant: " + str(face.irregular_valences()))
                check(len(face.points) == len(first.points) and deviation <= NODE_TOLERANCE, case +
                      " is another mesh than the first variant: a node lies " + str(round(deviation, 4)) +
                      " from the nearest node of the other")
        number += len(placements)
    print("TEST PASSED")


main()
