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
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using CaeModel;
using ZedGraph;

namespace UserControls
{
    // The stress against the stretch of the material in the uniaxial, equibiaxial and pure shear test, in which the free
    // directions contract until their stress vanishes. The part of a curve past a stability limit, where the stress no
    // longer grows with the stretch, is dashed
    public partial class FrmHyperelasticPlot : Form
    {
        // Variables
        private const int _pointCount = 400;
        private static readonly Color[] _colors = new Color[] { Color.Red, Color.Green, Color.Blue, Color.Orange,
                                                                Color.Violet, Color.Black, Color.Brown, Color.Teal,
                                                                Color.Gray };
        private static readonly HyperelasticTestMode[] _allModes = new HyperelasticTestMode[]
        {
            HyperelasticTestMode.Uniaxial,
            HyperelasticTestMode.Equibiaxial,
            HyperelasticTestMode.PureShear
        };
        private Hyperelastic _hyperelastic;
        private bool _temperatureDependent;
        private string _stressUnit;
        private string _temperatureUnit;
        private string _message;


        // Constructors
        public FrmHyperelasticPlot()
        {
            InitializeComponent();
            //
            _stressUnit = "";
            _temperatureUnit = "";
            cbTest.SelectedIndex = 0;
            cbStress.SelectedIndex = 0;
        }


        // Event handlers
        private void Settings_Changed(object sender, EventArgs e)
        {
            PlotCurves();
        }
        private void btnClose_Click(object sender, EventArgs e)
        {
            Hide();
        }
        private void FrmHyperelasticPlot_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        }
        private void FrmHyperelasticPlot_VisibleChanged(object sender, EventArgs e)
        {
            if (Visible) ResetSizeAndLocation();
        }


