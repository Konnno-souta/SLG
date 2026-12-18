using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class ControllerInputUnifyTool
{
    private static int changedFiles;

    [MenuItem("Tools/Twilight Chronicle/コントローラー操作を統一")]
    private static void Apply()
    {
        changedFiles = 0;

        // ========================================
        // 通常戦闘：Aでキャンセル
        // ========================================

        Edit(
            "Assets/Kokoro/Script/Player/UnitSelectionController.cs",
            code => code.Replace(
                "gamepad.buttonEast.wasPressedThisFrame",
                "gamepad.buttonSouth.wasPressedThisFrame"
            )
        );

        // ========================================
        // 戦技選択：Aでキャンセル
        // ========================================

        Edit(
            "Assets/Dekura/Script/Skills/SkillSelectionController.cs",
            code => code.Replace(
                "Gamepad.current?.buttonEast",
                "Gamepad.current?.buttonSouth"
            )
        );

        // ========================================
        // 確認ダイアログ
        // ========================================

        Edit(
            "Assets/Sugawara/Script/UIConfirmDialog.cs",
            code => code.Replace(
                "g.buttonEast.wasPressedThisFrame",
                "g.buttonSouth.wasPressedThisFrame"
            )
        );

        // ========================================
        // 戦闘コマンド
        // ========================================

        Edit(
            "Assets/Kokoro/GoldCommand/GoldBattleMenu.cs",
            code =>
            {
                code = code.Replace(
                    "Gamepad.current?.buttonEast",
                    "Gamepad.current?.buttonSouth"
                );

                code = code.Replace(
                    "\"A\",\n                \"決定\"",
                    "\"B\",\n                \"決定\""
                );

                code = code.Replace(
                    "\"B\",\n                \"戻る\"",
                    "\"A\",\n                \"戻る\""
                );

                // Bボタンの色
                code = code.Replace(
                    "new Color32(132, 241, 186, 255)",
                    "new Color32(255, 163, 154, 255)"
                );

                // Aボタンの色
                code = code.Replace(
                    "\"A\",\n                \"戻る\",\n" +
                    "                new Color32(255, 163, 154, 255)",
                    "\"A\",\n                \"戻る\",\n" +
                    "                new Color32(132, 241, 186, 255)"
                );

                return code;
            }
        );

        // ========================================
        // チュートリアル
        // AとBを反転させる旧処理を停止
        // ========================================

        Edit(
            "Assets/Kokoro/ST01Tutorial/PracticeMenus.cs",
            code => code.Replace(
                "label.text=label.text==\"A\" ? \"B\" : \"A\";",
                "// 操作ガイドはB決定・Aキャンセルに統一済み。"
            )
        );

        // ========================================
        // ステージクリア：Bで決定
        // ========================================

        Edit(
            "Assets/Kokoro/Script/UI/StageClearPanel.cs",
            code =>
            {
                code = code.Replace(
                    "pad.buttonSouth.wasPressedThisFrame",
                    "pad.buttonEast.wasPressedThisFrame"
                );

                code = code.Replace(
                    "KeyCode.JoystickButton0",
                    "KeyCode.JoystickButton1"
                );

                code = code.Replace(
                    "nextKeyLabel = \"A\"",
                    "nextKeyLabel = \"B\""
                );

                code = code.Replace(
                    "\"<b>\" + nextKeyLabel + \"</b>\"",
                    "\"<b>B</b>\""
                );

                return code;
            }
        );

        // ========================================
        // ゲームオーバー：Bで決定
        // ========================================

        Edit(
            "Assets/Kokoro/Script/UI/GameOverMenu.cs",
            code =>
            {
                code = code.Replace(
                    "pad.buttonSouth.wasPressedThisFrame",
                    "pad.buttonEast.wasPressedThisFrame"
                );

                code = code.Replace(
                    "KeyCode.JoystickButton0",
                    "KeyCode.JoystickButton1"
                );

                return code;
            }
        );

        // ========================================
        // 会話
        // Bで文字送り・Aでログを閉じる
        // ========================================

        Edit(
            "Assets/Konno/Script/Kaiwa/Conversation/ConversationPlayer.cs",
            code =>
            {
                code = code.Replace(
                    "padAdvance = XboxButton.A",
                    "padAdvance = XboxButton.B"
                );

                code = code.Replace(
                    "padLogClose = XboxButton.B",
                    "padLogClose = XboxButton.A"
                );

                code = code.Replace(
                    "advanceAction.AddBinding(\"<Gamepad>/buttonSouth\")",
                    "advanceAction.AddBinding(\"<Gamepad>/buttonEast\")"
                );

                code = code.Replace(
                    "logCloseAction.AddBinding(\"<Gamepad>/buttonEast\")",
                    "logCloseAction.AddBinding(\"<Gamepad>/buttonSouth\")"
                );

                // Inspectorに保存された旧入力設定にも対応する。
                code = code.Replace(
                    "SetDefaultBindings(false);",
                    "SetDefaultBindings(false);\n" +
                    "            padAdvance = XboxButton.B;\n" +
                    "            padLogClose = XboxButton.A;\n" +
                    "#if ENABLE_INPUT_SYSTEM\n" +
                    "            for (int i = 0; i < advanceAction.bindings.Count; i++)\n" +
                    "            {\n" +
                    "                if (advanceAction.bindings[i].effectivePath == \"<Gamepad>/buttonSouth\")\n" +
                    "                    advanceAction.ApplyBindingOverride(i, \"<Gamepad>/buttonEast\");\n" +
                    "            }\n" +
                    "            for (int i = 0; i < logCloseAction.bindings.Count; i++)\n" +
                    "            {\n" +
                    "                if (logCloseAction.bindings[i].effectivePath == \"<Gamepad>/buttonEast\")\n" +
                    "                    logCloseAction.ApplyBindingOverride(i, \"<Gamepad>/buttonSouth\");\n" +
                    "            }\n" +
                    "#endif"
                );

                return code;
            }
        );

        // ========================================
        // 会話開始：Bで話しかける
        // ========================================

        Edit(
            "Assets/Konno/Script/Kaiwa/Conversation/ConversationTrigger.cs",
            code =>
            {
                code = code.Replace(
                    "interactPadButton = XboxButton.A",
                    "interactPadButton = XboxButton.B"
                );

                code = code.Replace(
                    "XboxPad.GetButton(gp, interactPadButton)",
                    "XboxPad.GetButton(gp, XboxButton.B)"
                );

                code = code.Replace(
                    "XboxPad.LegacyKeyCode(interactPadButton)",
                    "XboxPad.LegacyKeyCode(XboxButton.B)"
                );

                code = code.Replace(
                    "return interactPadButton.ToString();",
                    "return \"B\";"
                );

                return code;
            }
        );

        // ========================================
        // スタッフロール
        // ========================================

        Edit(
            "Assets/Konno/Script/StaffRoll/StaffRollPlayer.cs",
            code => code.Replace(
                "gp.buttonSouth.isPressed",
                "gp.buttonEast.isPressed"
            )
        );

        AssetDatabase.Refresh();

        Debug.Log(
            $"【コントローラー統一】{changedFiles}ファイルを変更しました。"
        );

        EditorUtility.DisplayDialog(
            "コントローラー操作統一",
            $"{changedFiles}ファイルを変更しました。\n\n" +
            "B：決定\n" +
            "A：キャンセル\n\n" +
            "Consoleにエラーがないことを確認してください。",
            "OK"
        );
    }

    // ========================================
    // ファイル修正
    // ========================================

    private static void Edit(
        string assetPath,
        Func<string, string> modifier)
    {
        string path = Path.GetFullPath(assetPath);

        if (!File.Exists(path))
        {
            Debug.LogWarning(
                $"【対象ファイルなし】{assetPath}"
            );

            return;
        }

        string original = File.ReadAllText(path);

        string normalized =
            original.Replace("\r\n", "\n");

        string updated = modifier(normalized);

        if (normalized == updated)
        {
            Debug.Log(
                $"【変更なし】{assetPath}"
            );

            return;
        }

        // Assets外にバックアップを保存する。
        string backupPath = Path.Combine(
            "ControllerInputBackup",
            assetPath
        );

        string directory =
            Path.GetDirectoryName(backupPath);

        Directory.CreateDirectory(directory);

        if (!File.Exists(backupPath))
        {
            File.WriteAllText(
                backupPath,
                original,
                new UTF8Encoding(false)
            );
        }

        File.WriteAllText(
            path,
            updated,
            new UTF8Encoding(false)
        );

        changedFiles++;

        Debug.Log(
            $"【修正完了】{assetPath}"
        );
    }
}
