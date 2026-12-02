using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A stationary menu or deck label authored in the living room scene.</summary>
[SelectionBase, DisallowMultipleComponent]
public sealed class LivingRoomUIAnchor : MonoBehaviour
{
    public enum Kind { DJInstructions = 0, DeckLabel = 3 }

    [SerializeField] private Kind kind;
    [Tooltip("Deck labels only: which control this label names (0 volume, 1 start mix, 2 scratch A, " +
        "3 air horn, 4 bass drop, 5 crossfader, 6 scratch B).")]
    [SerializeField] private int control;
    [Tooltip("Deck labels only: label width in metres (before the anchor's scale).")]
    [SerializeField] private float width = 0.12f;

    internal Kind Type => kind;
    internal int Control => control;
    internal float Width => width;

    internal static LivingRoomUIAnchor Find(Kind kind, int control = 0)
    {
        foreach (var anchor in FindObjectsByType<LivingRoomUIAnchor>())
        {
            if (anchor.kind == kind && anchor.isActiveAndEnabled && (kind != Kind.DeckLabel || anchor.control == control))
                return anchor;
        }
        return null;
    }

    [SerializeField] private LivingRoomMenus.DJPanel instructions;

    internal LivingRoomMenus.DJPanel Instructions
    {
        get
        {
            if (instructions != null && instructions.Complete)
                return instructions;
            // Scenes saved before the panel references were serialized.
            var root = Saved;
            if (root == null) return null;
            instructions = new LivingRoomMenus.DJPanel
            {
                root = root,
                title = FindPart<TextMeshProUGUI>(root, "Heading"),
                goal = FindPart<TextMeshProUGUI>(root, "Goal"),
                meter = FindPart<TextMeshProUGUI>(root, "Meter Label"),
                action = FindPart<TextMeshProUGUI>(root, "Next Action"),
                navigation = FindPart<TextMeshProUGUI>(root, "Movement Hint"),
                fill = FindPart<RectTransform>(root, "Progress Fill")
            };
            return instructions.Complete ? instructions : null;
        }
    }

    internal RectTransform Saved => transform.Find("Menu") as RectTransform;

    /// <summary>Any UI piece by name, or a hidden stand-in if it is missing.</summary>
    internal static T FindPartOrSpare<T>(Transform root, string name) where T : Component
    {
        T part = FindPart<T>(root, name);
        if (part != null)
            return part;
        var spare = new GameObject(name + " (missing, not shown)", typeof(RectTransform));
        spare.transform.SetParent(root, false);
        spare.SetActive(false);
        return spare.TryGetComponent<T>(out var component) ? component : spare.AddComponent<T>();
    }

    internal static T FindPart<T>(Transform root, string name) where T : Component
    {
        foreach (T part in root.GetComponentsInChildren<T>(true))
        {
            if (part.name == name)
                return part;
        }
        return null;
    }

    /// <summary>Puts a menu of <paramref name="worldWidth"/> metres (at anchor scale 1) here.</summary>
    internal void Apply(RectTransform menu, float worldWidth)
    {
        if (menu.parent == transform)
            return;
        menu.SetPositionAndRotation(transform.position, transform.rotation);
        float parentScale = menu.parent != null ? menu.parent.lossyScale.x : 1f;
        float scale = worldWidth * transform.lossyScale.x / Mathf.Max(menu.sizeDelta.x, 1f);
        menu.localScale = Vector3.one * (scale / Mathf.Max(parentScale, 1e-6f));
    }

#if UNITY_EDITOR
    internal void Setup(Kind type, int controlIndex = 0, float labelWidth = 0.12f)
    {
        kind = type;

        control = controlIndex;
        width = labelWidth;
    }

    internal bool SaveIntoScene()
    {
        if (Saved != null)
            return false;
        RectTransform root = BuildMenu(transform);
        if (root == null)
            return false;
        root.name = "Menu";
        UnityEditor.Undo.RegisterCreatedObjectUndo(root.gameObject, "Save living room UI into scene");
        return true;
    }

    /// <summary>Builds this anchor's menu under <paramref name="parent"/>, filled with sample text.</summary>
    private RectTransform BuildMenu(Transform parent)
    {
        switch (kind)
        {
            case Kind.DJInstructions:
            {
                var panel = instructions = LivingRoomMenus.BuildDJPanel(parent);
                panel.title.text = "LOAD DECK A";
                panel.goal.text = "Choose a song on the board for each deck.";
                panel.meter.text = "TRACKS LOADED";
                panel.action.text = "TAP A SONG BUTTON OR POINT AND TRIGGER";
                panel.fill.anchorMax = new Vector2(0.5f, 1f);
                Fit(panel.root, Vector3.zero, LivingRoomMenus.DJPanelWidth);
                return panel.root;
            }
            case Kind.DeckLabel:
            {
                var label = LivingRoomMenus.BuildDeckLabel(parent);
                label.name.text = LivingRoomMenus.ControlName(control);
                label.hint.text = "REACH OR POINT HERE";
                Fit(label.root, Vector3.zero, width);
                return label.root;
            }
            default:
                return null;
        }
    }

