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
        GMap.NET.PointLatLng _menuPoint; // right-click point captured when this menu opened

        void InitMapMenu()
        {
            _menuCopyCoords = new ToolStripMenuItem("Copy Coords") { ToolTipText = "우클릭 지점 좌표를 \"lat, lng\" 로 복사" };
            _menuCopyCoords.Click += (s, e) => CopyCoords();

            _menuLandHere = new ToolStripMenuItem("Land Here")
            {
                ToolTipText = "GUIDED 로 이 지점까지 이동, 3 m 이내 도달 시 착륙 (VTOL=QLAND, 그 외 LAND)",
                Visible = false
            };
            _menuLandHere.Click += async (s, e) => await LandHereClick();

            contextMenuStripMap.Items.Add(new ToolStripSeparator());
            contextMenuStripMap.Items.Add(_menuCopyCoords);
            contextMenuStripMap.Items.Add(_menuLandHere);
            contextMenuStripMap.Opening += (s, e) =>
            {
                _menuPoint = MouseDownStart;
                _menuLandHere.Visible = LandHere.Available();
            };
            Disposed += (s, e) => LandHere.Shutdown();
        }

        void CopyCoords()
        {
            var p = _menuPoint;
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
            var p = _menuPoint;
            // pin the request to this link and vehicle before asking
            var ctx = LandHere.Capture(out var reason);
            if (ctx == null)
            {
                CustomMessageBox.Show("Land Here 불가: " + reason, Strings.ERROR);
                return;
            }

            var msg = string.Format(CultureInfo.InvariantCulture,
                "이 지점으로 이동한 뒤 3 m 이내에서 {0} 합니다.\n{1:0.0000000}, {2:0.0000000}", ctx.LandMode, p.Lat, p.Lng);
            if (ctx.LoiterApproach)
                msg += "\n\nQ_GUIDED_MODE=0: 고정익 선회 접근이라 3 m 이내에 들어오지 않으면 착륙하지 않습니다.";
            if (CustomMessageBox.Show(msg, "Land Here", MessageBoxButtons.OKCancel) != DialogResult.OK)
                return;

            // the link or vehicle may have changed while the dialog was open
            if (!LandHere.StillValid(ctx, out reason))
            {
                CustomMessageBox.Show("Land Here 취소: " + reason, Strings.ERROR);
                return;
            }

            try
            {
                var err = await LandHere.StartAsync(ctx, p.Lat, p.Lng);
                if (err != null)
                    CustomMessageBox.Show(Strings.CommandFailed + " " + err, Strings.ERROR);
            }
            catch (Exception ex)
            {
                CustomMessageBox.Show(Strings.CommandFailed + ex.Message, Strings.ERROR);
            }
        }
    }
}
