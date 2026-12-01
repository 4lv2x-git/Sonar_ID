using System.IO;
using UnityEditor;
using UnityEngine;

namespace SonarCrew.EditorTools
{
    /// <summary>
    /// Genera el audio procedural del hito 6b (persona B): sintetiza en WAV los
    /// efectos que reproduce <c>HudAudio</c> (ocupar/soltar estación, alarma,
    /// ping de sónar, impacto, fuga, reparación, victoria y derrota) dentro de
    /// `Assets/Resources/Audio`, para que el HUD los cargue con Resources.Load
    /// sin tocar escenas. Sin assets externos: todo generado por código.
    /// Idempotente: reejecutarlo reescribe los clips.
    /// Menú: SonarCrew > Hito 6b (persona B) > Generar audio procedural.
    /// Entrada por lotes: -executeMethod SonarCrew.EditorTools.Hito6bAudioSetup.Generate
    /// </summary>
    public static class Hito6bAudioSetup
    {
        private const string OutputFolder = "Assets/Resources/Audio";
        private const int SampleRate = 44100;
        private const float Peak = 0.85f;

        [MenuItem("SonarCrew/Hito 6b (persona B)/Generar audio procedural", false, 60)]
        public static void Generate()
        {
            EnsureFolders();

            int count = 0;
            count += Write("sfx_ocupar", Occupy());
            count += Write("sfx_soltar", Release());
            count += Write("sfx_alarma", Alarm());
            count += Write("sfx_ping", SonarPing());
            count += Write("sfx_impacto", Impact());
            count += Write("sfx_fuga", Leak());
            count += Write("sfx_reparar", Repair());
            count += Write("sfx_victoria", Victory());
            count += Write("sfx_derrota", Defeat());

            AssetDatabase.Refresh();
            AssetDatabase.SaveAssets();

            Debug.Log("[Hito 6b] Audio generado: " + count + " clips en " + OutputFolder + ".");
        }

        // ------------------------------------------------------------- síntesis

        /// <summary>Subida corta de dos notas: confirmación de ocupar.</summary>
        private static float[] Occupy()
        {
            const float duration = 0.26f;
            float[] samples = new float[Seconds(duration)];

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float sweep = Mathf.Lerp(520f, 800f, Mathf.Clamp01(t / duration));
                float tone = Mathf.Sin(2f * Mathf.PI * sweep * t)
                             + 0.25f * Mathf.Sin(2f * Mathf.PI * sweep * 2f * t);
                samples[i] = tone * Envelope(t, 0.006f, duration, 0.9f, 0.02f);
            }

            return Normalize(samples);
        }

        /// <summary>Bajada corta de dos notas: soltar la estación.</summary>
        private static float[] Release()
        {
            const float duration = 0.26f;
            float[] samples = new float[Seconds(duration)];

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float sweep = Mathf.Lerp(800f, 520f, Mathf.Clamp01(t / duration));
                samples[i] = Mathf.Sin(2f * Mathf.PI * sweep * t) * Envelope(t, 0.006f, duration, 0.8f, 0.03f);
            }

