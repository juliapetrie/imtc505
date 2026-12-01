using System.Collections.Generic;
using UnityEngine;

public sealed class LivingRoomDJ : MonoBehaviour
{
    [SerializeField, Min(0f)] private float platterRpm = 33.33f;
    [SerializeField, Min(1f)] private float demoBpm = 120f;
    [SerializeField, Range(0f, 0.4f)] private float speakerTravel = 0.22f;
    [Tooltip("Optional. Leave empty to react to the scene's audio mix.")]
    [SerializeField] private AudioSource musicSource;
    [Tooltip("Optional second track. Assign a separate AudioSource with a clip to unlock the crossfade step.")]
    [SerializeField] private AudioSource secondMusicSource;
    [SerializeField] private AudioClip baseTrack;
    [SerializeField, Range(0f, 1f)] private float houseMusicVolume = 0.70f;
    [SerializeField] private AudioClip crowdChatter;
    [SerializeField, Range(0f, 1f)] private float crowdChatterVolume = 0.10f;
    [SerializeField] private AudioClip[] songChoices;
    [SerializeField] private BoxCollider[] songButtons;

    private enum EffectSource { ScriptGenerated, AudioClip }

    [System.Serializable]
    private struct PadSound
    {
        [SerializeField] private EffectSource source;
        [Tooltip("Used in Audio Clip mode. An empty slot falls back to the generated sound.")]
        [SerializeField] private AudioClip clip;
        public AudioClip SelectedClip => source == EffectSource.AudioClip ? clip : null;
    }

    [SerializeField] private PadSound airHorn;
    [SerializeField] private PadSound bassDrop;

    internal BoxCollider[] SongButtons => songButtons;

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
    private MeshCollider deckHandSurface;
    private LivingRoomArms playerArms;
    private LivingRoomLocomotion locomotion;
    private LivingRoomCouch couch;
    private LivingRoomGuests guests;
    private LivingRoomEntrance entrance;

    private readonly List<RoomSpeaker> roomSpeakers = new List<RoomSpeaker>();
    private readonly float[] spectrum = new float[512];
    private readonly float[] rightSpectrum = new float[512];
    private Transform boothWoofer;
    private LivingRoomDJChallenge challenge;
    internal LivingRoomDJChallenge Challenge => challenge;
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
    private readonly List<int> platterVertices = new();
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

    [UnityEditor.MenuItem("Tools/Living Room/Place UI in Scene")]
    private static void PlaceActiveSceneUI()
    {
        foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
        {
            var dj = root.GetComponentInChildren<LivingRoomDJ>();
            if (dj != null)
            {
                dj.PlaceUIInScene();
                return;
            }
        }
        Debug.LogWarning("Place UI in Scene: open the LivingRoom scene first.");
    }

