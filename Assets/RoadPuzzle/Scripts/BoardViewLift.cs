using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Clickable in-world target marker (dark tile with a tool icon).</summary>
    public class MarkerRef : MonoBehaviour { public Vector2Int pos; }

    /// <summary>
    /// "Lift and place" presentation, like the original game: a picked tile rises into the air with a
    /// shadow and a dashed guide line, valid targets show dark marker tiles with the tool icon,
    /// and every tool animates in clear steps (lift → act → drop).
    /// </summary>
    public partial class BoardView
    {
        public UiSkin icons;
        public const float LiftHeight = 1.75f;

        class LiftFx { public GameObject shadow, line; public float height; public bool settled; }
        readonly Dictionary<Vector2Int, LiftFx> lifted = new Dictionary<Vector2Int, LiftFx>();
        readonly List<GameObject> markers = new List<GameObject>();
        Material shadowMat, dashMat, markerMat;
        Texture2D roundTex;

        void EnsureFxMats()
        {
            if (shadowMat) return;
            roundTex = MakeRoundTex(64, 16);
            shadowMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = roundTex, color = new Color(0f, 0f, 0f, 0.3f) };
            dashMat = new Material(Shader.Find("Sprites/Default")) { color = new Color(1f, 1f, 1f, 0.9f) };
            markerMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = roundTex, color = new Color(0.04f, 0.08f, 0.12f, 0.42f) };
        }

        static Texture2D MakeRoundTex(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        GameObject FlatQuad(string name, Transform parent, Material mat, float size)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(parent, false);
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = new Vector3(size, size, 1f);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return q;
        }

        GameObject DashedLine(Vector3 basePos, float fromY, float toY)
        {
            var root = new GameObject("DashLine");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = basePos;
            const float dash = 0.07f, gap = 0.07f;
            for (float y = fromY; y + dash <= toY; y += dash + gap)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(root.transform, false);
                c.transform.localPosition = new Vector3(0f, y + dash * 0.5f, 0f);
                c.transform.localScale = new Vector3(0.035f, dash, 0.035f);
                var r = c.GetComponent<Renderer>();
                r.sharedMaterial = dashMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // little ring on the ground
            var ring = FlatQuad("Dot", root.transform, shadowMat, 0.16f);
            ring.transform.localPosition = new Vector3(0f, fromY + 0.01f, 0f);
            return root;
        }

        public bool IsLifted(Vector2Int p) => lifted.ContainsKey(p);

        /// <summary>Raises a tile (with its ground) into the air.</summary>
        public IEnumerator Lift(Vector2Int p, float height = LiftHeight)
        {
            if (lifted.ContainsKey(p) || !board.InBounds(p)) yield break;
            EnsureFxMats();
            Detach(p);
            RebuildTerrain();
            var v = views[p.x, p.y];
            if (!v) yield break;
            var fx = new LiftFx { height = height };
            float ground = TerrainBuilder.WaterLevel + 0.01f;
            var shadowRoot = new GameObject("LiftShadow");
            shadowRoot.transform.SetParent(transform, false);
            shadowRoot.transform.localPosition = CellPos(p) + Vector3.up * ground;
            FlatQuad("Shadow", shadowRoot.transform, shadowMat, 0.95f);
            fx.shadow = shadowRoot;
            fx.line = DashedLine(CellPos(p), ground, height + TerrainBuilder.Bottom - 0.02f);
            lifted[p] = fx;

            var start = v.transform.localPosition;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.28f;
                float e = EaseOutBack(Mathf.Clamp01(k));
                v.transform.localPosition = CellPos(p) + Vector3.up * Mathf.LerpUnclamped(start.y, height, e);
                yield return null;
            }
            fx.settled = true;
        }

        /// <summary>Stops tracking a lifted tile (removes shadow/line) without moving it; the caller animates it.</summary>
        public void ReleaseLift(Vector2Int p)
        {
            if (!lifted.TryGetValue(p, out var fx)) return;
            if (fx.shadow) Destroy(fx.shadow);
            if (fx.line) Destroy(fx.line);
            lifted.Remove(p);
        }

        /// <summary>Drops a lifted tile back into the island.</summary>
        public IEnumerator Drop(Vector2Int p)
        {
            if (!lifted.TryGetValue(p, out var fx)) yield break;
            fx.settled = false;
            var v = views[p.x, p.y];
            float from = v ? v.transform.localPosition.y : 0f;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.2f;
                float e = Mathf.Clamp01(k);
                v.transform.localPosition = CellPos(p) + Vector3.up * Mathf.Lerp(from, 0f, e * e);
                yield return null;
            }
            ReleaseLift(p);
            SpawnPoof(CellPos(p) + Vector3.up * (TopY(board[p]) + 0.05f), new Color(1f, 1f, 1f), 0.9f);
            MergeBack(p);
        }

        public IEnumerator DropAll()
        {
            var keys = new List<Vector2Int>(lifted.Keys);
            foreach (var p in keys) StartCoroutine(Drop(p));
            yield return new WaitForSeconds(0.22f);
        }

        void LateUpdate()
        {
            float t = Time.time;
            foreach (var kv in lifted)
            {
                if (!kv.Value.settled) continue;
                var v = views[kv.Key.x, kv.Key.y];
                if (v) v.transform.localPosition = CellPos(kv.Key) + Vector3.up * (kv.Value.height + Mathf.Sin(t * 3f) * 0.05f);
            }
            float pulse = 1f + Mathf.Sin(t * 5f) * 0.05f;
            foreach (var m in markers)
                if (m) m.transform.GetChild(0).localScale = new Vector3(0.82f * pulse, 0.82f * pulse, 1f);
        }

        void ClearLiftFx()
        {
            foreach (var fx in lifted.Values) { if (fx.shadow) Destroy(fx.shadow); if (fx.line) Destroy(fx.line); }
            lifted.Clear();
            ClearMarkers();
        }

        // ------------------------------------------------------------ destroy shards
        readonly Dictionary<Color, Material> shardMats = new Dictionary<Color, Material>();

        Material ShardMat(Color c)
        {
            if (!shardMats.TryGetValue(c, out var m))
            {
                m = new Material(Shader.Find("Standard")) { color = c };
                m.SetFloat("_Glossiness", 0.1f);
                shardMats[c] = m;
            }
            return m;
        }

        /// <summary>Breaks a tile into chunks (top surface + dirt layers) that burst outwards and tumble down.</summary>
        void SpawnShards(Vector3 center, Cell c)
        {
            var pal = TerrainBuilder.Colors;
            float top = Mathf.Max(1, c.height) * HeightUnit;
            float bottom = TerrainBuilder.Bottom;
            const int n = 3;
            const float cell = 1f / n;
            float topThick = 0.12f;
            float bodyH = top - bottom - topThick;
            var layers = new List<(float y0, float y1, Color col)>
            {
                (top - topThick, top, c.HasRoad ? new Color(0.3f, 0.32f, 0.38f) : pal.groundA),
                (bottom + bodyH * 0.5f, top - topThick, pal.sideTop),
                (bottom, bottom + bodyH * 0.5f, pal.sideBottom),
            };
            var rnd = new System.Random(c.decorSeed + 99);
            foreach (var layer in layers)
            {
                for (int ix = 0; ix < n; ix++)
                    for (int iz = 0; iz < n; iz++)
                    {
                        float h = layer.y1 - layer.y0;
                        var local = new Vector3(-0.5f + cell * (ix + 0.5f), (layer.y0 + layer.y1) * 0.5f, -0.5f + cell * (iz + 0.5f));
                        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        go.name = "Shard";
                        go.transform.SetParent(transform, false);
                        go.transform.localPosition = center + local;
                        go.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 10f, (float)rnd.NextDouble() * 360f, 0f);
                        float jitter = 0.85f + (float)rnd.NextDouble() * 0.25f;
                        go.transform.localScale = new Vector3(cell * jitter, h * (0.8f + (float)rnd.NextDouble() * 0.3f), cell * jitter);
                        go.GetComponent<Renderer>().sharedMaterial = ShardMat(layer.col);
                        var rb = go.AddComponent<Rigidbody>();
                        rb.mass = 0.2f;
                        var outward = new Vector3(local.x, 0f, local.z).normalized;
                        if (outward == Vector3.zero) outward = Random.insideUnitSphere.normalized;
                        rb.linearVelocity = outward * (1.5f + (float)rnd.NextDouble() * 2.5f) + Vector3.up * (2.5f + (float)rnd.NextDouble() * 3f);
                        rb.angularVelocity = Random.insideUnitSphere * 14f;
                        StartCoroutine(ShrinkAway(go.transform, 0.9f + (float)rnd.NextDouble() * 0.6f));
                    }
            }
        }

        IEnumerator ShrinkAway(Transform t, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (!t) yield break;
            var s0 = t.localScale;
            float k = 0f;
            while (k < 1f && t)
            {
                k += Time.deltaTime / 0.4f;
                t.localScale = s0 * Mathf.Max(0.001f, 1f - Mathf.Clamp01(k));
                yield return null;
            }
            if (t) Destroy(t.gameObject);
        }

        // ------------------------------------------------------------ island drop shadow (dark area around the map)
        Material islandShadowMat;

        void CreateIslandShadow()
        {
            if (!islandShadowMat)
            {
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = Mathf.Abs((x + 0.5f) / n * 2f - 1f), v = Mathf.Abs((y + 0.5f) / n * 2f - 1f);
                        float edge = 1f - Mathf.Max(u, v);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / 0.35f)) * 255));
                    }
                tex.SetPixels32(px); tex.Apply();
                islandShadowMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex, color = new Color(0f, 0f, 0f, 0.38f) };
            }
            const float depth = 2.4f;
            var sun = RenderSettings.sun ? RenderSettings.sun : FindAnyObjectByType<Light>();
            Vector3 dir = sun ? sun.transform.forward : new Vector3(0.4f, -1f, 0.3f).normalized;
            float t = depth / Mathf.Max(0.2f, -dir.y);
            var offset = new Vector3(dir.x * t, 0f, dir.z * t);
            var root = new GameObject("IslandShadow");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = BoardCenter + offset + Vector3.down * depth;
            var q = FlatQuad("Shadow", root.transform, islandShadowMat, 1f);
            q.transform.localScale = new Vector3(board.W + 2.2f, board.H + 2.2f, 1f);
        }

        // ------------------------------------------------------------ markers
        public struct MarkerSpec
        {
            public Vector2Int pos;
            public Sprite icon;
            public float yaw;
            public MarkerSpec(Vector2Int pos, Sprite icon, float yaw = 0f) { this.pos = pos; this.icon = icon; this.yaw = yaw; }
        }

        public void ShowMarkers(IEnumerable<MarkerSpec> specs)
        {
            ClearMarkers();
            EnsureFxMats();
            foreach (var s in specs)
            {
                float y = board.InBounds(s.pos)
                    ? TopY(board[s.pos]) + (board[s.pos].isRamp ? HeightUnit * 0.5f : 0f) + 0.03f
                    : HeightUnit + 0.05f;
                var root = new GameObject($"Marker_{s.pos.x}_{s.pos.y}");
                root.transform.SetParent(transform, false);
                root.transform.localPosition = CellPos(s.pos) + Vector3.up * y;
                var tile = FlatQuad("Tile", root.transform, markerMat, 0.82f);
                if (s.icon)
                {
                    var iconGo = new GameObject("Icon");
                    iconGo.transform.SetParent(root.transform, false);
                    iconGo.transform.localPosition = Vector3.up * 0.01f;
                    iconGo.transform.localRotation = Quaternion.Euler(90f, s.yaw, 0f);
                    var sr = iconGo.AddComponent<SpriteRenderer>();
                    sr.sprite = s.icon;
                    sr.color = new Color(1f, 1f, 1f, 0.95f);
                    float units = s.icon.rect.width / s.icon.pixelsPerUnit;
                    iconGo.transform.localScale = Vector3.one * (0.52f / Mathf.Max(0.01f, units));
                }
                var col = root.AddComponent<BoxCollider>();
                col.size = new Vector3(0.95f, 0.3f, 0.95f);
                root.AddComponent<MarkerRef>().pos = s.pos;
                markers.Add(root);
            }
        }

        public void ClearMarkers()
        {
            foreach (var m in markers) if (m) Destroy(m);
            markers.Clear();
        }

        // ------------------------------------------------------------ tool animations (lift → act → drop)
        public IEnumerator AnimateRotateLift(Vector2Int p)
        {
            yield return Lift(p, 0.9f);
            var v = views[p.x, p.y];
            if (lifted.TryGetValue(p, out var fx)) fx.settled = false;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.3f;
                v.transform.localRotation = Quaternion.Euler(0f, 90f * EaseOutBack(Mathf.Clamp01(k)), 0f);
                yield return null;
            }
            yield return new WaitForSeconds(0.05f);
            yield return Drop(p);
            RebuildCell(p, false);
        }

        public IEnumerator AnimateDestroyLift(Vector2Int p)
        {
            yield return Lift(p, 0.7f);
            var v = views[p.x, p.y];
            if (lifted.TryGetValue(p, out var fx)) fx.settled = false;
            float k = 0f;
            var basePos = v ? v.transform.localPosition : Vector3.zero;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.3f;
                v.transform.localPosition = basePos + new Vector3(Mathf.Sin(k * 60f) * 0.05f, 0f, Mathf.Cos(k * 47f) * 0.05f);
                yield return null;
            }
            ReleaseLift(p);
            var oldCell = shown[p];
            if (v) v.SetActive(false);
            SpawnShards(basePos, oldCell);
            SpawnPoof(basePos + Vector3.up * 0.3f, new Color(1f, 0.62f, 0.22f), 1.4f);
            SpawnPoof(basePos + Vector3.up * 0.3f, new Color(1f, 0.92f, 0.4f), 0.8f);
            SpawnPoof(basePos + Vector3.up * 0.1f, new Color(0.75f, 0.72f, 0.68f), 1.8f);
            yield return new WaitForSeconds(0.12f);
            RebuildCell(p, false);
        }

        /// <summary>Raise / Lower: lift the old tile, swap in the new height in the air, drop it.</summary>
        public IEnumerator AnimateHeightLift(Vector2Int p)
        {
            yield return Lift(p, 0.75f);
            if (lifted.TryGetValue(p, out var fx)) fx.settled = false;
            if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
            shown[p] = board[p];
            views[p.x, p.y] = CreateCell(p);
            detached.Remove(p);
            Detach(p);
            views[p.x, p.y].transform.localPosition = CellPos(p) + Vector3.up * 0.75f;
            SpawnPoof(CellPos(p) + Vector3.up * 1.0f, new Color(0.85f, 0.95f, 1f), 0.8f);
            yield return new WaitForSeconds(0.12f);
            yield return Drop(p);
        }

        IEnumerator Fly(Transform t, Vector3 from, Vector3 to, float arc, float dur)
        {
            float k = 0f;
            while (k < 1f && t)
            {
                k += Time.deltaTime / dur;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));
                var p = Vector3.Lerp(from, to, e);
                p.y += Mathf.Sin(e * Mathf.PI) * arc;
                t.localPosition = p;
                yield return null;
            }
        }

        public IEnumerator AnimateSwapLift(Vector2Int a, Vector2Int b)
        {
            ClearMarkers();
            if (!IsLifted(a)) yield return Lift(a);
            yield return Lift(b);
            var va = views[a.x, a.y]; var vb = views[b.x, b.y];
            ReleaseLift(a); ReleaseLift(b);
            var pa = va.transform.localPosition; var pb = vb.transform.localPosition;
            StartCoroutine(Fly(va.transform, pa, CellPos(b) + Vector3.up * LiftHeight, 0.5f, 0.4f));
            yield return Fly(vb.transform, pb, CellPos(a) + Vector3.up * LiftHeight, 0.9f, 0.4f);
            // drop both into place
            float k = 0f;
            while (k < 1f)
            {
                k += Time.deltaTime / 0.2f;
                float y = Mathf.Lerp(LiftHeight, 0f, Mathf.Clamp01(k) * Mathf.Clamp01(k));
                if (va) va.transform.localPosition = CellPos(b) + Vector3.up * y;
                if (vb) vb.transform.localPosition = CellPos(a) + Vector3.up * y;
                yield return null;
            }
            SpawnPoof(CellPos(a) + Vector3.up * 0.6f, Color.white, 0.9f);
            SpawnPoof(CellPos(b) + Vector3.up * 0.6f, Color.white, 0.9f);
            RebuildAll();
        }

        public IEnumerator AnimateCopyLift(Vector2Int src, Vector2Int dst)
        {
            ClearMarkers();
            if (!IsLifted(src)) yield return Lift(src);
            var vs = views[src.x, src.y];
            var ghost = Instantiate(vs, transform);
            ghost.name = "CopyGhost";
            foreach (var c in ghost.GetComponentsInChildren<Collider>()) Destroy(c);
            var line = DashedLine(CellPos(dst), TopY(board[dst]) + 0.01f, LiftHeight + TerrainBuilder.Bottom - 0.02f);
            SpawnPoof(vs.transform.localPosition + Vector3.up * 0.3f, new Color(0.3f, 1f, 0.9f), 0.9f);
            yield return Fly(ghost.transform, vs.transform.localPosition, CellPos(dst) + Vector3.up * LiftHeight, 0.6f, 0.4f);
            StartCoroutine(Drop(src));
            float k = 0f;
            while (k < 1f && ghost)
            {
                k += Time.deltaTime / 0.2f;
                ghost.transform.localPosition = CellPos(dst) + Vector3.up * Mathf.Lerp(LiftHeight, 0f, Mathf.Clamp01(k) * Mathf.Clamp01(k));
                yield return null;
            }
            Destroy(line);
            SpawnPoof(CellPos(dst) + Vector3.up * 0.6f, new Color(0.3f, 1f, 0.9f), 1.0f);
            yield return new WaitForSeconds(0.05f);
            Destroy(ghost);
            RebuildAll();
        }

        public IEnumerator AnimatePushLift(Vector2Int p, List<Board.Move> moves)
        {
            ClearMarkers();
            ReleaseLift(p);
            yield return AnimateMoves(moves, 0.15f);
        }
    }
}
