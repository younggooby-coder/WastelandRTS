using System;
using UnityEngine;

namespace Wasteland
{
    /// <summary>
    /// Player audio settings, saved in PlayerPrefs. Master (and Muted) drive AudioListener.volume, so they cover
    /// every sound in the game; Effects and Ambience scale GameAudio's own world sounds and background beds.
    /// Wire options-menu sliders straight to these properties; Changed fires after any change.
    /// </summary>
    public static class AudioSettingsStore
    {
        const string MasterKey = "Wasteland.Audio.Master";
        const string EffectsKey = "Wasteland.Audio.Effects";
        const string AmbienceKey = "Wasteland.Audio.Ambience";
        const string MutedKey = "Wasteland.Audio.Muted";

        static bool loaded;
        static float master = 0.8f, effects = 1f, ambience = 0.7f;
        static bool muted;

        /// <summary>Raised after any setting changes (already applied to AudioListener.volume).</summary>
        public static event Action Changed;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            master = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, 0.8f));
            effects = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, 1f));
            ambience = Mathf.Clamp01(PlayerPrefs.GetFloat(AmbienceKey, 0.7f));
            muted = PlayerPrefs.GetInt(MutedKey, 0) != 0;
        }

        /// <summary>0..1, everything.</summary>
        public static float Master
        {
            get { Load(); return master; }
            set { Load(); master = Mathf.Clamp01(value); PlayerPrefs.SetFloat(MasterKey, master); Apply(); }
        }

        /// <summary>0..1, combat, unit, building and alert sounds.</summary>
        public static float Effects
        {
            get { Load(); return effects; }
            set { Load(); effects = Mathf.Clamp01(value); PlayerPrefs.SetFloat(EffectsKey, effects); Apply(); }
        }

        /// <summary>0..1, wind bed and geiger crackle.</summary>
        public static float Ambience
        {
            get { Load(); return ambience; }
            set { Load(); ambience = Mathf.Clamp01(value); PlayerPrefs.SetFloat(AmbienceKey, ambience); Apply(); }
        }

        public static bool Muted
        {
            get { Load(); return muted; }
            set { Load(); muted = value; PlayerPrefs.SetInt(MutedKey, muted ? 1 : 0); PlayerPrefs.Save(); Apply(); }
        }

        public static void ToggleMute() => Muted = !Muted;

        /// <summary>The listener volume actually in use.</summary>
        public static float EffectiveMaster => Muted ? 0f : Master;

        /// <summary>Pushes the settings to Unity's listener and tells listeners. Safe to call any time.</summary>
        public static void Apply()
        {
            Load();
            AudioListener.volume = EffectiveMaster;
            Changed?.Invoke();
        }

        /// <summary>Writes the settings to disk now (Unity also saves PlayerPrefs on quit).</summary>
        public static void Flush() => PlayerPrefs.Save();
    }
}
