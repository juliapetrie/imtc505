using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class CampusHelpMenu : MonoBehaviour
{
    [SerializeField] private HelpHudAnchor hud;
    [SerializeField] private GameObject hint;
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;
    [SerializeField] private VRRayPointers rays;
    [SerializeField, Min(1f)] private float hintSeconds = 8f;

    private InputAction help;
    private Coroutine hintTimer;
    private Vector2 hintPosition;

    public bool IsOpen => panel && panel.activeSelf;

    private void Awake()
    {
        hintPosition = hud.ViewportPosition;
        help = new InputAction("Campus Help", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
    }

    private void OnEnable()
    {
        help.performed += Toggle;
        closeButton.onClick.AddListener(Close);
        panel.SetActive(false);
        hud.ViewportPosition = hintPosition;
        hud.gameObject.SetActive(true);
        hud.enabled = true;
        hint.SetActive(true);
        help.Enable();
        hintTimer = StartCoroutine(HideHint());
    }

    private IEnumerator HideHint()
    {
        yield return new WaitForSecondsRealtime(hintSeconds);
        hint.SetActive(false);
        hud.enabled = false;
        hintTimer = null;
    }

    private void Toggle(InputAction.CallbackContext context)
    {
        if (panel.activeSelf)
        {
            Close();
            return;
        }

        if (hintTimer != null) StopCoroutine(hintTimer);
        hintTimer = null;
        hint.SetActive(false);
        hud.ViewportPosition = new Vector2(0.5f, 0.48f);
        hud.enabled = true;
        panel.SetActive(true);
        rays.SetMenuOpen(true, panel.layer);
    }

    public void Close()
    {
        panel.SetActive(false);
        hint.SetActive(false);
        hud.enabled = false;
        rays.SetMenuOpen(false, panel.layer);
    }

    private void OnDisable()
    {
        help.Disable();
        help.performed -= Toggle;
        closeButton.onClick.RemoveListener(Close);
        if (hintTimer != null) StopCoroutine(hintTimer);
        hintTimer = null;
        Close();
    }

    private void OnDestroy() => help?.Dispose();
}
