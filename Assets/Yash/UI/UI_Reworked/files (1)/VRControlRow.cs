using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>One row of the Controls list. Pressing it opens that control's detail page.</summary>
public class VRControlRow : MonoBehaviour
{
    public Button button;
    public Image icon;
    public TextMeshProUGUI input;
    public TextMeshProUGUI action;
    public TextMeshProUGUI description;

    public void Init(int index, ControlEntry entry, UnityAction<int> onClicked)
    {
        Set(entry);
        if (button == null) return;
        button.onClick.RemoveAllListeners();
        if (onClicked != null) button.onClick.AddListener(() => onClicked(index));
    }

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
