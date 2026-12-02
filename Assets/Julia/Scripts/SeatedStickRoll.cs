using UnityEngine;

public sealed class SeatedStickRoll : MonoBehaviour
{
    [Tooltip("Drag a scene object or prefab here. Leave empty for an empty hand.")]
    [SerializeField] private GameObject objectToSpin;
    [Tooltip("Hold the opposite end of the object.")]
    [SerializeField] private bool flipGripEnd;
    [SerializeField] private Vector3 gripOffset;
    [Tooltip("Align the object with the grip. The grip spins around its forward (Z) axis.")]
    [SerializeField] private Vector3 gripEulerAngles;
    [SerializeField, HideInInspector] private Transform spinPivot;
    [SerializeField] private float degreesPerSecond = 18f;
    [SerializeField, Range(0f, 15f)] private float wristDegrees = 4f;

    private Transform hand;
    private Quaternion restingHandRotation;
    private Quaternion gripInHand;
    private bool wristApplied;
    private float angle;

    private void Awake()
    {
        if (spinPivot == null)
        {
            foreach (Transform bone in GetComponentsInChildren<Transform>(true))
            {
                if (!bone.name.EndsWith("RightHand", System.StringComparison.Ordinal)) continue;
                spinPivot = bone.Find("Right Hand Grip") ?? bone.Find("Roasting Stick");
                if (spinPivot == null)
                {
                    spinPivot = new GameObject("Right Hand Grip").transform;
                    spinPivot.SetParent(bone, false);
                    // Palm pose of the seated Mixamo rig, also used by its authored grip.
                    spinPivot.SetLocalPositionAndRotation(new Vector3(-0.02787072f, 0.07104679f, 0.00807771f),
                        new Quaternion(0.7235121f, -0.1640081f, -0.1270825f, -0.6583934f));
                }
                break;
            }
            if (spinPivot == null)
            {
                Debug.LogWarning("The seated NPC needs a grip under its right hand to hold a prop.", this);
                enabled = false;
                return;
            }
        }
        hand = spinPivot.parent;
        gripInHand = spinPivot.localRotation;
        AttachObject();
    }

    private void AttachObject()
    {
        if (objectToSpin == null || objectToSpin.transform == spinPivot)
            return;

        Transform item = objectToSpin.transform;
        if (spinPivot.IsChildOf(item))
        {
            Debug.LogWarning("Choose a prop rather than a parent of the hand grip.", this);
            return;
        }

        if (objectToSpin.scene.IsValid())
            item.SetParent(spinPivot, true);
        else
            item = Instantiate(item, spinPivot, false);

        PositionEndInHand(item);
        foreach (var body in item.GetComponentsInChildren<Rigidbody>(true))
            body.isKinematic = true;
    }

    private void PositionEndInHand(Transform item)
    {
        item.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        var renderers = item.GetComponentsInChildren<Renderer>();
        Vector3 shaft = Vector3.zero;
        Vector3 shaftCenter = Vector3.zero;
        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        foreach (var mesh in renderers)
        {
            if (!IsVisibleMesh(mesh)) continue;
            Matrix4x4 toGrip = spinPivot.worldToLocalMatrix * mesh.localToWorldMatrix;
            foreach (var axis in axes)
            {
                Vector3 edge = toGrip.MultiplyVector(Vector3.Scale(mesh.localBounds.size, axis));
                if (edge.sqrMagnitude <= shaft.sqrMagnitude) continue;
                shaft = edge;
                shaftCenter = toGrip.MultiplyPoint3x4(mesh.localBounds.center);
            }
        }

        Quaternion adjustment = Quaternion.Euler(gripEulerAngles);
        if (shaft.sqrMagnitude < 1e-10f)
        {
            item.SetLocalPositionAndRotation(gripOffset, adjustment);
            return;
        }

        // Give the long axis a consistent sign, even for mirrored or rotated child meshes.
        Vector3 direction = shaft.normalized;
        int major = Mathf.Abs(direction.y) > Mathf.Abs(direction.x) ? 1 : 0;
        if (Mathf.Abs(direction.z) > Mathf.Abs(direction[major])) major = 2;
        if ((direction[major] < 0f) != flipGripEnd) direction = -direction;

        // Project each mesh box onto the shaft to locate the end in grip coordinates.
        float end = float.PositiveInfinity;
        foreach (var mesh in renderers)
        {
            if (!IsVisibleMesh(mesh)) continue;
            Matrix4x4 toGrip = spinPivot.worldToLocalMatrix * mesh.localToWorldMatrix;
            Bounds box = mesh.localBounds;
            float radius = 0f;
            foreach (var axis in axes)
                radius += Mathf.Abs(Vector3.Dot(direction, toGrip.MultiplyVector(Vector3.Scale(box.extents, axis))));
            end = Mathf.Min(end, Vector3.Dot(direction, toGrip.MultiplyPoint3x4(box.center)) - radius);
        }

        Vector3 gripPoint = shaftCenter + direction * (end - Vector3.Dot(direction, shaftCenter));
        Quaternion rotation = adjustment * Quaternion.FromToRotation(direction, Vector3.forward);
        item.SetLocalPositionAndRotation(gripOffset - rotation * gripPoint, rotation);
    }

    private static bool IsVisibleMesh(Renderer renderer)
    {
        return renderer.enabled && (renderer is MeshRenderer || renderer is SkinnedMeshRenderer);
    }

    private void LateUpdate()
    {
        angle = Mathf.Repeat(angle + degreesPerSecond * Time.deltaTime, 360f);
        restingHandRotation = hand.localRotation;
        float twist = wristDegrees * Mathf.Sin(angle * Mathf.Deg2Rad);
        hand.localRotation *= Quaternion.AngleAxis(twist, gripInHand * Vector3.forward);
        wristApplied = true;

        spinPivot.localRotation = gripInHand * Quaternion.AngleAxis(angle, Vector3.forward);
    }

    // Remove the previous frame's additive twist before the animator samples its next pose.
    private void Update() => RestoreWrist();
    private void OnDisable() => RestoreWrist();

    private void RestoreWrist()
    {
        if (wristApplied && hand != null)
            hand.localRotation = restingHandRotation;
        wristApplied = false;
    }
}
