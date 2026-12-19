using UnityEngine;

[DefaultExecutionOrder(250)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Character))]
public sealed class PlayerAimOffset : MonoBehaviour
{
    private const float Epsilon = 0.0001f;

    [Header("References")]
    [SerializeField] private Animator characterAnimator;
    [SerializeField] private Transform lowerBodyPivot;

    [Header("Spine Bones")]
    [SerializeField] private Transform spine;
    [SerializeField] private Transform chest;
    [SerializeField] private Transform upperChest;

    [Header("Aim Offset")]

    [Tooltip("상체와 하체 사이의 최대 회전 차이")]
    [SerializeField, Range(10f, 90f)]
    private float maximumAimOffset = 60f;

    [Tooltip("이동할 때 하체가 상체 방향을 따라오는 속도")]
    [SerializeField, Min(1f)]
    private float movingAlignSpeed = 540f;

    [Tooltip("달리기 또는 구르기 시 하체 정렬 속도")]
    [SerializeField, Min(1f)]
    private float runningAlignSpeed = 1080f;

    [Header("Turn In Place")]

    [Tooltip("제자리 회전을 시작하는 상하체 각도 차이")]
    [SerializeField, Range(10f, 90f)]
    private float turnStartAngle = 50f;

    [Tooltip("한 번의 발 디딤 애니메이션 시간")]
    [SerializeField, Min(0.05f)]
    private float turnDuration = 0.26f;

    [Tooltip("연속 회전으로 판단할 최소 각속도")]
    [SerializeField, Min(1f)]
    private float continuousTurnSpeed = 120f;

    [Header("Dynamic Turn Speed")]

    [Tooltip("가장 빠르게 회전할 때 디딤 모션 시간")]
    [SerializeField, Min(0.05f)]
    private float minimumTurnDuration = 0.2f;

    [Tooltip("회전 애니메이션의 가속이 시작되는 각속도")]
    [SerializeField, Min(0f)]
    private float slowTurnSpeed = 120f;

    [Tooltip("회전 애니메이션의 최대 가속 각속도")]
    [SerializeField, Min(1f)]
    private float fastTurnSpeed = 900f;

    [Tooltip("회전 속도 변화에 대한 반응 시간")]
    [SerializeField, Min(0.001f)]
    private float turnSpeedResponse = 0.04f;

    [Tooltip("턴 애니메이션에 의한 최대 추가 정렬 속도")]
    [SerializeField, Min(1f)]
    private float maximumTurnAlignSpeed = 720f;

    [Header("Turn Rotation Curve")]

