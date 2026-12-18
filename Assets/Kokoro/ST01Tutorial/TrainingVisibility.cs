using System.Collections.Generic;
using UnityEngine;

namespace Twilight.Training
{
    // 戦闘用Canvasはそのまま。チュートリアルで使わない子パネルだけ一時非表示。
    // 別Canvasの BattleDuelHUD / 戦闘演出ステージは対象外。
    internal sealed class TrainingVisibility
    {
        struct Entry { public CanvasGroup group; public float alpha; public bool added; }
        readonly List<Entry> entries=new List<Entry>();
        public TrainingVisibility(ST01Tutorial owner)
        {
            foreach (Transform item in owner.battleUI.transform)
            {
                if (Contains(item,owner.commandRoot) || Contains(item,owner.skillRoot) ||
                    Contains(item,owner.attackPreview ? owner.attackPreview.gameObject : null)) continue;
                // 独自の戦闘用 HUD や演出を内包する階層は変更しない。
                if (item.name.ToLowerInvariant().Contains("duel") ||
                    HasDuelHUD(item)) continue;
                CanvasGroup group=item.GetComponent<CanvasGroup>();
                bool added=!group;
                if (added) group=item.gameObject.AddComponent<CanvasGroup>();
                entries.Add(new Entry {group=group,alpha=group.alpha,added=added});
                group.alpha=0;
            }
        }
        static bool HasDuelHUD(Transform item)
        {
            foreach (var b in item.GetComponentsInChildren<MonoBehaviour>(true))
                if (b && b.GetType().Name=="BattleDuelHUDView") return true;
            return false;
        }
        static bool Contains(Transform root,GameObject go) =>
            go && (go.transform==root || go.transform.IsChildOf(root));
        public void Restore()
        {
            foreach (var e in entries)
            {
                if (!e.group) continue;
                e.group.alpha=e.alpha;
                if (e.added) Object.Destroy(e.group);
            }
            entries.Clear();
        }
    }
}
