// ============================================================================
// Asteroids.cs - Loose asteroids and core rocks, plus the chain reaction.
// Loose rocks drift toward the ship at different speeds across every lane:
// small = 1 HP, large = 2 HP (splits into two small ones). Touching any rock
// kills the ship. Core rocks are glowing orange-white crystals left by train
// rocks: one shot explodes them (radius 2.5) - destroying rocks and train
// links, setting off nearby core rocks 0.1s later with a rising score
// multiplier (CHAIN xN), and killing the ship if it is too close.
// Rocks are faceted low-poly wireframes (irregular icosahedrons) that tumble.
// ============================================================================
using System.Collections.Generic;
using UnityEngine;

public class Asteroids : MonoBehaviour
{
    class Rock
    {
        public Vector2 p, v;            // v.x = sideways drift (units/s), v.y = multiple of scroll speed
        public float r, spin, flash, pendingAt = -1f;
        public int hp, pendingLink;
        public bool core, dead;
        public GameObject go;
        public Transform body, sparks, flare;
        public Vector3 axis;
        public LineRenderer[] lrs, halo;
        public Color col;
    }

    public const float BlastR = 2.5f, PlayerBlastR = 3f;
    const float SmallR = 0.45f, LargeR = 0.8f, CoreR = 0.55f, FlashTime = 0.07f;
    static readonly Color LooseCol = new Color(0.78f, 0.82f, 0.9f); // grey-white
    static readonly Color CoreCol = new Color(1f, 0.72f, 0.38f);    // the only warm object in the game

    readonly List<Rock> rocks = new List<Rock>();
    float spawnTimer = 0.6f;

    static float LooseInterval(int w) => Mathf.Max(0.3f, 1.4f - 0.18f * (w - 1));

    // ---- rock geometry ------------------------------------------------------
    // Faceted asteroid: icosahedron with randomized vertex radii, drawn as two
    // line strips covering all 30 edges, plus a dim inner glow.
    public static Transform BuildRock(Transform parent, float radius, Color c, out LineRenderer[] lrs)
    {
        // holder cancels the arena's non-uniform scale so rocks stay round while tumbling
        var holder = new GameObject("Holder").transform;
        holder.SetParent(parent, false);
        holder.localScale = new Vector3(1f, Bootstrap.FieldScale.x / Bootstrap.FieldScale.y, 1f);
        var body = new GameObject("Rock").transform;
        body.SetParent(holder, false);
        body.localRotation = Random.rotation;

        var v = new Vector3[12]; // 0 = top, 1-5 upper ring, 6-10 lower ring, 11 = bottom
        v[0] = new Vector3(0f, 0f, 1f);
        v[11] = new Vector3(0f, 0f, -1f);
        for (int k = 0; k < 5; k++)
        {
            float a1 = k * 72f * Mathf.Deg2Rad, a2 = (k * 72f + 36f) * Mathf.Deg2Rad;
            v[1 + k] = new Vector3(Mathf.Cos(a1) * 0.894f, Mathf.Sin(a1) * 0.894f, 0.447f);
            v[6 + k] = new Vector3(Mathf.Cos(a2) * 0.894f, Mathf.Sin(a2) * 0.894f, -0.447f);
        }
        for (int i = 0; i < 12; i++) v[i] *= radius * Random.Range(0.72f, 1.2f);
        // upper ring, zigzag band, lower ring, bottom spokes / top spokes
        int[] main = { 1, 2, 3, 4, 5, 1, 6, 2, 7, 3, 8, 4, 9, 5, 10, 1, 6, 7, 8, 9, 10, 6, 11, 7, 8, 11, 9, 10, 11 };
        int[] top = { 0, 1, 2, 0, 3, 4, 0, 5 };

        Bootstrap.Gameplay(true);
        var a = Bootstrap.Wire(body, Pick(v, main), c, 0.035f);
        var b = Bootstrap.Wire(body, Pick(v, top), c, 0.03f, false, false);
        Bootstrap.Wire(body, Bootstrap.OctaPts(radius * 0.35f), Bootstrap.Dim(c, 0.3f), 0.05f); // dim inner glow
        Bootstrap.Gameplay(false);
        var list = new List<LineRenderer>(a.GetComponentsInChildren<LineRenderer>());
        list.AddRange(b.GetComponentsInChildren<LineRenderer>());
        lrs = list.ToArray();
        return body;
    }

    static Vector3[] Pick(Vector3[] v, int[] idx)
    {
        var p = new Vector3[idx.Length];
        for (int i = 0; i < idx.Length; i++) p[i] = v[idx[i]];
        return p;
    }

