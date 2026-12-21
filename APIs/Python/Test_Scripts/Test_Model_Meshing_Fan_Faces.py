#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the shell faces of five, six and seven sides that are meshed as that many blocks of quads around one inner
#node, as the three-sided faces are meshed as three: side k carries the inner lines k - 1 and k + 1, so five or seven
#sides ask for an even total and six for two even triples. The sides are asked for the numbers that make the blocks
#even, every inner line for what the mean of its own length and of the two parts of the sides beside it holds. The
#faces are laid so whenever the submapping is on, whatever the setting of the three-sided faces. A face whose sides
#leave an inner line no length is submapped with its turns found by search instead, which keeps a grid only when the
#sides of each direction are about as long on both sides of its lattice and its elements are about as large.
#
#  - fan_faces.brep: plane faces side by side, one part each, meshed by the shell item with the quad-dominant
#    recombination at the element size 5, once with the three-sided faces mapped and once with them polar:
#      a regular pentagon of the radius 40, a regular hexagon of the radius 40, a house of 60 x 40 under a roof 25
#      high, a hexagon stretched to 100 x 50, a square of 60 with one corner cut by a quarter circle, and a hexagon
#      with a side 4 long.
#    Every face is quadrilaterals only, as many as recorded, with a worst corner sine as recorded and no message. The
#    pentagon, the hexagon and the house have one inner node in five, six or five elements and every other inner
#    node in four; the other three have no inner node out of four. Both settings give the same meshes.
#  - quad_dominant_faces.brep: the heptagon is laid as seven blocks, one inner node in seven elements, as recorded.
#  The model is written by Models/Generators/Make_Fan_Faces.py.
#
#  PrePoMax.com -f fan_faces.brep -u MM_TON_S_C --script Test_Model_Meshing_Fan_Faces.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
import sys
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

MODELS = os.path.join(os.path.dirname(os.path.abspath(sys.argv[0])), "Models")
MAX_SIZE = 5.0
SPACING = 150.0
SHAPES = ["pentagon", "hexagon", "house", "stretched hexagon", "cut square", "short side hexagon"]
# By shape: the elements, the valences of the inner nodes that are not in four elements and the floor of the worst
# corner sine; filled from a run of the script with RECORD set to 1. The cut square follows its quarter circle with
# two rows of quads (GmshArcStrip), its turn a node of five two rows in (108 elements, a node of three on the arc and
# a floor of 0.85 before)
EXPECTED = {"pentagon": (180, [5], 0.94),
            "hexagon": (150, [6], 0.85),
            "house": (117, [5], 0.75),
            "stretched hexagon": (168, [], 0.75),
            "cut square": (112, [5], 0.7),
            "short side hexagon": (168, [], 0.75)}
HEPTAGON = (103, [7], 0.6)
# The heptagon is the eighth shape of quad_dominant_faces.brep along x
HEPTAGON_INDEX = 7
RECORD = os.environ.get("PMX_FAN_RECORD") == "1"


def check(condition, message):
    if not condition:
        if RECORD:
            print("CHECK FAILED: " + message)
            return
        raise Exception("TEST FAILED: " + message)


def parts_by_x(shapes, known=()):
    parts = {}
    for part in pmx.model.geometry.parts:
        if part.name in known:
            continue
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


def mesh(part, three_sided):
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Fan_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]),
                                 relative_size=False, max_size=MAX_SIZE, min_size=MAX_SIZE / 10)
    items.add_shell_gmsh("PyTest_Fan", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine="QuadDominant", transfinite_three_sided=three_sided)
    try:
        report = pmx.model.mesh.generate(part.name)
    finally:
        items.remove(["PyTest_Fan", "PyTest_Fan_Size"])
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


def measure(part, three_sided):
    mesh(part, three_sided)
    face = FaceMesh(part.name)
    return (len(face.elements), face.triangles(), face.irregular_valences(), round(face.min_corner_sine(), 3),
            messages(part.name))


def check_shape(name, result, expected):
    elements, triangles, irregular, quality, written = result
    print(name + ":", elements, "elements,", triangles, "triangles, irregular inner nodes", irregular,
          "worst corner sine", quality, "messages", written)
    check(triangles == 0 and not written, "the " + name + " has triangles or wrote: " + str(written))
    if expected is None:
        return
    check(elements == expected[0], "the " + name + " has " + str(elements) + " elements instead of " +
          str(expected[0]))
    check(irregular == expected[1], "the " + name + " has the irregular inner nodes " + str(irregular) +
          " instead of " + str(expected[1]))
    check(quality >= expected[2], "the " + name + " has a corner of the sine " + str(quality) + ", below " +
          str(expected[2]))


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = parts_by_x(SHAPES)
    for name in SHAPES:
        mapped = measure(parts[name], "Mapped")
        check_shape(name, mapped, EXPECTED.get(name))
        polar = measure(parts[name], "Polar")
        check(polar[:4] == mapped[:4], "the " + name + " is meshed otherwise with the three-sided faces polar: " +
              str(polar[:4]) + " against " + str(mapped[:4]))
    known = set(part.name for part in pmx.model.geometry.parts)
    pmx.import_file(os.path.join(MODELS, "quad_dominant_faces.brep"))
    heptagon = [part for part in pmx.model.geometry.parts if part.name not in known and
                str(part.part_type) == "Shell" and
                int(round(min(c[0] for c in part.get_vertex_data().coordinates) / SPACING)) == HEPTAGON_INDEX]
    check(len(heptagon) == 1, "quad_dominant_faces.brep holds " + str(len(heptagon)) + " heptagons instead of one")
    check_shape("heptagon", measure(heptagon[0], "Mapped"), HEPTAGON)
    print("TEST RECORDED" if RECORD else "TEST PASSED")


main()
