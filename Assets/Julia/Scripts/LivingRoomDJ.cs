using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

public sealed class LivingRoomDJ : MonoBehaviour
{
    [SerializeField, Min(0f)] private float platterRpm = 33.33f;
    [SerializeField, Min(1f)] private float demoBpm = 120f;
    [SerializeField, Range(0f, 0.4f)] private float speakerTravel = 0.22f;
    [Tooltip("Optional. Leave empty to react to the scene's audio mix.")]
    [SerializeField] private AudioSource musicSource;
    [Tooltip("Optional second track. Assign a separate AudioSource with a clip to unlock the crossfade step.")]
    [SerializeField] private AudioSource secondMusicSource;
    [SerializeField] private AudioClip[] songChoices;

    [SerializeField] private Transform roomModel;
    [SerializeField] private MeshRenderer[] exteriorWindowPanes;
    [SerializeField] private GameObject[] guestModels;
    [SerializeField] private RuntimeAnimatorController guestIdleController;
    [SerializeField] private GameObject crowdModel;
    [SerializeField] private AnimationClip guestSittingClip;
    [Tooltip("Articulated hand models (XR Hands sample LeftHand / RightHand). Leave empty to keep the avatar's hands.")]
    [SerializeField] private GameObject leftHandModel;
    [SerializeField] private GameObject rightHandModel;
    [Tooltip("Comfort vignette shown while walking (XRI Starter Assets TunnelingVignette prefab).")]
    [SerializeField] private GameObject comfortVignette;
    private LivingRoomHands playerHands;
    private LivingRoomLocomotion locomotion;
    private LivingRoomCouch couch;
    private LivingRoomGuests guests;
    private LivingRoomEntrance entrance;

    private readonly List<RoomSpeaker> roomSpeakers = new List<RoomSpeaker>();
    private readonly float[] spectrum = new float[512];
    private readonly float[] rightSpectrum = new float[512];
    private readonly Transform[] cones = new Transform[2];
    private LivingRoomDJChallenge challenge;
    private const int MeterBars = 16;
    private readonly float[] meterLevels = new float[MeterBars];
    private readonly Vector3[] meterVertices = new Vector3[MeterBars * 4];
    private GameObject soundDisplay;
    private Mesh meterMesh;
    private Material meterInk;
    private Material meterBackground;
    private float deckUnit;
    private MeshFilter deck;
    private Mesh originalMesh;
    private Mesh animatedMesh;
    private Vector3[] restVertices;
    private Vector3[] vertices;
    private Vector3[] restNormals;
    private Vector3[] normals;
    private int[] platterSides;
    private Vector3 platterCenter;
    private Material cabinetMaterial;
    private Material coneMaterial;
    private float angle;
    private float pulse;
    private LivingRoomPartyLighting partyLighting;
    private MeshFilter screenFilter;
    private MeshRenderer screenRenderer;
    private Mesh originalScreen;
    private Mesh animatedScreen;
    private Material[] screenMaterials;
    private Material dotMaterial;
    private Vector3[] screenRest;
    private Vector3[] screenVertices;
    private int[] dotVertices;
    private Vector3 dotCenter;
    private float dotRadius;
    private float dotPhase;
    private float peak;
    private float averageEnergy;
    [SerializeField, Range(0f, 2f)] private float pictureWobbleDegrees = 0.85f;
    private readonly List<WallPicture> wallPictures = new List<WallPicture>();
    private float bassAverage;
    private float bassPeak;
    private float pictureShake;
    private float pictureTime;
    private float audioHold;
    private float demoPhase;
    private float forward;
    private float coneRestX;

#if UNITY_EDITOR
    private const string HandModelFolder = "Assets/Samples/XR Hands/1.9.0/HandVisualizer/Models/";