        // Methods
        public void SetMaterial(Hyperelastic hyperelastic, bool temperatureDependent, string stressUnit,
                                string temperatureUnit)
        {
            _hyperelastic = hyperelastic;
            _temperatureDependent = temperatureDependent;
            _stressUnit = stressUnit ?? "";
            _temperatureUnit = temperatureUnit ?? "";
            _message = null;
            //
            PlotCurves();
        }
        public void SetMessage(string message)
        {
            _hyperelastic = null;
            _message = message;
            //
            PlotCurves();
        }
        private void ResetSizeAndLocation()
        {
            if (Owner == null) return;
            //
            Height = Math.Max(Owner.Height, MinimumSize.Height);
            Width = (int)(Height * 4.0 / 3.0);
            Screen screen = Screen.FromControl(Owner);
            Point location = Owner.Location;
            if (Owner.Left + Owner.Width / 2 < screen.Bounds.Width / 2) location.X += Owner.Width - 12;
            else location.X -= Width - 12;
            Location = location;
        }
        private void PlotCurves()
        {
            GraphPane pane = zedGraph.GraphPane;
            pane.CurveList.Clear();
            pane.Title.IsVisible = false;
            string message = _message;
            if (_hyperelastic != null && cbTest.SelectedIndex >= 0 && cbStress.SelectedIndex >= 0)
            {
                try
                {
                    AddCurves(pane);
                }
                catch (Exception ex)
                {
                    pane.CurveList.Clear();
                    message = ex.Message;
                }
            }
            if (message != null)
            {
                pane.Title.Text = message;
                pane.Title.FontSpec.Size = 12;
                pane.Title.FontSpec.FontColor = Color.Red;
                pane.Title.IsVisible = true;
            }
            //
            string stressName = cbStress.SelectedIndex == 1 ? "True stress" : "Nominal stress";
            pane.XAxis.Title.Text = "Stretch λ";
            pane.YAxis.Title.Text = stressName + (_stressUnit.Length > 0 ? " [" + _stressUnit + "]" : "");
            pane.XAxis.MajorGrid.IsVisible = true;
            pane.YAxis.MajorGrid.IsVisible = true;
            pane.YAxis.MajorGrid.IsZeroLine = true;
            pane.Legend.Position = LegendPos.TopCenter;
            pane.Legend.IsVisible = pane.CurveList.Count > 0;
            zedGraph.AxisChange();
            zedGraph.Invalidate();
        }
        private void AddCurves(GraphPane pane)
        {
            double minStretch = (double)nudStretchFrom.Value;
            double maxStretch = (double)nudStretchTo.Value;
            bool trueStress = cbStress.SelectedIndex == 1;
            HyperelasticTestMode[] modes = cbTest.SelectedIndex == 0 ? _allModes :
                                           new HyperelasticTestMode[] { _allModes[cbTest.SelectedIndex - 1] };
            int rowCount = _temperatureDependent ? _hyperelastic.CoefficientsTemp.Length : 1;
            int curveId = 0;
            for (int rowId = 0; rowId < rowCount; rowId++)
            {
                foreach (HyperelasticTestMode mode in modes)
                {
                    double compressionLimit;
                    double tensionLimit;
                    _hyperelastic.GetStabilityLimits(mode, rowId, minStretch, maxStretch, out compressionLimit,
                                                     out tensionLimit);
                    PointPairList compressionUnstable = new PointPairList();
                    PointPairList stable = new PointPairList();
                    PointPairList tensionUnstable = new PointPairList();
                    double[] stretches = GetStretches(minStretch, maxStretch, compressionLimit, tensionLimit).ToArray();
                    double[] stresses = _hyperelastic.GetTestStresses(mode, stretches, rowId, trueStress);
                    for (int i = 0; i < stretches.Length; i++)
                    {
                        double stretch = stretches[i];
                        double stress = stresses[i];
                        if (double.IsNaN(stress) || double.IsInfinity(stress)) continue;
                        //
                        if (!double.IsNaN(compressionLimit) && stretch <= compressionLimit)
                            compressionUnstable.Add(stretch, stress);
                        if (!double.IsNaN(tensionLimit) && stretch >= tensionLimit) tensionUnstable.Add(stretch, stress);
                        if ((double.IsNaN(compressionLimit) || stretch >= compressionLimit) &&
                            (double.IsNaN(tensionLimit) || stretch <= tensionLimit))
                            stable.Add(stretch, stress);
                    }
                    Color color = _colors[curveId++ % _colors.Length];
                    AddCurve(pane, GetCurveName(mode, rowId, compressionLimit, tensionLimit), stable, color, false);
                    AddCurve(pane, "", compressionUnstable, color, true);
                    AddCurve(pane, "", tensionUnstable, color, true);
                }
            }
        }
        private static List<double> GetStretches(double minStretch, double maxStretch, double compressionLimit,
                                                 double tensionLimit)
        {
            List<double> stretches = new List<double>();
            for (int i = 0; i < _pointCount; i++)
                stretches.Add(minStretch + (maxStretch - minStretch) * i / (_pointCount - 1));
            stretches.Add(1);
            if (!double.IsNaN(compressionLimit)) stretches.Add(compressionLimit);
            if (!double.IsNaN(tensionLimit)) stretches.Add(tensionLimit);
            stretches.Sort();
            //
            return stretches;
        }
        private static void AddCurve(GraphPane pane, string name, PointPairList points, Color color, bool unstable)
        {
            if (points.Count < 2) return;
            //
            LineItem curve = pane.AddCurve(name, points, color, SymbolType.None);
            curve.Line.Width = 2;
            curve.Line.IsAntiAlias = true;
            if (unstable)
            {
                curve.Line.Style = DashStyle.Dash;
                curve.Line.IsSmooth = true;
                curve.Line.SmoothTension = 0;
                curve.Label.IsVisible = false;
            }
        }
        private string GetCurveName(HyperelasticTestMode mode, int rowId, double compressionLimit, double tensionLimit)
        {
            string name = cbTest.Items[Array.IndexOf(_allModes, mode) + 1].ToString();
            if (_temperatureDependent)
            {
                double temperature = _hyperelastic.CoefficientsTemp[rowId][_hyperelastic.TemperatureId].Value;
                name += ", T = " + temperature.ToString(CultureInfo.CurrentCulture) +
                        (_temperatureUnit.Length > 0 ? " " + _temperatureUnit : "");
            }
            List<string> limits = new List<string>();
            if (!double.IsNaN(compressionLimit)) limits.Add("below λ = " + compressionLimit.ToString("0.###"));
            if (!double.IsNaN(tensionLimit)) limits.Add("above λ = " + tensionLimit.ToString("0.###"));
            if (limits.Count > 0) name += ", unstable " + string.Join(" and ", limits);
            //
            return name;
        }
    }
}
