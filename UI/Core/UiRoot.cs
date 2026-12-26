using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>介面圖層（由下到上）。</summary>
public enum UiLayer
{
    Backdrop,
    Names,
    Hud,
    Panel,
    Meeting,
    Modal,
    Toast,
    Cover,
    Connection,
    Tooltip
}

/// <summary>
/// 全遊戲共用的介面根節點（第一個場景載入前就建立，跨場景常駐）：
/// - 所有畫布使用同一個整數倍率，介面像素與美術素材 1:1，不會出現模糊或粗細不一的像素。
/// - 背景、載入畫面、轉場、提示與連線狀態都掛在這裡，因此切換場景時永遠有完整畫面，沒有任何白底或空白格。
/// - 提供唯一的 EventSystem 與 AudioListener。
/// </summary>
[DefaultExecutionOrder(-500)]
public class UiRoot : MonoBehaviour
{
    public static UiRoot Instance { get; private set; }
    public static int Scale { get; private set; }
    /// <summary>邏輯解析度（以介面像素計），保證為偶數。</summary>
    public static Vector2Int Size { get; private set; }
    public static event Action Resized;

    /// <summary>最近的操作是否為鍵盤（決定是否顯示聚焦框）。</summary>
    public static bool KeyboardMode { get; private set; }

    public static bool PointerOverUi
    {
        get { return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(); }
    }

    private const int MinLogicalWidth = 512;
    private const int MinLogicalHeight = 340;