    private void OnValidate()
    {
        // Pick up the XR Hands sample models automatically so the articulated hands work out of the box.
        bool changed = false;
        if (leftHandModel == null)
        {
            leftHandModel = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(HandModelFolder + "LeftHand.fbx");
            changed |= leftHandModel != null;
        }
        if (rightHandModel == null)
        {
            rightHandModel = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(HandModelFolder + "RightHand.fbx");
            changed |= rightHandModel != null;
        }
        if (comfortVignette == null)
        {
            comfortVignette = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Samples/XR Interaction Toolkit/3.6.1/Starter Assets/TunnelingVignette/TunnelingVignette.prefab");
            changed |= comfortVignette != null;
        }
        if (changed && !Application.isPlaying)
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) UnityEditor.EditorUtility.SetDirty(this); };
    }

    [UnityEditor.MenuItem("Tools/Living Room/Normalize NPC Sizes")]
    private static void NormalizeActiveSceneNpcs()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != "Assets/Julia/Scenes/LivingRoom.unity")
            return;

        foreach (var root in scene.GetRootGameObjects())
        {
            var dj = root.GetComponentInChildren<LivingRoomDJ>();
            if (dj != null && dj.roomModel != null)
            {
                dj.NormalizeNpcSizes();
                return;
            }
        }
    }

    private void NormalizeNpcSizes()
    {
        Transform standing = roomModel.Find("Living Room Guests");
        if (standing == null)
            return;

        var guests = new List<(Transform model, Transform pivot, float size)>();
        foreach (Transform guest in standing)
            MeasureNpc(guest, false, guests);
        if (guests.Count == 0)
            return;

        var sizes = new List<float>();
        foreach (var guest in guests)
            sizes.Add(guest.size);
        sizes.Sort();
        float typicalSize = sizes[sizes.Count / 2];

        MeasureNpc(roomModel.Find("DJ Host"), false, guests);
        Transform couchGuests = roomModel.Find("Couch Guests");
        if (couchGuests != null)
        {
            foreach (Transform guest in couchGuests)
                MeasureNpc(guest, true, guests);
        }

        foreach (var guest in guests)
        {
            float correction = typicalSize / guest.size;
            // Preserve small differences between adult characters.
            if (correction >= 0.94f && correction <= 1.06f)
                continue;

            Vector3 fixedPoint = guest.pivot.position;
            UnityEditor.Undo.RecordObject(guest.model, "Normalize NPC size");
            guest.model.localScale *= correction;
            guest.model.position += fixedPoint - guest.pivot.position;
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(guest.model);
            Debug.Log($"Resized {guest.model.parent.name} by {correction:P0} of its previous scale.");
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    private static void MeasureNpc(Transform guest, bool seated,
        List<(Transform model, Transform pivot, float size)> guests)
    {
        if (guest == null || guest.childCount == 0)
            return;

        Transform model = guest.GetChild(0);
        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
            return;

        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        if (hips == null || head == null || left == null || right == null)
            return;

        // Bone lengths stay consistent when the same rig sits, dances, or stands.
        float size = BoneChainLength(head, hips)
            + (BoneChainLength(left, hips) + BoneChainLength(right, hips)) * 0.5f;
        Transform pivot = seated ? hips : (left.position.y < right.position.y ? left : right);
        if (size > 0.1f)
            guests.Add((model, pivot, size));
    }

    private static float BoneChainLength(Transform bone, Transform ancestor)
    {
        float length = 0f;
        while (bone != null && bone != ancestor && bone.parent != null)
        {
            length += Vector3.Distance(bone.position, bone.parent.position);
            bone = bone.parent;
        }
        return bone == ancestor ? length : 0f;
    }

    [UnityEditor.MenuItem("Tools/Living Room/Place NPCs in Scene")]
    private static void PlaceActiveSceneNpcs()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != "Assets/Julia/Scenes/LivingRoom.unity")
            return;

        foreach (var root in scene.GetRootGameObjects())
        {
            var dj = root.GetComponentInChildren<LivingRoomDJ>();
            if (dj != null)
            {
                dj.PlaceNpcsInScene();
                return;
            }
        }
    }

    [ContextMenu("Place NPCs in Scene")]
    private void PlaceNpcsInScene()
    {
        if (Application.isPlaying || roomModel == null)
            return;

        var cast = new LivingRoomMixamo();
        GameObject[] models = cast.Models ?? guestModels;
        if (roomModel.Find("Living Room Guests") == null)
        {
            _ = new LivingRoomGuests(roomModel, transform, models, guestIdleController, crowdModel, cast, authoring: true);
            UnityEditor.Undo.RegisterCreatedObjectUndo(roomModel.Find("Living Room Guests").gameObject, "Place standing guests");
        }
        if (roomModel.Find("Couch Guests") == null)
        {
            _ = new LivingRoomCouch(roomModel, guestModels, guestSittingClip, cast, authoring: true);
            UnityEditor.Undo.RegisterCreatedObjectUndo(roomModel.Find("Couch Guests").gameObject, "Place couch guests");
        }
        if (roomModel.Find("DJ Host") == null)
        {
            GameObject model = models != null && models.Length > 0 ? models[0] : null;
            Transform host = LivingRoomEntrance.CreateHost(roomModel, model, true);
            UnityEditor.Undo.RegisterCreatedObjectUndo(host.gameObject, "Place DJ host");
        }
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif

    private void Start()
    {
        deck = GetComponentInChildren<MeshFilter>();
        if (deck == null || deck.sharedMesh == null || !deck.sharedMesh.isReadable)
        {
            Debug.LogWarning("Living Room DJ needs the readable DJGear mesh.", this);
            enabled = false;
            return;
        }

        originalMesh = deck.sharedMesh;
        animatedMesh = Instantiate(originalMesh);
        animatedMesh.MarkDynamic();
        deck.sharedMesh = animatedMesh;

        Bounds bounds = originalMesh.bounds;
        // The OBJ's authored dimensions are used to identify the two disconnected platter meshes.
        float unit = bounds.size.z / 16.506f;
        forward = bounds.center.x <= 0f ? 1f : -1f;
        platterCenter = new Vector3(-0.165638f * forward, 0f, 5.619958f) * unit;
        restVertices = originalMesh.vertices;
        vertices = animatedMesh.vertices;
        restNormals = originalMesh.normals;
        normals = animatedMesh.normals;
        platterSides = new int[vertices.Length];

        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 vertex = vertices[i] / unit;
            if (Mathf.Abs(Mathf.Abs(vertex.z) - 5.619958f) > 1.888f)
                continue;

            bool platterHeight = Mathf.Abs(vertex.y - 1.475653f) < 0.0001f
                || Mathf.Abs(vertex.y - 1.731197f) < 0.0001f
                || Mathf.Abs(vertex.y - 1.770845f) < 0.0001f
                || Mathf.Abs(vertex.y - 1.86774f) < 0.0001f;
            if (platterHeight)
                platterSides[i] = vertex.z < 0f ? -1 : 1;
        }

        BuildSpeakers(unit);
        deckUnit = unit;
        BuildSoundDisplay();
        if (leftHandModel != null || rightHandModel != null)
        {
            playerHands = new LivingRoomHands(leftHandModel, rightHandModel);
            var avatar = Camera.main != null ? Camera.main.GetComponentInParent<HandshakePlayerAvatar>() : null;
            if (avatar != null && playerHands.Ready)
            {
                avatar.ExternalHands = true;
                avatar.UseSkinMaterial(playerHands.Skin);
                for (int side = 0; side < 2; side++)
                {
                    if (playerHands.TryGetWristFrame(side, out Transform wrist, out Transform knuckle, out Transform thumb))
                        avatar.SetExternalHand(side, wrist, knuckle, thumb);
                }
            }
        }
        if (roomModel != null)
            locomotion = new LivingRoomLocomotion(roomModel, deck.transform, null);
        if (roomModel != null)
            LivingRoomGuests.MatchPlayerHeight(roomModel);
        challenge = new LivingRoomDJChallenge(deck.transform, unit, forward, platterCenter,
            musicSource, secondMusicSource, songChoices);
        if (roomModel != null)
        {
            var cast = new LivingRoomMixamo();
            GameObject[] partyModels = cast.Models ?? guestModels;
            couch = new LivingRoomCouch(roomModel, guestModels, guestSittingClip, cast);
            guests = new LivingRoomGuests(roomModel, deck.transform, partyModels, guestIdleController, crowdModel, cast);
            partyLighting = new LivingRoomPartyLighting(roomModel, deck.transform.position);
            entrance = new LivingRoomEntrance(roomModel, deck.transform,
                partyModels != null && partyModels.Length > 0 ? partyModels[0] : null, guestIdleController, cast, exteriorWindowPanes);
            foreach (Transform cone in cones)
            {
                Vector3 center = cone.localPosition;
                center.x += forward * cone.localScale.y * 1.1f;
                partyLighting.AddSpeakerRing(cone.parent, center, cone.localScale.x * 0.54f);
            }
            foreach (MeshFilter filter in roomModel.GetComponentsInChildren<MeshFilter>())
            {
                switch (filter.name)
                {
                    case "mesh1676509992":
                    case "mesh866233314":
                    case "mesh1384295385":
                    case "mesh709689000":
                    case "mesh864671905":
                    case "mesh2054087311":
                    case "mesh161297073":
                    case "mesh1956117766":
                        wallPictures.Add(new WallPicture(filter, wallPictures.Count));
                        break;
                    case "mesh1755818725":
                        SetupScreenDot(filter);
                        break;
                    case "mesh15764063":
                    case "mesh1785736494":
                    case "mesh908259242":
                    case "mesh783608269":
                        roomSpeakers.Add(new RoomSpeaker(filter, partyLighting));
                        break;
                }
            }

            if (roomSpeakers.Count != 4)
                Debug.LogWarning("Expected four speaker meshes in the Living Room model.", this);
        }
    }

    private void BuildSpeakers(float unit)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        cabinetMaterial = new Material(shader) { color = new Color(0.035f, 0.035f, 0.044f) };
        coneMaterial = new Material(shader) { color = new Color(0.28f, 0.31f, 0.39f) };
        coneRestX = 1.09f * unit;

        for (int i = 0; i < cones.Length; i++)
        {
            Transform speaker = new GameObject(i == 0 ? "Speaker Left" : "Speaker Right").transform;
            speaker.SetParent(deck.transform, false);
            speaker.localPosition = new Vector3(0f, 1.6f, i == 0 ? -9.7f : 9.7f) * unit;

            AddSpeakerPart(speaker, "Cabinet", PrimitiveType.Cube, Vector3.zero,
                new Vector3(2.05f, 3.2f, 2.55f) * unit, cabinetMaterial);

            cones[i] = AddSpeakerPart(speaker, "Woofer", PrimitiveType.Cylinder,
                new Vector3(forward * coneRestX, -0.35f * unit, 0f),
                new Vector3(1.95f, 0.09f, 1.95f) * unit, coneMaterial);
            cones[i].localRotation = Quaternion.Euler(0f, 0f, 90f);

            Transform tweeter = AddSpeakerPart(speaker, "Tweeter", PrimitiveType.Cylinder,
                new Vector3(forward * coneRestX, 0.98f * unit, 0f),
                new Vector3(0.59f, 0.08f, 0.59f) * unit, coneMaterial);
            tweeter.localRotation = cones[i].localRotation;
        }
    }

    private static Transform AddSpeakerPart(Transform parent, string partName, PrimitiveType shape,
        Vector3 position, Vector3 scale, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(shape);
        part.name = partName;
        Destroy(part.GetComponent<Collider>());
        part.GetComponent<MeshRenderer>().sharedMaterial = material;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        return part.transform;
    }

    private void Update()
    {
        float elapsed = Time.deltaTime;
        angle = Mathf.Repeat(angle + platterRpm * 6f * elapsed, 360f);
        playerHands?.Update(elapsed);
        locomotion?.Update(elapsed);
        challenge?.Update();
        Quaternion rotation = Quaternion.AngleAxis(angle, Vector3.up);
        Quaternion scratchRotation = Quaternion.AngleAxis(angle + (challenge?.PlatterOffset ?? 0f), Vector3.up);

        for (int i = 0; i < vertices.Length; i++)
        {
            int side = platterSides[i];
            if (side == 0)
                continue;

            Vector3 center = new Vector3(platterCenter.x, restVertices[i].y, platterCenter.z * side);
            Quaternion platterRotation = side < 0 ? scratchRotation : rotation;
            vertices[i] = center + platterRotation * (restVertices[i] - center);
            if (i < normals.Length)
                normals[i] = platterRotation * restNormals[i];
        }

        animatedMesh.vertices = vertices;
        if (normals.Length == vertices.Length)
            animatedMesh.normals = normals;

        float strength = ReadPulse(elapsed);
        pulse = Mathf.Lerp(pulse, strength, 1f - Mathf.Exp(-(strength > pulse ? 24f : 12f) * elapsed));
        couch?.Update(elapsed);
        guests?.Update(pulse + LivingRoomDJChallenge.CrowdHype * 0.6f, elapsed);
        AnimateSoundDisplay(elapsed);
        AnimateScreenDot(elapsed);
        AnimateWallPictures(elapsed);
        partyLighting?.Update(pulse, elapsed);
        entrance?.Update(elapsed, partyLighting);

        foreach (RoomSpeaker speaker in roomSpeakers)
            speaker.Apply(speakerTravel * pulse);

        foreach (Transform cone in cones)
        {
            Vector3 position = cone.localPosition;
            position.x = forward * coneRestX * (1f + speakerTravel * pulse);
            cone.localPosition = position;
        }
    }

    private void SetupScreenDot(MeshFilter filter)
    {
        Mesh source = filter.sharedMesh;
        MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
        Material[] materials = renderer.sharedMaterials;
        Vector3[] points = source.vertices;
        for (int slot = 0; slot < source.subMeshCount; slot++)
        {
            if (materials[slot].name != "mat5")
                continue;

            // mat5 also colours a detail below the screen. Isolate just the dot.
            float screenCutoff = source.bounds.center.y;
            int[] triangles = source.GetTriangles(slot);
            var dotTriangles = new List<int>();
            var otherTriangles = new List<int>();
            var indices = new HashSet<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];
                bool isDot = points[a].y > screenCutoff
                    && points[b].y > screenCutoff && points[c].y > screenCutoff;
                List<int> destination = isDot ? dotTriangles : otherTriangles;
                destination.Add(a);
                destination.Add(b);
                destination.Add(c);
                if (isDot)
                {
                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(c);
                }
            }

            if (indices.Count == 0)
                continue;

            Bounds bounds = new Bounds(points[dotTriangles[0]], Vector3.zero);
            foreach (int index in indices)
                bounds.Encapsulate(points[index]);

            screenFilter = filter;
            screenRenderer = renderer;
            originalScreen = source;
            screenMaterials = materials;
            screenRest = points;
            dotVertices = new int[indices.Count];
            indices.CopyTo(dotVertices);
            dotCenter = bounds.center;
            dotRadius = Mathf.Min(bounds.extents.y, bounds.extents.z);
            animatedScreen = Instantiate(source);
            animatedScreen.MarkDynamic();
            animatedScreen.subMeshCount = source.subMeshCount + 1;
            animatedScreen.SetTriangles(otherTriangles, slot, false);
            animatedScreen.SetTriangles(dotTriangles, source.subMeshCount, false);
            screenVertices = animatedScreen.vertices;

            dotMaterial = new Material(materials[slot]);
            var animatedMaterials = new Material[materials.Length + 1];
            materials.CopyTo(animatedMaterials, 0);
            animatedMaterials[materials.Length] = dotMaterial;
            filter.sharedMesh = animatedScreen;
            renderer.sharedMaterials = animatedMaterials;
            return;
        }

        Debug.LogWarning("Could not identify the blue TV dot.", filter);
    }

    private void BuildSoundDisplay()
    {
        soundDisplay = new GameObject("Deck Sound Meter");
        soundDisplay.transform.SetParent(deck.transform, false);
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        meterBackground = new Material(shader) { color = new Color(0.018f, 0.012f, 0.038f) };
        meterInk = new Material(shader) { color = new Color(0.55f, 0.22f, 0.93f) };

        // These coordinates sit inside the sloped screen recess in the authored DJGear mesh.
        GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
        panel.name = "Meter Screen";
        panel.transform.SetParent(soundDisplay.transform, false);
        panel.transform.localPosition = MeterPoint(-0.743f, 0f, 0.024f);
        panel.transform.localRotation = Quaternion.LookRotation(
            new Vector3(-0.189f * forward, -1f, 0f), Vector3.right * forward);
        panel.transform.localScale = new Vector3(1.90f, 0.68f, 1f) * deckUnit;
        Collider collider = panel.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        panel.GetComponent<MeshRenderer>().sharedMaterial = meterBackground;

        var bars = new GameObject("Spectrum Bars");
        bars.transform.SetParent(soundDisplay.transform, false);
        int[] triangles = new int[MeterBars * 6];
        for (int i = 0; i < MeterBars; i++)
        {
            int v = i * 4;
            int t = i * 6;
            triangles[t] = v;
            triangles[t + 1] = v + (forward > 0f ? 2 : 1);
            triangles[t + 2] = v + (forward > 0f ? 1 : 2);
            triangles[t + 3] = v + 2;
            triangles[t + 4] = v + (forward > 0f ? 3 : 1);
            triangles[t + 5] = v + (forward > 0f ? 1 : 3);
        }

        meterMesh = new Mesh { name = "DJ Spectrum Bars" };
        meterMesh.MarkDynamic();
        meterMesh.vertices = meterVertices;
        meterMesh.triangles = triangles;
        bars.AddComponent<MeshFilter>().sharedMesh = meterMesh;
        MeshRenderer renderer = bars.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = meterInk;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        AnimateSoundDisplay(0f);
    }

    private Vector3 MeterPoint(float x, float z, float clearance)
    {
        float y = 1.491412f - (x + 0.409442f) * 0.1891f + clearance;
        return new Vector3(x * forward, y, z) * deckUnit;
    }

    private void AnimateSoundDisplay(float elapsed)
    {
        if (meterMesh == null)
            return;

        for (int i = 0; i < MeterBars; i++)
        {
            float fraction = (float)i / MeterBars;
            int first = Mathf.RoundToInt(Mathf.Pow(2f, fraction * 6f));
            int end = Mathf.Max(first + 1, Mathf.RoundToInt(Mathf.Pow(2f, (i + 1f) / MeterBars * 6f)));
            float energy = 0f;
            for (int bin = first; bin < end; bin++)
                energy = Mathf.Max(energy, spectrum[bin]);

            float target = audioHold > 0f
                ? Mathf.Sqrt(Mathf.Clamp01(energy / Mathf.Max(peak, 0.002f)))
                : pulse * (0.28f + 0.62f * Mathf.Abs(Mathf.Sin(i * 1.8f + Time.time * 3f)));
            float response = target > meterLevels[i] ? 20f : 9f;
            meterLevels[i] = Mathf.Lerp(meterLevels[i], target, 1f - Mathf.Exp(-response * elapsed));

            float height = 0.035f + meterLevels[i] * 0.28f;
            float z = Mathf.Lerp(-0.85f, 0.85f, fraction) + 0.85f / MeterBars;
            int v = i * 4;
            meterVertices[v] = MeterPoint(-0.743f - height, z - 0.039f, 0.030f);
            meterVertices[v + 1] = MeterPoint(-0.743f + height, z - 0.039f, 0.030f);
            meterVertices[v + 2] = MeterPoint(-0.743f - height, z + 0.039f, 0.030f);
            meterVertices[v + 3] = MeterPoint(-0.743f + height, z + 0.039f, 0.030f);
        }

        meterMesh.vertices = meterVertices;
        meterMesh.RecalculateBounds();
    }

    private void AnimateScreenDot(float elapsed)
    {
        if (animatedScreen == null || dotVertices == null || screenRest == null
            || screenVertices == null || dotMaterial == null)
            return;

        dotPhase = Mathf.Repeat(dotPhase + elapsed * (0.10f + 0.8f * pulse), 1f);
        float angle = dotPhase * 2f * Mathf.PI;
        float scale = 0.83f + 0.23f * pulse;
        float orbit = dotRadius * (0.13f + 0.10f * pulse);
        Vector3 offset = new Vector3(0f, Mathf.Sin(angle), Mathf.Cos(angle)) * orbit;
        foreach (int index in dotVertices)
        {
            Vector3 local = screenRest[index] - dotCenter;
            screenVertices[index] = dotCenter + new Vector3(local.x, local.y * scale, local.z * scale) + offset;
        }

        animatedScreen.vertices = screenVertices;
        dotMaterial.color = Color.HSVToRGB(Mathf.Repeat(0.60f + dotPhase + pulse * 0.12f, 1f),
            0.85f, 0.78f + 0.22f * pulse);
    }

    private sealed class RoomSpeaker
    {
        private readonly MeshFilter filter;
        private readonly Mesh original;
        private readonly Mesh mesh;
        private readonly Vector3[] rest;
        private readonly Vector3[] vertices;
        private readonly List<int> moving = new List<int>();
        private readonly float travel;

        public RoomSpeaker(MeshFilter filter, LivingRoomPartyLighting lighting)
        {
            this.filter = filter;
            original = filter.sharedMesh;
            rest = original.vertices;

            // Unity splits vertices at UV and normal seams. Join equal positions before
            // identifying the disconnected cone and dust-cap geometry in this model.
            var positions = new Dictionary<Vector3, int>();
            int[] parents = new int[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                if (!positions.TryGetValue(rest[i], out int first))
                {
                    first = i;
                    positions.Add(rest[i], i);
                }
                parents[i] = first;
            }

            int[] triangles = original.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int root = FindRoot(parents, triangles[i]);
                parents[FindRoot(parents, triangles[i + 1])] = root;
                parents[FindRoot(parents, triangles[i + 2])] = root;
            }

            var groups = new Dictionary<int, HashSet<Vector3>>();
            foreach (int index in positions.Values)
            {
                int root = FindRoot(parents, index);
                if (!groups.TryGetValue(root, out HashSet<Vector3> points))
                {
                    points = new HashSet<Vector3>();
                    groups.Add(root, points);
                }
                points.Add(rest[index]);
            }

            var driverRoots = new HashSet<int>();
            foreach (var group in groups)
            {
                if (group.Value.Count == 144)
                    driverRoots.Add(group.Key);
            }

            if (driverRoots.Count != 2)
            {
                Debug.LogWarning("Could not identify both cones in " + filter.name, filter);
                return;
            }

            float direction = 0f;
            var movingRoots = new HashSet<int>(driverRoots);
            foreach (int root in driverRoots)
            {
                Vector3 center = CenterOf(groups[root]);
                direction += center.x - original.bounds.center.x;
                foreach (var group in groups)
                {
                    if (group.Value.Count != 12)
                        continue;

                    Vector3 offset = CenterOf(group.Value) - center;
                    // Dust caps are small disconnected pieces near the cone center.
                    if (new Vector2(offset.y, offset.z).magnitude < original.bounds.size.z * 0.12f)
                        movingRoots.Add(group.Key);
                }
            }

            for (int i = 0; i < rest.Length; i++)
            {
                if (movingRoots.Contains(FindRoot(parents, i)))
                    moving.Add(i);
            }

            travel = Mathf.Sign(direction) * original.bounds.size.z * 0.25f;
            foreach (int root in driverRoots)
            {
                HashSet<Vector3> points = groups[root];
                Vector3 center = CenterOf(points);
                float radius = 0f;
                foreach (Vector3 point in points)
                {
                    Vector3 offset = point - center;
                    radius = Mathf.Max(radius, new Vector2(offset.y, offset.z).magnitude);
                    if ((point.x - center.x) * travel > 0f)
                        center.x = point.x;
                }
                center.x += travel * 0.06f;
                lighting.AddSpeakerRing(filter.transform, center, radius * 1.07f);
            }
            mesh = Instantiate(original);
            mesh.MarkDynamic();
            vertices = mesh.vertices;
            filter.sharedMesh = mesh;
        }

        public void Apply(float amount)
        {
            if (mesh == null)
                return;

            Vector3 displacement = Vector3.right * (travel * amount);
            foreach (int index in moving)
                vertices[index] = rest[index] + displacement;

            mesh.vertices = vertices;
        }

        public void Dispose()
        {
            if (mesh == null)
                return;
            if (filter != null)
                filter.sharedMesh = original;
            Destroy(mesh);
        }

        private static int FindRoot(int[] parents, int index)
        {
            while (parents[index] != index)
            {
                parents[index] = parents[parents[index]];
                index = parents[index];
            }
            return index;
        }

        private static Vector3 CenterOf(HashSet<Vector3> points)
        {
            Vector3 center = Vector3.zero;
            foreach (Vector3 point in points)
                center += point;
            return center / points.Count;
        }
    }

    private void AnimateWallPictures(float elapsed)
    {
        float hit;
        if (audioHold > 0f)
        {
            float binWidth = AudioSettings.outputSampleRate / (2f * spectrum.Length);
            int bassEnd = Mathf.Clamp(Mathf.FloorToInt(160f / binWidth), 1, spectrum.Length - 1);
            float bass = 0f;
            for (int i = 1; i <= bassEnd; i++)
                bass = Mathf.Max(bass, spectrum[i]);

            bassAverage = Mathf.Lerp(bassAverage, bass, 1f - Mathf.Exp(-elapsed * 3f));
            bassPeak = Mathf.Max(bass, bassPeak * Mathf.Exp(-elapsed * 0.8f));
            hit = Mathf.Clamp01((bass - bassAverage * 1.35f) / Mathf.Max(0.002f, bassPeak) * 1.7f);
        }
        else
        {
            hit = Mathf.Exp(-12f * demoPhase) * 0.55f;
        }

        pictureShake = Mathf.Max(hit, pictureShake * Mathf.Exp(-elapsed * 7f));
        pictureTime += elapsed;
        foreach (WallPicture picture in wallPictures)
            picture.Apply(pictureTime, pictureShake * pictureWobbleDegrees);
    }

    private sealed class WallPicture
    {
        private readonly Transform frame;
        private readonly Vector3 originalPosition;
        private readonly Quaternion originalRotation;
        private readonly Vector3 hookFromOrigin;
        private readonly float variation;

        public WallPicture(MeshFilter filter, int index)
        {
            frame = filter.transform;
            originalPosition = frame.localPosition;
            originalRotation = frame.localRotation;
            Bounds bounds = filter.sharedMesh.bounds;
            Vector3 hook = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            hookFromOrigin = Vector3.Scale(frame.localScale, hook);
            variation = index * 0.69f;
        }

        public void Apply(float time, float strength)
        {
            float angle = Mathf.Sin(time * (21f + variation) + variation) * strength;
            frame.localRotation = originalRotation * Quaternion.AngleAxis(angle, Vector3.right);
            frame.localPosition = originalPosition + originalRotation * hookFromOrigin
                - frame.localRotation * hookFromOrigin;
        }

        public void Restore()
        {
            if (frame == null)
                return;
            frame.localPosition = originalPosition;
            frame.localRotation = originalRotation;
        }
    }

    private float ReadPulse(float elapsed)
    {
        AudioSource first = challenge?.FirstTrack ?? musicSource;
        AudioSource second = challenge?.SecondTrack ?? secondMusicSource;
        if (first != null)
        {
            first.GetSpectrumData(spectrum, 0, FFTWindow.BlackmanHarris);
            if (second != null && second != first && second.isPlaying)
            {
                second.GetSpectrumData(rightSpectrum, 0, FFTWindow.BlackmanHarris);
                for (int i = 0; i < spectrum.Length; i++)
                    spectrum[i] = Mathf.Max(spectrum[i] * first.volume, rightSpectrum[i] * second.volume);
            }
        }
        else
        {
            AudioListener.GetSpectrumData(spectrum, 0, FFTWindow.BlackmanHarris);
            AudioListener.GetSpectrumData(rightSpectrum, 1, FFTWindow.BlackmanHarris);
            for (int i = 0; i < spectrum.Length; i++)
                spectrum[i] = Mathf.Max(spectrum[i], rightSpectrum[i]);
        }

        float binWidth = AudioSettings.outputSampleRate / (2f * spectrum.Length);
        int bandEnd = Mathf.Clamp(Mathf.CeilToInt(1000f / binWidth), 2, spectrum.Length);
        float energy = 0f;
        for (int i = 1; i < bandEnd; i++)
            energy = Mathf.Max(energy, spectrum[i] / (1f + i * 0.15f));

        float audible = energy;
        for (int i = bandEnd; i < spectrum.Length; i++)
            audible = Mathf.Max(audible, spectrum[i]);

        audioHold = audible > 0.00005f ? 2f : Mathf.Max(0f, audioHold - elapsed);
        if (audioHold > 0f)
        {
            // Adapt to track volume and use higher frequencies when there's little bass.
            energy = Mathf.Max(energy, audible * 0.3f);
            peak = Mathf.Max(Mathf.Max(0.0001f, energy), peak * Mathf.Exp(-elapsed));
            averageEnergy = Mathf.Lerp(averageEnergy, energy, 1f - Mathf.Exp(-4f * elapsed));
            float transient = Mathf.Max(0f, energy - averageEnergy);
            return Mathf.Clamp01((energy * 0.35f + transient * 1.5f) / peak);
        }

        demoPhase = Mathf.Repeat(demoPhase + elapsed * demoBpm / 60f, 1f);
        return Mathf.Exp(-7f * demoPhase);
    }

    private void LateUpdate()
    {
        guests?.LateUpdate();
    }

    private void OnDestroy()
    {
        foreach (RoomSpeaker speaker in roomSpeakers)
            speaker.Dispose();
        entrance?.Dispose();
        couch?.Dispose();
        guests?.Dispose();
        challenge?.Dispose();
        playerHands?.Dispose();
        locomotion?.Dispose();
        Destroy(soundDisplay);
        Destroy(meterMesh);
        Destroy(meterInk);
        Destroy(meterBackground);
        partyLighting?.Dispose();
        foreach (WallPicture picture in wallPictures)
            picture.Restore();

        foreach (Transform cone in cones)
        {
            if (cone != null)
                Destroy(cone.parent.gameObject);
        }

        if (animatedMesh != null)
        {
            if (deck != null)
                deck.sharedMesh = originalMesh;
            Destroy(animatedMesh);
        }

        if (animatedScreen != null)
        {
            if (screenFilter != null)
                screenFilter.sharedMesh = originalScreen;
            if (screenRenderer != null)
                screenRenderer.sharedMaterials = screenMaterials;
            Destroy(animatedScreen);
            Destroy(dotMaterial);
        }

        Destroy(cabinetMaterial);
        Destroy(coneMaterial);
    }
}

