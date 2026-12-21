#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks that an element size set on a face is kept inside the face, not only on its edges, when gmsh meshes the
#surfaces. A compound with a swept cell has gmsh mesh the surfaces of every cell, those of the cells left to tetrahedra
#included, and the size of a face reached it only as the numbers of elements on the edges of the face; the inside of
#the face grew from them by the grading towards the maximum size.
#
#  - local_size_sweep.brep: a block with a filled pocket in the middle of its top face, standing on a plate, as one
#    compound, meshed at the maximum size 2 with the size 0.5 on the top face of the block. A window of 10 x 4.5 on the
#    top face, 2.5 away from its edges and the pocket, holds about as many nodes with the plate swept from its bottom
#    face and the block meshed by tetrahedra as with the compound meshed by Netgen alone, and at least as many as the
#    size 0.5 gives.
#  The model is written by Models/Generators/Make_Local_Size_Sweep.py.
#
#  PrePoMax.com -f local_size_sweep.brep -u MM_TON_S_C --script Test_Model_Meshing_Local_Size_Sweep.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

MAX_SIZE = 2.0
LOCAL_SIZE = 0.5
TOP_Y = 5.0
BOTTOM_Y = -7.0
WINDOW = (-5.0, 5.0, -9.5, -5.0)
# The window meshed by equilateral triangles with sides of 0.5 holds about 200 nodes; graded from the edges of the face
# it held about 30
MIN_WINDOW_NODES = 100


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def parts():
    return pmx.model.geometry.parts


def get_compound():
    names = list(parts().get_names())
    compounds = [name for name in names if parts()[name].get_face_data().count == 0]
    if len(compounds) == 0:
        parts().add_compound(names)
        compounds = [name for name in parts().get_names() if name not in names]
    check(len(compounds) == 1, "the model must hold one compound: " + str(list(parts().get_names())))
    return parts()[compounds[0]]


def get_face(compound, number_of_faces, normal_y, y):
    """The cell of the compound with the number of faces, and the id of its face of the normal y at y."""
    for part in parts():
        if part.name == compound.name: continue
        faces = part.get_face_data()
        if faces.count != number_of_faces: continue
        for i in range(faces.count):
            if faces.normals[i][1] * normal_y > 0.99 and abs(faces.centroids[i][1] - y) < 1e-6:
                if number_of_faces == 6 and abs(faces.areas[i] - 15 * 24) > 1e-3: continue
                return part, int(faces.ids[i])
    raise Exception("TEST FAILED: the face at y = %g of the cell of %d faces was not found" % (y, number_of_faces))


def count_window_nodes(part_name):
    part = pmx.model.parts[part_name]
    count = 0
    for x, y, z in [list(c) for c in part.get_node_coordinates()]:
        if abs(y - TOP_Y) < 1e-6 and WINDOW[0] <= x <= WINDOW[1] and WINDOW[2] <= z <= WINDOW[3]: count += 1
    return count


def mesh(compound, block, top_face_id, sweep_source):
    items = pmx.model.mesh.setup_items
    compound_selection = pmx.create.selection_by_ids('geometry', 'geometry', 'parts', [compound.id])
    items.add_meshing_parameters("PyTest_Size", compound_selection, relative_size=False, max_size=MAX_SIZE,
                                 min_size=MAX_SIZE / 20, second_order=False)
    items.add_local_mesh_size("PyTest_Top", pmx.create.selection_by_ids('geometry', 'geometry', 'surfaces',
                                                                         {block.id: [top_face_id]}),
                              element_size=LOCAL_SIZE)
    names = ["PyTest_Size", "PyTest_Top", "PyTest_Mesher"]
    # A compound of cells that sweep is swept by default, so Netgen is asked for on its cells
    if sweep_source is None:
        cell_ids = [part.id for part in parts() if part.name != compound.name]
        items.add_netgen_mesh("PyTest_Mesher", pmx.create.selection_by_ids('geometry', 'geometry', 'parts', cell_ids))
    else:
        source_part, source_face_id = sweep_source
        items.add_sweep_mesh("PyTest_Mesher", pmx.create.selection_by_ids('geometry', 'geometry', 'surfaces',
                                                                            {source_part.id: [source_face_id]}))
    try:
        report = pmx.model.mesh.generate([compound.name])
    finally:
        items.remove(names)
    mesher = "Netgen" if sweep_source is None else "a sweep"
    check(report[compound.name] == "", "meshing the compound by " + mesher + " reported: " + report[compound.name])
    return count_window_nodes(block.name)


compound = get_compound()
block, top_face_id = get_face(compound, 11, 1, TOP_Y)
netgen = mesh(compound, block, top_face_id, None)
swept = mesh(compound, block, top_face_id, get_face(compound, 6, -1, BOTTOM_Y))
print("nodes in the window of the top face: Netgen %d, sweep %d" % (netgen, swept))
check(netgen >= MIN_WINDOW_NODES, "the Netgen mesh must keep the size inside the top face: %d nodes" % netgen)
check(swept >= MIN_WINDOW_NODES, "the compound with a swept cell must keep the size inside the top face, not only on "
                                 "its edges: %d nodes, %d by Netgen" % (swept, netgen))
check(swept >= 0.7 * netgen, "the compound with a swept cell must mesh the top face about as finely as Netgen: "
                             "%d nodes, %d by Netgen" % (swept, netgen))
print("TEST PASSED")
