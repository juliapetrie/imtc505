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
    [Tooltip("Optional extra explanation shown under the action name.")]
    public string description = "";

    [Tooltip("Optional icon (e.g. a controller button graphic).")]
    public Sprite icon;

    public ControlEntry() { }

    public ControlEntry(string inputLabel, string actionName, string description = "", Sprite icon = null)
    {
        this.inputLabel = inputLabel;
        this.actionName = actionName;
        this.description = description;
        this.icon = icon;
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
