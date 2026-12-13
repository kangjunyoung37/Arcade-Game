using UnityEngine;

// 기존 PlayerWeaponController의 실행 순서가 100입니다.
// 무기 상태가 갱신된 다음 애니메이션에 반영합니다.
[DefaultExecutionOrder(200)]
[DisallowMultipleComponent]
public sealed class PlayerWeaponAnimationPresenter : MonoBehaviour
{
    private const int LayerIndex = 0;

    private static readonly int IdleHash = Animator.StringToHash("Base Layer.Idle");

    private static readonly int FireHash = Animator.StringToHash("Base Layer.Fire");

    private static readonly int ReloadHash = Animator.StringToHash("Base Layer.Reload");

    private static readonly int EmptyReloadHash = Animator.StringToHash("Base Layer.EmptyReload");

    private static readonly int ActionTimeHash = Animator.StringToHash("ActionTime");
    private static readonly int RunHash = Animator.StringToHash("Base Layer.Run");

    [Header("References")]
    [SerializeField] private PlayerWeapon weapon;
    [SerializeField] private Animator handsAnimator;
    [SerializeField] private Animator weaponAnimator;
    [SerializeField] private WeaponAnimationProfile profile;
    
    [Header("Locomotion")]
    [SerializeField] private Character character;
    [SerializeField, Min(0f)] private float runTransitionDuration = 0.12f;

    private PlayerWeapon _subscribedWeapon;

    private int _currentStateHash;
    private float _shotStartTime;
    private bool _playingFire;
    private bool _restartFire;
    private bool _ready;
    private bool _hasRunState;
    private void OnEnable()
    {
        Bind(weapon, weaponAnimator, profile);
    }

    private void OnDisable()
    {
        Unsubscribe();

        _ready = false;
        _playingFire = false;
        _restartFire = false;
    }

    /// <summary>
    /// 손 Animator는 유지하면서 현재 무기와 애니메이션 설정을 연결합니다.
    /// 이 함수는 실제 무기 데이터 교체나 프리팹 생성을 수행하지 않습니다.
    /// 활성 상태에서, 새 무기 준비가 끝난 뒤 호출하세요.
    /// </summary>
    public bool Bind(PlayerWeapon source, Animator newWeaponAnimator, WeaponAnimationProfile newProfile)
    {
        if (!isActiveAndEnabled)
            return false;

        if (_ready)
            SetState(IdleHash, true);

        Unsubscribe();
        _ready = false;
        _playingFire = false;
        _restartFire = false;

        if (source == null ||
            handsAnimator == null ||
            newWeaponAnimator == null ||
            handsAnimator == newWeaponAnimator ||
            newProfile == null ||
            newProfile.HandsController == null ||
            newProfile.WeaponController == null)
        {
            ReportConfigurationError();
            return false;
        }

        weapon = source;
        weaponAnimator = newWeaponAnimator;
        profile = newProfile;

        ConfigureAnimator(handsAnimator, profile.HandsController);

        ConfigureAnimator(weaponAnimator, profile.WeaponController);

        if (!ValidateAnimator(handsAnimator) || !ValidateAnimator(weaponAnimator))
        {
            ReportConfigurationError();
            return false;
        }
        _hasRunState = handsAnimator.HasState(LayerIndex, RunHash);

        _ready = true;
        _currentStateHash = 0;

        _subscribedWeapon = weapon;
        _subscribedWeapon.Fired += HandleFired;

        // 재장전 중 다시 활성화된 경우에도 현재 진행률로 복귀합니다.
        RefreshVisualState();
        return true;
    }

    private void Update()
    {
        if (!_ready)
            return;

        if (weapon == null || handsAnimator == null || weaponAnimator == null || profile == null)
        {
            enabled = false;
            return;
        }

        RefreshVisualState();
    }

