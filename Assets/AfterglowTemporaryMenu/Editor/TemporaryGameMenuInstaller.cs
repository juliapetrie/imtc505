using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Events;

namespace Afterglow.TemporaryMenu.Editor
{
    internal static class TemporaryGameMenuInstaller
    {
        private const string RootName = "Temporary XR Game Menu";
        private const string InstallPath = "Tools/Afterglow/Install Temporary Game Menu";
        private const string RemovePath = "Tools/Afterglow/Remove Temporary Game Menu";
        private static readonly Color Ink = Hex("F7F8FC");
        private static readonly Color Muted = Hex("CCD4E2");
        private static readonly Color Orange = Hex("F2A04B");
        private static readonly Color Dark = Hex("26354B");
        private static Font font;
        private static Sprite panelSprite, buttonSprite;

        [MenuItem(InstallPath)]
        private static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Temporary Game Menu", "Exit Play Mode before installing.", "OK");
                return;
            }
            GameObject selected = Selection.activeGameObject;
            Camera camera = selected ? selected.GetComponentInParent<Camera>(true) : null;
            if (!camera || EditorUtility.IsPersistent(selected))
            {
                EditorUtility.DisplayDialog("Temporary Game Menu", "Open the scene or Prefab Mode and select the existing Help Button under Main Camera.", "OK");
                return;
            }
            Button sourceButton = selected.GetComponent<Button>();
            if (!sourceButton) sourceButton = selected.GetComponentInChildren<Button>(true);
            Canvas sourceCanvas = selected.GetComponentInParent<Canvas>(true);
            if (!sourceCanvas && sourceButton) sourceCanvas = sourceButton.GetComponentInParent<Canvas>(true);
            var existing = camera.GetComponentInChildren<TemporaryGameMenu>(true);
            if (existing)
            {
                Selection.activeGameObject = existing.gameObject;
                EditorUtility.DisplayDialog("Temporary Game Menu", "A temporary menu already exists under this camera. Remove it first to reinstall, or edit the existing menu.", "OK");
                return;
            }
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panelSprite = LoadSprite("MenuPanel", new Vector4(26,26,26,26));
            buttonSprite = LoadSprite("MenuButton", new Vector4(24,24,24,24));
            if (!font || !panelSprite || !buttonSprite)
            {
                EditorUtility.DisplayDialog("Temporary Game Menu", "Required font or sprite could not be loaded. Check that the complete package was imported.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Install temporary XR game menu");
            int layer = sourceCanvas ? sourceCanvas.gameObject.layer : camera.gameObject.layer;
            var root = new GameObject(RootName, typeof(RectTransform), typeof(Canvas), typeof(TemporaryGameMenu));
            root.layer = layer;
            var rt = (RectTransform)root.transform;
            rt.SetParent(camera.transform, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
            rt.sizeDelta = new Vector2(780, 460);
            rt.localPosition = new Vector3(0f, .06f, 1.0f);
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one * .001f;
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            canvas.overrideSorting = true;
            canvas.sortingLayerID = sourceCanvas ? sourceCanvas.sortingLayerID : 0;
            canvas.sortingOrder = sourceCanvas ? Mathf.Min(sourceCanvas.sortingOrder + 10, 32767) : 20;
            bool hasXrRaycaster = AddRaycaster(root, sourceCanvas);

            var panel = Node("Menu Panel", rt, layer, 0, 0, 780, 460);
            Image bg = panel.gameObject.AddComponent<Image>();
            bg.sprite = panelSprite;
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;
            var main = Node("Main Page", panel, layer, 0, 0, 780, 460);
            var controls = Node("Controls Page", panel, layer, 0, 0, 780, 460);
            var menu = root.GetComponent<TemporaryGameMenu>();
            menu.Configure(panel.gameObject, main.gameObject, controls.gameObject, sourceButton);

            TextAt("Eyebrow", panel, layer, -170, 187, 340, 25, "AFTERGLOW  /  PLAYER MENU", 17, Orange, TextAnchor.MiddleLeft, true);
            MakeButton("Close Button", panel, layer, 336, 180, 55, 50, "X", Dark, Ink, menu.Hide, 22);
            TextAt("Main Title", main, layer, -55, 127, 570, 59, "GAME MENU", 47, Ink, TextAnchor.MiddleLeft, true);
            TextAt("Main Subtitle", main, layer, -16, 73, 690, 40, "Take a moment, then continue exploring.", 23, Muted, TextAnchor.MiddleLeft);
            MakeButton("Resume Button", main, layer, 0, -5, 680, 75, "RESUME", Orange, Hex("182233"), menu.Hide, 28);
            MakeButton("Controls Button", main, layer, 0, -96, 680, 70, "CONTROLS", Dark, Ink, menu.ShowControls, 25);
            TextAt("Footer", main, layer, 0, -186, 685, 40, "Point at a button and use your UI select input.", 18, Muted, TextAnchor.MiddleCenter);

            TextAt("Controls Title", controls, layer, -55, 127, 570, 59, "CONTROLS", 45, Ink, TextAnchor.MiddleLeft, true);
            TextAt("Movement", controls, layer, 0, 63, 680, 61, "MOVE  /  Use the movement control from the tutorial.", 24, Ink, TextAnchor.MiddleLeft);
            TextAt("Interaction", controls, layer, 0, -10, 680, 65, "INTERACT  /  Aim at UI and use the select input.", 24, Ink, TextAnchor.MiddleLeft);
            TextAt("Menu Help", controls, layer, 0, -80, 680, 55, "HELP  /  Select Help to reopen this menu.", 24, Ink, TextAnchor.MiddleLeft);
            MakeButton("Back Button", controls, layer, 0, -165, 680, 66, "BACK TO MENU", Orange, Hex("182233"), menu.ShowMain, 24);
            menu.Hide();
            Undo.RegisterCreatedObjectUndo(root, "Create temporary menu hierarchy");

            if (sourceButton)
            {
                Undo.RecordObject(sourceButton, "Connect Help Button");
                UnityEventTools.AddPersistentListener(sourceButton.onClick, menu.Toggle);
                if (PrefabUtility.IsPartOfPrefabInstance(sourceButton)) PrefabUtility.RecordPrefabInstancePropertyModifications(sourceButton);
                EditorUtility.SetDirty(sourceButton);
                if (sourceButton.onClick.GetPersistentEventCount() > 1)
                    Debug.LogWarning("[Temporary Menu] Existing Help Button OnClick listeners were preserved. If another listener opens a different panel, temporarily disable only the conflicting listener in the Inspector.", sourceButton);
            }
            else Debug.LogWarning("[Temporary Menu] No uGUI Button was found on the selected object. Connect the existing interaction event to TemporaryGameMenu.Toggle manually.", root);
            if (!hasXrRaycaster)
                Debug.LogWarning("[Temporary Menu] XR Tracked Device Graphic Raycaster was not found. Add it after installing XRI to enable tracked-controller UI interactions.", root);
            if (!UnityEngine.Object.FindAnyObjectByType<EventSystem>())
                Debug.LogWarning("[Temporary Menu] No active EventSystem was found in the open scene. Reuse your existing XR EventSystem (XR UI Input Module) when testing.", root);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            Debug.Log("[Temporary Menu] Installed. Save the scene or prefab. Expand Menu Panel and enable it in Edit Mode to preview; Play Mode starts closed.", root);
        }

        [MenuItem(RemovePath)]
        private static void Remove()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            GameObject selected = Selection.activeGameObject;
            Camera camera = selected ? selected.GetComponentInParent<Camera>(true) : null;
            TemporaryGameMenu menu = camera ? camera.GetComponentInChildren<TemporaryGameMenu>(true) : null;
            if (!menu)
            {
                EditorUtility.DisplayDialog("Temporary Game Menu", "Select the installed menu or Help Button under its Main Camera.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Temporary Game Menu", "Remove the temporary hierarchy and its Help Button callback? Other callbacks are retained.", "Remove", "Cancel")) return;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Remove temporary XR game menu");
            foreach (var b in camera.GetComponentsInChildren<Button>(true))
            {
                if (b.transform.IsChildOf(menu.transform)) continue;
                for (int i = b.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                {
                    if (b.onClick.GetPersistentTarget(i) != menu) continue;
                    Undo.RecordObject(b, "Disconnect temporary menu");
                    UnityEventTools.RemovePersistentListener(b.onClick, i);
                    if (PrefabUtility.IsPartOfPrefabInstance(b)) PrefabUtility.RecordPrefabInstancePropertyModifications(b);
                    EditorUtility.SetDirty(b);
                }
            }
            var scene = menu.gameObject.scene;
            Undo.DestroyObjectImmediate(menu.gameObject);
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
        }

        private static bool AddRaycaster(GameObject root, Canvas source)
        {
            Component original = source ? source.GetComponents<Component>().FirstOrDefault(c => c && c.GetType().Name == "TrackedDeviceGraphicRaycaster") : null;
            Type type = original ? original.GetType() : TypeCache.GetTypesDerivedFrom<BaseRaycaster>().FirstOrDefault(t => t.Name == "TrackedDeviceGraphicRaycaster" && !t.IsAbstract);
            if (type != null)
            {
                var component = root.AddComponent(type);
                if (original) EditorUtility.CopySerialized(original, component);
                if (component is Behaviour behaviour) behaviour.enabled = true;
                return true;
            }
            root.AddComponent<GraphicRaycaster>();
            return false;
        }

        private static Sprite LoadSprite(string assetName, Vector4 border)
        {
            string guid = AssetDatabase.FindAssets(assetName + " t:Texture2D").FirstOrDefault(g => AssetDatabase.GUIDToAssetPath(g).EndsWith("/AfterglowTemporaryMenu/Art/" + assetName + ".png", StringComparison.Ordinal));
            if (string.IsNullOrEmpty(guid)) return null;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single || importer.spriteBorder != border || importer.mipmapEnabled || importer.textureCompression != TextureImporterCompression.Uncompressed))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spriteBorder = border;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static RectTransform Node(string name, Transform parent, int layer, float x, float y, float width, float height)
        {
            var g = new GameObject(name, typeof(RectTransform));
            g.layer = layer;
            var r = (RectTransform)g.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x,y);
            r.sizeDelta = new Vector2(width,height);
            r.localScale = Vector3.one;
            r.localRotation = Quaternion.identity;
            return r;
        }

        private static Text TextAt(string name, Transform parent, int layer, float x, float y, float w, float h, string value, int size, Color color, TextAnchor anchor, bool bold = false)
        {
            var r = Node(name, parent, layer, x,y,w,h);
            var t = r.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = anchor;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            return t;
        }

        private static Button MakeButton(string name, Transform parent, int layer, float x, float y, float w, float h, string label, Color fill, Color text, UnityAction action, int size)
        {
            var r = Node(name, parent, layer, x,y,w,h);
            var image = r.gameObject.AddComponent<Image>();
            image.sprite = buttonSprite;
            image.type = Image.Type.Sliced;
            image.raycastTarget = true;
            var b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = image;
            b.transition = Selectable.Transition.ColorTint;
            var colors = b.colors;
            colors.normalColor = new Color(.94f, .94f, .94f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(.72f, .72f, .72f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(.55f, .55f, .55f, 1f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = .08f;
            b.colors = colors;
            image.color = fill;
            var navigation = b.navigation;
            navigation.mode = Navigation.Mode.None;
            b.navigation = navigation;
            TextAt("Label", r, layer, 0,0,w-12,h-8,label,size,text,TextAnchor.MiddleCenter,true);
            UnityEventTools.AddPersistentListener(b.onClick, action);
            return b;
        }

        private static Color Hex(string s)
        {
            ColorUtility.TryParseHtmlString("#" + s, out var c);
            return c;
        }
    }
}
