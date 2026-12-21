#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks extracting the solid sub-parts of a compound part to parts and compounding them. box_and_cylinder.brep holds
#two solid parts.
#
#  - The parts a compound is made from are put into the tree group Base compound parts.
#  - Extracting a sub-part copies its solid into a new part named after the sub-part, and the compound keeps its
#    sub-parts.
#  - Compounding the sub-parts of a compound extracts them first, so the new compound is made of the extracted parts
#    and the first compound stays as it is.
#
#  PrePoMax.com -f box_and_cylinder.brep -u MM_TON_S_C --script Test_Model_Compound_Sub_Parts_Extract.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

from System.Reflection import BindingFlags
from System.Windows.Forms import Application

FLAGS = BindingFlags.NonPublic | BindingFlags.Instance


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def controller():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return form.GetType().GetField("_controller", FLAGS).GetValue(form)


def model():
    return controller().GetType().GetProperty("Model").GetValue(controller())


def parts():
    return pmx.model.geometry.parts


def base_group_part_names():
    for node in model().Geometry.Parts.GetItemLayoutSnapshot().Nodes:
        if node.IsGroup and str(node.Name) == "Base compound parts":
            return sorted(str(child.Key) for child in node.Children if child.IsItem)
    return None


def compound_of(name):
    compound = controller().GetCompoundPartNameOfBody(name)
    return None if compound is None else str(compound)


def add_compound(names):
    before = list(parts().get_names())
    parts().add_compound(names)
    added = [name for name in parts().get_names() if name not in before]
    compounds = [name for name in added if parts()[name].part_type == "Compound"]
    check(len(compounds) == 1, "compounding " + str(names) + " added the parts " + str(added))
    return compounds[0], [name for name in added if name != compounds[0]]


def main():
    solids = sorted(part.name for part in parts())[:2]
    check(len(solids) == 2, "box_and_cylinder.brep must hold two solid parts: " + str(solids))
    #
    compound, sub_parts = add_compound(solids)
    check(len(sub_parts) >= 2, "the compound must have sub-parts: " + str(sub_parts))
    check(base_group_part_names() == solids,
          "the solids must be put into the group of the base compound parts: " + str(base_group_part_names()))
    #
    extracted = list(parts().extract_sub_parts([sub_parts[0]]))
    check(len(extracted) == 1 and extracted[0] != sub_parts[0] and extracted[0].startswith(sub_parts[0]),
          "the extracted part must be named after the sub-part: " + str(extracted))
    check(compound_of(extracted[0]) is None, "the extracted part must stand on its own")
    check(all(compound_of(name) == compound for name in sub_parts), "the compound must keep its sub-parts")
    report = pmx.model.mesh.generate(extracted[0])
    check(report[extracted[0]] == "", "meshing the extracted part reported: " + report[extracted[0]])
    # The sub-parts of a compound are extracted before they are compounded, so the compound they are in stays as it
    # is and the new one is made of the extracted parts
    before = list(parts().get_names())
    parts().add_compound(sub_parts)
    added = [name for name in parts().get_names() if name not in before]
    compounds = [name for name in added if parts()[name].part_type == "Compound"]
    check(len(compounds) == 1, "the sub-parts must compound into one new compound: " + str(added))
    check(all(compound_of(name) == compound for name in sub_parts), "the first compound must keep its sub-parts")
    copies = [name for name in added if compound_of(name) is None and name != compounds[0]]
    check(len(copies) == len(sub_parts), "every compounded sub-part must be extracted to a part: " + str(added))
    check(all(name in base_group_part_names() for name in copies),
          "the extracted parts must be put into the group of the base compound parts: " +
          str(base_group_part_names()))
    print("TEST PASSED")


main()
