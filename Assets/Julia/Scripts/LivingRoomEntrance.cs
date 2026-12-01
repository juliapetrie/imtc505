using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

internal sealed class LivingRoomEntrance
{
    private const float DoorCenter = -1.4255f;
    private const float DoorRight = DoorCenter + 0.36f;
    private const float Floor = -0.475f;
    private const float WallZ = -1.375f;
    // Where the model's own knob sits on the door, in the door mesh's own coordinates.
    private const float KnobX = -1.728f;
    private const float KnobY = 0.193f;
    private const float KnobZ = -1.462f;
    // The interactive knob sits at a comfortable standing height above the floor (metres).
    private const float KnobHeight = 1.2f;
    private readonly Transform room;
    private readonly Unity.XR.CoreUtils.XROrigin playerOrigin;
    private readonly GameObject rig;
    private readonly Transform door;
    private readonly Transform hinge;
    private readonly Transform originalDoorParent;
    private readonly Vector3 originalDoorPosition;
    private readonly Quaternion originalDoorRotation;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private readonly MeshRenderer[] windowPanes;
    private readonly Light[] windowSpills;
    private readonly MaterialPropertyBlock windowProperties = new();
    private readonly Transform insideKnob;
    private bool HandleAvailable => !doorRequested && opening < 0.05f;
    private readonly bool[] squeezeHeld = new bool[2];
    // The handle: grab it (grip or trigger) and twist your wrist past UnlatchAngle to open the door.
    // Just holding the grip also turns it (HoldTurnSpeed degrees a second), so nobody gets stuck outside.
    private const float UnlatchAngle = 40f;
    private const float HoldTurnSpeed = 18f;
    // Pink twist arrow at the knob, and the brief slide that lines the player up
    // with the doorway once the door unlatches (so they never start walking through it into the frame).
    private LineRenderer twistArc;
    private LineRenderer twistHead;
    private Material twistMaterial;
    private float recentre;
    private const float KnobReach = 0.16f;
    private float knobHeldFor;
    private readonly Transform knob;
    private readonly Material knobMaterial;
    private int knobHand = -1;
    private Vector3 knobGrabUp;
    private float knobTurn;
    private bool reachedBooth;
    private readonly MeshFilter doorFilter;
    private readonly Mesh originalDoorMesh;
    private readonly Mesh trimmedDoorMesh;
    private readonly GameObject arrowRoot;
    private readonly List<Renderer> arrows = new();
    private readonly Material arrowMaterial;
    private readonly Texture2D arrowTexture;
    private readonly NavMeshPath arrowPath = new();
    private readonly List<Vector3> arrowCorners = new();
    private float arrowRepath;
    private const int ArrowCount = 20;
    private const float ArrowSpacing = 0.5f;
    private readonly BoxCollider doorLeaf;
    private readonly List<(Transform upper, Transform elbow, Transform wrist)> doorArms = new();
    private readonly List<(Transform bone, Quaternion rest)> doorPose = new();
    private readonly AudioSource knockAudio;
    private readonly AudioClip knockClip;
    private readonly Material hazeMaterial;
    private readonly Texture2D hazeTexture;
    private AudioLowPassFilter exteriorFilter;
    private float exteriorMix = 1f;
    private readonly Vector3 boothPosition;
    private float opening;
    private float elapsedSinceKnock;
    private bool knocked;
    private bool doorRequested;
    private bool approachedFromInside;