    [UnityEditor.MenuItem("Tools/Living Room/Save UI Into Scene (editable)")]
    private static void SaveAllIntoScene()
    {
        int saved = 0;
        foreach (var anchor in FindObjectsByType<LivingRoomUIAnchor>(FindObjectsInactive.Include))
        {
            if (anchor.SaveIntoScene())
                saved++;
        }
        if (saved > 0)
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log(saved > 0
            ? $"Saved {saved} living room menus into the scene. Expand each UI anchor to edit its 'Menu'. Save the scene to keep them."
            : "Every living room UI anchor already has its menu saved in the scene.");
    }

    private static void Fit(RectTransform menu, Vector3 localPosition, float worldWidth)
    {
        menu.localPosition = localPosition;
        menu.localRotation = Quaternion.identity;
        menu.localScale = Vector3.one * (worldWidth / Mathf.Max(menu.sizeDelta.x, 1f));
    }

    private void OnDrawGizmos()
    {
        // A handle to grab even where the preview is hard to click.
        Gizmos.color = new Color(1f, 0.24f, 0.65f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, 0.03f * transform.lossyScale.x);
        Gizmos.DrawLine(transform.position, transform.position + transform.forward * 0.15f * transform.lossyScale.x);
    }
#endif
}

/// <summary>The living room's menus, built the same way in play and in the edit-mode preview.</summary>
internal static class LivingRoomMenus
{
    // Default world widths (metres) at anchor scale 1.
    internal const float DJPanelWidth = 0.78f;

    [System.Serializable]
    internal sealed class DJPanel
    {
        public RectTransform root;
        public TextMeshProUGUI title, goal, meter, action, navigation;
        public RectTransform fill;
        internal bool Complete => root && title && goal && meter && action && navigation && fill;
    }

    internal static DJPanel BuildDJPanel(Transform parent)
    {
        var panel = new LivingRoomBillboard(parent, "DJ Instructions", new Vector2(660, 320), 0.001f,
            LivingRoomBillboard.Accent);
        var result = new DJPanel { root = panel.Transform };
        result.title = panel.AddText("Heading", new Rect(24, 20, 612, 47), 36, LivingRoomBillboard.Accent, FontStyle.Bold);
        result.goal = panel.AddText("Goal", new Rect(32, 73, 596, 90), 30, LivingRoomBillboard.BodyText);
        result.meter = panel.AddText("Meter Label", new Rect(42, 164, 576, 20), 17, LivingRoomBillboard.MutedText,
            FontStyle.Bold);
        var track = panel.AddPanel("Progress Track", new Rect(42, 187, 576, 10), LivingRoomBillboard.Track);
        result.fill = LivingRoomBillboard.AddRounded(track, "Progress Fill", LivingRoomBillboard.Accent, 5f).rectTransform;
        result.fill.anchorMin = Vector2.zero;
        result.fill.anchorMax = Vector2.up;
        result.fill.offsetMin = result.fill.offsetMax = Vector2.zero;
        panel.AddPanel("Action Bar", new Rect(26, 211, 608, 55), LivingRoomBillboard.Accent);
        result.action = panel.AddText("Next Action", new Rect(39, 216, 582, 45), 28, LivingRoomBillboard.AccentInk,
            FontStyle.Bold);
        result.navigation = panel.AddText("Movement Hint", new Rect(25, 275, 610, 30), 23, LivingRoomBillboard.MutedText);
        return result;
    }

    /// <summary>A deck control's name plate (lies flat on the booth).</summary>
    internal static (RectTransform root, TextMeshProUGUI name, TextMeshProUGUI hint) BuildDeckLabel(Transform parent)
    {
        var tag = new LivingRoomBillboard(parent, "Deck Label", new Vector2(300, 96), 0.001f, LivingRoomBillboard.Accent);
        var name = tag.AddText("Name", new Rect(10, 8, 280, 44), 30, LivingRoomBillboard.Accent, FontStyle.Bold);
        var hint = tag.AddText("Hint", new Rect(10, 52, 280, 36), 21, LivingRoomBillboard.BodyText);
        return (tag.Transform, name, hint);
    }

    internal static string ControlName(int control) => control switch
    {
        0 => "VOLUME",
        1 => "START MIX",
        2 => "SCRATCH A",
        3 => "AIR HORN",
        4 => "BASS DROP",
        5 => "CROSSFADER",
        6 => "SCRATCH B",
        _ => "CONTROL"
    };
}
