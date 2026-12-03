using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

using Flipbook;
using VooDew.Core;

namespace VooDew.Editor;

// The in-game animation tool: shows a character's sprite sheet, builds an animation by clicking frames, sets each
// frame's time and flip, previews the loop, and saves the result as a ready-to-use animation entry.
internal sealed class AnimationTool : IClickableMenu
{
    private const int SheetScale = 2;
    private const int PreviewScale = 4;
    private const int RowHeight = 36;
    // Space left of the sheet for each row's first frame number.
    private const int Gutter = 48;
    // Space above the frame list for the total.
    private const int TotalHeight = 32;
    private const int TimeStep = 50;

    private readonly string actor;
    // The villager's sprite sheet, or null for the farmer, who's drawn in layers by the game's renderer.
    private readonly Texture2D? texture;
    // Farmer frames with nothing drawn on them, which can't be picked.
    private readonly HashSet<int> blank = new();
    private readonly int frameWidth, frameHeight, columns, frameCount;
    private readonly Action<string, AnimationData> save;

    private readonly List<PlayableFrame> frames = new();
    private readonly EditBox nameBox, timeBox;
    private readonly List<(Rectangle Bounds, string Label, Action OnClick, bool Enabled)> buttons = new();
    private Rectangle sheetArea, listArea, previewArea;
    private int sheetScroll, listScroll, selected = -1;
    private bool loop = true, playing = true;
    private int previewIndex;
    private double previewElapsed;
    private string status = "";

    // The event's other actors, to switch to without leaving the tool. Set by the editor; empty from the console.
    public List<string> Choices { get; set; } = new();
    public Action<string>? SwitchTo { get; set; }
    private bool choosing;
    private int choicePage;

    // actor: The character whose sheet is shown, as used in events.
    // texture: Their sprite sheet, or null for the farmer.
    // frameWidth: Pixel width of one frame (16 for most villagers).
    // frameHeight: Pixel height of one frame (32 for most villagers).
    // start: An animation to edit, or null to start empty.
    // save: Writes the finished animation with its ID.
    public AnimationTool(string actor, Texture2D? texture, int frameWidth, int frameHeight, string? name, AnimationData? start, Action<string, AnimationData> save)
        : base(0, 0, 0, 0, showUpperRightCloseButton: true)
    {
        this.actor = actor;
        this.texture = texture;
        this.frameWidth = frameWidth;
        this.frameHeight = frameHeight;
        this.save = save;
        // The farmer's frames are laid out six to a row, like the farmer base sheet.
        columns = texture != null ? Math.Max(1, texture.Width / frameWidth) : 6;
        frameCount = texture != null ? columns * Math.Max(1, texture.Height / frameHeight) : FarmerRenderer.featureXOffsetPerFrame.Length;

        if (texture == null)
            FindBlankFrames();

        nameBox = new EditBox(name ?? "MyAnimation");
        timeBox = new EditBox((start?.Duration ?? 150).ToString());
        if (start != null && AnimationParser.TryParseFrames(start, out List<PlayableFrame> parsed, out _))
        {
            frames.AddRange(parsed);
            loop = start.Loop;
        }
        Layout();
    }

    // Lays out again after Choices or SwitchTo are set.
    public void RefreshLayout() => Layout();

    private int NewFrameTime => int.TryParse(timeBox.Text, out int ms) && ms > 0 ? ms : 150;

    // ---------- layout ----------

