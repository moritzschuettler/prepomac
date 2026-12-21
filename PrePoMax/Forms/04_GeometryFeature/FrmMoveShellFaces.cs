// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using CaeGlobals;
using CaeMesh;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PrePoMax.Forms
{
    class FrmMoveShellFaces : UserControls.FrmProperties, IFormBase, IFormItemSetDataParent, IFormHighlight
    {
        // Variables
        private ViewMoveShellFaces _viewMoveShellFaces;
        private Controller _controller;
        private string _newSubPartName;


        // Properties
        public GeometrySelection GeometrySelection
        {
            get { return _viewMoveShellFaces != null ? _viewMoveShellFaces.GetGeometrySelection() : null; }
        }


        // Constructors
        public FrmMoveShellFaces(Controller controller)
        {
            InitializeComponent();
            //
            _controller = controller;
            _viewMoveShellFaces = null;
            //
            SelectionClear = _controller.Selection.Clear;
        }
        private void InitializeComponent()
        {
            this.gbProperties.SuspendLayout();
            this.SuspendLayout();
            //
            // FrmMoveShellFaces
            //
            this.ClientSize = new System.Drawing.Size(334, 411);
            this.MinimumSize = new System.Drawing.Size(350, 350);
            this.Name = "FrmMoveShellFaces";
            this.Text = "Move Faces to Sub-Part";
            this.gbProperties.ResumeLayout(false);
            this.ResumeLayout(false);

        }


        // Overrides
        protected override void OnVisibleChanged(EventArgs e)
        {
            // The faces of a shell are picked from either side, so both sides of them are highlighted
            _controller.HighlightSelectionBothSides = Visible;
            if (Visible) ShowHideSelectionForm();   // accounts for minimizing/maximizing the main form
            else _controller.ClearAllSelection();
            //
            base.OnVisibleChanged(e);
        }
        protected override void OnApply(bool onOkAddNew)
        {
            GeometrySelection geometrySelection = GeometrySelection;
            if (geometrySelection == null || geometrySelection.GeometryIds == null ||
                geometrySelection.GeometryIds.Length == 0)
                throw new CaeException("No faces are selected.");
            //
            _controller.MoveShellFacesToSubPartCommand(geometrySelection.DeepClone(), _viewMoveShellFaces.SubPartName);
            // The next faces are picked anew, so the faces just moved are not moved again by mistake, and a new sub part
            // is suggested a name no part has
            geometrySelection.Clear();
            _newSubPartName = _controller.GetShellSubPartNameSuggestion();
            _viewMoveShellFaces.SubPartName = _newSubPartName;
            _viewMoveShellFaces.PopulateDropDownList(_controller.GetShellSubPartNamesOfFaces(null), _newSubPartName);
            _controller.ClearSelectionHistoryAndCallSelectionChanged();
            propertyGrid.Refresh();
            //
            if (!onOkAddNew)
            {
                DialogResult = DialogResult.OK;
                ItemSetDataEditor.SelectionForm.Hide();
            }
        }
        protected override void OnHideOrClose()
        {
            // Close the ItemSetSelectionForm
            ItemSetDataEditor.SelectionForm.Hide();
            _controller.HighlightSelectionBothSides = false;
            //
            base.OnHideOrClose();
        }
        protected override bool OnPrepareForm(string stepName, string itemToEditName)
        {
            DialogResult = DialogResult.None;
            //
            _propertyItemChanged = false;
            _viewMoveShellFaces = null;
            propertyGrid.SelectedObject = null;
            _controller.ClearAllSelection();
            //
            btnOkAddNew.Visible = true;
            _controller.HighlightSelectionBothSides = true;
            //
            _newSubPartName = _controller.GetShellSubPartNameSuggestion();
            _viewMoveShellFaces = new ViewMoveShellFaces(new GeometrySelection("Faces"), _newSubPartName);
            _viewMoveShellFaces.PopulateDropDownList(_controller.GetShellSubPartNamesOfFaces(null), _newSubPartName);
            propertyGrid.SelectedObject = _viewMoveShellFaces;
            //
            SetSelectItem();
            //
            ShowHideSelectionForm();
            //
            HighlightSelection();
            //
            return true;
        }


        // Methods
        private void ShowHideSelectionForm()
        {
            if (!Visible || this.Modal) ItemSetDataEditor.SelectionForm.Hide();
            else
            {
                ItemSetDataEditor.SelectionForm.ItemSetData =
                    new ItemSetData(GeometrySelection == null ? null : GeometrySelection.GeometryIds);
                ItemSetDataEditor.SelectionForm.ShowIfHidden(this.Owner);
            }
        }
        private void SetSelectItem()
        {
            _controller.SetSelectItemToGeometrySurface();
            _controller.Selection.MaxNumberOfGeometryIds = -1;
        }
        private void HighlightSelection()
        {
            try
            {
                if (_closing || GeometrySelection == null) return;
                //
                _controller.ClearSelectionHistory();
                //
                if (GeometrySelection.CreationData != null)
                {
                    _controller.Selection = GeometrySelection.CreationData.DeepCopy(true, false);
                    _controller.HighlightSelection();
                }
            }
            catch { }
        }
        //
        public void SelectionChanged(int[] ids)
        {
            if (GeometrySelection == null) return;
            //
            GeometrySelection.GeometryIds = ids;
            GeometrySelection.CreationData = _controller.Selection.DeepCopy(true, false);
            // The sub parts of the part the faces lie on can be picked, next to the suggested name of a new one
            string[] subPartNames = _controller.GetShellSubPartNamesOfFaces(ids);
            _viewMoveShellFaces.PopulateDropDownList(subPartNames, _newSubPartName);
            // A sub part of another part cannot take the faces
            if (ids != null && ids.Length > 0 && !subPartNames.Contains(_viewMoveShellFaces.SubPartName) &&
                _controller.GetShellSubPartNamesOfFaces(null).Contains(_viewMoveShellFaces.SubPartName))
                _viewMoveShellFaces.SubPartName = _newSubPartName;
            //
            propertyGrid.Refresh();
            //
            _propertyItemChanged = true;
        }

        // IFormHighlight
        public void Highlight()
        {
            if (!_closing) HighlightSelection();
        }

        // IFormItemSetDataParent
        public bool IsSelectionGeometryBased()
        {
            return true;
        }
        public bool IsGeometrySelectionIdBased()
        {
            bool defaultMode = _controller.Settings.Pre.GeometrySelectMode == GeometrySelectModeEnum.SelectId;
            //
            if (GeometrySelection != null && GeometrySelection.CreationData != null)
                return GeometrySelection.CreationData.IsGeometryIdBased(defaultMode);
            else return defaultMode;
        }
    }
}
