// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

using PrePoMax.Properties;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PrePoMax.Forms
{
    public partial class FrmSplash : Form
    {
        private Size _collapsedSize = new Size(600, 280);
        private Size _expandedSize = new Size(600, 420);
        private bool _topMostWhileApplicationIsInForeground;
        private volatile bool _closeRequested;
        //
        // The startup splash stays above the main form, which is shown beneath it on another thread, but it must not
        // stay above an application the user has switched to meanwhile
        public bool TopMostWhileApplicationIsInForeground
        {
            get { return _topMostWhileApplicationIsInForeground; }
            set { _topMostWhileApplicationIsInForeground = value; }
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_closeRequested) Close();
        }
        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (_topMostWhileApplicationIsInForeground) TopMost = true;
        }
        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // The foreground window is known only after the activation change is completed
            if (_topMostWhileApplicationIsInForeground && IsHandleCreated) BeginInvoke((MethodInvoker)LeaveTopMost);
        }
        private void LeaveTopMost()
        {
            if (IsDisposed || !IsHandleCreated) return;
            //
            IntPtr foregroundWindow = ForegroundWindowTools.GetForegroundWindowOfAnotherApplication();
            if (foregroundWindow == IntPtr.Zero) return;
            // Leaving the top most band places the window above all other windows, so it is moved behind the active one
            TopMost = false;
            ForegroundWindowTools.PlaceBehind(Handle, foregroundWindow);
        }
        // The splash is shown on a thread of its own, so it may be asked to close before its window exists
        public void CloseThreadSafe()
        {
            _closeRequested = true;
            try
            {
                if (IsHandleCreated) BeginInvoke((MethodInvoker)Close);
            }
            catch (InvalidOperationException)
            {
                // Already closed
            }
        }
        public FrmSplash()
        {
            InitializeComponent();
            //
            ShowHelp = false;
            labProgramName.Text = Globals.WindowTitle;
            // The text names Windows, which the ports for other systems leave out
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) lHelp.Text = lHelp.Text.Replace(" on Windows platform", "");
            // Select the image
            Random rand = new Random(DateTime.Now.Millisecond);
            int splashId = rand.Next(2) + 1;
            //
            if (splashId == 1) BackgroundImage = Resources.Splash_01;
            else if (splashId == 2) BackgroundImage = Resources.Splash_02;
        }
        public bool ShowHelp
        {
            set
            {
                llHomePage.Visible = value;
                llClose.Visible = value;
                //progressBar.Visible = !value;
                if (value) progressBar.Style = ProgressBarStyle.Continuous;
                else progressBar.Style = ProgressBarStyle.Marquee;
                //
                Size size;
                if (value) size = _expandedSize;
                else size = _collapsedSize;
                //
                this.MinimumSize = size;
                this.MaximumSize = size;
            }
        }
        public void Close(int milliseconds)
        {
            System.Threading.Thread.Sleep(milliseconds);
            this.Close();
        }
        private void llClose_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            this.Close();
        }
        private void llHomePage_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            CaeGlobals.Tools.OpenInShell(Globals.HomePage);
        }

        private void llKimm_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            CaeGlobals.Tools.OpenInShell("https://www.kimm.re.kr/eng");
        }

        private void llSmartDo_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            CaeGlobals.Tools.OpenInShell("https://www.smartdo.co/");
        }

        private void llCapgemini_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            CaeGlobals.Tools.OpenInShell("https://www.capgemini.com/");
        }
    }
}

