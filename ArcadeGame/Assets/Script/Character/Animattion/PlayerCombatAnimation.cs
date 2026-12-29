using UnityEngine;

[DefaultExecutionOrder(200)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerWeapon))]
[RequireComponent(typeof(Character))]
public sealed class PlayerCombatAnimation : MonoBehaviour
{
    private const string UpperLayerName = "UpperBody";
    private const string FireLayerName = "FireAdditive";
    private const float Epsilon = 0.0001f;

    private static readonly int EmptyHash = Animator.StringToHash("UpperBody.Empty");
    private static readonly int FireHash = Animator.StringToHash("FireAdditive.Fire");
    private static readonly int ActionTimeHash = Animator.StringToHash("ActionTime");
    private static readonly int ReloadHash = Animator.StringToHash("UpperBody.Reload");
    private static readonly int EmptyReloadHash = Animator.StringToHash("UpperBody.EmptyReload");
    private static readonly int DrawHash = Animator.StringToHash("UpperBody.Draw");

    [Header("References")]
    [SerializeField] private Animator characterAnimator;
    
    [Header("Weapon Animation")]
    [SerializeField]
    private WeaponAnimationView weaponAnimation;

    [Header("Fire Animation")]
    [Tooltip("사격 애니메이션 한 번의 재생 시간")]
    [SerializeField, Min(0.01f)]
    private float fireMotionDuration = 0.15f;

    [Tooltip("사격 애니메이션 진입 시간")]
    [SerializeField, Min(0f)]
    private float fireBlendIn = 0.03f;

    [Tooltip("사격 종료 후 기본 자세 복귀 시간")]
    [SerializeField, Min(0f)]
    private float fireBlendOut = 0.1f;

    [Header("Reload Animation")]

    [Tooltip("재장전 애니메이션 진입 시간")]
    [SerializeField, Min(0f)]
    private float reloadBlendIn = 0.12f;

    [Tooltip("재장전 완료 및 취소 시 복귀 시간")]
    [SerializeField, Min(0f)]
    private float reloadBlendOut = 0.15f;

    private PlayerWeapon _weapon;
    private Character _character;
    private RuntimeAnimatorController _defaultController;
    private RuntimeAnimatorController _baseController;
    private int _upperLayerIndex;
    private int _fireLayerIndex;
    private int _currentReloadHash;
    private int _drawStartFrame = -1;
    private System.Action _changeDrawModel;
    private bool _configured;
    private bool _isFiring;
    private bool _isReloading;
    private float _shotStartTime;
    private float _currentLayerWeight;


    public bool IsPlayingReload => _isReloading;
    public bool IsPlayingFire => _isFiring;

    private void Awake()
    {
        TryGetComponent(out _weapon);
        TryGetComponent(out _character);

        if (_weapon == null ||
            _character == null ||
            characterAnimator == null ||
            characterAnimator.runtimeAnimatorController == null)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }
        
        _defaultController = characterAnimator.runtimeAnimatorController;

        _baseController = _defaultController is AnimatorOverrideController overrideController ? overrideController.runtimeAnimatorController : _defaultController;
        // 레이어 인덱스 캐싱
        _upperLayerIndex = characterAnimator.GetLayerIndex(UpperLayerName);

        _fireLayerIndex = characterAnimator.GetLayerIndex(FireLayerName);

        _configured =
            _upperLayerIndex >= 0 &&
            _fireLayerIndex >= 0 &&

            characterAnimator.HasState(_upperLayerIndex, EmptyHash) &&
            characterAnimator.HasState(_upperLayerIndex, ReloadHash) &&
            characterAnimator.HasState(_upperLayerIndex, EmptyReloadHash) &&
            characterAnimator.HasState(_upperLayerIndex, DrawHash) &&

            characterAnimator.HasState(_fireLayerIndex, FireHash) &&
            HasFloatParameter(ActionTimeHash);

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (!_configured)
            return;

        ResetAnimation();

