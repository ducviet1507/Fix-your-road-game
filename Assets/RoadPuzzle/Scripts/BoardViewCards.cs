using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Card visuals: the footprint plate that follows the finger (tool colour where the card can be used, red where it
    /// can't, the road piece drawn on it for Insert / Copy / Hand), the picked area of two-step cards, and one animation
    /// per tool, after the original (pieces drop in, the bomb blows tiles out, hand / swap / push carry whole blocks).
    /// </summary>
    public partial class BoardView
    {
        readonly List<GameObject> previewGos = new List<GameObject>();
        Material previewOkMat, previewBadMat, previewRoadMat, previewEdgeMat;

        void EnsurePreviewMats()
        {
            EnsureFxMats();
            if (previewOkMat) return;
            var overlay = Shader.Find("RoadPuzzle/Overlay");
            if (!overlay) overlay = Shader.Find("Sprites/Default");
            previewOkMat = new Material(overlay) { mainTexture = roundTex };
            previewBadMat = new Material(overlay) { mainTexture = roundTex, color = new Color(0.95f, 0.25f, 0.28f, 0.7f) };
            previewRoadMat = new Material(overlay) { color = new Color(1f, 1f, 1f, 0.95f) };
            previewEdgeMat = new Material(overlay) { mainTexture = frameTex, color = Color.white };
        }

        public void ClearCardPreview()
        {
            foreach (var g in previewGos) if (g) Destroy(g);
            previewGos.Clear();
            if (pvRoot) Destroy(pvRoot);
            if (pvGround) Destroy(pvGround);
            pvRoot = pvGround = null; pvKey = null; pvHadPiece = false;
            pvDashes.Clear(); pvPatches.Clear();
        }

        // ------------------------------------------------------------ the preview that follows the finger
        // The floating part (piece / pattern slabs, glow, icon) is built once per card + footprint + validity and then
        // glides to the aimed cell; the guide lines and ground patches under it are re-laid every frame, so nothing
        // pops out and back in while dragging.
        GameObject pvRoot, pvGround;
        bool pvHadPiece;
        readonly Dictionary<string, Material> plateMats = new Dictionary<string, Material>();
        string pvKey;
        Vector3 pvTarget;
        readonly List<Vector2Int> pvOffsets = new List<Vector2Int>();
        readonly List<Vector2> pvCorners = new List<Vector2>();
        readonly List<List<GameObject>> pvDashes = new List<List<GameObject>>();
        readonly List<GameObject> pvPatches = new List<GameObject>();
        Material pvGuideMat;
        float pvCornerDrop;
        const float PreviewLiftPiece = 1.75f, PreviewLiftSlab = 1.55f;   // high above the finger's tile, like the original

        GameObject slamPlate;

        /// <summary>Hands the floating plate over to the next card animation (the bomb slams it down) instead of
        /// letting ClearCardPreview remove it.</summary>
        public void KeepPreviewForSlam()
        {
            if (slamPlate) Destroy(slamPlate);
            slamPlate = pvRoot;
            pvRoot = null;
        }

        /// <summary>The kept plate drops onto the tiles (speeding up), squashes, and is gone.</summary>
        /// <summary>Copy: the plate slams onto the tiles being copied (a little burst), before the copy appears.</summary>
        public IEnumerator SlamKept(List<Vector2Int> cells)
        {
            if (cells == null || cells.Count == 0) yield break;
            float surf = 0f;
            foreach (var p in cells) if (board.InBounds(p)) surf = Mathf.Max(surf, TopY(shown[p]));
            yield return SlamPlate(CellPos(cells[0]), surf);
            foreach (var p in cells)
                if (board.InBounds(p)) EmitFx(CellPos(p) + Vector3.up * (TopY(shown[p]) + 0.08f), Vector3.zero, new Color(0.75f, 1f, 1f), 8, 0.14f, 1.1f, 0.35f, 0.5f, 0.25f);
        }

        IEnumerator SlamPlate(Vector3 anchorPos, float surface)
        {
            var g = slamPlate; slamPlate = null;
            if (!g) yield break;
            var t = g.transform;
            Vector3 a = t.localPosition, b = new Vector3(anchorPos.x, surface + 0.03f, anchorPos.z);
            for (float k = 0f; k < 1f && t;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.16f);
                t.localPosition = Vector3.LerpUnclamped(a, b, k * k);   // falls faster and faster
                yield return null;
            }
            if (t) t.localScale = new Vector3(1.12f, 0.4f, 1.12f);
            yield return null;
            if (g) Destroy(g);
        }

        void TickCardPreview()
        {
            if (!pvRoot) return;
            var t = pvRoot.transform;
            t.localPosition = Vector3.Lerp(t.localPosition, pvTarget, 1f - Mathf.Exp(-20f * Time.deltaTime));
            var at = t.localPosition;
            for (int i = 0; i < pvPatches.Count && i < pvOffsets.Count; i++)
            {
                var o = pvOffsets[i];
                var cell = new Vector2Int(Mathf.RoundToInt(at.x) + o.x, Mathf.RoundToInt(at.z) + o.y);
                pvPatches[i].transform.localPosition = new Vector3(at.x + o.x, SurfaceY(cell) + 0.01f, at.z + o.y);
            }
            const float dash = 0.07f, gap = 0.06f;
            for (int i = 0; i < pvCorners.Count; i++)
            {
                var c = pvCorners[i];
                var cell = new Vector2Int(Mathf.RoundToInt(at.x + c.x * 0.98f - Mathf.Sign(c.x) * 0.02f), Mathf.RoundToInt(at.z + c.y * 0.98f - Mathf.Sign(c.y) * 0.02f));
                float topY = at.y - pvCornerDrop, ground = SurfaceY(cell);
                var list = pvDashes[i];
                int n = 0;
                for (float y = topY - dash * 0.5f; y > ground + dash * 0.3f; y -= dash + gap, n++)
                {
                    if (n >= list.Count) list.Add(Box("Dash", pvGround.transform, pvGuideMat, Vector3.zero, new Vector3(0.025f, dash, 0.025f)));
                    list[n].SetActive(true);
                    list[n].transform.localPosition = new Vector3(at.x + c.x, y, at.z + c.y);
                }
                for (int k = n; k < list.Count; k++) list[k].SetActive(false);
            }
        }

        Material slabOkMat, slabBadMat, slabEdgeMat, guideMat, glowOkMat, glowBadMat, guideOkMat, guideBadMat, patchOkMat, patchBadMat;
        readonly Dictionary<Material, Material> redMats = new Dictionary<Material, Material>();

        /// <summary>The original tints a piece red where it can't go down.</summary>
        Material RedMat(Material m0)
        {
            if (!m0) return m0;
            if (redMats.TryGetValue(m0, out var m) && m) return m;
            var sh = Shader.Find("RoadPuzzle/Ghost");
            if (!sh) return m0;
            m = new Material(sh);
            if (m0.HasProperty("_MainTex") && m0.mainTexture) m.mainTexture = m0.mainTexture;
            var col = m0.HasProperty("_Color") ? m0.color : Color.white;
            m.SetColor("_Color", new Color(col.r, col.g, col.b, 0.92f));
            m.SetFloat("_VertexMix", 0.8f);
            m.SetColor("_Tint", new Color(1f, 0.15f, 0.15f, 0.55f));
            redMats[m0] = m;
            return m;
        }
        static Mesh cubeMesh;

        void EnsureSlabMats()
        {
            EnsurePreviewMats();
            if (slabOkMat) return;
            var overlay = Shader.Find("RoadPuzzle/Overlay");
            if (!overlay) overlay = Shader.Find("Sprites/Default");
            var flat = Shader.Find("Sprites/Default");
            slabOkMat = new Material(overlay) { mainTexture = roundTex, color = new Color(0.1f, 0.11f, 0.24f, 0.62f) };
            slabBadMat = new Material(overlay) { mainTexture = roundTex, color = new Color(0.78f, 0.12f, 0.18f, 0.6f) };
            slabEdgeMat = new Material(overlay) { mainTexture = frameTex, color = new Color(1f, 1f, 1f, 0.9f) };
            guideMat = new Material(flat) { color = new Color(1f, 1f, 1f, 0.85f) };
            glowOkMat = new Material(flat) { color = new Color(0.55f, 1f, 0.25f, 0.5f) };
            glowBadMat = new Material(flat) { color = new Color(1f, 0.22f, 0.22f, 0.5f) };
            guideOkMat = new Material(flat) { color = new Color(0.55f, 1f, 0.3f, 0.95f) };
            guideBadMat = new Material(flat) { color = new Color(1f, 0.25f, 0.25f, 0.95f) };
            patchOkMat = new Material(overlay) { mainTexture = roundTex, color = new Color(0.5f, 1f, 0.3f, 0.35f) };
            patchBadMat = new Material(overlay) { mainTexture = roundTex, color = new Color(1f, 0.2f, 0.25f, 0.45f) };
            if (!cubeMesh) cubeMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        GameObject Box(string name, Transform parent, Material mat, Vector3 pos, Vector3 size)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshFilter>().sharedMesh = cubeMesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        /// <summary>A dashed white line straight down from a floating preview to the ground (the original's guide lines).</summary>
        void DashLine(Transform parent, Vector3 top, float bottomY, Material mat = null)
        {
            const float dash = 0.07f, gap = 0.06f;
            for (float y = top.y - dash * 0.5f; y > bottomY + dash * 0.3f; y -= dash + gap)
                Box("Dash", parent, mat ? mat : guideMat, new Vector3(top.x, y, top.z), new Vector3(0.025f, dash, 0.025f));
        }

        /// <summary>
        /// The original's card preview: the card's footprint floats above the island as a dark see-through slab with a
        /// white outline (red where the card can't be used) and the tool icon, dashed lines going down to the cells.
        /// Pieces that would be put down (Insert / Copy / Hand) float there as the real blocks, a glow column under them.
        /// </summary>
        public void ShowCardPreview(List<Vector2Int> cells, bool ok, Color col, List<KeyValuePair<Vector2Int, Cell>> ghost, Sprite icon, int arrowDir, bool outline = false)
        {
            EnsureSlabMats();
            foreach (var g in previewGos) if (g) Destroy(g);
            previewGos.Clear();
            if (cells == null || cells.Count == 0) { ClearCardPreview(); return; }
            var anchor = cells[0];
            var ghostAt = new Dictionary<Vector2Int, Cell>();
            if (ghost != null) foreach (var kv in ghost) if (!kv.Value.IsEmpty) ghostAt[kv.Key - anchor] = kv.Value;
            bool lifting = ghostAt.Count > 0;

            float under = HeightUnit;
            foreach (var p in cells) under = Mathf.Max(under, SurfaceY(p));
            pvTarget = CellPos(anchor) + Vector3.up * (under + (lifting ? PreviewLiftPiece : PreviewLiftSlab));

            var sb = new System.Text.StringBuilder(ok ? "ok" : "no");
            if (outline) sb.Append("outline");
            sb.Append(icon ? icon.name : "-").Append(arrowDir).Append(ColorUtility.ToHtmlStringRGB(col));
            foreach (var p in cells)
            {
                var o = p - anchor;
                sb.Append('|').Append(o.x).Append(',').Append(o.y);
                if (ghostAt.TryGetValue(o, out var gc)) sb.Append(':').Append(gc.Mask).Append('/').Append(gc.height).Append(gc.isRamp ? (int)gc.rampUp : 9);
            }
            string key = sb.ToString();
            if (key == pvKey && pvRoot) return;   // same piece: it just glides to the new cell

            // rebuild the floating part, starting where the old one was (no jump)
            Vector3 start = pvRoot ? pvRoot.transform.localPosition : pvTarget;
            bool appear = lifting && !pvHadPiece;
            pvHadPiece = lifting;
            if (pvRoot) Destroy(pvRoot);
            if (pvGround) Destroy(pvGround);
            pvDashes.Clear(); pvPatches.Clear(); pvOffsets.Clear(); pvCorners.Clear();
            pvKey = key;
            pvRoot = new GameObject("CardPreview");
            pvRoot.transform.SetParent(transform, false);
            pvRoot.transform.localPosition = start;
            pvGround = new GameObject("CardPreviewGround");
            pvGround.transform.SetParent(transform, false);
            var root = pvRoot.transform;

            if (lifting)
            {
                var rel = new List<KeyValuePair<Vector2Int, Cell>>();
                foreach (var kv in ghostAt) rel.Add(kv);
                var g = PieceGhost(rel, 0f);
                g.transform.SetParent(root, false);
                g.transform.localPosition = Vector3.zero;
                if (appear) StartCoroutine(Materialize(g.transform));
                if (!ok)
                    foreach (var r in g.GetComponentsInChildren<Renderer>())
                    {
                        var ms = r.sharedMaterials;
                        for (int k = 0; k < ms.Length; k++) ms[k] = RedMat(ms[k]);
                        r.sharedMaterials = ms;
                    }
            }

            // the bomb's plate is a dark purple, the other tools' plates are see-through in the tool colour (copy: cyan)
            bool darkPlate = col.g < 0.35f;   // the bomb's purple
            var plateCol = !ok ? new Color(0.8f, 0.14f, 0.2f, 0.9f)
                : darkPlate ? new Color(col.r * 0.55f, col.g * 0.55f, col.b * 0.55f, 0.92f)
                : new Color(col.r, col.g, col.b, 0.72f);
            string pk = ColorUtility.ToHtmlStringRGBA(plateCol);
            if (!plateMats.TryGetValue(pk, out var plate) || !plate) plateMats[pk] = plate = new Material(slabOkMat) { color = plateCol };
            pvGuideMat = lifting ? (ok ? guideOkMat : guideBadMat) : (ok ? guideMat : guideBadMat);
            pvCornerDrop = lifting ? 0.2f : 0.01f;
            var corners = new HashSet<Vector2Int>();
            for (int i = 0; i < cells.Count; i++)
            {
                var o = cells[i] - anchor;
                pvOffsets.Add(o);
                var at = new Vector3(o.x, 0f, o.y);
                var patch = FlatQuad("Patch", pvGround.transform, ok ? patchOkMat : patchBadMat, 0.94f);
                pvPatches.Add(patch);
                float cr = lifting ? 0.47f : 0.4f;
                foreach (var cx in new[] { -1, 1 })
                    foreach (var cz in new[] { -1, 1 })
                        if (!lifting || corners.Add(o * 2 + new Vector2Int(cx, cz)))
                        {
                            pvCorners.Add(new Vector2(o.x + cx * cr, o.y + cz * cr));
                            pvDashes.Add(new List<GameObject>());
                        }
                if (lifting && ghostAt.ContainsKey(o))
                {
                    Box("Glow", root, ok ? glowOkMat : glowBadMat, at + Vector3.up * -0.1f, new Vector3(1f, 0.2f, 1f));
                    continue;
                }
                if (!outline)
                {
                    var slab = FlatQuad("Slab", root, plate, 0.96f);
                    slab.transform.localPosition = at;
                }
                var frame = FlatQuad("Frame", root, slabEdgeMat, 1.0f);
                frame.transform.localPosition = at + Vector3.up * 0.004f;
                if (icon)   // every cell of the pattern carries the tool icon, like the original
                {
                    var iconGo = new GameObject("Icon");
                    iconGo.transform.SetParent(root, false);
                    iconGo.transform.localPosition = at + Vector3.up * 0.01f;
                    float yaw = arrowDir >= 0 ? arrowDir * 90f : CameraYaw;
                    if (arrowDir < 0) billboards.Add(iconGo.transform);
                    iconGo.transform.localRotation = Quaternion.Euler(90f, yaw, 0f);
                    var sr = iconGo.AddComponent<SpriteRenderer>();
                    sr.sharedMaterial = iconMat;
                    sr.sprite = icon;
                    sr.color = Color.white;
                    float units = icon.rect.width / icon.pixelsPerUnit;
                    iconGo.transform.localScale = Vector3.one * (0.62f / Mathf.Max(0.01f, units));
                }
            }
            TickCardPreview();
        }

        static Material dissolveMat;

        /// <summary>
        /// The original's "appear" (video 1:01.7): the piece builds up out of glowing white patches until it is a white
        /// block, then the white breaks up in patches and shows the piece's own colours. A noise-dissolve shell
        /// (RoadPuzzle/Dissolve) drawn on the piece's own meshes.
        /// </summary>
        IEnumerator Materialize(Transform piece)
        {
            if (!piece) yield break;
            if (!dissolveMat)
            {
                var sh = Shader.Find("RoadPuzzle/Dissolve");
                if (!sh) yield break;
                dissolveMat = new Material(sh);
            }
            var rends = new List<Renderer>();
            foreach (var r in piece.GetComponentsInChildren<Renderer>()) if (r.enabled) rends.Add(r);
            var m = new Material(dissolveMat);
            var shells = new List<GameObject>();
            foreach (var r in rends)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                var go = new GameObject("Materialize", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(r.transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var mr = go.GetComponent<MeshRenderer>();
                var mats = new Material[mf.sharedMesh.subMeshCount];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                shells.Add(go);
            }
            // build up: only white patches, growing into the whole piece
            foreach (var r in rends) if (r) r.enabled = false;
            var baseScale = piece.localScale;
            const float buildT = 0.2f, revealT = 0.32f;
            for (float t = 0f; t < buildT && piece;)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / buildT);
                m.SetVector("_Origin", piece.position);
                m.SetFloat("_Cut", 1f - k * k);   // a few patches first, then they grow and join
                piece.localScale = baseScale * Mathf.Lerp(0.94f, 1f, k);
                yield return null;
            }
            // the piece shows through as the white breaks up
            foreach (var r in rends) if (r) r.enabled = true;
            if (piece) piece.localScale = baseScale;
            for (float t = 0f; t < revealT && piece;)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / revealT);
                m.SetVector("_Origin", piece.position);
                m.SetFloat("_Cut", 0.12f + 0.9f * Mathf.Pow(k, 0.8f));   // breaks up at once, the last bits linger
                yield return null;
            }
            foreach (var go in shells) if (go) Destroy(go);
            Destroy(m);
            foreach (var r in rends) if (r) r.enabled = true;
        }

        /// <summary>Real blocks for a set of tiles (cell → tile), floating rise above the board's base: the island's ground
        /// block plus each tile's road piece / decoration. No colliders.</summary>
        GameObject PieceGhost(List<KeyValuePair<Vector2Int, Cell>> tiles, float rise)
        {
            var root = new GameObject("CardGhost");
            root.transform.SetParent(transform, false);
            var hs = new Dictionary<Vector2Int, int>();
            var dips = new Dictionary<Vector2Int, float>();
            foreach (var kv in tiles)
            {
                if (kv.Value.IsEmpty) continue;
                hs[kv.Key] = Mathf.Max(0, kv.Value.height);
                dips[kv.Key] = RoadDip(kv.Value);
            }
            // the block's foot (TerrainBuilder.Bottom = 0) sits at rise
            root.transform.localPosition = Vector3.up * rise;
            var block = new GameObject("Block", typeof(MeshFilter), typeof(MeshRenderer));
            block.transform.SetParent(root.transform, false);
            block.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
            block.GetComponent<MeshFilter>().sharedMesh = BuildTerrain(q => hs.TryGetValue(q, out var h) ? h : -1, new List<Vector2Int>(hs.Keys), Vector3.zero,
                softDip: q => dips.TryGetValue(q, out var d) ? d : 0f);   // its own sunken road (not the island's cell there)
            foreach (var kv in tiles)
            {
                if (kv.Value.IsEmpty || kv.Value.IsWater) continue;
                GameObject v;
                try { v = CreateCellView(kv.Key, kv.Value); }
                catch (System.Exception) { continue; }
                if (!v) continue;
                v.transform.SetParent(root.transform, false);
                v.transform.localPosition = CellPos(kv.Key);
                foreach (var c in v.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
                var cr = v.GetComponent<CellRef>();
                if (cr) DestroyImmediate(cr);
            }
            return root;
        }

        // ------------------------------------------------------------ card thumbnails (Insert cards show their piece)
        readonly Dictionary<string, RenderTexture> thumbs = new Dictionary<string, RenderTexture>();

        /// <summary>The road piece of an Insert card rendered as a little 3D block, like the original's card art.</summary>
        public Texture PieceThumb(Card card, int size = 192)
        {
            if (card == null || card.piece == null || !terrainMat) return null;
            var mainCam = Camera.main;
            var viewRot = mainCam ? Quaternion.Inverse(transform.rotation) * mainCam.transform.rotation : Quaternion.Euler(48f, -40f, 0f);
            var sb = new System.Text.StringBuilder(theme ? theme.name : "-");
            sb.Append('@').Append(Mathf.RoundToInt(viewRot.eulerAngles.y)).Append(',').Append(Mathf.RoundToInt(viewRot.eulerAngles.x));
            for (int i = 0; i < card.shape.Length; i++) sb.Append('|').Append(card.shape[i]).Append(card.piece[i].Mask).Append(card.piece[i].height).Append(card.piece[i].isRamp ? (int)card.piece[i].rampUp : 9);
            string key = sb.ToString();
            if (thumbs.TryGetValue(key, out var have) && have) return have;

            var tiles = new List<KeyValuePair<Vector2Int, Cell>>();
            for (int i = 0; i < card.shape.Length; i++)
            {
                var c = card.piece[i];
                if (c.height <= 0) c.height = 1;
                c.decorSeed |= Cell.BareBit;
                tiles.Add(new KeyValuePair<Vector2Int, Cell>(card.shape[i], c));
            }
            var g = PieceGhost(tiles, 0f);
            g.transform.SetParent(null, false);
            g.transform.position = new Vector3(5000f, 0f, 5000f);
            g.transform.rotation = Quaternion.identity;
            g.transform.localScale = Vector3.one;

            var bounds = new Bounds(g.transform.position, Vector3.zero);
            foreach (var r in g.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);

            var camGo = new GameObject("ThumbCam");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.transform.rotation = viewRot;   // seen exactly like the island (g has no rotation)
            cam.transform.position = bounds.center - cam.transform.forward * 30f;
            cam.nearClipPlane = 1f; cam.farClipPlane = 60f;
            // fit the block's corners into the picture
            float half = 0.1f;
            var e = bounds.extents;
            for (int k = 0; k < 8; k++)
            {
                var corner = bounds.center + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z);
                var lp = cam.transform.InverseTransformPoint(corner);
                half = Mathf.Max(half, Mathf.Abs(lp.x), Mathf.Abs(lp.y));
            }
            cam.orthographicSize = half * 1.08f;
            var rt = new RenderTexture(size, size, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "Thumb" };
            var fog = RenderSettings.fog;
            RenderSettings.fog = false;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            RenderSettings.fog = fog;
            DestroyImmediate(camGo);
            DestroyImmediate(g);
            thumbs[key] = rt;
            return rt;
        }

        // ------------------------------------------------------------ the picked area of a two-step card
        readonly List<Vector2Int> liftedArea = new List<Vector2Int>();
        readonly List<GameObject> pickPlates = new List<GameObject>();
        Coroutine liftAnim;
        const float AreaLift = 0.7f;

        /// <summary>Hand / Swap: the blocks come up out of the island. Copy: they stay and get a plate.</summary>
        public void LiftArea(List<Vector2Int> cells, bool copy)
        {
            DropArea();
            EnsurePreviewMats();
            foreach (var p in cells)
            {
                if (!board.InBounds(p)) continue;
                var plate = TargetTile("PickPlate", p, null, float.NaN, null, previewEdgeMat, 0.5f);
                pickPlates.Add(plate);
                if (copy || board[p].IsEmpty) continue;
                Detach(p);
                holes.Add(p);
                liftedArea.Add(p);
            }
            if (liftedArea.Count > 0)
            {
                RebuildTerrain();
                liftAnim = StartCoroutine(RaiseArea());
            }
        }

        IEnumerator RaiseArea()
        {
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.22f);
                float e = 1f - (1f - k) * (1f - k);
                foreach (var p in liftedArea) { var v = views[p.x, p.y]; if (v) v.transform.localPosition = CellPos(p) + Vector3.up * AreaLift * e; }
                yield return null;
            }
            liftAnim = null;
        }

        /// <summary>Put the picked area back (cancel), or with keepPose leave it up for the card's animation.</summary>
        public void DropArea(bool keepPose = false)
        {
            if (liftAnim != null) { StopCoroutine(liftAnim); liftAnim = null; }
            foreach (var g in pickPlates) if (g) Destroy(g);
            pickPlates.Clear();
            if (liftedArea.Count == 0) return;
            if (!keepPose && views != null)
            {
                foreach (var p in liftedArea) { var v = views[p.x, p.y]; if (v) v.transform.localPosition = CellPos(p); }
                RebuildAll();
            }
            liftedArea.Clear();
        }

        // ------------------------------------------------------------ card animations
        public IEnumerator AnimateCard(ToolType tool, Board.CardResult res, Dir dir)
        {
            EnsureFxMats();
            switch (tool)
            {
                case ToolType.Insert: yield return DropIn(res.cells, 0f); break;
                case ToolType.Copy:
                    foreach (var p in res.cells) EmitFx(CellPos(p) + Vector3.up * (TopY(shown[p]) + 0.2f), Vector3.zero, new Color(0.55f, 1f, 0.92f), 6, 0.16f, 0.8f, 0.4f, 0.6f, 0.25f);
                    yield return DropIn(res.targets, 0f);
                    break;
                case ToolType.Destroy: yield return Blast(res.cells); break;
                case ToolType.Push:
                case ToolType.Swap: yield return Carry(res.cells, res.targets, tool == ToolType.Swap); break;
                case ToolType.Rotate: yield return TurnArea(res.cells, res.targets); break;
                case ToolType.Slide: yield return SlideRows(res.moves, dir); break;
                case ToolType.Raise:
                case ToolType.Lower: yield return ShiftHeights(res.cells); break;
                default: RebuildAll(); break;
            }
        }

        /// <summary>New tiles fall in from above, one after the other, and land with a thump.</summary>
        IEnumerator DropIn(List<Vector2Int> cells, float delay)
        {
            // where the floating preview was when the finger let go: the new blocks start exactly there
            Vector3? from = null; Vector2Int anchor = cells.Count > 0 ? cells[0] : Vector2Int.zero;
            if (slamPlate) { from = slamPlate.transform.localPosition; Destroy(slamPlate); slamPlate = null; }
            RebuildAll();
            var list = new List<Vector2Int>();
            foreach (var p in cells) if (board.InBounds(p) && views[p.x, p.y]) list.Add(p);
            // the island opens where they land (each block brings its own column)
            foreach (var p in list)
            {
                Detach(p); holes.Add(p);
                views[p.x, p.y].transform.localPosition = from.HasValue ? from.Value + (CellPos(p) - CellPos(anchor)) : CellPos(p) + Vector3.up * 30f;
            }
            RebuildTerrain();
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                Vector3 start = from.HasValue ? from.Value + (CellPos(p) - CellPos(anchor)) : CellPos(p) + Vector3.up * 2.2f;
                StartCoroutine(FallInto(p, from.HasValue ? delay : delay + i * 0.07f, start));
            }
            yield return new WaitForSeconds(delay + (from.HasValue ? 0f : list.Count * 0.07f) + 0.3f);
        }

        IEnumerator FallInto(Vector2Int p, float delay, Vector3 start)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            var v = views[p.x, p.y];
            if (!v) yield break;
            var end = CellPos(p);
            // falls under gravity: starts slow, lands fast
            float dur = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0.05f, start.y - end.y)) * 0.17f, 0.16f, 0.3f);
            for (float k = 0f; k < 1f && v;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / dur);
                var xz = Vector3.Lerp(start, end, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, k * 1.6f)));   // settles over its cell early
                v.transform.localPosition = new Vector3(xz.x, Mathf.Lerp(start.y, end.y, k * k), xz.z);
                yield return null;
            }
            if (!v) yield break;
            v.transform.localPosition = end;
            MergeBackCell(p);
            LandDust(p);
            StartCoroutine(LandSquash(v.transform));
        }

        void MergeBackCell(Vector2Int p)
        {
            var v = views[p.x, p.y];
            if (v) { var block = v.transform.Find("Block"); if (block) Destroy(block.gameObject); }
            detached.Remove(p);
            holes.Remove(p);
            RebuildTerrain();
        }

        /// <summary>Bomb: the tiles' decor is flung off, the blocks burst into chunks, the island jolts, holes stay.</summary>
        IEnumerator Blast(List<Vector2Int> cells)
        {
            var center = Vector3.zero;
            foreach (var p in cells) center += CellPos(p);
            center /= Mathf.Max(1, cells.Count);
            if (slamPlate && cells.Count > 0)
            {
                float surf = 0f;
                foreach (var p in cells) surf = Mathf.Max(surf, TopY(shown[p]));
                yield return SlamPlate(CellPos(cells[0]), surf);
            }
            SpawnPoof(center + Vector3.up * 0.6f, new Color(1f, 0.98f, 0.92f), 1.1f + 0.25f * cells.Count);
            StartCoroutine(ShakeIsland(0.22f, 0.06f));
            foreach (var p in cells)
            {
                var old = shown[p];
                var top = CellPos(p) + Vector3.up * TopY(old);
                var v = views[p.x, p.y];
                if (v) { BurstDecor(v.transform, top); v.SetActive(false); }
                if (old.height > 0) SpawnShards(CellPos(p), old);
                shown[p] = board[p];
                detached.Remove(p);
                EmitFx(top + Vector3.up * 0.2f, Vector3.zero, new Color(0.85f, 0.82f, 0.78f), 10, 0.36f, 1.4f, 0.7f, 1.1f, 0.3f);
            }
            RebuildTerrain();
            yield return new WaitForSeconds(0.4f);
            RebuildAll();
        }

        /// <summary>Hand / Swap: whole blocks fly in an arc to their new cells (swap: both ways at once).</summary>
        IEnumerator Carry(List<Vector2Int> from, List<Vector2Int> to, bool both)
        {
            var movers = new List<(Transform t, Vector3 a, Vector3 b)>();
            for (int i = 0; i < from.Count; i++)
            {
                var p = from[i];
                if (!board.InBounds(p)) continue;
                var v = views[p.x, p.y];
                if (!v || shown[p].IsEmpty) continue;
                Detach(p); holes.Add(p);
                movers.Add((v.transform, v.transform.localPosition, CellPos(to[i])));
            }
            if (both)
                for (int i = 0; i < to.Count; i++)
                {
                    var q = to[i];
                    if (!board.InBounds(q)) continue;
                    var v = views[q.x, q.y];
                    if (!v || shown[q].IsEmpty) continue;
                    Detach(q); holes.Add(q);
                    movers.Add((v.transform, v.transform.localPosition, CellPos(from[i])));
                }
            else
                foreach (var q in to) if (board.InBounds(q)) { var v = views[q.x, q.y]; if (v) v.SetActive(false); holes.Add(q); }
            RebuildTerrain();
            const float arc = 1.6f;
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.5f);
                float e = k * k * (3f - 2f * k);
                foreach (var m in movers)
                    if (m.t) m.t.localPosition = Vector3.Lerp(m.a, m.b, e) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * arc * (1f - 0.4f * k));
                yield return null;
            }
            foreach (var m in movers) if (m.t) m.t.localPosition = m.b;
            RebuildAll();
            foreach (var q in to) if (board.InBounds(q)) { LandDust(q); SquashCell(q); }
            if (both) foreach (var p in from) if (board.InBounds(p) && !board[p].IsEmpty) SquashCell(p);
            yield return new WaitForSeconds(0.2f);
        }

        /// <summary>Rotate: the area lifts a little, turns a quarter turn around its middle as one piece, and settles.</summary>
        /// <summary>
        /// Rotate: the area lifts, turns a quarter turn and drops back. A pattern that maps onto itself (a square)
        /// turns as one block around its middle; any other pattern (a line, 2 tiles...) turns every tile on its own
        /// spot, like the original and like Board.RotateArea.
        /// </summary>
        IEnumerator TurnArea(List<Vector2Int> cells, List<Vector2Int> targets)
        {
            bool inPlace = targets != null && targets.Count == cells.Count;
            for (int i = 0; inPlace && i < cells.Count; i++) if (cells[i] != targets[i]) inPlace = false;
            inPlace &= cells.Count > 1;

            // one pivot for the whole area, or one per tile (each turns where it is)
            var pivots = new List<(Transform t, Vector3 c)>();
            var moved = new List<Transform>();
            Transform MakePivot(Vector3 at)
            {
                var pv = new GameObject("TurnPivot").transform;
                pv.SetParent(transform, false);
                pv.localPosition = at;
                pivots.Add((pv, at));
                return pv;
            }
            Transform shared = null;
            if (!inPlace)
            {
                var c = Vector3.zero;
                foreach (var p in cells) c += CellPos(p);
                shared = MakePivot(c / Mathf.Max(1, cells.Count));
            }
            foreach (var p in cells)
            {
                var v = views[p.x, p.y];
                if (!v || shown[p].IsEmpty) { holes.Add(p); continue; }
                Detach(p); holes.Add(p);
                v.transform.SetParent(shared ? shared : MakePivot(CellPos(p)), true);
                moved.Add(v.transform);
            }
            RebuildTerrain();
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.18f);
                foreach (var pv in pivots) pv.t.localPosition = pv.c + Vector3.up * 0.8f * (1f - (1f - k) * (1f - k));
                yield return null;
            }
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.34f);
                float kk = k * k * (3f - 2f * k);
                foreach (var pv in pivots) pv.t.localRotation = Quaternion.Euler(0f, 90f * EaseOutBack(kk), 0f);
                yield return null;
            }
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.16f);
                foreach (var pv in pivots) pv.t.localPosition = pv.c + Vector3.up * 0.8f * (1f - k * k);
                yield return null;
            }
            foreach (var t in moved) if (t) t.SetParent(transform, true);
            foreach (var pv in pivots) Destroy(pv.t.gameObject);
            RebuildAll();
            foreach (var p in cells) if (!board[p].IsEmpty) { LandDust(p); SquashCell(p); }
            yield return new WaitForSeconds(0.15f);
        }

        /// <summary>Push: the rows slide one cell; a tile pushed past the edge tips over and falls.</summary>
        IEnumerator SlideRows(List<Board.Move> moves, Dir dir)
        {
            var movers = new List<(Transform t, Vector3 a, Vector3 b, bool off)>();
            foreach (var m in moves)
            {
                if (!board.InBounds(m.from)) continue;
                var v = views[m.from.x, m.from.y];
                if (!v || shown[m.from].IsEmpty) continue;
                Detach(m.from); holes.Add(m.from);
                movers.Add((v.transform, v.transform.localPosition, CellPos(m.to), m.fellOff));
            }
            RebuildTerrain();
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.32f);
                float e = 1f - Mathf.Pow(1f - k, 3f);
                foreach (var m in movers) if (m.t) m.t.localPosition = Vector3.LerpUnclamped(m.a, m.b, e) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.12f;
                yield return null;
            }
            // pushed off the edge: falls away
            var fallers = new List<Transform>();
            foreach (var m in movers) if (m.off && m.t) { m.t.SetParent(transform, true); fallers.Add(m.t); }
            foreach (var f in fallers) StartCoroutine(FallAway(f, DirUtil.World(dir)));
            // detach the fallers from the views table so RebuildAll doesn't destroy them mid-fall
            for (int x = 0; x < board.W; x++)
                for (int y = 0; y < board.H; y++)
                    if (views[x, y] && fallers.Contains(views[x, y].transform)) views[x, y] = null;
            RebuildAll();
            foreach (var m in moves) if (!m.fellOff && board.InBounds(m.to)) SquashCell(m.to);
            yield return new WaitForSeconds(0.15f);
        }

        IEnumerator FallAway(Transform t, Vector3 dir)
        {
            var p0 = t.localPosition;
            for (float k = 0f; k < 1f && t;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.7f);
                t.localPosition = p0 + dir * 0.6f * k + Vector3.down * 9f * k * k;
                t.localRotation = Quaternion.AngleAxis(110f * k, Vector3.Cross(Vector3.up, dir));
                yield return null;
            }
            if (t) Destroy(t.gameObject);
        }

        /// <summary>Raise / Lower: each column grows or sinks with a little bounce.</summary>
        IEnumerator ShiftHeights(List<Vector2Int> cells)
        {
            int running = 0;
            foreach (var p in cells)
            {
                float oldTop = TopY(shown[p]);
                if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
                shown[p] = board[p];
                views[p.x, p.y] = CreateCell(p);
                SpawnRing(CellPos(p) + Vector3.up * (Mathf.Min(oldTop, TopY(board[p])) + 0.03f), new Color(1f, 1f, 1f, 0.6f), 1.8f, 0.35f);
                running++;
                StartCoroutine(RunThen(AnimateColumn(p, oldTop, board[p].height, 0.32f, true, views[p.x, p.y]), () => running--));
            }
            while (running > 0) yield return null;
            RebuildAll();
            foreach (var p in cells) LandDust(p);
        }

        IEnumerator RunThen(IEnumerator e, System.Action done)
        {
            yield return e;
            done();
        }
    }
}
