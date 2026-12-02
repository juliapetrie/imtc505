#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Afterglow.SimpleTutorial.EditorTools
{
    // Builds the "Game Menu" prefab in the Afterglow tutorial page style.
    //   Tools > Afterglow > Game Menu > Create Prefab
    //   Tools > Afterglow > Game Menu > Create Prefab + Add To Scene
    // Saved to Assets/Afterglow_GameMenu/SimpleGameMenu.prefab.
    // Expected folder layout: Assets/Afterglow_GameMenu/{SimpleGameMenu.cs, Editor, Art}.
    public static class SimpleGameMenuPrefabBuilder
    {
        private const string Folder = "Assets/Afterglow_GameMenu";
        private const string PrefabPath = Folder + "/SimpleGameMenu.prefab";

        // Art files, in the same order as the default controls (Look Around ... Grab & Release).
        private static readonly string[] ArtNames = { "LookAround", "Move", "Teleport", "Turn", "Select", "GrabRelease" };

        // Canvas size and page positions follow the tutorial hierarchy (pixel offsets from page centre).
        private static readonly Vector2 CanvasSize = new Vector2(800f, 340f);
        private const float CanvasScale = 0.0018f;

        private static readonly Color Panel = new Color(0.09f, 0.09f, 0.12f, 0.96f);
        private static readonly Color Accent = new Color(0.98f, 0.75f, 0.48f);
        private static readonly Color Secondary = new Color(0.22f, 0.23f, 0.29f);
        private static readonly Color KickerColor = new Color(0.88f, 0.89f, 0.93f);
        private static readonly Color Soft = new Color(0.72f, 0.75f, 0.82f);
        private static readonly Color DarkText = new Color(0.10f, 0.10f, 0.13f);

        [MenuItem("Tools/Afterglow/Game Menu/Create Prefab")]
        private static void CreatePrefabOnly() => Create(false);

        [MenuItem("Tools/Afterglow/Game Menu/Create Prefab + Add To Scene")]
        private static void CreatePrefabAndAddToScene() => Create(true);

        private static void Create(bool addToScene)
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets", "Afterglow_GameMenu");

            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
            if (exists && !EditorUtility.DisplayDialog("Afterglow",
                    "A SimpleGameMenu prefab already exists. Overwrite it?\n(Manual edits to the prefab will be lost.)",
                    "Overwrite", "Cancel"))
                return;

            GameObject root = Build();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();

            if (addToScene)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Undo.RegisterCreatedObjectUndo(instance, "Add Game Menu");
                Selection.activeGameObject = instance;
            }
            else
            {
                Selection.activeObject = prefab;
            }
            EditorGUIUtility.PingObject(prefab);
            Debug.Log("Afterglow: prefab saved to " + PrefabPath);
        }

        // ───────────────────────── Build ─────────────────────────

        private static GameObject Build()
        {
            var root = new GameObject("Game Menu");
            var menu = root.AddComponent<SimpleGameMenu>();

            // Canvas
            var canvasGO = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGO.transform.SetParent(root.transform, false);
            canvasGO.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvasGO.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            var canvasRt = canvasGO.GetComponent<RectTransform>();
            canvasRt.sizeDelta = CanvasSize;
            canvasRt.localScale = Vector3.one * CanvasScale;

            // XR Interaction Toolkit raycaster (only if the package is installed)
            System.Type xrRaycaster = System.Type.GetType(
                "UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster, Unity.XR.Interaction.Toolkit");
            if (xrRaycaster != null) canvasGO.AddComponent(xrRaycaster);
            else Debug.LogWarning("Afterglow: XR Interaction Toolkit not found. Install it, then add " +
                                  "'Tracked Device Graphic Raycaster' to the prefab's Canvas.");

            // Background
            RectTransform bg = NewPage("Background", canvasRt);
            bg.gameObject.AddComponent<Image>().color = Panel;

            // ── Home Page (same layout as the tutorial's Welcome Page) ──
            RectTransform home = NewPage("Home Page", canvasRt);
            Text(home, "Kicker", "VIRTUAL REALITY", 15, Accent, 6f, new Vector2(760, 24), new Vector2(0, 136));
            Text(home, "Title", "Game Menu", 40, Color.white, 0f, new Vector2(760, 54), new Vector2(0, 85));
            Rect(home, "Gold Divider", new Vector2(120, 3), new Vector2(0, 45.9f)).gameObject.AddComponent<Image>().color = Accent;
            Text(home, "Welcome Message", "Press Play to begin, or review the controls first.", 20, Color.white, 0f,
                new Vector2(760, 30), new Vector2(0, 11.9f));
            Button play = MakeButton(home, "Play Button", "PLAY", new Vector2(190, 48), new Vector2(-110, -79.9f), Accent, DarkText, 22, out _);
            Button controlsBtn = MakeButton(home, "Controls Button", "CONTROLS", new Vector2(190, 48), new Vector2(110, -79.9f), Secondary, Color.white, 22, out _);
            Text(home, "Menu Hint", "Press the menu button on your left controller to open this menu at any time.", 14, Soft, 0f,
                new Vector2(760, 24), new Vector2(0, -137.7f));

            // ── Controls Page (same layout as the tutorial's control pages) ──
            RectTransform page = NewPage("Controls Page", canvasRt);
            TMP_Text kicker = Text(page, "Kicker", "BASIC CONTROLS  ·  1/6", 15, KickerColor, 5f, new Vector2(760, 24), new Vector2(0, 149.6f));
            TMP_Text title = Text(page, "Title", "Teleport", 38, Color.white, 0f, new Vector2(760, 50), new Vector2(0, 108.8f));

            RectTransform illRt = Rect(page, "Illustration", new Vector2(380, 160), new Vector2(60, 11.9f));
            var illustration = illRt.gameObject.AddComponent<Image>();
            illustration.preserveAspect = true;
            illustration.raycastTarget = false;

            TMP_Text inputLabel = Text(page, "Input Label", "Right Thumbstick", 15, KickerColor, 0f, new Vector2(150, 44), new Vector2(-210, 50));
            inputLabel.alignment = TextAlignmentOptions.Right;

            TMP_Text instruction = Text(page, "Instruction", "Use the right thumbstick to teleport.", 20, Color.white, 0f, new Vector2(760, 30), new Vector2(0, -81.6f));
            TMP_Text tip = Text(page, "Tip", "Push forward to aim, then release to jump.", 15, Soft, 0f, new Vector2(760, 24), new Vector2(0, -108.8f));

            // Back / Next / Menu sit where the tutorial's Back / Next / Skip Tutorial buttons are.
            Button back = MakeButton(page, "Back Button", "BACK", new Vector2(120, 38), new Vector2(-333, -144.5f), Secondary, Color.white, 18, out _);
            Button next = MakeButton(page, "Next Button", "NEXT", new Vector2(220, 38), new Vector2(0, -144.5f), Accent, DarkText, 18, out TMP_Text nextLabel);
            Button menuBtn = MakeButton(page, "Menu Button", "MENU", new Vector2(140, 38), new Vector2(324, -144.5f), Secondary, Color.white, 18, out _);

            // ── Wire references ──
            var so = new SerializedObject(menu);
            Ref(so, "canvasRoot", canvasGO);
            Ref(so, "homePage", home.gameObject);
            Ref(so, "controlsPage", page.gameObject);
            Ref(so, "playButton", play);
            Ref(so, "controlsButton", controlsBtn);
            Ref(so, "backButton", back);
            Ref(so, "nextButton", next);
            Ref(so, "menuButton", menuBtn);
            Ref(so, "nextLabel", nextLabel);
            Ref(so, "kickerText", kicker);
            Ref(so, "titleText", title);
            Ref(so, "inputLabelText", inputLabel);
            Ref(so, "instructionText", instruction);
            Ref(so, "tipText", tip);
            Ref(so, "illustration", illustration);

            // Give each default control its picture, if the art is in the project.
            SerializedProperty list = so.FindProperty("controls");
            bool missingArt = false;
            for (int i = 0; i < list.arraySize && i < ArtNames.Length; i++)
            {
                Sprite sprite = LoadSprite(Folder + "/Art/" + ArtNames[i] + ".png");
                if (sprite == null) { missingArt = true; continue; }
                list.GetArrayElementAtIndex(i).FindPropertyRelative("illustration").objectReferenceValue = sprite;
            }
            if (missingArt)
                Debug.LogWarning("Afterglow: some pictures were not found in " + Folder + "/Art. Copy the Art folder in " +
                                 "and rebuild, or assign each control's Illustration yourself.");
            so.ApplyModifiedProperties();

            // The Controls Page starts hidden (tick it on in the prefab to edit its layout).
            page.gameObject.SetActive(false);
            return root;
        }

        // ───────────────────────── Helpers ─────────────────────────

        private static void Ref(SerializedObject so, string field, Object value)
        {
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null) { Debug.LogError("Afterglow: missing field '" + field + "' on SimpleGameMenu."); return; }
            prop.objectReferenceValue = value;
        }

        // Loads a PNG as a Sprite, switching its import type to Sprite if needed.
        private static Sprite LoadSprite(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return null;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static RectTransform NewPage(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        // Centre-anchored rect; pos is the offset from the parent's centre (like the tutorial's page items).
        private static RectTransform Rect(Transform parent, string name, Vector2 size, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            return rt;
        }

        private static TMP_Text Text(Transform parent, string name, string content, float size, Color color,
            float spacing, Vector2 rectSize, Vector2 pos)
        {
            RectTransform rt = Rect(parent, name, rectSize, pos);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = content;
            t.fontSize = size;
            t.color = color;
            t.characterSpacing = spacing;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        private static Button MakeButton(Transform parent, string name, string label, Vector2 size, Vector2 pos,
            Color fill, Color textColor, float fontSize, out TMP_Text labelText)
        {
            RectTransform rt = Rect(parent, name, size, pos);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = fill;

            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
            cb.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.7f);
            btn.colors = cb;

            var labelRt = Rect(rt, "Label", size, Vector2.zero);
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = labelRt.offsetMax = Vector2.zero;
            var t = labelRt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = label;
            t.fontSize = fontSize;
            t.fontStyle = FontStyles.Bold;
            t.color = textColor;
            t.characterSpacing = 3f;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            labelText = t;
            return btn;
        }
    }
}
#endif
