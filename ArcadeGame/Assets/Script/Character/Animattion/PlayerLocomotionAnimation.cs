using UnityEngine;

[DefaultExecutionOrder(300)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Character))]
[RequireComponent(typeof(CharacterController))]
public sealed class PlayerLocomotionAnimation : MonoBehaviour
{
    private const float Epsilon = 0.0001f;
    private const int BaseLayer = 0;

    private static readonly int MoveXHash =
        Animator.StringToHash("MoveX");

    private static readonly int MoveZHash =
        Animator.StringToHash("MoveZ");

    private static readonly int GaitSpeedHash =
        Animator.StringToHash("GaitSpeed");

    private static readonly int TurnLeftTimeHash =
        Animator.StringToHash("TurnLeftTime");

    private static readonly int TurnRightTimeHash =
        Animator.StringToHash("TurnRightTime");

    private static readonly int LocomotionHash =
        Animator.StringToHash("Base Layer.Locomotion");

    private static readonly int TurnLeftHash =
        Animator.StringToHash("Base Layer.TurnLeft");

    private static readonly int TurnRightHash =
        Animator.StringToHash("Base Layer.TurnRight");

    [Header("References")]
    [SerializeField] private Animator locomotionAnimator;

    [Header("Movement Detection")]
    [SerializeField, Min(0f)]
    private float minimumMoveSpeed = 0.05f;

    [SerializeField, Min(0f)]
    private float directionDampTime = 0.05f;

    [SerializeField, Min(0.1f)]
    private float teleportDistance = 3f;

    [Header("Playback")]
    [SerializeField, Min(0.01f)]
    private float referenceMoveSpeed = 5f;

    [SerializeField, Min(0.01f)]
    private float walkPlaybackSpeed = 1.5f;

    [SerializeField, Min(0.01f)]
    private float minimumPlaybackSpeed = 0.25f;

    [SerializeField, Min(0.01f)]
    private float maximumPlaybackSpeed = 2.5f;

    [Header("Turn In Place")]
    [Tooltip("클립 한 번이 표현하는 회전 각도")]
    [SerializeField, Min(1f)]
    private float turnClipAngle = 90f;

    [Tooltip("이 값보다 느린 회전은 미세 흔들림으로 처리. 단위: 도/초")]
    [SerializeField, Min(0f)]
    private float minimumTurnSpeed = 5f;

    [Tooltip("회전이 멈춘 뒤 Idle로 복귀하기까지의 짧은 대기")]
    [SerializeField, Min(0f)]
    private float turnStopDelay = 0.1f;

    [Header("Aim Offset / Turn In Place")]
    [SerializeField] private Transform lowerBodyPivot;
    [SerializeField] private Transform upperBody;
    

    [SerializeField, Range(1f, 179f)] private float turnStartAngle = 90f;
    [SerializeField, Range(1f, 179f)] private float turnStepAngle = 90f;
    [SerializeField, Min(0.01f)] private float turnDuration = 0.65f;
    [SerializeField, Min(1f)] private float movingAlignSpeed = 540f;
    [SerializeField, Min(0f)] private float stopDampTime = 0.10f;
    [SerializeField, Min(0f)] private float transitionDuration = 0.12f;
    private Character _character;
    private CharacterController _controller;
    private Transform _root;

    private Vector3 _lastPosition;
    private bool _configured;
    private int _currentStateHash;
    private Quaternion _pivotRestRotation;
    private Quaternion _upperAnimatedRotation;
    private bool _upperOffsetApplied;
    private bool _applyUpperOffset;
    private float _lowerYaw;
    private float _turnFromYaw;
    private float _turnProgress;
    private float _turnBlendRemaining;
    // -1: 왼쪽, 0: 회전 동작 없음, +1: 오른쪽
    private int _turnDirection;
    private void Awake()
    {
        _root = transform;

        TryGetComponent(out _character);
        TryGetComponent(out _controller);

        _configured =
            _character != null &&
            _controller != null &&
            locomotionAnimator != null &&
            locomotionAnimator.runtimeAnimatorController != null 
            && lowerBodyPivot != null
            && lowerBodyPivot.parent == _root
            && locomotionAnimator.transform.IsChildOf(lowerBodyPivot)
            && upperBody != null
            && upperBody != locomotionAnimator.transform
            && upperBody.IsChildOf(locomotionAnimator.transform);

        if (_configured)
        {
            _configured =
                HasFloatParameter(MoveXHash) &&
                HasFloatParameter(MoveZHash) &&
                HasFloatParameter(GaitSpeedHash) &&
                HasFloatParameter(TurnLeftTimeHash) &&
                HasFloatParameter(TurnRightTimeHash) &&
                locomotionAnimator.HasState(BaseLayer, LocomotionHash) &&
                locomotionAnimator.HasState(BaseLayer, TurnLeftHash) &&
                locomotionAnimator.HasState(BaseLayer, TurnRightHash);
        }

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }

        locomotionAnimator.applyRootMotion = false;
        locomotionAnimator.updateMode = AnimatorUpdateMode.Normal;
        _pivotRestRotation = lowerBodyPivot.localRotation;
    }

    private void OnEnable()
    {
        if (!_configured)
            return;

        _lastPosition = _root.position;
        _currentStateHash = 0;
        _lowerYaw = _root.eulerAngles.y;
        _turnDirection = 0;
        _turnProgress = 0f;
        _turnBlendRemaining = 0f;
        _applyUpperOffset = false;

        if (CanAnimate())
        {
            locomotionAnimator.SetFloat(TurnLeftTimeHash, 0f);
            locomotionAnimator.SetFloat(TurnRightTimeHash, 0f);

            SetIdleImmediate();
        }
    }

    private void Update()
    {
        // 이전 프레임에 더한 상체 회전을 제거한 뒤 Animator가 평가되게 합니다.
        RestoreUpperPose();
        _applyUpperOffset = false;

        if (_character == null || _controller == null ||
            lowerBodyPivot == null || upperBody == null)
        {
            enabled = false;
            return;
        }

        Vector3 position = _root.position;
        Vector3 displacement = position - _lastPosition;
        _lastPosition = position;
        float aimYaw = _root.eulerAngles.y;

        if (!CanAnimate())
        {
            _currentStateHash = 0;
            _turnDirection = 0;
            _turnBlendRemaining = 0f;
            _lowerYaw = aimYaw;
            lowerBodyPivot.localRotation = _pivotRestRotation;
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= Epsilon)
        {
            _applyUpperOffset = true;
            return;
        }

        if (!_character.isActiveAndEnabled ||
            !_controller.enabled || !_controller.isGrounded ||
            _character.IsDodging ||
            displacement.sqrMagnitude > teleportDistance * teleportDistance)
        {
            _turnDirection = 0;
            _turnBlendRemaining = 0f;
            _lowerYaw = aimYaw;
            lowerBodyPivot.localRotation = _pivotRestRotation;
            SetIdleImmediate();
            return;
        }

        displacement.y = 0f;
        Vector3 velocity = displacement / dt;
        float speed = velocity.magnitude;

        _turnBlendRemaining = Mathf.Max(0f, _turnBlendRemaining - dt);

        if (speed > minimumMoveSpeed)
        {
            // 이동 우선: 나가는 회전 클립의 진행률은 그대로 둡니다.
            if (_turnDirection != 0)
            {
                _turnDirection = 0;
                _turnBlendRemaining = transitionDuration;
            }

            // 목표 각도로 순간이동하지 않고 현재 하체 각도부터 이어갑니다.
            _lowerYaw = Mathf.MoveTowardsAngle(
                _lowerYaw, aimYaw, movingAlignSpeed * dt);

            ApplyLowerYaw(aimYaw);
            UpdateWalking(velocity, speed, dt);
        }
        else
        {
            // 걷기 → Idle은 같은 Blend Tree 안이므로 파라미터를 보간합니다.
            locomotionAnimator.SetFloat(MoveXHash, 0f, stopDampTime, dt);
            locomotionAnimator.SetFloat(MoveZHash, 0f, stopDampTime, dt);
            locomotionAnimator.SetFloat(GaitSpeedHash, 1f, stopDampTime, dt);

            UpdateTurnStep(aimYaw, dt);
            ApplyLowerYaw(aimYaw);
        }

        _applyUpperOffset = true;
    }

    private void UpdateWalking(Vector3 velocity, float speed, float dt)
    {
        Vector3 localDirection = Quaternion.AngleAxis(-_lowerYaw, Vector3.up) * (velocity / speed);
        locomotionAnimator.SetFloat(MoveXHash, localDirection.x, directionDampTime, dt);

        locomotionAnimator.SetFloat(MoveZHash, localDirection.z, directionDampTime, dt);

        float playback = walkPlaybackSpeed * speed / Mathf.Max(Epsilon, referenceMoveSpeed);

        playback = Mathf.Clamp(playback, minimumPlaybackSpeed, Mathf.Max(minimumPlaybackSpeed, maximumPlaybackSpeed));

        locomotionAnimator.SetFloat(GaitSpeedHash, playback);

        ChangeState(LocomotionHash);
    }
    private void UpdateTurnStep(float aimYaw, float dt)
    {
        if (_turnDirection == 0)
        {
            float aimOffset = Mathf.DeltaAngle(_lowerYaw, aimYaw);

            if (_turnBlendRemaining > 0f ||
                Mathf.Abs(aimOffset) < turnStartAngle)
            {
                ChangeState(LocomotionHash);
                return;
            }

            // 시작할 때 방향을 확정합니다. 마우스가 멈춰도 디딤은 완료합니다.
            _turnDirection = aimOffset < 0f ? -1 : 1;
            _turnFromYaw = _lowerYaw;
            _turnProgress = 0f;

            int timeHash = _turnDirection < 0 ? TurnLeftTimeHash : TurnRightTimeHash;
            int stateHash = _turnDirection < 0 ? TurnLeftHash : TurnRightHash;

            locomotionAnimator.SetFloat(timeHash, 0f);
            ChangeState(stateHash);
            return;
        }

        if (_turnProgress >= 1f)
        {
            // 마지막 포즈를 한 프레임 평가한 뒤 복귀합니다.
            // 복귀 블렌딩 이후에만 다음 디딤을 허용합니다.
            _turnDirection = 0;
            _turnBlendRemaining = transitionDuration;
            ChangeState(LocomotionHash);
            return;
        }

        _turnProgress = Mathf.Min(1f, _turnProgress + dt / turnDuration);

        float yawProgress = Mathf.SmoothStep(0f, 1f, _turnProgress);
        _lowerYaw = Mathf.Repeat(
            _turnFromYaw + _turnDirection * turnStepAngle * yawProgress, 360f);

        locomotionAnimator.SetFloat(
            _turnDirection < 0 ? TurnLeftTimeHash : TurnRightTimeHash,
            _turnProgress);
    }

    private void ApplyLowerYaw(float aimYaw)
    {
        // 부모 Character가 마우스를 따라 돌아간 만큼을 상쇄합니다.
        float offset = Mathf.DeltaAngle(aimYaw, _lowerYaw);
        lowerBodyPivot.localRotation =
            Quaternion.AngleAxis(offset, Vector3.up) * _pivotRestRotation;
    }

    private void LateUpdate()
    {
        if (!_applyUpperOffset || upperBody == null)
            return;

        // Animator가 만든 몸통 자세에 조준 각도만 더합니다.
        _upperAnimatedRotation = upperBody.localRotation;

        float offset = Mathf.DeltaAngle(_lowerYaw, _root.eulerAngles.y);
        upperBody.rotation =
            Quaternion.AngleAxis(offset, Vector3.up) * upperBody.rotation;

        _upperOffsetApplied = true;
    }

    private void RestoreUpperPose()
    {
        if (!_upperOffsetApplied)
            return;

        if (upperBody != null)
            upperBody.localRotation = _upperAnimatedRotation;

        _upperOffsetApplied = false;
    }

    private void OnDisable()
    {
        RestoreUpperPose();
        _applyUpperOffset = false;

        if (lowerBodyPivot != null && _configured)
            lowerBodyPivot.localRotation = _pivotRestRotation;
    }
    private void ChangeState(int stateHash)
    {
        if (_currentStateHash == stateHash)
            return;

        if (_currentStateHash == 0)
        {
            locomotionAnimator.Play(stateHash, BaseLayer, 0f);
        }
        else
        {
            locomotionAnimator.CrossFadeInFixedTime(stateHash, transitionDuration, BaseLayer, 0f);
        }

        _currentStateHash = stateHash;
    }

    private void SetIdleImmediate()
    {
        locomotionAnimator.SetFloat(MoveXHash, 0f);
        locomotionAnimator.SetFloat(MoveZHash, 0f);
        locomotionAnimator.SetFloat(GaitSpeedHash, 1f);

        ChangeState(LocomotionHash);
    }

    private bool CanAnimate()
    {
        return locomotionAnimator != null &&
               locomotionAnimator.isActiveAndEnabled &&
               locomotionAnimator.runtimeAnimatorController != null;
    }

    private bool HasFloatParameter(int parameterHash)
    {
        // 초기화 시에만 실행합니다.
        for (int i = 0; i < locomotionAnimator.parameterCount; i++)
        {
            AnimatorControllerParameter parameter =
                locomotionAnimator.GetParameter(i);

            if (parameter.nameHash == parameterHash &&
                parameter.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "이동용 Animator 설정을 확인하세요.\n" +
            "Base Layer 상태: Locomotion, TurnLeft, TurnRight\n" +
            "Float 파라미터: MoveX, MoveZ, GaitSpeed, " +
            "TurnLeftTime, TurnRightTime",
            this);
    }
}