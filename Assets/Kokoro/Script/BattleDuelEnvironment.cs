using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class BattleDuelEnvironment : MonoBehaviour
{
    [Header("既存のグリッド")]
    [SerializeField] private BattleGrid grid;

    [Header("ステージ情報")]
    [SerializeField] private BattleStageLoader stageLoader;

    [Header("背景取得設定")]
    [SerializeField, Min(1f)]
    private float searchRadius = 28f;

    [SerializeField, Min(0)]
    private int maxObjects = 256;

    [Header("戦闘演出スペース")]
    [SerializeField] private float laneHalfLength = 3.5f;
    [SerializeField] private float laneHalfDepth = 0.65f;
    [SerializeField] private float sceneryMargin = 0.3f;

    [Header("地面")]
    [SerializeField] private Renderer floorRenderer;
    [SerializeField] private bool useStageFloorMaterial = true;

    [Header("屋内背景補完")]
    [SerializeField] private bool fillIndoorBackdrop = true;

    [Tooltip("屋内扱いにする地形Prefab名")]
    [SerializeField]
    private string[] indoorFieldNames = { "3D10" };

    [SerializeField, Min(1f)]
    private float backdropDepth = 14f;

    [SerializeField, Min(1f)]
    private float backdropWidth = 40f;

    [SerializeField, Min(1f)]
    private float backdropHeight = 10f;

    [Tooltip("背景の壁に使わない物の名前（一部が合えば除外。扉・門は並べると不自然なので除く）")]
    [SerializeField]
    private string[] backdropExcludeNames = { "gate", "door", "扉", "門" };

    [Tooltip("壁を並べる時に少し重ねる割合（継ぎ目のすき間を消す）")]
    [SerializeField, Range(0f, 0.1f)]
    private float backdropTileOverlap = 0.02f;

    [Header("確認用の戦闘座標")]
    [SerializeField]
    private Vector2Int previewAllyCell = new Vector2Int(2, 12);

    [SerializeField]
    private Vector2Int previewEnemyCell = new Vector2Int(3, 12);

    private GameObject generatedRoot;

    private Material originalFloorMaterial;
    private bool floorMaterialCached;

    private class VisualPart
    {
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public Matrix4x4 Matrix;
        public Bounds Bounds;
        public bool IsGround;
        public float Distance;
    }

    // ========================================
    // 戦闘背景生成
    // ========================================

    public void BuildEnvironment(
        Vector2Int allyCell,
        Vector2Int enemyCell)
    {
        ClearEnvironment();

        if (grid == null)
        {
            Debug.LogWarning("BattleGridが未設定です。");
            return;
        }

        if (!grid.IsInside(allyCell) ||
            !grid.IsInside(enemyCell))
        {
            Debug.LogWarning("戦闘座標がグリッド外です。");
            return;
        }

        if (stageLoader == null)
        {
            stageLoader =
                FindFirstObjectByType<BattleStageLoader>();
        }

        Vector3 allyWorld =
            grid.CellToWorld(allyCell);

        Vector3 enemyWorld =
            grid.CellToWorld(enemyCell);

        Vector3 center =
            (allyWorld + enemyWorld) * 0.5f;

        Vector3 direction = enemyWorld - allyWorld;
        direction.y = 0f;

        Quaternion rotation = Quaternion.identity;

        if (direction.sqrMagnitude > 0.001f)
        {
            float angle = Vector3.SignedAngle(
                direction,
                Vector3.right,
                Vector3.up
            );

            rotation = Quaternion.AngleAxis(
                angle,
                Vector3.up
            );
        }

        BattleDuelScenerySource source =
            FindFirstObjectByType<BattleDuelScenerySource>();

        Transform liveRoot =
            source != null ? source.transform : null;

        Transform sourceRoot = liveRoot;

        string fieldName = "";

        // 元のPrefabから取得する。
        if (stageLoader != null &&
            stageLoader.CurrentStage != null)
        {
            fieldName =
                stageLoader.CurrentStage.FieldName;

            if (!string.IsNullOrEmpty(fieldName))
            {
                GameObject prefab =
                    Resources.Load<GameObject>(
                        $"Stages/{fieldName}"
                    );

                if (prefab != null)
                {
                    sourceRoot = prefab.transform;
                }
            }
        }

        generatedRoot = new GameObject("SceneryCopies");

        generatedRoot.transform.SetParent(
            transform,
            false
        );

        if (sourceRoot == null)
        {
            EnsureFloor(null);

            Debug.LogWarning(
                "戦闘背景の取得元が見つかりません。"
            );

            return;
        }

        if (string.IsNullOrEmpty(fieldName))
        {
            fieldName = sourceRoot.name
                .Replace("(Clone)", "")
                .Trim();
        }

        Vector3 mapPosition = liveRoot != null
            ? liveRoot.position
            : grid.transform.position;

        Quaternion mapRotation = liveRoot != null
            ? liveRoot.rotation
            : Quaternion.identity;

        Vector3 mapScale = liveRoot != null
            ? liveRoot.lossyScale
            : sourceRoot.localScale;

        Vector3 localPosition =
            rotation * (mapPosition - center);

        Quaternion localRotation =
            rotation * mapRotation;

        Matrix4x4 sourceMatrix = Matrix4x4.TRS(
            localPosition,
            localRotation,
            mapScale
        );

        List<VisualPart> parts =
            new List<VisualPart>();

        HashSet<Renderer> excludedLods =
            CollectExcludedLods(sourceRoot);

        CollectParts(
            sourceRoot,
            sourceMatrix,
            parts,
            excludedLods
        );

        parts.Sort(
            (a, b) => a.Distance.CompareTo(b.Distance)
        );

        // ========================================
        // 地面取得
        // ========================================

        VisualPart nearestGround = null;

        foreach (VisualPart part in parts)
        {
            if (part.IsGround &&
                part.Distance <= searchRadius)
            {
                nearestGround = part;
                break;
            }
        }

        Material groundMaterial = null;
        float heightOffset = 0f;

        if (nearestGround != null)
        {
            groundMaterial =
                nearestGround.Renderer.sharedMaterial;

            heightOffset =
                0.02f - nearestGround.Bounds.max.y;
        }

        EnsureFloor(groundMaterial);

        Transform mapVisual = CreateMapVisual(
            generatedRoot.transform,
            localPosition + Vector3.up * heightOffset,
            localRotation,
            mapScale
        );

        Dictionary<Transform, Transform> copiedTransforms =
            new Dictionary<Transform, Transform>();

        copiedTransforms.Add(
            sourceRoot,
            mapVisual
        );

        int groundCount = 0;
        int sceneryCount = 0;
        int excludedCount = 0;

        foreach (VisualPart part in parts)
        {
            if (part.Distance > searchRadius)
            {
                continue;
            }

            // 地面は背景個数制限の対象外。
            if (part.IsGround)
            {
                CopyPart(
                    part,
                    copiedTransforms
                );

                groundCount++;
                continue;
            }

            if (sceneryCount >= maxObjects)
            {
                continue;
            }

            Bounds adjustedBounds = part.Bounds;

            adjustedBounds.center +=
                Vector3.up * heightOffset;

            // キャラクターやカメラを遮るものだけ除外。
            if (BlocksBattleSpace(adjustedBounds))
            {
                excludedCount++;
                continue;
            }

            CopyPart(
                part,
                copiedTransforms
            );

            sceneryCount++;
        }

        // ========================================
        // 城内の背景を補完
        // ========================================

        if (fillIndoorBackdrop &&
            IsIndoorField(fieldName))
        {
            BuildIndoorBackdrop(
                parts,
                sourceRoot,
                localPosition,
                localRotation,
                mapScale
            );
        }

        Debug.Log(
            $"【戦闘背景生成完了】" +
            $" 地形:{fieldName}" +
            $" / 地面:{groundCount}" +
            $" / 背景:{sceneryCount}" +
            $" / 除外:{excludedCount}",
            this
        );
    }

    public void BuildEnvironment(
        UnitView ally,
        UnitView enemy)
    {
        if (ally == null ||
            enemy == null ||
            ally.State == null ||
            enemy.State == null)
        {
            return;
        }

        BuildEnvironment(
            ally.State.Position,
            enemy.State.Position
        );
    }

    // ========================================
    // メッシュ収集
    // ========================================

    private void CollectParts(
        Transform node,
        Matrix4x4 matrix,
        List<VisualPart> parts,
        HashSet<Renderer> excludedLods)
    {
        if (!node.gameObject.activeSelf)
        {
            return;
        }

        MeshFilter filter =
            node.GetComponent<MeshFilter>();

        MeshRenderer renderer =
            node.GetComponent<MeshRenderer>();

        if (filter != null &&
            renderer != null &&
            renderer.enabled &&
            filter.sharedMesh != null &&
            !excludedLods.Contains(renderer))
        {
            Mesh mesh = filter.sharedMesh;

            if (!renderer.isPartOfStaticBatch &&
                !mesh.name.StartsWith("Combined Mesh (root:"))
            {
                Bounds bounds = TransformBounds(
                    mesh.bounds,
                    matrix
                );

                Vector3 nearest =
                    bounds.ClosestPoint(Vector3.zero);

                float distance =
                    new Vector2(
                        nearest.x,
                        nearest.z
                    ).magnitude;

                // 屋内壁の候補も取得するため、
                // ここでは距離制限をかけない。
                parts.Add(new VisualPart
                {
                    Filter = filter,
                    Renderer = renderer,
                    Matrix = matrix,
                    Bounds = bounds,
                    IsGround = IsGround(bounds),
                    Distance = distance
                });
            }
        }

        foreach (Transform child in node)
        {
            Matrix4x4 childMatrix =
                matrix * Matrix4x4.TRS(
                    child.localPosition,
                    child.localRotation,
                    child.localScale
                );

            CollectParts(
                child,
                childMatrix,
                parts,
                excludedLods
            );
        }
    }

    // ========================================
    // 地面判定
    // ========================================

    private bool IsGround(Bounds bounds)
    {
        Vector3 size = bounds.size;

        return size.x >= 0.3f &&
               size.z >= 0.3f &&
               size.y <= 0.6f &&
               bounds.max.y >= -1f &&
               bounds.max.y <= 0.5f;
    }

    // ========================================
    // キャラクター・カメラとの干渉判定
    // ========================================

    private bool BlocksBattleSpace(Bounds bounds)
    {
        float length =
            laneHalfLength + sceneryMargin;

        float depth =
            laneHalfDepth + sceneryMargin;

        bool overlapsX =
            bounds.min.x < length &&
            bounds.max.x > -length;

        bool overlapsZ =
            bounds.min.z < depth &&
            bounds.max.z > -depth;

        // キャラクターの移動経路を遮る物。
        if (overlapsX &&
            overlapsZ &&
            bounds.min.y < 2.2f &&
            bounds.max.y > 0.1f)
        {
            return true;
        }

        // カメラからキャラクターまでの視線を確認。
        Transform cameraPoint =
            transform.Find("CameraPoint");

        Vector3 cameraPosition =
            cameraPoint != null
                ? transform.InverseTransformPoint(
                    cameraPoint.position
                )
                : new Vector3(0f, 2.8f, -8.5f);

        float actorX = laneHalfLength - 0.5f;

        // 味方・中央・敵の3地点を確認。
        for (int i = -1; i <= 1; i++)
        {
            for (int h = 0; h < 2; h++)
            {
                Vector3 focus = new Vector3(
                    actorX * i,
                    h == 0 ? 0.5f : 1.5f,
                    0f
                );

                Vector3 direction =
                    focus - cameraPosition;

                float distance = direction.magnitude;

                if (distance <= 0.001f)
                {
                    continue;
                }

                Ray ray = new Ray(
                    cameraPosition,
                    direction.normalized
                );

                if (bounds.IntersectRay(
                    ray,
                    out float hitDistance) &&
                    hitDistance < distance - 0.05f)
                {
                    return true;
                }
            }
        }

        // 奥にある背景は残す。
        return false;
    }

    // ========================================
    // 屋内ステージ判定
    // ========================================

    private bool IsIndoorField(string fieldName)
    {
        if (indoorFieldNames == null)
        {
            return false;
        }

        foreach (string indoorName in indoorFieldNames)
        {
            if (string.Equals(
                indoorName?.Trim(),
                fieldName?.Trim(),
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // ========================================
    // 元の壁から背景を補完
    // ========================================

    private void BuildIndoorBackdrop(
        List<VisualPart> parts,
        Transform sourceRoot,
        Vector3 mapPosition,
        Quaternion mapRotation,
        Vector3 mapScale)
    {
        VisualPart selectedWall = null;

        Quaternion wallRotation =
            Quaternion.identity;

        Bounds wallBounds = new Bounds();

        float bestScore =
            float.NegativeInfinity;

        // 元のマップから壁の候補を自動検索する。
        foreach (VisualPart part in parts)
        {
            if (part.IsGround)
            {
                continue;
            }

            // 扉・門は背景の壁に使わない（並べるとドアがいくつも並んでしまう）
            if (HasExcludedName(part.Filter.transform))
            {
                continue;
            }

            if (!TryGetWallShape(
                part,
                out Quaternion alignRotation,
                out Bounds alignedBounds))
            {
                continue;
            }

            bool namedWall = HasWallName(
                part.Filter.transform
            );

            float score =
                (namedWall ? 1000f : 0f)
                - part.Distance
                + Mathf.Min(
                    alignedBounds.size.x,
                    10f
                ) * 0.1f;

            if (score > bestScore)
            {
                bestScore = score;
                selectedWall = part;
                wallRotation = alignRotation;
                wallBounds = alignedBounds;
            }
        }

        if (selectedWall == null)
        {
            Debug.LogWarning(
                "背景補完用の壁メッシュが見つかりません。",
                this
            );

            return;
        }

        GameObject backdrop =
            new GameObject("IndoorBackdrop");

        backdrop.transform.SetParent(
            generatedRoot.transform,
            false
        );

        // 壁の見た目を複製。
        GameObject template =
            new GameObject("WallTile");

        template.transform.SetParent(
            backdrop.transform,
            false
        );

        template.transform.localRotation =
            wallRotation;

        Transform wallMapVisual = CreateMapVisual(
            template.transform,
            mapPosition,
            mapRotation,
            mapScale
        );

        Dictionary<Transform, Transform> copied =
            new Dictionary<Transform, Transform>();

        copied.Add(
            sourceRoot,
            wallMapVisual
        );

        MeshRenderer wallRenderer = CopyPart(
            selectedWall,
            copied
        );

        // 補完した壁から余計な影を発生させない。
        wallRenderer.shadowCastingMode =
            UnityEngine.Rendering.ShadowCastingMode.Off;

        // 少し重ねて並べ、壁と壁の継ぎ目にすき間が出ないようにする
        float tileWidth =
            Mathf.Max(0.1f, wallBounds.size.x)
            * (1f - backdropTileOverlap);

        float tileHeight =
            Mathf.Max(0.1f, wallBounds.size.y)
            * (1f - backdropTileOverlap);

        int columns = Mathf.Clamp(
            Mathf.CeilToInt(backdropWidth / tileWidth),
            1,
            64
        );

        int rows = Mathf.Clamp(
            Mathf.CeilToInt(backdropHeight / tileHeight),
            1,
            12
        );

        int count = 0;

        // 元の壁を引き伸ばさずに並べる。
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                GameObject tile = count == 0
                    ? template
                    : Instantiate(
                        template,
                        backdrop.transform,
                        false
                    );

                tile.name = $"Wall_{x}_{y}";

                Vector3 desiredCenter =
                    new Vector3(
                        (x - (columns - 1) * 0.5f)
                            * tileWidth,

                        (y + 0.5f) * tileHeight,

                        backdropDepth
                            + wallBounds.extents.z
                    );

                tile.transform.localPosition =
                    desiredCenter - wallBounds.center;

                tile.transform.localRotation =
                    wallRotation;

                count++;
            }
        }

        Debug.Log(
            $"【屋内背景補完】" +
            $" 壁:{selectedWall.Filter.name}" +
            $" / 生成数:{count}",
            this
        );
    }

    // ========================================
    // 壁の形状判定
    // ========================================

    private bool TryGetWallShape(
        VisualPart part,
        out Quaternion alignRotation,
        out Bounds alignedBounds)
    {
        alignRotation = Quaternion.identity;
        alignedBounds = part.Bounds;

        if (part.Bounds.size.y < 1.7f)
        {
            return false;
        }

        Bounds meshBounds =
            part.Filter.sharedMesh.bounds;

        Vector3 size = meshBounds.size;

        Vector3[] axes =
        {
            part.Matrix.MultiplyVector(
                Vector3.right * size.x
            ),

            part.Matrix.MultiplyVector(
                Vector3.up * size.y
            ),

            part.Matrix.MultiplyVector(
                Vector3.forward * size.z
            )
        };

        Vector3 wallDirection = Vector3.zero;
        float longest = 0f;

        foreach (Vector3 axis in axes)
        {
            Vector3 horizontal = new Vector3(
                axis.x,
                0f,
                axis.z
            );

            float length = horizontal.magnitude;

            // 水平方向の長い辺を取得する。
            if (length > longest &&
                Mathf.Abs(axis.y) <= length * 0.3f)
            {
                longest = length;
                wallDirection = horizontal;
            }
        }

        if (longest < 2f)
        {
            return false;
        }

        float angle = Vector3.SignedAngle(
            wallDirection,
            Vector3.right,
            Vector3.up
        );

        alignRotation = Quaternion.AngleAxis(
            angle,
            Vector3.up
        );

        Matrix4x4 alignedMatrix =
            Matrix4x4.Rotate(alignRotation)
            * part.Matrix;

        alignedBounds = TransformBounds(
            meshBounds,
            alignedMatrix
        );

        Vector3 alignedSize =
            alignedBounds.size;

        // 横長・縦長で、奥行きの薄い形を壁と判定。
        // （城の石壁は厚みがあるので、厚みは短い辺の 45% まで許す）
        return alignedSize.x >= 2f &&
               alignedSize.y >= 1.7f &&
               alignedSize.z <= Mathf.Max(
                   0.8f,
                   Mathf.Min(
                       alignedSize.x,
                       alignedSize.y
                   ) * 0.45f
               );
    }

    private bool HasExcludedName(Transform node)
    {
        if (backdropExcludeNames == null)
        {
            return false;
        }

        while (node != null)
        {
            string objectName =
                node.name.ToLowerInvariant();

            foreach (string word in backdropExcludeNames)
            {
                if (!string.IsNullOrWhiteSpace(word) &&
                    objectName.Contains(word.Trim().ToLowerInvariant()))
                {
                    return true;
                }
            }

            node = node.parent;
        }

        return false;
    }

    private bool HasWallName(Transform node)
    {
        while (node != null)
        {
            string objectName =
                node.name.ToLowerInvariant();

            if (objectName.Contains("wall") ||
                objectName.Contains("kabe") ||
                objectName.Contains("壁"))
            {
                return true;
            }

            node = node.parent;
        }

        return false;
    }

    // ========================================
    // マップ見た目用の親
    // ========================================

    private Transform CreateMapVisual(
        Transform parent,
        Vector3 position,
        Quaternion rotation,
        Vector3 scale)
    {
        GameObject mapVisual =
            new GameObject("MapVisual");

        mapVisual.transform.SetParent(
            parent,
            false
        );

        mapVisual.transform.localPosition = position;
        mapVisual.transform.localRotation = rotation;
        mapVisual.transform.localScale = scale;

        return mapVisual.transform;
    }

    // ========================================
    // 見た目だけ複製
    // ========================================

    private MeshRenderer CopyPart(
        VisualPart part,
        Dictionary<Transform, Transform> copiedTransforms)
    {
        Transform target = GetCopiedTransform(
            part.Filter.transform,
            copiedTransforms
        );

        MeshFilter filter =
            target.gameObject.AddComponent<MeshFilter>();

        filter.sharedMesh =
            part.Filter.sharedMesh;

        MeshRenderer renderer =
            target.gameObject.AddComponent<MeshRenderer>();

        renderer.sharedMaterials =
            part.Renderer.sharedMaterials;

        renderer.shadowCastingMode =
            part.Renderer.shadowCastingMode;

        renderer.receiveShadows =
            part.Renderer.receiveShadows;

        return renderer;
    }

    private Transform GetCopiedTransform(
        Transform source,
        Dictionary<Transform, Transform> copiedTransforms)
    {
        if (copiedTransforms.TryGetValue(
            source,
            out Transform existing))
        {
            return existing;
        }

        Transform parent = GetCopiedTransform(
            source.parent,
            copiedTransforms
        );

        GameObject copy =
            new GameObject(source.name + "_Duel");

        copy.transform.SetParent(parent, false);

        copy.transform.localPosition =
            source.localPosition;

        copy.transform.localRotation =
            source.localRotation;

        copy.transform.localScale =
            source.localScale;

        copiedTransforms.Add(
            source,
            copy.transform
        );

        return copy.transform;
    }

    // ========================================
    // 地面の補完
    // ========================================

    private void EnsureFloor(Material material)
    {
        if (floorRenderer == null)
        {
            Transform floor = transform.Find("Floor");

            if (floor != null)
            {
                floorRenderer =
                    floor.GetComponentInChildren<Renderer>(
                        true
                    );
            }
        }

        if (floorRenderer != null)
        {
            if (!floorMaterialCached)
            {
                originalFloorMaterial =
                    floorRenderer.sharedMaterial;

                floorMaterialCached = true;
            }

            Transform floor = transform.Find("Floor");

            if (floor != null)
            {
                floor.gameObject.SetActive(true);
            }

            floorRenderer.gameObject.SetActive(true);
            floorRenderer.enabled = true;

            floorRenderer.sharedMaterial =
                useStageFloorMaterial && material != null
                    ? material
                    : originalFloorMaterial;

            return;
        }

        GameObject fallback =
            GameObject.CreatePrimitive(
                PrimitiveType.Cube
            );

        fallback.name = "GeneratedFloor";

        fallback.transform.SetParent(
            generatedRoot.transform,
            false
        );

        fallback.transform.localPosition =
            new Vector3(0f, -0.12f, 0f);

        fallback.transform.localScale =
            new Vector3(50f, 0.2f, 50f);

        Collider collider =
            fallback.GetComponent<Collider>();

        if (collider != null)
        {
            collider.enabled = false;
            Destroy(collider);
        }

        if (useStageFloorMaterial &&
            material != null)
        {
            fallback.GetComponent<Renderer>()
                .sharedMaterial = material;
        }
    }

    // ========================================
    // LODの重複防止
    // ========================================

    private HashSet<Renderer> CollectExcludedLods(
        Transform root)
    {
        HashSet<Renderer> excluded =
            new HashSet<Renderer>();

        HashSet<Renderer> mainRenderers =
            new HashSet<Renderer>();

        foreach (LODGroup group in
            root.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] lods = group.GetLODs();

            if (lods.Length == 0)
            {
                continue;
            }

            foreach (Renderer renderer in lods[0].renderers)
            {
                if (renderer != null)
                {
                    mainRenderers.Add(renderer);
                }
            }

            for (int i = 1; i < lods.Length; i++)
            {
                foreach (Renderer renderer in lods[i].renderers)
                {
                    if (renderer != null)
                    {
                        excluded.Add(renderer);
                    }
                }
            }
        }

        excluded.ExceptWith(mainRenderers);

        return excluded;
    }

    // ========================================
    // Boundsの座標変換
    // ========================================

    private static Bounds TransformBounds(
        Bounds original,
        Matrix4x4 matrix)
    {
        Vector3 min = original.min;
        Vector3 max = original.max;

        Bounds result = new Bounds(
            matrix.MultiplyPoint3x4(min),
            Vector3.zero
        );

        for (int x = 0; x < 2; x++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int z = 0; z < 2; z++)
                {
                    Vector3 point = new Vector3(
                        x == 0 ? min.x : max.x,
                        y == 0 ? min.y : max.y,
                        z == 0 ? min.z : max.z
                    );

                    result.Encapsulate(
                        matrix.MultiplyPoint3x4(point)
                    );
                }
            }
        }

        return result;
    }

    // ========================================
    // 背景削除
    // ========================================

    public void ClearEnvironment()
    {
        if (generatedRoot != null)
        {
            generatedRoot.SetActive(false);

            Destroy(generatedRoot);

            generatedRoot = null;
        }

        if (floorRenderer != null &&
            floorMaterialCached)
        {
            floorRenderer.sharedMaterial =
                originalFloorMaterial;
        }
    }

    // ========================================
    // デバッグ
    // ========================================

    [ContextMenu("戦闘背景プレビュー")]
    public void PreviewEnvironment()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning(
                "Play中に実行してください。"
            );

            return;
        }

        BuildEnvironment(
            previewAllyCell,
            previewEnemyCell
        );
    }

    [ContextMenu("戦闘背景削除")]
    public void ClearPreview()
    {
        ClearEnvironment();
    }
}