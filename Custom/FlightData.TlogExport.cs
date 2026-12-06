using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using MissionPlanner.Controls;
using MissionPlanner.CustomGcs;
using MissionPlanner.Utilities;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.GCSViews
{
    /// <summary>E16: "10Hz CSV" button on the Telemetry Logs tab (new 4th row of tableLayoutPaneltlogs).</summary>
    public partial class FlightData
    {
        MyButton _butTlogCsv;

        void InitTlogExport()
        {
            _butTlogCsv = new MyButton
            {
                Text = "10Hz CSV", Name = "BUT_custom_tlogcsv", Tag = "custom",
                Size = BUT_log2kml.Size, Margin = BUT_log2kml.Margin, Anchor = BUT_log2kml.Anchor
            };
            toolTip1.SetToolTip(_butTlogCsv, "tlog → 100 ms 간격 CSV (time,lat,lng,alt,roll,pitch,yaw,gs,as,volt,current,mode)");
            _butTlogCsv.Click += TlogCsvClick;

            tableLayoutPaneltlogs.RowCount = 4;
            tableLayoutPaneltlogs.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
            tableLayoutPaneltlogs.Controls.Add(_butTlogCsv, 0, 3);
        }

        async void TlogCsvClick(object sender, EventArgs e)
        {
            string tlog;
            using (var ofd = new OpenFileDialog
                   {
                       Filter = "Telemetry log (*.tlog)|*.tlog|All files (*.*)|*.*",
                       InitialDirectory = Settings.Instance.LogDir
                   })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                tlog = ofd.FileName;
            }

            var csv = TlogExport.DefaultOutput(tlog);
            var text = _butTlogCsv.Text;
            _butTlogCsv.Enabled = false;
            try
            {
                var rows = await Task.Run(() => TlogExport.Export(tlog, csv, pct =>
                    BeginInvoke((Action)(() => _butTlogCsv.Text = pct + "%"))));
                CustomMessageBox.Show(rows + " rows\n" + csv, "10Hz CSV");
            }
            catch (Exception ex)
            {
                log.Error("TlogExport", ex);
                CustomMessageBox.Show("CSV 변환 실패: " + ex.Message, "10Hz CSV");
            }
            finally
            {
                _butTlogCsv.Text = text;
                _butTlogCsv.Enabled = true;
            }
        }
    }
}
