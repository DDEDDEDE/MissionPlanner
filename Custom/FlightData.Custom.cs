using System;
using System.Drawing;
using System.Windows.Forms;
using MissionPlanner.CustomGcs;
using MissionPlanner.CustomGcs.AltProfile;
using MissionPlanner.Utilities;

namespace MissionPlanner.GCSViews
{
    /// <summary>Custom GCS additions to the FlightData (DATA) screen. Entry point: <see cref="CustomInit"/>.</summary>
    public partial class FlightData
    {
        AltProfileControl _altProfile;
        FlowLayoutPanel _customChecks;

        /// <summary>Strip of custom checkboxes at the bottom of the map (next to Auto Pan).</summary>
        internal FlowLayoutPanel CustomChecks => _customChecks;

        void CustomInit()
        {
            try
            {
                LandingMarker.Init(gMapControl1);

                _customChecks = new FlowLayoutPanel
                {
                    Location = new Point(CHK_autopan.Right + 10, 0),
                    Height = panel1.Height,
                    Width = Math.Max(400, panel1.Width - CHK_autopan.Right - 10),
                    Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right,
                    WrapContents = false,
                    AutoScroll = false,
                    Padding = new Padding(0, 2, 0, 0)
                };
                panel1.Controls.Add(_customChecks);

                InitAltProfile();
                InitDataBundle2(); // custom: DATA bundle 2 (E8/E9/E13/E14)
                InitMapMenu();
                InitMessagePopout();
                InitCompass();
                InitInfoBox();
                InitHud();
                InitMap3D(); // custom: DATA 2D/3D map toggle
                InitGcsTheme(); // custom: design-system theme extras (CustomGCS.mpsystheme only)
                InitTlogExport();
                Disposed += (s, e) => DisposeCustom();
            }
            catch (Exception ex)
            {
                log.Error("CustomInit", ex);
            }
        }

        /// <summary>Timers and floating windows are not children of this control: release them with it.</summary>
        void DisposeCustom()
        {
            foreach (var t in new[] { _compassTimer, _msgTimer, _infoTimer })
            {
                if (t == null) continue;
                t.Stop();
                t.Dispose();
            }
            // clear the fields first: the panel's FormClosed would otherwise try to dock the message box
            // back into the disposed tab
            var msg = _msgPanel;
            var compass = _compassPanel;
            _msgPanel = null;
            _compassPanel = null;
            try
            {
                if (msg != null && !msg.IsDisposed) msg.Close();
                if (compass != null && !compass.IsDisposed) compass.Close();
            }
            catch (Exception ex)
            {
                log.Warn("DisposeCustom", ex);
            }
        }

        internal CheckBox AddCustomCheck(string text, string settingKey, bool defaultValue, Action<bool> onChanged, string tooltip = null)
        {
            var chk = new CheckBox
            {
                Text = text, AutoSize = true, Margin = new Padding(3, 1, 3, 0),
                Checked = Settings.Instance.GetBoolean(settingKey, defaultValue)
            };
            if (tooltip != null) toolTip1.SetToolTip(chk, tooltip);
            chk.CheckedChanged += (s, e) =>
            {
                Settings.Instance[settingKey] = chk.Checked.ToString();
                onChanged(chk.Checked);
            };
            _customChecks.Controls.Add(chk);
            return chk;
        }

        void InitAltProfile()
        {
            _altProfile = new AltProfileControl { Visible = false };
            var host = splitContainer1.Panel2;
            host.Controls.Add(_altProfile);
            _altProfile.BringToFront();

            void apply(bool on)
            {
                _altProfile.Visible = on;
                if (on)
                {
                    _altProfile.RestoreBounds();
                    _altProfile.BringToFront();
                }
            }

            var chk = AddCustomCheck("Alt Profile", "Custom_AltProfile_Show", true, apply, "고도 프로파일 차트 표시");
            host.HandleCreated += (s, e) => apply(chk.Checked);
            if (host.IsHandleCreated) apply(chk.Checked);
        }
    }
}