internal sealed class LivingRoomDJChallenge
{
    private enum Step { PickSongs, Fader, Scratch, Crossfade, Hype, Complete }

    // Control slots: 0 fader, 1 start/new mix pad, 2 record, 3 track A pad, 4 track B pad.
    private const int Fader = 0, StartPad = 1, Record = 2;

    private static readonly Color Ready = LivingRoomBillboard.Accent;
    private static readonly Color Idle = new Color(0.17f, 0.21f, 0.35f);
    private const float FaderGoal = 0.80f;
    private const float ScratchGoalDegrees = 90f;
    // How far (in metres) a fingertip may be from a control and still grab it.
    private const float Reach = 0.16f;
    // Distance from the deck's front edge to where the player should stand.
    private const float StandDistance = 0.32f;
    // Labels float this high (metres) above their control and sit this far back, away from the hands.
    private const float TagLift = 0.17f;
    private const float TagSetBack = 0.07f;
    private const float TagMaxTilt = 22f;

    private readonly GameObject rig;
    private readonly Transform deck;
    private readonly float unit;
    private readonly float front;
    private readonly Camera camera;
    private readonly AudioSource music;
    private readonly AudioSource secondTrack;
    private readonly float originalVolume;
    private readonly float originalSecondVolume;
    private readonly float originalPitch;
    private readonly AudioClip[] songs;
    private readonly AudioClip originalClip;
    private readonly AudioClip originalSecondClip;
    private readonly bool originalLoop;
    private readonly bool originalSecondLoop;
    private readonly int[] songSelection = { -1, -1 };
    private int nextDeck;
    // Crowd hype (0..1): earned by mixing, scratching and FX, drains slowly during free play.
    private float hype;
    // Which FX pads were hit during step 4 (bit 1 = AIR HORN, bit 2 = BASS DROP).
    private int fxPadsHit;
    // Seconds left on the "reach out and touch it" hint, and each hand's trigger state for it.
    private float reachHint;
    private float reachHintBlocked;
    private readonly bool[] reachTrigger = new bool[2];
    private float wildTimer;
    private bool wentWild;
    private readonly AudioSource fxAudio;
    private readonly AudioClip airHorn;
    private readonly AudioClip bassDrop;
    private readonly List<(RectTransform root, Image background, Text badge, Text title, Text hint)> cards = new();
    private readonly LineRenderer[] pointers = new LineRenderer[2];
    private readonly bool[] pointerTrigger = new bool[2];
    private readonly bool[] cardTouch = new bool[2];
    private bool atTable;
    private const int TrackA = 3, TrackB = 4; // pad slots now used as the AIR HORN and BASS DROP FX pads.

