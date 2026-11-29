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
        public Transform palm;
        public Transform wrist;
        public Transform middleKnuckle;
        public Transform thumbBase;
        public Transform indexTip;
        public UnityEngine.XR.Interaction.Toolkit.Interactors.XRPokeInteractor poke;
        public readonly Transform[,] joints = new Transform[4, 3];
        public readonly Quaternion[,] rest = new Quaternion[4, 3];
        public readonly Transform[] thumb = new Transform[3];
        public readonly Quaternion[] thumbRest = new Quaternion[3];
        public readonly float[] curl = new float[4];
        public float thumbCurl;
    }

    private readonly Hand[] hands = new Hand[2];
    private readonly Transform[] visibleTips = new Transform[2];
    private bool visible = true;
    private readonly Material skin;

    internal LivingRoomHands(GameObject leftModel, GameObject rightModel)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        skin = new Material(shader) { name = "Player Hand Skin", color = new Color(0.86f, 0.66f, 0.55f) };
        skin.SetFloat("_Smoothness", 0.35f);
        for (int side = 0; side < 2; side++)
        {
            GameObject model = side == 0 ? leftModel : rightModel;
            Transform controller = LivingRoomInput.Controller(side);
            if (model == null || controller == null)
                continue;
            hands[side] = Build(model, controller, side);
        }
        LivingRoomInput.Hands = this;
    }

    internal bool Ready => hands[0] != null || hands[1] != null;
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
        return hand;
    }

    internal void Update(float dt)
    {
        for (int side = 0; side < 2; side++)
        {
            Hand hand = hands[side];
            if (hand == null || hand.root == null)
                continue;
            bool tracked = LivingRoomInput.IsTracked(side);
            if (hand.root.activeSelf != tracked)
                hand.root.SetActive(tracked);
            if (!tracked)
                continue;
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
        }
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
