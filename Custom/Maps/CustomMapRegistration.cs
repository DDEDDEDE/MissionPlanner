#if !LIB
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using GMap.NET.MapProviders;
using GMap.NET.WindowsForms;
using MissionPlanner.Controls;
using MissionPlanner.GCSViews;
using MissionPlanner.Utilities;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    internal static class CustomMapRegistration
    {
        static readonly KeyedTileProvider[] Keyed =
        {
            VWorldProvider.Instance, VWorldSatelliteProvider.Instance, VWorldHybridProvider.Instance, NgiiProvider.Instance
        };
        static readonly KeyedTileProvider[] KeyInputs = { VWorldProvider.Instance, NgiiProvider.Instance };
        static readonly HashSet<KeyedTileProvider> Active = new HashSet<KeyedTileProvider>();
        static Timer _watch;
        static bool _editing;

        internal static void Register()
        {
            if (_watch != null) return;
            var type = typeof(GMapProviders);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            // Runtime providers use the same two lookup tables as built-in providers.
            var byGuid = (Dictionary<Guid, GMapProvider>)type.GetField("Hash", flags).GetValue(null);
            var byId = (Dictionary<int, GMapProvider>)type.GetField("DbHash", flags).GetValue(null);
            foreach (var provider in Keyed.Cast<GMapProvider>().Concat(new[] { EsriWorldImageryProvider.Instance }))
            {
                GMapProviders.List.Add(provider);
                byGuid.Add(provider.Id, provider);
                byId.Add(provider.DbId, provider);
            }
            foreach (var provider in Keyed)
                provider.Key = Settings.Instance[provider.Setting]?.Trim();

            SoftwareConfig.AddPluginViewPage(typeof(MapApiKeyPage), "지도 API 키");
            _watch = new Timer { Interval = 350 };
            _watch.Tick += (s, e) => WatchSelection();
            _watch.Start();
            Application.ApplicationExit += (s, e) => _watch.Dispose();
        }

        static IEnumerable<GMapControl> Maps(Control parent, bool visibleOnly)
        {
            if (parent == null || parent.IsDisposed || visibleOnly && !parent.Visible) yield break;
            if (parent is GMapControl map)
            {
                yield return map;
                yield break;
            }
            foreach (Control child in parent.Controls)
                foreach (var descendant in Maps(child, visibleOnly))
                    yield return descendant;
        }

        static void WatchSelection()
        {
            var owner = MainV2.instance;
            if (_editing || owner == null || !owner.Enabled || !owner.Visible || owner.WindowState == FormWindowState.Minimized)
                return;

            var selected = Maps(owner, true).Select(map => map.MapProvider).OfType<KeyedTileProvider>().Distinct().ToArray();
            var missing = selected.FirstOrDefault(provider => !Active.Contains(provider) && provider.Key.Length == 0);
            Active.Clear();
            Active.UnionWith(selected);
            if (missing != null)
                EditKeys(owner, missing);
        }

        internal static void EditKeys(IWin32Window owner, KeyedTileProvider focus = null)
        {
            if (_editing) return;
            _editing = true;
            try
            {
                using (var dialog = new Form
                {
                    Text = "지도 API 키", StartPosition = FormStartPosition.CenterParent,
                    FormBorderStyle = FormBorderStyle.FixedDialog, AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximizeBox = false, MinimizeBox = false,
                    ShowInTaskbar = false
                })
                {
                    var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Padding = new Padding(12) };
                    var entries = KeyInputs.ToDictionary(provider => provider, CreateKeyInput);
                    foreach (var entry in entries)
                    {
                        layout.Controls.Add(new Label { Text = entry.Key.Name, AutoSize = true });
                        layout.Controls.Add(entry.Value);
                    }
                    var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
                    var save = new Button { Text = "저장", DialogResult = DialogResult.OK };
                    var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel };
                    buttons.Controls.AddRange(new Control[] { save, cancel });
                    layout.Controls.Add(buttons, 0, KeyInputs.Length);
                    layout.SetColumnSpan(buttons, 2);
                    dialog.Controls.Add(layout);
                    dialog.AcceptButton = save;
                    dialog.CancelButton = cancel;
                    if (focus != null) dialog.ActiveControl = entries[KeyInputs.First(provider => provider.Setting == focus.Setting)];
                    if (dialog.ShowDialog(owner) != DialogResult.OK) return;

                    try { SaveKeys(entries.ToDictionary(entry => entry.Key, entry => entry.Value.Text)); }
                    catch (Exception)
                    {
                        CustomMessageBox.Show("지도 API 키를 저장하지 못했습니다.", dialog.Text);
                    }
                }
            }
            finally { _editing = false; }
        }

        static TextBox CreateKeyInput(KeyedTileProvider provider) => new TextBox
        {
            Text = provider.Key, UseSystemPasswordChar = true, Width = 280, MaxLength = 256
        };

        static void SaveKeys(Dictionary<KeyedTileProvider, string> inputs)
        {
            var changed = inputs.ToDictionary(entry => entry.Key, entry => entry.Value.Trim())
                .Where(entry => entry.Key.Key != entry.Value).ToArray();
            if (changed.Length == 0) return;
            var settings = Settings.Instance;
            foreach (var entry in changed) settings[entry.Key.Setting] = entry.Value;
            try { settings.Save(); }
            catch
            {
                foreach (var entry in changed) settings[entry.Key.Setting] = entry.Key.Key;
                throw;
            }
            foreach (var entry in changed)
                foreach (var provider in Keyed.Where(provider => provider.Setting == entry.Key.Setting))
                    provider.Key = entry.Value;
            foreach (var map in Maps(MainV2.instance, false).Where(map => map.IsHandleCreated).ToArray())
                if (map.MapProvider is KeyedTileProvider selected &&
                    changed.Any(entry => entry.Key.Setting == selected.Setting)) map.ReloadMap();
        }
    }

    public sealed class MapApiKeyPage : MyUserControl
    {
        public MapApiKeyPage()
        {
            var edit = new Button { Text = "지도 API 키", AutoSize = true, Left = 12, Top = 12 };
            edit.Click += (s, e) => CustomMapRegistration.EditKeys(FindForm());
            Controls.Add(edit);
        }
    }
}
#endif
