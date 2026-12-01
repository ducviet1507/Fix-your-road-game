using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Route previews, one per vehicle: a thin line floating over the middle of the road (with its shadow cast on the
    /// road), as far as that vehicle can drive. Changes are tweened: the line pulls back to where the old and new
    /// routes agree, then grows along the new road.
    /// </summary>
    public partial class BoardView
    {
        class RouteViz
        {
            public LineRenderer line, shadow;
            public List<Vector3> pts, drawn;
            public List<Vector2Int> cells;
            public float shown;
            public Coroutine anim;
            /// <summary>Extra line/shadow pairs for the parts after a tunnel hop (the hop itself is not drawn).</summary>
            public readonly List<LineRenderer> extraLines = new List<LineRenderer>(), extraShadows = new List<LineRenderer>();
        }

        /// <summary>Consecutive route points further apart than this are a tunnel hop: a gap in the line.</summary>
        const float HopGap = 0.9f;

        static float SegLen(Vector3 a, Vector3 b) { float d = Vector3.Distance(a, b); return d > HopGap ? 0f : d; }

        static void HideExtras(RouteViz r)
        {
            foreach (var l in r.extraLines) if (l) l.enabled = false;
            foreach (var l in r.extraShadows) if (l) l.enabled = false;
        }

        static void SetLinePoints(LineRenderer lr, List<Vector3> pts, int from, int to, Transform board, Vector3 offset)
        {
            var t = lr.transform;
            lr.positionCount = to - from;
            for (int i = from; i < to; i++) lr.SetPosition(i - from, t.InverseTransformPoint(board.TransformPoint(pts[i] + offset)));
            lr.enabled = to - from >= 2;
        }

        readonly List<RouteViz> routes = new List<RouteViz>();
        /// <summary>How high the route line floats above the road.</summary>
        const float RouteHover = 0.13f;
        int vehicleCount = 1;

        public void SetVehicleCount(int n) { vehicleCount = Mathf.Max(1, n); RecolorRoutes(); }

        /// <summary>Each vehicle's colour: its finish flag and (with several vehicles) its route line.</summary>
        public static Color VehicleColor(int v)
        {
            switch (v)
            {
                case 0: return new Color32(238, 72, 72, 255);    // red
                case 1: return new Color32(64, 170, 255, 255);   // blue
                case 2: return new Color32(255, 198, 40, 255);   // yellow
                default: return new Color32(120, 214, 80, 255);  // green
            }
        }

        Color RouteColor(int v) => vehicleCount > 1 ? Color.Lerp(VehicleColor(v), Color.white, 0.2f) : new Color(1f, 1f, 1f, 0.9f);

        void RecolorRoutes()
        {
            for (int v = 0; v < routes.Count; v++)
                if (routes[v].line) routes[v].line.sharedMaterial.color = RouteColor(v);
        }

        RouteViz Route(int v)
        {
            while (routes.Count <= v) routes.Add(new RouteViz());
            var r = routes[v];
            if (r.line) return r;
            var go = new GameObject("RouteLine" + (v > 0 ? v.ToString() : ""));
            go.transform.SetParent(transform, false);
            r.line = go.AddComponent<LineRenderer>();
            r.line.useWorldSpace = false;
            var sh = Shader.Find("RoadPuzzle/Overlay"); if (!sh) sh = Shader.Find("Sprites/Default");
            r.line.sharedMaterial = new Material(sh) { color = RouteColor(v) };
            // the route belongs to the world, not the UI: anything in front of it (a bridge deck, trees) hides it
            if (r.line.sharedMaterial.HasProperty("_HiddenAlpha")) r.line.sharedMaterial.SetFloat("_HiddenAlpha", 0f);
            r.line.widthMultiplier = 0.055f;
            r.line.numCornerVertices = 4; r.line.numCapVertices = 4;
            r.line.alignment = LineAlignment.TransformZ;
            r.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.line.receiveShadows = false;
            r.line.sortingOrder = 10 + v;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // lie flat
            r.line.enabled = false;

            var sg = new GameObject("RouteShadow" + (v > 0 ? v.ToString() : ""));
            sg.transform.SetParent(transform, false);
            r.shadow = sg.AddComponent<LineRenderer>();
            r.shadow.useWorldSpace = false;
            r.shadow.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.18f, 0.1f, 0.04f, 0.28f) };
            r.shadow.widthMultiplier = 0.06f;
            r.shadow.numCornerVertices = 4; r.shadow.numCapVertices = 4;
            r.shadow.alignment = LineAlignment.TransformZ;
            r.shadow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.shadow.receiveShadows = false;
            sg.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            r.shadow.enabled = false;
            return r;
        }

        static float PolyLength(List<Vector3> pts)
        {
            float l = 0f;
            for (int i = 1; i < pts.Count; i++) l += SegLen(pts[i - 1], pts[i]);
            return l;
        }

        /// <summary>Places a floating line and its sun-cast shadow (re-run every frame so the shadow follows when the map turns).</summary>
        void ApplyRoute(RouteViz r)
        {
            if (!r.line || r.drawn == null || r.drawn.Count < 2) { if (r.shadow) r.shadow.enabled = false; HideExtras(r); return; }
            // split at tunnel hops
            var runs = new List<int> { 0 };
            for (int i = 1; i < r.drawn.Count; i++) if (Vector3.Distance(r.drawn[i - 1], r.drawn[i]) > HopGap) runs.Add(i);
            runs.Add(r.drawn.Count);
            var sun = RenderSettings.sun;
            if (!sun) foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            Vector3 dir = sun ? transform.InverseTransformDirection(sun.transform.forward) : new Vector3(0.3f, -1f, 0.2f);
            if (dir.y > -0.2f) dir.y = -0.2f;
            var shift = new Vector3(dir.x, 0f, dir.z) * (RouteHover / -dir.y) + Vector3.up * 0.006f;
            for (int s = 0; s + 1 < runs.Count; s++)
            {
                LineRenderer ln, sh;
                if (s == 0) { ln = r.line; sh = r.shadow; }
                else
                {
                    while (r.extraLines.Count < s)
                    {
                        r.extraLines.Add(Instantiate(r.line.gameObject, transform).GetComponent<LineRenderer>());
                        r.extraShadows.Add(r.shadow ? Instantiate(r.shadow.gameObject, transform).GetComponent<LineRenderer>() : null);
                    }
                    ln = r.extraLines[s - 1]; sh = r.extraShadows[s - 1];
                }
                SetLinePoints(ln, r.drawn, runs[s], runs[s + 1], transform, Vector3.up * RouteHover);
                if (sh) SetLinePoints(sh, r.drawn, runs[s], runs[s + 1], transform, shift);
            }
            for (int s = runs.Count - 2; s < r.extraLines.Count; s++)
            {
                if (r.extraLines[s]) r.extraLines[s].enabled = false;
                if (r.extraShadows[s]) r.extraShadows[s].enabled = false;
            }
        }

        void UpdateRoutes()
        {
            foreach (var r in routes)
                if (r.line && r.drawn != null && r.pts != null) ApplyRoute(r);
        }

        /// <summary>Draws the first 'length' units of a route polyline.</summary>
        void SetRouteLength(RouteViz r, float length)
        {
            r.shown = length;
            if (!r.line || r.pts == null || r.pts.Count < 2 || length <= 0.001f)
            {
                if (r.line) r.line.enabled = false;
                if (r.shadow) r.shadow.enabled = false;
                HideExtras(r);
                r.drawn = null;
                return;
            }
            var outPts = new List<Vector3> { r.pts[0] };
            float acc = 0f;
            for (int i = 1; i < r.pts.Count; i++)
            {
                float seg = SegLen(r.pts[i - 1], r.pts[i]);
                if (seg <= 0f) { if (acc >= length) break; outPts.Add(r.pts[i]); continue; }
                if (acc + seg >= length) { outPts.Add(Vector3.Lerp(r.pts[i - 1], r.pts[i], (length - acc) / Mathf.Max(0.0001f, seg))); break; }
                acc += seg;
                outPts.Add(r.pts[i]);
            }
            r.drawn = outPts;
            r.line.enabled = true;
            ApplyRoute(r);
        }

        public void ShowRoute(List<Vector2Int> path) => ShowRoute(0, path);

        public void ShowRoute(int v, List<Vector2Int> path)
        {
            var r = Route(v);
            if (r.anim != null) { StopCoroutine(r.anim); r.anim = null; }
            r.anim = StartCoroutine(TweenRoute(r, path));
        }

        IEnumerator TweenRoute(RouteViz r, List<Vector2Int> path)
        {
            bool ok = path != null && path.Count >= 2;
            int common = 0;
            if (ok && r.cells != null)
                while (common < path.Count && common < r.cells.Count && path[common] == r.cells[common]) common++;
            if (ok && r.cells != null && common == path.Count && common == r.cells.Count && r.line && r.line.enabled) { r.anim = null; yield break; }
            float keep = 0f;
            if (common >= 2 && r.pts != null) keep = PolyLength(RoutePoints(path.GetRange(0, common))) - 0.5f;
            keep = Mathf.Max(0f, keep);
            // 1. pull back
            while (r.shown > keep + 0.001f)
            {
                SetRouteLength(r, Mathf.MoveTowards(r.shown, keep, Time.deltaTime * 9f));
                yield return null;
            }
            if (!ok) { r.cells = null; r.pts = null; SetRouteLength(r, 0f); r.anim = null; yield break; }
            // 2. grow along the new road
            r.cells = new List<Vector2Int>(path);
            r.pts = RoutePoints(path);
            float total = PolyLength(r.pts);
            SetRouteLength(r, r.shown);
            while (r.shown < total - 0.001f)
            {
                SetRouteLength(r, Mathf.MoveTowards(r.shown, total, Time.deltaTime * 6f));
                yield return null;
            }
            SetRouteLength(r, total);
            r.anim = null;
        }

        public bool RouteAnimating
        {
            get { foreach (var r in routes) if (r.anim != null) return true; return false; }
        }

        public void HideRoute()
        {
            foreach (var r in routes)
            {
                if (r.anim != null) { StopCoroutine(r.anim); r.anim = null; }
                r.cells = null; r.pts = null; r.shown = 0f;
                if (r.line) r.line.enabled = false;
                if (r.shadow) r.shadow.enabled = false;
                HideExtras(r);
            }
        }

        /// <summary>Hides the routes of vehicles v and above (a level with fewer vehicles).</summary>
        public void HideRoutesFrom(int v)
        {
            for (int i = v; i < routes.Count; i++)
            {
                var r = routes[i];
                if (r.anim != null) { StopCoroutine(r.anim); r.anim = null; }
                r.cells = null; r.pts = null; r.shown = 0f;
                if (r.line) r.line.enabled = false;
                if (r.shadow) r.shadow.enabled = false;
                HideExtras(r);
            }
        }

        // ------------------------------------------------------------ crossings
        static Material zebraMat;

        /// <summary>Zebra stripes on the four approaches of a crossing: two roads cross here, nobody turns.</summary>
        void CrossingStripes(Transform parent, float y)
        {
            if (!zebraMat) zebraMat = new Material(Shader.Find("Standard")) { color = new Color(0.97f, 0.97f, 0.97f) };
            zebraMat.SetFloat("_Glossiness", 0.1f);
            var root = new GameObject("road-zebra").transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(0f, y, 0f);
            for (int d = 0; d < 4; d++)
            {
                var along = DirUtil.World((Dir)d);
                var across = new Vector3(-along.z, 0f, along.x);
                for (int i = -2; i <= 2; i++)
                {
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Destroy(q.GetComponent<Collider>());
                    q.transform.SetParent(root, false);
                    q.transform.localPosition = along * 0.36f + across * (i * 0.075f);
                    q.transform.localRotation = Quaternion.LookRotation(Vector3.down, along);
                    q.transform.localScale = new Vector3(0.038f, 0.13f, 1f);
                    var mr = q.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = zebraMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }
    }
}
