using System.Collections.Generic;
using UnityEngine;

// Align the rendered shoes to the courtyard without moving the navigation agent.
internal sealed class NpcSoleContact
{
    private readonly Animator animator;
    private readonly int groundMask = LayerMask.GetMask("NavGround");
    private readonly List<(Transform bone, Vector3 point)> contacts = new(4);
    private bool measured;

    public NpcSoleContact(Animator animator)
    {
        this.animator = animator;
    }

    public float Ground(float navFloor)
    {
        // Measure after the first animation update, including any appearance swap at Start.
        if (!measured)
        {
            MeasureShoes();
            measured = true;
        }

        float lift = float.NegativeInfinity;
        float supportingFloor = navFloor;
        foreach (var (bone, point) in contacts)
        {
            Vector3 sole = bone.TransformPoint(point);
            Vector3 origin = new Vector3(sole.x, navFloor + 0.6f, sole.z);
            float floor = Physics.Raycast(origin, Vector3.down, out var hit, 1.6f, groundMask,
                QueryTriggerInteraction.Ignore) ? hit.point.y : navFloor;
            float contactLift = floor - sole.y;
            if (contactLift <= lift) continue;
            lift = contactLift;
            supportingFloor = floor;
        }
        if (contacts.Count > 0)
            animator.transform.position += Vector3.up * lift;
        return supportingFloor;
    }

    private void MeasureShoes()
    {
        Transform[] bones = {
            animator.GetBoneTransform(HumanBodyBones.LeftFoot), animator.GetBoneTransform(HumanBodyBones.RightFoot),
            animator.GetBoneTransform(HumanBodyBones.LeftToes), animator.GetBoneTransform(HumanBodyBones.RightToes)
        };
        var centers = new Vector3[bones.Length];
        var lowest = new Vector3[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i]) centers[i] = bones[i].position;
            lowest[i].y = float.PositiveInfinity;
        }

        // Cache the lowest shoe vertex near each ankle and toe in that bone's space.
        // Following these points costs no mesh skinning on subsequent frames.
        var mesh = new Mesh();
        var vertices = new List<Vector3>();
        foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!skin.enabled || !skin.sharedMesh) continue;
            skin.BakeMesh(mesh);
            mesh.GetVertices(vertices);
            var toWorld = skin.transform.localToWorldMatrix;
            foreach (var vertex in vertices)
            {
                Vector3 world = toWorld.MultiplyPoint3x4(vertex);
                int closest = -1;
                float distance = float.PositiveInfinity;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (!bones[i]) continue;
                    float candidate = (centers[i] - world).sqrMagnitude;
                    if (candidate >= distance) continue;
                    closest = i;
                    distance = candidate;
                }
                if (closest >= 0 && world.y < lowest[closest].y) lowest[closest] = world;
            }
        }
        Object.Destroy(mesh);
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] && !float.IsPositiveInfinity(lowest[i].y))
                contacts.Add((bones[i], bones[i].InverseTransformPoint(lowest[i])));
        }
    }
}
