// ============================================================================
// Mushrooms.cs - Grid of destructible mushroom obstacles.
// Amber/red 3D wireframe mushrooms (tall dome, rim, under-rim, stem, glow
// base; dimmer with distance), 4 HP each.
// Bullets damage them (white hit flash, color shifts toward yellow, they
// shrink); at 0 HP they burst into shards. The centipede treats them as walls,
// and killed segments can leave volatile ones.
// Chain Reaction: segments leave VOLATILE mushrooms (cyan-white, 1 HP). Shooting
// one explodes it (radius 2): kills segments/player, destroys mushrooms
// and sets off other volatile ones 0.1s later with a rising score multiplier.
// ============================================================================
using System.Collections.Generic;
using UnityEngine;

public class Mushrooms : MonoBehaviour
{
    const int MaxHp = 2;
    const float FlashTime = 0.07f;
    int[,] hp;
    GameObject[,] objs;
    readonly Dictionary<Vector2Int, float> flashing = new Dictionary<Vector2Int, float>();
    readonly List<Vector2Int> flashDone = new List<Vector2Int>();
    // chain reaction state
    public const float BlastR = 2f, PlayerBlastR = 2.5f;
    static readonly Color VolCol = new Color(0.7f, 1f, 1f);
    readonly HashSet<Vector2Int> vols = new HashSet<Vector2Int>();
    readonly Dictionary<Vector2Int, Transform> sparks = new Dictionary<Vector2Int, Transform>();
    readonly Dictionary<Vector2Int, Vector2> pending = new Dictionary<Vector2Int, Vector2>(); // cell -> (time, link)
    readonly List<Vector2Int> due = new List<Vector2Int>();

    public void Build(int count)
    {
        hp = new int[Bootstrap.Cols, Bootstrap.Rows];
        objs = new GameObject[Bootstrap.Cols, Bootstrap.Rows];
        int placed = 0, guard = 0;
        while (placed < count && guard++ < 2000)
        {
            int x = Random.Range(0, Bootstrap.Cols);
            int y = Random.Range(1, Bootstrap.Rows - 1); // keep the top spawn row clear
            if (Spawn(x, y)) placed++;
        }
    }

    // New wave: clear normal mushrooms (volatile ones stay) and scatter a fresh set.
    public void ResetNormals(int count)
    {
        for (int x = 0; x < Bootstrap.Cols; x++)
            for (int y = 0; y < Bootstrap.Rows; y++)
                if (hp[x, y] > 0 && !vols.Contains(new Vector2Int(x, y)))
                {
                    hp[x, y] = 0;
                    flashing.Remove(new Vector2Int(x, y));
                    Destroy(objs[x, y]);
                    objs[x, y] = null;
                }
        int placed = 0, guard = 0;
        while (placed < count && guard++ < 2000)
            if (Spawn(Random.Range(0, Bootstrap.Cols), Random.Range(1, Bootstrap.Rows - 2))) placed++;
    }

    public static bool In(int x, int y) => x >= 0 && x < Bootstrap.Cols && y >= 0 && y < Bootstrap.Rows;

    public bool Has(int x, int y) => In(x, y) && hp[x, y] > 0;

    static readonly Color[] Shades =
    {
        new Color(0.75f, 0.06f, 0.08f), // 1 HP: dark red, flickers
        new Color(0.8f, 0.08f, 0.06f),  // 2 HP: dark red
        new Color(1f, 0.2f, 0.08f),     // 3 HP: red
        new Color(1f, 0.5f, 0.1f)       // 4 HP: orange
    };
    static Color ColorFor(int h) => h >= 2 ? Shades[3] : Shades[0]; // 2 HP orange, 1 HP dark red flicker

    static Color ColAt(int x, int y, int h) => Bootstrap.Dim(ColorFor(h), Bootstrap.Depth(y));

    public bool SpawnVolatile(int x, int y) => Spawn(x, y, true);

