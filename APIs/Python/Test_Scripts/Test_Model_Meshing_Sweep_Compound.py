#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the sweep mesh of a compound part, where every sub-volume is one sweep block and the blocks feed
#each other through the surfaces they share. The three geometries were built with gmsh from stacked
#boxes that were fragmented, so the boxes share their contact faces and import as a compound part.
#
#  - sweep_stack3.brep: three boxes in a row. The middle one reads its source from the cap of the first
#    and leaves a cap for the third, from either end of the stack.
#  - sweep_stack_small.brep: a small box on a large one. Swept from the top, the large box takes the
#    shared face plus its exposed rim as one source. Swept from the bottom the shared face ends inside
#    the target of the large box, and no edge of its bottom is swept onto the imprint, so the sweep would
#    lose it: that direction is refused.
#  - sweep_split_target.brep: a single box whose top is split by an imprint into an inner face and a rim.
#    The split top may be the source, and its split is carried to the bottom; the bottom may not, since a
#    target split by an edge no source edge is swept onto would lose the edge.
#  - sweep_rings.brep: a single box whose walls are split by two loops around it, so that the walls stand
#    in three rings along the sweep and the middle ring touches neither the source nor the target.
#  - sweep_half_loop.brep: a single box with one wall split by a line partway up and no loop around the
#    body, so that the walls beside the split have direction sides of two edges with no ring to match.
#  - sweep_pipe_wall.brep: a quarter of a pipe wall, which the detection has to sweep through its thickness,
#    from one of the cylinders, rather than along its length from an end.
#  - sweep_collar.brep: a post through a collar plate around its middle. The collar is swept through its
#    thickness alongside the middle ring of the post's walls, its short chains in one family with the long ones.
#    Swept automatically, the two ends of the post score alike and so do the two faces of the collar, and the
#    detection has to start both from the same end rather than leave each to chance.
#  - sweep_side2.brep and sweep_grid4.brep: boxes standing side by side, sharing walls. One selected face
#    sweeps them all, and the shared walls carry one layer count.
#  - sweep_base_two.brep: two boxes side by side on a base. From the top of one block the other is found
#    across the shared wall, and the base is fed by both caps before it is swept. From the base the line
#    between the two blocks is an imprint inside the base's target that no edge of its bottom is swept
#    onto, so that direction is refused.
#  - sweep_perpendicular.brep: two boxes sharing a wall, swept in perpendicular directions from two
#    selected faces. The shared wall is one transfinite grid that each block walks along its own family
#    of lines, and each block's layer count is the other's cross-edge count on that wall.
#
#A sweep item given a part selection finds its source surfaces itself. The last tests sweep each of the
#compounds above and a single imprinted box that way. Two boxes with a bore each, the bores perpendicular,
#are the case a wall with a hole must be refused on: side by side each box is swept along its own bore
#across their shared wall; stacked, the upper box has no sweepable direction at all, and is meshed by
#tetrahedra with a pyramid on every quadrilateral the swept lower box leaves on the face they share.
#sweep_holes_stacked_mirrored.brep is the stacked pair and its mirror image across the side face they share:
#the symmetric sweep meshes one pair, the lower box swept and the upper one by tetrahedra, and mirrors both.
#
#One item may also sweep parts that share nothing at all. sweep_two_apart.brep holds two boxes standing
#apart, which import as two separate parts rather than as a compound; they are two groups of blocks in
#one item, selected either by a source surface on each or by naming both parts, and both parts are
#meshed in one call.
#
#sweep_plate_both.brep is a plate with a smaller block above and a different one below, footprints offset
#and overlapping, so no orientation avoids an imprint inside a target that nothing on the source is swept
#onto. sweep_plate_overhang.brep has the upper block reaching past an edge of the plate. The plate of neither
#is swept - it has to be split before it can be - so the automatic sweep sweeps the blocks and meshes the
#plate by tetrahedra. The four-sided faces that bound only a cell left to tetrahedra are meshed with a structured grid
#of triangles where the counts the sweep settled let their opposite sides balance: the four sides of either plate and
#the three faces of the upper bored box no bore runs through. The overhanging plate is meshed at the first order as
#well, where every mesh part must fill its own cell, and then at either order again with a boundary condition on a
#face of the plate.
#
#At the second order with the midside nodes on the geometry, gmsh places the midside node of an edge on a surface
#by the parametric coordinates of the edge's end nodes. sweep_frustum.brep and sweep_split_target.brep are swept so,
#and every midside node must lie within a quarter of its edge length of the edge's midpoint. The target nodes took
#their parametric coordinates from gmsh's closest point, which returns zeros on a CAD face, and the midside nodes of
#the target were drawn to the origin of the surface parametrization, ten to twenty five edge lengths away.
#
#sweep_bent_plate.brep is a plate bent along a cylinder, with a bore through each of its two wings. Its
#front face is a plane, the cylinder of the bend and a plane again, and the bores make every other face a
#wall with a hole, so no single face of it is a sweep source. The detection has to try the faces that
#continue one another smoothly - the group one click of the angle picker selects - because the extension
#over coplanar surfaces does not reach across a bend. Both of its ends are split by the tangency lines of
#the bend, which lie inside the target and not on a wall, so the mesh keeps every face of the part only
#when the lines between the two splits are pinned: the face count is what tells a lost tangency line,
#since the two faces it separates meet smoothly and nothing else would part them.
#
#sweep_spline_edges.brep is a lofted plate on a round post, which is how the same arrangement arrives from
#an imported CAD file: the plate's vertical edges run straight but the kernel holds them as splines rather
#than as lines, and the post's wall is one closed cylinder whose centre of mass lies on its axis and not on
#the wall. Swept from the plate's bottom the plate takes the post's disc and the rim around it as one
#source, so the split has to be carried to the plate's top whatever type the edges carry, and every surface
#piece the carrying leaves has to be traced back to the face it came from, the closed cylinder included.
#Swept from the plate's top the post's footprint ends inside the plate's target, which is refused.
#
#sweep_thin_discs.step is two discs 2 thick side by side, whose thickness edges came from the STEP file as straight
#splines. At an element size of 8 a disc is swept in one layer, a minimum size of 0.5 meshes it no finer than one
#of 8, and one element set on its thickness edge is kept although it is shorter than the minimum size.
#
#A block whose walls close a loop and reduce to four sides is not yet a block the sweep can mesh, so the
#last tests cover the measurements that judge the geometry rather than the topology.
#
#  - sweep_shaft_chamfer.brep is a stepped shaft with a chamfer around its end. Every candidate source
#    passes the topological checks, while the walk stops at the shoulder and leaves the whole rest of the
#    shaft standing as the target, ten times the area of the source. The target of a sweep is the source
#    carried along the sweep lines, so it is a similar shape however strongly the sweep tapers and the
#    square root of the area ratio and the perimeter ratio report the same scale; here they do not.
#    The refusal names the source surface and the part it lies on, so that the user can find it.
#  - sweep_frustum.brep is a cone frustum whose target is a circle of a tenth of the area of its source,
#    and which sweeps perfectly well. It is what the measurement above must not refuse, and what a bare
#    ratio of the areas would have refused.
#  - sweep_incline_shallow.brep and sweep_incline_steep.brep are blocks with a bore, so that the bore is
#    the only sweepable direction, and a top inclined by 30 and by 50 degrees. The sweep lines meet the
#    target that far from its normal, and the scaled Jacobian of the mesh follows: 0.54 at 30 degrees and
#    0.29 at 50. Both are swept. The angle costs the source four points in ScoreSweepBlocks and so loses
#    to a squarer one wherever the geometry offers it, but it is not a refusal: measured over a set of
#    real CAD models, the angle separates nothing the shape measurement does not already catch, and a
#    wall that runs straight on into its target is refused by ValidateSweepRings before it.
#
#  PrePoMax.com -f cube.stl -u MM_TON_S_C --script Test_Model_Meshing_Sweep_Compound.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

