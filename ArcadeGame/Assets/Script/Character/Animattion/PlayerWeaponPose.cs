using UnityEngine;

[DefaultExecutionOrder(75)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Character))]
[RequireComponent(typeof(PlayerWeapon))]
[RequireComponent(typeof(PlayerWeaponObstruction))]
public sealed class PlayerWeaponPose : MonoBehaviour
{
    private const float Epsilon = 0.0001f;

    [Header("References")]

    [SerializeField] private Animator characterAnimator;

    [SerializeField] private Transform leftUpperArm;

    [SerializeField] private Transform rightUpperArm;

    [Tooltip("회전 방향 반전")]
    [SerializeField] private bool invertRotation;

    [Header("Pose Transition")]

    [Tooltip("달리기 및 재장전 자세 전환 속도")]
    [SerializeField, Min(0.01f)] private float poseTransitionSpeed = 10f;

    [Header("Debug")]

    [SerializeField] private bool drawDebugGizmos = true;

    [SerializeField, Range(0f, 1f)] private float appliedWeight;

    [SerializeField] private float appliedAngle;

    private Character _character;
    private PlayerWeapon _weapon;
    private PlayerWeaponObstruction _obstruction;

    private Quaternion _animatedLeftRotation;
    private Quaternion _animatedRightRotation;

    private float _poseAvailability;

    private bool _configured;
    private bool _poseApplied;

    public float AppliedWeight => appliedWeight;

    public float AppliedAngle => appliedAngle;

    public bool IsLowered => appliedWeight > Epsilon;

