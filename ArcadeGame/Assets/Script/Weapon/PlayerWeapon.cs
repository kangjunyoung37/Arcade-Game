using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerWeapon : MonoBehaviour
{
    private const string BulletPoolKey = "Bullet";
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

    private ObjectPoolManager _pool;
    private PlayerWeaponPose _weaponPose;
    private MagazineSlot _reloadSlot;
    private MagazineItemInstance _publishedMagazine;
    private WeaponItemInstance _publishedWeapon;
    private readonly MagazineReloadReservation _inventoryReload = new MagazineReloadReservation();
    private int _publishedMagazineCount;
    private int _publishedCapacity;
    private int _publishedChamberCount;
    private float _reloadDuration;
    private float _remainingReloadTime;
    private bool _usesInventoryReload;
    private bool _hasPublishedState;
    private bool _publishedReloading;
    private bool _publishedEnabled;
    public WeaponItemInstance CurrentWeapon { get; private set; }
    public WeaponData Data => CurrentWeapon != null ? CurrentWeapon.Data : weaponData;
    public float CurrentSpread => CurrentWeapon?.CurrentSpread ?? 0f;
    public FireMode CurrentFireMode => CurrentWeapon?.CurrentFireMode ?? FireMode.Single;

    public MagazineItemInstance EquippedMagazine => CurrentWeapon?.EquippedMagazine;
    public bool HasMagazine => CurrentWeapon?.HasMagazine ?? false;
    public int MagazineCount => CurrentWeapon?.MagazineCount ?? 0;
    public int ChamberCount => CurrentWeapon?.ChamberCount ?? 0;
    public int TotalLoadedRounds => CurrentWeapon?.TotalLoadedRounds ?? 0;
    public float ReloadProgress => IsReloading && _reloadDuration > 0f ? Mathf.Clamp01(1f - _remainingReloadTime / _reloadDuration) : 0f;
    public float ReloadRemainingSeconds => IsReloading ? Mathf.Max(0f, _remainingReloadTime) : 0f;

    public float ReloadElapsedSeconds => IsReloading ? Mathf.Clamp(_reloadDuration - _remainingReloadTime, 0f, _reloadDuration) : 0f;

    public bool IsReloading => _reloadSlot != null || _usesInventoryReload;
    public bool IsDrawing { get; internal set; }
    public bool ReloadStartedWithEmptyChamber { get; private set; }

    public uint MagazineRevision { get; private set; }

    private bool CanOperateAmmo =>
        isActiveAndEnabled &&
        !IsDrawing &&
        CurrentWeapon != null &&
        Data != null &&
        Data.caliber != null &&
        Data.caliber == CurrentWeapon.Chamber.Caliber &&
        Data.actionType == WeaponActionType.SelfLoading &&
        Data.reloadType == WeaponReloadType.MagazineSwap;

    // 발사 위치, 이번 발사에 사용한 탄퍼짐
    public event Action<Vector3, float> Fired;
    public event Action StateChanged;
    public event Action SpentCaseEjected;
    private void Awake()
    {
        TryGetComponent(out _weaponPose);

        if (weaponData == null ||
            weaponData.caliber == null ||
            weaponData.actionType != WeaponActionType.SelfLoading ||
            weaponData.reloadType != WeaponReloadType.MagazineSwap)
        {
    #if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogError("초기 무기 설정을 확인하세요.", this);
    #endif

            enabled = false;
            return;
        }

        CurrentWeapon = new WeaponItemInstance(weaponData);
    }

    internal bool TryEquip(WeaponItemInstance nextWeapon)
    {
        if (!isActiveAndEnabled || IsReloading || IsDrawing || _inventoryReload.IsPrepared)
            return false;

        if (nextWeapon == null || ReferenceEquals(CurrentWeapon, nextWeapon))
            return false;

        WeaponData data = nextWeapon.Data;

        if (data == null ||
            data.caliber == null ||
            data.caliber != nextWeapon.Chamber.Caliber ||
            data.actionType != WeaponActionType.SelfLoading ||
            data.reloadType != WeaponReloadType.MagazineSwap)
            return false;

        if (EquippedMagazine?.IsReserved == true || nextWeapon.EquippedMagazine?.IsReserved == true)
            return false;

        CurrentWeapon = nextWeapon;

        ReloadStartedWithEmptyChamber = false;

        return true;
    }
    private void Start()
    {
        _pool = ObjectPoolManager.instance;
    }

    private void Update()
    {
        RecoverSpread();
    }
    private void LateUpdate()
    {
        PublishStateIfChanged();
    }
    
    private void PublishStateIfChanged()
    {
        int magazineCount = MagazineCount;
        int capacity = EquippedMagazine != null ? EquippedMagazine.Capacity : 0;

        int chamberCount = ChamberCount;
        bool reloading = IsReloading;
        bool weaponEnabled = isActiveAndEnabled;

        if (_hasPublishedState &&
            ReferenceEquals(_publishedWeapon, CurrentWeapon) &&
            ReferenceEquals(_publishedMagazine, EquippedMagazine) &&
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
        _publishedMagazine = EquippedMagazine;
        _publishedMagazineCount = magazineCount;
        _publishedCapacity = capacity;
        _publishedChamberCount = chamberCount;
        _publishedReloading = reloading;
        _publishedEnabled = weaponEnabled;
        _publishedWeapon = CurrentWeapon;
        StateChanged?.Invoke();
    }

    //마지막 발사 이후 일정 시간이 지나면 탄퍼짐을 회복합니다.
    private void RecoverSpread()
    {
        if (!CanOperateAmmo || Time.deltaTime <= 0f)
            return;

        WeaponItemInstance weapon = CurrentWeapon;

        WeaponData data = weapon.Data;

        float recoveryDelay = data.GetShotInterval(weapon.CurrentFireMode) * SpreadRecoveryDelayMultiplier;

        if (Time.time < weapon.LastFireTime + recoveryDelay)
            return;

        float baseSpread = Mathf.Max(0f, data.baseSpread);

        float maximumSpread = Mathf.Max(baseSpread, data.maxSpread);

        weapon.CurrentSpread = Mathf.MoveTowards(Mathf.Clamp(weapon.CurrentSpread, baseSpread, maximumSpread), baseSpread, Mathf.Max(0f, data.recoveryRate) * Time.deltaTime);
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
        WeaponItemInstance weapon = CurrentWeapon;

        WeaponData data = weapon.Data;

        AmmoChamber chamber = weapon.Chamber;

        if (!chamber.TryPeekLoadedRound(out BulletData ammo))
            return false;

        // 탄약 호환성 검사
        if (!data.IsAmmoCompatible(ammo) || ammo.speed <= 0f || ammo.projectilesPerRound != 1)
        {
            return false;
        }

        // 기본 총구 위치
        Vector3 shotPosition = muzzle.position;

        // 기존 마우스 조준 및 근거리 보정
        if (!TryGetShotDirection(shotPosition, aimPoint, useForwardDirection, out Vector3 shotDirection))
        {
            return false;
        }

        // 장애물 접근에 따른 총구 위치 및 발사 방향 보정
        if (_weaponPose != null && _weaponPose.IsLowered)
        {
            _weaponPose.AdjustShotPose(muzzle, ref shotPosition, ref shotDirection);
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
        if (!chamber.TryConsumeRound(out BulletData firedAmmo))
        {
            bullet.ReturnToPool();
            return false;
        }

        // 현재 탄퍼짐 계산
        float baseSpread = Mathf.Max(0f, data.baseSpread);

        float maximumSpread = Mathf.Max(baseSpread, data.maxSpread);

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

        weapon.LastFireTime = Time.time;

        weapon.CurrentSpread = Mathf.Clamp(shotSpread + Mathf.Max(0f, data.bloomPerShot), baseSpread, maximumSpread);

        // 탄피 배출 및 다음 실탄 공급
        bool ejected = chamber.TryEject(out _);
        weapon.TryChamberRound();

        if (ejected)
            SpentCaseEjected?.Invoke();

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

    /// <summary>
    /// 외부 슬롯의 탄창과 장착 탄창을 교환합니다.
    /// incomingSlot이 null이면 장착 탄창을 제거합니다.
    /// 약실의 탄약은 변경하지 않습니다.
    /// </summary>
    public bool TryExchangeMagazine(ref MagazineItemInstance incomingSlot)
    {
        if (!CanOperateAmmo || IsReloading)
            return false;

        if (!CurrentWeapon.TryExchangeMagazine(ref incomingSlot))
            return false;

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
        if (!CanOperateAmmo || IsReloading)
            return false;

        return CurrentWeapon.TryChamberRound();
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
        if (incomingMagazine.IsReserved || (EquippedMagazine != null && EquippedMagazine.IsReserved))
            return false;
        
        if (ReferenceEquals(incomingMagazine, EquippedMagazine) || !IsCompatibleMagazine(incomingMagazine))
            return false;
        
        if (!sourceSlot.TryReserve(this))
            return false;

        _reloadSlot = sourceSlot;

        ReloadStartedWithEmptyChamber = ChamberCount == 0;
        _reloadDuration = Mathf.Max(WeaponData.MinimumShotInterval, Data.reloadTime);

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
        if (!CanOperateAmmo)
        {
            CancelReload();
            return;
        }

        if (_usesInventoryReload)
        {
            bool completed = _inventoryReload.TryCommit(this);

            CancelReload();

            if (completed)
                CurrentWeapon.TryChamberRound();

            return;
        }

        MagazineSlot slot = _reloadSlot;

        if (slot == null ||
            !CurrentWeapon.TryExchangeReservedSlot(slot, this))
        {
            CancelReload();
            return;
        }

        unchecked
        {
            MagazineRevision++;
        }

        CancelReload();

        CurrentWeapon.TryChamberRound();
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
        if (!_usesInventoryReload || !ReferenceEquals(reservation, _inventoryReload) || !reservation.IsPrepared || !CanOperateAmmo)
        {
            return false;
        }

        if (!CurrentWeapon.TryCommitReservedMagazine(reservation, expectedCurrent, incoming))
        {
            return false;
        }

        unchecked
        {
            MagazineRevision++;
        }

        return true;
    }
    private void OnDisable()
    {
        IsDrawing = false;

        CancelReload();
        PublishStateIfChanged();
    }
    // 탄약 구경뿐 아니라 탄창의 결합 규격도 검사합니다.
    private bool IsCompatibleMagazine(MagazineItemInstance magazine)
    {
        return CurrentWeapon != null && CurrentWeapon.IsCompatibleMagazine(magazine);
    }
}