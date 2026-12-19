using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerWeapon : MonoBehaviour
{
    private const string BulletPoolKey = "Bullet";
    private const string CasingPoolKey = "Casing";
    private const float SpreadRecoveryDelayMultiplier = 1.5f;
    private const float MinimumMuzzlePathSqr = 0.0001f;

    [Header("Weapon")]
    [SerializeField] private WeaponData weaponData;
    [SerializeField] private Transform muzzle;
   
    [Header("Muzzle Obstruction")]
    [Tooltip("발사 전 충돌 검사를 시작할 가슴 중앙 위치")]
    [SerializeField] private Transform shotOrigin;

    [Tooltip("발사 시작점이 충돌체 내부에 있는지 검사하는 반경")]
    [SerializeField, Min(0.001f)] private float originCheckRadius = 0.02f;

    [Header("Shot Direction")]
    [Tooltip("총구 기준 캐릭터 정면으로 확보해야 하는 최소 발사 거리")]
    [SerializeField, Min(0.01f)]
    private float minimumForwardShotDistance = 0.1f;
    [Tooltip("근거리 정면 사격에서 마우스 조준으로 전환하는 거리")]
    [SerializeField, Min(0.01f)] private float closeRangeBlendDistance = 0.8f;
    #if UNITY_EDITOR
    [Header("Shot Debug")]
    [SerializeField] private bool drawShotDirection = true;

    [SerializeField, Min(0.1f)]
    private float debugShotDuration = 1f;
    #endif
    
    [Header("Casing")]
    [Tooltip("비워 두면 총구 위치에서 배출합니다.")]
    [SerializeField] private Transform casingEjectPoint;

    private ObjectPoolManager _pool;
    private WeaponData _trackedWeapon;
    private MagazineSlot _reloadSlot;
    private MagazineItemInstance _equippedMagazine;
    private AmmoChamber _chamber;
    private WeaponData _initializedWeapon;
    private MagazineItemInstance _publishedMagazine;
    private readonly MagazineReloadReservation _inventoryReload = new MagazineReloadReservation();
    private int _publishedMagazineCount;
    private int _publishedCapacity;
    private int _publishedChamberCount;
    private float _lastFireTime = float.NegativeInfinity;
    private float _reloadDuration;
    private float _remainingReloadTime;
    private bool _usesInventoryReload;
    private bool _hasPublishedState;
    private bool _publishedReloading;
    private bool _publishedEnabled;
    public WeaponData Data => weaponData;
    public float CurrentSpread { get; private set; }
    public float ReloadProgress => IsReloading && _reloadDuration > 0f ? Mathf.Clamp01(1f - _remainingReloadTime / _reloadDuration) : 0f;
    public float ReloadRemainingSeconds => IsReloading ? Mathf.Max(0f, _remainingReloadTime) :  0f; 
    public float ReloadElapsedSeconds => IsReloading? Mathf.Clamp( _reloadDuration - _remainingReloadTime, 0f, _reloadDuration) : 0f;
    public bool HasMagazine => _equippedMagazine != null;
    public int MagazineCount => _equippedMagazine != null ? _equippedMagazine.RoundCount : 0;
    // 장착된 탄창의 ID와 데이터를 확인할 때 사용합니다.
    public MagazineItemInstance EquippedMagazine => _equippedMagazine;  

    public int ChamberCount => _chamber != null && _chamber.HasLiveRound ? 1 : 0;

    public int TotalLoadedRounds => MagazineCount + ChamberCount;

    public bool IsReloading => _reloadSlot != null || _usesInventoryReload;
    public bool ReloadStartedWithEmptyChamber { get; private set; }

    //탄창이 바뀌었음을 입력 컨트롤러가 감지할 때 사용합니다.
    public uint MagazineRevision { get; private set; }

    private bool CanOperateAmmo => isActiveAndEnabled && weaponData != null && weaponData == _initializedWeapon && _chamber != null && weaponData.caliber == _chamber.Caliber && weaponData.actionType == WeaponActionType.SelfLoading && weaponData.reloadType == WeaponReloadType.MagazineSwap;

    // 발사 위치, 이번 발사에 사용한 탄퍼짐
    public event Action<Vector3, float> Fired;
    public event Action StateChanged;
    private void Awake()
    {
        SynchronizeWeaponData();
        if (weaponData == null || weaponData.caliber == null || weaponData.actionType != WeaponActionType.SelfLoading || weaponData.reloadType != WeaponReloadType.MagazineSwap)
        {
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogError("구경이 설정된 SelfLoading / MagazineSwap 무기가 필요합니다.", this);
        #endif
            enabled = false;
            return;
        }

        _initializedWeapon = weaponData;
        _chamber = new AmmoChamber(weaponData.caliber);
    }

    private void Start()
    {
        _pool = ObjectPoolManager.instance;
    }

    private void Update()
    {
        SynchronizeWeaponData();
        RecoverSpread();
    }
    private void LateUpdate()
    {
        PublishStateIfChanged();
    }
    
    private void PublishStateIfChanged()
    {
        int magazineCount = MagazineCount;
        int capacity = _equippedMagazine != null ? _equippedMagazine.Capacity : 0;

        int chamberCount = ChamberCount;
        bool reloading = IsReloading;
        bool weaponEnabled = isActiveAndEnabled;

        if (_hasPublishedState &&
            ReferenceEquals(_publishedMagazine, _equippedMagazine) &&
            _publishedMagazineCount == magazineCount &&
            _publishedCapacity == capacity &&
            _publishedChamberCount == chamberCount &&
            _publishedReloading == reloading &&
            _publishedEnabled == weaponEnabled)
        {
            return;
        }

        // 이벤트 호출 전에 비교용 상태를 저장합니다.
        _hasPublishedState = true;
        _publishedMagazine = _equippedMagazine;
        _publishedMagazineCount = magazineCount;
        _publishedCapacity = capacity;
        _publishedChamberCount = chamberCount;
        _publishedReloading = reloading;
        _publishedEnabled = weaponEnabled;

        StateChanged?.Invoke();
    }
    //무기 데이터가 변경되면 새 무기의 기본 탄퍼짐을 적용합니다.
    private void SynchronizeWeaponData()
    {
        if (_trackedWeapon == weaponData)
            return;
        _trackedWeapon = weaponData;
        CurrentSpread = weaponData != null ? Mathf.Max(0f, weaponData.baseSpread) : 0f;
    }

    //마지막 발사 이후 일정 시간이 지나면 탄퍼짐을 회복합니다.
    private void RecoverSpread()
    {
        if (weaponData == null || Time.deltaTime <= 0f)
            return;

        float recoveryDelay = weaponData.GetShotInterval(weaponData.fireMode) * SpreadRecoveryDelayMultiplier;

        if (Time.time < _lastFireTime + recoveryDelay)
            return;

        float baseSpread = Mathf.Max(0f, weaponData.baseSpread);
        float maximumSpread = Mathf.Max(baseSpread, weaponData.maxSpread);

        CurrentSpread = Mathf.MoveTowards( Mathf.Clamp(CurrentSpread, baseSpread, maximumSpread), baseSpread, Mathf.Max(0f, weaponData.recoveryRate) * Time.deltaTime);
    }

    private bool TryGetShotDirection(Vector3 shotPosition, Vector3 aimPoint, bool useForwardDirection, out Vector3 shotDirection)
    {
        Vector3 forward = transform.forward;

        shotDirection = forward;

        // 1. 캐릭터 중심에 마우스가 있는 경우
        if (useForwardDirection)
            return true;

        // 2. 캐릭터 중심에서 조준 지점까지의 방향
        Vector3 rootToTarget = aimPoint - transform.position;

        rootToTarget.y = 0f;

        // 캐릭터 뒤쪽을 향해 사격하는 것 방지
        float rootForwardDistance = Vector3.Dot(forward, rootToTarget);

        if (rootForwardDistance <= 0f)
            return false;

        // 3. 실제 총구에서 마우스까지의 방향
        Vector3 muzzleToTarget = aimPoint - shotPosition;

        float muzzleForwardDistance = Vector3.Dot(forward, muzzleToTarget);

        // 4. 총구보다 가까우면 정면 발사
        if (muzzleForwardDistance <= minimumForwardShotDistance)
            return true;

        // 5. 원래 마우스 조준 방향
        Vector3 targetDirection = muzzleToTarget.normalized;

        float fullAimDistance = minimumForwardShotDistance + closeRangeBlendDistance;

        // 6. 충분히 멀면 기존 조준 방향 사용
        if (muzzleForwardDistance >= fullAimDistance)
        {
            shotDirection = targetDirection;
            return true;
        }

        // 7. 근거리 보정 비율 계산
        float blend = Mathf.InverseLerp(minimumForwardShotDistance, fullAimDistance, muzzleForwardDistance);

        // 전환 시작과 끝을 부드럽게 처리
        blend = Mathf.SmoothStep(0f, 1f, blend);

        // 8. 정면 방향과 마우스 방향 혼합
        shotDirection = Vector3.Lerp(forward, targetDirection, blend).normalized;

        return true;
    }
    private bool TryGetMuzzleHit(Vector3 origin, Vector3 muzzlePosition, LayerMask hitMask, out RaycastHit hit)
    {
        hit = default;

        // 몸통에서 실제 총구까지의 벡터
        Vector3 path = muzzlePosition - origin;

        float distanceSqr = path.sqrMagnitude;

        if (distanceSqr <= MinimumMuzzlePathSqr)
            return false;

        float distance = Mathf.Sqrt(distanceSqr);

        Vector3 direction = path / distance;

        // 몸통부터 총구까지 가장 가까운 충돌체 검사
        return Physics.Raycast(origin, direction, out hit, distance, hitMask, QueryTriggerInteraction.Ignore);
    }

    // 실제 총알 한 발을 발사합니다.
    public bool TryFire(Vector3 aimPoint, bool useForwardDirection = false)
    {
        if (!CanOperateAmmo ||
            IsReloading ||
            Time.deltaTime <= 0f ||
            muzzle == null ||
            shotOrigin == null ||
            _pool == null ||
            !_pool.IsReady ||
            GameManager.Instance == null)
        {
            return false;
        }

        // 약실에 실탄이 있는지 확인
        if (!_chamber.TryPeekLoadedRound(out BulletData ammo))
            return false;

        // 탄약 호환성 검사
        if (!weaponData.IsAmmoCompatible(ammo) || ammo.speed <= 0f || ammo.projectilesPerRound != 1)
        {
            return false;
        }

        // 실제 총구 위치를 발사 위치로 사용
        Vector3 shotPosition = muzzle.position;

        // 실제 총구에서 조준 지점을 향하는 방향 계산
        if (!TryGetShotDirection(shotPosition, aimPoint, useForwardDirection, out Vector3 shotDirection))
        {
            return false;
        }

        // 오브젝트 풀에서 총알 가져오기
        Bullet bullet = _pool.GetBullet(BulletPoolKey);

        if (bullet == null)
            return false;
        Vector3 origin = shotOrigin.position;

        // 발사 시작점 자체가 벽 등에 겹쳐 있는 예외 상황
        if (Physics.CheckSphere(origin, originCheckRadius, bullet.hitMask, QueryTriggerInteraction.Ignore))
        {
            bullet.ReturnToPool();
            return false;
        }

        // 몸통부터 실제 총구까지 경로 검사
        bool hasMuzzleHit = TryGetMuzzleHit(origin, shotPosition, bullet.hitMask, out RaycastHit muzzleHit);
        
        // 발사 가능한 상태에서만 탄약 소비
        if (!_chamber.TryConsumeRound(out BulletData firedAmmo))
        {
            bullet.ReturnToPool();
            return false;
        }

        // 현재 탄퍼짐 계산
        float baseSpread = Mathf.Max(0f, weaponData.baseSpread);

        float maximumSpread = Mathf.Max(baseSpread, weaponData.maxSpread);

        float shotSpread = Mathf.Clamp(CurrentSpread, baseSpread, maximumSpread);

        // 좌우 탄퍼짐 적용
        float randomYaw = UnityEngine.Random.Range(-shotSpread, shotSpread);

        Vector3 finalDirection = Quaternion.AngleAxis(randomYaw, Vector3.up) * shotDirection;

        // 실제 소비한 탄약 데이터 적용
        bullet.bulletData = firedAmmo;
        bullet.speed = firedAmmo.speed;

        // 몸통과 총구 사이에서 충돌이 발생한 경우
        if (hasMuzzleHit)
        {
            // 초근거리 명중 또는 벽 충돌 처리
            bullet.ResolveMuzzleHit(muzzleHit);
        }
        else
        {
            // 정상적인 총알 발사
            Quaternion shotRotation = Quaternion.LookRotation(finalDirection, Vector3.up);
            bullet.transform.SetPositionAndRotation(shotPosition, shotRotation);
            bullet.Init();
        }

        _lastFireTime = Time.time;

        // 발사 후 탄퍼짐 증가
        CurrentSpread = Mathf.Clamp(shotSpread + Mathf.Max(0f, weaponData.bloomPerShot), baseSpread, maximumSpread);

        // 탄피 배출 및 다음 실탄 공급
        bool ejected = _chamber.TryEject(out _);

        TryFeedChamberFromEquippedMagazine();

        if (ejected)
            EjectCasing();

        #if UNITY_EDITOR
            if (drawShotDirection)
            {
                const float MinimumDebugDistance = 5f;
                const float HitNormalLength = 0.3f;

                // 몸통부터 총구까지 충돌 발생
                if (hasMuzzleHit)
                {
                    // 실제 충돌 위치까지 빨간색 표시
                    Debug.DrawLine(
                        origin,
                        muzzleHit.point,
                        Color.red,
                        debugShotDuration);

                    // 충돌 지점에서 표면의 법선 표시
                    Debug.DrawRay(
                        muzzleHit.point,
                        muzzleHit.normal * HitNormalLength,
                        Color.magenta,
                        debugShotDuration);
                }
                else
                {
                    // 총구까지 정상적인 경로
                    Debug.DrawLine(
                        origin,
                        shotPosition,
                        Color.cyan,
                        debugShotDuration);

                    float distance = Mathf.Max(
                        MinimumDebugDistance,
                        Vector3.Distance(shotPosition, aimPoint));

                    // 마우스 조준 위치
                    Debug.DrawLine(
                        shotPosition,
                        aimPoint,
                        Color.yellow,
                        debugShotDuration);

                    // 근거리 보정 방향
                    Debug.DrawRay(
                        shotPosition,
                        shotDirection * distance,
                        Color.green,
                        debugShotDuration);

                    // 최종 발사 방향
                    Debug.DrawRay(
                        shotPosition,
                        finalDirection * distance,
                        Color.red,
                        debugShotDuration);
                }
            }
        #endif

        // 사격 애니메이션, 총구 화염, 카메라 반동 이벤트
        Fired?.Invoke(shotPosition, shotSpread);

        return true;
    }

 
    // 탄피 연출을 실행합니다
    private void EjectCasing()
    {
        if (_pool == null)
            return;

        Transform ejectPoint = casingEjectPoint != null ? casingEjectPoint : muzzle;

        if (ejectPoint == null)
            return;

        Casing casing = _pool.GetCasing(CasingPoolKey);

        if (casing == null)
            return;

        casing.transform.SetPositionAndRotation( ejectPoint.position, ejectPoint.rotation);

        Vector3 ejectDirection = (ejectPoint.right + ejectPoint.up).normalized;
        casing.Eject(ejectDirection);
    }
    /// <summary>
    /// 외부 슬롯의 탄창과 장착 탄창을 교환합니다.
    /// incomingSlot이 null이면 장착 탄창을 제거합니다.
    /// 약실의 탄약은 변경하지 않습니다.
    /// </summary>
    public bool TryExchangeMagazine( ref MagazineItemInstance incomingSlot)
    {
        if ((incomingSlot != null && incomingSlot.IsReserved) ||
        (_equippedMagazine != null && _equippedMagazine.IsReserved))
        {
            return false;
        }
        if (!CanOperateAmmo || IsReloading)
            return false;

        if (ReferenceEquals(incomingSlot, _equippedMagazine))
            return false;

        // null은 탄창 제거 요청이므로 허용합니다.
        if (incomingSlot != null && !IsCompatibleMagazine(incomingSlot))
        {
            return false;
        }

        MagazineItemInstance previousMagazine = _equippedMagazine;

        _equippedMagazine = incomingSlot;
        incomingSlot = previousMagazine;

        unchecked
        {
            MagazineRevision++;
        }

        return true;
    }

  
    //약실이 비어 있을 때 장착된 탄창에서 한 발을 공급
    //이미 실탄이 있으면 그대로 유지하고 false를 반환
    public bool TryChamberRound()
    {
        if (!CanOperateAmmo || IsReloading || !_chamber.IsEmpty || _equippedMagazine == null)
            return false;
        
        return TryFeedChamberFromEquippedMagazine();
    }
    /// <summary>
    /// 지정한 슬롯의 탄창으로 재장전을 시작합니다.
    /// 이 시점에는 탄창이나 약실을 변경하지 않습니다.
    /// </summary>
    public bool TryStartReload(MagazineSlot sourceSlot)
    {
        if (!CanOperateAmmo || IsReloading || Time.timeScale <= 0f || sourceSlot == null || !sourceSlot.HasMagazine)       
            return false;
        
        MagazineItemInstance incomingMagazine = sourceSlot.Magazine;
        if (incomingMagazine.IsReserved || (_equippedMagazine != null && _equippedMagazine.IsReserved))
            return false;
        
        if (ReferenceEquals(incomingMagazine, _equippedMagazine) || !IsCompatibleMagazine(incomingMagazine))
            return false;
        
        if (!sourceSlot.TryReserve(this))
            return false;

        _reloadSlot = sourceSlot;

        ReloadStartedWithEmptyChamber = ChamberCount == 0;
        _reloadDuration = Mathf.Max(WeaponData.MinimumShotInterval, weaponData.reloadTime);

        _remainingReloadTime = _reloadDuration;
        return true;
    }


    // 재장전 시간을 진행합니다.
    public void TickReload(float deltaTime)
    {
        if (!IsReloading)
            return;

        if (!CanOperateAmmo)
        {
            CancelReload();
            return;
        }

        if (deltaTime <= 0f)
            return;

        _remainingReloadTime = Mathf.Max(0f, _remainingReloadTime - deltaTime);

        if (_remainingReloadTime > 0f)
            return;

        CompleteReload();
    }


    // 완료 시점에 탄창 교환을 한 번만 적용합니다.
    private void CompleteReload()
    {   
         if (_usesInventoryReload)
        {
            bool completed = _inventoryReload.TryCommit(this);

            CancelReload();

            // 교환이 성공한 경우에만 빈 약실에 공급합니다.
            if (completed && _chamber.IsEmpty)
                TryFeedChamberFromEquippedMagazine();

        #if UNITY_EDITOR
                Debug.Log(
                    $"[인벤토리 재장전] 완료 성공={completed}, " +
                    $"장착 ID={_equippedMagazine?.InstanceId}, " +
                    $"탄창={MagazineCount}, 약실={ChamberCount}",
                    this);
        #endif

            return;
        }
        MagazineSlot slot = _reloadSlot;

        if (slot == null)
            return;

        MagazineItemInstance incomingMagazine = slot.Magazine;

        if (!CanOperateAmmo || !IsCompatibleMagazine(incomingMagazine) || ReferenceEquals(incomingMagazine, _equippedMagazine))
        {
            CancelReload();
            return;
        }

        if (!slot.TryExchangeReserved(this, ref _equippedMagazine))
        {
            CancelReload();
            return;
        }

        // 기존 약실 탄약은 유지합니다.
        // 비어 있을 때만 새 탄창에서 한 발을 옮깁니다.
        if (_chamber.IsEmpty)
            TryFeedChamberFromEquippedMagazine();

        unchecked
        {
            MagazineRevision++;
        }

        CancelReload();
    }


    // 탄창을 변경하지 않고 예약과 진행 상태만 해제합니다.
    // 완료 전에는 실제 교환을 하지 않았으므로 되돌릴 탄창도 없습니다
   public void CancelReload()
    {
        if (_reloadSlot != null)
            _reloadSlot.ReleaseReservation(this);

        _reloadSlot = null;

        _inventoryReload.Cancel();
        _usesInventoryReload = false;

        _reloadDuration = 0f;
        _remainingReloadTime = 0f;
    }
    public bool TryStartInventoryReload( MagazineInventory inventory, int inventoryIndex, MagazineItemView view, ItemDrag drag, InventoryContainer returnContainer)
    {
        if (!CanOperateAmmo || IsReloading || Time.timeScale <= 0f || inventory == null || view == null || drag == null ||!IsCompatibleMagazine(view.Item))
            return false;
        
        if (!_inventoryReload.TryPrepareForWeapon( this, inventory, inventoryIndex, view, drag, returnContainer))
            return false;
            
        ReloadStartedWithEmptyChamber = ChamberCount == 0;
        _usesInventoryReload = true;

        _reloadDuration = Mathf.Max(WeaponData.MinimumShotInterval, weaponData.reloadTime);

        _remainingReloadTime = _reloadDuration;

        return true;
    }
    internal bool TryCommitInventoryMagazine(MagazineReloadReservation reservation, MagazineItemInstance expectedCurrent, MagazineItemInstance incoming)
    {
        if (!_usesInventoryReload ||
            !ReferenceEquals(reservation, _inventoryReload) ||
            !reservation.IsPrepared ||
            !CanOperateAmmo ||
            !ReferenceEquals(_equippedMagazine, expectedCurrent) ||
            !IsCompatibleMagazine(incoming) ||
            !incoming.IsReservedBy(reservation))
        {
            return false;
        }

        if (expectedCurrent != null && !expectedCurrent.IsReservedBy(reservation))
        {
            return false;
        }

        // 참조만 변경합니다. 약실 공급과 UI 갱신은 아직 하지 않습니다.
        _equippedMagazine = incoming;

        unchecked
        {
            MagazineRevision++;
        }

        return true;
    }
    private void OnDisable()
    {
        CancelReload();
        PublishStateIfChanged();
    }
    // 탄약 구경뿐 아니라 탄창의 결합 규격도 검사합니다.
    private bool IsCompatibleMagazine(MagazineItemInstance magazine)
    {
        return magazine != null && weaponData != null && weaponData.IsMagazineCompatible(magazine.Data);
    }

    // 장착 탄창에서 약실로 한 발을 공급합니다.
    // 재장전 완료 처리에서도 사용하므로 IsReloading 검사는 하지 않습니다.
    private bool TryFeedChamberFromEquippedMagazine()
    {
        return _equippedMagazine != null && _equippedMagazine.TryFeedIntoChamber(_chamber);
    }
}