import os
import re
import sys
import clr
clr.AddReference('System.Windows.Forms')
from System.Reflection import BindingFlags
from System.Windows.Forms import Application

MODELS = os.path.join(os.path.dirname(os.path.abspath(sys.argv[0])), "Models")
SWEEP_NAME = "PyTest_Sweep"
PARAMETERS_NAME = "PyTest_Parameters"
STEP_NAME = "PyTest_Step"


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def check_raises(function, message, unknown_keyword=None):
    # Only the API's own refusal passes: a PythonAPIException, or for a call that deliberately passes the
    # keyword unknown_keyword, the TypeError of the keyword guard. Anything else, and a message carrying a
    # .NET stack trace, is a fault of the application that happened to stop the call
    try:
        function()
    except Exception as ex:
        kind, text = type(ex).__name__, str(ex)
        if unknown_keyword is None:
            expected, refusal = kind == "PythonAPIException", "a PythonAPIException"
        else:
            expected = kind == "TypeError" and "unexpected keyword argument '%s'" % unknown_keyword in text
            refusal = "the keyword guard's TypeError for '%s'" % unknown_keyword
        if not expected or "   at " in text:
            raise Exception("TEST FAILED: " + message + " - the refusal must be " + refusal +
                            " without a .NET stack trace, not " + kind + ": " + text[0:500])
        return
    raise Exception("TEST FAILED: " + message)


def raised_message(function):
    """The message of the exception the function raises, or None when it raises none."""
    try:
        function()
    except Exception as ex:
        return str(ex)
    return None


def import_geometry(file_name):
    """Imports a brep and returns the parts it added: the solid sub-parts and the compound, if any."""
    before = set(pmx.model.geometry.parts.get_names())
    pmx.import_file(os.path.join(MODELS, file_name))
    added = [part for part in pmx.model.geometry.parts if part.name not in before]
    solids = [part for part in added if part.part_type in ("Solid", "SolidAsShell") and part.is_cad_part]
    compounds = [part for part in added if part.part_type == "Compound"]
    check(len(solids) > 0, "no CAD solid was imported from " + file_name)
    return solids, compounds[0] if compounds else None


def find_end_face(solids, top):
    """The face with the highest or the lowest centroid among the given solids, as (part, face id)."""
    best = None
    for part in solids:
        faces = part.get_face_data()
        ids = list(faces.ids)
        centroids = list(faces.centroids)
        for i in range(faces.count):
            z = list(centroids[i])[2]
            if best is None or (z > best[2] if top else z < best[2]):
                best = (part, ids[i], z)
    return best[0], best[1]


def face_selection(part, face_id):
    return pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces', {part.id: [face_id]})


def mesh_with_sweep(part_to_mesh, solids, source_part, face_id):
    """Meshes a part with a sweep from the given face and returns the mesh parts of its solids, which a
    compound names after its sub-parts."""
    items = pmx.model.mesh.setup_items
    items.add_sweep_mesh(SWEEP_NAME, face_selection(source_part, face_id))
    check(items[SWEEP_NAME].valid, "the sweep mesh item on " + source_part.name + " is not valid")
    #
    report = pmx.model.mesh.generate(part_to_mesh.name)
    check(report[part_to_mesh.name] == "", "meshing " + part_to_mesh.name + " reported: " + report[part_to_mesh.name])
    names = set(solid.name for solid in solids)
    meshed = [part for part in pmx.model.parts if part.name in names]
    check(len(meshed) == len(solids),
          "expected %d mesh parts from %s, got %d" % (len(solids), part_to_mesh.name, len(meshed)))
    for part in meshed:
        check(part.element_count > 0, "the mesh part " + part.name + " has no elements")
        print("meshed:", part.name, part.node_count, "nodes", part.element_count, "elements")
    #
    items.remove([SWEEP_NAME])
    return meshed


def sweep_block_directions(item_name):
    """The direction every block of a sweep item is swept in, which the API does not tell."""
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    controller = form.GetType().GetField("_controller", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form)
    item = [entry.Value for entry in controller.Model.Geometry.MeshSetupItems if entry.Key == item_name][0]
    return [tuple(round(value, 6) for value in direction) for direction in item.BlockArrowDirections]