    /// <summary>
    /// Adds movable anchors for the DJ instructions, deck labels and door instructions at their
    /// default spots. Each shows its menu in edit mode; at play the menu appears wherever the anchor is.
    /// </summary>
    [ContextMenu("Place UI in Scene")]
    private void PlaceUIInScene()
    {
        if (Application.isPlaying)
            return;
        var deckFilter = GetComponentInChildren<MeshFilter>();
        if (deckFilter == null || deckFilter.sharedMesh == null)
            return;
        Transform deckTransform = deckFilter.transform;
        Bounds bounds = deckFilter.sharedMesh.bounds;
        float unit = bounds.size.z / 16.506f;
        float front = bounds.center.x <= 0f ? 1f : -1f;
        Vector3 awayFromPlayer = Vector3.ProjectOnPlane(deckTransform.TransformDirection(-front, 0f, 0f), Vector3.up).normalized;

        var group = transform.Find("Living Room UI");
        if (group == null)
        {
            group = new GameObject("Living Room UI").transform;
            group.SetParent(transform, false);
            UnityEditor.Undo.RegisterCreatedObjectUndo(group.gameObject, "Place living room UI");
        }

        void Add(string name, LivingRoomUIAnchor.Kind kind, Vector3 position, Quaternion rotation, int control = 0,
            float labelWidth = 0.12f)
        {
            Transform parent = group.Find("DJ Sign");
            if (parent == null) parent = group;
            foreach (var existing in parent.GetComponentsInChildren<LivingRoomUIAnchor>(true))
            {
                if (existing.Type == kind && (kind != LivingRoomUIAnchor.Kind.DeckLabel || existing.Control == control))
                {
                    existing.SaveIntoScene();
                    return;
                }
            }
            var anchor = new GameObject(name).transform;
            UnityEditor.Undo.RegisterCreatedObjectUndo(anchor.gameObject, "Place living room UI");
            anchor.SetParent(parent, true);
            anchor.SetPositionAndRotation(position, rotation);
            var menu = anchor.gameObject.AddComponent<LivingRoomUIAnchor>();
            menu.Setup(kind, control, labelWidth);
            menu.SaveIntoScene();
        }

        Quaternion facing = Quaternion.LookRotation(awayFromPlayer, Vector3.up);
        Vector3 djPanel = deckTransform.TransformPoint(new Vector3(-front * 2.105f, 7.46f, 0f) * unit);
        Add("DJ Instructions (UI anchor)", LivingRoomUIAnchor.Kind.DJInstructions, djPanel, facing);
        UnityEditor.Selection.activeTransform = group;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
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
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif

    private void Start()
    {
        var anchor = LivingRoomUIAnchor.Find(LivingRoomUIAnchor.Kind.DJInstructions);
        var panel = anchor != null ? anchor.Instructions : null;
        if (panel == null)
        {
            Debug.LogError("DJ booth needs the instruction panel with its title, goal, meter, progress fill, action and movement hint assigned.", this);
            enabled = false;
            return;
        }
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
                platterVertices.Add(i);
        }

        BuildBoothSpeaker(unit);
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
                // Proper upper arms and forearms that run into the hands, in place of the avatar's own arms.
                playerArms = LivingRoomArms.Create(avatar, playerHands);
            }
        }
        if (roomModel != null)
            locomotion = new LivingRoomLocomotion(roomModel, deck.transform, null);
        if (roomModel != null)
            LivingRoomGuests.MatchPlayerHeight(roomModel);
        // Older open scenes can still hold UI Button references in this field.
        System.Array.Resize(ref songButtons, songChoices.Length);
        for (int i = 0; i < songChoices.Length; i++)
        {
            if (songButtons[i] == null && songChoices[i] != null)
                songButtons[i] = transform.Find($"Song Buttons/{songChoices[i].name}")?.GetComponent<BoxCollider>();
            if (songButtons[i] == null)
            {
                Debug.LogError($"Missing physical song button for track {i + 1}.", this);
                enabled = false;
                return;
            }
        }
        challenge = new LivingRoomDJChallenge(deck.transform, unit, forward, platterCenter,
            musicSource, secondMusicSource, baseTrack, houseMusicVolume, songChoices, songButtons, panel,
            airHorn.SelectedClip, bassDrop.SelectedClip, crowdChatter, crowdChatterVolume);
        // The player's hands rest on the decks and turntables instead of passing through them. Ignore Raycast
        // keeps this collider out of every physics query; only the hands test it directly.
        var handSurface = new GameObject("DJ Hand Surface") { layer = 2 };
        handSurface.transform.SetParent(deck.transform, false);
        deckHandSurface = handSurface.AddComponent<MeshCollider>();
        deckHandSurface.sharedMesh = originalMesh;
        LivingRoomHands.Surfaces.Add(deckHandSurface);
        if (roomModel != null)
        {
            var cast = new LivingRoomMixamo();
            GameObject[] partyModels = cast.Models ?? guestModels;
            couch = new LivingRoomCouch(roomModel, guestModels, guestSittingClip, cast);
            guests = new LivingRoomGuests(roomModel, deck.transform, partyModels, guestIdleController, crowdModel, cast);
            partyLighting = new LivingRoomPartyLighting(roomModel, deck.transform.position);
            entrance = new LivingRoomEntrance(roomModel, deck.transform, exteriorWindowPanes);
            Vector3 ringCenter = boothWoofer.localPosition;
            ringCenter.x += forward * boothWoofer.localScale.y * 1.1f;
            partyLighting.AddSpeakerRing(boothWoofer.parent, ringCenter, boothWoofer.localScale.x * 0.54f);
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

    private void BuildBoothSpeaker(float unit)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        cabinetMaterial = new Material(shader) { color = new Color(0.035f, 0.035f, 0.044f) };
        coneMaterial = new Material(shader) { color = new Color(0.28f, 0.31f, 0.39f) };
        coneRestX = 1.09f * unit;

        Transform speaker = new GameObject("Booth Speaker").transform;
        speaker.SetParent(deck.transform, false);
        speaker.localPosition = new Vector3(0f, 1.6f, -9.7f) * unit;

        AddSpeakerPart(speaker, "Cabinet", PrimitiveType.Cube, Vector3.zero,
            new Vector3(2.05f, 3.2f, 2.55f) * unit, cabinetMaterial);

        boothWoofer = AddSpeakerPart(speaker, "Woofer", PrimitiveType.Cylinder,
            new Vector3(forward * coneRestX, -0.35f * unit, 0f),
            new Vector3(1.95f, 0.09f, 1.95f) * unit, coneMaterial);
        boothWoofer.localRotation = Quaternion.Euler(0f, 0f, 90f);

        Transform tweeter = AddSpeakerPart(speaker, "Tweeter", PrimitiveType.Cylinder,
            new Vector3(forward * coneRestX, 0.98f * unit, 0f),
            new Vector3(0.59f, 0.08f, 0.59f) * unit, coneMaterial);
        tweeter.localRotation = boothWoofer.localRotation;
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
        // A script recompile while playing wipes the booth's runtime state (the speaker cones, the hands and
        // so on). Stop quietly once, instead of throwing an error every frame until Play is pressed again.
        if (challenge == null || boothWoofer == null)
        {
            Debug.LogWarning("Living room: scripts were recompiled while playing, so the DJ booth stopped. " +
                "Press Stop, then Play again.", this);
            enabled = false;
            return;
        }
        entrance?.RestoreDoorPose();
        float elapsed = Time.deltaTime;
        angle = Mathf.Repeat(angle + platterRpm * 6f * elapsed, 360f);
        playerHands?.Update(elapsed);
        locomotion?.Update(elapsed);
        challenge?.Update(platterRpm);
        Quaternion scratchRotation = Quaternion.AngleAxis(challenge?.PlatterOffset ?? angle, Vector3.up);
        Quaternion scratchRotationB = Quaternion.AngleAxis(challenge?.PlatterOffsetB ?? angle, Vector3.up);

        foreach (int i in platterVertices)
        {
            int side = restVertices[i].z < 0f ? -1 : 1;

            Vector3 center = new Vector3(platterCenter.x, restVertices[i].y, platterCenter.z * side);
            Quaternion platterRotation = side < 0 ? scratchRotation : scratchRotationB;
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
        guests?.Update(pulse, challenge?.CrowdHype ?? 0f, elapsed);
        AnimateSoundDisplay(elapsed);
        AnimateScreenDot(elapsed);
        AnimateWallPictures(elapsed);
        partyLighting?.Update(pulse, elapsed);
        entrance?.Update(elapsed, partyLighting);

        foreach (RoomSpeaker speaker in roomSpeakers)
            speaker.Apply(speakerTravel * pulse);

        Vector3 wooferPosition = boothWoofer.localPosition;
        wooferPosition.x = forward * coneRestX * (1f + speakerTravel * pulse);
        boothWoofer.localPosition = wooferPosition;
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
        challenge?.UpdatePointers();
        guests?.LateUpdate();
        entrance?.KeepArmsClearOfDoor();
    }

    private bool shuttingDown;

    private void OnApplicationQuit() => shuttingDown = true;

    private void OnDestroy()
    {
        bool restoreRoom = !shuttingDown && roomModel != null && roomModel.gameObject.scene.isLoaded;
        foreach (RoomSpeaker speaker in roomSpeakers)
            speaker.Dispose();
        entrance?.Dispose(restoreRoom);
        couch?.Dispose();
        guests?.Dispose(restoreRoom);
        challenge?.Dispose();
        if (playerArms != null)
            Destroy(playerArms.gameObject);
        if (deckHandSurface != null)
        {
            LivingRoomHands.Surfaces.Remove(deckHandSurface);
            Destroy(deckHandSurface.gameObject);
        }
        playerHands?.Dispose();
        locomotion?.Dispose();
        Destroy(soundDisplay);
        Destroy(meterMesh);
        Destroy(meterInk);
        Destroy(meterBackground);
        partyLighting?.Dispose();
        foreach (WallPicture picture in wallPictures)
            picture.Restore();

        if (boothWoofer != null)
            Destroy(boothWoofer.parent.gameObject);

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
