using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Opens the portal once the PLAYER's marshmallow is toasted well enough: cooked enough, even enough,
/// and not burnt. It only READS RoastableMarshmallow (averageCook and evenness), so that script
/// is left untouched.
///
/// NPC marshmallows are never watched: list them under "Ignore", or leave "Skip Marshmallows Held By NPCs"
/// ticked (it skips any marshmallow that is a child of an object with a NavMeshAgent).
///
/// Put this on any object (for example the same one as PortalReveal) and assign the fields below.
/// </summary>
public class MarshmallowRoastWatcher : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The player's marshmallow. Best to assign it. If it is empty, or the marshmallow is destroyed " +
             "and replaced, the watcher looks for another one that is not ignored.")]
    public RoastableMarshmallow marshmallow;

    [Tooltip("Marshmallows to never watch, for example the NPC's.")]
    public RoastableMarshmallow[] ignore;

    [Tooltip("Also skip any marshmallow that is a child of an object with a NavMeshAgent (the NPCs).")]
    public bool skipMarshmallowsHeldByNPCs = true;

    [Tooltip("Optional. The portal controller to reveal. It appears where you placed it in the scene.")]
    public PortalReveal portalReveal;

    [Header("What counts as 'done'")]
    [Range(0f, 1f), Tooltip("Average cook must be at least this. With the default gradient, 0.35 is golden and 0.7 is brown.")]
    public float minAverageCook = 0.4f;

    [Range(0f, 1f), Tooltip("Average cook must be no more than this. Stops a fully burnt marshmallow counting as 'even'.")]
    public float maxAverageCook = 0.8f;

    [Range(0f, 1f), Tooltip("Evenness must be at least this. 1 = every side cooked equally, 0.7 = the best and worst sides differ by at most 0.3.")]
    public float minEvenness = 0.7f;

    [Tooltip("The marshmallow must stay in the good range this many seconds, so a passing moment doesn't count.")]
    public float holdSeconds = 1f;

    [Header("Burnt")]
    [Range(0f, 1f), Tooltip("Above this average cook the marshmallow counts as burnt.")]
    public float burntAverageCook = 0.9f;

    [Header("Events")]
    [Tooltip("Fires once when the marshmallow is done. Use for a sound, a light, a message.")]
    public UnityEvent onDone;

    [Tooltip("Fires each time the marshmallow becomes burnt before the portal has opened (for example to respawn it or show a hint).")]
    public UnityEvent onBurnt;

    [Header("Testing")]
    public bool logProgress = false;

    float _held;
    bool _fired;
    bool _wasBurnt;
    float _nextLog;
    float _nextSearch;
    RoastableMarshmallow _lastWatched;

    bool IsAllowed(RoastableMarshmallow candidate)
    {
        if (candidate == null) return false;
        if (ignore != null)
            foreach (var skipped in ignore)
                if (skipped == candidate) return false;
        if (skipMarshmallowsHeldByNPCs &&
            candidate.GetComponentInParent<UnityEngine.AI.NavMeshAgent>() != null) return false;
        return true;
    }

    void FindMarshmallow()
    {
        // An assigned marshmallow is trusted unless it was destroyed or is on the ignore list.
        if (marshmallow != null && IsAllowed(marshmallow)) return;
        marshmallow = null;

        var all = FindObjectsByType<RoastableMarshmallow>(FindObjectsSortMode.None);
        foreach (var candidate in all)
        {
            if (!IsAllowed(candidate)) continue;
            marshmallow = candidate;
            if (logProgress) Debug.Log("MarshmallowRoastWatcher: now watching " + candidate.name, this);
            return;
        }
    }

    void Update()
    {
        if (_fired) return;

        // The marshmallow may be dropped, destroyed or respawned, so look again (twice a second) when it is gone.
        if (marshmallow == null)
        {
            _held = 0f;
            _wasBurnt = false;
            if (Time.time < _nextSearch) return;
            _nextSearch = Time.time + 0.5f;
            FindMarshmallow();
            if (marshmallow == null) return;
        }

        // A different marshmallow than before (for example a fresh one after a reset): start counting again.
        if (marshmallow != _lastWatched)
        {
            _lastWatched = marshmallow;
            _held = 0f;
            _wasBurnt = false;
        }

        float cook = marshmallow.averageCook;
        float even = marshmallow.evenness;

        bool burnt = cook >= burntAverageCook;
        if (burnt && !_wasBurnt) onBurnt?.Invoke();
        _wasBurnt = burnt;

        bool good = cook >= minAverageCook && cook <= maxAverageCook && even >= minEvenness;
        _held = good ? _held + Time.deltaTime : 0f;

        if (logProgress && Time.time >= _nextLog)
        {
            _nextLog = Time.time + 0.5f;
            Debug.Log($"Marshmallow {marshmallow.name}: cook {cook:F2}, even {even:F2}, good for {_held:F1}s", this);
        }

        if (_held >= holdSeconds) Fire();
    }

    void Fire()
    {
        _fired = true;
        Debug.Log("MarshmallowRoastWatcher: the marshmallow is perfectly toasted.", this);

        if (portalReveal != null) portalReveal.Reveal();
        onDone?.Invoke();
    }
}
