using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

internal sealed class LivingRoomGuests
{
    private static readonly Vector3[] RiggedSpots =
    {
        new Vector3(-2.95f, 0f, -0.59f),
        new Vector3(-2.58f, 0f, -0.76f),
        new Vector3(-2.88f, 0f, 1.45f),
        new Vector3(-2.51f, 0f, 1.72f),
        new Vector3(-0.47f, 0f, -0.31f),
        new Vector3(-3.13f, 0f, 0.13f),
        new Vector3(-3.13f, 0f, 0.93f),
        new Vector3(-0.65f, 0f, 1.98f)
    };

    private static readonly Vector3[] CrowdSpots =
    {
        new Vector3(-1.48f, 0f, 1.94f),
        new Vector3(-0.43f, 0f, 1.45f),
        new Vector3(-1.66f, 0f, -0.63f)
    };

    private static readonly string[][] CrowdPieces =
    {
        new[] { "mesh611322402", "mesh1317379966", "mesh196049092" },
        new[] { "mesh2088876365", "mesh1208982426", "mesh1738346738", "mesh203651746" },
        new[] { "mesh938549224", "mesh1213976047", "mesh2058805562", "mesh421297011" }
    };

    private readonly struct Guest
    {
        public readonly Transform body;
        public readonly Transform head;
        public readonly Transform upperArm;
        public readonly Transform lowerArm;
        public readonly Transform hand;
        public readonly Quaternion facing;
        public readonly float phase;
        public readonly bool dances;
        public readonly bool greets;

        public readonly Vector3 spot;
        public readonly Animator animator;
        public readonly Transform leftArm;
        public readonly Transform leftForearm;
        public readonly Transform leftHand;
        public readonly Transform leftThigh;
        public readonly Transform rightThigh;
        public readonly Transform leftShin;
        public readonly Transform rightShin;
        public readonly Transform leftAnkle;
        public readonly Transform rightAnkle;
        public readonly int danceStyle;

        public Guest(Transform body, int index, bool dances, bool greets)
        {
            this.body = body;
            facing = body.rotation;
            phase = index * 1.73f;
            danceStyle = index % 3;
            this.dances = dances;
            this.greets = greets;

            spot = body.localPosition;
            animator = body.GetComponentInChildren<Animator>();
            leftArm = leftForearm = leftHand = leftThigh = rightThigh = leftShin = rightShin = null;
            leftAnkle = rightAnkle = null;
            head = null;
            upperArm = null;
            lowerArm = null;
            hand = null;
            if (!greets && !dances)
                return;

            if (animator != null && animator.isHuman)
            {
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                upperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                lowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                return;
            }
            foreach (Transform bone in body.GetComponentsInChildren<Transform>())
            {
                switch (bone.name)
                {
                    case "Head": head = bone; break;
                    case "UpperArm.R": upperArm = bone; break;
                    case "LowerArm.R": lowerArm = bone; break;
                    case "MiddleHand.R": hand = bone; break;
                    case "UpperArm.L": leftArm = bone; break;
                    case "LowerArm.L": leftForearm = bone; break;
                    case "MiddleHand.L": leftHand = bone; break;
                    case "UpperLeg.L": leftThigh = bone; break;
                    case "UpperLeg.R": rightThigh = bone; break;
                    case "LowerLeg.L": leftShin = bone; break;
                    case "LowerLeg.R": rightShin = bone; break;
                    case "LowerLeg.L_end": leftAnkle = bone; break;
                    case "LowerLeg.R_end": rightAnkle = bone; break;
                }
            }
        }
    }

    private readonly LivingRoomMixamo cast;
    private readonly Dictionary<Transform, PartyMotion> performances = new();
    private readonly Dictionary<Transform, PartyFooting> footing = new();
    private float partyTime;
    private readonly List<Guest> guests = new List<Guest>();
    private readonly List<Vector3> occupied = new();
    private readonly Dictionary<Transform, Vector3> yieldedSpots = new();
    private readonly Dictionary<Transform, Vector3> stepTargets = new();
    private readonly Transform seatedGuests;
    private Vector3? previousPlayer;
    internal Vector3? PlayerAhead { get; private set; }
    private readonly Dictionary<Transform, Wanderer> walkers = new();
    private readonly NavMeshData navigation;
    private NavMeshDataInstance navigationInstance;
    private readonly List<(Transform bone, Quaternion rotation)> animatedBones = new();
    private readonly Transform group;
    private readonly bool ownsGroup;
    private readonly Transform room;
    private readonly Transform booth;
    private readonly List<GameObject> unplacedGuests = new();
    private readonly Vector3 boothFront;
    private readonly float boothHalfWidth;
    private float greetingTime = 10f;
    private float danceTime;
    private float danceEnergy;
    private float entryDelay = 0.65f;
    private bool greeted;
    private readonly GameObject playerBlocker;
    // The route from the front door to the DJ booth; guests stand and wander away from it.
    private readonly List<Vector3> playerRoute = new();
    private const float RouteClearance = 0.85f;
    // Guests keep this far (metres, flat) from the middle of the DJ deck so the booth stays clear.
    private const float BoothClearance = 1.6f;
    // Body radius used for steering; wide enough that two guests never pass through each other.
    private const float BodyRadius = 0.26f;
    // Natural indoor walking pace, and the speed the walk clip was authored for.
    private const float WalkSpeed = 0.95f;
    private const float WalkClipSpeed = 1.15f;

