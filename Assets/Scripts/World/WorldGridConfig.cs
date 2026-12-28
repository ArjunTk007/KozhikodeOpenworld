using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Defines the 12 km x 8 km (96 x 1 km^2 chunks) world coordinate grid for Kozhikode + Churam.
    /// Chunks 01..64 form the 8x8 coastal/city grid; Chunks 65..96 extend 4 km East
    /// for Kovoor / Medical College, Countryside, and Mini Thamarassery Churam.
    /// +X = East, +Z = North.
    /// </summary>
    public static class WorldGridConfig
    {
        public const int BaseColumns = 8;
        public const int EastExtensionColumns = 4;
        public const int GridColumns = BaseColumns + EastExtensionColumns;
        public const int GridRows = 8;
        public const int TotalChunks = GridColumns * GridRows;
        public const float ChunkSizeMeters = 1000f;
        public const float WorldWidthMeters = GridColumns * ChunkSizeMeters;
        public const float WorldLengthMeters = GridRows * ChunkSizeMeters;

        /// <summary>
        /// Converts a 1-based chunk ID (1..96) into (column 0..11 West->East, rowFromNorth 0..7 North->South).
        /// Preserves Chunks 01..64 in columns 0..7 without renumbering existing scenes.
        /// </summary>
        public static (int col, int rowFromNorth) GetGridCoords(int chunkId)
        {
            int clamped = Mathf.Clamp(chunkId, 1, TotalChunks);
            if (clamped <= BaseColumns * GridRows)
            {
                int index = clamped - 1;
                return (index % BaseColumns, index / BaseColumns);
            }

            int extIndex = clamped - (BaseColumns * GridRows) - 1;
            int col = BaseColumns + (extIndex % EastExtensionColumns);
            int rowFromNorth = extIndex / EastExtensionColumns;
            return (col, rowFromNorth);
        }

        /// <summary>
        /// Converts grid coordinates (col 0..11, rowFromNorth 0..7) to 1-based chunk ID (1..96).
        /// </summary>
        public static int GetChunkId(int col, int rowFromNorth)
        {
            if (col < 0 || col >= GridColumns || rowFromNorth < 0 || rowFromNorth >= GridRows)
            {
                return -1;
            }

            if (col < BaseColumns)
            {
                return rowFromNorth * BaseColumns + col + 1;
            }

            return (BaseColumns * GridRows) + rowFromNorth * EastExtensionColumns + (col - BaseColumns) + 1;
        }

        /// <summary>
        /// Returns the South-West world-space origin of the given chunk ID (1..64).
        /// </summary>
        public static Vector3 GetChunkWorldOrigin(int chunkId)
        {
            var (col, rowFromNorth) = GetGridCoords(chunkId);
            int rowFromSouth = (GridRows - 1) - rowFromNorth;
            return new Vector3(col * ChunkSizeMeters, 0f, rowFromSouth * ChunkSizeMeters);
        }

        /// <summary>
        /// Returns the world-space center (Y = 0) of the given chunk ID (1..64).
        /// </summary>
        public static Vector3 GetChunkCenter(int chunkId)
        {
            Vector3 origin = GetChunkWorldOrigin(chunkId);
            return origin + new Vector3(ChunkSizeMeters * 0.5f, 0f, ChunkSizeMeters * 0.5f);
        }

        /// <summary>
        /// Maps a world position to its 1-based chunk ID (1..64), or -1 if outside the 8x8 km map.
        /// </summary>
        public static int WorldToChunkId(Vector3 worldPos)
        {
            if (worldPos.x < 0f || worldPos.x >= WorldWidthMeters ||
                worldPos.z < 0f || worldPos.z >= WorldLengthMeters)
            {
                return -1;
            }

            int col = Mathf.FloorToInt(worldPos.x / ChunkSizeMeters);
            int rowFromSouth = Mathf.FloorToInt(worldPos.z / ChunkSizeMeters);
            int rowFromNorth = (GridRows - 1) - rowFromSouth;
            return GetChunkId(col, rowFromNorth);
        }
    }
}
