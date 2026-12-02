
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Animations.Rigging;
using UnityEngine.XR;

namespace Julia.Scripts
{
    public class VRHandshake : MonoBehaviour
    {
        [Header("VR Hand")]
        public Transform playerHand;
        public InputActionProperty gripAction;

        [Header("NPC Hand")]
        public Transform npcPalm;
        [Tooltip("Optional Living Room guest with the same skeleton. Only replaces the visible skin.")]
        [SerializeField] GameObject guestAppearance;
        public Transform ikTarget;
        public TwoBoneIKConstraint armIK;

        [Header("Interaction")]
        public float startDistance = 1.5f;
        public float releaseDistance = 2.0f;
        public float blendSpeed = 4f;
        public float followSpeed = 12f;

        [Header("Hand Contact")]
        public Transform playerGripPoint;
        public Vector3 contactOffset = Vector3.zero;
        public float snapSpeed = 16f;
        public float contactDistance = 0.08f;
        [SerializeField, Min(0f)] float palmSeparation = 0.05f;
        [SerializeField, Min(0f)] float palmEdgeClearance = 0.024f;
        [SerializeField, Range(0f, 1f)] float npcGripTowardFingers = 0.75f;
        [Tooltip("Use each digit's bind-pose direction to shape the clasp, including thumb opposition.")]
        [SerializeField] bool shapeIndividualDigits;
        [SerializeField, Range(0f, 1f)] float fingerClosure = 1f;
        [SerializeField, Min(0f)] float connectedFollowSpeed = 55f;
        [SerializeField, Min(0f)] float gripCloseDistance = 0.15f;
        [SerializeField, Range(0f, 25f)] float maxBodyTurn = 12f;

        [Header("Haptics")]
        public bool enableHaptics = true;

        [Range(0f, 1f)]
        public float contactHapticStrength = 0.45f;
        public float contactHapticDuration = 0.12f;

        [Range(0f, 1f)]
        public float releaseHapticStrength = 0.15f;
        public float releaseHapticDuration = 0.06f;

        [SerializeField, Range(0f, 1f)] float gripHapticStrength = 0.85f;
        [SerializeField, Range(0f, 1f)] float movementHapticStrength = 1f;

        [Header("Debugging")]
        public bool showDebugLogs = true;

        private static VRHandshake activeHandshake;
        private bool _shaking;
        private bool _wasGripping;
        private bool _contactTriggered;
        private bool _hasConnected;
        private bool _closingGrip;
        private bool _palmHoldBroken;
        private float _palmSeparationTime;
        private float _contactBlend;
        private float _contactTime;
        private Vector3 _currentTargetPosition;
        private HandshakePlayerAvatar _playerAvatar;
        private Transform _npcKnuckles;
        private Transform _npcFingers;
        private Transform _npcFingertip;
        private Quaternion _knuckleRest;
        private Quaternion _fingerRest;
        private Vector3 _knuckleCurlAxis;
        private Vector3 _fingerCurlAxis;
        private Vector3 _npcPalmCenterOffset;
        private Quaternion _npcPalmFrameOffset;
        private Quaternion _restTargetRotation;
        private bool _hasNpcPalmFrame;
        private float _gripBlend;
        [SerializeField] private Material handshakeSparkleMaterial;
        private AfterglowSparkle handSparkles;
        private SpriteRenderer _palmGlow;
        private Light _palmLight;
        private Texture2D _glowTexture;
        private float _glowAmount;
        private MeshRenderer _handGlowSphere;
        private Material _handGlowSphereMaterial;
        private Quaternion _restBodyRotation;
        private float _bodyYaw;
        private Vector3 _lastGripPosition;
        private Vector3 _movementAnchor;
        private Vector3 _lastPulseDirection;
        private float _nextMovementPulse;
        private float _lastControllerMovement;
        private bool _movementPulseSent;

