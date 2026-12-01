using System.Collections;
using UnityEngine;

namespace Afterglow.UI
{
    /// <summary>
    /// Places a world-space UI panel in front of the player's head when it is enabled,
    /// facing them and kept level with the horizon. Optionally follows the player smoothly.
    /// </summary>
    public class PlaceInFrontOfPlayer : MonoBehaviour
    {
        [Tooltip("Player's head / camera. Leave empty to use Camera.main.")]
        [SerializeField] private Transform head;

        [Tooltip("How far in front of the player the panel appears (metres).")]
        [SerializeField] private float distance = 1.4f;

        [Tooltip("Vertical offset from eye height (metres). Slightly negative reads comfortably.")]
        [SerializeField] private float heightOffset = -0.1f;

        [Tooltip("Reposition every time the panel is shown.")]
        [SerializeField] private bool placeOnEnable = true;

        [Tooltip("Keep the panel in front of the player while it is open.")]
        [SerializeField] private bool followPlayer = false;

        [SerializeField] private float followSpeed = 3f;

        private void OnEnable()
        {
            if (placeOnEnable) StartCoroutine(PlaceNextFrame());
        }

        // Wait one frame so XR head tracking has a valid pose before placing.
        private IEnumerator PlaceNextFrame()
        {
            yield return null;
            Place();
        }

        /// <summary>Snap the panel in front of the player right now.</summary>
        public void Place()
        {
            if (!TryGetTarget(out var pos, out var rot)) return;
            transform.SetPositionAndRotation(pos, rot);
        }

        private void LateUpdate()
        {
            if (!followPlayer || !TryGetTarget(out var pos, out var rot)) return;
            float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, pos, t),
                Quaternion.Slerp(transform.rotation, rot, t));
        }

        private bool TryGetTarget(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;

            Transform h = head != null ? head : (Camera.main != null ? Camera.main.transform : null);
            if (h == null) return false;

            Vector3 forward = Vector3.ProjectOnPlane(h.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.ProjectOnPlane(h.up, Vector3.up);
            forward.Normalize();

            position = h.position + forward * distance + Vector3.up * heightOffset;
            rotation = Quaternion.LookRotation(forward, Vector3.up); // world-space canvases face the viewer along +Z
            return true;
        }
    }
}
