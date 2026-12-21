// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;
using UserControls.Properties;
using System.Resources;
using AutocompleteMenuNS;
using CaeGlobals;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace UserControls
{
    // http://kiwigis.blogspot.si/2009/05/adding-tab-key-support-to-propertygrid.html
    public class TabEnabledPropertyGrid : PropertyGrid
    {
        // Variables                                                                                                                
        [DllImport("user32.dll")]
        private static extern short GetKeyState(int virtualKey);
        //
        private AutocompleteMenu autocompleteMenu;
        private TextBox _editControl;
        private bool _tabInitialized;
        private bool _readOnly;
        private bool _selectFirstProperty;
        private bool _selectFirstCategory;
        private bool _focusOnSelectedObjectChanged;
        private bool _refreshingRows;
        private bool _selectionChangedWhileRefreshingRows;
        private PropertyGridMissingValuePainter _missingValuePainter;


        // Variables                                                                                                                
        public bool ReadOnly { get { return _readOnly; } set { _readOnly = value; } }
        public bool FocusOnSelectedObjectChanged
        {
            get { return _focusOnSelectedObjectChanged; }
            set { _focusOnSelectedObjectChanged = value; }
        }


        // Constructors                                                                                                             
        public TabEnabledPropertyGrid() : base()
        {
            InitializeComponent();
            //
            this.LineColor = SystemColors.Control;
            this.DisabledItemForeColor = Color.FromArgb(80, 80, 80);
            //
            _tabInitialized = false;
            _readOnly = false;
            //
            SetSelectFirstProperty();
            _focusOnSelectedObjectChanged = true;
            //
            BuildAutocompleteMenu(new string[0]);
            //
            _missingValuePainter = new PropertyGridMissingValuePainter(this);
        }
        private void InitializeComponent()
        {
            this.autocompleteMenu = new AutocompleteMenu();
            this.SuspendLayout();
            // 
            // autocompleteMenu
            // 
            this.autocompleteMenu.AllowsTabKey = true;
            this.autocompleteMenu.Font = new Font("Segoe UI", 9F);
            this.autocompleteMenu.ImageList = null;
            this.autocompleteMenu.Items = new string[0];
            this.autocompleteMenu.MaximumSize = new Size(600, 200);
            this.autocompleteMenu.MinFragmentLength = 1;
            this.autocompleteMenu.SearchPattern = "[\\w\\.\\-]+";
            this.autocompleteMenu.TargetControlWrapper = null;
            this.ResumeLayout(false);
        }
       
        
        // Event handlers                                                                                                           
        private void Form_KeyDown(object sender, KeyEventArgs e)
        {
            if (!this.ContainsFocus) return;
            if (autocompleteMenu.Visible)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Tab || e.KeyCode == Keys.Escape)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                //
                if (e.KeyCode == Keys.Enter) autocompleteMenu.ProcessKey((char)Keys.Return, Keys.None);
                else if (e.KeyCode == Keys.Tab) autocompleteMenu.ProcessKey((char)Keys.Tab, Keys.None);
                else if (e.KeyCode == Keys.Escape) autocompleteMenu.ProcessKey((char)Keys.Escape, Keys.None);
                //
                return;
            }
            // Handle tab key of the property grid
            if (e.KeyCode == Keys.Tab && !e.Shift)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                // Get selected grid item
                GridItem gridItem = this.SelectedGridItem;
                if (gridItem == null) { return; }
                // Create a collection all visible child grid items in property grid
                List<GridItem> gridItems = GetVisibleGridItems();
                // Get position of selected grid item in collection
                int index = gridItems.IndexOf(gridItem);
                int nextIndex = index + 1;
                if (nextIndex >= gridItems.Count)
                {
                    e.Handled = false;
                    e.SuppressKeyPress = false;
                    return;
                }
                // Select next grid item in collection
                this.SelectedGridItem = gridItems[nextIndex];
                SendKeys.Send("{Tab}");
            }
            
        }
        private void FindItems(GridItem item, List<GridItem> gridItems)
        {
            switch (item.GridItemType)
            {
                case GridItemType.Root:
                case GridItemType.Category:
                    foreach (GridItem i in item.GridItems)
                    {
                        this.FindItems(i, gridItems);
                    }
                    break;
                case GridItemType.Property:
                    gridItems.Add(item);
                    if (item.Expanded)
                    {
                        foreach (GridItem i in item.GridItems)
                        {
                            this.FindItems(i, gridItems);
                        }
                    }
                    break;
                case GridItemType.ArrayValue:
                    break;
            }
        }
        // Autocomplete menu
        private void AttachAutocompleteToInternalTextBox()
        {
            TextBox editTextBox = FindPropertyGridTextBox();
            if (editTextBox != null)
            {
                // Add autocompleteMenu to edit control
                _editControl = editTextBox;
                _editControl.TextChanged += EditControl_TextChanged;
                _editControl.PreviewKeyDown += EditControl_PreviewKeyDown;
                autocompleteMenu.SetAutocompleteMenu(editTextBox, autocompleteMenu);
            }
        }
        private void DetachAutocompleteFromInternalTextBox()
        {
            if (_editControl != null)
            {
                // Remove autocompleteMenu from edit control
                autocompleteMenu.TargetControlWrapper = null;
                autocompleteMenu.SetAutocompleteMenu(_editControl, null);
                _editControl.TextChanged -= EditControl_TextChanged;
                _editControl.PreviewKeyDown -= EditControl_PreviewKeyDown;
                _editControl = null;
            }
        }
        private TextBox FindPropertyGridTextBox()
        {
            foreach (Control control in Controls)
            {
                if (control.GetType().Name == "PropertyGridView")
                {
                    foreach (Control subControl in control.Controls)
                    {
                        if (subControl is TextBox tb && tb.Visible && !tb.ReadOnly)
                            return tb;
                    }
                }
            }
            return null;
        }
        private void EditControl_TextChanged(object sender, EventArgs e)
        {
            autocompleteMenu.Enabled = _editControl != null && _editControl.Text.Trim().Length > 0 &&
                                       _editControl.Text.Trim()[0] == '=';
        }
        private void EditControl_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            // Must be active to forward these keys to 
            if (autocompleteMenu.Visible)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Tab || e.KeyCode == Keys.Escape)
                    e.IsInputKey = true;
            }
        }



        // Overrides                                                                                                                
        protected override void OnSelectedObjectsChanged(EventArgs e)
        {
            base.OnSelectedObjectsChanged(e);
            // Site
            if (Site == null) Site = new MySite(this);
            // For the Tab key to work set the key event handlers
            Control parent = this.Parent;
            while (!_tabInitialized && parent != null)
            {
                if (parent is Form frm)
                {
                    // Set this property to intercept all events
                    frm.KeyPreview = true;
                    // Listen for keydown event
                    frm.KeyDown += new KeyEventHandler(this.Form_KeyDown);
                    //
                    _tabInitialized = true;
                }
                //
                parent = parent.Parent;
            }
            //
            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke(new Action(() => { SelectFirstItem(); }));
            }
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            //
            if (SelectedObject != null && !IsDisposed)
            {
                BeginInvoke(new Action(() => { SelectFirstItem(); }));
            }
        }
        protected override void OnGotFocus(EventArgs e)
        {
            //System.Diagnostics.Debug.WriteLine(DateTime.Now.Millisecond + " OnGotFocus");
            //// Get selected griditem
            //GridItem gridItem = this.SelectedGridItem;
            //if (gridItem == null) { return; }

            //// Create a collection all visible child griditems in propertygrid
            //GridItem root = gridItem;
            //while (root.GridItemType != GridItemType.Root)
            //{
            //    root = root.Parent;
            //}
            //List<GridItem> gridItems = new List<GridItem>();
            //this.FindItems(root, gridItems);

            ////this.SelectedGridItem = gridItems[0];
            //this.SelectedGridItem = gridItem;

            ////SendKeys.Send("{Tab}");

            base.OnGotFocus(e);
        }
        // Tabbing into the grid from the buttons enters it at its first row, and tabbing back at its last
        protected override void OnEnter(EventArgs e)
        {
            List<GridItem> gridItems = GetVisibleGridItems();
            if (gridItems.Count > 0)
            {
                if (!_readOnly && IsTabKeyDown())
                {
                    if ((ModifierKeys & Keys.Shift) != 0) SelectedGridItem = gridItems[gridItems.Count - 1];
                    else SelectedGridItem = gridItems[0];
                    //
                    BeginInvoke(new Action(FocusSelectedGridItemValue));
                }
                else if (gridItems[0].Expanded) SelectedGridItem = gridItems[0];
            }
            //
            base.OnEnter(e);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Tab | Keys.Shift) && !_readOnly && !autocompleteMenu.Visible &&
                SelectPreviousGridItem()) return true;
            //
            return base.ProcessCmdKey(ref msg, keyData);
        }
        // The grid finds the selected row again by its label, which repeats in the categories of the
        // coordinates of two points, so the row is found by the names of its properties instead. The rows are
        // rebuilt without painting and without reporting the row found by its label, so that row never shows
        public override void Refresh()
        {
            GridItem selectedGridItem = SelectedGridItem;
            string selectedPath = GetGridItemPath(selectedGridItem);
            MethodInfo refreshRows = typeof(PropertyGrid).GetMethod("Refresh",
                                                                    BindingFlags.Instance | BindingFlags.NonPublic,
                                                                    null, new Type[] { typeof(bool) }, null);
            if (selectedPath == null || refreshRows == null || _readOnly)
            {
                base.Refresh();
                return;
            }
            //
            try
            {
                _refreshingRows = true;
                _selectionChangedWhileRefreshingRows = false;
                refreshRows.Invoke(this, new object[] { true });
                //
                if (GetGridItemPath(SelectedGridItem) != selectedPath)
                {
                    GridItem root = GetRootGridItem();
                    GridItem gridItem = root == null ? null : FindGridItem(root, selectedPath);
                    if (gridItem != null) SelectedGridItem = gridItem;
                }
            }
            finally
            {
                _refreshingRows = false;
            }
            //
            if (_selectionChangedWhileRefreshingRows)
                OnSelectedGridItemChanged(new SelectedGridItemChangedEventArgs(selectedGridItem, SelectedGridItem));
            //
            Invalidate(true);
            Update();
        }
        protected override void OnSelectedGridItemChanged(SelectedGridItemChangedEventArgs e)
        {
            if (_refreshingRows)
            {
                _selectionChangedWhileRefreshingRows = true;
                return;
            }
            //
            if (_readOnly)
            {
                if (e.NewSelection?.GridItemType == GridItemType.Property)
                {
                    GridItem item = e.NewSelection;

                    while (item.Parent != null)
                    {
                        if (item.Parent.GridItemType == GridItemType.Category)
                        {
                            this.SelectedGridItem = item.Parent;
                            return;
                        }

                        item = item.Parent;
                    }
                }
            }
            else
            {
                base.OnSelectedGridItemChanged(e);
            }

            if (IsDisposed || Disposing)
                return;

            if (!IsHandleCreated)
                return;

            this.BeginInvoke(new Action(DetachAutocompleteFromInternalTextBox));
            this.BeginInvoke(new Action(AttachAutocompleteToInternalTextBox));
        }
        
        
        // Methods                                                                                                                  
        public void SetLabelColumnWidth(double labelRatio)
        {
            // get the grid view

            Control view = (Control)typeof(PropertyGrid).GetField("gridView", BindingFlags.Instance | BindingFlags.NonPublic).GetValue((PropertyGrid)this);
            //Control view = (Control)typeof(PropertyGrid).GetField("gridView", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(grid);

            // set label width
            //FieldInfo fi = view.GetType().GetField("labelWidth", BindingFlags.Instance | BindingFlags.NonPublic);
            //fi.SetValue(view, width);

            FieldInfo fi2 = view.GetType().GetField("labelRatio");
            fi2.SetValue(view, labelRatio);

            // refresh
            view.Invalidate();
        }
        public void SetSelectFirstByDefault()
        {
            _selectFirstProperty = false;
            _selectFirstCategory = false;
        }
        public void SetSelectFirstProperty()
        {
            _selectFirstProperty = true;
            _selectFirstCategory = false;
        }
        public void SetSelectFirstCategory()
        {
            _selectFirstProperty = false;
            _selectFirstCategory = true;
        }
        private void SelectFirstItem()
        {
            if (_selectFirstProperty) SelectFirstVisibleProperty();
            else if (_selectFirstCategory) SelectFirstVisibleCategory();
            //
            if (_focusOnSelectedObjectChanged) this.Focus();
        }
        // The grid keeps the selected item when the selected object changes and restores it by its label, so
        // the selection can be a category as well as a property and the root is found by walking up to it.
        // Taking the parent of the parent finds nothing for a selected category, and the first item is then
        // never selected, leaving the grid scrolled to wherever the restored selection is
        private GridItem GetRootGridItem()
        {
            GridItem item = SelectedGridItem;
            while (item != null && item.GridItemType != GridItemType.Root) item = item.Parent;
            return item;
        }
        private List<GridItem> GetVisibleGridItems()
        {
            List<GridItem> gridItems = new List<GridItem>();
            GridItem root = GetRootGridItem();
            if (root != null) FindItems(root, gridItems);
            return gridItems;
        }
        private bool SelectPreviousGridItem()
        {
            List<GridItem> gridItems = GetVisibleGridItems();
            int index = gridItems.IndexOf(SelectedGridItem);
            if (index <= 0) return false;
            //
            SelectedGridItem = gridItems[index - 1];
            FocusSelectedGridItemValue();
            return true;
        }
        private void FocusSelectedGridItemValue()
        {
            if (IsDisposed || !ContainsFocus) return;
            //
            Control gridView = GetGridView();
            MethodInfo tabSelection = gridView.GetType().GetMethod("TabSelection",
                                                                   BindingFlags.Instance | BindingFlags.Public |
                                                                   BindingFlags.NonPublic);
            tabSelection?.Invoke(gridView, null);
        }
        private Control GetGridView()
        {
            return (Control)typeof(PropertyGrid).GetField("gridView", BindingFlags.Instance | BindingFlags.NonPublic)
                                                .GetValue(this);
        }
        private static bool IsTabKeyDown()
        {
            return (GetKeyState((int)Keys.Tab) & 0x8000) != 0;
        }
        private static string GetGridItemPath(GridItem gridItem)
        {
            List<string> names = new List<string>();
            for (; gridItem != null && gridItem.GridItemType != GridItemType.Root; gridItem = gridItem.Parent)
                names.Add(gridItem.PropertyDescriptor != null ? gridItem.PropertyDescriptor.Name : gridItem.Label);
            if (names.Count == 0) return null;
            //
            names.Reverse();
            return string.Join("\n", names);
        }
        private static GridItem FindGridItem(GridItem parent, string path)
        {
            foreach (GridItem gridItem in parent.GridItems)
            {
                string gridItemPath = GetGridItemPath(gridItem);
                if (gridItemPath == path) return gridItem;
                if (path.StartsWith(gridItemPath + "\n"))
                {
                    GridItem found = FindGridItem(gridItem, path);
                    if (found != null) return found;
                }
            }
            return null;
        }
        public void SelectFirstVisibleProperty()
        {
            GridItem root = GetRootGridItem();
            if (root == null) return;
            //
            foreach (GridItem category in root.GridItems)
            {
                if (!category.Expanded) category.Expanded = true;
                //
                foreach (GridItem item in category.GridItems)
                {
                    SelectedGridItem = item;
                    return;
                }
            }
        }
        public void SelectFirstVisibleCategory()
        {
            GridItem root = GetRootGridItem();
            if (root == null) return;
            //
            foreach (GridItem category in root.GridItems)
            {
                SelectedGridItem = category;
                return;
            }
        }
        // Autocomplete menu
        public void BuildAutocompleteMenu(IEnumerable<string> items)
        {
            List<string> autoCompleteItems = new List<string>();
            var constants = MyNCalc.GetFunctionConstants();
            autoCompleteItems.AddRange(items);
            autoCompleteItems.AddRange(constants);
            autoCompleteItems.Sort();
            List<AutocompleteItem> acItems = new List<AutocompleteItem>();
            foreach (var item in autoCompleteItems) acItems.Add(new AutocompleteItem(item));
            //
            var snippets = MyNCalc.GetFunctionSnippets();
            foreach (var snippet in snippets) acItems.Add(new SnippetAutocompleteItem(snippet));
            // Set as autocomplete source
            autocompleteMenu.SetAutocompleteItems(acItems);
        }
    }
}
