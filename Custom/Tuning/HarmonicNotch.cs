#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    internal static class HarmonicNotch
    {
        const string Title = "Apply Notch";

        internal static void Attach(Control page, Control fftButton)
        {
            var apply = new Button
            {
                Text = Title, AutoSize = true, Enabled = false,
                Location = new Point(fftButton.Left, fftButton.Bottom + 6)
            };
            page.Controls.Add(apply);
            bool writing = false;
            void Refresh() => apply.Enabled = !writing && TuningTarget.Connected;
            var timer = new Timer { Interval = 300 };
            timer.Tick += (s, e) => Refresh();
            page.VisibleChanged += (s, e) => { timer.Enabled = page.Visible; Refresh(); };
            page.HandleCreated += (s, e) => { timer.Enabled = page.Visible; Refresh(); };
            page.Disposed += (s, e) => timer.Dispose();
            apply.Click += async (s, e) =>
            {
                var target = TuningTarget.Capture();
                if (target == null || writing)
                    return;

                var missing = new[] { "FFT_FREQ_HOVER", "FFT_THR_REF", "INS_HNTCH_FREQ",
                    "INS_HNTCH_REF", "INS_HNTCH_BW", "INS_HNTCH_MODE" }.Where(name => !target.Has(name)).ToArray();
                if (missing.Length != 0)
                {
                    CustomMessageBox.Show("FC에 다음 파라미터가 없습니다.\n" + string.Join(", ", missing), Title);
                    return;
                }

                var frequency = target.Value("FFT_FREQ_HOVER");
                var throttle = target.Value("FFT_THR_REF");
                if (!(frequency > 0 && frequency < double.PositiveInfinity && throttle > 0 && throttle <= 1))
                {
                    CustomMessageBox.Show("유효한 호버 FFT 주파수와 스로틀 기준값이 필요합니다.", Title);
                    return;
                }

                var changes = new[]
                {
                    new KeyValuePair<string, double>("INS_HNTCH_FREQ", frequency),
                    new KeyValuePair<string, double>("INS_HNTCH_REF", throttle),
                    new KeyValuePair<string, double>("INS_HNTCH_BW", frequency / 2),
                    new KeyValuePair<string, double>("INS_HNTCH_MODE", 1)
                };
                if (CustomMessageBox.Show("다음 값을 FC에 쓰시겠습니까?\n\n" + TuningTarget.Describe(changes),
                    Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                writing = true;
                Refresh();
                try
                {
                    await target.WriteAsync(changes);
                    CustomMessageBox.Show("FC 쓰기를 확인했습니다.", Title);
                }
                catch (Exception ex)
                {
                    CustomMessageBox.Show(ex.Message, Title);
                }
                finally
                {
                    writing = false;
                    if (!apply.IsDisposed)
                        Refresh();
                }
            };
        }
    }
}
#endif