def test_chain_of_three():
    solids, compound = import_geometry("sweep_stack3.brep")
    check(compound is not None and len(solids) == 3, "the three fragmented boxes must import as a compound part")
    # From the bottom: the first block leaves a cap for the second, the second for the third
    part, face_id = find_end_face(solids, top=False)
    nodes_before = pmx.model.nodes.count
    meshed = mesh_with_sweep(compound, solids, part, face_id)
    # The blocks share their interface nodes, so the mesh grew by fewer nodes than the parts add up to
    check(pmx.model.nodes.count - nodes_before < sum(part.node_count for part in meshed),
          "the sub-parts of the chain do not share their interface nodes")
    # From the top the chain runs the other way and must work just the same
    part, face_id = find_end_face(solids, top=True)
    mesh_with_sweep(compound, solids, part, face_id)


def test_small_block_on_large():
    solids, compound = import_geometry("sweep_stack_small.brep")
    check(compound is not None and len(solids) == 2, "the two fragmented boxes must import as a compound part")
    # From the bottom the shared face ends inside the target of the large box, and no edge of the bottom
    # is swept onto the imprint, so the sweep would lose it
    part, face_id = find_end_face(solids, top=False)
    message = raised_message(lambda: pmx.model.mesh.setup_items.add_sweep_mesh(SWEEP_NAME,
                                                                               face_selection(part, face_id)))
    check(message is not None and "no edge of the sweep source" in message,
          "the sweep from the bottom of the large box must be refused for the imprint in its target, got: " +
          str(message))
    # From the top the small box is swept first, and the large box takes the shared face together with
    # its exposed rim as one source, so both conform along the imprint
    part, face_id = find_end_face(solids, top=True)
    mesh_with_sweep(compound, solids, part, face_id)


def test_split_target():
    solids, compound = import_geometry("sweep_split_target.brep")
    check(compound is None and len(solids) == 1, "the imprinted box must import as a single part")
    check(solids[0].get_face_data().count == 7, "the top of the box must be split into two faces")
    part = solids[0]
    items = pmx.model.mesh.setup_items
    # The bottom is not a source: nothing on it is swept onto the imprint splitting the top
    bottom_id = find_end_face(solids, top=False)[1]
    message = raised_message(lambda: items.add_sweep_mesh(SWEEP_NAME, face_selection(part, bottom_id)))
    check(message is not None and "no edge of the sweep source" in message,
          "the sweep from the bottom must be refused for the imprint in its target, got: " + str(message))
    # The split top is. Its split is carried to the bottom to pin the sweep lines, but the carried edges are
    # scaffolding: the mesh part has the faces of the geometry
    part, face_id = find_end_face(solids, top=True)
    meshed = mesh_with_sweep(part, solids, part, face_id)
    check(meshed[0].get_face_data().count == 7, "the carried imprint edges must not split the faces of the mesh")
    # The dialog no longer offers to keep them as edges of the mesh, so neither does the API
    message = raised_message(lambda: items.add_sweep_mesh(SWEEP_NAME, face_selection(part, face_id),
                                                          keep_imprint_edges=True))
    check(message is not None and "keep_imprint_edges" in message,
          "keeping the imprint edges must be refused as an unknown argument, got: " + str(message))
    check(not items.contains(SWEEP_NAME), "the refused sweep mesh item was added")


def test_wall_rings():
    # A single box whose walls are split by two loops around it: the walls stand in three rings and the
    # walls of the middle ring touch neither the source nor the target. One sweep runs through all three
    solids, compound = import_geometry("sweep_rings.brep")
    check(compound is None and len(solids) == 1 and solids[0].get_face_data().count == 14,
          "the ring-walled box must import as a single part with 14 faces")
    part, face_id = find_end_face(solids, top=False)
    meshed = mesh_with_sweep(part, solids, part, face_id)
    check(meshed[0].get_face_data().count == 14, "the mesh of the ring-walled box must keep its 14 faces")
    items = pmx.model.mesh.setup_items
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of the ring-walled box is not valid")
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "the automatic sweep of the ring-walled box reported: " + report[part.name])
    items.remove([SWEEP_NAME])


def test_half_loop():
    # A single box with one wall split by a line partway up, and no loop around the body: the walls beside
    # the split run the whole height, so their direction sides are two edges each with no ring to match.
    # The walk from the source cannot describe it; the edges are followed from the source instead
    solids, compound = import_geometry("sweep_half_loop.brep")
    check(compound is None and len(solids) == 1 and solids[0].get_face_data().count == 7,
          "the half-loop box must import as a single part with 7 faces")
    part, face_id = find_end_face(solids, top=False)
    meshed = mesh_with_sweep(part, solids, part, face_id)
    check(meshed[0].get_face_data().count == 7, "the mesh of the half-loop box must keep its 7 faces")
    part, face_id = find_end_face(solids, top=True)
    mesh_with_sweep(part, solids, part, face_id)


def test_side_by_side(file_name, count):
    solids, compound = import_geometry(file_name)
    check(compound is not None and len(solids) == count, "%s must import as a compound of %d" % (file_name, count))
    # One face on one block sweeps every block alongside it, and every block shares the layer count
    part, face_id = find_end_face(solids, top=False)
    nodes_before = pmx.model.nodes.count
    meshed = mesh_with_sweep(compound, solids, part, face_id)
    check(len(set(part.element_count for part in meshed)) == 1,
          "equal blocks swept side by side must carry the same number of elements")
    check(pmx.model.nodes.count - nodes_before < sum(part.node_count for part in meshed),
          "blocks swept side by side do not share the nodes of their common wall")


def test_two_blocks_on_a_base():
    solids, compound = import_geometry("sweep_base_two.brep")
    check(compound is not None and len(solids) == 3, "the base with two blocks must import as a compound of 3")
    # From the top of one block the other is swept alongside it, and the base collects both their caps,
    # which meet on the grid of the wall the two blocks share
    part, face_id = find_end_face(solids, top=True)
    meshed = mesh_with_sweep(compound, solids, part, face_id)
    upper = [part for part in meshed if part.element_count == min(p.element_count for p in meshed)]
    check(len(upper) == 2, "the two blocks on the base must carry the same number of elements")
    # From the base the line between the two blocks lies inside the base's target, and no edge of the base's
    # bottom is swept onto it, so the sweep would lose it
    part, face_id = find_end_face(solids, top=False)
    message = raised_message(lambda: pmx.model.mesh.setup_items.add_sweep_mesh(SWEEP_NAME,
                                                                               face_selection(part, face_id)))
    check(message is not None and "no edge of the sweep source" in message,
          "the sweep from the base must be refused for the line in its target, got: " + str(message))


