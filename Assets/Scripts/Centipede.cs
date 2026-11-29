// ============================================================================
// Centipede.cs - The enemy: centipede chains.
// Centipede moves on the grid tick (Bootstrap.I.tick, faster each wave). Each
// chain's head steps sideways; on a wall or mushroom it drops a row and
// reverses. Followers trail the head. Segments are rolling 3D hex prisms that
// bob in a wave, with jointed legs; heads have red eyes
// and fangs. Shot segments explode, leave a
// mushroom and split the chain (new head reverses). All dead -> next wave.
// ============================================================================
using System.Collections.Generic;
using UnityEngine;

public class Centipede : MonoBehaviour
{
    class Seg { public Vector2Int p; public bool head; public float u; public int hits; public GameObject go, body, eyes; public Transform[] legs; public LineRenderer[] lrs; }
    // Volatile-mushroom budget per centipede, shared by every piece it splits into.
    class Brood { public int used, kills; }
    const int MaxCharges = 2;
    class Chain { public List<Seg> segs = new List<Seg>(); public int dir = 1; public int vdir = -1; public Brood brood; }

    static readonly Color BodyCol = new Color(0.2f, 1f, 0.3f);
    static readonly Color HeadCol = new Color(1f, 1f, 0.85f);

    const float SegScale = 1.5f;
    readonly List<Chain> chains = new List<Chain>();
    float timer;

    // Head enters at the top; long chains trail off-grid behind it and crawl in.
    public void Build(int n, bool fromRight = false, bool fromTop = false)
    {
        var c = new Chain { dir = fromRight ? -1 : 1, vdir = -1, brood = new Brood() };
        int head = fromRight ? Bootstrap.Cols - Mathf.Min(n, Bootstrap.Cols) : Mathf.Min(n, Bootstrap.Cols) - 1;
        int row = fromRight ? Bootstrap.Rows - 2 : Bootstrap.Rows - 1;
        if (fromTop) { head = Bootstrap.Cols / 2; row = Bootstrap.Rows - 3; c.dir = Random.value < 0.5f ? 1 : -1; }
        for (int i = 0; i < n; i++)
            c.segs.Add(MakeSeg(fromTop ? new Vector2Int(head, row + i) : new Vector2Int(fromRight ? head + i : head - i, row)));
        chains.Add(c);
        Recolor(c);
    }

    Seg MakeSeg(Vector2Int p)
    {
        var go = new GameObject("Segment");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(p.x, p.y, 0f);
        go.transform.localScale = Vector3.one * SegScale; // visual only

        // rotating hex prism, axis along X (rolls as it crawls)
        var body = new GameObject("Body");
        body.transform.SetParent(go.transform, false);
        Bootstrap.Gameplay(true); // crisp: no glow bleeding between neighbours
        var ra = Bootstrap.Ring(6, 0.27f, 0.27f, new Vector3(-0.17f, 0f, 0f), 2);
        var rb = Bootstrap.Ring(6, 0.27f, 0.27f, new Vector3(0.17f, 0f, 0f), 2);
        Bootstrap.Wire(body.transform, ra, BodyCol, 0.05f, true);
        Bootstrap.Wire(body.transform, rb, BodyCol, 0.05f, true);
        var strip = new Vector3[12];
        for (int k = 0; k < 6; k += 2)
        {
            strip[k * 2] = ra[k]; strip[k * 2 + 1] = rb[k]; strip[k * 2 + 2] = rb[k + 1]; strip[k * 2 + 3] = ra[k + 1];
        }
        Bootstrap.Wire(body.transform, strip, BodyCol, 0.025f, false, false);

        // 2 pairs of jointed legs reaching down to the floor (+z)
        var legsGo = new GameObject("Legs");
        legsGo.transform.SetParent(go.transform, false);
        var legs = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            float side = i < 2 ? -1f : 1f;
            var pivot = new GameObject("Leg").transform;
            pivot.SetParent(legsGo.transform, false);
            pivot.localPosition = new Vector3(i % 2 == 0 ? -0.15f : 0.15f, 0.25f * side, 0.05f);
            Bootstrap.Wire(pivot, new[] { Vector3.zero, new Vector3(0f, 0.2f * side, -0.16f), new Vector3(0f, 0.32f * side, 0.42f) },
                           Bootstrap.Dim(BodyCol, 0.85f), 0.03f, false, false);
            legs[i] = pivot;
        }

