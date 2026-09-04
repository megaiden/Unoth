using UnityEngine;
using UnityEngine.Audio;

namespace Unoth.DemoGameplay.Audio
{
    /// <summary>
    /// Shared parameter names and slider helpers for UnothAudioMixer.
    /// UI sliders can pass values from 0 (muted) to 1 (full volume).
    /// </summary>
    public static class GameAudioVolume
    {
        public const string MasterParameter = "MasterVolume";
        public const string FxParameter = "FXVolume";
        public const string MusicParameter = "MusicVolume";

        private const float MutedDecibels = -80f;
        private const float MinimumLinearVolume = 0.0001f;

        public static bool SetMasterVolume(AudioMixer mixer, float normalizedVolume)
        {
            return SetNormalizedVolume(mixer, MasterParameter, normalizedVolume);
        }

        public static bool SetFxVolume(AudioMixer mixer, float normalizedVolume)
        {
            return SetNormalizedVolume(mixer, FxParameter, normalizedVolume);
        }

        public static bool SetMusicVolume(AudioMixer mixer, float normalizedVolume)
        {
            return SetNormalizedVolume(mixer, MusicParameter, normalizedVolume);
        }

        public static bool SetNormalizedVolume(
            AudioMixer mixer,
            string exposedParameter,
            float normalizedVolume
        )
        {
            if (mixer == null || string.IsNullOrEmpty(exposedParameter))
                return false;

            float clampedVolume = Mathf.Clamp01(normalizedVolume);
            float decibels = clampedVolume <= MinimumLinearVolume
                ? MutedDecibels
                : 20f * Mathf.Log10(clampedVolume);

            return mixer.SetFloat(exposedParameter, decibels);
        }
    }
}
