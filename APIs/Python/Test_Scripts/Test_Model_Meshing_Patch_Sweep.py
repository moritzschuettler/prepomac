#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the plane sweep sources that no single grid covers and that are split by straight cuts into patches, as the
#shell faces are: the cuts and the parts of the edges they split take their numbers of elements in the interval
#assignment of the sweep, gmsh meshes the source free first and the patches replace that mesh, which the sweep carries
#to the target. A source whose patches the counts of its walls leave unequal, or whose mesh is poor, keeps the free
#mesh with a "Patches:" message.
#
#  - patch_sweep.brep: prisms 20 long along +z from plane faces in z = 0, one part each at x = 150 i: a rod of a shaft
#    20 wide and an eye of the radius 15 with a hole of the radius 7, and a square of 100 with a semicircular notch of
#    the radius 20 in its top side.
#  - Every prism at the element size 3 is hexahedra only, its source quadrilaterals as many as recorded, the hexahedra
#    with a worst scaled Jacobian as recorded, and no message. The rod's source has every inner node in four
#    quadrilaterals. The notched square is laid as the same face of a shell is: its half circle turns twice, as a notch,
#    and the two inner nodes at those turns lie in five quadrilaterals.
#  The model is written by Models/Generators/Make_Patch_Sweep.py.
#
#  PrePoMax.com -f patch_sweep.brep -u MM_TON_S_C --script Test_Model_Meshing_Patch_Sweep.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

MAX_SIZE = 3.0
SPACING = 150.0
NAMES = ["rod", "notched square"]
# By prism: the quadrilaterals of the source, the floor of the worst scaled Jacobian of the hexahedra and the valences
# of the inner nodes of the source not in four quadrilaterals; filled from a run of the script with RECORD set
EXPECTED = {"rod": (278, 0.85, []),
            "notched square": (1140, 0.80, [5, 5])}
RECORD = os.environ.get("PMX_PATCH_RECORD") == "1"


def check(condition, message):
    if not condition:
        if RECORD:
            print("CHECK FAILED: " + message)
            return
        raise Exception("TEST FAILED: " + message)


def parts_by_x():
    parts = {}
    for part in pmx.model.geometry.parts:
        xs = [c[0] for c in part.get_vertex_data().coordinates]
        parts[NAMES[int((0.5 * (min(xs) + max(xs)) + 0.5 * SPACING) // SPACING)]] = part
    check(sorted(parts) == sorted(NAMES), "the parts were not all found: " + str(sorted(parts)))
    return parts


def messages(part_name):
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    lines = list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    return [line.strip()[line.strip().find("   ") + 3:].strip() if "   " in line.strip() else line.strip()
            for line in lines[starts[-1]:] if "meshed free" in line or "Patches:" in line]


def sweep(part):
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Patch_Sweep_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                       [part.id]),
                                 relative_size=False, max_size=MAX_SIZE, min_size=MAX_SIZE / 10)
    items.add_sweep_mesh("PyTest_Patch_Sweep", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]))
    try:
        report = pmx.model.mesh.generate([part.name])
    finally:
        items.remove(["PyTest_Patch_Sweep", "PyTest_Patch_Sweep_Size"])
    check(report[part.name] == "", "sweeping " + part.name + " reported: " + report[part.name])


class SweptMesh(object):
    """The elements of a meshed part by their corner nodes, with the node coordinates."""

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
            corners = {8: 8, 20: 8, 6: 6, 15: 6, 4: 4, 10: 4, 5: 5, 13: 5}[node_counts[i]]
            self.elements.append(connectivity[offsets[i]:offsets[i] + corners])

    def source(self):
        """The faces of the hexahedra whose nodes all lie in z = 0."""
        faces = []
        for element in self.elements:
            if len(element) != 8: continue
            for face in [(0, 1, 2, 3), (4, 5, 6, 7)]:
                nodes = [element[k] for k in face]
                if all(abs(self.xyz[node][2]) < 1E-6 for node in nodes): faces.append(nodes)
        return faces

    def worst_scaled_jacobian(self):
        values = []
        for element in self.elements:
            if len(element) != 8: continue
            p = [self.xyz[n] for n in element]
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


def inner_valences(faces):
    uses = {}
    valence = {}
    for face in faces:
        for k in range(len(face)):
            edge = tuple(sorted((face[k], face[(k + 1) % len(face)])))
            uses[edge] = uses.get(edge, 0) + 1
            valence[face[k]] = valence.get(face[k], 0) + 1
    boundary = set(node for edge, count in uses.items() if count == 1 for node in edge)
    return sorted(count for node, count in valence.items() if node not in boundary and count != 4)


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = parts_by_x()
    for name in NAMES:
        sweep(parts[name])
        mesh = SweptMesh(parts[name].name)
        source = mesh.source()
        hexahedra = len([element for element in mesh.elements if len(element) == 8])
        quality = round(mesh.worst_scaled_jacobian(), 3)
        irregular = inner_valences(source)
        written = messages(parts[name].name)
        print(name + ":", len(mesh.elements), "elements,", hexahedra, "hexahedra,", len(source),
              "source quadrilaterals, irregular inner nodes", irregular, "worst scaled Jacobian", quality, "messages",
              written)
        check(hexahedra == len(mesh.elements), "the " + name + " is not hexahedra only")
        check(not written, "the " + name + " wrote: " + str(written))
        expected = EXPECTED[name]
        if expected is None:
            check(False, "no values are recorded for the " + name)
            continue
        check(irregular == expected[2], "the source of the " + name + " has the irregular inner nodes " +
              str(irregular) + " instead of " + str(expected[2]))
        check(len(source) == expected[0], "the source of the " + name + " has " + str(len(source)) +
              " quadrilaterals instead of " + str(expected[0]))
        check(quality >= expected[1], "the " + name + " has a hexahedron of the scaled Jacobian " + str(quality) +
              ", below " + str(expected[1]))
    print("TEST RECORDED" if RECORD else "TEST PASSED")


main()