        _weapon.Fired += HandleFired;
    }

    private void OnDisable()
    {
        if (_weapon != null)
            _weapon.Fired -= HandleFired;

        if (_configured)
            ResetAnimation();
    }

    private void Update()
    {
        if (!_configured)
            return;

        if (characterAnimator == null || !characterAnimator.isActiveAndEnabled || _weapon == null || !_weapon.isActiveAndEnabled)
        {
            if (_drawStartFrame >= 0)
                FinishDraw();
            return;
        }

        float deltaTime = Time.deltaTime;

        if (deltaTime <= Epsilon)
            return;

        if (!_weapon.IsDrawing && _drawStartFrame >= 0)
            FinishDraw();

        if (_weapon.IsDrawing)
        {
            UpdateDrawAnimation();
            return;
        }

        bool canAnimate =
            _weapon != null &&
            _character != null &&
            _weapon.isActiveAndEnabled &&
            _character.isActiveAndEnabled &&
            !_character.IsDodging;

        // 캐릭터 또는 무기가 비활성화된 경우
        if (!canAnimate)
        {
            _isFiring = false;
            _isReloading = false;

            if (_currentLayerWeight > Epsilon ||
                _currentReloadHash != 0)
            {
                UpdateLayerWeight(deltaTime);
            }

            return;
        }

        // 1순위 : 재장전
        if (_weapon.IsReloading)
        {
            UpdateReloadAnimation();
            UpdateLayerWeight(deltaTime);
            return;
        }

        // 재장전 완료 또는 취소
        if (_isReloading)
        {
            _isReloading = false;
        }

        // 달리는 동안 사격 모션 종료
        if (_character.IsRunning)
        {
            _isFiring = false;
        }

        // 2순위 : 사격
        if (_isFiring)
        {
            UpdateFireAnimation();
        }

        // 모든 동작 및 블렌딩이 끝난 경우
        if (!_isFiring && _currentLayerWeight <= Epsilon && _currentReloadHash == 0)
        {
            return;
        }

        UpdateLayerWeight(deltaTime);
    }
    public void PlayDraw() => PlayDraw(null);

    public void PlayDraw(System.Action changeModel)
    {
        if (!_configured ||
            !isActiveAndEnabled ||
            characterAnimator == null ||
            !characterAnimator.isActiveAndEnabled ||
            _weapon == null ||
            !_weapon.isActiveAndEnabled ||
            _weapon.IsReloading ||
            _weapon.IsDrawing)
        {
            changeModel?.Invoke();
            return;
        }

        ResetAnimation();
        _changeDrawModel = changeModel;
        _weapon.IsDrawing = true;
        _drawStartFrame = Time.frameCount;

        characterAnimator.SetLayerWeight(_fireLayerIndex, 0f);
        characterAnimator.SetLayerWeight(_upperLayerIndex, 0.001f);

        characterAnimator.Play(DrawHash, _upperLayerIndex, 0f);
    }
    private void UpdateDrawAnimation()
    {
        if (Time.frameCount == _drawStartFrame)
            return;

        AnimatorStateInfo state = characterAnimator.GetCurrentAnimatorStateInfo(_upperLayerIndex);

        if (state.fullPathHash != DrawHash)
        {
            FinishDraw();
            return;
        }

        float t = Mathf.Clamp01(state.normalizedTime);
        // 총이 등에 놓이고 오른손을 편 순간에만 모델을 교체합니다.
        if (t >= 0.48f)
            CommitDrawModel();

        // 하체와 기본 조준은 계속 재생되므로 현재 자세에 맞춰 가중치를 보간합니다.
        float enter = Mathf.SmoothStep(0f, 1f, t / 0.10f);
        float exit = Mathf.SmoothStep(0f, 1f, (1f - t) / 0.15f);
        characterAnimator.SetLayerWeight(_upperLayerIndex, enter * exit);
        if (t >= 1f)
            FinishDraw();
    }

    private void CommitDrawModel()
    {
        var change = _changeDrawModel;
        _changeDrawModel = null;
        change?.Invoke();
    }
    private void FinishDraw()
    {
        _drawStartFrame = -1;
        CommitDrawModel();
        if (_weapon != null)
            _weapon.IsDrawing = false;

        _currentLayerWeight = 0f;

        if (characterAnimator == null || !characterAnimator.isActiveAndEnabled)
            return;

        characterAnimator.SetLayerWeight(_upperLayerIndex, 0f);

        characterAnimator.Play(EmptyHash, _upperLayerIndex, 0f);
    }
    private void HandleFired(Vector3 shotPosition, float shotSpread)
    {
        if (!_configured ||
            characterAnimator == null ||
            !characterAnimator.isActiveAndEnabled ||
            _weapon == null ||
            _weapon.IsReloading)
        {
            return;
        }

        // 재장전 복귀 블렌딩 중 사격하는 경우
        if (_currentReloadHash != 0)
        {
            _currentLayerWeight = 0f;

            characterAnimator.SetLayerWeight(_upperLayerIndex, 0f);

            characterAnimator.Play(EmptyHash, _upperLayerIndex, 0f);
        }

        _isReloading = false;
        _currentReloadHash = 0;

        _shotStartTime = Time.time;
        _isFiring = true;

        // 반동 애니메이션 진행률 초기화
        characterAnimator.SetFloat(ActionTimeHash, 0f);

        // 사격 전용 Additive 레이어에서 재생
        characterAnimator.Play(FireHash, _fireLayerIndex, 0f);

        // 총기 애니메이션 동기화
        if (weaponAnimation != null)
            weaponAnimation.PlayFire();

        // 즉시 반동을 적용하는 경우
        if (fireBlendIn <= Epsilon)
        {
            _currentLayerWeight = 1f;

            characterAnimator.SetLayerWeight(_fireLayerIndex, 1f);
        }
    }

    private void UpdateFireAnimation()
    {
        float elapsedTime = Time.time - _shotStartTime;

        float progress = Mathf.Clamp01(elapsedTime / Mathf.Max(Epsilon, fireMotionDuration));

        // 캐릭터 진행률
        characterAnimator.SetFloat(ActionTimeHash, progress);

        // 총기 진행률
        if (weaponAnimation != null)
            weaponAnimation.SetActionTime(progress);

        if (progress >= 1f)
        {
            _isFiring = false;
        }
    }

    private void UpdateLayerWeight(float deltaTime)
    {
        bool hasAction = _isFiring || _isReloading;

        bool useReloadLayer = _isReloading || _currentReloadHash != 0;

        float targetWeight = hasAction ? 1f : 0f;

        float blendDuration;

        // 재장전 레이어
        if (useReloadLayer)
        {
            blendDuration = _isReloading ? reloadBlendIn : reloadBlendOut;
        }
        // 사격 레이어
        else
        {
            blendDuration = _isFiring ? fireBlendIn : fireBlendOut;
        }

        // 레이어 가중치 계산
        if (blendDuration <= Epsilon)
        {
            _currentLayerWeight = targetWeight;
        }
        else
        {
            _currentLayerWeight = Mathf.MoveTowards(_currentLayerWeight, targetWeight, deltaTime / blendDuration);
        }

        // 재장전 Override Layer
        float reloadWeight = useReloadLayer ? _currentLayerWeight : 0f;

        // 사격 Additive Layer
        float fireWeight = useReloadLayer ? 0f : _currentLayerWeight;
        characterAnimator.SetLayerWeight(_upperLayerIndex, reloadWeight);
        characterAnimator.SetLayerWeight(_fireLayerIndex, fireWeight);

        // 모든 애니메이션 및 블렌딩 종료
        if (!hasAction && _currentLayerWeight <= Epsilon)
        {
            _currentLayerWeight = 0f;
            _currentReloadHash = 0;

            characterAnimator.SetLayerWeight(_upperLayerIndex, 0f);

            characterAnimator.SetLayerWeight(_fireLayerIndex, 0f);

            characterAnimator.Play(EmptyHash, _upperLayerIndex, 0f);

            characterAnimator.SetFloat(ActionTimeHash, 0f);

            if (weaponAnimation != null)
                weaponAnimation.PlayIdle();
        }
    }

    private void ResetAnimation()
    {
        _drawStartFrame = -1;
        CommitDrawModel();
        if (_weapon != null)
            _weapon.IsDrawing = false;
        _isFiring = false;
        _isReloading = false;

        _currentReloadHash = 0;
        _currentLayerWeight = 0f;
        _shotStartTime = 0f;

        if (weaponAnimation != null)
            weaponAnimation.PlayIdle();

        if (characterAnimator == null || !characterAnimator.isActiveAndEnabled)
        {
            return;
        }

        // 모든 상체 레이어 초기화
        characterAnimator.SetLayerWeight(_upperLayerIndex, 0f);
        characterAnimator.SetLayerWeight(_fireLayerIndex, 0f);
        characterAnimator.SetFloat(ActionTimeHash, 0f);
        characterAnimator.Play(EmptyHash, _upperLayerIndex, 0f);
        characterAnimator.Play(FireHash, _fireLayerIndex, 0f);
    }

    private bool HasFloatParameter(int parameterHash)
    {
        for (int i = 0;i < characterAnimator.parameterCount; i++)
        {
            AnimatorControllerParameter parameter = characterAnimator.GetParameter(i);

            if (parameter.nameHash == parameterHash && parameter.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }
    private void UpdateReloadAnimation()
    {
        bool emptyChamber = _weapon.ReloadStartedWithEmptyChamber;

        int targetHash = emptyChamber ? EmptyReloadHash : ReloadHash;

        float progress = _weapon.ReloadProgress;

        // 재장전 시작 또는 상태 변경
        if (!_isReloading || _currentReloadHash != targetHash)
        {
            _isFiring = false;
            _isReloading = true;

            _currentReloadHash = targetHash;
            _currentLayerWeight = 0f;

            // 사격 반동 레이어 종료
            characterAnimator.SetLayerWeight(_fireLayerIndex, 0f);

            // 재장전 애니메이션 시작
            characterAnimator.Play(targetHash, _upperLayerIndex, progress);
        }

        // 캐릭터 재장전 진행률
        characterAnimator.SetFloat(ActionTimeHash, progress);

        // 총기 애니메이션 동기화
        if (weaponAnimation != null)
        {
            weaponAnimation.PlayReload(emptyChamber, progress);
        }
    }
    public void ApplyAnimationOverride(AnimatorOverrideController controller)
    {
        if (!_configured || characterAnimator == null)
            return;

        RuntimeAnimatorController targetController = _defaultController;

        if (controller != null)
        {
            if (controller.runtimeAnimatorController == _baseController)
            {
                targetController = controller;
            }
            else
            {
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
                    Debug.LogError(
                        $"{controller.name}의 Base Controller가 일치하지 않습니다.",
                        this);
        #endif
            }
        }

        if (targetController == null)
            return;

        if (characterAnimator.runtimeAnimatorController != targetController)
        {
            characterAnimator.runtimeAnimatorController = targetController;
        }

        ResetAnimation();
    }
    public void BindWeaponAnimation(WeaponAnimationView newWeaponAnimation)
    {
        if (weaponAnimation == newWeaponAnimation)
            return;

        if (weaponAnimation != null)
            weaponAnimation.PlayIdle();

        weaponAnimation = newWeaponAnimation;

        if (weaponAnimation == null)
            return;

        weaponAnimation.PlayIdle();

        if (_weapon != null && _weapon.IsReloading)
        {
            weaponAnimation.PlayReload(
                _weapon.ReloadStartedWithEmptyChamber,
                _weapon.ReloadProgress);
        }
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "PlayerCombatAnimation 설정을 확인하세요.\n" +
            "UpperBody : Empty, Reload, EmptyReload\n" +
            "FireAdditive : Fire\n" +
            "Float Parameter : ActionTime",
            this);
    }
}