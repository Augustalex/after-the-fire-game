using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif
using UnityEngine;

/// Command line builds: Unity -batchmode -quit -executeMethod BuildScript.Mac -buildOutput <path.app>
public static class BuildScript
{
    public static void Mac()
    {
        Build(BuildTarget.StandaloneOSX);
    }

    public static void Windows() // Needs the "Windows Build Support" module
    {
        Build(BuildTarget.StandaloneWindows64);
    }

    /// Writes an Xcode project. With -simulator it is for the iPhone simulator. Needs the "iOS Build Support" module
    public static void iOS()
    {
        var sdk = PlayerSettings.iOS.sdkVersion;
        var number = PlayerSettings.iOS.buildNumber;
        PlayerSettings.iOS.buildNumber = DateTime.UtcNow.ToString("yyMMddHHmm"); // TestFlight wants a higher one every time
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/app_icon.png");
        PlayerSettings.SetIcons(NamedBuildTarget.iOS,
            PlayerSettings.GetIconSizes(NamedBuildTarget.iOS, IconKind.Any).Select(_ => icon).ToArray(), IconKind.Any);
        if (Environment.GetCommandLineArgs().Contains("-simulator")) PlayerSettings.iOS.sdkVersion = iOSSdkVersion.SimulatorSDK;
        try
        {
            Build(BuildTarget.iOS);
            SayThereAreNoSecrets();
        }
        finally
        {
            PlayerSettings.iOS.buildNumber = number;
            PlayerSettings.iOS.sdkVersion = sdk;
        }
    }

    /// The game has no encryption of its own, so the App Store need not ask about it for every upload
    private static void SayThereAreNoSecrets()
    {
#if UNITY_IOS
        var path = Output + "/Info.plist";
        var info = new PlistDocument();
        info.ReadFromFile(path);
        info.root.SetBoolean("ITSAppUsesNonExemptEncryption", false);
        info.WriteToFile(path);
#endif
    }

    private static string Output
    {
        get
        {
            var args = Environment.GetCommandLineArgs();
            return args[Array.IndexOf(args, "-buildOutput") + 1];
        }
    }

    private static void Build(BuildTarget target)
    {
        var args = Environment.GetCommandLineArgs();
        // Makes GPU timings available to the benchmark, without changing the project
        var frameTiming = PlayerSettings.enableFrameTimingStats;
        if (args.Contains("-frameTiming")) PlayerSettings.enableFrameTimingStats = true;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = Output,
            target = target,
            options = args.Contains("-developmentBuild") ? BuildOptions.Development : BuildOptions.None
        });
        PlayerSettings.enableFrameTimingStats = frameTiming;
        if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }
}
