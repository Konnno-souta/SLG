using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(UnitView))]
public sealed class BattleUnitTeamRing : MonoBehaviour
{
    [Header("èäëÆï É}ÉeÉäÉAÉã")]
    [SerializeField] private Material allyMaterial;
    [SerializeField] private Material enemyMaterial;

    [Header("å©ÇΩñ⁄")]
    [SerializeField, Min(0.05f)]
    private float radius = 0.42f;

    [SerializeField, Min(0.01f)]
    private float width = 0.075f;

    [SerializeField] private float height = 0.06f;

    [SerializeField, Range(12, 96)]
    private int segments = 40;

    private UnitView unit;
    private Mesh ringMesh;
    private MeshRenderer ringRenderer;

    private void Awake()
    {
        unit = GetComponent<UnitView>();
    }

    private void LateUpdate()
    {
        if (unit == null || unit.State == null)
            return;

        bool alive =
            unit.State.CombatStats == null ||
            !unit.State.CombatStats.IsDead;

        Material material =
            unit.State.Team == UnitTeam.Ally
                ? allyMaterial
                : enemyMaterial;

        if (alive && material != null &&
            ringRenderer == null)
        {
            BuildRing();
        }

        if (ringRenderer == null)
            return;

        ringRenderer.enabled =
            alive && material != null;

        if (ringRenderer.sharedMaterial != material)
            ringRenderer.sharedMaterial = material;
    }

    private void BuildRing()
    {
        GameObject ring =
            new GameObject("TeamRing");

        ring.layer = gameObject.layer;
        ring.transform.SetParent(transform, false);

        ring.transform.localPosition =
            Vector3.up * height;

        MeshFilter filter =
            ring.AddComponent<MeshFilter>();

        ringRenderer =
            ring.AddComponent<MeshRenderer>();

        ringRenderer.shadowCastingMode =
            ShadowCastingMode.Off;

        ringRenderer.receiveShadows = false;

        int count = Mathf.Max(12, segments);

        float outer = Mathf.Max(0.05f, radius);
        float inner = Mathf.Max(0.01f, outer - width);

        Vector3[] vertices = new Vector3[count * 2];
        int[] triangles = new int[count * 6];

        for (int i = 0; i < count; i++)
        {
            float angle =
                i * Mathf.PI * 2f / count;

            Vector3 direction = new Vector3(
                Mathf.Cos(angle),
                0f,
                Mathf.Sin(angle)
            );

            int a = i * 2;
            int b = ((i + 1) % count) * 2;
            int t = i * 6;

            vertices[a] = direction * outer;
            vertices[a + 1] = direction * inner;

            triangles[t] = a;
            triangles[t + 1] = a + 1;
            triangles[t + 2] = b;

            triangles[t + 3] = b;
            triangles[t + 4] = a + 1;
            triangles[t + 5] = b + 1;
        }

        ringMesh = new Mesh
        {
            name = "TeamRingMesh"
        };

        ringMesh.vertices = vertices;
        ringMesh.triangles = triangles;

        ringMesh.RecalculateNormals();
        ringMesh.RecalculateBounds();

        filter.sharedMesh = ringMesh;
    }

    private void OnDisable()
    {
        if (ringRenderer != null)
            ringRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        if (ringRenderer != null)
            Destroy(ringRenderer.gameObject);

        if (ringMesh != null)
            Destroy(ringMesh);
    }
}