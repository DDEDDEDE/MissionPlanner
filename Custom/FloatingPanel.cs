using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.Utilities;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// Borderless tool window with a custom dark-teal title bar.
    /// Remembers position, size and opacity per <see cref="PanelKey"/> and can be reset to a
    /// caller-supplied default position.
    /// </summary>
    public class FloatingPanel : Form
    {
        public static readonly Color TitleBack = Color.FromArgb(0, 70, 75);
        public static readonly Color TitleFore = Color.FromArgb(200, 240, 240);
        public static readonly Color BodyBack = Color.FromArgb(30, 34, 38);

        static readonly List<FloatingPanel> _open = new List<FloatingPanel>();

        /// <summary>All panels currently shown (for "restore default positions").</summary>
        public static IReadOnlyList<FloatingPanel> OpenPanels => _open.ToList();

        public string PanelKey { get; }

        /// <summary>Default screen location; evaluated when no saved position exists or on reset.</summary>
        public Func<Point> DefaultLocation { get; set; }

        /// <summary>Content area: add your controls here.</summary>
        public Panel Body { get; }

        public double DefaultOpacity { get; set; } = 0.9;

        /// <summary>When true, Show() does not take focus from the main window (for auto-shown panels).</summary>
        public bool ShowInactive { get; set; }

        protected override bool ShowWithoutActivation => ShowInactive;

        /// <summary>Raised when the title bar is double-clicked.</summary>
        public event EventHandler TitleDoubleClick;

        readonly Panel _title;
        readonly Label _titleLabel;
        readonly TrackBar _opacityBar;
        Point _dragStart;
        bool _dragging;

        public FloatingPanel(string panelKey, string title, Size defaultSize)
        {
            PanelKey = panelKey;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = BodyBack;
            ForeColor = Color.White;
            Size = defaultSize;
            MinimumSize = new Size(120, 60);
            KeyPreview = true;
            Text = title;

            _title = new Panel { Dock = DockStyle.Top, Height = 22, BackColor = TitleBack, Tag = "custom" };
            _titleLabel = new Label
            {
                Text = title, ForeColor = TitleFore, AutoSize = false, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 0, 0),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Tag = "custom"
            };

            var close = TitleButton("✕", "닫기");
            close.Click += (s, e) => Close();
            var reset = TitleButton("⟲", "기본 위치로");
            reset.Click += (s, e) => ResetToDefault();
            var opacityBtn = TitleButton("◐", "투명도");

            _opacityBar = new TrackBar
            {
                Minimum = 30, Maximum = 100, TickStyle = TickStyle.None, Orientation = Orientation.Vertical,
                Width = 30, Dock = DockStyle.Right, Visible = false, SmallChange = 5, LargeChange = 10
            };
            _opacityBar.ValueChanged += (s, e) => { Opacity = _opacityBar.Value / 100.0; SaveState(); };
            opacityBtn.Click += (s, e) => _opacityBar.Visible = !_opacityBar.Visible;

            _title.Controls.Add(_titleLabel);
            _title.Controls.Add(opacityBtn);
            _title.Controls.Add(reset);
            _title.Controls.Add(close);
            _titleLabel.BringToFront(); // Fill must be docked last

            Body = new Panel { Dock = DockStyle.Fill, BackColor = BodyBack, Padding = new Padding(4) };

            Controls.Add(Body);
            Controls.Add(_opacityBar);
            Controls.Add(_title);
            Body.BringToFront();

            foreach (Control c in new Control[] { _title, _titleLabel })
            {
                c.MouseDown += TitleMouseDown;
                c.MouseMove += TitleMouseMove;
                c.MouseUp += (s, e) => { if (_dragging) { _dragging = false; SaveState(); } };
                c.DoubleClick += (s, e) => TitleDoubleClick?.Invoke(this, EventArgs.Empty);
            }

            ResizeEnd += (s, e) => SaveState();
            StyleLock.Lock(_title, TitleBack, TitleFore);
            StyleLock.Lock(Body, BodyBack, Color.White);
            StyleLock.Lock(this, BodyBack, Color.White);
        }

        Button TitleButton(string text, string tip)
        {
            var b = new Button
            {
                Text = text, Dock = DockStyle.Right, Width = 24, FlatStyle = FlatStyle.Flat,
                ForeColor = TitleFore, BackColor = TitleBack, TabStop = false, Tag = "custom",
                Font = new Font("Segoe UI Symbol", 8f)
            };
            b.FlatAppearance.BorderSize = 0;
            new ToolTip().SetToolTip(b, tip);
            StyleLock.Lock(b, TitleBack, TitleFore);
            return b;
        }

        public string Title
        {
            get => _titleLabel.Text;
            set => _titleLabel.Text = value;
        }

        void TitleMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _dragStart = e.Location;
        }

        void TitleMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Location = new Point(Location.X + e.X - _dragStart.X, Location.Y + e.Y - _dragStart.Y);
        }

        // resize grip in the bottom-right corner
        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x84, HTBOTTOMRIGHT = 17;
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST && FormBorderStyle == FormBorderStyle.None)
            {
                var p = PointToClient(new Point(m.LParam.ToInt32() & 0xffff, m.LParam.ToInt32() >> 16));
                if (p.X >= ClientSize.Width - 10 && p.Y >= ClientSize.Height - 10)
                    m.Result = (IntPtr)HTBOTTOMRIGHT;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LoadState();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_open.Contains(this)) _open.Add(this);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SaveState();
            _open.Remove(this);
            base.OnFormClosed(e);
        }

        string K(string field) => "Float_" + PanelKey + "_" + field;

        bool _loading;

        void LoadState()
        {
            var s = Settings.Instance;
            var op = s.GetDouble(K("Opacity"), DefaultOpacity);
            op = Math.Max(0.3, Math.Min(1.0, op));
            Opacity = op;
            // the trackbar's ValueChanged calls SaveState; without the guard it would store the
            // not-yet-positioned (0,0) location and the check below would then "restore" it
            _loading = true;
            try { _opacityBar.Value = (int)Math.Round(op * 100); }
            finally { _loading = false; }

            if (s.ContainsKey(K("X")) && s.ContainsKey(K("Y")))
            {
                var r = new Rectangle(s.GetInt32(K("X")), s.GetInt32(K("Y")),
                    s.GetInt32(K("W"), Width), s.GetInt32(K("H"), Height));
                if (IsOnScreen(r))
                {
                    Bounds = r;
                    return;
                }
            }
            ResetToDefault();
        }

        public void SaveState()
        {
            if (_loading || WindowState != FormWindowState.Normal || !IsHandleCreated) return;
            var s = Settings.Instance;
            s[K("X")] = Left.ToString();
            s[K("Y")] = Top.ToString();
            s[K("W")] = Width.ToString();
            s[K("H")] = Height.ToString();
            s[K("Opacity")] = Opacity.ToString(); // Settings.GetDouble parses with current culture
        }

        public void ResetToDefault()
        {
            var p = DefaultLocation?.Invoke() ?? new Point(100, 100);
            Location = p;
            SaveState();
        }

        static bool IsOnScreen(Rectangle r)
        {
            // at least the title bar must be visible on some screen
            var title = new Rectangle(r.X, r.Y, Math.Max(40, r.Width), 22);
            return Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(title));
        }

        /// <summary>Reset every open panel to its default position.</summary>
        public static void ResetAllToDefault()
        {
            foreach (var p in OpenPanels) p.ResetToDefault();
        }
    }
}
