
using System;
using System.Collections.Generic;
using Title;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Button = UnityEngine.UI.Button;

public interface ICloseButton
{
    public void InitCloseButton(
        Title_ButtonAction act)
    { }
}

namespace Title
{
    [Serializable]
    public class Action
    {
        public Button button;
        public GameObject window;

        // 第18段階で追加。
        // セーブ画面ではNewGameかContinueを指定。
        // それ以外の画面はNoneのままでOK。
        public TitleSlotOpenMode slotMode =
            TitleSlotOpenMode.None;
    }

    public class Title_ButtonAction : MonoBehaviour
    {
        [SerializeField] private Transform t;
        [SerializeField] private List<Action> buttons = new();

        public bool isOpen
        {
            get;
            private set;
        } = false;

        //----------------------------------------------------------------//

        private GameObject openingWindow;

        private void Awake()
        {
            foreach (var b in buttons)
            {
                b.button.onClick.AddListener(
                    () => Open(b.button)
                );
            }
        }

        public void Open(Button btn)
        {
            if (isOpen) return;
            gameObject.GetComponent<MenuDeploy>()?.Retract();

            foreach (var b in buttons)
            {
                if (b.button != btn) continue;

                // ここは元の生成処理。
                openingWindow = Instantiate(
                    b.window,
                    t
                );

                // ここも元の閉じる処理。
                openingWindow
                    .GetComponent<ICloseButton>()
                    ?.InitCloseButton(this);

                // セーブ選択画面にだけ
                // NewGame / Continueの情報を渡す。
                //
                // Settingsなどの別画面には
                // このスクリプトがないため、
                // 従来の動作を維持する。
                TitleSaveSlotSelectionController
                    slotController =
                    openingWindow
                        .GetComponentInChildren<
                            TitleSaveSlotSelectionController
                        >(true);

                if (slotController != null)
                {
                    slotController.Configure(
                        b.slotMode
                    );
                }

                // =================================

                isOpen = true;
                FocusOpenedWindow();
                break;

            }
        }

        // 開いた画面をコントローラーで操作できるようにする
        private void FocusOpenedWindow()
        {
            if (openingWindow == null) return;

            var panel = openingWindow.GetComponentInChildren<MenuPanel>();

            // SettingsにはMenuPanelがないため、
            // 既存のCloseボタンを使って登録する。
            if (panel == null)
            {
                var allButtons =
                    openingWindow.GetComponentsInChildren<Button>(true);

                Button close = null;

                foreach (var button in allButtons)
                {
                    if (button.name == "Close")
                    {
                        close = button;
                        break;
                    }
                }

                if (close == null) return;

                panel = openingWindow.AddComponent<MenuPanel>();
                panel.cancelButton = close;

                // 最初に操作可能なボタンを取得する
                foreach (var button in allButtons)
                {
                    if (button != close &&
                        button.isActiveAndEnabled &&
                        button.IsInteractable())
                    {
                        panel.firstSelected = button.gameObject;
                        break;
                    }
                }

                if (panel.firstSelected == null)
                    panel.firstSelected = close.gameObject;
            }

            PadMenuManager.Instance?.FocusPanel(panel);
        }


        public void Close()
        {
            if (!isOpen) return;

            Destroy(openingWindow);
            gameObject.GetComponent<MenuDeploy>()?.Deploy();
            isOpen = false;
        }
    }
}
