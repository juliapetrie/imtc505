using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Makes a UI button obviously react when an XR ray (or mouse) hovers it:
/// recolors the fill and label and scales the button up slightly.
/// Uses unscaled time so it still animates while the game is paused.
/// </summary>
public class ButtonHoverEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Tooltip("Background graphic to recolor on hover.")]
    public Graphic fill;
    public Color fillHoverColor = new Color(0.9137255f, 0.57254905f, 0.29411766f, 1f);

    [Tooltip("Text to recolor on hover.")]
    public TMP_Text label;
    public Color labelHoverColor = new Color(0.06666667f, 0.105882354f, 0.13333334f, 1f);

    [Tooltip("Size multiplier while hovered (1 = no change).")]
    public float hoverScale = 1.05f;
    [Tooltip("How quickly the effect fades in and out.")]
    public float speed = 14f;

    Color fillNormal, labelNormal;
    Vector3 baseScale;
    bool hovered;
    bool initialized;

    void Awake()
    {
        if (fill != null) fillNormal = fill.color;
        if (label != null) labelNormal = label.color;
        baseScale = transform.localScale;
        initialized = true;
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;

    void Update()
    {
        float t = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
        if (fill != null) fill.color = Color.Lerp(fill.color, hovered ? fillHoverColor : fillNormal, t);
        if (label != null) label.color = Color.Lerp(label.color, hovered ? labelHoverColor : labelNormal, t);
        transform.localScale = Vector3.Lerp(transform.localScale, baseScale * (hovered ? hoverScale : 1f), t);
    }

    void OnDisable()
    {
        // Clicking switches pages, so the pointer never "exits" — reset so it isn't stuck highlighted.
        hovered = false;
        if (!initialized) return;
        if (fill != null) fill.color = fillNormal;
        if (label != null) label.color = labelNormal;
        transform.localScale = baseScale;
    }
}
