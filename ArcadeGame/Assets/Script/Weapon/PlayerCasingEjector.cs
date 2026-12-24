using UnityEngine;

[DefaultExecutionOrder(350)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerWeapon))]
public sealed class PlayerCasingEjector : MonoBehaviour
{
    private const string CasingPoolKey = "Casing";

    [Header("References")]
    [SerializeField] private Transform casingEjectPoint;

    [Header("Debug")]
    [SerializeField] private bool drawDebugGizmos = true;

    private PlayerWeapon _weapon;
    private ObjectPoolManager _pool;

    private int _pendingEjectionCount;

    private void Awake()
    {
        if (!TryGetComponent(out _weapon) ||
            casingEjectPoint == null)
        {
            ReportConfigurationError();

            enabled = false;
            return;
        }
    }

    private void Start()
    {
        _pool = ObjectPoolManager.instance;
    }

    private void OnEnable()
    {
        if (_weapon != null)
            _weapon.SpentCaseEjected += HandleSpentCaseEjected;
    }

    private void OnDisable()
    {
        if (!ReferenceEquals(_weapon, null))
            _weapon.SpentCaseEjected -= HandleSpentCaseEjected;

        _pendingEjectionCount = 0;
    }

    private void HandleSpentCaseEjected()
    {
        // 최종 애니메이션 적용 이후 배출하도록 예약
        _pendingEjectionCount++;
    }

    private void LateUpdate()
    {
        // 배출할 탄피가 없으면 즉시 종료
        if (_pendingEjectionCount <= 0)
            return;

        int count = _pendingEjectionCount;

        _pendingEjectionCount = 0;

        if (_pool == null ||
            !_pool.IsReady ||
            casingEjectPoint == null)
        {
            return;
        }

        // 최종 자세가 적용된 배출구 정보
        Vector3 position = casingEjectPoint.position;
        Quaternion rotation = casingEjectPoint.rotation;

        Vector3 direction = rotation * Vector3.forward;

        for (int i = 0; i < count; i++)
        {
            EjectCasing(position, rotation, direction);
        }
    }

    private void EjectCasing(Vector3 position, Quaternion rotation, Vector3 direction)
    {
        Casing casing = _pool.GetCasing(CasingPoolKey);

        if (casing == null)
            return;

        casing.transform.SetPositionAndRotation(position, rotation);

        casing.Eject(direction);
    }

#if UNITY_EDITOR

    private void OnDrawGizmos()
    {
        if (!drawDebugGizmos || casingEjectPoint == null)
            return;

        const float PointRadius = 0.025f;
        const float DirectionLength = 0.3f;

        Gizmos.color = Color.yellow;

        Gizmos.DrawSphere(
            casingEjectPoint.position,
            PointRadius);

        Gizmos.color = Color.green;

        Gizmos.DrawRay(
            casingEjectPoint.position,
            casingEjectPoint.forward * DirectionLength);
    }

#endif

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "PlayerCasingEjector의 PlayerWeapon 및 " +
            "Casing Eject Point 설정을 확인하세요.",
            this);
    }
}