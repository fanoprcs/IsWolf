using UnityEngine;

/// <summary>
/// 場景畫面的共用基底：把內容建在 UiRoot 的共用圖層，場景卸載時自動清除，視窗尺寸改變時重新排版。
/// </summary>
public abstract class UiScreen : MonoBehaviour
{
    private readonly System.Collections.Generic.List<RectTransform> _roots = new System.Collections.Generic.List<RectTransform>();

    protected RectTransform NewRoot(UiLayer layer, string rootName)
    {
        RectTransform rt = UiKit.Fill(UiKit.Node(UiRoot.Layer(layer), rootName));
        _roots.Add(rt);
        return rt;
    }

    protected virtual void OnEnable()
    {
        UiRoot.Resized += Layout;
    }

    protected virtual void OnDisable()
    {
        UiRoot.Resized -= Layout;
    }

    protected virtual void OnDestroy()
    {
        foreach (RectTransform rt in _roots)
        {
            if (rt != null) Destroy(rt.gameObject);
        }
        _roots.Clear();
    }

    /// <summary>依目前邏輯解析度重新排版。</summary>
    protected virtual void Layout() { }
}
