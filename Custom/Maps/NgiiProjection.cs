#if !LIB
using System;
using System.Threading;
using GeoAPI.CoordinateSystems;
using GeoAPI.CoordinateSystems.Transformations;
using GMap.NET;
using ProjNet.CoordinateSystems;
using ProjNet.CoordinateSystems.Transformations;

namespace MissionPlanner.CustomGcs
{
    internal sealed class NgiiProjection : PureProjection
    {
        internal static readonly NgiiProjection Instance = new NgiiProjection();

        const double OriginX = -200000.0, OriginY = 4000000.0;
        const double MatrixSpan = 32024123.62;
        const string Korea2000 = "PROJCS[\"Korea 2000 / Unified CS\"," +
            "GEOGCS[\"Korea 2000\",DATUM[\"Geocentric Datum of Korea\",SPHEROID[\"GRS 1980\",6378137,298.257222101]]," +
            "PRIMEM[\"Greenwich\",0],UNIT[\"degree\",0.0174532925199433]]," +
            "PROJECTION[\"Transverse_Mercator\"],PARAMETER[\"latitude_of_origin\",38]," +
            "PARAMETER[\"central_meridian\",127.5],PARAMETER[\"scale_factor\",0.9996]," +
            "PARAMETER[\"false_easting\",1000000],PARAMETER[\"false_northing\",2000000],UNIT[\"metre\",1]]";

        // ProjNET transformation objects are mutable, so each map thread gets its own pair.
        readonly ThreadLocal<ICoordinateTransformation> _project = new ThreadLocal<ICoordinateTransformation>(
            () => Transform(GeographicCoordinateSystem.WGS84, new CoordinateSystemFactory().CreateFromWkt(Korea2000)));
        readonly ThreadLocal<ICoordinateTransformation> _unproject = new ThreadLocal<ICoordinateTransformation>(
            () => Transform(new CoordinateSystemFactory().CreateFromWkt(Korea2000), GeographicCoordinateSystem.WGS84));

        static ICoordinateTransformation Transform(ICoordinateSystem source, ICoordinateSystem destination) =>
            new CoordinateTransformationFactory().CreateFromCoordinateSystems(source, destination);

        public override GSize TileSize => new GSize(256, 256);
        public override double Axis => 6378137.0;
        public override double Flattening => 1 / 298.257222101;
        public override RectLatLng Bounds => RectLatLng.FromLTRB(123, 44, 134, 32);

        static double Resolution(int zoom) => 2088.96 * Math.Pow(2, 5 - zoom);

        public override GPoint FromLatLngToPixel(double lat, double lng, int zoom)
        {
            var xy = _project.Value.MathTransform.Transform(new[] { Clip(lng, 123, 134), Clip(lat, 32, 44) });
            var resolution = Resolution(zoom);
            return new GPoint((long)Math.Round((xy[0] - OriginX) / resolution),
                (long)Math.Round((OriginY - xy[1]) / resolution));
        }

        public override PointLatLng FromPixelToLatLng(long x, long y, int zoom)
        {
            var resolution = Resolution(zoom);
            var ll = _unproject.Value.MathTransform.Transform(new[] { OriginX + x * resolution, OriginY - y * resolution });
            return new PointLatLng(ll[1], ll[0]);
        }

        public override GSize GetTileMatrixMinXY(int zoom) => new GSize(0, 0);

        public override GSize GetTileMatrixMaxXY(int zoom)
        {
            long max = (long)Math.Ceiling(MatrixSpan / (Resolution(zoom) * TileSize.Width)) - 1;
            return new GSize(max, max);
        }

        public override double GetGroundResolution(int zoom, double latitude) => Resolution(zoom);
    }
}
#endif