    Rock AddRock(Vector2 p, int hp, bool core, Vector2 v, float r)
    {
        var go = new GameObject(core ? "CoreRock" : "Asteroid");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(p.x, p.y, 0f);
        Color c = core ? CoreCol : LooseCol;
        LineRenderer[] lrs;
        var body = BuildRock(go.transform, r, c, out lrs);
        var rock = new Rock { p = p, v = v, r = r, hp = hp, core = core, go = go, body = body, lrs = lrs, col = c,
                              axis = Random.onUnitSphere, spin = Random.Range(30f, 120f) * (core ? 1.5f : 1f) };
        if (core)
        {
            Bootstrap.Gameplay(true);
            // bright core + strong halo ring facing the camera
            Bootstrap.Wire(body, Bootstrap.OctaPts(r * 0.45f), new Color(1f, 0.95f, 0.85f), 0.06f);
            var halo = Bootstrap.Wire(go.transform, Bootstrap.Ring(20, r * 1.6f, r * 1.6f, Vector3.zero, 1), CoreCol, 0.05f, true);
            rock.halo = halo.GetComponentsInChildren<LineRenderer>();
            // orbiting sparks
            rock.sparks = new GameObject("Sparks").transform;
            rock.sparks.SetParent(go.transform, false);
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                Bootstrap.Wire(rock.sparks, Bootstrap.OctaPts(0.07f), new Color(1f, 0.9f, 0.6f), 0.03f).transform.localPosition =
                    new Vector3(Mathf.Cos(a) * r * 1.5f, Mathf.Sin(a) * r * 1.5f, -0.1f);
            }
            // faint lens-flare cross (vertical plane, faces the chase camera)
            rock.flare = new GameObject("Flare").transform;
            rock.flare.SetParent(go.transform, false);
            Bootstrap.Wire(rock.flare, new[] { new Vector3(-r * 3f, 0f, 0f), new Vector3(r * 3f, 0f, 0f) }, Bootstrap.Fade(CoreCol, 0.5f), 0.02f);
            Bootstrap.Wire(rock.flare, new[] { new Vector3(0f, 0f, -r * 3f), new Vector3(0f, 0f, r * 3f) }, Bootstrap.Fade(CoreCol, 0.5f), 0.02f);
            Bootstrap.Gameplay(false);
        }
        rocks.Add(rock);
        return rock;
    }

    void SpawnLoose()
    {
        bool large = Random.value < 0.35f;
        AddRock(new Vector2(Random.Range(0f, Bootstrap.Cols - 1f), Bootstrap.Rows + 4f), large ? 2 : 1, false,
                new Vector2(Random.Range(-0.5f, 0.5f), -Random.Range(0.75f, 1.5f)), large ? LargeR : SmallR);
    }

    // Left behind by a destroyed train rock; drifts with the belt.
    public bool SpawnCore(Vector2 p)
    {
        AddRock(p, 1, true, new Vector2(0f, -1f), CoreR);
        return true;
    }

    void Update()
    {
        var B = Bootstrap.I;
        if (B == null || transform.parent != B.root || B.state != Bootstrap.State.Playing) return;
        float dt = Time.deltaTime, t = Time.time;

        spawnTimer -= dt;
        if (spawnTimer <= 0f) { SpawnLoose(); spawnTimer = LooseInterval(B.wave) * Random.Range(0.6f, 1.4f); }

        Vector2 pp = B.player.transform.localPosition;
        bool hitPlayer = false;
        for (int i = 0; i < rocks.Count; i++)
        {
            var r = rocks[i];
            if (r.dead) continue;
            r.p += new Vector2(r.v.x, r.v.y * B.scroll) * dt;
            if (r.p.x < 0f || r.p.x > Bootstrap.Cols - 1) r.v.x = -r.v.x; // stay inside the lanes
            r.go.transform.localPosition = new Vector3(r.p.x, r.p.y, 0f);
            r.body.Rotate(r.axis, r.spin * dt);
            if (r.flash > 0f) { r.flash -= dt; if (r.flash <= 0f) Bootstrap.SetColors(r.lrs, r.col); }
            if (r.core)
            {
                float k = 0.8f + 0.5f * Mathf.Sin(t * 9f + r.p.x);
                Bootstrap.SetColors(r.lrs, Bootstrap.Dim(CoreCol, k));
                Bootstrap.SetColors(r.halo, Bootstrap.Dim(CoreCol, 0.6f + 0.6f * Mathf.Sin(t * 9f + r.p.x)));
                r.sparks.Rotate(0f, 0f, 260f * dt);
                foreach (Transform s in r.sparks) s.localScale = Vector3.one * Random.Range(0.4f, 1.8f); // flicker
                r.flare.localScale = Vector3.one * (0.8f + 0.3f * Mathf.Sin(t * 13f + r.p.y));
            }
            if (r.p.y < -4f) Remove(r, 0); // flew past the ship
            else if (!hitPlayer && B.player.Vulnerable && Vector2.Distance(r.p, pp) < r.r + 0.45f) hitPlayer = true;
        }
        // queued chain links (indexed loop: explosions may add rocks while we go)
        for (int i = 0; i < rocks.Count; i++)
        {
            var r = rocks[i];
            if (!r.dead && r.pendingAt >= 0f && t >= r.pendingAt) Explode(r, r.pendingLink);
        }
        if (hitPlayer && B.state == Bootstrap.State.Playing && B.player.Vulnerable) B.PlayerHit();
        rocks.RemoveAll(r => r.dead);
    }

    // Called by bullets. Returns true if a rock absorbed the shot.
    public bool HitTest(Vector2 pos)
    {
        for (int i = 0; i < rocks.Count; i++)
        {
            var r = rocks[i];
            if (r.dead || Vector2.Distance(r.p, pos) >= r.r + 0.15f) continue;
            Damage(r);
            return true;
        }
        return false;
    }

    void Damage(Rock r)
    {
        var B = Bootstrap.I;
        if (r.core) { Explode(r, 1); return; }
        r.hp--;
        if (r.hp <= 0)
        {
            bool large = r.r > 0.6f;
            Remove(r, large ? 14 : 8);
            B.AddScore(large ? 20 : 10);
            if (large) // break into two small rocks drifting apart
                for (int s = -1; s <= 1; s += 2)
                    AddRock(r.p + new Vector2(s * 0.4f, 0f), 1, false, new Vector2(s * Random.Range(1f, 2.2f), r.v.y), SmallR);
        }
        else
        {
            Bootstrap.SetColors(r.lrs, Color.white);
            r.flash = FlashTime;
            B.Play(Bootstrap.Snd.Hit);
        }
    }

    void Explode(Rock r, int link)
    {
        var B = Bootstrap.I;
        r.pendingAt = -1f;
        if (B.state != Bootstrap.State.Playing || r.dead) return;
        Vector2 c = r.p;
        Vector3 c3 = new Vector3(c.x, c.y, 0f);
        Remove(r, 0);
        Bootstrap.Burst(c3, CoreCol, 30, 11f);            // expanding sparks
        Bootstrap.Burst(c3, new Color(1f, 0.95f, 0.8f), 14, 6f);
        Bootstrap.BlastRing(c3, BlastR);                  // shockwave
        Bootstrap.ScreenFlash(0.3f);                      // short white flash
        int mult = link + 1;
        B.Shake(Mathf.Min(0.15f + 0.07f * link, 0.55f));
        B.PlayChain(link);
        if (mult >= 3) B.ShowChain(mult);

        // rocks in range: loose ones destroyed outright, core rocks queued (0.1s) with an arc
        for (int i = 0; i < rocks.Count; i++)
        {
            var o = rocks[i];
            if (o.dead || Vector2.Distance(o.p, c) > BlastR + o.r * 0.5f) continue;
            if (o.core)
            {
                if (o.pendingAt < 0f)
                {
                    o.pendingAt = Time.time + 0.1f;
                    o.pendingLink = link + 1;
                    Bootstrap.Arc(c3, new Vector3(o.p.x, o.p.y, 0f), CoreCol);
                }
            }
            else
            {
                Remove(o, 8);
                B.AddScore((o.r > 0.6f ? 20 : 10) * mult);
            }
        }
        // train links (after the rock scan, so freshly dropped core rocks don't chain this frame)
        B.trains.BlastKill(c, BlastR, mult);
        if (B.player.Vulnerable && Vector2.Distance(B.player.transform.localPosition, c) <= PlayerBlastR)
            B.PlayerHit();
    }

    void Remove(Rock r, int shards)
    {
        if (shards > 0)
        {
            Bootstrap.Burst(new Vector3(r.p.x, r.p.y, 0f), r.col, shards, 5f);
            Bootstrap.I.Play(Bootstrap.Snd.Hit);
        }
        r.dead = true;
        Destroy(r.go);
    }
}
