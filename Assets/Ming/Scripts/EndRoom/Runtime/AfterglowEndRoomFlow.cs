using UnityEngine;
using UnityEngine.EventSystems;

namespace Afterglow.EndRoom
{
    [DisallowMultipleComponent]
    public sealed class AfterglowEndRoomFlow : MonoBehaviour
    {
        [SerializeField] private GameObject endingPage;
        [SerializeField] private GameObject headsetPage;

        private void Awake() { ShowEnding(); }

        public void ShowEnding() { Show(false); }
        public void ShowHeadsetInstruction() { Show(true); }

        private void Show(bool finished)
        {
            if (endingPage == null || headsetPage == null || endingPage == headsetPage)
            {
                Debug.LogError("Afterglow End Room: assign two distinct pages.", this);
                return;
            }
            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != null &&
                events.currentSelectedGameObject.transform.IsChildOf(transform))
                events.SetSelectedGameObject(null);
            endingPage.SetActive(!finished);
            headsetPage.SetActive(finished);
        }
    }
}
