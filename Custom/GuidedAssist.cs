#if !LIB
using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.Controls;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    internal static class GuidedAssist
    {
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal static void Register()
        {
            GuidedInputHooks.OverrideDialog = ShowCoordinates;
            GuidedInputHooks.InitializeAltitude = EnableAltitudeDrag;
        }

        static void EnableAltitudeDrag(string title, string prompt, TextBox input)
        {
            if (title != "Enter Alt" || prompt != "Enter Guided Mode Alt") return;
            DragNumber.EnableInteger(input);
        }

        static DialogResult? ShowCoordinates(string title, string prompt, ref string value, bool password, bool multiline)
        {
            if (title != "Enter Fly To Coords" || password || multiline) return null;
            using (var dialog = new Form
            {
                Text = title, FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximizeBox = false, MinimizeBox = false
            })
            {
                var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(10) };
                var initial = value.Split(new[] { ';', ',' });
                var names = new[] { "위도", "경도", "고도 (선택)" };
                var inputs = names.Select((name, i) =>
                {
                    var input = new TextBox { Width = 220, Text = i < initial.Length ? initial[i].Trim() : "" };
                    table.Controls.Add(new Label { Text = name, AutoSize = true });
                    table.Controls.Add(input);
                    return input;
                }).ToArray();
                var combined = new TextBox { Width = 220 };
                table.Controls.Add(new Label { Text = "기존 좌표 형식", AutoSize = true });
                table.Controls.Add(combined);
                var accept = new Button { Text = "OK", DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel };
                var buttons = new FlowLayoutPanel { AutoSize = true };
                buttons.Controls.AddRange(new Control[] { accept, cancel });
                table.Controls.Add(buttons, 1, 4);
                dialog.Controls.Add(table);
                dialog.AcceptButton = accept;
                dialog.CancelButton = cancel;

                string accepted = null;
                dialog.FormClosing += (s, e) =>
                {
                    if (dialog.DialogResult != DialogResult.OK) return;
                    var parts = string.IsNullOrWhiteSpace(combined.Text) ? inputs.Select(input => input.Text).ToArray() :
                        combined.Text.Split(combined.Text.Contains(";") ? ';' : ',');
                    if (TryCoordinates(parts, out accepted)) return;
                    e.Cancel = true;
                    CustomMessageBox.Show("위도(-90~90), 경도(-180~180) 및 선택 고도를 확인하세요.", title);
                };
                var result = dialog.ShowDialog(Form.ActiveForm);
                if (result == DialogResult.OK) value = accepted;
                return result;
            }
        }

        internal static bool TryCoordinates(string[] parts, out string coordinates)
        {
            coordinates = null;
            if (parts.Length < 2 || parts.Length > 3 ||
                !TryNumber(parts[0], out var lat) || !(lat >= -90 && lat <= 90) ||
                !TryNumber(parts[1], out var lon) || !(lon >= -180 && lon <= 180)) return false;

            coordinates = lat.ToString("R", Invariant) + ";" + lon.ToString("R", Invariant);
            if (parts.Length == 2 || string.IsNullOrWhiteSpace(parts[2])) return true;
            if (!TryNumber(parts[2], out var alt) || !(alt >= -float.MaxValue && alt <= float.MaxValue)) return false;
            coordinates += ";" + alt.ToString("R", Invariant);
            return true;
        }

        static bool TryNumber(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, Invariant, out value) ||
            double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }
}
#endif
