using UnityEngine;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerWeaponEquipment))]
[RequireComponent(typeof(Character), typeof(PlayerWeapon))]
[RequireComponent(typeof(PlayerAimController))]
public sealed class PlayerWeaponController : MonoBehaviour
{
    private const KeyCode ReloadKey = KeyCode.R;
    private const int FireMouseButton = 0;
    private const KeyCode PrimaryWeaponKey = KeyCode.Alpha1;
    private const KeyCode SecondaryWeaponKey = KeyCode.Alpha2;
    private PlayerWeaponEquipment _equipment;
    private Character _owner;
    private WeaponData _weapon;
    private FireMode _mode;
    private PlayerWeapon _playerWeapon;
    private PlayerReloadService _reloadService;
    private PlayerAimController _aimController;
    private WeaponItemInstance _observedWeapon;
    private int _remainingBurstShots;
    private uint _observedMagazineRevision;
    private float _nextShotTime = float.NegativeInfinity;
    private void Awake()
    {
        if (!TryGetComponent(out _owner) ||
            !TryGetComponent(out _playerWeapon) ||
            !TryGetComponent(out _aimController)||
            !TryGetComponent(out _equipment))
        {
            enabled = false;
        }
    }
    private void Update()
    {
        float now = Time.time;

        bool reloadPressed = Input.GetKeyDown(ReloadKey);

        ItemDrag draggedItem = ItemDrag.CurrrentlyDraggedItem;

        bool wasDragging = draggedItem != null;

        // 아이템 드래그 중 R키는 회전으로 사용
        if (reloadPressed && wasDragging)
            draggedItem.RotateItem();

        // 필수 컴포넌트 확인
        if (_owner == null || _playerWeapon == null)
        {
            CancelBurst(now);

            if (_playerWeapon != null)
                _playerWeapon.CancelReload();

            return;
        }

        // 탄창 변경 감지
        if (_observedMagazineRevision != _playerWeapon.MagazineRevision)
        {
            CancelBurst(now);

            _observedMagazineRevision = _playerWeapon.MagazineRevision;
        }

        WeaponItemInstance currentWeapon = _playerWeapon.CurrentWeapon;

        FireMode currentMode = _playerWeapon.CurrentFireMode;
        
        // 무기 또는 발사 모드 변경
        if (!ReferenceEquals(currentWeapon, _observedWeapon) || currentMode != _mode)
        {
            CancelBurst(now);

            if (_observedWeapon != null)
                _playerWeapon.CancelReload();

            _observedWeapon = currentWeapon;

            _weapon = currentWeapon?.Data;

            _mode = currentMode;
        } 

        // 달리기, 구르기, 무기 비활성화
        if (_weapon == null || !_owner.CanUseWeapon || !_playerWeapon.isActiveAndEnabled)
        {
            CancelBurst(now);

            _playerWeapon.CancelReload();

            return;
        }

        if (_playerWeapon.IsDrawing)
        {
            CancelBurst(now);
            return;
        }
        // 재장전 진행
        if (_playerWeapon.IsReloading)
        {
            CancelBurst(now);

            _playerWeapon.TickReload(Time.deltaTime);

            return;
        }

        // 게임 일시정지
        if (Time.deltaTime <= 0f)
        {
            CancelBurst(now);
            return;
        }

        // 아이템 드래그 중
        if (wasDragging)
        {
            CancelBurst(now);
            return;
        }

        // 빠른 재장전 시작
        if (reloadPressed && _reloadService != null && _reloadService.TryStartQuickReload(_playerWeapon))
        {
            CancelBurst(now);
            return;
        }

        // 인벤토리가 열려 있는 경우
        if (_reloadService != null && _reloadService.IsInventoryOpen)
        {
            CancelBurst(now);
            return;
        }

        if (TryHandleWeaponSelection())
        {
            CancelBurst(now);
            return;
        }

        HandleFireInput(now);
    }

    public void BindReloadService(PlayerReloadService service)
    {
        _reloadService = service;

    #if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (_reloadService == null)
        {
            Debug.LogWarning(
                "재장전 서비스가 연결되지 않았습니다. R키 재장전은 사용할 수 없습니다.",
                this);
        }
    #endif
    }
    private void TryExecuteShot(float now)
    {
        // 유효한 조준 위치가 없으면 발사하지 않음
        if (_aimController == null || !_aimController.isActiveAndEnabled || !_aimController.HasValidAimPoint)
        {
            CancelBurst(now);
            return;
        }

        Vector3 aimPoint = _aimController.AimPoint;

        bool useForwardDirection = _aimController.IsInAimDeadZone;

        if (!_playerWeapon.TryFire(aimPoint, useForwardDirection))
        {
            CancelBurst(now);
            return;
        }

        // 점사 처리
        if (_mode == FireMode.Burst)
        {
            _remainingBurstShots = Mathf.Max(0, _remainingBurstShots - 1);

            float delay = _remainingBurstShots > 0 ? _weapon.GetShotInterval(_mode) : _weapon.GetCycleCooldown(_mode);
            _nextShotTime = now + delay;
            return;
        }
        // 단발 및 연사 처리
        _nextShotTime = now + _weapon.GetShotInterval(_mode);
    }
    private void HandleFireInput(float now)
    {
        // 무기 발사 간격 확인
        if (now < _nextShotTime)
            return;

        // 이미 시작된 점사 처리
        if (_remainingBurstShots > 0)
        {
            TryExecuteShot(now);
            return;
        }

        switch (_mode)
        {
            case FireMode.Single:

                if (Input.GetMouseButtonDown(FireMouseButton))
                    TryExecuteShot(now);
                break;

            case FireMode.Auto:

                if (Input.GetMouseButton(FireMouseButton))
                    TryExecuteShot(now);
                break;

            case FireMode.Burst:

                if (Input.GetMouseButtonDown(FireMouseButton))
                {
                    _remainingBurstShots = _weapon.GetShotsPerCycle(_mode);
                    TryExecuteShot(now);
                }

                break;
        }
    }
    private bool TryHandleWeaponSelection()
    {
        if (_equipment == null)
            return false;

        if (Input.GetKeyDown(PrimaryWeaponKey))
            return _equipment.TrySelect(PlayerWeaponSlot.Primary);

        if (Input.GetKeyDown(SecondaryWeaponKey))
            return _equipment.TrySelect(PlayerWeaponSlot.Secondary);

        return false;
    }
    private void CancelBurst(float now)
    {
        if (_remainingBurstShots <= 0)
            return;

        if (_weapon != null)
        {
            // 취소 직후 다시 클릭해서 점사 딜레이를 우회하지 못하게 합니다.
            _nextShotTime = Mathf.Max( _nextShotTime, now + _weapon.GetCycleCooldown(FireMode.Burst));
        }

        _remainingBurstShots = 0;
    }

    private void OnDisable()
    {
        CancelBurst(Time.time);

        if (_playerWeapon != null)
            _playerWeapon.CancelReload();
    }
    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            CancelBurst(Time.time);
    }
    

}