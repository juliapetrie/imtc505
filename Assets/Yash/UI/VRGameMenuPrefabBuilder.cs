using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the "VR Game Menu" prefab. Run from the top menu:
///   Tools ▸ VR Game Menu ▸ Create Menu Prefab
///   Tools ▸ VR Game Menu ▸ Create Menu Prefab + Add To Scene
/// The prefab is saved to Assets/VRGameMenu/VRGameMenu.prefab.
/// </summary>
public static class VRGameMenuPrefabBuilder
{
    const string Folder = "Assets/VRGameMenu";
    const string PrefabPath = Folder + "/VRGameMenu.prefab";

    // Layout
    const float CanvasW = 900f;
    const float CanvasH = 560f;

    // Palette
    static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
    static readonly Color FieldColor = new Color(0.11f, 0.12f, 0.16f, 1f);
    static readonly Color RowColor = new Color(0.18f, 0.19f, 0.24f, 1f);
    static readonly Color PlayColor = new Color(0.20f, 0.65f, 0.40f);
    static readonly Color PauseColor = new Color(0.90f, 0.62f, 0.15f);
    static readonly Color ControlsColor = new Color(0.25f, 0.50f, 0.90f);
    static readonly Color SecondaryColor = new Color(0.30f, 0.32f, 0.38f);

    [MenuItem("Tools/VR Game Menu/Create Menu Prefab")]
    static void CreatePrefabOnly() => Create(false);

    [MenuItem("Tools/VR Game Menu/Create Menu Prefab + Add To Scene")]
    static void CreatePrefabAndAddToScene() => Create(true);