def element_kinds(part):
    """The kinds of the elements of a mesh part, told apart by their node counts at either order."""
    data = pmx.model.elements.get_data()
    node_counts = dict(zip([int(i) for i in data.ids], [int(n) for n in data.node_counts]))
    names = {4: "tetrahedron", 10: "tetrahedron", 5: "pyramid", 13: "pyramid", 6: "wedge", 15: "wedge",
             8: "hexahedron", 20: "hexahedron"}
    kinds = {}
    for element_id in part.get_element_ids():
        kind = names.get(node_counts[int(element_id)], str(node_counts[int(element_id)]))
        kinds[kind] = kinds.get(kind, 0) + 1
    return kinds


def structured_tetrahedral_faces(part_name):
    """The structured and all four-sided faces that bound only the cells left to tetrahedra, as the last meshing
    of the part wrote them to the output window, or None when it wrote no such line."""
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    lines = list(form.GetType().GetField("_outputLines", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form))
    starts = [i for i, line in enumerate(lines) if line.rstrip().endswith("Create mesh: " + part_name)]
    check(len(starts) > 0, "the output window does not show the meshing of " + part_name)
    for line in lines[starts[-1]:]:
        match = re.search(r"Sweep: (\d+) of the (\d+) four-sided surface/s that bound only the cells left to "
                          r"tetrahedra", line)
        if match: return int(match.group(1)), int(match.group(2))
    return None


def mesh_with_tetrahedral_cells(solids, compound, tetrahedral_count, what, structured_faces=None):
    """Meshes a compound with the sweep item and checks that the swept cells carry hexahedra or wedges and
    the others tetrahedra with a pyramid on the quadrilaterals of the faces they share with a swept cell,
    all of them joined through their interface nodes. structured_faces is the number of four-sided faces that
    bound only the cells left to tetrahedra, all of which must be meshed with a structured grid."""
    nodes_before = pmx.model.nodes.count
    report = pmx.model.mesh.generate(compound.name)
    check(report[compound.name] == "", what + " reported: " + report[compound.name])
    names = set(solid.name for solid in solids)
    meshed = [part for part in pmx.model.parts if part.name in names]
    check(len(meshed) == len(solids), "%s gave %d mesh parts instead of %d" % (what, len(meshed), len(solids)))
    kinds = dict((part.name, element_kinds(part)) for part in meshed)
    tetrahedral = [name for name in kinds if "tetrahedron" in kinds[name]]
    check(len(tetrahedral) == tetrahedral_count,
          "%s must leave %d cell/s to tetrahedra: %s" % (what, tetrahedral_count, str(kinds)))
    for name in kinds:
        allowed = ("tetrahedron", "pyramid") if name in tetrahedral else ("hexahedron", "wedge")
        check(all(kind in allowed for kind in kinds[name]), what + " meshed " + name + " with " + str(kinds[name]))
    check(all("pyramid" in kinds[name] for name in tetrahedral),
          what + " stood no pyramid on the swept quadrilaterals: " + str(kinds))
    check(pmx.model.nodes.count - nodes_before < sum(part.node_count for part in meshed),
          what + " does not join the tetrahedral and the swept cells through their interface nodes")
    if structured_faces is not None:
        faces = structured_tetrahedral_faces(compound.name)
        check(faces == (structured_faces, structured_faces),
              "%s must mesh its %d four-sided tetrahedral faces with a structured grid, got %s" %
              (what, structured_faces, str(faces)))
    print("mixed:", what, kinds, structured_tetrahedral_faces(compound.name))


def test_plate_imprinted_on_both_sides():
    # A plate with a smaller block above and a different one below, footprints offset: no orientation
    # avoids an imprint inside a target that nothing on the source is swept onto, so the plate cannot be
    # swept until it is split. The overhanging variant has one block reaching past an edge of the plate.
    # The blocks are swept all the same, and the plate is meshed by tetrahedra
    items = pmx.model.mesh.setup_items
    for file_name in ("sweep_plate_both.brep", "sweep_plate_overhang.brep"):
        solids, compound = import_geometry(file_name)
        check(compound is not None and len(solids) == 3, file_name + " must import as a compound of 3")
        selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [compound.id])
        items.add_sweep_mesh(SWEEP_NAME, selection)
        check(items[SWEEP_NAME].valid, "the automatic sweep of " + file_name + " is not valid")
        mesh_with_tetrahedral_cells(solids, compound, 1, "the automatic sweep of " + file_name, 4)
        items.remove([SWEEP_NAME])


def check_cell_volumes(solids, what):
    volumes = dict((part.name, part.volume) for part in pmx.model.parts)
    for solid in solids:
        check(solid.name in volumes and abs(volumes[solid.name] - solid.volume) < 1e-3 * solid.volume,
              "%s: the mesh part %s must fill its cell of volume %g, the mesh parts hold %s" %
              (what, solid.name, solid.volume, str(volumes)))


def test_cells_at_either_order():
    # The cells of a compound are read from the mesh in the order of their lowest element ids. The sweep meshes the
    # swept cells before the plate, and only setting the second order renumbered the elements by volume, so a first
    # order mesh gave each mesh part the elements of another cell. A boundary condition on a face of the plate then
    # pointed at nodes the next mesh, of the other order, did not have
    items = pmx.model.mesh.setup_items
    solids, compound = import_geometry("sweep_plate_overhang.brep")
    selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [compound.id])
    items.add_meshing_parameters(PARAMETERS_NAME, selection, second_order=False)
    items.add_sweep_mesh(SWEEP_NAME, selection)
    report = pmx.model.mesh.generate(compound.name)
    check(report[compound.name] == "", "the first order sweep of the overhanging plate reported: " + report[compound.name])
    check_cell_volumes(solids, "the first order sweep of the overhanging plate")
    #
    plate = max(solids, key=lambda solid: solid.volume)
    face = pmx.create.selection_by_ids('femodel', 'geometry', 'geometry', [plate.get_face_data().geometry_ids[0]])
    step = pmx.model.steps.add_static(STEP_NAME)
    step.bcs.add_fixed("PyTest_Fixed", face)
    for second_order in (True, False):
        items.replace_meshing_parameters(PARAMETERS_NAME, second_order=second_order)
        what = "the overhanging plate meshed again at order %d" % (2 if second_order else 1)
        report = pmx.model.mesh.generate(compound.name)
        check(report[compound.name] == "", what + " reported: " + report[compound.name])
        check_cell_volumes(solids, what)
    pmx.model.steps.remove([STEP_NAME])
    items.remove([SWEEP_NAME, PARAMETERS_NAME])


