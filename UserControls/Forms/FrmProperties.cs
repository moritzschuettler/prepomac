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
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;
using CaeGlobals;
using System.Diagnostics;
using AutocompleteMenuNS;

namespace UserControls
{
    public partial class FrmProperties : PrePoMaxChildForm
    {
        // Variables                                                                                                                
        protected Action _controller_SelectionClear;
        protected string _stepName;
        protected bool _hideOnClose;
        protected bool _addNew;
        protected bool _closing;


        // Properties                                                                                                               
        public Action SelectionClear { get { return _controller_SelectionClear; } set { _controller_SelectionClear = value; } }


        // Constructors                                                                                                             
        public FrmProperties()
            : this(2.0)
        {
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="labelRatio">Larger value means wider second column. Default = 2.0</param>
        public FrmProperties(double labelRatio)
        {
            InitializeComponent();
            //
            _controller_SelectionClear = null;
            _hideOnClose = true;
            _addNew = true;
            //
            propertyGrid.SetLabelColumnWidth(labelRatio);
            propertyGrid.SetSelectFirstProperty();
        }


        // Event handlers                                                                                                           
        private void propertyGrid_PropertyValueChanged(object s, PropertyValueChangedEventArgs e)
        {
            try
            {
                if (propertyGrid.SelectedGridItem.Value != null) OnPropertyGridPropertyValueChanged();
            }
            catch (Exception ex)
            {
                ExceptionTools.Show(this, ex);
            }
        }
        protected void propertyGrid_SelectedGridItemChanged(object sender, SelectedGridItemChangedEventArgs e)
        {
            try
            {
                OnPropertyGridSelectedGridItemChanged();
            }
            catch (Exception ex)
            {
                ExceptionTools.Show(this, ex);
            }
        }
        private void FrmProperties_VisibleChanged(object sender, EventArgs e)
        {
            if (!Visible) HideOrClose();
        }
        private async void btnOK_Click(object sender, EventArgs e)
        {
            try
            {
                await OnApplyAsync(false);
                //
                if (_hideOnClose) HideOrClose();
                else Close();
            }
            catch (Exception ex)
            {
                if (ex is CaeException && ex.Message == "BreakOnApply") return;
                else ExceptionTools.Show(this, ex);
            }
        }
        private async void btnOKAddNew_Click(object sender, EventArgs e)
        {
            try
            {
                await OnApplyAsync(true);
                //
                if (_addNew) PrepareForm(_stepName, null);
            }
            catch (Exception ex)
            {
                if (ex is CaeException && ex.Message == "BreakOnApply") return;
                else ExceptionTools.Show(this, ex);
            }
        }
        protected virtual void btnCancel_Click(object sender, EventArgs e)
        {
            try
            {
                HideOrClose();
            }
            catch (Exception ex)
            {
                ExceptionTools.Show(this, ex);
            }
        }
        private void FrmProperties_FormClosing(object sender, FormClosingEventArgs e)
        {
            try
            {
                if (_hideOnClose && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    //
                    OnHideOrClose();
                }
            }
            catch (Exception ex)
            {
                ExceptionTools.Show(this, ex);
            }
        }
        private void FrmProperties_EnabledChanged(object sender, EventArgs e)
        {
            try
            {
                OnEnabledChanged();
            }
            catch (Exception ex)
            {
                ExceptionTools.Show(this, ex);
            }
        }


        // Methods                                                                                                                  
        public virtual bool PrepareForm(string stepName, string itemToEditName)
        {
            _closing = false;
            return OnPrepareForm(stepName, itemToEditName);
        }
        //
        private void HideOrClose()
        {
            _closing = true;
            OnHideOrClose();
        }
        protected virtual void OnHideOrClose()
        {
            _controller_SelectionClear?.Invoke();
            if (_hideOnClose)
            {
                this.Enabled = true;    // if Esc key is pressed during selection the form is not enabled
                Hide();
            }
            else Close();
        }
        protected virtual bool OnPrepareForm(string stepName, string itemToEditName) { return true; }
        protected virtual void OnPropertyGridPropertyValueChanged()
        {
            propertyGrid.Refresh();
            _propertyItemChanged = true;
        }
        protected virtual void OnPropertyGridSelectedGridItemChanged()
        {
        }
        protected virtual void OnEnabledChanged() { }
        protected virtual void OnApply(bool onOkAddNew) { }
        // A dialog whose operation runs long enough to show progress runs it without holding the user
        // interface thread; the dialog is closed or prepared again only once the operation has finished
        protected virtual Task OnApplyAsync(bool onOkAddNew)
        {
            OnApply(onOkAddNew);
            return Task.FromResult(true);
        }
        //
        public static void CheckName(string nameToEdit, string newName, ICollection<string> existingNames, string messageName)
        {
            // Named to existing name
            if ((nameToEdit == null && existingNames.Contains(newName, StringComparer.OrdinalIgnoreCase)) ||
            // Renamed to existing name
            ((nameToEdit != null && newName.ToLower() != nameToEdit.ToLower()) &&
             newName != nameToEdit && existingNames.Contains(newName, StringComparer.OrdinalIgnoreCase)))
            // Exception
            throw new CaeException("The selected "+ messageName + " name already exists. " +
                "Uppercase and lowercase letters are regarded as equal.");
        }
        // A node set, an element set and a surface that already has a reserved name keeps it
        public static void CheckRegionName(string nameToEdit, string newName, ICollection<string> existingNames,
                                           string messageName)
        {
            if (newName != nameToEdit)
            {
                string error = CaeMesh.FeMesh.GetReservedNameError(newName);
                if (error != null) throw new CaeException(error);
            }
            //
            CheckName(nameToEdit, newName, existingNames, messageName);
        }
    }
}
