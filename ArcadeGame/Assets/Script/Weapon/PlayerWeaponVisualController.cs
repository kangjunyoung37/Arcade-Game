using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerCombatAnimation))]
public sealed class PlayerWeaponVisualController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform weaponSocket;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform casingEjectPoint;

    private PlayerCombatAnimation _combatAnimation;

    private WeaponModelView _primaryView;
    private WeaponModelView _secondaryView;
    private WeaponModelView _activeView;

    public WeaponModelView ActiveView => _activeView;

    private void Awake()
    {
        if (!TryGetComponent(out _combatAnimation) ||
            weaponSocket == null ||
            muzzle == null ||
            casingEjectPoint == null ||
            muzzle == casingEjectPoint)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogError(
                "PlayerWeaponVisualController 참조를 확인하세요.",
                this);
#endif
            enabled = false;
        }
    }

    public bool Initialize(WeaponItemInstance primary, WeaponItemInstance secondary)
    {
        if (!isActiveAndEnabled || _primaryView != null)
            return false;

        _primaryView = CreateView(primary);

        if (_primaryView == null)
            return false;

        if (secondary != null)
            _secondaryView = CreateView(secondary);

        Show(PlayerWeaponSlot.Primary);

        return true;
    }

    private WeaponModelView CreateView(WeaponItemInstance weapon)
    {
        if (weapon == null || weapon.Data == null)
            return null;

        WeaponModelView prefab = weapon.Data.ModelPrefab;

        if (prefab == null || !prefab.IsConfigured)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogError(
                $"{weapon.Data.weaponName} 모델 프리팹 설정을 확인하세요.",
                this);
#endif
            return null;
        }

        WeaponModelView view = Instantiate(prefab, weaponSocket, false);

        view.SetVisible(false);

        return view;
    }

    private WeaponModelView GetView(PlayerWeaponSlot slot)
    {
        return slot switch
        {
            PlayerWeaponSlot.Primary => _primaryView,
            PlayerWeaponSlot.Secondary => _secondaryView,
            _ => null
        };
    }

    public bool CanShow(PlayerWeaponSlot slot)
    {
        WeaponModelView view = GetView(slot);

        return isActiveAndEnabled &&
               view != null &&
               view.IsConfigured &&
               muzzle != null &&
               casingEjectPoint != null &&
               _combatAnimation != null &&
               _combatAnimation.isActiveAndEnabled;
    }

    public void Show(PlayerWeaponSlot slot, bool playDraw = false)
    {
        if (!CanShow(slot))
            return;

        WeaponModelView nextView = GetView(slot);

        if (_activeView == nextView)
            return;

        _combatAnimation.ApplyAnimationOverride(nextView.PlayerAnimationOverride);

        if (playDraw && _activeView != null)
        {
            _combatAnimation.PlayDraw(() => ActivateView(nextView));
            return;
        }

        ActivateView(nextView);
    }

    private void ActivateView(WeaponModelView nextView)
    {
        if (nextView == null)
            return;

        nextView.SetVisible(true);

        AttachPoint(muzzle, nextView.MuzzlePoint);
        AttachPoint(casingEjectPoint, nextView.EjectPoint);

        _combatAnimation.BindWeaponAnimation(nextView.WeaponAnimation);

        if (_activeView != null)
            _activeView.SetVisible(false);

        _activeView = nextView;
    }

    private static void AttachPoint(Transform target, Transform parent)
    {
        target.SetParent(parent, false);

        target.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        target.localScale = Vector3.one;
    }
}