def largest_midside_offset(part):
    """The largest distance of a midside node from the midpoint of its edge, relative to the edge length, over the
    second order hexahedra and wedges of a mesh part."""
    edges = {20: (8, [(0, 1), (1, 2), (2, 3), (3, 0), (4, 5), (5, 6), (6, 7), (7, 4), (0, 4), (1, 5), (2, 6), (3, 7)]),
             15: (6, [(0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3), (0, 3), (1, 4), (2, 5)])}
    data = pmx.model.elements.get_data()
    offsets = [int(i) for i in data.offsets]
    connectivity = [int(i) for i in data.connectivity]
    node_counts = [int(n) for n in data.node_counts]
    index = dict((int(element_id), i) for i, element_id in enumerate(data.ids))
    coordinates = dict((int(node_id), list(c)) for node_id, c in zip(part.get_node_ids(), part.get_node_coordinates()))
    largest = 0
    for element_id in part.get_element_ids():
        i = index[int(element_id)]
        check(node_counts[i] in edges, part.name + " must be meshed by second order hexahedra and wedges only: an " +
              "element has " + str(node_counts[i]) + " nodes")
        nodes = connectivity[offsets[i]:offsets[i] + node_counts[i]]
        corners, element_edges = edges[node_counts[i]]
        for k, (a, b) in enumerate(element_edges):
            pa, pb, pm = coordinates[nodes[a]], coordinates[nodes[b]], coordinates[nodes[corners + k]]
            length = sum((pa[j] - pb[j]) ** 2 for j in range(3)) ** 0.5
            offset = sum((pm[j] - (pa[j] + pb[j]) / 2) ** 2 for j in range(3)) ** 0.5
            largest = max(largest, offset / length)
    return largest


def test_midside_nodes_on_geometry():
    # The midside nodes on the target surfaces are placed by the parametric coordinates of the target nodes, which the
    # projection onto the target took as the zeros gmsh's closest point returns on a CAD face
    items = pmx.model.mesh.setup_items
    for file_name in ("sweep_frustum.brep", "sweep_split_target.brep"):
        solids, compound = import_geometry(file_name)
        part = solids[0]
        selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id])
        items.add_meshing_parameters(PARAMETERS_NAME, selection, second_order=True, midside_nodes_on_geometry=True)
        items.add_sweep_mesh(SWEEP_NAME, selection)
        report = pmx.model.mesh.generate(part.name)
        check(report[part.name] == "", "the sweep of " + file_name + " with the midside nodes on the geometry " +
              "reported: " + report[part.name])
        meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part.name][0]
        largest = largest_midside_offset(meshed)
        print("midside nodes on the geometry:", file_name, "largest offset %.3f" % largest)
        check(largest < 0.25, "a midside node of the sweep of %s lies %.3g edge lengths from the midpoint of its edge" %
              (file_name, largest))
        items.remove([SWEEP_NAME, PARAMETERS_NAME])


def test_bent_plate():
    solids, compound = import_geometry("sweep_bent_plate.brep")
    check(compound is None and len(solids) == 1, "the bent plate must import as a single part")
    part = solids[0]
    face_count = part.get_face_data().count
    edge_count = part.get_edge_data().count
    items = pmx.model.mesh.setup_items
    # No single face sweeps the plate, so a source found by extending one face over its plane cannot exist
    for face_id in list(part.get_face_data().ids):
        check_raises(lambda: items.add_sweep_mesh(SWEEP_NAME, face_selection(part, int(face_id))),
                     "the face " + str(face_id) + " of the bent plate must not be a sweep source on its own")
    # The front face of the plate is a plane, the cylinder of the bend and a plane again
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of the bent plate is not valid")
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "the automatic sweep of the bent plate reported: " + report[part.name])
    meshed = [meshPart for meshPart in pmx.model.parts if meshPart.name == part.name]
    check(len(meshed) == 1 and meshed[0].element_count > 0, "the bent plate was not meshed")
    print("meshed:", meshed[0].name, meshed[0].node_count, "nodes", meshed[0].element_count, "elements")
    # The tangency lines of the bend split both ends inside, so the swept mesh keeps them only when the
    # lines between them are pinned; without that the three faces of the target come back as one
    check(meshed[0].get_face_data().count == face_count,
          "the swept bent plate has %d faces instead of the %d of the geometry" %
          (meshed[0].get_face_data().count, face_count))
    check(meshed[0].get_edge_data().count == edge_count,
          "the swept bent plate has %d edges instead of the %d of the geometry" %
          (meshed[0].get_edge_data().count, edge_count))
    items.remove([SWEEP_NAME])


