using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Twilight.Training
{
    // Main の既存パネルを練習中だけ表示する。ボタンの onClick を一度も実行しない。
    // GoldBattleMenu はオプション。導入されている場合はその戦技パネルと表示行を再利用する。
    internal sealed class PracticeMenus
    {
        readonly ST01Tutorial cfg;
        readonly bool originalCommand, originalSkills, originalGroup;
        readonly Dictionary<Button,bool> buttonStates = new Dictionary<Button,bool>();
        readonly Dictionary<TMP_Text,string> originalText = new Dictionary<TMP_Text,string>();
        readonly Dictionary<TMP_Text,Color> originalColors = new Dictionary<TMP_Text,Color>();
        readonly bool hasCommand, hasSkills;
        bool restored;
        GameObject focused;
        int displayedRow = -1;
        Color availableColor = new Color32(255,222,139,255);
        static readonly string[] BitNames = { "癒しの祈り", "導き", "ナイチンゲール" };
        static readonly string[] BitInfo = {
            "", "[5×5] の範囲内の敵を隣接マスに吸引する。",
            "通常攻撃の50%ダメージ。次ターンの行動範囲 +2。"
        };

        public PracticeMenus(ST01Tutorial owner)
        {
            cfg=owner;
            originalCommand=cfg.commandRoot && cfg.commandRoot.activeSelf;
            originalSkills=cfg.skillRoot && cfg.skillRoot.activeSelf;
            originalGroup=cfg.commandGroup && cfg.commandGroup.interactable;
            hasCommand=cfg.commandRoot && Valid(cfg.commandRows);
            hasSkills=hasCommand && cfg.skillRoot && Valid(cfg.skillRows) &&
                      cfg.skillTitles != null && cfg.skillTitles.Length == 3;
            if (hasSkills)
                foreach (var title in cfg.skillTitles) if (!title) hasSkills=false;
            foreach (var rows in new[]{cfg.commandRows,cfg.skillRows})
                if (rows != null)
                    foreach (var button in rows)
                        if (button && !buttonStates.ContainsKey(button)) buttonStates.Add(button,button.interactable);
            if (cfg.skillTitles != null)
                foreach (var label in cfg.skillTitles) Save(label);
            Save(cfg.skillHeading); Save(cfg.skillAvailability); Save(cfg.skillDescription);
            // GoldBattleMenu の旧ガイド表記を練習の間だけ本来の GameInput に合わせる。
            if (cfg.commandRoot)
                foreach (var label in cfg.commandRoot.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (label.name!="Key" || (label.text!="A" && label.text!="B")) continue;
                    Save(label);
                    label.text=label.text=="A" ? "B" : "A";
                }
        }

        static bool Valid(Button[] rows) =>
            rows != null && rows.Length == 3 && rows[0] && rows[1] && rows[2];

        void Save(TMP_Text label)
        {
            if (label && !originalText.ContainsKey(label))
            {
                originalText.Add(label,label.text);
                originalColors.Add(label,label.color);
            }
        }

        public bool Show(Cue cue, PracticeBoard board)
        {
            if (restored || !hasCommand) return false;
            bool menu = cue.Menu, skills = cue.step == Step.HealSkill;
            if (cfg.commandRoot.activeSelf != (menu || originalCommand))
                cfg.commandRoot.SetActive(menu || originalCommand);
            if (cfg.skillRoot && cfg.skillRoot.activeSelf != (menu && skills && hasSkills || originalSkills))
                cfg.skillRoot.SetActive(menu && skills && hasSkills || originalSkills);
            if (cfg.commandGroup) cfg.commandGroup.interactable = true;
            if (!menu) { ClearFocus(); return false; }
            foreach (var button in cfg.commandRows) button.interactable = true;
            if (skills && hasSkills)
            {
                var stats = board.bit.State.CombatStats;
                if (cfg.skillHeading) cfg.skillHeading.text = stats.CharacterName + "　/　" + stats.CurrentClassName;
                for (int i=0;i<3;i++)
                {
                    cfg.skillRows[i].interactable=true;
                    cfg.skillTitles[i].text = BitNames[i];
                }
                displayedRow = -1;
                UpdateSkill(0,board.counter);
            }
            Canvas.ForceUpdateCanvases();
            return !skills || hasSkills;
        }

        public RectTransform Row(Cue cue,int index)
        {
            if (!cue.Menu || index<0 || index>2 || restored) return null;
            var rows=cue.step==Step.HealSkill ? cfg.skillRows : cfg.commandRows;
            if (rows == null || rows.Length != 3 || !rows[index] || !rows[index].gameObject.activeInHierarchy) return null;
            return rows[index].transform as RectTransform;
        }

        public void Focus(Cue cue,int index)
        {
            var row=Row(cue,index);
            var es=EventSystem.current;
            if (!row || !es || es.alreadySelecting) return;
            focused=row.gameObject;
            if (es.currentSelectedGameObject!=focused) es.SetSelectedGameObject(focused);
        }

        void ClearFocus()
        {
            var es=EventSystem.current;
            if (es && !es.alreadySelecting && focused && es.currentSelectedGameObject==focused)
                es.SetSelectedGameObject(null);
            focused=null;
        }

        public void UpdateSkill(int row,int heal)
        {
            if (!hasSkills || row == displayedRow || row<0 || row>2) return;
            displayedRow=row;
            if (cfg.skillAvailability)
            {
                cfg.skillAvailability.text=row==0 ? "練習で使用可能" : "練習では選択できません";
                cfg.skillAvailability.color=row==0 ? availableColor : new Color32(190,203,220,255);
            }
            if (cfg.skillDescription)
                cfg.skillDescription.text=row==0 ? "自分を中心とした3×3マスにいる味方のHPを"+heal+"回復する。" : BitInfo[row];
        }

        public void Restore()
        {
            if (restored) return;
            restored=true;
            ClearFocus();
            if (hasSkills && cfg.skillRoot) cfg.skillRoot.SetActive(originalSkills);
            if (hasCommand && cfg.commandRoot) cfg.commandRoot.SetActive(originalCommand);
            if (cfg.commandGroup) cfg.commandGroup.interactable=originalGroup;
            foreach (var item in buttonStates)
                if (item.Key) item.Key.interactable=item.Value;
            foreach (var item in originalText)
                if (item.Key) { item.Key.text=item.Value; item.Key.color=originalColors[item.Key]; }
        }
    }
}
