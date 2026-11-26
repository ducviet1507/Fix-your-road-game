using System.Collections;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Procedural small-car engine. Generates 4-cylinder combustion pulses at a frequency set by RPM,
    /// adds a half-order rumble and a little exhaust noise, then low-passes it (brighter at high RPM).
    /// RPM and volume glide smoothly, so revving up, climbing ramps and lifting off sound natural.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class EngineSynth : MonoBehaviour
    {
        public const float IdleRpm = 950f;

        volatile float targetRpm = IdleRpm;
        volatile float targetVol;
        float curRpm = IdleRpm, curVol;
        double phase, subPhase, wobble;
        float lp1, lp2, dc;
        uint noise = 22222u;
        int sampleRate = 48000;
        AudioSource src;
        Coroutine stopping;

        public void Init()
        {
            sampleRate = AudioSettings.outputSampleRate;
            src = GetComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = 1f;
            // silent carrier clip; the actual sound is written in OnAudioFilterRead
            src.clip = AudioClip.Create("EngineCarrier", sampleRate, 1, sampleRate, false);
        }

        public void Begin(float rpm, float volume)
        {
            if (stopping != null) { StopCoroutine(stopping); stopping = null; }
            curRpm = IdleRpm;
            targetRpm = rpm;
            targetVol = volume;
            if (!src.isPlaying) src.Play();
        }

        public void SetTarget(float rpm, float volume)
        {
            targetRpm = rpm;
            targetVol = volume;
        }

        public void End(float fade = 0.35f)
        {
            targetVol = 0f;
            if (stopping != null) StopCoroutine(stopping);
            if (isActiveAndEnabled) stopping = StartCoroutine(StopLater(fade + 0.1f));
            else if (src) src.Stop();
        }

        IEnumerator StopLater(float t)
        {
            yield return new WaitForSeconds(t);
            if (src) src.Stop();
            stopping = null;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            float tr = targetRpm, tv = targetVol;
            float rpmSlew = 1f - Mathf.Exp(-1f / (0.22f * sampleRate));   // ~0.22 s glide
            float volSlew = 1f - Mathf.Exp(-1f / (0.08f * sampleRate));
            for (int i = 0; i < data.Length; i += channels)
            {
                curRpm += (tr - curRpm) * rpmSlew;
                curVol += (tv - curVol) * volSlew;

                // slight unevenness between firings, like a real engine
                wobble += 3.1 / sampleRate;
                float jitter = 1f + 0.025f * Mathf.Sin((float)(wobble * 6.2831853));
                double fire = curRpm / 60.0 * 2.0 * jitter;          // 4-cylinder: 2 firings per revolution
                phase += fire / sampleRate; if (phase >= 1.0) phase -= 1.0;
                subPhase += fire * 0.5 / sampleRate; if (subPhase >= 1.0) subPhase -= 1.0;

                float p = (float)phase;
                float pulse = Mathf.Exp(-p * 6.5f);                  // combustion pulse
                float sub = Mathf.Sin((float)(subPhase * 6.2831853)) * 0.45f;
                noise = noise * 1664525u + 1013904223u;
                float n = ((noise >> 9) * (1f / 8388608f)) * 2f - 1f;
                float s = pulse + sub + n * 0.22f * Mathf.Exp(-p * 3f);

                // remove DC, then 2-pole low-pass that opens up with RPM
                dc += (s - dc) * 0.002f;
                s -= dc;
                float a = Mathf.Clamp(0.035f + curRpm / 7000f * 0.22f, 0.02f, 0.5f);
                lp1 += a * (s - lp1);
                lp2 += a * (lp1 - lp2);
                float o = Mathf.Clamp(lp2 * curVol * 1.4f, -1f, 1f);
                for (int c = 0; c < channels; c++) data[i + c] = o;
            }
        }
    }
}
