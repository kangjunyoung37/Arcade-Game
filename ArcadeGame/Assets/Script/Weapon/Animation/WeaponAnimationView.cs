using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class WeaponAnimationView : MonoBehaviour
{
    private const int BaseLayer = 0;

    private static readonly int IdleHash = Animator.StringToHash("Base Layer.Idle");

    private static readonly int FireHash = Animator.StringToHash("Base Layer.Fire");

    private static readonly int ReloadHash = Animator.StringToHash("Base Layer.Reload");

    private static readonly int EmptyReloadHash = Animator.StringToHash("Base Layer.EmptyReload");

    private static readonly int ActionTimeHash = Animator.StringToHash("ActionTime");

    private Animator _animator;
    private int _currentStateHash;
    private bool _configured;

    public bool IsReady =>
        _configured &&
        isActiveAndEnabled &&
        _animator != null &&
        _animator.isActiveAndEnabled;

    private void Awake()
    {
        TryGetComponent(out _animator);

        _configured =
            _animator != null &&
            _animator.runtimeAnimatorController != null &&
            _animator.HasState(BaseLayer, IdleHash) &&
            _animator.HasState(BaseLayer, FireHash) &&
            _animator.HasState(BaseLayer, ReloadHash) &&
            _animator.HasState(BaseLayer, EmptyReloadHash) &&
            HasActionTimeParameter();

        if (!_configured)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }

        _animator.applyRootMotion = false;
        _animator.updateMode = AnimatorUpdateMode.Normal;
    }

    private void OnEnable()
    {
        if (!_configured)
            return;

        _currentStateHash = 0;

        PlayIdle();
    }

    public void PlayFire()
    {
        if (!IsReady)
            return;

        _animator.SetFloat(ActionTimeHash, 0f);

        // 연사 시에도 매번 처음부터 재생
        _animator.Play(FireHash, BaseLayer, 0f);

        _currentStateHash = FireHash;
    }

    public void PlayReload(bool emptyChamber, float progress)
    {
        if (!IsReady)
            return;

        int targetHash = emptyChamber ? EmptyReloadHash : ReloadHash;

        float normalizedTime = Mathf.Clamp01(progress);

        _animator.SetFloat(ActionTimeHash, normalizedTime);

        if (_currentStateHash == targetHash)
            return;

        _animator.Play(targetHash, BaseLayer, normalizedTime);
        _currentStateHash = targetHash;
    }

    public void SetActionTime(float progress)
    {
        if (!IsReady)
            return;

        _animator.SetFloat(ActionTimeHash, Mathf.Clamp01(progress));
    }

    public void PlayIdle()
    {
        if (!IsReady || _currentStateHash == IdleHash)
            return;

        _animator.SetFloat(ActionTimeHash, 0f);

        _animator.Play(IdleHash, BaseLayer, 0f);

        _currentStateHash = IdleHash;
    }

    private bool HasActionTimeParameter()
    {
        for (int i = 0; i < _animator.parameterCount; i++)
        {
            AnimatorControllerParameter parameter = _animator.GetParameter(i);

            if (parameter.nameHash == ActionTimeHash && parameter.type == AnimatorControllerParameterType.Float)
            {
                return true;
            }
        }

        return false;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "WeaponAnimationView 설정을 확인하세요.\n" +
            "States : Idle, Fire, Reload, EmptyReload\n" +
            "Float Parameter : ActionTime",
            this);
    }
}