using System;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using MissionPlanner.CustomGcs;

namespace MissionPlanner.GCSViews
{
    /// <summary>
    /// E6: double-click the Messages tab header to move the message box into a FloatingPanel;
    /// double-click the window (title or text) or close it to put it back into the tab.
    /// </summary>
    public partial class FlightData
    {
        FloatingPanel _msgPanel;
        Label _msgPlaceholder;
        Timer _msgTimer;
        DockStyle _msgDock;
        DateTime _msgLast;
        int _msgCount = -1;
        object _msgMav; // vehicle whose messages are shown

        void InitMessagePopout()
        {
            _msgPlaceholder = new Label
            {
                Text = "Messages 창이 분리되어 있습니다.\n여기나 창을 더블클릭하면 탭으로 돌아옵니다.",
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter
            };
            _msgPlaceholder.DoubleClick += (s, e) => DockMessages(true);

            // upstream Messagetabtimer only runs while the Messages tab is selected
            _msgTimer = new Timer { Interval = 200 };
            _msgTimer.Tick += (s, e) => RefreshPoppedMessages();

            tabControlactions.MouseDoubleClick += (s, e) =>
            {
                var i = tabControlactions.TabPages.IndexOf(tabPagemessages);
                if (i >= 0 && tabControlactions.GetTabRect(i).Contains(e.Location))
                    PopOutMessages();
            };
            txt_messagebox.MouseDoubleClick += (s, e) =>
            {
                if (_msgPanel != null) DockMessages(true);
            };
            VisibleChanged += (s, e) => SyncFloatingPanels();
        }

        void PopOutMessages()
        {
            if (_msgPanel != null)
            {
                _msgPanel.Activate();
                return;
            }

            var panel = new FloatingPanel("Messages", "Messages", new Size(440, 180))
            {
                DefaultOpacity = 0.9,
                ShowInactive = true
            };
            panel.DefaultLocation = () => MessagePanelDefaultLocation(panel.Size);
            panel.TitleDoubleClick += (s, e) => DockMessages(true);
            panel.FormClosed += (s, e) => DockMessages(false);

            _msgDock = txt_messagebox.Dock;
            tabPagemessages.Controls.Remove(txt_messagebox);
            txt_messagebox.Dock = DockStyle.Fill;
            panel.Body.Controls.Add(txt_messagebox);
            tabPagemessages.Controls.Add(_msgPlaceholder);

            _msgPanel = panel;
            _msgMav = null; // force the first refresh
            RefreshPoppedMessages();
            _msgTimer.Start();

            var owner = FindForm();
            if (owner != null) panel.Show(owner); else panel.Show();
        }

        /// <summary>Move the message box back into its tab. <paramref name="closePanel"/> = false when called from FormClosed.</summary>
        void DockMessages(bool closePanel)
        {
            var panel = _msgPanel;
            if (panel == null) return;
            _msgPanel = null;
            _msgTimer.Stop();

            panel.Body.Controls.Remove(txt_messagebox);
            tabPagemessages.Controls.Remove(_msgPlaceholder);
            txt_messagebox.Dock = _msgDock;
            tabPagemessages.Controls.Add(txt_messagebox);

            if (closePanel && !panel.IsDisposed) panel.Close();
        }

        /// <summary>Same text format as upstream Messagetabtimer_Tick (newest first).</summary>
        void RefreshPoppedMessages()
        {
            try
            {
                var mav = MainV2.comPort.MAV;
                var msgs = Snapshot(mav.cs.messages);
                if (msgs == null) return; // list changed under us 3 times: try next tick
                var last = msgs.Length > 0 ? msgs[msgs.Length - 1].time : DateTime.MinValue;
                // vehicle switch clears/reloads at once, even when the last timestamps happen to match
                if (ReferenceEquals(mav, _msgMav) && last == _msgLast && msgs.Length == _msgCount) return;
                _msgMav = mav;
                _msgLast = last;
                _msgCount = msgs.Length;
                var sb = new StringBuilder();
                for (int i = msgs.Length - 1; i >= 0; i--)
                    sb.Append(msgs[i].Item1).Append(" : ").Append(msgs[i].Item2).Append("\r\n");
                txt_messagebox.Text = sb.ToString();
            }
            catch (Exception ex)
            {
                log.Error("RefreshPoppedMessages", ex);
            }
        }

        /// <summary>
        /// The MAVLink reader appends to cs.messages without a lock (upstream reads it the same way), so a
        /// copy can throw while the list grows; retry a few times instead of showing a partial list.
        /// </summary>
        static (DateTime time, string message)[] Snapshot(System.Collections.Generic.List<(DateTime time, string message)> list)
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    return list.ToArray();
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            return null;
        }

        /// <summary>Map bottom-right; above the Alt Profile chart when it is shown.</summary>
        Point MessagePanelDefaultLocation(Size size)
        {
            var map = gMapControl1.RectangleToScreen(gMapControl1.ClientRectangle);
            var bottom = map.Bottom - 8;
            var right = map.Right - 8;
            if (_altProfile != null && _altProfile.Visible)
            {
                var ap = _altProfile.RectangleToScreen(_altProfile.ClientRectangle);
                bottom = Math.Min(bottom, ap.Top - 4);
            }
            return new Point(right - size.Width, Math.Max(map.Top, bottom - size.Height));
        }

        /// <summary>Hide custom floating panels while another screen is shown, restore them on return.</summary>
        void SyncFloatingPanels()
        {
            var onData = Visible;
            if (_msgPanel != null && !_msgPanel.IsDisposed && _msgPanel.Visible != onData)
                _msgPanel.Visible = onData;
            SyncCompassVisible();
        }
    }
}
