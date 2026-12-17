using System.Collections.Generic;
using UnityEngine;

namespace WarehouseTycoon.Audio
{
    /// <summary>
    /// Procedurally generated UI/feedback audio — every clip is synthesised at startup
    /// (sine tones with envelopes), so the repo ships zero binary audio assets.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }
        public static AudioManager I => Instance;

        public bool Muted { get; set; }

        AudioSource _source;
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();

        void Awake()
        {
            Instance = this;
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            BuildClips();
            Muted = PlayerPrefs.GetInt("wt_sound", 1) == 0;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void BuildClips()
        {
            _clips["click"] = Tone("click", 760f, 0.05f, 0.35f);
            _clips["select"] = Tone("select", 980f, 0.06f, 0.30f);
            _clips["place"] = Tone("place", 420f, 0.09f, 0.40f);
            _clips["pause"] = Tone("pause", 300f, 0.12f, 0.35f);
            _clips["error"] = Sweep("error", 340f, 180f, 0.28f, 0.45f);
            _clips["success"] = Arpeggio("success", new[] { 660f, 880f, 1100f }, 0.07f, 0.40f);
            _clips["objective"] = Arpeggio("objective", new[] { 880f, 1320f }, 0.06f, 0.40f);
            _clips["mission"] = Arpeggio("mission", new[] { 523f, 659f, 784f, 1046f }, 0.10f, 0.45f);
            _clips["startup"] = Arpeggio("startup", new[] { 392f, 523f, 659f, 784f, 1046f }, 0.11f, 0.5f);
        }

        public void Play(string name, float volumeScale = 1f)
        {
            if (Muted || _source == null) return;
            if (_clips.TryGetValue(name, out var clip) && clip != null)
                _source.PlayOneShot(clip, volumeScale);
        }

        // ------------------------------------------------------------------
        AudioClip Tone(string name, float freq, float dur, float vol)
        {
            int rate = 44100;
            int n = (int)(rate * dur);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Exp(-t * 26f) * Mathf.Min(1f, i / (rate * 0.004f));
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * vol;
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        AudioClip Sweep(string name, float from, float to, float dur, float vol)
        {
            int rate = 44100;
            int n = (int)(rate * dur);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float f = Mathf.Lerp(from, to, t / dur);
                phase += 2f * Mathf.PI * f / rate;
                float env = Mathf.Exp(-t * 9f) * Mathf.Min(1f, i / (rate * 0.004f));
                data[i] = Mathf.Sin(phase) * env * vol;
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        AudioClip Arpeggio(string name, float[] notes, float noteDur, float vol)
        {
            int rate = 44100;
            int n = (int)(rate * noteDur * notes.Length);
            var data = new float[n];
            for (int k = 0; k < notes.Length; k++)
            {
                int start = (int)(rate * noteDur * k);
                int len = (int)(rate * noteDur);
                for (int i = 0; i < len && start + i < n; i++)
                {
                    float t = (float)i / rate;
                    float env = Mathf.Exp(-t * 12f) * Mathf.Min(1f, i / (rate * 0.003f));
                    data[start + i] += Mathf.Sin(2f * Mathf.PI * notes[k] * t) * env * vol;
                }
            }
            // soft-clip
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
