// The tool's log (Log.cs) is one static writer for the whole process, and App.Run closes it at the end of every run,
// so test classes that run commands must not run at the same time.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace SfModBuild.Tests;

/// <summary>A made-up machine: registry values, drives, environment variables and program output set by the test.</summary>
internal sealed class FakeHostEnv : IHostEnv
{
    public bool IsWindows { get; set; } = OperatingSystem.IsWindows();
    public Dictionary<(string, string), string> Registry { get; } = new();
    public List<string> Drives { get; } = new();
    public Dictionary<string, string> Vars { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Func<string, string, string?> RunResult { get; set; } = (_, _) => "10.0.404 [/fake/sdk]\n";
    public List<string> Ran { get; } = new();

    public string? RegistryString(string key, string valueName) => Registry.TryGetValue((key, valueName), out var v) ? v : null;
    public IEnumerable<string> DriveRoots() => Drives;
    public string? EnvVar(string name) => Vars.TryGetValue(name, out var v) ? v : null;
    /// <summary>The made-up Documents folder; null (the default) means the account has none.</summary>
    public string? Documents { get; set; }
    public string? DocumentsFolder() => Documents;

    public string? Run(string exe, string arguments, out string? why)
    {
        Ran.Add($"{exe} {arguments}");
        var r = RunResult(exe, arguments);
        why = r == null ? "fake failure" : null;
        return r;
    }

    /// <summary>What Exec does: given the program, the arguments and the working folder. Default: exit 0, no output.</summary>
    public Func<string, string, string, ProcessResult> ExecResult { get; set; } = (_, _, _) => new ProcessResult(0, "");
    public List<(string Exe, string Arguments, string WorkingDirectory)> Execs { get; } = new();

    /// <summary>The extra variables each Exec call was given (null when none), in call order.</summary>
    public List<IReadOnlyDictionary<string, string>?> ExecEnvironments { get; } = new();

    public ProcessResult Exec(string exe, string arguments, string workingDirectory, TimeSpan timeout, IReadOnlyDictionary<string, string>? environment = null)
    {
        Execs.Add((exe, arguments, workingDirectory));
        ExecEnvironments.Add(environment);
        return ExecResult(exe, arguments, workingDirectory);
    }
}

/// <summary>While it lives, the file can be read but not deleted or written: another program has it open on Windows, and
/// elsewhere its folder is read-only.</summary>
internal sealed class Held : IDisposable
{
    readonly FileStream? open;
    readonly string folder;

    public Held(string file)
    {
        folder = Path.GetDirectoryName(file)!;
        if (OperatingSystem.IsWindows()) open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        else File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    public void Dispose()
    {
        open?.Dispose();
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}

/// <summary>A temp folder deleted at the end of the test.</summary>
internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sfmb-test-" + Guid.NewGuid().ToString("N")[..10]);
    public TempDir() => Directory.CreateDirectory(Path);

    public string File(string relative, string text = "x")
    {
        var full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, text);
        return full;
    }

    public string Dir(string relative)
    {
        var full = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(full);
        return full;
    }

    /// <summary>Makes a new, empty folder that tells "a" and "A" apart (on Windows with fsutil's per-folder flag,
    /// which folders made inside it inherit; elsewhere when the disk already does). Null when this machine can't,
    /// so the test returns early.</summary>
    public string? CaseSensitiveDir(string relative)
    {
        var full = Dir(relative);
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("fsutil.exe", $"file setCaseSensitiveInfo \"{full}\" enable")
                    { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
                if (p == null) return null;
                p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) return null;
            }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }
        var probe = System.IO.Path.Combine(full, "probe");
        System.IO.File.WriteAllText(probe, "a");
        var twin = System.IO.File.Exists(System.IO.Path.Combine(full, "PROBE"));
        System.IO.File.Delete(probe);
        return twin ? null : full;
    }

    public void Dispose()
    {
        // Clear read-only marks (without following links), then delete, retrying for about 5 seconds because a
        // program that just exited can hold a file for a moment. A folder that still stays fails the test.
        Exception? last = null;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            try
            {
                if (!Directory.Exists(Path)) return;
                ClearReadOnly(Path);
                Directory.Delete(Path, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { last = e; }
            Thread.Sleep(100);
        }
        throw new IOException($"TempDir could not delete {Path}: {last?.Message}", last);
    }

    private static void ClearReadOnly(string dir)
    {
        foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReadOnly) && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                entry.Attributes &= ~FileAttributes.ReadOnly;
            if (entry is DirectoryInfo sub && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) ClearReadOnly(sub.FullName);
        }
    }
}

internal static class Fake
{
    /// <summary>A made-up archive that is whole: the header, no file data, and a name table that holds the text in names
    /// of up to 100 letters. Every byte is below 128, so it can be written as text (ASCII text only).</summary>
    public static string Ba2(string text)
    {
        var names = text.Chunk(100).Select(c => $"{(char)c.Length}\0{new string(c)}").ToList();
        return $"BTDX\u0002\0\0\0GNRL{(char)names.Count}\0\0\0{(char)32}{new string('\0', 15)}{string.Concat(names)}";
    }

    /// <summary>A made-up archive as Archive2's -nostrings makes one: its header says 0 where the names would start.</summary>
    public static string Ba2WithoutNames(string text) => $"BTDX\u0002\0\0\0GNRL\u0001{new string('\0', 19)}{text}";

    /// <summary>The text Ba2 put in the names.</summary>
    public static string Ba2Text(string file)
    {
        var s = System.IO.File.ReadAllText(file);
        var text = new System.Text.StringBuilder();
        for (var i = 32; i < s.Length; i += 2 + s[i]) text.Append(s, i + 2, s[i]);
        return text.ToString();
    }

    public static string ExeName(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;

    /// <summary>A fake game folder with the Creation Kit's tools (empty made-up files).</summary>
    public static string Game(TempDir t, string relative, bool tools = true)
    {
        t.File(System.IO.Path.Combine(relative, "Starfield.exe"));
        if (tools)
        {
            t.File(System.IO.Path.Combine(relative, "Tools", "Papyrus Compiler", "PapyrusCompiler.exe"));
            t.File(System.IO.Path.Combine(relative, "Tools", "Archive2", "Archive2.exe"));
            t.File(System.IO.Path.Combine(relative, "Tools", "ContentResources.zip"));
        }
        return System.IO.Path.Combine(t.Path, relative);
    }

    /// <summary>A fake env whose PATH is one bin folder holding the named programs.</summary>
    public static FakeHostEnv EnvWithPath(TempDir t, params string[] programs)
    {
        var bin = t.Dir("bin");
        foreach (var p in programs) t.File(System.IO.Path.Combine("bin", ExeName(p)));
        var env = new FakeHostEnv();
        env.Vars["PATH"] = bin;
        env.Vars["PATHEXT"] = ".COM;.EXE;.BAT;.CMD";
        return env;
    }
}
