using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Samples the player's own walk clip on the six leg and foot bones of Male_Shirt.
internal sealed class PlayerWalkingLegs
{
    private const float StrideLength = 1.05f;
    private readonly Transform origin;
    private readonly AvatarMask legs;
    private readonly PlayableGraph graph;
    private readonly AnimationLayerMixerPlayable mixer;
    private readonly AnimationClipPlayable walk;
    private readonly float clipLength;
    private Vector3 lastPosition;
    private Quaternion lastRotation;
    private float phase;
    private float weight;

    internal PlayerWalkingLegs(Animator animator, AnimationClip clip, Transform origin)
    {
        this.origin = origin;
        lastPosition = origin.position;
        lastRotation = origin.rotation;
        clipLength = clip.length;

        legs = new AvatarMask { transformCount = 6 };
        for (int side = 0; side < 2; side++)
        {
            string suffix = side == 0 ? ".L" : ".R";
            string thigh = "HumanArmature/Bone/Body/UpperLeg" + suffix;
            int index = side * 3;
            legs.SetTransformPath(index, thigh);
            legs.SetTransformPath(index + 1, thigh + "/LowerLeg" + suffix);
            legs.SetTransformPath(index + 2, "HumanArmature/Bone/Foot" + suffix);
        }
        for (int i = 0; i < legs.transformCount; i++)
            legs.SetTransformActive(i, true);

        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.enabled = true;
        graph = PlayableGraph.Create("Player walking legs");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        mixer = AnimationLayerMixerPlayable.Create(graph, 2);
        walk = AnimationClipPlayable.Create(graph, clip);
        graph.Connect(walk, 0, mixer, 1);
        mixer.SetLayerMaskFromAvatarMask(1, legs);
        AnimationPlayableOutput.Create(graph, "Legs", animator).SetSourcePlayable(mixer);
        graph.Play();
    }

    internal void Update(Vector3 facing, float dt)
    {
        Vector3 step = Vector3.ProjectOnPlane(origin.position - lastPosition, Vector3.up);
        float distance = step.magnitude;
        bool turned = Quaternion.Angle(lastRotation, origin.rotation) > 1f;
        lastPosition = origin.position;
        lastRotation = origin.rotation;
        // Ignore a change of spawn, a teleport or the rig pivoting around an offset headset.
        bool walking = dt > 0f && !turned && distance <= 1.5f * dt + 0.002f &&
            distance > 0.025f * dt && LivingRoomInput.Stick(0).sqrMagnitude > 0.01f;
        if (walking)
        {
            float direction = Vector3.Dot(step, facing) < -0.35f * distance ? -1f : 1f;
            phase = Mathf.Repeat(phase + direction * distance / StrideLength, 1f);
        }
        float target = walking ? Mathf.Clamp01(distance / (dt * 0.65f)) : 0f;
        if (weight == 0f && target == 0f) return;
        weight = Mathf.MoveTowards(weight, target, dt * 8f);
        walk.SetTime(phase * clipLength);
        mixer.SetInputWeight(1, weight);
        graph.Evaluate(0f);
    }

    internal void Dispose()
    {
        if (graph.IsValid()) graph.Destroy();
        Object.Destroy(legs);
    }
}
