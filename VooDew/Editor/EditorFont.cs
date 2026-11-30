using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;

namespace VooDew.Editor;

/// <summary>
/// A copy of the game's small font for the editor. The game draws a few characters as symbols (like @ as an arrow and
/// $ as a coin), but events are full of them, so the copy draws them as they're typed. The game's font isn't changed.
/// </summary>
internal static class EditorFont
{
    /// <summary>The replaced characters, nine rows each, drawn to match the font's capital letters.</summary>
    private static readonly Dictionary<char, string[]> Art = new()
    {
        ['<'] = new[] { "....", "...#", "..#.", ".#..", "#...", ".#..", "..#.", "...#", "...." },
        ['>'] = new[] { "....", "#...", ".#..", "..#.", "...#", "..#.", ".#..", "#...", "...." },
        ['='] = new[] { ".....", ".....", ".....", "#####", ".....", "#####", ".....", ".....", "....." },
        ['@'] = new[] { "..####..", ".#....#.", "#..###.#", "#.#..#.#", "#.#..#.#", "#..####.", "#.......", ".#....#.", "..####.." },
        ['$'] = new[] { "..#..", ".####", "#.#..", "#.#..", ".###.", "..#.#", "..#.#", "####.", "..#.." },
        ['*'] = new[] { ".....", "..#..", "#.#.#", ".###.", "#.#.#", "..#..", ".....", ".....", "....." },
    };

    private const int ArtRows = 9;

    private static SpriteFont? Source;
    private static SpriteFont? Copy;

    /// <summary>The font to draw with. It's the game's own until <see cref="Prepare"/> has made the copy.</summary>
    public static SpriteFont Small => Copy != null && Source == Game1.smallFont ? Copy : Game1.smallFont;

    /// <summary>Makes the copy if needed. Call it while the game is updating, not drawing, since it draws a texture.
    /// Changing languages changes the game's font, so it's made again then.</summary>
    public static void Prepare(IMonitor monitor)
    {
        if (Source == Game1.smallFont)
            return;
        Source = Game1.smallFont;
        try
        {
            Copy = Make(Game1.smallFont);
        }
        catch (Exception ex)
        {
            Copy = null;
            monitor.Log($"Couldn't make the editor's font, so it uses the game's: {ex}", LogLevel.Trace);
        }
    }

    private static SpriteFont? Make(SpriteFont font)
    {
        Dictionary<char, SpriteFont.Glyph> glyphs = font.GetGlyphs();
        if (!glyphs.TryGetValue('H', out SpriteFont.Glyph capital) || capital.BoundsInTexture.Height < ArtRows)
            return null;
        int scale = capital.BoundsInTexture.Height / ArtRows;

        // The game's texture may be compressed, so it's copied by drawing it. The new characters go in a strip below.
        GraphicsDevice device = Game1.graphics.GraphicsDevice;
        int width = font.Texture.Width, oldHeight = font.Texture.Height, height = oldHeight + ArtRows * scale + 4;
        int needed = Art.Values.Sum(rows => rows[0].Length * scale + 2);
        if (needed > width)
            return null;
        var pixels = new Color[width * height];
        RenderTargetBinding[] targets = device.GetRenderTargets();
        using (var target = new RenderTarget2D(device, width, oldHeight))
        using (var batch = new SpriteBatch(device))
        {
            try
            {
                device.SetRenderTarget(target);
                device.Clear(Color.Transparent);
                batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.PointClamp);
                batch.Draw(font.Texture, Vector2.Zero, Color.White);
                batch.End();
            }
            finally
            {
                device.SetRenderTargets(targets);
            }
            target.GetData(pixels, 0, width * oldHeight);
        }

        var bounds = new List<Rectangle>();
        var cropping = new List<Rectangle>();
        var kerning = new List<Vector3>();
        var characters = new List<char>();
        int x = 0, y = oldHeight + 2;
        foreach (SpriteFont.Glyph glyph in glyphs.Values.OrderBy(g => g.Character))
        {
            Rectangle area = glyph.BoundsInTexture, crop = glyph.Cropping;
            var spacing = new Vector3(glyph.LeftSideBearing, glyph.Width, glyph.RightSideBearing);
            if (Art.TryGetValue(glyph.Character, out string[]? rows))
            {
                area = new Rectangle(x, y, rows[0].Length * scale, ArtRows * scale);
                for (int py = 0; py < area.Height; py++)
                {
                    for (int px = 0; px < area.Width; px++)
                    {
                        if (rows[py / scale][px / scale] == '#')
                            pixels[(y + py) * width + x + px] = Color.White;
                    }
                }
                x += area.Width + 2;
                crop = new Rectangle(0, capital.Cropping.Y, area.Width, capital.Cropping.Height);
                spacing = new Vector3(capital.LeftSideBearing, area.Width, capital.RightSideBearing);
            }
            bounds.Add(area);
            cropping.Add(crop);
            kerning.Add(spacing);
            characters.Add(glyph.Character);
        }

        var texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        return new SpriteFont(texture, bounds, cropping, characters, font.LineSpacing, font.Spacing, kerning, font.DefaultCharacter);
    }
}
