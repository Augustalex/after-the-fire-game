using UnityEngine;

/// Tests, films and benchmarks run without a window, and shouldn't be heard either.
/// Set ATF_SOUND=1 for a run that needs its sound.
public static class QuietWithoutWindow
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Mute()
    {
        if (Application.isBatchMode && System.Environment.GetEnvironmentVariable("ATF_SOUND") != "1") AudioListener.volume = 0f;
    }
}
