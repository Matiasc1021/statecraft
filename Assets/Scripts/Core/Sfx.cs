using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.Core
{
    /// <summary>
    /// Procedural sounds: chiptune interface blips, and synthesised battlefield
    /// sounds (shots, arcs, explosions, missile launches) attenuated by distance.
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

        // ── World sounds ──────────────────────────────────────────────────

        public enum WorldKind { Shot, Arc, Hit, Boom, BigBoom, Launch, Nuke }

        static AudioSource _world;
        static readonly Dictionary<WorldKind, AudioClip[]> _worldClips = new Dictionary<WorldKind, AudioClip[]>();
        static readonly float[] _lastWorld = new float[7];

        /// <summary>A battlefield sound, quieter the further it is from the camera. Rate-limited per kind.</summary>
        public static void World(WorldKind k, Vector3 at, bool loud = false)
        {
            if (muted || !Application.isPlaying) return;
            var cam = Camera.main;
            float d = cam != null ? Vector3.Distance(cam.transform.position, at) : 30f;
            float vol = loud ? Mathf.Clamp01(1.4f - d / 260f) : Mathf.Clamp01(1.2f - d / 90f);
            if (vol <= 0.02f) return;
            float minGap = k == WorldKind.Shot || k == WorldKind.Hit ? 0.045f : 0.12f;
            if (Time.unscaledTime - _lastWorld[(int)k] < minGap) return;
            _lastWorld[(int)k] = Time.unscaledTime;
            if (_world == null)
            {
                var go = new GameObject("Deterrence World Sfx");
                Object.DontDestroyOnLoad(go);
                _world = go.AddComponent<AudioSource>();
                _world.playOnAwake = false; _world.spatialBlend = 0f;
            }
            if (!_worldClips.TryGetValue(k, out var clips)) { clips = new AudioClip[3]; for (int i = 0; i < 3; i++) clips[i] = BuildWorld(k, i); _worldClips[k] = clips; }
            _world.pitch = 1f;
            _world.PlayOneShot(clips[Random.Range(0, clips.Length)], volume * vol * (k == WorldKind.Shot ? 0.35f : k == WorldKind.Hit ? 0.3f : 0.9f));
        }

        /// <summary>Synthesised from filtered noise and swept tones: zaps, thuds, rumbles.</summary>
        static AudioClip BuildWorld(WorldKind k, int variant)
        {
            const int rate = 44100;
            float len; switch (k) { case WorldKind.Shot: len = 0.12f; break; case WorldKind.Hit: len = 0.08f; break; case WorldKind.Arc: len = 0.35f; break;
                                    case WorldKind.Boom: len = 0.6f; break; case WorldKind.BigBoom: len = 1.4f; break; case WorldKind.Launch: len = 2.2f; break; default: len = 3.5f; break; }
            int n = (int)(len * rate);
            var data = new float[n];
            var rng = new System.Random(17 + (int)k * 31 + variant * 7);
            float lp = 0f, lp2 = 0f, phase = 0f;
            float cutoff = k == WorldKind.Nuke || k == WorldKind.BigBoom ? 0.02f : k == WorldKind.Boom ? 0.05f : 0.25f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate, u = t / len;
                float noise = (float)rng.NextDouble() * 2f - 1f;
                lp += (noise - lp) * cutoff; lp2 += (lp - lp2) * cutoff;
                float s;
                switch (k)
                {
                    case WorldKind.Shot:
                    {
                        float f = Mathf.Lerp(1800f + variant * 200f, 300f, Mathf.Sqrt(u));
                        phase += f / rate;
                        s = (Mathf.Repeat(phase, 1f) < 0.5f ? 0.5f : -0.5f) * Mathf.Pow(1f - u, 3f) + noise * 0.15f * Mathf.Pow(1f - u, 6f);
                        break;
                    }
                    case WorldKind.Arc:
                    {
                        float f = 90f + 40f * Mathf.Sin(t * 70f);
                        phase += f / rate;
                        s = (Mathf.Sin(phase * Mathf.PI * 2f) * 0.6f + noise * 0.5f * (Mathf.Sin(t * 400f) > 0.3f ? 1f : 0.2f)) * Mathf.Pow(1f - u, 1.5f);
                        break;
                    }
                    case WorldKind.Hit: s = noise * Mathf.Pow(1f - u, 4f) * 0.6f; break;
                    case WorldKind.Launch:
                        s = lp2 * 6f * Mathf.Min(1f, u * 6f) * Mathf.Pow(1f - u, 0.8f) + lp * 1.5f * Mathf.Pow(1f - u, 2f);
                        break;
                    default:
                    {
                        float attack = Mathf.Min(1f, t / 0.01f);
                        float env = attack * Mathf.Pow(1f - u, k == WorldKind.Nuke ? 1.3f : 2.2f);
                        phase += Mathf.Lerp(70f, 28f, u) / rate;
                        s = (lp2 * (k == WorldKind.Boom ? 5f : 9f) + Mathf.Sin(phase * Mathf.PI * 2f) * 0.5f) * env;
                        break;
                    }
                }
                data[i] = Mathf.Clamp(s, -1f, 1f) * 0.6f;
            }
            var clip = AudioClip.Create("world_" + k + variant, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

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