    public bool Spawn(int x, int y, bool vol = false)
    {
        if (!In(x, y) || hp[x, y] > 0) return false;
        hp[x, y] = vol ? 1 : MaxHp;
        Color c = vol ? VolCol : ColAt(x, y, MaxHp);
        var go = new GameObject("Mushroom");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(x, y, 0f);
        SetSize(go, 1f);
        go.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        var t = go.transform;
        Vector3 rim = new Vector3(0f, 0f, -0.3f); // up is -z, floor at z = 0.5
        Bootstrap.Gameplay(true);
        Bootstrap.Wire(t, Bootstrap.Ring(12, 0.4f, 0.4f, rim, 0), c, 0.045f, true);                     // rim
        Bootstrap.Wire(t, Bootstrap.Ring(10, 0.35f, 0.35f, new Vector3(0f, 0f, -0.46f), 0), c, 0.03f, true, false); // latitude 1
        Bootstrap.Wire(t, Bootstrap.Ring(10, 0.26f, 0.26f, new Vector3(0f, 0f, -0.6f), 0), c, 0.03f, true, false);  // latitude 2
        Bootstrap.Wire(t, Bootstrap.Ring(8, 0.13f, 0.13f, new Vector3(0f, 0f, -0.72f), 0), c, 0.03f, true, false);  // latitude 3
        Bootstrap.Wire(t, Bootstrap.Ring(9, 0.4f, 0.48f, rim, 1, 180f, 360f), c, 0.04f);                // dome arc XZ
        Bootstrap.Wire(t, Bootstrap.Ring(9, 0.4f, 0.48f, rim, 2, 180f, 360f), c, 0.03f, false, false);  // dome arc YZ
        // flared stem
        Bootstrap.Wire(t, new[] { new Vector3(-0.09f, 0f, -0.3f), new Vector3(-0.1f, 0f, 0.2f), new Vector3(-0.18f, 0f, 0.48f), new Vector3(0.18f, 0f, 0.48f), new Vector3(0.1f, 0f, 0.2f), new Vector3(0.09f, 0f, -0.3f) },
                       c, 0.035f, false, false);
        Bootstrap.Wire(t, new[] { new Vector3(0f, -0.09f, -0.3f), new Vector3(0f, -0.1f, 0.2f), new Vector3(0f, -0.18f, 0.48f), new Vector3(0f, 0.18f, 0.48f), new Vector3(0f, 0.1f, 0.2f), new Vector3(0f, 0.09f, -0.3f) },
                       c, 0.03f, false, false);
        // small spots on the cap
        foreach (var sp in new[] { new Vector3(0.2f, 0.08f, -0.58f), new Vector3(-0.16f, 0.17f, -0.55f), new Vector3(0.02f, -0.22f, -0.6f) })
            Bootstrap.Wire(t, Bootstrap.Ring(6, 0.05f, 0.05f, sp, 0), c, 0.025f, true, false);
        Bootstrap.Wire(t, Bootstrap.Ring(10, 0.12f, 0.12f, new Vector3(0f, 0f, 0.49f), 0), Bootstrap.Fade(c, 0.7f), 0.025f, true); // soft base glow
        if (vol)
        {
            var spark = Bootstrap.Wire(t, Bootstrap.OctaPts(0.08f), Color.white, 0.03f);
            spark.transform.localPosition = new Vector3(0f, 0f, -0.92f);
            sparks[new Vector2Int(x, y)] = spark.transform;
            vols.Add(new Vector2Int(x, y));
        }
        Bootstrap.Gameplay(false);
        objs[x, y] = go;
        return true;
    }

    void Update()
    {
        // last-HP mushrooms flicker
        if (Random.value < 0.3f)
            for (int x = 0; x < Bootstrap.Cols; x++)
                for (int y = 0; y < Bootstrap.Rows; y++)
                    if (hp[x, y] == 1 && !flashing.ContainsKey(new Vector2Int(x, y)) && !vols.Contains(new Vector2Int(x, y)))
                        Bootstrap.SetWireColor(objs[x, y], Bootstrap.Dim(ColAt(x, y, 1), Random.Range(0.35f, 1.3f)));
        // volatile: pulsing halo + flickering spark
        foreach (var v in vols)
        {
            if (objs[v.x, v.y] == null) continue;
            Bootstrap.SetWireColor(objs[v.x, v.y], Bootstrap.Dim(VolCol, 0.75f + 0.4f * Mathf.Sin(Time.time * 9f + v.x)));
            Transform sp;
            if (sparks.TryGetValue(v, out sp) && sp != null) sp.localScale = Vector3.one * Random.Range(0.4f, 1.8f);
        }
        // pending chain links (collect first, then explode: explosions add new pending entries)
        if (pending.Count > 0)
        {
            due.Clear();
            foreach (var kv in pending) if (Time.time >= kv.Value.x) due.Add(kv.Key);
            foreach (var d in due)
            {
                Vector2 e;
                if (pending.TryGetValue(d, out e)) Explode(d.x, d.y, (int)e.y);
            }
        }
        if (flashing.Count == 0) return;
        flashDone.Clear();
        var keys = new List<Vector2Int>(flashing.Keys);
        foreach (var k in keys)
        {
            float t = flashing[k] - Time.deltaTime;
            flashing[k] = t;
            if (t <= 0f) flashDone.Add(k);
        }
        foreach (var k in flashDone)
        {
            flashing.Remove(k);
            if (Has(k.x, k.y)) Bootstrap.SetWireColor(objs[k.x, k.y], ColAt(k.x, k.y, hp[k.x, k.y]));
        }
    }