    private void RefreshVisualState()
    {
        if (!weapon.isActiveAndEnabled)
        {
            _playingFire = false;
            _restartFire = false;
            SetState(IdleHash);
            return;
        }

        // 재장전을 사격 모션보다 우선합니다.
        if (weapon.IsReloading)
        {
            _playingFire = false;
            _restartFire = false;

            int reloadState = weapon.ReloadStartedWithEmptyChamber ? EmptyReloadHash : ReloadHash;

            SetActionTime(weapon.ReloadProgress);
            SetState(reloadState);
            return;
        }

        if (_playingFire)
        {
            float elapsed = Mathf.Max(0f, Time.time - _shotStartTime);

            float progress = elapsed / profile.FireMotionDuration;

            if (progress < 1f)
            {
                SetActionTime(progress);
                SetState(FireHash, _restartFire);
                _restartFire = false;
                return;
            }

            _playingFire = false;
            _restartFire = false;
        }

        // 사격 종료, 재장전 완료·취소 시 대기로 복귀합니다.
        bool shouldRun = _hasRunState && character != null && character.IsRunningMotion;

        SetState(shouldRun ? RunHash : IdleHash);
    }

    private void HandleFired(Vector3 position, float spread)
    {
        if (!_ready || weapon == null || !weapon.isActiveAndEnabled || weapon.IsReloading)
            return;

        // 연사 중에도 발사 성공 때마다 처음부터 다시 시작합니다.
        _shotStartTime = Time.time;
        _playingFire = true;
        _restartFire = true;
    }

    private void SetActionTime(float normalizedTime)
    {
        float time = Mathf.Clamp01(normalizedTime);

        handsAnimator.SetFloat(ActionTimeHash, time);
        weaponAnimator.SetFloat(ActionTimeHash, time);
    }

    private void SetState(int stateHash, bool forceRestart = false)
    {
        if (!forceRestart && _currentStateHash == stateHash)
            return;

        if (handsAnimator == null || weaponAnimator == null)
            return;

        bool enteringRun = stateHash == RunHash;
        bool leavingRun = _currentStateHash == RunHash;

        bool blendRun = !forceRestart && (enteringRun || (leavingRun && stateHash == IdleHash));

        // 손 애니메이션
        if (blendRun)
        {
            handsAnimator.CrossFadeInFixedTime(stateHash, runTransitionDuration, LayerIndex, 0f);
        }
        else
        {
            handsAnimator.Play(stateHash, LayerIndex, 0f);
        }

        // 달리기 중에는 무기 Animator의 Idle 유지
        int weaponStateHash = enteringRun ? IdleHash : stateHash;

        int previousWeaponStateHash = leavingRun ? IdleHash : _currentStateHash;

        if (forceRestart || previousWeaponStateHash != weaponStateHash)
        {
            weaponAnimator.Play(weaponStateHash, LayerIndex, 0f);
        }

        _currentStateHash = stateHash;
    }

    private static void ConfigureAnimator(Animator target, RuntimeAnimatorController controller)
    {
        target.runtimeAnimatorController = controller;
        target.applyRootMotion = false;
        target.updateMode = AnimatorUpdateMode.Normal;
        target.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        target.speed = 1f;

        // Controller 교체 시에만 초기화합니다.
        target.Rebind();
    }

    private static bool ValidateAnimator(Animator target)
    {
        if (!target.HasState(LayerIndex, IdleHash) ||
            !target.HasState(LayerIndex, FireHash) ||
            !target.HasState(LayerIndex, ReloadHash) ||
            !target.HasState(LayerIndex, EmptyReloadHash))
        {
            return false;
        }

        // 초기 연결 때만 검사합니다.
        for (int i = 0; i < target.parameterCount; i++)
        {
            AnimatorControllerParameter parameter =
                target.GetParameter(i);

            if (parameter.nameHash == ActionTimeHash &&
                parameter.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }

    private void Unsubscribe()
    {
        if (_subscribedWeapon != null)
            _subscribedWeapon.Fired -= HandleFired;

        _subscribedWeapon = null;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "무기 애니메이션 참조를 확인하세요. " +
            "두 Controller 모두 Base Layer에 Idle/Fire/Reload/EmptyReload와 " +
            "Float 파라미터 ActionTime이 필요합니다.",
            this);
    }
}