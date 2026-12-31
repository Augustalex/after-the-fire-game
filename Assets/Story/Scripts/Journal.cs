using System.Collections.Generic;
using System.Linq;
using System.Text;
using AfterTheFire;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// The hedgehog's own book, which is also the pause menu: what to do, friends, Kotte, and the settings.
public class Journal : MonoBehaviour
{
    private const float HoldToRestart = 2f;
    private const int PageWidth = 238;
    private const int PageHeight = 252;
    private const int MapWidth = 214;
    private const int MapHeight = 222;
    private const int PhotoSize = 60;
    private static readonly string[] Pages = {"To do", "Friends", "Kotte", "Settings"};
    private static readonly string[] Sizes = {"small", "normal", "large"};

    private GameObject _root;
    private RectTransform _book;
    private bool _pressesRow;
    private int _openedIn = -1;
    private readonly Paper[] _tabs = new Paper[Pages.Length];
    private readonly TMP_Text[] _tabTexts = new TMP_Text[Pages.Length];
    private readonly GameObject[] _pictures = new GameObject[Pages.Length];
    private TMP_Text _left;
    private TMP_Text _right;
    private TMP_Text _hint;
    private int _page;
    private readonly int[] _rows = new int[Pages.Length];
    private float _held;

    private WorldMap _map;
    private RectTransform _mapView;
    private RectTransform _you;
    private RectTransform _target;
    private RawImage[] _flames;

    private Camera _camera;
    private RawImage[] _photos;
    private RawImage _bigPhoto;
    private RawImage _self;
    private RectTransform _frame;

    public bool IsOpen => _root && _root.activeSelf;

    // ---- Setup ----------------------------------------------------------------------------------

    public void Build(Transform canvas)
    {
        var shade = Ui.Box("Journal", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.one * 20f, new Color(.13f, .08f, .16f, .62f));
        _root = shade.gameObject;
        var middle = Vector2.one * .5f;
        var book = _book = Ui.Box("Book", shade, middle, middle, Vector2.zero, new Vector2(PageWidth * 2 + 12f, PageHeight + 12f));
        for (var i = 0; i < Pages.Length; i++)
        {
            var tab = Ui.Box("Tab", book, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f + i * 74f, 14f), new Vector2(70f, 30f));
            _tabs[i] = Paper.Add(tab, Ui.Worn, 40 + i);
            _tabTexts[i] = Ui.Text("Name", tab, Vector2.zero, Vector2.one, new Vector2(0f, 6f), Vector2.zero, Ui.Ink,
                TextAlignmentOptions.Center);
        }

