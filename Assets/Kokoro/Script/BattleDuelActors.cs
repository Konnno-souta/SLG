using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 戦闘演出用のキャラクターを生成する。
/// 実際のユニットの座標やステータスは変更しない。
/// </summary>
public sealed class BattleDuelActors : MonoBehaviour
{
    [Header("戦闘背景")]
    [SerializeField]
    private BattleDuelEnvironment environment;

    [Header("キャラクター配置位置")]
    [SerializeField]
    private Transform allyPoint;

    [SerializeField]
    private Transform enemyPoint;

    [Header("確認用（空欄なら自動選択）")]
    [SerializeField]
    private UnitView previewAlly;

    [SerializeField]
    private UnitView previewEnemy;

    private GameObject actorRoot;

    private readonly Dictionary<UnitView, Transform>
        actorTransforms =
            new Dictionary<UnitView, Transform>();

    public bool IsPrepared { get; private set; }

    // ========================================
    // 戦闘演出の準備
    // ========================================

    public bool TryPrepare(
        UnitView attacker,
        UnitView defender)
    {
        ClearPresentation();

        if (attacker == null ||
            defender == null ||
            attacker.State == null ||
            defender.State == null)
        {
            return false;
        }

        if (!BattleUnitLife.IsAlive(attacker) ||
            !BattleUnitLife.IsAlive(defender) ||
            attacker.State.Team == defender.State.Team)
        {
            return false;
        }

        if (environment == null)
        {
            environment =
                GetComponent<BattleDuelEnvironment>();
        }

        if (allyPoint == null)
        {
            allyPoint = transform.Find("AllyPoint");
        }

        if (enemyPoint == null)
        {
            enemyPoint = transform.Find("EnemyPoint");
        }

        if (environment == null ||
            allyPoint == null ||
            enemyPoint == null)
        {
            Debug.LogWarning(
                "BattleDuelActorsの参照が不足しています。",
                this
            );

            return false;
        }

        // 攻撃側に関係なく、味方を左側に配置。
        UnitView ally =
            attacker.State.Team == UnitTeam.Ally
                ? attacker
                : defender;

        UnitView enemy =
            attacker.State.Team == UnitTeam.Enemy
                ? attacker
                : defender;

        // 現在の戦闘地点から背景を作る。
        environment.BuildEnvironment(
            ally.State.Position,
            enemy.State.Position
        );

        actorRoot = new GameObject("DuelActors");

        actorRoot.transform.SetParent(
            transform,
            false
        );

        Transform allyActor = CreateActor(
            ally,
            allyPoint,
            "AllyActor"
        );

        Transform enemyActor = CreateActor(
            enemy,
            enemyPoint,
            "EnemyActor"
        );

        if (allyActor == null ||
            enemyActor == null)
        {
            ClearPresentation();
            return false;
        }

        actorTransforms.Add(ally, allyActor);
        actorTransforms.Add(enemy, enemyActor);

        IsPrepared = true;

        Debug.Log(
            $"【戦闘演出準備完了】" +
            $"{ally.name} VS {enemy.name}",
            this
        );

        return true;
    }

    // ========================================
    // キャラクターの複製
    // ========================================

    private Transform CreateActor(
        UnitView source,
        Transform point,
        string actorName)
    {
        GameObject actor = new GameObject(actorName);

        actor.transform.SetParent(
            actorRoot.transform,
            false
        );

        actor.transform.SetPositionAndRotation(
            point.position,
            point.rotation
        );

        actor.transform.localScale =
            source.transform.lossyScale;

        // ボーンやモデルの親子関係を維持する。
        Dictionary<Transform, Transform> copied =
            new Dictionary<Transform, Transform>();

        copied.Add(
            source.transform,
            actor.transform
        );

        CopyHierarchy(
            source.transform,
            actor.transform,
            copied
        );

        int rendererCount = 0;

        // 通常の3Dモデルを複製。
        foreach (MeshRenderer original in
            source.GetComponentsInChildren<MeshRenderer>())
        {
            if (!original.enabled ||
                original.isPartOfStaticBatch)
            {
                continue;
            }

            MeshFilter originalFilter =
                original.GetComponent<MeshFilter>();

            if (originalFilter == null ||
                originalFilter.sharedMesh == null)
            {
                continue;
            }

            if (!copied.TryGetValue(
                original.transform,
                out Transform destination))
            {
                continue;
            }

            MeshFilter filter =
                destination.gameObject
                    .AddComponent<MeshFilter>();

            filter.sharedMesh =
                originalFilter.sharedMesh;

            MeshRenderer renderer =
                destination.gameObject
                    .AddComponent<MeshRenderer>();

            CopyRendererSettings(
                original,
                renderer
            );

            rendererCount++;
        }

        // ボーンを使用するモデルの複製。
        foreach (SkinnedMeshRenderer original in
            source.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!original.enabled ||
                original.sharedMesh == null)
            {
                continue;
            }

            if (!copied.TryGetValue(
                original.transform,
                out Transform destination))
            {
                continue;
            }

            Transform[] originalBones =
                original.bones;

            Transform[] newBones =
                new Transform[originalBones.Length];

            bool validBones = true;

            for (int i = 0; i < originalBones.Length; i++)
            {
                if (originalBones[i] == null)
                {
                    continue;
                }

                if (!copied.TryGetValue(
                    originalBones[i],
                    out newBones[i]))
                {
                    validBones = false;
                    break;
                }
            }

            if (!validBones)
            {
                continue;
            }

            Transform newRootBone = null;

            if (original.rootBone != null &&
                !copied.TryGetValue(
                    original.rootBone,
                    out newRootBone))
            {
                continue;
            }

            SkinnedMeshRenderer renderer =
                destination.gameObject
                    .AddComponent<SkinnedMeshRenderer>();

            renderer.sharedMesh =
                original.sharedMesh;

            renderer.bones = newBones;
            renderer.rootBone = newRootBone;

            renderer.localBounds =
                original.localBounds;

            renderer.updateWhenOffscreen = true;

            CopyRendererSettings(
                original,
                renderer
            );

            for (int i = 0;
                i < original.sharedMesh.blendShapeCount;
                i++)
            {
                renderer.SetBlendShapeWeight(
                    i,
                    original.GetBlendShapeWeight(i)
                );
            }

            rendererCount++;
        }

