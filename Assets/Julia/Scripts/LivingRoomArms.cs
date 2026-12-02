using UnityEngine;

/// <summary>
/// The player's arms in the living room, drawn as their own pieces instead of the avatar's built-in arms:
/// a sleeved upper arm from the shoulder to a rounded elbow, and a forearm that runs into the articulated
/// hand and narrows to its wrist, so the hand sits firmly on the end of the arm. The elbow is solved each
/// frame from the shoulder to the hand's real wrist, choosing the bend that keeps the forearm in line with
/// the hand. Runs after the avatar has placed the body.
/// </summary>
[DefaultExecutionOrder(150)]
internal sealed class LivingRoomArms : MonoBehaviour
{
    // Arm thickness (metres). The forearm ends at the hand's wrist width and continues a little into the
    // hand, so no gap or edge shows where they meet.
    private const float ShoulderRadius = 0.055f;
    private const float UpperStartRadius = 0.052f;
    private const float UpperEndRadius = 0.044f;
    // The forearm narrows to a real wrist (about 5 cm across) so it does not bulge past the hand.
    private const float ElbowRadius = 0.039f;
    private const float ForearmStartRadius = 0.035f;
    // Until the hand model's wrist has been measured, the forearm ends in a typical flat wrist shape (wide
    // across, thin from palm to back of hand); afterwards it ends in the model's own measured cross-section.
    private const float WristHalfWidth = 0.024f;
    private const float WristHalfThickness = 0.014f;
    private const float IntoHand = 0.0075f;
    private static readonly Color Sleeve = new(0.36f, 0.07f, 0.09f);

    private sealed class Side
    {
        public Transform shoulder;
        public float upper;
        public float lower;
        public Transform upperArm;
        public Transform forearm;
        public Transform shoulderBall;
        public Transform elbowBall;
        public GameObject root;
        // The forearm is rebuilt once to the hand model's measured wrist (see LivingRoomHands.TryGetWristSection).
        public Mesh measuredMesh;
        public Vector3[] profile, profileNormals, vertices, normals;
        public bool measured;
        public Vector3 wristCentre;
        public Vector3 elbowPole;
        public Transform trackedWrist;
        public Vector3 localEnd;
        public Quaternion localFrame, lastFrame;
        public Vector3 lastEnd;
    }

    private HandshakePlayerAvatar avatar;
    private LivingRoomHands hands;
    private readonly Side[] sides = new Side[2];
    private Material sleeveMaterial;
    private Mesh upperMesh;
    private Mesh forearmMesh;

    /// <summary>Replaces the avatar's arms with these; returns null if the avatar has no usable arms.</summary>
    internal static LivingRoomArms Create(HandshakePlayerAvatar avatar, LivingRoomHands hands)
    {
        if (avatar == null || hands == null)
            return null;
        // The avatar may build its body after this; the arms take over as soon as it has.
        var arms = new GameObject("Player Arms").AddComponent<LivingRoomArms>();
        arms.avatar = avatar;
        arms.hands = hands;
        return arms;
    }

    private bool built;

    private bool Build()
    {
        if (avatar.Body == null || !avatar.TryGetArm(0, out _, out _, out _) || !avatar.TryGetArm(1, out _, out _, out _))
            return false;
        sleeveMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Player Sleeve", color = Sleeve };
        sleeveMaterial.SetFloat("_Smoothness", 0.2f);
        upperMesh = TaperedTube("Upper Arm", UpperStartRadius, UpperEndRadius, UpperEndRadius);
        forearmMesh = TaperedTube("Forearm", ForearmStartRadius, WristHalfWidth, WristHalfThickness, true);
        for (int i = 0; i < 2; i++)
        {
            if (!avatar.TryGetArm(i, out Transform shoulder, out float upper, out float lower))
                return false;
            var side = new Side { shoulder = shoulder, upper = upper, lower = lower };
            side.root = new GameObject(i == 0 ? "Left Arm" : "Right Arm");
            side.root.transform.SetParent(transform, false);
            side.upperArm = Part(side.root.transform, "Upper Arm", upperMesh, sleeveMaterial);
            side.measuredMesh = Instantiate(forearmMesh);
            side.measuredMesh.MarkDynamic();
            side.profile = forearmMesh.vertices;
            side.profileNormals = forearmMesh.normals;
            side.vertices = new Vector3[side.profile.Length];
            side.normals = new Vector3[side.profile.Length];
            side.forearm = Part(side.root.transform, "Forearm", side.measuredMesh, hands.Skin);
            side.shoulderBall = Ball(side.root.transform, "Shoulder", ShoulderRadius, sleeveMaterial);
            side.elbowBall = Ball(side.root.transform, "Elbow", ElbowRadius, hands.Skin);
            sides[i] = side;
        }
        avatar.ExternalArms = true;
        return true;
    }