    /// <summary>How excited the crowd is, 0..1, for the guests' dancing.</summary>
    internal static float CrowdHype { get; private set; }
    private float turnPitch;
    private bool adjustingPitch;

    private readonly Text prompt;
    private readonly Text instructionTitle;
    private readonly Text instructionAction;
    private readonly Text meterLabel;
    private readonly Text navigationHint;
    private readonly RectTransform djPopup;
    private readonly Vector3 popupAnchor;
    private Material ghostMaterial;
    private GameObject guideHand;
    private Transform guideTip;
    private Quaternion guidePalmLocal;
    private float guideAlpha;
    private float idleTime;
    private float guideClock;
    private readonly Transform[] cursors = new Transform[2];
    private bool nearBoothNow;
    private readonly RectTransform progressFill;

    private readonly Transform fader;
    private readonly Transform faderGuide;
    private readonly Transform faderTrack;
    private readonly Transform scratchCue;
    private readonly Vector3 scratchCueRest;
    private readonly Transform standMarker;
    private readonly Material activeMaterial;
    private readonly Material idleMaterial;
    private readonly Material guideMaterial;
    private readonly BoxCollider[] targets = new BoxCollider[5];
    private readonly Renderer[] controlRenderers = new Renderer[5];
    private readonly Vector3[] controlRest = new Vector3[5];
    private readonly RectTransform[] tags = new RectTransform[5];
    private readonly Text[] tagNames = new Text[5];
    private readonly Text[] tagHints = new Text[5];
    private readonly float[] flash = new float[5];
    private readonly MaterialPropertyBlock controlGlow = new();
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    private readonly bool[] squeezed = new bool[2];
    private readonly bool[] padInside = new bool[2];
    private readonly int[] handNear = { -1, -1 };
    private float padCooldown;
    private int owner = -1;
    private int nearControl = -1;
    private int held = -1;
    private Vector3 lastPoint;
    private int lastTick;

    private readonly Vector3 faderStart;
    private readonly Vector3 platterCenter;
    private readonly Vector3 tagOffset;
    private Step step;
    private float faderTravel;
    private float scratchTravel;
    private float platterOffset;
    private string actionHint;

    /// <summary>Where the player should stand at the decks (floor point), once the booth is built.</summary>
    internal static Vector3? StandSpot { get; private set; }

    public float PlatterOffset => platterOffset;
    public AudioSource FirstTrack => music;
    public AudioSource SecondTrack => secondTrack;

