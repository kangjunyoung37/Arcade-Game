using UnityEngine;

public sealed class WeaponItemInstanceTest : MonoBehaviour
{
#if UNITY_EDITOR

    private const int WeaponARounds = 20;
    private const int WeaponBRounds = 10;

    [SerializeField] private WeaponData weaponData;
    [SerializeField] private MagazineData magazineData;
    [SerializeField] private BulletData bulletData;

    [ContextMenu("Test/Weapon Instance")]
    private void RunTest()
    {
        if (weaponData == null ||
            magazineData == null ||
            bulletData == null ||
            !weaponData.IsMagazineCompatible(magazineData) ||
            !weaponData.IsAmmoCompatible(bulletData) ||
            magazineData.Capacity < WeaponARounds)
        {
            Debug.LogError(
                "무기, 탄창, 탄약 호환 설정을 확인하세요.",
                this);

            return;
        }

        // 동일한 무기 데이터로 두 자루 생성
        WeaponItemInstance weaponA =
            new WeaponItemInstance(weaponData);

        WeaponItemInstance weaponB =
            new WeaponItemInstance(weaponData);

        // 서로 다른 탄창 생성
        MagazineItemInstance magazineA =
            new MagazineItemInstance(magazineData);

        MagazineItemInstance magazineB =
            new MagazineItemInstance(magazineData);

        // 낱개 탄약 준비
        LooseAmmoStack supply = new LooseAmmoStack(
            bulletData,
            WeaponARounds + WeaponBRounds);

        // 탄창 A에 20발 삽입
        for (int i = 0; i < WeaponARounds; i++)
        {
            Debug.Assert(magazineA.TryLoadOneFrom(supply));
        }

        // 탄창 B에 10발 삽입
        for (int i = 0; i < WeaponBRounds; i++)
        {
            Debug.Assert(magazineB.TryLoadOneFrom(supply));
        }

        // 탄창 장착
        bool equippedA =
            weaponA.TryExchangeMagazine(ref magazineA);

        bool equippedB =
            weaponB.TryExchangeMagazine(ref magazineB);

        Debug.Assert(equippedA && equippedB);

        // A만 약실 장전
        bool chambered = weaponA.TryChamberRound();

        Debug.Assert(chambered);

        // 동일 무기 데이터 확인
        Debug.Assert(ReferenceEquals(
            weaponA.Data,
            weaponB.Data));

        // 무기 고유 ID 확인
        Debug.Assert(
            weaponA.InstanceId != weaponB.InstanceId);

        // 약실 독립 여부 확인
        Debug.Assert(!ReferenceEquals(
            weaponA.Chamber,
            weaponB.Chamber));

        // 탄창 독립 여부 확인
        Debug.Assert(!ReferenceEquals(
            weaponA.EquippedMagazine,
            weaponB.EquippedMagazine));

        // 외부 탄창 참조가 정상적으로 이동했는지 확인
        Debug.Assert(magazineA == null);
        Debug.Assert(magazineB == null);

        // 탄약 상태 확인
        Debug.Assert(
            weaponA.MagazineCount == WeaponARounds - 1);

        Debug.Assert(weaponA.ChamberCount == 1);

        Debug.Assert(
            weaponB.MagazineCount == WeaponBRounds);

        Debug.Assert(weaponB.ChamberCount == 0);

        // 무기 교체 테스트
        WeaponItemInstance currentWeapon = weaponA;

        currentWeapon = weaponB;

        Debug.Assert(
            currentWeapon.TotalLoadedRounds == WeaponBRounds);

        currentWeapon = weaponA;

        Debug.Assert(
            currentWeapon.TotalLoadedRounds == WeaponARounds);

        Debug.Log(
            $"[Weapon A]\n" +
            $"ID : {weaponA.InstanceId}\n" +
            $"탄창 : {weaponA.MagazineCount}\n" +
            $"약실 : {weaponA.ChamberCount}\n" +
            $"전체 : {weaponA.TotalLoadedRounds}");

        Debug.Log(
            $"[Weapon B]\n" +
            $"ID : {weaponB.InstanceId}\n" +
            $"탄창 : {weaponB.MagazineCount}\n" +
            $"약실 : {weaponB.ChamberCount}\n" +
            $"전체 : {weaponB.TotalLoadedRounds}");

        Debug.Log("무기 인스턴스 테스트 종료. Assertion 오류를 확인하세요.");
    }

#endif
}