#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the name the application keeps for itself. The node set, element set or surface a model item makes from
#its selection is named Internal_Selection..., and the journal, the propagation of a step and the reader of the
#history results know such a region by that name alone. So a node set, an element set and a surface a script names
#are refused a name that starts so - on an add, a replace and a rename, in any case of the letters, naming the
#argument and before anything is recorded. A reference point is never made from a selection and takes the name.
#
#The model holds a node set, an element set and a surface an input file named so. They keep their names and go on
#working: they are listed, a model item names them as its region, a replace that gives no name keeps the name, and
#a rename takes them out of the reserved names but not back in.
#
#  PrePoMax.com -f cube_reserved_names.inp -u MM_TON_S_C --script Test_Model_Region_Reserved_Names.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

PREFIX = "PyTest_"
RESERVED = "Internal_Selection-9_" + PREFIX + "Name"
OLD_NODES = "Internal_Selection-1_Old_Nodes"
OLD_ELEMENTS = "Internal_Selection-1_Old_Elements"
OLD_FACES = "Internal_Selection-1_Old_Faces"
NODE_SET = PREFIX + "NS"
ELEMENT_SET = PREFIX + "ES"
SURFACE = PREFIX + "SU"
NODE_SET_SURFACE = PREFIX + "SU_NS"
STEP = PREFIX + "Static"


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def refusal(function, message):
    """The message of the API's own refusal: a PythonAPIException without a .NET stack trace."""
    try:
        function()
    except Exception as ex:
        kind, text = type(ex).__name__, str(ex)
        check(kind == "PythonAPIException" and "   at " not in text,
              message + " - the refusal must be a PythonAPIException without a .NET stack trace, not " + kind +
              ": " + text[0:500])
        return text
    raise Exception("TEST FAILED: " + message)


def test_refusals():
    node_sets, element_sets, surfaces = pmx.model.node_sets, pmx.model.element_sets, pmx.model.surfaces
    nodes = pmx.create.selection_by_ids('femodel', 'nodes', 'nodes', [5, 6, 7, 8])
    elements = pmx.create.selection_by_ids('femodel', 'elements', 'elements', [1])
    faces = pmx.create.selection_by_ids('femodel', 'surfaces', 'surfaces', {1: [1]})
    node_sets.add(NODE_SET, nodes)
    element_sets.add(ELEMENT_SET, elements)
    surfaces.add(SURFACE, faces)
    surfaces.add_from_node_set(NODE_SET_SURFACE, NODE_SET)
    part_name = pmx.model.parts.first().name
    cases = [("node_sets.add", node_sets, "name", lambda name: node_sets.add(name, nodes)),
             ("node_sets.replace", node_sets, "name", lambda name: node_sets.replace(NODE_SET, name=name)),
             ("node_sets.rename", node_sets, "new_name", lambda name: node_sets.rename(NODE_SET, name)),
             ("element_sets.add", element_sets, "name", lambda name: element_sets.add(name, elements)),
             ("element_sets.add_from_quality", element_sets, "name",
              lambda name: element_sets.add_from_quality(name, 'AspectRatio', [part_name], False, 100)),
             ("element_sets.replace", element_sets, "name", lambda name: element_sets.replace(ELEMENT_SET, name=name)),
             ("element_sets.rename", element_sets, "new_name", lambda name: element_sets.rename(ELEMENT_SET, name)),
             ("surfaces.add", surfaces, "name", lambda name: surfaces.add(name, faces)),
             ("surfaces.add_from_node_set", surfaces, "name",
              lambda name: surfaces.add_from_node_set(name, NODE_SET)),
             ("surfaces.replace", surfaces, "name", lambda name: surfaces.replace(SURFACE, name=name)),
             ("surfaces.replace_from_node_set", surfaces, "name",
              lambda name: surfaces.replace_from_node_set(NODE_SET_SURFACE, name=name)),
             ("surfaces.rename", surfaces, "new_name", lambda name: surfaces.rename(SURFACE, name))]
    for label, collection, argument, call in cases:
        # The model compares names regardless of case, and so does the reader of the history results
        for spelling in (RESERVED, RESERVED.lower(), RESERVED.upper()):
            names = sorted(collection.get_names())
            message = refusal(lambda: call(spelling), label + " took the reserved name " + spelling)
            check("reserved" in message and "'" + argument + "'" in message and spelling in message,
                  label + " must say that the name is reserved and name the argument '" + argument + "': " + message)
            check(sorted(collection.get_names()) == names, label + " was refused but changed the names to " +
                  str(sorted(collection.get_names())))
    # The prefix in the middle of a name is an ordinary part of it
    node_sets.rename(NODE_SET, PREFIX + "Internal_Selection")
    node_sets.rename(PREFIX + "Internal_Selection", NODE_SET)
    surfaces.remove([NODE_SET_SURFACE, SURFACE])
    element_sets.remove([ELEMENT_SET])
    node_sets.remove([NODE_SET])


