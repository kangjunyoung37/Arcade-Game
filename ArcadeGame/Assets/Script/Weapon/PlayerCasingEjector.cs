using UnityEngine;

[DefaultExecutionOrder(350)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerWeapon))]
public sealed class PlayerCasingEjector : MonoBehaviour
{

    [Header("References")]
    [SerializeField] private Transform casingEjectPoint;

    [Header("Debug")]
    [SerializeField] private bool drawDebugGizmos = true;

    private PlayerWeapon _weapon;
    private ObjectPoolManager _pool;

    private int _pendingEjectionCount;
    private string _pendingCasingPoolKey;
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
        _pendingCasingPoolKey = null;
    }

    private void HandleSpentCaseEjected()
    {
        if (_weapon == null)
            return;

        WeaponData data = _weapon.Data;

        if (data == null || data.caliber == null)
            return;

        _pendingCasingPoolKey = data.caliber.CasingPoolKey;

        _pendingEjectionCount++;
    }

    private void LateUpdate()
    {
        if (_pendingEjectionCount <= 0)
            return;

        int count = _pendingEjectionCount;
        string poolKey = _pendingCasingPoolKey;

        _pendingEjectionCount = 0;
        _pendingCasingPoolKey = null;

        if (_pool == null || !_pool.IsReady || casingEjectPoint == null || string.IsNullOrEmpty(poolKey))
            return;

        Vector3 position = casingEjectPoint.position;
        Quaternion rotation = casingEjectPoint.rotation;

        Vector3 direction = rotation * Vector3.forward;

        for (int i = 0; i < count; i++)
        {
            EjectCasing(poolKey, position, rotation, direction);
        }
    }

    private void EjectCasing(string poolKey, Vector3 position, Quaternion rotation, Vector3 direction)
    {
        Casing casing = _pool.GetCasing(poolKey);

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