    public LivingRoomGuests(Transform room, Transform booth, GameObject[] models,
        RuntimeAnimatorController idleController, GameObject crowdModel, LivingRoomMixamo cast, bool authoring = false)
    {
        this.room = room;
        seatedGuests = room.Find("Couch Guests");
        this.booth = booth;
        this.cast = cast;
        group = room.Find("Living Room Guests");
        ownsGroup = group == null;
        if (ownsGroup)
        {
            group = new GameObject("Living Room Guests").transform;
            group.SetParent(room, false);
        }
        if (!authoring)
            navigation = BuildRoomNavMesh(room.lossyScale.x);
        if (navigation != null)
            navigationInstance = NavMesh.AddNavMeshData(navigation, room.position, room.rotation);
        if (!authoring)
        {
            Bounds deck = booth.GetComponent<MeshFilter>().sharedMesh.bounds;
            boothFront = booth.right * (deck.center.x <= 0f ? 1f : -1f);
            boothHalfWidth = deck.extents.z * Mathf.Abs(booth.lossyScale.z) + 0.55f;
            BuildPlayerRoute();
        }
        if (models != null && models.Length > 0)
        {
            Animator referenceAnimator = models[0] != null ? models[0].GetComponentInChildren<Animator>() : null;
            for (int i = 0; i < RiggedSpots.Length + (cast.Models != null ? CrowdSpots.Length : 0); i++)
            {
                GameObject source = models[i % models.Length];
                if (source == null)
                    continue;

                Transform guest = ownsGroup
                    ? CreateAnchor(i < RiggedSpots.Length ? RiggedSpots[i] : CrowdSpots[i - RiggedSpots.Length], i)
                    : group.Find("Party Guest " + (i + 1));
                if (guest == null || (!ownsGroup && guest.childCount == 0))
                    continue;

                GameObject model;
                if (ownsGroup)
                {
                    model = InstantiateGuestModel(source, guest, authoring);
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;
                    FitModel(model.transform, (1.74f + (i % 3) * 0.035f) / room.lossyScale.y);
                }
                else
                {
                    model = guest.GetChild(0).gameObject;
                }
                Animator animator = model.GetComponentInChildren<Animator>();
                if (animator == null)
                    animator = model.AddComponent<Animator>();
                if (animator.avatar == null && referenceAnimator != null)
                    animator.avatar = referenceAnimator.avatar;
                animator.runtimeAnimatorController = idleController;
                animator.applyRootMotion = false;
                if (authoring)
                    continue;

                if (!PlaceGuest(guest))
                    continue;
                var partyGuest = new Guest(guest, i, i == 1 || i == 2 || i == 3 || i == 4
                    || i == 5 || i == 6 || i == 7, i == 0 || i == 2);
                guests.Add(partyGuest);
                if (cast.Models != null)
                {
                    performances.Add(guest, new PartyMotion(animator));
                    footing.Add(guest, new PartyFooting(model.transform, animator));
                }
                if (navigationInstance.valid && partyGuest.animator != null &&
                    (i == 1 || i == 3 || i == 6 || i == 7))
                    AddWalker(partyGuest, i);
                if (!walkers.ContainsKey(guest))
                    AddObstacle(guest.gameObject, BodyRadius);
            }
        }
        if (navigationInstance.valid && !authoring)
        {
            // Walkers steer around the player instead of walking into them.
            playerBlocker = new GameObject("Player Navigation Blocker");
            AddObstacle(playerBlocker, 0.45f);
        }

        if (crowdModel != null && cast.Models == null && ownsGroup && !authoring)
            AddCrowd(crowdModel);
    }

    // The player's eye height is fixed at 1.65 m, which suits a body about 1.76 m tall.
    private const float PlayerBodyHeight = 1.76f;
    // Head-to-hips plus hips-to-ankle bone length is about 87% of standing height for these rigs.
    private const float BoneChainShare = 0.87f;

    /// <summary>
    /// Scales every humanoid NPC in the room (standing and seated guests) so a typical one
    /// matches the player's height, keeping the small differences between characters.
    /// </summary>
    internal static void MatchPlayerHeight(Transform room)
    {
        var npcs = new List<(Transform model, Transform pivot, float size)>();
        Collect(room.Find("Living Room Guests"), false, npcs);
        Collect(room.Find("Couch Guests"), true, npcs);
        if (npcs.Count == 0)
            return;

        var sizes = new List<float>();
        foreach (var npc in npcs)
            sizes.Add(npc.size);
        sizes.Sort();
        float factor = PlayerBodyHeight * BoneChainShare / sizes[sizes.Count / 2];
        if (Mathf.Abs(factor - 1f) < 0.02f)
            return;
        foreach (var npc in npcs)
        {
            // Grow around the feet (or hips when seated) so nobody sinks into the floor or couch.
            Vector3 fixedPoint = npc.pivot.position;
            npc.model.localScale *= factor;
            npc.model.position += fixedPoint - npc.pivot.position;
        }
    }

    private static void Collect(Transform group, bool seated, List<(Transform, Transform, float)> npcs)
    {
        if (group == null)
            return;
        foreach (Transform anchor in group)
            Measure(anchor, seated, npcs);
    }

    private static void Measure(Transform anchor, bool seated, List<(Transform, Transform, float)> npcs)
    {
        if (anchor.childCount == 0)
            return;
        Transform model = anchor.GetChild(0);
        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (hips == null || head == null || left == null || right == null)
            return;
        // Bone lengths stay the same whether a rig stands, sits or dances.
        float size = Chain(head, hips) + (Chain(left, hips) + Chain(right, hips)) * 0.5f;
        if (size > 0.1f)
            npcs.Add((model, seated ? hips : left.position.y < right.position.y ? left : right, size));
    }

    private static float Chain(Transform bone, Transform ancestor)
    {
        float length = 0f;
        while (bone != null && bone != ancestor && bone.parent != null)
        {
            length += Vector3.Distance(bone.position, bone.parent.position);
            bone = bone.parent;
        }
        return bone == ancestor ? length : 0f;
    }

