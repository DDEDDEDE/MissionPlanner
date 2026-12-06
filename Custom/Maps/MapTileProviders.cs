#if !LIB
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.Projections;

namespace MissionPlanner.CustomGcs
{
    internal abstract class CustomTileProvider : GMapProvider
    {
        readonly GMapProvider[] _overlays;

        protected CustomTileProvider(string name, string copyright, int minZoom, int maxZoom)
        {
            Name = name;
            Copyright = copyright;
            MinZoom = minZoom;
            MaxZoom = maxZoom;
            _overlays = new GMapProvider[] { this };
        }

        public override string Name { get; }
        public override GMapProvider[] Overlays => _overlays;
        public override PureProjection Projection => MercatorProjection.Instance;
    }

    internal abstract class KeyedTileProvider : CustomTileProvider
    {
        // The upstream HTTP helper traces request URLs. Keyed tiles must keep URLs out of diagnostics.
        static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        string _key = "";

        protected KeyedTileProvider(string name, string copyright, string setting, int minZoom, int maxZoom)
            : base(name, copyright, minZoom, maxZoom)
        {
            Setting = setting;
        }

        internal string Setting { get; }
        internal string Key { get => Volatile.Read(ref _key); set => Volatile.Write(ref _key, value ?? ""); }

        protected abstract string TileUrl(GPoint position, int zoom, string escapedKey);

        public override PureImage GetTileImage(GPoint pos, int zoom)
        {
            var key = Key;
            if (key.Length == 0 || zoom < MinZoom || zoom > MaxZoom || TileImageProxy == null)
                return null;

            MemoryStream data = null;
            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, TileUrl(pos, zoom, Uri.EscapeDataString(key))))
                {
                    request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                    using (var response = Client.SendAsync(request).GetAwaiter().GetResult())
                    {
                        if (!response.IsSuccessStatusCode ||
                            response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
                            return null;
                        var bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                        data = new MemoryStream(bytes, false);
                    }
                }

                var image = TileImageProxy.FromStream(data);
                if (image != null)
                {
                    image.Data = data;
                    data.Position = 0;
                    data = null;
                }
                return image;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException ||
                ex is IOException || ex is ArgumentException)
            {
                return null;
            }
            finally { data?.Dispose(); }
        }
    }

    internal sealed class VWorldProvider : KeyedTileProvider
    {
        static readonly Guid ProviderId = new Guid("8589d368-d2a3-465a-8609-e03c8a16d8d6");
        internal static readonly VWorldProvider Instance = new VWorldProvider();
        public override Guid Id => ProviderId;

        VWorldProvider() : base("VWorld", "© VWorld", "Custom_VWorldKey", 6, 19) { }

        protected override string TileUrl(GPoint position, int zoom, string escapedKey) =>
            FormattableString.Invariant($"https://api.vworld.kr/req/wmts/1.0.0/{escapedKey}/Base/{zoom}/{position.Y}/{position.X}.png");
    }

    internal sealed class VWorldSatelliteProvider : KeyedTileProvider
    {
        internal static readonly VWorldSatelliteProvider Instance = new VWorldSatelliteProvider();
        public override Guid Id { get; } = new Guid("9e361e60-fb5a-4244-bf89-8518dfa41377");

        VWorldSatelliteProvider() : base("VWorld Satellite", "© VWorld", "Custom_VWorldKey", 6, 19) { }

        protected override string TileUrl(GPoint position, int zoom, string escapedKey) =>
            FormattableString.Invariant($"https://api.vworld.kr/req/wmts/1.0.0/{escapedKey}/Satellite/{zoom}/{position.Y}/{position.X}.jpeg");
    }

    internal sealed class VWorldHybridProvider : KeyedTileProvider
    {
        internal static readonly VWorldHybridProvider Instance = new VWorldHybridProvider();
        public override Guid Id { get; } = new Guid("153fd5d1-2924-4dfe-9f10-e6658e09ccc4");
        public override GMapProvider[] Overlays { get; }

        VWorldHybridProvider() : base("VWorld Hybrid", "© VWorld", "Custom_VWorldKey", 6, 19)
        {
            Overlays = new GMapProvider[] { VWorldSatelliteProvider.Instance, this };
        }

        protected override string TileUrl(GPoint position, int zoom, string escapedKey) =>
            FormattableString.Invariant($"https://api.vworld.kr/req/wmts/1.0.0/{escapedKey}/Hybrid/{zoom}/{position.Y}/{position.X}.png");
    }

    internal sealed class NgiiProvider : KeyedTileProvider
    {
        static readonly Guid ProviderId = new Guid("78520617-4ca9-4d9f-a597-f00540f880db");
        internal static readonly NgiiProvider Instance = new NgiiProvider();
        public override Guid Id => ProviderId;

        NgiiProvider() : base("NGII", "© 국토지리정보원", "Custom_NgiiKey", 5, 18)
        {
            Area = Projection.Bounds;
        }

        public override PureProjection Projection => NgiiProjection.Instance;

        protected override string TileUrl(GPoint position, int zoom, string escapedKey) =>
            FormattableString.Invariant($"https://map.ngii.go.kr/openapi/Gettile.do?apikey={escapedKey}&service=WMTS&request=GetTile&version=1.0.0&layer=korean_map&style=korean&format=image/png&tilematrixset=korean&tilematrix=L{zoom:00}&tilerow={position.Y}&tilecol={position.X}");
    }

    internal sealed class EsriWorldImageryProvider : CustomTileProvider
    {
        static readonly Guid ProviderId = new Guid("d3c8bdfc-fcad-48d2-bf0f-9689acac808e");
        internal static readonly EsriWorldImageryProvider Instance = new EsriWorldImageryProvider();
        public override Guid Id => ProviderId;

        EsriWorldImageryProvider() : base("Esri World Imagery",
            "© Esri, Vantor, Earthstar Geographics, GIS User Community", 0, 23) { }

        public override PureImage GetTileImage(GPoint pos, int zoom) =>
            GetTileImageUsingHttp(FormattableString.Invariant(
                $"https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{zoom}/{pos.Y}/{pos.X}"));
    }
}
#endif
