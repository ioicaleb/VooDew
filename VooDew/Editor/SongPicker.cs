using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Menus;
using StardewValley.TokenizableStrings;
using VooDew.Core;

namespace VooDew.Editor;

/// <summary>A searchable list of songs, by the names players know from the jukebox. Clicking one plays it.</summary>
internal sealed class SongPicker
{
    private sealed record Song(string Id, string Title)
    {
        /// <summary>What the list shows: the name, and the ID that goes in the event.</summary>
        public string Label => Title == Id ? Id : $"{Title}  ({Id})";
    }

    /// <summary>Tracks the game's events use that aren't in the jukebox. Their names are in i18n as song.(ID).</summary>
    private static readonly string[] OtherTracks =
    {
        "spring_day_ambient", "summer_day_ambient", "fall_day_ambient", "winter_day_ambient", "tropical_island_day_ambient",
        "spring_night_ambient", "jungle_ambience", "nightTime", "ocean", "rain", "Hospital_Ambient", "pool_ambient",
        "Stadium_ambient", "Upper_Ambient", "Lava_Ambient", "communityCenter", "jojaOfficeSoundscape", "bugLevelLoop",
        "clubloop", "bigDrums", "title_day"
    };

    private readonly List<Song> Songs;
    private readonly Action<string> OnPicked;
    private readonly string MusicBefore = Game1.getMusicTrackName();
    /// <summary>Whether the day's song was still waiting to start. Playing anything else cancels it.</summary>
    private readonly bool MorningSongWaiting = Game1.morningSongPlayAction != null;
    private readonly EditBox SearchBox = new();
    private string Searched = "";
    private string Selected;
    private bool Previewed;
    private int Scroll;

    /// <param name="current">The song set now, which starts out selected.</param>
    /// <param name="forCommand">Whether it's for a playMusic command, rather than an event's starting music.</param>
    public SongPicker(string current, bool forCommand, Action<string> onPicked)
    {
        OnPicked = onPicked;
        Songs = FindSongs(forCommand);
        Selected = Songs.FirstOrDefault(s => s.Id.Equals(current, StringComparison.OrdinalIgnoreCase))?.Id ?? "";
        Scroll = Math.Max(0, Songs.FindIndex(s => s.Id == Selected) - 3);
    }

    private static List<Song> FindSongs(bool forCommand)
    {
        var songs = new List<Song>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string id, string? title)
        {
            if (seen.Add(id) && Game1.soundBank.Exists(id))
            {
                // SMAPI's text for a translation the mod left out.
                if (string.IsNullOrWhiteSpace(title) || title.StartsWith("(no translation:", StringComparison.Ordinal))
                    title = id[(id.LastIndexOf('_') + 1)..];
                songs.Add(new Song(id, title));
            }
        }

        // The jukebox's songs, including other mods'. The game marks ones it hides from the jukebox this way.
        foreach ((string id, var data) in Game1.jukeboxTrackData)
        {
            if (id != "_disabled_")
                Add(id, TokenParser.ParseText(data.Name));
        }
        foreach (string id in OtherTracks)
            Add(id, I18n.Get("song." + id));
        // Music that mods add without putting it in the jukebox.
        foreach (var change in DataLoader.AudioChanges(Game1.content).Values)
        {
            if (change?.Id != null && string.Equals(change.Category, "Music", StringComparison.OrdinalIgnoreCase))
                Add(change.Id, null);
        }
        songs.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase));

        // Choices that aren't songs go first.
        if (forCommand)
            songs.Insert(0, new Song("samBand", I18n.Get("song.samBand")));
        else
            songs.Insert(0, new Song("continue", I18n.Get("song.continue")));
        songs.Insert(0, new Song("none", I18n.Get("song.none")));
        return songs;
    }

    public void Layout(EditorMenu menu)
    {
        int x = menu.xPositionOnScreen + 32, y = menu.yPositionOnScreen + 24;
        int width = menu.width - 64;
        int bottom = menu.yPositionOnScreen + menu.height - 108;

        menu.Label(I18n.Get("songs.heading"), x, y + 8, Color.DarkSlateBlue);
        string search = I18n.Get("songs.search");
        int boxX = EditorMenu.TextWidth(search) + 16;
        menu.Label(search, x, y + 54);
        menu.PlaceBox(SearchBox, x + boxX, y + 44, Math.Min(420, width - boxX));

        string term = SearchBox.Text.Trim();
        List<Song> shown = Songs.Where(s => s.Label.Contains(term, StringComparison.CurrentCultureIgnoreCase)).ToList();
        Rectangle area = new(x, y + 104, width, bottom - y - 104);
        if (shown.Count == 0)
            menu.Label(I18n.Get("songs.none_found"), x, area.Y + 6);
        menu.AddList(area, shown.Count, () => Scroll, v => Scroll = v, (i, row) =>
        {
            Song song = shown[i];
            menu.AddRow(row, EditorMenu.Fit(song.Label, row.Width - 16), () =>
            {
                Selected = song.Id;
                Preview(song.Id);
                menu.CloseFormLayout();
            }, selected: song.Id == Selected);
        });

        int bx = menu.AddButton(x, bottom + 16, I18n.Get("songs.use"), () =>
        {
            Finish();
            menu.ClosePicker();
            OnPicked(Selected);
            menu.CloseFormLayout();
        }, enabled: Selected.Length > 0) + 8;
        bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.stop"), Finish) + 8;
        bx = menu.AddButton(bx, bottom + 16, I18n.Get("button.cancel"), () => Cancel(menu)) + 16;
        if (Songs.FirstOrDefault(s => s.Id == Selected) is { } chosen)
            menu.Label(EditorMenu.Fit(I18n.Get("songs.selected", new { song = chosen.Label }), x + width - bx), bx, bottom + 26);
    }

    /// <summary>Filters the list as the player types.</summary>
    public void Update(EditorMenu menu)
    {
        if (SearchBox.Text == Searched)
            return;
        Searched = SearchBox.Text;
        Scroll = 0;
        bool typing = SearchBox.Selected;
        menu.CloseFormLayout();
        SearchBox.Selected = typing; // a new layout deselects every box
    }

    public void Cancel(EditorMenu menu)
    {
        Finish();
        menu.ClosePicker();
        menu.CloseFormLayout();
    }

    private void Preview(string id)
    {
        if (id is "continue" or "samBand")
            return;
        if (id == "none")
        {
            Finish();
            return;
        }
        Previewed = true;
        Game1.changeMusicTrack(id);
    }

    /// <summary>Puts back what was playing before the previews.</summary>
    public void Finish()
    {
        if (!Previewed)
            return;
        Previewed = false;
        if (MusicBefore is not ("" or "none"))
            Game1.changeMusicTrack(MusicBefore, track_interruptable: true);
        else if (MorningSongWaiting)
            Game1.playMorningSong(ignoreDelay: true);
        else
            Game1.changeMusicTrack("none", track_interruptable: true);
    }
}
