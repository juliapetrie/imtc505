using UnityEngine;
using UnityEngine.UI;

namespace Afterglow.TemporaryMenu
{
    [DisallowMultipleComponent]
    public sealed class TemporaryGameMenu : MonoBehaviour
    {
        [SerializeField] private GameObject panel;
        [SerializeField] private GameObject mainPage;
        [SerializeField] private GameObject controlsPage;
        [SerializeField] private Button sourceButton;

        public Button SourceButton => sourceButton;
        public bool IsOpen => panel != null && panel.activeSelf;

        public void Configure(GameObject menuPanel, GameObject main, GameObject controls, Button helpButton)
        {
            panel = menuPanel;
            mainPage = main;
            controlsPage = controls;
            sourceButton = helpButton;
        }

        private void Awake() => Hide();

        public void Toggle()
        {
            if (IsOpen) Hide();
            else Show();
        }

        public void Show()
        {
            if (panel == null) return;
            ShowMain();
            panel.SetActive(true);
        }

        public void Hide()
        {
            if (panel != null) panel.SetActive(false);
            ShowMain();
        }

        public void ShowMain()
        {
            if (controlsPage != null) controlsPage.SetActive(false);
            if (mainPage != null) mainPage.SetActive(true);
        }

        public void ShowControls()
        {
            if (mainPage != null) mainPage.SetActive(false);
            if (controlsPage != null) controlsPage.SetActive(true);
        }
    }
}
