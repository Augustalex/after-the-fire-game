using UnityEngine;

/// Tests, films and benchmarks run without a window, and shouldn't be heard either.
/// Set ATF_SOUND=1 for a run that needs its sound, and ATF_SOUND=0 to silence one that has a window.
public static class QuietWithoutWindow
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Mute()
    {
        var sound = System.Environment.GetEnvironmentVariable("ATF_SOUND");
        if (sound == "0" || Application.isBatchMode && sound != "1") AudioListener.volume = 0f;
    }
}
