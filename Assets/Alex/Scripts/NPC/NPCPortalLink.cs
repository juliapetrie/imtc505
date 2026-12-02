using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Opens a portal a moment after a specific NPC's handshake is completed.
/// It only READS NPCController.IsCompleted, so NPCManager, NPCController and the handshake scripts are untouched.
///
/// SETUP (one of these per NPC / portal pair):
///   1. Put this on the same CONTROLLER object as that portal's PortalReveal (not on the NPC, which can be switched off).
///   2. Drag the NPC into "Npc" and the PortalReveal into "Portal Reveal" (leave empty to use the one on this object).
///   3. On the PortalReveal, set Memory Id (e.g. Memory_1), Start Hidden on, Place In Front Of Player on,
///      and Remember Placement on so the portal is still there when the campus reloads.
///
/// Pressing F (NPCManager's test key) completes the current NPC too, so you can test without a headset.
/// </summary>
public class NPCPortalLink : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The NPC whose handshake opens this portal (the one in the scene, from NPCManager's list).")]
    public NPCController npc;
    [Tooltip("The portal to open. Leave empty to use the PortalReveal on this object.")]
    public PortalReveal portalReveal;

    [Header("Timing")]
    [Tooltip("Seconds after the handshake completes before the portal grows in.")]
    public float delaySeconds = 1.5f;

    [Header("Safety")]
    [Tooltip("Do nothing if this portal's memory is already finished (for example after a replay).")]
    public bool skipIfMemoryCompleted = true;

    [Header("Events")]
    public UnityEvent onHandshakeDone;
    public UnityEvent onPortalOpened;

    bool _counting, _fired;
    float _openAt;

    void Awake()
    {
        if (!portalReveal) portalReveal = GetComponent<PortalReveal>();
    }

    void Update()
    {
        if (_fired || !npc || !portalReveal) return;

        if (!_counting)
        {
            if (!npc.IsCompleted) return;
            if (skipIfMemoryCompleted && !string.IsNullOrEmpty(portalReveal.memoryId) &&
                GameState.IsCompleted(portalReveal.memoryId))
            {
                _fired = true;
                return;
            }
            _counting = true;
            _openAt = Time.time + delaySeconds;
            onHandshakeDone?.Invoke();
            Debug.Log($"[NPCPortalLink] {npc.name} handshake done. Portal opens in {delaySeconds:0.#}s.", this);
            return;
        }

        if (Time.time >= _openAt)
        {
            _fired = true;
            portalReveal.Reveal();
            onPortalOpened?.Invoke();
        }
    }
}
