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
        AudioSource engine, launch, music;
        float musicLevel, duckUntil, duckLevel = 0.3f;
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
            instance.music = instance.NewSource(true);
            instance.music.priority = 0;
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
            if (id == Sfx.Win || id == Sfx.AllComplete) MusicDuck(clip.length + 0.4f);
        }

        EngineSynth synth;
        /// <summary>The engine sits under the effects instead of on top of them.</summary>
        const float EngineMix = 0.65f;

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
            instance.Synth().Begin(rpm, volume * EngineMix);
        }

        /// <summary>Sets the engine RPM / loudness; changes glide smoothly.</summary>
        public static void EngineRpm(float rpm, float volume = 0.55f)
        {
            if (instance && instance.synth) instance.synth.SetTarget(rpm, volume * EngineMix);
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

        // ------------------------------------------------------------ background music
        /// <summary>Starts the music loop with a slow fade-in (does nothing if it is already playing).</summary>
        public static void MusicPlay()
        {
            if (!instance || !instance.set) return;
            if (instance.music.isPlaying) return;
            instance.trackIndex = -1;
            instance.NextTrack(true);
        }

        int trackIndex = -1;
        float nextTrackAt = -1f;

        /// <summary>Starts the next track of the playlist (or the single looping 'music' clip).</summary>
        void NextTrack(bool first)
        {
            var tracks = set.musicTracks;
            AudioClip clip;
            if (tracks != null && tracks.Length > 0)
            {
                trackIndex = trackIndex < 0 ? Random.Range(0, tracks.Length) : (trackIndex + 1) % tracks.Length;
                clip = tracks[trackIndex];
                music.loop = tracks.Length == 1;
            }
            else { clip = set.music; music.loop = true; }
            if (!clip) return;
            music.clip = clip;
            if (first) { music.volume = 0f; musicLevel = 0f; }
            music.Play();
            nextTrackAt = -1f;
        }

        /// <summary>Lowers the music for a while (a jingle plays over it), then it swells back.</summary>
        public static void MusicDuck(float seconds, float level = 0.3f) { if (instance) { instance.duckUntil = Time.unscaledTime + seconds; instance.duckLevel = level; } }

        void Update()
        {
            if (!music || !set) return;
            if (!music.isPlaying)
            {
                // playlist: a short breath between tracks, then the next one
                if (music.clip && set.musicTracks != null && set.musicTracks.Length > 1)
                {
                    if (nextTrackAt < 0f) nextTrackAt = Time.unscaledTime + 1.8f;
                    else if (Time.unscaledTime >= nextTrackAt) NextTrack(false);
                }
                return;
            }
            float target = set.musicVolume * (Time.unscaledTime < duckUntil ? duckLevel : 1f);
            // fade in slowly, duck quickly, come back gently
            float rate = target < musicLevel ? 1.6f : 0.25f;
            musicLevel = Mathf.MoveTowards(musicLevel, target, rate * Time.unscaledDeltaTime);
            music.volume = musicLevel;
        }
    }
}
