using System.Collections.Generic;
using UnityEngine;

// Makes the avatar's arms thinner without changing their length.
// Put it on any object in the scene. Change Thickness while playing to tune it (1 = as authored).
public sealed class ArmThinner : MonoBehaviour
{
    [Range(0.2f, 1.5f)] public float thickness = 0.6f;
    [Tooltip("Bone names to thin. Each bone's children (forearm) are thinned with it.")]
    public string[] upperArmBones = { "UpperArm.L", "UpperArm.R" };
    [Tooltip("Name of the bone that sits at the end of the upper arm, used to find which axis runs along the arm.")]
    public string[] lowerArmBones = { "LowerArm.L", "LowerArm.R" };

    sealed class Entry { public Transform bone; public Vector3 baseScale; public int lengthAxis; }
    readonly List<Entry> entries = new();
    HandshakePlayerAvatar avatar;

    void LateUpdate()
    {
        if (entries.Count == 0) { TryFind(); return; }
        foreach (var e in entries)
        {
            if (!e.bone) continue;
            var s = e.baseScale;
            for (int a = 0; a < 3; a++)
                if (a != e.lengthAxis) s[a] = e.baseScale[a] * thickness;
            e.bone.localScale = s;
        }
    }

    void TryFind()
    {
        if (!avatar) avatar = FindFirstObjectByType<HandshakePlayerAvatar>(FindObjectsInactive.Include);
        if (!avatar) return;
        var bones = new Dictionary<string, Transform>();
        foreach (var t in avatar.GetComponentsInChildren<Transform>(true)) bones.TryAdd(t.name, t);

        for (int i = 0; i < upperArmBones.Length && i < lowerArmBones.Length; i++)
        {
            if (!bones.TryGetValue(upperArmBones[i], out var upper) || !bones.TryGetValue(lowerArmBones[i], out var lower))
                continue;
            Vector3 p = lower.localPosition;
            int axis = Mathf.Abs(p.x) >= Mathf.Abs(p.y) && Mathf.Abs(p.x) >= Mathf.Abs(p.z) ? 0
                     : Mathf.Abs(p.y) >= Mathf.Abs(p.z) ? 1 : 2;
            entries.Add(new Entry { bone = upper, baseScale = upper.localScale, lengthAxis = axis });
        }
        if (entries.Count > 0)
            Debug.Log($"[ArmThinner] thinning {entries.Count} arm(s). Length axis: {(entries[0].lengthAxis == 0 ? "X" : entries[0].lengthAxis == 1 ? "Y" : "Z")}", this);
    }
}
