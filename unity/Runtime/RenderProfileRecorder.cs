#nullable enable

using System;
using System.Linq;
using UnityEngine;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>Writes the active profile record when the game starts and after every quality level change.</summary>
    public static class RenderProfileRecorder
    {
        /// <summary>The Resources folder that holds the profile files of the build.</summary>
        public const string ResourcesFolder = "RenderProfiles";

        /// <summary>
        /// Reads the live values again and writes the record. Call it after changing a render value without changing the quality level.
        /// </summary>
        /// <returns>The record, or null when it could not be written; the reason is in the log.</returns>
        public static C2Record? Record()
        {
            try
            {
                var texts = Resources.LoadAll<TextAsset>(ResourcesFolder).Select(asset => asset.text).ToList();
                if (texts.Count == 0)
                {
                    Debug.LogWarning("render-profile: no profiles in a Resources/" + ResourcesFolder + " folder; nothing recorded.");
                    return null;
                }

                var source = new LiveRenderState();
                var recorder = new RuntimeRecorder(ProfileSet.FromTexts(texts), source, () => DateTimeOffset.UtcNow, Application.persistentDataPath, Debug.Log);
                var record = recorder.Record();
                var unmeasured = recorder.Unmeasured(source.Read());
                if (unmeasured.Count > 0)
                {
                    Debug.LogWarning("render-profile: Unity gives no live value for " + string.Join(", ", unmeasured) + "; profiles that set them cannot match.");
                }

                return record;
            }
            catch (Exception exception)
            {
                // A recorder must not stop the game; the missing record makes "check" answer not_measured.
                Debug.LogError("render-profile: not recorded. " + exception.Message);
                return null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            QualitySettings.activeQualityLevelChanged -= OnLevelChanged;
            QualitySettings.activeQualityLevelChanged += OnLevelChanged;
            Record();
        }

        private static void OnLevelChanged(int previous, int current)
        {
            Record();
        }
    }
}
