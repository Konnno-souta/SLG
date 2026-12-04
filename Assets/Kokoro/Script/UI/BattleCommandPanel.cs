using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public sealed class BattleCommandPanel : MonoBehaviour
{
    [Header("UI参照")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private Button attackButton;
    [SerializeField] private Button skillButton;
    [SerializeField] private Button waitButton;
    [SerializeField] private Button cancelButton;

    [Header("グリッド入力")]
    [SerializeField] private GridClickInput gridInput;

    public event Action AttackRequested;
    public event Action SkillRequested;
    public event Action WaitRequested;
    public event Action CancelRequested;

    public bool IsOpen =>
        panelRoot != null &&
        panelRoot.activeSelf;

    private void Awake()
    {
        if (panelRoot == null ||
            attackButton == null ||
            skillButton == null ||
            waitButton == null ||
            cancelButton == null ||
            gridInput == null)
        {
            Debug.LogError(
                "BattleCommandPanelの参照が不足しています。",
                this
            );

            enabled = false;
            return;
        }

        attackButton.interactable = true;
        skillButton.interactable = false;
        waitButton.interactable = true;
        cancelButton.interactable = true;

        // ボタンイベント登録
        attackButton.onClick.AddListener(OnAttackClicked);
        skillButton.onClick.AddListener(OnSkillClicked);
        waitButton.onClick.AddListener(OnWaitClicked);
        cancelButton.onClick.AddListener(OnCancelClicked);

        panelRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (attackButton != null)
            attackButton.onClick.RemoveListener(OnAttackClicked);

        if (skillButton != null)
            skillButton.onClick.RemoveListener(OnSkillClicked);

        if (waitButton != null)
            waitButton.onClick.RemoveListener(OnWaitClicked);

        if (cancelButton != null)
            cancelButton.onClick.RemoveListener(OnCancelClicked);
    }

    public void Show()
    {
        if (!enabled || panelRoot == null)
            return;

        // UI操作中はグリッドを動かさない
        gridInput.SetGridInputEnabled(false);

        // スキルの選択処理が登録されている場合に有効化
        skillButton.interactable = SkillRequested != null;

        panelRoot.SetActive(true);

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);

            EventSystem.current.SetSelectedGameObject(
                waitButton.gameObject
            );
        }
    }

    public void Hide()
    {
        if (panelRoot == null)
            return;

        if (EventSystem.current != null)
        {
            GameObject current =
                EventSystem.current.currentSelectedGameObject;

            if (current != null &&
                current.transform.IsChildOf(panelRoot.transform))
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        panelRoot.SetActive(false);

        if (gridInput != null)
        {
            gridInput.SetGridInputEnabled(true);
        }
    }

    private void OnAttackClicked()
    {
        if (!IsOpen)
            return;

        AttackRequested?.Invoke();
    }

    private void OnSkillClicked()
    {
        if (!IsOpen || !skillButton.interactable)
            return;

        SkillRequested?.Invoke();
    }

    private void OnWaitClicked()
    {
        if (!IsOpen)
            return;

        WaitRequested?.Invoke();
    }

    private void OnCancelClicked()
    {
        if (!IsOpen)
            return;

        CancelRequested?.Invoke();
    }
}