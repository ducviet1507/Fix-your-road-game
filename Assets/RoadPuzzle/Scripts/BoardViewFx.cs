using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Pooled particle effects: road dust, exhaust puffs, hoof kick-up, sparkles.</summary>
    public partial class BoardView
    {
        public MapTheme Theme => theme;

        ParticleSystem fxPs;
        static Texture2D softTex;
        static Material fxMat;

        static Texture2D SoftTex()
        {
            if (softTex) return softTex;
            const int n = 32;
            softTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                    float a = Mathf.Clamp01(1f - d); a = a * a * (1.2f - 0.2f * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            softTex.SetPixels32(px); softTex.Apply();
            return softTex;
        }

        ParticleSystem Fx()
        {
            if (fxPs) return fxPs;
            var go = new GameObject("FxParticles");
            go.transform.SetParent(transform, false);
            fxPs = go.AddComponent<ParticleSystem>();
            fxPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = fxPs.main;
            main.playOnAwake = false; main.loop = false; main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.6f; main.startSpeed = 0f; main.startSize = 0.2f;
            main.gravityModifier = 0f;
            var em = fxPs.emission; em.enabled = false;
            var shape = fxPs.shape; shape.enabled = false;
            var col = fxPs.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.65f, 0.1f), new GradientAlphaKey(0.3f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var sz = fxPs.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.35f)));
            var vel = fxPs.limitVelocityOverLifetime; vel.enabled = true; vel.dampen = 0.12f; vel.limit = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (!fxMat)
            {
                fxMat = new Material(Shader.Find("Sprites/Default"));
                fxMat.mainTexture = SoftTex();
            }
            r.sharedMaterial = fxMat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortingFudge = -10f;
            fxPs.Play();
            return fxPs;
        }

        /// <summary>Emit soft particles at a board-local position. dir is a board-local push direction.</summary>
        public void EmitFx(Vector3 localPos, Vector3 dir, Color color, int count, float size, float speed, float life, float rise = 0.4f, float spread = 0.08f)
        {
            var ps = Fx();
            if (!ps.isPlaying) ps.Play();
            float s = transform.lossyScale.x;
            for (int i = 0; i < count; i++)
            {
                var ep = new ParticleSystem.EmitParams();
                ep.position = transform.TransformPoint(localPos + Random.insideUnitSphere * spread);
                var v = dir * speed + Random.insideUnitSphere * speed * 0.6f + Vector3.up * rise * (0.6f + Random.value * 0.6f);
                ep.velocity = transform.TransformVector(v);
                ep.startSize = size * s * (0.7f + Random.value * 0.6f);
                ep.startLifetime = life * (0.75f + Random.value * 0.5f);
                var c = color; c.r *= 0.92f + Random.value * 0.16f; c.g *= 0.92f + Random.value * 0.16f; c.b *= 0.92f + Random.value * 0.16f;
                ep.startColor = c;
                ep.rotation = Random.value * 360f;
                ps.Emit(ep, 1);
            }
        }

        /// <summary>Ground colour for dust under the route: dirt on trails, pale sand elsewhere.</summary>
        public Color DustColor(bool trail)
        {
            if (trail && theme) return Color.Lerp(theme.dirtColor, Color.white, 0.45f);
            return new Color(0.93f, 0.88f, 0.78f);
        }
    }
}