def test_spline_edges_and_round_post():
    solids, compound = import_geometry("sweep_spline_edges.brep")
    check(compound is not None and len(solids) == 2, "the plate and the post must import as a compound of 2")
    # From the bottom the post goes first and the plate takes the shared disc together with the rim around it
    # as one source; from the top the plate's target is split by the post's footprint, which nothing on the
    # plate's top is swept onto
    part, face_id = find_end_face(solids, top=False)
    nodes_before = pmx.model.nodes.count
    meshed = mesh_with_sweep(compound, solids, part, face_id)
    check(pmx.model.nodes.count - nodes_before < sum(part.node_count for part in meshed),
          "the plate and the post swept from the bottom do not share the interface nodes")
    items = pmx.model.mesh.setup_items
    part, face_id = find_end_face(solids, top=True)
    check_raises(lambda: items.add_sweep_mesh(SWEEP_NAME, face_selection(part, face_id)),
                 "sweep_spline_edges.brep must not be swept from the top of the plate")
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [compound.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of sweep_spline_edges.brep is not valid")
    report = pmx.model.mesh.generate(compound.name)
    check(report[compound.name] == "",
          "the automatic sweep of sweep_spline_edges.brep reported: " + report[compound.name])
    items.remove([SWEEP_NAME])


def thickness_levels(part):
    return len(set(round(float(list(c)[0]), 6) for c in part.get_node_coordinates()))


def test_thin_discs():
    # A disc 2 thick and 20 across, one of two side by side, whose thickness edge came from a STEP file as a straight
    # spline. gmsh meshes a curve that is not a line with 2 elements at least, which swept the disc in 2 layers
    # at an element size of 8; the end of the short edge also gave its vertex a size of its own, and the disc
    # was meshed more finely across than the element size asked for once the minimum size allowed it
    items = pmx.model.mesh.setup_items
    solids, compound = import_geometry("sweep_thin_discs.step")
    check(compound is None and len(solids) == 2, "the two discs must import as 2 parts")
    disc = solids[0]
    selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [disc.id])
    # Too few elements per curve to size the rims by their curvature, as in the model the disc came from
    items.add_meshing_parameters(PARAMETERS_NAME, selection, relative_size=False, max_size=8.0, min_size=8.0,
                                 elements_per_curve=0.1, second_order=False)
    items.add_sweep_mesh(SWEEP_NAME, selection)
    counts = None
    for min_size in (8.0, 0.5):
        items.replace_meshing_parameters(PARAMETERS_NAME, min_size=min_size)
        report = pmx.model.mesh.generate(disc.name)
        check(report[disc.name] == "", "the sweep of the thin disc reported: " + report[disc.name])
        meshed = [part for part in pmx.model.parts if part.name == disc.name][0]
        check(thickness_levels(meshed) == 2, "the thin disc at the minimum size %g is swept in %d layers instead of 1" %
              (min_size, thickness_levels(meshed) - 1))
        meshed_counts = meshed.element_count
        print("thin disc at the minimum size %g:" % min_size, meshed_counts, "elements")
        if counts is not None:
            check(meshed_counts == counts,
                  "the thin disc at the minimum size %g has %d elements instead of the %d of the minimum size 8" %
                  (min_size, meshed_counts, counts))
        counts = meshed_counts
    # One element on the thickness edge is kept with the minimum size above the thickness: a single element is the
    # coarsest an edge can have
    items.replace_meshing_parameters(PARAMETERS_NAME, min_size=8.0)
    data = disc.get_edge_data()
    edge_ids = [int(list(data.ids)[i]) for i in range(data.count) if abs(list(data.lengths)[i] - 2.0) < 1e-3]
    check(len(edge_ids) == 1, "the thin disc must have one thickness edge, not %d" % len(edge_ids))
    edges = pmx.create.selection_by_ids('geometry', 'geometry', 'edges', {disc.id: edge_ids})
    items.add_local_mesh_size("PyTest_Thickness", edges, number_of_elements=1)
    report = pmx.model.mesh.generate(disc.name)
    check(report[disc.name] == "", "one element on the thickness edge of the thin disc reported: " + report[disc.name])
    meshed = [part for part in pmx.model.parts if part.name == disc.name][0]
    check(thickness_levels(meshed) == 2, "the thin disc with one element on its thickness edge is swept in %d layers" %
          (thickness_levels(meshed) - 1))
    items.remove(["PyTest_Thickness", SWEEP_NAME, PARAMETERS_NAME])


def find_face(part, axis, value):
    """The face of a part whose centroid has the given coordinate on the given axis."""
    faces = part.get_face_data()
    ids = list(faces.ids)
    centroids = list(faces.centroids)
    for i in range(faces.count):
        if abs(list(centroids[i])[axis] - value) < 1e-6:
            return ids[i]
    raise Exception("TEST FAILED: no face of " + part.name + " has coordinate %g on axis %d" % (value, axis))


def test_perpendicular_directions():
    solids, compound = import_geometry("sweep_perpendicular.brep")
    check(compound is not None and len(solids) == 2, "the two boxes must import as a compound of 2")
    lower = [part for part in solids if part.center_of_mass[1] < 0][0]
    upper = [part for part in solids if part.center_of_mass[1] > 0][0]
    # The lower box is swept along z from its bottom face, the upper one along x from its x = 0 face; the
    # wall at y = 0 is shared and carries both families of sweep lines
    selection = pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces',
                                            {lower.id: [find_face(lower, 2, 0.0)], upper.id: [find_face(upper, 0, 0.0)]})
    items = pmx.model.mesh.setup_items
    items.add_sweep_mesh(SWEEP_NAME, selection)
    check(items[SWEEP_NAME].valid, "a sweep with perpendicular directions across a shared wall must be valid")
    nodes_before = pmx.model.nodes.count
    report = pmx.model.mesh.generate(compound.name)
    check(report[compound.name] == "", "meshing the perpendicular sweep reported: " + report[compound.name])
    meshed = [part for part in pmx.model.parts if part.name in (lower.name, upper.name)]
    check(len(meshed) == 2 and all(part.element_count > 0 for part in meshed), "both boxes must be meshed")
    check(pmx.model.nodes.count - nodes_before < sum(part.node_count for part in meshed),
          "blocks swept in perpendicular directions do not share the nodes of their common wall")
    for part in meshed:
        print("meshed:", part.name, part.node_count, "nodes", part.element_count, "elements")
    items.remove([SWEEP_NAME])


