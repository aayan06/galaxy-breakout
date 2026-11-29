// ============================================================================
// RockTrains.cs - Rock trains: chains of linked asteroids flying at the ship.
// A train enters at the far end and travels toward the player. Its front rock
// weaves on a smooth sine path; the others follow it, joined by glowing
// tethers. Shooting a rock destroys it and splits the train in two; the rear
// half's new front rock weaves the opposite way. Each train (and all pieces it
// splits into) can leave at most 2 core rocks (40% chance per kill).
// New trains spawn on a timer: more often, longer and faster each wave.
// ============================================================================
using System.Collections.Generic;
using UnityEngine;

public class RockTrains : MonoBehaviour
{
    class Link { public Vector2 p; public GameObject go, tetherGo; public Transform body; public Vector3 axis; public float spin; public LineRenderer[] lrs, tether; }
    // Core-rock budget per train, shared by every piece it splits into.
    class Brood { public int used; }
    const int MaxCharges = 2;
    class Train { public List<Link> links = new List<Link>(); public float phase, baseX, amp, freq; public int dir = 1; public Brood brood; }

    static readonly Color RockCol = new Color(0.45f, 0.72f, 1f);   // train rocks: bluer than loose ones
    static readonly Color FrontCol = new Color(0.8f, 0.92f, 1f);   // front rock: brighter
    static readonly Color TetherCol = new Color(0.4f, 0.75f, 1f);
    const float Radius = 0.62f, Spacing = 1.35f, SpeedMul = 1.1f;

    readonly List<Train> trains = new List<Train>();
    float spawnTimer = 1.5f;

    static int TrainLength(int w) => Random.Range(Mathf.Min(10 + 2 * (w - 1), 16), Mathf.Min(14 + 2 * (w - 1), 23));
    static float TrainInterval(int w) => Mathf.Max(2.2f, 8f - 1.1f * (w - 1));

    // A new train enters from the far end, already strung out along its weave.
    public void Spawn(int n)
    {
        var B = Bootstrap.I;
        var t = new Train
        {
            brood = new Brood(), dir = Random.value < 0.5f ? 1 : -1,
            amp = Mathf.Min(2.6f + 0.4f * B.wave, 7f), freq = 1.1f + 0.15f * B.wave, phase = Random.Range(0f, 6.283f)
        };
        t.baseX = Random.Range(t.amp, Bootstrap.Cols - 1 - t.amp);
        float y0 = Bootstrap.Rows + 6f;
        for (int i = 0; i < n; i++)
        {
            float ph = t.phase - t.dir * i * 0.35f;
            t.links.Add(MakeLink(new Vector2(t.baseX + t.amp * Mathf.Sin(ph), y0 + i * Spacing), i > 0));
        }
        trains.Add(t);
        Recolor(t);
    }

    Link MakeLink(Vector2 p, bool tethered)
    {
        var go = new GameObject("TrainRock");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(p.x, p.y, 0f);
        LineRenderer[] lrs;
        var body = Asteroids.BuildRock(go.transform, Radius, RockCol, out lrs);
        var l = new Link { p = p, go = go, body = body, lrs = lrs, axis = Random.onUnitSphere, spin = Random.Range(40f, 110f) };
        if (tethered)
        {
            Bootstrap.Gameplay(true);
            l.tetherGo = Bootstrap.Wire(transform, new[] { Vector3.zero, Vector3.up }, TetherCol, 0.022f);
            Bootstrap.Gameplay(false);
            l.tether = l.tetherGo.GetComponentsInChildren<LineRenderer>();
        }
        return l;
    }

    void Recolor(Train t)
    {
        for (int i = 0; i < t.links.Count; i++)
        {
            var l = t.links[i];
            Bootstrap.SetColors(l.lrs, i == 0 ? FrontCol : RockCol);
            if (l.tetherGo != null) l.tetherGo.SetActive(i > 0); // the front rock has nothing ahead to tether to
        }
    }

    // New front rock: weave starts from where it is now, moving sideways in direction `move` (+1 right, -1 left).
    static void InitFront(Train t, int move)
    {
        t.dir = move;
        t.phase = Random.Range(-1.1f, 1.1f); // cos > 0, so sideways motion follows dir
        t.baseX = Mathf.Clamp(t.links[0].p.x - t.amp * Mathf.Sin(t.phase), t.amp, Bootstrap.Cols - 1 - t.amp);
    }

    static int SideMove(Train t) => Mathf.Cos(t.phase) * t.dir >= 0f ? 1 : -1;

