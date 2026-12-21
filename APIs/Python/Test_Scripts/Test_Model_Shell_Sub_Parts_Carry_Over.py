#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks compounding a shell part that has sub-parts with another part. crossing_plates.brep holds two plates that
#cross, and a copy of one of them is moved to cross the other plate as well.
#
#  - The compound of the two plates has a sub-part for each plate, renamed here to Deck and Web.
#  - Compounding that compound with the copy hands the sub-parts on: the new compound has the sub-parts Deck and Web
#    and a third one for the copy, and the sub-parts of the first compound are given other names.
#  - The first compound and the copy are put into the tree group Base compound parts.
#
#  PrePoMax.com -f crossing_plates.brep -u MM_TON_S_C --script Test_Model_Shell_Sub_Parts_Carry_Over.py -g No -x Yes -w <dir>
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
    #
    before = list(parts().get_names())
    parts().translate(plates[0], [0, 10, 10], number_of_copies=1)
    copies = [name for name in parts().get_names() if name not in before]
    check(len(copies) == 1, "translating a plate with a copy must give one part: " + str(copies))
    #
    before = list(parts().get_names())
    parts().add_compound(plates)
    added = [name for name in parts().get_names() if name not in before]
    check(len(added) == 1, "compounding the plates must give one part: " + str(added))
    first = added[0]
    sub_parts = list(parts().get_shell_sub_part_names(first))
    check(len(sub_parts) == 2, "the compound of the plates must have two sub-parts: " + str(sub_parts))
    parts().rename_shell_sub_part(first, sub_parts[0], "Deck")
    parts().rename_shell_sub_part(first, sub_parts[1], "Web")
    #
    before = list(parts().get_names())
    parts().add_compound([first, copies[0]])
    added = [name for name in parts().get_names() if name not in before]
    check(len(added) == 1, "compounding the compound with the copy must give one part: " + str(added))
    second = added[0]
    sub_parts = list(parts().get_shell_sub_part_names(second))
    check(len(sub_parts) == 3 and "Deck" in sub_parts and "Web" in sub_parts,
          "the new compound must keep the sub-parts Deck and Web and have a third one: " + str(sub_parts))
    model = controller().GetType().GetProperty("Model").GetValue(controller())
    sub_part_ids = list(model.Geometry.Parts[second].GetFaceShellSubPartIds())
    check(len(sub_part_ids) == face_count(second) and min(sub_part_ids) >= 0 and len(set(sub_part_ids)) == 3,
          "every face of the new compound must be in one of its three sub-parts: " + str(sub_part_ids))
    first_sub_parts = list(parts().get_shell_sub_part_names(first))
    check(len(first_sub_parts) == 2 and "Deck" not in first_sub_parts and "Web" not in first_sub_parts and
          first_sub_parts[0].startswith("Deck") and first_sub_parts[1].startswith("Web"),
          "the sub-parts of the first compound must be given other names: " + str(first_sub_parts))
    check(first in base_group_part_names() and copies[0] in base_group_part_names(),
          "the first compound and the copy must be put into the group of the base compound parts: " +
          str(base_group_part_names()))
    print("TEST PASSED")


main()
