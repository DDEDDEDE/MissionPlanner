#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using GMap.NET;
using GMap.NET.Projections;
using GMap.NET.WindowsForms;

namespace MissionPlanner.CustomGcs
{
    internal static class Map3DNgii
    {
        const int Size = 256;
        const int Step = 16;
        static readonly SemaphoreSlim Requests = new SemaphoreSlim(4);

        internal static byte[] GetTile(string request)
        {
            var path = new Uri(request).AbsolutePath.Split('/');
            var provider = NgiiProvider.Instance;
            if (path.Length != 4 || !path[3].EndsWith(".png", StringComparison.Ordinal) ||
                !int.TryParse(path[1], out var zoom) || zoom < 5 || zoom > 19 ||
                !int.TryParse(path[2], out var x) ||
                !int.TryParse(Path.GetFileNameWithoutExtension(path[3]), out var y) ||
                x < 0 || y < 0 || x >= (1 << zoom) || y >= (1 << zoom) || provider.Key.Length == 0) return null;

            Requests.Wait();
            try { return Reproject(provider, x, y, zoom); }
            finally { Requests.Release(); }
        }

        static byte[] Reproject(NgiiProvider provider, int x, int y, int zoom)
        {
            var mercator = MercatorProjection.Instance;
            var bounds = provider.Projection.Bounds;
            var upper = mercator.FromPixelToLatLng(x * Size, y * Size, zoom);
            var lower = mercator.FromPixelToLatLng((x + 1) * Size, (y + 1) * Size, zoom);
            if (lower.Lat > bounds.Top || upper.Lat < bounds.Bottom ||
                lower.Lng < bounds.Left || upper.Lng > bounds.Right) return null;
            var sourceZoom = Math.Max(provider.MinZoom, zoom - 1);

            var tiles = new Dictionary<GPoint, Bitmap>();
            try
            {
                using (var result = new Bitmap(Size, Size, PixelFormat.Format32bppArgb))
                {
                    for (var row = 0; row < Size; row++)
                    {
                        var left = mercator.FromPixelToLatLng(x * Size, y * Size + row, zoom);
                        if (left.Lat < bounds.Bottom || left.Lat > bounds.Top) continue;
                        for (var col = 0; col < Size; col += Step)
                        {
                            var from = mercator.FromPixelToLatLng(x * Size + col, y * Size + row, zoom);
                            var to = mercator.FromPixelToLatLng(x * Size + col + Step, y * Size + row, zoom);
                            if (to.Lng < bounds.Left || from.Lng > bounds.Right) continue;
                            var a = provider.Projection.FromLatLngToPixel(from.Lat, from.Lng, sourceZoom);
                            var b = provider.Projection.FromLatLngToPixel(to.Lat, to.Lng, sourceZoom);
                            for (var i = 0; i < Step; i++)
                            {
                                var lng = from.Lng + (to.Lng - from.Lng) * i / Step;
                                if (lng < bounds.Left || lng > bounds.Right) continue;
                                var px = a.X + (b.X - a.X) * i / Step;
                                var py = a.Y + (b.Y - a.Y) * i / Step;
                                var tile = new GPoint(px / Size, py / Size);
                                if (!tiles.TryGetValue(tile, out var image))
                                {
                                    using (var data = GMaps.Instance.GetImageFrom(provider, tile, sourceZoom, out _) as GMapImage)
                                        image = data == null ? null : new Bitmap(data.Img);
                                    tiles.Add(tile, image);
                                }
                                if (image != null)
                                    result.SetPixel(col + i, row, image.GetPixel((int)(px % Size), (int)(py % Size)));
                            }
                        }
                    }
                    if (!System.Linq.Enumerable.Any(tiles.Values, image => image != null)) return null;
                    using (var png = new MemoryStream())
                    {
                        result.Save(png, ImageFormat.Png);
                        return png.ToArray();
                    }
                }
            }
            finally
            {
                foreach (var image in tiles.Values) image?.Dispose();
            }
        }
    }
}
#endif