    private void LateUpdate()
    {
        if (avatar == null || hands == null)
            return;
        if (!built && !(built = Build()))
            return;
        Transform body = avatar.Body;
        if (body == null)
            return;
        for (int i = 0; i < 2; i++)
            Pose(sides[i], i, body);
    }

    private void OnEnable() => Application.onBeforeRender += FollowTrackedWrists;
    private void OnDisable() => Application.onBeforeRender -= FollowTrackedWrists;

    // XR can move the controller again after LateUpdate. Keep the elbow in place and
    // take the final wrist position and roll from the same transform as the rendered hand.
    [BeforeRenderOrder(1000)]
    private void FollowTrackedWrists()
    {
        foreach (Side side in sides)
        {
            if (side?.trackedWrist == null || !side.trackedWrist.gameObject.activeInHierarchy)
                continue;
            Vector3 end = side.trackedWrist.TransformPoint(side.localEnd);
            Quaternion frame = side.trackedWrist.rotation * side.localFrame;
            if (end == side.lastEnd && frame == side.lastFrame)
                continue;
            BendForearm(side, side.elbowBall.position, end, frame * Vector3.forward, frame * Vector3.up);
            side.lastEnd = end;
            side.lastFrame = frame;
        }
    }

    private void Pose(Side side, int index, Transform body)
    {
        Vector3 shoulder = side.shoulder.position;
        float sideSign = index == 0 ? -1f : 1f;
        bool hasHand = hands.TryGetWristFrame(index, out Transform wrist, out Transform knuckle, out Transform thumb)
            && wrist.gameObject.activeInHierarchy;
        Quaternion sectionFrame = Quaternion.identity;
        if (hasHand && hands.TryGetWristSection(index, out Vector3 section, out float halfAcross,
            out float halfThick, out sectionFrame, out Vector2[] outline))
        {
            side.wristCentre = section;
            if (!side.measured)
            {
                float start = Mathf.Max(ForearmStartRadius, Mathf.Max(halfAcross, halfThick) * 1.15f);
                Mesh profile = TaperedTube("Wrist profile", start, halfAcross, halfThick, true);
                side.profile = profile.vertices;
                int rim = side.profile.Length - outline.Length;
                for (int i = 0; i < side.profile.Length; i++)
                {
                    int j = i % outline.Length;
                    Vector2 delta = outline[j] - (Vector2)side.profile[rim + j];
                    side.profile[i] += (Vector3)delta * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, side.profile[i].z));
                }
                profile.vertices = side.profile;
                profile.RecalculateNormals();
                side.profileNormals = profile.normals;
                // The duplicated first and last vertices of each ring share one normal.
                for (int i = 0; i < side.profileNormals.Length; i += outline.Length)
                {
                    int last = i + outline.Length - 1;
                    side.profileNormals[i] = side.profileNormals[last] = (side.profileNormals[i] + side.profileNormals[last]).normalized;
                }
                Destroy(profile);
                side.measured = true;
            }
        }

        // Where the forearm ends: just inside the hand, along the hand's own direction. With no tracked hand
        // the arm hangs relaxed at the side.
        Vector3 handForward = hasHand ? (knuckle.position - wrist.position).normalized : -body.up;
        if (hasHand && side.measured)
            handForward = sectionFrame * Vector3.forward;
        Vector3 wristPoint = hasHand ? (side.measured ? side.wristCentre : wrist.position)
            : shoulder - body.up * (side.upper + side.lower) * 0.97f + body.forward * 0.05f + body.right * sideSign * 0.04f;

        Vector3 reach = wristPoint - shoulder;
        float distance = reach.magnitude;
        Vector3 direction = distance > 1e-5f ? reach / distance : -body.up;
        // Stretch a little rather than let the hand come away from the arm.
        float full = side.upper + side.lower;
        float stretch = Mathf.Max(1f, distance / (full * 0.999f));
        float upper = side.upper * stretch;
        float lower = side.lower * stretch;
        float solved = Mathf.Clamp(distance, Mathf.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
        float along = (upper * upper - lower * lower + solved * solved) / (2f * solved);
        float bend = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));

        // Keep the elbow on the body's side. Wrist rotation only nudges the bend plane.
        Vector3 outward = body.right * sideSign;
        Vector3 restPole = Vector3.ProjectOnPlane(outward * 0.65f - body.up - body.forward * 0.25f, direction);
        Vector3 previous = Vector3.ProjectOnPlane(side.elbowPole, direction);
        if (restPole.sqrMagnitude < 0.015f)
            restPole = previous.sqrMagnitude > 0.01f ? previous : Vector3.ProjectOnPlane(body.forward, direction);
        Vector3 pole = restPole.normalized;
        if (hasHand)
            pole = (pole - 0.3f * Vector3.ProjectOnPlane(handForward, direction)).normalized;
        if (previous.sqrMagnitude > 0.01f)
        {
            float turn = Vector3.SignedAngle(previous, pole, direction);
            float maxTurn = 300f * Time.deltaTime;
            pole = Quaternion.AngleAxis(Mathf.Clamp(turn, -maxTurn, maxTurn), direction) * previous.normalized;
        }
        side.elbowPole = pole;
        Vector3 elbowPoint = shoulder + direction * along + pole * bend;
        Vector3 forearmEnd = wristPoint
            + (hasHand ? handForward * IntoHand : Vector3.zero);

        Place(side.upperArm, shoulder, elbowPoint, pole);
        // Turn the forearm so its flat wrist end lines up with the hand: thin axis = palm-to-back direction.
        Vector3 backOfHand = pole;
        if (hasHand && side.measured)
            backOfHand = sectionFrame * Vector3.up;
        else if (hasHand)
        {
            Vector3 acrossHand = Vector3.ProjectOnPlane(thumb.position - wrist.position, handForward);
            Vector3 normal = Vector3.Cross(handForward, acrossHand);
            if (normal.sqrMagnitude > 1e-8f)
                backOfHand = normal.normalized;
        }
        BendForearm(side, elbowPoint, forearmEnd, hasHand ? handForward : (forearmEnd - elbowPoint).normalized, backOfHand);
        side.trackedWrist = hasHand ? wrist : null;
        if (hasHand)
        {
            side.lastEnd = forearmEnd;
            side.lastFrame = Quaternion.LookRotation(handForward, backOfHand);
            side.localEnd = wrist.InverseTransformPoint(forearmEnd);
            side.localFrame = Quaternion.Inverse(wrist.rotation) * side.lastFrame;
        }
        side.shoulderBall.position = shoulder;
        side.elbowBall.position = elbowPoint;

    }

    // Keep the elbow end straight and curve the last few centimetres into the wrist.
    // Each elliptical ring lies perpendicular to the curve, including the ring inside the hand.
    private static void BendForearm(Side side, Vector3 elbow, Vector3 end, Vector3 wristForward, Vector3 wristUp)
    {
        Vector3 span = end - elbow;
        float length = span.magnitude;
        if (length < 0.001f || wristForward.sqrMagnitude < 0.5f)
            return;
        Vector3 axis = span / length;
        float bendLength = Mathf.Min(0.09f, length * 0.5f);
        Vector3 turn = wristForward - axis;
        Quaternion wristFrame = Quaternion.LookRotation(wristForward, wristUp);
        side.forearm.SetPositionAndRotation(elbow, Quaternion.identity);
        const int ringSize = TubeSides + 1;
        for (int ring = 0; ring < side.vertices.Length; ring += ringSize)
        {
            float distance = length * side.profile[ring].z;
            float t = Mathf.Clamp01((distance - length + bendLength) / bendLength);
            Vector3 centre = axis * distance + turn * (bendLength * t * t * (t - 1f));
            Vector3 tangent = (axis + turn * (t * (3f * t - 2f))).normalized;
            Quaternion frame = Quaternion.FromToRotation(wristForward, tangent) * wristFrame;
            for (int i = ring; i < ring + ringSize; i++)
            {
                Vector3 section = side.profile[i];
                side.vertices[i] = centre + frame * new Vector3(section.x, section.y, 0f);
                side.normals[i] = frame * side.profileNormals[i];
            }
        }
        side.measuredMesh.vertices = side.vertices;
        side.measuredMesh.normals = side.normals;
        side.measuredMesh.RecalculateBounds();
    }

    /// <summary>Stretches a unit tube (along +Z) from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static void Place(Transform tube, Vector3 from, Vector3 to, Vector3 up)
    {
        Vector3 span = to - from;
        float length = span.magnitude;
        if (length < 1e-4f)
        {
            tube.localScale = new Vector3(1f, 1f, 1e-4f);
            return;
        }
        tube.SetPositionAndRotation(from, Quaternion.LookRotation(span / length, up));
        tube.localScale = new Vector3(1f, 1f, length);
    }

    private static Transform Part(Transform parent, string name, Mesh mesh, Material material)
    {
        var part = new GameObject(name);
        part.transform.SetParent(parent, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return part.transform;
    }

    private static Transform Ball(Transform parent, string name, float radius, Material material)
    {
        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = name;
        Destroy(ball.GetComponent<Collider>());
        ball.transform.SetParent(parent, false);
        ball.transform.localScale = Vector3.one * radius * 2f;
        var renderer = ball.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ball.transform;
    }

    /// <summary>
    /// A smooth open tube one unit long along +Z: round with radius <paramref name="r0"/> at z=0, easing into an
    /// oval <paramref name="r1x"/> wide (local X) by <paramref name="r1y"/> thick (local Y) at z=1.
    /// </summary>
    internal const int TubeSides = 20;

    private static Mesh TaperedTube(string name, float r0, float r1x, float r1y, bool wrist = false)
    {
        const int sides = TubeSides;
        int rings = wrist ? 13 : 10;
        var vertices = new Vector3[(sides + 1) * (rings + 1)];
        var normals = new Vector3[vertices.Length];
        var triangles = new int[sides * rings * 6];
        int v = 0;
        for (int r = 0; r <= rings; r++)
        {
            // Keep the extra forearm rings at the wrist where the surface bends into the hand.
            float t = wrist && r > 7 ? 0.7f + (r - 7) * 0.05f : r * 0.1f;
            // Slightly rounded profile, fuller in the middle like a muscle; the flattening eases in smoothly
            // toward the far end.
            float swell = 1f + 0.06f * Mathf.Sin(t * Mathf.PI);
            float ease = t * t * (3f - 2f * t);
            float rx = Mathf.Lerp(r0, r1x, ease) * swell;
            float ry = Mathf.Lerp(r0, r1y, ease) * swell;
            for (int s = 0; s <= sides; s++, v++)
            {
                float angle = s * Mathf.PI * 2f / sides;
                float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                vertices[v] = new Vector3(cos * rx, sin * ry, t);
                normals[v] = new Vector3(cos / Mathf.Max(rx, 1e-5f), sin / Mathf.Max(ry, 1e-5f), 0f).normalized;
            }
        }
        int k = 0;
        for (int r = 0; r < rings; r++)
        for (int s = 0; s < sides; s++)
        {
            int a = r * (sides + 1) + s;
            int b = a + sides + 1;
            triangles[k++] = a;
            triangles[k++] = a + 1;
            triangles[k++] = b;
            triangles[k++] = a + 1;
            triangles[k++] = b + 1;
            triangles[k++] = b;
        }
        var mesh = new Mesh { name = name, vertices = vertices, normals = normals, triangles = triangles };
        // The tube is stretched along Z every frame; keep it from being culled when long.
        mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.5f), new Vector3(0.2f, 0.2f, 1.2f));
        return mesh;
    }

    private void OnDestroy()
    {
        if (avatar != null)
            avatar.ExternalArms = false;
        if (sleeveMaterial != null)
            Destroy(sleeveMaterial);
        if (upperMesh != null)
            Destroy(upperMesh);
        if (forearmMesh != null)
            Destroy(forearmMesh);
        foreach (Side side in sides)
        {
            if (side?.measuredMesh != null)
                Destroy(side.measuredMesh);
        }
    }
}
