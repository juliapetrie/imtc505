using UnityEngine;

/// <summary>
/// Articulated player hands built from the XR Hands sample models. Each hand rides its controller and
/// curls its fingers from the controller's inputs: trigger bends the index finger, grip bends the other
/// three, and lifting the thumb off the face buttons gives a thumbs up. Pointing, fists, pinches and
/// open hands all come out of those three inputs.
/// </summary>
internal sealed class LivingRoomHands
{
    // Where the palm sits relative to the controller's grip pose (metres, controller space).
    // Raise PalmInset if the palm floats away from the controller; lower it if it sinks in.
    private const float PalmInset = 0.032f;
    private const float PalmBack = 0.035f;
    private const float PalmDrop = 0.012f;
    // Flip if fingers bend backwards on your hand model.
    private const float CurlSign = 1f;

    private static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };
    private static readonly string[] FingerJoints = { "Proximal", "Intermediate", "Distal" };
    private static readonly float[] FingerBend = { 72f, 88f, 58f };
    private static readonly string[] ThumbJoints = { "Metacarpal", "Proximal", "Distal" };
    private static readonly float[] ThumbBend = { 18f, 38f, 48f };

    private sealed class Hand
    {
        public GameObject root;
        public bool followsAssignedController;
        public Transform palm;
        public Transform wrist;
        public Transform middleKnuckle;
        public Transform thumbBase;
        public Transform indexTip;
        public Transform menuRayOrigin;
        public UnityEngine.XR.Interaction.Toolkit.Interactors.XRPokeInteractor poke;
        public readonly Transform[,] joints = new Transform[4, 3];
        public readonly Quaternion[,] rest = new Quaternion[4, 3];
        public readonly Transform[] thumb = new Transform[3];
        public readonly Quaternion[] thumbRest = new Quaternion[3];
        public readonly float[] curl = new float[4];
        public float thumbCurl;
        public Vector3 knobOffset;
        public Vector3 restLocal;
        public readonly System.Collections.Generic.List<Transform> contacts = new();
        public bool wristMeasured;
        public bool measurementAttempted;
        public Quaternion sectionRotation;
        public Vector2[] outline;
        public Vector3 wristCentreLocal;
        public float wristHalfAcross;
        public float wristHalfThick;
    }

    /// <summary>
    /// Solid tops the drawn hands rest on instead of sinking into (the DJ deck and turntable). Only the
    /// hand model is held up; the controller itself still moves freely.
    /// </summary>
    internal static readonly System.Collections.Generic.List<Collider> Surfaces = new();
    // Gap kept between skin and surface, and the most a hand is ever lifted (beyond that it is under the
    // table, not in it, and is left alone).
    private const float SurfaceClearance = 0.006f;
    private const float MaxSurfaceLift = 0.30f;

    private readonly Hand[] hands = new Hand[2];
    // A point the drawn palm is pinned to (e.g. a door knob being held), or null to follow the controller.
    private readonly Vector3?[] snaps = new Vector3?[2];

    /// <summary>Pins the drawn palm to <paramref name="palm"/> while something is held; null releases it.</summary>
    internal void Snap(int side, Vector3? palm)
    {
        if (side is 0 or 1)
            snaps[side] = palm;
    }
    private readonly Transform[] visibleTips = new Transform[2];
    private bool visible = true;
    private readonly Material skin;

    internal LivingRoomHands(GameObject leftModel, GameObject rightModel, Transform leftController = null, Transform rightController = null)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        skin = new Material(shader) { name = "Player Hand Skin", color = new Color(0.86f, 0.66f, 0.55f) };
        skin.SetFloat("_Smoothness", 0.35f);
        for (int side = 0; side < 2; side++)
        {
            GameObject model = side == 0 ? leftModel : rightModel;
            Transform controller = (side == 0 ? leftController : rightController) ?? LivingRoomInput.Controller(side);
            if (model == null || controller == null)
                continue;
            hands[side] = Build(model, controller, side);
            hands[side].followsAssignedController = (side == 0 ? leftController : rightController) != null;
        }
        LivingRoomInput.Hands = this;
    }

    internal bool Ready => hands[0] != null || hands[1] != null;
    internal Transform MenuRayOrigin(int side) => hands[side]?.menuRayOrigin;
    internal Material Skin => skin;

    /// <summary>Shows or hides the articulated hand meshes (they keep tracking either way).</summary>
    internal void SetVisible(bool show)
    {
        visible = show;
        foreach (Hand hand in hands)
        {
            if (hand?.root == null)
                continue;
            foreach (var renderer in hand.root.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = show;
        }
    }

    /// <summary>When another model draws the hands, touches and UI pokes use its fingertips instead.</summary>
    internal void UseVisibleFingertips(Transform left, Transform right)
    {
        visibleTips[0] = left;
        visibleTips[1] = right;
    }

    internal bool TryGetCurl(int side, out float index, out float others, out float thumb)
    {
        Hand hand = side is 0 or 1 ? hands[side] : null;
        index = hand?.curl[0] ?? 0f;
        others = hand?.curl[1] ?? 0f;
        thumb = hand?.thumbCurl ?? 0f;
        return hand != null && hand.root.activeInHierarchy;
    }

    internal bool TryGetIndexTip(int side, out Vector3 tip)
    {
        if (side is 0 or 1 && visibleTips[side] != null && hands[side] != null && hands[side].root.activeInHierarchy)
        {
            tip = visibleTips[side].position;
            return true;
        }
        Hand hand = side is 0 or 1 ? hands[side] : null;
        bool ok = hand != null && hand.indexTip != null && hand.root.activeInHierarchy;
        tip = ok ? hand.indexTip.position : default;
        return ok;
    }

    /// <summary>The wrist, middle knuckle and thumb base, so an arm can be joined onto this hand.</summary>
    internal bool TryGetWristFrame(int side, out Transform wrist, out Transform middleKnuckle, out Transform thumbBase)
    {
        Hand hand = side is 0 or 1 ? hands[side] : null;
        wrist = hand?.wrist;
        middleKnuckle = hand?.middleKnuckle;
        thumbBase = hand?.thumbBase;
        return wrist != null && middleKnuckle != null && thumbBase != null;
    }

    /// <summary>
    /// The real cross-section of this hand model at the wrist, measured from its own mesh: the centre of the
    /// cut (world space), and half its width (across the hand, thumb side to little-finger side) and half its
    /// thickness (palm to back of hand), in metres. Measured once, so the forearm can end exactly as wide as the
    /// hand's wrist instead of a guessed size.
    /// </summary>
    internal bool TryGetWristSection(int side, out Vector3 centre, out float halfAcross, out float halfThick, out Quaternion rotation, out Vector2[] outline)
    {
        centre = default;
        rotation = Quaternion.identity;
        outline = null;
        halfAcross = halfThick = 0f;
        Hand hand = side is 0 or 1 ? hands[side] : null;
        if (hand == null || hand.wrist == null || hand.middleKnuckle == null || hand.thumbBase == null)
            return false;
        if (!hand.measurementAttempted)
        {
            hand.measurementAttempted = true;
            MeasureWrist(hand);
        }
        if (!hand.wristMeasured)
            return false;
        centre = hand.wrist.TransformPoint(hand.wristCentreLocal);
        rotation = hand.wrist.rotation * hand.sectionRotation;
        outline = hand.outline;
        halfAcross = hand.wristHalfAcross;
        halfThick = hand.wristHalfThick;
        return true;
    }

    private static bool MeasureWrist(Hand hand)
    {
        Vector3 origin = hand.wrist.position;
        Vector3 forward = (hand.middleKnuckle.position - origin).normalized;
        Vector3 across = Vector3.ProjectOnPlane(hand.thumbBase.position - origin, forward);
        if (forward.sqrMagnitude < 0.5f || across.sqrMagnitude < 1e-8f)
            return false;
        across.Normalize();
        Vector3 normal = Vector3.Cross(forward, across).normalized;

        var renderer = hand.root.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (renderer == null || renderer.sharedMesh == null)
            return false;

        // Intersect the actual triangles near the heel of the hand. A vertex band around the
        // bone can miss one side of the wrist or pick up the wider base of the palm.
        var baked = new Mesh();
        renderer.BakeMesh(baked, false);
        Vector3[] points = baked.vertices;
        int[] triangles = baked.triangles;
        Object.Destroy(baked);
        float heel = float.PositiveInfinity;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 delta = renderer.transform.TransformPoint(points[i]) - origin;
            points[i] = new Vector3(Vector3.Dot(delta, across), Vector3.Dot(delta, normal),
                Vector3.Dot(delta, forward));
            heel = Mathf.Min(heel, points[i].z);
        }
        float plane = Mathf.Max(0f, heel + 0.005f);
        var cuts = new System.Collections.Generic.List<Vector2>();
        var bounds = new Bounds();
        bool found = false;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            for (int edge = 0; edge < 3; edge++)
            {
                Vector3 a = points[triangles[i + edge]];
                Vector3 b = points[triangles[i + (edge + 1) % 3]];
                if ((a.z < plane) == (b.z < plane))
                    continue;
                Vector3 cut = Vector3.Lerp(a, b, (plane - a.z) / (b.z - a.z));
                cuts.Add(cut);
                if (found)
                    bounds.Encapsulate(cut);
                else
                    bounds = new Bounds(cut, Vector3.zero);
                found = true;
            }
        }
        if (!found || bounds.extents.x < 0.005f || bounds.extents.y < 0.005f)
            return false;
        Vector3 centre = origin + across * bounds.center.x + normal * bounds.center.y + forward * plane;
        // Each intersected triangle contributes a segment. Sample its perimeter in the
        // same angular order as the forearm rings, retaining the palm's asymmetry.
        hand.outline = new Vector2[LivingRoomArms.TubeSides + 1];
        for (int i = 0; i < hand.outline.Length - 1; i++)
        {
            float angle = 2f * Mathf.PI * i / LivingRoomArms.TubeSides;
            Vector2 ray = new Vector2(bounds.extents.x * Mathf.Cos(angle), bounds.extents.y * Mathf.Sin(angle));
            float radius = 0f;
            for (int e = 0; e + 1 < cuts.Count; e += 2)
            {
                Vector2 a = cuts[e] - (Vector2)bounds.center;
                Vector2 edge = cuts[e + 1] - cuts[e];
                float det = ray.x * edge.y - ray.y * edge.x;
                if (Mathf.Abs(det) < 1e-10f)
                    continue;
                float u = (a.x * ray.y - a.y * ray.x) / det;
                if (u >= -0.0001f && u <= 1.0001f)
                    radius = Mathf.Max(radius, (a.x * edge.y - a.y * edge.x) / det);
            }
            hand.outline[i] = ray * (radius > 0f ? radius : 1f);
        }
        hand.outline[^1] = hand.outline[0];
        hand.sectionRotation = Quaternion.Inverse(hand.wrist.rotation) * Quaternion.LookRotation(forward, normal);
        hand.wristCentreLocal = hand.wrist.InverseTransformPoint(centre);
        hand.wristHalfAcross = bounds.extents.x;
        hand.wristHalfThick = bounds.extents.y;
        hand.wristMeasured = true;
        return true;
    }

    internal bool TryGetFreeRightPalm(out Vector3 center, out Vector3 inward, out Vector3 forward)
    {
        Hand hand = hands[1];
        center = inward = forward = default;
        if (hand?.palm == null || !hand.root.activeInHierarchy)
            return false;
        // Measure the tracked pose before the visual contact correction, so pulling away still releases.
        Vector3 rest = hand.root.transform.parent.TransformPoint(hand.restLocal);
        center = hand.palm.position + rest - hand.root.transform.position;
        inward = -hand.palm.up;
        forward = hand.palm.forward;
        return true;
    }

    private Vector3 claspOffset;

    internal void AlignRightPalm(Vector3? contact, float dt)
    {
        Hand hand = hands[1];
        if (hand?.palm == null || !hand.root.activeInHierarchy)
        {
            claspOffset = Vector3.zero;
            return;
        }
        Vector3 desired = contact.HasValue ? Vector3.ClampMagnitude(contact.Value - hand.palm.position, 0.02f) : Vector3.zero;
        claspOffset = Vector3.Lerp(claspOffset, desired, 1f - Mathf.Exp(-dt * 12f));
        hand.root.transform.position += claspOffset;
    }

    internal bool TryGetPalm(int side, out Vector3 palm)
    {
        Hand hand = side is 0 or 1 ? hands[side] : null;
        bool ok = hand != null && hand.palm != null && hand.root.activeInHierarchy;
        palm = ok ? hand.palm.position : default;
        return ok;
    }

    /// <summary>
    /// A free-standing copy of one hand in a pointing pose, drawn with <paramref name="material"/>,
    /// for showing the player what to do.
    /// </summary>
    internal GameObject CreatePointingGuide(int side, Material material, out Transform indexTip, out Transform palm)
    {
        indexTip = palm = null;
        Hand hand = side is 0 or 1 ? hands[side] : null;
        if (hand == null || hand.root == null)
            return null;
        GameObject copy = Object.Instantiate(hand.root);
        copy.name = "Guide Hand";
        copy.SetActive(true);
        string prefix = side == 0 ? "L_" : "R_";
        var bones = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (Transform bone in copy.GetComponentsInChildren<Transform>(true))
            bones.TryAdd(bone.name, bone);
        for (int f = 0; f < Fingers.Length; f++)
        for (int j = 0; j < FingerJoints.Length; j++)
        {
            if (bones.TryGetValue(prefix + Fingers[f] + FingerJoints[j], out Transform joint))
                joint.localRotation = hand.rest[f, j]
                    * Quaternion.AngleAxis(CurlSign * (f == 0 ? 0f : 0.95f) * FingerBend[j], Vector3.right);
        }
        for (int j = 0; j < ThumbJoints.Length; j++)
        {
            if (bones.TryGetValue(prefix + "Thumb" + ThumbJoints[j], out Transform joint))
                joint.localRotation = hand.thumbRest[j] * Quaternion.AngleAxis(CurlSign * 0.7f * ThumbBend[j], Vector3.right);
        }
        foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
        {
            renderer.sharedMaterial = material;
            renderer.enabled = true;
        }
        bones.TryGetValue(prefix + "IndexTip", out indexTip);
        bones.TryGetValue(prefix + "Palm", out palm);
        return copy;
    }

    private Hand Build(GameObject model, Transform controller, int side)
    {
        string prefix = side == 0 ? "L_" : "R_";
        var hand = new Hand { root = Object.Instantiate(model, controller, false) };
        hand.root.name = side == 0 ? "Player Hand Left (articulated)" : "Player Hand Right (articulated)";
        hand.poke = controller.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRPokeInteractor>(true);
        foreach (var renderer in hand.root.GetComponentsInChildren<Renderer>(true))
        {
            renderer.enabled = true;
            renderer.sharedMaterial = skin;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (renderer is SkinnedMeshRenderer skinned)
                skinned.updateWhenOffscreen = true;
        }
        foreach (var animator in hand.root.GetComponentsInChildren<Animator>(true))
            animator.enabled = false;

        var bones = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (Transform bone in hand.root.GetComponentsInChildren<Transform>(true))
            bones.TryAdd(bone.name, bone);
        bones.TryGetValue(prefix + "Palm", out hand.palm);
        bones.TryGetValue(prefix + "Wrist", out hand.wrist);
        bones.TryGetValue(prefix + "MiddleProximal", out hand.middleKnuckle);
        bones.TryGetValue(prefix + "ThumbProximal", out hand.thumbBase);
        bones.TryGetValue(prefix + "IndexTip", out hand.indexTip);
        for (int f = 0; f < Fingers.Length; f++)
        for (int j = 0; j < FingerJoints.Length; j++)
        {
            if (bones.TryGetValue(prefix + Fingers[f] + FingerJoints[j], out Transform joint))
            {
                hand.joints[f, j] = joint;
                hand.rest[f, j] = joint.localRotation;
            }
        }
        for (int j = 0; j < ThumbJoints.Length; j++)
        {
            if (bones.TryGetValue(prefix + "Thumb" + ThumbJoints[j], out Transform joint))
            {
                hand.thumb[j] = joint;
                hand.thumbRest[j] = joint.localRotation;
            }
        }

        if (hand.palm != null)
        {
            // XR Hands joints face +Z toward the fingertips with +Y on the back of the hand.
            // The OpenXR grip pose has +X out of the left palm and into the right palm.
            Vector3 palmOut = side == 0 ? Vector3.right : Vector3.left;
            Quaternion palmRotation = Quaternion.LookRotation(Vector3.forward, -palmOut);
            Vector3 palmPosition = -palmOut * PalmInset - Vector3.forward * PalmBack - Vector3.up * PalmDrop;
            Matrix4x4 palmInRoot = hand.root.transform.worldToLocalMatrix * hand.palm.localToWorldMatrix;
            Matrix4x4 rootInController = Matrix4x4.TRS(palmPosition, palmRotation, Vector3.one) * palmInRoot.inverse;
            hand.root.transform.localPosition = rootInController.GetColumn(3);
            hand.root.transform.localRotation = rootInController.rotation;
        }
        hand.restLocal = hand.root.transform.localPosition;
        // Point along the authored index finger. Keep the origin on the palm so
        // pulling the trigger to click cannot curl the beam away from its target.
        if (hand.palm && hand.joints[0, 0] && hand.indexTip)
        {
            hand.menuRayOrigin = new GameObject("Menu Ray Origin").transform;
            hand.menuRayOrigin.SetParent(hand.palm, false);
            Vector3 knuckle = hand.joints[0, 0].position;
            hand.menuRayOrigin.SetPositionAndRotation(knuckle,
                Quaternion.LookRotation(hand.indexTip.position - knuckle, hand.palm.up));
        }
        foreach (string point in new[] { "Wrist", "Palm", "IndexTip", "MiddleTip", "RingTip", "LittleTip", "ThumbTip",
                     "IndexIntermediate", "MiddleIntermediate" })
        {
            if (bones.TryGetValue(prefix + point, out Transform contact))
                hand.contacts.Add(contact);
        }
        return hand;
    }

    internal void Update(float dt, bool claspRightHand = false)
    {
        for (int side = 0; side < 2; side++)
        {
            Hand hand = hands[side];
            if (hand == null || hand.root == null)
                continue;
            // The XR rig enables its controller objects when controller input is active.
            // An explicitly parented model already inherits that visibility.
            bool tracked = hand.followsAssignedController || LivingRoomInput.IsTracked(side);
            if (hand.root.activeSelf != tracked)
                hand.root.SetActive(tracked);
            if (!tracked)
            {
                hand.knobOffset = Vector3.zero;
                continue;
            }
            // UI poking follows the drawn fingertip (the avatar may set its own tip after we start).
            Transform pokeTip = visibleTips[side] != null ? visibleTips[side] : hand.indexTip;
            if (hand.poke != null && pokeTip != null && hand.poke.attachTransform != pokeTip)
                hand.poke.attachTransform = pokeTip;

            float trigger = LivingRoomInput.Trigger(side);
            float grip = LivingRoomInput.Grip(side);
            // Resting on the trigger half-bends the index; lifting it off points.
            float index = Mathf.Max(trigger, LivingRoomInput.IndexResting(side) ? 0.28f : 0f);
            float others = Mathf.Lerp(0.12f, 1f, grip);
            float thumb = LivingRoomInput.ThumbResting(side) ? Mathf.Lerp(0.55f, 0.9f, grip)
                : Mathf.Lerp(0f, 0.25f, grip);
            bool onKnob = snaps[side].HasValue;
            if (side == 1 && claspRightHand)
            {
                index = 0.40f;
                others = 0.52f;
                thumb = 0.27f;
            }
            if (onKnob)
            {
                index = 0.62f;
                others = 0.72f;
                thumb = 0.58f;
            }
            float ease = 1f - Mathf.Exp(-dt * 22f);
            hand.curl[0] = Mathf.Lerp(hand.curl[0], index, ease);
            for (int f = 1; f < 4; f++)
                hand.curl[f] = Mathf.Lerp(hand.curl[f], others * (1f - (f - 1) * 0.04f), ease);
            hand.thumbCurl = Mathf.Lerp(hand.thumbCurl, thumb, ease);

            for (int f = 0; f < 4; f++)
            for (int j = 0; j < 3; j++)
            {
                Transform joint = hand.joints[f, j];
                if (joint != null)
                    joint.localRotation = hand.rest[f, j]
                        * Quaternion.AngleAxis(CurlSign * hand.curl[f] * FingerBend[j], Vector3.right);
            }
            for (int j = 0; j < 3; j++)
            {
                Transform joint = hand.thumb[j];
                if (joint != null)
                    joint.localRotation = hand.thumbRest[j]
                        * Quaternion.AngleAxis(CurlSign * hand.thumbCurl * ThumbBend[j], Vector3.right);
            }
            KeepAboveSurfaces(hand);
            Vector3 targetOffset = onKnob && hand.palm != null
                ? snaps[side].Value - hand.palm.position : Vector3.zero;
            hand.knobOffset = Vector3.Lerp(hand.knobOffset, targetOffset, ease);
            hand.root.transform.position += hand.knobOffset;
        }
    }

    private static void KeepAboveSurfaces(Hand hand)
    {
        Transform root = hand.root.transform;
        root.localPosition = hand.restLocal;
        if (Surfaces.Count == 0)
            return;
        float lift = 0f;
        foreach (Transform contact in hand.contacts)
        {
            Vector3 point = contact.position;
            foreach (Collider surface in Surfaces)
            {
                if (surface == null || !surface.enabled)
                    continue;
                Bounds bounds = surface.bounds;
                if (point.x < bounds.min.x || point.x > bounds.max.x || point.z < bounds.min.z || point.z > bounds.max.z
                    || point.y > bounds.max.y + SurfaceClearance)
                    continue;
                // Cast down from above the surface to find its top right under this point.
                var ray = new Ray(new Vector3(point.x, bounds.max.y + 0.05f, point.z), Vector3.down);
                if (!surface.Raycast(ray, out RaycastHit hit, bounds.size.y + 0.1f))
                    continue;
                float depth = hit.point.y + SurfaceClearance - point.y;
                if (depth > lift && depth <= MaxSurfaceLift)
                    lift = depth;
            }
        }
        if (lift > 0f)
            root.position += Vector3.up * lift;
    }

    internal void Dispose()
    {
        if (LivingRoomInput.Hands == this)
            LivingRoomInput.Hands = null;
        foreach (Hand hand in hands)
        {
            if (hand?.root != null)
                Object.Destroy(hand.root);
        }
        Object.Destroy(skin);
    }
}
