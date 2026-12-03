using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Low-poly effects for the boat and the train (opaque pieces that grow and shrink instead of fading, to match the
    /// flat-shaded look): the boat leaves a foamy wake, a bow spray and funnel smoke and rocks on the water; the train
    /// puffs smoke from its chimney (fast chuffs when moving, a lazy puff when standing) and hisses steam at the wheels.
    /// Positions come from the model (bow +Z); the pieces live in the board's space so they stay behind as it moves.
    /// </summary>
    public class VehicleFx : MonoBehaviour
    {
        public enum Kind { Boat, Train }

        Kind kind;
        Transform model;
        Vector3 modelPos;
        Quaternion modelRot;
        Transform fxRoot;
        Vector3 lastPos;
        float speed, tA, tB, tC, phase;
        bool started;

        class Bit { public Transform t; public Vector3 vel; public float age, life, size, endSize; public bool flat; public float spin; }
        readonly List<Bit> live = new List<Bit>();
        readonly Stack<Transform> poolPuff = new Stack<Transform>(), poolDisc = new Stack<Transform>();

        static Mesh puffMesh, discMesh;
        static Material fxMat;
        static MaterialPropertyBlock mpb;
        static readonly Color SmokeA = new Color(0.93f, 0.93f, 0.95f), SmokeB = new Color(0.8f, 0.8f, 0.84f), SmokeDark = new Color(0.58f, 0.58f, 0.62f);
        static readonly Color Foam = new Color(0.97f, 0.99f, 1f), FoamB = new Color(0.84f, 0.93f, 0.98f);

        public void Init(Kind k, Transform modelTransform)
        {
            kind = k;
            model = modelTransform;
            modelPos = model.localPosition;
            modelRot = model.localRotation;
            phase = Random.value * 10f;
        }

        void Start()
        {
            MakeRoot();
            lastPos = transform.localPosition;
            started = true;
        }

        void MakeRoot()
        {
            var go = new GameObject("VehicleFx");
            go.transform.SetParent(transform.parent, false);
            fxRoot = go.transform;
        }

        /// <summary>The board can clear its children (level change, rebuild) and take the effect pieces with it.</summary>
        void CheckRoot()
        {
            if (fxRoot) return;
            live.Clear(); poolPuff.Clear(); poolDisc.Clear();
            if (transform.parent) MakeRoot();
        }

        void OnDestroy() { if (fxRoot) Destroy(fxRoot.gameObject); }

        // ------------------------------------------------------------ meshes
        static Mesh PuffMesh()
        {
            if (puffMesh) return puffMesh;
            // a faceted ball: octahedron subdivided once and pushed out to the sphere
            var v = new List<Vector3> { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            int[] f = { 0, 4, 3, 0, 3, 5, 0, 5, 2, 0, 2, 4, 1, 3, 4, 1, 5, 3, 1, 2, 5, 1, 4, 2 };
            var g = new LowPoly();
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = v[f[i]], b = v[f[i + 1]], c = v[f[i + 2]];
                Vector3 ab = ((a + b) * 0.5f).normalized, bc = ((b + c) * 0.5f).normalized, ca = ((c + a) * 0.5f).normalized;
                Vector3[][] tris = { new[] { a, ab, ca }, new[] { ab, b, bc }, new[] { ca, bc, c }, new[] { ab, bc, ca } };
                foreach (var t in tris)
                {
                    var o = (t[0] + t[1] + t[2]) / 3f;
                    g.TriFacing(t[0] * 0.5f, t[1] * 0.5f, t[2] * 0.5f, o, Color.white);
                }
            }
            puffMesh = g.ToMesh("Puff");
            return puffMesh;
        }

        static Mesh DiscMesh()
        {
            if (discMesh) return discMesh;
            var g = new LowPoly();
            g.Cylinder(Vector3.zero, Vector3.up, 0.5f, 0.06f, 7, Color.white);
            discMesh = g.ToMesh("FoamDisc");
            return discMesh;
        }

        Transform Take(bool flat, Color col)
        {
            var pool = flat ? poolDisc : poolPuff;
            Transform t = null;
            while (pool.Count > 0 && !t) t = pool.Pop();
            if (t) t.gameObject.SetActive(true);
            else
            {
                var go = new GameObject(flat ? "foam" : "puff", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(fxRoot, false);
                go.GetComponent<MeshFilter>().sharedMesh = flat ? DiscMesh() : PuffMesh();
                var mr = go.GetComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                t = go.transform;
            }
            // a self-lit material (Resources, so its emission variant ships): smoke and foam stay bright white instead of
            // taking the warm sun colour and reading as rocks
            if (!fxMat) fxMat = Resources.Load<Material>("RoadPuzzleFx");
            var r = t.GetComponent<MeshRenderer>();
            if (fxMat)
            {
                r.sharedMaterial = fxMat;
                if (mpb == null) mpb = new MaterialPropertyBlock();
                mpb.SetColor("_Color", col);
                mpb.SetColor("_EmissionColor", col * (flat ? 0.55f : 0.5f));
                r.SetPropertyBlock(mpb);
            }
            else r.sharedMaterial = LowPoly.Mat(col);
            return t;
        }

        void Emit(Vector3 worldPos, Vector3 worldVel, float size, float endSize, float life, bool flat, Color col)
        {
            if (!fxRoot) return;
            var t = Take(flat, col);
            t.position = worldPos;
            t.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            t.localScale = Vector3.zero;
            float k = flat ? 1.7f : 2.1f;   // tuned on device: smaller pieces read as noise
            size *= k; endSize *= k;
            live.Add(new Bit { t = t, vel = fxRoot.InverseTransformVector(worldVel), age = 0f, life = life, size = size, endSize = endSize, flat = flat, spin = Random.Range(-60f, 60f) });
        }

        // ------------------------------------------------------------ update
        void LateUpdate()
        {
            if (!started || !model) return;
            CheckRoot();
            if (!fxRoot) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var lp = transform.localPosition;
            float inst = new Vector2(lp.x - lastPos.x, lp.z - lastPos.z).magnitude / dt;
            lastPos = lp;
            if (inst > 20f) inst = 0f;                    // a teleport (level load), not driving
            speed = Mathf.Lerp(speed, inst, 1f - Mathf.Exp(-dt * 8f));
            bool moving = speed > 0.25f;
            // hidden (intro pop-in) or parked off screen: no new pieces
            bool visible = transform.lossyScale.x > 0.5f * (transform.parent ? transform.parent.lossyScale.x : 1f) && model.gameObject.activeInHierarchy;

            float time = Time.time + phase;
            if (kind == Kind.Boat)
            {
                // rocking on the water, a little more when under way
                float amp = moving ? 1.4f : 1f;
                model.localPosition = modelPos + Vector3.up * Mathf.Sin(time * 2.1f) * 0.006f * amp;
                model.localRotation = modelRot * Quaternion.Euler(Mathf.Sin(time * 1.7f) * 1.6f * amp - (moving ? 2.5f : 0f), 0f, Mathf.Sin(time * 1.3f) * 3f * amp);
                if (visible) BoatFx(dt, moving);
            }
            else if (visible) TrainFx(dt, moving);

            // animate the pieces
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var b = live[i];
                if (!b.t) { live.RemoveAt(i); continue; }
                b.age += dt;
                float u = b.age / b.life;
                if (u >= 1f)
                {
                    b.t.gameObject.SetActive(false);
                    (b.flat ? poolDisc : poolPuff).Push(b.t);
                    live.RemoveAt(i);
                    continue;
                }
                // pop in fast, swell, shrink away at the end
                float grow = Mathf.Lerp(b.size, b.endSize, 1f - (1f - u) * (1f - u));
                float s = grow * Mathf.Clamp01(u / 0.12f) * Mathf.Clamp01((1f - u) / 0.35f);
                b.t.localScale = b.flat ? new Vector3(s, 1f, s) : Vector3.one * s;
                b.t.localPosition += b.vel * dt;
                b.vel *= 1f - Mathf.Clamp01(dt * (b.flat ? 2.2f : 1.1f));
                if (!b.flat) { b.vel += Vector3.up * dt * 0.05f; b.t.Rotate(0f, b.spin * dt, 0f, Space.Self); }
            }
        }

        Vector3 P(float x, float y, float z) => model.TransformPoint(new Vector3(x, y, z));
        float Scale => transform.lossyScale.x;

        Vector3 lastWorld, frameDelta;
        bool hasLast;
        float back;   // 0..1: how far back along this frame's movement the current emission sits

        /// <summary>How many pieces are due this frame; several on a slow frame so the trail stays even.</summary>
        static int Due(ref float timer, float interval, float dt)
        {
            timer -= dt;
            int k = 0;
            while (timer <= 0f && k < 10) { timer += interval; k++; }
            if (timer <= 0f) timer = interval;
            return k;
        }

        /// <summary>Spreads the k pieces of this frame along the stretch travelled since the last frame.</summary>
        Vector3 Along(Vector3 p, int i, int k) => p - frameDelta * (1f - (i + 1f) / k);

        void TrackMotion()
        {
            var w = transform.position;
            frameDelta = hasLast ? w - lastWorld : Vector3.zero;
            if (frameDelta.sqrMagnitude > 4f) frameDelta = Vector3.zero;
            lastWorld = w; hasLast = true;
        }

        void BoatFx(float dt, bool moving)
        {
            TrackMotion();
            var fwd = model.forward; fwd.y = 0f; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            float sc = Scale;
            float water = transform.position.y + 0.004f * sc;
            float sp = Mathf.Max(speed, 0.01f);
            if (moving)
            {
                // wake: foam patches peeling off both sides of the stern, spaced by distance (the drive is fast)
                int k = Due(ref tA, Mathf.Min(0.045f, 0.09f / sp), dt);
                for (int i = 0; i < k; i++)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var p = Along(P(0.09f * side, 0f, -0.3f), i, k); p.y = water;
                        Emit(p, (right * side * 0.22f - fwd * 0.05f) * sc, 0.05f * sc, 0.16f * sc, 0.9f, true, Random.value < 0.5f ? Foam : FoamB);
                    }
                    var m = Along(P(0f, 0f, -0.33f), i, k); m.y = water;
                    Emit(m, -fwd * 0.04f * sc, 0.06f * sc, 0.13f * sc, 0.7f, true, Foam);
                }
                // bow spray
                k = Due(ref tB, Mathf.Min(0.07f, 0.16f / sp), dt);
                for (int i = 0; i < k; i++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var p = Along(P(0.05f * side, 0.02f, 0.3f), i, k); p.y = water + 0.01f * sc;
                        Emit(p, (right * side * 0.3f + Vector3.up * 0.25f + fwd * 0.1f) * sc, 0.025f * sc, 0.045f * sc, 0.35f, false, Foam);
                        var r = Along(P(0.07f * side, 0f, 0.22f), i, k); r.y = water;
                        Emit(r, (right * side * 0.18f) * sc, 0.04f * sc, 0.09f * sc, 0.6f, true, FoamB);
                    }
                // funnel smoke
                k = Due(ref tC, Mathf.Min(0.16f, 0.3f / sp), dt);
                for (int i = 0; i < k; i++)
                    Emit(Along(P(0f, 0.34f, -0.145f), i, k), (Vector3.up * 0.45f - fwd * 0.08f + Random.insideUnitSphere * 0.05f) * sc, 0.04f * sc, 0.1f * sc, 1.1f, false, Random.value < 0.5f ? SmokeB : SmokeA);
            }
            else
            {
                // lapping ripples around the hull and a lazy wisp from the funnel
                if (Due(ref tA, 0.55f + Random.value * 0.4f, dt) > 0)
                {
                    var p = P(Random.Range(-0.13f, 0.13f), 0f, Random.Range(-0.25f, 0.25f)); p.y = water;
                    Emit(p, Vector3.zero, 0.05f * sc, 0.12f * sc, 1.2f, true, FoamB);
                }
                if (Due(ref tC, 0.9f + Random.value * 0.5f, dt) > 0)
                    Emit(P(0f, 0.34f, -0.145f), (Vector3.up * 0.18f + Random.insideUnitSphere * 0.03f) * sc, 0.03f * sc, 0.08f * sc, 1.4f, false, SmokeB);
            }
        }

        void TrainFx(float dt, bool moving)
        {
            TrackMotion();
            var fwd = model.forward; fwd.y = 0f; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            float sc = Scale;
            float sp = Mathf.Max(speed, 0.01f);
            // chimney: quick chuffs on the move (a trail of puffs over the track), a slow column when standing
            int k = Due(ref tA, moving ? Mathf.Min(0.075f, 0.14f / sp) : 0.32f + Random.value * 0.2f, dt);
            for (int i = 0; i < k; i++)
            {
                var vel = moving
                    ? Vector3.up * 1.0f - fwd * 0.1f + Random.insideUnitSphere * 0.08f
                    : Vector3.up * 0.3f + Random.insideUnitSphere * 0.04f;
                var col = Random.value < 0.3f ? SmokeB : SmokeA;
                Emit(Along(P(0f, 0.31f, 0.18f), i, k), vel * sc, 0.06f * sc, (moving ? 0.2f : 0.13f) * sc, moving ? 1.3f : 2f, false, col);
            }
            // steam hissing out by the front wheels
            k = Due(ref tB, moving ? Mathf.Min(0.2f, 0.7f / sp) : 1.4f + Random.value, dt);
            for (int i = 0; i < k; i++)
                for (int side = -1; side <= 1; side += 2)
                    Emit(Along(P(0.15f * side, 0.04f, 0.2f), i, k), (right * side * 0.45f + Vector3.up * 0.1f) * sc, 0.02f * sc, 0.05f * sc, 0.3f, false, SmokeA);
        }
    }
}
