using TMPro;
using UnityEngine;
using UnityEngine.UI;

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

    internal TextMeshProUGUI AddText(string name, Rect bounds, int fontSize, Color color, FontStyle style = FontStyle.Normal)
    {
        // TextMesh Pro (signed distance field) stays sharp in a headset at any distance, unlike legacy Text.
        var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(content, false);
        Place(text.rectTransform, bounds);
        text.fontSize = fontSize;
        text.fontStyle = style switch
        {
            FontStyle.Bold => FontStyles.Bold,
            FontStyle.Italic => FontStyles.Italic,
            FontStyle.BoldAndItalic => FontStyles.Bold | FontStyles.Italic,
            _ => FontStyles.Normal
        };
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.overflowMode = TextOverflowModes.Truncate;
        text.enableAutoSizing = true;
        text.fontSizeMin = Mathf.Max(14, fontSize - 15);
        text.fontSizeMax = fontSize;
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
        if (roundedSprite == null)
            roundedSprite = Resources.Load<Sprite>("MenuRoundedRect");
        image.sprite = roundedSprite;
        image.type = Image.Type.Sliced;
        // A world-space canvas maps one sprite pixel to one canvas unit at multiplier 1.
        image.pixelsPerUnitMultiplier = SpriteRadius / Mathf.Max(1f, radius);
        return image;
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


internal sealed class LivingRoomPopup
{
    private readonly RectTransform popup;
    private readonly CanvasGroup group;

    internal LivingRoomPopup(RectTransform popup)
    {
        this.popup = popup;
        if (!popup.TryGetComponent(out group))
            group = popup.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;
        popup.gameObject.SetActive(false);
    }

    internal void Update(bool visible, float dt)
    {
        group.alpha = Mathf.MoveTowards(group.alpha, visible ? 1f : 0f, dt * 3.5f);
        bool active = group.alpha > 0f;
        if (popup.gameObject.activeSelf != active)
            popup.gameObject.SetActive(active);
    }
}