    internal static GameObject InstantiateGuestModel(GameObject source, Transform parent, bool authoring)
    {
#if UNITY_EDITOR
        if (authoring)
            return (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(source, parent);
#endif
        return Object.Instantiate(source, parent, false);
    }

    private static NavMeshData BuildRoomNavMesh(float roomScale)
    {
        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 0.12f;
        settings.agentHeight = 1.30f;
        settings.agentClimb = 0.12f;
        settings.minRegionArea = 0.08f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 0.035f;
        // Leave room for a turned shoulder and an extended arm, beyond the baked agent radius.
        float wallInset = 0.70f / roomScale;
        var sources = new List<NavMeshBuildSource>
        {
            new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                transform = Matrix4x4.Translate(new Vector3(-1.365f, -0.525f, 0.59f)),
                size = new Vector3(4.03f - 2f * wallInset, 0.10f, 3.68f - 2f * wallInset),
                area = 0
            }
        };
        // Bound the usable floor and mark the furniture footprints as non-walkable.
        AddFootprint(sources, -1.03f, -1.03f, 0.23f, 0.85f); // inward-open door and hinge
        AddFootprint(sources, -1.87f, 0.72f, 0.80f, 1.86f); // DJ table and speakers
        AddFootprint(sources, -1.06f, 0.60f, 0.54f, 1.30f); // couch
        AddFootprint(sources, -1.065f, 1.52f, 0.74f, 0.76f); // full lampshade plus arm clearance
        AddFootprint(sources, 0.33f, 0.65f, 0.54f, 1.0f); // TV console
        AddFootprint(sources, 0.21f, -0.29f, 0.86f, 0.73f); // speaker cluster
        AddFootprint(sources, 0.25f, 1.88f, 0.86f, 0.90f); // speaker cluster and cabinet

        settings.agentRadius *= roomScale;
        settings.agentHeight *= roomScale;
        settings.agentClimb *= roomScale;
        for (int i = 0; i < sources.Count; i++)
        {
            NavMeshBuildSource source = sources[i];
            source.transform = Matrix4x4.Translate((Vector3)source.transform.GetColumn(3) * roomScale);
            source.size *= roomScale;
            sources[i] = source;
        }

        return NavMeshBuilder.BuildNavMeshData(settings, sources,
            new Bounds(new Vector3(-1.365f, 0.10f, 0.59f) * roomScale,
                new Vector3(4.25f, 1.8f, 3.90f) * roomScale),
            Vector3.zero, Quaternion.identity);
    }

