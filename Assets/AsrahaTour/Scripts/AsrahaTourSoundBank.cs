using Ami.BroAudio;
using UnityEngine;

namespace AsrahaTour.VR
{
    /// <summary>
    /// Holds BroAudio SoundID references for AsrahaTour flight, UI, and spatial ambience.
    /// Loaded from Resources/AsrahaTourSoundBank at runtime.
    /// </summary>
    public class AsrahaTourSoundBank : ScriptableObject
    {
        private const string ResourcePath = "AsrahaTourSoundBank";
        private static AsrahaTourSoundBank cachedInstance;

        public static AsrahaTourSoundBank Instance
        {
            get
            {
                if (cachedInstance == null)
                {
                    cachedInstance = Resources.Load<AsrahaTourSoundBank>(ResourcePath);
                }
                return cachedInstance;
            }
        }

        [Header("Flight Loops & Layers")]
        public SoundID magicHumLoop;
        public SoundID carveWhoosh;
        public SoundID ambientBreeze;

        [Header("Broom & Flight One-Shots")]
        public SoundID grab;
        public SoundID detach;
        public SoundID boostIgnition;
        public SoundID evadeDash;
        public SoundID boundaryWarn;

        [Header("Tour & UI")]
        public SoundID tourStart;
        public SoundID uiTick;
    }
}
