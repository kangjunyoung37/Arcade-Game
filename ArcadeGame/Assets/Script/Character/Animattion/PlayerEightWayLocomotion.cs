using UnityEngine;

[DefaultExecutionOrder(300)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Character))]
[RequireComponent(typeof(CharacterController))]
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

    [Header("References")]
    [SerializeField] private Animator characterAnimator;

    [Header("Movement Detection")]
    [SerializeField, Min(0.01f)]
    private float minimumMoveSpeed = 0.05f;

    [Header("Movement Blending")]
    [SerializeField, Min(0f)]
    private float movementDampTime = 0.1f;

    [SerializeField, Min(0f)]
    private float stopDampTime = 0.12f;

    [Header("Animation Playback")]
    [SerializeField, Min(0.01f)]
    private float referenceMoveSpeed = 4f;

    [SerializeField, Min(0.01f)]
    private float walkPlaybackSpeed = 1f;

    [SerializeField, Min(0.01f)]
    private float minimumPlaybackSpeed = 0.4f;

    [SerializeField, Min(0.01f)]
    private float maximumPlaybackSpeed = 2f;

    [SerializeField, Min(0f)]
    private float playbackDampTime = 0.08f;
    
    [Header("Running Animation")]
    [Tooltip("걷기에서 달리기로 전환하는 시간")]
    [SerializeField, Min(0f)]
    private float runStartTransition = 0.15f;

    [Tooltip("달리기에서 걷기로 전환하는 시간")]
    [SerializeField, Min(0f)]
    private float runStopTransition = 0.18f;

    [Tooltip("달리다가 완전히 정지할 때 전환하는 시간")]
    [SerializeField, Min(0f)]
    private float runToIdleTransition = 0.2f;

    private Character _character;
    private CharacterController _controller;
    private Transform _root;

    private bool _configured;
    private int _currentStateHash;
    public bool IsRunningAnimation => _currentStateHash == RunHash;

    public bool IsMoving { get; private set; }
    public float CurrentSpeed { get; private set; }

    private void Awake()
    {
        _root = transform;

        TryGetComponent(out _character);
        TryGetComponent(out _controller);

        _configured =
            _character != null &&
            _controller != null &&
            characterAnimator != null &&
            characterAnimator.runtimeAnimatorController != null &&
            HasFloatParameter(MoveXHash) &&
            HasFloatParameter(MoveZHash) &&
            HasFloatParameter(GaitSpeedHash) &&
            characterAnimator.HasState(BaseLayer, LocomotionHash) &&
            characterAnimator.HasState(BaseLayer, RunHash);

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

        bool hasInput =
            moveDirection.sqrMagnitude > Epsilon;

        bool hasMovement = speedSqr > minimumMoveSpeed * minimumMoveSpeed;

        if (!hasInput || !hasMovement)
        {
            UpdateIdle(deltaTime);
            return;
        }

        CurrentSpeed = Mathf.Sqrt(speedSqr);
        IsMoving = true;

        // 달리기 상태
        if (_character.IsRunning)
        {
            ChangeState(RunHash, runStartTransition);
            return;
        }

        // 캐릭터 기준 이동 방향 계산
        Vector3 localDirection = _root.InverseTransformDirection(moveDirection);

        // 달리기에서 걷기로 복귀할 때
        if (IsRunningAnimation)
        {
            characterAnimator.SetFloat(MoveXHash, localDirection.x);

            characterAnimator.SetFloat(MoveZHash, localDirection.z);
        }
        else
        {
            UpdateBlendTree(localDirection, deltaTime);
        }

        UpdatePlaybackSpeed(CurrentSpeed, deltaTime);

        ChangeState(LocomotionHash, runStopTransition);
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

        // 달리기 중 완전히 정지한 경우
        if (IsRunningAnimation)
        {
            characterAnimator.SetFloat(MoveXHash, 0f);
            characterAnimator.SetFloat(MoveZHash, 0f);

            characterAnimator.SetFloat(
                GaitSpeedHash,
                DefaultPlaybackSpeed);

            ChangeState(
                LocomotionHash,
                runToIdleTransition);

            return;
        }

        // 일반 걷기 → Idle
        characterAnimator.SetFloat(MoveXHash, 0f, stopDampTime, deltaTime);

        characterAnimator.SetFloat(MoveZHash, 0f, stopDampTime, deltaTime);

        characterAnimator.SetFloat(GaitSpeedHash, DefaultPlaybackSpeed, playbackDampTime, deltaTime);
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