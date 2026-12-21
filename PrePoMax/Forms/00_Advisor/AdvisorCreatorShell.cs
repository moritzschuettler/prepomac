// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://gitlab.com/MatejB/PrePoMax
//
// The shell meshing advisor: the way from an imported solid to a quadrilateral shell mesh, step by step. Every link
// runs the menu item it names, so the advisor does nothing the menus do not.
using CaeGlobals;
using System;
using System.Windows.Forms;
using UserControls;

namespace PrePoMax
{
    public static class AdvisorCreatorShell
    {
        // Methods
        public static AdvisorPanel CreatePanel(FrmMain frmMain)
        {
            AdvisorPanel advisorControl = new AdvisorPanel(frmMain.tsmiAdvisorShell_Click, frmMain.ModelTree_ViewEvent);
            advisorControl.AddPage(Introduction());
            advisorControl.AddPage(ImportGeometry(frmMain));
            advisorControl.AddPage(CleanTheSolid(frmMain));
            advisorControl.AddPage(MakeTheShell(frmMain));
            advisorControl.AddPage(PartitionTheFaces(frmMain));
            advisorControl.AddPage(MeshTheShell(frmMain));
            advisorControl.AddPage(ExportTheSkin(frmMain));
            advisorControl.AddPage(SkinOfAComplexPart(frmMain));
            advisorControl.AddPage(LayupAndAnalysis(frmMain));
            advisorControl.AddPage(Continue(frmMain));
            //
            ViewType viewType;
            if (frmMain.GetCurrentView() == ViewGeometryModelResults.Geometry) viewType = ViewType.Geometry;
            else if (frmMain.GetCurrentView() == ViewGeometryModelResults.Model) viewType = ViewType.Model;
            else if (frmMain.GetCurrentView() == ViewGeometryModelResults.Results) viewType = ViewType.Results;
            else throw new NotSupportedException();
            //
            advisorControl.PrepareControls(viewType);
            //
            return advisorControl;
        }
        //
        private static PanelPage Introduction()
        {
            PanelPage page = NewPage("shell_introduction", "Introduction");
            AddLabel(page, "This advisor leads from an imported solid part to a shell mesh of quadrilateral elements.",
                     "A thin walled part - a tube, a frame, a sheet metal part - is meshed best as a shell: far fewer " +
                     "elements than a solid mesh and a better answer in bending.",
                     "The steps are: import, clean the solid, make the shell, partition its faces and mesh; for a part with " +
                     "many small faces the skin pages replace the partitioning. Every link " +
                     "opens the command of the menu it names; Edit - Edit History takes a step back.",
                     "Select Next to continue.");
            return page;
        }
        private static PanelPage ImportGeometry(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_import_geometry", "Import Geometry");
            AddLabel(page, "Import the part as a .stp/.step file. A large part takes some seconds; the output window at " +
                     "the bottom reports what is done.");
            AddLink(page, "1 Import geometry", frmMain.tsmiImportFile_Click);
            AddLabel(page, "A warning sign on a part in the tree means that the part has free edges: its surface is not " +
                     "closed everywhere. Analyze shows them, Repair closes small gaps.");
            AddLink(page, "2 Analyze the geometry", Menu(frmMain, "Geometry", "Analyze"));
            AddLink(page, "3 Repair the CAD part", Menu(frmMain, "Geometry", "CAD Part", "Repair"));
            return page;
        }
        private static PanelPage CleanTheSolid(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_clean_solid", "Clean the Solid");
            AddLabel(page, "Small features cost many small elements and seldom change the answer. Remove them while the " +
                     "part is still a solid.",
                     "A part made of several bodies is joined into one body first. A part with one body needs " +
                     "nothing here, and the link does nothing.");
            AddLink(page, "1 Fuse bodies", Menu(frmMain, "Geometry", "Fuse Bodies"));
            AddLabel(page, "Defeature closes holes, fillets and pockets. Select every face of the feature: a blind hole " +
                     "needs its bottom as well as its wall. Hold Shift to add a face; a click without Shift starts the " +
                     "selection again.");
            AddLink(page, "2 Defeature the solid", Menu(frmMain, "Geometry", "CAD Part", "Defeature Solid"));
            return page;
        }
        private static PanelPage MakeTheShell(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_make_shell", "Make the Shell");
            AddLabel(page, "The solid becomes a shell made of its faces.");
            AddLink(page, "1 Convert solid to shell", Menu(frmMain, "Geometry", "CAD Part", "Convert Solid to Shell"));
            AddLabel(page, "An imported part often has very short edges and sliver faces. Repair with a tolerance of " +
                     "about 0.5 mm removes them. A much larger tolerance damages the part: the mesher then no longer " +
                     "finds closed faces.");
            AddLink(page, "2 Repair the shell", Menu(frmMain, "Geometry", "CAD Part", "Repair"));
            AddLabel(page, "Keep one side of every wall and delete the other side and the faces across the thickness, so " +
                     "that one layer of faces remains.");
            AddLink(page, "3 Delete faces", Menu(frmMain, "Geometry", "CAD Part", "Delete Faces"));
            AddLabel(page, "Fuse faces joins neighbouring faces that lie on one surface - two pieces of one plane or " +
                     "of one cylinder - into one face and so removes the line between them. A line between faces on " +
                     "different surfaces stays in the part; the mesh is laid across it later, with Merge faces on " +
                     "the page Mesh the Shell.");
            AddLink(page, "4 Fuse faces", Menu(frmMain, "Geometry", "CAD Part", "Fuse Faces"));
            return page;
        }
        private static PanelPage PartitionTheFaces(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_partition", "Partition the Faces");
            AddLabel(page, "A regular mesh of quadrilaterals needs faces with three or four sides. Split face draws a " +
                     "new line across a face between two points and so cuts a face of any shape into such faces.");
            AddLink(page, "1 Split a face", Menu(frmMain, "Geometry", "CAD Part", "Split Face"));
            AddLabel(page, "A tube is one face that closes on itself. Split periodic faces cuts it lengthwise into " +
                     "faces with four sides.");
            AddLink(page, "2 Split periodic faces", Menu(frmMain, "Geometry", "CAD Part", "Split Periodic Faces"));
            return page;
        }
        private static PanelPage MeshTheShell(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_mesh", "Mesh the Shell");
            AddLabel(page, "Create two mesh setup items for the part. The first is of the type meshing parameters: " +
                     "set the element sizes and set Elements per curvature to 0.1. The default refines the mesh on every " +
                     "small curved face, and on a part with many small faces the meshers then fail with the message " +
                     "'Unable to recover the edge'.",
                     "The second is of the type shell gmsh. For quadrilaterals set the recombine algorithm to Blossom. " +
                     "The transfinite options lay a regular grid on faces with three or four sides; on a part with " +
                     "many irregular faces switch all three off, otherwise the mesh is made of triangles or fails.",
                     "Merge faces in the same item meshes the faces that join smoothly as one surface: the lines " +
                     "between them carry no nodes any more, and a sliver face no longer becomes sliver elements. The " +
                     "merge angle decides which lines stay - a line where the faces meet at a larger angle is kept.");
            AddLink(page, "1 Create a mesh setup item", Menu(frmMain, "Mesh", "Mesh Setup Item", "Create"));
            AddLabel(page, "A single edge takes a size of its own: create one more mesh setup item of the type local " +
                     "mesh size, select the edge and enter a number of elements or an element size. The element size " +
                     "must not be smaller than the minimum size of the meshing parameters. Such an edge is kept by " +
                     "Merge faces.",
                     "The preview shows the mesh on the part before it is created; run it again after every change.");
            AddLink(page, "2 Preview the edge mesh", Menu(frmMain, "Mesh", "Preview Edge Mesh"));
            AddLink(page, "3 Create the mesh", frmMain.tsmiCreateMesh_Click);
            AddLabel(page, "Without Merge faces every line of the part is kept by the mesh. Where two lines lie closer " +
                     "together than the shell is thick, the elements between them are slivers and the solver stops " +
                     "with 'nonpositive jacobian'. Merge faces removes most of them; the next two pages show another " +
                     "way around the lines, by a mesh of the skin.");
            return page;
        }
        private static PanelPage ExportTheSkin(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_export_skin", "Export the Skin");
            page.AssociatedView = ViewType.Model;
            AddLabel(page, "A mesh without slivers needs nothing more: select Layup and Analysis in the contents.",
                     "A part with hundreds of small faces is meshed more reliably without its CAD lines. The shell is " +
                     "turned into a skin of triangles, and the skin gets new lines only where it has a real edge.",
                     "For this the mesh has to be made of linear triangles: recombine algorithm None in the shell " +
                     "gmsh item and second order off in the meshing parameters. Export it as a .stl file - choose " +
                     "the file format in the dialog - and import the file again. It comes as a new geometry part; " +
                     "hide the CAD parts.");
            AddLink(page, "1 Export the mesh as .stl", Menu(frmMain, "File", "Export", "Mesh"));
            AddLink(page, "2 Import the .stl file", frmMain.tsmiImportFile_Click);
            return page;
        }
        private static PanelPage SkinOfAComplexPart(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_skin", "Skin of a Complex Part");
            AddLabel(page, "The imported skin has lines only where it has an edge. Find model edges by angle draws " +
                     "them again with another angle; 30 degrees is a good start.");
            AddLink(page, "1 Find model edges by angle", Menu(frmMain, "Geometry", "Stl Part", "Find Model Edges by Angle"));
            AddLabel(page, "Delete the faces that are smaller than about 1 mm2: they are the rest of small features and " +
                     "the source of sliver elements. A closed skin counts as a solid; deleting a face makes it a shell.");
            AddLink(page, "2 Delete part faces", Menu(frmMain, "Geometry", "Stl Part", "Delete Part Faces"));
            AddLabel(page, "Mesh the skin with a mesh setup item of the type shell MMG and meshing parameters with " +
                     "second order on. The mesh is made of triangles.");
            AddLink(page, "3 Create a mesh setup item", Menu(frmMain, "Mesh", "Mesh Setup Item", "Create"));
            AddLink(page, "4 Create the mesh", frmMain.tsmiCreateMesh_Click);
            return page;
        }
        private static PanelPage LayupAndAnalysis(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_layup", "Layup and Analysis");
            page.AssociatedView = ViewType.Model;
            AddLabel(page, "A laminate is a section of the type Composite Shell Section: one row for every layer with its " +
                     "thickness, material and angle. It needs the element types S6 and S8R and a material " +
                     "orientation, which gives the direction of the angle 0.");
            AddLink(page, "1 Create a section", Menu(frmMain, "Property", "Section", "Create"));
            AddLink(page, "2 Create a material orientation", Menu(frmMain, "Property", "Material Orientation", "Create"));
            AddLabel(page, "If the solver stops with 'nonpositive jacobian', it names the elements. Put these elements " +
                     "into an element set by their ids, convert the set to a part and delete that part. A few " +
                     "elements out of thousands leave pinholes that do not change the answer away from them.");
            AddLink(page, "3 Create an element set", Menu(frmMain, "Model", "Element set", "Create"));
            AddLink(page, "4 Convert the element set to a part", Menu(frmMain, "Model", "Element set", "Convert to Part"));
            AddLink(page, "5 Delete the part", Menu(frmMain, "Model", "Part", "Delete"));
            return page;
        }
        private static PanelPage Continue(FrmMain frmMain)
        {
            PanelPage page = NewPage("shell_continue", "Continue");
            page.AssociatedView = ViewType.Model;
            AddLabel(page, "The shell needs a material and a shell section with its thickness, then supports, loads and " +
                     "an analysis. The advisor leads through these steps.");
            AddLink(page, "1 Open the advisor", frmMain.tsmiAdvisor_Click);
            return page;
        }
        //
        private static PanelPage NewPage(string id, string title)
        {
            PanelPage page = new PanelPage();
            page.Id = id;
            page.Title = title;
            page.AssociatedView = ViewType.Geometry;
            return page;
        }
        private static void AddLabel(PanelPage page, params string[] paragraphs)
        {
            PanelItemLabel label = new PanelItemLabel();
            label.Text = string.Join("\n\n", paragraphs);
            page.Items.Add(label);
        }
        private static void AddLink(PanelPage page, string text, Action<object, EventArgs> action)
        {
            PanelItemLinkLabel link = new PanelItemLinkLabel();
            link.Text = text;
            link.AddAction(action);
            link.IndentLevel = 0;
            page.Items.Add(link);
        }
        // The click of the menu item with these texts, as the user makes it: its menu is brought up to date first, and
        // an item that is not available says so instead of doing nothing
        private static Action<object, EventArgs> Menu(FrmMain frmMain, params string[] path)
        {
            return (sender, e) =>
            {
                ToolStripItemCollection items = frmMain.MainMenuStrip.Items;
                ToolStripMenuItem item = null;
                foreach (string text in path)
                {
                    item = null;
                    foreach (ToolStripItem candidate in items)
                    {
                        if (candidate is ToolStripMenuItem menuItem && menuItem.Text.Replace("&", "").TrimEnd('.', ' ') == text)
                        {
                            item = menuItem;
                            break;
                        }
                    }
                    if (item == null) break;
                    items = item.DropDownItems;
                }
                string name = string.Join(" - ", path);
                if (item == null) MessageBoxes.ShowError("The menu item " + name + " was not found.");
                else if (!item.Enabled)
                    MessageBoxes.ShowWarning(name + " is not available now. It needs a geometry part of the kind it " +
                                             "works on, and no other command may be open.");
                else item.PerformClick();
            };
        }
    }
}
