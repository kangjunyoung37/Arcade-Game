using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerWeaponVisualController))]
[RequireComponent(typeof(PlayerWeapon))]
public sealed class PlayerWeaponEquipment : MonoBehaviour
{
    [Header("Starting Equipment")]
    [SerializeField] private WeaponData secondaryWeaponData;

    private PlayerWeapon _playerWeapon;
    private PlayerWeaponVisualController _visualController;
    private WeaponItemInstance _primary;
    private WeaponItemInstance _secondary;

    public PlayerWeaponSlot ActiveSlot { get; private set; }

    public WeaponItemInstance Primary => _primary;
    public WeaponItemInstance Secondary => _secondary;

    private void Awake()
    {
        if (!TryGetComponent(out _playerWeapon)|| !TryGetComponent(out _visualController))
            enabled = false;
    }

    private void Start()
    {
        _primary = _playerWeapon.CurrentWeapon;

        if (_primary == null)
        {
            enabled = false;
            return;
        }

        ActiveSlot = PlayerWeaponSlot.Primary;

        if (secondaryWeaponData != null)
        {
            if (secondaryWeaponData.caliber != null &&
                secondaryWeaponData.actionType == WeaponActionType.SelfLoading &&
                secondaryWeaponData.reloadType == WeaponReloadType.MagazineSwap)
            {
                _secondary = new WeaponItemInstance(secondaryWeaponData);
            }
            else
            {
    #if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogError("보조 무기 설정을 확인하세요.", this);
    #endif
            }
        }

        if (!_visualController.Initialize(_primary, _secondary))
        {
    #if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogError("무기 모델 초기화에 실패했습니다.", this);
    #endif
            _playerWeapon.enabled = false;
            enabled = false;
        }
    }

    public WeaponItemInstance GetWeapon(PlayerWeaponSlot slot)
    {
        return slot switch
        {
            PlayerWeaponSlot.Primary => _primary,
            PlayerWeaponSlot.Secondary => _secondary,
            _ => null
        };
    }

    public bool TrySelect(PlayerWeaponSlot slot)
    {
        if (!isActiveAndEnabled ||
            _playerWeapon == null ||
            _visualController == null ||
            ActiveSlot == slot)
            return false;

        WeaponItemInstance nextWeapon = GetWeapon(slot);

        if (nextWeapon == null || !_visualController.CanShow(slot))
            return false;

        if (!_playerWeapon.TryEquip(nextWeapon))
            return false;

        ActiveSlot = slot;
        _visualController.Show(slot, true);

    #if UNITY_EDITOR || DEVELOPMENT_BUILD
        Debug.Log(
            $"[{slot}] {nextWeapon.Data.weaponName}\n" +
            $"무기 ID: {nextWeapon.InstanceId}\n" +
            $"탄창: {nextWeapon.MagazineCount} | 약실: {nextWeapon.ChamberCount}",
            this);
    #endif

        return true;
    }
}