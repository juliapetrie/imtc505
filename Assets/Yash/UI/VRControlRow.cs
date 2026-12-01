using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Fills one row of the Controls screen from a ControlEntry.</summary>
public class VRControlRow : MonoBehaviour
{
    public Image icon;
    public TextMeshProUGUI input;
    public TextMeshProUGUI action;
    public TextMeshProUGUI description;

    public void Set(ControlEntry entry)
    {
        if (input != null) input.text = entry.inputLabel;
        if (action != null) action.text = entry.actionName;

        if (description != null)
        {
            bool hasDescription = !string.IsNullOrWhiteSpace(entry.description);
            description.gameObject.SetActive(hasDescription);
            description.text = entry.description;
        }

        if (icon != null)
        {
            icon.gameObject.SetActive(entry.icon != null);
            icon.sprite = entry.icon;
        }
    }
}
