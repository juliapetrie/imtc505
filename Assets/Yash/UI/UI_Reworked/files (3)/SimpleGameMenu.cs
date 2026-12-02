using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Afterglow.SimpleTutorial
{
    // One controls page. Edit these in the Inspector to change what each page says.
    [System.Serializable]
    public sealed class MenuControl
    {
        [Tooltip("The physical input, e.g. Right Thumbstick. Shown as the callout beside the picture.")]
        public string inputLabel = "Button";
        [Tooltip("Page title, e.g. Teleport.")]
        public string title = "Action";
        [TextArea(1, 3)]
        [Tooltip("Main instruction, e.g. Use the right thumbstick to teleport.")]
        public string instruction = "";
        [TextArea(1, 3)]
        [Tooltip("Smaller second line, e.g. Push forward to aim, then release to jump.")]
        public string tip = "";
        [Tooltip("Optional picture shown on the page.")]
        public Sprite illustration;

        public MenuControl() { }

        public MenuControl(string inputLabel, string title, string instruction, string tip = "", Sprite illustration = null)
        {
            this.inputLabel = inputLabel;
            this.title = title;
            this.instruction = instruction;
            this.tip = tip;
            this.illustration = illustration;
        }
    }

    // In-game menu in the tutorial's page style:
    //  Home page      : PLAY (closes the menu) and CONTROLS (opens the controls pages).
    //  Controls pages : one page per entry in "Controls", paged with Back / Next, Menu returns Home.
    //  A controller button shows / hides the menu; overall game audio fades down while it is visible.
    //  The game is NOT paused.
    [DisallowMultipleComponent]
    public sealed class SimpleGameMenu : MonoBehaviour
    {
        [Header("Controls pages (edit these)")]
        [Tooltip("Shown above each title as 'BASIC CONTROLS  ·  3/6'.")]
        [SerializeField] private string kickerPrefix = "BASIC CONTROLS";
        [SerializeField] private MenuControl[] controls =
        {
            new MenuControl("Headset", "Look Around", "Turn your head to look around.", "Look at things to focus on them."),
            new MenuControl("Left Thumbstick", "Move", "Use the left thumbstick to move.", "Push in any direction to walk that way."),
            new MenuControl("Right Thumbstick", "Teleport", "Use the right thumbstick to teleport.", "Push forward to aim, then release to jump."),
            new MenuControl("Right Thumbstick", "Turn", "Push the right thumbstick left or right to turn.", "Each push turns you a small step."),
            new MenuControl("Trigger", "Select", "Point at something and press the trigger to select it.", "A ray shows where you are pointing."),
            new MenuControl("Grip", "Grab & Release", "Hold the grip button to grab an object.", "Let go of the grip to release it."),
        };

        [Header("Behaviour")]
        [SerializeField] private bool startVisible = true;
        [Tooltip("Close the menu when PLAY is pressed.")]
        [SerializeField] private bool hideOnPlay = true;
        [Tooltip("Bind to the left controller Menu button, e.g. <XRController>{LeftHand}/{MenuButton} (use Listen).")]
        [SerializeField] private InputActionProperty menuToggleAction;

        [Header("Placement")]
        [Tooltip("Defaults to Camera.main (your XR camera).")]
        [SerializeField] private Transform head;
        [SerializeField] private float distanceFromHead = 1.5f;
        [Tooltip("Metres above (+) or below (-) eye level for the menu centre.")]
        [SerializeField] private float heightOffset = -0.1f;
        [SerializeField] private bool recenterOnShow = true;

        [Header("Audio ducking")]
        [Range(0f, 1f)]
        [Tooltip("Overall game volume while the menu is visible, as a fraction of normal (0.25 = quarter volume).")]
        [SerializeField] private float menuVolume = 0.25f;
        [Tooltip("Seconds to fade between normal and quiet.")]
        [SerializeField] private float fadeSeconds = 0.35f;

        [Header("Events")]
        [SerializeField] private UnityEvent onPlay = new UnityEvent();

        [Header("Scene references (set by the prefab)")]
        [SerializeField] private GameObject canvasRoot;
        [SerializeField] private GameObject homePage;
        [SerializeField] private GameObject controlsPage;
        [SerializeField] private Button playButton;
        [SerializeField] private Button controlsButton;
        [SerializeField] private Button backButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private Button menuButton;
        [SerializeField] private TMP_Text nextLabel;
        [SerializeField] private TMP_Text kickerText;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text inputLabelText;
        [SerializeField] private TMP_Text instructionText;
        [SerializeField] private TMP_Text tipText;
        [SerializeField] private Image illustration;

        private int currentIndex;
        private int lastNavigationFrame = -1;
        private float baseVolume = 1f;

        public bool IsVisible => canvasRoot != null && canvasRoot.activeSelf;
        public int CurrentIndex => currentIndex;

        private void Awake()
        {
            baseVolume = AudioListener.volume;
            if (canvasRoot == null) { Debug.LogError("Afterglow: Canvas Root is not assigned.", this); enabled = false; return; }

            if (playButton != null) playButton.onClick.AddListener(Play);
            if (controlsButton != null) controlsButton.onClick.AddListener(ShowControls);
            if (backButton != null) backButton.onClick.AddListener(Back);
            if (nextButton != null) nextButton.onClick.AddListener(Next);
            if (menuButton != null) menuButton.onClick.AddListener(ShowHome);
        }

        private void OnEnable()
        {
            InputAction action = menuToggleAction.action;
            if (action == null) return;
            action.performed += OnToggle;
            action.Enable();
        }

        private void OnDisable()
        {
            InputAction action = menuToggleAction.action;
            if (action != null) action.performed -= OnToggle;

            // Never leave the game's audio turned down if the menu goes away (e.g. on scene load).
            AudioListener.volume = baseVolume;
        }

        private void Start()
        {
            if (head == null && Camera.main != null) head = Camera.main.transform;
            SetVisible(startVisible);
        }

        private void Update()
        {
            // Menu visible => quieter, hidden => normal. Unscaled time so it works at any timeScale.
            float target = IsVisible ? baseVolume * menuVolume : baseVolume;
            if (Mathf.Approximately(AudioListener.volume, target)) return;

            AudioListener.volume = fadeSeconds <= 0f
                ? target
                : Mathf.MoveTowards(AudioListener.volume, target,
                    Mathf.Max(baseVolume, 0.0001f) / fadeSeconds * Time.unscaledDeltaTime);
        }

        private void OnToggle(InputAction.CallbackContext context) => Toggle();

        private bool CanNavigate()
        {
            if (lastNavigationFrame == Time.frameCount) return false;
            lastNavigationFrame = Time.frameCount;
            return true;
        }

        // ── Visibility ──
        public void Show() => SetVisible(true);
        public void Hide() => SetVisible(false);
        public void Toggle() { if (IsVisible) Hide(); else Show(); }

        public void Play()
        {
            onPlay?.Invoke();
            if (hideOnPlay) Hide();
        }

        // Moves the menu in front of the player's current view.
        public void Recenter()
        {
            if (head == null) return;
            Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            transform.position = head.position + flatForward * distanceFromHead + Vector3.up * heightOffset;
            transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
        }

        private void SetVisible(bool visible)
        {
            if (canvasRoot == null) return;
            if (visible)
            {
                if (recenterOnShow) Recenter();
                canvasRoot.SetActive(true);
                SetPages(true);
            }
            else
            {
                canvasRoot.SetActive(false);
            }
        }

        // ── Pages ──
        public void ShowHome()
        {
            if (!CanNavigate()) return;
            SetPages(true);
        }

        public void ShowControls()
        {
            if (!CanNavigate()) return;
            ShowControl(0);
        }

        public void Next()
        {
            if (!CanNavigate()) return;
            if (controls == null || currentIndex >= controls.Length - 1) SetPages(true);
            else ShowControl(currentIndex + 1);
        }

        public void Back()
        {
            if (!CanNavigate()) return;
            if (currentIndex <= 0) SetPages(true);
            else ShowControl(currentIndex - 1);
        }

        // Shows one controls page by index (clamped).
        public void ShowControl(int index)
        {
            if (controls == null || controls.Length == 0) return;
            currentIndex = Mathf.Clamp(index, 0, controls.Length - 1);
            MenuControl c = controls[currentIndex];

            if (kickerText != null) kickerText.text = kickerPrefix + "  ·  " + (currentIndex + 1) + "/" + controls.Length;
            if (titleText != null) titleText.text = c.title;
            if (inputLabelText != null) inputLabelText.text = c.inputLabel;
            if (instructionText != null) instructionText.text = c.instruction;
            if (tipText != null)
            {
                tipText.gameObject.SetActive(!string.IsNullOrWhiteSpace(c.tip));
                tipText.text = c.tip;
            }
            if (illustration != null)
            {
                illustration.gameObject.SetActive(c.illustration != null);
                illustration.sprite = c.illustration;
            }
            if (nextLabel != null) nextLabel.text = currentIndex >= controls.Length - 1 ? "DONE" : "NEXT";

            SetPages(false);
        }

        private void SetPages(bool home)
        {
            if (homePage != null) homePage.SetActive(home);
            if (controlsPage != null) controlsPage.SetActive(!home);
        }

        // ── Customising from code ──
        public void SetControls(MenuControl[] newControls)
        {
            controls = newControls;
            currentIndex = 0;
        }

        public void AddControl(string inputLabel, string title, string instruction, string tip = "", Sprite illustration = null)
        {
            int n = controls != null ? controls.Length : 0;
            var list = new MenuControl[n + 1];
            if (n > 0) System.Array.Copy(controls, list, n);
            list[n] = new MenuControl(inputLabel, title, instruction, tip, illustration);
            controls = list;
        }

        // Right-click the component header to re-read the Inspector text while testing in Play mode.
        [ContextMenu("Refresh Current Page")]
        private void RefreshCurrentPage()
        {
            if (controlsPage != null && controlsPage.activeSelf) ShowControl(currentIndex);
        }
    }
}
