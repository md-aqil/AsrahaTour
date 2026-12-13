using System;
using System.IO;
using System.Text;
using Ami.BroAudio;
using Ami.BroAudio.Data;
using Ami.BroAudio.Editor;
using Ami.Extension;
using AsrahaTour.VR;
using UnityEditor;
using UnityEngine;

namespace AsrahaTour.Editor
{
    /// <summary>
    /// Generates 44.1 kHz WAV audio assets, initializes BroAudio SoundManager resources,
    /// registers BroAudio AudioEntity assets, and writes Resources/AsrahaTourSoundBank.asset.
    /// </summary>
    public static class AsrahaTourAudioBuilder
    {
        private const int SampleRate = 44100;
        private const string AudioRoot = "Assets/AsrahaTour/Audio";
        private const string ClipsFolder = AudioRoot + "/Clips";
        private const string EntitiesFolder = AudioRoot + "/Entities";
        private const string AudioAssetPath = AudioRoot + "/AsrahaTourAudio.asset";
        private const string SpatialSettingPath = AudioRoot + "/SpatialFlightSetting.asset";
        private const string SoundBankPath = "Assets/AsrahaTour/Resources/AsrahaTourSoundBank.asset";

        [MenuItem("AsrahaTour/Rebuild Audio & BroAudio Bank")]
        public static void EnsureAudioAssets()
        {
            EnsureDirectory(ClipsFolder);
            EnsureDirectory(EntitiesFolder);
            EnsureDirectory("Assets/AsrahaTour/Resources");

            // Ensure BroAudio's SoundManager.prefab & settings exist in Assets/BroAudio/Resources.
            BroUserDataGenerator.CheckAndGenerateUserData();

            // Write crisp 44.1 kHz WAV files on disk.
            WriteWav(ClipsFolder + "/sfx_magic_hum_loop.wav", GenerateMagicHumLoop());
            WriteWav(ClipsFolder + "/sfx_carve_whoosh.wav", GenerateCarveWhoosh());
            WriteWav(ClipsFolder + "/sfx_grab.wav", GenerateGrab());
            WriteWav(ClipsFolder + "/sfx_detach.wav", GenerateDetach());
            WriteWav(ClipsFolder + "/sfx_boost_ignition.wav", GenerateBoostIgnition());
            WriteWav(ClipsFolder + "/sfx_evade_dash.wav", GenerateEvadeDash());
            WriteWav(ClipsFolder + "/sfx_boundary_warn.wav", GenerateBoundaryWarn());
            WriteWav(ClipsFolder + "/sfx_tour_start.wav", GenerateTourStart());
            WriteWav(ClipsFolder + "/sfx_ui_tick.wav", GenerateUiTick());
            WriteWav(ClipsFolder + "/amb_village_breeze.wav", GenerateAmbientBreeze());

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            AudioAsset audioAsset = AssetDatabase.LoadAssetAtPath<AudioAsset>(AudioAssetPath);
            if (audioAsset == null)
            {
                audioAsset = ScriptableObject.CreateInstance<AudioAsset>();
                audioAsset.AssetName = "AsrahaTourAudio";
                AssetDatabase.CreateAsset(audioAsset, AudioAssetPath);
            }

            SpatialSetting spatialSetting = CreateOrUpdateSpatialSetting();

            AsrahaTourSoundBank bank = AssetDatabase.LoadAssetAtPath<AsrahaTourSoundBank>(SoundBankPath);
            if (bank == null)
            {
                bank = ScriptableObject.CreateInstance<AsrahaTourSoundBank>();
                AssetDatabase.CreateAsset(bank, SoundBankPath);
            }

            bank.magicHumLoop = RegisterEntity(audioAsset, "Tour_MagicHum", ClipsFolder + "/sfx_magic_hum_loop.wav", BroAudioType.SFX, true, true, 0.72f, 0f, spatialSetting);
            bank.carveWhoosh = RegisterEntity(audioAsset, "Tour_CarveWhoosh", ClipsFolder + "/sfx_carve_whoosh.wav", BroAudioType.SFX, false, false, 0.8f, 0.12f, spatialSetting);
            bank.ambientBreeze = RegisterEntity(audioAsset, "Tour_AmbientBreeze", ClipsFolder + "/amb_village_breeze.wav", BroAudioType.Ambience, true, true, 0.45f, 0f, null);
            bank.grab = RegisterEntity(audioAsset, "Tour_Grab", ClipsFolder + "/sfx_grab.wav", BroAudioType.SFX, false, false, 0.85f, 0.05f, spatialSetting);
            bank.detach = RegisterEntity(audioAsset, "Tour_Detach", ClipsFolder + "/sfx_detach.wav", BroAudioType.SFX, false, false, 0.75f, 0.05f, spatialSetting);
            bank.boostIgnition = RegisterEntity(audioAsset, "Tour_BoostIgnition", ClipsFolder + "/sfx_boost_ignition.wav", BroAudioType.SFX, false, false, 0.9f, 0.06f, spatialSetting);
            bank.evadeDash = RegisterEntity(audioAsset, "Tour_EvadeDash", ClipsFolder + "/sfx_evade_dash.wav", BroAudioType.SFX, false, false, 0.85f, 0.08f, spatialSetting);
            bank.boundaryWarn = RegisterEntity(audioAsset, "Tour_BoundaryWarn", ClipsFolder + "/sfx_boundary_warn.wav", BroAudioType.SFX, false, false, 0.65f, 0.04f, spatialSetting);
            bank.tourStart = RegisterEntity(audioAsset, "Tour_Start", ClipsFolder + "/sfx_tour_start.wav", BroAudioType.UI, false, false, 0.8f, 0f, null);
            bank.uiTick = RegisterEntity(audioAsset, "Tour_UiTick", ClipsFolder + "/sfx_ui_tick.wav", BroAudioType.UI, false, false, 0.65f, 0.05f, null);

            EditorUtility.SetDirty(audioAsset);
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            Debug.Log("[AsrahaTourAudioBuilder] BroAudio bank & 44.1 kHz flight audio ready.");
        }

