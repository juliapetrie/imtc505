using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// World-space VR pause menu. Hook your always-visible pause button's OnClick to TogglePause().
/// Opening: places the board in front of the player, dims audio, (optionally) freezes time.
/// The Play button calls Resume(); Controls/Back switch between the two pages.
/// </summary>
public class PauseMenuController : MonoBehaviour
{
    [Header("UI")]
    public GameObject panel;
    public GameObject mainPage;
    public GameObject controlsPage;
    public Canvas worldCanvas;

    [Header("Placement")]
    [Tooltip("Metres in front of the headset the menu appears.")]
    public float distanceFromCamera = 1.5f;
    [Tooltip("Metres above (+) or below (-) eye height.")]
    public float verticalOffset = -0.05f;

    [Header("Audio")]
    [Tooltip("Master volume multiplier while paused (0 = silent, 1 = no dimming).")]
    [Range(0f, 1f)] public float pausedVolume = 0.2f;
    public float fadeDuration = 0.25f;

    [Header("Gameplay")]
    [Tooltip("Sets Time.timeScale to 0 while paused (stops physics, animations and smooth locomotion).")]
    public bool freezeTime = true;
    [Tooltip("Automatically disable every XR Interaction Toolkit LocomotionProvider (teleport, snap/continuous turn, move) while paused.")]
    public bool autoFindLocomotion = true;
    [Tooltip("Any extra components to disable while paused.")]
    public Behaviour[] disableWhilePaused;

#if ENABLE_INPUT_SYSTEM
    [Header("Controller Input")]
    [Tooltip("Toggles the menu. Defaults to the B button on the right controller. " +
             "You can switch this to 'Use Reference' and pick an action from your XRI input actions instead.")]
    public InputActionProperty toggleAction = new InputActionProperty(
        new InputAction("Toggle Pause", InputActionType.Button, "<XRController>{RightHand}/secondaryButton"));
#endif

    [Header("Testing")]
    [Tooltip("Open the menu automatically when Play mode starts.")]
    public bool openOnStart = false;
    [Tooltip("In the Editor, press P on the keyboard to toggle the menu.")]
    public bool editorKeyboardToggle = true;

    public UnityEvent onPaused;
    public UnityEvent onResumed;

    public bool IsPaused { get; private set; }

    readonly List<Behaviour> disabledByPause = new List<Behaviour>();
    float volumeBeforePause = 1f;
    float timeScaleBeforePause = 1f;
    Coroutine fadeRoutine;

    void Awake()
    {
        if (worldCanvas == null) worldCanvas = GetComponent<Canvas>();
        if (panel != null) panel.SetActive(false);
    }

    void Start()
    {
        if (worldCanvas != null && worldCanvas.worldCamera == null)
            worldCanvas.worldCamera = Camera.main;
        if (openOnStart) StartCoroutine(OpenNextFrame());
    }

    IEnumerator OpenNextFrame()
    {
        yield return null; // let the XR rig get the headset position first
        Pause();
    }

#if UNITY_EDITOR && ENABLE_INPUT_SYSTEM
    void Update()
    {
        if (editorKeyboardToggle && Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
            TogglePause();
    }
#endif

#if ENABLE_INPUT_SYSTEM
    void OnEnable()
    {
        if (toggleAction.action == null) return;
        toggleAction.action.performed += OnToggleAction;
        toggleAction.action.Enable();
    }

    void OnToggleAction(InputAction.CallbackContext _) => TogglePause();
#endif

    [ContextMenu("Test: Toggle Pause")]
    void ContextTogglePause() => TogglePause();

    [ContextMenu("Test: Show Controls Page")]
    void ContextShowControls() { if (!IsPaused) Pause(); ShowControls(); }

    public void TogglePause()
    {
        if (IsPaused) Resume();
        else Pause();
    }

    public void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;

        PlaceInFrontOfPlayer();
        ShowMain();
        panel.SetActive(true);

        volumeBeforePause = AudioListener.volume;
        FadeVolume(volumeBeforePause * pausedVolume);

        if (freezeTime)
        {
            timeScaleBeforePause = Time.timeScale;
            Time.timeScale = 0f;
        }
        SetGameplayEnabled(false);
        onPaused?.Invoke();
    }

    public void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;

        panel.SetActive(false);

        FadeVolume(volumeBeforePause);

        if (freezeTime) Time.timeScale = timeScaleBeforePause;
        SetGameplayEnabled(true);
        onResumed?.Invoke();
    }

    public void ShowMain()
    {
        mainPage.SetActive(true);
        controlsPage.SetActive(false);
    }

    public void ShowControls()
    {
        mainPage.SetActive(false);
        controlsPage.SetActive(true);
    }

    public void PlaceInFrontOfPlayer()
    {
        Camera cam = worldCanvas != null && worldCanvas.worldCamera != null ? worldCanvas.worldCamera : Camera.main;
        if (cam == null) return;

        Transform head = cam.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.ProjectOnPlane(head.up, Vector3.up);
        forward.Normalize();

        transform.position = head.position + forward * distanceFromCamera + Vector3.up * verticalOffset;
        transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
    }

    void SetGameplayEnabled(bool enabled)
    {
        if (!enabled)
        {
            disabledByPause.Clear();
            if (disableWhilePaused != null)
                foreach (Behaviour b in disableWhilePaused) Disable(b);

            if (autoFindLocomotion)
                foreach (MonoBehaviour b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (IsLocomotionProvider(b.GetType())) Disable(b);
        }
        else
        {
            // Only re-enable what the pause menu itself turned off.
            foreach (Behaviour b in disabledByPause)
                if (b != null) b.enabled = true;
            disabledByPause.Clear();
        }
    }

    void Disable(Behaviour b)
    {
        if (b == null || !b.enabled || b == this) return;
        b.enabled = false;
        disabledByPause.Add(b);
    }

    // Matched by name so this works with both XRI 2.x and 3.x (the namespace changed between them).
    static bool IsLocomotionProvider(System.Type t)
    {
        for (; t != null; t = t.BaseType)
            if (t.Name == "LocomotionProvider") return true;
        return false;
    }

    void FadeVolume(float target)
    {
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        if (!isActiveAndEnabled || fadeDuration <= 0f) { AudioListener.volume = target; return; }
        fadeRoutine = StartCoroutine(FadeVolumeRoutine(target));
    }

    IEnumerator FadeVolumeRoutine(float target)
    {
        float start = AudioListener.volume;
        for (float t = 0f; t < fadeDuration; t += Time.unscaledDeltaTime)
        {
            AudioListener.volume = Mathf.Lerp(start, target, t / fadeDuration);
            yield return null;
        }
        AudioListener.volume = target;
        fadeRoutine = null;
    }

    void OnDisable()
    {
#if ENABLE_INPUT_SYSTEM
        if (toggleAction.action != null)
        {
            toggleAction.action.performed -= OnToggleAction;
            // Only disable actions this script owns; shared XRI actions stay on.
            if (toggleAction.reference == null) toggleAction.action.Disable();
        }
#endif
        // Never leave the game frozen or muted if this object is disabled/destroyed mid-pause.
        if (!IsPaused) return;
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        AudioListener.volume = volumeBeforePause;
        if (freezeTime) Time.timeScale = timeScaleBeforePause;
        SetGameplayEnabled(true);
        IsPaused = false;
    }
}