def test_automatic_sources():
    items = pmx.model.mesh.setup_items
    for file_name in ("sweep_stack3.brep", "sweep_stack_small.brep", "sweep_grid4.brep", "sweep_base_two.brep",
                      "sweep_perpendicular.brep", "sweep_split_target.brep"):
        solids, compound = import_geometry(file_name)
        part_to_mesh = compound if compound is not None else solids[0]
        selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part_to_mesh.id])
        items.add_sweep_mesh(SWEEP_NAME, selection)
        check(items[SWEEP_NAME].valid, "the automatic sweep of " + file_name + " is not valid")
        report = pmx.model.mesh.generate(part_to_mesh.name)
        check(report[part_to_mesh.name] == "", "the automatic sweep of " + file_name + " reported: " + report[part_to_mesh.name])
        names = set(solid.name for solid in solids)
        meshed = [part for part in pmx.model.parts if part.name in names]
        check(len(meshed) == len(solids) and all(part.element_count > 0 for part in meshed),
              "the automatic sweep of " + file_name + " did not mesh every solid")
        print("automatic:", file_name, [(part.name, part.element_count) for part in meshed])
        items.remove([SWEEP_NAME])


def test_post_through_collar():
    # A post through a collar plate around its middle. The collar shares the post's walls between its two
    # faces, so the post's walls stand in three rings and the collar is swept through its thickness alongside
    # the middle ring: its short chains and the post's long ones are one family, and the collar's faces mark
    # two levels of it. Swept from the post's end and the collar's top, and automatically
    solids, compound = import_geometry("sweep_collar.brep")
    check(compound is not None and len(solids) == 2, "the post and the collar must import as a compound of 2")
    post = max(solids, key=lambda solid: solid.get_face_data().count)
    collar = [solid for solid in solids if solid is not post][0]
    post_bottom = find_end_face([post], top=False)[1]
    collar_top = find_end_face([collar], top=True)[1]
    items = pmx.model.mesh.setup_items
    selection = pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces',
                                            {post.id: [post_bottom], collar.id: [collar_top]})
    items.add_sweep_mesh(SWEEP_NAME, selection)
    check(items[SWEEP_NAME].valid, "the sweep of the post and the collar from two sources is not valid")
    nodes_before = pmx.model.nodes.count
    report = pmx.model.mesh.generate(compound.name)
    check(report[compound.name] == "", "the sweep of the post and the collar reported: " + report[compound.name])
    names = set(solid.name for solid in solids)
    meshed = [part for part in pmx.model.parts if part.name in names]
    check(len(meshed) == 2 and pmx.model.nodes.count - nodes_before < sum(part.node_count for part in meshed),
          "the post and the collar do not share their interface nodes")
    items.remove([SWEEP_NAME])
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [compound.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of the post and the collar is not valid")
    directions = sweep_block_directions(SWEEP_NAME)
    check(len(directions) == 2 and directions[0] == directions[1],
          "the post and the collar, sharing a wall, must be swept from the same end, not %s" % directions)
    report = pmx.model.mesh.generate(compound.name)
    check(report[compound.name] == "", "the automatic sweep of the post and the collar reported: " + report[compound.name])
    items.remove([SWEEP_NAME])


def test_constant_thickness_source():
    # A quarter of a pipe wall, 5 thick, 100 long: every face is a valid source, the two end planes give a
    # long sweep of many layers and the two cylinders a sweep through the thickness. The detection has to
    # prefer a cylinder, whose target is an offset of it
    solids, compound = import_geometry("sweep_pipe_wall.brep")
    check(compound is None and len(solids) == 1, "the pipe wall must import as a single part")
    part = solids[0]
    faces = part.get_face_data()
    cylinder_ids = [int(list(faces.ids)[i]) for i in range(faces.count) if list(faces.types)[i] == "Cylinder"]
    check(len(cylinder_ids) == 2, "the pipe wall must have two cylindrical faces")
    counts = []
    for face_id in cylinder_ids:
        meshed = mesh_with_sweep(part, solids, part, face_id)
        counts.append(meshed[0].element_count)
    items = pmx.model.mesh.setup_items
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of the pipe wall is not valid")
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "the automatic sweep of the pipe wall reported: " + report[part.name])
    meshed = [mesh_part for mesh_part in pmx.model.parts if mesh_part.name == part.name]
    check(meshed[0].element_count in counts, "the automatic sweep of the pipe wall did not start from a cylinder")
    items.remove([SWEEP_NAME])


def test_perpendicular_bores():
    items = pmx.model.mesh.setup_items
    # Side by side: each box is swept along its own bore, perpendicular to the other, across the shared wall
    solids, compound = import_geometry("sweep_holes_side.brep")
    selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [compound.id])
    items.add_sweep_mesh(SWEEP_NAME, selection)
    check(items[SWEEP_NAME].valid, "the automatic sweep of the boxes with perpendicular bores is not valid")
    report = pmx.model.mesh.generate(compound.name)
    check(report[compound.name] == "", "the boxes with perpendicular bores reported: " + report[compound.name])
    names = set(solid.name for solid in solids)
    meshed = [part for part in pmx.model.parts if part.name in names]
    check(len(meshed) == 2 and all(part.element_count > 0 for part in meshed), "both bored boxes must be meshed")
    print("automatic:", "sweep_holes_side.brep", [(part.name, part.element_count) for part in meshed])
    items.remove([SWEEP_NAME])
    # Stacked: the upper box is bored across every direction the lower box hands on, so no wall of it is
    # free of a hole. The lower box is swept, and the upper one is left to tetrahedra rather than refusing
    # the compound or letting gmsh fail on it
    solids, compound = import_geometry("sweep_holes_stacked.brep")
    selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [compound.id])
    items.add_sweep_mesh(SWEEP_NAME, selection)
    check(items[SWEEP_NAME].valid, "the automatic sweep of the stacked bored boxes is not valid")
    mesh_with_tetrahedral_cells(solids, compound, 1, "the automatic sweep of the stacked bored boxes", 3)
    items.remove([SWEEP_NAME])
    # The stacked boxes and their mirror image across the side face they share, which is the plane the compound
    # is split on. One lower box is swept and one upper box meshed by tetrahedra, and both are mirrored, so the
    # two upper boxes carry the same tetrahedra and pyramids and the two lower ones the same swept elements
    solids, compound = import_geometry("sweep_holes_stacked_mirrored.brep")
    check(compound is not None and len(solids) == 4, "the mirrored stacked boxes must import as a compound of 4")
    selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [compound.id])
    items.add_sweep_mesh(SWEEP_NAME, selection)
    check(items[SWEEP_NAME].valid, "the automatic sweep of the mirrored stacked bored boxes is not valid")
    mesh_with_tetrahedral_cells(solids, compound, 2, "the symmetric sweep of the mirrored stacked bored boxes")
    names = set(solid.name for solid in solids)
    kinds = sorted(sorted(element_kinds(part).items()) for part in pmx.model.parts if part.name in names)
    check(kinds[0] == kinds[1] and kinds[2] == kinds[3],
          "the mirrored cells must be meshed alike, swept or tetrahedral: " + str(kinds))
    items.remove([SWEEP_NAME])


