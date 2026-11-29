// ============================================================================
// Player.cs - Cyan neon wireframe fighter + twin-cannon bullets.
// Fully 3D ship (thick fuselage, angular nose, thick wings, twin tail fins,
// canopy, wing-tip cannons, twin nozzles with flickering flames, floor
// underglow). Rolls when strafing, pitches moving up/down.
// WASD/arrows move it smoothly inside the bottom player zone. Hold Space or
// left mouse to fire twin shots (rate-limited) with fading trails. Bullets hit
// centipede segments or damage mushrooms and despawn off the top.
// Death = shard explosion + shake; respawn after 1s with 2s blinking invuln.
// ============================================================================
using System.Collections.Generic;
using UnityEngine;

public class Player : MonoBehaviour
{
    const float Speed = 13f, Accel = 90f, FireDelay = 0.2f, BulletSpeed = 45f, InvulnTime = 2f;
    const float ModelScale = 1.35f, BulletX = 0.92f; // bullets still spawn 0.92 out, as before
    const float CannonX = BulletX / ModelScale;

    public bool Alive { get; private set; } = true;
    public bool Vulnerable => Alive && Time.time >= invulnUntil;
    public Vector3 Velocity => vel;

    static readonly Color Cyan = new Color(0.25f, 0.95f, 1f);
    static readonly Color Pale = new Color(0.75f, 1f, 1f);

    readonly List<Transform> bullets = new List<Transform>();
    GameObject ship;
    Transform model;
    readonly LineRenderer[] flameCore = new LineRenderer[2], flameHalo = new LineRenderer[2];
    static readonly float[] NozzleX = { -0.09f, 0.09f };
    Vector3 vel;
    float respawnAt, nextShot, invulnUntil, bank, pitch;
    Vector3 SpawnPos => new Vector3((Bootstrap.Cols - 1) * 0.5f, 1f, 0f);

    static Vector3 V(float x, float y, float z = 0f) => new Vector3(x, y, z);
    static Vector3[] Mirror(Vector3[] p) { var m = new Vector3[p.Length]; for (int i = 0; i < p.Length; i++) m[i] = new Vector3(-p[i].x, p[i].y, p[i].z); return m; }

