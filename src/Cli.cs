using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Trysac.UnityRenderProfiles;

/// <summary>Command line front end: list, diff, apply, revert and check. Exit codes: 0 pass, 1 findings, 2 usage or configuration, 3 not measured.</summary>
public static class Cli
{
    private const string Usage = "usage: list --profiles DIR | diff A B --profiles DIR | apply NAME --profiles DIR --root DIR [--apply] | revert --root DIR | check --profiles DIR --expected NAME --record FILE";

    private static readonly HashSet<string> ValueOptions = new(StringComparer.Ordinal) { "--profiles", "--root", "--expected", "--record" };

    /// <summary>Runs a command.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        try
        {
            return Dispatch(args, output);
        }
        catch (RenderProfileException ex)
        {
            error.WriteLine("error[" + ex.Code + "]: " + ex.Message);
            if (ex.Code == "usage")
            {
                error.WriteLine(Usage);
            }
            return 2;
        }
        catch (IOException)
        {
            error.WriteLine("error[io]: a file could not be read or written.");
            return 2;
        }
        catch (UnauthorizedAccessException)
        {
            error.WriteLine("error[io]: access to a file was denied.");
            return 2;
        }
    }

    private static int Dispatch(IReadOnlyList<string> args, TextWriter output)
    {
        if (args.Count == 0)
        {
            throw UsageError("A command is required.");
        }
        var options = ParseOptions(args);
        switch (args[0])
        {
            case "list":
                return RunList(options, output);
            case "diff":
                return RunDiff(options, output);
            case "apply":
                return RunApply(options, output);
            case "revert":
                return RunRevert(options, output);
            case "check":
                return RunCheck(options, output);
            default:
                throw UsageError("Unknown command: " + args[0]);
        }
    }

    private static RenderProfileException UsageError(string message)
    {
        return new RenderProfileException("usage", message);
    }

    private static Options ParseOptions(IReadOnlyList<string> args)
    {
        var options = new Options();
        for (var i = 1; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg == "--apply")
            {
                options.HasApply = true;
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (!ValueOptions.Contains(arg))
                {
                    throw UsageError("Unknown option: " + arg);
                }
                if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    throw UsageError("Option " + arg + " needs a value.");
                }
                if (!options.Values.TryAdd(arg, args[i + 1]))
                {
                    throw UsageError("Option " + arg + " is given twice.");
                }
                i++;
            }
            else
            {
                options.Positional.Add(arg);
            }
        }
        return options;
    }

    private static void Expect(Options options, int positional, bool allowApply, params string[] allowed)
    {
        if (options.Positional.Count != positional)
        {
            throw UsageError("Wrong number of arguments.");
        }
        if (options.HasApply && !allowApply)
        {
            throw UsageError("--apply is not valid here.");
        }
        foreach (var key in options.Values.Keys)
        {
            if (!allowed.Contains(key))
            {
                throw UsageError("Option " + key + " is not valid here.");
            }
        }
    }

    private static string Require(Options options, string name)
    {
        if (!options.Values.TryGetValue(name, out var value))
        {
            throw UsageError("Option " + name + " is required.");
        }
        return value;
    }

    private static int RunList(Options options, TextWriter output)
    {
        Expect(options, 0, false, "--profiles");
        var set = ProfileSet.Load(Require(options, "--profiles"));
        foreach (var profile in set.Profiles)
        {
            output.WriteLine(profile.Name + " qualityLevel=" + (profile.QualityLevel ?? "(none)") + " parent=" + (profile.Parent ?? "(none)"));
        }
        output.WriteLine(set.Profiles.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " profile(s)");
        return 0;
    }

    private static int RunDiff(Options options, TextWriter output)
    {
        Expect(options, 2, false, "--profiles");
        var set = ProfileSet.Load(Require(options, "--profiles"));
        var changes = ProfileSet.Diff(set.Get(options.Positional[0]), set.Get(options.Positional[1]));
        foreach (var change in changes)
        {
            output.WriteLine(change.Field + ": old=" + (change.Old?.Display() ?? "(unset)") + " new=" + (change.New?.Display() ?? "(unset)"));
        }
        output.WriteLine(changes.Count == 0 ? "no differences" : "differences found");
        return 0;
    }

    private static int RunApply(Options options, TextWriter output)
    {
        Expect(options, 1, true, "--profiles", "--root");
        var set = ProfileSet.Load(Require(options, "--profiles"));
        var profile = set.Get(options.Positional[0]);
        var root = Require(options, "--root");
        if (!options.HasApply)
        {
            var plan = ProfileApplier.Plan(root, profile);
            WriteChanges(output, plan);
            output.WriteLine("dry run: no file was modified (use --apply to write)");
            return 0;
        }
        var result = ProfileApplier.Apply(root, profile);
        if (result.BackupId is null)
        {
            output.WriteLine("no changes needed; no file was modified");
            return 0;
        }
        output.WriteLine("saved previous state in backup " + result.BackupId);
        foreach (var file in result.Files)
        {
            output.WriteLine("  " + file.Path + " sha256=" + file.Sha256);
        }
        WriteChanges(output, result.Changes);
        output.WriteLine("applied");
        return 0;
    }

    private static void WriteChanges(TextWriter output, IReadOnlyList<AssetChange> changes)
    {
        foreach (var change in changes)
        {
            output.WriteLine(change.Path + " " + change.Field + ": old=" + change.Old + " new=" + change.New);
        }
        if (changes.Count == 0)
        {
            output.WriteLine("no changes");
        }
    }

    private static int RunRevert(Options options, TextWriter output)
    {
        Expect(options, 0, false, "--root");
        var result = ProfileApplier.Revert(Require(options, "--root"));
        output.WriteLine("reverted backup " + result.BackupId);
        foreach (var file in result.Files)
        {
            output.WriteLine("  " + file.Path + " sha256=" + file.Sha256);
        }
        return 0;
    }

    private static int RunCheck(Options options, TextWriter output)
    {
        Expect(options, 0, false, "--profiles", "--expected", "--record");
        var set = ProfileSet.Load(Require(options, "--profiles"));
        var expected = set.Get(Require(options, "--expected"));
        var recordPath = Require(options, "--record");
        if (!File.Exists(recordPath))
        {
            output.WriteLine("verdict: not_measured (no C2 record found)");
            return 3;
        }
        var record = C2Record.Parse(Files.ReadText(recordPath, Json.MaxTextLength));
        if (record.Values.Count == 0)
        {
            output.WriteLine("verdict: not_measured (the record holds no values)");
            return 3;
        }
        var missing = new List<string>();
        var differences = new List<string>();
        foreach (var want in expected.Values.Values)
        {
            var actual = record.Find(want.Name);
            if (actual is null)
            {
                missing.Add(want.Name);
            }
            else if (!want.Equals(actual))
            {
                differences.Add(want.Name + ": expected=" + want.Display() + " actual=" + actual.Display());
            }
        }
        if (missing.Count > 0)
        {
            output.WriteLine("verdict: not_measured (missing: " + string.Join(", ", missing) + ")");
            return 3;
        }
        var nameMismatch = !string.Equals(record.Name, expected.Name, StringComparison.Ordinal);
        if (nameMismatch || differences.Count > 0)
        {
            output.WriteLine("verdict: fail");
            output.WriteLine("profile-mismatch: expected profile '" + expected.Name + "', record says '" + record.Name + "'");
            foreach (var line in differences)
            {
                output.WriteLine("  " + line);
            }
            return 1;
        }
        output.WriteLine("verdict: pass (profile '" + expected.Name + "')");
        return 0;
    }

    private sealed class Options
    {
        public List<string> Positional { get; } = new();

        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public bool HasApply { get; set; }
    }
}