    const float VisualScale = 1.5f;

    // Visual-only scale; keeps the stem base resting on the floor (local z 0.5).
    static void SetSize(GameObject go, float k)
    {
        float s = VisualScale * k;
        Vector3 p = go.transform.localPosition;
        go.transform.localScale = Vector3.one * s;
        go.transform.localPosition = new Vector3(p.x, p.y, 0.5f - 0.49f * s);
    }

    // Returns true if a mushroom was at (x,y) and absorbed the hit.
    public bool Damage(int x, int y)
    {
        if (!Has(x, y)) return false;
        if (vols.Contains(new Vector2Int(x, y))) { Explode(x, y, 1); return true; }
        hp[x, y]--;
        if (hp[x, y] <= 0)
        {
            Remove(x, y, 10);
            Bootstrap.I.AddScore(5);
        }
        else
        {
            Bootstrap.SetWireColor(objs[x, y], Color.white);
            flashing[new Vector2Int(x, y)] = FlashTime;
            SetSize(objs[x, y], 0.4f + 0.6f * hp[x, y] / MaxHp);
            Bootstrap.I.Play(Bootstrap.Snd.Hit);
        }
        return true;
    }

    void Explode(int x, int y, int link)
    {
        var B = Bootstrap.I;
        var cell = new Vector2Int(x, y);
        pending.Remove(cell);
        if (B.state != Bootstrap.State.Playing || !vols.Contains(cell) || !Has(x, y)) return;
        Remove(x, y, 18);
        int mult = link + 1;
        Vector3 center = new Vector3(x, y, 0f);
        Bootstrap.BlastRing(center, BlastR);
        B.Shake(Mathf.Min(0.12f + 0.06f * link, 0.5f));
        B.PlayChain(link);
        if (mult >= 3) B.ShowChain(mult);

        // mushrooms in range: normal ones destroyed outright, volatile ones queued (0.1s) with an arc
        int r = Mathf.CeilToInt(BlastR);
        for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                if (dx * dx + dy * dy > BlastR * BlastR) continue;
                int nx = x + dx, ny = y + dy;
                if (!Has(nx, ny)) continue;
                var nc = new Vector2Int(nx, ny);
                if (vols.Contains(nc))
                {
                    if (!pending.ContainsKey(nc))
                    {
                        pending[nc] = new Vector2(Time.time + 0.1f, link + 1);
                        Bootstrap.Arc(center, new Vector3(nx, ny, 0f), VolCol);
                    }
                }
                else
                {
                    Remove(nx, ny, 8);
                    B.AddScore(5 * mult);
                }
            }
        // enemies (after the mushroom scan, so freshly spawned volatile mushrooms don't chain this frame)
        B.centipede.BlastKill(new Vector2(x, y), BlastR, mult);
        if (B.player.Vulnerable && Vector2.Distance(B.player.transform.localPosition, new Vector2(x, y)) <= PlayerBlastR)
            B.PlayerHit();
    }

    void Remove(int x, int y, int shards)
    {
        var rc = new Vector2Int(x, y);
        Bootstrap.Burst(new Vector3(x, y, -0.3f), vols.Contains(rc) ? VolCol : ColorFor(Mathf.Max(hp[x, y], 1)), shards, 5f);
        vols.Remove(rc);
        sparks.Remove(rc);
        hp[x, y] = 0;
        flashing.Remove(new Vector2Int(x, y));
        Destroy(objs[x, y]);
        objs[x, y] = null;
        Bootstrap.I.Play(Bootstrap.Snd.Hit);
    }
}