        private static SpatialSetting CreateOrUpdateSpatialSetting()
        {
            SpatialSetting setting = AssetDatabase.LoadAssetAtPath<SpatialSetting>(SpatialSettingPath);
            if (setting == null)
            {
                setting = ScriptableObject.CreateInstance<SpatialSetting>();
                AssetDatabase.CreateAsset(setting, SpatialSettingPath);
            }

            setting.MinDistance = 1f;
            setting.MaxDistance = 24f;
            setting.DopplerLevel = 0.25f;
            setting.RolloffMode = AudioRolloffMode.Logarithmic;
            setting.SpatialBlend = AnimationCurve.Constant(0f, 1f, 0.7f);
            EditorUtility.SetDirty(setting);
            return setting;
        }

        private static SoundID RegisterEntity(
            AudioAsset parentAsset,
            string entityName,
            string wavPath,
            BroAudioType audioType,
            bool loop,
            bool seamless,
            float volume,
            float pitchRandomRange,
            SpatialSetting spatial)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(wavPath);
            string entityPath = $"{EntitiesFolder}/{entityName}.asset";

            AudioEntity entity = AssetDatabase.LoadAssetAtPath<AudioEntity>(entityPath);
            if (entity == null)
            {
                entity = AudioEntity.CreateNewInstance(parentAsset, entityName, audioType);
                AssetDatabase.CreateAsset(entity, entityPath);
            }

            SerializedObject so = new SerializedObject(entity);
            so.Update();

            SetBackingField(so, nameof(AudioEntity.AudioAsset), p => p.objectReferenceValue = parentAsset);
            SetBackingField(so, nameof(AudioEntity.AudioType), p => p.intValue = (int)audioType);
            SetBackingField(so, nameof(AudioEntity.MasterVolume), p => p.floatValue = volume);
            SetBackingField(so, nameof(AudioEntity.Loop), p => p.boolValue = loop);
            SetBackingField(so, nameof(AudioEntity.SeamlessLoop), p => p.boolValue = seamless);
            SetBackingField(so, nameof(AudioEntity.Pitch), p => p.floatValue = 1f);
            SetBackingField(so, nameof(AudioEntity.PitchRandomRange), p => p.floatValue = pitchRandomRange);
            SetBackingField(so, nameof(AudioEntity.RandomFlags), p => p.intValue = pitchRandomRange > 0f ? (int)RandomFlag.Pitch : 0);
            SetBackingField(so, nameof(AudioEntity.SpatialSetting), p => p.objectReferenceValue = spatial);

            SerializedProperty clipsProp = so.FindProperty(nameof(AudioEntity.Clips));
            if (clipsProp != null)
            {
                clipsProp.arraySize = 1;
                SerializedProperty elem = clipsProp.GetArrayElementAtIndex(0);
                SerializedProperty clipProp = elem.FindPropertyRelative(BroAudioClip.NameOf.AudioClip);
                if (clipProp != null) clipProp.objectReferenceValue = clip;

                SerializedProperty volProp = elem.FindPropertyRelative(nameof(BroAudioClip.Volume));
                if (volProp != null) volProp.floatValue = 1f;

                SerializedProperty endProp = elem.FindPropertyRelative(nameof(BroAudioClip.EndPosition));
                if (endProp != null && clip != null) endProp.floatValue = clip.length;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(entity);
            return new SoundID(entity);
        }

        private static void SetBackingField(SerializedObject so, string propName, Action<SerializedProperty> setter)
        {
            SerializedProperty prop = so.FindProperty(EditorScriptingExtension.GetBackingFieldName(propName));
            if (prop != null) setter(prop);
        }

