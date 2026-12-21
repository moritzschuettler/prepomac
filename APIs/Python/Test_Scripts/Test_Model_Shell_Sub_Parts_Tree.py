#PrePoMax Python Script
#The PrePoMax object is available as 'pmx'
#
#Checks the first sub-part of a plain shell part and what the tree does with sub-parts. shell_end_chain.brep holds a
#shell part of six faces.
#
#  - Moving one face to a new sub-part makes the part a compound of two sub-parts: the new one and one that holds the
#    five faces left, named Sub_part-N.
#  - Hiding a sub-part leaves the part shown, hiding both hides the part, and showing one shows the part again;
#    showing the part shows all its sub-parts. These go through the commands the tree raises.
#  - A sub-part takes a color and a transparency of its own.
#  - Each sub-part is drawn as an actor of its own, hidden and shown with it.
#  - Show only on a sub-part hides the other sub-parts, merging sub-parts moves their faces to the first of them,
#    and deleting a sub-part deletes its faces; the one sub-part left with every face becomes the part again.
#  - A click on a sub-part in the view selects its part, and the next click the sub-part.
#  - Deleting a face of a sub-part leaves the sub-parts on the rebuilt part, and deleting the last face of a sub-part
#    deletes the sub-part.
#  - Meshed, the part gives one mesh part for each sub-part and none of its own.
#
#  PrePoMax.com -f shell_end_chain.brep -u MM_TON_S_C --script Test_Model_Shell_Sub_Parts_Tree.py -g No -x Yes -w <dir>
#
#Expected process exit code 0.

from System import Array, String, Object, Byte
from System.Drawing import Color
from System.Reflection import BindingFlags
from System.Windows.Forms import Application, MouseEventArgs, MouseButtons, Keys

FLAGS = BindingFlags.NonPublic | BindingFlags.Instance


def check(condition, message):
    if not condition:
        raise Exception("TEST FAILED: " + message)


def controller():
    form = [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]
    return form.GetType().GetField("_controller", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form)


def call(name, *args):
    instance = controller()
    methods = [method for method in instance.GetType().GetMethods()
               if method.Name == name and len(method.GetParameters()) == len(args)]
    check(len(methods) == 1, "the controller must have one public " + name)
    return methods[0].Invoke(instance, Array[Object](list(args)))


def names(*values):
    return Array[String](list(values))


def main_form():
    return [form for form in Application.OpenForms if form.GetType().Name == "FrmMain"][0]


def actor_visibilities():
    view = main_form().GetType().GetField("_vtk", FLAGS).GetValue(main_form())
    actors = view.GetType().GetField("_actors", FLAGS).GetValue(view)
    return dict((str(entry.Key), bool(entry.Value.VtkMaxActorVisible)) for entry in actors)


def click(actor_name):
    form = main_form()
    select = [method for method in form.GetType().GetMethods()
              if method.Name == "SelectBaseParts" and len(method.GetParameters()) == 3][0]
    select.Invoke(form, Array[Object]([MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0), getattr(Keys, "None"),
                                       names(actor_name)]))
    tree = form.GetType().GetField("_modelTree", FLAGS).GetValue(form)
    geometry_tree = tree.GetType().GetField("cltvGeometry", FLAGS).GetValue(tree)
    return [str(node.Text) for node in geometry_tree.SelectedNodes]


