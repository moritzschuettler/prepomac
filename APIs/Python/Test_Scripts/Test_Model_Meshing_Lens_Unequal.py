#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that a face with two corners whose sides are far too unequal for a lens grid is no lens face, as a sweep source
#and as a shell face alike. A thin two-sided lens face asks for equal counts on its sides, so that its line across is
#no finer than it is long; when its side of more carries more than twice the elements of the other, which those equal
#counts would raise to about its own, the grid is far finer than the size asks either way, and the face is meshed free
#on the counts its size asks for, before
#any count is balanced for it, with "Lens mapping: ... too unequal". Every other lens face is laid as one only when its
#grid, laid on the face alone, is kept.
#
#  - written by gmsh into a temporary folder as a BREP, 300 apart along x:
#      0  the hook plate of sweep_14 (Solid_part-33), 30 thick along z: a straight back edge of 100 between two sharp
#         corners, and a long smooth outline of about 680 of lines and tangent arcs round the hook;
#      1  the face of the hook alone, a shell.
#  - the plate swept with a default sweep item at the element size 12.5, and the face meshed with a default shell item
#    at the same size: both write the lens message of unequal sides, and the back edge carries 1.25 times the share of
#    the elements of the outline its length asks for at most, about 8 elements (it was raised to 57 of 114 on the
#    sweep and 108 of 216 on the shell, where the lens grid then folded, and the meshing took 30 to 50 s);
#  - the sweep is hexahedra only, of a worst scaled Jacobian of 0.5 at least, and the shell face quadrilaterals only.
#
#  PrePoMax.com --script Test_Model_Meshing_Lens_Unequal.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
import shutil
import tempfile
import time
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Double, Int32, Tuple
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

SPACING = 300.0
SIZE = 12.5
THICKNESS = 30.0
BACK_EDGE_LENGTH = 100.0
MAX_SHARE_FACTOR = 1.25
MIN_SCALED_JACOBIAN = 0.5
MAX_SECONDS = 20.0
# The outline of the hook from the upper corner of the back edge, counterclockwise: a line to a point, or an arc
# through a point to a point
OUTLINE = [("line", (5.144, 26.5411)),
           ("arc", (66.7666, 5.0117), (131.3885, 0.0)),
           ("line", (135.4145, 0.2074)),
           ("arc", (170.8016, 16.2363), (184.032, 52.7621)),
           ("line", (181.4077, 103.7103)),
           ("arc", (165.656, 117.9189), (151.4474, 102.1671)),
           ("line", (152.4762, 82.1936)),
           ("arc", (133.5315, 61.1913), (112.5292, 80.136)),
           ("line", (108.2597, 163.0261)),
           ("arc", (89.1615, 189.4475), (57.236, 182.8449)),
           ("line", (0.0, 126.4087))]
OCC = Gmsh.Model.OCC


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def dimtags(dim, tags):
    return Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](dim, t) for t in tags])


def make_hook(dx):
    first = OCC.AddPoint(dx, 126.4087, 0.0)
    start = first
    curves = []
    for k, segment in enumerate(OUTLINE):
        last = k == len(OUTLINE) - 1
        end = first if last else OCC.AddPoint(dx + segment[-1][0], segment[-1][1], 0.0)
        if segment[0] == "line":
            curves.append(OCC.AddLine(start, end))
        else:
            middle = OCC.AddPoint(dx + segment[1][0], segment[1][1], 0.0)
            curves.append(OCC.AddCircleArc(start, middle, end, False))
        start = end
    return OCC.AddPlaneSurface(Array[Int32]([OCC.AddCurveLoop(Array[Int32](curves))]))


def write_model(path):
    Gmsh.Initialize()
    try:
        Gmsh.Option.SetNumber("General.Terminal", 0)
        Gmsh.Model.Add("lens_unequal")
        plate = make_hook(0.0)
        OCC.Extrude(dimtags(2, [plate]), 0.0, 0.0, THICKNESS, None, Array[Int32]([]), Array[Double]([]), False)
        make_hook(SPACING)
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
    check(sorted(parts) == [0, 1], "the parts were not all found: " + str(sorted(parts)))
    return parts


def generate(part_name, names):
    """Meshes the part, removes the setup items and returns the lens messages and the seconds it took."""
    start = time.time()
    try:
        report = pmx.model.mesh.generate([part_name])
    finally:
        pmx.model.mesh.setup_items.remove(names)
    seconds = time.time() - start
    check(report[part_name] == "", "meshing " + part_name + " reported: " + report[part_name])
    lines = output_lines()
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    messages = [line[line.index("Lens mapping:"):].strip() for line in lines[starts[-1]:] if "Lens mapping:" in line]
    return messages, seconds


def add_size(name, part):
    pmx.model.mesh.setup_items.add_meshing_parameters(name, pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                        [part.id]),
                                                      relative_size=False, max_size=SIZE, min_size=SIZE / 10,
                                                      second_order=False)


def meshed_part(name):
    meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == name]
    check(len(meshed) == 1, "the part " + name + " was not meshed")
    return meshed[0]