    void Update()
    {
        var B = Bootstrap.I;
        if (B == null || transform.parent != B.root || B.state != Bootstrap.State.Playing) return;
        float dt = Time.deltaTime;

        spawnTimer -= dt;
        if (spawnTimer <= 0f) { Spawn(TrainLength(B.wave)); spawnTimer = TrainInterval(B.wave); }

        float fall = B.scroll * SpeedMul * dt;
        float lerpFront = 1f - Mathf.Exp(-6f * dt), lerpFollow = 1f - Mathf.Exp(-9f * dt);
        for (int ti = trains.Count - 1; ti >= 0; ti--)
        {
            var t = trains[ti];
            // front rock: toward the player + sine weave
            var h = t.links[0];
            t.phase += t.dir * t.freq * dt;
            h.p.y -= fall;
            h.p.x = Mathf.Lerp(h.p.x, t.baseX + t.amp * Mathf.Sin(t.phase), lerpFront);
            // followers trail the rock ahead at a fixed spacing
            for (int i = 1; i < t.links.Count; i++)
            {
                var l = t.links[i];
                l.p.y -= fall;
                l.p = Vector2.Lerp(l.p, t.links[i - 1].p + new Vector2(0f, Spacing), lerpFollow);
            }
            // rocks that flew past the ship leave from the front
            bool changed = false;
            while (t.links.Count > 0 && t.links[0].p.y < -4f)
            {
                RemoveLink(t.links[0]);
                t.links.RemoveAt(0);
                changed = true;
            }
            if (t.links.Count == 0) { trains.RemoveAt(ti); continue; }
            if (changed) { InitFront(t, SideMove(t)); Recolor(t); }
        }

        // render: positions, tumble, tethers
        foreach (var t in trains)
            for (int i = 0; i < t.links.Count; i++)
            {
                var l = t.links[i];
                l.go.transform.localPosition = new Vector3(l.p.x, l.p.y, 0f);
                l.body.Rotate(l.axis, l.spin * dt);
                if (i > 0 && l.tether != null)
                {
                    Vector3 a = new Vector3(l.p.x, l.p.y, 0f), b = new Vector3(t.links[i - 1].p.x, t.links[i - 1].p.y, 0f);
                    foreach (var lr in l.tether) { lr.SetPosition(0, a); lr.SetPosition(1, b); }
                }
            }

        if (B.player.Vulnerable)
        {
            Vector2 pp = B.player.transform.localPosition;
            foreach (var t in trains)
                foreach (var l in t.links)
                    if (Vector2.Distance(l.p, pp) < Radius + 0.45f) { B.PlayerHit(); return; }
        }
    }

    // Called by bullets. Returns true if a train rock was hit.
    public bool HitTest(Vector2 pos)
    {
        for (int ti = 0; ti < trains.Count; ti++)
        {
            var t = trains[ti];
            for (int i = 0; i < t.links.Count; i++)
                if (Vector2.Distance(t.links[i].p, pos) < Radius + 0.15f) { Kill(t, i); return true; }
        }
        return false;
    }

    // Remaining core charges across the trains still alive (each train family counted once).
    public int ChargesLeft()
    {
        var seen = new HashSet<Brood>();
        int left = 0;
        foreach (var t in trains)
            if (t.brood != null && seen.Add(t.brood)) left += MaxCharges - t.brood.used;
        return left;
    }

    // Chain-reaction blast: collect targets first, then kill each one by re-finding it
    // (trains split as we go), so no list is modified while being iterated.
    public void BlastKill(Vector2 c, float r, int mult)
    {
        var targets = new List<Link>();
        foreach (var t in trains)
            foreach (var l in t.links)
                if (Vector2.Distance(l.p, c) <= r) targets.Add(l);
        foreach (var l in targets)
            for (int ti = 0; ti < trains.Count; ti++)
            {
                int idx = trains[ti].links.IndexOf(l);
                if (idx >= 0) { Kill(trains[ti], idx, mult); break; }
            }
    }

    void RemoveLink(Link l)
    {
        Destroy(l.go);
        if (l.tetherGo != null) Destroy(l.tetherGo);
    }

    void Kill(Train t, int i, int mult = 1)
    {
        var B = Bootstrap.I;
        var l = t.links[i];
        Bootstrap.Burst(new Vector3(l.p.x, l.p.y, 0f), i == 0 ? FrontCol : RockCol, 14);
        B.Play(Bootstrap.Snd.Boom);
        RemoveLink(l);
        // 40% chance to leave a core rock, never more than 2 per train family
        if (t.brood.used < MaxCharges && Random.value < 0.4f && B.rocks.SpawnCore(l.p))
            t.brood.used++;
        B.AddScore((i == 0 ? 100 : 50) * mult);

        int frontMove = SideMove(t);
        var tail = t.links.GetRange(i + 1, t.links.Count - i - 1);
        t.links.RemoveRange(i, t.links.Count - i);
        if (tail.Count > 0)
        {
            var nt = new Train { links = tail, amp = t.amp, freq = t.freq, brood = t.brood };
            trains.Add(nt);
            InitFront(nt, -frontMove); // rear half weaves the other way
            Recolor(nt);
        }
        if (t.links.Count > 0) Recolor(t);
        else trains.Remove(t);
    }
}
