#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks a shell whose structured faces no element counts can balance, whatever the element sizes: four walls standing
#in a ring and a triangle on the front wall that splits the front side of the right wall in two. Going round the ring,
#the opposite sides of the walls ask that side for as many elements as its lower edge alone carries. No number of
#elements is set, so the meshing is not refused: the transfinite wall the balance gives up is meshed free with a
#message naming it, and the other faces keep their grids.
#
#  - transfinite_split_ring.brep: made by Models/Generators/Make_Transfinite_Split_Ring.py.
#
#  PrePoMax.com -f transfinite_split_ring.brep -u MM_TON_S_C --script Test_Model_Meshing_Transfinite_Split_Ring.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

from System.Reflection import BindingFlags
from System.Windows.Forms import Application


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def transfinite_messages(part_name):
    """The transfinite lines the last meshing of the part wrote to the output window."""
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    lines = list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    return [line[line.index("Transfinite:"):] for line in lines[starts[-1]:] if "Transfinite:" in line]


def main():
    check(pmx.model.is_open(), "a model must be open")
    parts = list(pmx.model.geometry.parts)
    check(len(parts) == 1 and parts[0].part_type == "Shell", "expected one shell part, got " +
          str([(part.name, part.part_type) for part in parts]))
    part = parts[0]
    selection = pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [part.id])
    pmx.model.mesh.setup_items.add_meshing_parameters('MP-1', selection, max_size=5.0, min_size=1.0,
                                                      relative_size=False, second_order=False)
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])
    messages = transfinite_messages(part.name)
    print("messages:", messages)
    freed = [message for message in messages if "is meshed free" in message and
             "cannot be given the same number of elements together with those of the structured faces" in message]
    check(len(freed) == 1, "expected one wall meshed free for the ring, got " + str(messages))
    meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part.name]
    check(len(meshed) == 1 and meshed[0].element_count > 0, "the mesh part " + part.name + " has no elements")
    print("meshed:", meshed[0].node_count, "nodes", meshed[0].element_count, "elements")
    print("TEST PASSED")


main()
