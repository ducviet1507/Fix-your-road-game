using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Simple 2D sound player: a small AudioSource pool, an engine loop and a saved mute setting.</summary>
    public class SfxPlayer : MonoBehaviour
    {
        const string KeyMuted = "RP_Muted";
        const int PoolSize = 8;

        static SfxPlayer instance;
        SoundSet set;
        AudioSource[] pool;
        AudioSource engine, launch;
        int next;

        public static bool Muted
        {
            get => PlayerPrefs.GetInt(KeyMuted, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(KeyMuted, value ? 1 : 0);
                PlayerPrefs.Save();
                AudioListener.volume = value ? 0f : 1f;
            }
        }

        public static void Create(GameObject host, SoundSet soundSet)
        {
            if (instance) return;
            instance = host.AddComponent<SfxPlayer>();
            instance.set = soundSet;
            instance.pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++) instance.pool[i] = instance.NewSource(false);
            instance.engine = instance.NewSource(true);
            instance.launch = instance.NewSource(false);
            AudioListener.volume = Muted ? 0f : 1f;
        }

        void OnDestroy() { if (instance == this) instance = null; }

        AudioSource NewSource(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            return s;
        }

        static AudioClip Pick(SoundSet.Entry e) =>
            e == null || e.clips == null || e.clips.Length == 0 ? null : e.clips[Random.Range(0, e.clips.Length)];

        public static void Play(Sfx id, float pitch = 1f)
        {
            Haptics.For(id);
            if (!instance || !instance.set) return;
            var e = instance.set.Get(id);
            var clip = Pick(e);
            if (!clip) return;
            var src = instance.pool[instance.next];
            instance.next = (instance.next + 1) % PoolSize;
            src.pitch = pitch * (1f + Random.Range(-e.pitchJitter, e.pitchJitter));
            src.volume = e.volume;
            src.clip = clip;
            src.Play();
        }

        EngineSynth synth;

        EngineSynth Synth()
        {
            if (synth) return synth;
            var go = new GameObject("EngineSynth", typeof(AudioSource));
            go.transform.SetParent(transform, false);
            synth = go.AddComponent<EngineSynth>();
            synth.Init();
            return synth;
        }

        /// <summary>Starts the procedural engine (idle, then revs towards rpm).</summary>
        public static void EngineStart(float rpm = 2400f, float volume = 0.55f)
        {
            if (!instance) return;
            instance.Synth().Begin(rpm, volume);
        }

        /// <summary>Sets the engine RPM / loudness; changes glide smoothly.</summary>
        public static void EngineRpm(float rpm, float volume = 0.55f)
        {
            if (instance && instance.synth) instance.synth.SetTarget(rpm, volume);
        }

        public static void EnginePitch(float p) { EngineRpm(EngineSynth.IdleRpm * 2.5f * p); }
        public static void EngineStop() { if (instance && instance.synth) instance.synth.End(); }

        /// <summary>Plays the launch sound on its own source so it can be cut off by the explosion.</summary>
        public static void LaunchStart()
        {
            if (!instance || !instance.set) return;
            var e = instance.set.Get(Sfx.CarLaunch);
            var clip = Pick(e);
            if (!clip) return;
            instance.launch.clip = clip;
            instance.launch.volume = e.volume;
            instance.launch.pitch = 1.1f;
            instance.launch.Play();
        }

        public static void LaunchStop() { if (instance) instance.launch.Stop(); }
    }
}