def outline_counts(mesh_part):
    """The numbers of elements on the back edge, the straight edge of 100 in z = 0, and on the whole outline of the
    hook in z = 0, and the length of the outline."""
    data = mesh_part.get_edge_data()
    back = 0
    total = 0
    length = 0.0
    for i in range(data.count):
        if abs(float(data.centroids[i][2])) > 1E-6: continue
        nodes = pmx.create.selection_by_ids('femodel', 'nodes', 'geometry', [int(data.geometry_ids[i])]).preview().ids
        count = len(list(nodes)) - 1
        total += count
        length += float(data.lengths[i])
        if abs(float(data.lengths[i]) - BACK_EDGE_LENGTH) < 1E-3: back = count
    check(back > 0, "no back edge of the length " + str(BACK_EDGE_LENGTH))
    return back, total, length


def elements_of(mesh_part):
    data = pmx.model.elements.get_data()
    offsets = [int(i) for i in data.offsets]
    connectivity = [int(i) for i in data.connectivity]
    node_counts = [int(n) for n in data.node_counts]
    index = dict((int(element_id), i) for i, element_id in enumerate(data.ids))
    elements = []
    for element_id in mesh_part.get_element_ids():
        i = index[int(element_id)]
        elements.append(connectivity[offsets[i]:offsets[i] + node_counts[i]])
    return elements


def worst_hexahedron_scaled_jacobian(elements, xyz):
    values = []
    for element in elements:
        p = [xyz[n] for n in element[:8]]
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


def check_lens_message(name, messages):
    check(len(messages) == 1 and "too unequal" in messages[0],
          "the " + name + " does not say that its sides are too unequal for a lens grid: " + str(messages))


def check_back_edge(name, mesh_part):
    """The back edge carries about the share of the elements of the outline its length asks for, not as many as the
    long side."""
    back, total, length = outline_counts(mesh_part)
    share = BACK_EDGE_LENGTH / length
    print(name + ": the back edge carries", back, "of the", total, "elements of the outline, its length",
          round(share, 3), "of it")
    check(back <= MAX_SHARE_FACTOR * share * total, "the back edge of the " + name + " carries " + str(back) +
          " of the " + str(total) + " elements of the outline, more than " + str(MAX_SHARE_FACTOR) +
          " times its share by length")


def sweep(plate):
    names = ["PyTest_Lens_Unequal_Size", "PyTest_Lens_Unequal_Sweep"]
    add_size(names[0], plate)
    pmx.model.mesh.setup_items.add_sweep_mesh(names[1], pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                    [plate.id]))
    messages, seconds = generate(plate.name, names)
    swept = meshed_part(plate.name)
    elements = elements_of(swept)
    xyz = dict(zip([int(i) for i in swept.get_node_ids()], [list(c) for c in swept.get_node_coordinates()]))
    hexahedra = [element for element in elements if len(element) == 8]
    quality = round(worst_hexahedron_scaled_jacobian(hexahedra, xyz), 3)
    print("sweep:", len(elements), "elements,", len(hexahedra), "hexahedra, worst scaled Jacobian", quality, "in",
          round(seconds, 1), "s, messages", messages)
    check_lens_message("sweep source", messages)
    check_back_edge("sweep", swept)
    check(len(hexahedra) == len(elements), "the sweep is not hexahedra only")
    check(quality >= MIN_SCALED_JACOBIAN, "the sweep has a hexahedron of the scaled Jacobian " + str(quality) +
          ", below " + str(MIN_SCALED_JACOBIAN))
    check(seconds < MAX_SECONDS, "the sweep took " + str(round(seconds, 1)) + " s")


def shell(face):
    names = ["PyTest_Lens_Unequal_Shell_Size", "PyTest_Lens_Unequal_Shell"]
    add_size(names[0], face)
    pmx.model.mesh.setup_items.add_shell_gmsh(names[1], pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                    [face.id]))
    messages, seconds = generate(face.name, names)
    meshed = meshed_part(face.name)
    elements = elements_of(meshed)
    print("shell:", len(elements), "elements,", len([e for e in elements if len(e) == 3]), "triangles, in",
          round(seconds, 1), "s, messages", messages)
    check_lens_message("shell face", messages)
    check_back_edge("shell face", meshed)
    check(all(len(element) == 4 for element in elements), "the shell face is not quadrilaterals only")
    check(seconds < MAX_SECONDS, "the shell face took " + str(round(seconds, 1)) + " s")


def main():
    if not pmx.model.is_open() or str(pmx.model.properties.model_space) in ("Undefined", "None"):
        pmx.model.properties.model_space = "ThreeD"
        pmx.model.properties.unit_system = "MM_TON_S_C"
    folder = tempfile.mkdtemp(prefix="pytest_lens_unequal_")
    try:
        path = os.path.join(folder, "lens_unequal.brep")
        write_model(path)
        pmx.import_file(path)
    finally:
        shutil.rmtree(folder, ignore_errors=True)
    parts = parts_by_x()
    sweep(parts[0])
    shell(parts[1])
    print("TEST PASSED")


main()
