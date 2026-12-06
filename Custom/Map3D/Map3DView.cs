#if !LIB
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using MissionPlanner.Utilities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.CustomGcs
{
    internal sealed class Map3DView : UserControl
    {
        const string NgiiUrl = "https://ngii.map3d.local/";
        static readonly string Folder = Path.Combine(Settings.GetRunningDirectory(), "Map3D");
        static readonly log4net.ILog Log = log4net.LogManager.GetLogger(typeof(Map3DView));
        readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        Uri _page;

        internal event Action<JObject> Message;
        internal bool Ready { get; private set; }
        internal static string VWorldKey => VWorldProvider.Instance.Key;
        internal static string IonToken => Settings.Instance.GetString("CesiumIonToken");
        internal static string Imagery
        {
            get
            {
                switch (Settings.Instance["Map3DImagery"])
                {
                    case "esri": return "esri";
                    case "ngii": return NgiiProvider.Instance.Key.Length > 0 ? "ngii" : "esri";
                    default: return VWorldKey.Length > 0 ? "vworld" : "esri";
                }
            }
        }

        internal Map3DView() => Controls.Add(_web);

        internal async Task InitializeAsync()
        {
            var environment = await CoreWebView2Environment.CreateAsync(null,
                Path.Combine(Settings.GetUserDataDirectory(), "webview2"));
            if (IsDisposed) return;
            await _web.EnsureCoreWebView2Async(environment);
            if (IsDisposed) return;
            var core = _web.CoreWebView2;
            var referer = Settings.Instance.GetString("VWorldReferer")?.Trim();
            if (!string.IsNullOrEmpty(referer) && !referer.Contains("://")) referer = "https://" + referer;
            var host = Uri.TryCreate(referer, UriKind.Absolute, out var origin) &&
                origin.HostNameType == UriHostNameType.Dns && origin.Host != "ngii.map3d.local"
                ? origin.IdnHost : "map3d.local";
            _page = new Uri("https://" + host + "/map3d.html");
            core.SetVirtualHostNameToFolderMapping(host, Folder, CoreWebView2HostResourceAccessKind.DenyCors);
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.NavigationStarting += (s, e) => e.Cancel = !IsPage(e.Uri);
            core.NewWindowRequested += (s, e) => e.Handled = true;
            core.WebMessageReceived += OnMessage;
            core.AddWebResourceRequestedFilter(NgiiUrl + "*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnNgiiTile;
            Reload();
        }

        bool IsPage(string source) =>
            Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
            uri.GetLeftPart(UriPartial.Path) == _page.AbsoluteUri;

        internal void Reload()
        {
            if (_page == null || IsDisposed) return;
            Ready = false;
            var engine = Imagery == "vworld" && Settings.Instance["Map3DEngine"] != "cesium" ? "vworld" : "cesium";
            var domain = _page.GetLeftPart(UriPartial.Authority);
            _web.CoreWebView2.Navigate(_page.AbsoluteUri + "?engine=" + engine +
                "&key=" + Uri.EscapeDataString(engine == "vworld" ? VWorldKey : "") +
                "&domain=" + Uri.EscapeDataString(domain));
        }

        void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!IsPage(e.Source)) return;
            try
            {
                var message = JObject.Parse(e.WebMessageAsJson);
                switch ((string)message["type"])
                {
                    case "loaded":
                        var home = MainV2.comPort.MAV.cs.HomeLocation;
                        var hasHome = home.Lat != 0 || home.Lng != 0;
                        Send(new
                        {
                            type = "init", key = VWorldKey, ionToken = IonToken, imagery = Imagery, ngiiUrl = NgiiUrl,
                            models = Directory.EnumerateFiles(Path.Combine(Folder, "models"), "*.glb")
                                .Select(Path.GetFileNameWithoutExtension).ToArray(),
                            lat = hasHome ? home.Lat : 37.5, lng = hasHome ? home.Lng : 127.0
                        });
                        return;
                    case "ready":
                        Ready = true;
                        break;
                }
                if (Ready) Message?.Invoke(message);
            }
            catch (Exception ex)
            {
                Log.Debug("Map3D message failed", ex);
            }
        }

        internal void Send(object message) => SendJson(JsonConvert.SerializeObject(message));
        internal void SetImagery() => Send(new { type = "imagery", src = Imagery, ngiiUrl = NgiiUrl });

        internal void SendJson(string json)
        {
            if (!IsDisposed) _web.CoreWebView2?.PostWebMessageAsJson(json);
        }

        async void OnNgiiTile(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var environment = _web.CoreWebView2.Environment;
            var deferral = e.GetDeferral();
            try
            {
                var uri = e.Request.Uri;
                var png = await Task.Run(() => Map3DNgii.GetTile(uri));
                if (!IsDisposed)
                    e.Response = environment.CreateWebResourceResponse(
                        png == null ? null : new MemoryStream(png, false), png == null ? 404 : 200,
                        png == null ? "Not Found" : "OK", "Content-Type: image/png\r\nAccess-Control-Allow-Origin: *");
            }
            catch (Exception ex)
            {
                Log.Debug("Map3D NGII response failed", ex);
            }
            finally { deferral.Complete(); }
        }
    }
}
#endif
