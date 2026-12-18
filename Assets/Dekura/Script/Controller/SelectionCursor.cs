using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class SelectionCursor : MonoBehaviour
{
    [SerializeField] Sprite sprite;
    [SerializeField] Vector2 size = new(32, 32);
    [SerializeField] Vector2 offset = new(-8, 0);  // ボタン左端からのずらし量(Xがマイナスで左へ)

    Image image;
    RectTransform rect;
    readonly Vector3[] corners = new Vector3[4];

    void Awake()
    {
        Apply();
        image.raycastTarget = false;
    }

    void OnValidate() { if (isActiveAndEnabled) Apply(); }

    void Apply()
    {
        image = GetComponent<Image>();
        rect = (RectTransform)transform;
        image.sprite = sprite;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);   // 右端中央を基準にする
        rect.sizeDelta = size;
    }

    void LateUpdate()
    {
        var es = EventSystem.current;
        var go = es != null ? es.currentSelectedGameObject : null;
        bool show = go != null && go.GetComponent<Selectable>() != null;

        image.enabled = show;
        if (!show) return;

        ((RectTransform)go.transform).GetWorldCorners(corners);
        rect.position = (corners[0] + corners[1]) * 0.5f;  // ボタン左辺の中央
        rect.anchoredPosition += offset;
    }
}
