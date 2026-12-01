using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Controller for the VR Game Menu prefab: Play, Pause and a separate Controls screen.
/// Edit the "Controls" list in the Inspector (or assign a VRControlsProfile asset)
/// to change what the Controls screen tells the player.
/// </summary>
public class VRGameMenu : MonoBehaviour
{
    [Header("Controls shown to the player")]
    [Tooltip("Optional. If assigned, this asset's list is shown instead of the list below.")]
    public VRControlsProfile profile;

    [Tooltip("Edit these in the Inspector: add, remove or reorder entries.")]
    public List<ControlEntry> controls = new List<ControlEntry>
    {
        new ControlEntry("Left Stick",        "Move",     "Walk or glide around the world."),
        new ControlEntry("Right Stick",       "Turn",     "Snap or smooth turn."),
        new ControlEntry("Grip (either hand)","Grab",     "Hold to pick up and carry objects."),
        new ControlEntry("Trigger",           "Interact", "Press buttons and use held items."),
        new ControlEntry("Primary Button (A)","Action",   "Replace with your own core mechanic."),
        new ControlEntry("Menu Button",       "Menu",     "Open or close this menu."),
    };

    [Header("Placement")]
    [Tooltip("Defaults to Camera.main (your XR camera).")]
    public Transform head;
    public float distanceFromHead = 1.4f;
    [Tooltip("Metres above (+) or below (-) eye level for the menu centre.")]
    public float heightOffset = -0.1f;
    public bool recenterOnStart = true;

    [Header("Behaviour")]
    public bool pauseAudioWithGame = true;
    [Tooltip("Hide the menu when Play is pressed.")]
    public bool hideMenuOnPlay = true;
    [Tooltip("Pause the game automatically when the menu is reopened.")]
    public bool pauseWhenMenuOpens = true;
    [Tooltip("Controller button that shows/hides the menu (e.g. the left Menu button).")]
    public InputActionProperty menuToggleAction;

    [Header("Events (hook your game logic here)")]
    public UnityEvent onPlay;
    public UnityEvent onPause;

    [Header("UI references (already set on the prefab)")]
    public Canvas canvas;
    public GameObject mainScreen;
    public GameObject controlsScreen;
    public Button playButton;
    public Button pauseButton;
    public Button controlsButton;
    public Button backButton;
    public TextMeshProUGUI statusText;
    public ScrollRect scrollRect;
    public RectTransform controlsContent;
    public VRControlRow rowTemplate;

    public bool IsPaused { get; private set; }

    List<ControlEntry> ActiveControls => profile != null ? profile.controls : controls;

    // ───────────────────────── Lifecycle ─────────────────────────

    void Awake()
    {
        if (playButton != null) playButton.onClick.AddListener(Play);
        if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
        if (controlsButton != null) controlsButton.onClick.AddListener(ShowControls);
        if (backButton != null) backButton.onClick.AddListener(ShowMain);
    }

    void Start()
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (canvas != null && canvas.worldCamera == null) canvas.worldCamera = Camera.main;

        RefreshControls();
        ShowMain();
        ApplyPauseState(false, invokeEvents: false);
        if (recenterOnStart) Recenter();
    }

    void OnDestroy()
    {
        // Never leave the game frozen if the menu is destroyed while paused.
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    // ───────────────────────── Public API ─────────────────────────

    public bool IsMenuVisible => canvas != null && canvas.gameObject.activeSelf;

    public void Play()
    {
        ApplyPauseState(false, true);
        if (hideMenuOnPlay) HideMenu();
    }

    public void Pause() => ApplyPauseState(true, true);

    public void HideMenu()
    {
        if (canvas != null) canvas.gameObject.SetActive(false);
    }

    public void ShowMenu()
    {
        if (canvas == null) return;
        Recenter();
        canvas.gameObject.SetActive(true);
        ShowMain();
        if (pauseWhenMenuOpens) Pause();
    }

    /// <summary>Hook this to a controller button: opens (and pauses) the menu, or resumes and closes it.</summary>
    public void ToggleMenu()
    {
        if (IsMenuVisible)
        {
            ApplyPauseState(false, true);
            HideMenu();
        }
        else
        {
            ShowMenu();
        }
    }

    void OnEnable()
    {
        var action = menuToggleAction.action;
        if (action == null) return;
        action.performed += OnToggleAction;
        action.Enable();
    }

    void OnDisable()
    {
        var action = menuToggleAction.action;
        if (action == null) return;
        action.performed -= OnToggleAction;
    }

    void OnToggleAction(InputAction.CallbackContext ctx) => ToggleMenu();

    public void ShowControls()
    {
        RefreshControls(); // picks up any Inspector edits made during play
        mainScreen.SetActive(false);
        controlsScreen.SetActive(true);
    }

    public void ShowMain()
    {
        controlsScreen.SetActive(false);
        mainScreen.SetActive(true);
    }

    /// <summary>Moves the menu in front of the player's current view.</summary>
    public void Recenter()
    {
        if (head == null) return;
        Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
        flatForward.Normalize();

        transform.position = head.position + flatForward * distanceFromHead + Vector3.up * heightOffset;
        transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
    }

    /// <summary>Replace the whole controls list from code.</summary>
    public void SetControls(List<ControlEntry> newControls)
    {
        profile = null;
        controls = new List<ControlEntry>(newControls);
        RefreshControls();
    }

    /// <summary>Add one control from code, e.g. AddControl("Left Trigger", "Cast Spell", "Hold to charge.").</summary>
    public void AddControl(string inputLabel, string actionName, string description = "", Sprite icon = null)
    {
        if (profile != null) profile.controls.Add(new ControlEntry(inputLabel, actionName, description, icon));
        else controls.Add(new ControlEntry(inputLabel, actionName, description, icon));
        RefreshControls();
    }

    /// <summary>Rebuilds the rows on the Controls screen from the current list.</summary>
    [ContextMenu("Refresh Controls")]
    public void RefreshControls()
    {
        if (controlsContent == null || rowTemplate == null) return;

        for (int i = controlsContent.childCount - 1; i >= 0; i--)
        {
            Transform child = controlsContent.GetChild(i);
            if (child == rowTemplate.transform) continue;
            child.gameObject.SetActive(false); // so layout ignores it immediately
            Destroy(child.gameObject);
        }

        List<ControlEntry> list = ActiveControls;
        if (list != null)
        {
            for (int i = 0; i < list.Count; i++)
            {
                VRControlRow row = Instantiate(rowTemplate, controlsContent);
                row.name = "Row " + (i + 1);
                row.gameObject.SetActive(true);
                row.Set(list[i]);
            }
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(controlsContent);
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
    }

    // ───────────────────────── State ─────────────────────────

    void ApplyPauseState(bool paused, bool invokeEvents)
    {
        IsPaused = paused;
        Time.timeScale = paused ? 0f : 1f;
        if (pauseAudioWithGame) AudioListener.pause = paused;

        if (playButton != null) playButton.interactable = paused;
        if (pauseButton != null) pauseButton.interactable = !paused;
        if (statusText != null)
            statusText.text = paused ? "<color=#F0A020>PAUSED</color>" : "<color=#33CC77>PLAYING</color>";

        if (!invokeEvents) return;
        if (paused) onPause?.Invoke(); else onPlay?.Invoke();
    }
}