        private static float[] GenerateMagicHumLoop()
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
                data[i] = Mathf.Clamp((chorus + harmonics) * shimmer * 0.55f, -1f, 1f);
            }
            CrossfadeLoopEnds(data, 2000);
            return data;
        }

        private static float[] GenerateCarveWhoosh()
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
            return data;
        }

        private static float[] GenerateGrab()
        {
            float duration = 0.16f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(190f, 85f, norm) * t) * Mathf.Exp(-t * 28f) * 0.55f;
                float chime = (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 740f, norm) * t) * 0.4f
                             + Mathf.Sin(2f * Mathf.PI * 1080f * t) * 0.2f) * Mathf.Exp(-t * 16f);
                data[i] = Mathf.Clamp(thump + chime, -1f, 1f);
            }
            return data;
        }

        private static float[] GenerateDetach()
        {
            float duration = 0.18f;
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
                float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(460f, 195f, norm) * t);
                float env = Mathf.Exp(-t * 15f);
                data[i] = Mathf.Clamp((tone * 0.4f + smooth * 0.45f) * env, -1f, 1f);
            }
            return data;
        }

        private static float[] GenerateBoostIgnition()
        {
            float duration = 0.44f;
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
                smooth = Mathf.Lerp(smooth, white, Mathf.Lerp(0.35f, 0.08f, norm));
                float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(135f, 52f, norm) * t) * 0.45f;
                float turbine = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(180f, 720f, norm * norm) * t) * 0.35f;
                float env = Mathf.Clamp01(norm * 14f) * Mathf.Exp(-t * 5.2f);
                data[i] = Mathf.Clamp((smooth * 0.65f + sub + turbine) * env, -1f, 1f);
            }
            return data;
        }

        private static float[] GenerateEvadeDash()
        {
            float duration = 0.26f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float smooth = 0f;
            uint seed = 0x2468ACE0u;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) / 32768f) - 1f;
                smooth = Mathf.Lerp(smooth, white, 0.25f);
                float snap = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(620f, 240f, norm) * t) * 0.35f;
                float env = Mathf.Clamp01(norm * 18f) * Mathf.Exp(-t * 9.5f);
                data[i] = Mathf.Clamp((smooth * 0.7f + snap) * env, -1f, 1f);
            }
            return data;
        }

        private static float[] GenerateBoundaryWarn()
        {
            float duration = 0.22f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 12f);
                float wave = Mathf.Sin(2f * Mathf.PI * 196f * t) * 0.45f + Mathf.Sin(2f * Mathf.PI * 293.66f * t) * 0.32f;
                data[i] = Mathf.Clamp(wave * env, -1f, 1f);
            }
            return data;
        }

        private static float[] GenerateTourStart()
        {
            float[] notes = { 440f, 554.37f, 659.25f, 880f, 1108.73f };
            float duration = 0.75f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float sample = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float nt = t - n * 0.075f;
                    if (nt < 0f) continue;
                    sample += Mathf.Sin(2f * Mathf.PI * notes[n] * nt) * Mathf.Exp(-nt * 5.2f) * 0.26f;
                }
                data[i] = Mathf.Clamp(sample, -1f, 1f);
            }
            return data;
        }

        private static float[] GenerateUiTick()
        {
            float duration = 0.06f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                float norm = t / duration;
                float env = Mathf.Sin(Mathf.PI * norm) * Mathf.Exp(-t * 28f);
                float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(680f, 920f, norm) * t) * 0.7f;
                data[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }
            return data;
        }

        private static float[] GenerateAmbientBreeze()
        {
            float duration = 3.2f;
            int len = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[len];
            float b0 = 0f, b1 = 0f, b2 = 0f;
            uint seed = 0x13572468u;
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)SampleRate;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed >> 16) / 32768f) - 1f;
                b0 = 0.996f * b0 + white * 0.025f;
                b1 = 0.985f * b1 + white * 0.035f;
                b2 = 0.94f * b2 + white * 0.045f;
                float gust = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (t / duration) * 2f);
                data[i] = Mathf.Clamp((b0 + b1 * 0.6f + b2 * 0.25f) * gust * 0.55f, -1f, 1f);
            }
            CrossfadeLoopEnds(data, 4000);
            return data;
        }

        private static void CrossfadeLoopEnds(float[] data, int maxFade)
        {
            int fade = Mathf.Min(maxFade, data.Length / 6);
            for (int i = 0; i < fade; i++)
            {
                float w = i / (float)fade;
                data[i] = Mathf.Lerp(data[data.Length - fade + i], data[i], w);
            }
        }

        private static void WriteWav(string path, float[] samples)
        {
            using FileStream fs = File.Create(path);
            using BinaryWriter bw = new BinaryWriter(fs);

            int dataBytes = samples.Length * 2;
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataBytes);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(SampleRate);
            bw.Write(SampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataBytes);

            for (int i = 0; i < samples.Length; i++)
            {
                short s = (short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), -32768, 32767);
                bw.Write(s);
            }
        }

        private static void EnsureDirectory(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
