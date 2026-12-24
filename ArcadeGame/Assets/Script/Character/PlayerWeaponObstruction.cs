using UnityEngine;

[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
public sealed class PlayerWeaponObstruction : MonoBehaviour
{
    private const float Epsilon = 0.0001f;

    [Header("References")]

    [Tooltip("캐릭터 몸통의 충돌 검사 시작점")]
    [SerializeField] private Transform shotOrigin;

    [Tooltip("기본 조준 자세의 고정 총구 위치")]
    [SerializeField] private Transform aimReference;

    [Header("Obstacle Detection")]

    [Tooltip("총기 자세에 영향을 주는 장애물 레이어")]
    [SerializeField] private LayerMask obstacleMask;

    [Tooltip("총기의 충돌 검사 반경")]
    [SerializeField, Min(0.01f)] private float detectionRadius = 0.08f;

    [Tooltip("기본 총구 위치에서 추가로 검사할 거리")]
    [SerializeField, Min(0.01f)] private float detectionDistance = 0.5f;

    [Header("Pose Blending")]

    [Tooltip("장애물에 접근할 때 자세 변경 속도")]
    [SerializeField, Min(0.01f)] private float obstructionSpeed = 12f;

    [Tooltip("장애물에서 벗어날 때 자세 복귀 속도")]
    [SerializeField, Min(0.01f)] private float recoverySpeed = 8f;

    [Header("Debug")]

    [SerializeField] private bool drawDebugGizmos = true;

    [SerializeField, Range(0f, 1f)] private float currentWeight;

    [SerializeField, Range(0f, 1f)] private float targetWeight;

    private PlayerWeapon _weapon;
    private Vector3 _castOrigin;
    private Vector3 _castDirection;
    private Vector3 _hitPoint;
    private Vector3 _defaultAimPosition;
    private float _castDistance;
    private float _weaponLength;
    private float _hitDistance;

    private bool _configured;
    private bool _hasHit;

    public float CurrentWeight => currentWeight;

    public float TargetWeight => targetWeight;

    public bool HasObstacle => _hasHit;

    public bool IsObstructed => currentWeight > Epsilon;

    public float WeaponLength => _weaponLength;

    private void Awake()
    {
        TryGetComponent(out _weapon);

        _configured =
            _weapon != null &&
            shotOrigin != null &&
            aimReference != null &&
            shotOrigin != aimReference &&
            aimReference.parent == transform &&
            obstacleMask.value != 0;

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }

        // 기존 프리팹의 기본 조준 위치 저장
        _defaultAimPosition = aimReference.localPosition;

        // 현재 장착 무기의 설정 적용
        ApplyWeaponProfile(_weapon.Data);
    }
    
    public void ApplyWeaponProfile(WeaponData data)
    {
        if (!_configured || data == null || aimReference == null)
            return;
        

        // 무기별 기본 총구 위치 적용
        Vector3 muzzlePosition = data.readyMuzzleLocalPosition;

        // 아직 총구 좌표가 설정되지 않은 무기 처리
        if (muzzlePosition.sqrMagnitude <= Epsilon)
            muzzlePosition = _defaultAimPosition;

        aimReference.localPosition = muzzlePosition;

        // 무기별 장애물 감지 설정
        detectionDistance = data.obstructionDistance;

        detectionRadius = data.obstructionRadius;

        // 무기별 자세 전환 속도
        obstructionSpeed = data.obstructionSpeed;

        recoverySpeed = data.obstructionRecoverySpeed;

        // 이전 무기의 감지 결과 초기화
        currentWeight = 0f;
        targetWeight = 0f;

        _hasHit = false;
        _hitDistance = 0f;
        _castDistance = 0f;

        // 현재 무기의 유효 길이 계산
        _weaponLength = Vector3.Distance(shotOrigin.position, aimReference.position);
    }
    private void Update()
    {
        if (!_configured)
            return;

        if (shotOrigin == null || aimReference == null)
        {
            enabled = false;
            return;
        }

        float deltaTime = Time.deltaTime;

        if (deltaTime <= Epsilon)
            return;

        DetectObstacle();

        UpdateObstructionWeight(deltaTime);
    }

    private void DetectObstacle()
    {
        _castOrigin = shotOrigin.position;

        Vector3 weaponPath = aimReference.position - _castOrigin;

        float lengthSqr = weaponPath.sqrMagnitude;

        if (lengthSqr <= Epsilon)
        {
            _hasHit = false;
            targetWeight = 0f;
            _castDistance = 0f;
            return;
        }

        _weaponLength = Mathf.Sqrt(lengthSqr);

        _castDirection = weaponPath / _weaponLength;

        _castDistance = _weaponLength + detectionDistance;

        // 검사 시작 지점 자체가 장애물과 겹친 경우
        if (Physics.CheckSphere(_castOrigin, detectionRadius, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            _hasHit = true;
            _hitDistance = 0f;
            _hitPoint = _castOrigin;

            targetWeight = 1f;
            return;
        }

        // 기본 자세의 총구 방향으로 장애물 검사
        _hasHit = Physics.SphereCast(_castOrigin, detectionRadius, _castDirection, out RaycastHit hit, _castDistance, obstacleMask, QueryTriggerInteraction.Ignore);

        if (!_hasHit)
        {
            targetWeight = 0f;
            _hitDistance = _castDistance;

            return;
        }

        _hitPoint = hit.point;
        _hitDistance = hit.distance;

        // 총기 유효 길이에서 남은 여유 거리
        float clearance = _hitDistance - _weaponLength;

        // 장애물 근접도를 0~1 사이로 변환
        targetWeight = 1f - Mathf.Clamp01(clearance / detectionDistance);
    }

    private void UpdateObstructionWeight(float deltaTime)
    {
        float speed = targetWeight > currentWeight ? obstructionSpeed : recoverySpeed;

        currentWeight = Mathf.MoveTowards(currentWeight, targetWeight, speed * deltaTime);
    }

    private void OnDisable()
    {
        currentWeight = 0f;
        targetWeight = 0f;

        _hasHit = false;
        _hitDistance = 0f;
        _castDistance = 0f;
    }

#if UNITY_EDITOR

    private void OnDrawGizmos()
    {
        if (!drawDebugGizmos ||
            shotOrigin == null ||
            aimReference == null)
        {
            return;
        }

        Vector3 origin = shotOrigin.position;

        Vector3 path =
            aimReference.position - origin;

        if (path.sqrMagnitude <= Epsilon)
            return;

        Vector3 direction = path.normalized;

        Vector3 endPosition =
            aimReference.position +
            direction * detectionDistance;

        // 파란색 : 충돌 검사 시작점
        Gizmos.color = Color.blue;

        Gizmos.DrawWireSphere(
            origin,
            detectionRadius);

        // 노란색 : 기본 총구 위치
        Gizmos.color = Color.yellow;

        Gizmos.DrawWireSphere(
            aimReference.position,
            detectionRadius);

        // 감지 상태에 따른 색상
        Gizmos.color = _hasHit
            ? Color.red
            : Color.green;

        Gizmos.DrawLine(origin, endPosition);

        Gizmos.DrawWireSphere(
            endPosition,
            detectionRadius);

        if (!Application.isPlaying || !_hasHit)
            return;

        // 충돌 순간 구체 중심 위치
        Vector3 sphereCenter =
            _castOrigin +
            _castDirection * _hitDistance;

        Gizmos.color = Color.red;

        Gizmos.DrawWireSphere(
            sphereCenter,
            detectionRadius);

        // 실제 충돌 지점
        Gizmos.color = Color.magenta;

        Gizmos.DrawSphere(
            _hitPoint,
            detectionRadius * 0.5f);
    }

#endif

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "PlayerWeaponObstruction 설정을 확인하세요.\n" +
            "ShotOrigin, AimReference, ObstacleMask가 필요합니다.",
            this);
    }
}