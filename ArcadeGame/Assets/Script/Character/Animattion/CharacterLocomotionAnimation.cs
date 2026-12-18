using UnityEngine;

[DefaultExecutionOrder(300)]
[DisallowMultipleComponent]
public sealed class CharacterLocomotionAnimation : MonoBehaviour
{
    private const float Epsilon = 0.0001f;
    private const float DefaultPlaybackSpeed = 1f;
    private const int BaseLayer = 0;

    private static readonly int MoveXHash = Animator.StringToHash("MoveX");

    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");

    private static readonly int GaitSpeedHash = Animator.StringToHash("GaitSpeed");

    private static readonly int LocomotionHash = Animator.StringToHash("Base Layer.Locomotion");

    [Header("References")]
    [SerializeField] private Animator characterAnimator;

    [Header("Movement Detection")]
    [SerializeField, Min(0.01f)]
    private float minimumMoveSpeed = 0.05f;

    [SerializeField, Min(0.1f)]
    private float teleportDistance = 3f;

    [Header("Reverse Direction")]

    [Tooltip("반대 방향 전환으로 판단하는 각도")]
    [SerializeField, Range(100f, 180f)]
    private float reverseAngleThreshold = 150f;

    [Tooltip("기존 이동 모션을 줄이는 시간")]
    [SerializeField, Min(0.01f)]
    private float reverseBrakeDuration = 0.06f;

    [Tooltip("반대 방향 이동 모션으로 전환하는 시간")]
    [SerializeField, Min(0.01f)]
    private float reverseAccelerationDuration = 0.08f;

    [Header("Blending")]
    [SerializeField, Min(0f)]
    private float directionDampTime = 0.05f;

    [SerializeField, Min(0f)]
    private float stopDampTime = 0.12f;
    [Header("Direction Blending")]
    
    [Tooltip("애니메이션 이동 방향의 초당 회전 각도")]
    [SerializeField, Min(1f)]
    private float directionRotationSpeed = 600f;



    [Header("Animation Playback")]
    [SerializeField, Min(0.01f)]
    private float referenceMoveSpeed = 4f;

    [SerializeField, Min(0.01f)]
    private float walkPlaybackSpeed = 1f;

    [SerializeField, Min(0.01f)]
    private float minimumPlaybackSpeed = 0.35f;

    [SerializeField, Min(0.01f)]
    private float maximumPlaybackSpeed = 2.5f;

    private Transform _root;
    private Vector3 _lastPosition;
    private bool _configured;
    private bool _isReversing;
    private float _currentMoveAngle;
    private float _movementWeight;
    private bool _isRecoveringFromReverse;
    public float CurrentSpeed { get; private set; }
    public bool IsMoving { get; private set; }

    private void Awake()
    {
        _root = transform;

        _configured =
            characterAnimator != null &&
            characterAnimator.runtimeAnimatorController != null &&
            HasFloatParameter(MoveXHash) &&
            HasFloatParameter(MoveZHash) &&
            HasFloatParameter(GaitSpeedHash) &&
            characterAnimator.HasState(BaseLayer, LocomotionHash);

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

        _lastPosition = _root.position;

        ResetMovement();
    }

    private void Update()
    {
        Vector3 currentPosition = _root.position;

        Vector3 displacement = currentPosition - _lastPosition;

        _lastPosition = currentPosition;

        if (characterAnimator == null || !characterAnimator.isActiveAndEnabled)
        {
            CurrentSpeed = 0f;
            IsMoving = false;
            return;
        }

        float deltaTime = Time.deltaTime;

        if (deltaTime <= Epsilon)
            return;

        // 높이 변화는 이동 애니메이션에 반영하지 않습니다.
        displacement.y = 0f;

        // 스폰 및 순간이동 처리
        if (displacement.sqrMagnitude > teleportDistance * teleportDistance)
        {
            ResetMovement();
            return;
        }

        Vector3 velocity = displacement / deltaTime;

        float speedSqr = velocity.sqrMagnitude;

        if (speedSqr < minimumMoveSpeed * minimumMoveSpeed)
        {
            CurrentSpeed = 0f;
            IsMoving = false;

            UpdateIdle(deltaTime);
            return;
        }

        CurrentSpeed = Mathf.Sqrt(speedSqr);
        IsMoving = true;

        UpdateMovement(velocity, CurrentSpeed, deltaTime);
    }

