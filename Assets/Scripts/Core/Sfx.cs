using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.Core
{
    /// <summary>
    /// Procedural interface sounds — chiptune blips to match the 16-bit interface.
    /// There is no audio asset in the repo — every clip is synthesised once at first
    /// use — so "press Play on a fresh clone" keeps working. Replace with real clips by giving each Kind an AudioClip field.
    /// </summary>
    public static class Sfx
    {
        public enum Kind { Click, Confirm, Alert, Success, Failure, Victory, Defeat }

        public static float volume = 0.35f;
        public static bool  muted;

        static AudioSource _source;
        static readonly Dictionary<Kind, AudioClip> _clips = new Dictionary<Kind, AudioClip>();

        public static void Play(Kind k)
        {
            if (muted || !Application.isPlaying) return;
            if (_source == null)
            {
                var go = new GameObject("Deterrence Sfx");
                _source = go.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
                _source.ignoreListenerPause = true;
                if (Object.FindAnyObjectByType<AudioListener>() == null) go.AddComponent<AudioListener>();
            }
            if (!_clips.TryGetValue(k, out var clip) || clip == null) { clip = Build(k); _clips[k] = clip; }
            _source.PlayOneShot(clip, volume);
        }

        static AudioClip Build(Kind k)
        {
            switch (k)
            {
                case Kind.Click:   return Tones("click",   new[] { 1760f },                   0.028f);
                case Kind.Confirm: return Tones("confirm", new[] { 988f, 1319f },             0.07f);
                case Kind.Alert:   return Tones("alert",   new[] { 440f, 330f, 440f },        0.10f);
                case Kind.Success: return Tones("success", new[] { 523f, 659f, 784f },        0.07f);
                case Kind.Failure: return Tones("failure", new[] { 392f, 311f },              0.12f);
                case Kind.Victory: return Tones("victory", new[] { 523f, 659f, 784f, 1047f, 1319f }, 0.12f);
                default:           return Tones("defeat",  new[] { 392f, 349f, 311f, 262f },  0.18f);
            }
        }

        /// <summary>
        /// A short arpeggio on a pulse-wave voice — the square-ish chiptune tone of a
        /// 16-bit console — alternating 50% and 25% duty, with a fast attack and decay.
        /// </summary>
        static AudioClip Tones(string name, float[] freqs, float noteSeconds)
        {
            const int rate = 44100;
            int perNote = Mathf.CeilToInt(noteSeconds * rate);
            var data = new float[perNote * freqs.Length];
            for (int n = 0; n < freqs.Length; n++)
            {
                float duty = n % 2 == 0 ? 0.5f : 0.25f;
                for (int i = 0; i < perNote; i++)
                {
                    float t = i / (float)rate;
                    float phase = Mathf.Repeat(freqs[n] * t, 1f);
                    float pulse = phase < duty ? 1f : -1f;
                    float env = Mathf.Min(1f, i / (rate * 0.002f)) * Mathf.Pow(1f - i / (float)perNote, 1.6f);
                    float s = pulse * 0.55f + Mathf.Sin(2f * Mathf.PI * freqs[n] * t) * 0.25f;
                    data[n * perNote + i] = s * env * 0.32f;
                }
            }
            var clip = AudioClip.Create("sfx_" + name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