    private void Layout()
    {
        width = Math.Min(1240, Game1.uiViewport.Width - 64);
        height = Math.Min(800, Game1.uiViewport.Height - 64);
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
        upperRightCloseButton = new ClickableTextureComponent(new Rectangle(xPositionOnScreen + width - 36, yPositionOnScreen - 8, 48, 48),
            Game1.mouseCursors, new Rectangle(337, 494, 12, 12), 4f);
        buttons.Clear();

        // Beside the title: Change, which lists the event's other actors to switch to.
        List<string> others = Choices.Where(c => !c.Equals(actor, StringComparison.OrdinalIgnoreCase)).ToList();
        if (SwitchTo != null && others.Count > 0)
        {
            int cx = xPositionOnScreen + 48 + (int)Game1.dialogueFont.MeasureString(I18n.Get("tool.title", new { actor })).X;
            cx = Add(cx, yPositionOnScreen + 22, I18n.Get(choosing ? "button.cancel" : "tool.change_actor"), () => choosing = !choosing) + 8;
            if (choosing)
            {
                // The farmer goes first, since it has no command row to select it by. When the names don't all fit,
                // More shows the next ones.
                others = others.OrderBy(o => o.StartsWith("farmer", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
                if (choicePage >= others.Count)
                    choicePage = 0;
                int right = xPositionOnScreen + width - 48;
                string more = I18n.Get("tool.more_actors");
                int moreWidth = (int)EditorFont.Small.MeasureString(more).X + 36;
                int i = choicePage;
                for (; i < others.Count; i++)
                {
                    bool last = i == others.Count - 1;
                    int needed = (int)EditorFont.Small.MeasureString(others[i]).X + 32 + (last && choicePage == 0 ? 0 : moreWidth);
                    if (cx + needed > right && i > choicePage)
                        break;
                    string chosen = others[i];
                    cx = Add(cx, yPositionOnScreen + 22, others[i], () => { choicePage = 0; SwitchTo(chosen); }) + 4;
                }
                if (i < others.Count || choicePage > 0)
                {
                    int next = i < others.Count ? i : 0;
                    Add(cx, yPositionOnScreen + 22, more, () => choicePage = next);
                }
            }
        }

        int x = xPositionOnScreen + 32, top = yPositionOnScreen + 96, bottom = yPositionOnScreen + height - 100;
        int sheetWidth = columns * frameWidth * SheetScale + Gutter + 8;
        sheetArea = new Rectangle(x, top, sheetWidth, bottom - top);

        int rx = sheetArea.Right + 32;
        int previewSize = Math.Max(frameWidth, frameHeight) * PreviewScale + 16;
        previewArea = new Rectangle(rx, top, previewSize, previewSize);
        listArea = new Rectangle(rx, previewArea.Bottom + 8 + TotalHeight, xPositionOnScreen + width - 32 - rx, bottom - previewArea.Bottom - 64 - TotalHeight);

        int labelWidth = (int)Math.Max(EditorFont.Small.MeasureString(I18n.Get("tool.name")).X, EditorFont.Small.MeasureString(I18n.Get("tool.frame_ms")).X);
        nameBox.X = rx + previewSize + 24 + labelWidth + 16; nameBox.Y = top; nameBox.Width = Math.Max(160, xPositionOnScreen + width - 32 - nameBox.X);
        timeBox.X = nameBox.X; timeBox.Y = top + 56; timeBox.Width = 120;
        int bx = rx + previewSize + 24, by = top + 112;
        bx = Add(bx, by, I18n.Get(loop ? "tool.loops" : "tool.plays_once"), () => loop = !loop) + 8;
        Add(bx, by, I18n.Get(playing ? "tool.pause" : "button.play"), () => { playing = !playing; previewIndex = 0; previewElapsed = 0; });

        // Buttons for the selected frame.
        bool has = selected >= 0 && selected < frames.Count;
        bx = rx; by = listArea.Bottom + 12;
        bx = Add(bx, by, $"-{TimeStep}", () => ChangeTime(-TimeStep), has) + 4;
        bx = Add(bx, by, $"+{TimeStep}", () => ChangeTime(TimeStep), has) + 4;
        bx = Add(bx, by, I18n.Get("tool.flip"), () => Replace(f => f with { Flip = !f.Flip }), has) + 4;
        bx = Add(bx, by, I18n.Get("tool.copy"), () => { frames.Insert(selected + 1, frames[selected]); selected++; }, has) + 4;
        bx = Add(bx, by, I18n.Get("tool.left"), () => Swap(selected - 1), has && selected > 0) + 4;
        bx = Add(bx, by, I18n.Get("tool.right"), () => Swap(selected + 1), has && selected < frames.Count - 1) + 4;
        Add(bx, by, I18n.Get("button.remove"), () => { frames.RemoveAt(selected); selected = Math.Min(selected, frames.Count - 1); }, has);

        bx = xPositionOnScreen + 32; by = yPositionOnScreen + height - 76;
        bx = Add(bx, by, I18n.Get("button.save"), Save, frames.Count > 0) + 8;
        bx = Add(bx, by, I18n.Get("tool.clear"), () => { frames.Clear(); selected = -1; }, frames.Count > 0) + 8;
        Add(bx, by, I18n.Get("button.close"), () => exitThisMenu());
    }

    private int Add(int x, int y, string label, Action onClick, bool enabled = true)
    {
        var bounds = new Rectangle(x, y, (int)EditorFont.Small.MeasureString(label).X + 32, 44);
        buttons.Add((bounds, label, onClick, enabled));
        return bounds.Right;
    }

    private void ChangeTime(int delta) => Replace(f => f with { Duration = Math.Max(TimeStep, f.Duration + delta) });

    private void Replace(Func<PlayableFrame, PlayableFrame> change) => frames[selected] = change(frames[selected]);

    private void Swap(int other)
    {
        (frames[selected], frames[other]) = (frames[other], frames[selected]);
        selected = other;
    }

    private void Save()
    {
        string name = nameBox.Text.Trim();
        if (name.Length == 0 || name.Any(c => char.IsWhiteSpace(c) || c is '"' or '/' or '\\'))
        {
            status = I18n.Get("tool.bad_name");
            return;
        }
        AnimationData data = AnimationParser.ToAnimation(frames, loop);
        save(name, data);
        status = I18n.Get("tool.saved", new { name, command = $"playAnimation {actor} {name}" });
    }

    // ---------- input ----------

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        nameBox.Click(x, y);
        timeBox.Click(x, y);
        if (upperRightCloseButton.containsPoint(x, y))
        {
            exitThisMenu();
            return;
        }
        foreach ((Rectangle bounds, _, Action onClick, bool enabled) in buttons)
        {
            if (enabled && bounds.Contains(x, y))
            {
                Game1.playSound("smallSelect");
                onClick();
                Layout();
                return;
            }
        }

        // A frame on the sheet: add it after the selected frame (or at the end).
        if (sheetArea.Contains(x, y))
        {
            int col = x < sheetArea.X + Gutter ? -1 : (x - sheetArea.X - Gutter) / (frameWidth * SheetScale);
            int row = (y - sheetArea.Y - 8) / (frameHeight * SheetScale) + sheetScroll;
            int frame = row * columns + col;
            if (col >= 0 && col < columns && frame >= 0 && frame < frameCount && !blank.Contains(frame))
            {
                // Events only show swim clothes while the farmer is swimming.
                status = texture == null && FarmerFrames.IsSwimsuit(frame) ? I18n.Get("tool.swimsuit") : "";
                int at = selected >= 0 ? selected + 1 : frames.Count;
                frames.Insert(at, new PlayableFrame(frame, NewFrameTime, false));
                selected = at;
                KeepVisible();
                Game1.playSound("coin");
                Layout();
            }
            return;
        }

        // A row in the list: select it.
        if (listArea.Contains(x, y))
        {
            int index = (y - listArea.Y) / RowHeight + listScroll;
            if (index < frames.Count)
            {
                selected = index;
                Layout();
            }
        }
    }

    public override void receiveScrollWheelAction(int direction)
    {
        int step = direction > 0 ? -1 : 1;
        if (sheetArea.Contains(Game1.getMouseX(), Game1.getMouseY()))
            sheetScroll = Math.Clamp(sheetScroll + step, 0, Math.Max(0, frameCount / columns - VisibleSheetRows));
        else if (listArea.Contains(Game1.getMouseX(), Game1.getMouseY()))
            listScroll = Math.Clamp(listScroll + step, 0, Math.Max(0, frames.Count - VisibleRows));
    }

    private int VisibleSheetRows => Math.Max(1, (sheetArea.Height - 16) / (frameHeight * SheetScale));

    private int VisibleRows => Math.Max(1, listArea.Height / RowHeight);

    private void KeepVisible()
    {
        if (selected < listScroll)
            listScroll = selected;
        else if (selected >= listScroll + VisibleRows)
            listScroll = selected - VisibleRows + 1;
    }

    public override void receiveKeyPress(Keys key)
    {
        if (nameBox.Selected || timeBox.Selected)
            return;
        if (key == Keys.Escape)
            exitThisMenu();
        else if (key is Keys.Up or Keys.Down && frames.Count > 0)
        {
            selected = Math.Clamp(selected + (key == Keys.Up ? -1 : 1), 0, frames.Count - 1);
            KeepVisible();
            Layout();
        }
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Layout();

    protected override void cleanupBeforeExit()
    {
        nameBox.Selected = false;
        timeBox.Selected = false;
    }

    public override void update(GameTime time)
    {
        nameBox.Tick();
        timeBox.Tick();
        if (!playing || frames.Count == 0)
            return;
        previewElapsed += time.ElapsedGameTime.TotalMilliseconds;
        previewIndex = Math.Min(previewIndex, frames.Count - 1);
        while (previewElapsed >= frames[previewIndex].Duration)
        {
            previewElapsed -= frames[previewIndex].Duration;
            if (previewIndex + 1 < frames.Count)
                previewIndex++;
            else if (loop)
                previewIndex = 0;
            else
            {
                previewElapsed = 0;
                break;
            }
        }
    }

    // ---------- drawing ----------

    private Rectangle Source(int frame) => new((frame % columns) * frameWidth, (frame / columns) * frameHeight, frameWidth, frameHeight);

    // Draws one frame: from the sprite sheet for a villager, or through the game's farmer renderer.
    private void DrawFrame(SpriteBatch b, int frame, bool flip, Rectangle dest)
    {
        if (texture != null)
        {
            b.Draw(texture, dest, Source(frame), Color.White, 0f, Vector2.Zero, flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0f);
            return;
        }
        // The game's renderer places hair and shirts for full size only (its offsets don't shrink with the scale), so
        // smaller frames are drawn at full size under a transform (see BeginScaled).
        Farmer who = Game1.player;
        float scale = dest.Width / 64f;
        bool swimsuit = FarmerFrames.IsSwimsuit(frame), wasBathing = who.bathingClothes.Value;
        if (swimsuit && !wasBathing)
            who.bathingClothes.Value = true;
        var source = new Rectangle(frame * 16 % 96, frame * 16 / 96 * 32, 16, 32);
        who.FarmerRenderer.draw(b, FarmerFrames.Create(frame, 100, flip), frame, source,
            new Vector2(dest.X / scale, dest.Y / scale), Vector2.Zero, 0.8f, FarmerFrames.Facing(frame, flip), Color.White, 0f, 1f, who);
        if (swimsuit && !wasBathing)
            who.bathingClothes.Value = false;
    }

    // Finds the frames with no art, going by the sheet itself since other mods can fill them in.
    private void FindBlankFrames()
    {
        try
        {
            Texture2D sheet = Game1.content.Load<Texture2D>(Game1.player.FarmerRenderer.textureName.Value);
            var pixels = new Color[sheet.Width * sheet.Height];
            sheet.GetData(pixels);
            for (int frame = 0; frame < frameCount; frame++)
            {
                Rectangle area = Source(frame);
                bool empty = true;
                for (int y = area.Top; empty && y < area.Bottom && y < sheet.Height; y++)
                    for (int x = area.Left; empty && x < area.Right && x < sheet.Width; x++)
                        empty = pixels[y * sheet.Width + x].A == 0;
                if (empty)
                    blank.Add(frame);
            }
        }
        catch (Exception)
        {
            blank.Clear(); // An unreadable sheet only means empty frames can be picked.
        }
    }

    // Scales what's drawn next. Menus draw without a transform, so ending restores the usual settings.
    // The farmer's layers are sorted by depth, like in the world, so arms go behind the head when facing up.
    private static void BeginScaled(SpriteBatch b, float scale, SpriteSortMode sort = SpriteSortMode.Deferred)
    {
        b.End();
        b.Begin(sort, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null,
            scale == 1f ? null : Matrix.CreateScale(scale, scale, 1f));
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.5f);
        drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
        b.DrawString(Game1.dialogueFont, I18n.Get("tool.title", new { actor }), new Vector2(xPositionOnScreen + 32, yPositionOnScreen + 16), Game1.textColor);
        b.DrawString(EditorFont.Small, I18n.Get("tool.click_frames"), new Vector2(sheetArea.X, sheetArea.Y - 32), Game1.textColor * 0.8f);
        string hoveredFrame = "";

        // The sheet, with frame numbers. Frames in the animation are tinted.
        var used = frames.Select(f => f.Frame).ToHashSet();
        int mx = Game1.getMouseX(), my = Game1.getMouseY();
        var cells = new List<(int Frame, Rectangle Dest)>();
        for (int row = 0; row < VisibleSheetRows; row++)
        {
            for (int col = 0; col < columns; col++)
            {
                int frame = (row + sheetScroll) * columns + col;
                if (frame >= frameCount || blank.Contains(frame))
                    continue;
                var dest = new Rectangle(sheetArea.X + Gutter + col * frameWidth * SheetScale, sheetArea.Y + 8 + row * frameHeight * SheetScale,
                    frameWidth * SheetScale, frameHeight * SheetScale);
                if (dest.Contains(mx, my))
                {
                    b.Draw(Game1.staminaRect, dest, Color.Wheat);
                    hoveredFrame = frame.ToString();
                }
                else if (used.Contains(frame))
                    b.Draw(Game1.staminaRect, dest, Color.LightGreen * 0.5f);
                cells.Add((frame, dest));
            }
        }
        // All at once, so the farmer's frames need only one change of scale.
        if (texture == null)
            BeginScaled(b, SheetScale / 4f, SpriteSortMode.FrontToBack);
        foreach ((int frame, Rectangle dest) in cells)
            DrawFrame(b, frame, flip: false, dest);
        if (texture == null)
            BeginScaled(b, 1f);
        // Numbers go beside the rows, since they can't be read over the art. Hovering shows a frame's own number.
        for (int row = 0; row < VisibleSheetRows && (row + sheetScroll) * columns < frameCount; row++)
            b.DrawString(EditorFont.Small, ((row + sheetScroll) * columns).ToString(),
                new Vector2(sheetArea.X, sheetArea.Y + 8 + row * frameHeight * SheetScale + frameHeight * SheetScale / 2 - 16), Game1.textColor * 0.8f, 0f, Vector2.Zero, 0.85f, SpriteEffects.None, 0f);

        // The preview, playing the animation.
        drawTextureBox(b, previewArea.X, previewArea.Y, previewArea.Width, previewArea.Height, Color.White);
        if (frames.Count > 0)
        {
            PlayableFrame current = frames[Math.Min(previewIndex, frames.Count - 1)];
            var dest = new Rectangle(previewArea.Center.X - frameWidth * PreviewScale / 2, previewArea.Center.Y - frameHeight * PreviewScale / 2,
                frameWidth * PreviewScale, frameHeight * PreviewScale);
            if (texture == null)
                BeginScaled(b, 1f, SpriteSortMode.FrontToBack);
            DrawFrame(b, current.Frame, current.Flip, dest);
            if (texture == null)
                BeginScaled(b, 1f);
        }

        int labelX = previewArea.Right + 24;
        b.DrawString(EditorFont.Small, I18n.Get("tool.name"), new Vector2(labelX, nameBox.Y + 8), Game1.textColor);
        b.DrawString(EditorFont.Small, I18n.Get("tool.frame_ms"), new Vector2(labelX, timeBox.Y + 8), Game1.textColor);
        nameBox.Draw(b, drawShadow: false);
        timeBox.Draw(b, drawShadow: false);

        // The frame list.
        int total = frames.Sum(f => f.Duration);
        b.DrawString(EditorFont.Small, I18n.Get("tool.total", new { count = frames.Count, ms = total }), new Vector2(listArea.X, listArea.Y - TotalHeight), Game1.textColor * 0.8f);
        for (int i = listScroll; i < frames.Count && i < listScroll + VisibleRows; i++)
        {
            var row = new Rectangle(listArea.X, listArea.Y + (i - listScroll) * RowHeight, listArea.Width, RowHeight - 4);
            if (i == selected)
                b.Draw(Game1.staminaRect, row, Color.Wheat);
            else if (i == previewIndex && playing)
                b.Draw(Game1.staminaRect, row, Color.LightGreen * 0.4f);
            PlayableFrame f = frames[i];
            b.DrawString(EditorFont.Small, $"{i + 1,3}.  " + I18n.Get(f.Flip ? "tool.frame_flipped" : "tool.frame", new { frame = f.Frame, ms = f.Duration }),
                new Vector2(row.X + 8, row.Y + 4), Game1.textColor);
        }

        foreach ((Rectangle bounds, string label, _, bool enabled) in buttons)
        {
            bool hovered = enabled && bounds.Contains(mx, my);
            drawTextureBox(b, Game1.mouseCursors, new Rectangle(432, 439, 9, 9), bounds.X, bounds.Y, bounds.Width, bounds.Height,
                !enabled ? Color.White * 0.4f : hovered ? Color.LightGoldenrodYellow : Color.White, 4f, drawShadow: false);
            Vector2 size = EditorFont.Small.MeasureString(label);
            b.DrawString(EditorFont.Small, label, new Vector2(bounds.Center.X - size.X / 2, bounds.Center.Y - size.Y / 2 + 2),
                enabled ? Game1.textColor : Game1.textColor * 0.5f);
        }

        // What will be saved, beside the Close button (the last one added).
        string summary = status.Length > 0 ? status
            : frames.Count == 0 ? "" : I18n.Get("tool.frames", new { frames = AnimationParser.ToAnimation(frames, loop).Frames });
        int summaryX = buttons[^1].Bounds.Right + 16;
        int summaryWidth = xPositionOnScreen + width - 32 - summaryX;
        string fitted = EditorMenu.Fit(summary, summaryWidth);
        b.DrawString(EditorFont.Small, fitted, new Vector2(summaryX, yPositionOnScreen + height - 66), Color.DarkSlateBlue);

        upperRightCloseButton.draw(b);
        // A line too long to fit shows in full on hover.
        if (fitted != summary && new Rectangle(summaryX, yPositionOnScreen + height - 76, summaryWidth, 44).Contains(mx, my))
            drawHoverText(b, Game1.parseText(summary, EditorFont.Small, 600), EditorFont.Small);
        if (hoveredFrame.Length > 0)
            drawHoverText(b, hoveredFrame, EditorFont.Small);
        drawMouse(b);
    }
}
