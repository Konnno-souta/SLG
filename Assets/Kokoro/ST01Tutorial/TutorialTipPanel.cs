using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Twilight.Training
{
    // 会話とは独立した説明カード。保存されたRectTransformや色は再生時に変更しない。
    public sealed class TutorialTipPanel : MonoBehaviour
    {
        [Serializable]
        public sealed class Page
        {
            public string title;
            [TextArea(2,6)] public string text;
            public Sprite illustration;
            public Page(string heading,string description,Sprite sprite=null)
            { title=heading; text=description; illustration=sprite; }
        }
        [SerializeField] TMP_Text title, body, count, controls, left, right;
        [SerializeField] Image illustration;
        [Header("説明画像（任意、未設定なら実際の戦闘画面を使用）")]
        public Sprite healImage, dayNightImage, classChangeImage;
        [Header("他のステージの戦技説明用画像（今後の拡張）")]
        public Sprite compatibilityImage, carryImage, debuffImage, blockImage;
        Page[] pages;
        int index;
        Sprite snapshot;
        Texture2D snapshotTexture;
        public bool IsOpen => gameObject.activeSelf;
        public int PageIndex => index;

        public void Open(Page[] content,Texture2D captured=null)
        {
            Close();
            if (content==null || content.Length==0) return;
            pages=content;
            index=0;
            snapshotTexture=captured;
            if (captured)
                snapshot=Sprite.Create(captured,new Rect(0,0,captured.width,captured.height),new Vector2(.5f,.5f));
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Refresh();
        }

        public bool Advance()
        {
            if (pages==null || index+1>=pages.Length) { Close(); return true; }
            index++; Refresh(); return false;
        }

        public void Previous()
        {
            if (pages==null || index==0) return;
            index--; Refresh();
        }

        void Refresh()
        {
            Page p=pages[index];
            title.text=p.title;
            body.text=p.text;
            count.text=(index+1)+" / "+pages.Length;
            left.enabled=index>0;
            right.enabled=index+1<pages.Length;
            controls.text=index+1==pages.Length ? "A  前へ　　 B  閉じる" : "A  前へ　　 B  次へ";
            illustration.sprite=p.illustration ? p.illustration : snapshot;
            illustration.enabled=illustration.sprite!=null;
        }

        public void Close()
        {
            gameObject.SetActive(false);
            pages=null;
            if (snapshot) Destroy(snapshot);
            if (snapshotTexture) Destroy(snapshotTexture);
            snapshot=null; snapshotTexture=null;
        }

        void OnDestroy()
        {
            if (snapshot) Destroy(snapshot);
            if (snapshotTexture) Destroy(snapshotTexture);
        }

        static RectTransform NewRect(Transform parent,string label,Vector2 min,Vector2 max,Vector2 low,Vector2 high)
        {
            var go=new GameObject(label,typeof(RectTransform));
            go.layer=parent.gameObject.layer;
            var r=(RectTransform)go.transform;
            r.SetParent(parent,false);
            r.anchorMin=min;r.anchorMax=max;r.offsetMin=low;r.offsetMax=high;
            return r;
        }
        static RectTransform Area(Transform parent,string label,float x,float y,float w,float h)
            => NewRect(parent,label,new Vector2(.5f,.5f),new Vector2(.5f,.5f),
                new Vector2(x-w/2,y-h/2),new Vector2(x+w/2,y+h/2));
        static Image ImageAt(RectTransform r,Color tint,Sprite sprite=null)
        {
            var img=r.gameObject.AddComponent<Image>();
            img.sprite=sprite;img.color=tint;img.raycastTarget=false;
            return img;
        }
        static TMP_Text Label(RectTransform r,TMP_FontAsset font,float size,Color tint)
        {
            var t=r.gameObject.AddComponent<TextMeshProUGUI>();
            t.font=font;t.fontSize=size;t.fontSizeMax=size;t.fontSizeMin=size*.68f;
            t.enableAutoSizing=true;t.alignment=TextAlignmentOptions.Center;
            t.color=tint;t.raycastTarget=false;t.richText=false;
            return t;
        }

        // Editorから一度生成して保存可能。既存Conversationの子要素は触らない。
        public static TutorialTipPanel Create(RectTransform parent,TMP_FontAsset font,Sprite frame)
        {
            var full=NewRect(parent,"TutorialTips",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            var panel=full.gameObject.AddComponent<TutorialTipPanel>();
            ImageAt(full,new Color(.02f,.04f,.09f,.72f));
            var card=Area(full,"Skill explanation",0,0,1130,880);
            var edge=new Color32(190,151,78,255);
            var pale=new Color32(245,240,225,255);
            ImageAt(card,new Color32(18,30,47,250),frame);
            ImageAt(Area(card,"Inner background",0,0,1108,858),new Color32(19,32,52,248));
            ImageAt(Area(card,"Top rule",0,340,1000,3),edge);
            ImageAt(Area(card,"Bottom rule",0,-361,1000,2),edge);
            panel.title=Label(Area(card,"Title",0,380,1030,72),font,46,pale);
            var imageFrame=Area(card,"Example frame",0,102,840,405);
            ImageAt(imageFrame,edge);
            var imageArea=NewRect(imageFrame,"Example image",Vector2.zero,Vector2.one,new Vector2(3,3),new Vector2(-3,-3));
            ImageAt(imageArea,new Color32(10,18,30,255));
            panel.illustration=ImageAt(NewRect(imageArea,"Illustration",Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero),Color.white);
            panel.illustration.preserveAspect=true;
            panel.body=Label(Area(card,"Explanation",0,-220,975,208),font,36,pale);
            panel.body.alignment=TextAlignmentOptions.Center;
            panel.left=Label(Area(card,"Previous",-497,100,75,95),font,65,edge);panel.left.text="‹";
            panel.right=Label(Area(card,"Next",497,100,75,95),font,65,edge);panel.right.text="›";
            panel.count=Label(Area(card,"Page",0,-333,280,48),font,31,edge);
            panel.controls=Label(Area(card,"Controller guide",0,-402,930,50),font,24,pale);
            panel.title.text="戦技の説明";
            panel.body.text="画像と説明文はここに表示されます。";
            panel.count.text="1 / 2";
            panel.controls.text="A  前へ　　 B  次へ";
            full.gameObject.SetActive(false);
            return panel;
        }
    }
}
