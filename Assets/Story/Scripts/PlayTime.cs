// Counts how long the game is played, for admin.522.games. The same file is in all our Unity games: it comes from play/ in the
// fttg repo, where the README says what is counted and why. Only `Game` differs.
//
// In a browser, https://www.522.games/play.js on the page does the counting, and this only has the setting.
using System.Runtime.InteropServices;
using UnityEngine;
#if !UNITY_WEBGL || UNITY_EDITOR
using System;
using System.Text;
using UnityEngine.Networking;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
#endif

public static class PlayTime
{
    /// <summary>The slug on 522.games.</summary>
    const string Game = "after-the-fire";

    public const string Title = "Share play time";
#if UNITY_WEBGL
    public const string Note = "Sends how long the game is open and played, your country, and what kind of device, system and browser you use. No name, and nothing else you do in the game.";
#else
    public const string Note = "Sends how long the game is open and played, your country, and what kind of device and system you use. No name, and nothing else you do in the game.";
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern int PlayTimeOn();
    [DllImport("__Internal")] static extern void PlayTimeTurn(int on);
    [DllImport("__Internal")] static extern void PlayTimePlaying(int playing);

    /// <summary>The setting. It is on until the player turns it off.</summary>
    public static bool On { get => PlayTimeOn() != 0; set => PlayTimeTurn(value ? 1 : 0); }

    /// <summary>True from when a match or a level begins, until the player is back in the menu.</summary>
    public static bool Playing { set => PlayTimePlaying(value ? 1 : 0); }
#else
    const string Key = "522-play-time";
    static bool? playing;

    /// <summary>The setting. It is on until the player turns it off.</summary>
    public static bool On
    {
        get => PlayerPrefs.GetString(Key) != "off";
        set
        {
            if (value) PlayerPrefs.DeleteKey(Key);
            else PlayerPrefs.SetString(Key, "off");
            PlayerPrefs.Save();
        }
    }

    /// <summary>True from when a match or a level begins, until the player is back in the menu.</summary>
    public static bool Playing { set => playing = value; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Begin()
    {
        if (Application.isEditor || Debug.isDebugBuild || Application.isBatchMode) return;
        var counter = new GameObject("Play time") { hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.DontDestroyOnLoad(counter);
        counter.AddComponent<Counter>();
    }

    sealed class Counter : MonoBehaviour
    {
        const string Address = "https://522-visits.522-games.workers.dev/play";
        /// <summary>Seconds without any input before nobody is thought to be there.</summary>
        const float Away = 90;

        // Only for this one time that the game is open. It is never saved.
        readonly string id = Guid.NewGuid().ToString("N").Substring(0, 24);
        float touched, open, played, next = 10;
        int sent = -1;
        Vector2 pointer;

        void Update()
        {
            var now = Time.realtimeSinceStartup;
            if (Touched()) touched = now;
            if (!Application.isFocused || now - touched > Away || !On) return;
            // A computer that slept does not count
            var passed = Mathf.Min(Time.unscaledDeltaTime, 2);
            open += passed;
            if (playing == true) played += passed;
            if (open < next) return;
            next = open < 60 ? 60 : open < 180 ? 180 : open + 300;
            Send();
        }

        void OnApplicationPause(bool paused) { if (paused) Send(); }
        void OnApplicationFocus(bool focused) { if (!focused) Send(); }
        void OnApplicationQuit() => Send();

        /// <summary>The total so far, so it does not matter if one gets lost.</summary>
        void Send()
        {
            var seconds = Mathf.RoundToInt(open);
            // Going back and forth between windows is not worth a message each time
            if (!On || seconds < sent + 5) return;
            sent = seconds;
            var also = playing == null ? "" : $",\"playing\":{Mathf.RoundToInt(played)}";
            var body = $"{{\"game\":\"{Game}\",\"id\":\"{id}\",\"on\":\"{System}\",\"open\":{seconds}{also}}}";
            var request = new UnityWebRequest(Address, "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" },
                timeout = 10,
            };
            request.SendWebRequest().completed += _ => request.Dispose();
        }

        static string System => Application.platform switch
        {
            RuntimePlatform.OSXPlayer => "Mac",
            RuntimePlatform.WindowsPlayer => "Windows",
            RuntimePlatform.LinuxPlayer => "Linux",
            RuntimePlatform.Android => "Android",
            _ => SystemInfo.deviceModel.StartsWith("iPad") ? "iPad" : "iPhone",
        };

        bool Touched()
        {
#if ENABLE_INPUT_SYSTEM
            var at = Pointer.current?.position.ReadValue() ?? pointer;
            var moved = at != pointer;
            pointer = at;
            if (moved || Keyboard.current?.anyKey.isPressed == true || Pointer.current?.press.isPressed == true) return true;
            if (Mouse.current != null && (Mouse.current.delta.ReadValue() != Vector2.zero || Mouse.current.scroll.ReadValue() != Vector2.zero || Mouse.current.rightButton.isPressed)) return true;
            var pad = Gamepad.current;
            return pad != null && (pad.leftStick.ReadValue().magnitude > 0.3f || pad.rightStick.ReadValue().magnitude > 0.3f || pad.leftTrigger.isPressed || pad.rightTrigger.isPressed || pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.buttonWest.isPressed || pad.buttonNorth.isPressed || pad.dpad.ReadValue() != Vector2.zero);
#else
            var at = (Vector2)Input.mousePosition;
            var moved = at != pointer;
            pointer = at;
            return moved || Input.anyKey || Input.touchCount > 0 || Input.mouseScrollDelta != Vector2.zero || Input.GetAxisRaw("Mouse X") != 0 || Input.GetAxisRaw("Mouse Y") != 0;
#endif
        }
    }
#endif
}
