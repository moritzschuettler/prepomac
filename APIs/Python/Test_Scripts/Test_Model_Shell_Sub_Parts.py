#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the sub-parts of a shell compound. crossing_plates.brep holds two flat plates that cross along a line, one in
#z = 0 and one in y = 30, made by Models/Generators/Make_Crossing_Plates.py.
#
#  - Compounding the plates gives one shell part whose faces are grouped into one sub-part for each plate, named
#    after it.
#  - Meshed, every sub-part is a mesh part of its own with the id of the sub-part, the mesh parts share their nodes
#    along the crossing, and a part whose faces all belong to sub-parts leaves no mesh part of its own.
#  - A shell section assigned to every sub-part by its part name leaves no element without a section.
#  - Faces moved to a new sub-part are meshed into a mesh part of their own, lying where the faces are.
#  - Faces moved back to the sub-part of their plate leave the new sub-part empty, and that mesh drops it.
#  - A renamed sub-part renames the mesh part it was meshed into.
#
#  PrePoMax.com -f crossing_plates.brep -u MM_TON_S_C --script Test_Model_Shell_Sub_Parts.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

from System.Reflection import BindingFlags
from System.Windows.Forms import Application

TOLERANCE = 1e-6


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def parts():
    return pmx.model.geometry.parts


def mesh_parts():
    return dict((part.name, part) for part in pmx.model.parts)


def generate(compound):
    report = pmx.model.mesh.generate(compound)
    check(report[compound] == "", "meshing " + compound + " reported: " + report[compound])


def faces_of(compound, condition):
    face_data = parts()[compound].get_face_data()
    ids = list(face_data.ids)
    centroids = face_data.centroids
    return [ids[i] for i in range(len(ids)) if condition([float(c) for c in centroids[i]])]


def face_selection(compound, face_ids):
    return pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces', {parts()[compound].id: face_ids})


def geometry_tree_children(part_name):
    """The names of the nodes the geometry tree shows under the node of the part."""
    flags = BindingFlags.NonPublic | BindingFlags.Instance
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    model_tree = form.GetType().GetField("_modelTree", flags).GetValue(form)
    tree = model_tree.GetType().GetField("cltvGeometry", flags).GetValue(model_tree)
    nodes = [node for node in tree.Nodes.Find(part_name, True) if node.Tag is not None]
    check(len(nodes) == 1, "the geometry tree must show the part " + part_name + " once")
    return [child.Name for child in nodes[0].Nodes]


def element_count(names):
    meshed = mesh_parts()
    return sum(len(list(meshed[name].get_element_ids())) for name in names)


