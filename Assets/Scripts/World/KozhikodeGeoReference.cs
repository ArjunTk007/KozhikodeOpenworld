using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Converts real-world WGS84 geographic coordinates (latitude/longitude) in Kozhikode
    /// into Unity world coordinates (meters) aligned to the 8 km x 8 km chunk grid.
    /// SW Corner (0, 0, 0) = 11.2220 N, 75.7560 E.
    /// </summary>
    public static class KozhikodeGeoReference
    {
        public const double MinLatitude = 11.2220;
        public const double MinLongitude = 75.7560;
        public const double MaxLatitude = 11.2943;
        public const double MaxLongitude = 75.8659;

        // Metric scale factors at ~11.26 N (Kozhikode).
        public const double MetersPerDegreeLat = 110613.0;
        public const double MetersPerDegreeLon = 109176.0;

        /// <summary>
        /// Converts WGS84 (latitude, longitude) to Unity world (X = East, Z = North).
        /// </summary>
        public static Vector3 LatLonToUnity(double latitude, double longitude, float y = 0f)
        {
            double x = (longitude - MinLongitude) * MetersPerDegreeLon;
            double z = (latitude - MinLatitude) * MetersPerDegreeLat;
            return new Vector3((float)x, y, (float)z);
        }

        /// <summary>
        /// Converts a Unity world position back to WGS84 (latitude, longitude).
        /// </summary>
        public static (double latitude, double longitude) UnityToLatLon(Vector3 worldPos)
        {
            double lat = MinLatitude + (worldPos.z / MetersPerDegreeLat);
            double lon = MinLongitude + (worldPos.x / MetersPerDegreeLon);
            return (lat, lon);
        }

        /// <summary>
        /// Returns true if the given (latitude, longitude) falls inside the 8 km x 8 km Kozhikode map.
        /// </summary>
        public static bool IsInsideMap(double latitude, double longitude)
        {
            Vector3 pos = LatLonToUnity(latitude, longitude);
            return WorldGridConfig.WorldToChunkId(pos) != -1;
        }
    }
}
