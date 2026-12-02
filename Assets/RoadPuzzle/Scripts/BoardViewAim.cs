using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Glides an aim marker to the cell it is aimed at, so dragging feels continuous instead of jumping.</summary>
    public class AimGlide : MonoBehaviour
    {
        public Vector3 target;
        Vector3 vel;
        void Update()
        {
            transform.localPosition = Vector3.SmoothDamp(transform.localPosition, target, ref vel, 0.055f, Mathf.Infinity, Time.unscaledDeltaTime);
        }
    }

    /// <summary>The aim plate hovers a little over the reticle and bobs.</summary>
    public class PlateBob : MonoBehaviour
    {
        float t0;
        void Awake() { t0 = Time.time; }
        void Update()
        {
            float t = Time.time - t0;
            float e = Mathf.Clamp01(t / 0.18f);
            transform.localPosition = Vector3.up * (Mathf.Lerp(0.5f, 0.16f, 1f - (1f - e) * (1f - e)) + Mathf.Sin(t * 5f) * 0.035f);
        }
    }

    /// <summary>The white aim reticle: pops in when it lands on a new cell, then breathes gently.</summary>
    public class ReticlePulse : MonoBehaviour
    {
        float t0;
        Vector3 s0;
        void Awake() { s0 = transform.localScale; t0 = Time.time; }
        public void Kick() { t0 = Time.time; }
        void Update()
        {
            float t = Time.time - t0;
            float k = t < 0.16f ? Mathf.Lerp(1.3f, 1f, 1f - (1f - t / 0.16f) * (1f - t / 0.16f)) : 1f + Mathf.Sin((t - 0.16f) * 5f) * 0.035f;
            transform.localScale = s0 * k;   // flat marks: uniform scale works on a quad and on a group
        }
    }

    /// <summary>
    /// Aiming, after the original: the picked tile floats with the tool plate under it, possible targets are only
    /// light squares on the ground, and the cell under the finger gets a white crosshair reticle (one-tap tools:
    /// the tool plate hovers over it on hazard-striped lines). Markers glide from cell to cell while dragging.
    /// </summary>
    public partial class BoardView
    {
        readonly List<GameObject> hints = new List<GameObject>();
        Texture2D reticleTex;
        Material reticleMat, reticleBadMat, hintMat, aimIconMat;
        GameObject aimGo;
        Sprite armedIcon, aimIcon;
        float aimYaw = float.NaN;
        bool aimValid;
        Vector2Int aimPos;

        void EnsureAimMats()
        {
            EnsureFxMats();
            if (reticleMat) return;
            var overlay = Shader.Find("RoadPuzzle/Overlay");
            if (!overlay) overlay = Shader.Find("Sprites/Default");
            reticleTex = MakeReticleTex(128);
            reticleMat = new Material(overlay) { mainTexture = reticleTex, color = Color.white };
            reticleBadMat = new Material(overlay) { mainTexture = reticleTex, color = new Color(1f, 0.35f, 0.35f, 0.95f) };
            hintMat = new Material(overlay) { mainTexture = roundTex };
            aimIconMat = new Material(overlay);
        }

        /// <summary>Light square with white corner brackets and a small crosshair in the middle.</summary>
        static Texture2D MakeReticleTex(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            float inset = n * 0.06f, th = n * 0.075f, len = n * 0.26f, half = n * 0.5f, cl = n * 0.12f, ct = n * 0.05f, rad = n * 0.12f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float sum = 0f;
                    for (int sy = 0; sy < 3; sy++)
                        for (int sx = 0; sx < 3; sx++)
                        {
                            float fx = x + (sx + 0.5f) / 3f, fy = y + (sy + 0.5f) / 3f;
                            float a = 0f;
                            bool inside = fx > inset && fx < n - inset && fy > inset && fy < n - inset;
                            if (inside)
                            {
                                // rounded light fill
                                float cx = Mathf.Clamp(fx, inset + rad, n - inset - rad), cy = Mathf.Clamp(fy, inset + rad, n - inset - rad);
                                if (Vector2.Distance(new Vector2(fx, fy), new Vector2(cx, cy)) <= rad) a = 0.3f;
                                float dx = Mathf.Min(fx - inset, n - inset - fx), dy = Mathf.Min(fy - inset, n - inset - fy);
                                if ((dx < th && dy < len) || (dy < th && dx < len)) a = 1f;   // corner brackets
                            }
                            if ((Mathf.Abs(fx - half) < ct * 0.5f && Mathf.Abs(fy - half) < cl) || (Mathf.Abs(fy - half) < ct * 0.5f && Mathf.Abs(fx - half) < cl)) a = 1f;
                            sum += a;
                        }
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(sum / 9f * 255f));
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        float AimY(Vector2Int p) => Mathf.Max(SurfaceY(p), HeightUnit + 0.03f);
        Vector3 AimPos(Vector2Int p) => CellPos(p) + Vector3.up * AimY(p);

        Material softFillMat, softFrameMat;

        /// <summary>The faint marks follow the active tool's colour (also when the tool changes after they were made).</summary>
        void TintSoftMarks()
        {
            if (!softFillMat) return;
            softFillMat.color = new Color(accent.r, accent.g, accent.b, 0.4f);
            var bright = Color.Lerp(accent, Color.white, 0.35f);
            softFrameMat.color = new Color(bright.r, bright.g, bright.b, 0.65f);
        }

        /// <summary>
        /// The mark on the aimed cell: the tool's own marker (rounded plate in the tool colour, white icon), only fainter
        /// than the plate floating above. A miss gets the red outline.
        /// </summary>
        GameObject AddReticle(Transform parent, bool valid, Sprite icon = null)
        {
            if (!valid)
            {
                var bad = FlatQuad("Reticle", parent, reticleBadMat, 1.04f);
                bad.transform.localPosition = Vector3.up * 0.012f;
                bad.AddComponent<ReticlePulse>();
                return bad;
            }
            if (!softFillMat)
            {
                var overlay = Shader.Find("RoadPuzzle/Overlay");
                if (!overlay) overlay = Shader.Find("Sprites/Default");
                softFillMat = new Material(overlay) { mainTexture = roundTex };
                softFrameMat = new Material(overlay) { mainTexture = frameTex };
                softFillMat.SetFloat("_HiddenAlpha", 0.2f);
                softFrameMat.SetFloat("_HiddenAlpha", 0.2f);
            }
            TintSoftMarks();
            var root = new GameObject("Reticle");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.up * 0.012f;
            FlatQuad("Fill", root.transform, softFillMat, 0.82f);
            var fr = FlatQuad("Frame", root.transform, softFrameMat, 0.9f);
            fr.transform.localPosition = Vector3.up * 0.003f;
            if (icon) AddIcon(root.transform, icon, float.NaN, 0.4f, new Color(1f, 1f, 1f, 0.62f), iconMat);
            root.AddComponent<ReticlePulse>();
            return root;
        }

        void AddIcon(Transform parent, Sprite icon, float yaw, float size, Color col, Material mat)
        {
            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(parent, false);
            iconGo.transform.localPosition = Vector3.up * 0.02f;
            if (float.IsNaN(yaw)) { billboards.Add(iconGo.transform); yaw = CameraYaw; }
            iconGo.transform.localRotation = Quaternion.Euler(90f, yaw, 0f);
            var sr = iconGo.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = mat;
            sr.sprite = icon;
            sr.color = col;
            float units = icon.rect.width / icon.pixelsPerUnit;
            iconGo.transform.localScale = Vector3.one * (size / Mathf.Max(0.01f, units));
        }

        /// <summary>Possible targets: light squares flat on the ground (with a small icon for push directions).</summary>
        public void ShowTargetHints(IEnumerable<MarkerSpec> specs)
        {
            ClearMarkers();
            EnsureAimMats();
            hintMat.color = new Color(1f, 1f, 1f, 0.34f);
            hintMat.SetFloat("_HiddenAlpha", 0.12f);
            foreach (var sp in specs)
            {
                var root = new GameObject($"Hint_{sp.pos.x}_{sp.pos.y}");
                root.transform.SetParent(transform, false);
                root.transform.localPosition = AimPos(sp.pos) + Vector3.up * 0.006f;
                FlatQuad("Light", root.transform, hintMat, 0.62f);
                if (sp.icon && !float.IsNaN(sp.yaw)) AddIcon(root.transform, sp.icon, sp.yaw, 0.3f, new Color(1f, 1f, 1f, 0.9f), iconMat);
                root.AddComponent<MarkerRef>().pos = sp.pos;
                hints.Add(root);
            }
        }

        // ------------------------------------------------------------ carrying a picked tile (swap / copy)
        bool carrying, carryEnding;
        Vector2Int carryFrom;
        Vector3 carryOffset, carryTarget, carryVel;
        GameObject carryGhost, footGo;
        bool footValid;
        Vector2Int footPos;
        Material footOkMat, footOkFrame, footBadMat, footBadFrame;

        /// <summary>Where a lifted tile is drawn relative to its own cell (non-zero while it is carried).</summary>
        Vector3 CarryOffset(Vector2Int p) => carrying && !carryGhost && p == carryFrom ? carryOffset : Vector3.zero;

        /// <summary>
        /// The picked tile follows the finger (copy: a copy of it does, the original stays up). Its guide lines are hidden
        /// while it is away from its cell; the hole it left stays open.
        /// </summary>
        public void BeginCarry(Vector2Int from, bool ghost)
        {
            EndCarry();
            if (previewGo) Destroy(previewGo);
            previewGo = null;
            carrying = true; carryEnding = false; carryFrom = from;
            carryOffset = carryTarget = carryVel = Vector3.zero;
            if (ghost && board.InBounds(from) && views[from.x, from.y])
            {
                var vs = views[from.x, from.y];
                carryGhost = Instantiate(vs, transform);
                carryGhost.name = "CopyGhost";
                foreach (var c in carryGhost.GetComponentsInChildren<Collider>()) Destroy(c);
                carryGhost.transform.localPosition = vs.transform.localPosition;
            }
        }

        /// <summary>Carries the tile to an exact offset from its cell (follows the finger).</summary>
        public void CarryFollow(Vector3 offset)
        {
            if (!carrying) return;
            carryTarget = offset;
        }

        /// <summary>Carries the tile over cell p (null: back over its own cell).</summary>
        public void CarryTo(Vector2Int? p)
        {
            if (!carrying) return;
            carryTarget = p.HasValue ? CellPos(p.Value) - CellPos(carryFrom) : Vector3.zero;
        }

        /// <summary>Hands the carried copy to the copy animation (it flies on from where it is).</summary>
        GameObject TakeCarryGhost()
        {
            var g = carryGhost;
            carryGhost = null;
            carrying = false; carryOffset = carryTarget = Vector3.zero;
            SetFootprint(null, false);
            return g;
        }

        /// <summary>Stops carrying: a carried tile glides home (it stays lifted), a carried copy melts back into it.</summary>
        public void EndCarry()
        {
            SetFootprint(null, false);
            if (!carrying) return;
            if (carryGhost) StartCoroutine(MeltGhost(carryGhost, CellPos(carryFrom)));
            carryGhost = null;
            carryTarget = Vector3.zero;
            carryEnding = true;   // UpdateCarry glides it home, then stops
        }

        System.Collections.IEnumerator MeltGhost(GameObject g, Vector3 home)
        {
            var from = g.transform.localPosition;
            var to = new Vector3(home.x, from.y, home.z);
            for (float k = 0f; k < 1f && g;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.18f);
                float e = 1f - (1f - k) * (1f - k);
                g.transform.localPosition = Vector3.Lerp(from, to, e);
                g.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.85f, e);
                yield return null;
            }
            if (g) Destroy(g);
        }

        void UpdateCarry()
        {
            if (!carrying) return;
            // close to the finger while dragging (a touch of smoothing against touch jitter), a softer glide home
            carryOffset = Vector3.SmoothDamp(carryOffset, carryTarget, ref carryVel, carryEnding ? 0.09f : 0.035f, Mathf.Infinity, Time.deltaTime);
            bool away = carryOffset.sqrMagnitude > 0.01f;
            if (lifted.TryGetValue(carryFrom, out var fx) && fx.line && !carryGhost && fx.line.activeSelf == away) fx.line.SetActive(!away);
            if (carryGhost)
            {
                var vs = views[carryFrom.x, carryFrom.y];
                float y = vs ? vs.transform.localPosition.y : LiftHeight;
                carryGhost.transform.localPosition = CellPos(carryFrom) + carryOffset + Vector3.up * (y - CellPos(carryFrom).y);
            }
            // glided back home with nothing aimed: done
            if (carryEnding && !carryGhost && carryOffset.sqrMagnitude < 0.0004f)
            {
                carryOffset = Vector3.zero;
                carrying = carryEnding = false;
                if (fx != null && fx.line) fx.line.SetActive(true);
            }
        }

        GameObject previewGo;
        Material previewMat;
        readonly Dictionary<Texture, Material> ghostMats = new Dictionary<Texture, Material>();
        Material ghostDecorMat;

        /// <summary>See-through version of a material (keeps its texture, e.g. the road's colour map).</summary>
        Material GhostMat(Material m0)
        {
            var tex = m0 && m0.HasProperty("_MainTex") ? m0.mainTexture : null;
            var col = m0 && m0.HasProperty("_Color") ? m0.color : Color.white;
            var key = (tex ? tex.GetInstanceID().ToString() : "-") + "/" + ColorUtility.ToHtmlStringRGB(col);
            Material gm;
            if (!ghostMatsByKey.TryGetValue(key, out gm) || !gm)
            {
                // keeps the source's texture and colour (road colour map, dirt colour), a little brighter and see-through
                gm = new Material(previewMat) { color = new Color(col.r * 1.08f, col.g * 1.08f, col.b * 1.08f, 0.9f) };
                if (tex) gm.mainTexture = tex;
                gm.renderQueue = previewMat.renderQueue + 1;
                ghostMatsByKey[key] = gm;
            }
            return gm;
        }

        readonly Dictionary<string, Material> ghostMatsByKey = new Dictionary<string, Material>();

        /// <summary>
        /// Placement preview, like the original: a faint see-through copy of the carried block standing exactly where it
        /// would land (only on cells it can be dropped on).
        /// </summary>
        MaterialPropertyBlock previewTint;

        void SetPreview(Vector2Int? p, bool valid = true)
        {
            if (!p.HasValue || !carrying || !board.InBounds(carryFrom))
            {
                if (previewGo) previewGo.SetActive(false);
                return;
            }
            if (!previewGo)
            {
                var src = carryGhost ? carryGhost : views[carryFrom.x, carryFrom.y];
                if (!src) return;
                if (!previewMat)
                {
                    var sh = Shader.Find("RoadPuzzle/Ghost");
                    previewMat = new Material(sh ? sh : Shader.Find("Sprites/Default")) { color = new Color(1.08f, 1.08f, 1.08f, 0.72f) };
                    previewMat.SetFloat("_VertexMix", 1f);
                    previewMat.renderQueue = 3000;
                }
                previewGo = Instantiate(src, transform);
                previewGo.name = "PlacePreview";
                var plate = previewGo.transform.Find("ToolPlate");
                if (plate) Destroy(plate.gameObject);
                foreach (var c in previewGo.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var mb in previewGo.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
                foreach (var r in previewGo.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    // the ground block first, then road / trees over it (each draws its own depth, see the Ghost shader)
                    bool block = r.name == "Block";
                    for (int i = 0; i < mats.Length; i++) mats[i] = block ? previewMat : GhostMat(r.sharedMaterials[i]);
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                previewGo.transform.localRotation = Quaternion.identity;
                previewGo.transform.localScale = Vector3.one;
            }
            previewGo.SetActive(true);
            previewGo.transform.localPosition = CellPos(p.Value);
            if (previewTint == null) previewTint = new MaterialPropertyBlock();
            previewTint.SetColor("_Tint", valid ? new Color(0.25f, 0.9f, 0.38f, 0.62f) : new Color(1f, 0.22f, 0.22f, 0.66f));
            foreach (var r in previewGo.GetComponentsInChildren<Renderer>(true)) r.SetPropertyBlock(previewTint);
        }

        /// <summary>
        /// Footprint under the carried tile, like the original: green where it can be dropped, red where it can't.
        /// </summary>
        public void SetFootprint(Vector2Int? p, bool valid)
        {
            // no marks on the ground any more: the see-through block itself shows it, green where it can land, red where it can't
            SetPreview(p, valid);
            if (footGo) Destroy(footGo);
            footGo = null;
            return;
        }

        void SetFootprintMarks(Vector2Int? p, bool valid)
        {
            if (!p.HasValue)
            {
                if (footGo) Destroy(footGo);
                footGo = null;
                return;
            }
            EnsureAimMats();
            if (!footOkMat)
            {
                var overlay = Shader.Find("RoadPuzzle/Overlay");
                if (!overlay) overlay = Shader.Find("Sprites/Default");
                footOkMat = new Material(overlay) { mainTexture = roundTex, color = new Color(0.3f, 0.92f, 0.45f, 0.55f) };
                footOkFrame = new Material(overlay) { mainTexture = frameTex, color = new Color(0.62f, 1f, 0.7f, 1f) };
                footBadMat = new Material(overlay) { mainTexture = roundTex, color = new Color(1f, 0.25f, 0.25f, 0.5f) };
                footBadFrame = new Material(overlay) { mainTexture = frameTex, color = new Color(1f, 0.5f, 0.5f, 1f) };
            }
            bool rebuild = !footGo || footValid != valid;
            if (!footGo)
            {
                footGo = new GameObject("Footprint");
                footGo.transform.SetParent(transform, false);
                footGo.transform.localPosition = AimPos(p.Value);
                footGo.AddComponent<AimGlide>();
            }
            if (rebuild)
            {
                for (int i = footGo.transform.childCount - 1; i >= 0; i--) Destroy(footGo.transform.GetChild(i).gameObject);
                // valid: only the green frame – the see-through preview of the block shows what lands there
                var fill = FlatQuad("Fill", footGo.transform, valid ? footOkFrame : footBadMat, valid ? 0.98f : 0.92f);
                if (valid) fill.GetComponent<Renderer>().enabled = false;
                fill.transform.localPosition = Vector3.up * 0.01f;
                var fr = FlatQuad("Frame", footGo.transform, valid ? footOkFrame : footBadFrame, 0.98f);
                fr.transform.localPosition = Vector3.up * 0.014f;
                fill.AddComponent<ReticlePulse>();
            }
            else if (p.Value != footPos)
            {
                var rp = footGo.GetComponentInChildren<ReticlePulse>();
                if (rp) rp.Kick();
            }
            footGo.GetComponent<AimGlide>().target = AimPos(p.Value);
            footValid = valid; footPos = p.Value;
        }

        /// <summary>Takes the cell's whole block out of the island: the view gets the full column, the island a hole.</summary>
        void LiftBlock(Vector2Int p, GameObject v, Cell c)
        {
            if (v && !v.transform.Find("Block"))
            {
                int h = Mathf.Max(0, c.height);
                var block = new GameObject("Block", typeof(MeshFilter), typeof(MeshRenderer));
                block.transform.SetParent(v.transform, false);
                var mr = block.GetComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { terrainMat, waterMat };
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                block.GetComponent<MeshFilter>().sharedMesh = BuildTerrain(q => q == p ? h : -1, new[] { p }, new Vector3(-p.x, 0f, -p.y));
            }
            if (holes.Add(p)) { RebuildTerrain(); RefreshDirtAround(p); }
        }

        /// <summary>The lifted block is back in its slot: the island closes the hole again.</summary>
        void PutBlockBack(Vector2Int p, GameObject v)
        {
            if (v)
            {
                var blk = v.transform.Find("Block");
                if (blk && !detached.Contains(p)) { Destroy(blk.GetComponent<MeshFilter>().sharedMesh); Destroy(blk.gameObject); }
            }
            if (holes.Remove(p)) { RebuildTerrain(); RefreshDirtAround(p); }
        }

        /// <summary>
        /// Move: the carried (or freshly lifted) block flies to the water gap, which opens for it, and drops in; where it
        /// stood becomes water.
        /// </summary>
        public System.Collections.IEnumerator AnimateMoveCarry(Vector2Int a, Vector2Int b)
        {
            ClearMarkers();
            SetFootprint(null, false);
            if (!IsLifted(a)) yield return Lift(a);
            var va = views[a.x, a.y]; var vb = views[b.x, b.y];
            ReleaseLift(a);
            var pa = va ? va.transform.localPosition : CellPos(a) + Vector3.up * LiftHeight;
            carrying = carryEnding = false; carryOffset = carryTarget = Vector3.zero;
            if (vb) vb.SetActive(false);                       // the gap's lily pads make room
            holes.Add(b); RebuildTerrain(); RefreshDirtAround(b);
            SpawnRing(CellPos(b) + Vector3.up * (TerrainBuilder.WaterLevel + 0.02f), new Color(0.85f, 0.95f, 1f, 0.8f), 1.6f, 0.4f);
            if (va) yield return Fly(va.transform, pa, CellPos(b) + Vector3.up * 0.7f, 0.25f, 0.32f);
            for (float k = 0f; k < 1f && va;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.16f);
                va.transform.localPosition = CellPos(b) + Vector3.up * Mathf.Lerp(0.7f, 0f, k * k);
                yield return null;
            }
            LandDust(b);
            if (va) StartCoroutine(LandSquash(va.transform));
            SpawnRing(CellPos(a) + Vector3.up * (TerrainBuilder.WaterLevel + 0.02f), new Color(0.85f, 0.95f, 1f, 0.8f), 1.6f, 0.45f);
            yield return new WaitForSeconds(0.05f);
            RebuildAll();
        }

        /// <summary>
        /// Swap after a drag: the carried tile drops into the target's place while the target's tile arcs over to the
        /// carried tile's old cell; the two ground columns trade heights meanwhile.
        /// </summary>
        public System.Collections.IEnumerator AnimateSwapCarry(Vector2Int a, Vector2Int b)
        {
            ClearMarkers();
            SetFootprint(null, false);
            yield return Lift(b, 0.9f);
            var va = views[a.x, a.y]; var vb = views[b.x, b.y];
            carrying = false; carryOffset = carryTarget = Vector3.zero;
            ReleaseLift(a); ReleaseLift(b);
            var pa = va.transform.localPosition; var pb = vb.transform.localPosition;
            object reshape = null;   // whole blocks: no column reshaping
            StartCoroutine(Fly(vb.transform, pb, CellPos(a) + Vector3.up * 0.9f, 1.4f, 0.42f));
            yield return Fly(va.transform, pa, CellPos(b) + Vector3.up * 0.9f, 0.2f, 0.42f);
            yield return reshape;
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.18f);
                float y = Mathf.Lerp(0.9f, 0f, k * k);
                if (va) va.transform.localPosition = CellPos(b) + Vector3.up * y;
                if (vb) vb.transform.localPosition = CellPos(a) + Vector3.up * y;
                yield return null;
            }
            LandDust(a); LandDust(b);
            if (va) StartCoroutine(LandSquash(va.transform));
            if (vb) StartCoroutine(LandSquash(vb.transform));
            RebuildAll();
        }

        /// <summary>
        /// Two-step tools: white reticle on the aimed cell (push: with the direction arrow). Glides between cells;
        /// null removes it, valid=false shows it red.
        /// </summary>
        public void SetAim(Vector2Int? p, Sprite icon, float yaw, bool valid = true)
        {
            if (!p.HasValue)
            {
                if (aimGo) Destroy(aimGo);
                aimGo = null; aimIcon = null;
                return;
            }
            EnsureAimMats();
            if (!aimGo)
            {
                aimGo = new GameObject("Aim");
                aimGo.transform.SetParent(transform, false);
                aimGo.transform.localPosition = AimPos(p.Value);
                aimGo.AddComponent<AimGlide>().target = AimPos(p.Value);
                aimPos = p.Value;
            }
            var glide = aimGo.GetComponent<AimGlide>();
            bool moved = p.Value != aimPos;
            if (aimIcon == icon && ((float.IsNaN(aimYaw) && float.IsNaN(yaw)) || Mathf.Approximately(aimYaw, yaw)) && aimValid == valid && aimGo.transform.childCount > 0)
            {
                glide.target = AimPos(p.Value);
                if (moved) { var rp = aimGo.GetComponentInChildren<ReticlePulse>(); if (rp) rp.Kick(); }
                aimPos = p.Value;
                return;
            }
            aimIcon = icon; aimYaw = yaw; aimValid = valid;
            for (int i = aimGo.transform.childCount - 1; i >= 0; i--) Destroy(aimGo.transform.GetChild(i).gameObject);
            var ret = AddReticle(aimGo.transform, valid, icon);
            if (valid)
            {
                var plate = new GameObject("Plate").transform;
                plate.SetParent(aimGo.transform, false);
                plate.localPosition = Vector3.up * 0.16f;
                plate.gameObject.AddComponent<PlateBob>();
                FlatQuad("Tile", plate, markerMat, 0.6f);
                var fr = FlatQuad("Frame", plate, frameMat, 0.66f);
                fr.transform.localPosition = Vector3.up * 0.004f;
                if (icon) AddIcon(plate, icon, yaw, 0.4f, Color.white, iconMat);
                var dot = FlatQuad("Contact", aimGo.transform, shadowMat, 0.55f);
                dot.transform.localPosition = Vector3.up * 0.008f;
            }
            aimGo.GetComponent<AimGlide>().target = AimPos(p.Value);
            if (p.Value != aimPos) ret.GetComponent<ReticlePulse>().Kick();
            aimPos = p.Value;
        }

        /// <summary>
        /// One-tap tools: the tool plate hovers over the target on hazard-striped lines, with the reticle on the
        /// ground under it. Calling it again with another cell glides the plate there.
        /// </summary>
        public void ShowArmed(Vector2Int? p, Sprite icon, bool bomb = false)
        {
            if (!p.HasValue || !board.InBounds(p.Value))
            {
                if (armedGo) Destroy(armedGo);
                armedGo = null;
                return;
            }
            EnsureAimMats();
            if (armedGo && armedIcon == icon)
            {
                var g = armedGo.GetComponent<AimGlide>();
                var to = AimPos(p.Value);
                if (g && (g.target - to).sqrMagnitude > 0.0001f)
                {
                    g.target = to;
                    var rp = armedGo.GetComponentInChildren<ReticlePulse>();
                    if (rp) rp.Kick();
                }
                return;
            }
            if (armedGo) Destroy(armedGo);
            armedIcon = icon;
            // child 0 stays the floating plate (SlamMarker drives it)
            armedGo = TargetTile("Armed", p.Value, icon, float.NaN, markerMat, frameMat, 0.56f);
            armedGo.transform.GetChild(0).gameObject.AddComponent<ArmedBob>().baseY = ArmedHeight;
            armedGo.AddComponent<AimGlide>().target = armedGo.transform.localPosition;
            var contact = armedGo.transform.Find("Contact");
            if (contact) Destroy(contact.gameObject);   // the faint tool mark sits there instead
            AddReticle(armedGo.transform, true, icon);
            var line = DashedLine(Vector3.zero, 0.01f, ArmedHeight - 0.02f, armedGo.transform.GetChild(0), -0.03f, true);
            line.transform.SetParent(armedGo.transform, false);
            line.transform.localPosition = Vector3.zero;
        }
    }
}
