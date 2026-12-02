using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > Afterglow > Sparkle Test Scene: builds a small night-time scene with a few objects wearing
/// AfterglowSparkle, plays it, and saves a few frames to Temp/AfterglowSparkleTest for review.
/// Click objects in the Game view to make them sparkle.
/// </summary>
[InitializeOnLoad]
internal static class AfterglowSparkleTest
{
    private const string ScenePath = "Assets/Julia/Scenes/SparkleTest.unity";
    private const string RequestFile = "Temp/AfterglowSparkleTest.request";
    private const string OutputFolder = "Temp/AfterglowSparkleTest";
    private const string CaptureKey = "IMTC505.Afterglow.SparkleCapture";
    private static readonly float[] CaptureTimes = { 0.9f, 1.8f, 3.2f, 6.5f };

    private static double playStarted;
    private static int captured;

    static AfterglowSparkleTest()
    {
        // Lets the test be started from outside the editor: drop the request file, focus Unity.
        if (File.Exists(RequestFile) && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            File.Delete(RequestFile);
            EditorApplication.delayCall += () => Run(prompt: false);
        }
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(CaptureKey, false)) return;
            SessionState.SetBool(CaptureKey, false);
            playStarted = EditorApplication.timeSinceStartup;
            captured = 0;
            EditorApplication.update -= Capture;
            EditorApplication.update += Capture;
        };
    }

    // ------------------------------------------------------------ touch-only check

    private const string TouchKey = "IMTC505.Afterglow.TouchTest";
    private static double touchStarted;
    private static int touchStep;
    private static GameObject touchTarget, rayHand, touchHand;
    private static readonly StringBuilder touchReport = new();

    [MenuItem("Tools/Afterglow/Test Touch Only (play mode)")]
    private static void TouchTestFromMenu() => StartTouchTest();

    [MenuItem("Tools/Afterglow/Test Touch Only (play mode)", true)]
    private static bool CanTouchTest() => EditorApplication.isPlaying;

    private static void StartTouchTest()
    {
        if (Object.FindAnyObjectByType<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>() == null)
            new GameObject("XR Interaction Manager").AddComponent<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>();

        touchTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
        touchTarget.name = "Touch test cube";
        touchTarget.transform.position = new Vector3(0f, 1.2f, -2.2f);
        touchTarget.transform.localScale = Vector3.one * 0.4f;
        touchTarget.AddComponent<AfterglowSparkle>(); // default trigger = TouchOnly

        // A controller ray 3 m away, aimed straight at the cube.
        rayHand = new GameObject("Test far ray");
        rayHand.transform.position = touchTarget.transform.position + Vector3.right * 3f;
        rayHand.transform.rotation = Quaternion.LookRotation(Vector3.left);
        rayHand.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor>();

        touchReport.Clear();
        touchStep = 0;
        touchStarted = EditorApplication.timeSinceStartup;
        EditorApplication.update -= TouchTestStep;
        EditorApplication.update += TouchTestStep;
    }

    private static void TouchTestStep()
    {
        if (!EditorApplication.isPlaying || touchTarget == null)
        {
            EditorApplication.update -= TouchTestStep;
            return;
        }
        double t = EditorApplication.timeSinceStartup - touchStarted;
        var interactable = touchTarget.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>();
        int particles = 0;
        foreach (var system in touchTarget.GetComponentsInChildren<ParticleSystem>()) particles += system.particleCount;

        if (touchStep == 0 && t > 1.5)
        {
            touchReport.AppendLine($"far ray: hovering={interactable.isHovered} particles={particles} " +
                                   $"=> {(interactable.isHovered && particles == 0 ? "PASS (pointing does nothing)" : "FAIL")}");
            Object.Destroy(rayHand);

            // A hand (direct interactor) placed against the cube's face.
            touchHand = new GameObject("Test hand");
            touchHand.transform.position = touchTarget.transform.position + Vector3.right * 0.25f;
            var sphere = touchHand.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 0.06f;
            touchHand.AddComponent<Rigidbody>().isKinematic = true;
            touchHand.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactors.XRDirectInteractor>();
            touchStep = 1;
        }
        else if (touchStep == 1 && t > 3.0)
        {
            touchReport.AppendLine($"hand touch: hovering={interactable.isHovered} particles={particles} " +
                                   $"=> {(particles > 0 ? "PASS (touch sparkles)" : "FAIL")}");
            File.WriteAllText(Path.Combine(OutputFolder, "touch.txt"), touchReport.ToString());
            Debug.Log("Afterglow touch-only test:\n" + touchReport);
            touchStep = 2;
            EditorApplication.update -= TouchTestStep;
        }
    }

    [MenuItem("Tools/Afterglow/Sparkle Test Scene")]
    private static void RunFromMenu() => Run(prompt: true);

    [MenuItem("Tools/Afterglow/Sparkle Test Scene", true)]
    private static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode;

    private static void Run(bool prompt)
    {
        Directory.CreateDirectory(OutputFolder);
        if (prompt ? !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() : AnySceneDirty())
        {
            File.WriteAllText(Path.Combine(OutputFolder, "status.txt"),
                "skipped: the open scene has unsaved changes");
            return;
        }

        BuildScene();
        SessionState.SetBool(CaptureKey, true);
        EditorApplication.EnterPlaymode();
    }

    private static bool AnySceneDirty()
    {
        for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            if (EditorSceneManager.GetSceneAt(i).isDirty) return true;
        return false;
    }

    private static void BuildScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.16f, 0.15f, 0.22f);

        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.035f, 0.03f, 0.07f);
        camera.fieldOfView = 50f;
        cameraObject.AddComponent<AudioListener>();
        cameraObject.transform.position = new Vector3(0f, 1.55f, -4.6f);
        cameraObject.transform.LookAt(new Vector3(0f, 0.75f, 0f));

        var light = new GameObject("Moonlight").AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(0.62f, 0.66f, 0.95f);
        light.intensity = 0.55f;
        light.transform.rotation = Quaternion.Euler(38f, -30f, 0f);

        var lamp = new GameObject("Warm lamp").AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.color = new Color(1f, 0.72f, 0.45f);
        lamp.range = 7f;
        lamp.intensity = 2.2f;
        lamp.transform.position = new Vector3(-1.4f, 2.4f, -0.8f);

        var slate = Load("Lobby Charcoal Slate");
        var indigo = Load("Lobby Midnight Indigo");
        var amber = Load("Lobby Warm Amber");

        var ground = Primitive(PrimitiveType.Plane, "Ground", null, Vector3.zero, Vector3.one * 1.2f, slate);
        Object.DestroyImmediate(ground.GetComponent<Collider>());

        // A bench made of several parts: sparkles spread over the whole bench's outline.
        var bench = new GameObject("Bench");
        bench.transform.position = new Vector3(-1.55f, 0f, 0.2f);
        bench.transform.rotation = Quaternion.Euler(0f, 18f, 0f);
        Primitive(PrimitiveType.Cube, "Seat", bench.transform, new Vector3(0f, 0.45f, 0f), new Vector3(1.4f, 0.08f, 0.45f), amber);
        Primitive(PrimitiveType.Cube, "Back", bench.transform, new Vector3(0f, 0.8f, 0.2f), new Vector3(1.4f, 0.4f, 0.06f), amber);
        Primitive(PrimitiveType.Cube, "Leg L", bench.transform, new Vector3(-0.6f, 0.21f, 0f), new Vector3(0.08f, 0.42f, 0.4f), slate);
        Primitive(PrimitiveType.Cube, "Leg R", bench.transform, new Vector3(0.6f, 0.21f, 0f), new Vector3(0.08f, 0.42f, 0.4f), slate);

        // Single readable meshes: sparkles follow the real surface.
        var globe = Primitive(PrimitiveType.Sphere, "Globe", null, new Vector3(0.1f, 0.55f, 0.6f), Vector3.one * 1.1f, indigo);
        var statue = Primitive(PrimitiveType.Capsule, "Statue", null, new Vector3(1.65f, 1f, 0.3f), new Vector3(0.6f, 1f, 0.6f), slate);

        // Static scenery (static-batched at play time): uses the bounding-box fallback.
        var pillar = Primitive(PrimitiveType.Cylinder, "Pillar (static)", null, new Vector3(0.1f, 1.2f, 2.6f), new Vector3(0.5f, 1.2f, 0.5f), slate);
        GameObjectUtility.SetStaticEditorFlags(pillar, StaticEditorFlags.BatchingStatic);

        // The statue goes inside an instance of the reusable prefab (if it has been created),
        // the way you'd use it in another scene.
        AfterglowSparkle statueSparkle;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Julia/Prefabs/Afterglow Sparkle.prefab");
        if (prefab != null)
        {
            var holder = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            holder.transform.position = statue.transform.position;
            statue.transform.SetParent(holder.transform, true);
            statueSparkle = holder.GetComponent<AfterglowSparkle>();
        }
        else statueSparkle = statue.AddComponent<AfterglowSparkle>();

        var targets = new[]
        {
            bench.AddComponent<AfterglowSparkle>(),
            globe.AddComponent<AfterglowSparkle>(),
            statueSparkle,
            pillar.AddComponent<AfterglowSparkle>(),
        };

        var demo = new GameObject("Sparkle demo (click objects)").AddComponent<AfterglowSparkleDemo>();
        var serialized = new SerializedObject(demo);
        var list = serialized.FindProperty("targets");
        list.arraySize = targets.Length;
        for (int i = 0; i < targets.Length; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = targets[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        if (material != null) go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    private static Material Load(string name) =>
        AssetDatabase.LoadAssetAtPath<Material>($"Assets/Julia/Materials/{name}.mat");

    private static void Capture()
    {
        if (!EditorApplication.isPlaying)
        {
            EditorApplication.update -= Capture;
            return;
        }
        if (captured >= CaptureTimes.Length) return;
        if (EditorApplication.timeSinceStartup - playStarted < CaptureTimes[captured]) return;

        var camera = Camera.main;
        if (camera == null) return;
        var texture = new RenderTexture(1280, 720, 24);
        var previous = camera.targetTexture;
        camera.targetTexture = texture;
        camera.Render();
        camera.targetTexture = previous;
        RenderTexture.active = texture;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        image.Apply();
        RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(OutputFolder, $"frame{captured + 1}.png"), image.EncodeToPNG());
        Object.DestroyImmediate(image);
        texture.Release();
        captured++;

        if (captured == CaptureTimes.Length)
        {
            WriteReport();
            StartTouchTest();
        }
    }

    private static void WriteReport()
    {
        var report = new StringBuilder("done\n");
        var particles = new ParticleSystem.Particle[2048];
        foreach (var system in Object.FindObjectsByType<ParticleSystem>())
        {
            var part = system.transform.parent;
            var renderer = part.GetComponent<Renderer>();
            int count = system.GetParticles(particles);
            var mean = Vector3.zero;
            for (int i = 0; i < count; i++) mean += particles[i].position;
            if (count > 0) mean /= count;
            var material = system.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            report.AppendLine($"{part.name}: shape={system.shape.shapeType} particles={count} material={material.name} " +
                              $"mean={mean:F2} partCenter={(renderer != null ? renderer.bounds.center : part.position):F2} " +
                              $"shader={material.shader.name}");
        }
        File.WriteAllText(Path.Combine(OutputFolder, "status.txt"), report.ToString());
    }
}
