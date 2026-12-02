using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

/// <summary>
/// Switches the living room from teleporting to smooth walking on the left stick (the right stick still
/// turns), and adds invisible walls and furniture blockers so walking respects the room. Walking is done
/// here directly from the stick, so it does not depend on how the rig's own move provider is set up.
/// </summary>
internal sealed class LivingRoomLocomotion : ITunnelingVignetteProvider
{
    // Comfort: a moderate top speed, slower strafing and backing up, short ease in/out, snap turning,
    // and a vignette that narrows the view while moving. All of these reduce motion sickness.
    internal const float WalkSpeed = 1.2f;
    private const float StrafeScale = 0.75f;
    private const float BackwardScale = 0.6f;
    private const float Acceleration = 5f;
    private const float Deceleration = 8f;
    internal const float BoothSpeed = 0.7f;
    private const float DeadZone = 0.15f;

    internal static LivingRoomLocomotion Active { get; private set; }
    /// <summary>Stops walking, e.g. while the player is holding a DJ control.</summary>
    internal bool Frozen { get; set; }
    internal float Speed { get; set; } = WalkSpeed;
    private readonly Unity.XR.CoreUtils.XROrigin origin;
    private readonly CharacterController body;
    private readonly Transform head;
    private Vector3 velocity;
    private bool moving;
    private bool turnHeld;
    private readonly GameObject vignette;
    private readonly TunnelingVignetteController vignetteController;

    public VignetteParameters vignetteParameters { get; } = new VignetteParameters
    {
        apertureSize = 0.5f,
        featheringEffect = 0.18f,
        easeInTime = 0.08f,
        easeOutTime = 0.25f,
        vignetteColor = Color.black,
        vignetteColorBlend = Color.black,
    };
    // Room-local floor height and wall line of the front door (matches LivingRoomEntrance).
    private const float Floor = -0.475f;
    private const float WallZ = -1.375f;
    private const float DoorCenter = -1.4255f;
    private const float DoorHalfWidth = 0.37f;

    private readonly List<(ControllerInputActionManager manager, bool smooth)> managers = new();
    private readonly List<(ControllerInputActionManager manager, bool smooth)> turnModes = new();
    private readonly List<(Behaviour behaviour, bool enabled)> toggled = new();
    private readonly ContinuousMoveProvider move;
    private readonly GameObject blockers;
    private readonly BoxCollider deckBlocker;
    private readonly float floorY;

    internal LivingRoomLocomotion(Transform room, Transform deck, GameObject vignettePrefab)
    {
        Camera camera = Camera.main;
        origin = camera != null ? camera.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() : null;
        if (origin == null)
            return;
        head = camera.transform;
        Active = this;


        foreach (var manager in origin.GetComponentsInChildren<ControllerInputActionManager>(true))
        {
            managers.Add((manager, manager.smoothMotionEnabled));
            // Smooth motion on both hands also switches off both teleport rays; snap turning is gentler.
            manager.smoothMotionEnabled = true;
            turnModes.Add((manager, manager.smoothTurnEnabled));
            manager.smoothTurnEnabled = false;
        }
        foreach (var smoothTurn in origin.GetComponentsInChildren<ContinuousTurnProvider>(true))
            Toggle(smoothTurn, false);
        foreach (var snapTurn in origin.GetComponentsInChildren<SnapTurnProvider>(true))
            Toggle(snapTurn, false);
        if (vignettePrefab != null)
        {
            vignette = Object.Instantiate(vignettePrefab, head, false);
            vignette.name = "Walking Comfort Vignette";
            vignetteController = vignette.GetComponentInChildren<TunnelingVignetteController>();
        }

        // This class walks the player itself, so the rig's own move provider is switched off to avoid
        // moving twice. Teleporting is switched off too.
        move = origin.GetComponentInChildren<ContinuousMoveProvider>(true);
        if (move != null)
            Toggle(move, false);
        foreach (var teleport in origin.GetComponentsInChildren<TeleportationProvider>(true))
            Toggle(teleport, false);

        if (!origin.TryGetComponent(out body))
        {
            body = origin.gameObject.AddComponent<CharacterController>();
            body.height = 1.7f;
            body.center = Vector3.up * 0.85f;
        }
        body.radius = 0.18f;
        body.stepOffset = 0.05f;
        // Stand the player on the room's real floor. The rig's own starting height in the scene can be well
        // above it, which put the player's eyes and hands about a metre too high (out of reach of the menus).
        floorY = room.TransformPoint(new Vector3(0f, Floor, 0f)).y;
        Vector3 start = origin.transform.position;
        if (!Mathf.Approximately(start.y, floorY))
        {
            Debug.Log($"Living room: player rig started {start.y - floorY:0.00} m off the floor; standing it on the floor.");
            bool wasOn = body.enabled;
            body.enabled = false;
            origin.transform.position = new Vector3(start.x, floorY, start.z);
            body.enabled = wasOn;
        }

        blockers = new GameObject("Living Room Walk Blockers");
        blockers.transform.SetParent(room, false);
        // Side and back walls, plus the front wall on either side of the doorway (the door blocks the gap).
        Wall(new Vector3(-3.43f, 0f, 0.59f), new Vector3(0.10f, 0f, 3.80f));
        Wall(new Vector3(0.70f, 0f, 0.59f), new Vector3(0.10f, 0f, 3.80f));
        Wall(new Vector3(-1.365f, 0f, 2.48f), new Vector3(4.25f, 0f, 0.10f));
        float leftEnd = -3.48f, rightEnd = 0.75f;
        float doorLeft = DoorCenter - DoorHalfWidth, doorRight = DoorCenter + DoorHalfWidth;
        Wall(new Vector3((leftEnd + doorLeft) * 0.5f, 0f, WallZ), new Vector3(doorLeft - leftEnd, 0f, 0.12f));
        Wall(new Vector3((doorRight + rightEnd) * 0.5f, 0f, WallZ), new Vector3(rightEnd - doorRight, 0f, 0.12f));
        // Furniture footprints (same as the guests' navigation mesh), minus the DJ table.
        Furniture(-1.06f, 0.60f, 0.54f, 1.30f);   // couch
        Furniture(-1.065f, 1.52f, 0.40f, 0.40f);  // lamp
        Furniture(0.33f, 0.65f, 0.54f, 1.0f);     // TV console
        Furniture(0.21f, -0.29f, 0.86f, 0.73f);   // speaker cluster
        Furniture(0.25f, 1.88f, 0.86f, 0.90f);    // speaker cluster and cabinet

        // The DJ table blocks only its real footprint so the player can step right up to the decks.
        var deckMesh = deck.GetComponent<MeshFilter>();
        if (deckMesh != null && deckMesh.sharedMesh != null)
        {
            deckBlocker = deck.gameObject.AddComponent<BoxCollider>();
            deckBlocker.center = deckMesh.sharedMesh.bounds.center;
            deckBlocker.size = deckMesh.sharedMesh.bounds.size;
        }
    }