    public LivingRoomEntrance(Transform room, Transform booth, MeshRenderer[] windowPanes)
    {
        this.room = room;
        playerOrigin = Camera.main != null
            ? Camera.main.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() : null;
        this.windowPanes = windowPanes;
        windowSpills = System.Array.FindAll(room.GetComponentsInChildren<Light>(),
            light => light.name == "Window Light Spill");
        rig = new GameObject("Living Room Entrance");
        rig.transform.SetParent(room, false);
        door = FindDoor(room);

        if (door != null)
        {
            originalDoorParent = door.parent;
            originalDoorPosition = door.localPosition;
            originalDoorRotation = door.localRotation;
            hinge = Child("Door Hinge", new Vector3(DoorRight, Floor, WallZ));
            door.SetParent(hinge, true);
            // The model has its own knob on both faces; cut it out so only the interactive knob remains.
            doorFilter = door.GetComponent<MeshFilter>();
            originalDoorMesh = doorFilter.sharedMesh;
            trimmedDoorMesh = TrimModelKnobs(doorFilter);
            var leaf = door.gameObject.AddComponent<BoxCollider>();
            leaf.center = door.GetComponent<MeshFilter>().sharedMesh.bounds.center;
            leaf.size = door.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            doorLeaf = leaf;
            // Same spot across the door as the model's knob, raised to a comfortable height.
            Vector3 knobWorld = door.TransformPoint(new Vector3(KnobX, KnobY, KnobZ));
            knobWorld.y = room.TransformPoint(new Vector3(0f, Floor, 0f)).y + KnobHeight;
            (knob, _, knobMaterial) = BuildKnob(knobWorld);
            insideKnob = Object.Instantiate(knob, hinge, true);
            insideKnob.name = "Interior Door Knob";
            float depth = Vector3.Dot(hinge.position - knobWorld, room.forward);
            insideKnob.position = knobWorld + 2f * depth * room.forward;
            insideKnob.localRotation = Quaternion.Euler(0f, 180f, 0f);
            BuildTwistHint();
            knockAudio = Child("Door Latch Audio", new Vector3(DoorCenter, 0.60f, WallZ)).gameObject.AddComponent<AudioSource>();
            knockAudio.playOnAwake = false;
            knockAudio.spatialBlend = 0.85f;
            knockAudio.maxDistance = 7f;
            knockAudio.bypassListenerEffects = true;
            knockClip = MakeLatch();
        }

        (hazeMaterial, hazeTexture) = AddHaze();
        (arrowRoot, arrowMaterial, arrowTexture) = BuildArrows();
        RegisterDoorArms(room.Find("Living Room Guests"));
        boothPosition = booth.position;
    }