    private readonly Dictionary<UiLayer, RectTransform> _safe = new Dictionary<UiLayer, RectTransform>();
    private readonly Dictionary<UiLayer, RectTransform> _full = new Dictionary<UiLayer, RectTransform>();
    private readonly List<CanvasScaler> _scalers = new List<CanvasScaler>();
    private Vector2Int _screen;
    private bool _cursorHand;
    private Vector3 _lastMouse;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("UiRoot");
        DontDestroyOnLoad(go);
        go.AddComponent<UiRoot>();
    }

    private void Awake()
    {
        Instance = this;
        ComputeScale();
        foreach (UiLayer layer in Enum.GetValues(typeof(UiLayer))) CreateCanvas(layer);

        GameObject es = new GameObject("EventSystem");
        es.transform.SetParent(transform, false);
        es.AddComponent<EventSystem>().sendNavigationEvents = true;
        es.AddComponent<StandaloneInputModule>();

        Sfx.Initialize(transform);
        gameObject.AddComponent<MenuBackdrop>();
        gameObject.AddComponent<LoadingScreen>();
        gameObject.AddComponent<ScreenFx>();
        gameObject.AddComponent<ToastLayer>();
        gameObject.AddComponent<TooltipLayer>();
        gameObject.AddComponent<ConnectionGuard>();
        gameObject.AddComponent<FocusFrame>();
        gameObject.AddComponent<Settings>();
        gameObject.AddComponent<EscapeListener>();
        ApplyCursor(false);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    /// <summary>這些視窗跨場景常駐、內容卻依場景而定（例如「離開房間」與「離開對局」），換場時在遮幕後收掉。</summary>
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ConfirmDialog.Dismiss();
        GuidePanel.Dismiss();
        Settings.Dismiss();
    }

    /// <summary>內容用的安全區：邏輯像素座標、尺寸為偶數。</summary>
    public static RectTransform Layer(UiLayer layer)
    {
        return Instance._safe[layer];
    }

    /// <summary>覆蓋整個螢幕（含非整數倍率剩餘邊緣）的區域，供背景與遮罩使用。</summary>
    public static RectTransform FullLayer(UiLayer layer)
    {
        return Instance._full[layer];
    }

    public static Canvas CanvasOf(UiLayer layer)
    {
        return Instance._full[layer].GetComponentInParent<Canvas>();
    }

    /// <summary>取得任一介面元件在安全區座標中的範圍（左下原點）。</summary>
    public static Rect LogicalRect(RectTransform rt)
    {
        rt.GetWorldCorners(Corners);
        return Rect.MinMaxRect(
            Mathf.Round(Corners[0].x / Scale), Mathf.Round(Corners[0].y / Scale),
            Mathf.Round(Corners[2].x / Scale), Mathf.Round(Corners[2].y / Scale));
    }

    private static readonly Vector3[] Corners = new Vector3[4];

    private void CreateCanvas(UiLayer layer)
    {
        GameObject go = new GameObject("Canvas_" + layer);
        go.layer = 5;
        go.transform.SetParent(transform, false);
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.pixelPerfect = true;
        canvas.sortingOrder = layer == UiLayer.Backdrop ? -100 : (int)layer * 10;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.referencePixelsPerUnit = WhArt.Ppu;
        scaler.scaleFactor = Scale;
        _scalers.Add(scaler);
        if (layer != UiLayer.Names && layer != UiLayer.Backdrop && layer != UiLayer.Tooltip) go.AddComponent<GraphicRaycaster>();

        RectTransform full = UiKit.Node(go.transform, "Full");
        full.anchorMin = Vector2.zero;
        full.anchorMax = Vector2.one;
        full.offsetMin = Vector2.zero;
        full.offsetMax = Vector2.zero;
        _full[layer] = full;

        RectTransform safe = UiKit.Node(go.transform, "Safe");
        safe.anchorMin = safe.anchorMax = safe.pivot = Vector2.zero;
        safe.anchoredPosition = Vector2.zero;
        safe.sizeDelta = Size;
        _safe[layer] = safe;
    }

    private void ComputeScale()
    {
        _screen = new Vector2Int(Screen.width, Screen.height);
        Scale = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min((float)_screen.x / MinLogicalWidth, (float)_screen.y / MinLogicalHeight)));
        Size = new Vector2Int((_screen.x / Scale) & ~1, (_screen.y / Scale) & ~1);
    }

    private void Update()
    {
        if (Screen.width != _screen.x || Screen.height != _screen.y)
        {
            ComputeScale();
            foreach (CanvasScaler s in _scalers) s.scaleFactor = Scale;
            foreach (RectTransform rt in _safe.Values) rt.sizeDelta = Size;
            ApplyCursor(_cursorHand);
            if (Resized != null) Resized();
        }

        if ((Input.mousePosition - _lastMouse).sqrMagnitude > 4f || Input.GetMouseButtonDown(0)) KeyboardMode = false;
        _lastMouse = Input.mousePosition;
        if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow) ||
            Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.RightArrow)) KeyboardMode = true;
        if (Input.GetKeyDown(KeyCode.Tab)) FocusNext(Input.GetKey(KeyCode.LeftShift));
    }

    /// <summary>Tab 鍵在可用的控制項之間移動焦點。</summary>
    private static void FocusNext(bool backwards)
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;
        GameObject cur = es.currentSelectedGameObject;
        Selectable sel = cur != null ? cur.GetComponent<Selectable>() : null;
        List<Selectable> order = Reachable();
        if (order.Count == 0) return;
        int i = sel != null ? order.IndexOf(sel) : -1;
        i = i < 0 ? 0 : (i + (backwards ? order.Count - 1 : 1)) % order.Count;
        order[i].Select();
    }

    /// <summary>目前最上層畫布中可操作的控制項，由上而下、由左而右排序。</summary>
    private static List<Selectable> Reachable()
    {
        List<Selectable> list = new List<Selectable>();
        int top = int.MinValue;
        foreach (Selectable s in Selectable.allSelectablesArray)
        {
            if (!s.IsActive() || !s.IsInteractable() || s is Scrollbar) continue;
            Canvas c = s.GetComponentInParent<Canvas>();
            if (c == null || c.sortingOrder < top) continue;
            if (c.sortingOrder > top)
            {
                list.Clear();
                top = c.sortingOrder;
            }
            list.Add(s);
        }
        list.Sort((a, b) =>
        {
            Vector3 pa = a.transform.position, pb = b.transform.position;
            return Mathf.Abs(pa.y - pb.y) > 6f * Scale ? pb.y.CompareTo(pa.y) : pa.x.CompareTo(pb.x);
        });
        return list;
    }

    /// <summary>像素游標：一般箭頭／可點擊時的手形，尺寸跟隨介面倍率。</summary>
    public static void SetHandCursor(bool hand)
    {
        if (Instance != null && Instance._cursorHand != hand) Instance.ApplyCursor(hand);
    }

    private void ApplyCursor(bool hand)
    {
        _cursorHand = hand;
        int s = Mathf.Clamp(Scale, 1, 4);
        Texture2D tex = Resources.Load<Texture2D>("WH/Cursors/" + (hand ? "hand_" : "arrow_") + s);
        if (tex != null) Cursor.SetCursor(tex, hand ? new Vector2(5f * s, 1f * s) : new Vector2(s, s), CursorMode.Auto);
    }

    /// <summary>取消目前的 UI 選取（避免空白鍵／Enter 誤觸剛點過的按鈕）。</summary>
    public static void ClearSelection()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }
}
