using Ami.BroAudio;
using Ami.BroAudio.Runtime;
using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Multi-layered spatial sound design for Asraha Tour:
    /// BroAudio pooled SFX + adaptive magic hum + world breeze ambience,
    /// plus a 44.1 kHz pink-filtered wind loop driven by AudioLowPassFilter.
    /// </summary>
    public static class TourSfx
    {
        private const int SampleRate = 44100;

        private static AudioClip jetWindLoopClip;
        private static AudioClip jetMagicHumLoopClip;
        private static AudioClip jetGrabClip;
        private static AudioClip jetDetachClip;
        private static AudioClip boostIgnitionClip;
        private static AudioClip carveWhooshClip;
        private static AudioClip boundaryWarnClip;
        private static AudioClip tourStartClip;
        private static AudioClip uiTickClip;
        private static AudioClip footstepClip;

        public static AudioClip JetWindLoop => jetWindLoopClip ??= CreatePinkWindLoop();
        public static AudioClip JetMagicHumLoop => jetMagicHumLoopClip ??= CreateMagicHumLoop();

        private static bool CanUseBroAudio(SoundID id) => SoundManager.HasInstance && id.IsValid();

        public static void ConfigureSpatialLoop(AudioSource source, AudioClip clip, float minDist, float maxDist, float doppler = 0f)
        {
            if (source == null || clip == null) return;
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0.45f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = minDist;
            source.maxDistance = maxDist;
            source.dopplerLevel = doppler;
        }

        public static IAudioPlayer StartMagicHumBro(Transform followTarget)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.magicHumLoop))
            {
                IAudioPlayer player = BroAudio.Play(bank.magicHumLoop, followTarget, 0.15f);
                player?.SetVolume(0f);
                return player;
            }
            return null;
        }

        public static IAudioPlayer StartAmbientBreeze()
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.ambientBreeze))
            {
                return BroAudio.Play(bank.ambientBreeze, 1.0f);
            }
            return null;
        }

        public static void PlayGrab(AudioSource fallbackSource, Transform origin = null)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.grab))
            {
                if (origin != null) BroAudio.Play(bank.grab, origin);
                else BroAudio.Play(bank.grab);
                return;
            }

            if (fallbackSource == null) return;
            jetGrabClip ??= CreateGripSnapClip("Sfx_TourJetGrab", 320f, 680f, 0.15f);
            fallbackSource.pitch = 1f;
            fallbackSource.PlayOneShot(jetGrabClip, 0.75f);
        }

        public static void PlayDetach(AudioSource fallbackSource, Transform origin = null)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.detach))
            {
                if (origin != null) BroAudio.Play(bank.detach, origin);
                else BroAudio.Play(bank.detach);
                return;
            }

            if (fallbackSource == null) return;
            jetDetachClip ??= CreateDetachClip();
            fallbackSource.pitch = 1f;
            fallbackSource.PlayOneShot(jetDetachClip, 0.6f);
        }

        public static void PlayBoostIgnition(AudioSource fallbackSource, Transform origin = null)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.boostIgnition))
            {
                if (origin != null) BroAudio.Play(bank.boostIgnition, origin);
                else BroAudio.Play(bank.boostIgnition);
                return;
            }

            if (fallbackSource == null) return;
            boostIgnitionClip ??= CreateBoostIgnitionClip();
            fallbackSource.pitch = 1f;
            fallbackSource.PlayOneShot(boostIgnitionClip, 0.85f);
        }

        public static void PlayEvadeDash(AudioSource fallbackSource, Transform origin = null)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.evadeDash))
            {
                if (origin != null) BroAudio.Play(bank.evadeDash, origin);
                else BroAudio.Play(bank.evadeDash);
                return;
            }

            if (fallbackSource == null) return;
            boostIgnitionClip ??= CreateBoostIgnitionClip();
            fallbackSource.pitch = 1.38f;
            fallbackSource.PlayOneShot(boostIgnitionClip, 0.72f);
        }

        public static void PlayCarveWhoosh(AudioSource fallbackSource, Transform origin, float intensity)
        {
            float clamped = Mathf.Clamp01(intensity);
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.carveWhoosh))
            {
                IAudioPlayer player = origin != null
                    ? BroAudio.Play(bank.carveWhoosh, origin)
                    : BroAudio.Play(bank.carveWhoosh);
                if (player != null)
                {
                    player.SetVolume(Mathf.Lerp(0.28f, 0.78f, clamped));
                    player.SetPitch(Mathf.Lerp(0.88f, 1.24f, clamped));
                }
                return;
            }

            if (fallbackSource == null) return;
            carveWhooshClip ??= CreateCarveWhooshClip();
            fallbackSource.pitch = Mathf.Lerp(0.88f, 1.24f, clamped);
            fallbackSource.PlayOneShot(carveWhooshClip, Mathf.Lerp(0.25f, 0.65f, clamped));
        }

        public static void PlayBoundaryWarning(AudioSource fallbackSource, Transform origin = null)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.boundaryWarn))
            {
                if (origin != null) BroAudio.Play(bank.boundaryWarn, origin);
                else BroAudio.Play(bank.boundaryWarn);
                return;
            }

            if (fallbackSource == null) return;
            boundaryWarnClip ??= CreateBoundaryWarnClip();
            fallbackSource.pitch = 1f;
            fallbackSource.PlayOneShot(boundaryWarnClip, 0.55f);
        }

        public static void PlayTourStart(AudioSource fallbackSource)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.tourStart))
            {
                BroAudio.Play(bank.tourStart);
                return;
            }

            if (fallbackSource == null) return;
            tourStartClip ??= CreateChordArpeggio("Sfx_TourStart", new[] { 440f, 554.37f, 659.25f, 880f, 1108.73f }, 0.075f, 0.72f, 5.2f, 0.26f);
            fallbackSource.pitch = 1f;
            fallbackSource.PlayOneShot(tourStartClip, 0.75f);
        }

        public static void PlayUiTick(AudioSource fallbackSource)
        {
            AsrahaTourSoundBank bank = AsrahaTourSoundBank.Instance;
            if (bank != null && CanUseBroAudio(bank.uiTick))
            {
                BroAudio.Play(bank.uiTick);
                return;
            }

            if (fallbackSource == null) return;
            uiTickClip ??= CreateGripSnapClip("Sfx_TourUiTick", 620f, 840f, 0.06f);
            fallbackSource.pitch = 1f;
            fallbackSource.PlayOneShot(uiTickClip, 0.45f);
        }

        public static void PlayFootstep(AudioSource fallbackSource, bool brisk)
        {
            if (fallbackSource == null) return;
            footstepClip ??= CreateFootstepClip();
            fallbackSource.pitch = Random.Range(brisk ? 0.98f : 0.90f, brisk ? 1.12f : 1.04f);
            fallbackSource.PlayOneShot(footstepClip, brisk ? 0.30f : 0.22f);
        }

        private static AudioClip CreateFootstepClip()
        {
            float duration = 0.095f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float smooth = 0f;
            uint seed = 0x51A7BEEFu;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) / 32768f) - 1f;
                smooth = Mathf.Lerp(smooth, white, 0.16f);
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(135f, 58f, t / duration) * t) * 0.55f;
                float grit = (white - smooth) * 0.25f + smooth * 0.45f;
                float env = Mathf.Clamp01(t / 0.008f) * Mathf.Exp(-t * 36f);
                data[i] = Mathf.Clamp((thump + grit) * env, -1f, 1f);
            }
            return BuildClip("Sfx_VillageFootstep", data);
        }

        private static AudioClip CreateGripSnapClip(string clipName, float startFreq, float endFreq, float duration)
        {
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                float env = Mathf.Sin(Mathf.PI * norm) * Mathf.Exp(-t * 14f);
                float freq = Mathf.Lerp(startFreq, endFreq, norm);
                float tone = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.6f
                           + Mathf.Sin(2f * Mathf.PI * freq * 1.5f * t) * 0.3f;
                data[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }
            return BuildClip(clipName, data);
        }

        private static AudioClip CreateDetachClip()
        {
            float duration = 0.16f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float smooth = 0f;
            uint seed = 0x91234567u;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) / 32768f) - 1f;
                smooth = Mathf.Lerp(smooth, white, 0.12f);
                float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(440f, 190f, norm) * t);
                float env = Mathf.Exp(-t * 16f);
                data[i] = Mathf.Clamp((tone * 0.42f + smooth * 0.4f) * env, -1f, 1f);
            }
            return BuildClip("Sfx_TourDetach", data);
        }

        private static AudioClip CreateBoostIgnitionClip()
        {
            float duration = 0.42f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float smooth = 0f;
            uint seed = 0xCAFEBABEu;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) / 32768f) - 1f;
                smooth = Mathf.Lerp(smooth, white, Mathf.Lerp(0.32f, 0.08f, norm));
                float sweep = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(170f, 680f, norm * norm) * t);
                float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(130f, 52f, norm) * t);
                float env = Mathf.Clamp01(norm * 13f) * Mathf.Exp(-t * 5.6f);
                data[i] = Mathf.Clamp((smooth * 0.6f + sweep * 0.35f + sub * 0.38f) * env, -1f, 1f);
            }
            return BuildClip("Sfx_TourBoostIgnition", data);
        }

        private static AudioClip CreateCarveWhooshClip()
        {
            float duration = 0.36f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float lp = 0f, prevLp = 0f;
            uint seed = 0x51519911u;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) / 32768f) - 1f;
                float cutoff = Mathf.Lerp(0.06f, 0.28f, Mathf.Sin(Mathf.PI * norm));
                lp = Mathf.Lerp(lp, white, cutoff);
                float band = lp - prevLp * 0.72f;
                prevLp = lp;
                float env = Mathf.Sin(Mathf.PI * norm) * Mathf.Exp(-t * 2.2f);
                data[i] = Mathf.Clamp(band * env * 1.45f, -1f, 1f);
            }
            return BuildClip("Sfx_TourCarveWhoosh", data);
        }

        private static AudioClip CreateBoundaryWarnClip()
        {
            float duration = 0.22f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 12f);
                float wave = Mathf.Sin(2f * Mathf.PI * 196f * t) * 0.45f
                           + Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.32f;
                data[i] = Mathf.Clamp(wave * env, -1f, 1f);
            }
            return BuildClip("Sfx_TourBoundaryWarn", data);
        }

        private static AudioClip CreatePinkWindLoop()
        {
            float duration = 2.4f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float b0 = 0f, b1 = 0f, b2 = 0f;
            uint seed = 0x12345678u;
            for (int i = 0; i < len; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) / 32768f) - 1f;
                b0 = 0.996f * b0 + white * 0.04f;
                b1 = 0.980f * b1 + white * 0.06f;
                b2 = 0.910f * b2 + white * 0.08f;
                data[i] = Mathf.Clamp((b0 + b1 * 0.7f + b2 * 0.4f) * 0.65f, -1f, 1f);
            }
            CrossfadeLoopEnds(data, 3000);
            return BuildClip("Sfx_TourJetWind", data);
        }

        private static AudioClip CreateMagicHumLoop()
        {
            float duration = 1.6f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float shimmer = 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 2.5f * t);
                float chorus = Mathf.Sin(2f * Mathf.PI * 110.5f * t) * 0.2f + Mathf.Sin(2f * Mathf.PI * 109.5f * t) * 0.2f;
                float harmonics = Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.18f
                                + Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.12f
                                + Mathf.Sin(2f * Mathf.PI * 330f * t) * 0.06f;
                data[i] = Mathf.Clamp((chorus + harmonics) * shimmer * 0.52f, -1f, 1f);
            }
            CrossfadeLoopEnds(data, 2000);
            return BuildClip("Sfx_TourJetHum", data);
        }

        private static AudioClip CreateChordArpeggio(
            string name,
            float[] notes,
            float noteStep,
            float duration,
            float decayRate,
            float amplitude)
        {
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float sample = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float nt = t - n * noteStep;
                    if (nt < 0f) continue;
                    sample += Mathf.Sin(2f * Mathf.PI * notes[n] * nt) * Mathf.Exp(-nt * decayRate) * amplitude;
                }
                data[i] = Mathf.Clamp(sample, -1f, 1f);
            }
            return BuildClip(name, data);
        }

        private static void CrossfadeLoopEnds(float[] data, int maxFade = 1200)
        {
            int fade = Mathf.Min(maxFade, data.Length / 6);
            for (int i = 0; i < fade; i++)
            {
                float w = i / (float)fade;
                data[i] = Mathf.Lerp(data[data.Length - fade + i], data[i], w);
            }
        }

        private static AudioClip BuildClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
