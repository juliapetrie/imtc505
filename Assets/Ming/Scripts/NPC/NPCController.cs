using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

using Julia.Scripts;
[RequireComponent(typeof(NavMeshAgent))]
public class NPCController : MonoBehaviour
{
    public enum NPCState { Wandering, Approaching, WaitingForInteraction, Completed }

    [SerializeField] private VRHandshake characterPrefab;
#if UNITY_EDITOR
    [SerializeField, HideInInspector] private GameObject editorPreview;
    public bool HasPlacedPreview => editorPreview != null;
#endif
    [SerializeField] private Renderer capsuleRenderer;
    [SerializeField] private Material targetSparkleMaterial;
    [SerializeField, Range(1f, 3f)] private float activeBrightness = 1.6f;
    [SerializeField, Range(0.05f, 1f)] private float inactiveBrightness = 0.32f;
    private readonly List<(Material instance, Color original)> bodyMaterials = new();
    private AfterglowSparkle targetSparkles;
    private Transform characterHead;
    private bool finalEncounter;
    private bool needsDeparture;
    private Quaternion departureHeading;
    public bool TurningToLeave { get; private set; }
    private const float DepartureSpeedScale = 0.45f;
    public float WalkPlaybackSpeed => finalEncounter && IsCompleted ? DepartureSpeedScale : 1f;
    private ParticleSystem trail;
    private NpcSoleContact soles;
    private Vector3 lastFootstep;

    [Header("Wandering")]
    [Min(1f)] public float wanderRadius = 5f;
    [Min(0f)] public float wanderWait = 2f;

    [Header("Player detection")]
    [Min(0.5f)] public float detectionDistance = 5f;
    [Min(0.5f)] public float cancelDistance = 7f;
    [Min(0.5f)] public float waitingCancelDistance = 3f;

    [Header("Approaching")]
    [SerializeField, Min(0f)] private float approachDelay = 5f;
    [SerializeField, Range(0.1f, 1f)] private float approachSpeedMultiplier = 0.55f;
    [Min(0.5f)] public float stopDistance = 1.3f;
    [Min(0.1f)] public float repathInterval = 0.4f;
    [Min(0.1f)] public float faceTurnSpeed = 8f;

    public NPCState State { get; private set; } = NPCState.Wandering;
    public bool IsCurrentTarget { get; private set; }
    public bool IsCompleted { get; private set; }

    // The future handshake script can subscribe to this event.
    public event Action<NPCController> OnInteractionReady;

    private NavMeshAgent agent;
    private Transform player;
    private Vector3 home;
    private float roamingSpeed;
    private float earliestApproach;
    private float nextWanderAt;
    private float nextRepathAt;
    private bool travelling;
    private bool detectionArmed = true;

    private void Awake()
    {
#if UNITY_EDITOR
        if (editorPreview) editorPreview.SetActive(false);
#endif
        agent = GetComponent<NavMeshAgent>();
        roamingSpeed = agent.speed;
        home = transform.position;
    }

    private void Start()
    {
        if (!agent.isOnNavMesh)
        {
            Debug.LogError($"[{name}] NavMeshAgent is not on a baked NavMesh. Check NPC position / Bake.", this);
            enabled = false;
            return;
        }
        BeginWandering();
    }

