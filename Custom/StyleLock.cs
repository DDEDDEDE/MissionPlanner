using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// Keeps custom colours on controls that the upstream ThemeManager would otherwise recolour
    /// (it only honours Tag == "custom" on Labels). Change colours through <see cref="Set"/>.
    /// </summary>
    public static class StyleLock
    {
        class Style { public Color Back, Fore; public bool Busy; }

        static readonly ConditionalWeakTable<Control, Style> _styles = new ConditionalWeakTable<Control, Style>();

        public static T Lock<T>(T ctl, Color back, Color fore) where T : Control
        {
            var st = _styles.GetValue(ctl, c =>
            {
                var s = new Style();
                c.BackColorChanged += (o, e) => Restore(c);
                c.ForeColorChanged += (o, e) => Restore(c);
                return s;
            });
            st.Back = back;
            st.Fore = fore;
            Restore(ctl);
            return ctl;
        }

        public static void Set(Control ctl, Color back) => Set(ctl, back, null);

        public static void Set(Control ctl, Color back, Color? fore)
        {
            if (_styles.TryGetValue(ctl, out var st))
            {
                st.Back = back;
                if (fore.HasValue) st.Fore = fore.Value;
                Restore(ctl);
            }
            else
            {
                ctl.BackColor = back;
                if (fore.HasValue) ctl.ForeColor = fore.Value;
            }
        }

        static void Restore(Control c)
        {
            if (!_styles.TryGetValue(c, out var st) || st.Busy) return;
            st.Busy = true;
            try
            {
                if (c.BackColor != st.Back) c.BackColor = st.Back;
                if (c.ForeColor != st.Fore) c.ForeColor = st.Fore;
                if (c is ButtonBase b && b.FlatStyle != FlatStyle.Flat) b.FlatStyle = FlatStyle.Flat;
            }
            finally
            {
                st.Busy = false;
            }
        }

        /// <summary>Lock a control and all its current children with their present colours.</summary>
        public static void LockTree(Control root)
        {
            foreach (Control c in Walk(root))
                Lock(c, c.BackColor, c.ForeColor);
        }

        static IEnumerable<Control> Walk(Control root)
        {
            yield return root;
            foreach (Control c in root.Controls)
                foreach (var d in Walk(c))
                    yield return d;
        }
    }
}
