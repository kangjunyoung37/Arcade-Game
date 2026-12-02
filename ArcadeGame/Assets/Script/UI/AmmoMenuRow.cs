using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Button), typeof(LayoutElement))]
public sealed class AmmoMenuRow : MonoBehaviour
{
    private const string CountFormat = "{0}발";

    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text countText;

    private Button _button;
    private MagazineAmmoMenu _menu;
    private LooseAmmoStack _source;
    private LayoutElement _layout;
    public int AmmoIndex { get; private set; }
    public LooseAmmoStack Source => _source;

    private void Awake()
    {
        _button = GetComponent<Button>();
        _button.onClick.AddListener(HandleClick);

        if (nameText != null)
            nameText.raycastTarget = false;

        if (countText != null)
            countText.raycastTarget = false;

        _layout = GetComponent<LayoutElement>();
    }

    public void Bind(MagazineAmmoMenu menu, int ammoIndex, LooseAmmoStack source)
    {
        Unsubscribe();

        _menu = menu;
        AmmoIndex = ammoIndex;
        _source = source;

        if (_source != null)
            _source.Changed += Refresh;

        Refresh();
    }

    private void Refresh()
    {
        if (_button == null)
            return;

        bool usable = _source != null && _source.Ammo != null &&!_source.IsEmpty && !_source.IsReserved;

        _button.interactable = usable;

        if (nameText != null)
        {
            nameText.SetText(_source != null && _source.Ammo != null ? _source.Ammo.bulletName : string.Empty);
        }

        if (countText != null)
        {
            countText.SetText(CountFormat, _source != null ? _source.Count : 0);
        }
    }

    /// <summary>
    /// InsertButton과 같은 크기를 레이아웃에 요청합니다.
    /// </summary>
    public void SetRowSize(Vector2 size)
    {
        if (_layout == null)
            return;

        _layout.ignoreLayout = false;

        _layout.minWidth = size.x;
        _layout.preferredWidth = size.x;
        _layout.flexibleWidth = 0f;

        _layout.minHeight = size.y;
        _layout.preferredHeight = size.y;
        _layout.flexibleHeight = 0f;
    }
    
    private void HandleClick()
    {
        if (_menu != null)
            _menu.SelectAmmo(this);
    }

    private void OnDisable()
    {
        Unsubscribe();
        _menu = null;
        _source = null;
    }

    private void Unsubscribe()
    {
        if (_source != null)
            _source.Changed -= Refresh;
    }

    private void OnDestroy()
    {
        if (_button != null)
            _button.onClick.RemoveListener(HandleClick);
    }
}