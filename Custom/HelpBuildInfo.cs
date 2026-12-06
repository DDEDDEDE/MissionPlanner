#if !LIB
using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.CustomGcs
{
    internal static class HelpBuildInfo
    {
        const string ReleaseEndpoint = "https://api.github.com/repos/DDEDDEDE/MissionPlanner/releases/latest";
        static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        static readonly Assembly App = typeof(HelpBuildInfo).Assembly;

        internal static bool UseForkUpdates => true;

        internal static void Attach(Control help, params Control[] upstreamUpdates)
        {
            foreach (var control in upstreamUpdates)
                control.Visible = false;
            var build = ReadBuild();
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(10, 4, 10, 2)
            };
            var summary = new Label { AutoSize = true, Text = "브랜치 " + build[0] + "    커밋 " + build[1] + "\n빌드 " + build[2] };
            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
            var button = new Button { Text = "업데이트 확인", AutoSize = true };
            var status = new Label { AutoSize = true, Margin = new Padding(5, 7, 0, 0) };
            button.Click += async (s, e) =>
            {
                button.Enabled = false;
                status.Text = "확인 중…";
                var result = await CheckAsync(build[3]);
                if (help.IsDisposed) return;
                status.Text = result;
                button.Enabled = true;
            };
            actions.Controls.Add(button);
            actions.Controls.Add(status);
            panel.Controls.Add(summary);
            panel.Controls.Add(actions);
            help.Controls.Add(panel);
            panel.BringToFront();
        }

        static string[] ReadBuild()
        {
            var values = new[] { "알 수 없음", "알 수 없음", "알 수 없음", "" };
            using (var stream = App.GetManifestResourceStream("MissionPlanner.CustomGcs.build_info.txt"))
            {
                if (stream == null) return values;
                using (var reader = new StreamReader(stream))
                    for (int i = 0; i < values.Length; i++)
                    {
                        var value = reader.ReadLine();
                        if (!string.IsNullOrWhiteSpace(value) && value != "-") values[i] = value.Trim();
                    }
            }
            return values;
        }

        static async Task<string> CheckAsync(string buildTag)
        {
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, ReleaseEndpoint))
                {
                    request.Headers.UserAgent.ParseAdd("MissionPlanner-CustomGcs/1.0");
                    request.Headers.Accept.ParseAdd("application/vnd.github+json");
                    using (var response = await Http.SendAsync(request))
                    {
                        if (response.StatusCode == HttpStatusCode.NotFound)
                            return "공개 최신 릴리스를 찾을 수 없습니다.";
                        if (!response.IsSuccessStatusCode)
                            return "업데이트 확인 실패 (HTTP " + (int)response.StatusCode + ")";
                        var tag = JObject.Parse(await response.Content.ReadAsStringAsync()).Value<string>("tag_name");
                        if (string.IsNullOrWhiteSpace(tag))
                            return "공개 최신 릴리스를 찾을 수 없습니다.";
                        return CompareRelease(buildTag, tag);
                    }
                }
            }
            catch (TaskCanceledException) { return "업데이트 확인 시간이 초과되었습니다."; }
            catch (HttpRequestException) { return "네트워크 연결을 확인하세요."; }
            catch (Newtonsoft.Json.JsonException) { return "릴리스 정보를 읽을 수 없습니다."; }
        }

        internal static string CompareRelease(string localTag, string remoteTag)
        {
            var declared = App.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
            if (!TryVersion(localTag, out var local, out var localPrerelease))
            {
                localTag = declared;
                if (!TryVersion(localTag, out local, out localPrerelease))
                    return "최신 릴리스 " + remoteTag + " · 현재 버전 비교 불가";
            }
            if (!TryVersion(remoteTag, out var latest, out var remotePrerelease))
                return "최신 릴리스 " + remoteTag + " · 태그 버전 비교 불가";

            int comparison = latest.CompareTo(local);
            if (comparison == 0)
                comparison = ComparePrerelease(remotePrerelease, localPrerelease);
            var versions = $"현재 {localTag} · 릴리스 {remoteTag}";
            return (comparison > 0 ? "업데이트 있음" : comparison == 0 ? "최신 릴리스와 동일" : "현재 빌드가 더 최신") +
                   " · " + versions;
        }

        static bool TryVersion(string tag, out Version version, out string prerelease)
        {
            version = null;
            prerelease = "";
            var match = Regex.Match(tag?.Trim() ?? "",
                @"^(?:v)?(\d+(?:\.\d+){1,3})(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z.-]+)?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var parsed)) return false;
            version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), Math.Max(0, parsed.Revision));
            prerelease = match.Groups[2].Value;
            return true;
        }

        static int ComparePrerelease(string first, string second)
        {
            if (first.Length == 0 || second.Length == 0) return second.Length.CompareTo(first.Length);
            var a = first.Split('.');
            var b = second.Split('.');
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                bool numberA = ulong.TryParse(a[i], NumberStyles.None, CultureInfo.InvariantCulture, out var x);
                bool numberB = ulong.TryParse(b[i], NumberStyles.None, CultureInfo.InvariantCulture, out var y);
                int result = numberA && numberB ? x.CompareTo(y) :
                    numberA != numberB ? (numberA ? -1 : 1) : string.CompareOrdinal(a[i], b[i]);
                if (result != 0) return result;
            }
            return a.Length.CompareTo(b.Length);
        }
    }
}
#endif