    static void Create(bool addToScene)
    {
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets", "VRGameMenu");

        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        if (exists && !EditorUtility.DisplayDialog("VR Game Menu",
                "A VRGameMenu prefab already exists. Overwrite it?", "Overwrite", "Cancel"))
            return;

        GameObject root = Build();
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();

        if (addToScene)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(instance, "Add VR Game Menu");
            Selection.activeGameObject = instance;
        }
        else
        {
            Selection.activeObject = prefab;
        }
        EditorGUIUtility.PingObject(prefab);
        Debug.Log("[VR Game Menu] Prefab saved to " + PrefabPath);
    }

    // ───────────────────────── Build ─────────────────────────

    static GameObject Build()
    {
        var root = new GameObject("VR Game Menu");
        var menu = root.AddComponent<VRGameMenu>();

        // Canvas
        var canvasGO = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.transform.SetParent(root.transform, false);
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvasGO.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
        var canvasRt = canvasGO.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(CanvasW, CanvasH);
        canvasRt.localScale = Vector3.one * 0.001f;

        // XR Interaction Toolkit raycaster (only if the package is installed)
        var xrRaycaster = System.Type.GetType(
            "UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster, Unity.XR.Interaction.Toolkit");
        if (xrRaycaster != null) canvasGO.AddComponent(xrRaycaster);
        else Debug.LogWarning("[VR Game Menu] XR Interaction Toolkit not found. Install it, then add " +
                              "'Tracked Device Graphic Raycaster' to the prefab's Canvas.");

        // Background
        var bg = NewRect("Background", canvasRt);
        Stretch(bg, 0, 0, 0, 0);
        bg.gameObject.AddComponent<Image>().color = PanelColor;

        // ── Main screen ──
        var main = NewRect("Main Screen", canvasRt);
        Stretch(main, 0, 0, 0, 0);

        var title = Text(main, "Title", "GAME MENU", 56, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        SetTop(title.rectTransform, new Vector2(840, 80), new Vector2(0, -40));

        var play = MakeButton(main, "Play Button", "PLAY", new Vector2(260, 140), new Vector2(-280, -190), PlayColor, 40);
        var pause = MakeButton(main, "Pause Button", "PAUSE", new Vector2(260, 140), new Vector2(0, -190), PauseColor, 40);
        var controlsBtn = MakeButton(main, "Controls Button", "CONTROLS", new Vector2(260, 140), new Vector2(280, -190), ControlsColor, 40);

        var status = Text(main, "Status", "PLAYING", 38, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        status.richText = true;
        SetTop(status.rectTransform, new Vector2(840, 60), new Vector2(0, -370));

        // ── Controls screen ──
        var controlsScreen = NewRect("Controls Screen", canvasRt);
        Stretch(controlsScreen, 0, 0, 0, 0);

        var cTitle = Text(controlsScreen, "Title", "CONTROLS", 48, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        SetTop(cTitle.rectTransform, new Vector2(840, 70), new Vector2(0, -20));

        // Scroll view
        var scrollRt = NewRect("Scroll View", controlsScreen);
        SetTop(scrollRt, new Vector2(840, 360), new Vector2(0, -100));
        scrollRt.gameObject.AddComponent<Image>().color = FieldColor;
        var scroll = scrollRt.gameObject.AddComponent<ScrollRect>();

        var viewport = NewRect("Viewport", scrollRt);
        Stretch(viewport, 6, 6, 6, 6);
        viewport.gameObject.AddComponent<RectMask2D>();

        var content = NewRect("Content", viewport);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1);
        content.sizeDelta = Vector2.zero;
        content.anchoredPosition = Vector2.zero;
        var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 8, 8);
        vlg.spacing = 10;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.scrollSensitivity = 40f;

        VRControlRow rowTemplate = BuildRowTemplate(content);

        var back = MakeButton(controlsScreen, "Back Button", "BACK", new Vector2(300, 60), new Vector2(0, -478), SecondaryColor, 34);

        // ── Wire references ──
        menu.canvas = canvas;
        menu.mainScreen = main.gameObject;
        menu.controlsScreen = controlsScreen.gameObject;
        menu.playButton = play;
        menu.pauseButton = pause;
        menu.controlsButton = controlsBtn;
        menu.backButton = back;
        menu.statusText = status;
        menu.scrollRect = scroll;
        menu.controlsContent = content;
        menu.rowTemplate = rowTemplate;

        // Template stays hidden; Controls screen starts hidden (tick it on in the prefab to edit its layout).
        rowTemplate.gameObject.SetActive(false);
        controlsScreen.gameObject.SetActive(false);

        return root;
    }

    static VRControlRow BuildRowTemplate(Transform parent)
    {
        var rowRt = NewRect("Row Template", parent);
        rowRt.gameObject.AddComponent<Image>().color = RowColor;

        var hlg = rowRt.gameObject.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(14, 14, 10, 10);
        hlg.spacing = 16;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;
        rowRt.gameObject.AddComponent<LayoutElement>().minHeight = 80;

        // Icon (hidden when the entry has no sprite)
        var iconRt = NewRect("Icon", rowRt);
        var icon = iconRt.gameObject.AddComponent<Image>();
        icon.preserveAspect = true;
        var iconLe = iconRt.gameObject.AddComponent<LayoutElement>();
        iconLe.preferredWidth = 56;
        iconLe.preferredHeight = 56;

        // Input badge
        var badgeRt = NewRect("Input Badge", rowRt);
        badgeRt.gameObject.AddComponent<Image>().color = new Color(0.25f, 0.50f, 0.90f, 0.35f);
        var badgeLe = badgeRt.gameObject.AddComponent<LayoutElement>();
        badgeLe.preferredWidth = 230;
        badgeLe.preferredHeight = 56;
        var input = Text(badgeRt, "Input", "Button", 26, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        input.enableAutoSizing = true;
        input.fontSizeMin = 14;
        input.fontSizeMax = 26;
        Stretch(input.rectTransform, 8, 4, 8, 4);

        // Text block
        var blockRt = NewRect("Text Block", rowRt);
        var blockVlg = blockRt.gameObject.AddComponent<VerticalLayoutGroup>();
        blockVlg.spacing = 2;
        blockVlg.childControlWidth = true;
        blockVlg.childControlHeight = true;
        blockVlg.childForceExpandWidth = true;
        blockVlg.childForceExpandHeight = false;
        blockRt.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

        var action = Text(blockRt, "Action", "Action", 32, Color.white, TextAlignmentOptions.Left, FontStyles.Bold);
        var description = Text(blockRt, "Description", "Description", 24,
            new Color(0.75f, 0.78f, 0.85f), TextAlignmentOptions.Left);

        var row = rowRt.gameObject.AddComponent<VRControlRow>();
        row.icon = icon;
        row.input = input;
        row.action = action;
        row.description = description;
        return row;
    }

    // ───────────────────────── Helpers ─────────────────────────

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    /// <summary>Anchors to the parent's top-centre; pos is the offset of this element's top-centre.</summary>
    static void SetTop(RectTransform rt, Vector2 size, Vector2 pos)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
    }

    static TextMeshProUGUI Text(Transform parent, string name, string content, float size, Color color,
        TextAlignmentOptions align, FontStyles style = FontStyles.Normal)
    {
        var rt = NewRect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = content;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.fontStyle = style;
        t.raycastTarget = false;
        return t;
    }

    static Button MakeButton(Transform parent, string name, string label, Vector2 size, Vector2 pos,
        Color color, float fontSize)
    {
        var rt = NewRect(name, parent);
        SetTop(rt, size, pos);

        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;

        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
        cb.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        cb.selectedColor = Color.white;
        cb.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.7f);
        btn.colors = cb;

        var text = Text(rt, "Label", label, fontSize, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        text.enableAutoSizing = true;
        text.fontSizeMin = 18;
        text.fontSizeMax = fontSize;
        Stretch(text.rectTransform, 8, 4, 8, 4);
        return btn;
    }
}