    public LivingRoomDJChallenge(Transform deck, float unit, float front, Vector3 platterCenter,
        AudioSource music, AudioSource secondTrack, AudioClip[] songChoices)
    {
        this.deck = deck;
        this.unit = unit;
        this.front = front;
        camera = Camera.main;
        rig = new GameObject("DJ Booth Challenge");
        rig.transform.SetParent(deck, false);
        this.music = music != null ? music : CreateDeckAudio("Track A");
        this.secondTrack = secondTrack != null && secondTrack != music ? secondTrack : CreateDeckAudio("Track B");
        originalVolume = this.music.volume;
        originalPitch = this.music.pitch;
        originalSecondVolume = this.secondTrack.volume;
        originalClip = this.music.clip;
        originalSecondClip = this.secondTrack.clip;
        originalLoop = this.music.loop;
        originalSecondLoop = this.secondTrack.loop;
        var catalog = new List<AudioClip>();
        foreach (AudioClip clip in songChoices ?? System.Array.Empty<AudioClip>())
        {
            if (clip != null && !catalog.Contains(clip))
                catalog.Add(clip);
        }
        foreach (AudioClip clip in new[] { originalClip, originalSecondClip })
        {
            if (clip != null && !catalog.Contains(clip))
                catalog.Add(clip);
        }
        if (catalog.Count < 2)
            catalog.AddRange(Resources.LoadAll<AudioClip>("LivingRoomDJTracks"));
        songs = catalog.ToArray();
        if (originalClip == null && songs.Length > 0)
        {
            this.music.clip = songs[0];
            this.music.loop = true;
            this.music.volume = originalVolume * 0.45f;
            this.music.Play();
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        activeMaterial = new Material(shader) { color = Ready };
        activeMaterial.EnableKeyword("_EMISSION");
        activeMaterial.SetColor(EmissionColor, Ready * 0.38f);
        idleMaterial = new Material(shader) { color = Idle };
        guideMaterial = new Material(shader) { color = Color.Lerp(Idle, Ready, 0.35f) };
        guideMaterial.EnableKeyword("_EMISSION");
        guideMaterial.SetColor(EmissionColor, Ready * 0.12f);

        // Volume / crossfader: a cap that slides away from the player along a lit track to a pink finish line.
        faderStart = new Vector3(1.25f * front, 1.62f, -1.44f) * unit;
        fader = CreatePart("Fader Cap", faderStart, new Vector3(0.36f, 0.20f, 0.38f) * unit);
        AddControl(Fader, fader, new Vector3(0.70f, 0.50f, 0.70f) * unit);
        Vector3 faderEnd = faderStart - Vector3.right * (front * FaderGoal * unit);
        faderTrack = CreatePart("Fader Track", (faderStart + faderEnd) * 0.5f - Vector3.up * (0.10f * unit),
            new Vector3(FaderGoal + 0.30f, 0.02f, 0.12f) * unit);
        faderTrack.GetComponent<Renderer>().sharedMaterial = guideMaterial;
        faderGuide = CreatePart("Fader Finish Line", faderEnd - Vector3.up * (0.09f * unit),
            new Vector3(0.06f, 0.03f, 0.52f) * unit);
        faderGuide.GetComponent<Renderer>().sharedMaterial = activeMaterial;

        // Start / new mix pad and the two track pads along the front edge.
        Vector3 pad = new Vector3(2.75f * front, 1.83f, 0f) * unit;
        AddControl(StartPad, CreatePart("Start Pad", pad + Vector3.up * (0.06f * unit),
            new Vector3(0.86f, 0.30f, 0.90f) * unit), new Vector3(1.0f, 0.55f, 1.05f) * unit);
        for (int i = 0; i < 2; i++)
        {
            Vector3 position = new Vector3(2.75f * front, 1.83f, i == 0 ? -2.45f : 2.45f) * unit;
            AddControl(3 + i, CreatePart("Track " + (i == 0 ? "A" : "B") + " Pad", position + Vector3.up * (0.06f * unit),
                new Vector3(0.86f, 0.30f, 1.0f) * unit), new Vector3(1.0f, 0.55f, 1.15f) * unit);
        }

        // Record: the whole platter is grabbable; the pink marker rides the edge so the turn is visible.
        this.platterCenter = new Vector3(platterCenter.x, 1.88f * unit, -platterCenter.z);
        scratchCueRest = new Vector3(0f, 0f, -1.78f * unit);
        scratchCue = CreatePart("Record Marker", this.platterCenter + scratchCueRest,
            new Vector3(0.34f, 0.11f, 0.22f) * unit);
        controlRenderers[Record] = scratchCue.GetComponent<Renderer>();
        controlRest[Record] = scratchCue.localPosition;
        targets[Record] = AddTarget("Record Grab Area", this.platterCenter, new Vector3(3.70f, 0.40f, 3.70f) * unit);

        float deckScale = Mathf.Max(deck.lossyScale.x, 1e-4f);
        tagOffset = (Vector3.up * TagLift - Vector3.right * (front * TagSetBack)) / deckScale;
        for (int i = 0; i < tags.Length; i++)
            AddTag(i);

        standMarker = CreateStandMarker();

        var panel = new LivingRoomBillboard(rig.transform, "DJ Instructions",
            new Vector2(660, 320), unit * 0.01f, LivingRoomBillboard.Accent);
        djPopup = panel.Transform;
        instructionTitle = panel.AddText("Heading", new Rect(24, 20, 612, 47), 36,
            LivingRoomBillboard.Accent, FontStyle.Bold);
        prompt = panel.AddText("Goal", new Rect(32, 73, 596, 90), 30, LivingRoomBillboard.BodyText);
        meterLabel = panel.AddText("Meter Label", new Rect(42, 164, 576, 20), 17, LivingRoomBillboard.MutedText,
            FontStyle.Bold);
        var track = panel.AddPanel("Progress Track", new Rect(42, 187, 576, 10), LivingRoomBillboard.Track);
        progressFill = LivingRoomBillboard.AddRounded(track, "Progress Fill", LivingRoomBillboard.Accent, 5f).rectTransform;
        progressFill.anchorMin = Vector2.zero;
        progressFill.anchorMax = Vector2.up;
        progressFill.offsetMin = progressFill.offsetMax = Vector2.zero;
        panel.AddPanel("Action Bar", new Rect(26, 211, 608, 55), LivingRoomBillboard.Accent);
        instructionAction = panel.AddText("Next Action", new Rect(39, 216, 582, 45), 28,
            LivingRoomBillboard.AccentInk, FontStyle.Bold);
        navigationHint = panel.AddText("Movement Hint", new Rect(25, 275, 610, 30), 23,
            LivingRoomBillboard.MutedText);
        // Pin the instructions in the air above the back edge of the stand, clear of the decks and hands.
        popupAnchor = new Vector3(-front * (2.75f * unit + 0.18f / deckScale), 1.87f * unit + 0.66f / deckScale, 0f);
        djPopup.localPosition = popupAnchor;
        BuildTrackCards(deckScale);
        for (int hand = 0; hand < 2; hand++)
        {
            var line = new GameObject(hand == 0 ? "Left Track Pointer" : "Right Track Pointer").AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = 0.004f;
            line.endWidth = 0.0015f;
            line.sharedMaterial = activeMaterial;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            pointers[hand] = line;
        }
        fxAudio = rig.AddComponent<AudioSource>();
        fxAudio.playOnAwake = false;
        fxAudio.spatialBlend = 0.5f;
        airHorn = MakeAirHorn();
        bassDrop = MakeBassDrop();
        for (int hand = 0; hand < 2; hand++)
        {
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = hand == 0 ? "Left Fingertip Cursor" : "Right Fingertip Cursor";
            UnityEngine.Object.Destroy(dot.GetComponent<Collider>());
            dot.GetComponent<Renderer>().sharedMaterial = activeMaterial;
            dot.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dot.SetActive(false);
            cursors[hand] = dot.transform;
        }
        ShowStep();
    }

    private void AddControl(int index, Transform part, Vector3 grabSize)
    {
        controlRenderers[index] = part.GetComponent<Renderer>();
        controlRest[index] = part.localPosition;
        targets[index] = AddTarget(part.name + " Grab Area", part.localPosition, grabSize);
    }

    private void AddTag(int index)
    {
        var tag = new LivingRoomBillboard(rig.transform, "Tag " + controlRenderers[index].name,
            new Vector2(300, 96), unit * 0.0062f, LivingRoomBillboard.Accent);
        tags[index] = tag.Transform;
        // Lie flat on top of the booth, just above its highest surface, over parts this step does not use.
        // Text reads upright from where the player stands.
        tags[index].localPosition = TagSpot(index);
        tags[index].localRotation = Quaternion.LookRotation(Vector3.down, Vector3.right * -front);
        tagNames[index] = tag.AddText("Name", new Rect(10, 8, 280, 44), 30, LivingRoomBillboard.Accent, FontStyle.Bold);
        tagHints[index] = tag.AddText("Hint", new Rect(10, 52, 280, 36), 21, LivingRoomBillboard.BodyText);
    }

    private Vector3 TagSpot(int index)
    {
        Vector3 spot = index switch
        {
            Fader => new Vector3(0.60f * front, 0f, 0f),
            StartPad => new Vector3(1.60f * front, 0f, 0f),
            Record => new Vector3(2.15f * front, 0f, platterCenter.z / unit),
            3 => new Vector3(1.60f * front, 0f, -2.45f),
            _ => new Vector3(1.60f * front, 0f, 2.45f),
        };
        return spot * unit + Vector3.up * (1.90f * unit);
    }

    private Transform CreateStandMarker()
    {
        // Find the floor in front of the decks so the player knows where everything is in reach.
        float scale = Mathf.Max(deck.lossyScale.x, 1e-4f);
        float frontEdge = 2.63f * unit + StandDistance / scale;
        Vector3 above = deck.TransformPoint(new Vector3(frontEdge * front, 1.9f * unit, 0f));
        if (!Physics.Raycast(above, Vector3.down, out RaycastHit floor, 4f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
            return null;

        StandSpot = floor.point;
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "DJ Stand Here";
        UnityEngine.Object.Destroy(ring.GetComponent<Collider>());
        ring.GetComponent<Renderer>().sharedMaterial = activeMaterial;
        ring.transform.SetParent(rig.transform, false);
        ring.transform.position = floor.point + Vector3.up * 0.006f;
        ring.transform.localScale = new Vector3(0.42f, 0.004f, 0.42f) / scale;
        return ring.transform;
    }

    private AudioSource CreateDeckAudio(string name)
    {
        var channel = new GameObject(name);
        channel.transform.SetParent(rig.transform, false);
        var source = channel.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2.5f;
        source.maxDistance = 15f;
        return source;
    }

    private Transform CreatePart(string name, Vector3 center, Vector3 scale)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        Collider collider = part.GetComponent<Collider>();
        collider.enabled = false;
        UnityEngine.Object.Destroy(collider);
        part.transform.SetParent(rig.transform, false);
        part.transform.localPosition = center;
        part.transform.localScale = scale;
        return part.transform;
    }

    private BoxCollider AddTarget(string name, Vector3 position, Vector3 size)
    {
        // Trigger volumes only: they mark reach zones without pushing hands or blocking the teleport ray.
        var target = new GameObject(name);
        target.transform.SetParent(rig.transform, false);
        target.transform.localPosition = position;
        var collider = target.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        collider.size = size + Vector3.one * (0.32f * unit);
        return collider;
    }

    private bool Expects(int index)
    {
        if (songs.Length < 2)
            return false;

        return step switch
        {
            Step.PickSongs => index == StartPad && songSelection[0] >= 0 && songSelection[1] >= 0,
            Step.Fader or Step.Crossfade => index == Fader,
            Step.Scratch => index == Record,
            Step.Hype => index >= TrackA,
            _ => true
        };
    }

    private static bool IsPad(int index) => index == StartPad || index >= 3;

    private void Begin(int index, Vector3 point, int hand)
    {
        flash[index] = 1f;
        Pulse(hand, 0.38f, 0.06f);
        if (index >= TrackA)
        {
            TriggerFx(index, hand);
            return;
        }
        if (index == StartPad)
        {
            if (step == Step.Complete)
            {
                songSelection[0] = songSelection[1] = -1;
                nextDeck = 0;
                Advance(Step.PickSongs, hand);
                return;
            }
            faderTravel = 0f;
            music.Stop();
            secondTrack.Stop();
            music.clip = songs[songSelection[0]];
            secondTrack.clip = songs[songSelection[1]];
            music.loop = secondTrack.loop = true;
            secondTrack.volume = 0f;
            SetMusicLevel();
            music.Play();
            scratchTravel = 0f;
            platterOffset = 0f;
            fader.localPosition = faderStart;
            Advance(Step.Fader, hand);
            return;
        }

        held = index;
        owner = hand;
        lastPoint = point;
        lastTick = 0;
    }

    public void Update()
    {
        float dt = Time.deltaTime;
        padCooldown = Mathf.Max(0f, padCooldown - dt);
        UpdateHands();
        if (music != null && adjustingPitch)
        {
            float target = originalPitch * (1f + turnPitch);
            music.pitch = Mathf.Lerp(music.pitch, target, 1f - Mathf.Exp(-dt * 18f));
            if (held != Record && turnPitch == 0f && Mathf.Abs(music.pitch - originalPitch) < 0.001f)
            {
                music.pitch = originalPitch;
                adjustingPitch = false;
            }
        }
        turnPitch = 0f;
        if (step == Step.Complete)
            hype = Mathf.Max(0f, hype - dt * 0.035f);
        CrowdHype = Mathf.Lerp(CrowdHype, hype, 1f - Mathf.Exp(-dt * 3f));
        wildTimer = Mathf.Max(0f, wildTimer - dt);
        UpdateBooth(dt);
        UpdateCards();
        UpdateFeedback(dt);
    }

    private void UpdateHands()
    {
        targets[Fader].transform.localPosition = fader.localPosition;
        nearControl = -1;
        float best = float.MaxValue;
        for (int hand = 0; hand < 2; hand++)
        {
            bool tracked = LivingRoomInput.IsTracked(hand);
            // Either the index trigger or the grip grabs: people reach for whichever feels natural.
            float squeeze = tracked ? LivingRoomInput.Squeeze(hand) : 0f;
            bool pressed = squeeze >= (squeezed[hand] ? 0.30f : 0.55f);
            bool started = pressed && !squeezed[hand];
            squeezed[hand] = pressed;

            if (owner == hand)
            {
                if (pressed)
                    Drag(deck.InverseTransformPoint(LivingRoomInput.Fingertip(hand)));
                else
                    Release();
                continue;
            }
            if (!tracked)
            {
                handNear[hand] = -1;
                padInside[hand] = false;
                continue;
            }

            Vector3 tip = LivingRoomInput.Fingertip(hand);
            int target = ClosestControl(tip, out float distance);
            if (target != handNear[hand])
            {
                handNear[hand] = target;
                if (target >= 0 && held < 0)
                    Pulse(hand, 0.12f, 0.025f);
            }
            if (target >= 0 && distance < best && held < 0)
            {
                best = distance;
                nearControl = target;
            }

            // Pads also press by simply tapping them with a fingertip.
            bool inside = target >= 0 && IsPad(target) && distance <= 0f;
            bool tapped = inside && !padInside[hand] && padCooldown <= 0f;
            padInside[hand] = inside;

            if (held < 0 && target >= 0 && (started || tapped))
            {
                if (IsPad(target))
                    padCooldown = 0.45f;
                Begin(target, deck.InverseTransformPoint(tip), hand);
            }
        }
    }

    private int ClosestControl(Vector3 point, out float distance)
    {
        distance = Reach;
        int nearest = -1;
        for (int i = 0; i < targets.Length; i++)
        {
            if (!targets[i].enabled)
                continue;
            float gap = Vector3.Distance(targets[i].ClosestPoint(point), point);
            if (gap > distance)
                continue;
            distance = gap;
            nearest = i;
        }
        return nearest;
    }

    private void UpdateBooth(float dt)
    {
        bool nearBooth = false;
        bool onSpot = standMarker == null;
        if (camera != null)
        {
            Vector3 offset = camera.transform.position - deck.position;
            offset.y = 0f;
            nearBooth = offset.sqrMagnitude < 2.6f * 2.6f;
            if (standMarker != null)
            {
                Vector3 spot = camera.transform.position - standMarker.position;
                spot.y = 0f;
                onSpot = spot.sqrMagnitude < 0.30f * 0.30f;
                standMarker.gameObject.SetActive(nearBooth && !onSpot);
            }
            var walking = LivingRoomLocomotion.Active;
            if (walking != null)
            {
                // Hold still while working a control, and slow down near the decks for fine positioning.
                walking.Frozen = held >= 0;
                walking.Speed = offset.sqrMagnitude < 1.5f * 1.5f
                    ? LivingRoomLocomotion.BoothSpeed : LivingRoomLocomotion.WalkSpeed;
            }
        }
        navigationHint.text = held >= 0 ? "Let go to move again"
            : !onSpot ? "Left stick: walk onto the pink circle"
            : "Everything is in reach from here";
        nearBoothNow = nearBooth;
        // The booth's menus only appear once the player is actually at the table.
        atTable = false;
        if (camera != null)
        {
            Vector3 spot = (StandSpot ?? deck.position) - camera.transform.position;
            spot.y = 0f;
            atTable = spot.sqrMagnitude < (StandSpot.HasValue ? 0.9f * 0.9f : 1.3f * 1.3f);
        }
        if (djPopup.gameObject.activeSelf != atTable)
            djPopup.gameObject.SetActive(atTable);
        if (atTable && camera != null)
        {
            // Stay put above the stand, only turning to face the player.
            Vector3 facing = djPopup.position - camera.transform.position;
            facing.y = 0f;
            if (facing.sqrMagnitude > 0.0001f)
                djPopup.rotation = Quaternion.LookRotation(facing, Vector3.up);
        }
    }

    private void UpdateFeedback(float dt)
    {
        float progress = step switch
        {
            Step.Fader or Step.Crossfade or Step.Complete => Mathf.Clamp01(faderTravel / (unit * FaderGoal)),
            Step.Scratch => Mathf.Clamp01(scratchTravel / ScratchGoalDegrees),
            Step.PickSongs => (songSelection[0] >= 0 ? 0.5f : 0f) + (songSelection[1] >= 0 ? 0.5f : 0f),
            _ => 0f
        };
        // Players who learned "point and pull the trigger" on the track cards try the same on the deck.
        // Deck controls need a real touch, so say so when a trigger pull at the table reaches nothing.
        bool cardsLoadable = step == Step.PickSongs && (songSelection[0] < 0 || songSelection[1] < 0);
        reachHint = Mathf.Max(0f, reachHint - dt);
        reachHintBlocked = Mathf.Max(0f, reachHintBlocked - dt);
        for (int hand = 0; hand < 2; hand++)
        {
            bool pulled = LivingRoomInput.Trigger(hand) >= (reachTrigger[hand] ? 0.30f : 0.60f);
            if (pulled && !reachTrigger[hand] && atTable && held < 0 && nearControl < 0 && !cardsLoadable
                && reachHintBlocked <= 0f)
                reachHint = 3f;
            reachTrigger[hand] = pulled;
        }

        bool showingHype = step is Step.Hype or Step.Complete;
        progressFill.anchorMax = new Vector2(showingHype ? hype : progress, 1f);
        // Name the bar so the crowd hype meter is not mistaken for unfinished progress.
        meterLabel.text = showingHype ? $"CROWD HYPE  {Mathf.RoundToInt(hype * 100f)}%"
            : step == Step.PickSongs ? "TRACKS LOADED" : "STEP PROGRESS";

        scratchCue.localPosition = platterCenter + Quaternion.AngleAxis(platterOffset, Vector3.up) * scratchCueRest;
        scratchCue.localRotation = Quaternion.AngleAxis(platterOffset, Vector3.up);
        controlRest[Record] = scratchCue.localPosition;

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4.2f);
        for (int i = 0; i < controlRenderers.Length; i++)
        {
            flash[i] = Mathf.MoveTowards(flash[i], 0f, dt * 5f);
            bool expected = Expects(i);
            controlRenderers[i].sharedMaterial = expected ? activeMaterial : idleMaterial;
            if (!expected)
            {
                controlRenderers[i].SetPropertyBlock(null);
                continue;
            }
            float glow = i == held ? 1.4f : i == nearControl ? 1.0f : 0.22f + 0.32f * pulse;
            controlGlow.SetColor(EmissionColor, Ready * Mathf.Max(glow, flash[i] * 1.8f));
            controlRenderers[i].SetPropertyBlock(controlGlow);
            if (IsPad(i))
            {
                // Pads dip when pressed so taps feel physical.
                controlRenderers[i].transform.localPosition = controlRest[i] - Vector3.up * (flash[i] * 0.10f * unit);
            }
        }

        UpdateTags();
        UpdateCursors();
        UpdateGuide(dt);

        if (wildTimer > 0f)
        {
            SetActionText("THE CROWD IS GOING WILD!");
        }
        else if (held == Fader)
        {
            int percent = Mathf.RoundToInt(progress * 100f);
            SetActionText(step is Step.Crossfade or Step.Complete ? $"A {100 - percent}%   ·   B {percent}%"
                : $"VOLUME {percent}%");
            Tick(Mathf.FloorToInt(progress * 10f), 0.16f);
        }
        else if (held == Record)
        {
            SetActionText(step == Step.Complete ? "SCRATCHING"
                : $"SCRATCH {Mathf.Min(100, Mathf.RoundToInt(progress * 100f))}%");
            Tick(Mathf.FloorToInt(scratchTravel / 15f), 0.12f);
        }
        else
        {
            SetActionText(nearControl == Fader ? "IN REACH · SQUEEZE TO GRAB"
                : nearControl == Record ? "IN REACH · SQUEEZE AND RUB"
                : nearControl >= 0 ? "IN REACH · TAP OR SQUEEZE"
                : reachHint > 0f ? "REACH OUT AND TOUCH THE GLOWING CONTROL"
                : step == Step.Complete ? $"CROWD HYPE {Mathf.RoundToInt(hype * 100f)}%"
                : step == Step.Hype && fxPadsHit == 1 ? "NICE! NOW TAP BASS DROP"
                : step == Step.Hype && fxPadsHit == 2 ? "NICE! NOW TAP AIR HORN"
                : actionHint);
        }
    }

    private void UpdateTags()
    {
        for (int i = 0; i < tags.Length; i++)
        {
            bool show = Expects(i);
            if (tags[i].gameObject.activeSelf != show)
                tags[i].gameObject.SetActive(show);
            if (!show)
                continue;

            tagHints[i].text = i == held
                ? (i == Fader ? "PUSH AWAY FROM YOU" : "RUB BACK AND FORTH")
                : i == nearControl
                    ? (IsPad(i) ? "TAP OR SQUEEZE" : "SQUEEZE TO GRAB")
                    : i >= TrackA ? "TAP FOR FX"
                    : IsPad(i) ? "TOUCH WITH FINGERTIP"
                    : "REACH HERE";
        }
        tagNames[Fader].text = step == Step.Fader ? "VOLUME" : "CROSSFADER";
        tagNames[StartPad].text = step == Step.Complete ? "NEW MIX" : "START MIX";
        tagNames[Record].text = "SCRATCH";
        tagNames[TrackA].text = "AIR HORN";
        tagNames[TrackB].text = "BASS DROP";
    }

    private void UpdateCursors()
    {
        // A glowing dot on each fingertip shows exactly which point touches the controls.
        for (int hand = 0; hand < 2; hand++)
        {
            bool show = nearBoothNow && LivingRoomInput.IsTracked(hand);
            if (cursors[hand].gameObject.activeSelf != show)
                cursors[hand].gameObject.SetActive(show);
            if (!show)
                continue;
            bool inReach = handNear[hand] >= 0 || owner == hand;
            cursors[hand].position = LivingRoomInput.Fingertip(hand);
            cursors[hand].localScale = Vector3.one * (inReach ? 0.018f : 0.010f);
        }
    }

    private void UpdateGuide(float dt)
    {
        bool busy = held >= 0 || handNear[0] >= 0 || handNear[1] >= 0;
        idleTime = busy ? 0f : idleTime + dt;
        int control = step switch
        {
            Step.PickSongs => Expects(StartPad) ? StartPad : -1,
            Step.Fader or Step.Crossfade => Fader,
            Step.Scratch => Record,
            Step.Hype => TrackA,
            _ => -1
        };
        bool want = atTable && control >= 0 && songs.Length >= 2 && !busy && idleTime > 2.0f;
        if (want && guideHand == null)
            CreateGuideHand();
        guideAlpha = Mathf.MoveTowards(guideAlpha, want ? 0.7f : 0f, dt * 2.5f);
        if (guideHand == null)
            return;
        bool visible = guideAlpha > 0.01f;
        if (guideHand.activeSelf != visible)
            guideHand.SetActive(visible);
        if (!visible)
        {
            guideClock = 0f;
            return;
        }
        guideClock += dt;
        Color tint = Ready;
        tint.a = guideAlpha;
        ghostMaterial.SetColor("_BaseColor", tint);

        // Demonstrate the move: tap the pad, push the slider away, or rub the record.
        float scale = Mathf.Max(deck.lossyScale.x, 1e-4f);
        Vector3 local;
        if (control == Fader)
        {
            float t = Mathf.Repeat(guideClock / 2.2f, 1f);
            float slide = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.7f));
            local = faderStart + Vector3.up * (0.14f * unit) - Vector3.right * (front * FaderGoal * unit * slide);
        }
        else if (control == Record)
        {
            float swing = Mathf.Sin(guideClock * Mathf.PI * 2f / 1.3f) * 28f;
            local = platterCenter + Quaternion.AngleAxis(swing, Vector3.up) * scratchCueRest + Vector3.up * (0.10f * unit);
        }
        else
        {
            float press = 0.5f + 0.5f * Mathf.Cos(guideClock * Mathf.PI * 2f / 1.3f);
            local = controlRest[control] + Vector3.up * (0.20f * unit + press * 0.05f / scale);
        }
        Vector3 target = deck.TransformPoint(local);
        // Pose the hand relative to the viewer: reaching in from the side and tilted so its back faces
        // the camera, which reads clearly as a hand instead of a foreshortened blob.
        Vector3 eye = camera != null ? camera.transform.position : target - deck.TransformDirection(Vector3.right * -front);
        Vector3 view = target - eye;
        view.y = 0f;
        view = view.sqrMagnitude > 1e-4f ? view.normalized : Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, view).normalized;
        // Shown in profile across the player's view, pointing down at the control with the back of the
        // hand turned toward the player's eyes, so the whole hand is visible from where they stand.
        Vector3 fingers = (-side * 0.8f + Vector3.down * 0.6f).normalized;
        Vector3 back = Vector3.ProjectOnPlane(eye - target, fingers).normalized;
        guideHand.transform.rotation = Quaternion.LookRotation(fingers, back) * Quaternion.Inverse(guidePalmLocal);
        guideHand.transform.position += target - guideTip.position;
    }

    private void CreateGuideHand()
    {
        LivingRoomHands hands = LivingRoomInput.Hands;
        if (hands == null || !hands.Ready)
            return;
        if (ghostMaterial == null)
        {
            ghostMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Guide Hand Ghost" };
            ghostMaterial.SetFloat("_Surface", 1f);
            ghostMaterial.SetFloat("_Blend", 0f);
            ghostMaterial.SetFloat("_ZWrite", 0f);
            ghostMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            ghostMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            ghostMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ghostMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        guideHand = hands.CreatePointingGuide(1, ghostMaterial, out guideTip, out Transform palm);
        if (guideHand == null)
            return;
        if (guideTip == null || palm == null)
        {
            UnityEngine.Object.Destroy(guideHand);
            guideHand = null;
            return;
        }
        guidePalmLocal = Quaternion.Inverse(guideHand.transform.rotation) * palm.rotation;
        guideHand.SetActive(false);
    }

    private void Tick(int bucket, float strength)
    {
        if (bucket == lastTick)
            return;
        lastTick = bucket;
        Pulse(owner, strength, 0.02f);
        if (step >= Step.Crossfade)
            AddHype(held == Fader ? 0.03f : 0.02f);
    }

    private static void Pulse(int hand, float amplitude, float duration)
    {
        if (hand < 0)
            return;
        LivingRoomInput.Haptic(hand, amplitude, duration);
    }

    private void SetActionText(string value)
    {
        instructionAction.text = value;
    }

    private void Drag(Vector3 point)
    {
        if (held == Fader)
        {
            // Any push away from the player moves the cap; sideways wobble is ignored.
            faderTravel = Mathf.Clamp(faderTravel - (point.x - lastPoint.x) * front * 1.35f, 0f, unit);
            fader.localPosition = faderStart - Vector3.right * (faderTravel * front);
            float blend = Mathf.Clamp01(faderTravel / (unit * FaderGoal));
            if (step is Step.Crossfade or Step.Complete)
            {
                music.volume = originalVolume * (1f - blend);
                secondTrack.volume = originalSecondVolume * blend;
                if (blend >= 1f && step == Step.Crossfade)
                    Advance(Step.Hype, owner);
            }
            else
            {
                SetMusicLevel();
                if (blend >= 1f)
                    Advance(Step.Scratch, owner);
            }
        }
        else if (held == Record)
        {
            // Hand travel around the platter turns it; a minimum lever arm keeps rubs near the label working.
            Vector3 from = Vector3.ProjectOnPlane(lastPoint - platterCenter, Vector3.up);
            Vector3 to = Vector3.ProjectOnPlane(point - platterCenter, Vector3.up);
            float radius = Mathf.Max(from.magnitude, 1.2f * unit);
            Vector3 tangent = Vector3.Cross(Vector3.up, from.sqrMagnitude > 1e-6f ? from.normalized : Vector3.forward);
            float delta = Mathf.Clamp(Vector3.Dot(to - from, tangent) / radius * Mathf.Rad2Deg, -25f, 25f);
            platterOffset = Mathf.Repeat(platterOffset + delta, 360f);
            scratchTravel += Mathf.Abs(delta);
            adjustingPitch = true;
            turnPitch = Mathf.Clamp(delta / Mathf.Max(Time.deltaTime, 0.005f) / 360f, -0.42f, 0.42f);
            if (scratchTravel >= ScratchGoalDegrees && step == Step.Scratch)
                FinishScratch();
        }
        lastPoint = point;
    }

    private void FinishScratch()
    {
        int hand = owner;
        faderTravel = 0f;
        fader.localPosition = faderStart;
        secondTrack.Play();
        Advance(Step.Crossfade, hand);
    }

    private void Advance(Step next, int hand)
    {
        bool completed = next != Step.PickSongs && next > step;
        step = next;
        if (next == Step.Hype)
            fxPadsHit = 0;
        Release();
        if (completed)
        {
            // A strong double buzz on both hands marks a finished step.
            Pulse(0, 0.55f, 0.12f);
            Pulse(1, 0.55f, 0.12f);
        }
        else
        {
            Pulse(hand, 0.3f, 0.05f);
        }
        ShowStep();
    }

    private void Release()
    {
        held = -1;
        owner = -1;
    }

    private void ShowStep()
    {
        for (int i = 0; i < targets.Length; i++)
            targets[i].enabled = Expects(i);
        bool faderStep = step is Step.Fader or Step.Crossfade;
        faderGuide.gameObject.SetActive(faderStep);
        faderTrack.gameObject.SetActive(faderStep || step == Step.Complete);
        (string heading, string goal, string action) = songs.Length < 2
            ? ("DJ BOOTH", "Two tracks are needed to start a mix.", "TRACKS UNAVAILABLE")
            : step switch
        {
            Step.PickSongs when songSelection[0] < 0 => ("LOAD DECK A",
                "Point at a floating track and pull the trigger.\nThat song goes on Deck A.", "POINT + PULL TRIGGER"),
            Step.PickSongs when songSelection[1] < 0 => ("LOAD DECK B",
                "Now pick a second track for Deck B.\nYou will mix from A into B.", "POINT + PULL TRIGGER"),
            Step.PickSongs => ("READY TO MIX",
                $"A: {TrackLabel(0)}   B: {TrackLabel(1)}\nLook down and tap START MIX on the deck.", "TAP START MIX"),
            Step.Fader => ("STEP 1 OF 4  ·  VOLUME",
                "Grab the glowing slider with trigger or grip.\nPush it away from you to the pink line.", "GRAB + PUSH AWAY"),
            Step.Scratch => ("STEP 2 OF 4  ·  SCRATCH",
                "Grab the record by the pink marker.\nRub it back and forth.", "GRAB + RUB BACK AND FORTH"),
            Step.Crossfade => ("STEP 3 OF 4  ·  MIX IN B",
                "Grab the slider again.\nPush it to the pink line to fade into Deck B.", "GRAB + PUSH AWAY"),
            Step.Hype => ("STEP 4 OF 4  ·  HYPE THE CROWD",
                "Tap AIR HORN and BASS DROP\non the front edge of the deck.", "TAP THE FX PADS"),
            _ => ("YOU'RE THE DJ!",
                "Mix, scratch and hit the FX pads to keep\nthe crowd hyped. NEW MIX picks new tracks.", "KEEP THE HYPE UP")
        };
        instructionTitle.text = heading;
        prompt.text = goal;
        actionHint = action;
        SetActionText(action);
    }

    private void BuildTrackCards(float deckScale)
    {
        // One floating card per song, in a row above the back half of the booth.
        const float cardWidth = 0.20f;
        float cardScale = cardWidth / 300f / deckScale;
        for (int i = 0; i < songs.Length; i++)
        {
            var card = new LivingRoomBillboard(rig.transform, "Track Card " + (i + 1), new Vector2(300, 170),
                cardScale, LivingRoomBillboard.Accent);
            float across = (i - (songs.Length - 1) * 0.5f) * 0.25f / deckScale;
            card.Transform.localPosition = new Vector3(-front * 0.9f * unit, 1.87f * unit + 0.30f / deckScale, across);
            Text badge = card.AddText("Deck", new Rect(16, 10, 268, 38), 26, LivingRoomBillboard.Accent, FontStyle.Bold);
            Text title = card.AddText("Song", new Rect(16, 50, 268, 70), 34, LivingRoomBillboard.BodyText, FontStyle.Bold);
            Text hint = card.AddText("Hint", new Rect(16, 124, 268, 36), 20, LivingRoomBillboard.MutedText);
            title.text = songs[i].name;
            var background = card.Transform.Find("Background").GetComponent<Image>();
            cards.Add((card.Transform, background, badge, title, hint));
            card.Transform.gameObject.SetActive(false);
        }
    }

    private void UpdateCards()
    {
        bool show = atTable && step == Step.PickSongs && songs.Length >= 2;
        int[] hover = { -1, -1 };
        float[] hoverDistance = { 0f, 0f };
        for (int hand = 0; hand < 2; hand++)
        {
            LineRenderer line = pointers[hand];
            Transform controller = LivingRoomInput.Controller(hand);
            bool tracked = show && controller != null && LivingRoomInput.IsTracked(hand) && held < 0;
            float trigger = tracked ? LivingRoomInput.Trigger(hand) : 0f;
            bool pressed = trigger >= (pointerTrigger[hand] ? 0.30f : 0.60f);
            bool clicked = pressed && !pointerTrigger[hand];
            pointerTrigger[hand] = pressed;
            if (!tracked)
            {
                line.enabled = false;
                continue;
            }

            // Point with the controller like a laser; touching a card with a fingertip also works.
            Ray aim = LivingRoomInput.AimRay(hand);
            Vector3 origin = aim.origin;
            Vector3 direction = aim.direction;
            Vector3 tip = LivingRoomInput.Fingertip(hand);
            float best = 3f;
            bool touched = false;
            for (int c = 0; c < cards.Count; c++)
            {
                RectTransform card = cards[c].root;
                if (!card.gameObject.activeSelf)
                    continue;
                Vector3 local = card.InverseTransformPoint(tip);
                Vector2 half = card.sizeDelta * 0.5f;
                float depth = Mathf.Abs(Vector3.Dot(tip - card.position, card.forward));
                if (depth < 0.035f && Mathf.Abs(local.x) < half.x && Mathf.Abs(local.y) < half.y)
                {
                    hover[hand] = c;
                    hoverDistance[hand] = 0f;
                    touched = true;
                    break;
                }
                var plane = new Plane(card.forward, card.position);
                if (!plane.Raycast(new Ray(origin, direction), out float distance) || distance <= 0f || distance >= best)
                    continue;
                local = card.InverseTransformPoint(origin + direction * distance);
                if (Mathf.Abs(local.x) < half.x && Mathf.Abs(local.y) < half.y)
                {
                    best = distance;
                    hover[hand] = c;
                    hoverDistance[hand] = distance;
                }
            }
            bool tapped = touched && !cardTouch[hand];
            cardTouch[hand] = touched;
            line.enabled = !touched;
            line.SetPosition(0, origin);
            line.SetPosition(1, origin + direction * (hover[hand] >= 0 ? hoverDistance[hand] : 0.6f));
            if (hover[hand] >= 0 && (clicked || tapped))
                LoadTrack(hover[hand], hand);
        }

        for (int c = 0; c < cards.Count; c++)
        {
            var card = cards[c];
            if (card.root.gameObject.activeSelf != show)
                card.root.gameObject.SetActive(show);
            if (!show)
                continue;
            if (camera != null)
            {
                Vector3 facing = card.root.position - camera.transform.position;
                facing.y = 0f;
                if (facing.sqrMagnitude > 1e-4f)
                    card.root.rotation = Quaternion.LookRotation(facing, Vector3.up);
            }
            int deckSlot = songSelection[0] == c ? 0 : songSelection[1] == c ? 1 : -1;
            bool hovered = hover[0] == c || hover[1] == c;
            card.background.color = hovered ? LivingRoomBillboard.Pressed
                : deckSlot >= 0 ? new Color(0.20f, 0.08f, 0.16f) : LivingRoomBillboard.Surface;
            card.badge.text = deckSlot == 0 ? "DECK A" : deckSlot == 1 ? "DECK B" : "";
            card.hint.text = deckSlot >= 0 ? "LOADED" : hovered ? "PULL TRIGGER TO LOAD"
                : "LOAD INTO DECK " + (nextDeck == 0 ? "A" : "B");
        }
    }

    private void LoadTrack(int song, int hand)
    {
        // The trigger pull that loaded this track must not also count as a missed reach.
        reachHintBlocked = 0.5f;
        if (songSelection[1 - nextDeck] == song)
            songSelection[1 - nextDeck] = -1;
        songSelection[nextDeck] = song;
        // Fill whichever deck is still empty next, otherwise alternate.
        nextDeck = songSelection[1 - nextDeck] < 0 ? 1 - nextDeck : 1 - nextDeck;
        Pulse(hand, 0.4f, 0.06f);
        // Preview the picked song quietly so the choice is audible.
        music.Stop();
        music.clip = songs[song];
        music.loop = true;
        music.pitch = originalPitch;
        music.volume = originalVolume * 0.45f;
        music.Play();
        ShowStep();
    }

    private void TriggerFx(int index, int hand)
    {
        fxAudio.PlayOneShot(index == TrackA ? airHorn : bassDrop, 0.9f);
        Pulse(hand, index == TrackA ? 0.5f : 0.8f, index == TrackA ? 0.15f : 0.35f);
        AddHype(index == TrackA ? 0.15f : 0.25f);
        // Step 4 asks for both pads, so it finishes only once AIR HORN and BASS DROP have each been hit.
        if (step != Step.Hype)
            return;
        fxPadsHit |= index == TrackA ? 1 : 2;
        if (fxPadsHit == 3)
            Advance(Step.Complete, hand);
    }

    private void AddHype(float amount)
    {
        hype = Mathf.Clamp01(hype + amount);
        if (hype >= 0.95f && !wentWild)
        {
            wentWild = true;
            wildTimer = 3f;
            Pulse(0, 0.6f, 0.2f);
            Pulse(1, 0.6f, 0.2f);
        }
        else if (hype < 0.6f)
        {
            wentWild = false;
        }
    }

    private static AudioClip MakeAirHorn()
    {
        // Three brassy blasts: a detuned sawtooth chord with a slight droop at the end of each blast.
        const int rate = 22050;
        float[] starts = { 0f, 0.22f, 0.44f };
        float[] lengths = { 0.16f, 0.16f, 0.55f };
        var samples = new float[(int)(rate * 1.05f)];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate, value = 0f;
            for (int b = 0; b < starts.Length; b++)
            {
                float local = t - starts[b];
                if (local < 0f || local > lengths[b])
                    continue;
                float envelope = Mathf.Min(local * 60f, 1f) * Mathf.Min((lengths[b] - local) * 30f, 1f);
                float droop = 1f - Mathf.Max(0f, local - lengths[b] + 0.1f) * 0.6f;
                foreach (float f in new[] { 466f, 587f, 698f, 470f })
                    value += (Mathf.Repeat(t * f * droop, 1f) * 2f - 1f) * 0.22f * envelope;
            }
            samples[i] = (float)System.Math.Tanh(value * 1.6f) * 0.8f;
        }
        AudioClip clip = AudioClip.Create("Air horn", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static AudioClip MakeBassDrop()
    {
        // A deep falling boom with a short impact click.
        const int rate = 22050;
        var samples = new float[(int)(rate * 1.6f)];
        var noise = new System.Random(7);
        float phase = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            float frequency = 120f * Mathf.Exp(-t * 1.4f) + 36f;
            phase += frequency / rate;
            float boom = Mathf.Sin(phase * Mathf.PI * 2f) * Mathf.Exp(-t * 1.1f) * Mathf.Min(t * 200f, 1f);
            float click = (float)(noise.NextDouble() * 2 - 1) * Mathf.Exp(-t * 60f) * 0.5f;
            samples[i] = (float)System.Math.Tanh((boom + click) * 2.2f) * 0.85f;
        }
        AudioClip clip = AudioClip.Create("Bass drop", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private string TrackLabel(int slot)
    {
        int song = songSelection[slot];
        string title = song >= 0 && song < songs.Length ? songs[song].name : "-";
        return title.Length > 18 ? title.Substring(0, 17) + "..." : title;
    }

    private void SetMusicLevel()
    {
        if (music != null)
            music.volume = originalVolume * Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(faderTravel / (unit * FaderGoal)));
    }

    public void Dispose()
    {
        if (LivingRoomLocomotion.Active != null)
            LivingRoomLocomotion.Active.Frozen = false;
        StandSpot = null;
        CrowdHype = 0f;
        foreach (LineRenderer line in pointers)
        {
            if (line != null)
                UnityEngine.Object.Destroy(line.gameObject);
        }
        UnityEngine.Object.Destroy(airHorn);
        UnityEngine.Object.Destroy(bassDrop);
        if (music != null)
        {
            music.Stop();
            music.clip = originalClip;
            music.loop = originalLoop;
            music.volume = originalVolume;
            music.pitch = originalPitch;
        }
        if (secondTrack != null)
        {
            secondTrack.Stop();
            secondTrack.clip = originalSecondClip;
            secondTrack.loop = originalSecondLoop;
            secondTrack.volume = originalSecondVolume;
        }
        UnityEngine.Object.Destroy(rig);
        UnityEngine.Object.Destroy(activeMaterial);
        UnityEngine.Object.Destroy(idleMaterial);
        UnityEngine.Object.Destroy(guideMaterial);
        if (ghostMaterial != null)
            UnityEngine.Object.Destroy(ghostMaterial);
        if (guideHand != null)
            UnityEngine.Object.Destroy(guideHand);
        foreach (Transform dot in cursors)
        {
            if (dot != null)
                UnityEngine.Object.Destroy(dot.gameObject);
        }
    }
}


internal sealed class LivingRoomBillboard
{
    // Shared menu palette: slate plate, thin hot pink outline, dark surface, pink headings and pill buttons.
    internal static readonly Color Plate = new Color(0.149f, 0.192f, 0.220f);
    internal static readonly Color Surface = new Color(0.067f, 0.106f, 0.133f);
    internal static readonly Color Accent = new Color(1f, 0.243f, 0.651f);
    internal static readonly Color AccentInk = new Color(0.145f, 0.024f, 0.086f);
    internal static readonly Color BodyText = new Color(0.93f, 0.94f, 0.95f);
    internal static readonly Color MutedText = new Color(0.62f, 0.67f, 0.71f);
    internal static readonly Color Track = new Color(0.16f, 0.21f, 0.25f);
    internal static readonly Color Pressed = new Color(0.34f, 0.06f, 0.20f);

    private const int SpriteRadius = 32;
    private static Sprite roundedSprite;

    private readonly Vector2 size;
    private readonly RectTransform content;

    internal RectTransform Transform { get; }

    internal LivingRoomBillboard(UnityEngine.Transform parent, string name, Vector2 size, float scale, Color accent)
    {
        this.size = size;
        var canvas = new GameObject(name, typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        Transform = canvas.GetComponent<RectTransform>();
        Transform.SetParent(parent, false);
        Transform.sizeDelta = size;
        Transform.localScale = Vector3.one * scale;

        float shortSide = Mathf.Min(size.x, size.y);
        float radius = Mathf.Clamp(shortSide * 0.075f, 8f, 26f);
        float inset = Mathf.Clamp(shortSide * 0.035f, 4f, 13f);
        float line = Mathf.Clamp(shortSide * 0.009f, 1.5f, 3f);

        var plate = AddRounded(Transform, "Frame", Plate, radius);
        plate.rectTransform.sizeDelta = size;
        Inset(AddRounded(Transform, "Outline", accent, radius - inset * 0.5f).rectTransform, inset);

        var background = AddRounded(Transform, "Background", Surface, radius - inset * 0.5f - line);
        content = background.rectTransform;
        Inset(content, inset + line);
        background.gameObject.AddComponent<RectMask2D>();
    }

    internal RectTransform AddPanel(string name, Rect bounds, Color color)
    {
        // Every panel is a pill, so progress tracks and action bars match the menu's rounded buttons.
        RectTransform rect = AddRounded(content, name, color, bounds.height * 0.5f).rectTransform;
        Place(rect, bounds);
        return rect;
    }

    internal Text AddText(string name, Rect bounds, int fontSize, Color color, FontStyle style = FontStyle.Normal)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        text.rectTransform.SetParent(content, false);
        Place(text.rectTransform, bounds);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = Mathf.Max(14, fontSize - 15);
        text.resizeTextMaxSize = fontSize;
        text.raycastTarget = false;
        return text;
    }

    internal static Image AddGraphic(UnityEngine.Transform parent, string name, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    internal static Image AddRounded(UnityEngine.Transform parent, string name, Color color, float radius)
    {
        Image image = AddGraphic(parent, name, color);
        image.sprite = RoundedSprite;
        image.type = Image.Type.Sliced;
        // A world-space canvas maps one sprite pixel to one canvas unit at multiplier 1.
        image.pixelsPerUnitMultiplier = SpriteRadius / Mathf.Max(1f, radius);
        return image;
    }

    private static Sprite RoundedSprite
    {
        get
        {
            if (roundedSprite != null)
                return roundedSprite;
            const int size = SpriteRadius * 2 + 4;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Menu Rounded Rect",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float inner = half - SpriteRadius;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - inner, 0f);
                float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - inner, 0f);
                float alpha = Mathf.Clamp01(SpriteRadius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            float border = SpriteRadius + 1;
            roundedSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f,
                0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            roundedSprite.name = texture.name;
            return roundedSprite;
        }
    }

    private static void Inset(RectTransform rect, float amount)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(amount, amount);
        rect.offsetMax = new Vector2(-amount, -amount);
    }

    private void Place(RectTransform rect, Rect bounds)
    {
        // Convert the panel's reference-pixel coordinates to anchors in the masked background.
        rect.anchorMin = new Vector2(bounds.xMin / size.x, 1f - bounds.yMax / size.y);
        rect.anchorMax = new Vector2(bounds.xMax / size.x, 1f - bounds.yMin / size.y);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}


// Places a billboard in clear space near the player's gaze when its message changes, then fades it away.
internal sealed class LivingRoomPopup
{
    // Gaze-relative (yaw, pitch) slots in priority order: above the gaze first so hands and props stay visible.
    private static readonly Vector2[] Slots =
    {
        new Vector2(0f, 17f), new Vector2(30f, 6f), new Vector2(-30f, 6f),
        new Vector2(22f, 20f), new Vector2(-22f, 20f), new Vector2(0f, -26f),
    };
    private const float Distance = 1.05f;
    private const float MinDistance = 0.5f;
    private const float FollowAngle = 40f;
    private const float FadeSpeed = 3.5f;
    // Closest a popup may come when something (a door, a wall) leaves little room; it shrinks to match.
    private const float TightDistance = 0.28f;
    // If the player is still on the same step this long after the popup faded, show it again.
    private const float ReminderDelay = 14f;

    private readonly RectTransform popup;
    private float hiddenFor;
    private float placedDistance = Distance;
    private readonly CanvasGroup group;
    private readonly float worldWidth;
    private readonly float halfHeight;
    private readonly RaycastHit[] hits = new RaycastHit[16];
    private string shownKey;
    private bool wasWanted;
    private float remaining;
    private Vector3 target;

    internal LivingRoomPopup(RectTransform popup, float worldWidth)
    {
        this.popup = popup;
        this.worldWidth = worldWidth;
        halfHeight = worldWidth * popup.sizeDelta.y / popup.sizeDelta.x * 0.5f;
        group = popup.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
        popup.gameObject.SetActive(false);
    }

    /// <param name="wanted">Whether the current situation calls for this popup at all.</param>
    /// <param name="key">The message identity; a new key shows the popup again.</param>
    internal void Update(bool wanted, string key, Camera camera, float dt)
    {
        if (camera == null)
            return;
        // A player who is still stuck on the same step gets the instructions again after a while.
        hiddenFor = wanted && remaining <= 0f ? hiddenFor + dt : 0f;
        bool remind = hiddenFor >= ReminderDelay;
        if (wanted && (!wasWanted || key != shownKey || remind))
        {
            shownKey = key;
            remaining = Mathf.Clamp(4f + key.Length * 0.05f, 5f, 11f);
            hiddenFor = 0f;
            Place(camera.transform, snap: group.alpha < 0.05f);
        }
        wasWanted = wanted;

        bool visible = wanted && remaining > 0f;
        if (visible)
        {
            remaining -= dt;
            Vector3 toPopup = target - camera.transform.position;
            float away = Vector3.Angle(camera.transform.forward, toPopup);
            if (away > FollowAngle || toPopup.magnitude > placedDistance * 1.6f + 0.2f)
                Place(camera.transform, snap: false);
        }

        group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, dt * FadeSpeed);
        bool active = group.alpha > 0f;
        if (popup.gameObject.activeSelf != active)
            popup.gameObject.SetActive(active);
        if (!active)
            return;

        popup.position = Vector3.Lerp(popup.position, target, 1f - Mathf.Exp(-dt * 7f));
        Vector3 facing = popup.position - camera.transform.position;
        if (facing.sqrMagnitude > 0.0001f)
            popup.rotation = Quaternion.LookRotation(facing, Vector3.up);
    }

    private void Place(Transform head, bool snap)
    {
        Vector3 forward = head.forward;
        // Keep the frame level even when the player looks straight down at the decks.
        Quaternion gaze = Quaternion.LookRotation(forward, Vector3.up);
        var origin = head.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
        Transform ignore = origin != null ? origin.transform : head;
        float bestDistance = -1f;
        Vector3 best = Vector3.zero;
        // Fallback when every slot is blocked closer than MinDistance (e.g. standing at a door).
        float tightDistance = -1f;
        Vector3 tight = Vector3.zero;
        foreach (Vector2 slot in Slots)
        {
            Vector3 direction = gaze * Quaternion.Euler(-slot.y, slot.x, 0f) * Vector3.forward;
            float clear = ClearDistance(head.position, direction, ignore);
            float distance = Mathf.Min(Distance, clear - 0.08f);
            if (distance >= Distance - 0.001f)
            {
                best = head.position + direction * Distance;
                bestDistance = Distance;
                break;
            }
            if (distance > bestDistance && distance >= MinDistance)
            {
                bestDistance = distance;
                best = head.position + direction * distance;
            }
            float squeezed = Mathf.Max(TightDistance, clear - 0.05f);
            if (squeezed > tightDistance)
            {
                tightDistance = squeezed;
                tight = head.position + direction * squeezed;
            }
        }
        if (bestDistance < 0f)
        {
            bestDistance = tightDistance;
            best = tight;
        }
        target = best;
        placedDistance = bestDistance;

        // Scale with distance so the popup always looks the same size, however close it has to sit.
        float scale = worldWidth * Mathf.Min(1f, bestDistance / Distance) / popup.sizeDelta.x;
        float parentScale = popup.parent != null ? popup.parent.lossyScale.x : 1f;
        popup.localScale = Vector3.one * (scale / Mathf.Max(parentScale, 1e-5f));
        if (snap)
            popup.position = target;
    }

    private float ClearDistance(Vector3 origin, Vector3 direction, Transform ignore)
    {
        // Sweep roughly the popup's half-height so it does not cover or clip into nearby objects.
        int count = Physics.SphereCastNonAlloc(origin, Mathf.Min(halfHeight, 0.15f), direction, hits,
            Distance + 0.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Transform hit = hits[i].transform;
            if (hit.IsChildOf(ignore) || hit.IsChildOf(popup))
                continue;
            if (hits[i].distance <= 0f)
                continue;
            nearest = Mathf.Min(nearest, hits[i].distance);
        }
        return nearest;
    }
}
