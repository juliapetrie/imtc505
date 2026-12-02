using UnityEngine;

public sealed class HelpHudAnchor : MonoBehaviour
{
    [Tooltip("Position of the framed button in the camera view, measured from the bottom left.")]
    [SerializeField] private Vector2 viewportPosition = new Vector2(0.18f, 0.18f);

    private Camera view;
    private float depth;
    public Vector2 ViewportPosition { get => viewportPosition; set => viewportPosition = value; }

    private void OnEnable()
    {
        view = GetComponentInParent<Camera>();
        depth = transform.localPosition.z;
        GetComponent<Canvas>().worldCamera = view;
    }

    private void LateUpdate()
    {
        if (!view) return;

        var point = new Vector3(viewportPosition.x, viewportPosition.y, depth);
        if (!view.stereoEnabled)
        {
            transform.position = view.ViewportToWorldPoint(point);
            return;
        }

        // Keep the button inside the bottom-left inset for both eyes.
        var head = view.transform;
        var left = head.InverseTransformPoint(view.ViewportToWorldPoint(point, Camera.MonoOrStereoscopicEye.Left));
        var right = head.InverseTransformPoint(view.ViewportToWorldPoint(point, Camera.MonoOrStereoscopicEye.Right));
        transform.localPosition = new Vector3(Mathf.Max(left.x, right.x), Mathf.Max(left.y, right.y), depth);
    }
}
