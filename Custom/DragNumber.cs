#if !LIB
using System;
using System.Globalization;
using System.Windows.Forms;

namespace MissionPlanner.CustomGcs
{
    internal sealed class DragNumber : TextBox
    {
        internal event Action<double> Preview;
        internal event Action<double> Committed;
        bool _edited;
        bool _displaying;
        readonly double _step;

        internal DragNumber(double step = 1)
        {
            _step = step;
            Width = 68;
            EnableDragFrom(this);
            TextChanged += (s, e) =>
            {
                if (_displaying) return;
                _edited = true;
                if (TryRead(out var number)) Preview?.Invoke(number);
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter || Committed == null || ReadOnly) return;
                _edited = true;
                Commit();
                e.SuppressKeyPress = true;
            };
        }

        internal bool TryRead(out double value) =>
            (double.TryParse(Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
             double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) &&
            value >= -float.MaxValue && value <= float.MaxValue;

        internal void Display(double value)
        {
            _displaying = true;
            _edited = false;
            try { Text = value.ToString("0.##", CultureInfo.CurrentCulture); }
            finally { _displaying = false; }
        }

        internal void EnableDragFrom(Control control) =>
            Wire(control, () => Enabled && !ReadOnly && TryRead(out var number) ? (double?)number : null, SetEdited, Commit, _step);

        void SetEdited(double value)
        {
            _edited = true;
            Text = value.ToString("0.##", CultureInfo.CurrentCulture);
        }

        void Commit()
        {
            if (!_edited) return;
            _edited = false;
            if (TryRead(out var value)) Committed?.Invoke(value);
        }

        internal static void EnableInteger(TextBox input) =>
            Wire(input, () => int.TryParse(input.Text, out var value) ? (double?)value : null,
                value => input.Text = Math.Max(int.MinValue, Math.Min(int.MaxValue, Math.Truncate(value)))
                    .ToString(CultureInfo.CurrentCulture), () => { }, 1);

        static void Wire(Control control, Func<double?> read, Action<double> update, Action commit, double step)
        {
            double? initial = null;
            int startY = 0;
            bool moved = false;
            control.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                initial = read();
                startY = e.Y;
                moved = false;
            };
            control.MouseMove += (s, e) =>
            {
                if (!initial.HasValue) return;
                int ticks = (startY - e.Y) / 4;
                if (ticks == 0 && !moved) return;
                moved = true;
                var keys = ModifierKeys;
                double scale = (keys & Keys.Shift) != 0 ? 10 : (keys & Keys.Control) != 0 ? 0.1 : 1;
                update(initial.Value + ticks * step * scale);
            };
            control.MouseUp += (s, e) =>
            {
                initial = null;
                if (moved && e.Button == MouseButtons.Left) commit();
                moved = false;
            };
            control.MouseCaptureChanged += (s, e) =>
            {
                if (!control.Capture) initial = null;
            };
        }
    }
}
#endif
