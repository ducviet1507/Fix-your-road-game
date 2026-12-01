using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Slow spin and bob for a collectible star.</summary>
    public class StarSpin : MonoBehaviour
    {
        float seed, baseY;
        void Start() { seed = Random.value * 10f; baseY = transform.localPosition.y; }
        void Update()
        {
            transform.localRotation = Quaternion.Euler(0f, (Time.time + seed) * 90f, 0f);
            var p = transform.localPosition; p.y = baseY + Mathf.Sin((Time.time + seed) * 2.4f) * 0.04f; transform.localPosition = p;
        }
    }

    /// <summary>Gentle bob for small floating markers (link gems).</summary>
    public class MarkerBob : MonoBehaviour
    {
        float seed, baseY;
        void Start() { seed = Random.value * 10f; baseY = transform.localPosition.y; }
        void Update()
        {
            var p = transform.localPosition; p.y = baseY + Mathf.Sin((Time.time + seed) * 2f) * 0.025f; transform.localPosition = p;
            transform.Rotate(0f, 60f * Time.deltaTime, 0f, Space.World);
        }
    }

    /// <summary>
    /// Map mechanics on the board: coloured gates, one-way arrows, linked / seesaw tiles, overpasses, tunnels,
    /// ice, animals blocking the road and stars to collect. Visuals only; the rules live in Board.
    /// </summary>
    public partial class BoardView
    {
        static readonly Color[] GroupColors =
        {
            new Color32(170, 96, 240, 255),   // purple
            new Color32(40, 200, 200, 255),   // teal
            new Color32(255, 140, 40, 255),   // orange
            new Color32(240, 80, 160, 255),   // pink
        };
        static Color GroupColor(int id) => GroupColors[Mathf.Abs(id - 1) % GroupColors.Length];

        readonly Dictionary<Color, Material> mechMats = new Dictionary<Color, Material>();
        Material MechMat(Color c, float gloss = 0.25f)
        {
            if (!mechMats.TryGetValue(c, out var m) || !m)
            {
                m = new Material(Shader.Find("Standard")) { color = c };
                m.SetFloat("_Glossiness", gloss);
                m.enableInstancing = true;
                mechMats[c] = m;
            }
            return m;
        }

        GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Color col, Quaternion? rot = null)
        {
            var g = Prim(PrimitiveType.Cube, parent, pos, size, MechMat(col), rot);
            g.name = name;
            return g;
        }

        /// <summary>Road mask actually drawn on the ground (an overpass shows only its lower road there).</summary>
        static int GroundMask(Cell c) => c.overpass == 1 ? 10 : c.overpass == 2 ? 5 : c.roadMask;

        /// <summary>Road surface height for decals on this tile.</summary>
        float DecalY(Cell c, float top) => top - RoadDip(c) + (dirtRoad || trail ? 0.008f : 0.014f);

        void MechanicDecor(Transform root, Vector2Int p, Cell c, float top)
        {
            if (c.IsWater) return;
            if (c.ice) IceTile(root, top);
            if (c.overpass != 0) Overpass(root, c, top);
            if (c.oneWay != 0 && c.HasRoad) OneWayArrows(root, c, top);
            if (c.gate != 0 && c.HasRoad) Gate(root, c, top);
            if (c.tunnel != 0) TunnelMouth(root, c, top);
            if (c.link != 0) LinkGem(root, c, top);
            if (c.seesaw != 0) SeesawSign(root, c, top);
            if (c.blocker) Blocker(root, c, top);
            if (c.star) Star(root, c, top);
        }

        // ---- ice: a frosted sheet over the tile, a few crystals at the corners
        void IceTile(Transform root, float top)
        {
            var sheet = Box(root, "Ice", new Vector3(0f, top + 0.006f, 0f), new Vector3(0.98f, 0.012f, 0.98f), new Color(0.78f, 0.93f, 1f));
            sheet.GetComponent<Renderer>().sharedMaterial = MechMat(new Color(0.78f, 0.93f, 1f), 0.9f);
            var rnd = new System.Random(root.GetInstanceID());
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -0.4f : 0.4f, sz = (i & 2) == 0 ? -0.4f : 0.4f;
                var cr = Box(root, "IceCrystal", new Vector3(sx, top + 0.05f, sz), new Vector3(0.05f, 0.12f, 0.05f), new Color(0.85f, 0.97f, 1f),
                    Quaternion.Euler((float)rnd.NextDouble() * 30f - 15f, (float)rnd.NextDouble() * 90f, (float)rnd.NextDouble() * 30f - 15f));
                cr.GetComponent<Renderer>().sharedMaterial = MechMat(new Color(0.85f, 0.97f, 1f), 0.95f);
            }
        }

        // ---- overpass: a bridge deck one level up, on pillars clear of the road below
        void Overpass(Transform root, Cell c, float top)
        {
            var along = c.overpass == 1 ? Vector3.forward : Vector3.right;
            var across = new Vector3(along.z, 0f, along.x);
            float deckY = top + HeightUnit;
            var asphalt = new Color(0.36f, 0.38f, 0.46f);
            var rot = Quaternion.LookRotation(along);
            Box(root, "BridgeDeck", new Vector3(0f, deckY - 0.04f, 0f), new Vector3(0.62f, 0.08f, 1.0f), new Color(0.86f, 0.86f, 0.9f), rot);
            Box(root, "BridgeRoad", new Vector3(0f, deckY + 0.002f, 0f), new Vector3(0.5f, 0.01f, 1.0f), asphalt, rot);
            for (int s = -1; s <= 1; s += 2)
            {
                Box(root, "BridgeRail", across * (0.29f * s) + Vector3.up * (deckY + 0.05f), new Vector3(0.04f, 0.06f, 1.0f), new Color(0.95f, 0.95f, 0.98f), rot);
                for (int e = -1; e <= 1; e += 2)
                {
                    var pil = Prim(PrimitiveType.Cylinder, root, along * (0.4f * e) + across * (0.22f * s) + Vector3.up * (top + HeightUnit * 0.5f - 0.04f),
                        new Vector3(0.08f, HeightUnit * 0.5f, 0.08f), MechMat(new Color(0.8f, 0.8f, 0.85f)));
                    pil.name = "BridgePillar";
                }
            }
            // centre dashes on the deck
            for (int i = -2; i <= 2; i++)
                Box(root, "BridgeDash", along * (i * 0.2f) + Vector3.up * (deckY + 0.009f), new Vector3(0.025f, 0.004f, 0.09f), Color.white, rot);
        }

        // ---- one-way: three white chevrons pointing the way out
        void OneWayArrows(Transform root, Cell c, float top)
        {
            var d = DirUtil.World((Dir)(c.oneWay - 1));
            var across = new Vector3(-d.z, 0f, d.x);
            float y = c.overpass != 0 && ((c.oneWay - 1) % 2 == 0) == (c.overpass == 1) ? top + HeightUnit + 0.012f : DecalY(c, top);
            var g = new GameObject("road-arrows").transform;
            g.SetParent(root, false);
            for (int i = -1; i <= 1; i++)
            {
                var tip = d * (i * 0.22f + 0.06f);
                for (int s = -1; s <= 1; s += 2)
                {
                    var arm = tip - d * 0.06f + across * (0.06f * s);
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Destroy(q.GetComponent<Collider>());
                    q.transform.SetParent(g, false);
                    q.transform.localPosition = new Vector3(arm.x, y, arm.z);
                    var dirArm = (tip - (tip - d * 0.12f + across * (0.12f * s))).normalized;
                    q.transform.localRotation = Quaternion.LookRotation(Vector3.down, dirArm);
                    q.transform.localScale = new Vector3(0.045f, 0.17f, 1f);
                    var mr = q.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = MechMat(new Color(0.98f, 0.98f, 0.98f), 0.1f);
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        // ---- gate: two posts and a bar in the vehicle's colour, plus a coloured patch on the road
        void Gate(Transform root, Cell c, float top)
        {
            var col = VehicleColor(c.gate - 1);
            var axis = DirUtil.World(FirstDir(GroundMask(c) != 0 ? GroundMask(c) : c.Mask));
            var across = new Vector3(axis.z, 0f, axis.x);
            var rot = Quaternion.LookRotation(across);
            float y = top - RoadDip(c);
            for (int s = -1; s <= 1; s += 2)
            {
                var post = Prim(PrimitiveType.Cylinder, root, across * (0.36f * s) + Vector3.up * (y + 0.22f), new Vector3(0.06f, 0.22f, 0.06f), MechMat(new Color(0.95f, 0.95f, 0.97f)));
                post.name = "GatePost";
                var cap = Prim(PrimitiveType.Sphere, root, across * (0.36f * s) + Vector3.up * (y + 0.46f), Vector3.one * 0.09f, MechMat(col));
                cap.name = "GateCap";
            }
            Box(root, "GateBar", Vector3.up * (y + 0.4f), new Vector3(0.05f, 0.07f, 0.72f), col, rot);
            // stripes on the bar
            for (int i = -2; i <= 2; i += 2)
                Box(root, "GateStripe", Vector3.up * (y + 0.4f) + across * (i * 0.12f), new Vector3(0.055f, 0.075f, 0.06f), Color.white, rot);
            var patch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(patch.GetComponent<Collider>());
            patch.name = "road-gatepatch";
            patch.transform.SetParent(root, false);
            patch.transform.localPosition = new Vector3(0f, DecalY(c, top), 0f);
            patch.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            patch.transform.localScale = new Vector3(0.36f, 0.36f, 1f);
            var pm = patch.GetComponent<MeshRenderer>();
            pm.sharedMaterial = MechMat(Color.Lerp(col, Color.white, 0.25f), 0.1f);
            pm.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---- tunnel mouth: a stone portal at the dead end, ringed with its pair colour
        void TunnelMouth(Transform root, Cell c, float top)
        {
            var open = DirUtil.World(FirstDir(c.Mask != 0 ? c.Mask : 1));
            var back = -open;
            var across = new Vector3(open.z, 0f, open.x);
            var rot = Quaternion.LookRotation(open);
            var stone = new Color(0.62f, 0.6f, 0.58f);
            float y = top - RoadDip(c);
            var basePos = back * 0.26f;
            Box(root, "TunnelHill", basePos + back * 0.08f + Vector3.up * (y + 0.2f), new Vector3(0.86f, 0.46f, 0.34f), new Color(0.46f, 0.44f, 0.42f), rot);
            Box(root, "TunnelRoof", basePos + back * 0.08f + Vector3.up * (y + 0.45f), new Vector3(0.76f, 0.05f, 0.3f), GroupColor(c.tunnel), rot);
            for (int s = -1; s <= 1; s += 2)
                Box(root, "TunnelPillar", basePos + across * (0.3f * s) + Vector3.up * (y + 0.17f), new Vector3(0.1f, 0.34f, 0.12f), stone, rot);
            Box(root, "TunnelArch", basePos + Vector3.up * (y + 0.36f), new Vector3(0.7f, 0.08f, 0.12f), stone, rot);
            Box(root, "TunnelDark", basePos + open * 0.05f + Vector3.up * (y + 0.16f), new Vector3(0.5f, 0.32f, 0.02f), new Color(0.05f, 0.05f, 0.07f), rot);
            Box(root, "TunnelShade", basePos + open * 0.2f + Vector3.up * (y + 0.004f), new Vector3(0.5f, 0.006f, 0.34f), new Color(0.12f, 0.12f, 0.14f, 1f), rot);
            Box(root, "TunnelBand", basePos + open * 0.065f + Vector3.up * (y + 0.36f), new Vector3(0.72f, 0.04f, 0.02f), GroupColor(c.tunnel), rot);
        }

        // ---- linked tile: a floating gem in the group's colour
        void LinkGem(Transform root, Cell c, float top)
        {
            var gem = Box(root, "LinkGem", new Vector3(0.34f, top + 0.34f, 0.34f), Vector3.one * 0.17f, GroupColor(c.link), Quaternion.Euler(45f, 0f, 45f));
            gem.GetComponent<Renderer>().sharedMaterial = MechMat(GroupColor(c.link), 0.8f);
            gem.AddComponent<MarkerBob>();
            var ring = Prim(PrimitiveType.Cylinder, root, new Vector3(0.36f, top + 0.012f, 0.36f), new Vector3(0.3f, 0.006f, 0.3f), MechMat(GroupColor(c.link)));
            ring.name = "LinkPad";
        }

        // ---- seesaw tile: a little plank on a pivot in the group's colour
        void SeesawSign(Transform root, Cell c, float top)
        {
            var col = Color.Lerp(GroupColor(c.seesaw + 1), Color.white, 0.1f);
            var pivot = Box(root, "SeesawPivot", new Vector3(-0.36f, top + 0.05f, -0.36f), new Vector3(0.09f, 0.09f, 0.09f), new Color(0.35f, 0.32f, 0.3f), Quaternion.Euler(0f, 0f, 45f));
            Box(root, "SeesawPlank", new Vector3(-0.36f, top + 0.12f, -0.36f), new Vector3(0.34f, 0.03f, 0.08f), col, Quaternion.Euler(0f, 45f, 16f));
        }

        // ---- an animal standing in the road
        void Blocker(Transform root, Cell c, float top)
        {
            var prefab = theme && theme.animal ? theme.animal : set.blockerAnimal;
            if (!prefab) { Box(root, "Blocker", new Vector3(0f, top + 0.15f, 0f), new Vector3(0.25f, 0.3f, 0.4f), new Color(0.55f, 0.4f, 0.3f)); return; }
            var a = Instantiate(prefab, root);
            a.name = "Blocker";
            a.transform.localPosition = new Vector3(0f, top - RoadDip(c), 0f);
            a.transform.localRotation = Quaternion.Euler(0f, (c.decorSeed % 4) * 90f + 30f, 0f);
            if (!a.GetComponent<AnimalIdle>()) a.AddComponent<AnimalIdle>();
        }

        // ---- star: a spinning gold star above the road
        static Mesh starMesh;
        static Mesh StarMesh()
        {
            if (starMesh) return starMesh;
            var v = new List<Vector3>(); var t = new List<int>();
            const int pts = 5; const float ro = 0.5f, ri = 0.22f, th = 0.08f;
            var rim = new List<Vector2>();
            for (int i = 0; i < pts * 2; i++)
            {
                float a = i / (float)(pts * 2) * Mathf.PI * 2f + Mathf.PI * 0.5f;
                float r = (i & 1) == 0 ? ro : ri;
                rim.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                int c0 = v.Count; v.Add(new Vector3(0f, 0f, th * side));
                for (int i = 0; i < rim.Count; i++) v.Add(new Vector3(rim[i].x, rim[i].y, 0f));
                for (int i = 0; i < rim.Count; i++)
                {
                    int a = c0 + 1 + i, b = c0 + 1 + (i + 1) % rim.Count;
                    if (side > 0) { t.Add(c0); t.Add(a); t.Add(b); } else { t.Add(c0); t.Add(b); t.Add(a); }
                }
            }
            starMesh = new Mesh { name = "Star" };
            starMesh.SetVertices(v); starMesh.SetTriangles(t, 0);
            starMesh.RecalculateNormals(); starMesh.RecalculateBounds();
            return starMesh;
        }

        void Star(Transform root, Cell c, float top)
        {
            var go = new GameObject("Star", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(0f, top - RoadDip(c) + 0.34f, 0f);
            go.transform.localScale = Vector3.one * 0.36f;
            go.GetComponent<MeshFilter>().sharedMesh = StarMesh();
            var m = MechMat(new Color(1f, 0.82f, 0.2f), 0.7f);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.5f, 0.35f, 0f));
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            go.AddComponent<StarSpin>();
        }

        /// <summary>A vehicle drove over a star: it pops with a sparkle.</summary>
        public bool CollectStar(Vector2Int p)
        {
            if (!board.InBounds(p)) return false;
            var v = views[p.x, p.y];
            var s = v ? v.transform.Find("Star") : null;
            if (!s) return false;
            var pos = transform.InverseTransformPoint(s.position);
            EmitFx(pos, Vector3.zero, new Color(1f, 0.9f, 0.35f), 16, 0.16f, 1.6f, 0.5f, 0.8f, 0.1f);
            SpawnRing(pos, new Color(1f, 0.9f, 0.4f, 0.9f), 1.4f, 0.3f);
            Destroy(s.gameObject);
            return true;
        }
    }
}