            return Normalize(samples);
        }

        /// <summary>Alarma de dos tonos alternos, la clásica de submarino.</summary>
        private static float[] Alarm()
        {
            const float duration = 1.2f;
            float[] samples = new float[Seconds(duration)];

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                // 0.3 s de 620 Hz, 0.3 s de 870 Hz, repetido.
                float phase = Mathf.Repeat(t, 0.6f);
                float frequency = phase < 0.3f ? 620f : 870f;
                float tone = Mathf.Sin(2f * Mathf.PI * frequency * t)
                             + 0.3f * Mathf.Sin(2f * Mathf.PI * frequency * 3f * t);
                samples[i] = tone * Envelope(t, 0.02f, duration, 0.95f, 0.03f);
            }

            return Normalize(samples);
        }

        /// <summary>Ping clásico de sónar: seno agudo con cola y un eco corto.</summary>
        private static float[] SonarPing()
        {
            const float duration = 1.05f;
            float[] samples = new float[Seconds(duration)];

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float drop = Mathf.Lerp(1280f, 1180f, Mathf.Clamp01(t / 0.08f));
                float decay = Mathf.Exp(-t / 0.22f);
                float ping = Mathf.Sin(2f * Mathf.PI * drop * t) * decay;

                // Eco sutil, como el rebote del casco.
                float echoTime = t - 0.24f;
                float echo = echoTime > 0f
                    ? Mathf.Sin(2f * Mathf.PI * 1180f * echoTime) * Mathf.Exp(-echoTime / 0.18f) * 0.35f
                    : 0f;

                samples[i] = (ping + echo) * 0.7f;
            }

            return Normalize(samples);
        }

        /// <summary>Impacto del casco: golpe sordo con ruido filtrado.</summary>
        private static float[] Impact()
        {
            const float duration = 0.55f;
            float[] samples = new float[Seconds(duration)];
            float previous = 0f;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float noise = (Random.value * 2f - 1f) * Mathf.Exp(-t / 0.09f);

                // Filtro de un polo: se queda con la parte sorda del ruido.
                previous += 0.12f * (noise - previous);

                float thump = t < 0.22f
                    ? Mathf.Sin(2f * Mathf.PI * 82f * t) * Mathf.Exp(-t / 0.07f)
                    : 0f;

                samples[i] = previous * 3f + thump;
            }

            return Normalize(samples);
        }

        /// <summary>Fuga: siseo de agua a presión que se asienta.</summary>
        private static float[] Leak()
        {
            const float duration = 1.4f;
            float[] samples = new float[Seconds(duration)];
            float previous = 0f;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float noise = Random.value * 2f - 1f;
                previous += 0.32f * (noise - previous);

                float swell = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.12f))
                              * Mathf.Clamp01((duration - t) / 0.25f);
                float wobble = 1f + 0.15f * Mathf.Sin(2f * Mathf.PI * 6f * t);

                samples[i] = previous * swell * wobble;
            }

            return Normalize(samples);
        }

        /// <summary>Chapa colocada: clunk metálico corto con chasquido.</summary>
        private static float[] Repair()
        {
            const float duration = 0.34f;
            float[] samples = new float[Seconds(duration)];

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float click = t < 0.012f ? (Random.value * 2f - 1f) : 0f;
                float metal = (Mathf.Sin(2f * Mathf.PI * 230f * t)
                              + 0.6f * Mathf.Sin(2f * Mathf.PI * 341f * t))
                              * Mathf.Exp(-t / 0.07f);
                samples[i] = click * 0.6f + metal;
            }

            return Normalize(samples);
        }

        /// <summary>Victoria: arpegio mayor ascendente y acorde final.</summary>
        private static float[] Victory()
        {
            const float duration = 1.7f;
            float[] samples = new float[Seconds(duration)];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float sample = 0f;

                for (int n = 0; n < notes.Length; n++)
                {
                    float start = 0.08f + n * 0.19f;
                    float local = t - start;
                    if (local < 0f || local > 0.32f) continue;
                    sample += Mathf.Sin(2f * Mathf.PI * notes[n] * local)
                              * Mathf.Exp(-local / 0.14f) * 0.8f;
                }

                // Acorde final al terminar el arpegio.
                float chordTime = t - 0.86f;
                if (chordTime > 0f)
                {
                    float chordDecay = Mathf.Exp(-chordTime / 0.5f);
                    sample += (Mathf.Sin(2f * Mathf.PI * 1046.5f * chordTime)
                              + Mathf.Sin(2f * Mathf.PI * 1318.5f * chordTime)
                              + Mathf.Sin(2f * Mathf.PI * 1568f * chordTime)) / 3f
                              * chordDecay * 0.9f;
                }

                samples[i] = sample * Envelope(t, 0.02f, duration, 1f, 0.1f);
            }

            return Normalize(samples);
        }

        /// <summary>Derrota: tres tonos descendentes con un subgrave de casco.</summary>
        private static float[] Defeat()
        {
            const float duration = 1.9f;
            float[] samples = new float[Seconds(duration)];
            float[] notes = { 233.08f, 174.61f, 146.83f };

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SampleRate;
                float sample = 0f;

                for (int n = 0; n < notes.Length; n++)
                {
                    float start = 0.05f + n * 0.42f;
                    float local = t - start;
                    if (local < 0f || local > 0.55f) continue;
                    sample += (Mathf.Sin(2f * Mathf.PI * notes[n] * local)
                              + 0.4f * Mathf.Sin(2f * Mathf.PI * notes[n] * 0.5f * local))
                              * Mathf.Exp(-local / 0.24f) * 0.7f;
                }

                // Rumble grave apagándose: el casco se apaga.
                samples[i] = sample + Mathf.Sin(2f * Mathf.PI * 55f * t)
                              * Mathf.Exp(-t / 0.8f) * 0.25f;
            }

            return Normalize(samples);
        }

        // ------------------------------------------------------------- helpers

        /// <summary>Ataque exponencial + mantenimiento + caída final.</summary>
        private static float Envelope(float t, float attack, float duration, float sustain, float release)
        {
            float ramp = t < attack ? t / attack : 1f;
            float tail = t > duration - release ? Mathf.Clamp01((duration - t) / release) : 1f;
            return ramp * sustain * tail;
        }

        private static int Seconds(float seconds)
        {
            return Mathf.CeilToInt(seconds * SampleRate);
        }

        private static float[] Normalize(float[] samples)
        {
            float peak = 0.0001f;
            for (int i = 0; i < samples.Length; i++)
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));

            float gain = Peak / peak;
            for (int i = 0; i < samples.Length; i++)
                samples[i] *= gain;
            return samples;
        }

        private static int Write(string clipName, float[] samples)
        {
            string path = OutputFolder + "/" + clipName + ".wav";
            using (FileStream stream = new FileStream(path, FileMode.Create))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                int dataSize = samples.Length * 2;

                // Cabecera RIFF/WAVE PCM 16 bits mono.
                writer.Write("RIFF".ToCharArray());
                writer.Write(36 + dataSize);
                writer.Write("WAVE".ToCharArray());
                writer.Write("fmt ".ToCharArray());
                writer.Write(16);
                writer.Write((short)1);          // PCM
                writer.Write((short)1);          // mono
                writer.Write(SampleRate);
                writer.Write(SampleRate * 2);    // bytes por segundo
                writer.Write((short)2);          // bloque
                writer.Write((short)16);         // bits
                writer.Write("data".ToCharArray());
                writer.Write(dataSize);

                for (int i = 0; i < samples.Length; i++)
                {
                    float clamped = Mathf.Clamp(samples[i], -1f, 1f);
                    writer.Write((short)(clamped * short.MaxValue));
                }
            }

            return 1;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder("Assets/Resources", "Audio");
        }
    }
}
