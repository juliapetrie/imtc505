using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Opens a portal after the FINAL (fourth) handshake. That NPC is spawned at runtime by NPCManager,
/// so there is nothing to attach the portal to: this listens to NPCManager.OnAllCompleted instead.
/// It does not change NPCManager, NPCController or the handshake scripts.
///
/// Put it on the same object as the portal's PortalReveal (or any object in the CAMPUS scene)
/// and assign the fields below.
/// </summary>
public class FinalHandshakePortalLink : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Leave empty to find the NPCManager in the scene.")]
    public NPCManager manager;

    [Tooltip("The portal controller to reveal. It appears where you placed it in the scene (or in front of the player, per its own settings).")]
    public PortalReveal portalReveal;

    [Header("Timing")]
    [Tooltip("Seconds after the final handshake before the portal appears.")]
    public float delaySeconds = 2f;

    [Header("Reloads")]
    [Tooltip("If the final handshake was already done earlier (for example the campus scene reloaded), show the portal straight away.")]
    public bool revealAtOnceIfAlreadyDone = true;

    [Header("Events")]
    public UnityEvent onHandshakeDone;
    public UnityEvent onPortalOpened;

    [Header("Testing")]
    public bool logProgress = true;

    bool _fired;

    IEnumerator Start()
    {
        if (manager == null) manager = FindFirstObjectByType<NPCManager>();
        if (manager == null)
        {
            Debug.LogWarning("FinalHandshakePortalLink: no NPCManager in the scene.", this);
            yield break;
        }

        manager.OnAllCompleted += HandleAllCompleted;

        // Wait a frame so the portal's own startup (hiding it) has run first.
        yield return null;

        if (revealAtOnceIfAlreadyDone && GameState.FinalHandshakeCompleted)
        {
            if (logProgress) Debug.Log("FinalHandshakePortalLink: final handshake already done, showing the portal.", this);
            Open();
        }
    }

    void OnDestroy()
    {
        if (manager != null) manager.OnAllCompleted -= HandleAllCompleted;
    }

    void HandleAllCompleted()
    {
        // OnAllCompleted can also fire in other cases. Only react to the final handshake.
        if (_fired || !GameState.FinalHandshakeCompleted) return;
        if (logProgress) Debug.Log($"FinalHandshakePortalLink: final handshake done, portal opens in {delaySeconds:0.#} s.", this);
        onHandshakeDone?.Invoke();
        StartCoroutine(OpenAfterDelay());
    }

    IEnumerator OpenAfterDelay()
    {
        if (delaySeconds > 0f) yield return new WaitForSeconds(delaySeconds);
        Open();
    }

    void Open()
    {
        if (_fired) return;
        _fired = true;
        if (portalReveal != null) portalReveal.Reveal();
        onPortalOpened?.Invoke();
    }

    [ContextMenu("Open portal now (test)")]
    void OpenNow() { Open(); }
}