        // head-only: red eyes + fangs (faces +x, flipped by chain direction)
        var eyes = new GameObject("Eyes");
        eyes.transform.SetParent(go.transform, false);
        for (int i = -1; i <= 1; i += 2)
        {
            var e = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(e.GetComponent<Collider>());
            e.transform.SetParent(eyes.transform, false);
            e.transform.localPosition = new Vector3(0.3f, 0.14f * i, -0.2f);
            e.transform.localScale = Vector3.one * 0.15f;
            var r = e.GetComponent<Renderer>();
            r.sharedMaterial = Bootstrap.SolidMat(new Color(1f, 0.1f, 0.1f));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Bootstrap.Wire(eyes.transform, Bootstrap.Ring(8, 0.1f, 0.1f, new Vector3(0.3f, 0.14f * i, -0.2f), 0), new Color(1f, 0.15f, 0.1f), 0.03f, true); // eye glow
            Bootstrap.Wire(eyes.transform, new[] { new Vector3(0.22f, 0.08f * i, -0.25f), new Vector3(0.4f, 0.22f * i, -0.55f), new Vector3(0.6f, 0.32f * i, -0.62f) },
                           HeadCol, 0.03f); // antenna
            Bootstrap.Wire(eyes.transform, new[] { new Vector3(0.32f, 0.12f * i, 0.05f), new Vector3(0.54f, 0.08f * i, 0.12f), new Vector3(0.47f, 0.02f * i, 0.22f) },
                           HeadCol, 0.035f);
        }
        eyes.SetActive(false);
        Bootstrap.Gameplay(false);

