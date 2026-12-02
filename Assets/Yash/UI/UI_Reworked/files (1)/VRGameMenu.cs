using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Controller for the VR Game Menu prefab.
///  - PLAY closes the menu.
///  - CONTROLS opens a list of controls; tap one for its detail page (Previous / Back / Next).
///  - While the menu is visible, overall game audio fades down; it fades back up when the menu closes.
///  - The game itself is NOT paused.
/// </summary>
public class VRGameMenu : MonoBehaviour
{
    [Header("Controls shown to the player")]
    [Tooltip("Optional. If assigned, this asset's list is shown instead of the list below.")]
    public VRControlsProfile profile;

    [Tooltip("Edit these in the Inspector: add, remove or reorder entries.")]
    public List<ControlEntry> controls = new List<ControlEntry>
    {
        new ControlEntry("Left Stick",         "Move",     "Walk or glide around the world."),
        new ControlEntry("Right Stick (sideways)", "Turn", "Snap or smooth turn."),
        new ControlEntry("Right Thumbstick",   "Teleport", "Use the right thumbstick to teleport.",
                                                           "Push forward to aim, then release to jump."),
        new ControlEntry("Grip (either hand)", "Grab",     "Hold to pick up and carry objects."),
        new ControlEntry("Trigger",            "Interact", "Press buttons and use held items."),
        new ControlEntry("Primary Button (A)", "Action",   "Replace with your own core mechanic."),
        new ControlEntry("Menu Button",        "Menu",     "Open or close this menu."),
    };

    [Header("Detail page")]
    [Tooltip("Small heading above each detail page, shown as 'HEADING  ·  3/7'.")]
    public string detailHeader = "BASIC CONTROLS";

    [Header("Placement")]
    [Tooltip("Defaults to Camera.main (your XR camera).")]
    public Transform head;
    public float distanceFromHead = 1.4f;
    [Tooltip("Metres above (+) or below (-) eye level for the menu centre.")]
    public float heightOffset = -0.1f;
    public bool recenterOnStart = true;

    [Header("Behaviour")]
    [Tooltip("Hide the menu when Play is pressed.")]
    public bool hideMenuOnPlay = true;
    [Tooltip("Controller button that shows/hides the menu (e.g. the left Menu button).")]
    public InputActionProperty menuToggleAction;

    [Header("Audio ducking")]
    [Range(0f, 1f)]
    [Tooltip("Overall game volume while the menu is open, as a fraction of normal (0.25 = quarter volume).")]
    public float menuVolume = 0.25f;
    [Tooltip("Seconds to fade between normal and quiet.")]
    public float audioFadeTime = 0.35f;

    [Header("Events")]
    public UnityEvent onPlay;

    [Header("UI references (already set on the prefab)")]
    public Canvas canvas;
    public GameObject mainScreen;
    public GameObject controlsScreen;
    public GameObject detailScreen;
    public Button playButton;
    public Button controlsButton;
    public Button backButton;            // list -> main menu
    public ScrollRect scrollRect;
    public RectTransform controlsContent;
    public VRControlRow rowTemplate;

    [Header("Detail page references")]
    public TextMeshProUGUI detailHeaderText;
    public TextMeshProUGUI detailTitle;
    public TextMeshProUGUI detailInputLabel;
    public TextMeshProUGUI detailInstruction;
    public TextMeshProUGUI detailHint;
    public Image detailIllustration;
    public Button previousButton;
    public Button detailBackButton;      // detail -> list
    public Button nextButton;

    public bool IsMenuVisible => canvas != null && canvas.gameObject.activeSelf;

    int currentPage;
    float baseVolume = 1f;

    List<ControlEntry> ActiveControls => profile != null ? profile.controls : controls;

    // ───────────────────────── Lifecycle ─────────────────────────

    /// <summary>Hides the Pause button and PLAYING/PAUSED label left over from older versions of the prefab.</summary>
    void RemoveLegacyPauseUI()
    {
        if (canvas == null) return;

        bool found = false;
        foreach (Transform t in canvas.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Pause Button" || t.name == "Status")
            {
                t.gameObject.SetActive(false);
                found = true;
            }
        }
        if (!found) return;

        // Close the gap: centre Play and Controls side by side.
        if (playButton != null)
        {
            var rt = (RectTransform)playButton.transform;
            rt.anchoredPosition = new Vector2(-180f, rt.anchoredPosition.y);
        }
        if (controlsButton != null)
        {
            var rt = (RectTransform)controlsButton.transform;
            rt.anchoredPosition = new Vector2(180f, rt.anchoredPosition.y);
        }
    }

