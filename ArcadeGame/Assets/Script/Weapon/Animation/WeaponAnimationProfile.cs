using UnityEngine;

[CreateAssetMenu(
    fileName = "WeaponAnimationProfile",
    menuName = "Game/Weapon/Animation Profile")]
public sealed class WeaponAnimationProfile : ScriptableObject
{
    private const float MinimumDuration = 0.01f;

    [Header("Controllers")]
    [SerializeField]
    private RuntimeAnimatorController handsController;
    
    [SerializeField]
    private RuntimeAnimatorController weaponController;

    [Header("Fire")]
    [Tooltip("사격 모션 한 번을 재생할 시간입니다. 실제 발사 간격과는 s별개입니다.")]
    [SerializeField, Min(MinimumDuration)]
    private float fireMotionDuration = 0.15f;
    public RuntimeAnimatorController HandsController => handsController;

    public RuntimeAnimatorController WeaponController => weaponController;

    public float FireMotionDuration => Mathf.Max(MinimumDuration, fireMotionDuration);
    
}
