using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One line on the Controls screen: which input, what it's called, what it does.</summary>
[Serializable]
public class ControlEntry
{
    [Tooltip("The physical input, e.g. 'Right Trigger' or 'Left Stick'.")]
    public string inputLabel = "Button";

    [Tooltip("What it does in your game, e.g. 'Grab' or 'Teleport'.")]
    public string actionName = "Action";

    [TextArea(1, 3)]
    [Tooltip("Main instruction, e.g. 'Use the right thumbstick to teleport.' Shown in the list and on the detail page.")]
    public string description = "";

    [TextArea(1, 3)]
    [Tooltip("Smaller second line on the detail page, e.g. 'Push forward to aim, then release to jump.'")]
    public string hint = "";

    [Tooltip("Optional small icon shown on the list row.")]
    public Sprite icon;

    [Tooltip("Optional large picture shown on the detail page (e.g. controller + arrow).")]
    public Sprite illustration;

    public ControlEntry() { }

    public ControlEntry(string inputLabel, string actionName, string description = "", string hint = "",
        Sprite icon = null, Sprite illustration = null)
    {
        this.inputLabel = inputLabel;
        this.actionName = actionName;
        this.description = description;
        this.hint = hint;
        this.icon = icon;
        this.illustration = illustration;
    }
}

/// <summary>
/// Optional reusable asset holding a controls list.
/// Create via: Right-click ▸ Create ▸ VR Game Menu ▸ Controls Profile,
/// then drag it into the "Profile" slot on the VRGameMenu component.
/// </summary>
[CreateAssetMenu(fileName = "NewControlsProfile", menuName = "VR Game Menu/Controls Profile")]
public class VRControlsProfile : ScriptableObject
{
    public List<ControlEntry> controls = new List<ControlEntry>();
}