    private static void AddFootprint(List<NavMeshBuildSource> sources, float x, float z, float width, float depth)
    {
        sources.Add(new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.ModifierBox,
            transform = Matrix4x4.Translate(new Vector3(x, -0.45f, z)),
            size = new Vector3(width, 0.40f, depth),
            area = 1
        });
    }

    private void BuildPlayerRoute()
    {
        Vector3 stand = LivingRoomDJChallenge.StandSpot ?? (booth.position + boothFront * 0.85f);
        Vector3 door = room.TransformPoint(new Vector3(-1.4255f, -0.475f, -1.0f));
        var path = new NavMeshPath();
        if (NavMesh.SamplePosition(door, out NavMeshHit from, 0.8f, NavMesh.AllAreas)
            && NavMesh.SamplePosition(stand, out NavMeshHit to, 0.8f, NavMesh.AllAreas)
            && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete && path.corners.Length >= 2)
        {
            playerRoute.Add(door);
            playerRoute.AddRange(path.corners);
            playerRoute.Add(stand);
        }
        else
            playerRoute.AddRange(new[] { door, stand });
    }

    private float DistanceToRoute(Vector3 point)
    {
        float best = float.MaxValue;
        for (int i = 1; i < playerRoute.Count; i++)
        {
            Vector3 a = playerRoute[i - 1], b = playerRoute[i];
            a.y = b.y = point.y;
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
            best = Mathf.Min(best, Vector3.Distance(point, a + ab * t));
        }
        return best;
    }

    private bool PlaceGuest(Transform guest)
    {
        Vector3 original = guest.position;
        bool TryPlace(Vector3 candidate)
        {
            if (!navigationInstance.valid ||
                !NavMesh.SamplePosition(candidate, out NavMeshHit floor, 0.25f, NavMesh.AllAreas) ||
                InTheWay(floor.position))
                return false;
            foreach (Guest placed in guests)
                if (Vector3.ProjectOnPlane(placed.body.position - floor.position, Vector3.up).magnitude < BodyRadius * 2.4f)
                    return false;
            if (seatedGuests != null)
                foreach (Transform seat in seatedGuests)
                    if (Vector3.ProjectOnPlane(seat.position - floor.position, Vector3.up).magnitude < BodyRadius * 2.4f)
                        return false;
            guest.position = new Vector3(floor.position.x, original.y, floor.position.z);
            return true;
        }

        if (TryPlace(original))
            return true;
        for (float z = -1.25f; z <= 2.43f; z += 0.18f)
            for (float x = -3.38f; x <= 0.65f; x += 0.18f)
                if (TryPlace(room.TransformPoint(new Vector3(x, -0.475f, z))))
                    return true;

        // The remaining floor cannot accommodate this guest without blocking the player.
        guest.gameObject.SetActive(false);
        unplacedGuests.Add(guest.gameObject);
        return false;
    }

    private bool InTheWay(Vector3 position) =>
        (playerRoute.Count >= 2 && DistanceToRoute(position) < RouteClearance) || NearBooth(position);

    private bool NearBooth(Vector3 position)
    {
        Vector3 offset = position - booth.position;
        offset.y = 0f;
        return offset.sqrMagnitude < BoothClearance * BoothClearance ||
            (Vector3.Dot(offset, boothFront) >= 0f && Mathf.Abs(Vector3.Dot(offset, booth.forward)) < boothHalfWidth);
    }

    private static void AddObstacle(GameObject target, float radius)
    {
        var obstacle = target.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Capsule;
        obstacle.radius = radius / Mathf.Max(target.transform.lossyScale.x, 1e-4f);
        obstacle.height = 1.7f / Mathf.Max(target.transform.lossyScale.y, 1e-4f);
        obstacle.center = Vector3.up * obstacle.height * 0.5f;
        obstacle.carving = false;
    }

    private void AddWalker(Guest guest, int index)
    {
        if (!NavMesh.SamplePosition(guest.body.position, out NavMeshHit home, 0.27f, NavMesh.AllAreas))
            return;

        Vector3[] localStops = index switch
        {
            1 => new[] { new Vector3(-2.53f, -0.475f, 0.47f), new Vector3(-2.96f, -0.475f, -0.17f) },
            3 => new[] { new Vector3(-2.60f, -0.475f, 0.91f), new Vector3(-2.90f, -0.475f, 1.84f) },
            6 => new[] { new Vector3(-3.04f, -0.475f, 1.50f), new Vector3(-2.77f, -0.475f, 0.18f) },
            _ => new[] { new Vector3(-0.55f, -0.475f, 1.30f), new Vector3(-0.44f, -0.475f, 0.38f) }
        };
        var stops = new List<Vector3> { home.position };
        var path = new NavMeshPath();
        var hangouts = new List<Vector3>(localStops)
        {
            new Vector3(-1.40f, -0.475f, 0.58f),
            new Vector3(-1.10f, -0.475f, 1.75f),
        };
        var random = new System.Random(31 + index * 17);
        for (int extra = 0; extra < 4; extra++)
            hangouts.Add(new Vector3(-3.2f + (float)random.NextDouble() * 3.7f, -0.475f,
                -1.0f + (float)random.NextDouble() * 3.3f));
        foreach (Vector3 localStop in hangouts)
        {
            if (NavMesh.SamplePosition(room.TransformPoint(localStop), out NavMeshHit stop, 0.23f, NavMesh.AllAreas)
                && !InTheWay(stop.position)
                && NavMesh.CalculatePath(home.position, stop.position, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete && PathIsClear(path))
                stops.Add(stop.position);
        }

        if (stops.Count < 2)
            return;

        guest.body.position = home.position;
        var agent = guest.body.gameObject.AddComponent<NavMeshAgent>();
        agent.radius = BodyRadius / Mathf.Max(guest.body.lossyScale.x, 1e-4f);
        agent.height = 1.30f * room.lossyScale.y;
        agent.speed = WalkSpeed;
        agent.acceleration = 3.5f;
        agent.stoppingDistance = 0.12f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        agent.avoidancePriority = 35 + index * 4;
        agent.updatePosition = false;
        agent.updateRotation = false;
        if (!agent.isOnNavMesh)
        {
            Object.Destroy(agent);
            return;
        }
        walkers.Add(guest.body, new Wanderer(agent, guest.animator, stops, index));
    }

    private bool SegmentIsClear(Vector3 start, Vector3 end)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, end) / 0.1f));
        for (int i = 1; i <= steps; i++)
            if (InTheWay(Vector3.Lerp(start, end, (float)i / steps)))
                return false;
        return true;
    }

    private bool PathIsClear(NavMeshPath path)
    {
        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
            if (!SegmentIsClear(corners[i - 1], corners[i]))
                return false;
        return true;
    }

    // Guests never walk closer than this to the player (metres).
    internal const float PlayerBuffer = 0.95f;

    internal bool CanStep(Transform mover, Vector3 end)
    {
        if (!SegmentIsClear(mover.position, end))
            return false;
        bool Blocks(Transform other) => other != null && other != mover &&
            EntersSpace(mover.position, end, other.position, 2f * BodyRadius);
        foreach (Guest other in guests)
            if (Blocks(other.body))
                return false;
        if (seatedGuests != null)
            for (int i = 0; i < seatedGuests.childCount; i++)
                if (Blocks(seatedGuests.GetChild(i)))
                    return false;
        return true;
    }

    // Commit to one landing spot, even if the player's heading changes during the step.
    internal bool TryYield(Transform guest, Vector3 player, float dt, out Vector3 next)
    {
        Vector3 start = guest.position;
        next = start;
        if (dt <= 0f)
            return false;
        if (!stepTargets.TryGetValue(guest, out Vector3 target))
        {
            Vector3 travel = Vector3.ProjectOnPlane((PlayerAhead ?? player) - player, Vector3.up);
            Vector3 offset = Vector3.ProjectOnPlane(start - player, Vector3.up);
            float along = Mathf.Clamp01(Vector3.Dot(offset, travel) / Mathf.Max(travel.sqrMagnitude, 0.00001f));
            if ((offset - travel * along).sqrMagnitude >= PlayerBuffer * PlayerBuffer ||
                !NavMesh.SamplePosition(start, out NavMeshHit floor, 0.28f, NavMesh.AllAreas))
                return false;
            Vector3 side = travel.sqrMagnitude > 0.0004f ? Vector3.Cross(Vector3.up, travel).normalized : offset.normalized;
            if (side.sqrMagnitude < 0.5f)
                side = guest.right;
            if (Vector3.Dot(offset, side) < 0f)
                side = -side;
            bool found = false;
            foreach (float angle in StepAngles)
            {
                Vector3 direction = Quaternion.AngleAxis(angle, Vector3.up) * side;
                Vector3 candidate = floor.position + direction * 0.85f;
                if (NavMesh.Raycast(floor.position, candidate, out NavMeshHit edge, NavMesh.AllAreas))
                    candidate = edge.position - direction * 0.08f;
                Vector3 step = Vector3.ProjectOnPlane(candidate - floor.position, Vector3.up);
                if (Vector3.Dot(step, direction) < 0.34f || EntersPlayerSpace(start, start + step, player))
                    continue;
                bool crowded = false;
                foreach (Guest other in guests)
                {
                    if (other.body == guest)
                        continue;
                    Vector3 otherSpot = stepTargets.TryGetValue(other.body, out Vector3 landing) ? landing : other.body.position;
                    if (Vector3.ProjectOnPlane(otherSpot - candidate, Vector3.up).sqrMagnitude < 0.60f * 0.60f)
                    {
                        crowded = true;
                        break;
                    }
                }
                if (crowded || !CanStep(guest, start + step))
                    continue;
                target = start + step;
                stepTargets[guest] = target;
                found = true;
                break;
            }
            if (!found)
                return false;
        }
        next = Vector3.MoveTowards(start, target, WalkSpeed * dt);
        if (!CanStep(guest, next))
        {
            stepTargets.Remove(guest);
            next = start;
            return false;
        }
        if (next == target)
            stepTargets.Remove(guest);
        return next != start;
    }

    private static readonly float[] StepAngles = { 0f, 180f, 35f, -35f, 145f, -145f, 70f, -70f };

    internal static bool EntersPlayerSpace(Vector3 current, Vector3 next, Vector3 player, float clearance = PlayerBuffer) =>
        EntersSpace(current, next, player, clearance);

    private static bool EntersSpace(Vector3 current, Vector3 next, Vector3 player, float clearance)
    {
        Vector3 fromPlayer = Vector3.ProjectOnPlane(current - player, Vector3.up);
        Vector3 step = Vector3.ProjectOnPlane(next - current, Vector3.up);
        if (step.sqrMagnitude <= 0f)
            return false;

        // If the player approaches a guest, allow the guest to move farther away.
        if (fromPlayer.sqrMagnitude < clearance * clearance)
            return Vector3.Dot(fromPlayer, step) < 0f;

        float along = Mathf.Clamp01(-Vector3.Dot(fromPlayer, step) / step.sqrMagnitude);
        return (fromPlayer + step * along).sqrMagnitude < clearance * clearance;
    }

    private sealed class Wanderer
    {
        public NavMeshAgent Agent { get; }
        public bool IsWalking { get; private set; }
        public float Pace => Agent.velocity.magnitude;
        public Quaternion Facing { get; private set; }

        private readonly Animator animator;
        private readonly NavMeshPath path = new();
        private readonly List<Vector3> stops;
        private float pause;
        private float walkingTime;
        private int stop;
        private readonly int index;

        public Wanderer(NavMeshAgent agent, Animator animator, List<Vector3> stops, int index)
        {
            Agent = agent;
            this.animator = animator;
            this.stops = stops;
            this.index = index;
            Facing = agent.transform.rotation;
            pause = 1.6f + index * 0.39f;
        }

        public void YieldTo(Vector3 position)
        {
            if (IsWalking)
                Agent.ResetPath();
            IsWalking = false;
            Agent.nextPosition = position;
            pause = 0.8f;
        }

        public void Update(float elapsed, Vector3? player, List<Vector3> occupied, LivingRoomGuests crowd)
        {
            if (!Agent.isOnNavMesh)
                return;

            if (!crowd.CanStep(Agent.transform, Agent.nextPosition))
            {
                YieldTo(Agent.transform.position);
                if (animator.runtimeAnimatorController != null)
                    animator.SetFloat("Speed", 0f);
                return;
            }
            if (!IsWalking)
            {
                pause -= elapsed;
                if (pause > 0f)
                    return;

                int next = PickStop(player, occupied);
                if (next >= 0)
                    stop = next;
                IsWalking = next >= 0 && Agent.CalculatePath(stops[stop], path) &&
                    path.status == NavMeshPathStatus.PathComplete && crowd.PathIsClear(path) && Agent.SetPath(path);
                walkingTime = 0f;
                Facing = Agent.transform.rotation;
                if (!IsWalking)
                    pause = 2f;
                return;
            }

            if (player.HasValue && EntersPlayerSpace(Agent.transform.position, Agent.nextPosition, player.Value))
            {
                Agent.ResetPath();
                Agent.nextPosition = Agent.transform.position;
                IsWalking = false;
                if (animator.runtimeAnimatorController != null)
                    animator.SetFloat("Speed", 0f);
                // Blocked by the player: pause briefly, then head somewhere away from them.
                pause = 0.6f;
                return;
            }

            walkingTime += elapsed;
            Vector3 heading = Vector3.ProjectOnPlane(Agent.desiredVelocity, Vector3.up);
            if (heading.sqrMagnitude > 0.0025f)
                Facing = Quaternion.RotateTowards(Facing, Quaternion.LookRotation(heading), elapsed * 245f);
            Agent.transform.SetPositionAndRotation(Agent.nextPosition, Facing);
            if (animator.runtimeAnimatorController != null) animator.SetFloat("Speed", Agent.velocity.sqrMagnitude > 0.005f ? 1f : 0f);

            if (Agent.pathPending || (walkingTime < 10f && Agent.pathStatus == NavMeshPathStatus.PathComplete
                && Agent.remainingDistance > Agent.stoppingDistance))
                return;

            Agent.ResetPath();
            IsWalking = false;
            if (animator.runtimeAnimatorController != null) animator.SetFloat("Speed", 0f);
            pause = 3.5f + (index % 3) * 0.85f + Random.value * 3f;
        }

        /// <summary>Where this guest is heading, or standing if it is not walking.</summary>
        public Vector3 Claim => IsWalking && Agent.hasPath ? Agent.destination : Agent.transform.position;

        private int PickStop(Vector3? player, List<Vector3> occupied)
        {
            // Pick a different spot the player is not standing on, favouring spots far from the player.
            int best = -1;
            float bestScore = float.MinValue;
            for (int i = 0; i < stops.Count; i++)
            {
                if (i == stop && stops.Count > 1)
                    continue;
                // Never pick a spot another guest is standing on or already heading to.
                bool taken = false;
                foreach (Vector3 other in occupied)
                {
                    Vector3 gap = stops[i] - other;
                    gap.y = 0f;
                    if (gap.sqrMagnitude < BodyRadius * BodyRadius * 9f)
                    {
                        taken = true;
                        break;
                    }
                }
                if (taken)
                    continue;
                float score = Random.value;
                if (player.HasValue)
                {
                    Vector3 away = stops[i] - player.Value;
                    away.y = 0f;
                    if (away.sqrMagnitude < PlayerBuffer * PlayerBuffer)
                        continue;
                    score += Mathf.Min(away.magnitude, 3f) * 0.35f;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }
            return best;
        }
    }

    private Transform CreateAnchor(Vector3 position, int index)
    {
        var guest = new GameObject("Party Guest " + (index + 1)).transform;
        guest.SetParent(group, false);
        position.y = -0.475f;
        guest.localPosition = position;
        Vector3 groupCenter = new Vector3(index >= 4 ? -1.15f : -2.74f, position.y,
            position.z < 0f ? -0.35f : 1.22f);
        guest.localRotation = Quaternion.LookRotation(groupCenter - position);
        return guest;
    }

    private void AddCrowd(GameObject crowdModel)
    {
        GameObject source = Object.Instantiate(crowdModel, group, false);
        var pieces = new Dictionary<string, Transform>();
        foreach (MeshFilter piece in source.GetComponentsInChildren<MeshFilter>())
            pieces[piece.name] = piece.transform;

        for (int i = 0; i < CrowdPieces.Length; i++)
        {
            Transform guest = CreateAnchor(CrowdSpots[i], RiggedSpots.Length + i);
            var model = new GameObject("Crowd Figure").transform;
            model.SetParent(group, false);
            foreach (string piece in CrowdPieces[i])
            {
                if (pieces.TryGetValue(piece, out Transform part))
                    part.SetParent(model, true);
            }
            if (model.childCount != CrowdPieces[i].Length)
            {
                Object.Destroy(guest.gameObject);
                Object.Destroy(model.gameObject);
                continue;
            }

            model.SetParent(guest, false);
            model.localRotation = Quaternion.Euler(0f, -90f, 0f);
            FitModel(model, 1.30f + i * 0.045f);
            if (!PlaceGuest(guest))
                continue;
            guests.Add(new Guest(guest, i + RiggedSpots.Length, i != 1, false));
        }

        source.SetActive(false);
        Object.Destroy(source);
    }

    internal static void FitModel(Transform model, float height)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;

        Bounds bounds = LocalBounds(model.parent, renderers);
        model.localScale *= height / Mathf.Max(bounds.size.y, 0.01f);
        bounds = LocalBounds(model.parent, renderers);
        model.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }

    private static Bounds LocalBounds(Transform relativeTo, Renderer[] renderers)
    {
        Bounds result = new Bounds(relativeTo.InverseTransformPoint(renderers[0].bounds.center), Vector3.zero);
        foreach (Renderer renderer in renderers)
        {
            Bounds bounds = renderer.localBounds;
            if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
            {
                // Imported skinned bounds include animation padding, which lifts the soles off the floor.
                var posedMesh = new Mesh();
                skin.BakeMesh(posedMesh);
                if (posedMesh.vertexCount > 0)
                    bounds = posedMesh.bounds;
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    Object.DestroyImmediate(posedMesh);
                else
#endif
                    Object.Destroy(posedMesh);
            }
            for (int corner = 0; corner < 8; corner++)
            {
                var sign = new Vector3((corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                Vector3 cornerPoint = bounds.center + Vector3.Scale(bounds.extents, sign);
                result.Encapsulate(relativeTo.InverseTransformPoint(renderer.transform.TransformPoint(cornerPoint)));
            }
        }
        return result;
    }

    public void Update(float pulse, float hype, float elapsed)
    {
        foreach (var pose in animatedBones)
        {
            if (pose.bone != null)
                pose.bone.localRotation = pose.rotation;
        }
        animatedBones.Clear();

        Camera player = Camera.main;
        Vector3 playerPosition = player != null ? player.transform.position : room.position;
        Vector3 local = room.InverseTransformPoint(playerPosition);
        bool inside = player != null && local.x > -3.35f && local.x < 0.65f
            && local.z > -1.25f && local.z < 2.45f;
        PlayerAhead = inside ? playerPosition : null;
        if (inside && previousPlayer.HasValue && elapsed > 0f)
        {
            Vector3 delta = Vector3.ProjectOnPlane(playerPosition - previousPlayer.Value, Vector3.up);
            if (delta.magnitude < 0.4f)
                PlayerAhead += Vector3.ClampMagnitude(delta / elapsed * 0.3f, 0.55f);
        }
        previousPlayer = inside ? playerPosition : null;
        if (!inside)
        {
            stepTargets.Clear();
            greeted = false;
            entryDelay = 0.65f;
        }
        else if (!greeted)
        {
            entryDelay -= elapsed;
            if (entryDelay <= 0f)
            {
                greeted = true;
                greetingTime = 0f;
            }
        }

        if (playerBlocker != null)
        {
            Vector3 feet = playerPosition;
            feet.y = room.TransformPoint(new Vector3(0f, -0.475f, 0f)).y;
            playerBlocker.transform.position = feet;
            if (playerBlocker.activeSelf != inside)
                playerBlocker.SetActive(inside);
        }
        greetingTime += elapsed;
        partyTime += elapsed;
        danceEnergy = Mathf.Lerp(danceEnergy, pulse, 1f - Mathf.Exp(-elapsed * 2f));
        danceTime += elapsed * (4.6f + danceEnergy * 1.45f + hype * 2f);
        float attention = Mathf.SmoothStep(0f, 1f, greetingTime / 0.40f)
            * (1f - Mathf.SmoothStep(0f, 1f, (greetingTime - 3.15f) / 0.9f));
        foreach (Guest guest in guests)
        {
            Quaternion facing = SocialFacing(guest);
            Vector3 toBooth = Vector3.ProjectOnPlane(booth.position - guest.body.position, Vector3.up);
            if (toBooth.sqrMagnitude > 0.01f)
            {
                float focus = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, hype));
                facing = Quaternion.Slerp(facing, Quaternion.LookRotation(toBooth), focus);
            }
            if (guest.greets && attention > 0f)
            {
                Vector3 toward = Vector3.ProjectOnPlane(playerPosition - guest.body.position, Vector3.up);
                if (toward.sqrMagnitude > 0.015f)
                    facing = Quaternion.Slerp(facing, Quaternion.LookRotation(toward), attention);
            }

            if (inside && TryYield(guest.body, playerPosition, elapsed, out Vector3 step))
            {
                if (walkers.TryGetValue(guest.body, out Wanderer yieldingWalker))
                    yieldingWalker.YieldTo(step);
                Vector3 direction = step - guest.body.position;
                Quaternion turn = direction.sqrMagnitude > 0.000001f ? Quaternion.LookRotation(direction) : guest.body.rotation;
                guest.body.SetPositionAndRotation(step, Quaternion.RotateTowards(guest.body.rotation, turn, elapsed * 245f));
                Vector3 stand = guest.body.localPosition;
                stand.y = guest.spot.y;
                yieldedSpots[guest.body] = stand;
                if (performances.TryGetValue(guest.body, out PartyMotion stepping))
                {
                    stepping.Set(cast.Walk);
                    stepping.SetSpeed(WalkSpeed / WalkClipSpeed);
                    stepping.Update(elapsed);
                }
                continue;
            }
            Vector3 position = yieldedSpots.TryGetValue(guest.body, out Vector3 resting) ? resting : guest.spot;
            if (walkers.TryGetValue(guest.body, out Wanderer walker))
            {
                occupied.Clear();
                foreach (Guest other in guests)
                {
                    if (other.body == guest.body)
                        continue;
                    occupied.Add(walkers.TryGetValue(other.body, out Wanderer otherWalker)
                        ? otherWalker.Claim : other.body.position);
                }
                walker.Update(elapsed, inside ? playerPosition : null, occupied, this);
                position = group.InverseTransformPoint(walker.Agent.nextPosition);
                if (walker.IsWalking)
                {
                    if (performances.TryGetValue(guest.body, out PartyMotion walkMotion))
                    {
                        walkMotion.Set(cast.Walk);
                        // Match the stride to the guest's real speed so feet do not slide.
                        walkMotion.SetSpeed(Mathf.Clamp(walker.Pace / WalkClipSpeed, 0.45f, 1.25f));
                        walkMotion.Update(elapsed);
                    }
                    continue;
                }
            }

            if (performances.TryGetValue(guest.body, out PartyMotion partyMotion))
            {
                float cycle = (partyTime + guest.phase * 1.6f) / 9f;
                int turn = Mathf.FloorToInt(cycle);
                float danceShare = Mathf.Lerp(guest.dances ? 0.30f : 0.06f, 1f, hype);
                bool dancingNow = Mathf.Repeat(cycle, 1f) < danceShare;
                partyMotion.Set(dancingNow ? cast.Dance(turn + guest.danceStyle)
                    : cast.Talk(turn + guest.danceStyle), guest.phase * 0.13f);
                partyMotion.SetSpeed(dancingNow ? Mathf.Lerp(0.58f, 0.92f, hype) : 1f);
                partyMotion.Update(elapsed);
                guest.body.rotation = Quaternion.RotateTowards(guest.body.rotation, facing, elapsed * 150f);
                guest.body.localPosition = position;
                continue;
            }

            float phase = danceTime + guest.phase;
            float beat = Mathf.Sin(phase);
            bool dancing = guest.dances && guest.animator != null;
            float danceWeight = guest.greets ? 1f - attention : 1f;
            if (dancing)
            {
                float bounce = 0.5f + 0.5f * Mathf.Cos(phase * 2f);
                position.y -= 0.012f * bounce * danceWeight;
                guest.body.rotation = Quaternion.RotateTowards(guest.body.rotation, facing * Quaternion.Euler(
                    1.5f * bounce * danceWeight,
                    0f,
                    1.3f * beat * danceWeight), elapsed * 150f);
            }
            else
            {
                float sway = beat * (guest.dances ? 3.5f : 1.1f);
                position.y += guest.dances ? 0.024f * beat * beat : 0f;
                guest.body.rotation = Quaternion.RotateTowards(guest.body.rotation,
                    facing * Quaternion.Euler(0f, sway * 0.6f, sway), elapsed * 150f);
            }
            guest.body.localPosition = position;
        }
    }

    private Quaternion SocialFacing(Guest guest)
    {
        Vector3 center = room.TransformPoint(new Vector3(-1.4f, 0f, 0.58f));
        Vector3 inward = Vector3.ProjectOnPlane(center - guest.body.position, Vector3.up);
        Vector3 target = inward.sqrMagnitude >= 0.01f ? inward : guest.facing * Vector3.forward;
        float closest = 1.2f * 1.2f;
        foreach (Guest other in guests)
        {
            if (other.body == guest.body || (walkers.TryGetValue(other.body, out Wanderer walker) && walker.IsWalking))
                continue;

            Vector3 direction = Vector3.ProjectOnPlane(other.body.position - guest.body.position, Vector3.up);
            float distance = direction.sqrMagnitude;
            if (distance <= 0.08f || distance >= closest)
                continue;

            Vector3 otherInward = Vector3.ProjectOnPlane(center - other.body.position, Vector3.up);
            Vector3 heading = direction.normalized;
            if ((inward.sqrMagnitude >= 0.01f && Vector3.Dot(inward.normalized, heading) < 0f)
                || (otherInward.sqrMagnitude >= 0.01f && Vector3.Dot(otherInward.normalized, -heading) < 0f))
                continue;

            closest = distance;
            target = direction;
        }
        return Quaternion.LookRotation(target);
    }

    public void LateUpdate()
    {
        foreach (Guest guest in guests)
        {
            if (footing.TryGetValue(guest.body, out PartyFooting feet))
                feet.Apply();
            bool walking = walkers.TryGetValue(guest.body, out Wanderer walker) && walker.IsWalking;
            if (!performances.ContainsKey(guest.body) && guest.dances && guest.animator != null && !walking && !(guest.greets && greetingTime < 4.05f))
                DancePose(guest);
        }

        if (greetingTime >= 4.05f)
            return;

        Camera player = Camera.main;
        if (player == null)
            return;

        float gesture = Mathf.SmoothStep(0f, 1f, (greetingTime - 0.65f) / 0.40f)
            * (1f - Mathf.SmoothStep(0f, 1f, (greetingTime - 2.55f) / 0.55f));
        foreach (Guest guest in guests)
        {
            if (!guest.greets)
                continue;

            if (guest.head != null)
            {
                Vector3 look = player.transform.position - guest.head.position;
                if (look.sqrMagnitude > 0.01f)
                {
                    Quaternion turn = Quaternion.FromToRotation(guest.body.forward, look.normalized);
                    Remember(guest.head);
                    guest.head.rotation = Quaternion.RotateTowards(Quaternion.identity, turn, 18f) * guest.head.rotation;
                }
            }

            if (gesture <= 0f || guest.upperArm == null || guest.lowerArm == null || guest.hand == null)
                continue;

            Vector3 target = booth.position + Vector3.up * 0.31f;
            Vector3 direction = (target - guest.upperArm.position).normalized;
            AimBone(guest.upperArm, guest.lowerArm, direction + Vector3.down * 0.20f, gesture);
            AimBone(guest.lowerArm, guest.hand, direction + Vector3.up * 0.10f, gesture);
        }
    }

    private void DancePose(Guest guest)
    {
        float phase = danceTime + guest.phase;
        float beat = Mathf.Sin(phase);
        float rightStep = Mathf.Max(0f, beat);
        float leftStep = Mathf.Max(0f, -beat);
        Vector3 right = guest.body.right;
        Vector3 front = guest.body.forward;

        float dip = 0.5f + 0.5f * Mathf.Cos(phase * 2f);
        DanceLeg(guest.rightThigh, guest.rightShin, guest.rightAnkle, front, dip);
        DanceLeg(guest.leftThigh, guest.leftShin, guest.leftAnkle, front, dip);

        // Give the group a mix of arm pumps, outward reaches, and higher accents.
        float rightAccent = Mathf.SmoothStep(0f, 1f, rightStep);
        float leftAccent = Mathf.SmoothStep(0f, 1f, leftStep);
        float spread = guest.danceStyle == 1 ? 0.82f : 0.48f;
        float reach = guest.danceStyle == 2 ? 0.82f : 0.50f;
        float lift = guest.danceStyle == 0 ? 0.85f : 0.44f;

        AimBone(guest.upperArm, guest.lowerArm, right * spread + front * reach
            + Vector3.up * (-0.48f + rightAccent * lift), 0.89f);
        AimBone(guest.lowerArm, guest.hand, front * (0.48f + rightAccent * 0.52f)
            + Vector3.up * (0.82f + rightAccent * 0.28f), 0.86f);
        AimBone(guest.leftArm, guest.leftForearm, -right * spread + front * reach
            + Vector3.up * (-0.48f + leftAccent * lift), 0.89f);
        AimBone(guest.leftForearm, guest.leftHand, front * (0.48f + leftAccent * 0.52f)
            + Vector3.up * (0.82f + leftAccent * 0.28f), 0.86f);

        if (guest.head != null)
        {
            Remember(guest.head);
            guest.head.rotation = Quaternion.AngleAxis(Mathf.Cos(phase * 2f) * 5f, right) * guest.head.rotation;
        }
    }

    private void DanceLeg(Transform thigh, Transform shin, Transform ankle, Vector3 front, float dip)
    {
        if (thigh == null || shin == null || ankle == null)
            return;

        Vector3 thighDirection = (shin.position - thigh.position).normalized;
        Vector3 shinDirection = (ankle.position - shin.position).normalized;
        AimBone(thigh, shin, thighDirection + front * (0.12f * dip), 0.72f);
        AimBone(shin, ankle, shinDirection - front * (0.10f * dip), 0.72f);
    }

    private void Remember(Transform bone)
    {
        animatedBones.Add((bone, bone.localRotation));
    }

    private void AimBone(Transform bone, Transform child, Vector3 direction, float weight)
    {
        if (bone == null || child == null)
            return;

        Remember(bone);
        Quaternion turn = Quaternion.FromToRotation(child.position - bone.position, direction);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight * 0.88f) * bone.rotation;
    }

    public void Dispose(bool restoreRoom)
    {
        foreach (PartyMotion motion in performances.Values)
            motion.Dispose();
        if (restoreRoom && !ownsGroup)
        {
            foreach (GameObject guest in unplacedGuests)
                if (guest != null)
                    guest.SetActive(true);
        }
        navigationInstance.Remove();
        if (playerBlocker != null)
            Object.Destroy(playerBlocker);
        Object.Destroy(navigation);
        if (ownsGroup && group != null)
            Object.Destroy(group.gameObject);
    }
}

internal sealed class PartyFooting
{
    private readonly Transform model;
    private readonly Transform leftFoot;
    private readonly Transform rightFoot;
    private readonly float restModelY;
    private readonly float restFootY;

    public PartyFooting(Transform model, Animator animator)
    {
        this.model = model;
        if (animator == null || !animator.isHuman)
            return;

        leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (leftFoot == null || rightFoot == null)
            return;

        restModelY = model.localPosition.y;
        restFootY = FootHeight();
    }

    public void Apply()
    {
        if (leftFoot == null || rightFoot == null)
            return;

        Vector3 position = model.localPosition;
        float poseHeight = FootHeight() - (position.y - restModelY);
        position.y = restModelY + Mathf.Clamp(restFootY - poseHeight, -0.23f, 0.23f);
        model.localPosition = position;
    }

    private float FootHeight()
    {
        return Mathf.Min(model.parent.InverseTransformPoint(leftFoot.position).y,
            model.parent.InverseTransformPoint(rightFoot.position).y);
    }
}
