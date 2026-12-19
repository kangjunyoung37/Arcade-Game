using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerAimController : MonoBehaviour
{
    [Header("Aim References")]
    [SerializeField] private Transform aimReference;

    [Header("Aim Settings")]
    [Tooltip("카메라에서 조준 평면까지 허용하는 최대 거리")]
    [SerializeField, Min(1f)]
    private float maxAimDistance = 200f;

    [Header("Rotation Compensation")]
    [Tooltip("캐릭터 중심에 마우스가 너무 가까울 때 회전을 방지하는 거리")]
    [SerializeField, Min(0.01f)]
    private float aimDeadZone = 0.15f;

    [Tooltip("총구보다 가까운 지점을 조준할 때 사용할 추가 여유 거리")]
    [SerializeField, Min(0.01f)]
    private float muzzleSafetyMargin = 0.2f;

    [Header("Debug")]
    [SerializeField] private bool drawAimGizmos = true;

    [SerializeField, Min(0.01f)]
    private float gizmoRadius = 0.08f;

    private Camera _gameplayCamera;
    private Transform _root;

    private bool _configured;

    public Vector3 AimPoint { get; private set; }

    public bool HasValidAimPoint { get; private set; }

    public bool IsInAimDeadZone
    {
        get
        {
            if (!HasValidAimPoint || _root == null)
                return false;

            Vector3 offset = AimPoint - _root.position;
            offset.y = 0f;

            return offset.sqrMagnitude <=
                aimDeadZone * aimDeadZone;
        }
    }

    private void Awake()
    {
        _root = transform;

        _configured =
            aimReference != null &&
            aimReference.parent == _root;

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
        }
    }

    public void BindCamera(Camera gameplayCamera)
    {
        _gameplayCamera = gameplayCamera;
        HasValidAimPoint = false;
    }

    public bool UpdateAimPoint(Vector3 screenPosition)
    {
        HasValidAimPoint = false;

        if (!_configured ||
            !isActiveAndEnabled ||
            _gameplayCamera == null ||
            aimReference == null)
        {
            return false;
        }

        // 마우스 화면 좌표를 월드 공간 Ray로 변환
        Ray aimRay = _gameplayCamera.ScreenPointToRay(screenPosition);

        // 기준 총구 높이에 수평 조준 평면 생성
        Plane aimPlane = new Plane(Vector3.up, aimReference.position);

        // Ray와 평면의 교차 지점 계산
        if (!aimPlane.Raycast(aimRay, out float distance))
            return false;

        if (distance > maxAimDistance)
            return false;

        AimPoint = aimRay.GetPoint(distance);

        HasValidAimPoint = true;

        return true;
    }

    public bool TryGetAimDirections(out Vector3 toAimPoint, out Vector3 facingDirection)
    {
        toAimPoint = Vector3.zero;
        facingDirection = Vector3.zero;

        if (!_configured ||
            !isActiveAndEnabled ||
            !HasValidAimPoint ||
            aimReference == null)
        {
            return false;
        }

        // 캐릭터 중심에서 마우스 조준 지점까지의 수평 벡터
        toAimPoint = AimPoint - _root.position;
        toAimPoint.y = 0f;

        float distanceSqr = toAimPoint.sqrMagnitude;

        // 캐릭터 중심에 너무 가까우면 기존 회전 유지
        if (distanceSqr <= aimDeadZone * aimDeadZone)
            return false;

        float distance = Mathf.Sqrt(distanceSqr);

        // 캐릭터 중심에서 고정 총구 기준점까지의 벡터
        Vector3 muzzleOffset = aimReference.position - _root.position;

        muzzleOffset.y = 0f;

        // 총구의 좌우 오프셋
        float lateralOffset = Vector3.Dot(muzzleOffset, _root.right);

        // 총구보다 가까운 지점에서 과도한 회전 보정 방지
        float minimumDistance = muzzleOffset.magnitude + muzzleSafetyMargin;

        float calculationDistance = Mathf.Max(distance, minimumDistance);

        // 총구의 좌우 위치를 고려한 회전 보정 각도
        float offsetRatio = Mathf.Clamp(lateralOffset / calculationDistance, -1f, 1f);

        float correctionAngle = -Mathf.Asin(offsetRatio) * Mathf.Rad2Deg;

        // 캐릭터가 실제로 바라봐야 하는 방향
        facingDirection =  Quaternion.AngleAxis(correctionAngle, Vector3.up) * (toAimPoint / distance);

        return true;
    }
    private void OnDisable()
    {
        HasValidAimPoint = false;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!drawAimGizmos || aimReference == null)
            return;

        // 노란색 : 고정 조준 기준점
        Gizmos.color = Color.yellow;

        Gizmos.DrawSphere(aimReference.position, gizmoRadius);

        if (!Application.isPlaying || !HasValidAimPoint)
            return;

        // 빨간색 : 마우스가 가리키는 월드 좌표
        Gizmos.color = Color.red;

        Gizmos.DrawSphere(AimPoint, gizmoRadius);

        // 초록색 : 조준 기준점 → 목표 위치
        Gizmos.color = Color.green;

        Gizmos.DrawLine(aimReference.position, AimPoint);

        // 파란색 : 캐릭터 정면
        Gizmos.color = Color.blue;

        Gizmos.DrawRay(transform.position, transform.forward * 2f);
        // 청록색 : 고정 총구 기준점에서 캐릭터 정면으로 향하는 선
        Vector3 referencePosition = aimReference.position;

        float aimDistance = Vector3.Distance(
            referencePosition,
            AimPoint);

        Gizmos.color = Color.cyan;

        Gizmos.DrawRay(referencePosition, transform.forward * aimDistance);
    }

    [Header("Editor Calibration")]
    [SerializeField] private Transform calibrationMuzzle;

    [ContextMenu("Calibration/Print Muzzle Local Position")]
    private void PrintMuzzleLocalPosition()
    {
        if (calibrationMuzzle == null)
            return;

        Vector3 localPosition =
            transform.InverseTransformPoint(
                calibrationMuzzle.position);

        Debug.Log(
            $"AimReference Local Position : {localPosition:F4}",
            this);
    }

#endif

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "PlayerAimController 설정을 확인하세요. " +
            "AimReference는 Character의 직계 자식이어야 합니다.",
            this);
    }
}