using UnityEngine;

[DefaultExecutionOrder(300)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Character))]
[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerAimOffset))]
public sealed class PlayerEightWayLocomotion : MonoBehaviour
{
    private const float Epsilon = 0.0001f;
    private const float DefaultPlaybackSpeed = 1f;
    private const int BaseLayer = 0;

    private static readonly int MoveXHash = Animator.StringToHash("MoveX");

    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");

    private static readonly int GaitSpeedHash = Animator.StringToHash("GaitSpeed");
    private static readonly int RunHash = Animator.StringToHash("Base Layer.Run");
    private static readonly int LocomotionHash = Animator.StringToHash("Base Layer.Locomotion");
    private static readonly int TurnLeftHash = Animator.StringToHash("Base Layer.TurnLeft");
    private static readonly int TurnRightHash = Animator.StringToHash("Base Layer.TurnRight");
    private static readonly int TurnLeftTimeHash = Animator.StringToHash("TurnLeftTime");
    private static readonly int TurnRightTimeHash = Animator.StringToHash("TurnRightTime");

    [Header("References")]
    [SerializeField] private Animator characterAnimator;
    [SerializeField] private Transform lowerBodyPivot;

    [Header("Movement Detection")]
    [SerializeField, Min(0.01f)]
    private float minimumMoveSpeed = 0.05f;

    [Header("Movement Blending")]
    [SerializeField, Min(0f)]
    private float movementDampTime = 0.1f;

    [SerializeField, Min(0f)]
    private float stopDampTime = 0.12f;

    [Header("Animation Playback")]
    [SerializeField, Min(0.01f)]private float referenceMoveSpeed = 4f;

    [SerializeField, Min(0.01f)] private float walkPlaybackSpeed = 1f;

    [SerializeField, Min(0.01f)] private float minimumPlaybackSpeed = 0.4f;

    [SerializeField, Min(0.01f)] private float maximumPlaybackSpeed = 2f;

    [SerializeField, Min(0f)] private float playbackDampTime = 0.08f;
    
    [Header("Running Animation")]
    [Tooltip("걷기에서 달리기로 전환하는 시간")]
    [SerializeField, Min(0f)] private float runStartTransition = 0.15f;

    [Tooltip("달리기에서 걷기로 전환하는 시간")]
    [SerializeField, Min(0f)] private float runStopTransition = 0.18f;

    [Tooltip("달리다가 완전히 정지할 때 전환하는 시간")]
    [SerializeField, Min(0f)] private float runToIdleTransition = 0.2f;

    [Header("Turn In Place")]

    [Tooltip("제자리 회전 애니메이션 진입 시간")]
    [SerializeField, Min(0f)] private float turnStartTransition = 0.06f;

    [Tooltip("제자리 회전 종료 후 Idle 복귀 시간")]
    [SerializeField, Min(0f)] private float turnToIdleTransition = 0.12f;

    [Tooltip("제자리 회전 중 이동을 시작할 때 전환 시간")]
    [SerializeField, Min(0f)] private float turnToMoveTransition = 0.07f;
    private Character _character;
    private CharacterController _controller;
    private PlayerAimOffset _aimOffset;
    private bool _configured;
    private int _currentStateHash;
    public bool IsRunningAnimation => _currentStateHash == RunHash;
    public bool IsTurningAnimation => _currentStateHash == TurnLeftHash || _currentStateHash == TurnRightHash;
    public bool IsMoving { get; private set; }
    public float CurrentSpeed { get; private set; }

    private void Awake()
    {
        TryGetComponent(out _character);
        TryGetComponent(out _controller);
        TryGetComponent(out _aimOffset);

        _configured =
            _character != null &&
            _controller != null &&
            _aimOffset != null &&
            lowerBodyPivot != null &&
            characterAnimator != null &&
            characterAnimator.runtimeAnimatorController != null &&

            HasFloatParameter(MoveXHash) &&
            HasFloatParameter(MoveZHash) &&
            HasFloatParameter(GaitSpeedHash) &&
            HasFloatParameter(TurnLeftTimeHash) &&
            HasFloatParameter(TurnRightTimeHash) &&

            characterAnimator.HasState(BaseLayer, LocomotionHash) &&
            characterAnimator.HasState(BaseLayer, RunHash) &&
            characterAnimator.HasState(BaseLayer, TurnLeftHash) &&
            characterAnimator.HasState(BaseLayer, TurnRightHash);

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }

        characterAnimator.applyRootMotion = false;