    void Awake()
    {
        RemoveLegacyPauseUI();

        if (playButton != null) playButton.onClick.AddListener(Play);
        if (controlsButton != null) controlsButton.onClick.AddListener(ShowControls);
        if (backButton != null) backButton.onClick.AddListener(ShowMain);
        if (previousButton != null) previousButton.onClick.AddListener(PreviousPage);
        if (nextButton != null) nextButton.onClick.AddListener(NextPage);
        if (detailBackButton != null) detailBackButton.onClick.AddListener(ShowList);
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
        if (action != null) action.performed -= OnToggleAction;

        // Never leave the game's audio turned down if the menu goes away.
        AudioListener.volume = baseVolume;
    }

    void Start()
    {
        baseVolume = AudioListener.volume;

        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (canvas != null && canvas.worldCamera == null) canvas.worldCamera = Camera.main;

        RefreshControls();
        ShowMain();
        if (recenterOnStart) Recenter();
    }

    void Update()
    {
        // Menu open => quieter, menu closed => normal. Uses unscaled time so it works at any timeScale.
        float target = IsMenuVisible ? baseVolume * menuVolume : baseVolume;
        if (Mathf.Approximately(AudioListener.volume, target)) return;

        AudioListener.volume = audioFadeTime <= 0f
            ? target
            : Mathf.MoveTowards(AudioListener.volume, target,
                Mathf.Max(baseVolume, 0.0001f) / audioFadeTime * Time.unscaledDeltaTime);
    }

    void OnToggleAction(InputAction.CallbackContext ctx) => ToggleMenu();

    // ───────────────────────── Menu visibility ─────────────────────────

    public void Play()
    {
        onPlay?.Invoke();
        if (hideMenuOnPlay) HideMenu();
    }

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
    }

    /// <summary>Hook this to a controller button: opens the menu (audio ducks) or closes it (audio restores).</summary>
    public void ToggleMenu()
    {
        if (IsMenuVisible) HideMenu(); else ShowMenu();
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

    // ───────────────────────── Screens ─────────────────────────

    public void ShowMain()
    {
        SetScreens(main: true, list: false, detail: false);
    }

    /// <summary>Opens the Controls list (rebuilt from the current list, so Inspector edits show up).</summary>
    public void ShowControls()
    {
        RefreshControls();
        ShowList();
    }

    public void ShowList()
    {
        SetScreens(main: false, list: true, detail: false);
    }

    /// <summary>Opens the detail page for one control (the "Teleport" style page).</summary>
    public void ShowDetail(int index)
    {
        List<ControlEntry> list = ActiveControls;
        if (list == null || list.Count == 0) return;

        currentPage = Mathf.Clamp(index, 0, list.Count - 1);
        ControlEntry entry = list[currentPage];

        if (detailHeaderText != null)
            detailHeaderText.text = detailHeader + "  ·  " + (currentPage + 1) + "/" + list.Count;
        if (detailTitle != null) detailTitle.text = entry.actionName;
        if (detailInputLabel != null) detailInputLabel.text = entry.inputLabel;
        if (detailInstruction != null) detailInstruction.text = entry.description;

        if (detailHint != null)
        {
            detailHint.gameObject.SetActive(!string.IsNullOrWhiteSpace(entry.hint));
            detailHint.text = entry.hint;
        }

        if (detailIllustration != null)
        {
            detailIllustration.gameObject.SetActive(entry.illustration != null);
            detailIllustration.sprite = entry.illustration;
        }

        if (previousButton != null) previousButton.interactable = currentPage > 0;
        if (nextButton != null) nextButton.interactable = currentPage < list.Count - 1;

        SetScreens(main: false, list: false, detail: true);
    }

    public void NextPage() => ShowDetail(currentPage + 1);
    public void PreviousPage() => ShowDetail(currentPage - 1);

    void SetScreens(bool main, bool list, bool detail)
    {
        if (mainScreen != null) mainScreen.SetActive(main);
        if (controlsScreen != null) controlsScreen.SetActive(list);
        if (detailScreen != null) detailScreen.SetActive(detail);
    }

    // ───────────────────────── Customising the list from code ─────────────────────────

    /// <summary>Replace the whole controls list from code.</summary>
    public void SetControls(List<ControlEntry> newControls)
    {
        profile = null;
        controls = new List<ControlEntry>(newControls);
        RefreshControls();
    }

    /// <summary>Add one control from code, e.g. AddControl("Left Trigger", "Cast Spell", "Hold to charge.").</summary>
    public void AddControl(string inputLabel, string actionName, string description = "", string hint = "",
        Sprite icon = null, Sprite illustration = null)
    {
        var entry = new ControlEntry(inputLabel, actionName, description, hint, icon, illustration);
        if (profile != null) profile.controls.Add(entry);
        else controls.Add(entry);
        RefreshControls();
    }

    /// <summary>Rebuilds the rows on the Controls list from the current data.</summary>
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
                row.Init(i, list[i], ShowDetail);
            }
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(controlsContent);
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
    }
}