        // Red covers, and the pages on top.
        Ui.Box("Cover", book, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(.55f, .2f, .27f));
        Ui.Box("Spine", book, new Vector2(.5f, 0f), new Vector2(.5f, 1f), Vector2.zero, new Vector2(8f, 0f), new Color(.4f, .13f, .2f));
        var left = Ui.Box("Left", book, middle, middle, new Vector2(-PageWidth * .5f, 0f), new Vector2(PageWidth, PageHeight));
        var right = Ui.Box("Right", book, middle, middle, new Vector2(PageWidth * .5f, 0f), new Vector2(PageWidth, PageHeight));
        Paper.Add(left, Ui.Cream, 51);
        Paper.Add(right, Ui.Cream, 52);
        _left = Ui.Text("Text", left, Vector2.zero, Vector2.one, new Vector2(1f, -1f), new Vector2(-26f, -24f), Ui.Ink);
        _right = Ui.Text("Text", right, Vector2.zero, Vector2.one, new Vector2(1f, -1f), new Vector2(-26f, -24f), Ui.Ink);
        _hint = Ui.Text("Hint", shade, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 11f), new Vector2(0f, 12f), Ui.Snow,
            TextAlignmentOptions.Center);

        for (var i = 0; i < Pages.Length; i++)
            _pictures[i] = Ui.Box(Pages[i], book, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
        BuildMap(_pictures[0].transform);
        BuildPhotos(_pictures[1].transform, _pictures[2].transform);
        SetMusic(PlayerPrefs.GetInt("MusicVolume", 10));
        _root.SetActive(false);
    }

    private void BuildMap(Transform parent)
    {
        _map = new WorldMap(MapWidth, MapHeight);
        _mapView = Ui.Picture("Map", parent, Vector2.one * .5f, new Vector2(PageWidth * .5f, 6f), new Vector2(MapWidth, MapHeight),
            _map.Picture).rectTransform;
        var flame = Ui.Draw("...#...", "..##...", "..###.#", ".####.#", "##.####", "##..###", ".##.##.", "..###..");
        _flames = WorldMap.Places.Select(place =>
        {
            var spot = WorldMap.Spot(new Vector3(place.middle.x, 0f, place.middle.y));
            var name = Ui.Text("Name", _mapView, Vector2.zero, Vector2.zero, spot - new Vector2(50f, place.reach * .42f + 12f),
                new Vector2(100f, 11f), Ui.Ink, TextAlignmentOptions.Center);
            name.text = place.name;

            // Above the island when another one lies just below it.
            var crowded = WorldMap.Places.Any(other => other.middle.y < place.middle.y && (other.middle - place.middle).magnitude < 90f);
            if (crowded) name.rectTransform.anchoredPosition = spot + new Vector2(-50f, place.reach * .42f + 2f);
            var fire = Ui.Picture("Fire", _mapView, Vector2.zero, spot, new Vector2(7f, 8f), flame);
            fire.rectTransform.pivot = Vector2.one * .5f;
            fire.color = new Color(.9f, .3f, .15f);
            return fire;
        }).ToArray();
        var target = Ui.Picture("Target", _mapView, Vector2.zero, Vector2.zero, new Vector2(11f, 9f), Ui.Draw(
            ".ooooooooo.", "o#########o", "o#########o", ".o#######o.", "..o#####o..", "...o###o...", "....o#o....", ".....o.....",
            "..........."));
        target.color = Ui.Sun;
        _target = target.rectTransform;
        _target.pivot = new Vector2(.5f, 0f);
        var you = Ui.Picture("You", _mapView, Vector2.zero, Vector2.zero, new Vector2(7f, 7f),
            Ui.Draw("..ooo..", ".o###o.", "o#####o", "o#####o", "o#####o", ".o###o.", "..ooo.."));
        you.color = new Color(1f, .45f, .55f);
        _you = you.rectTransform;
        _you.pivot = Vector2.one * .5f;
    }

    private void BuildPhotos(Transform friends, Transform kotte)
    {
        _camera = new GameObject("PhotoCamera").AddComponent<Camera>();
        _camera.transform.SetParent(transform);
        _camera.enabled = false;
        _camera.fieldOfView = 34f;
        _camera.nearClipPlane = .1f;

        _frame = Ui.Box("Chosen", friends, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(PhotoSize + 12f, PhotoSize + 24f), Ui.Red);
        _photos = Cast.Friends.Select((_, i) => AddPhoto(friends, PhotoSpot(i), i)).ToArray();
        _bigPhoto = AddPhoto(friends, new Vector2(PageWidth + 88f, 162f), 9);
        _self = AddPhoto(kotte, new Vector2(24f, 162f), 10);
    }

    private static Vector2 PhotoSpot(int i) => new(18f + i % 3 * 75f, 141f - i / 3 * 94f);

    /// A photo with a white edge, like the ones that come straight out of the camera.
    private static RawImage AddPhoto(Transform parent, Vector2 position, int seed)
    {
        var card = Ui.Box("Photo", parent, Vector2.zero, Vector2.zero, position, new Vector2(PhotoSize + 8f, PhotoSize + 20f));
        card.pivot = Vector2.zero;
        Paper.Add(card, Color.white, 60 + seed);
        var film = new RenderTexture(PhotoSize, PhotoSize, 24) {filterMode = FilterMode.Point};
        var photo = Ui.Picture("Film", card, new Vector2(.5f, 1f), new Vector2(0f, -4f), new Vector2(PhotoSize, PhotoSize), film);
        photo.rectTransform.pivot = new Vector2(.5f, 1f);
        var name = Ui.Text("Name", card, Vector2.zero, new Vector2(1f, 0f), new Vector2(0f, 3f), new Vector2(0f, 11f), Ui.Ink,
            TextAlignmentOptions.Center);
        name.name = "Name";
        return photo;
    }

    private void Take(RawImage photo, Transform who, string name)
    {
        photo.transform.parent.Find("Name").GetComponent<TMP_Text>().text = name;
        photo.enabled = who;
        if (!who) return;

        // Nobody else in the picture, no ball of snow, and a proper pose even if they are far away.
        var player = FindFirstObjectByType<PlayerModeController>();
        var isKotte = who == player.hogRoot.transform;
        if (isKotte) player.Pose();
        var others = Cast.Friends.Select(friend => friend.Body.transform).Append(player.transform).Append(player.ballRoot.transform)
            .Where(other => other != who).SelectMany(other => other.GetComponentsInChildren<Renderer>())
            .Where(part => !part.forceRenderingOff && !(isKotte && part.transform.IsChildOf(who))).Distinct().ToArray();
        foreach (var part in others) part.forceRenderingOff = true;
        foreach (var animator in who.GetComponentsInChildren<Animator>())
        {
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Update(0f);
        }

        var face = who.position + Vector3.up * .95f;
        _camera.transform.position = face + who.forward * 3.1f + who.right * .7f + Vector3.up * .35f;
        _camera.transform.rotation = Quaternion.LookRotation(face - _camera.transform.position);
        _camera.targetTexture = (RenderTexture) photo.texture;
        _camera.Render();
        _camera.targetTexture = null;
        foreach (var part in others) part.forceRenderingOff = false;
        if (isKotte) player.PutBack();
    }

    // ---- Opening and turning pages --------------------------------------------------------------

    public void Toggle()
    {
        var story = Story.Instance;
        if (!IsOpen && !story.IsReady) return;
        if (IsOpen) SfxManager.Instance.PlaySfxWithPitch("seedPickup", .3f, .8f);
        else SfxManager.Instance.PlaySfxWithPitch("seedPickup", .3f, 1.2f);
        _root.SetActive(!IsOpen);
        Time.timeScale = IsOpen ? 0f : 1f;
        _held = 0f;
        if (!IsOpen) return;
        _openedIn = Time.frameCount;
        _rows[0] = Mathf.Max(0, Listed.IndexOf(story.Shown));
        Open(0);
    }

    /// Once everybody is home, what is done makes room for what is new.
    private static bool IsLater => Story.Instance.Knows("everybody is home");
    private static List<Quest> Listed => Story.Instance.Quests.Where(q => q.HasBegun && (!q.IsDone || !IsLater || q.IsLate)).ToList();

    private void Open(int page)
    {
        _page = page;
        for (var i = 0; i < Pages.Length; i++)
        {
            _tabs[i].Recolour(i == page ? Ui.Cream : Ui.Worn);
            _tabTexts[i].text = Pages[i];
            _tabTexts[i].color = i == page ? Ui.Red : Ui.Ink;
            _pictures[i].SetActive(i == page);
        }

        if (page == 0) DrawMap();
        if (page == 1)
            for (var i = 0; i < _photos.Length; i++)
                Take(_photos[i], Cast.Friends[i].HasMet ? Cast.Friends[i].Body.transform : null, Cast.Friends[i].HasMet ? Cast.Friends[i].Name : "?");
        if (page == 2) Take(_self, FindFirstObjectByType<PlayerModeController>().hogRoot.transform, "Me");
        Refresh();
    }

    private void Update()
    {
        if (!IsOpen) return;
        var (keys, pad) = (Keyboard.current, Gamepad.current);
        bool Pressed(Key a, Key b, System.Func<Gamepad, ButtonControl> button) =>
            keys != null && (keys[a].wasPressedThisFrame || keys[b].wasPressedThisFrame) ||
            pad != null && button(pad).wasPressedThisFrame;

        var turn = Pressed(Key.D, Key.RightArrow, p => p.rightShoulder) ? 1 : Pressed(Key.A, Key.LeftArrow, p => p.leftShoulder) ? -1 : 0;
        if (turn != 0)
        {
            Tick(1.1f);
            Open((_page + turn + Pages.Length) % Pages.Length);
        }

        _pressesRow &= TouchControls.IsTouching;
        if (TouchControls.Landed is { } finger && Time.frameCount != _openedIn) Touch(finger);
        if (!IsOpen) return;

        var rows = _page switch {0 => Listed.Count, 1 => _photos.Length, 3 => Options.Length, _ => 1};
        var move = Pressed(Key.S, Key.DownArrow, p => p.dpad.down) ? 1 : Pressed(Key.W, Key.UpArrow, p => p.dpad.up) ? -1 : 0;
        if (move != 0 && rows > 1)
        {
            Tick(1f);
            _rows[_page] = (_rows[_page] + move + rows) % rows;
        }

        if (Pressed(Key.E, Key.Enter, p => p.buttonSouth)) Choose();
        var holding = _page == 3 && Options[_rows[3]].act == null &&
                      (_pressesRow || keys != null && (keys.eKey.isPressed || keys.enterKey.isPressed) || pad != null && pad.buttonSouth.isPressed);
        _held = holding ? _held + Time.unscaledDeltaTime : 0f;
        if (_held > HoldToRestart) Restart();
        else Refresh();
    }

    private static void Tick(float pitch) => SfxManager.Instance.PlaySfxWithPitch("seedPickup", .15f, pitch);

    private void Choose()
    {
        if (_page == 0 && Listed.Count > 0 && Listed[_rows[0]] is {IsVisible: true} quest)
        {
            Story.Instance.Follow(quest);
            Toggle();
        }

        if (_page != 3) return;
        Tick(1.3f);
        Options[_rows[3]].act?.Invoke();
    }

    /// The rows of the settings. The last one has to be held.
    private (string text, System.Action act)[] Options
    {
        get
        {
            var music = PlayerPrefs.GetInt("MusicVolume", 10);
            var options = new List<(string, System.Action)>
            {
                ($"Music: {(music == 0 ? "off" : music * 10 + "%")}", () => SetMusic((music + 2) % 12)),
                ($"Camera speed: {SnowCamera.Speed * 100f:0}%", () => SnowCamera.Speed = SnowCamera.Speed >= 2f ? .5f : SnowCamera.Speed + .25f),
                ($"Text: {Sizes[Ui.TextSize]}", () => Ui.TextSize = (Ui.TextSize + 1) % Sizes.Length)
            };

            // A phone has only one size, and its own way to leave.
            if (!Application.isMobilePlatform) options.Add(($"Full screen: {(Screen.fullScreen ? "on" : "off")}", () => Screen.fullScreen = !Screen.fullScreen));
            options.Add(($"{PlayTime.Title}: {(PlayTime.On ? "on" : "off")}", () => PlayTime.On = !PlayTime.On));
            if (!Application.isMobilePlatform) options.Add(("Save and quit", Quit));
            options.Add((_held > 0f ? $"Starting over {new string('.', (int) (_held * 5f))}" : "Start over (hold)", null));
            return options.ToArray();
        }
    }

    /// A finger on a tab turns to that page, and one on a row chooses it. Beside the book it closes it.
    private void Touch(Vector2 finger)
    {
        var tab = System.Array.FindIndex(_tabs, sheet => Ui.IsOver((RectTransform) sheet.transform.parent, finger, 2f));
        if (tab >= 0 && !Ui.IsOver(_book, finger))
        {
            Tick(1.1f);
            Open(tab);
            return;
        }

        if (!Ui.IsOver(_book, finger, 4f))
        {
            Toggle();
            return;
        }

        var row = -1;
        if (_page == 1) row = System.Array.FindIndex(_photos, photo => Ui.IsOver((RectTransform) photo.transform.parent, finger, 3f));
        else if (_page is 0 or 3 && Ui.IsOver(_left.rectTransform, finger) && TMP_TextUtilities.FindNearestLink(_left, finger, null) is >= 0 and var link)
            row = int.Parse(_left.textInfo.linkInfo[link].GetLinkID());
        if (row < 0) return;

        var again = _rows[_page] == row;
        _rows[_page] = row;
        _pressesRow = true;
        if (_page == 3 || _page == 0 && again) Choose();
        else Tick(1f);
    }

    private static void SetMusic(int volume)
    {
        PlayerPrefs.SetInt("MusicVolume", volume);
        SfxManager.Instance.musicMixer.SetFloat("musicVolume", volume == 0 ? -80f : Mathf.Log10(volume / 10f) * 20f);
    }

    private static void Quit()
    {
        Story.Instance.SaveNow();
        SaveGame.Finish();
        Application.Quit();
    }

    /// Throws the saved game away and begins again in a new world.
    public static void Restart()
    {
        SaveGame.Delete();
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }

    // ---- What the pages say ---------------------------------------------------------------------

    private void Refresh()
    {
        if (TouchControls.IsUsed)
            _hint.text = _page switch
            {
                0 => "Tap a task to read about it, and once more to follow it. Tap beside the book to close it",
                1 => "Tap a photo to read about a friend. Tap beside the book to close it",
                3 => "Tap a row to change it. Tap beside the book to close it",
                _ => "Tap beside the book to close it"
            };
        else _hint.text = Ui.Keys(_page switch
        {
            0 => "W/S choose     {use} follow     A/D turn page     {book} close",
            1 => "W/S choose     A/D turn page     {book} close",
            3 => "W/S choose     {use} change     A/D turn page     {book} close",
            _ => "A/D turn page     {book} close"
        }).Replace(ColorUtility.ToHtmlStringRGB(Ui.Red), ColorUtility.ToHtmlStringRGB(Ui.Sun));
        (_left.text, _right.text) = _page switch
        {
            0 => (WriteQuests(), ""), 1 => ("", WriteFriend()), 2 => WriteKotte(), _ => WriteSettings()
        };
        if (_page == 1)
        {
            _frame.anchoredPosition = PhotoSpot(_rows[1]) + new Vector2(-1f, -1f);
            _frame.sizeDelta = new Vector2(PhotoSize + 10f, PhotoSize + 22f);
            _frame.pivot = Vector2.zero;
        }

        if (_page == 0) MarkMap();
    }

    private static string Heading(string text) => Ui.Paint(text, Ui.Red) + "\n";

    private string WriteQuests()
    {
        var text = new StringBuilder();
        var stew = Pot.Instance.Beetles + GameWorld.GetPlayer<AfterTheFire.Inventory>().Beetles;
        var quests = Listed;
        for (var i = 0; i < quests.Count; i++)
        {
            var quest = quests[i];
            var chosen = i == _rows[0];
            var mark = quest.IsDone ? Ui.Paint("\u2713", Ui.Green) : quest == Story.Instance.Shown ? Ui.Paint("\u25ba", Ui.Red) : "\u25a1";
            var name = chosen ? Ui.Paint(quest.Name, Ui.Red) : quest.IsDone ? Ui.Paint(quest.Name, Ui.Faded) : quest.Name;
            text.Append($"<link=\"{i}\">{mark} {name}</link>\n");
            if (!chosen) continue;

            text.Append($"<indent=11><size=100%>{Ui.Paint(quest.Why ?? "", Ui.Faded)}\n");
            for (var k = 0; k < quest.Plan.Length; k++)
            {
                if (k < quest.PlanDone) text.Append(Ui.Paint("\u2713 " + quest.Plan[k], Ui.Faded) + "\n");
                else if (k == quest.PlanDone && quest.IsVisible) text.Append(Task(quest) + "\n");
                else text.Append($"\u25a1 {quest.Plan[k]}\n");
            }

            if (quest.IsVisible && quest.PlanDone >= quest.Plan.Length) text.Append(Task(quest) + "\n");
            if (!quest.IsVisible && !quest.IsDone) text.Append(Ui.Paint(quest.Current.Waiting ?? "Nothing to do here right now.", Ui.Green) + "\n");

            // A line starts with the indentation that applies before its line break.
            text.Remove(text.Length - 1, 1).Append("</indent>\n");
        }

        text.Append(IsLater
            ? $"\n{Ui.Paint($"\u2713 {Story.Instance.Quests.Count(q => q.IsDone && !q.IsLate)} chapters of the great fire", Ui.Faded)}"
            : $"\n{Ui.Paint($"Beetles for the stew: {stew} of 4", Ui.Faded)}");
        return text.ToString();
    }

    private static string Task(Quest quest) =>
        $"{Ui.Paint("\u25ba", Ui.Red)} {Ui.Keys(quest.Current.Title)} {Ui.Paint(quest.Current.Progress ?? "", Ui.Green)}";

    private void DrawMap() => _map.Draw(name => Story.Instance.StateOf(name));

    private void MarkMap()
    {
        for (var i = 0; i < _flames.Length; i++)
            _flames[i].enabled = WorldMap.Places[i].island is { } island && Story.Instance.StateOf(island) == IslandState.OnFire &&
                                 Mathf.Repeat(Time.unscaledTime + i * .2f, 1f) < .8f;
        _you.anchoredPosition = Round(Vector2.Max(Vector2.one * 4f,
            Vector2.Min(new Vector2(MapWidth - 4f, MapHeight - 4f), WorldMap.Spot(GameWorld.GetPlayer<Unity.Transforms.LocalTransform>().Position))));
        var quests = Listed;
        var target = _rows[0] < quests.Count && quests[_rows[0]].IsVisible ? quests[_rows[0]].Current.Target : null;
        _target.gameObject.SetActive(target != null);
        if (target is { } place)
            _target.anchoredPosition = Round(Vector2.Max(Vector2.one * 6f, Vector2.Min(new Vector2(MapWidth - 6f, MapHeight - 12f), WorldMap.Spot(place)))) + new Vector2(0f, Mathf.Repeat(Time.unscaledTime, 1f) < .5f ? 2f : 3f);
    }

    private static Vector2 Round(Vector2 spot) => new(Mathf.Round(spot.x), Mathf.Round(spot.y));

    private string WriteFriend()
    {
        var friend = Cast.Friends[_rows[1]];
        Take(_bigPhoto, friend.HasMet ? friend.Body.transform : null, friend.HasMet ? friend.Name : "?");
        var space = new string('\n', 8);
        if (!friend.HasMet) return space + "Someone I haven't talked to yet. " + (friend.Clue ?? "");
        var quest = Story.Instance.Quests.Where(q => q.Friend == friend && q.HasBegun).OrderBy(q => !q.IsVisible).FirstOrDefault();
        return space + Heading(friend.Name) + (Story.Instance.Knows("twins are friends") ? friend.About.Replace("They haven't talked since the night of the fire.", "They have breakfast together now.") : friend.About) +
               (friend.LastWords == null ? "" : $"\n\n{Ui.Paint($"\"{friend.LastWords}\"", Ui.Faded)}") +
               (quest is {IsVisible: true} ? $"\n\n{Task(quest)}" : "");
    }

    private static (string, string) WriteKotte()
    {
        var story = Story.Instance;
        var bag = GameWorld.GetPlayer<AfterTheFire.Inventory>();
        string Skill(bool known, string name, string how) =>
            known ? $"{name}\n<indent=10>{Ui.Paint(how, Ui.Faded)}</indent>\n" : Ui.Paint("? Not learned yet\n", Ui.Faded);
        var left = "<indent=84>" + Heading("Kotte") + "Small hedgehog. Good at rolling. Red mittens, blue scarf, a bit of soot.\n\n" +
                   Heading("In the bag") + $"Beetles {bag.Beetles}\nPine cones {bag.PineCones}\nLogs {bag.Logs}</indent>\n\n\n" +
                   Heading("What the snow can do") +
                   "Roll in fresh snow and the ball grows. Lay it down and it stays: walls, ramps, towers. Packed tracks are fast.";
        var right = Heading("What I can do") +
                    Skill(true, "Roll", TouchControls.IsUsed ? "{move}. Push it far out to go faster" : "{move}, and {fast} to go faster") + Skill(true, "Jump", "{jump}, longer for higher") +
                    Skill(true, "Dig", TouchControls.IsUsed ? "Hold {dig}" : "Hold {dig} (or C)") +
                    Skill(true, "Lay snow", TouchControls.IsUsed ? "Hold {build}" : "Hold {build} (or right click)") +
                    Skill(true, "Stand up, roll up, talk", "{use}") + Skill(true, "Plant a pine cone", "{throw} on grass, standing up") +
                    Skill(story.CanDive, "Dive", "Jump, then {use} in the air. Digs deep") +
                    Skill(story.CanThrow, "Throw snow", "{throw} as a ball") +
                    (story.CanFly ? Skill(true, "Fly the kite", "Hold {jump} in the air. Warm air lifts") : "");
        return (left, Ui.Keys(right));
    }

    private (string, string) WriteSettings()
    {
        var options = Options;
        var left = Heading("Settings") + "\n" + string.Join("\n\n", options.Select((option, i) =>
            $"<link=\"{i}\">{(i == _rows[3] ? Ui.Paint("\u25ba " + option.text, Ui.Red) : "   " + option.text)}</link>"));
        var right = (options[_rows[3]].text.StartsWith(PlayTime.Title)
                        ? Heading(PlayTime.Title) + $"\n{PlayTime.Note}\n\n{Ui.Paint("www.522.games/privacy", Ui.Faded)}\n\n\n"
                        : Heading("Good to know") + "\nThe game saves by itself.\n\n" + (TouchControls.IsUsed ? "Tap" : "Press") +
                          " {next} while playing to unfold the note, and again to follow another task.\n\n" +
                          "Starting over throws away your islands and all your tracks in the snow.\n\n\n") +
                    Heading("Made by") + "\nArt: Johan\nCode and design: August\nMusic, sound and effects: Jonas\n" +
                    "More music: PeriTune, Kevin MacLeod, HorrorPen and Otto Halm\u00e9n";
        return (left, Ui.Keys(right));
    }
}
