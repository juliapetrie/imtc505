using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the "VR Game Menu" prefab. Run from the top menu:
///   Tools ▸ VR Game Menu ▸ Create Menu Prefab
///   Tools ▸ VR Game Menu ▸ Create Menu Prefab + Add To Scene
/// The prefab is saved to Assets/VRGameMenu/VRGameMenu.prefab.
/// Expects this folder layout: Assets/VRGameMenu/{Scripts, Editor, Art}.
/// </summary>
public static class VRGameMenuPrefabBuilder
{
    const string Folder = "Assets/VRGameMenu";
    const string PrefabPath = Folder + "/VRGameMenu.prefab";
    const string TeleportArtPath = Folder + "/Art/Teleport_Illustration.png";

    // Layout
    const float CanvasW = 900f;
    const float CanvasH = 560f;

    // Palette
    static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.12f, 0.94f);
    static readonly Color FieldColor = new Color(0.11f, 0.12f, 0.16f, 1f);
    static readonly Color RowColor = new Color(0.18f, 0.19f, 0.24f, 1f);
    static readonly Color PlayColor = new Color(0.20f, 0.65f, 0.40f);
    static readonly Color ControlsColor = new Color(0.25f, 0.50f, 0.90f);
    static readonly Color SecondaryColor = new Color(0.30f, 0.32f, 0.38f);
    static readonly Color SoftText = new Color(0.75f, 0.78f, 0.85f);
    static readonly Color Accent = new Color(1f, 0.75f, 0.47f);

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
                "A VRGameMenu prefab already exists. Overwrite it?\n(Any manual edits to the prefab will be lost.)",
                "Overwrite", "Cancel"))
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

        // Give the default Teleport entry its illustration, if the art file is in the project.
        Sprite teleportArt = LoadSprite(TeleportArtPath);
        if (teleportArt != null)
        {
            foreach (var entry in menu.controls)
            {
                if (entry.actionName == "Teleport") entry.illustration = teleportArt;
            }
        }
        else
        {
            Debug.LogWarning("[VR Game Menu] " + TeleportArtPath + " not found. Copy the Art folder in, " +
                             "or assign an Illustration to the Teleport entry yourself.");
        }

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

        // ── Main screen: Play + Controls ──
        var main = NewRect("Main Screen", canvasRt);
        Stretch(main, 0, 0, 0, 0);

        var title = Text(main, "Title", "GAME MENU", 56, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        SetTop(title.rectTransform, new Vector2(840, 80), new Vector2(0, -40));

        var play = MakeButton(main, "Play Button", "PLAY", new Vector2(320, 150), new Vector2(-180, -210), PlayColor, 44);
        var controlsBtn = MakeButton(main, "Controls Button", "CONTROLS", new Vector2(320, 150), new Vector2(180, -210), ControlsColor, 44);

        // ── Controls list screen ──
        var controlsScreen = NewRect("Controls Screen", canvasRt);
        Stretch(controlsScreen, 0, 0, 0, 0);

        var cTitle = Text(controlsScreen, "Title", "CONTROLS", 48, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        SetTop(cTitle.rectTransform, new Vector2(840, 70), new Vector2(0, -20));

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

        var listBack = MakeButton(controlsScreen, "Back Button", "BACK", new Vector2(300, 60), new Vector2(0, -478), SecondaryColor, 34);

        // ── Detail screen (the "Teleport" page layout) ──
        var detail = NewRect("Detail Screen", canvasRt);
        Stretch(detail, 0, 0, 0, 0);

        var dHeader = Text(detail, "Header", "BASIC CONTROLS  ·  1/1", 24, new Color(0.85f, 0.86f, 0.9f), TextAlignmentOptions.Center);
        SetTop(dHeader.rectTransform, new Vector2(840, 36), new Vector2(0, -22));

        var dTitle = Text(detail, "Title", "Teleport", 54, Color.white, TextAlignmentOptions.Center);
        SetTop(dTitle.rectTransform, new Vector2(840, 70), new Vector2(0, -62));

        var illRt = NewRect("Illustration", detail);
        SetTop(illRt, new Vector2(570, 240), new Vector2(40, -135));
        var illImg = illRt.gameObject.AddComponent<Image>();
        illImg.preserveAspect = true;
        illImg.raycastTarget = false;

        var dLabel = Text(detail, "Input Label", "Right Thumbstick", 24, new Color(0.9f, 0.9f, 0.95f), TextAlignmentOptions.Right);
        SetTop(dLabel.rectTransform, new Vector2(170, 64), new Vector2(-340, -173));

        var dInstruction = Text(detail, "Instruction", "Use the right thumbstick to teleport.", 30, Color.white, TextAlignmentOptions.Center);
        SetTop(dInstruction.rectTransform, new Vector2(840, 44), new Vector2(0, -385));

        var dHint = Text(detail, "Hint", "Push forward to aim, then release to jump.", 24, SoftText, TextAlignmentOptions.Center);
        SetTop(dHint.rectTransform, new Vector2(840, 36), new Vector2(0, -430));

        var prev = MakeButton(detail, "Previous Button", "PREVIOUS", new Vector2(240, 56), new Vector2(-300, -482), SecondaryColor, 28);
        var detailBack = MakeButton(detail, "Back Button", "BACK", new Vector2(240, 56), new Vector2(0, -482), SecondaryColor, 28);
        var next = MakeButton(detail, "Next Button", "NEXT", new Vector2(240, 56), new Vector2(300, -482), ControlsColor, 28);

        // ── Wire references ──
        menu.canvas = canvas;
        menu.mainScreen = main.gameObject;
        menu.controlsScreen = controlsScreen.gameObject;
        menu.detailScreen = detail.gameObject;
        menu.playButton = play;
        menu.controlsButton = controlsBtn;
        menu.backButton = listBack;
        menu.scrollRect = scroll;
        menu.controlsContent = content;
        menu.rowTemplate = rowTemplate;

        menu.detailHeaderText = dHeader;
        menu.detailTitle = dTitle;
        menu.detailInputLabel = dLabel;
        menu.detailInstruction = dInstruction;
        menu.detailHint = dHint;
        menu.detailIllustration = illImg;
        menu.previousButton = prev;
        menu.detailBackButton = detailBack;
        menu.nextButton = next;

        // Template stays hidden; list and detail screens start hidden
        // (tick them on in the prefab to edit their layout).
        rowTemplate.gameObject.SetActive(false);
        controlsScreen.gameObject.SetActive(false);
        detail.gameObject.SetActive(false);

        return root;
    }

    static VRControlRow BuildRowTemplate(Transform parent)
    {
        var rowRt = NewRect("Row Template", parent);
        var bg = rowRt.gameObject.AddComponent<Image>();
        bg.color = RowColor;

        var button = rowRt.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        var cb = button.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1f);
        cb.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        cb.selectedColor = Color.white;
        button.colors = cb;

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
        icon.raycastTarget = false;
        var iconLe = iconRt.gameObject.AddComponent<LayoutElement>();
        iconLe.preferredWidth = 56;
        iconLe.preferredHeight = 56;

        // Input badge
        var badgeRt = NewRect("Input Badge", rowRt);
        var badgeImg = badgeRt.gameObject.AddComponent<Image>();
        badgeImg.color = new Color(0.25f, 0.50f, 0.90f, 0.35f);
        badgeImg.raycastTarget = false;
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
        var description = Text(blockRt, "Description", "Description", 24, SoftText, TextAlignmentOptions.Left);

        // Chevron: shows the row can be opened
        var chevron = Text(rowRt, "Chevron", ">", 40, Accent, TextAlignmentOptions.Center, FontStyles.Bold);
        chevron.gameObject.AddComponent<LayoutElement>().preferredWidth = 30;

        var row = rowRt.gameObject.AddComponent<VRControlRow>();
        row.button = button;
        row.icon = icon;
        row.input = input;
        row.action = action;
        row.description = description;
        return row;
    }

    // ───────────────────────── Helpers ─────────────────────────

    /// <summary>Loads a PNG as a Sprite, switching its import type to Sprite if needed.</summary>
    static Sprite LoadSprite(string path)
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