    public static bool TryFindFinalSpawn(Transform head, NPCController prefab, out Vector3 point)
    {
        point = default;
        var templateAgent = prefab.GetComponent<NavMeshAgent>();
        var filter = new NavMeshQueryFilter { agentTypeID = templateAgent.agentTypeID, areaMask = templateAgent.areaMask };
        if (!NavMesh.SamplePosition(head.position - Vector3.up, out var floor, 2f, filter)) return false;
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        var path = new NavMeshPath();
        for (int i = 0; i < 8; i++)
        {
            var direction = Quaternion.Euler(0f, i * 45f, 0f) * forward;
            if (NavMesh.SamplePosition(floor.position + direction * 5f, out var hit, 1.5f, filter) &&
                NavMesh.CalculatePath(hit.position, floor.position, filter, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                point = hit.position;
                return true;
            }
        }
        return false;
    }

    public void PrepareFinalEncounter(VRHandshake model, Transform hand, Action finished)
    {
        finalEncounter = true;
        characterPrefab = model;
        stopDistance = 0.85f;
        AttachCharacter(hand, finished);
    }

    public void AttachCharacter(Transform hand, Action onHandshakeFinished)
    {
        if (!characterPrefab) return;
        var character = Instantiate(characterPrefab, transform, false);
        character.transform.localPosition = Vector3.zero;
        var animator = character.GetComponent<Animator>();
        if (animator && animator.isHuman)
        {
            characterHead = animator.GetBoneTransform(HumanBodyBones.Head);
            soles = new NpcSoleContact(animator);
        }
        character.playerHand = hand;
        character.playerGripPoint = hand;
        character.HandshakeFinished += onHandshakeFinished;
        if (capsuleRenderer) capsuleRenderer.enabled = false;
        foreach (var skin in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            // Each actor owns its material instances so tinting one never changes another.
            foreach (var material in skin.materials)
            {
                if (material) bodyMaterials.Add((material, material.color));
            }
        }
        trail = AfterglowSparkle.CreateTrailEmitter(transform, targetSparkleMaterial);
        ApplyTargetAppearance();
    }

    private void ApplyTargetAppearance()
    {
        if (trail)
        {
            trail.Clear();
            lastFootstep = agent.nextPosition;
        }
        if (bodyMaterials.Count == 0) return;
        foreach (var (material, original) in bodyMaterials)
        {
            float brightness = finalEncounter ? (IsCompleted ? 1.2f : 0.18f) :
                (IsCurrentTarget ? activeBrightness : inactiveBrightness);
            Color tint = original * brightness;
            tint.a = original.a;
            material.color = tint;
        }

        if (finalEncounter) return;
        if (IsCurrentTarget && !targetSparkles)
            targetSparkles = AfterglowSparkle.CreateForNpcTarget(transform, characterHead, targetSparkleMaterial);
        else if (!IsCurrentTarget && targetSparkles)
        {
            targetSparkles.gameObject.SetActive(false);
            Destroy(targetSparkles.gameObject);
            targetSparkles = null;
        }
    }

    private void OnDestroy()
    {
        foreach (var entry in bodyMaterials) Destroy(entry.instance);
    }

    // Called by NPCManager at scene start.
    public void Configure(Transform playerTransform, bool isCurrentTarget)
    {
        player = playerTransform;
        SetCurrentTarget(isCurrentTarget);
    }

    public void SetCurrentTarget(bool value)
    {
        if (value && !IsCurrentTarget && !IsCompleted) earliestApproach = Time.time + approachDelay;
        IsCurrentTarget = value && !IsCompleted;
        ApplyTargetAppearance();
        if (!IsCurrentTarget && (State == NPCState.Approaching || State == NPCState.WaitingForInteraction))
            BeginWandering();
    }

    private void Update()
    {
        if (!agent.isOnNavMesh) return;

        float distance = player != null
            ? GroundDistance(player.position)
            : float.PositiveInfinity;
        switch (State)
        {
            case NPCState.Wandering:
            case NPCState.Completed:
                TickWandering();
                if (State == NPCState.Wandering && IsCurrentTarget)
                {
                    if (!detectionArmed && distance >= cancelDistance)
                        detectionArmed = true;
                    if (Time.time >= earliestApproach && (finalEncounter || (detectionArmed && distance <= detectionDistance)))
                        BeginApproaching();
                }
                break;

            case NPCState.Approaching:
                if (!IsCurrentTarget || (!finalEncounter && distance >= cancelDistance))
                {
                    BeginWandering();
                    break;
                }
                TickApproaching(distance);
                break;

            case NPCState.WaitingForInteraction:
                if (!IsCurrentTarget || distance > waitingCancelDistance)
                {
                    // Do not immediately re-trigger until player leaves detection area.
                    detectionArmed = false;
                    BeginWandering();
                    break;
                }
                if (characterPrefab && distance > stopDistance + 0.45f)
                {
                    BeginApproaching();
                    break;
                }
                FacePlayer();
                break;
        }
    }

    private void LateUpdate()
    {
        if (!agent.isOnNavMesh) return;
        Vector3 feet = agent.nextPosition;
        feet.y -= agent.baseOffset;
        if (soles != null) feet.y = soles.Ground(feet.y);
        if (targetSparkles && characterHead)
        {
            Vector3 center = targetSparkles.transform.position;
            center.y = (feet.y + characterHead.position.y + 0.2f) * 0.5f;
            targetSparkles.transform.position = center;
        }
        if (finalEncounter || !trail) return;
        Vector3 step = feet - lastFootstep;
        step.y = 0f;
        if (step.sqrMagnitude >= 0.3f * 0.3f)
        {
            lastFootstep = feet;
            Vector3 behind = feet - step.normalized * 0.22f;
            int count = UnityEngine.Random.Range(2, 4);
            for (int i = 0; i < count; i++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * 0.32f;
                Vector3 position = behind + new Vector3(offset.x, 0f, offset.y);
                EmitTrailStar(position, UnityEngine.Random.Range(0.065f, 0.10f),
                    UnityEngine.Random.Range(2.1f, 2.8f), new Color(1f, 0.85f, 0.62f, 0.72f));
            }
        }
    }

    private void EmitTrailStar(Vector3 ground, float size, float lifetime, Color color)
    {
        trail.Emit(new ParticleSystem.EmitParams
        {
            position = ground + Vector3.up * 0.12f,
            startSize = size,
            startLifetime = lifetime,
            startColor = color
        }, 1);
    }

    private float GroundDistance(Vector3 target)
    {
        Vector3 difference = target - transform.position;
        difference.y = 0f;
        return difference.magnitude;
    }

    private void BeginWandering()
    {
        State = IsCompleted ? NPCState.Completed : NPCState.Wandering;
        if (!agent.isOnNavMesh) return;
        agent.isStopped = false;
        agent.speed = roamingSpeed;
        agent.stoppingDistance = 0.15f;
        agent.ResetPath();
        travelling = false;
        nextWanderAt = Time.time + wanderWait;
    }

    private void TickWandering()
    {
        if (TurningToLeave)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, departureHeading, 85f * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, departureHeading) <= 1f)
            {
                TurningToLeave = false;
                agent.updateRotation = true;
                agent.isStopped = false;
            }
            return;
        }
        if (travelling)
        {
            if (agent.pathPending) return;
            if (!agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.2f)
            {
                travelling = false;
                nextWanderAt = Time.time + wanderWait;
            }
            return;
        }

        if (Time.time < nextWanderAt) return;
        if (needsDeparture)
        {
            // Prefer straight away, then try side routes if the courtyard geometry blocks it.
            Vector3 away = Vector3.ProjectOnPlane(transform.position - player.position, Vector3.up).normalized;
            var path = new NavMeshPath();
            foreach (float yaw in new[] { 0f, 35f, -35f, 70f, -70f })
            {
                var candidate = transform.position + Quaternion.Euler(0f, yaw, 0f) * away * 6f;
                if (!NavMesh.SamplePosition(candidate, out var hit, 2f, agent.areaMask) ||
                    GroundDistance(hit.position) < 3f || !agent.CalculatePath(hit.position, path) ||
                    path.status != NavMeshPathStatus.PathComplete) continue;
                Vector3[] corners = path.corners;
                if (corners.Length < 2) continue;
                Vector3 heading = Vector3.ProjectOnPlane(corners[1] - transform.position, Vector3.up);
                if (Vector3.Dot(heading, away) <= 0f || !agent.SetPath(path)) continue;
                departureHeading = Quaternion.LookRotation(heading);
                TurningToLeave = true;
                agent.updateRotation = false;
                home = hit.position;
                travelling = true;
                needsDeparture = false;
                return;
            }
            nextWanderAt = Time.time + 0.5f;
            return;
        }
        if (TryChooseWanderDestination())
            travelling = true;
        else
            nextWanderAt = Time.time + 1f;
    }

    private bool TryChooseWanderDestination()
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            Vector2 offset = UnityEngine.Random.insideUnitCircle * wanderRadius;
            Vector3 candidate = home + new Vector3(offset.x, 0f, offset.y);
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.5f, agent.areaMask))
                continue;

            // Filter unreachable NavMesh islands.
            NavMeshPath path = new NavMeshPath();
            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
                continue;

            if (agent.SetDestination(hit.position)) return true;
        }
        return false;
    }

    private void BeginApproaching()
    {
        State = NPCState.Approaching;
        agent.ResetPath();
        agent.isStopped = false;
        agent.speed = roamingSpeed * approachSpeedMultiplier;
        agent.stoppingDistance = stopDistance;
        nextRepathAt = 0f;
    }

    private void TickApproaching(float distance)
    {
        if (Time.time >= nextRepathAt && !agent.pathPending)
        {
            nextRepathAt = Time.time + repathInterval;
            Vector3 destination = player.position;
            if (characterPrefab) destination.y -= 1f; // The courtyard tracks the headset above the floor.
            if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 2f, agent.areaMask))
                agent.SetDestination(hit.position);
        }

        // Check both path distance and spatial distance. This prevents handshake through walls.
        if (!agent.pathPending && agent.hasPath &&
            agent.pathStatus == NavMeshPathStatus.PathComplete &&
            agent.remainingDistance <= agent.stoppingDistance + 0.15f &&
            distance <= stopDistance + 0.3f)
        {
            BeginWaiting();
        }
    }

    private void BeginWaiting()
    {
        State = NPCState.WaitingForInteraction;
        agent.isStopped = true;
        agent.ResetPath();
        OnInteractionReady?.Invoke(this);
        Debug.Log($"[{name}] Ready for interaction.", this);
    }

    private void FacePlayer()
    {
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;
        Quaternion desired = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.Slerp(transform.rotation, desired,
            1f - Mathf.Exp(-faceTurnSpeed * Time.deltaTime));
    }

    // Public integration point for teammate's handshake / IK module.
    // Returns false if NPC is not currently ready for interaction.
    public bool CompleteInteraction()
    {
        if (State != NPCState.WaitingForInteraction || IsCompleted) return false;
        IsCompleted = true;
        IsCurrentTarget = false;
        ApplyTargetAppearance();
        detectionArmed = false;
        BeginWandering(); // Completed NPC still wanders, but cannot trigger again.
        if (finalEncounter)
        {
            agent.isStopped = true;
            agent.speed = roamingSpeed * DepartureSpeedScale;
            needsDeparture = true;
            nextWanderAt = Time.time;
            targetSparkles = AfterglowSparkle.CreateForNpcTarget(transform, characterHead, targetSparkleMaterial, true);
            StartCoroutine(FinalGlow());
        }
        Debug.Log($"[{name}] Interaction completed.", this);
        return true;
    }

    private System.Collections.IEnumerator FinalGlow()
    {
        var glow = targetSparkles.gameObject.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.78f, 0.48f);
        glow.shadows = LightShadows.None;
        for (float t = 0; t < 1f; t += Time.deltaTime / 1.8f)
        {
            float fade = Mathf.SmoothStep(0f, 1f, t);
            glow.range = Mathf.Lerp(7f, 1.6f, fade);
            glow.intensity = Mathf.Lerp(8f, 0.65f, fade);
            yield return null;
        }
        glow.range = 1.6f;
        glow.intensity = 0.65f;
    }

    public bool IsFinalEncounter => finalEncounter;

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, wanderRadius);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectionDistance);
    }
}
