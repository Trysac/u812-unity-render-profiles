#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>One planned change of an asset field.</summary>
    public sealed class AssetChange
    {
        internal AssetChange(string path, string field, string oldValue, string newValue)
        {
            Path = path;
            Field = field;
            Old = oldValue;
            New = newValue;
        }

        /// <summary>Gets the asset path relative to the project root.</summary>
        public string Path { get; }

        /// <summary>Gets the flat field name.</summary>
        public string Field { get; }

        /// <summary>Gets the old value text.</summary>
        public string Old { get; }

        /// <summary>Gets the new value text.</summary>
        public string New { get; }
    }

    /// <summary>A file with its SHA-256.</summary>
    public sealed class AppliedFile
    {
        internal AppliedFile(string path, string sha256)
        {
            Path = path;
            Sha256 = sha256;
        }

        /// <summary>Gets the path relative to the project root.</summary>
        public string Path { get; }

        /// <summary>Gets the SHA-256 (hex).</summary>
        public string Sha256 { get; }
    }

    /// <summary>Result of an apply.</summary>
    public sealed class ApplyResult
    {
        internal ApplyResult(string? backupId, IReadOnlyList<AppliedFile> files, IReadOnlyList<AssetChange> changes)
        {
            BackupId = backupId;
            Files = files;
            Changes = changes;
        }

        /// <summary>Gets the backup id, null when nothing had to change.</summary>
        public string? BackupId { get; }

        /// <summary>Gets the saved previous state of every touched file, with its sha256.</summary>
        public IReadOnlyList<AppliedFile> Files { get; }

        /// <summary>Gets the applied changes.</summary>
        public IReadOnlyList<AssetChange> Changes { get; }
    }

    /// <summary>Result of a revert.</summary>
    public sealed class RevertResult
    {
        internal RevertResult(string backupId, IReadOnlyList<AppliedFile> files)
        {
            BackupId = backupId;
            Files = files;
        }

        /// <summary>Gets the reverted backup id.</summary>
        public string BackupId { get; }

        /// <summary>Gets the restored files with their sha256 after the restore.</summary>
        public IReadOnlyList<AppliedFile> Files { get; }
    }

    /// <summary>Plans, applies and reverts a profile on Unity asset files (text YAML). Never deletes assets and never adds a quality level.</summary>
    public static class ProfileApplier
    {
        /// <summary>Quality settings asset, relative to the project root.</summary>
        public const string QualitySettingsPath = "ProjectSettings/QualitySettings.asset";

        /// <summary>Backup directory, relative to the project root.</summary>
        public const string BackupDirectory = ".render-profiles/backups";

        private const long MaxAssetBytes = 16L * 1024 * 1024;
        private const int MaxBackups = 9999;

        private static readonly UTF8Encoding Strict = new(false, true);
        private static readonly UTF8Encoding Lenient = new(false);
        private static readonly Regex BackupName = new(@"\A[0-9]{1,4}\.bak\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        private static readonly Regex ShaPattern = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        /// <summary>Lists the changes a profile would make; modifies nothing.</summary>
        /// <param name="root">The Unity project root.</param>
        /// <param name="profile">The profile.</param>
        /// <returns>The changes.</returns>
        public static IReadOnlyList<AssetChange> Plan(string root, Profile profile)
        {
            EnsureRoot(root);
            var files = new Dictionary<string, string[]>(StringComparer.Ordinal);
            return BuildEdits(root, profile, files).Select(e => e.Change).ToList();
        }

        /// <summary>Saves the previous state of every touched file (with sha256), then writes the changes.</summary>
        /// <param name="root">The Unity project root.</param>
        /// <param name="profile">The profile.</param>
        /// <returns>The result.</returns>
        public static ApplyResult Apply(string root, Profile profile)
        {
            EnsureRoot(root);
            var files = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var edits = BuildEdits(root, profile, files);
            if (edits.Count == 0)
            {
                return new ApplyResult(null, new List<AppliedFile>(), new List<AssetChange>());
            }
            var paths = edits.Select(e => e.Path).Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToList();
            var backupRoot = ResolveInside(root, BackupDirectory);
            Directory.CreateDirectory(backupRoot);
            var id = NextBackupId(backupRoot);
            var directory = Path.Combine(backupRoot, id);
            Directory.CreateDirectory(directory);
            var saved = new List<AppliedFile>();
            var manifest = new StringBuilder();
            manifest.Append("{\"profile\":").Append(Json.Quote(profile.Name)).Append(",\"files\":[");
            for (var i = 0; i < paths.Count; i++)
            {
                var bytes = File.ReadAllBytes(ResolveInside(root, paths[i]));
                var sha = Checksum.Sha256Hex(bytes);
                var backupName = Files.Invariant(i) + ".bak";
                File.WriteAllBytes(Path.Combine(directory, backupName), bytes);
                saved.Add(new AppliedFile(paths[i], sha));
                if (i > 0)
                {
                    manifest.Append(',');
                }
                manifest.Append("{\"path\":").Append(Json.Quote(paths[i]))
                    .Append(",\"sha256\":").Append(Json.Quote(sha))
                    .Append(",\"backup\":").Append(Json.Quote(backupName)).Append('}');
            }
            manifest.Append("]}");
            File.WriteAllText(Path.Combine(directory, "manifest.json"), manifest.ToString(), Lenient);
            foreach (var path in paths)
            {
                var lines = files[path];
                foreach (var edit in edits)
                {
                    if (string.Equals(edit.Path, path, StringComparison.Ordinal))
                    {
                        lines[edit.Line] = edit.NewLine;
                    }
                }
                File.WriteAllBytes(ResolveInside(root, path), Lenient.GetBytes(string.Join("\n", lines)));
            }
            return new ApplyResult(id, saved, edits.Select(e => e.Change).ToList());
        }

        /// <summary>Restores the files of the latest backup that was not reverted yet.</summary>
        /// <param name="root">The Unity project root.</param>
        /// <returns>The result.</returns>
        /// <exception cref="RenderProfileException">Codes "no-backup" and "backup-corrupt".</exception>
        public static RevertResult Revert(string root)
        {
            EnsureRoot(root);
            var backupRoot = ResolveInside(root, BackupDirectory);
            string? latestDirectory = null;
            var latest = 0;
            if (Directory.Exists(backupRoot))
            {
                foreach (var directory in Directory.GetDirectories(backupRoot))
                {
                    if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                        && number > latest
                        && !File.Exists(Path.Combine(directory, "reverted.txt")))
                    {
                        latest = number;
                        latestDirectory = directory;
                    }
                }
            }
            if (latestDirectory is null)
            {
                throw new RenderProfileException("no-backup", "There is no backup to revert.");
            }
            var entries = ReadManifest(latestDirectory);
            var contents = new List<byte[]>();
            foreach (var entry in entries)
            {
                var backupFile = Path.Combine(latestDirectory, entry.Backup);
                if (!File.Exists(backupFile))
                {
                    throw new RenderProfileException("backup-corrupt", "A backup file is missing.");
                }
                var bytes = File.ReadAllBytes(backupFile);
                if (!string.Equals(Checksum.Sha256Hex(bytes), entry.Sha, StringComparison.Ordinal))
                {
                    throw new RenderProfileException("backup-corrupt", "A backup file does not match its sha256.");
                }
                contents.Add(bytes);
            }
            var restored = new List<AppliedFile>();
            for (var i = 0; i < entries.Count; i++)
            {
                var target = ResolveInside(root, entries[i].Path);
                File.WriteAllBytes(target, contents[i]);
                restored.Add(new AppliedFile(entries[i].Path, Checksum.Sha256Hex(File.ReadAllBytes(target))));
            }
            File.WriteAllText(Path.Combine(latestDirectory, "reverted.txt"), "reverted\n", Lenient);
            return new RevertResult(latest.ToString("D4", CultureInfo.InvariantCulture), restored);
        }

        private static List<ManifestEntry> ReadManifest(string directory)
        {
            var file = Path.Combine(directory, "manifest.json");
            if (!File.Exists(file))
            {
                throw new RenderProfileException("backup-corrupt", "The backup manifest is missing.");
            }
            var entries = new List<ManifestEntry>();
            if (Json.Parse(Files.ReadText(file, Json.MaxTextLength)) is not Dictionary<string, object?> root
                || root.GetValueOrDefault("files") is not List<object?> list
                || list.Count == 0)
            {
                throw new RenderProfileException("backup-corrupt", "The backup manifest is invalid.");
            }
            foreach (var item in list)
            {
                if (item is not Dictionary<string, object?> map
                    || map.GetValueOrDefault("path") is not string path
                    || map.GetValueOrDefault("sha256") is not string sha
                    || map.GetValueOrDefault("backup") is not string backup
                    || !ShaPattern.IsMatch(sha)
                    || !BackupName.IsMatch(backup))
                {
                    throw new RenderProfileException("backup-corrupt", "The backup manifest is invalid.");
                }
                entries.Add(new ManifestEntry(path, sha, backup));
            }
            return entries;
        }

        private static string NextBackupId(string backupRoot)
        {
            var max = 0;
            foreach (var directory in Directory.GetDirectories(backupRoot))
            {
                if (int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > max)
                {
                    max = number;
                }
            }
            if (max >= MaxBackups)
            {
                throw new RenderProfileException("too-many-backups", "The backup limit was reached.");
            }
            return (max + 1).ToString("D4", CultureInfo.InvariantCulture);
        }

        private static void EnsureRoot(string root)
        {
            if (!Directory.Exists(root))
            {
                throw new RenderProfileException("root-missing", "The project root was not found.");
            }
        }

        private static string ResolveInside(string root, string relative)
        {
            if (string.IsNullOrEmpty(relative)
                || relative.Contains('\\')
                || relative.Contains('\0')
                || Path.IsPathRooted(relative)
                || relative.Split('/').Contains(".."))
            {
                throw new RenderProfileException("path-escape", "Asset path must be relative and stay inside the project.");
            }
            var rootFull = Path.GetFullPath(root);
            var full = Path.GetFullPath(Path.Combine(rootFull, relative));
            var prefix = rootFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? rootFull : rootFull + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new RenderProfileException("path-escape", "Asset path must stay inside the project.");
            }
            return full;
        }

        private static string[] Load(string root, string relative, Dictionary<string, string[]> files)
        {
            if (files.TryGetValue(relative, out var cached))
            {
                return cached;
            }
            var full = ResolveInside(root, relative);
            var info = new FileInfo(full);
            if (!info.Exists)
            {
                throw new RenderProfileException("asset-missing", "Asset not found: " + relative);
            }
            if (info.Length > MaxAssetBytes)
            {
                throw new RenderProfileException("too-large", "Asset is too large: " + relative);
            }
            string text;
            try
            {
                text = Strict.GetString(File.ReadAllBytes(full));
            }
            catch (DecoderFallbackException)
            {
                throw new RenderProfileException("asset-unreadable", "Asset is not UTF-8 text: " + relative);
            }
            var lines = text.Split('\n');
            files[relative] = lines;
            return lines;
        }

        private static List<PlannedEdit> BuildEdits(string root, Profile profile, Dictionary<string, string[]> files)
        {
            var edits = new List<PlannedEdit>();
            var quality = new List<ProfileValue>();
            var urp = new List<ProfileValue>();
            foreach (var value in profile.Values.Values)
            {
                if (value.Name.StartsWith("quality.", StringComparison.Ordinal))
                {
                    quality.Add(value);
                }
                else
                {
                    urp.Add(value);
                }
            }
            if (profile.QualityLevel is not null)
            {
                var lines = Load(root, QualitySettingsPath, files);
                FindLevel(lines, profile.QualityLevel, out var start, out var end);
                foreach (var value in quality)
                {
                    AddEdit(edits, lines, QualitySettingsPath, value, value.Name.Substring(8), "    ", start, end);
                }
            }
            else if (quality.Count > 0)
            {
                throw new RenderProfileException("no-quality-level", "Profile '" + profile.Name + "' sets quality fields but names no qualityLevel.");
            }
            if (urp.Count > 0)
            {
                if (profile.UrpAsset is null)
                {
                    throw new RenderProfileException("no-urp-asset", "Profile '" + profile.Name + "' sets urp fields but names no urpAsset.");
                }
                var lines = Load(root, profile.UrpAsset, files);
                foreach (var value in urp)
                {
                    AddEdit(edits, lines, profile.UrpAsset, value, UrpFields.Key(value.Name.Substring(4)), "  ", 0, lines.Length);
                }
            }
            return edits;
        }

        private static void FindLevel(string[] lines, string level, out int start, out int end)
        {
            var inSection = false;
            var blockStart = -1;
            var blocks = new List<int[]>();
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd('\r');
                if (!inSection)
                {
                    inSection = line.TrimEnd() == "  m_QualitySettings:";
                    continue;
                }
                if (line.StartsWith("  - ", StringComparison.Ordinal))
                {
                    if (blockStart >= 0)
                    {
                        blocks.Add(new[] { blockStart, i });
                    }
                    blockStart = i;
                }
                else if (!line.StartsWith("    ", StringComparison.Ordinal))
                {
                    break;
                }
            }
            if (inSection && blockStart >= 0)
            {
                var last = blockStart + 1;
                while (last < lines.Length && (lines[last].StartsWith("    ", StringComparison.Ordinal)))
                {
                    last++;
                }
                blocks.Add(new[] { blockStart, last });
            }
            foreach (var block in blocks)
            {
                for (var i = block[0]; i < block[1]; i++)
                {
                    if (string.Equals(lines[i].TrimEnd('\r'), "    name: " + level, StringComparison.Ordinal))
                    {
                        start = block[0];
                        end = block[1];
                        return;
                    }
                }
            }
            throw new RenderProfileException("quality-level-missing", "Quality level '" + level + "' does not exist; no level is added.");
        }

        private static void AddEdit(List<PlannedEdit> edits, string[] lines, string path, ProfileValue value, string key, string indent, int start, int end)
        {
            var prefix = indent + key + ":";
            var index = -1;
            for (var i = start; i < end; i++)
            {
                var line = lines[i].TrimEnd('\r');
                if (line.StartsWith(prefix, StringComparison.Ordinal) && (line.Length == prefix.Length || line[prefix.Length] == ' '))
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
            {
                throw new RenderProfileException("field-missing", "Field '" + value.Name + "' was not found in " + path);
            }
            var oldText = lines[index].TrimEnd('\r').Substring(prefix.Length).Trim();
            var newText = YamlText(value);
            if (SameValue(value, oldText, newText))
            {
                return;
            }
            var ending = lines[index].EndsWith('\r') ? "\r" : string.Empty;
            edits.Add(new PlannedEdit(path, index, indent + key + ": " + newText + ending, new AssetChange(path, value.Name, oldText, newText)));
        }

        private static string YamlText(ProfileValue value)
        {
            switch (value.Kind)
            {
                case ValueKind.Flag:
                    return (bool)value.Value ? "1" : "0";
                case ValueKind.Number:
                    return Json.FormatNumber((double)value.Value);
                default:
                    var text = (string)value.Value;
                    if (text.Contains('\n') || text.Contains('\r'))
                    {
                        throw new RenderProfileException("invalid-value", "Value '" + value.Name + "' must not contain a line break.");
                    }
                    return text;
            }
        }

        private static bool SameValue(ProfileValue value, string oldText, string newText)
        {
            if (value.Kind == ValueKind.Number
                && double.TryParse(oldText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed == (double)value.Value;
            }
            return string.Equals(oldText, newText, StringComparison.Ordinal);
        }

        private sealed class PlannedEdit
        {
            public PlannedEdit(string path, int line, string newLine, AssetChange change)
            {
                Path = path;
                Line = line;
                NewLine = newLine;
                Change = change;
            }

            public string Path { get; }

            public int Line { get; }

            public string NewLine { get; }

            public AssetChange Change { get; }
        }

        private sealed class ManifestEntry
        {
            public ManifestEntry(string path, string sha, string backup)
            {
                Path = path;
                Sha = sha;
                Backup = backup;
            }

            public string Path { get; }

            public string Sha { get; }

            public string Backup { get; }
        }
    }
}
