#if UNITY_EDITOR
using System.Collections;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.UI;

internal sealed class LivingRoomVinylCheck : MonoBehaviour
{
    const string Report = "Temp/living-room-vinyl-check.txt";
    const string Pending = "LivingRoom.RunSongButtonCheck";

    [MenuItem("Tools/Living Room/Test Song Buttons")]
    static void Run()
    {
        if (SceneManager.GetActiveScene().name != "LivingRoom")
            return;
        if (Application.isPlaying)
            Install();
        else
        {
            SessionState.SetBool(Pending, true);
            EditorApplication.isPlaying = true;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void OnSceneLoaded()
    {
        if (SessionState.GetBool(Pending, false))
            Install();
    }

    static void Install()
    {
        if (FindAnyObjectByType<LivingRoomVinylCheck>() == null)
            new GameObject("Temporary song button check").AddComponent<LivingRoomVinylCheck>();
    }

    IEnumerator Start()
    {
        File.WriteAllText(Report, "Testing both XR song buttons in Play Mode\n");
        yield return new WaitForSecondsRealtime(1);
        var booth = FindAnyObjectByType<LivingRoomDJ>().Challenge;
        var head = Camera.main.transform;
        var rig = head.GetComponentInParent<XROrigin>().transform;
        var rigPosition = rig.position;
        try
        {
            rig.position += Vector3.ProjectOnPlane(LivingRoomDJChallenge.StandSpot.Value - head.position, Vector3.up);
            yield return null;
            yield return null;
            var pads = FindAnyObjectByType<LivingRoomDJ>().SongButtons;
            if (!booth.TestAtTable || pads.Length < 2 || booth.TestSelection(0) >= 0)
            {
                Log("FAIL: test needs an active booth with two unselected songs.");
                yield break;
            }
            for (int hand = 0; hand < 2; hand++)
            {
                var pointer = LivingRoomInput.MenuPointer(hand);
                var device = InputSystem.AddDevice<XRSimulatedController>();
                InputSystem.SetDeviceUsage(device, hand == 0 ? CommonUsages.LeftHand : CommonUsages.RightHand);
                var space = pointer.GetComponentInParent<UnityEngine.InputSystem.XR.TrackedPoseDriver>(true).transform.parent;
                try
                {
                    Vector3 center = pads[hand].bounds.center;
                    var origin = head.position - Vector3.up * 0.45f + head.right * (hand == 0 ? -0.18f : 0.18f);
                    var state = new XRSimulatedControllerState { isTracked = true, trackingState = 3,
                        devicePosition = space.InverseTransformPoint(origin),
                        deviceRotation = Quaternion.Inverse(space.rotation) * Quaternion.LookRotation(center - origin) };
                    InputSystem.QueueStateEvent(device, state);
                    yield return null;
                    yield return null;
                    foreach (var face in new[] { ControllerButton.PrimaryButton, ControllerButton.SecondaryButton })
                    {
                        var faceDown = state;
                        InputSystem.QueueStateEvent(device, faceDown.WithButton(face));
                        yield return null;
                        InputSystem.QueueStateEvent(device, state);
                        yield return null;
                        if (booth.TestSelection(hand) != -1)
                        {
                            Log("FAIL: a face button loaded a song.");
                            yield break;
                        }
                    }
                    var down = state;
                    if (hand == 0)
                        down.trigger = 1f;
                    else
                        down.grip = 1f;
                    InputSystem.QueueStateEvent(device, down);
                    yield return null;
                    yield return null;
                    InputSystem.QueueStateEvent(device, state);
                    yield return null;
                    yield return null;
                    bool loaded = booth.TestSelection(hand) == hand;
                    Log($"{(loaded ? "PASS" : "FAIL")}: {pointer.handedness} selected {pads[hand].name}, deck {"AB"[hand]} song={booth.TestSelection(hand)}");
                    if (!loaded)
                        yield break;
                }
                finally
                {
                    InputSystem.RemoveDevice(device);
                }
            }
        }
        finally
        {
            rig.position = rigPosition;
            Destroy(gameObject);
            if (SessionState.GetBool(Pending, false))
            {
                SessionState.EraseBool(Pending);
                EditorApplication.isPlaying = false;
            }
        }
    }

    static void Log(string message) => File.AppendAllText(Report, message + "\n");
}
#endif
