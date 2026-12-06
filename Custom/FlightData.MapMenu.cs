using System;
using System.Globalization;
using System.Windows.Forms;
using MissionPlanner.CustomGcs;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.GCSViews
{
    /// <summary>E15 Copy Coords and E11 Land Here entries in the DATA map right-click menu.</summary>
    public partial class FlightData
    {
        ToolStripMenuItem _menuCopyCoords;
        ToolStripMenuItem _menuLandHere;

        void InitMapMenu()
        {
            _menuCopyCoords = new ToolStripMenuItem("Copy Coords") { ToolTipText = "우클릭 지점 좌표를 \"lat, lng\" 로 복사" };
            _menuCopyCoords.Click += (s, e) => CopyCoords();

            _menuLandHere = new ToolStripMenuItem("Land Here")
            {
                ToolTipText = "GUIDED 로 이 지점까지 이동한 뒤 착륙 (QuadPlane=QLAND, 그 외 LAND)",
                Visible = false
            };
            _menuLandHere.Click += async (s, e) => await LandHereClick();

            contextMenuStripMap.Items.Add(new ToolStripSeparator());
            contextMenuStripMap.Items.Add(_menuCopyCoords);
            contextMenuStripMap.Items.Add(_menuLandHere);
            contextMenuStripMap.Opening += (s, e) => _menuLandHere.Visible = LandHere.Available();
        }

        void CopyCoords()
        {
            var p = MouseDownStart;
            if (p.Lat == 0 && p.Lng == 0)
                return;
            var text = string.Format(CultureInfo.InvariantCulture, "{0:0.0000000}, {1:0.0000000}", p.Lat, p.Lng);
            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception ex)
            {
                // clipboard can be locked by another process
                log.Warn("Copy Coords", ex);
                CustomMessageBox.Show("클립보드에 복사하지 못했습니다: " + ex.Message, Strings.ERROR);
            }
        }

        async System.Threading.Tasks.Task LandHereClick()
        {
            var p = MouseDownStart;
            if (p.Lat == 0 || p.Lng == 0)
            {
                CustomMessageBox.Show(Strings.BadCoords, Strings.ERROR);
                return;
            }
            // re-check: the vehicle may have landed/disarmed while the menu was open
            if (!LandHere.Available())
                return;

            var mode = LandHere.LandModeFor();
            var msg = string.Format(CultureInfo.InvariantCulture,
                "이 지점으로 이동한 뒤 {0} 합니다.\n{1:0.0000000}, {2:0.0000000}", mode, p.Lat, p.Lng);
            if (CustomMessageBox.Show(msg, "Land Here", MessageBoxButtons.OKCancel) != DialogResult.OK)
                return;

            try
            {
                if (!await LandHere.StartAsync(p.Lat, p.Lng))
                    CustomMessageBox.Show(Strings.CommandFailed + " GUIDED 전환 실패", Strings.ERROR);
            }
            catch (Exception ex)
            {
                CustomMessageBox.Show(Strings.CommandFailed + ex.Message, Strings.ERROR);
            }
        }
    }
}
