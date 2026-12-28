using System.Collections.Generic;
using UnityEngine;

namespace PirateRoyale.Services
{
    /// <summary>Generated-tone SFX mirroring the Web Audio tones in the HTML. No audio assets needed.</summary>
    public class AudioService : MonoBehaviour
    {
        public bool Muted { get; private set; }
        private readonly List<AudioSource> _sources = new List<AudioSource>();
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private int _next;

        private void Awake()
        {
            for (int i = 0; i < 4; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                _sources.Add(s);
            }
        }

        public bool ToggleMute() { Muted = !Muted; return Muted; }

        private AudioClip Tone(string key, float freq, float dur, int wave, float gain)
        {
            if (_clips.TryGetValue(key, out var c)) return c;
            const int rate = 22050;
            int n = Mathf.Max(1, (int)(rate * dur));
            var clip = AudioClip.Create("sfx_" + key, n, 1, rate, false);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float ph = 2f * Mathf.PI * freq * t;
                float v = wave == 0 ? Mathf.Sin(ph) : wave == 1 ? (Mathf.Sin(ph) >= 0f ? 1f : -1f) * 0.6f : Mathf.Sign(Mathf.Sin(ph)) * (1f - 2f * Mathf.Repeat(ph / (2f * Mathf.PI), 1f));
                float env = 1f - i / (float)n;
                data[i] = v * gain * env;
            }
            clip.SetData(data, 0);
            _clips[key] = clip;
            return clip;
        }

        private void Play(AudioClip clip, float delay = 0f)
        {
            if (Muted) return;
            var s = _sources[_next % _sources.Count]; _next++;
            if (delay > 0f) s.PlayDelayed(delay); else s.PlayOneShot(clip);
        }

        public void Deploy() => Play(Tone("deploy", 330f, 0.1f, 0, 0.25f));
        public void Cannon() => Play(Tone("cannon", 120f, 0.18f, 1, 0.3f));
        public void Musket() => Play(Tone("musket", 640f, 0.06f, 1, 0.18f));
        public void Splash() => Play(Tone("splash", 210f, 0.25f, 0, 0.28f));
        public void Anchor() => Play(Tone("anchor", 86f, 0.24f, 0, 0.35f));
        public void FireBreath() { Play(Tone("fire1", 110f, 0.36f, 2, 0.24f)); Play(Tone("fire2", 185f, 0.28f, 1, 0.14f), 0.04f); }
        public void Kraken() { Play(Tone("kraken1", 140f, 0.3f, 1, 0.22f)); Play(Tone("kraken2", 92f, 0.3f, 0, 0.3f), 0.08f); }
        public void Click() => Play(Tone("click", 520f, 0.05f, 0, 0.15f));
        public void Chest() { float[] f = { 523f, 659f, 784f, 1046f }; for (int i = 0; i < f.Length; i++) Play(Tone("chest" + i, f[i], 0.12f, 0, 0.25f), i * 0.065f); }
        public void Fanfare() { float[] f = { 523f, 659f, 784f, 1046f }; for (int i = 0; i < f.Length; i++) Play(Tone("fan" + i, f[i], 0.16f, 0, 0.28f), i * 0.08f); }
        public void Defeat() { float[] f = { 311f, 261f, 207f }; for (int i = 0; i < f.Length; i++) Play(Tone("def" + i, f[i], 0.2f, 1, 0.2f), i * 0.11f); }
    }
}
