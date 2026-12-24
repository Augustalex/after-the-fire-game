using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;

/// Plays a scripted run and records frame times and screenshots. Does nothing unless ATF_BENCHMARK names a folder.
[DefaultExecutionOrder(10000)]
public class Benchmark : MonoBehaviour
{
    private const int Width = 1920;
    private const int Height = 1080;

    private readonly List<float> _frames = new();
    private readonly FrameTiming[] _timing = new FrameTiming[1];
    private readonly List<double> _cpu = new();
    private string _folder;
    private float _seconds;
    private Keyboard _keyboard;
    private RenderTexture _target;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        var folder = Environment.GetEnvironmentVariable("ATF_BENCHMARK");
        if (string.IsNullOrEmpty(folder)) return;
        var runner = new GameObject("Benchmark").AddComponent<Benchmark>();
        runner._folder = folder;
        runner._seconds = float.Parse(Environment.GetEnvironmentVariable("ATF_BENCHMARK_SECONDS") ?? "30",
            CultureInfo.InvariantCulture);
        DontDestroyOnLoad(runner.gameObject);
    }

    private IEnumerator Start()
    {
        Directory.CreateDirectory(_folder);
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        _keyboard = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
        _target = new RenderTexture(Width, Height, 24);

        yield return Shot("00-start", 2f);
        yield return Shot("01-intro-done", 4f);
        if (Environment.GetEnvironmentVariable("ATF_HANDLING") != null)
        {
            yield return MeasureHandling();
            Quit();
            yield break;
        }

        // Through the first conversation, and then away from home as a ball.
        Dialogue.AutoAdvance = true;
        while (!Story.Instance.IsReady || Story.Instance.InScene) yield return null;
        yield return new WaitForSecondsRealtime(1f);
        Hold(Key.S, Key.LeftShift);
        yield return Shot("02-rolling", 4f);

        _frames.Clear();
        _cpu.Clear();
        var end = Time.realtimeSinceStartup + _seconds;
        var step = 0;
        var turns = new[] 
        {
            new[] {Key.W, Key.LeftShift}, new[] {Key.W, Key.D}, new[] {Key.W, Key.LeftCtrl}, new[] {Key.W, Key.A}
        };
        while (Time.realtimeSinceStartup < end)
        {
            Hold(turns[step++ % turns.Length]);
            yield return new WaitForSecondsRealtime(2.5f);
        }

        var frames = _frames.ToArray();
        var cpu = _cpu.ToArray();
        yield return Shot("03-far", 0f);
        Write(frames, cpu);
        Quit();
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(0);
#else
        Application.Quit();
#endif
    }

    /// Rolls straight ahead, sprints and jumps, and writes down how the ball responds.
    private IEnumerator MeasureHandling()
    {
        var lines = new List<string> {"phase,time,x,y,z,scale"};
        var start = 0f;

        IEnumerator Record(string phase, float seconds, params Key[] keys)
        {
            Hold(keys);
            var end = Time.time + seconds;
            while (Time.time < end)
            {
                yield return new WaitForFixedUpdate();
                var ball = GameObject.FindWithTag("Player");
                if (!ball) continue;
                var p = ball.transform.position;
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1:F3},{2:F3},{3:F3},{4:F3},{5:F3}", phase,
                    Time.time - start, p.x, p.y, p.z, ball.transform.localScale.x));
            }
        }

        yield return Record("wake", .4f, Key.S);
        yield return Record("wake", .2f);
        start = Time.time;
        yield return Record("roll", 9f, Key.S);
        yield return Record("jump", .5f, Key.S, Key.Space);
        yield return Record("jump", 1.5f, Key.S);
        yield return Record("sprint", 9f, Key.S, Key.LeftShift);
        yield return Record("coast", 3f);
        File.WriteAllLines(Path.Combine(_folder, "handling.csv"), lines);
        yield return Shot("04-handling", 0f);
    }

    private void Hold(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

    private void Update()
    {
        _frames.Add(Time.unscaledDeltaTime * 1000f);
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, _timing) > 0) _cpu.Add(_timing[0].cpuMainThreadFrameTime);
    }

    /// Without a window Unity doesn't draw cameras by itself, so ask for the picture every frame.
    private void LateUpdate()
    {
        if (!Application.isBatchMode || Camera.main == null) return;
        var request = new RenderPipeline.StandardRequest {destination = _target};
        RenderPipeline.SubmitRenderRequest(Camera.main, request);
    }

    private IEnumerator Shot(string label, float delay)
    {
        if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
        yield return null;
        var previous = RenderTexture.active;
        RenderTexture.active = _target;
        var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        RenderTexture.active = previous;
        File.WriteAllBytes(Path.Combine(_folder, label + ".png"), image.EncodeToPNG());
        Destroy(image);
        var player = GameObject.FindWithTag("Player");
        Debug.Log($"BENCH {label} camera={(Camera.main ? Camera.main.transform.position : default)} " +
                  $"player={(player ? player.transform.position : default)}");
    }

    private void Write(float[] frames, double[] cpu)
    {
        Array.Sort(frames);
        Array.Sort(cpu);
        string Percentile(IReadOnlyList<double> sorted, double p) =>
            sorted.Count == 0 ? "n/a" : sorted[(int) (p * (sorted.Count - 1))].ToString("F3", CultureInfo.InvariantCulture);
        var wall = frames.Select(f => (double) f).ToArray();
        var text = $"frames {wall.Length}\nmean {wall.Average().ToString("F3", CultureInfo.InvariantCulture)}\n" +
                   $"p50 {Percentile(wall, .5)}\np95 {Percentile(wall, .95)}\np99 {Percentile(wall, .99)}\n" +
                   $"max {Percentile(wall, 1)}\nmain p50 {Percentile(cpu, .5)}\nmain p99 {Percentile(cpu, .99)}\n" +
                   $"gameobjects {FindObjectsByType<Transform>().Length}\n";
        File.WriteAllText(Path.Combine(_folder, "frames.txt"), text);
        Debug.Log("BENCH result\n" + text);
    }
}
