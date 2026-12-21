#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the transition strip of a curved face whose patches cannot be kept: the two twin B-spline faces of the
#boundary of gmsh's component8.step (vendored with the gmsh SDK), each a band of seven corners between transfinite faces:
#a crown of four edges of 6 + 13 + 14 + 6 = 39 elements, an arc of 33 and two feet of 4, both feet shared by the twins.
#No partition of either face with all its patch corners on the boundary fits these counts, so each is laid as one strip
#of four rows: two collar rows along the crown that turn at its three corners of about 108 degrees with one corner quad
#each, so that every crown vertex keeps one element (39 -> 33 -> 27 elements, a node of five elements at every turn of
#the second), then three transitions of one element to three in reverse (27 -> 33) and a row to the arc.
#
#  - the boundary of the solid is written by gmsh as a BREP into a temporary folder, imported and meshed by the shell item
#    with the quad-dominant recombination at the size of the corpus (bounding box diagonal / 40, 1.64);
#  - both band faces are quadrilaterals only, as many as recorded, with the irregular inner nodes of the collar and
#    the transitions only - six of three elements and nine of five - none of them a node of an element on the
#    boundary, one element at every crown vertex and foot corner, two at every other node of the boundary, a worst
#    corner sine as recorded, and no message about them.
#
#  PrePoMax.com --script Test_Model_Meshing_Curved_Strip.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import os
import shutil
import sys
import tempfile
import clr
clr.AddReference('GmshCommon')
from GmshCommon import Gmsh
from System import Array, Int32, Tuple
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

HERE = os.path.dirname(os.path.abspath(sys.argv[0]))
MODEL = os.path.join(HERE, "..", "..", "..", "ThirdParty", "gmsh-4.13.0-Windows64-sdk", "share", "doc", "gmsh",
                     "examples", "boolean", "component8.step")
SIZE = 1.64
BAND_AREA = 305.33
# The quads of each band face and the floor of its worst corner sine; filled from a run of the script with RECORD set
EXPECTED = {"quads": 135, "min_sine": 0.70}
RECORD = os.environ.get("PMX_STRIP_RECORD") is not None


def check(condition, message):
    if not condition:
        if RECORD:
            print("CHECK FAILED: " + message)
            return
        raise Exception("TEST FAILED: " + message)


def write_boundary(path):
    """The surfaces of the solid, the volume removed, as a BREP."""
    occ = Gmsh.Model.OCC
    Gmsh.Initialize()
    try:
        Gmsh.Option.SetNumber("General.Terminal", 0)
        Gmsh.Model.Add("strip_boundary")
        occ.ImportShapes(os.path.abspath(MODEL), None, True, "")
        occ.Synchronize()
        volumes = [t.Item2 for t in occ.GetEntities(3)]
        occ.Remove(Array[Tuple[Int32, Int32]]([Tuple[Int32, Int32](3, t) for t in volumes]), False)
        occ.Synchronize()
        Gmsh.Write(path)
    finally:
        Gmsh.FinalizeAll()


def output_lines():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))


def elements_on(geometry_id):
    return set(int(i) for i in pmx.create.selection_by_ids('femodel', 'elements', 'geometry',
                                                           [geometry_id]).preview().ids)


def corner_lists(mesh_part, element_ids):
    data = pmx.model.elements.get_data()
    offsets = [int(i) for i in data.offsets]
    connectivity = [int(i) for i in data.connectivity]
    node_counts = [int(n) for n in data.node_counts]
    index = dict((int(element_id), i) for i, element_id in enumerate(data.ids))
    elements = []
    for element_id in element_ids:
        i = index[element_id]
        corners = 4 if node_counts[i] in (4, 8) else 3
        elements.append(connectivity[offsets[i]:offsets[i] + corners])
    return elements


def boundary_nodes(elements):
    uses = {}
    for element in elements:
        for k in range(len(element)):
            edge = tuple(sorted((element[k], element[(k + 1) % len(element)])))
            uses[edge] = uses.get(edge, 0) + 1
    return set(node for edge, count in uses.items() if count == 1 for node in edge)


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


def main():
    if not pmx.model.is_open() or str(pmx.model.properties.model_space) in ("Undefined", "None"):
        pmx.model.properties.model_space = "ThreeD"
        pmx.model.properties.unit_system = "MM_TON_S_C"
    folder = tempfile.mkdtemp(prefix="pytest_curved_strip_")
    try:
        boundary = os.path.join(folder, "component8_boundary.brep")
        write_boundary(boundary)
        pmx.import_file(boundary)
    finally:
        shutil.rmtree(folder, ignore_errors=True)
    parts = list(pmx.model.geometry.parts)
    check(len(parts) == 1, "the boundary is not one shell part: " + str([p.name for p in parts]))
    part = parts[0]
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Strip_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                  [part.id]),
                                 relative_size=False, max_size=SIZE, min_size=SIZE / 10)
    items.add_shell_gmsh("PyTest_Strip", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine="QuadDominant")
    start = len(output_lines())
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "meshing reported: " + report[part.name])
    written = [line.strip() for line in output_lines()[start:] if "Patches:" in line]
    meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part.name]
    check(len(meshed) == 1, "the part was not meshed")
    xyz = dict(zip([int(i) for i in meshed[0].get_node_ids()], [list(c) for c in meshed[0].get_node_coordinates()]))
    part_elements = set(int(i) for i in meshed[0].get_element_ids())
    face_data = part.get_face_data()
    areas = [float(a) for a in face_data.areas]
    geometry_ids = [int(i) for i in face_data.geometry_ids]
    bands = [k for k in range(len(areas)) if abs(areas[k] - BAND_AREA) < 0.1]
    check(len(bands) == 2, "the two band faces were not found by their area: " + str(sorted(areas)))
    check(written == [], "the strips wrote: " + str(written))
    for k in bands:
        elements = corner_lists(meshed[0], sorted(elements_on(geometry_ids[k]) & part_elements))
        boundary = boundary_nodes(elements)
        valence = {}
        for element in elements:
            for node in element: valence[node] = valence.get(node, 0) + 1
        irregular = [node for node in valence if node not in boundary and valence[node] != 4]
        on_boundary_elements = set(node for element in elements if any(n in boundary for n in element)
                                   for node in element)
        quads = len([element for element in elements if len(element) == 4])
        sine = round(min_corner_sine(xyz, elements), 3)
        print("band face %d: %d elements, %d quads, irregular inner nodes %s, worst corner sine %.3f" %
              (k + 1, len(elements), quads, sorted(valence[node] for node in irregular), sine))
        check(quads == len(elements), "a band face has triangles")
        check(sorted(valence[node] for node in irregular) == [3] * 6 + [5] * 9,
              "a band face has the irregular inner nodes " + str(sorted(valence[node] for node in irregular)))
        check(not any(node in on_boundary_elements for node in irregular),
              "an irregular node of a band face is a node of an element on its boundary")
        corners = sorted(valence[node] for node in boundary if valence[node] == 1)
        check(len(corners) == 7 and all(valence[node] in (1, 2) for node in boundary),
              "a band face has %d boundary nodes of one element, and boundary valences %s" %
              (len(corners), sorted(set(valence[node] for node in boundary))))
        check(quads == EXPECTED["quads"], "a band face has %d quads instead of %d" % (quads, EXPECTED["quads"]))
        if EXPECTED["min_sine"] is None: check(False, "no worst corner sine is recorded")
        else: check(sine >= EXPECTED["min_sine"], "a band face has a corner of the sine %.3f" % sine)
    print("TEST PASSED")


main()
