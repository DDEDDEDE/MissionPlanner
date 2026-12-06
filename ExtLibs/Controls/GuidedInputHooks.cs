using System.Windows.Forms;

namespace MissionPlanner.Controls
{
    public static class GuidedInputHooks
    {
        public delegate DialogResult? StringDialog(string title, string prompt, ref string value, bool password, bool multiline);

        public static StringDialog OverrideDialog { get; set; }

        public static System.Action<string, string, TextBox> InitializeAltitude { get; set; }
    }
}