        if (rendererCount == 0)
        {
            Debug.LogWarning(
                $"{source.name}のモデル取得に失敗しました。",
                this
            );

            return null;
        }

        return actor.transform;
    }

    // ========================================
    // Transformの階層を複製
    // ========================================

    private void CopyHierarchy(
        Transform source,
        Transform destination,
        Dictionary<Transform, Transform> copied)
    {
        foreach (Transform child in source)
        {
            // キャラクターのHPバーなどUIは対象外。
            if (child.GetComponent<Canvas>() != null)
            {
                continue;
            }

            GameObject copy =
                new GameObject(child.name);

            copy.transform.SetParent(
                destination,
                false
            );

            copy.transform.localPosition =
                child.localPosition;

            copy.transform.localRotation =
                child.localRotation;

            copy.transform.localScale =
                child.localScale;

            copy.SetActive(child.gameObject.activeSelf);

            copied.Add(
                child,
                copy.transform
            );

            CopyHierarchy(
                child,
                copy.transform,
                copied
            );
        }
    }

    // ========================================
    // マテリアルなどの複製
    // ========================================

    private void CopyRendererSettings(
        Renderer original,
        Renderer destination)
    {
        destination.sharedMaterials =
            original.sharedMaterials;

        destination.shadowCastingMode =
            original.shadowCastingMode;

        destination.receiveShadows =
            original.receiveShadows;

        MaterialPropertyBlock properties =
            new MaterialPropertyBlock();

        original.GetPropertyBlock(properties);

        destination.SetPropertyBlock(properties);
    }

    // ========================================
    // エフェクト連携用
    // ========================================

    public Transform GetActorTransform(UnitView unit)
    {
        if (unit == null)
        {
            return null;
        }

        if (actorTransforms.TryGetValue(
            unit,
            out Transform actor))
        {
            return actor;
        }

        // 演出用モデルがない場合は従来の位置。
        return unit.transform;
    }

    // ========================================
    // 戦闘演出の終了
    // ========================================

    public void ClearPresentation()
    {
        IsPrepared = false;

        actorTransforms.Clear();

        if (actorRoot != null)
        {
            actorRoot.SetActive(false);

            Destroy(actorRoot);

            actorRoot = null;
        }

        if (environment != null)
        {
            environment.ClearEnvironment();
        }
    }

    // ========================================
    // デバッグ
    // ========================================

    [ContextMenu("キャラクター配置プレビュー")]
    public void Preview()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning(
                "Play中に実行してください。",
                this
            );

            return;
        }

        if (previewAlly != null &&
            previewEnemy != null)
        {
            TryPrepare(
                previewAlly,
                previewEnemy
            );

            return;
        }

        UnitView[] units =
            FindObjectsByType<UnitView>(
                FindObjectsSortMode.None
            );

        UnitView ally = null;
        UnitView enemy = null;

        float nearestDistance =
            float.PositiveInfinity;

        // 最も距離の近い味方と敵を取得。
        foreach (UnitView a in units)
        {
            if (!BattleUnitLife.IsAlive(a) ||
                a.State.Team != UnitTeam.Ally)
            {
                continue;
            }

            foreach (UnitView e in units)
            {
                if (!BattleUnitLife.IsAlive(e) ||
                    e.State.Team != UnitTeam.Enemy)
                {
                    continue;
                }

                float distance =
                    (a.transform.position -
                     e.transform.position).sqrMagnitude;

                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    ally = a;
                    enemy = e;
                }
            }
        }

        TryPrepare(ally, enemy);
    }

    public Transform GetHitActorTransform(UnitView unit)
    {
        if (unit == null)
        {
            return null;
        }

        if (!IsPrepared ||
            unit.State == null ||
            actorRoot == null)
        {
            return GetActorTransform(unit);
        }

        if (actorTransforms.TryGetValue(
            unit,
            out Transform existing))
        {
            return existing;
        }

        UnitView oldUnit = null;
        Transform oldActor = null;

        // 同じ所属の演出モデルを探す。
        foreach (var pair in actorTransforms)
        {
            if (pair.Key == null ||
                pair.Key.State == null)
            {
                continue;
            }

            if (pair.Key.State.Team == unit.State.Team)
            {
                oldUnit = pair.Key;
                oldActor = pair.Value;
                break;
            }
        }

        if (oldUnit == null ||
            oldActor == null)
        {
            return unit.transform;
        }

        Transform point =
            unit.State.Team == UnitTeam.Ally
                ? allyPoint
                : enemyPoint;

        Transform newActor = CreateActor(
            unit,
            point,
            oldActor.name
        );

        if (newActor == null)
        {
            return oldActor;
        }

        oldActor.gameObject.SetActive(false);

        Destroy(oldActor.gameObject);

        actorTransforms.Remove(oldUnit);

        actorTransforms.Add(unit, newActor);

        return newActor;
    }
    [ContextMenu("キャラクター配置削除")]
    public void ClearPreview()
    {
        ClearPresentation();
    }

    private void OnDisable()
    {
        ClearPresentation();
    }
}