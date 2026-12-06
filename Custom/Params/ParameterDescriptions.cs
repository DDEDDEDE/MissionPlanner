#if !LIB
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using Newtonsoft.Json;

namespace MissionPlanner.CustomGcs
{
    internal static class ParameterDescriptions
    {
        internal const string Setting = "Custom_ParamKo";

        // Plane and Copter parameter definitions from https://autotest.ardupilot.org/Parameters/.
        static readonly Lazy<Dictionary<string, string>> Korean = new Lazy<Dictionary<string, string>>(() =>
        {
            using (var stream = typeof(ParameterDescriptions).Assembly.GetManifestResourceStream("MissionPlanner.CustomGcs.param_desc_ko.json"))
            using (var reader = new StreamReader(stream))
                return JsonConvert.DeserializeObject<Dictionary<string, string>>(reader.ReadToEnd());
        });

        internal static string Display(string name, string description, string firmware)
        {
            if (string.IsNullOrEmpty(description) || firmware != "ArduPlane" && firmware != "ArduCopter2" &&
                firmware != "ArduRover" && firmware != "ArduSub" || !Settings.Instance.GetBoolean(Setting, true))
                return description;

            if (!Korean.Value.TryGetValue(name, out var translation))
                return description;
            return translation;
        }

        internal static void ApplyToCell(DataGridViewCell cell, string name, string description, string firmware)
        {
            var translation = Display(name, description, firmware);
            if (translation == description) return;
            cell.Value = translation;
            cell.ToolTipText = translation + "\n\n" + cell.ToolTipText;
        }
    }

    public sealed class ParameterLanguagePage : MyUserControl
    {
        public ParameterLanguagePage()
        {
            var option = new CheckBox
            {
                Left = 12, Top = 12, AutoSize = true, Text = "파라미터 설명 한글화",
                Checked = Settings.Instance.GetBoolean(ParameterDescriptions.Setting, true)
            };
            option.CheckedChanged += (s, e) => Settings.Instance[ParameterDescriptions.Setting] = option.Checked.ToString();
            Controls.Add(option);
            Controls.Add(new Label
            {
                Left = 12, Top = 42, AutoSize = true,
                Text = "파라미터 화면을 다시 열면 적용됩니다."
            });
        }
    }
}
#endif
