using UnityEngine;

[CreateAssetMenu(fileName = "NewAmmoCaliber", menuName = "Shooting/Ammo Caliber Data")]
public class AmmoCaliberData : ScriptableObject
{
    private const string RifleCasingKey = "RifleCasing";
    private const string PistolCasingKey = "PistolCasing";
    private const string ShotgunCasingKey = "ShotgunCasing";

    [Header("Identity")]
    public string displayName;

    [Header("Casing")]
    [SerializeField] private CasingType casingType = CasingType.Rifle;

    public CasingType CasingType => casingType;

    public string CasingPoolKey => casingType switch
    {
        CasingType.Rifle => RifleCasingKey,
        CasingType.Pistol => PistolCasingKey,
        CasingType.Shotgun => ShotgunCasingKey,
        _ => RifleCasingKey
    };
}