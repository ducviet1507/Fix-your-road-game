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
            transform.localScale = new Vector3(s0.x * k, s0.y * k, s0.z);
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

        GameObject AddReticle(Transform parent, bool valid)
        {
            var r = FlatQuad("Reticle", parent, valid ? reticleMat : reticleBadMat, 1.04f);
            r.transform.localPosition = Vector3.up * 0.012f;
            r.AddComponent<ReticlePulse>();
            return r;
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
            var ret = AddReticle(aimGo.transform, valid);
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
            AddReticle(armedGo.transform, true);
            var line = DashedLine(Vector3.zero, 0.01f, ArmedHeight - 0.02f, armedGo.transform.GetChild(0), -0.03f, true);
            line.transform.SetParent(armedGo.transform, false);
            line.transform.localPosition = Vector3.zero;
        }
    }
}
