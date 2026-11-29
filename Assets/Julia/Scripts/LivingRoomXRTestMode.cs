using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;
#endif

/// <summary>
/// Editor-only switch for testing with or without a headset (Tools > Living Room > XR Test Mode):
/// <list type="bullet">
/// <item><b>Auto</b> (default): if no headset session is running shortly after Play, the XR Interaction
/// Simulator is added so the scene can be driven with keyboard and mouse.</item>
/// <item><b>Simulator</b>: OpenXR is not started at all (Link is never touched) and the simulator is used.</item>
/// <item><b>Headset</b>: the simulator is never added.</item>
/// </list>
/// Does nothing in builds.
/// </summary>
public sealed class LivingRoomXRTestMode : MonoBehaviour
{
#if UNITY_EDITOR
    private enum Mode { Auto, Simulator, Headset }

    private const string ModeKey = "LivingRoom.XRTestMode";
    private const string RestoreKey = "LivingRoom.XRTestMode.RestoreXROnStart";
    private const string SimulatorPath =
        "Assets/Samples/XR Interaction Toolkit/3.6.1/XR Interaction Simulator/XR Interaction Simulator.prefab";
    private const string MenuRoot = "Tools/Living Room/XR Test Mode/";
    private const string AutoItem = MenuRoot + "Auto (simulator when no headset)";
    private const string SimulatorItem = MenuRoot + "Simulator only (no headset)";
    private const string HeadsetItem = MenuRoot + "Headset only";
    // How long Auto waits for a headset session before falling back to the simulator.
    private const float HeadsetWait = 1.5f;

    private static Mode Current => (Mode)EditorPrefs.GetInt(ModeKey, (int)Mode.Auto);

    [MenuItem(AutoItem, false, 0)] private static void UseAuto() => Set(Mode.Auto);
    [MenuItem(SimulatorItem, false, 1)] private static void UseSimulator() => Set(Mode.Simulator);
    [MenuItem(HeadsetItem, false, 2)] private static void UseHeadset() => Set(Mode.Headset);
    [MenuItem(AutoItem, true)] private static bool CheckAuto() => Check(AutoItem, Mode.Auto);
    [MenuItem(SimulatorItem, true)] private static bool CheckSimulator() => Check(SimulatorItem, Mode.Simulator);
    [MenuItem(HeadsetItem, true)] private static bool CheckHeadset() => Check(HeadsetItem, Mode.Headset);

    private static bool Check(string item, Mode mode)
    {
        Menu.SetChecked(item, Current == mode);
        return !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    private static void Set(Mode mode)
    {
        EditorPrefs.SetInt(ModeKey, (int)mode);
        Debug.Log($"XR Test Mode: {mode}. Takes effect the next time you press Play.");
    }

    [InitializeOnLoadMethod]
    private static void HookPlayMode()
    {
        // Undo a temporary change left behind if the editor closed or crashed during play.
        RestoreXRStartup();
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode && Current == Mode.Simulator)
                SkipXRStartup();
            else if (state == PlayModeStateChange.EnteredEditMode)
                RestoreXRStartup();
        };
    }

    private static XRGeneralSettings StandaloneXR() =>
        XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);

    private static void SkipXRStartup()
    {
        // For this play session only: do not start OpenXR, so Link and the headset are left alone.
        XRGeneralSettings settings = StandaloneXR();
        if (settings == null || !settings.InitManagerOnStart)
            return;
        EditorPrefs.SetBool(RestoreKey, true);
        settings.InitManagerOnStart = false;
    }

    private static void RestoreXRStartup()
    {
        if (!EditorPrefs.GetBool(RestoreKey, false))
            return;
        XRGeneralSettings settings = StandaloneXR();
        if (settings != null)
            settings.InitManagerOnStart = true;
        EditorPrefs.DeleteKey(RestoreKey);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Current == Mode.Headset)
            return;
        var runner = new GameObject("XR Test Mode");
        DontDestroyOnLoad(runner);
        runner.AddComponent<LivingRoomXRTestMode>();
    }

    private float waited;

    private void Update()
    {
        if (FindAnyObjectByType<XRInteractionSimulator>() != null)
        {
            Destroy(gameObject);
            return;
        }
        if (Current == Mode.Auto && HeadsetRunning())
        {
            Debug.Log("XR Test Mode: headset found, using it.");
            Destroy(gameObject);
            return;
        }
        waited += Time.unscaledDeltaTime;
        if (Current == Mode.Simulator || waited >= HeadsetWait)
        {
            SpawnSimulator();
            Destroy(gameObject);
        }
    }

    private static bool HeadsetRunning()
    {
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        return displays.Exists(display => display.running);
    }

    private static void SpawnSimulator()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPath);
        if (prefab == null)
        {
            Debug.LogWarning("XR Test Mode: the XR Interaction Simulator sample is missing. Import it from " +
                "Package Manager > XR Interaction Toolkit > Samples.");
            return;
        }
        GameObject simulator = Instantiate(prefab);
        simulator.name = prefab.name;
        DontDestroyOnLoad(simulator);
        Debug.Log("XR Test Mode: no headset, so the XR Interaction Simulator is driving the player. " +
            "WASD/QE move, right-drag looks, Tab cycles head/controllers, Shift+IJKL is the left stick, " +
            "T trigger, G grip. Change this under Tools > Living Room > XR Test Mode.");
    }
#endif
}
