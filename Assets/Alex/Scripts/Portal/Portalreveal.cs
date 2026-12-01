using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Controls when a portal appears, and where. Put this on a CONTROLLER object (not on the
/// portal itself, since the portal gets switched off) and drag the portal into the "portal" slot.
///
/// CAMPUS: startHidden on, placeInFrontOfPlayer on, rememberPlacement on, memoryId set.
///   Call Reveal() when the handshake finishes. The portal grows in where the player is looking,
///   and the campus puts it back in the same spot every time it reloads, so the player can
///   go back into the memory whenever they like.
/// MEMORY SCENE (exit portal): startHidden on, placeInFrontOfPlayer on. Call Reveal() when the
///   task is done. Tick showAtOnceIfCompleted so a revisit has the exit ready straight away.
///
/// The Return Point object (see PortalTrigger) should be a CHILD of the portal, so it moves with it.
/// </summary>
public class PortalReveal : MonoBehaviour
{
    public GameObject portal;

    [Header("Visibility")]
    public bool startHidden = true;
    [Tooltip("Automatically reveal after this many seconds. -1 = only reveal when Reveal() is called.")]
    public float revealAfterSeconds = -1f;

    [Header("Reveal animation")]
    public float growDuration = 1.5f;
    public AudioSource revealSound;

    [Header("Placement: appear where the player is looking")]
    [Tooltip("Put the portal in front of the player when it is revealed.")]
    public bool placeInFrontOfPlayer = false;
    public float distanceFromPlayer = 1.5f;
    [Tooltip("Turn the spot left (-) or right (+) of where the player is looking, in degrees. " +
             "Useful so the portal doesn't appear on top of the person they just shook hands with.")]
    [Range(-90f, 90f)] public float angleFromGaze = 0f;
    [Tooltip("Snap the portal to the floor below the chosen spot. Leave empty (Nothing) to keep the portal's own height.")]
    public LayerMask groundLayers = 0;
    [Tooltip("Height of the portal's pivot above the floor. Use 0 if its pivot is at its feet.")]
    public float heightAboveGround = 0f;
    [Tooltip("If something on these layers (walls, trees) is in the way, the portal is placed closer. Leave empty to skip the check.")]
    public LayerMask obstacleLayers = 0;
    public float obstacleClearance = 0.5f;
    [Tooltip("After placing (and snapping to the ground), nudge the portal to the nearest walkable NavMesh point, " +
             "so it never appears somewhere the player can't stand.")]
    public bool snapToNavMesh = false;
    [Tooltip("How far (metres) to search for walkable ground. If nothing is found, the portal stays where it was.")]
    public float navMeshSearchRadius = 3f;
    [Tooltip("Tick if the portal appears facing away from the player.")]
    public bool flipFacing = false;

    [Header("Which memory this portal belongs to")]
    [Tooltip("Same id as on the PortalTrigger, for example Memory_1.")]
    public string memoryId;

    [Header("Campus: keep the portal where it appeared")]
    [Tooltip("Remember where the portal appeared and put it back there after the campus reloads.")]
    public bool rememberPlacement = false;

    [Header("Memory scene: coming back later")]
    [Tooltip("If the player has already finished this memory (a revisit), show the portal straight away at its default spot.")]
    public bool showAtOnceIfCompleted = false;

    [Header("Campus: close after returning (optional, leave off to keep the portal)")]
    [Tooltip("Hide this portal once its memory has been finished.")]
    public bool hideIfMemoryCompleted = false;
    [Tooltip("When the player has just returned from this memory, shrink the portal closed instead of removing it instantly.")]
    public bool closeWithAnimation = true;
    [Tooltip("Wait this long after arriving back, so the fade-in finishes first.")]
    public float closeDelay = 1.5f;
    public float closeDuration = 1.5f;
    public AudioSource closeSound;

    [Header("Sparkles (optional)")]
    [Tooltip("An AfterglowSparkle on the portal (Trigger: Script Only, Required Memories: 0). " +
             "It starts by itself as soon as the portal is open, so no touch is needed.")]
    public AfterglowSparkle portalSparkle;

    [Header("Events")]
    public UnityEvent onRevealed;

    Vector3 _fullScale;
    bool _revealed;

    void Awake()
    {
        if (portal == null)
        {
            Debug.LogError("PortalReveal: assign the portal object.", this);
            return;
        }

        _fullScale = portal.transform.localScale;
        bool memoryDone = !string.IsNullOrEmpty(memoryId) && GameState.IsCompleted(memoryId);

        if (hideIfMemoryCompleted && memoryDone)
        {
            _revealed = true; // locks it so Reveal() can't bring it back

            // Animate only on the visit right after finishing this memory.
            // On later campus loads it is already closed, so just hide it.
            if (closeWithAnimation && GameState.LastCompletedMemoryId == memoryId)
            {
                foreach (var c in portal.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                StartCoroutine(CloseAfterDelay());
            }
            else
            {
                portal.SetActive(false);
            }
            return;
        }

        // The campus was reloaded: put the portal back exactly where it appeared.
        if (rememberPlacement && GameState.TryGetPortalPlacement(memoryId, out var savedPosition, out var savedRotation))
        {
            portal.transform.SetPositionAndRotation(savedPosition, savedRotation);
            portal.transform.localScale = _fullScale;
            portal.SetActive(true);
            _revealed = true; // Reveal() does nothing now, so a second handshake can't move it
            StartSparkle();
            return;
        }

        // Revisiting a finished memory: the exit is ready straight away.
        if (showAtOnceIfCompleted && memoryDone)
        {
            portal.SetActive(true);
            _revealed = true;
            StartSparkle();
            return;
        }

        if (startHidden) portal.SetActive(false);
    }

    void Start()
    {
        if (startHidden && revealAfterSeconds >= 0f)
            Invoke(nameof(Reveal), revealAfterSeconds);

        // A portal that is never hidden is open from the start, so start its sparkle now.
        if (!startHidden && !_revealed && portal != null && portal.activeInHierarchy)
            StartSparkle();
    }

    /// <summary>Hook this to the handshake finishing or the task being completed (UnityEvent, or code).</summary>
    public void Reveal()
    {
        if (_revealed || portal == null) return;
        _revealed = true;
        StartCoroutine(GrowIn());
    }

    IEnumerator GrowIn()
    {
        if (placeInFrontOfPlayer) PlaceInFrontOfPlayer();

        if (rememberPlacement && !string.IsNullOrEmpty(memoryId))
            GameState.SavePortalPlacement(memoryId, portal.transform.position, portal.transform.rotation);

        // Keep the trigger off until the portal has finished appearing.
        var colliders = portal.GetComponentsInChildren<Collider>(true);
        foreach (var c in colliders) c.enabled = false;

        portal.transform.localScale = Vector3.zero;
        portal.SetActive(true);
        if (revealSound != null) revealSound.Play();

        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(growDuration, 0.01f))
        {
            portal.transform.localScale = _fullScale * Mathf.SmoothStep(0f, 1f, t);
            yield return null;
        }

        portal.transform.localScale = _fullScale;
        foreach (var c in colliders) c.enabled = true;
        StartSparkle();
        onRevealed?.Invoke();
    }

    // Starts the portal's afterglow once it is open. Waits a frame so the sparkle has finished setting itself up.
    void StartSparkle()
    {
        if (portalSparkle != null) StartCoroutine(IgniteNextFrame());
    }

    IEnumerator IgniteNextFrame()
    {
        yield return null;
        if (portalSparkle != null && portalSparkle.isActiveAndEnabled) portalSparkle.Ignite();
    }

    IEnumerator CloseAfterDelay()
    {
        GameState.ClearLastCompleted(); // so it only animates once

        yield return new WaitForSeconds(closeDelay);
        if (closeSound != null) closeSound.Play();

        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(closeDuration, 0.01f))
        {
            portal.transform.localScale = _fullScale * (1f - Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        portal.SetActive(false);
        portal.transform.localScale = _fullScale;
    }

    void PlaceInFrontOfPlayer()
    {
        var cam = Camera.main;
        if (cam == null)
        {
            Debug.LogWarning("PortalReveal: no camera tagged MainCamera, so the portal keeps its own position.", this);
            return;
        }

        // The direction the player is looking, flattened so looking up or down doesn't matter.
        Vector3 flat = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) // looking almost straight up or down
            flat = Vector3.ProjectOnPlane(cam.transform.forward.y < 0f ? cam.transform.up : -cam.transform.up, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f) flat = Vector3.forward;

        Vector3 direction = Quaternion.AngleAxis(angleFromGaze, Vector3.up) * flat.normalized;

        // Don't put the portal inside a wall or a tree: pull it closer instead.
        Vector3 eye = cam.transform.position;
        float distance = distanceFromPlayer;
        if (obstacleLayers.value != 0 &&
            Physics.Raycast(eye, direction, out RaycastHit wall, distance + obstacleClearance,
                obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            distance = Mathf.Max(0.8f, wall.distance - obstacleClearance);
        }

        Vector3 position = eye + direction * distance;

        // Stand it on the ground, or keep its own height.
        if (groundLayers.value != 0 &&
            Physics.Raycast(new Vector3(position.x, eye.y, position.z), Vector3.down, out RaycastHit ground, 5f,
                groundLayers, QueryTriggerInteraction.Ignore))
        {
            position.y = ground.point.y + heightAboveGround;
        }
        else
        {
            position.y = portal.transform.position.y;
        }

        // Then make sure it is somewhere the player can actually stand.
        if (snapToNavMesh)
        {
            // Search from roughly floor level under the chosen spot.
            Vector3 searchFrom = new Vector3(position.x, eye.y - 1f, position.z);
            if (UnityEngine.AI.NavMesh.SamplePosition(searchFrom, out UnityEngine.AI.NavMeshHit navHit,
                    navMeshSearchRadius, UnityEngine.AI.NavMesh.AllAreas))
            {
                bool heightAlreadySet = groundLayers.value != 0 && Mathf.Abs(navHit.position.y - position.y) < 0.3f;
                position.x = navHit.position.x;
                position.z = navHit.position.z;
                // Keep the exact floor height when Ground Layers already found it; otherwise use the NavMesh's.
                if (!heightAlreadySet) position.y = navHit.position.y + heightAboveGround;
            }
            else
            {
                Debug.LogWarning("PortalReveal: no NavMesh found near the portal's spot, so it was left where it is.", this);
            }
        }

        // The portal's forward (blue arrow) points back toward the player.
        Vector3 facing = flipFacing ? direction : -direction;
        portal.transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing));
    }
}