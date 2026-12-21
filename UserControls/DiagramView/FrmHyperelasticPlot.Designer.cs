// PrePoMax - Copyright (C) 2016-2026 Matej Borovinšek
//
// Licensed under the terms defined in the LICENSE file located in the root directory of this source code.
//
// Source code: https://github.com/PrePoMax/PrePoMax
//
// Author: Matej Borovinšek
// Contributors:

namespace UserControls
{
    partial class FrmHyperelasticPlot
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.pSettings = new System.Windows.Forms.Panel();
            this.nudStretchTo = new System.Windows.Forms.NumericUpDown();
            this.lTo = new System.Windows.Forms.Label();
            this.nudStretchFrom = new System.Windows.Forms.NumericUpDown();
            this.lStretch = new System.Windows.Forms.Label();
            this.cbStress = new System.Windows.Forms.ComboBox();
            this.lStress = new System.Windows.Forms.Label();
            this.cbTest = new System.Windows.Forms.ComboBox();
            this.lTest = new System.Windows.Forms.Label();
            this.zedGraph = new ZedGraph.ZedGraphControl();
            this.btnClose = new System.Windows.Forms.Button();
            this.pSettings.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.nudStretchTo)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.nudStretchFrom)).BeginInit();
            this.SuspendLayout();
            //
            // pSettings
            //
            this.pSettings.Controls.Add(this.nudStretchTo);
            this.pSettings.Controls.Add(this.lTo);
            this.pSettings.Controls.Add(this.nudStretchFrom);
            this.pSettings.Controls.Add(this.lStretch);
            this.pSettings.Controls.Add(this.cbStress);
            this.pSettings.Controls.Add(this.lStress);
            this.pSettings.Controls.Add(this.cbTest);
            this.pSettings.Controls.Add(this.lTest);
            this.pSettings.Dock = System.Windows.Forms.DockStyle.Top;
            this.pSettings.Location = new System.Drawing.Point(0, 0);
            this.pSettings.Name = "pSettings";
            this.pSettings.Size = new System.Drawing.Size(584, 36);
            this.pSettings.TabIndex = 0;
            //
            // nudStretchTo
            //
            this.nudStretchTo.DecimalPlaces = 1;
            this.nudStretchTo.Increment = new decimal(new int[] {
            5,
            0,
            0,
            65536});
            this.nudStretchTo.Location = new System.Drawing.Point(452, 7);
            this.nudStretchTo.Maximum = new decimal(new int[] {
            20,
            0,
            0,
            0});
            this.nudStretchTo.Minimum = new decimal(new int[] {
            11,
            0,
            0,
            65536});
            this.nudStretchTo.Name = "nudStretchTo";
            this.nudStretchTo.Size = new System.Drawing.Size(55, 23);
            this.nudStretchTo.TabIndex = 4;
            this.nudStretchTo.Value = new decimal(new int[] {
            3,
            0,
            0,
            0});
            this.nudStretchTo.ValueChanged += new System.EventHandler(this.Settings_Changed);
            //
            // lTo
            //
            this.lTo.AutoSize = true;
            this.lTo.Location = new System.Drawing.Point(430, 10);
            this.lTo.Name = "lTo";
            this.lTo.Size = new System.Drawing.Size(18, 15);
            this.lTo.TabIndex = 6;
            this.lTo.Text = "to";
            //
            // nudStretchFrom
            //
            this.nudStretchFrom.DecimalPlaces = 2;
            this.nudStretchFrom.Increment = new decimal(new int[] {
            1,
            0,
            0,
            65536});
            this.nudStretchFrom.Location = new System.Drawing.Point(371, 7);
            this.nudStretchFrom.Maximum = new decimal(new int[] {
            95,
            0,
            0,
            131072});
            this.nudStretchFrom.Minimum = new decimal(new int[] {
            5,
            0,
            0,
            131072});
            this.nudStretchFrom.Name = "nudStretchFrom";
            this.nudStretchFrom.Size = new System.Drawing.Size(55, 23);
            this.nudStretchFrom.TabIndex = 3;
            this.nudStretchFrom.Value = new decimal(new int[] {
            5,
            0,
            0,
            65536});
            this.nudStretchFrom.ValueChanged += new System.EventHandler(this.Settings_Changed);
            //
            // lStretch
            //
            this.lStretch.AutoSize = true;
            this.lStretch.Location = new System.Drawing.Point(321, 10);
            this.lStretch.Name = "lStretch";
            this.lStretch.Size = new System.Drawing.Size(45, 15);
            this.lStretch.TabIndex = 5;
            this.lStretch.Text = "Stretch";
            //
            // cbStress
            //
            this.cbStress.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cbStress.FormattingEnabled = true;
            this.cbStress.Items.AddRange(new object[] {
            "Nominal",
            "True"});
            this.cbStress.Location = new System.Drawing.Point(222, 7);
            this.cbStress.Name = "cbStress";
            this.cbStress.Size = new System.Drawing.Size(85, 23);
            this.cbStress.TabIndex = 2;
            this.cbStress.SelectedIndexChanged += new System.EventHandler(this.Settings_Changed);
            //
            // lStress
            //
            this.lStress.AutoSize = true;
            this.lStress.Location = new System.Drawing.Point(180, 10);
            this.lStress.Name = "lStress";
            this.lStress.Size = new System.Drawing.Size(37, 15);
            this.lStress.TabIndex = 7;
            this.lStress.Text = "Stress";
            //
            // cbTest
            //
            this.cbTest.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cbTest.FormattingEnabled = true;
            this.cbTest.Items.AddRange(new object[] {
            "All",
            "Uniaxial",
            "Equibiaxial",
            "Pure shear"});
            this.cbTest.Location = new System.Drawing.Point(46, 7);
            this.cbTest.Name = "cbTest";
            this.cbTest.Size = new System.Drawing.Size(120, 23);
            this.cbTest.TabIndex = 1;
            this.cbTest.SelectedIndexChanged += new System.EventHandler(this.Settings_Changed);
            //
            // lTest
            //
            this.lTest.AutoSize = true;
            this.lTest.Location = new System.Drawing.Point(12, 10);
            this.lTest.Name = "lTest";
            this.lTest.Size = new System.Drawing.Size(28, 15);
            this.lTest.TabIndex = 8;
            this.lTest.Text = "Test";
            //
            // zedGraph
            //
            this.zedGraph.Dock = System.Windows.Forms.DockStyle.Fill;
            this.zedGraph.Location = new System.Drawing.Point(0, 36);
            this.zedGraph.Name = "zedGraph";
            this.zedGraph.ScrollGrace = 0D;
            this.zedGraph.ScrollMaxX = 0D;
            this.zedGraph.ScrollMaxY = 0D;
            this.zedGraph.ScrollMaxY2 = 0D;
            this.zedGraph.ScrollMinX = 0D;
            this.zedGraph.ScrollMinY = 0D;
            this.zedGraph.ScrollMinY2 = 0D;
            this.zedGraph.Size = new System.Drawing.Size(584, 425);
            this.zedGraph.TabIndex = 5;
            this.zedGraph.UseExtendedPrintDialog = true;
            //
            // btnClose
            //
            this.btnClose.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            this.btnClose.Location = new System.Drawing.Point(-100, -100);
            this.btnClose.Name = "btnClose";
            this.btnClose.Size = new System.Drawing.Size(52, 24);
            this.btnClose.TabIndex = 6;
            this.btnClose.Text = "Close";
            this.btnClose.UseVisualStyleBackColor = true;
            this.btnClose.Click += new System.EventHandler(this.btnClose_Click);
            //
            // FrmHyperelasticPlot
            //
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
            this.CancelButton = this.btnClose;
            this.ClientSize = new System.Drawing.Size(584, 461);
            this.Controls.Add(this.zedGraph);
            this.Controls.Add(this.pSettings);
            this.Controls.Add(this.btnClose);
            this.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(238)));
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.MinimumSize = new System.Drawing.Size(600, 500);
            this.Name = "FrmHyperelasticPlot";
            this.ShowIcon = false;
            this.ShowInTaskbar = false;
            this.Text = "Hyperelastic Test Curves";
            this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.FrmHyperelasticPlot_FormClosing);
            this.VisibleChanged += new System.EventHandler(this.FrmHyperelasticPlot_VisibleChanged);
            this.pSettings.ResumeLayout(false);
            this.pSettings.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.nudStretchTo)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.nudStretchFrom)).EndInit();
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.Panel pSettings;
        private System.Windows.Forms.Label lTest;
        private System.Windows.Forms.ComboBox cbTest;
        private System.Windows.Forms.Label lStress;
        private System.Windows.Forms.ComboBox cbStress;
        private System.Windows.Forms.Label lStretch;
        private System.Windows.Forms.NumericUpDown nudStretchFrom;
        private System.Windows.Forms.Label lTo;
        private System.Windows.Forms.NumericUpDown nudStretchTo;
        private ZedGraph.ZedGraphControl zedGraph;
        private System.Windows.Forms.Button btnClose;
    }
}
