#nullable enable

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>Read-only menu. Use the command, with the editor closed, to apply or revert a profile.</summary>
    internal static class RenderProfilesMenu
    {
        private const string Root = "Tools/Render Profiles/";

        [MenuItem(Root + "List Profiles and Pending Changes")]
        private static void List()
        {
            try
            {
                var texts = Resources.LoadAll<TextAsset>(RenderProfileRecorder.ResourcesFolder).Select(asset => asset.text).ToList();
                if (texts.Count == 0)
                {
                    Debug.LogWarning("render-profile: no profiles in a Resources/" + RenderProfileRecorder.ResourcesFolder + " folder.");
                    return;
                }

                var root = Path.GetDirectoryName(Application.dataPath)!;
                foreach (var profile in ProfileSet.FromTexts(texts).Profiles)
                {
                    Debug.Log(Describe(root, profile));
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("render-profile: " + exception.Message);
            }
        }

        [MenuItem(Root + "Record Live Values")]
        private static void Record()
        {
            RenderProfileRecorder.Record();
        }

        internal static string Describe(string root, Profile profile)
        {
            var title = profile.Name + " (quality level " + (profile.QualityLevel ?? "none") + ")";
            try
            {
                var changes = ProfileApplier.Plan(root, profile);
                return changes.Count == 0
                    ? title + ": no pending changes."
                    : title + ":\n" + string.Join("\n", changes.Select(change => change.Path + " " + change.Field + ": " + change.Old + " -> " + change.New));
            }
            catch (Exception exception)
            {
                // One profile that cannot be applied must not hide the others.
                return title + ": cannot be applied. " + exception.Message;
            }
        }
    }
}