def main():
    plates = sorted(part.name for part in parts() if part.part_type == "Shell")
    check(len(plates) == 2, "crossing_plates.brep must hold two shell parts: " + str(plates))
    #
    before = parts().get_names()
    parts().add_compound(plates)
    added = [name for name in parts().get_names() if name not in before]
    check(len(added) == 1, "compounding the plates must give one part: " + str(added))
    compound = added[0]
    check(parts()[compound].part_type == "Shell", "the compound of the plates must be a shell part")
    check(parts()[compound].get_face_data().count == 4, "the crossing must divide each plate into two faces")
    #
    sub_parts = list(parts().get_shell_sub_part_names(compound))
    check(len(sub_parts) == 2, "the compound must have a sub-part for each plate: " + str(sub_parts))
    for plate in plates:
        check(any(name.startswith(plate.rstrip("0123456789").rstrip("-")) for name in sub_parts),
              "a sub-part must be named after the plate " + plate + ": " + str(sub_parts))
    check(geometry_tree_children(compound) == sub_parts,
          "the tree must show the sub-parts under the part: " + str(geometry_tree_children(compound)))
    #
    generate(compound)
    meshed = mesh_parts()
    check(sorted(meshed.keys()) == sorted(sub_parts),
          "every sub-part must be one mesh part and the part none: " + str(sorted(meshed.keys())))
    ids = [part.id for part in meshed.values()]
    check(len(set(ids)) == len(ids), "every sub-part must be meshed with an id of its own: " + str(ids))
    shared = set(meshed[sub_parts[0]].get_node_ids()) & set(meshed[sub_parts[1]].get_node_ids())
    check(len(shared) > 2, "the sub-parts must share their nodes along the crossing: " + str(len(shared)))
    total = element_count(sub_parts)
    #
    pmx.model.materials.add('Steel', pmx.create.elastic_with_density(210000, 0.3, 7.85e-9))
    for i, name in enumerate(sub_parts):
        selection = pmx.create.selection_by_ids('femodel', 'parts', 'parts', [meshed[name].id])
        pmx.model.sections.add_shell('Section-' + str(i + 1), 'Steel', selection, thickness=1 + i)
    for name in sub_parts:
        warnings = list(mesh_parts()[name].get_mass_warnings())
        check(len(warnings) == 0, "every element of " + name + " must have a section: " + str(warnings))
    #
    # The upper faces of the plate in y = 30 go to a new sub-part
    top_faces = faces_of(compound, lambda c: abs(c[1] - 30) < 1e-3 and c[2] > 0)
    check(len(top_faces) == 1, "the plate in y = 30 must have one face above z = 0: " + str(top_faces))
    parts().move_faces_to_sub_part(face_selection(compound, top_faces), "Top")
    sub_parts = list(parts().get_shell_sub_part_names(compound))
    check("Top" in sub_parts and len(sub_parts) == 3, "moving faces must add the sub-part Top: " + str(sub_parts))
    generate(compound)
    meshed = mesh_parts()
    check(sorted(meshed.keys()) == sorted(sub_parts),
          "the new sub-part must be meshed into a mesh part: " + str(sorted(meshed.keys())))
    top_z = [float(row[2]) for row in meshed["Top"].get_node_coordinates()]
    check(min(top_z) > -TOLERANCE, "the mesh part Top must lie above z = 0: " + str(min(top_z)))
    check(abs(element_count(sub_parts) - total) <= 0.2 * total,
          "the divided mesh must have about the elements of the undivided one: " + str(element_count(sub_parts)) +
          " instead of " + str(total))
    #
    # The faces moved back to the sub-part of their plate leave Top empty
    plate_sub_part = [name for name in sub_parts if name != "Top" and name != sub_parts[0]][0]
    parts().move_faces_to_sub_part(face_selection(compound, top_faces), plate_sub_part)
    generate(compound)
    meshed = mesh_parts()
    check(compound not in meshed, "a part whose faces all belong to sub-parts must leave no mesh part of its own: " +
          str(sorted(meshed.keys())))
    check("Top" not in meshed, "a sub-part left without faces must leave no mesh part: " + str(sorted(meshed.keys())))
    check("Top" not in list(parts().get_shell_sub_part_names(compound)),
          "a sub-part left without faces must be dropped by the next mesh")
    #
    # Renaming a sub-part renames the mesh part it was meshed into
    old_name = sub_parts[0]
    element_ids = sorted(mesh_parts()[old_name].get_element_ids())
    parts().rename_shell_sub_part(compound, old_name, "Deck")
    check("Deck" in list(parts().get_shell_sub_part_names(compound)), "the sub-part must be renamed to Deck")
    check("Deck" in geometry_tree_children(compound) and old_name not in geometry_tree_children(compound),
          "the tree must show the renamed sub-part: " + str(geometry_tree_children(compound)))
    meshed = mesh_parts()
    check("Deck" in meshed and old_name not in meshed, "the mesh part must be renamed with its sub-part: " +
          str(sorted(meshed.keys())))
    check(sorted(meshed["Deck"].get_element_ids()) == element_ids, "the renamed mesh part must keep its elements")
    print("TEST PASSED")


main()