    public void Build()
    {
        ship = new GameObject("Ship");
        ship.transform.SetParent(transform, false);
        model = new GameObject("Model").transform;
        model.SetParent(ship.transform, false);
        model.localScale = Vector3.one * ModelScale;
        Bootstrap.Gameplay(true);
        var t = model;
        // (nose = +y, up = -z, floor below at +z)

        // thick fuselage: rear + mid cross-sections, longerons converging on an angular nose
        Vector3[] rear = { V(-0.18f, -0.58f, -0.2f), V(0.18f, -0.58f, -0.2f), V(0.18f, -0.58f, 0.12f), V(-0.18f, -0.58f, 0.12f) };
        Vector3[] mid = { V(-0.17f, 0.25f, -0.24f), V(0.17f, 0.25f, -0.24f), V(0.15f, 0.25f, 0.1f), V(-0.15f, 0.25f, 0.1f) };
        Vector3 nose = V(0f, 1f, -0.04f);
        Bootstrap.Wire(t, rear, Cyan, 0.05f, true);
        Bootstrap.Wire(t, mid, Cyan, 0.04f, true);
        // darker inner fill-line pattern on the hull top
        Color inner = Bootstrap.Dim(Cyan, 0.45f);
        Bootstrap.Wire(t, new[] { V(0f, 0.85f, -0.12f), V(0.09f, 0.25f, -0.25f), V(0.12f, -0.52f, -0.21f), V(-0.12f, -0.52f, -0.21f), V(-0.09f, 0.25f, -0.25f) }, inner, 0.02f, true, false);
        for (int i = 0; i < 4; i++)
        {
            float yy = 0.1f - i * 0.18f;
            Bootstrap.Wire(t, new[] { V(-0.13f, yy, -0.23f), V(0.13f, yy, -0.23f) }, inner, 0.018f, false, false);
        }
        for (int i = 0; i < 4; i++)
            Bootstrap.Wire(t, new[] { rear[i], mid[i], nose }, Cyan, 0.045f, false, i < 2);

        // canopy
        Bootstrap.Wire(t, new[] { V(0f, 0.62f, -0.26f), V(0.1f, 0.38f, -0.36f), V(0f, 0.08f, -0.3f), V(-0.1f, 0.38f, -0.36f) }, Color.white, 0.045f, true);
        Bootstrap.Wire(t, new[] { V(0f, 0.62f, -0.26f), V(0f, 0.36f, -0.44f), V(0f, 0.08f, -0.3f) }, Color.white, 0.035f, false, false);

        // swept wings with notched trailing edges, thickness and panel lines
        var wt = new[] { V(0.17f, 0.2f, -0.06f), V(CannonX, -0.34f, -0.06f), V(CannonX, -0.54f, -0.06f), V(0.56f, -0.5f, -0.06f),
                         V(0.5f, -0.4f, -0.06f), V(0.38f, -0.5f, -0.06f), V(0.18f, -0.48f, -0.06f) };
        for (int side = 0; side < 2; side++)
        {
            var top = side == 0 ? wt : Mirror(wt);
            var bot = new Vector3[top.Length];
            for (int i = 0; i < top.Length; i++) bot[i] = top[i] + V(0f, 0f, 0.1f);
            Bootstrap.Wire(t, top, Pale, 0.05f, true); // bright wing edges
            Bootstrap.Wire(t, bot, Bootstrap.Dim(Cyan, 0.6f), 0.03f, true, false);
            foreach (int k in new[] { 0, 1, 2, 6 })
                Bootstrap.Wire(t, new[] { top[k], bot[k] }, Cyan, 0.025f, false, false);
            float m = side == 0 ? 1f : -1f;
            Bootstrap.Wire(t, new[] { V(0.24f * m, 0.06f, -0.065f), V(0.52f * m, -0.36f, -0.065f) }, Bootstrap.Dim(Cyan, 0.5f), 0.02f, false, false);
            Bootstrap.Wire(t, new[] { V(0.2f * m, -0.22f, -0.065f), V(0.36f * m, -0.44f, -0.065f) }, Bootstrap.Dim(Cyan, 0.5f), 0.02f, false, false);
        }

        // raised twin tail fins, canted out
        for (int sx = -1; sx <= 1; sx += 2)
            Bootstrap.Wire(t, new[] { V(0.13f * sx, -0.56f, -0.2f), V(0.24f * sx, -0.72f, -0.7f), V(0.2f * sx, -0.5f, -0.68f), V(0.13f * sx, -0.18f, -0.24f) },
                           Cyan, 0.04f, true);

        // wing-tip cannons
        for (int sx = -1; sx <= 1; sx += 2)
            Bootstrap.Wire(t, new[] { V(CannonX * sx, -0.5f, -0.06f), V(CannonX * sx, 0.2f, -0.06f) }, Pale, 0.07f);

        // glowing cannon tips
        for (int sx = -1; sx <= 1; sx += 2)
            Bootstrap.Wire(t, Bootstrap.OctaPts(0.06f), Color.white, 0.03f).transform.localPosition = V(CannonX * sx, 0.24f, -0.06f);

        // twin engine nozzles + flickering flames + short exhaust trail
        for (int i = 0; i < 2; i++)
        {
            Bootstrap.Wire(t, Bootstrap.Ring(8, 0.08f, 0.08f, V(NozzleX[i], -0.6f, -0.04f), 1), Pale, 0.035f, true);
            var flame = Bootstrap.Wire(t, new[] { V(NozzleX[i], -0.62f, -0.04f), V(NozzleX[i], -0.8f, -0.04f) }, Cyan, 0.06f);
            flameCore[i] = flame.GetComponent<LineRenderer>();
            flameHalo[i] = flame.transform.GetChild(0).GetComponent<LineRenderer>();
            var trail = Bootstrap.Wire(t, new[] { V(NozzleX[i], -0.75f, -0.04f), V(NozzleX[i], -1.35f, -0.04f) }, Cyan, 0.03f, false, false);
            Bootstrap.SetWireGradient(trail, new Color(0.4f, 0.95f, 1f, 0.6f), new Color(0.2f, 0.6f, 1f, 0f));
        }

        // thin neon underglow on the floor
        Bootstrap.Wire(ship.transform, Bootstrap.Ring(16, 0.5f, 0.4f, V(0f, -0.1f, 0.48f)), new Color(0.2f, 0.85f, 1f, 0.3f), 0.025f, true, false);
        Bootstrap.Gameplay(false);

        transform.localPosition = SpawnPos;
    }

    public void Die(bool respawn)
    {
        var B = Bootstrap.I;
        Bootstrap.Burst(transform.localPosition, Cyan, 28, 9f);
        B.Shake(0.45f);
        B.Play(Bootstrap.Snd.Boom);
        Alive = false;
        vel = Vector3.zero;
        ship.SetActive(false);
        respawnAt = respawn ? Time.time + 1f : float.MaxValue;
    }

    static float Axis(KeyCode neg1, KeyCode neg2, KeyCode pos1, KeyCode pos2)
    {
        float v = 0f;
        if (Input.GetKey(neg1) || Input.GetKey(neg2)) v -= 1f;
        if (Input.GetKey(pos1) || Input.GetKey(pos2)) v += 1f;
        return v;
    }