    internal void Update(float dt)
    {
        if (origin == null || head == null)
            return;
        Vector2 turn = LivingRoomInput.Stick(1);
        if (Mathf.Abs(turn.x) < 0.30f)
            turnHeld = false;
        else if (!turnHeld && Mathf.Abs(turn.x) >= 0.65f && Mathf.Abs(turn.x) > Mathf.Abs(turn.y))
        {
            turnHeld = true;
            origin.RotateAroundCameraUsingOriginUp(Mathf.Sign(turn.x) * 45f);
        }

        // Keep the collision capsule under the player's head as they walk around the play space.
        Vector3 headLocal = origin.transform.InverseTransformPoint(head.position);
        if (body != null)
            body.center = new Vector3(headLocal.x, body.height * 0.5f, headLocal.z);

        Vector2 stick = LivingRoomInput.Stick(0);
        Vector3 target = Vector3.zero;
        if (!Frozen && stick.magnitude >= DeadZone)
        {
            // Head-relative: push forward to walk where you are looking (level, never up or down).
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;
            float strength = Mathf.InverseLerp(DeadZone, 1f, Mathf.Min(stick.magnitude, 1f));
            Vector2 dir = stick.normalized;
            target = (forward * dir.y * (dir.y < 0f ? BackwardScale : 1f) + right * dir.x * StrafeScale)
                * (strength * Speed);
        }
        float rate = target.sqrMagnitude > velocity.sqrMagnitude ? Acceleration : Deceleration;
        velocity = Vector3.MoveTowards(velocity, target, rate * dt);
        bool nowMoving = velocity.sqrMagnitude > 0.0025f;
        if (nowMoving != moving && vignetteController != null)
        {
            if (nowMoving) vignetteController.BeginTunnelingVignette(this);
            else vignetteController.EndTunnelingVignette(this);
        }
        moving = nowMoving;
        if (!moving)
            return;
        Vector3 step = velocity * dt;
        if (body != null && body.enabled)
        {
            body.Move(step);
            // Walking never changes height; undo any vertical push from bumping a blocker.
            Vector3 position = origin.transform.position;
            position.y = floorY;
            origin.transform.position = position;
        }
        else
        {
            origin.transform.position += step;
        }
    }

    private void Toggle(Behaviour behaviour, bool enabled)
    {
        toggled.Add((behaviour, behaviour.enabled));
        behaviour.enabled = enabled;
    }

    private void Wall(Vector3 center, Vector3 size)
    {
        var box = new GameObject("Wall Blocker").AddComponent<BoxCollider>();
        box.transform.SetParent(blockers.transform, false);
        box.transform.localPosition = new Vector3(center.x, Floor + 1.25f, center.z);
        box.size = new Vector3(size.x, 2.5f, size.z);
    }

    private void Furniture(float x, float z, float width, float depth)
    {
        var box = new GameObject("Furniture Blocker").AddComponent<BoxCollider>();
        box.transform.SetParent(blockers.transform, false);
        box.transform.localPosition = new Vector3(x, Floor + 0.45f, z);
        box.size = new Vector3(width, 0.9f, depth);
    }

    internal void Dispose()
    {
        foreach (var (manager, smooth) in managers)
        {
            if (manager != null)
                manager.smoothMotionEnabled = smooth;
        }
        foreach (var (behaviour, enabled) in toggled)
        {
            if (behaviour != null)
                behaviour.enabled = enabled;
        }
        if (Active == this)
            Active = null;

        foreach (var (manager, smooth) in turnModes)
        {
            if (manager != null)
                manager.smoothTurnEnabled = smooth;
        }
        if (vignette != null)
            Object.Destroy(vignette);
        if (blockers != null)
            Object.Destroy(blockers);
        if (deckBlocker != null)
            Object.Destroy(deckBlocker);
    }
}
