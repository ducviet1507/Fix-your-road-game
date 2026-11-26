using System.Collections;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Soft "toy car" engine, like the cute vehicles in casual puzzle games: a warm rounded tone
    /// (sine + a little 2nd/3rd harmonic) with a gentle putt-putt pulse, no harsh noise.
    /// RPM only nudges the pitch a little, and every change glides smoothly.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class EngineSynth : MonoBehaviour
    {
        public const float IdleRpm = 950f;
        [Range(0f, 1f)] public float masterGain = 0.42f;

        volatile float targetRpm = IdleRpm;
        volatile float targetVol;
        float curRpm = IdleRpm, curVol;
        double phase, puttPhase, vib;
        float lp;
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
            src.clip = AudioClip.Create("EngineCarrier", sampleRate, 1, sampleRate, false); // silent carrier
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

        public void End(float fade = 0.45f)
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
            float tr = targetRpm, tv = targetVol * masterGain;
            float rpmSlew = 1f - Mathf.Exp(-1f / (0.35f * sampleRate));   // slow, smooth pitch glides
            float volSlew = 1f - Mathf.Exp(-1f / (0.12f * sampleRate));
            const float TwoPi = 6.2831853f;
            for (int i = 0; i < data.Length; i += channels)
            {
                curRpm += (tr - curRpm) * rpmSlew;
                curVol += (tv - curVol) * volSlew;

                // toy-engine pitch: 2000 rpm ~ 95 Hz, 4000 rpm ~ 135 Hz (only a gentle rise)
                float f = 55f + curRpm * 0.02f;
                vib += 5.0 / sampleRate;
                f *= 1f + 0.012f * Mathf.Sin((float)(vib * TwoPi));       // tiny warble
                phase += f / sampleRate; if (phase >= 1.0) phase -= 1.0;
                puttPhase += f * 0.25 / sampleRate; if (puttPhase >= 1.0) puttPhase -= 1.0;

                float ph = (float)phase * TwoPi;
                float tone = Mathf.Sin(ph) + 0.32f * Mathf.Sin(ph * 2f) + 0.1f * Mathf.Sin(ph * 3f);
                // soft "putt-putt" amplitude pulse
                float putt = 0.7f + 0.3f * Mathf.Sin((float)puttPhase * TwoPi);
                float s = tone * putt * 0.55f;

                // gentle one-pole low-pass keeps it round and quiet
                lp += 0.18f * (s - lp);
                float o = Mathf.Clamp(lp * curVol, -1f, 1f);
                for (int c = 0; c < channels; c++) data[i + c] = o;
            }
        }
    }
}
