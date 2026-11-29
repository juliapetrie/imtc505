using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR;
using UnityEngine.UI;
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
    private const float KnobHeight = 1.0f;
    private readonly Transform room;
    private readonly Unity.XR.CoreUtils.XROrigin playerOrigin;
    private const float StandingEyeHeight = 1.65f;
    private float? floorTrackingOffset;
    private float headTrackedFor;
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
    private readonly Collider knockTarget;
    private readonly bool[] squeezeHeld = new bool[2];
    // The handle: grab it (grip or trigger) and twist your wrist past UnlatchAngle to open the door.
    // Just holding the grip also turns it (HoldTurnSpeed degrees a second), so nobody gets stuck outside.
    private const float UnlatchAngle = 40f;
    private const float HoldTurnSpeed = 38f;
    private const float KnobReach = 0.16f;
    private float knobHeldFor;
    private readonly Transform knob;
    private readonly Renderer knobRenderer;
    private readonly Material knobMaterial;
    private int knobHand = -1;
    private Vector3 knobGrabUp;
    private float knobTurn;
    private bool spawnAligned;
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
    private const int ArrowCount = 14;
    private const float ArrowSpacing = 0.5f;
    private readonly Collider doorLeaf;
    private readonly AudioSource knockAudio;
    private readonly AudioClip knockClip;
    private readonly Material hazeMaterial;
    private readonly Texture2D hazeTexture;
    private AudioLowPassFilter exteriorFilter;
    private float exteriorMix = 1f;
    private readonly Transform entrancePopup;
    private readonly LivingRoomPopup entrancePlacement;
    private readonly Text prompt;
    private readonly Text popupTitle;
    private readonly Transform host;
    private readonly bool ownsHost;
    private readonly Animator animator;
    private readonly PartyMotion hostMotion;
    private readonly PartyFooting hostFooting;
    private readonly LivingRoomMixamo cast;
    private readonly Vector3[] route;
    private readonly Vector3 boothPosition;
    private int waypoint;
    private float opening;
    private float elapsedSinceKnock;
    private bool knocked;
    private bool doorRequested;
    private bool approachedFromInside;

    public LivingRoomEntrance(Transform room, Transform booth, GameObject model,
        RuntimeAnimatorController controller, LivingRoomMixamo cast, MeshRenderer[] windowPanes)
    {
        this.room = room;
        playerOrigin = Camera.main != null
            ? Camera.main.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() : null;
        if (playerOrigin != null && playerOrigin.CameraFloorOffsetObject != null)
        {
            playerOrigin.CameraFloorOffsetObject.transform.localRotation = Quaternion.identity;
            playerOrigin.CameraYOffset = StandingEyeHeight;
        }
        this.cast = cast;
        this.windowPanes = windowPanes;
        windowSpills = System.Array.FindAll(room.GetComponentsInChildren<Light>(),
            light => light.name == "Window Light Spill");
        rig = new GameObject("Living Room Entrance");
        rig.transform.SetParent(room, false);
        foreach (MeshFilter part in room.GetComponentsInChildren<MeshFilter>())
        {
            if (part.name != "mesh1702814703")
                continue;
            door = part.transform;
            break;
        }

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
            var target = Child("Front Door Knob Interaction", Vector3.zero);
            target.position = knobWorld - room.forward * 0.03f;
            var area = target.gameObject.AddComponent<BoxCollider>();
            area.isTrigger = true;
            area.size = new Vector3(0.16f, 0.16f, 0.20f);
            knockTarget = area;
            (knob, knobRenderer, knobMaterial) = BuildKnob(knobWorld);
            knockAudio = Child("Door Latch Audio", new Vector3(DoorCenter, 0.60f, WallZ)).gameObject.AddComponent<AudioSource>();
            knockAudio.playOnAwake = false;
            knockAudio.spatialBlend = 0.85f;
            knockAudio.maxDistance = 7f;
            knockAudio.bypassListenerEffects = true;
            knockClip = MakeLatch();
        }

        (hazeMaterial, hazeTexture) = AddHaze();
        (arrowRoot, arrowMaterial, arrowTexture) = BuildArrows();
        var billboard = new LivingRoomBillboard(rig.transform, "Entrance Instructions",
            new Vector2(660, 240), 0.00125f, LivingRoomBillboard.Accent);
        entrancePopup = billboard.Transform;
        popupTitle = billboard.AddText("Heading", new Rect(26, 18, 608, 65), 42,
            LivingRoomBillboard.Accent, FontStyle.Bold);
        prompt = billboard.AddText("Action", new Rect(32, 88, 596, 128), 37, LivingRoomBillboard.BodyText);
        entrancePlacement = new LivingRoomPopup(billboard.Transform, 0.46f);

        host = room.Find("DJ Host");
        ownsHost = host == null;
        if (ownsHost)
            host = CreateHost(room, model, false);

        if (host.childCount > 0)
        {
            GameObject figure = host.GetChild(0).gameObject;
            animator = figure.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
            }

            hostFooting = new PartyFooting(figure.transform, animator);
            if (cast.Models != null && animator != null && animator.isHuman)
                hostMotion = new PartyMotion(animator);
        }
        boothPosition = booth.position;
        Vector3 deck = room.InverseTransformPoint(booth.position);
        route = new[]
        {
            new Vector3(-1.03f, Floor, -0.72f),
            new Vector3(-1.83f, Floor, -0.74f),
            new Vector3(deck.x - 0.58f, Floor, -0.72f),
            new Vector3(deck.x - 0.58f, Floor, deck.z - 0.28f)
        };
    }

    internal static Transform CreateHost(Transform room, GameObject model, bool authoring)
    {
        var anchor = new GameObject("DJ Host").transform;
        anchor.SetParent(room, false);
        anchor.localPosition = new Vector3(-0.62f, Floor, -0.86f);
        if (model != null)
        {
            GameObject figure = LivingRoomGuests.InstantiateGuestModel(model, anchor, authoring);
            figure.transform.localPosition = Vector3.zero;
            figure.transform.localRotation = Quaternion.identity;
            LivingRoomGuests.FitModel(figure.transform, 1.78f / room.lossyScale.y);
        }
        return anchor;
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
        // The latch is open, so the door swings right away; the host still comes to greet the player.
        elapsedSinceKnock = 0.42f;
        knocked = true;
        knockAudio.PlayOneShot(knockClip, 0.9f);
        return true;
    }

    /// <summary>Handles grabbing and twisting the door handle. Returns whether a hand is near it.</summary>
    private bool UpdateKnob(bool nearby, float dt, out bool holding)
    {
        bool inReach = false;
        for (int i = 0; i < 2; i++)
        {
            bool tracked = LivingRoomInput.IsTracked(i);
            float squeeze = tracked ? LivingRoomInput.Squeeze(i) : 0f;
            bool pressed = squeeze >= (squeezeHeld[i] ? 0.30f : 0.55f);
            bool started = pressed && !squeezeHeld[i];
            squeezeHeld[i] = pressed;

            if (knobHand == i)
            {
                if (!pressed || !knockTarget.enabled)
                {
                    knobHand = -1;
                    continue;
                }
                // Twist = how far the controller has rolled around the handle's axis since the grab.
                Transform controller = LivingRoomInput.Controller(i);
                Vector3 axis = room.forward;
                Vector3 up = Vector3.ProjectOnPlane(controller.up, axis);
                float twist = Mathf.Abs(Vector3.SignedAngle(knobGrabUp, up, axis));
                knobHeldFor += dt;
                float previous = knobTurn;
                knobTurn = Mathf.Min(Mathf.Max(twist, knobHeldFor * HoldTurnSpeed), 75f);
                if (Mathf.FloorToInt(knobTurn / 12f) != Mathf.FloorToInt(previous / 12f))
                    LivingRoomInput.Haptic(i, 0.12f, 0.02f);
                if (knobTurn >= UnlatchAngle && Unlatch())
                {
                    LivingRoomInput.Haptic(i, 0.6f, 0.12f);
                    knobHand = -1;
                }
                continue;
            }
            if (!nearby || !tracked || !knockTarget.enabled)
                continue;

            Vector3 palm = LivingRoomInput.Palm(i);
            Vector3 tip = LivingRoomInput.Fingertip(i);
            float gap = Mathf.Min(Vector3.Distance(knockTarget.ClosestPoint(palm), palm),
                Vector3.Distance(knockTarget.ClosestPoint(tip), tip));
            bool touches = gap <= KnobReach;
            inReach |= touches;
            if (touches && started && knobHand < 0)
            {
                knobHand = i;
                knobHeldFor = 0f;
                knobGrabUp = Vector3.ProjectOnPlane(LivingRoomInput.Controller(i).up, room.forward);
                LivingRoomInput.Haptic(i, 0.3f, 0.05f);
            }
        }
        holding = knobHand >= 0;
        if (!holding)
            knobTurn = Mathf.MoveTowards(knobTurn, 0f, dt * 220f);
        if (knob != null)
        {
            knob.localRotation = Quaternion.AngleAxis(-knobTurn, Vector3.forward);
            // The knob pulses gently whenever the player is at the door (the prompt calls it "glowing"),
            // and brightens once a hand is close enough to grab it.
            float idlePulse = nearby && knockTarget.enabled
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

    private void UpdateEyeHeight(Camera player, float dt)
    {
        if (playerOrigin == null || playerOrigin.CameraFloorOffsetObject == null)
            return;

        // Put the player's eyes at StandingEyeHeight above the floor whatever the headset's tracking
        // space reports: measure the tracked head height once it has settled, and again whenever the
        // player presses Y (left controller) to re-centre their height.
        bool floorMode = playerOrigin.CurrentTrackingOriginMode == TrackingOriginModeFlags.Floor;
        bool headTracked = InputDevices.GetDeviceAtXRNode(XRNode.Head)
            .TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked;
        headTrackedFor = headTracked ? headTrackedFor + dt : 0f;
        float trackedHeight = player.transform.localPosition.y;
        if ((!floorTrackingOffset.HasValue && headTrackedFor > 1f)
            || (headTracked && LivingRoomInput.PressedThisFrame(0, "secondaryButton")))
            floorTrackingOffset = StandingEyeHeight - trackedHeight;

        float offsetY = floorTrackingOffset ?? (floorMode ? 0f : StandingEyeHeight);
        // The avatar re-applies the camera offset every frame from CameraYOffset (minus its 1.65 m
        // reference in floor mode), so store the same answer there and the two never fight.
        float cameraYOffset = floorMode ? offsetY + StandingEyeHeight : offsetY;
        if (!Mathf.Approximately(playerOrigin.CameraYOffset, cameraYOffset))
            playerOrigin.CameraYOffset = cameraYOffset;
        Transform offset = playerOrigin.CameraFloorOffsetObject.transform;
        Vector3 position = offset.localPosition;
        if (!Mathf.Approximately(position.y, offsetY))
        {
            position.y = offsetY;
            offset.localPosition = position;
        }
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

        UpdateEyeHeight(player, dt);

        Vector3 local = room.InverseTransformPoint(player.transform.position);
        AlignSpawn(player, local);
        UpdateExteriorAudio(player, local, dt);
        bool nearby = NearDoor(local);
        bool handleInReach = UpdateKnob(nearby, dt, out bool holdingKnob);
        if (doorRequested)
            elapsedSinceKnock += dt;

        // Wait until the player has crossed and cleared the full inward swing.
        bool inSwing = local.z > WallZ - 0.26f && local.z < WallZ + 0.95f
            && Mathf.Abs(local.x - DoorCenter) < 0.62f;
        bool crossed = approachedFromInside ? local.z < WallZ - 0.12f : local.z > WallZ + 0.12f;
        if (doorRequested && crossed && !inSwing)
            doorRequested = false;
        float target = doorRequested && elapsedSinceKnock >= 0.42f ? 1f : 0f;
        bool waitingForClearance = target > opening && inSwing && local.z > WallZ;
        if (!waitingForClearance && (target > opening || !inSwing))
            opening = Mathf.MoveTowards(opening, target, dt * 1.45f);
        hinge.localRotation = Quaternion.Euler(0f, 96f * Mathf.SmoothStep(0f, 1f, opening), 0f);
        knockTarget.enabled = !doorRequested && opening < 0.05f;

        bool entered = local.z > -1.29f;
        bool approaching = !entered && local.z > -5f && Mathf.Abs(local.x - DoorCenter) < 2f;
        // Once the player has made it to the decks, the booth's own panel takes over.
        Vector3 toBooth = player.transform.position - boothPosition;
        toBooth.y = 0f;
        reachedBooth |= entered && toBooth.sqrMagnitude < 1.6f * 1.6f;
        bool guiding = knocked && entered && !reachedBooth;
        bool atBooth = false;
        UpdateArrows(guiding, player, dt);
        (string title, string message) = guiding
            ? ("MAKE YOUR WAY TO THE DJ BOOTH", "Follow the pink arrows on the floor.")
            : waitingForClearance ? ("OPENING THE DOOR", "Step back to clear the doorway.")
            : doorRequested && opening < 0.85f ? ("DOOR UNLATCHED", "The door is swinging open.")
            : opening >= 0.85f ? ("COME ON IN", "Walk through the open door.")
            : local.z < WallZ - 0.85f ? ("FRONT DOOR", "Walk up to the door with the left stick.")
            : holdingKnob ? ("TURNING THE HANDLE", "Keep holding. Twist your wrist to open faster.")
            : handleInReach ? ("GRAB THE HANDLE", "Squeeze grip or trigger on the knob and hold.")
            : ("OPEN THE DOOR", "Reach for the glowing knob.\nSqueeze and hold it to open.");
        // The door help stays up right at the door, where it is needed most; the popup itself shrinks
        // and moves closer when the door leaves little room in front of the player.
        bool showDoor = approaching || (nearby && opening < 0.85f);
        bool show = guiding || atBooth || showDoor;
        if (show)
        {
            popupTitle.text = title;
            prompt.text = message;
        }
        entrancePlacement.Update(show, title + message, player, dt);

        bool walking = false;
        Vector3 facing = local - host.localPosition;
        if (knocked && !entered && waypoint == 0)
        {
            Vector3 doorSide = new Vector3(-0.79f, Floor, -1.03f);
            walking = MoveHost(doorSide, local, dt * 0.50f);
        }
        if (knocked && entered && waypoint < route.Length
            && Vector2.Distance(new Vector2(local.x, local.z), new Vector2(host.localPosition.x, host.localPosition.z)) < 1.45f)
        {
            Vector3 next = route[waypoint];
            facing = next - host.localPosition;
            walking = MoveHost(next, local, dt * 0.62f);
            if ((next - host.localPosition).sqrMagnitude < 0.0025f)
                waypoint++;
        }
        facing.y = 0f;
        if (facing.sqrMagnitude > 0.0025f)
            host.localRotation = Quaternion.RotateTowards(host.localRotation, Quaternion.LookRotation(facing), dt * 240f);
        if (hostMotion != null)
        {
            hostMotion.Set(walking ? cast.Walk : cast.Talk(0));
            hostMotion.Update(dt);
            hostFooting.Apply();
        }
        else if (animator != null && animator.runtimeAnimatorController != null)
            animator.SetFloat("Speed", walking ? 1f : 0f);
    }

    private Color WindowColor(Transform window, LivingRoomPartyLighting partyLighting)
    {
        // The front wall occupies the first quarter of the LED loop.
        float x = room.InverseTransformPoint(window.position).x;
        return partyLighting.Palette(0.25f * Mathf.InverseLerp(-3.375f, 0.650f, x));
    }

    private bool MoveHost(Vector3 destination, Vector3 player, float distance)
    {
        Vector3 current = host.localPosition;
        Vector3 next = Vector3.MoveTowards(current, destination, distance);
        if (LivingRoomGuests.EntersPlayerSpace(current, next, player))
            return false;

        host.localPosition = next;
        return (next - current).sqrMagnitude > 0.000001f;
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

    private void AlignSpawn(Camera player, Vector3 local)
    {
        // Turn the player to face the front door once the headset reports where they are looking.
        if (spawnAligned || playerOrigin == null)
            return;
        if (Time.timeSinceLevelLoad < 0.4f)
            return;
        spawnAligned = true;
        if (local.z > WallZ)
            return;
        Vector3 toDoor = room.TransformPoint(new Vector3(DoorCenter, local.y, WallZ)) - player.transform.position;
        Vector3 looking = player.transform.forward;
        toDoor.y = looking.y = 0f;
        if (toDoor.sqrMagnitude < 0.01f || looking.sqrMagnitude < 0.01f)
            return;
        playerOrigin.RotateAroundCameraUsingOriginUp(Vector3.SignedAngle(looking, toDoor, Vector3.up));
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

    public void Dispose()
    {
        hostMotion?.Dispose();
        Object.Destroy(exteriorFilter);
        Object.Destroy(knockClip);
        Object.Destroy(hazeMaterial);
        Object.Destroy(hazeTexture);
        if (door != null)
        {
            door.SetParent(originalDoorParent, false);
            door.localPosition = originalDoorPosition;
            door.localRotation = originalDoorRotation;
            Object.Destroy(doorLeaf);
        }
        if (knobMaterial != null) Object.Destroy(knobMaterial);
        if (doorFilter != null && trimmedDoorMesh != null)
        {
            doorFilter.sharedMesh = originalDoorMesh;
            Object.Destroy(trimmedDoorMesh);
        }
        if (arrowRoot != null) Object.Destroy(arrowRoot);
        if (arrowMaterial != null) Object.Destroy(arrowMaterial);
        if (arrowTexture != null) Object.Destroy(arrowTexture);
        Object.Destroy(rig);
        if (ownsHost) Object.Destroy(host.gameObject);
    }
}
