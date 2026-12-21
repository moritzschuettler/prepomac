#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks extracting the sub-parts of a shell part to parts and compounding sub-parts. crossing_plates.brep holds two
#plates that cross, so their compound is a shell part of four faces with a sub-part of two faces for each plate.
#
#  - A merged compound of the plates is one shell part without sub-parts.
#  - The plates a compound is made from are put into the tree group Base compound parts.
#  - Extracting a sub-part copies its faces into a new shell part named after the sub-part, and the shell part keeps
#    its faces and its sub-parts.
#  - Compounding some of the sub-parts of a shell part extracts them first, so the new compound is made of the
#    extracted parts and the shell part stays as it is.
#
#  PrePoMax.com -f crossing_plates.brep -u MM_TON_S_C --script Test_Model_Shell_Sub_Parts_Extract.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

from System import Array, String, Object
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

FLAGS = BindingFlags.NonPublic | BindingFlags.Instance


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def controller():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return form.GetType().GetField("_controller", FLAGS).GetValue(form)


def call(name, *args):
    instance = controller()
    methods = [method for method in instance.GetType().GetMethods()
               if method.Name == name and len(method.GetParameters()) == len(args)]
    check(len(methods) == 1, "the controller must have one public " + name)
    return methods[0].Invoke(instance, Array[Object](list(args)))


def names(*values):
    return Array[String](list(values))


def parts():
    return pmx.model.geometry.parts


def base_group_part_names():
    model = controller().GetType().GetProperty("Model").GetValue(controller())
    for node in model.Geometry.Parts.GetItemLayoutSnapshot().Nodes:
        if node.IsGroup and str(node.Name) == "Base compound parts":
            return sorted(str(child.Key) for child in node.Children if child.IsItem)
    return None


def face_count(name):
    return parts()[name].get_face_data().count


def main():
    plates = sorted(part.name for part in parts() if part.part_type == "Shell")
    check(len(plates) == 2, "crossing_plates.brep must hold two shell parts: " + str(plates))
    check(base_group_part_names() is None, "the group of the base compound parts must not exist before a compound")
    #
    before = list(parts().get_names())
    parts().add_merged_compound(plates)
    added = [name for name in parts().get_names() if name not in before]
    check(len(added) == 1 and face_count(added[0]) == 4 and
          list(parts().get_shell_sub_part_names(added[0])) == [],
          "a merged compound of the plates must be one shell part of four faces without sub-parts: " + str(added))
    parts().remove(added)
    #
    before = list(parts().get_names())
    parts().add_compound(plates)
    added = [name for name in parts().get_names() if name not in before]
    check(len(added) == 1, "compounding the plates must give one part: " + str(added))
    compound = added[0]
    check(base_group_part_names() == plates,
          "the plates must be put into the group of the base compound parts: " + str(base_group_part_names()))
    sub_parts = list(parts().get_shell_sub_part_names(compound))
    check(len(sub_parts) == 2 and face_count(compound) == 4, "the compound must have two sub-parts and four faces")
    #
    extracted = list(parts().extract_sub_parts([sub_parts[0]]))
    check(len(extracted) == 1 and extracted[0] != sub_parts[0] and extracted[0].startswith(sub_parts[0]),
          "the extracted part must be named after the sub-part: " + str(extracted))
    check(parts()[extracted[0]].part_type == "Shell" and face_count(extracted[0]) == 2,
          "the extracted part must be a shell part of the two faces of the sub-part")
    check(face_count(compound) == 4 and list(parts().get_shell_sub_part_names(compound)) == sub_parts,
          "the shell part must keep its faces and its sub-parts")
    #
    model = controller().GetType().GetProperty("Model").GetValue(controller())
    geometry_part = model.Geometry.Parts[compound]
    face_ids = list(parts()[compound].get_face_data().ids)
    sub_part_ids = list(geometry_part.GetFaceShellSubPartIds())
    second = [face_ids[i] for i in range(len(face_ids)) if sub_part_ids[i] == 1]
    third = pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces',
                                        {parts()[compound].id: second[:1]})
    parts().move_faces_to_sub_part(third, "Third")
    check(len(parts().get_shell_sub_part_names(compound)) == 3, "moving a face must make a third sub-part")
    #
    before = list(parts().get_names())
    call("CreateAndImportCompoundPartCommand", names(sub_parts[0], "Third"))
    added = [name for name in parts().get_names() if name not in before]
    copies = [name for name in added if name.startswith(sub_parts[0]) or name.startswith("Third")]
    new_compounds = [name for name in added if name not in copies]
    check(face_count(compound) == 4 and len(parts().get_shell_sub_part_names(compound)) == 3,
          "compounding two of three sub-parts must leave the shell part as it is")
    check(len(copies) == 2, "the compounded sub-parts must be extracted to two parts: " + str(added))
    check(len(new_compounds) >= 1 and sum(face_count(name) for name in new_compounds) == 3,
          "the new compound must hold the three faces of the two sub-parts: " + str(new_compounds))
    check(all(name in base_group_part_names() for name in copies),
          "the extracted parts must be put into the group of the base compound parts: " +
          str(base_group_part_names()))
    print("TEST PASSED")


main()
