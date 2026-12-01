using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace VooDew.Editor;

/// <summary>
/// A text box that can be edited anywhere. The game's own only types and deletes at the end. Menus call
/// <see cref="Click"/> on each click, and <see cref="Tick"/> on each update.
/// </summary>
internal sealed class EditBox : TextBox
{
    private const int Padding = 16;
    private const double RepeatDelay = 400, RepeatInterval = 35, DoubleClickTime = 350;

    private static readonly Keys[] EditKeys = { Keys.Left, Keys.Right, Keys.Home, Keys.End, Keys.Delete, Keys.A, Keys.C, Keys.X };

    /// <summary>Where typing goes, and the selection's other end, which is the same place when nothing is selected.</summary>
    private int caret, anchor;

    /// <summary>The first character shown, when the text is wider than the box.</summary>
    private int firstShown;

    /// <summary>The text after the last edit made here. If it's different now, a menu has replaced it.</summary>
    private string known = "";

    /// <summary>Shown faintly while the box is empty and isn't being typed in.</summary>
    public string Placeholder = "";

    private readonly HashSet<Keys> wasDown = new();
    private Keys held;
    private double nextRepeat;
    private bool dragging;
    private double lastClick = double.MinValue, movedAt;
    private int lastClickAt = -1;

    public EditBox(string text = "")
        : base(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, EditorFont.Small, Game1.textColor)
    {
        limitWidth = false;
        Text = text;
    }

    private static double Now => Game1.currentGameTime.TotalGameTime.TotalMilliseconds;

    private int Start => Math.Min(caret, anchor);
    private int End => Math.Max(caret, anchor);
    private int RoomForText => Math.Max(16, Width - Padding * 2);

    /// <summary>Selects or leaves the box, and puts the caret where it was clicked. Double-click selects a word.</summary>
    public void Click(int x, int y)
    {
        Update();
        dragging = false;
        if (!Selected)
            return;

        Sync();
        int at = IndexAt(x);
        if (at == lastClickAt && Now - lastClick < DoubleClickTime)
        {
            anchor = at;
            while (anchor > 0 && !char.IsWhiteSpace(Text[anchor - 1]))
                anchor--;
            caret = at;
            while (caret < Text.Length && !char.IsWhiteSpace(Text[caret]))
                caret++;
            lastClickAt = -1;
        }
        else
        {
            MoveTo(at, ShiftDown(Game1.input.GetKeyboardState()));
            dragging = true;
            lastClickAt = at;
        }
        lastClick = movedAt = Now;
    }

    /// <summary>Handles the keys that the game doesn't send to text boxes, and selecting with the mouse.</summary>
    public void Tick()
    {
        if (!Selected || !Game1.game1.IsActiveNoOverlay)
        {
            held = Keys.None;
            dragging = false;
            return;
        }
        Sync();

        if (dragging)
        {
            if (Game1.input.GetMouseState().LeftButton == ButtonState.Pressed)
            {
                int at = IndexAt(Game1.getMouseX());
                if (at != caret)
                    MoveTo(at, select: true);
            }
            else
            {
                dragging = false;
            }
        }

        KeyboardState keys = Game1.input.GetKeyboardState();
        if (held != Keys.None && keys.IsKeyDown(held))
        {
            foreach (Keys key in EditKeys)
            {
                // A second key takes over from one that's still held down.
                if (key != held && keys.IsKeyDown(key) && !wasDown.Contains(key))
                {
                    Begin(key, keys);
                    break;
                }
            }
            if (Now >= nextRepeat)
            {
                nextRepeat = Now + RepeatInterval;
                Press(held, keys);
            }
        }
        else
        {
            held = Keys.None;
            foreach (Keys key in EditKeys)
            {
                if (keys.IsKeyDown(key) && !wasDown.Contains(key))
                {
                    Begin(key, keys);
                    break;
                }
            }
        }
        wasDown.Clear();
        foreach (Keys key in EditKeys)
        {
            if (keys.IsKeyDown(key))
                wasDown.Add(key);
        }
    }

    private void Begin(Keys key, KeyboardState keys)
    {
        held = key;
        nextRepeat = Now + RepeatDelay;
        Press(key, keys);
    }

    private void Press(Keys key, KeyboardState keys)
    {
        bool shift = ShiftDown(keys), word = WordDown(keys), command = CommandDown(keys);
        switch (key)
        {
            case Keys.Left:
                MoveTo(Start != End && !shift ? Start : word ? WordLeft() : caret - 1, shift);
                break;
            case Keys.Right:
                MoveTo(Start != End && !shift ? End : word ? WordRight() : caret + 1, shift);
                break;
            case Keys.Home:
                MoveTo(0, shift);
                break;
            case Keys.End:
                MoveTo(Text.Length, shift);
                break;
            case Keys.Delete:
                if (Start == End)
                    MoveTo(word ? WordRight() : caret + 1, select: true);
                Insert("");
                break;
            case Keys.A when command:
                anchor = 0;
                MoveTo(Text.Length, select: true);
                break;
            case Keys.C or Keys.X when command && Start != End:
                DesktopClipboard.SetText(Text[Start..End]);
                if (key == Keys.X)
                    Insert("");
                break;
        }
    }

    public override void RecieveTextInput(char inputChar) => Type(inputChar.ToString());

    public override void RecieveTextInput(string text) => Type(text);

