using System.Collections.Generic;
using UnityEngine;

namespace FoldShapes
{
    /// <summary>Small sounds made in code, one for each thing that happens.</summary>
    public sealed class FoldAudio : MonoBehaviour
    {
        const int Rate = 44100;
        AudioSource src;
        readonly AudioSource[] pool = new AudioSource[4];
        int next;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        System.Random rng = new System.Random(7);

        void Awake()
        {
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            for (int k = 0; k < pool.Length; k++)
            {
                pool[k] = gameObject.AddComponent<AudioSource>();
                pool[k].playOnAwake = false;
                pool[k].spatialBlend = 0f;
            }
            Make("roll", 0.09f, (t, i) => Tone(t, 520f - 900f * t, 0.09f) * 0.35f + Noise() * 0.05f * Env(t, 0.09f));
            Make("roll2", 0.09f, (t, i) => Tone(t, 440f - 700f * t, 0.09f) * 0.35f + Noise() * 0.05f * Env(t, 0.09f));
            Make("climb", 0.14f, (t, i) => Tone(t, 380f + 1400f * t, 0.14f) * 0.35f);
            Make("land", 0.16f, (t, i) => Tone(t, 150f - 300f * t, 0.16f) * 0.6f + Noise() * 0.25f * Mathf.Exp(-t * 60f));
            Make("fold", 0.42f, (t, i) => Whoosh(t, 0.42f, true));
            Make("unfold", 0.42f, (t, i) => Whoosh(t, 0.42f, false));
            Make("turn", 0.2f, (t, i) => Noise() * 0.18f * Mathf.Sin(Mathf.PI * t / 0.2f) + Tone(t, 660f, 0.2f) * 0.08f);
            Make("push", 0.18f, (t, i) => (Noise() * 0.35f + Tone(t, 95f, 0.18f) * 0.4f) * Env(t, 0.18f));
            Make("blocked", 0.22f, (t, i) => Square(t, 92f) * 0.22f * Env(t, 0.22f));
            Make("undo", 0.12f, (t, i) => Tone(t, 900f - 1500f * t, 0.12f) * 0.25f);
            Make("click", 0.05f, (t, i) => Tone(t, 1400f, 0.05f) * 0.25f);
            Make("win", 1.1f, (t, i) => Chime(t));
            Make("pop", 0.07f, (t, i) => Tone(t, 700f + 900f * t, 0.07f) * 0.18f);
        }

        delegate float Gen(float t, int i);

        void Make(string name, float len, Gen g)
        {
            int n = Mathf.CeilToInt(len * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(g(i / (float)Rate, i), -1f, 1f);
            var clip = AudioClip.Create("fold_" + name, n, 1, Rate, false);
            clip.SetData(data, 0);
            clips[name] = clip;
        }

        float Noise() { return (float)(rng.NextDouble() * 2.0 - 1.0); }

        static float Env(float t, float len)
        {
            float a = Mathf.Clamp01(t / 0.006f);
            float d = Mathf.Clamp01(1f - t / len);
            return a * d * d;
        }

        static float Tone(float t, float f, float len)
        {
            return Mathf.Sin(2f * Mathf.PI * Mathf.Max(30f, f) * t) * Env(t, len);
        }

        static float Square(float t, float f)
        {
            return Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t));
        }

        float lp;
        float Whoosh(float t, float len, bool up)
        {
            float x = t / len;
            float cut = up ? Mathf.Lerp(0.04f, 0.5f, x) : Mathf.Lerp(0.5f, 0.04f, x);
            lp += (Noise() - lp) * cut;
            float body = Mathf.Sin(Mathf.PI * x);
            float pitch = up ? Mathf.Lerp(220f, 660f, x) : Mathf.Lerp(660f, 180f, x);
            return lp * 0.7f * body + Mathf.Sin(2f * Mathf.PI * pitch * t) * 0.12f * body;
        }

        static float Chime(float t)
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            float s = 0f;
            for (int k = 0; k < notes.Length; k++)
            {
                float st = k * 0.09f;
                if (t < st) continue;
                float tt = t - st;
                s += Mathf.Sin(2f * Mathf.PI * notes[k] * tt) * Mathf.Exp(-tt * 4f) * 0.18f;
                s += Mathf.Sin(4f * Mathf.PI * notes[k] * tt) * Mathf.Exp(-tt * 7f) * 0.05f;
            }
            return s;
        }

        public void Play(string name, float volume = 1f, float pitch = 1f)
        {
            if (src == null || !clips.TryGetValue(name, out var c)) return;
            if (Mathf.Approximately(pitch, 1f)) { src.PlayOneShot(c, volume); return; }
            var a = pool[next];
            next = (next + 1) % pool.Length;
            a.pitch = pitch;
            a.PlayOneShot(c, volume);
        }
    }
}