def main():
    parts = pmx.model.geometry.parts
    shells = [part for part in parts if part.part_type == "Shell" and part.get_face_data().count == 6]
    check(len(shells) == 1, "shell_end_chain.brep must hold a shell part of six faces")
    part = shells[0]
    face_ids = list(part.get_face_data().ids)
    selection = pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces', {part.id: [face_ids[0]]})
    parts.move_faces_to_sub_part(selection, "First")
    sub_parts = list(parts.get_shell_sub_part_names(part.name))
    check(len(sub_parts) == 2 and "First" in sub_parts, "the first move must make two sub-parts: " + str(sub_parts))
    other = [name for name in sub_parts if name != "First"][0]
    check(other.startswith("Sub_part-"), "the faces left must be the sub-part Sub_part-N: " + other)
    #
    model = controller().GetType().GetProperty("Model").GetValue(controller())
    geometry_part = model.Geometry.Parts[part.name]
    check(len(geometry_part.GetShellSubPart(other).FaceKeys) == 5, "the faces left must be five")
    #
    check(sorted(actor_visibilities()) == sorted(sub_parts),
          "every sub-part must be drawn as its own actor: " + str(sorted(actor_visibilities())))
    check(click("First") == [part.name], "the first click on a sub-part must select its part")
    check(click("First") == ["First"], "the second click on a sub-part must select the sub-part")
    check(click(other) == [other], "a click on another sub-part must select that sub-part")
    call("ClearAllSelection")
    #
    call("HideGeometryPartsCommand", names("First"))
    check(not geometry_part.GetShellSubPart("First").Visible and geometry_part.Visible,
          "hiding one sub-part must leave the part shown")
    check(actor_visibilities() == {"First": False, other: True}, "only the actor of the hidden sub-part must be hidden")
    call("HideGeometryPartsCommand", names(other))
    check(not geometry_part.Visible, "hiding every sub-part must hide the part")
    call("ShowGeometryPartsCommand", names("First"))
    check(geometry_part.Visible, "showing a sub-part must show the part")
    call("ShowGeometryPartsCommand", names(part.name))
    check(all(shell_sub_part.Visible for shell_sub_part in geometry_part.ShellSubParts),
          "showing the part must show all its sub-parts")
    check(actor_visibilities() == {"First": True, other: True}, "showing the part must show the actors of its sub-parts")
    show_only = main_form().GetType().GetMethod("ShowOnlyGeometryParts", FLAGS)
    show_only.Invoke(main_form(), Array[Object]([names("First")]))
    check(geometry_part.Visible and actor_visibilities() == {"First": True, other: False},
          "show only on a sub-part must hide the other sub-parts: " + str(actor_visibilities()))
    call("HideGeometryPartsCommand", names(part.name))
    show_only.Invoke(main_form(), Array[Object]([names(other)]))
    check(geometry_part.Visible and actor_visibilities() == {"First": False, other: True},
          "show only on a sub-part of a hidden part must show that sub-part alone: " + str(actor_visibilities()))
    show_only.Invoke(main_form(), Array[Object]([names(part.name)]))
    check(actor_visibilities() == {"First": True, other: True}, "show only on the part must show all its sub-parts")
    #
    call("SetColorForGeometryPartsCommand", names("First"), Color.Red)
    check(geometry_part.GetShellSubPart("First").Color.ToArgb() == Color.Red.ToArgb(),
          "the sub-part must take the color")
    call("SetTransparencyForGeometryPartsCommand", names("First"), Byte(100))
    check(geometry_part.GetShellSubPart("First").Color.A == 100 and geometry_part.GetShellSubPart(other).Color.A == 255,
          "the sub-part must take the transparency, and the other one keep its own")
    call("SetTransparencyForGeometryPartsCommand", names(part.name), Byte(255))
    check(all(shell_sub_part.Color.A == 255 for shell_sub_part in geometry_part.ShellSubParts),
          "the transparency of the part must be handed on to its sub-parts")
    #
    def faces_of(sub_part_name):
        current_part = model.Geometry.Parts[part.name]
        sub_part_names = list(current_part.GetShellSubPartNames())
        face_ids = list(parts[part.name].get_face_data().ids)
        return [face_ids[i] for i, sub_part_id in enumerate(current_part.GetFaceShellSubPartIds())
                if sub_part_id >= 0 and sub_part_names[sub_part_id] == sub_part_name]

    def delete_faces(face_ids):
        faces = pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces', {part.id: face_ids})
        parts.delete_cad_faces(faces)

    third = pmx.create.selection_by_ids('geometry', 'geometry_surfaces', 'surfaces', {part.id: faces_of(other)[:2]})
    parts.move_faces_to_sub_part(third, "Third")
    check(len(faces_of("Third")) == 2 and len(faces_of(other)) == 3, "two faces must move to the third sub-part")
    parts.merge_shell_sub_parts(part.name, [other, "Third"])
    check(sorted(parts.get_shell_sub_part_names(part.name)) == sorted(sub_parts) and len(faces_of(other)) == 5,
          "merging two sub-parts must leave the first of them with the faces of both: " +
          str(list(parts.get_shell_sub_part_names(part.name))))
    #
    delete_faces(faces_of(other)[-1:])
    check(sorted(parts.get_shell_sub_part_names(part.name)) == sorted(sub_parts),
          "deleting a face must leave the sub-parts: " + str(list(parts.get_shell_sub_part_names(part.name))))
    check(len(faces_of("First")) == 1 and len(faces_of(other)) == 4,
          "the faces left must stay in their sub-parts: " + str(faces_of("First")) + " " + str(faces_of(other)))
    call("RemoveGeometryPartsCommand", names("First"))
    sub_parts = list(parts.get_shell_sub_part_names(part.name))
    check(sub_parts == [] and parts[part.name].get_face_data().count == 4,
          "deleting a sub-part must delete its faces, and the one sub-part left must become the part: " + str(sub_parts))
    sub_parts = [part.name]
    #
    report = pmx.model.mesh.generate(part.name)
    check(report[part.name] == "", "meshing " + part.name + " reported: " + report[part.name])
    meshed = sorted(mesh_part.name for mesh_part in pmx.model.parts)
    check(meshed == sorted(sub_parts), "every sub-part must be one mesh part and the part none: " + str(meshed))
    print("TEST PASSED")


main()
