using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 攻撃範囲・敵危険範囲を枠で表示する。
/// 既存のShowRange / Clearはそのまま利用可能。
/// Colliderは生成せず、LineRendererを再利用する。
/// </summary>
public sealed class AttackRangeOverlay : MonoBehaviour
{
    [Header("参照")]
    [SerializeField] private BattleGrid grid;

    [Header("表示色（通常の攻撃・スキル）")]
    [SerializeField] private Color outlineColor =
        new Color(1f, 0.15f, 0.15f, 1f);

    [Header("敵の危険範囲の色")]
    [SerializeField] private Color enemyMovementColor =
        new Color(1f, 0.65f, 0.65f, 0.9f);
    [SerializeField] private Color enemyAfterMoveAttackColor =
        new Color(0.92f, 0.32f, 0.32f, 1f);
    [SerializeField] private Color enemyDirectAttackColor =
        new Color(0.72f, 0.06f, 0.08f, 1f);

    [Header("攻撃対象の強調")]
    [SerializeField]
    private Color attackTargetColor =
    new Color(1f, 0.65f, 0.15f, 1f);

    [SerializeField]
    private Color attackTargetInnerColor =
        new Color(1f, 0.9f, 0.55f, 1f);

    [Header("線の太さ")]
    [SerializeField, Min(0.01f)] private float lineWidth = 0.07f;

    [Header("地面からの高さ")]
    [SerializeField, Min(0f)] private float heightOffset = 0.15f;

    [Header("表示用Material（任意）")]
    [SerializeField] private Material customMaterial;

    private readonly List<LineRenderer> markerPool =
        new List<LineRenderer>();
    private Material generatedMaterial;
    private MaterialPropertyBlock colorBlock;

    private static readonly int BaseColorId =
        Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId =
        Shader.PropertyToID("_Color");


    public void ShowAttackTargets(
    IEnumerable<Vector2Int> cells)
    {
        Clear();

        if (grid == null || cells == null)
            return;

        int index = 0;

        foreach (Vector2Int cell in cells)
        {
            // 明るく太い外枠
            DrawMarker(
                ref index,
                cell,
                attackTargetColor,
                0.40f,
                1.6f
            );

            // 細い内枠
            DrawMarker(
                ref index,
                cell,
                attackTargetInnerColor,
                0.29f,
                0.8f
            );
        }
    }
    private void Awake()
    {
        colorBlock = new MaterialPropertyBlock();
        if (grid == null)
            Debug.LogError("AttackRangeOverlay: BattleGridが設定されていません。", this);
    }

    // 既存の攻撃範囲・スキル範囲の呼び出しを維持。
    public void ShowRange(IEnumerable<Vector2Int> cells)
    {
        Clear();
        if (grid == null || cells == null) return;

        int index = 0;
        foreach (Vector2Int cell in cells)
        {
            // 敵の外枠と重ならないよう少し内側に描く。
            DrawMarker(ref index, cell, outlineColor, 0.35f, 1f);
        }
    }

    // 敵の危険範囲専用。攻撃と移動の重複も区別する。
    public void ShowThreatRange(
        EnemyThreatRangeCalculator.ThreatRanges ranges)
    {
        Clear();
        if (grid == null || ranges == null) return;

        int index = 0;
        foreach (Vector2Int cell in ranges.GetAllCells())
        {
            bool moving = ranges.Movement.Contains(cell);
            bool direct = ranges.DirectAttack.Contains(cell);
            bool afterMove = ranges.AfterMoveAttack.Contains(cell);

            Color color = direct ? enemyDirectAttackColor
                : afterMove ? enemyAfterMoveAttackColor
                : enemyMovementColor;

            float width = direct ? 1.3f : afterMove ? 1f : 0.7f;
            DrawMarker(ref index, cell, color, 0.45f, width);

            // 同じマスが移動範囲でもあるなら薄赤の内枠を追加。
            // 青い移動塗りを覆わず、両方の情報を残す。
            if (moving && (direct || afterMove))
                DrawMarker(ref index, cell, enemyMovementColor, 0.23f, 0.6f);
        }
    }