    [Tooltip("발 디딤 진행률에 따른 하체의 누적 회전 비율")]
    [SerializeField]
    private AnimationCurve turnRotationCurve =
        new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.5f, 0.5f, 0f, 0f),
            new Keyframe(1f, 1f, 0f, 0f)
        );
    
    [Header("Spine Rotation Weights")]

    [SerializeField, Range(0f, 1f)]
    private float spineWeight = 0.3f;

    [SerializeField, Range(0f, 1f)]
    private float chestWeight = 0.35f;

    [SerializeField, Range(0f, 1f)]
    private float upperChestWeight = 0.35f;

    [Header("Debug")]
    [SerializeField] private bool drawAimGizmos = true;

    private Character _character;
    private Transform _root;

    private Quaternion _pivotRestRotation;

    private Quaternion _animatedSpineRotation;
    private Quaternion _animatedChestRotation;
    private Quaternion _animatedUpperChestRotation;

    private float _previousRootYaw;
    private float _aimOffset;
    private const int TurnNone = 0;
    private const int TurnLeft = -1;
    private const int TurnRight = 1;

    private int _turnDirection;
    private float _turnProgress;
    private float _currentTurnDuration;
    private float _filteredYawSpeed;
    private float _turnRotationProgress;
    public float CurrentTurnDuration => _currentTurnDuration;
    public float CurrentYawSpeed => Mathf.Abs(_filteredYawSpeed);

    public bool IsTurningInPlace => _turnDirection != TurnNone;

    public int TurnDirection => _turnDirection;

    public float TurnProgress => _turnProgress;    
    private float _normalizedSpineWeight;
    private float _normalizedChestWeight;
    private float _normalizedUpperChestWeight;

    private bool _configured;
    private bool _poseApplied;
    private bool _applyAimOffset;

    public float CurrentAimOffset => _aimOffset;

    public float LowerBodyYaw => lowerBodyPivot != null ? lowerBodyPivot.eulerAngles.y : 0f;

    private void Awake()
    {
        _root = transform;

        TryGetComponent(out _character);

        _configured =
            _character != null &&
            characterAnimator != null &&
            characterAnimator.runtimeAnimatorController != null &&
            lowerBodyPivot != null &&
            spine != null &&
            chest != null &&
            upperChest != null &&
            lowerBodyPivot.parent == _root &&
            spine.IsChildOf(lowerBodyPivot) &&
            chest.IsChildOf(spine) &&
            upperChest.IsChildOf(chest);

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }

        _pivotRestRotation = lowerBodyPivot.localRotation;

        CacheRotationWeights();
    }

    private void OnEnable()
    {
        if (!_configured)
            return;

        _previousRootYaw = _root.eulerAngles.y;

        _aimOffset = 0f;
        _filteredYawSpeed = 0f;

        _poseApplied = false;
        _applyAimOffset = false;

        CancelTurn();

        lowerBodyPivot.localRotation = _pivotRestRotation;
    }

    private void Update()
    {
        RestoreAnimatedPose();

        _applyAimOffset = false;

        if (!_configured)
            return;

        if (_character == null ||
            characterAnimator == null ||
            lowerBodyPivot == null ||
            spine == null ||
            chest == null ||
            upperChest == null)
        {
            enabled = false;
            return;
        }

        float rootYaw = _root.eulerAngles.y;

        if (!_character.isActiveAndEnabled || !characterAnimator.isActiveAndEnabled)
        {
            ResetOffset(rootYaw);
            return;
        }

        float deltaTime = Time.deltaTime;

        if (deltaTime <= Epsilon)
        {
            _applyAimOffset = true;
            return;
        }

        // 이번 프레임의 캐릭터 회전량
        float yawDelta = Mathf.DeltaAngle(_previousRootYaw, rootYaw);
        _previousRootYaw = rootYaw;

        UpdateYawSpeed(yawDelta, deltaTime);
        // 상체와 하체의 회전 차이 누적
        _aimOffset += yawDelta;

        bool isMoving = _character.MoveDirection.sqrMagnitude > Epsilon;

        // 1순위 : 달리기 및 구르기
        if (_character.IsRunning || _character.IsDodging)
        {
            CancelTurn();

            _aimOffset = Mathf.MoveTowards(_aimOffset, 0f, runningAlignSpeed * deltaTime);
        }
        // 2순위 : 일반 이동
        else if (isMoving)
        {
            CancelTurn();

            _aimOffset = Mathf.MoveTowards(_aimOffset, 0f, movingAlignSpeed * deltaTime);
        }
        // 3순위 : 제자리 회전
        else
        {
            UpdateTurnInPlace(yawDelta, deltaTime);
        }

        // 과도한 허리 회전 방지
        _aimOffset = Mathf.Clamp(_aimOffset, -maximumAimOffset, maximumAimOffset);

        ApplyLowerBodyRotation();

        _applyAimOffset = true;
    }
    private void UpdateYawSpeed(float yawDelta, float deltaTime)
    {
        if (deltaTime <= Epsilon)
            return;

        // 현재 초당 회전 각도
        float angularSpeed = yawDelta / deltaTime;

        // 프레임 변화에 대응하는 지수 보간
        float response = Mathf.Max(Epsilon, turnSpeedResponse);

        float blend = 1f - Mathf.Exp(-deltaTime / response);

        _filteredYawSpeed = Mathf.Lerp(_filteredYawSpeed, angularSpeed, blend);
    }
    private void UpdateTurnInPlace(float yawDelta, float deltaTime)
    {
        // 진행 중인 턴이 있는 경우
        if (IsTurningInPlace)
        {
            // 조준 방향이 기존 회전 방향과 반대로 변경됨
            if (_aimOffset * _turnDirection < 0f)
            {
                CancelTurn();
            }
            // 현재 디딤 동작 완료
            else if (_turnProgress >= 1f)
            {
                bool isContinuousTurn = yawDelta * _turnDirection >= continuousTurnSpeed * deltaTime;

                if (isContinuousTurn)
                {
                    // 다음 디딤 동작 시작
                    BeginTurnCycle();
                }
                else
                {
                    CancelTurn();
                }
            }
        }

        // 새로운 턴 시작 여부 확인
        if (!IsTurningInPlace)
        {
            float startAngle = Mathf.Min(turnStartAngle, maximumAimOffset);

            if (Mathf.Abs(_aimOffset) < startAngle)
                return;

            StartTurn();
        }
        UpdateTurnProgress(deltaTime);
    }
    private void StartTurn()
    {
        _turnDirection = _aimOffset > 0f ? TurnRight : TurnLeft;
        BeginTurnCycle();
    }
    
    private void BeginTurnCycle()
    {
        // 애니메이션 진행률 초기화
        _turnProgress = 0f;

        // 하체 회전 곡선 진행률 초기화
        _turnRotationProgress = 0f;

        // 현재 회전 속도에 따른 턴 시간 결정
        _currentTurnDuration = CalculateTurnDuration();
    }

    private void ApplyLowerBodyRotation()
    {
        // 부모 Character의 회전을 하체에서 상쇄
        lowerBodyPivot.localRotation = Quaternion.AngleAxis(-_aimOffset, Vector3.up) * _pivotRestRotation;
    }
    private void UpdateTurnProgress(float deltaTime)
    {
        // 현재 회전 속도에 필요한 턴 시간
        float targetDuration = CalculateTurnDuration();

        // 진행 중인 동작은 가속만 허용
        _currentTurnDuration = Mathf.Min(_currentTurnDuration, targetDuration);

        float duration = Mathf.Max(Epsilon, _currentTurnDuration);

        // 애니메이션 진행률 계산
        float progressDelta = deltaTime / duration;

        float nextProgress = Mathf.Min(1f, _turnProgress + progressDelta);

        // 회전 곡선의 현재 위치 계산
        float nextRotationProgress = EvaluateTurnRotation(nextProgress);

        // 곡선이 역방향으로 진행되지 않도록 보호
        nextRotationProgress = Mathf.Max(_turnRotationProgress, nextRotationProgress);

        // 남은 회전 곡선 진행률
        float remainingRotation = 1f - _turnRotationProgress;

        float alignRatio;

        if (remainingRotation <= Epsilon)
        {
            alignRatio = 1f;
        }
        else
        {
            float rotationDelta = nextRotationProgress - _turnRotationProgress;

            alignRatio = Mathf.Clamp01( rotationDelta / remainingRotation);
        }

        // 이번 프레임에 정렬할 각도
        float alignAngle = Mathf.Abs(_aimOffset) * alignRatio;

        // 마지막 프레임에 과도한 각도 변화 방지
        float maximumAlignAngle = maximumTurnAlignSpeed * deltaTime;

        alignAngle = Mathf.Min(alignAngle, maximumAlignAngle);

        // 하체를 조준 방향으로 정렬
        _aimOffset = Mathf.MoveTowards(_aimOffset, 0f, alignAngle);

        // 진행률 저장
        _turnProgress = nextProgress;
        _turnRotationProgress = nextRotationProgress;
    }
    private float EvaluateTurnRotation(float progress)
    {
        if (progress >= 1f)
            return 1f;

        if (turnRotationCurve == null ||
            turnRotationCurve.length < 2)
        {
            return progress;
        }

        return Mathf.Clamp01(turnRotationCurve.Evaluate(progress));
    }
    private void CancelTurn()
    {
        _turnDirection = TurnNone;
        _turnProgress = 0f;
        _turnRotationProgress = 0f;
        _currentTurnDuration = 0f;
    }
    private void LateUpdate()
    {
        if (!_applyAimOffset ||
            Mathf.Abs(_aimOffset) <= Epsilon ||
            spine == null ||
            chest == null ||
            upperChest == null)
        {
            return;
        }

        // Animator가 계산한 원래 자세 저장
        _animatedSpineRotation = spine.localRotation;

        _animatedChestRotation = chest.localRotation;

        _animatedUpperChestRotation = upperChest.localRotation;

        // 기존 애니메이션에 조준 회전 추가
        ApplyBoneRotation(spine, _aimOffset * _normalizedSpineWeight);
        ApplyBoneRotation(chest, _aimOffset * _normalizedChestWeight);
        ApplyBoneRotation(upperChest, _aimOffset * _normalizedUpperChestWeight);
        _poseApplied = true;
    }

    private static void ApplyBoneRotation(Transform bone, float angle)
    {
        if (Mathf.Abs(angle) <= Epsilon)
            return;

        bone.rotation = Quaternion.AngleAxis(angle, Vector3.up) * bone.rotation;
    }

    private void RestoreAnimatedPose()
    {
        if (!_poseApplied)
            return;

        if (spine != null)
            spine.localRotation = _animatedSpineRotation;

        if (chest != null)
            chest.localRotation = _animatedChestRotation;

        if (upperChest != null)
        {
            upperChest.localRotation = _animatedUpperChestRotation;
        }

        _poseApplied = false;
    }

    private void ResetOffset(float rootYaw)
    {
        CancelTurn();

        _previousRootYaw = rootYaw;

        _aimOffset = 0f;
        _filteredYawSpeed = 0f;

        if (lowerBodyPivot != null)
        {
            lowerBodyPivot.localRotation = _pivotRestRotation;
        }
    }

    private void CacheRotationWeights()
    {
        float totalWeight =
            spineWeight +
            chestWeight +
            upperChestWeight;

        if (totalWeight <= Epsilon)
        {
            _normalizedSpineWeight = 1f;
            _normalizedChestWeight = 0f;
            _normalizedUpperChestWeight = 0f;

            return;
        }

        float inverseWeight = 1f / totalWeight;

        _normalizedSpineWeight = spineWeight * inverseWeight;

        _normalizedChestWeight = chestWeight * inverseWeight;

        _normalizedUpperChestWeight = upperChestWeight * inverseWeight;
    }
    private float CalculateTurnDuration()
    {
        // 현재 턴과 같은 방향의 회전 속도만 반영
        float angularSpeed = Mathf.Max(0f, _filteredYawSpeed * _turnDirection);

        float maximumSpeed = Mathf.Max(slowTurnSpeed + Epsilon, fastTurnSpeed);

        // 회전 속도를 0~1 범위로 변환
        float speedRatio = Mathf.InverseLerp(slowTurnSpeed, maximumSpeed, angularSpeed);

        float normalDuration = Mathf.Max(Epsilon, turnDuration);

        float fastestDuration = Mathf.Clamp(minimumTurnDuration, Epsilon, normalDuration);

        // 빠르게 돌수록 턴 시간이 짧아짐
        return Mathf.Lerp(normalDuration, fastestDuration, speedRatio);
    }
    private void OnDisable()
    {
        CancelTurn();

        RestoreAnimatedPose();

        _applyAimOffset = false;

        if (_configured && lowerBodyPivot != null)
        {
            lowerBodyPivot.localRotation = _pivotRestRotation;
        }

        _aimOffset = 0f;
    }

#if UNITY_EDITOR

    private void OnValidate()
    {
        CacheRotationWeights();
    }

    private void OnDrawGizmos()
    {
        if (!drawAimGizmos ||
            lowerBodyPivot == null ||
            !Application.isPlaying)
        {
            return;
        }

        const float DirectionLength = 2f;
        const float GizmoHeight = 0.1f;

        Vector3 origin = transform.position + Vector3.up * GizmoHeight;

        // 초록색 : 캐릭터 조준 방향
        Gizmos.color = Color.green;

        Gizmos.DrawRay(origin, transform.forward * DirectionLength);

        // 파란색 : 하체 방향
        Gizmos.color = Color.blue;

        Gizmos.DrawRay(origin, lowerBodyPivot.forward * DirectionLength);
    }

#endif

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "PlayerAimOffset 설정을 확인하세요.\n" +
            "Character Animator, LowerBodyPivot,\n" +
            "Spine, Chest, UpperChest가 필요합니다.",
            this);
    }
}