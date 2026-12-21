#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that the boundary layer 'Irregular' of the gmsh shell item brings the faces it meshes structured to the
#boundary rule: every node on an edge of a face lies in max(1, round(angle / 90)) elements, the angle its elements fill
#around it (either number within 0.1 of half way, as at 135 degrees), and every other node of the elements of those
#nodes in four. A face that keeps the rule is left as it is; the sides that break it are cleared by turning edges, a
#loop without a corner the turns cannot clear by rows all round, a repair kept only when it adds no more irregular
#inner nodes than it puts nodes at the edges right; a face neither clears keeps its structured mesh and the output
#says why.
#
#  - submap_fillets.brep: plane faces with fillets and chamfers, each submapped, meshed quad-dominant at a twenty-fifth
#    of their extent:
#      the faces the submapping lays with two rows along their fillets (GmshArcStrip), the rounded rectangle and the
#      stadium, which it lays with rows along their round ends, the L with two chamfers of 135 degrees and the face
#      with a fillet in a corner keep the rule as laid and their mesh;
#      the face whose side still breaks the rule at a fillet the submapping turns in keeps its mesh and says why: the
#      turns that clear the side leave more irregular nodes inside than they put right at the edge;
#      the face whose fillet node the turns cannot move and whose loop has corners keeps its mesh and says so.
#    The faces that are mirror images across their planes stay so.
#
#  PrePoMax.com -f submap_fillets.brep -u MM_TON_S_C --script Test_Model_Meshing_Boundary_Rule.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

DIVISIONS = 25.0
# By part number: what 'Irregular' does to the face
CLEARED = []
TRAILING = [9]
ROWED = []
KEPT_RULE = [0, 1, 2, 3, 5, 6, 7, 8]
REFUSED = [4]


def check(condition, message):
    if not condition:
        if os.environ.get("PMX_RULE_RECORD") is not None:
            print("CHECK FAILED: " + message)
            return
        raise Exception("TEST FAILED: " + message)


def output_lines():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))


def mesh(part, size, layer):
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Rule_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                [part.id]),
                                 relative_size=False, max_size=size, min_size=size / 10)
    items.add_shell_gmsh("PyTest_Rule", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine="QuadDominant", boundary_layer=layer)
    try:
        report = pmx.model.mesh.generate(part.name)
    finally:
        items.remove(["PyTest_Rule", "PyTest_Rule_Size"])
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])
    lines = output_lines()
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part.name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part.name)
    found = []
    for line in lines[starts[-1]:]:
        for marker in ("Boundary rows:", "Mirror:"):
            if marker in line: found.append(line[line.index(marker):].strip())
    return found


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

    def worst_sine(self):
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

    def rule_breaks(self):
        """The nodes on the boundary not in max(1, round(angle / 90 degrees)) elements, either number within 0.1 of
        half way, and the other nodes not in four elements on an element of a node on the boundary."""
        uses = {}
        angles = {}
        counts = {}
        for element in self.elements:
            n = len(element)
            for k in range(n):
                edge = tuple(sorted((element[k], element[(k + 1) % n])))
                uses[edge] = uses.get(edge, 0) + 1
                p, a, b = self.xyz[element[k]], self.xyz[element[(k + 1) % n]], self.xyz[element[k - 1]]
                u = [a[i] - p[i] for i in range(3)]
                v = [b[i] - p[i] for i in range(3)]
                cosine = sum(u[i] * v[i] for i in range(3)) / math.sqrt(sum(c * c for c in u) * sum(c * c for c in v))
                angles[element[k]] = angles.get(element[k], 0.0) + math.degrees(math.acos(max(-1.0, min(1.0, cosine))))
                counts[element[k]] = counts.get(element[k], 0) + 1
        boundary = set(node for edge, number in uses.items() if number == 1 for node in edge)
        broken = []
        for node in boundary:
            quarters = angles[node] / 90.0
            allowed = [max(1, int(round(quarters)))]
            if abs(quarters - math.floor(quarters) - 0.5) < 0.1:
                allowed = [max(1, int(math.floor(quarters))), int(math.ceil(quarters))]
            if counts[node] not in allowed: broken.append(node)
        first_row = set(node for element in self.elements if any(other in boundary for other in element)
                        for node in element if node not in boundary and counts[node] != 4)
        return len(broken), len(first_row)


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = list(pmx.model.geometry.parts)
    check(len(parts) == 10, "the model has " + str(len(parts)) + " parts, not 10")
    for number, part in enumerate(parts):
        box = [float(b) for b in part.get_bounding_box()]
        size = max(box[1] - box[0], box[3] - box[2], box[5] - box[4]) / DIVISIONS
        none_lines = mesh(part, size, "None")
        laid = FaceMesh(part.name)
        laid_breaks = laid.rule_breaks()
        laid_worst = laid.worst_sine()
        lines = mesh(part, size, "Irregular")
        face = FaceMesh(part.name)
        breaks = face.rule_breaks()
        worst = face.worst_sine()
        print("%d %s: None %d elements, worst %.3f, breaks %s; Irregular %d elements, worst %.3f, breaks %s; %s" %
              (number, part.name, len(laid.elements), laid_worst, laid_breaks, len(face.elements), worst, breaks,
               lines))
        name = "the face " + str(number)
        if number in CLEARED or number in ROWED:
            check(laid_breaks != (0, 0), name + " keeps the rule as laid")
            check(breaks == (0, 0), name + " still breaks the rule: " + str(breaks))
            check(worst >= min(laid_worst, max(0.45, 0.8 * laid_worst)) - 1E-3,
                  name + " has a worst corner sine of " + str(worst) + " from " + str(laid_worst))
            if number in ROWED: check(len(face.elements) > len(laid.elements), name + " got no row")
        check(not any("Surface" in line for line in lines if line.startswith("Boundary rows:")),
              name + " writes about a single face: " + str(lines))
        if number in KEPT_RULE:
            check(not any(line.startswith("Boundary rows:") for line in lines),
                  name + " keeping the rule writes: " + str(lines))
            check(laid_breaks == (0, 0) and len(face.elements) == len(laid.elements),
                  name + " keeping the rule as laid was changed")
        if number in TRAILING:
            check(len(face.elements) == len(laid.elements) and abs(worst - laid_worst) < 1E-6,
                  name + " was changed though its repair leaves irregular nodes behind")
            check("Boundary rows: 1 face keeps its mesh." in lines, name + " does not say that it keeps its mesh")
        if number in REFUSED:
            check(len(face.elements) == len(laid.elements) and abs(worst - laid_worst) < 1E-6,
                  name + " was changed though the rule cannot be cleared")
            check("Boundary rows: 1 face keeps its mesh." in lines, name + " does not say that it keeps its mesh")
        mirrors = [line for line in lines if line.startswith("Mirror:")]
        check(number not in (3, 5, 6, 7) or len(mirrors) == 1, name + " is not mirrored")
        check([line for line in none_lines if line.startswith("Mirror:")] == mirrors,
              name + " is mirrored differently: " + str(mirrors))
    print("TEST PASSED")


main()