    private Transform Child(string name, Vector3 position)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(rig.transform, false);
        child.localPosition = position;
        return child;
    }

    private bool Unlatch()
    {
        Camera player = Camera.main;
        if (doorRequested || player == null)
            return false;

        Vector3 local = room.InverseTransformPoint(player.transform.position);
        if (!NearDoor(local))
            return false;

        approachedFromInside = local.z > WallZ;
        doorRequested = true;
        // Start the swing as soon as the latch releases.
        elapsedSinceKnock = 0.42f;
        knocked = true;
        knockAudio.PlayOneShot(knockClip, 0.9f);
        return true;
    }

    /// <summary>Handles grabbing and twisting the door handle. Returns whether a hand is near it.</summary>
    // Stroke width of the knob's twist arrow (metres).
    private const float ArrowStroke = 0.018f;

    private void BuildTwistHint()
    {
        twistMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Door Twist Arrow" };
        twistMaterial.SetColor("_BaseColor", LivingRoomBillboard.Accent);
        // A chunky hand-drawn style swoosh: a thick curved stroke that swells toward its end, finished with
        // an open chevron head of the same thick, rounded stroke.
        twistArc = TwistLine("Door Twist Arrow", ArrowStroke * 0.55f, ArrowStroke);
        twistHead = TwistLine("Door Twist Arrow Head", ArrowStroke, ArrowStroke);
        twistHead.positionCount = 3;
    }

    private LineRenderer TwistLine(string name, float startWidth, float endWidth)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(rig.transform, false);
        line.useWorldSpace = true;
        line.sharedMaterial = twistMaterial;
        line.startWidth = startWidth;
        line.endWidth = endWidth;
        line.numCapVertices = 8;
        line.numCornerVertices = 8;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.enabled = false;
        return line;
    }

    private void UpdateTwistHint(bool show, bool holding, Vector3 playerSide, Vector3 knobPoint)
    {
        if (twistArc == null)
            return;
        twistArc.enabled = twistHead.enabled = show;
        if (!show)
            return;

        // A clockwise cue as viewed from either side of the door.
        Vector3 across = Vector3.Cross(playerSide, Vector3.up).normalized;
        Vector3 center = knobPoint + playerSide * 0.05f - Vector3.up * 0.05f;
        const float radius = 0.15f;
        float shift = holding ? -Mathf.Repeat(Time.time * 70f, 30f) : Mathf.Sin(Time.time * 3f) * 6f;
        const int points = 20;
        twistArc.positionCount = points;
        Vector3 end = center;
        Vector3 tangent = across;
        Vector3 spoke = Vector3.up;
        for (int p = 0; p < points; p++)
        {
            float angle = (shift + 150f - 105f * p / (points - 1)) * Mathf.Deg2Rad;
            spoke = across * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);
            end = center + spoke * radius;
            tangent = across * Mathf.Sin(angle) - Vector3.up * Mathf.Cos(angle);
            twistArc.SetPosition(p, end);
        }
        // Open chevron: two thick strokes meeting at a point just past the end of the curve.
        Vector3 tip = end + tangent * 0.012f;
        twistHead.SetPosition(0, tip - tangent * 0.038f + spoke * 0.034f);
        twistHead.SetPosition(1, tip);
        twistHead.SetPosition(2, tip - tangent * 0.038f - spoke * 0.034f);
    }

    private void Recentre(Camera player, float dt)
    {
        // Just after the door unlatches, slide the player sideways onto the doorway's centre line and half a
        // metre back from the wall, so walking forward goes cleanly through the opening.
        if (recentre <= 0f || playerOrigin == null)
            return;
        recentre -= dt;
        Vector3 head = player.transform.position;
        Vector3 local = room.InverseTransformPoint(head);
        if (local.z > WallZ)
        {
            recentre = 0f;
            return;
        }
        float back = 0.45f / Mathf.Max(room.lossyScale.z, 1e-4f);
        Vector3 goal = room.TransformPoint(new Vector3(DoorCenter, local.y, Mathf.Min(local.z, WallZ - back)));
        Vector3 delta = goal - head;
        delta.y = 0f;
        delta *= 1f - Mathf.Exp(-dt * 7f);
        var body = playerOrigin.GetComponent<CharacterController>();
        bool wasOn = body != null && body.enabled;
        if (body != null)
            body.enabled = false;
        playerOrigin.transform.position += delta;
        if (body != null)
            body.enabled = wasOn;
    }

    private bool UpdateKnob(bool nearby, bool outside, float dt, out bool holding)
    {
        Transform handle = outside ? knob : insideKnob;
        Vector3 playerSide = outside ? -hinge.forward : hinge.forward;
        bool inReach = false;
        for (int i = 0; i < 2; i++)
        {
            bool tracked = LivingRoomInput.IsTracked(i);
            // The knob is grabbed with the grip only; the trigger does nothing here.
            float squeeze = tracked ? LivingRoomInput.Grip(i) : 0f;
            bool pressed = squeeze >= (squeezeHeld[i] ? 0.30f : 0.55f);
            bool started = pressed && !squeezeHeld[i];
            squeezeHeld[i] = pressed;

            if (knobHand == i)
            {
                if (!pressed || !HandleAvailable)
                {
                    knobHand = -1;
                    continue;
                }
                // Twist = how far the controller has rolled around the handle's axis since the grab.
                Transform controller = LivingRoomInput.Controller(i);
                // Measure the twist in the same direction as the arrow.
                Vector3 axis = playerSide;
                Vector3 up = Vector3.ProjectOnPlane(controller.up, axis);
                float twist = Mathf.Max(0f, Vector3.SignedAngle(knobGrabUp, up, axis));
                knobHeldFor += dt;
                float previous = knobTurn;
                knobTurn = Mathf.Min(Mathf.Max(twist, knobHeldFor * HoldTurnSpeed), 75f);
                if (Mathf.FloorToInt(knobTurn / 12f) != Mathf.FloorToInt(previous / 12f))
                    LivingRoomInput.Haptic(i, 0.12f, 0.02f);
                if (knobTurn >= UnlatchAngle && Unlatch())
                {
                    LivingRoomInput.Haptic(i, 0.6f, 0.12f);
                    knobHand = -1;
                    recentre = outside ? 0.8f : 0f;
                }
                continue;
            }
            if (!nearby || !tracked || !HandleAvailable)
                continue;

            Vector3 palm = LivingRoomInput.Palm(i);
            Vector3 tip = LivingRoomInput.Fingertip(i);
            float gap = Mathf.Min(Vector3.Distance(handle.position, palm),
                Vector3.Distance(handle.position, tip));
            bool touches = gap <= KnobReach;
            inReach |= touches;
            if (touches && started && knobHand < 0)
            {
                knobHand = i;
                knobHeldFor = 0f;
                knobGrabUp = Vector3.ProjectOnPlane(LivingRoomInput.Controller(i).up, room.forward);
                // A firm click as the hand snaps onto the knob.
                LivingRoomInput.Haptic(i, 0.55f, 0.09f);
            }
        }
        holding = knobHand >= 0;
        // The drawn hand sits on the knob while it is held.
        for (int i = 0; i < 2; i++)
            LivingRoomInput.Hands?.Snap(i, knobHand == i ? handle.position + playerSide * 0.045f : null);
        UpdateTwistHint(HandleAvailable && (outside || nearby), holding, playerSide, handle.position);
        if (!holding)
            knobTurn = Mathf.MoveTowards(knobTurn, 0f, dt * 220f);
        if (knob != null)
        {
            // Rotate the grip bar in the direction shown on the current face.
            float rotation = outside ? -knobTurn : knobTurn;
            knob.localRotation = Quaternion.AngleAxis(rotation, Vector3.forward);
            insideKnob.localRotation = knob.localRotation * Quaternion.Euler(0f, 180f, 0f);
            // The knob pulses gently whenever the player is at the door (the prompt calls it "glowing"),
            // and brightens once a hand is close enough to grab it.
            float idlePulse = nearby && HandleAvailable
                ? 0.18f + 0.14f * Mathf.Sin(Time.time * 4f) : 0f;
            Color glow = new Color(1f, 0.82f, 0.5f) * (holding ? 0.6f : inReach ? 0.45f : idlePulse);
            knobMaterial.SetColor("_EmissionColor", glow);
        }
        return inReach || holding;
    }

    private (Transform, Renderer, Material) BuildKnob(Vector3 worldPosition)
    {
        // A brass knob with a pink grip bar on the outside face, so its turn is easy to see.
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"))
        {
            name = "Door Knob Brass",
            color = new Color(0.78f, 0.62f, 0.32f)
        };
        material.SetFloat("_Metallic", 0.8f);
        material.SetFloat("_Smoothness", 0.7f);
        material.EnableKeyword("_EMISSION");
        Transform pivot = new GameObject("Front Door Knob").transform;
        pivot.SetParent(hinge, true);
        pivot.position = worldPosition;
        pivot.rotation = room.rotation;
        Vector3 inverse = new Vector3(1f / pivot.lossyScale.x, 1f / pivot.lossyScale.y, 1f / pivot.lossyScale.z);

        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ball.name = "Knob";
        Object.Destroy(ball.GetComponent<Collider>());
        ball.transform.SetParent(pivot, false);
        ball.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        ball.transform.localScale = Vector3.Scale(new Vector3(0.08f, 0.02f, 0.08f), inverse);
        var renderer = ball.GetComponent<Renderer>();
        renderer.sharedMaterial = material;

        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = "Knob Grip Bar";
        Object.Destroy(bar.GetComponent<Collider>());
        bar.transform.SetParent(pivot, false);
        bar.transform.localPosition = Vector3.Scale(new Vector3(0f, 0f, -0.022f), inverse);
        bar.transform.localScale = Vector3.Scale(new Vector3(0.060f, 0.014f, 0.016f), inverse);
        bar.GetComponent<Renderer>().sharedMaterial = material;
        return (pivot, renderer, material);
    }

    internal static bool IsHandGrab(IXRSelectInteractor hand, Collider target)
    {
        if (hand is XRDirectInteractor)
            return true;
        if (hand is not NearFarInteractor nearFar)
            return false;

        // Check the physical hand position before the toolkit updates its selection region.
        Vector3 position = nearFar.transform.position;
        return (target.ClosestPoint(position) - position).sqrMagnitude <= 0.12f * 0.12f;
    }

    internal static Transform FindDoor(Transform room)
    {
        foreach (MeshFilter part in room.GetComponentsInChildren<MeshFilter>(true))
            if (part.name == "mesh1702814703")
                return part.transform;
        return null;
    }

    private static float GapToLeaf(Vector3 player, float fraction)
    {
        Vector3 edge = Quaternion.Euler(0f, 96f * Mathf.SmoothStep(0f, 1f, fraction), 0f)
            * (Vector3.left * (2f * (DoorRight - DoorCenter)));
        Vector3 offset = new Vector3(player.x - DoorRight, 0f, player.z - WallZ);
        return (offset - edge * Mathf.Clamp01(Vector3.Dot(offset, edge) / edge.sqrMagnitude)).magnitude;
    }

    private static bool NearDoor(Vector3 player)
    {
        return player.z < -0.48f && player.z > -3.10f && Mathf.Abs(player.x - DoorCenter) < 0.95f;
    }

    public void Update(float dt, LivingRoomPartyLighting partyLighting)
    {
        if (hinge == null)
            return;

        foreach (Light spill in windowSpills)
        {
            if (spill != null)
                spill.color = WindowColor(spill.transform, partyLighting);
        }
        if (windowPanes != null)
        {
            foreach (MeshRenderer pane in windowPanes)
            {
                if (pane == null)
                    continue;
                Color glow = WindowColor(pane.transform, partyLighting);
                glow.a = 0.09f;
                pane.GetPropertyBlock(windowProperties);
                windowProperties.SetColor(BaseColor, glow);
                pane.SetPropertyBlock(windowProperties);
            }
        }
        Camera player = Camera.main;
        if (player == null)
            return;

        Vector3 local = room.InverseTransformPoint(player.transform.position);
        UpdateExteriorAudio(player, local, dt);
        bool nearby = NearDoor(local);
        UpdateKnob(nearby, local.z < WallZ, dt, out _);
        Recentre(player, dt);
        if (doorRequested)
            elapsedSinceKnock += dt;

        // Wait until the player has crossed and cleared the full inward swing.
        bool inSwing = local.z > WallZ - 0.26f && local.z < WallZ + 0.95f
            && Mathf.Abs(local.x - DoorCenter) < 0.62f;
        bool crossed = approachedFromInside ? local.z < WallZ - 0.12f : local.z > WallZ + 0.12f;
        if (doorRequested && crossed && !inSwing)
            doorRequested = false;
        float target = doorRequested && elapsedSinceKnock >= 0.42f ? 1f : 0f;
        float nextOpening = Mathf.MoveTowards(opening, target, dt * 1.45f);
        if (nextOpening > opening)
        {
            // Let the door start swinging as soon as it unlatches. Pause only if the
            // next angle would bring the panel into the player, then resume as they move.
            float clearance = 0.22f / Mathf.Max(room.lossyScale.x, 0.001f);
            float gap = GapToLeaf(local, nextOpening);
            if (gap >= clearance || gap >= GapToLeaf(local, opening))
                opening = nextOpening;
        }
        else if (!inSwing)
            opening = nextOpening;
        hinge.localRotation = Quaternion.Euler(0f, 96f * Mathf.SmoothStep(0f, 1f, opening), 0f);

        bool entered = local.z > -1.29f;
        // The arrows lead all the way onto the pink stand circle; once the player is standing on it (or right
        // at the decks when there is no circle) the booth's own panel takes over.
        Vector3 toBooth = player.transform.position - (LivingRoomDJChallenge.StandSpot ?? boothPosition);
        toBooth.y = 0f;
        float arrivedWithin = LivingRoomDJChallenge.StandSpot.HasValue ? 0.40f : 1.0f;
        reachedBooth |= entered && toBooth.sqrMagnitude < arrivedWithin * arrivedWithin;
        bool guiding = knocked && entered && !reachedBooth;
        UpdateArrows(guiding, player, dt);
    }

    private void RegisterDoorArms(Transform group)
    {
        if (group == null)
            return;
        foreach (Animator rigAnimator in group.GetComponentsInChildren<Animator>())
        {
            if (!rigAnimator.isHuman)
                continue;
            Register(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            Register(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);

            void Register(HumanBodyBones upper, HumanBodyBones elbow, HumanBodyBones wrist)
            {
                var arm = rigAnimator.GetBoneTransform(upper);
                var forearm = rigAnimator.GetBoneTransform(elbow);
                var hand = rigAnimator.GetBoneTransform(wrist);
                if (arm != null && forearm != null && hand != null)
                    doorArms.Add((arm, forearm, hand));
            }
        }
    }

    internal void RestoreDoorPose()
    {
        foreach (var pose in doorPose)
            pose.bone.localRotation = pose.rest;
        doorPose.Clear();
    }

    internal void KeepArmsClearOfDoor()
    {
        if (doorLeaf == null || opening <= 0f)
            return;
        // Work in door space so the contact test follows the moving panel even before
        // Unity syncs physics. Keep the fingers and forearm on the shoulder's side.
        Transform panel = doorLeaf.transform;
        Vector3 half = doorLeaf.size * 0.5f;
        Vector3 normal = panel.forward;
        float thickness = panel.TransformVector(Vector3.forward * half.z).magnitude;
        foreach (var arm in doorArms)
        {
            Vector3 shoulder = arm.upper.position;
            Vector3 local = panel.InverseTransformPoint(shoulder) - doorLeaf.center;
            Vector3 closest = doorLeaf.center + Vector3.Min(half, Vector3.Max(-half, local));
            float reach = Vector3.Distance(shoulder, arm.elbow.position) + Vector3.Distance(arm.elbow.position, arm.wrist.position) + 0.20f;
            if ((panel.TransformPoint(closest) - shoulder).sqrMagnitude > reach * reach)
                continue;
            Vector3 outward = local.z >= 0f ? normal : -normal;
            Vector3 face = panel.TransformPoint(doorLeaf.center) + outward * thickness;
            if (Vector3.Dot(arm.wrist.position - face, outward) >= 0.20f &&
                Vector3.Dot(arm.elbow.position - face, outward) >= 0.065f)
                continue;
            doorPose.Add((arm.upper, arm.upper.localRotation));
            doorPose.Add((arm.elbow, arm.elbow.localRotation));
            arm.upper.rotation = Quaternion.FromToRotation(arm.elbow.position - shoulder,
                Vector3.down + outward * 0.65f) * arm.upper.rotation;
            arm.elbow.rotation = Quaternion.FromToRotation(arm.wrist.position - arm.elbow.position,
                Vector3.down + outward) * arm.elbow.rotation;
        }
    }

    private Color WindowColor(Transform window, LivingRoomPartyLighting partyLighting)
    {
        // The front wall occupies the first quarter of the LED loop.
        float x = room.InverseTransformPoint(window.position).x;
        return partyLighting.Palette(0.25f * Mathf.InverseLerp(-3.375f, 0.650f, x));
    }

    private void UpdateExteriorAudio(Camera player, Vector3 local, float dt)
    {
        if (exteriorFilter == null && player.TryGetComponent<AudioListener>(out _))
        {
            exteriorFilter = player.gameObject.AddComponent<AudioLowPassFilter>();
            exteriorFilter.lowpassResonanceQ = 1f;
        }
        if (exteriorFilter == null)
            return;

        bool inside = local.z > -1.29f && local.z < 2.85f && local.x > -3.49f && local.x < 0.70f;
        float target = inside ? 0f : 1f - opening * 0.42f;
        exteriorMix = Mathf.MoveTowards(exteriorMix, target, dt * 2.5f);
        exteriorFilter.cutoffFrequency = 22000f * Mathf.Pow(850f / 22000f, exteriorMix);
        exteriorFilter.enabled = exteriorMix > 0.001f;
    }

    private Mesh TrimModelKnobs(MeshFilter filter)
    {
        Mesh source = filter.sharedMesh;
        if (source == null || !source.isReadable)
            return null;
        Vector3[] vertices = source.vertices;
        var inKnob = new bool[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            // Mesh-space test: the door object may be offset in the scene, but its vertices are not.
            Vector3 p = vertices[i];
            inKnob[i] = p.x > -1.80f && p.x < -1.66f && p.y > 0.13f && p.y < 0.25f && p.z > -1.50f && p.z < -1.28f;
        }
        Mesh trimmed = Object.Instantiate(source);
        trimmed.name = source.name + " (no model knob)";
        for (int sub = 0; sub < source.subMeshCount; sub++)
        {
            int[] triangles = source.GetTriangles(sub);
            var kept = new List<int>(triangles.Length);
            for (int t = 0; t < triangles.Length; t += 3)
            {
                // Only the knob's own small triangles lie entirely inside the knob box; the door panel's do not.
                if (inKnob[triangles[t]] && inKnob[triangles[t + 1]] && inKnob[triangles[t + 2]])
                    continue;
                kept.Add(triangles[t]);
                kept.Add(triangles[t + 1]);
                kept.Add(triangles[t + 2]);
            }
            trimmed.SetTriangles(kept, sub);
        }
        filter.sharedMesh = trimmed;
        return trimmed;
    }

    private (GameObject, Material, Texture2D) BuildArrows()
    {
        // A soft pink chevron, drawn once, used for a dotted trail of arrows on the floor.
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        Vector2 left = new(0.18f, 0.30f), tip = new(0.5f, 0.74f), right = new(0.82f, 0.30f);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new((x + 0.5f) / size, (y + 0.5f) / size);
            float d = Mathf.Min(SegmentDistance(p, left, tip), SegmentDistance(p, tip, right));
            float alpha = Mathf.Clamp01((0.085f - d) * 60f);
            pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);

        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Booth Guide Arrow" };
        material.SetTexture("_BaseMap", texture);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_ZWrite", 0f);
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.SetColor("_BaseColor", LivingRoomBillboard.Accent);

        var root = new GameObject("Booth Guide Arrows");
        for (int i = 0; i < ArrowCount; i++)
        {
            GameObject arrow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            arrow.name = "Arrow " + (i + 1);
            Object.Destroy(arrow.GetComponent<Collider>());
            arrow.transform.SetParent(root.transform, false);
            arrow.transform.localScale = Vector3.one * 0.34f;
            var renderer = arrow.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            arrows.Add(renderer);
        }
        root.SetActive(false);
        return (root, material, texture);
    }

    private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    private void UpdateArrows(bool show, Camera player, float dt)
    {
        Vector3? goal = LivingRoomDJChallenge.StandSpot;
        show &= goal.HasValue && arrowRoot != null;
        if (arrowRoot == null)
            return;
        if (arrowRoot.activeSelf != show)
            arrowRoot.SetActive(show);
        if (!show)
            return;

        float floorY = room.TransformPoint(new Vector3(0f, Floor, 0f)).y;
        arrowRepath -= dt;
        if (arrowRepath <= 0f)
        {
            arrowRepath = 0.4f;
            arrowCorners.Clear();
            Vector3 feet = player.transform.position;
            feet.y = floorY;
            Vector3 end = goal.Value;
            if (NavMesh.SamplePosition(feet, out NavMeshHit from, 0.8f, NavMesh.AllAreas)
                && NavMesh.SamplePosition(end, out NavMeshHit to, 0.8f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, arrowPath)
                && arrowPath.corners.Length >= 2)
                arrowCorners.AddRange(arrowPath.corners);
            else
                arrowCorners.AddRange(new[] { feet, end });
            // The walkable area can stop short of the stand circle (the table edge); finish the trail on it.
            Vector3 last = arrowCorners[arrowCorners.Count - 1];
            last.y = end.y;
            if ((last - end).sqrMagnitude > 0.05f * 0.05f)
                arrowCorners.Add(end);
        }

        // Lay chevrons along the path, starting a little ahead of the player; a pulse runs toward the booth.
        int placed = 0;
        float travelled = 0f, next = 0.7f;
        for (int c = 1; c < arrowCorners.Count && placed < arrows.Count; c++)
        {
            Vector3 a = arrowCorners[c - 1], b = arrowCorners[c];
            a.y = b.y = floorY + 0.012f;
            float length = Vector3.Distance(a, b);
            Vector3 direction = length > 1e-4f ? (b - a) / length : Vector3.forward;
            while (next <= travelled + length && placed < arrows.Count)
            {
                Transform arrow = arrows[placed].transform;
                arrow.position = a + direction * (next - travelled);
                arrow.rotation = Quaternion.Euler(90f, Quaternion.LookRotation(direction).eulerAngles.y, 0f);
                arrows[placed].gameObject.SetActive(true);
                placed++;
                next += ArrowSpacing;
            }
            travelled += length;
        }
        for (int i = placed; i < arrows.Count; i++)
            arrows[i].gameObject.SetActive(false);
        float wave = Mathf.Repeat(Time.time * 1.6f, 1f);
        Color color = LivingRoomBillboard.Accent;
        color.a = 0.55f + 0.35f * Mathf.Sin(wave * Mathf.PI * 2f);
        arrowMaterial.SetColor("_BaseColor", color);
    }

    private static AudioClip MakeLatch()
    {
        // A metallic latch: a sharp click as the bolt slides, then a duller clack as it clears the strike.
        const int rate = 24000;
        var samples = new float[rate / 4];
        var noise = new System.Random(144);
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float click = Mathf.Exp(-t * 420f) * (0.55f * Mathf.Sin(t * 2f * Mathf.PI * 2350f)
                + 0.35f * (float)(noise.NextDouble() * 2 - 1));
            float late = t - 0.075f;
            float clack = late < 0f ? 0f : Mathf.Exp(-late * 160f)
                * (0.5f * Mathf.Sin(late * 2f * Mathf.PI * 820f) + 0.25f * (float)(noise.NextDouble() * 2 - 1));
            samples[i] = click + clack;
        }
        AudioClip clip = AudioClip.Create("Door latch", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private (Material, Texture2D) AddHaze()
    {
        if (windowPanes == null || windowPanes.Length == 0 || windowPanes[0] == null
            || windowPanes[0].sharedMaterial == null)
            return (null, null);

        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 uv = new Vector2(x, y) / (size - 1);
            float edge = Mathf.Clamp01(1f - (uv - Vector2.one * 0.5f).magnitude * 2f);
            float noise = Mathf.PerlinNoise(uv.x * 5f + 3f, uv.y * 5f);
            pixels[y * size + x] = new Color(1f, 1f, 1f, edge * edge * noise);
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        var material = new Material(windowPanes[0].sharedMaterial);
        material.SetTexture("_BaseMap", texture);

        material.SetFloat("_Cull", 0f);
        material.SetColor(BaseColor, new Color(0.56f, 0.50f, 0.68f, 0.075f));
        Vector3[] pockets = { new Vector3(-2.60f, 1.22f, 0.6f), new Vector3(-0.65f, 1.40f, 1.7f) };
        foreach (Vector3 center in pockets)
        {
            for (int layer = 0; layer < 3; layer++)
            {
                GameObject sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
                sheet.name = "Soft Haze Layer";
                sheet.transform.SetParent(rig.transform, false);
                sheet.transform.localPosition = center + Vector3.up * (layer * 0.16f);
                sheet.transform.localRotation = Quaternion.Euler(90f, 37f * layer, 0f);
                sheet.transform.localScale = new Vector3(2.1f, 1.45f, 1f);
                var renderer = sheet.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var collider = sheet.GetComponent<Collider>();
                collider.enabled = false;
                Object.Destroy(collider);
            }
        }
        return (material, texture);
    }

    public void Dispose(bool restoreRoom)
    {
        Object.Destroy(exteriorFilter);
        Object.Destroy(knockClip);
        Object.Destroy(hazeMaterial);
        Object.Destroy(hazeTexture);
        if (restoreRoom && door != null)
        {
            door.SetParent(originalDoorParent, false);
            door.localPosition = originalDoorPosition;
            door.localRotation = originalDoorRotation;
            Object.Destroy(doorLeaf);
        }
        if (knobMaterial != null) Object.Destroy(knobMaterial);
        if (twistMaterial != null) Object.Destroy(twistMaterial);
        for (int i = 0; i < 2; i++)
            LivingRoomInput.Hands?.Snap(i, null);
        if (doorFilter != null && trimmedDoorMesh != null)
        {
            doorFilter.sharedMesh = originalDoorMesh;
            Object.Destroy(trimmedDoorMesh);
        }
        if (arrowRoot != null) Object.Destroy(arrowRoot);
        if (arrowMaterial != null) Object.Destroy(arrowMaterial);
        if (arrowTexture != null) Object.Destroy(arrowTexture);
        Object.Destroy(rig);
    }
}
