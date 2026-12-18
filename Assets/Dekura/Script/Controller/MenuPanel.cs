using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasGroup))]
public class MenuPanel : MonoBehaviour
{
    public GameObject firstSelected;   // このパネルで最初に選ぶボタン
    public Button cancelButton;        // Aで押す「閉じる/いいえ」ボタン(空ならパネルを非表示にする)
    public UnityEvent onCancel;        // ルートパネル用: Aを押したときの処理

    [HideInInspector] public GameObject returnTarget; // 子を開く直前に選んでいたボタン
    public CanvasGroup Group => GetComponent<CanvasGroup>();

    // 表示/非表示に合わせて自動でスタックへ出し入れする
    void OnEnable()
    {
        if (PadMenuManager.Instance != null) PadMenuManager.Instance.Register(this);
    }

    void OnDisable()
    {
        if (PadMenuManager.Instance != null) PadMenuManager.Instance.Unregister(this);
    }

    // 選択に使えるボタンか(表示中・有効・操作可能)
    // CanvasGroupの反映は1フレーム遅れるため、IsInteractable()ではなくボタン自身の設定で判定する
    public static bool IsUsable(GameObject go)
    {
        if (go == null) return false;
        var s = go.GetComponent<Selectable>();
        return s != null && s.isActiveAndEnabled && s.interactable;
    }

    // 操作できる最初のボタン。firstSelectedが非表示などで使えない場合は子から探す。
    // 1つも無ければnullを返す(Updateが毎フレーム再試行する)
    public GameObject FirstInteractable()
    {
        if (IsUsable(firstSelected)) return firstSelected;

        foreach (var s in GetComponentsInChildren<Selectable>())
            if (s.isActiveAndEnabled && s.interactable) return s.gameObject;

        return null;
    }
}