    void Update()
    {
        var B = Bootstrap.I;
        if (B == null || transform.parent != B.root || B.state != Bootstrap.State.Playing) return;

        if (!Alive)
        {
            if (Time.time >= respawnAt)
            {
                Alive = true;
                invulnUntil = Time.time + InvulnTime;
                ship.SetActive(true);
                transform.localPosition = SpawnPos;
            }
        }
        else
        {
            float h = Axis(KeyCode.A, KeyCode.LeftArrow, KeyCode.D, KeyCode.RightArrow);
            float v = Axis(KeyCode.S, KeyCode.DownArrow, KeyCode.W, KeyCode.UpArrow);
            Vector3 target = Vector3.ClampMagnitude(new Vector3(h, v, 0f), 1f) * Speed;
            vel = Vector3.MoveTowards(vel, target, Accel * Time.deltaTime);
            Vector3 p = transform.localPosition + vel * Time.deltaTime;
            Vector3 c = new Vector3(Mathf.Clamp(p.x, 0f, Bootstrap.Cols - 1), Mathf.Clamp(p.y, 0f, Bootstrap.PlayerRows - 1), 0f);
            if (c.x != p.x) vel.x = 0f;
            if (c.y != p.y) vel.y = 0f;
            transform.localPosition = c;

            // bank (roll around the nose axis) when strafing
            float ease = 1f - Mathf.Exp(-12f * Time.deltaTime);
            bank = Mathf.Lerp(bank, -vel.x / Speed * 55f, ease);
            pitch = Mathf.Lerp(pitch, -vel.y / Speed * 14f, ease);
            model.localRotation = Quaternion.Euler(pitch, bank, 0f);

            // blink while invulnerable
            bool inv = Time.time < invulnUntil;
            ship.SetActive(!inv || Mathf.Repeat(Time.time * 10f, 1f) < 0.55f);

            AnimateFlame();

            if ((Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0)) && Time.time >= nextShot && bullets.Count <= 3) // twin shot: max 5 bullets on screen
            {
                nextShot = Time.time + FireDelay;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    // 3D energy bolt: elongated octahedron + fading trail + light pool on the floor
                    var b = new GameObject("Bullet").transform;
                    b.SetParent(B.root, false);
                    Bootstrap.Gameplay(true);
                    Bootstrap.Wire(b, Bootstrap.OctaPts(0.06f, 0.3f, 0.06f), new Color(1f, 1f, 0.8f), 0.04f);
                    Bootstrap.Wire(b, Bootstrap.OctaPts(0.07f), Color.white, 0.04f).transform.localPosition = V(0f, 0.3f, 0f); // glowing tip
                    var trail = Bootstrap.Wire(b, new[] { V(0f, -1f, 0f), V(0f, -0.25f, 0f) }, new Color(1f, 0.95f, 0.5f), 0.04f, false, false);
                    Bootstrap.SetWireGradient(trail, new Color(1f, 0.9f, 0.4f, 0f), new Color(1f, 1f, 0.8f, 1f));
                    Bootstrap.Wire(b, new[] { V(0f, -0.5f, 0.37f), V(0f, 0.25f, 0.37f) }, new Color(1f, 0.95f, 0.5f, 0.2f), 0.12f, false, false);
                    Bootstrap.Gameplay(false);
                    b.localScale = Vector3.one * 1.3f; // visual only
                    b.localPosition = c + new Vector3(CannonX * ModelScale * sx, 0.35f, 0f);
                    bullets.Add(b);
                }
                B.Kick(0.6f);
                B.Play(Bootstrap.Snd.Shoot);
            }
        }

        UpdateBullets(B);
    }

    void AnimateFlame()
    {
        for (int i = 0; i < 2; i++)
        {
            float len = Random.Range(0.08f, 0.22f) + Mathf.Abs(vel.y) * 0.005f;
            Color c = Color.Lerp(Cyan, Color.white, Random.value);
            Vector3 a = V(NozzleX[i], -0.62f, -0.04f), e = V(NozzleX[i], -0.62f - len, -0.04f);
            flameCore[i].SetPosition(0, a); flameCore[i].SetPosition(1, e);
            flameHalo[i].SetPosition(0, a); flameHalo[i].SetPosition(1, e);
            flameCore[i].startColor = c;
            flameCore[i].endColor = new Color(c.r, c.g, c.b, 0f);
            flameHalo[i].startColor = new Color(c.r, c.g, c.b, 0.25f);
            flameHalo[i].endColor = new Color(c.r, c.g, c.b, 0f);
        }
    }

    void UpdateBullets(Bootstrap B)
    {
        float step = BulletSpeed * Time.deltaTime;
        int sub = Mathf.Max(1, Mathf.CeilToInt(step / 0.4f)); // substeps avoid tunneling
        for (int i = bullets.Count - 1; i >= 0; i--)
        {
            var b = bullets[i];
            bool dead = false;
            for (int k = 0; k < sub && !dead; k++)
            {
                b.localPosition += Vector3.up * (step / sub);
                Vector2 p = b.localPosition;
                if (B.centipede.HitTest(p)) dead = true;
                else if (B.mushrooms.Damage(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y))) dead = true;
                else if (p.y > Bootstrap.Rows) dead = true;
            }
            if (dead)
            {
                Destroy(b.gameObject);
                bullets.RemoveAt(i);
            }
        }
    }
}
