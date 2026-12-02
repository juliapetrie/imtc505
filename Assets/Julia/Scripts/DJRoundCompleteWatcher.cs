using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Opens the portal a set time after the player finishes one round of the DJ booth challenge
/// (the "YOU'RE THE DJ!" screen, reached once the fader, scratch, crossfade and both FX pads are done).
/// It only READS LivingRoomDJ, so none of the living room scripts are changed.
///
/// IMPORTANT: LivingRoomDJ.Challenge and its step are "internal", so this file must be in the same
/// assembly as the living room scripts. Save it in the same folder as LivingRoomDJ.cs (or in the same
/// Assembly Definition if you use one).
///
/// Put this on any object (for example the same one as PortalReveal) and assign the fields below.
/// </summary>
public class DJRoundCompleteWatcher : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The DJ booth. Leave empty to find it in the scene.")]
    public LivingRoomDJ dj;

    [Tooltip("The portal controller to reveal. It appears where you placed it in the scene.")]
    public PortalReveal portalReveal;

    [Header("Timing")]
    [Tooltip("Seconds between finishing the round and the portal appearing.")]
    public float delaySeconds = 15f;

    [Tooltip("If ticked, tapping REMIX (which starts a new round) before the time is up cancels the countdown. " +
             "Unticked: the portal opens on time no matter what the player does.")]
    public bool cancelIfRoundRestarts = false;

    [Header("Events")]
    [Tooltip("Fires once, the moment the round is finished (the countdown starts).")]
    public UnityEvent onRoundComplete;

    [Tooltip("Fires once, when the portal is revealed.")]
    public UnityEvent onPortalOpened;

    [Header("Testing")]
    public bool logProgress = true;

    bool _counting;
    bool _fired;
    float _openAt;

    void Update()
    {
        if (_fired) return;

        if (dj == null)
        {
            dj = FindFirstObjectByType<LivingRoomDJ>();
            if (dj == null) return;
        }

        // The challenge is built when the DJ booth starts, so it may not exist for the first frames.
        var challenge = dj.Challenge;
        if (challenge == null) return;

        bool complete = challenge.TestStep == "Complete";

        if (!_counting)
        {
            if (!complete) return;
            _counting = true;
            _openAt = Time.time + delaySeconds;
            if (logProgress) Debug.Log($"DJRoundCompleteWatcher: round finished, portal opens in {delaySeconds:0} s.", this);
            onRoundComplete?.Invoke();
            return;
        }

        if (!complete && cancelIfRoundRestarts)
        {
            _counting = false;
            if (logProgress) Debug.Log("DJRoundCompleteWatcher: a new round started, countdown cancelled.", this);
            return;
        }

        if (Time.time >= _openAt) Fire();
    }

    void Fire()
    {
        _fired = true;
        if (logProgress) Debug.Log("DJRoundCompleteWatcher: opening the portal.", this);
        if (portalReveal != null) portalReveal.Reveal();
        onPortalOpened?.Invoke();
    }

    [ContextMenu("Open portal now (test)")]
    void OpenNow()
    {
        if (!_fired) Fire();
    }
}