    private void Type(string text)
    {
        if (!Selected)
            return;
        Sync();
        // A pasted line break would be drawn outside the box, and no command can have one.
        Insert(text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' '));
    }

    public override void RecieveCommandInput(char command)
    {
        if (command != '\b')
        {
            base.RecieveCommandInput(command);
            return;
        }
        if (!Selected)
            return;
        Sync();
        if (Start == End)
            MoveTo(WordDown(Game1.input.GetKeyboardState()) ? WordLeft() : caret - 1, select: true);
        Insert("");
    }

    /// <summary>Replaces the selection, if any, and leaves the caret after the new text.</summary>
    private void Insert(string text)
    {
        int start = Start;
        Text = string.Concat(Text.AsSpan(0, start), text, Text.AsSpan(End));
        known = Text;
        caret = anchor = Math.Min(start + text.Length, Text.Length);
        movedAt = Now;
    }

    private void MoveTo(int index, bool select)
    {
        caret = Math.Clamp(index, 0, Text.Length);
        if (!select)
            anchor = caret;
        movedAt = Now;
    }

    /// <summary>Puts the caret at the end when a menu has set the text.</summary>
    private void Sync()
    {
        if (Text == known)
            return;
        known = Text;
        caret = anchor = Text.Length;
        firstShown = 0;
    }

    private int WordLeft()
    {
        int at = caret;
        while (at > 0 && char.IsWhiteSpace(Text[at - 1]))
            at--;
        while (at > 0 && !char.IsWhiteSpace(Text[at - 1]))
            at--;
        return at;
    }

    private int WordRight()
    {
        int at = caret;
        while (at < Text.Length && !char.IsWhiteSpace(Text[at]))
            at++;
        while (at < Text.Length && char.IsWhiteSpace(Text[at]))
            at++;
        return at;
    }

    private float TextWidth(int from, int to) => Font.MeasureString(Text[from..to]).X;

    /// <summary>The place between two characters closest to a spot on screen.</summary>
    private int IndexAt(int x)
    {
        float target = x - X - Padding;
        if (target < 0)
            return Math.Max(0, firstShown - 1);
        int best = firstShown;
        float bestDistance = target;
        for (int i = firstShown + 1; i <= Text.Length; i++)
        {
            float distance = Math.Abs(TextWidth(firstShown, i) - target);
            if (distance >= bestDistance)
                break;
            best = i;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>Scrolls just enough to show the caret. While it isn't being typed in, the box shows the start.</summary>
    private void ScrollToCaret()
    {
        if (!Selected)
        {
            firstShown = 0;
            return;
        }
        firstShown = Math.Clamp(firstShown, 0, caret);
        while (firstShown < caret && TextWidth(firstShown, caret) > RoomForText)
            firstShown++;
        // After deleting, use the room that opened up.
        while (firstShown > 0 && TextWidth(firstShown - 1, Text.Length) <= RoomForText)
            firstShown--;
    }

    public override void Draw(SpriteBatch b, bool drawShadow = true)
    {
        Sync();
        ScrollToCaret();
        b.Draw(_textBoxTexture, new Rectangle(X, Y, 16, Height), new Rectangle(0, 0, 16, Height), Color.White);
        b.Draw(_textBoxTexture, new Rectangle(X + 16, Y, Width - 32, Height), new Rectangle(16, 0, 4, Height), Color.White);
        b.Draw(_textBoxTexture, new Rectangle(X + Width - 16, Y, 16, Height), new Rectangle(_textBoxTexture.Bounds.Width - 16, 0, 16, Height), Color.White);

        int last = firstShown;
        while (last < Text.Length && TextWidth(firstShown, last + 1) <= RoomForText)
            last++;

        int left = X + Padding;
        if (Selected && Start != End)
        {
            int from = Math.Clamp(Start, firstShown, last), to = Math.Clamp(End, firstShown, last);
            int x = left + (int)TextWidth(firstShown, from);
            b.Draw(Game1.staminaRect, new Rectangle(x, Y + 8, (int)TextWidth(from, to), 32), Color.CornflowerBlue * 0.5f);
        }
        b.DrawString(Font, Text[firstShown..last], new Vector2(left, Y + 12), TextColor);

        if (Text.Length == 0 && !Selected && Placeholder.Length > 0)
            b.DrawString(Font, EditorMenu.Fit(Placeholder, RoomForText), new Vector2(left, Y + 12), TextColor * 0.5f);

        // Steady just after it moves, so it can be followed.
        if (Selected && (Now - movedAt) % 1000 < 500)
            b.Draw(Game1.staminaRect, new Rectangle(left + (int)TextWidth(firstShown, caret), Y + 8, 2, 32), TextColor);
    }

    private static bool ShiftDown(KeyboardState keys) => keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);

    private static bool ControlDown(KeyboardState keys) => keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);

    /// <summary>The key for copying, like the game's own for pasting: Cmd on a Mac, or Ctrl.</summary>
    private static bool CommandDown(KeyboardState keys) => OperatingSystem.IsMacOS()
        ? keys.IsKeyDown(Keys.LeftWindows) || keys.IsKeyDown(Keys.RightWindows)
        : ControlDown(keys);

    /// <summary>The key for moving by words: Option on a Mac, or Ctrl.</summary>
    private static bool WordDown(KeyboardState keys) => OperatingSystem.IsMacOS()
        ? keys.IsKeyDown(Keys.LeftAlt) || keys.IsKeyDown(Keys.RightAlt)
        : ControlDown(keys);
}
