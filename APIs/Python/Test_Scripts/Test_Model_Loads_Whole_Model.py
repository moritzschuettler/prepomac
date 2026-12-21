#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the WholeModel region of the gravity load, the centrifugal load and the body force. It names nothing and
#is resolved whenever the solver input is written: to every active part, the cube's part included although it has
#no material and therefore no density, so that CalculiX reports it, and for the gravity and the centrifugal load
#also to the mass elements of every mass section. A part or a mass section added later is loaded too, a
#deactivated part is not, and every other item, a name and a missing name are refused.
#
#  PrePoMax.com -f cube.inp -u MM_TON_S_C --script Test_Model_Loads_Whole_Model.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.
import os

PREFIX = "PyTest_Whole_"
STEP = PREFIX + "Static"
POINT_MASS = PREFIX + "PointMass"
LATER_MASS = PREFIX + "LaterMass"


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def check_refused(function, fragment, message):
    try:
        function()
    except Exception as ex:
        text = str(ex)
        check(type(ex).__name__ == "PythonAPIException" and fragment in text and "   at " not in text,
              message + ": " + type(ex).__name__ + ": " + text[0:300])
        return
    raise Exception("TEST FAILED: " + message + ": nothing was refused")


def preview():
    return "\n".join(entry.data for entry in pmx.model.keywords.get_model_keywords())


def exported():
    path = os.path.join(pmx.work_directory, PREFIX + "Deck.inp")
    pmx.export_to_calculix(path)
    with open(path) as reader:
        return reader.read()


def check_loaded(deck, region, gravity, centrifugal, body_force, where):
    check((region + ", Grav,") in deck, region + " must carry the gravity load in the " + where)
    check(((region + ", CENTRIF,") in deck) == centrifugal,
          region + (" must" if centrifugal else " must not") + " carry the centrifugal load in the " + where)
    check(((region + ", BZ,") in deck) == body_force,
          region + (" must" if body_force else " must not") + " carry the body force in the " + where)


whole_model = pmx.create.region('WholeModel')
check(whole_model.region_type == "WholeModel" and whole_model.name is None, "the region reads back: " + str(whole_model))
# Refused before anything is recorded
check_refused(lambda: pmx.create.region('WholeModel', 'Cube'), "takes no name", "a WholeModel region with a name")
check_refused(lambda: pmx.create.region('NodeSetName'), "must not be empty", "a NodeSetName region without a name")
#
part_names = [part.name for part in pmx.model.parts]
check(len(part_names) == 1, "the cube has one part: " + str(part_names))
pmx.model.sections.add_point_mass(POINT_MASS, pmx.create.selection_by_ids('femodel', 'nodes', 'nodes', [1]), 0.5)
pmx.model.steps.add_static(STEP)
loads = pmx.model.steps[STEP].loads
check_refused(lambda: loads.add_concentrated_force(PREFIX + "Force", whole_model, f3=-1), "WholeModel",
              "a concentrated force on the whole model")
check(not loads.contains(PREFIX + "Force"), "a refused load must not be recorded")
#
loads.add_gravity(PREFIX + "Gravity", whole_model, f3=-9810)
loads.add_centrifugal(PREFIX + "Centrifugal", whole_model, axis_point=[0, 0, 0], axis_direction=[0, 0, 1],
                      rotational_speed=50)
loads.add_body_force(PREFIX + "BodyForce", whole_model, f3=-1e-3)
for name in [PREFIX + "Gravity", PREFIX + "Centrifugal", PREFIX + "BodyForce"]:
    load = loads[name]
    check(load.region_type == "WholeModel" and load.region_name == "", name + " reads back: " + load.region_type +
          " " + repr(load.region_name))
    check(load.valid, name + " must be valid")
# The part without a density is written anyway, the mass elements carry only the loads that act on a mass
for deck, where in [(preview(), "keyword preview"), (exported(), "CalculiX input")]:
    for part_name in part_names:
        check_loaded(deck, part_name, True, True, True, where)
    check_loaded(deck, POINT_MASS + "_All", True, True, False, where)
# A mass section added after the loads is loaded too
pmx.model.sections.add_point_mass(LATER_MASS, pmx.create.selection_by_ids('femodel', 'nodes', 'nodes', [2]), 0.25)
check_loaded(preview(), LATER_MASS + "_All", True, True, False, "keyword preview after a later mass section")
# A replace that does not give the region keeps it
loads.replace_gravity(PREFIX + "Gravity", f3=-1000)
check(loads[PREFIX + "Gravity"].region_type == "WholeModel", "a replace without a region must keep WholeModel")
# A deactivated part is not written, and the body force has nothing left to act on
pmx.model.parts.deactivate(part_names)
deck = preview()
for part_name in part_names:
    check((part_name + ", Grav,") not in deck, "a deactivated part must not carry the gravity load")
check_loaded(deck, POINT_MASS + "_All", True, True, False, "keyword preview with the part deactivated")
check(not loads[PREFIX + "BodyForce"].valid, "the body force must be invalid with no active part")
pmx.model.parts.activate(part_names)
check(loads[PREFIX + "BodyForce"].valid, "the body force must be valid again")
print("TEST PASSED")
