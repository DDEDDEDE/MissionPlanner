#if !LIB
using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using MissionPlanner.Controls;

namespace MissionPlanner.CustomGcs
{
    public sealed class PidGuidePage : MyUserControl, IActivate, IDeactivate
    {
        const string Title = "PID 튜닝 매뉴얼";
        FloatingPanel _panel;

        public PidGuidePage()
        {
            var open = new Button { Text = Title + " 열기", AutoSize = true, Location = new Point(12, 12) };
            open.Click += (s, e) => OpenGuide();
            Controls.Add(open);
        }

        public void Activate() => OpenGuide();

        public void Deactivate() => _panel?.Close();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                Deactivate();
            base.Dispose(disposing);
        }

        void OpenGuide()
        {
            if (_panel != null)
            {
                _panel.Activate();
                return;
            }

            string guide;
            using (var stream = typeof(PidGuidePage).Assembly.GetManifestResourceStream("MissionPlanner.CustomGcs.pid_guide_ko.md"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                guide = reader.ReadToEnd();

            var body = new RichTextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = true,
                Text = guide.Replace("## ", "").Trim(), BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 11f)
            };
            StyleLock.Lock(body, FloatingPanel.BodyBack, Color.White);
            body.LinkClicked += (s, e) =>
            {
                if (Uri.TryCreate(e.LinkText, UriKind.Absolute, out var uri) &&
                    uri.Scheme == Uri.UriSchemeHttps && uri.Host == "ardupilot.org")
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri)
                    {
                        UseShellExecute = true
                    });
            };

            _panel = new FloatingPanel("Custom_PidGuide", Title, new Size(690, 580))
            {
                MinimumSize = new Size(390, 260),
                DefaultLocation = () => PointToScreen(new Point(24, 24))
            };
            _panel.Body.Controls.Add(body);
            _panel.FormClosed += (s, e) => _panel = null;
            _panel.Show(FindForm());
        }
    }
}
#endif