    private void UpdateMovement(Vector3 velocity, float speed, float deltaTime)
    {
        Vector3 worldDirection = velocity / speed;

        Vector3 localDirection =
            _root.InverseTransformDirection(worldDirection);

        float targetAngle =
            Mathf.Atan2(localDirection.x, localDirection.z)
            * Mathf.Rad2Deg;

        float angleDifference = Mathf.Abs(
            Mathf.DeltaAngle(_currentMoveAngle, targetAngle));

        // 정지 상태에서 이동 시작
        if (_movementWeight <= Epsilon && !_isReversing)
        {
            _currentMoveAngle = targetAngle;
        }
        // 반대 방향 전환 감지
        else if (!_isReversing &&
                angleDifference >= reverseAngleThreshold)
        {
            _isReversing = true;
            _isRecoveringFromReverse = false;
        }

        if (_isReversing)
        {
            UpdateReverseMovement(targetAngle, deltaTime);
        }
        else
        {
            UpdateNormalMovement(targetAngle, deltaTime);
        }

        ApplyMovementParameters();
        UpdatePlaybackSpeed(speed);
    }

    private void UpdatePlaybackSpeed(float speed)
    {
        float playbackSpeed = walkPlaybackSpeed * (speed / Mathf.Max(Epsilon, referenceMoveSpeed));

        playbackSpeed = Mathf.Clamp(playbackSpeed, minimumPlaybackSpeed, Mathf.Max(minimumPlaybackSpeed, maximumPlaybackSpeed));

        characterAnimator.SetFloat(GaitSpeedHash, playbackSpeed);
    }

    private void UpdateIdle(float deltaTime)
    {
        _isReversing = false;
        _isRecoveringFromReverse = false;

        _movementWeight = Mathf.MoveTowards(
            _movementWeight,
            0f,
            deltaTime / Mathf.Max(Epsilon, stopDampTime));

        ApplyMovementParameters();

        characterAnimator.SetFloat(
            GaitSpeedHash,
            DefaultPlaybackSpeed,
            stopDampTime,
            deltaTime);
    }

    private void ResetMovement()
    {
        CurrentSpeed = 0f;
        IsMoving = false;

        _currentMoveAngle = 0f;
        _movementWeight = 0f;

        _isReversing = false;
        _isRecoveringFromReverse = false;

        if (characterAnimator == null ||
            !characterAnimator.isActiveAndEnabled)
            return;

        characterAnimator.SetFloat(MoveXHash, 0f);
        characterAnimator.SetFloat(MoveZHash, 0f);

        characterAnimator.SetFloat(
            GaitSpeedHash,
            DefaultPlaybackSpeed);
    }

    private bool HasFloatParameter(int parameterHash)
    {
        for (int i = 0; i < characterAnimator.parameterCount; i++)
        {
            AnimatorControllerParameter parameter = characterAnimator.GetParameter(i);

            if (parameter.nameHash == parameterHash &&
                parameter.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }
    private void UpdateNormalMovement(float targetAngle, float deltaTime)
    {
        _currentMoveAngle = Mathf.MoveTowardsAngle(
            _currentMoveAngle,
            targetAngle,
            directionRotationSpeed * deltaTime);

        float accelerationDuration =
            _isRecoveringFromReverse
                ? reverseAccelerationDuration
                : directionDampTime;

        _movementWeight = Mathf.MoveTowards(
            _movementWeight,
            1f,
            deltaTime / Mathf.Max(Epsilon, accelerationDuration));

        if (_movementWeight >= 1f)
        {
            _isRecoveringFromReverse = false;
        }
    }
    private void UpdateReverseMovement(float targetAngle, float deltaTime)
    {
        float angleDifference = Mathf.Abs(
            Mathf.DeltaAngle(_currentMoveAngle, targetAngle));

        // 반전 도중 입력 방향이 다시 변경된 경우
        if (angleDifference < reverseAngleThreshold)
        {
            _isReversing = false;

            UpdateNormalMovement(targetAngle, deltaTime);
            return;
        }

        // 기존 이동 애니메이션의 가중치 감소
        _movementWeight = Mathf.MoveTowards(
            _movementWeight,
            0f,
            deltaTime / Mathf.Max(Epsilon, reverseBrakeDuration));

        if (_movementWeight > Epsilon)
            return;

        // Idle에 도달한 시점에 방향 교체
        _movementWeight = 0f;
        _currentMoveAngle = targetAngle;

        _isReversing = false;
        _isRecoveringFromReverse = true;
    }
    private void ApplyMovementParameters()
    {
        float radians = _currentMoveAngle * Mathf.Deg2Rad;

        float moveX = Mathf.Sin(radians) * _movementWeight;

        float moveZ = Mathf.Cos(radians) * _movementWeight;

        characterAnimator.SetFloat(MoveXHash, moveX);
        characterAnimator.SetFloat(MoveZHash, moveZ);
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "CharacterLocomotionAnimation 설정을 확인하세요.\n" +
            "Animator 및 Runtime Animator Controller가 필요합니다.\n" +
            "Float Parameters : MoveX, MoveZ, GaitSpeed\n" +
            "State : Base Layer.Locomotion",
            this);
    }
}