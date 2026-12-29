using UnityEngine;

[DisallowMultipleComponent]
public sealed class WeaponModelView : MonoBehaviour
{
    [Header("Attachment Points")]
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private Transform ejectPoint;

    [Header("Weapon Animation")]
    [SerializeField] private WeaponAnimationView weaponAnimation;

    [Header("Character Animation")]
    [SerializeField] private AnimatorOverrideController playerAnimationOverride;

    public Transform MuzzlePoint => muzzlePoint;
    public Transform EjectPoint => ejectPoint;

    public WeaponAnimationView WeaponAnimation => weaponAnimation;

    public AnimatorOverrideController PlayerAnimationOverride => playerAnimationOverride;

    public bool IsConfigured =>
        muzzlePoint != null &&
        ejectPoint != null &&
        muzzlePoint != ejectPoint &&
        muzzlePoint.IsChildOf(transform) &&
        ejectPoint.IsChildOf(transform);

    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf == visible)
            return;

        gameObject.SetActive(visible);
    }
}