def test_two_parts_apart():
    solids, compound = import_geometry("sweep_two_apart.brep")
    check(compound is None and len(solids) == 2, "the two boxes standing apart must import as two separate parts")
    first, second = solids
    items = pmx.model.mesh.setup_items
    # One item with a source surface on each part: the parts are two groups swept independently of each
    # other, and each of them is meshed with the blocks of its own group
    selection = pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces',
                                            {first.id: [find_face(first, 2, 0.0)],
                                             second.id: [find_face(second, 2, 0.0)]})
    items.add_sweep_mesh(SWEEP_NAME, selection)
    check(items[SWEEP_NAME].valid, "a sweep with a source surface on each of two separate parts must be valid")
    mesh_both(first, second, "the sweep of the two parts standing apart")
    items.remove([SWEEP_NAME])
    # The same two parts named by a part selection: every group finds its own source surfaces
    selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [first.id, second.id])
    items.add_sweep_mesh(SWEEP_NAME, selection)
    check(items[SWEEP_NAME].valid, "the automatic sweep of two separate parts must be valid")
    mesh_both(first, second, "the automatic sweep of the two parts standing apart")
    items.remove([SWEEP_NAME])


def test_geometric_constraints():
    items = pmx.model.mesh.setup_items
    # A stepped shaft with a chamfer at its end. The topology is satisfied and the geometry is not: the
    # target is the rest of the shaft, so it is not the shape of the source carried along the sweep
    solids, compound = import_geometry("sweep_shaft_chamfer.brep")
    check(compound is None and len(solids) == 1, "the stepped shaft must import as a single part")
    part = solids[0]
    selection = pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id])
    check_raises(lambda: items.add_sweep_mesh(SWEEP_NAME, selection),
                 "a sweep whose target is the rest of the body must be refused")
    check(not items.contains(SWEEP_NAME), "a refused automatic sweep item was recorded")
    source_part, face_id = find_end_face(solids, False)
    message = raised_message(lambda: items.add_sweep_mesh(SWEEP_NAME, face_selection(source_part, face_id)))
    check(message is not None, "a hand selected source whose target is the rest of the body must be refused")
    # The refusal says which surface of which part it is about, so that the user can find it
    check("surface %d of %s" % (face_id, source_part.name) in message,
          "the refusal of the chamfered shaft does not name its source surface: " + message)
    # A cone frustum, which the same measurement must accept: its target is a far smaller circle and the
    # sweep is good all the same, because the target is the source scaled
    solids, compound = import_geometry("sweep_frustum.brep")
    part = solids[0]
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of the cone frustum is not valid")
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "the automatic sweep of the cone frustum reported: " + report[part.name])
    items.remove([SWEEP_NAME])
    # A bored block with a top inclined by 30 degrees: the bore leaves one sweepable direction, and the
    # sweep lines meet the target away from its normal without the elements ceasing to be usable
    solids, compound = import_geometry("sweep_incline_shallow.brep")
    part = solids[0]
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of the shallow inclined target is not valid")
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "the shallow inclined target reported: " + report[part.name])
    items.remove([SWEEP_NAME])
    # The same block inclined by 50 degrees, which is swept as well: the angle is what the score prefers
    # against, not what the validation refuses on, since a bend carries its ends in different directions
    # and an angle alone says nothing about whether the block is a sweep
    solids, compound = import_geometry("sweep_incline_steep.brep")
    part = solids[0]
    items.add_sweep_mesh(SWEEP_NAME, pmx.create.selection_by_ids('geometry', 'parts', 'parts', [part.id]))
    check(items[SWEEP_NAME].valid, "the automatic sweep of the steep inclined target is not valid")
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "the steep inclined target reported: " + report[part.name])
    items.remove([SWEEP_NAME])
    source_part, face_id = find_end_face(solids, False)
    items.add_sweep_mesh(SWEEP_NAME, face_selection(source_part, face_id))
    check(items[SWEEP_NAME].valid, "a hand selected source on the steeply inclined target must be swept")
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "the hand selected steep inclined target reported: " + report[part.name])
    items.remove([SWEEP_NAME])


def mesh_both(first, second, what):
    """Meshes two parts in one call and checks that both of them carry elements."""
    report = pmx.model.mesh.generate([first.name, second.name])
    for name in (first.name, second.name):
        check(report[name] == "", what + " reported for " + name + ": " + report[name])
    meshed = [part for part in pmx.model.parts if part.name in (first.name, second.name)]
    check(len(meshed) == 2 and all(part.element_count > 0 for part in meshed),
          what + " did not mesh both parts")
    for part in meshed:
        print("meshed:", part.name, part.node_count, "nodes", part.element_count, "elements")


def main():
    check(pmx.model.is_open(), "a model must be open")
    test_chain_of_three()
    test_small_block_on_large()
    test_split_target()
    test_wall_rings()
    test_half_loop()
    test_side_by_side("sweep_side2.brep", 2)
    test_side_by_side("sweep_grid4.brep", 4)
    test_two_blocks_on_a_base()
    test_perpendicular_directions()
    test_automatic_sources()
    test_constant_thickness_source()
    test_post_through_collar()
    test_perpendicular_bores()
    test_two_parts_apart()
    test_plate_imprinted_on_both_sides()
    test_cells_at_either_order()
    test_midside_nodes_on_geometry()
    test_spline_edges_and_round_post()
    test_thin_discs()
    test_bent_plate()
    test_geometric_constraints()
    print("TEST PASSED")


main()
