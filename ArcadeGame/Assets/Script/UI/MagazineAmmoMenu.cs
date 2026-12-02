using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MagazineAmmoMenu : MonoBehaviour
{
    private const string RightArrow = ">";
    private const string LeftArrow = "<";

    [Header("Data")]
    [SerializeField] private MagazineInventoryPresenter presenter;
    [SerializeField] private MagazinePackingController packingController;

    [Header("UI")]
    [SerializeField] private RectTransform popupRoot;

    [Tooltip("MainMenu를 연결합니다.")]
    [SerializeField] private RectTransform panel;

    [SerializeField] private Button insertButton;
    [SerializeField] private Button dismissButton;

    [Tooltip("PopupRoot 바로 아래의 AmmoSubmenu를 연결합니다.")]
    [SerializeField] private GameObject choicesRoot;

    [SerializeField] private Transform rowsRoot;
    [SerializeField] private AmmoMenuRow rowPrefab;
    [SerializeField] private TMP_Text arrowText;

    [Header("Submenu Layout")]
    [SerializeField, Min(0f)] private float rowSpacing = 2f;


    private RectTransform _submenu;
    private AmmoMenuRow[] _rows;

    private MagazineItemView _targetView;
    private MagazineItemInstance _target;
    private int _targetIndex = -1;
    private bool _ready;

    private void Awake()
    {
        _submenu = choicesRoot != null ? choicesRoot.transform as RectTransform : null;

        if (presenter == null ||
            presenter.Inventory == null ||
            packingController == null ||
            popupRoot == null ||
            panel == null ||
            insertButton == null ||
            dismissButton == null ||
            _submenu == null ||
            rowsRoot == null ||
            rowPrefab == null ||
            panel.parent != popupRoot ||
            _submenu.parent != popupRoot)
        {
            ReportConfigurationError();
            enabled = false;
            return;
        }

        MagazineInventory inventory = presenter.Inventory;
        inventory.EnsureInitialized();

        _rows = new AmmoMenuRow[inventory.AmmoStackCount];

        for (int i = 0; i < _rows.Length; i++)
        {
            _rows[i] = Instantiate(rowPrefab, rowsRoot);
            _rows[i].gameObject.SetActive(false);
        }

        // Hover뿐 아니라 클릭으로도 목록을 열 수 있습니다.
        insertButton.onClick.AddListener(ShowAmmoChoices);
        dismissButton.onClick.AddListener(Close);

        _ready = true;
        Close();
    }

    public void Open(MagazineItemView targetView, Vector2 screenPosition, Camera eventCamera)
    {
        if (!_ready || !isActiveAndEnabled)
            return;

        Close();

        if (targetView == null ||
            packingController.IsPacking ||
            ItemDrag.CurrrentlyDraggedItem != null)
        {
            return;
        }

        for (int i = 0; i < presenter.BindingCount; i++)
        {
            if (!presenter.TryGetBoundItem(i, out MagazineItemInstance item, out MagazineItemView view, out ItemDrag drag))
                continue;
            
            if (view != targetView || drag.IsDragging || item.IsReserved || item.IsFull)
                continue;    

            _targetView = view;
            _target = item;
            _targetIndex = i;
            break;
        }

        if (_target == null)
            return;

        // 같은 인벤토리 안의 다른 UI보다 앞에 표시합니다.
        transform.SetAsLastSibling();

        popupRoot.gameObject.SetActive(true);
        choicesRoot.SetActive(false);

        insertButton.interactable = HasCompatibleAmmo();

        if (arrowText != null)
            arrowText.SetText(RightArrow);

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(popupRoot, screenPosition, eventCamera, out Vector2 localPoint))
        {
            Close();
            return;
        }

        PlaceInsideBounds(panel, localPoint);
    }

    private bool HasCompatibleAmmo()
    {
        MagazineInventory inventory = presenter.Inventory;

        for (int i = 0; i < inventory.AmmoStackCount; i++)
        {
            if (inventory.TryGetAmmoStack(i, out LooseAmmoStack source) && !source.IsReserved && inventory.IsCompatibleAmmoStack(i, _target))
                return true;
        }

        return false;
    }

    private bool IsTargetValid()
    {
        if (presenter == null ||
            packingController == null ||
            packingController.IsPacking ||
            _target == null ||
            _target.IsReserved ||
            _target.IsFull ||
            _targetView == null ||
            !_targetView.isActiveAndEnabled)
        {
            return false;
        }

        return presenter.TryGetBoundItem(
                   _targetIndex,
                   out MagazineItemInstance current,
                   out MagazineItemView view,
                   out ItemDrag drag) &&
               ReferenceEquals(current, _target) &&
               view == _targetView &&
               !drag.IsDragging;
    }

    public void ShowAmmoChoices()
    {
        if (!_ready || !popupRoot.gameObject.activeSelf)
            return;

        if (!IsTargetValid())
        {
            Close();
            return;
        }

        RectTransform buttonRect =
            insertButton.transform as RectTransform;

        if (buttonRect == null)
            return;

        Vector2 rowSize = buttonRect.rect.size;

        if (rowSize.x <= 0f || rowSize.y <= 0f)
            return;

        HideRows();
        choicesRoot.SetActive(true);

        // 목록의 너비도 InsertButton과 동일하게 맞춥니다.
        _submenu.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, rowSize.x);

        MagazineInventory inventory = presenter.Inventory;
        int visibleCount = 0;

        for (int i = 0; i < inventory.AmmoStackCount; i++)
        {
            if (!inventory.TryGetAmmoStack(i, out LooseAmmoStack source) || source.IsReserved || !inventory.IsCompatibleAmmoStack(i, _target))
                continue;
            
            AmmoMenuRow row = _rows[i];

            // 활성화 후 Awake에서 캐싱한 LayoutElement를 사용합니다.
            row.gameObject.SetActive(true);
            row.SetRowSize(rowSize);
            row.Bind(this, i, source);

            visibleCount++;
        }

        if (visibleCount == 0)
        {
            choicesRoot.SetActive(false);
            insertButton.interactable = false;
            return;
        }

        // 개수 제한과 화면 높이 제한 없이 전체 목록 높이를 계산합니다.
        float height = visibleCount * rowSize.y + Mathf.Max(0, visibleCount - 1) * rowSpacing;

        _submenu.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);

        // 메뉴를 펼치는 순간에만 레이아웃을 확정합니다.
        if (rowsRoot is RectTransform contentRect)
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);

        PositionSubmenu();
        insertButton.Select();
    }

    private void PositionSubmenu()
    {
        Rect bounds = popupRoot.rect;

        Vector2 menuPosition = panel.localPosition;
        float rightX = menuPosition.x + panel.rect.width;

        bool openRight =
            rightX + _submenu.rect.width <= bounds.xMax;

        float x = openRight
            ? rightX
            : menuPosition.x - _submenu.rect.width;

        PlaceInsideBounds(
            _submenu,
            new Vector2(x, menuPosition.y));

        if (arrowText != null)
            arrowText.SetText(openRight ? RightArrow : LeftArrow);
    }

    // 두 패널은 Pivot=(0,1), Scale=(1,1,1)이어야 합니다.
    private void PlaceInsideBounds(
        RectTransform target,
        Vector2 desiredTopLeft)
    {
        Rect bounds = popupRoot.rect;
        Vector2 size = target.rect.size;

        float maxX = Mathf.Max(bounds.xMin, bounds.xMax - size.x);
        float minY = Mathf.Min(bounds.yMax, bounds.yMin + size.y);

        target.localPosition = new Vector3(
            Mathf.Clamp(desiredTopLeft.x, bounds.xMin, maxX),
            Mathf.Clamp(desiredTopLeft.y, minY, bounds.yMax),
            0f);
    }

    public void SelectAmmo(AmmoMenuRow row)
    {
        if (row == null ||
            !row.isActiveAndEnabled ||
            !IsTargetValid())
        {
            Close();
            return;
        }

        int ammoIndex = row.AmmoIndex;
        MagazineInventory inventory = presenter.Inventory;

        if (ammoIndex < 0 ||
            ammoIndex >= _rows.Length ||
            _rows[ammoIndex] != row ||
            !inventory.TryGetAmmoStack(ammoIndex, out LooseAmmoStack source) ||
            !ReferenceEquals(source, row.Source) ||
            source.IsReserved ||
            !inventory.IsCompatibleAmmoStack(ammoIndex, _target))
        {
            Close();
            return;
        }

        int magazineIndex = _targetIndex;

        Close();
        packingController.TryStartPacking(magazineIndex, ammoIndex);
    }

    private void Update()
    {
        if (!_ready || !popupRoot.gameObject.activeSelf)
            return;

        if (Input.GetKeyDown(KeyCode.Escape) ||
            ItemDrag.CurrrentlyDraggedItem != null ||
            !IsTargetValid())
        {
            Close();
        }
    }

    public void Close()
    {
        _target = null;
        _targetView = null;
        _targetIndex = -1;

        HideRows();

        if (choicesRoot != null)
            choicesRoot.SetActive(false);

        // 숨겨지는 버튼에 키보드 선택이 남지 않도록 정리합니다.
        EventSystem events = EventSystem.current;

        if (events != null &&
            popupRoot != null &&
            events.currentSelectedGameObject != null &&
            events.currentSelectedGameObject.transform.IsChildOf(popupRoot))
        {
            events.SetSelectedGameObject(null);
        }

        if (popupRoot != null)
            popupRoot.gameObject.SetActive(false);
    }

    private void HideRows()
    {
        if (_rows == null)
            return;

        for (int i = 0; i < _rows.Length; i++)
        {
            if (_rows[i] != null)
                _rows[i].gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        Close();
    }

    private void OnDestroy()
    {
        if (insertButton != null)
            insertButton.onClick.RemoveListener(ShowAmmoChoices);

        if (dismissButton != null)
            dismissButton.onClick.RemoveListener(Close);
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportConfigurationError()
    {
        Debug.LogError(
            "MagazineAmmoMenu의 참조와 계층을 확인하세요. " +
            "MainMenu와 AmmoSubmenu는 PopupRoot의 직계 자식이어야 합니다.",
            this);
    }
}