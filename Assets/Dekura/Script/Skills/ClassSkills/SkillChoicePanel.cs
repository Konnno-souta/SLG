using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 戦技ボタンを押したとき、使えるスキルが複数ある場合の選択リスト。
// (固有スキル + クラススキル2つ で最大3つ)
// ボタンのプレハブから、スキルの数だけボタンを並べる。
public sealed class SkillChoicePanel : MonoBehaviour
{
    public struct Entry
    {
        public string Id;
        public string Name;
        public bool Usable;
    }

    [Header("ボタンを並べる親(VerticalLayoutGroup推奨)")]
    [SerializeField] private RectTransform container;

    [Header("ボタンのプレハブ(子にTextMeshProのテキストを持つこと)")]
    [SerializeField] private Button buttonPrefab;

    private readonly List<GameObject> spawned = new List<GameObject>();

    public bool IsOpen { get; private set; }

    public void Show(IReadOnlyList<Entry> entries, Action<string> onChosen)
    {
        Clear();

        foreach (Entry e in entries)
        {
            Button b = Instantiate(buttonPrefab, container);

            TMP_Text label = b.GetComponentInChildren<TMP_Text>();

            if (label != null) label.text = e.Name;

            // 使えないスキルは押せない(グレー表示)
            b.interactable = e.Usable;

            string id = e.Id;

            b.onClick.AddListener(() => onChosen(id));

            spawned.Add(b.gameObject);
        }

        gameObject.SetActive(true);
        IsOpen = true;
    }

    public void Hide()
    {
        Clear();
        gameObject.SetActive(false);
        IsOpen = false;
    }

    private void Clear()
    {
        foreach (GameObject g in spawned)
        {
            if (g != null) Destroy(g);
        }

        spawned.Clear();
    }
}
