using System;
using UnityEngine;

/// <summary>
/// 실제 총기 한 자루의 런타임 상태입니다.
/// 동일한 WeaponData를 사용하는 총기라도
/// 탄창, 약실, 발사 모드는 독립적으로 관리합니다.
/// </summary>
public sealed class WeaponItemInstance
{
    // 무기 고유 식별자
    public Guid InstanceId { get; }
    public WeaponData Data { get; }
    public AmmoChamber Chamber { get; }
    public MagazineItemInstance EquippedMagazine { get; private set; }
    public FireMode CurrentFireMode { get; private set; }
    public float CurrentSpread { get; internal set; }
    public float LastFireTime { get; internal set; }
    public bool HasMagazine => EquippedMagazine != null;

    public int MagazineCount => EquippedMagazine != null ? EquippedMagazine.RoundCount : 0;
    public int ChamberCount => Chamber.HasLiveRound ? 1 : 0;
    public int TotalLoadedRounds => MagazineCount + ChamberCount;

    // 생성자
    public WeaponItemInstance(WeaponData data)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));

        if (data.caliber == null)
        {
            throw new ArgumentException("무기의 탄약 구경이 설정되지 않았습니다.", nameof(data));
        }

        InstanceId = Guid.NewGuid();

        Data = data;

        Chamber = new AmmoChamber(data.caliber);

        CurrentFireMode = data.fireMode;

        CurrentSpread = Mathf.Max(0f, data.baseSpread);

        LastFireTime = float.NegativeInfinity;
    }

    /// <summary>
    /// 현재 무기가 지원하는 발사 모드로 변경합니다.
    /// </summary>
    public bool TrySetFireMode(FireMode mode)
    {
        if (Data == null || !Data.SupportsFireMode(mode))
            return false;

        CurrentFireMode = mode;

        return true;
    }

    /// <summary>
    /// 호환 가능한 탄창인지 검사합니다.
    /// </summary>
    public bool IsCompatibleMagazine(
        MagazineItemInstance magazine)
    {
        return Data != null && magazine != null && Data.IsMagazineCompatible(magazine.Data);
    }

    /// <summary>
    /// 외부 탄창과 장착된 탄창을 교환합니다.
    /// 약실 상태는 변경하지 않습니다.
    /// </summary>
    public bool TryExchangeMagazine(ref MagazineItemInstance incomingMagazine)
    {
        // 동일한 탄창 교환 방지
        if (ReferenceEquals(EquippedMagazine, incomingMagazine))
        {
            return false;
        }

        // 기존 탄창이 다른 작업에 예약된 경우
        if (EquippedMagazine != null && EquippedMagazine.IsReserved)
        {
            return false;
        }

        // 새로 장착할 탄창 검사
        if (incomingMagazine != null)
        {
            if (incomingMagazine.IsReserved || !IsCompatibleMagazine(incomingMagazine))
            {
                return false;
            }
        }

        MagazineItemInstance previousMagazine = EquippedMagazine;

        EquippedMagazine = incomingMagazine;

        incomingMagazine = previousMagazine;

        return true;
    }

    /// <summary>
    /// 장착된 탄창에서 약실로 한 발을 공급합니다.
    /// </summary>
    public bool TryChamberRound()
    {
        if (!Chamber.IsEmpty || EquippedMagazine == null)
        {
            return false;
        }

        return EquippedMagazine.TryFeedIntoChamber(Chamber);
    }
    internal bool TryExchangeReservedSlot(MagazineSlot slot, object owner)
    {
        if (slot == null || owner == null)
            return false;

        MagazineItemInstance incoming = slot.Magazine;

        if (!IsCompatibleMagazine(incoming) || incoming.IsReserved || ReferenceEquals(incoming, EquippedMagazine))
        {
            return false;
        }

        if (EquippedMagazine != null && EquippedMagazine.IsReserved)
        {
            return false;
        }

        MagazineItemInstance current = EquippedMagazine;

        if (!slot.TryExchangeReserved(owner, ref current))
            return false;

        EquippedMagazine = current;

        return true;
    }
    internal bool TryCommitReservedMagazine(object reservationOwner, MagazineItemInstance expectedCurrent, MagazineItemInstance incoming)
    {
        if (reservationOwner == null ||
            !ReferenceEquals(EquippedMagazine, expectedCurrent) ||
            !IsCompatibleMagazine(incoming) ||
            ReferenceEquals(incoming, EquippedMagazine) ||
            !incoming.IsReservedBy(reservationOwner))
        {
            return false;
        }

        if (expectedCurrent != null && !expectedCurrent.IsReservedBy(reservationOwner))
        {
            return false;
        }

        EquippedMagazine = incoming;

        return true;
    }
}