using System;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Captures a 360 image of the scene while the game is running, so mist, clouds,
// sparkles and the current campus stage are all included.
// Put this on any object (for example the CampusProgress object). Play, set the stage,
// wait for the blend to finish, then tick "Capture Now" or use the context menu.
// Files are saved in Assets/CubemapCaptures and set up as cubemaps automatically.
public class RuntimeCubemapCapture : MonoBehaviour
{
    [Header("Where and what")]
    [Tooltip("Where the 360 view is taken from. Empty = the main camera's position.")]
    public Transform capturePoint;
    [Tooltip("Added to the file name, e.g. Stage0, Stage1, Stage2, Stage3.")]
    public string stageLabel = "Stage0";
    [Tooltip("Layers to include. Everything by default.")]
    public LayerMask cullingMask = ~0;

    [Header("Quality")]
    [Tooltip("Width of the saved image. Height is half of this.")]
    public int imageWidth = 2048;
    [Tooltip("Resolution of each cube face used while capturing.")]
    public int faceSize = 1024;
    public bool flipVertical = false;

    [Header("Output")]
    public string folder = "Assets/CubemapCaptures";
    [Tooltip("Tick while playing to capture. It unticks itself.")]
    public bool captureNow;
    [Tooltip("Seconds to wait after ticking, so you can step away from the camera.")]
    public float delaySeconds = 0f;

    float _captureAt = -1f;

    void Update()
    {
        if (captureNow)
        {
            captureNow = false;
            _captureAt = Time.time + Mathf.Max(0f, delaySeconds);
        }
        if (_captureAt >= 0f && Time.time >= _captureAt)
        {
            _captureAt = -1f;
            Capture();
        }
    }

    [ContextMenu("Capture Now")]
    public void Capture()
    {
        if (!Application.isPlaying) { Debug.LogWarning("RuntimeCubemapCapture: enter Play mode first.", this); return; }

        Camera main = Camera.main;
        Vector3 position = capturePoint ? capturePoint.position
                         : main ? main.transform.position : transform.position;

        var camObject = new GameObject("CubemapCaptureCamera (temp)");
        camObject.hideFlags = HideFlags.HideAndDontSave;
        camObject.transform.position = position;
        var cam = camObject.AddComponent<Camera>();
        if (main) cam.CopyFrom(main);
        cam.stereoTargetEye = StereoTargetEyeMask.None;
        cam.targetTexture = null;
        cam.cullingMask = cullingMask;
        cam.enabled = false;

        int face = Mathf.Max(64, faceSize);
        int width = Mathf.Max(128, imageWidth);
        int height = width / 2;

        var cube = new RenderTexture(face, face, 24, RenderTextureFormat.ARGB32);
        cube.dimension = UnityEngine.Rendering.TextureDimension.Cube;
        var equirect = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        Texture2D tex = null;
        var previous = RenderTexture.active;

        try
        {
            if (!cam.RenderToCubemap(cube, 63))
                Debug.LogWarning("RuntimeCubemapCapture: not every cube face rendered.", this);
            cube.ConvertToEquirect(equirect, Camera.MonoOrStereoscopicEye.Mono);

            RenderTexture.active = equirect;
            tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            if (flipVertical) FlipRows(tex);
            tex.Apply();

            Directory.CreateDirectory(folder);
            string path = $"{folder}/Campus_{stageLabel}_{DateTime.Now:HHmmss}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log("RuntimeCubemapCapture: saved " + path, this);

#if UNITY_EDITOR
            AssetDatabase.ImportAsset(path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureShape = TextureImporterShape.TextureCube;
                importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
            }
            AssetDatabase.Refresh();
#endif
        }
        finally
        {
            RenderTexture.active = previous;
            cube.Release(); equirect.Release();
            Destroy(cube); Destroy(equirect);
            if (tex) Destroy(tex);
            Destroy(camObject);
        }
    }

    static void FlipRows(Texture2D tex)
    {
        int w = tex.width, h = tex.height;
        var pixels = tex.GetPixels32();
        for (int y = 0; y < h / 2; y++)
            for (int x = 0; x < w; x++)
            {
                int a = y * w + x, b = (h - 1 - y) * w + x;
                (pixels[a], pixels[b]) = (pixels[b], pixels[a]);
            }
        tex.SetPixels32(pixels);
    }
}