    public void Clear()
    {
        foreach (LineRenderer marker in markerPool)
            if (marker != null)
                marker.gameObject.SetActive(false);
    }

    private void DrawMarker(
        ref int index, Vector2Int cell,
        Color color, float halfRatio, float widthRatio)
    {
        if (!grid.IsInside(cell)) return;

        LineRenderer line = GetOrCreateMarker(index);
        if (line == null) return;

        line.gameObject.SetActive(true);

        Vector3 center = grid.CellToWorld(cell)
            + grid.transform.up * heightOffset;
        float half = grid.CellSize * halfRatio;
        Vector3 right = grid.transform.TransformVector(
            new Vector3(half, 0f, 0f));
        Vector3 forward = grid.transform.TransformVector(
            new Vector3(0f, 0f, half));

        line.SetPosition(0, center - right - forward);
        line.SetPosition(1, center + right - forward);
        line.SetPosition(2, center + right + forward);
        line.SetPosition(3, center - right + forward);

        line.widthMultiplier = lineWidth * widthRatio;

        ApplyMarkerColor(line, color);
        index++;
    }

    private void ApplyMarkerColor(LineRenderer line, Color color)
    {
        // Materialの色とLineRendererの色が二重に掛かることを防ぐ。
        // URP Unlitなど、頂点色を無視するShaderにも対応。
        Material material = line.sharedMaterial;
        bool hasBase = material.HasProperty(BaseColorId);
        bool hasColor = material.HasProperty(ColorId);
        if (colorBlock == null)
            colorBlock = new MaterialPropertyBlock();
        colorBlock.Clear();
        if (hasBase) colorBlock.SetColor(BaseColorId, color);
        if (hasColor) colorBlock.SetColor(ColorId, color);
        line.SetPropertyBlock(colorBlock);

        line.startColor = hasBase || hasColor ? Color.white : color;
        line.endColor = line.startColor;
    }

    private LineRenderer GetOrCreateMarker(int index)
    {
        if (index < markerPool.Count)
            return markerPool[index];

        Material material = GetDisplayMaterial();
        if (material == null) return null;

        GameObject markerObject =
            new GameObject($"AttackRangeMarker_{index}");
        markerObject.transform.SetParent(transform, false);

        LineRenderer line = markerObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 4;
        line.loop = true;
        line.widthMultiplier = lineWidth;
        line.sharedMaterial = material;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCornerVertices = 0;
        line.numCapVertices = 0;

        markerPool.Add(line);
        return line;
    }

    private Material GetDisplayMaterial()
    {
        if (customMaterial != null) return customMaterial;
        if (generatedMaterial != null) return generatedMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Color");
        if (shader == null)
        {
            Debug.LogError("AttackRangeOverlay: 表示用Shaderが見つかりません。", this);
            return null;
        }

        generatedMaterial = new Material(shader)
        {
            name = "Runtime_AttackRangeMaterial"
        };

        if (generatedMaterial.HasProperty(BaseColorId))
            generatedMaterial.SetColor(BaseColorId, Color.white);
        if (generatedMaterial.HasProperty(ColorId))
            generatedMaterial.SetColor(ColorId, Color.white);

        // URP Unlitの代替の場合もアルファを有効にする。
        if (generatedMaterial.HasProperty("_Surface"))
        {
            generatedMaterial.SetFloat("_Surface", 1f);
            generatedMaterial.SetFloat("_Blend", 0f);
            generatedMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            generatedMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            generatedMaterial.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            generatedMaterial.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            generatedMaterial.SetFloat("_ZWrite", 0f);
            generatedMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            generatedMaterial.SetOverrideTag("RenderType", "Transparent");
            generatedMaterial.SetShaderPassEnabled("ShadowCaster", false);
            generatedMaterial.SetShaderPassEnabled("DepthOnly", false);
            generatedMaterial.renderQueue = (int)RenderQueue.Transparent;
        }
        return generatedMaterial;
    }

    private void OnDestroy()
    {
        if (generatedMaterial != null)
            Destroy(generatedMaterial);
    }
}