        private void ApplyGuestAppearance()
        {
            if (!guestAppearance || !npcPalm) return;
            var guest = guestAppearance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            foreach (var body in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!guest || !guest.sharedMesh || body.name != guest.name) continue;
                var existing = new System.Collections.Generic.Dictionary<string, Transform>();
                foreach (Transform bone in body.bones)
                    if (bone) existing.TryAdd(bone.name, bone);
                var bones = guest.bones;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (!bones[i] || !existing.TryGetValue(bones[i].name, out Transform mapped))
                    {
                        Debug.LogWarning("Handshake guest has a different skeleton. Keeping the original NPC.", this);
                        return;
                    }
                    bones[i] = mapped;
                }
                body.bones = bones;
                body.sharedMesh = guest.sharedMesh;
                body.sharedMaterials = guest.sharedMaterials;
                body.localBounds = guest.localBounds;
                return;
            }
            Debug.LogWarning("No matching skinned mesh found for the handshake guest.", this);
        }

        private static readonly int WalkState = Animator.StringToHash("Base Layer.Walk In Place");
        private static readonly int GreetingState = Animator.StringToHash("Base Layer.Greeting Idle");
        private Transform playerHead;
        public event System.Action HandshakeFinished;
        private NPCController movement;
        private bool idlePose;
        private SpriteRenderer offerArrow;
        private bool greeting;
        private bool reaching;
        private float offerTime;
        private float armLength;
        private readonly System.Collections.Generic.List<(Transform joint, Quaternion rest, Vector3 axis, float angle)> fingerCurl = new();
        private Animator walkingAnimator;
        private Transform leftUpper, leftElbow, leftWrist;
        private float greetingArmBlend;
        private float GreetingBlendDuration => greeting ? 0.65f : 0.22f;

        private bool BindHumanoidArm(Animator animator)
        {
            Transform upper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform elbow = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            npcPalm = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (!upper || !elbow || !npcPalm) return false;

            animator.Update(0f);

            var rig = new GameObject("Handshake Rig").AddComponent<Rig>();
            rig.transform.SetParent(transform, false);
            Transform Child(string label)
            {
                var child = new GameObject(label).transform;
                child.SetParent(rig.transform, false);
                return child;
            }
            ikTarget = Child("Right Palm Target");
            ikTarget.SetPositionAndRotation(npcPalm.position, npcPalm.rotation);
            Transform hint = Child("Right Elbow Hint");
            hint.position = elbow.position + transform.right * 0.2f - transform.forward * 0.15f;
            armIK = Child("Right Arm IK").gameObject.AddComponent<TwoBoneIKConstraint>();
            var data = armIK.data;
            data.root = upper;
            data.mid = elbow;
            data.tip = npcPalm;
            data.target = ikTarget;
            data.hint = hint;
            data.targetPositionWeight = data.targetRotationWeight = data.hintWeight = 1f;
            armIK.data = data;
            armIK.weight = 0f;
            var builder = gameObject.AddComponent<RigBuilder>();
            builder.layers.Add(new RigLayer(rig));
            return builder.Build();
        }

        private void Start()
        {
            movement = GetComponentInParent<NPCController>();
            if (!armIK && TryGetComponent(out Animator animator) && animator.isHuman && !BindHumanoidArm(animator))
            {
                Debug.LogError("Unable to bind the humanoid right arm for the handshake.", this);
                enabled = false;
                return;
            }
            var bodyAnimator = GetComponentInChildren<Animator>();
            if (bodyAnimator && bodyAnimator.runtimeAnimatorController &&
                bodyAnimator.HasState(0, GreetingState))
            {
                walkingAnimator = bodyAnimator;
                if (bodyAnimator.isHuman)
                {
                    leftUpper = bodyAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                    leftElbow = bodyAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                    leftWrist = bodyAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
                }
            }
            ApplyGuestAppearance();
            _restBodyRotation = transform.localRotation;
            Debug.Log("VRHandshake script is running!");

            if (armIK != null)
            {
                armIK.weight = 0f;
                var chain = armIK.data;
                armLength = Vector3.Distance(chain.root.position, chain.mid.position) +
                    Vector3.Distance(chain.mid.position, chain.tip.position);
            }

            if (ikTarget != null)
            {
                _currentTargetPosition = ikTarget.position;
                _restTargetRotation = ikTarget.localRotation;
            }

            Transform gripPoint = playerGripPoint != null ? playerGripPoint : playerHand;
            if (gripPoint) _playerAvatar = gripPoint.GetComponentInParent<HandshakePlayerAvatar>();
            var origin = gripPoint ? gripPoint.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() : null;
            if (origin && origin.Camera) playerHead = origin.Camera.transform;
            if (npcPalm) CacheNpcGrip();

            if (playerHand == null ||
                npcPalm == null ||
                ikTarget == null ||
                armIK == null)
            {
                Debug.LogError(
                    "VRHandshake: Missing Inspector reference!",
                    this
                );
            }

            if (gripAction.action == null)
            {
                Debug.LogError(
                    "VRHandshake: Grip Action is missing!",
                    this
                );
            }
        }

        private void UpdateGreeting(Vector3 hand)
        {
            if (!walkingAnimator || !playerHead) return;
            Vector3 toHead = Vector3.ProjectOnPlane(playerHead.position - transform.position, Vector3.up);
            Vector3 front = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float range = greeting ? 1.65f : 1.4f;
            bool nearby = toHead.sqrMagnitude <= range * range &&
                Vector3.Dot(front, toHead.normalized) >= (greeting ? 0.35f : 0.5f);
            greeting = movement ? movement.State == NPCController.NPCState.WaitingForInteraction : nearby;
            bool standing = greeting || (movement && movement.TurningToLeave);
            if (idlePose != standing)
            {
                idlePose = standing;
                if (movement && movement.IsFinalEncounter)
                    walkingAnimator.speed = standing ? 1f : movement.WalkPlaybackSpeed;
                walkingAnimator.CrossFadeInFixedTime(standing ? GreetingState : WalkState, GreetingBlendDuration, 0);
            }

            // Measure the controller, so the visual palm snap cannot keep a withdrawn hand in reach.
            Vector3 extension = hand - playerHead.position;
            if (movement)
            {
                // Navigation has already confirmed the approach. Offer the palm as soon as the NPC stops.
                reaching = greeting;
                return;
            }
            bool extended = greeting && extension.y > -0.65f &&
                Vector3.Dot(extension, -toHead.normalized) > (reaching ? 0.22f : 0.34f) &&
                Vector3.Distance(hand, armIK.data.root.position) <= armLength + (reaching ? 0.38f : 0.22f);
            offerTime = extended ? offerTime + Time.deltaTime : 0f;
            reaching = offerTime >= 0.15f;
        }

        private void Update()
        {
            if (playerHand == null ||
                npcPalm == null ||
                ikTarget == null ||
                armIK == null)
                return;

            Transform gripPoint =
                playerGripPoint != null
                ? playerGripPoint
                : playerHand;

            float grip =
                gripAction.action?.ReadValue<float>() ?? 0f;

            if (walkingAnimator && InputDevices.GetDeviceAtXRNode(XRNode.RightHand)
                .TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float controllerGrip))
                grip = Mathf.Max(grip, controllerGrip);
            bool gripping = grip > (_wasGripping ? 0.3f : 0.5f);
            if (!gripping) _palmHoldBroken = false;

            Vector3 npcContactPoint = npcPalm.position + npcPalm.rotation * _npcPalmCenterOffset;
            Vector3 palmCenter = default;
            Vector3 inward = default;
            Vector3 forward = default;
            bool hasPalmAlignment = _hasNpcPalmFrame && _playerAvatar &&
                _playerAvatar.TryGetRightPalmContact(out palmCenter, out inward, out forward);
            // Keep a little clearance at the palm edge when the two wrists meet at an angle.
            float playerSurfaceDepth = palmSeparation * 0.5f;
            if (walkingAnimator && hasPalmAlignment)
            {
                Vector3 npcFingerDirection = (npcPalm.rotation * Quaternion.Inverse(_npcPalmFrameOffset)) * Vector3.forward;
                playerSurfaceDepth += 0.004f + palmEdgeClearance * Mathf.Abs(Vector3.Dot(npcFingerDirection, inward));
            }
            Vector3 playerContactPoint = hasPalmAlignment
                ? palmCenter + inward * playerSurfaceDepth
                : gripPoint.position;
            float distance = Vector3.Distance(playerContactPoint, npcContactPoint);
            UpdateGreeting(gripPoint.position);


            if (gripping && !_wasGripping && showDebugLogs)
            {
                Debug.Log(
                    $"VRHandshake: Grip detected ({grip:F2}), " +
                    $"distance = {distance:F2}m",
                    this
                );
            }

            if (!_shaking && !activeHandshake &&
                gripping && (!walkingAnimator || reaching) && !_palmHoldBroken &&
                distance <= (movement ? Mathf.Min(startDistance, 0.20f) : startDistance))
            {
                activeHandshake = this;
                _shaking = true;
                _contactTriggered = false;
                _hasConnected = false;
                _closingGrip = false;
                _palmSeparationTime = 0f;
                _contactBlend = 0f;
                _lastGripPosition = gripPoint.position;
                _movementAnchor = gripPoint.position;
                _nextMovementPulse = Time.time + 0.12f;
                _lastControllerMovement = float.NegativeInfinity;
                _movementPulseSent = false;
                if (enableHaptics) SendHaptic(gripHapticStrength, 0.11f);

                if (showDebugLogs)
                    Debug.Log("Handshake started", this);
            }

            if (_shaking &&
                (!gripping || _palmHoldBroken || distance > releaseDistance ||
                 (movement && movement.State != NPCController.NPCState.WaitingForInteraction) ||
                 (walkingAnimator && !_hasConnected && !reaching)))
            {
                activeHandshake = null;
                _shaking = false;
                ClearPalmHold();

                if (_hasConnected && enableHaptics)
                {
                    SendHaptic(
                        movement && movement.IsFinalEncounter ? 1f : releaseHapticStrength,
                        movement && movement.IsFinalEncounter ? 0.45f : releaseHapticDuration
                    );
                }

                if (_hasConnected) HandshakeFinished?.Invoke();
                if (showDebugLogs)
                    Debug.Log("Handshake ended", this);
            }

            TurnBodyTowardGrip(gripPoint.position);

            bool offeringHand = movement && reaching && !_palmHoldBroken;
            if (offeringHand && !_shaking)
            {
                var chain = armIK.data;
                Vector3 offerForward = transform.forward;
                Vector3 offer = chain.root.position + armLength *
                    (offerForward * 0.77f - Vector3.up * 0.42f + transform.right * 0.05f);
                if (armIK.weight <= 0f)
                    ikTarget.SetPositionAndRotation(npcPalm.position, npcPalm.rotation);
                float ease = 1f - Mathf.Exp(-4f * Time.deltaTime);
                ikTarget.position = Vector3.Lerp(ikTarget.position, offer, ease);
                if (_hasNpcPalmFrame)
                    ikTarget.rotation = Quaternion.Slerp(ikTarget.rotation,
                        Quaternion.LookRotation(offerForward, -transform.right) * _npcPalmFrameOffset, ease);
                if (chain.hint)
                    chain.hint.position = chain.root.position + armLength *
                        (0.35f * transform.right - 0.6f * Vector3.up);
            }
            else if (_shaking)
            {
                if (armIK.weight <= 0f)
                    ikTarget.SetPositionAndRotation(npcPalm.position, npcPalm.rotation);
                Vector3 desiredPosition = gripPoint.position + contactOffset;
                bool palmsTouching = false;
                _contactBlend = Mathf.MoveTowards(_contactBlend, _shaking && _hasConnected ? 1f : 0f, Time.deltaTime * 4f);
                float speed = Mathf.Lerp(snapSpeed, Mathf.Max(snapSpeed, connectedFollowSpeed),
                    Mathf.SmoothStep(0f, 1f, _contactBlend));
                float t = 1f - Mathf.Exp(-speed * Time.deltaTime);
                if (hasPalmAlignment)
                {
                    Vector3 fingers = -forward;
                    Vector3 normal = -inward;
                    if (walkingAnimator)
                    {
                        var chain = armIK.data;
                        Vector3 towardHand = (playerContactPoint - chain.root.position).normalized;
                        // Guide the elbow down and out; keep the fingers pointing along the reaching forearm.
                        if (chain.hint)
                            chain.hint.position = chain.root.position + armLength *
                                (0.35f * transform.right - 0.55f * Vector3.up + 0.15f * towardHand);
                        Vector3 forearm = (playerContactPoint - chain.mid.position).normalized;
                        if (Vector3.Dot(forearm, towardHand) < 0.3f) forearm = towardHand;
                        fingers = Vector3.RotateTowards(forearm, fingers, 25f * Mathf.Deg2Rad, 0f);
                        Vector3 neutralPalm = Vector3.ProjectOnPlane(-transform.right, fingers).normalized;
                        normal = Vector3.RotateTowards(neutralPalm, Vector3.ProjectOnPlane(normal, fingers).normalized,
                            40f * Mathf.Deg2Rad, 0f);
                    }
                    Quaternion opposingPalm = Quaternion.LookRotation(fingers, normal) * _npcPalmFrameOffset;
                    Quaternion rotation = Quaternion.Slerp(ikTarget.rotation, opposingPalm, t);
                    ikTarget.rotation = Quaternion.RotateTowards(ikTarget.rotation, rotation,
                        Mathf.Lerp(240f, 480f, _contactBlend) * Time.deltaTime);
                    desiredPosition = playerContactPoint
                        - ikTarget.rotation * _npcPalmCenterOffset + contactOffset;
                    Vector3 npcPalmSurface = npcPalm.position + npcPalm.rotation * _npcPalmCenterOffset;
                    float surfaceGap = Vector3.Distance(playerContactPoint, npcPalmSurface);
                    // Wrist roll continues to settle after contact and should not block the clasp.
                    palmsTouching = surfaceGap <= Mathf.Min(contactDistance, 0.055f) && armIK.weight >= 0.7f;
                    if (_playerAvatar.HandshakePalm == npcPalm)
                    {
                        _playerAvatar.HandshakePalmDepth = playerSurfaceDepth;
                        _palmSeparationTime = surfaceGap > 0.12f ? _palmSeparationTime + Time.deltaTime : 0f;
                        if (surfaceGap > 0.22f || _palmSeparationTime >= 0.12f)
                        {
                            ClearPalmHold();
                            _palmHoldBroken = true;
                        }
                    }
                }

                if (walkingAnimator && (!_shaking || !_hasConnected))
                {
                    Vector3 shoulder = armIK.data.root.position;
                    Vector3 shoulderToWrist = desiredPosition - shoulder;
                    float depth = Vector3.Dot(shoulderToWrist, transform.forward);
                    shoulderToWrist += transform.forward * Mathf.Max(0f, armLength * 0.26f - depth);
                    desiredPosition = shoulder + Vector3.ClampMagnitude(shoulderToWrist, armLength * 0.97f);
                }
                if (walkingAnimator && _shaking && _hasConnected)
                {
                    // A small greeting shake rides on top of the tracked hand and ends at zero offset.
                    float phase = Mathf.Clamp01((Time.time - _contactTime) / 0.85f);
                    float envelope = Mathf.Sin(Mathf.PI * phase);
                    desiredPosition += Vector3.up * (0.02f * envelope * Mathf.Sin(4f * Mathf.PI * phase));
                }

                _currentTargetPosition = Vector3.Lerp(
                    ikTarget.position,
                    desiredPosition,
                    t
                );

                ikTarget.position = _currentTargetPosition;

                // Send a haptic pulse only when
                // the palms are visually close.
                float contactGap = Vector3.Distance(
                    desiredPosition,
                    npcPalm.position
                );

                // Close the fingers only during the final approach to the other palm.
                _closingGrip = _shaking && (_closingGrip || palmsTouching ||
                    distance <= (walkingAnimator ? Mathf.Min(gripCloseDistance, 0.045f) : gripCloseDistance));

                if (_shaking && !_contactTriggered &&
                    (hasPalmAlignment ? palmsTouching : contactGap <= contactDistance && armIK.weight >= 0.8f))
                {
                    _contactTriggered = true;
                    _hasConnected = true;
                    _closingGrip = true;
                    _contactTime = Time.time;
                    if (hasPalmAlignment)
                    {
                        _playerAvatar.HandshakePalm = npcPalm;
                        _playerAvatar.HandshakePalmOffset = _npcPalmCenterOffset;
                        _playerAvatar.HandshakePalmDepth = playerSurfaceDepth;
                    }

                    if (enableHaptics)
                    {
                        SendHaptic(
                            contactHapticStrength,
                            contactHapticDuration
                        );
                        _nextMovementPulse = Time.time + contactHapticDuration;
                    }

                    if (showDebugLogs)
                        Debug.Log("Handshake contact!", this);
                }

                if (_shaking) PulseForMovement(gripPoint.position);
            }
            else if (armIK.weight <= 0f)
            {
                ikTarget.localRotation = _restTargetRotation;
            }

            float desiredWeight = (_shaking || offeringHand) ? 1f : 0f;

            armIK.weight = Mathf.MoveTowards(
                armIK.weight,
                desiredWeight,
                (offeringHand && !_shaking ? 1.1f : blendSpeed) * Time.deltaTime
            );

            _wasGripping = gripping;
        }

        private void PulseForMovement(Vector3 gripPosition)
        {
            float displacement = Vector3.Distance(_lastGripPosition, gripPosition);
            _lastGripPosition = gripPosition;
            if (!enableHaptics || !_closingGrip) return;

            if (Time.time - _lastControllerMovement >= 0.2f)
            {
                _movementPulseSent = false;
                _movementAnchor = gripPosition;
            }

            if (displacement > 0.2f)
            {
                _movementAnchor = gripPosition;
                return;
            }
            if (displacement < 0.08f * Time.deltaTime)
                return;

            _lastControllerMovement = Time.time;
            Vector3 travel = gripPosition - _movementAnchor;
            if (_movementPulseSent && Vector3.Dot(travel, _lastPulseDirection) > 0f)
            {
                _movementAnchor = gripPosition;
                return;
            }
            if (travel.sqrMagnitude < 0.025f * 0.025f || Time.time < _nextMovementPulse) return;

            SendHaptic(movementHapticStrength, 0.10f);
            _movementPulseSent = true;
            _lastPulseDirection = travel.normalized;
            _movementAnchor = gripPosition;
            _nextMovementPulse = Time.time + 0.14f;
        }

        private void TurnBodyTowardGrip(Vector3 gripPosition)
        {
            if (!_shaking && Mathf.Approximately(_bodyYaw, 0f)) return;

            Quaternion restWorld = transform.parent
                ? transform.parent.rotation * _restBodyRotation
                : _restBodyRotation;
            Vector3 direction = Vector3.ProjectOnPlane(gripPosition - transform.position, Vector3.up);
            float targetYaw = 0f;
            if (_shaking && direction.sqrMagnitude > 0.01f)
            {
                Vector3 restForward = Vector3.ProjectOnPlane(restWorld * Vector3.forward, Vector3.up);
                float yawToGrip = Vector3.SignedAngle(restForward, direction, Vector3.up);
                // Let the arm handle most of the reach, with a small assist from the stance.
                targetYaw = Mathf.Clamp(Mathf.DeltaAngle(0f, yawToGrip - 10f) * 0.3f,
                    -maxBodyTurn, maxBodyTurn);
            }

            _bodyYaw = Mathf.MoveTowards(_bodyYaw, targetYaw, 45f * Time.deltaTime);
            transform.rotation = Quaternion.AngleAxis(_bodyYaw, Vector3.up) * restWorld;
        }

        private void CacheNpcGrip()
        {
            Transform thumb = null;
            foreach (Transform bone in npcPalm.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "MiddleHand.R") _npcKnuckles = bone;
                if (bone.name == "Fingers.R") _npcFingers = bone;
                if (bone.name == "Thumb1.R") thumb = bone;
                if (bone.name == "Fingers.R_end") _npcFingertip = bone;
            }
            if (!_npcKnuckles && TryGetComponent(out Animator animator) && animator.isHuman)
            {
                _npcKnuckles = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                _npcFingers = animator.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate);
                _npcFingertip = animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal);
                thumb = animator.GetBoneTransform(HumanBodyBones.RightThumbProximal);
            }
            if (!_npcKnuckles || !_npcFingers || !thumb) return;

            Vector3 palm = _npcKnuckles.position - npcPalm.position;
            Vector3 across = Vector3.ProjectOnPlane(npcPalm.position - thumb.position, palm).normalized;
            Vector3 inward = HandshakePlayerAvatar.GetPalmNormal(npcPalm, _npcKnuckles, thumb, _npcFingers, _npcFingertip);
            if (inward.sqrMagnitude < 0.001f) return;
            if (Vector3.Dot(Vector3.Cross(across, palm), inward) < 0f) across = -across;
            _npcPalmFrameOffset = Quaternion.Inverse(Quaternion.LookRotation(palm, inward)) * npcPalm.rotation;
            _hasNpcPalmFrame = true;
            Vector3 gripPoint = walkingAnimator
                ? Vector3.Lerp(npcPalm.position, _npcKnuckles.position, 0.78f)
                : Vector3.Lerp(_npcKnuckles.position, _npcFingers.position, npcGripTowardFingers);
            _npcPalmCenterOffset = npcPalm.InverseTransformDirection(
                gripPoint - npcPalm.position + inward * (palmSeparation * 0.5f));
            _knuckleRest = _npcKnuckles.localRotation;
            _fingerRest = _npcFingers.localRotation;
            _knuckleCurlAxis = _npcKnuckles.InverseTransformDirection(across);
            _fingerCurlAxis = _npcFingers.InverseTransformDirection(across);
            if (walkingAnimator && walkingAnimator.isHuman)
            {
                // Use the skin's bind pose. A walking frame may already have tightly curled fingers.
                var bindWorld = new System.Collections.Generic.Dictionary<Transform, Matrix4x4>();
                foreach (var skin in walkingAnimator.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.sharedMesh) continue;
                    var poses = skin.sharedMesh.bindposes;
                    var bones = skin.bones;
                    for (int i = 0; i < Mathf.Min(poses.Length, bones.Length); i++)
                        if (bones[i]) bindWorld.TryAdd(bones[i], skin.transform.localToWorldMatrix * poses[i].inverse);
                }
                foreach (var first in new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightMiddleProximal,
                             HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal, HumanBodyBones.RightThumbProximal })
                {
                    bool isThumb = first == HumanBodyBones.RightThumbProximal;
                    if (isThumb && !shapeIndividualDigits) continue;
                    for (int i = 0; i < 3; i++)
                    {
                        Transform joint = walkingAnimator.GetBoneTransform((HumanBodyBones)((int)first + i));
                        if (!joint) continue;
                        Quaternion rest = joint.localRotation;
                        Vector3 axis = joint.InverseTransformDirection(across);
                        if (bindWorld.TryGetValue(joint, out var jointBind) &&
                            bindWorld.TryGetValue(joint.parent, out var parentBind) &&
                            bindWorld.TryGetValue(npcPalm, out var palmBind))
                        {
                            rest = (parentBind.inverse * jointBind).rotation;
                            axis = Quaternion.Inverse(jointBind.rotation) * palmBind.rotation *
                                npcPalm.InverseTransformDirection(across);
                            if (shapeIndividualDigits && joint.childCount > 0 &&
                                bindWorld.TryGetValue(joint.GetChild(0), out var childBind))
                            {
                                Vector3 segment = (Vector3)childBind.GetColumn(3) - (Vector3)jointBind.GetColumn(3);
                                Vector3 bend = palmBind.rotation * npcPalm.InverseTransformDirection(inward);
                                if (isThumb && bindWorld.TryGetValue(_npcKnuckles, out var middleBind))
                                    bend = (Vector3)middleBind.GetColumn(3) - (Vector3)jointBind.GetColumn(3);
                                Vector3 hinge = Vector3.Cross(segment.normalized, bend.normalized);
                                if (hinge.sqrMagnitude > 0.01f)
                                    axis = Quaternion.Inverse(jointBind.rotation) * hinge.normalized;
                            }
                        }
                        float angle = i == 0 ? 22f : i == 1 ? 18f : 7f;
                        if (shapeIndividualDigits && !isThumb)
                            angle = i == 0 ? 22f : i == 1 ? 33f : 17f;
                        if (first == HumanBodyBones.RightIndexProximal) angle *= 0.72f;
                        if (shapeIndividualDigits)
                        {
                            if (isThumb) angle = i == 0 ? 12f : i == 1 ? 8f : 4f;
                            else if (first == HumanBodyBones.RightLittleProximal) angle *= 1.18f;
                            else if (first == HumanBodyBones.RightRingProximal) angle *= 1.1f;
                        }
                        fingerCurl.Add((joint, rest, axis, angle * fingerClosure));
                    }
                }
            }
        }

        // Lower the arms of the retargeted greeting clip. Leave the right arm to IK as the reach takes over.
        private void RelaxGreetingArm(Transform upper, Transform elbow, Transform wrist, float side, float weight)
        {
            if (!upper || !elbow || !wrist || weight <= 0f) return;
            Vector3 down = -transform.up;
            Vector3 outward = transform.right * side;
            Quaternion upperRelax = Quaternion.FromToRotation(elbow.position - upper.position,
                down + outward * 0.16f) * upper.rotation;
            upper.rotation = Quaternion.Slerp(upper.rotation, upperRelax, weight);
            Quaternion elbowRelax = Quaternion.FromToRotation(wrist.position - elbow.position,
                down + outward * 0.04f + transform.forward * 0.17f) * elbow.rotation;
            elbow.rotation = Quaternion.Slerp(elbow.rotation, elbowRelax, weight);
        }

        private void LateUpdate()
        {
            if (leftUpper && armIK)
            {
                greetingArmBlend = Mathf.MoveTowards(greetingArmBlend, greeting ? 1f : 0f, Time.deltaTime / GreetingBlendDuration);
                RelaxGreetingArm(leftUpper, leftElbow, leftWrist, -1f, greetingArmBlend);
                var right = armIK.data;
                RelaxGreetingArm(right.root, right.mid, right.tip, 1f, greetingArmBlend * (1f - armIK.weight));
            }
            UpdateOfferArrow();
            UpdatePalmGlow();
            if (!_npcFingers || _knuckleCurlAxis.sqrMagnitude < 0.001f) return;
            bool closing = _shaking && _closingGrip;
            if (!closing && _gripBlend == 0f && armIK.weight <= 0f) return;

            float speed = closing ? 6.5f : 8f;
            _gripBlend = Mathf.MoveTowards(_gripBlend, closing ? 1f : 0f, speed * Time.deltaTime);
            if (fingerCurl.Count > 0)
            {
                foreach (var finger in fingerCurl)
                {
                    Quaternion pose = finger.rest * Quaternion.AngleAxis(finger.angle * _gripBlend, finger.axis);
                    finger.joint.localRotation = Quaternion.Slerp(finger.joint.localRotation, pose, armIK.weight);
                }
                return;
            }
            _npcKnuckles.localRotation = _knuckleRest * Quaternion.AngleAxis(18f * _gripBlend, _knuckleCurlAxis);
            _npcFingers.localRotation = _fingerRest * Quaternion.AngleAxis(36f * _gripBlend, _fingerCurlAxis);

        }

        private void UpdateOfferArrow()
        {
            bool visible = movement && playerHead && npcPalm && movement.State == NPCController.NPCState.WaitingForInteraction &&
                reaching && !_shaking && !_palmHoldBroken && armIK && armIK.weight > 0.45f;
            if (!visible)
            {
                if (offerArrow) offerArrow.enabled = false;
                return;
            }
            if (!offerArrow) offerArrow = CreateGoldArrow();
            offerArrow.enabled = true;
            Vector3 palm = npcPalm.position + npcPalm.rotation * _npcPalmCenterOffset;
            Vector3 face = Vector3.ProjectOnPlane(playerHead.position - palm, Vector3.up);
            offerArrow.transform.position = palm + Vector3.up * 0.09f;
            if (face.sqrMagnitude > 0.0001f) offerArrow.transform.rotation = Quaternion.LookRotation(face);
        }

        private SpriteRenderer CreateGoldArrow()
        {
            var arrow = new GameObject("Gold handshake arrow").AddComponent<SpriteRenderer>();
            arrow.transform.SetParent(transform, true);
            var white = Texture2D.whiteTexture;
            var sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height),
                new Vector2(0.5f, 0f), white.height / 0.085f, 0, SpriteMeshType.FullRect);
            // The pivot is at the downward tip. Sprite geometry is specified in texture pixels.
            Vector2 Point(float x, float y) => new Vector2(x * white.width, y * white.height);
            sprite.OverrideGeometry(new[]
            {
                Point(0.5f, 0f), Point(0.12f, 0.42f), Point(0.88f, 0.42f),
                Point(0.37f, 0.42f), Point(0.37f, 1f), Point(0.63f, 1f), Point(0.63f, 0.42f)
            }, new ushort[] { 0, 1, 2, 3, 4, 5, 3, 5, 6 });
            arrow.sprite = sprite;
            arrow.color = new Color(1f, 0.74f, 0.14f);
            return arrow;
        }

        private void UpdatePalmGlow()
        {
            if (handshakeSparkleMaterial)
            {
                bool clasped = _shaking && _hasConnected && npcPalm;
                if (clasped)
                {
                    Vector3 claspCenter = npcPalm.position + npcPalm.rotation * _npcPalmCenterOffset;
                    if (!handSparkles)
                        handSparkles = AfterglowSparkle.CreateForHandshake(claspCenter, handshakeSparkleMaterial);
                    handSparkles.transform.position = claspCenter;
                }
                if (handSparkles) handSparkles.SetHandshakeHeld(clasped);
                return;
            }
            bool glowing = _shaking && _closingGrip && npcPalm;
            if (!glowing && _glowAmount <= 0f) return;
            _glowAmount = Mathf.MoveTowards(_glowAmount, glowing ? 1f : 0f, (glowing ? 14f : 8f) * Time.deltaTime);
            if (_playerAvatar && _playerAvatar.SetRightHandGlow(_glowAmount))
            {
                if (_palmGlow) _palmGlow.gameObject.SetActive(false);
                UpdateHandGlowSphere();
                return;
            }
            if (_handGlowSphere) _handGlowSphere.enabled = false;
            if (!_palmGlow) CreatePalmGlow();
            _palmGlow.gameObject.SetActive(_glowAmount > 0f);
            if (!_palmGlow.gameObject.activeSelf || !npcPalm) return;

            Vector3 center = npcPalm.position + npcPalm.rotation * _npcPalmCenterOffset;
            _palmGlow.transform.position = center;
            if (Camera.main is Camera camera)
            {
                FrameGlowAroundHands(camera.transform);
            }
            _palmGlow.color = new Color(1f, 0.63f, 0.22f, _glowAmount);
            _palmLight.intensity = 0.12f * _glowAmount;
        }

        private void UpdateHandGlowSphere()
        {
            if (!_handGlowSphere && _glowAmount > 0f)
            {
                Shader shader = Resources.Load<Shader>("HandshakeGlowSphere");
                if (!shader || !shader.isSupported) return;
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = "Handshake Glow Sphere";
                var collider = sphere.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                sphere.transform.localScale = Vector3.one * 0.23f;
                _handGlowSphere = sphere.GetComponent<MeshRenderer>();
                _handGlowSphere.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _handGlowSphereMaterial = new Material(shader);
                _handGlowSphere.sharedMaterial = _handGlowSphereMaterial;
            }

            if (!_handGlowSphere) return;
            bool visible = _playerAvatar.TryGetRightHandSpan(out Vector3 wrist, out Vector3 tip) && _glowAmount > 0f;
            _handGlowSphere.enabled = visible;
            if (!visible) return;
            _handGlowSphere.transform.position = Vector3.Lerp(wrist, tip, 0.55f);
            _handGlowSphereMaterial.SetFloat("_Strength", _glowAmount);
        }

        const float GlowDiameter = 0.27f;

        private void FrameGlowAroundHands(Transform camera)
        {
            Vector3 npcWrist = npcPalm.position;
            Vector3 npcTip = _npcFingertip ? _npcFingertip.position : _npcFingers ? _npcFingers.position : npcWrist;
            Vector3 handAxis = Vector3.ProjectOnPlane(npcTip - npcWrist, camera.forward);
            float angle = handAxis.sqrMagnitude > 0.0001f
                ? Vector3.SignedAngle(camera.right, handAxis, camera.forward) : 0f;
            Quaternion rotation = Quaternion.AngleAxis(angle, camera.forward) * camera.rotation;
            Quaternion inverse = Quaternion.Inverse(rotation);
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bounds.Encapsulate(inverse * (npcTip - npcWrist));
            if (_playerAvatar && _playerAvatar.TryGetRightHandSpan(out Vector3 playerWrist, out Vector3 playerTip))
            {
                bounds.Encapsulate(inverse * (playerWrist - npcWrist));
                bounds.Encapsulate(inverse * (playerTip - npcWrist));
            }

            Vector3 center = bounds.center;
            center.z = bounds.max.z + 0.075f;
            var glowTransform = _palmGlow.transform;
            glowTransform.SetPositionAndRotation(npcWrist + rotation * center, rotation);
            glowTransform.localScale = new Vector3(
                Mathf.Max(1f, (bounds.size.x + 0.09f) / (GlowDiameter * 0.64f)),
                Mathf.Max(1f, (bounds.size.y + 0.09f) / (GlowDiameter * 0.64f)), 1f);
        }

        private void CreatePalmGlow()
        {
            const int size = 64;
            _glowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _glowTexture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 point = new Vector2(x + 0.5f, y + 0.5f) * (2f / size) - Vector2.one;
                float radius = point.magnitude;
                float innerFade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.31f, 0.58f, radius));
                float outerFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.64f, 1f, radius));
                byte alpha = (byte)(255f * innerFade * outerFade);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
            _glowTexture.SetPixels32(pixels);
            _glowTexture.Apply(false, true);

            var glow = new GameObject("Handshake Palm Glow");
            _palmGlow = glow.AddComponent<SpriteRenderer>();
            _palmGlow.sprite = Sprite.Create(_glowTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size / GlowDiameter);
            var lightObject = new GameObject("Palm Light");
            lightObject.transform.SetParent(glow.transform, false);
            _palmLight = lightObject.AddComponent<Light>();
            _palmLight.type = LightType.Point;
            _palmLight.color = new Color(1f, 0.78f, 0.4f);
            _palmLight.range = 0.35f;
            _palmLight.shadows = LightShadows.None;
        }

        private void OnDisable()
        {
            if (offerArrow) offerArrow.enabled = false;
            if (handSparkles) Destroy(handSparkles.gameObject);
            if (activeHandshake == this) activeHandshake = null;
            if (walkingAnimator && greeting && walkingAnimator.isActiveAndEnabled)
                walkingAnimator.Play(WalkState, 0, 0f);
            greeting = reaching = false;
            offerTime = 0f;
            _shaking = false;
            if (_handGlowSphere) _handGlowSphere.enabled = false;
            ClearPalmHold();
            if (_glowAmount > 0f && _playerAvatar) _playerAvatar.SetRightHandGlow(0f);
            if (_palmGlow) _palmGlow.gameObject.SetActive(false);
            _glowAmount = 0f;
        }

        private void ClearPalmHold()
        {
            if (_playerAvatar && _playerAvatar.HandshakePalm == npcPalm)
                _playerAvatar.HandshakePalm = null;
        }

        private void OnDestroy()
        {
            if (offerArrow)
            {
                Destroy(offerArrow.sprite);
                Destroy(offerArrow.gameObject);
            }
            if (_handGlowSphere) Destroy(_handGlowSphere.gameObject);
            if (_handGlowSphereMaterial) Destroy(_handGlowSphereMaterial);
            if (_palmGlow)
            {
                Destroy(_palmGlow.sprite);
                Destroy(_palmGlow.gameObject);
            }
            if (_glowTexture) Destroy(_glowTexture);
        }

        private void SendHaptic(
            float strength,
            float duration)
        {
            var device = InputDevices.GetDeviceAtXRNode(
                XRNode.RightHand
            );

            if (!device.isValid)
                return;

            if (device.TryGetHapticCapabilities(
                out HapticCapabilities capabilities))
            {
                if (capabilities.supportsImpulse)
                {
                    device.SendHapticImpulse(
                        0,
                        Mathf.Clamp01(strength),
                        Mathf.Max(0f, duration)
                    );
                }
            }
        }
    }
}