        characterAnimator.updateMode = AnimatorUpdateMode.Normal;
    }

    private void OnEnable()
    {
        if (!_configured)
            return;

        ResetAnimation();
    }

    private void Update()
    {
        if (characterAnimator == null || !characterAnimator.isActiveAndEnabled)
            return;

        float deltaTime = Time.deltaTime;

        if (deltaTime <= Epsilon)
            return;

        if (_character == null ||
            _controller == null ||
            !_character.isActiveAndEnabled ||
            !_controller.enabled ||
            _character.IsDodging)
        {
            UpdateIdle(deltaTime);
            return;
        }

        UpdateLocomotion(deltaTime);
    }

    private void UpdateLocomotion(float deltaTime)
    {
        Vector3 moveDirection = _character.MoveDirection;

        Vector3 velocity = _controller.velocity;
        velocity.y = 0f;

        float speedSqr = velocity.sqrMagnitude;

        bool hasInput = moveDirection.sqrMagnitude > Epsilon;

        bool hasMovement = speedSqr > minimumMoveSpeed * minimumMoveSpeed;

        // 제자리 상태
        if (!hasInput || !hasMovement)
        {
            if (!hasInput &&
                _aimOffset != null &&
                _aimOffset.isActiveAndEnabled &&
                _aimOffset.IsTurningInPlace)
            {
                UpdateTurnAnimation();
                return;
            }

            UpdateIdle(deltaTime);
            return;
        }

        CurrentSpeed = Mathf.Sqrt(speedSqr);
        IsMoving = true;

        bool wasTurning = IsTurningAnimation;

        // 달리기
        if (_character.IsRunning)
        {
            float transition = wasTurning ? turnToMoveTransition : runStartTransition;

            ChangeState(RunHash, transition);
            return;
        }

        // 하체 기준 이동 방향 계산
        Vector3 localDirection = lowerBodyPivot.InverseTransformDirection(moveDirection);

        // 달리기 또는 턴에서 이동으로 즉시 전환
        if (IsRunningAnimation || wasTurning)
        {
            characterAnimator.SetFloat(MoveXHash, localDirection.x);

            characterAnimator.SetFloat(MoveZHash, localDirection.z);
        }
        else
        {
            UpdateBlendTree(localDirection, deltaTime);
        }

        UpdatePlaybackSpeed(CurrentSpeed, deltaTime);

        float moveTransition = wasTurning ? turnToMoveTransition : runStopTransition;

        ChangeState(LocomotionHash, moveTransition);
    }

    private void UpdateBlendTree(Vector3 localDirection, float deltaTime)
    {
        characterAnimator.SetFloat( MoveXHash, localDirection.x, movementDampTime, deltaTime);

        characterAnimator.SetFloat(MoveZHash, localDirection.z, movementDampTime, deltaTime);
    }

    private void UpdatePlaybackSpeed(float speed, float deltaTime)
    {
        float playbackSpeed =walkPlaybackSpeed * (speed / Mathf.Max(Epsilon, referenceMoveSpeed));

        playbackSpeed = Mathf.Clamp(playbackSpeed, minimumPlaybackSpeed, Mathf.Max(minimumPlaybackSpeed, maximumPlaybackSpeed));

        characterAnimator.SetFloat(GaitSpeedHash, playbackSpeed, playbackDampTime, deltaTime);
    }
    
    private void UpdateIdle(float deltaTime)
    {
        IsMoving = false;
        CurrentSpeed = 0f;

        // 턴 애니메이션 종료
        if (IsTurningAnimation)
        {
            characterAnimator.SetFloat(MoveXHash, 0f);

            characterAnimator.SetFloat(MoveZHash, 0f);

            characterAnimator.SetFloat(GaitSpeedHash, DefaultPlaybackSpeed);

            ChangeState(LocomotionHash, turnToIdleTransition);

            return;
        }

        // 달리기 종료
        if (IsRunningAnimation)
        {
            characterAnimator.SetFloat(MoveXHash, 0f);

            characterAnimator.SetFloat(MoveZHash, 0f);

            characterAnimator.SetFloat(GaitSpeedHash, DefaultPlaybackSpeed);

            ChangeState(LocomotionHash, runToIdleTransition);

            return;
        }

        // 일반 걷기 → Idle
        characterAnimator.SetFloat(MoveXHash, 0f, stopDampTime, deltaTime);

        characterAnimator.SetFloat(MoveZHash, 0f,stopDampTime, deltaTime);

        characterAnimator.SetFloat(GaitSpeedHash, DefaultPlaybackSpeed, playbackDampTime, deltaTime);
    }
    private void UpdateTurnAnimation()
    {
        IsMoving = false;
        CurrentSpeed = 0f;

        bool isTurningLeft = _aimOffset.TurnDirection < 0;

        int targetStateHash = isTurningLeft ? TurnLeftHash : TurnRightHash;

        int targetTimeHash = isTurningLeft ? TurnLeftTimeHash : TurnRightTimeHash;

        float progress = _aimOffset.TurnProgress;

        // 턴 애니메이션 진행률 직접 제어
        characterAnimator.SetFloat(targetTimeHash, progress);

        // 턴 애니메이션 진입
        ChangeState(targetStateHash, turnStartTransition);
    }
    private void ResetAnimation()
    {
        IsMoving = false;
        CurrentSpeed = 0f;

        _currentStateHash = 0;

        if (characterAnimator == null || !characterAnimator.isActiveAndEnabled)
            return;

        characterAnimator.SetFloat(MoveXHash, 0f);
        characterAnimator.SetFloat(MoveZHash, 0f);

        characterAnimator.SetFloat(GaitSpeedHash, DefaultPlaybackSpeed);
        characterAnimator.SetFloat( TurnLeftTimeHash, 0f);
        characterAnimator.SetFloat(TurnRightTimeHash, 0f);

        characterAnimator.Play(LocomotionHash, BaseLayer, 0f);

        _currentStateHash = LocomotionHash;
    }

    private bool HasFloatParameter(int parameterHash)
    {
        for (int i = 0; i < characterAnimator.parameterCount; i++)
        {
            AnimatorControllerParameter parameter = characterAnimator.GetParameter(i);

            if (parameter.nameHash == parameterHash && parameter.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }
    private void ChangeState(int stateHash, float transitionDuration)
    {
        if (_currentStateHash == stateHash)
            return;

        if (characterAnimator == null || !characterAnimator.isActiveAndEnabled)
            return;

        characterAnimator.CrossFadeInFixedTime(stateHash, transitionDuration, BaseLayer, 0f);

        _currentStateHash = stateHash;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "PlayerEightWayLocomotion 설정을 확인하세요.\n" +
            "Animator Controller 및 Character가 필요합니다.\n" +
            "Float Parameters : MoveX, MoveZ, GaitSpeed\n" +
            "State : Base Layer.Locomotion, Base Layer.Run",
            this);
    }
}