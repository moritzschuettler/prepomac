#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that a plane shell face is not split into patches whose lattice runs straight past a corner. A lattice takes
#at a corner of its patch the number of elements the rule of the boundary nodes gives the angle: the number of quarter
#turns nearest to it and one at least, either number within a tenth of half way between two. Before that a lattice
#could pass a corner of 82 or 90 degrees as if its side went on straight, with two elements of half the angle, where
#a cut left an edge; the patches then met with three and four elements at smooth points of the edges, and a patch
#between a short edge and an arc bulging into it was laid with two nodes 0.007 apart.
#
#  - patch_corners.brep: the faces of the solids of revolve_split_cells.brep as one shell. Its plane face 38, of the
#    area 145.6, is the web of a bracket: ten edges round a hole of four arcs that comes within 0.9 of a vertex of
#    the outer loop. Its only plan cut it from that vertex to the hole and ran both patches beside the cut straight
#    past the vertex.
#  - PatchFaceDetector finds no patches for the face.
#  - Meshed by the shell item with the quad-dominant recombination at the element size 2.63, the face has no element
#    whose longest side is more than MAX_ASPECT times its shortest (339 before, from the two nodes 0.007 apart), and
#    the output has no "Patches:" line for it.
#  The model is written by Models/Generators/Make_Patch_Corners.py.
#
#  PrePoMax.com -f patch_corners.brep -u MM_TON_S_C --script Test_Model_Meshing_Patch_Corners.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import math
import clr
clr.AddReference('CaeMesh')
from CaeMesh import PatchFaceDetector
from System import Int32
from System.Collections.Generic import List
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

SIZE = 2.63
FACE_ID = 38
FACE_AREA = 145.6
MAX_ASPECT = 10.0


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def main_form():
    return [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]


def detected_patch_faces(part):
    form = main_form()
    controller = form.GetType().GetField("_controller", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form)
    geometry = controller.Model.Geometry
    face_ids = List[Int32]()
    face_ids.Add(FACE_ID - 1)
    return list(PatchFaceDetector.Detect(geometry, geometry.Parts[part.name], face_ids))


def patch_messages(part_name):
    form = main_form()
    lines = list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    return [line.strip() for line in lines[starts[-1]:]
            if "Patches:" in line and "Surface " + str(FACE_ID) + " " in line]


def mesh(part):
    items = pmx.model.mesh.setup_items
    items.add_meshing_parameters("PyTest_Corner_Size", pmx.create.selection_by_ids('geometry', 'parts', 'parts',
                                                                                  [part.id]),
                                 relative_size=False, max_size=SIZE, min_size=SIZE / 10)
    items.add_shell_gmsh("PyTest_Corner", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id]),
                         algorithm_recombine="QuadDominant")
    try:
        report = pmx.model.mesh.generate(part.name)
    finally:
        items.remove(["PyTest_Corner", "PyTest_Corner_Size"])
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])


def worst_aspect(part, geometry_id):
    """The largest ratio of the longest to the shortest side of an element of the face, and its number of elements."""
    meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part.name]
    check(len(meshed) == 1, "the part " + part.name + " was not meshed")
    xyz = dict(zip([int(i) for i in meshed[0].get_node_ids()], [list(c) for c in meshed[0].get_node_coordinates()]))
    data = pmx.model.elements.get_data()
    offsets = [int(i) for i in data.offsets]
    connectivity = [int(i) for i in data.connectivity]
    node_counts = [int(n) for n in data.node_counts]
    index = dict((int(element_id), i) for i, element_id in enumerate(data.ids))
    ids = [int(i) for i in pmx.create.selection_by_ids('femodel', 'elements', 'geometry', [geometry_id]).preview().ids]
    worst = 1.0
    for element_id in ids:
        i = index[element_id]
        corners = connectivity[offsets[i]:offsets[i] + (4 if node_counts[i] in (4, 8) else 3)]
        lengths = [math.sqrt(sum((xyz[corners[k]][d] - xyz[corners[k - 1]][d]) ** 2 for d in range(3)))
                   for k in range(len(corners))]
        worst = float("inf") if min(lengths) == 0 else max(worst, max(lengths) / min(lengths))
    return worst, len(ids)


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = list(pmx.model.geometry.parts)
    check(len(parts) == 1, "the model must be one shell part: " + str(len(parts)))
    part = parts[0]
    face_data = part.get_face_data()
    faces = dict((int(i), (int(g), float(a))) for i, g, a in zip(face_data.ids, face_data.geometry_ids,
                                                                 face_data.areas))
    check(FACE_ID in faces and abs(faces[FACE_ID][1] - FACE_AREA) < 0.1, "face " + str(FACE_ID) + " is not the web " +
          "of the bracket: " + str(faces.get(FACE_ID)))
    detected = detected_patch_faces(part)
    check(len(detected) == 0, "the web of the bracket must not be split into patches: " +
          str([face.NumberOfCuts for face in detected]) + " cuts")
    mesh(part)
    aspect, number = worst_aspect(part, faces[FACE_ID][0])
    written = patch_messages(part.name)
    print("web of the bracket:", number, "elements, worst aspect", round(aspect, 1), "messages", written)
    check(number > 0 and aspect <= MAX_ASPECT, "the web of the bracket has an element with sides in the ratio " +
          str(round(aspect, 1)))
    check(not written, "the web of the bracket wrote: " + str(written))
    print("TEST PASSED")


main()
