using System.Collections;
using UnityEngine;

/// <summary>
/// Shows a world-space UI board in the campus once the required number of memories are completed
/// and the player is back on campus. Put on an EMPTY object in the CAMPUS scene (not on the board itself,
/// because the board is switched off at the start and that would stop this script's countdown).
/// The board itself should be a world-space Canvas (kept inactive or with a CanvasGroup).
/// </summary>
public class FinalBoardReveal : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The board object (a world-space Canvas or its parent). It is hidden at the start.")]
    public GameObject board;
    [Tooltip("Optional. Used to fade the board in.")]
    public CanvasGroup fade;

    [Header("When")]
    public int requiredMemories = 3;
    [Tooltip("Seconds after arriving on campus, so the campus changes and sparkle wave play first.")]
    public float delaySeconds = 6f;
    [Tooltip("Show it only the first time. Tick off to show it on every return after the requirement is met.")]
    public bool showOnlyOnce = true;

    [Header("Where")]
    [Tooltip("Place the board in front of the player when it appears. Untick if the board has PlaceInFrontOfPlayer on it, or to leave it where you put it in the scene.")]
    public bool placeInFrontOfPlayer = true;
    public float distance = 1.8f;
    [Tooltip("Height above the floor (metres). Eye level is about 1.5.")]
    public float height = 1.5f;
    public float fadeSeconds = 1.2f;

    [Header("Testing")]
    public bool logProgress = true;

    // Static, so it survives scene loads (like GameState).
    static bool s_shown;

    // With "Reload Domain" off in Enter Play Mode Options, statics survive pressing Play again. Reset here.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { s_shown = false; }

    // Called by the restart button so the board can appear again on the next playthrough.
    public static void ResetState() { s_shown = false; }

    IEnumerator Start()
    {
        if (board == null) yield break;
        board.SetActive(false);

        if (logProgress)
            Debug.Log($"[FinalBoard] memories {GameState.MemoriesCompleted}/{requiredMemories}, shown before: {s_shown}", this);

        if (GameState.MemoriesCompleted < requiredMemories) yield break;
        if (showOnlyOnce && s_shown) yield break;

        yield return new WaitForSeconds(delaySeconds);
        Show();
    }

    public void Show()
    {
        s_shown = true;

        Camera cam = Camera.main;
        if (placeInFrontOfPlayer && cam != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;

            // Height is measured from the floor under the headset.
            float floorY = cam.transform.position.y;
            if (Physics.Raycast(cam.transform.position, Vector3.down, out RaycastHit hit, 5f,
                    ~0, QueryTriggerInteraction.Ignore))
                floorY = hit.point.y;

            Vector3 pos = cam.transform.position + forward * distance;
            pos.y = floorY + height;
            board.transform.position = pos;
            // The canvas front faces its own +Z, so look away from the player.
            board.transform.rotation = Quaternion.LookRotation(pos - cam.transform.position, Vector3.up);
        }

        board.SetActive(true);
        if (logProgress) Debug.Log("[FinalBoard] board shown.", this);
        if (fade != null) StartCoroutine(FadeIn());
    }

    // Right-click this component's header in the Inspector during Play to test the board without the memory check or delay.
    [ContextMenu("Show board now (test)")]
    void ShowNow() { Show(); }

    IEnumerator FadeIn()
    {
        fade.alpha = 0f;
        for (float t = 0f; t < fadeSeconds; t += Time.deltaTime)
        {
            fade.alpha = Mathf.Clamp01(t / fadeSeconds);
            yield return null;
        }
        fade.alpha = 1f;
    }
}