    private void Awake()
    {
        TryGetComponent(out _character);
        TryGetComponent(out _weapon);
        TryGetComponent(out _obstruction);

        _configured =
            _character != null &&
            _weapon != null &&
            _obstruction != null &&
            characterAnimator != null &&
            characterAnimator.runtimeAnimatorController != null &&
            leftUpperArm != null &&
            rightUpperArm != null &&
            leftUpperArm != rightUpperArm &&
            leftUpperArm.IsChildOf(characterAnimator.transform) &&
            rightUpperArm.IsChildOf(characterAnimator.transform);

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
        }
    }

    private void OnEnable()
    {
        _poseAvailability = 1f;

        appliedWeight = 0f;
        appliedAngle = 0f;

        _poseApplied = false;
    }

    private void Update()
    {
        // 이전 프레임에 추가한 양팔 회전 제거
        RestoreAnimatedPose();

        if (!_configured)
            return;

        if (_character == null ||
            _weapon == null ||
            _obstruction == null ||
            characterAnimator == null ||
            leftUpperArm == null ||
            rightUpperArm == null)
        {
            enabled = false;
            return;
        }

        UpdatePoseWeight(Time.deltaTime);
    }

    private void UpdatePoseWeight(float deltaTime)
    {
        bool canApplyPose =
            _character.isActiveAndEnabled &&
            _weapon.isActiveAndEnabled &&
            _obstruction.isActiveAndEnabled &&
            characterAnimator.isActiveAndEnabled &&
            !_character.IsRunning &&
            !_character.IsDodging &&
            !_weapon.IsReloading;

        // 재장전 및 달리기 상태와 부드럽게 전환
        float targetAvailability = canApplyPose ? 1f : 0f;

        _poseAvailability = Mathf.MoveTowards(_poseAvailability, targetAvailability, poseTransitionSpeed * deltaTime);

        // 장애물 접근 정도
        float obstructionWeight = Mathf.Clamp01(_obstruction.CurrentWeight);

        // 자세 진입 및 복귀를 부드럽게 처리
        float smoothWeight = Mathf.SmoothStep(0f, 1f, obstructionWeight);

        appliedWeight = smoothWeight * _poseAvailability;

        // 현재 장착한 무기의 설정
        WeaponData data = _weapon.Data;

        float maximumAngle = data != null ? data.maximumLowerAngle: 0f;

        // 무기별 최대 하강 각도 적용
        appliedAngle = maximumAngle * appliedWeight;

        if (invertRotation)
            appliedAngle = -appliedAngle;

        if (invertRotation)
            appliedAngle = -appliedAngle;
    }

    private void LateUpdate()
    {
        if (!_configured ||
            characterAnimator == null ||
            !characterAnimator.isActiveAndEnabled ||
            leftUpperArm == null ||
            rightUpperArm == null ||
            appliedWeight <= Epsilon)
        {
            return;
        }

        ApplyLowReadyPose();
    }
    private bool TryGetLoweringRotation(out Quaternion rotation)
    {
        rotation = Quaternion.identity;

        if (!_configured ||
            !isActiveAndEnabled ||
            characterAnimator == null ||
            !characterAnimator.isActiveAndEnabled ||
            leftUpperArm == null ||
            rightUpperArm == null ||
            appliedWeight <= Epsilon ||
            Mathf.Abs(appliedAngle) <= Epsilon)
        {
            return false;
        }

        // 양쪽 위팔을 연결하는 회전축
        Vector3 rotationAxis = rightUpperArm.position - leftUpperArm.position;

        float axisLengthSqr = rotationAxis.sqrMagnitude;

        if (axisLengthSqr <= Epsilon)
            return false;

        rotationAxis /= Mathf.Sqrt(axisLengthSqr);

        // 현재 장애물 접근 정도에 따른 회전
        rotation = Quaternion.AngleAxis(appliedAngle, rotationAxis);

        return true;
    }
    private void ApplyLowReadyPose()
    {
        if (!TryGetLoweringRotation(out Quaternion offsetRotation))
            return;

        // Animator가 계산한 원래 자세 저장
        _animatedLeftRotation = leftUpperArm.localRotation;
        _animatedRightRotation = rightUpperArm.localRotation;

        // 양팔에 동일한 회전 적용
        leftUpperArm.rotation = offsetRotation * leftUpperArm.rotation;

        rightUpperArm.rotation = offsetRotation * rightUpperArm.rotation;

        _poseApplied = true;
    }
    public void AdjustShotPose(Transform muzzle, ref Vector3 shotPosition, ref Vector3 shotDirection)
    {
        if (muzzle == null)
            return;

        if (!TryGetLoweringRotation(out Quaternion offsetRotation))
            return;

        // 이미 팔 회전이 적용된 경우 중복 회전 방지
        if (_poseApplied)
        {
            shotPosition = muzzle.position;

            shotDirection = Vector3.Slerp(offsetRotation * shotDirection, muzzle.forward, appliedWeight).normalized;

            return;
        }

        // 오른쪽 위팔을 회전 중심으로 사용
        Vector3 pivot = rightUpperArm.position;

        // 회전 중심에서 총구까지의 상대 위치
        Vector3 muzzleOffset = muzzle.position - pivot;

        // 총기를 내렸을 때의 총구 위치 계산
        shotPosition = pivot + offsetRotation * muzzleOffset;

        // 마우스 조준 방향과 총열 방향 혼합
        Vector3 baseDirection = Vector3.Slerp(shotDirection, muzzle.forward, appliedWeight);

        // 총기가 내려가는 회전 적용
        shotDirection = (offsetRotation * baseDirection).normalized;
    }
    private void RestoreAnimatedPose()
    {
        if (!_poseApplied)
            return;

        if (leftUpperArm != null)
        {
            leftUpperArm.localRotation = _animatedLeftRotation;
        }

        if (rightUpperArm != null)
        {
            rightUpperArm.localRotation = _animatedRightRotation;
        }

        _poseApplied = false;
    }

    private void OnDisable()
    {
        RestoreAnimatedPose();

        appliedWeight = 0f;
        appliedAngle = 0f;

        _poseAvailability = 0f;
    }

#if UNITY_EDITOR

    private void OnDrawGizmos()
    {
        if (!drawDebugGizmos ||
            leftUpperArm == null ||
            rightUpperArm == null)
        {
            return;
        }

        const float BoneRadius = 0.035f;

        Gizmos.color = Color.yellow;

        Gizmos.DrawSphere(
            leftUpperArm.position,
            BoneRadius);

        Gizmos.DrawSphere(
            rightUpperArm.position,
            BoneRadius);

        // 양팔 공통 회전축
        Gizmos.color = Color.cyan;

        Gizmos.DrawLine(
            leftUpperArm.position,
            rightUpperArm.position);
    }

#endif

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "PlayerWeaponPose 설정을 확인하세요.\n" +
            "Character Animator, Left Upper Arm, " +
            "Right Upper Arm이 필요합니다.",
            this);
    }
}