def test_reference_point():
    points = pmx.model.reference_points
    point = points.add(RESERVED, [0, 0, 2])
    check(point.name == RESERVED, "a reference point is never made from a selection and must take the name")
    step = pmx.model.steps.add_static(STEP)
    try:
        condition = step.bcs.add_fixed(PREFIX + "Fixed", pmx.create.region('ReferencePointName', RESERVED))
        check(condition.region_name == RESERVED, "the boundary condition does not name the reference point")
    finally:
        pmx.model.steps.remove([STEP])
    points.rename(RESERVED, RESERVED + "_R")
    points.remove([RESERVED + "_R"])


def test_names_of_an_input_file():
    node_sets, element_sets, surfaces = pmx.model.node_sets, pmx.model.element_sets, pmx.model.surfaces
    for collection, name in ((node_sets, OLD_NODES), (element_sets, OLD_ELEMENTS), (surfaces, OLD_FACES)):
        check(collection.contains(name), name + " of the input file is missing")
        check(collection[name].name == name and not collection[name].is_internal,
              name + " of the input file must be a user item under its own name")
    # A model item names them as its region
    step = pmx.model.steps.add_static(STEP)
    fixed = step.bcs.add_fixed(PREFIX + "Fixed", pmx.create.region('NodeSetName', OLD_NODES))
    check(fixed.region_name == OLD_NODES, "the boundary condition does not name " + OLD_NODES)
    pressure = step.loads.add_pressure(PREFIX + "Pressure", pmx.create.region('SurfaceName', OLD_FACES), 1.0)
    check(pressure.region_name == OLD_FACES, "the load does not name " + OLD_FACES)
    # A replace that gives no name, or the name the item has, keeps the name
    nodes = pmx.create.selection_by_ids('femodel', 'nodes', 'nodes', [5, 6, 7, 8])
    node_set = node_sets.replace(OLD_NODES, selection=nodes)
    check(node_set.name == OLD_NODES and sorted(node_set.get_node_ids()) == [5, 6, 7, 8],
          "a replace of " + OLD_NODES + " did not keep the name and take the nodes")
    node_set = node_sets.replace(OLD_NODES.lower(), name=OLD_NODES, selection=nodes)
    check(node_set.name == OLD_NODES, "a replace of " + OLD_NODES + " under its own name renamed it")
    check(step.bcs[PREFIX + "Fixed"].region_name == OLD_NODES, "the replace took the region of the boundary condition")
    check(step.bcs[PREFIX + "Fixed"].valid and step.loads[PREFIX + "Pressure"].valid,
          "the items on the regions of the input file are not valid")
    pmx.model.steps.remove([STEP])
    # A rename takes them out of the reserved names, and there is no way back
    renamed = {OLD_NODES: PREFIX + "Renamed_Nodes", OLD_FACES: PREFIX + "Renamed_Faces",
               OLD_ELEMENTS: PREFIX + "Renamed_Elements"}
    for collection, name in ((node_sets, OLD_NODES), (surfaces, OLD_FACES), (element_sets, OLD_ELEMENTS)):
        collection.rename(name, renamed[name])
        check(collection.contains(renamed[name]) and not collection.contains(name), name + " was not renamed")
        message = refusal(lambda: collection.rename(renamed[name], name), "a rename back to " + name + " was taken")
        check("reserved" in message and "'new_name'" in message, "the rename back to " + name +
              " must say that the name is reserved: " + message)
        check(collection.contains(renamed[name]), "the refused rename back to " + name + " renamed the item")


def main():
    check(pmx.model.is_open(), "a model must be open")
    test_refusals()
    test_reference_point()
    test_names_of_an_input_file()
    print("TEST PASSED")


main()
