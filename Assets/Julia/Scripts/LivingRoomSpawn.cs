using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;

// The parent of the nested XR Origin is the authored walkway spawn.
[DefaultExecutionOrder(200)]
internal sealed class LivingRoomSpawn : MonoBehaviour
{
    [SerializeField] private Transform room;
    [SerializeField] private float eyeHeight = 1.71f;
    [SerializeField] private bool heightOnly;
    private XROrigin rig;
    private bool initialPoseSet;
    private bool trackedHeadingSet;
    private bool calibrated;
    private float trackedSince;
    private TrackingOriginModeFlags? previousMode;

    private float referenceHeadY;
    private bool hasReference;
    private HandshakePlayerAvatar avatar;
    private readonly List<XRInputSubsystem> inputs = new();

    private void OnEnable()
    {
        avatar = GetComponentInChildren<HandshakePlayerAvatar>(true);
        if (avatar != null)
            avatar.ExternalEyeHeight = true;
        SubsystemManager.GetSubsystems(inputs);
        foreach (var input in inputs)
            input.trackingOriginUpdated += OnTrackingOriginUpdated;
        Application.onBeforeRender += ApplyHeight;
    }

    private void OnDisable()
    {
        Application.onBeforeRender -= ApplyHeight;
        foreach (var input in inputs)
            input.trackingOriginUpdated -= OnTrackingOriginUpdated;
        inputs.Clear();
        if (avatar != null)
            avatar.ExternalEyeHeight = false;
        hasReference = calibrated = false;
    }

    private void OnTrackingOriginUpdated(XRInputSubsystem input)
    {
        calibrated = false;
        hasReference = false;
        trackedSince = Time.unscaledTime;
    }

    private void Awake()
    {
        rig = GetComponentInChildren<XROrigin>(true);
        if (rig != null)
            rig.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
    }

    // Keep the calibrated tracking-space height even if OpenXR rewrites its offset.
    // The headset still supplies all movement relative to that space, including crouching.
    [BeforeRenderOrder(1000)]
    private void ApplyHeight()
    {
        if (!hasReference || (!heightOnly && room == null) || rig == null || rig.CameraFloorOffsetObject == null)
            return;
        Transform space = rig.CameraFloorOffsetObject.transform;
        float floorY = heightOnly ? rig.Origin.transform.position.y : room.TransformPoint(new Vector3(0f, -0.475f, 0f)).y;
        float correction = floorY + eyeHeight - referenceHeadY - space.position.y;
        if (Mathf.Abs(correction) > 0.0001f)
            space.position += Vector3.up * correction;
    }

    private void LateUpdate()
    {
        if (rig == null || (!heightOnly && room == null) || rig.Camera == null || rig.CameraFloorOffsetObject == null)
            return;

        var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        var required = InputTrackingState.Position | InputTrackingState.Rotation;
        bool tracked = head.TryGetFeatureValue(CommonUsages.trackingState, out var state) && (state & required) == required;
        if (!tracked && InputSystem.GetDevice<XRHMD>() is { } hmd)
            tracked = hmd.isTracked.isPressed && (hmd.trackingState.ReadValue() & (int)required) == (int)required;
        tracked &= !head.TryGetFeatureValue(CommonUsages.userPresence, out bool worn) || worn;

        var mode = rig.CurrentTrackingOriginMode;
        if (!tracked || mode != previousMode)
        {
            trackedSince = Time.unscaledTime;
            calibrated = false;
        }
        previousMode = mode;
        bool ready = tracked && Time.unscaledTime - trackedSince >= 0.45f;
        bool manual = LivingRoomInput.PressedThisFrame(0, "secondaryButton");
        rig.CameraFloorOffsetObject.transform.localRotation = Quaternion.identity;
        if (!hasReference || manual || (ready && !calibrated))
        {
            Transform space = rig.CameraFloorOffsetObject.transform;
            referenceHeadY = rig.Camera.transform.position.y - space.position.y;
            hasReference = true;
        }
        ApplyHeight();
        if (heightOnly)
        {
            calibrated = ready;
            return;
        }
        if (initialPoseSet && !manual && !(ready && !calibrated))
            return;

        Transform eye = rig.Camera.transform;
        Vector3 door = room.TransformPoint(new Vector3(-1.4255f, -0.475f, -1.375f));
        bool spawning = !trackedHeadingSet;
        if (spawning)
        {
            Vector3 shift = transform.position - eye.position;
            rig.Origin.transform.position += Vector3.ProjectOnPlane(shift, Vector3.up);
        }

        if (spawning || manual)
        {
            Vector3 facing = Vector3.ProjectOnPlane(eye.forward, Vector3.up);
            Vector3 towardDoor = Vector3.ProjectOnPlane(door - eye.position, Vector3.up);
            if (facing.sqrMagnitude > 0.001f && towardDoor.sqrMagnitude > 0.001f)
            {
                bool aligned = rig.RotateAroundCameraUsingOriginUp(Vector3.SignedAngle(facing, towardDoor, Vector3.up));
                trackedHeadingSet |= ready && aligned;
            }
        }
        initialPoseSet = true;
        calibrated = ready && trackedHeadingSet;
    }
}
