using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using MissionPlanner.Controls;
using MissionPlanner.CustomGcs;
using MissionPlanner.Utilities;

namespace MissionPlanner.GCSViews
{
    /// <summary>
    /// E12 HUD additions (CHANGELOG 1.5.x):
    /// - ◐ overlay button in the HUD's top-right corner toggles a vertical opacity slider (10-100 %, saved).
    ///   hud1 is a GLControl child, so real window transparency is impossible; the HUD is alpha-blended
    ///   towards its background colour in <see cref="HUD.OnCustomPaint"/> (works for OpenGL and GDI+).
    /// - Guided on a VTOL shows <c>Guided(Q:n)</c> via the HUD's "mode" binding Format event, so
    ///   <c>cs.mode</c> and every other binding stay untouched.
    /// </summary>
    public partial class FlightData
    {
        const string HudOpacityKey = "Custom_HudOpacity";

        Button _hudOpacityBtn;
        TrackBar _hudOpacityBar;
        float _hudOpacity = 1f;

        void InitHud()
        {
            if (double.TryParse(Settings.Instance[HudOpacityKey], NumberStyles.Float, CultureInfo.InvariantCulture, out var op))
                _hudOpacity = (float)Math.Max(0.1, Math.Min(1.0, op));

            _hudOpacityBtn = new Button
            {
                Text = "◐", Size = new Size(18, 18), TextAlign = ContentAlignment.MiddleCenter, Padding = Padding.Empty,
                FlatStyle = FlatStyle.Flat, TabStop = false, UseVisualStyleBackColor = false,
                Font = new Font("Segoe UI Symbol", 8f, FontStyle.Bold), Cursor = Cursors.Hand, Tag = "custom",
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _hudOpacityBtn.FlatAppearance.BorderSize = 0;
            toolTip1.SetToolTip(_hudOpacityBtn, "HUD 투명도");
            StyleLock.Lock(_hudOpacityBtn, Color.FromArgb(40, 44, 48), Color.LightGray);

            _hudOpacityBar = new TrackBar
            {
                Orientation = Orientation.Vertical, Minimum = 10, Maximum = 100, TickStyle = TickStyle.None,
                SmallChange = 5, LargeChange = 10, Size = new Size(26, 110), Visible = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Value = (int)Math.Round(_hudOpacity * 100)
            };
            _hudOpacityBar.ValueChanged += (s, e) =>
            {
                _hudOpacity = _hudOpacityBar.Value / 100f;
                Settings.Instance[HudOpacityKey] = _hudOpacity.ToString(CultureInfo.InvariantCulture);
                hud1.Invalidate();
            };
            _hudOpacityBtn.Click += (s, e) =>
            {
                _hudOpacityBar.Visible = !_hudOpacityBar.Visible;
                if (_hudOpacityBar.Visible) _hudOpacityBar.BringToFront();
            };

            hud1.Controls.Add(_hudOpacityBtn);
            hud1.Controls.Add(_hudOpacityBar);
            PlaceHudOpacityControls();
            hud1.Resize += (s, e) => PlaceHudOpacityControls();

            hud1.OnCustomPaint += HudFade;

            var modeBinding = hud1.DataBindings["mode"];
            if (modeBinding != null)
            {
                // display only: without this the formatted "Guided(Q:n)" is written back into cs.mode
                // whenever the HUD validates (e.g. focus moves to the map)
                modeBinding.DataSourceUpdateMode = DataSourceUpdateMode.Never;
                modeBinding.Format += (s, e) =>
                {
                    if (e.Value is string m) e.Value = ModeText.For(m);
                };
            }
        }

        void PlaceHudOpacityControls()
        {
            _hudOpacityBtn.Location = new Point(hud1.Width - _hudOpacityBtn.Width - 2, 2);
            _hudOpacityBar.Location = new Point(hud1.Width - _hudOpacityBar.Width - 2, _hudOpacityBtn.Bottom + 2);
        }

        void HudFade(HUD hud)
        {
            if (_hudOpacity >= 0.995f) return;
            var bg = hud.Parent?.BackColor ?? Color.Black;
            using (var b = new SolidBrush(Color.FromArgb((int)Math.Round((1 - _hudOpacity) * 255), bg.R, bg.G, bg.B)))
                hud.FillRectangle(b, new RectangleF(0, 0, hud.Width, hud.Height));
        }
    }
}