        var lrs = new List<LineRenderer>(body.GetComponentsInChildren<LineRenderer>());
        lrs.AddRange(legsGo.GetComponentsInChildren<LineRenderer>());
        // bright armored core ring (kept out of the recolor list so it stays hot)
        Bootstrap.Gameplay(true);
        Bootstrap.Wire(body.transform, Bootstrap.Ring(6, 0.14f, 0.14f, Vector3.zero, 2), new Color(0.85f, 1f, 0.75f), 0.035f, true);
        Bootstrap.Gameplay(false);
        return new Seg { p = p, go = go, body = body, eyes = eyes, legs = legs, lrs = lrs.ToArray() };
    }

    // head yellow-white, body fades from bright lime to deep green toward the tail
    static void ApplyColor(Seg s) =>
        Bootstrap.SetColors(s.lrs, Bootstrap.Dim(s.head ? HeadCol : Color.Lerp(new Color(0.55f, 1f, 0.3f), new Color(0.02f, 0.6f, 0.12f), s.u),
                                                 Bootstrap.Depth(s.p.y)));

    void Recolor(Chain c)
    {
        for (int i = 0; i < c.segs.Count; i++)
        {
            var s = c.segs[i];
            s.head = i == 0;
            s.u = c.segs.Count > 1 ? i / (float)(c.segs.Count - 1) : 0f;
            s.eyes.SetActive(s.head);
            s.eyes.transform.localScale = new Vector3(c.dir, 1f, 1f);
            s.body.transform.localScale = Vector3.one * (s.head ? 1.3f : 1f);
            ApplyColor(s);
        }
    }

    void Update()
    {
        var B = Bootstrap.I;
        if (B == null || transform.parent != B.root || B.state != Bootstrap.State.Playing) return;

        timer += Time.deltaTime;
        while (timer >= B.tick)
        {
            timer -= B.tick;
            Step();
        }

        // leg animation
        float t = Time.time;
        foreach (var c in chains)
            for (int i = 0; i < c.segs.Count; i++)
            {
                var sg = c.segs[i];
                float bz = -0.3f - 0.1f * Mathf.Sin(t * 6f - i * 0.7f); // wave bob along the chain (up = -z), feet stay above floor
                sg.go.transform.localPosition = new Vector3(sg.p.x, sg.p.y, bz);
                float ang = t * 140f + i * 25f;
                sg.body.transform.localRotation = Quaternion.Euler(ang, 0f, 0f);
                var legs = sg.legs;
                for (int l = 0; l < legs.Length; l++)
                {
                    float side = l < 2 ? 1f : -1f;
                    legs[l].localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 16f + i * 0.9f + l * 1.6f) * 28f * side);
                }
            }
        if (B.player.Vulnerable)
        {
            Vector2 pp = B.player.transform.localPosition;
            foreach (var c in chains)
                foreach (var s in c.segs)
                    if (Vector2.Distance(s.p, pp) < 0.75f) { B.PlayerHit(); return; }
        }
    }

    void Step()
    {
        var m = Bootstrap.I.mushrooms;
        foreach (var c in chains)
        {
            var h = c.segs[0];
            // in the player zone the chain sweeps twice as fast
            int moves = h.p.y < Bootstrap.PlayerRows ? 2 : 1;
            for (int mv = 0; mv < moves; mv++)
            {
                for (int i = c.segs.Count - 1; i > 0; i--) c.segs[i].p = c.segs[i - 1].p;
                int nx = h.p.x + c.dir;
                if (nx < 0 || nx >= Bootstrap.Cols || m.Has(nx, h.p.y))
                {
                    int ny = h.p.y - 1;
                    if (ny < 0) ny = Bootstrap.Rows - 1; // reached the bottom: loop back to the top
                    h.p = new Vector2Int(h.p.x, ny);
                    c.dir = -c.dir;
                }
                else h.p = new Vector2Int(nx, h.p.y);
            }

            foreach (var s in c.segs) ApplyColor(s);
            h.eyes.transform.localScale = new Vector3(c.dir, 1f, 1f);
        }
    }

    // Called by bullets. Returns true if a segment was hit.
    public bool HitTest(Vector2 pos)
    {
        var B = Bootstrap.I;
        for (int ci = 0; ci < chains.Count; ci++)
        {
            var c = chains[ci];
            for (int i = 0; i < c.segs.Count; i++)
            {
                if (Vector2.Distance(c.segs[i].p, pos) < 0.55f)
                {
                    if (i == 0 && c.segs[0].hits == 0)
                    {
                        // head takes 2 hits: flash white on the first (restored on the next tick)
                        c.segs[0].hits = 1;
                        Bootstrap.SetColors(c.segs[0].lrs, Color.white);
                        B.Play(Bootstrap.Snd.Hit);
                        return true;
                    }
                    Kill(c, i);
                    return true;
                }
            }
        }
        return false;
    }

    // Remaining volatile charges across the centipedes still alive (each brood counted once).
    public int ChargesLeft()
    {
        var seen = new HashSet<Brood>();
        int left = 0;
        foreach (var ch in chains)
            if (ch.brood != null && seen.Add(ch.brood)) left += MaxCharges - ch.brood.used;
        return left;
    }

    // Chain-reaction blast: collect targets first, then kill each one by re-finding it
    // (chains split/merge as we go), so no list is modified while being iterated.
    public void BlastKill(Vector2 c, float r, int mult)
    {
        var targets = new List<Seg>();
        foreach (var ch in chains)
            foreach (var s in ch.segs)
                if (Vector2.Distance(s.p, c) <= r) targets.Add(s);
        foreach (var t in targets)
        {
            for (int ci = 0; ci < chains.Count; ci++)
            {
                int idx = chains[ci].segs.IndexOf(t);
                if (idx >= 0) { Kill(chains[ci], idx, mult); break; }
            }
        }
    }

    void Kill(Chain c, int i, int mult = 1)
    {
        var B = Bootstrap.I;
        var s = c.segs[i];
        Bootstrap.Burst(new Vector3(s.p.x, s.p.y, 0f), i == 0 ? HeadCol : BodyCol, 14);
        B.Play(Bootstrap.Snd.Boom);
        Destroy(s.go);
        // first 2 kills of a centipede always try to drop; after that roll 40%; never more than 2 per centipede
        var br = c.brood;
        br.kills++;
        if (br.used < MaxCharges && Random.value < 0.4f && B.mushrooms.SpawnVolatile(s.p.x, s.p.y))
            br.used++;
        B.AddScore((i == 0 ? 100 : 10) * mult);

        var tail = c.segs.GetRange(i + 1, c.segs.Count - i - 1);
        c.segs.RemoveRange(i, c.segs.Count - i);
        if (c.segs.Count > 0) Recolor(c);
        if (tail.Count > 0)
        {
            var nc = new Chain { segs = tail, dir = -c.dir, vdir = c.vdir, brood = c.brood };
            chains.Add(nc);
            Recolor(nc);
        }
        if (c.segs.Count == 0) chains.Remove(c);
        if (chains.Count == 0) B.Win();
    }
}
