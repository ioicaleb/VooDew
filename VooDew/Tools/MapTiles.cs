using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Extensions;
using StardewValley.TerrainFeatures;
using VooDew.Core;

namespace VooDew.Tools;

/// <summary>Which tiles of a map can be stood on, and where to arrive on it.</summary>
internal static class MapTiles
{
    public static TileState State(GameLocation location, int x, int y)
    {
        xTile.Layers.Layer back = location.Map.RequireLayer("Back");
        return x < 0 || y < 0 || x >= back.LayerWidth || y >= back.LayerHeight || back.Tiles[x, y] == null ? TileState.OffMap
            : location.isTilePassable(new Vector2(x, y)) && !HasPlant(location, x, y) ? TileState.Open
            : TileState.Blocked;
    }

    /// <summary>Whether a bush or tree is on the tile. They aren't part of the map's own tiles. Trees on the farm are
    /// left out, since they're different in every save.</summary>
    private static bool HasPlant(GameLocation location, int x, int y)
    {
        var tile = new Rectangle(x * Game1.tileSize, y * Game1.tileSize, Game1.tileSize, Game1.tileSize);
        return location.largeTerrainFeatures.Any(p => !p.isPassable() && p.getBoundingBox().Intersects(tile))
            || (location is not Farm && location.terrainFeatures.TryGetValue(new Vector2(x, y), out TerrainFeature? plant)
                && plant is Tree or FruitTree && !plant.isPassable());
    }

    /// <summary>The open tile closest to a spot, or the spot itself if the map has none. Doesn't choose exits, which
    /// would send the player off the map.</summary>
    public static Point NearestOpen(GameLocation location, Point spot)
    {
        xTile.Layers.Layer back = location.Map.RequireLayer("Back");
        Point start = new(Math.Clamp(spot.X, 0, back.LayerWidth - 1), Math.Clamp(spot.Y, 0, back.LayerHeight - 1));
        var exits = location.warps.Select(w => new Point(w.X, w.Y)).ToHashSet();
        int reach = Math.Max(back.LayerWidth, back.LayerHeight);
        for (int distance = 0; distance <= reach; distance++)
        {
            for (int dy = -distance; dy <= distance; dy++)
            {
                // Only the edge of the square; the rest was checked already.
                for (int dx = -distance; dx <= distance; dx += Math.Abs(dy) == distance ? 1 : Math.Max(1, distance * 2))
                {
                    Point tile = new(start.X + dx, start.Y + dy);
                    if (!exits.Contains(tile) && State(location, tile.X, tile.Y) == TileState.Open)
                        return tile;
                }
            }
        }
        return spot;
    }

    /// <summary>An open tile where someone arriving on the map would be: its usual spot, or else by an exit, or the middle.</summary>
    public static Point Entrance(GameLocation location)
    {
        int x = 0, y = 0;
        Utility.getDefaultWarpLocation(location.Name, ref x, ref y);
        if (x > 0 || y > 0)
            return NearestOpen(location, new Point(x, y));
        if (location.warps.Count > 0)
            return NearestOpen(location, new Point(location.warps[0].X, location.warps[0].Y));
        xTile.Layers.Layer back = location.Map.RequireLayer("Back");
        return NearestOpen(location, new Point(back.LayerWidth / 2, back.LayerHeight / 2));
    }
}
