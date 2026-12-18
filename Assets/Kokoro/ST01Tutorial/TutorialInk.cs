using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Twilight.Training
{
    // 画面上のスポットライトと、マスの四隅をカメラで投影した誘導表示。
    // 標準 UI シェーダーだけを使うので、カメラのレンダー方式に依存しない。
    [AddComponentMenu("")]
    public sealed class TutorialInk : MaskableGraphic
    {
        internal enum Shape { Board, Key, Arrow, Crest, Line, Pane, RowFrame }
        [SerializeField] internal Shape shape;
        internal Camera lens;
        internal PracticeBoard board;
        internal Cue cue;
        internal Vector2Int cursor;
        internal float clock, elapsed, shade;
        [SerializeField] internal Color ink = new Color32(255, 217, 126, 255);
        static readonly Color Gold = new Color32(255, 208, 83, 255);
        static readonly Color White = new Color32(255, 251, 215, 255);
        static readonly Color Mint = new Color32(100, 255, 191, 255);
        static readonly Color Blue = new Color32(110, 218, 255, 255);
        static readonly Color Red = new Color32(255, 101, 82, 255);
        static readonly Color Navy = new Color32(4, 13, 32, 255);
        VertexHelper mesh;
        float Pulse => 0.5f + 0.5f * Mathf.Sin(clock * 5f);

        static Color Alpha(Color c, float a) { c.a = Mathf.Clamp01(a); return c; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            mesh = vh;
            Rect r = rectTransform.rect;
            Vector2 mid = r.center;
            if (shape == Shape.Board)
            {
                if (board != null && cue != null && lens && board.grid) DrawBoard(r);
            }
            else if (shape == Shape.Key)
            {
                float rad = Mathf.Min(r.width, r.height) * .48f;
                Band(mid, 0, rad - 2, Navy, Alpha(ink,.18f));
                Band(mid, rad - 2, rad, ink, ink);
                Band(mid, rad, rad + 1, ink, Alpha(ink,0));
            }
            else if (shape == Shape.Arrow) Pointer(mid, Vector2.right, r.height * .5f);
            else if (shape == Shape.Line)
            {
                Horizontal(r.xMin, mid.x, r.yMin, r.yMax, Alpha(ink,0), ink);
                Horizontal(mid.x, r.xMax, r.yMin, r.yMax, ink, Alpha(ink,0));
            }
            else if (shape == Shape.Pane)
            {
                Vector2 tl = new Vector2(r.xMin,r.yMax), br = new Vector2(r.xMax,r.yMin);
                Quad(r.min, tl, r.max, br, new Color32(6,14,33,243), new Color32(16,37,70,214),
                     new Color32(10,25,51,218), new Color32(5,11,31,235));
            }
            else if (shape == Shape.RowFrame)
            {
                Color glow=Alpha(ink,.26f+.26f*Pulse);
                Quad(r.min,new Vector2(r.xMin,r.yMax),r.max,new Vector2(r.xMax,r.yMin),glow,glow,glow,glow);
                float thickness = 6f + Pulse * 2.5f;
                Line(r.min, new Vector2(r.xMax,r.yMin), thickness, ink);
                Line(new Vector2(r.xMax,r.yMin),r.max, thickness, ink);
                Line(r.max,new Vector2(r.xMin,r.yMax), thickness,ink);
                Line(new Vector2(r.xMin,r.yMax),r.min,thickness,ink);
                Line(r.min+Vector2.up*5, new Vector2(r.xMax,r.yMin+5),4f,Alpha(ink,.3f + .4f * Pulse));
                Pointer(new Vector2(r.xMin-32,r.center.y),Vector2.right,26);
            }
            else if (shape == Shape.Crest)
            {
                float u = r.height / 52f;
                Diamond(mid, 10*u, 22*u, ink);
                Diamond(mid, 5*u, 14*u, Navy);
                for (int s = -1; s <= 1; s += 2)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        Vector2 a = mid + new Vector2(s * (9 + j * 9), -6) * u;
                        Vector2 b = mid + new Vector2(s * (18 + j * 15), 15 - j * 6) * u;
                        Vector2 d = mid + new Vector2(s * (17 + j * 10), -6) * u;
                        Tri(a, b, d, Alpha(ink, 1-j*.19f));
                    }
                    Diamond(mid + Vector2.right * s * 57*u, 4*u, 4*u, ink);
                }
            }
            mesh = null;
        }

        Vector2 At(Vector3 p)
        {
            Vector3 v = lens.WorldToScreenPoint(p);
            Rect r = rectTransform.rect;
            return r.min + new Vector2(v.x * r.width / Mathf.Max(1, Screen.width),
                                       v.y * r.height / Mathf.Max(1, Screen.height));
        }

        void DrawBoard(Rect r)
        {
            Step s = cue.step;
            if (s == Step.Exchange || s == Step.Restore || s == Step.WalkClan || s == Step.WalkBit) return;
            bool talk = s == Step.Talk;
            bool moving = cue.Moving;
            Vector3 p = board.Point(cue.focus);
            if (s == Step.Target) p = board.Point(Focus.Enemy);
            if (s == Step.Heal || s == Step.Preview) p = board.Point(Focus.BitStop);
            float unit = board.grid.CellSize;
            Vector2 foot = At(p);
            Vector2 top = At(p + Vector3.up * unit * (moving ? .28f : 1.65f));
            float w = Mathf.Max(30f, (At(p + lens.transform.right * unit) - foot).magnitude);
            Vector2 center = Vector2.Lerp(foot, top, .45f);
            float radius = Mathf.Max(w * (moving ? .66f : .86f), (top-foot).magnitude * .65f);
            if (s == Step.Exchange || s == Step.Restore || s == Step.Heal || s == Step.Target)
                radius = w * 1.95f;
            if (moving) radius = w * 1.02f;
            if (s != Step.Finish)
            {
                Color veil = Alpha(Navy, talk ? shade*.25f : shade);
                Band(center, radius, radius + Mathf.Max(22,w * .28f), Alpha(veil,0f), veil);
                Band(center, radius + Mathf.Max(22,w * .28f), r.size.magnitude * 3f, veil, veil);
            }
            if (talk || cue.Menu || s == Step.Finish || s == Step.WalkClan || s == Step.WalkBit) return;

            if (moving)
            {
                List<Vector2Int> route = s == Step.MoveClan ? board.clanPath : board.bitPath;
                for (int i = 0; i < route.Count - 1; i++)
                {
                    Vector2 a = At(board.grid.CellToWorld(route[i]));
                    Vector2 b = At(board.grid.CellToWorld(route[i+1]));
                    Line(a,b,6,Alpha(Navy,.7f));
                    Line(a,b,2.5f,Gold);
                    Diamond(Vector2.Lerp(a,b,Mathf.Repeat(clock * 1.75f,1)),6,6,White);
                }
                Tile(board.grid.CellToWorld(cursor), .48f, Blue, .09f, 4f);
            }

            if (s == Step.Heal)
            {
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    Vector2Int c = board.BitStop + new Vector2Int(x,y);
                    if (board.grid.IsInside(c)) Tile(board.grid.CellToWorld(c), .47f, Mint, .19f, 2f);
                }
            }
            if (s == Step.Target)
            {
                Vector2 a = At(board.Point(Focus.ClanStop));
                Line(a,foot,3f,Alpha(Red,.85f));
                Tile(p,.49f,Red,.17f,4f);
            }

            if (moving) Tile(p,.46f,Gold,.38f + Pulse*.18f,9f);
            float rad = Mathf.Max(34,w * (.52f + .12f * Pulse));
            Band(foot, rad * .66f, rad, Alpha(Gold,0), Alpha(Gold,.68f), .47f);
            Band(foot, rad, rad + 7f, White, Gold, .47f);
            Band(foot, rad + 7f, rad + 27f, Alpha(Gold,.83f), Alpha(Gold,0), .47f);
            Vector2 arrow = top + Vector2.up * (42f + 11f * Pulse);
            arrow.y = Mathf.Min(arrow.y, r.yMax - 129);
            Pointer(arrow, Vector2.down, 38);
        }

        void Tile(Vector3 p, float scale, Color c, float fill, float stroke)
        {
            Transform t = board.grid.transform;
            Vector3 x = t.TransformVector(Vector3.right * (scale * board.grid.CellSize));
            Vector3 z = t.TransformVector(Vector3.forward * (scale * board.grid.CellSize));
            Vector2 a=At(p-x-z), b=At(p-x+z), d=At(p+x-z), e=At(p+x+z);
            Color f = Alpha(c,fill);
            Quad(a,b,e,d,f,f,f,f);
            Line(a,b,stroke,c); Line(b,e,stroke,c); Line(e,d,stroke,c); Line(d,a,stroke,c);
        }

        void Pointer(Vector2 p, Vector2 dir, float size)
        {
            Vector2 side = new Vector2(dir.y,-dir.x)*size;
            Vector2 tip = dir*size;
            Band(p,0,size*2.1f,Alpha(Gold,.65f),Alpha(Gold,0));
            Tri(p-side-tip*.72f,p+tip*1.15f,p+side-tip*.72f,Navy);
            Tri(p-side*.88f-tip*.64f,p+tip*.9f,p+side*.88f-tip*.64f,Gold);
            Tri(p-side*.66f-tip*.6f,p+tip*.43f,p+side*.66f-tip*.6f,White);
            Diamond(p-tip*1.12f,4,4,White);
        }

        void Horizontal(float x, float right, float y, float top, Color a, Color b)
        {
            Quad(new Vector2(x,y),new Vector2(x,top),new Vector2(right,top),new Vector2(right,y),a,a,b,b);
        }

        void Diamond(Vector2 p, float x, float y, Color c)
        {
            Quad(p-Vector2.right*x,p+Vector2.up*y,p+Vector2.right*x,p-Vector2.up*y,c,c,c,c);
        }

        void Line(Vector2 a, Vector2 b, float width, Color c)
        {
            Vector2 d = (b-a).normalized;
            Vector2 v = new Vector2(-d.y,d.x) * (width/2f);
            Quad(a-v,a+v,b+v,b-v,c,c,c,c);
        }

        void Band(Vector2 p, float a, float b, Color inner, Color outer, float aspect = 1)
        {
            const int count = 64;
            Vector2 last = Vector2.right;
            for (int i=1; i<=count; i++)
            {
                float theta = i * (Mathf.PI*2f/count);
                Vector2 d = new Vector2(Mathf.Cos(theta), Mathf.Sin(theta)*aspect);
                Quad(p+last*a,p+d*a,p+d*b,p+last*b,inner,inner,outer,outer);
                last = d;
            }
        }

        void Tri(Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            int v=mesh.currentVertCount;
            mesh.AddVert(a,col,Vector2.zero);
            mesh.AddVert(b,col,Vector2.zero);
            mesh.AddVert(c,col,Vector2.zero);
            mesh.AddTriangle(v,v+1,v+2);
        }

        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
        {
            int v=mesh.currentVertCount;
            mesh.AddVert(a,ca,Vector2.zero);
            mesh.AddVert(b,cb,Vector2.zero);
            mesh.AddVert(c,cc,Vector2.zero);
            mesh.AddVert(d,cd,Vector2.zero);
            mesh.AddTriangle(v,v+1,v+2);
            mesh.AddTriangle(v,v+2,v+3);
        }
    }
}
