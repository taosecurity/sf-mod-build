// Pieces the build commands share: loading the project file with its problems shown, finding the game, emptying an
// output folder safely, quoting a command-line argument, finding dotnet, and the last lines of a program's output.
namespace SfModBuild;

internal static class Common
{
    /// <summary>Loads the sfmod.json named by the first positional argument (default: the one in the current folder),
    /// printing its problems (warnings only when it can't be loaded, since validate shows them). Null when it can't
    /// be used; the RESULT line has been printed then.</summary>
    public static SfModProject? LoadProject(ParsedArgs p, TextWriter stdout, string cannot)
    {
        var path = p.Positionals.Count > 0 ? p.Positionals[0] : Path.Combine(Environment.CurrentDirectory, SfModProject.FileName);
        var problems = new List<ProjectProblem>();
        var project = SfModProject.Load(path, problems);
        var shown = Path.GetFullPath(path);
        if (Directory.Exists(shown)) shown = Path.Combine(shown, SfModProject.FileName);
        foreach (var x in problems.Where(x => !x.IsWarning || project == null))
        {
            stdout.WriteLine(x.Format(shown));
            Log.Write(x.Format(shown));
        }
        if (project == null)
            stdout.WriteLine($"RESULT: {cannot} ({problems.Count(x => !x.IsWarning)} PROBLEM(S) in {shown}; run sf-mod-build validate for details)");
        return project;
    }

    /// <summary>Text from a file (a plugin name, a project value) made safe to print on one line: control, format
    /// (bidi marks, zero-width, the tag characters above U+FFFF), line and paragraph separator characters, the other
    /// default-ignorable code points (U+034F, variation selectors, Hangul fillers), unassigned code points and lone
    /// surrogate halves are written as \uXXXX (a surrogate pair as two of them, a line break as \n or \r), so a name
    /// can't fake a line, move the cursor, reorder the text or hide a character. Tabs and everything else stay.</summary>
    public static string OneLine(string text)
    {
        System.Text.StringBuilder? sb = null;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            // A surrogate pair is one character: its category (for example the invisible tag characters U+E0001 and
            // U+E0020-U+E007F, which are Format) decides for both halves.
            var pair = char.IsHighSurrogate(ch) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            var raw = ch != '\t' && Hidden(text, i);
            if (!raw)
            {
                sb?.Append(ch);
                if (pair) { i++; sb?.Append(text[i]); }
                continue;
            }
            sb ??= new System.Text.StringBuilder(text.Length + 16).Append(text, 0, i);
            sb.Append(ch switch { '\n' => "\\n", '\r' => "\\r", _ => $"\\u{(int)ch:x4}" });
            if (pair) { i++; sb.Append($"\\u{(int)text[i]:x4}"); }
        }
        return sb?.ToString() ?? text;
    }

    /// <summary>True when the character at <paramref name="i"/> (a whole surrogate pair when it starts one) can't be
    /// seen or changes the line: a control, format, separator, unassigned or lone surrogate character, or another
    /// default-ignorable code point (Unicode's Default_Ignorable_Code_Point list, which also holds letters and marks
    /// such as U+034F, U+115F, U+3164 and U+FE00-U+FE0F that a terminal draws as nothing).</summary>
    public static bool Hidden(string text, int i)
    {
        if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(text, i) is System.Globalization.UnicodeCategory.Control
            or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.LineSeparator
            or System.Globalization.UnicodeCategory.ParagraphSeparator or System.Globalization.UnicodeCategory.OtherNotAssigned
            or System.Globalization.UnicodeCategory.Surrogate) return true;
        var c = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])
            ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
        return c is 0x00AD or 0x034F or 0x061C or (>= 0x115F and <= 0x1160) or (>= 0x17B4 and <= 0x17B5)
            or (>= 0x180B and <= 0x180F) or (>= 0x200B and <= 0x200F) or (>= 0x202A and <= 0x202E) or (>= 0x2060 and <= 0x206F)
            or 0x3164 or (>= 0xFE00 and <= 0xFE0F) or 0xFEFF or 0xFFA0 or (>= 0xFFF0 and <= 0xFFF8)
            or (>= 0x1BCA0 and <= 0x1BCA3) or (>= 0x1D173 and <= 0x1D17A) or (>= 0xE0000 and <= 0xE0FFF);
    }

    /// <summary>The game named by --game, else the first one found (Steam before Game Pass).</summary>
    public static GameInstall? FindGame(string? option, IHostEnv env, out string? error)
    {
        if (option != null) return GameLocator.FromOption(option, out error);
        error = null;
        var game = GameLocator.FindAll(env).FirstOrDefault();
        if (game == null) error = "Starfield wasn't found. Give the folder that holds Starfield.exe with --game <folder>, or run sf-mod-build doctor.";
        else Log.Write($"game: {game.Folder} ({game.How})");
        return game;
    }

    /// <summary>The game folders no emptied folder may be, hold or be inside: the game in use plus every install
    /// found (a mod can sit in a second install, for example Game Pass while --game names Steam). With no game in
    /// use (null), just the installs found.</summary>
    public static List<string> GameFolders(string? gameFolder, IHostEnv env)
    {
        var folders = new List<string>();
        if (gameFolder != null) folders.Add(gameFolder);
        foreach (var g in GameLocator.FindAll(env))
            if (!folders.Any(f => Same(Full(f), Full(g.Folder)))) folders.Add(g.Folder);
        Log.Write($"game folders protected: {string.Join(", ", folders)}");
        return folders;
    }

    internal static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    // Paths compare without case everywhere: the cautious choice for "never empty this" checks, since macOS, WSL's
    // /mnt/c and mounted NTFS drives are case-insensitive too. (The loader already refuses, case-sensitively off
    // Windows, an output folder outside the mod's folder.)
    const StringComparison PathCase = StringComparison.OrdinalIgnoreCase;
    internal static bool Same(string a, string b) => string.Equals(a, b, PathCase);

    // a drive root keeps its separator ("C:\"), so don't add a second one
    internal static bool Under(string inner, string outer) =>
        inner.StartsWith(Path.EndsInDirectorySeparator(outer) ? outer : outer + Path.DirectorySeparatorChar, PathCase)
        && !Same(inner, outer);

    /// <summary>Why emptying <paramref name="folder"/> would be unsafe, or null when it is safe. Unsafe: a drive root,
    /// a folder that is or holds one of <paramref name="keep"/>, or a folder that is, holds or is inside one of
    /// <paramref name="never"/> (the game's folder: deleting in any part of it would delete game files). Stage is
    /// emptied; dist and creations-out lose only the build's own files, so the messages say "could delete".</summary>
    public static string? UnsafeToEmpty(string what, string folder, string modFolder, IEnumerable<string> keep, IEnumerable<string>? never = null)
    {
        var f = Full(folder);
        if (Path.GetPathRoot(f) is { } root && Same(Path.TrimEndingDirectorySeparator(root), f))
            return $"the {what} folder {f} is a drive root";
        // Only folders inside the mod's own folder are ever emptied, so a project file from someone else can't point
        // an output folder at Documents or the game and have it deleted.
        if (!Under(f, Full(modFolder)))
            return $"the {what} folder {f} isn't inside the mod's folder {Full(modFolder)}";
        // A link or junction on the way down (shipped inside a downloaded mod) could lead the folder out of the mod.
        if (LinkOnTheWay(Full(modFolder), f) is { } link)
            return $"the {what} folder {f} {link}";
        foreach (var k in keep.Select(Full))
            if (Same(k, f) || Under(k, f))
                return $"the {what} folder {f} is or holds {k}, which the build could delete there";
        foreach (var n in (never ?? Array.Empty<string>()).Select(Full))
            if (Same(n, f) || Under(n, f) || Under(f, n))
                return $"the {what} folder {f} is inside or holds the game's folder {n}, so the build could delete game files there";
        return null;
    }

    /// <summary>The Fix text for a refusal of an output folder (from <see cref="UnsafeToEmpty"/>, or a link or read
    /// check on the same folder), chosen by its cause, so the user isn't told to pick another folder when removing a
    /// link or moving the mod out of the game's folder is what helps. It reads the cause from the reason texts this
    /// file and the callers write (Release080RideAlongTests checks the game-folder, link and data-link causes).</summary>
    public static string EmptyFix(string why, string field, string file, string example)
    {
        var own = $"in {file}, set \"{field}\" to a folder of its own inside the mod's folder, for example \"{example}\"";
        if (why.Contains("the game's folder", StringComparison.Ordinal))
            return $"keep the mod's folder outside the game's folder (for example in Documents\\My Mods) and build it there; if the mod's folder is already outside it, {own}";
        if (why.Contains("is a link or junction to", StringComparison.Ordinal))
            return $"remove the link or junction it names (removing a link leaves what it points to alone), or {own} with no link or junction on the way";
        if (why.Contains("couldn't be checked", StringComparison.Ordinal) || why.Contains("can't be checked", StringComparison.Ordinal))
            return "make sure this account can read the folder it names and that no other program has it open, then run again";
        if (why.Contains("(letter case)", StringComparison.Ordinal))
            return $"in {file}, spell \"{field}\" with the same letter case as the mod's folder";
        if (why.Contains(" is or holds ", StringComparison.Ordinal))
            return $"{own} that holds none of the folders the build keeps";
        return own;
    }

    /// <summary>Why the way from the mod's folder (not included) down to the target's parent can't be trusted, or
    /// null: an existing folder on it is a symlink or junction (it has a LinkTarget), or couldn't be read. Other
    /// reparse points (OneDrive placeholders and the like) don't lead elsewhere and are allowed. The target itself
    /// may be a link: emptying it removes only the link, never what it points to.</summary>
    internal static string? LinkOnTheWay(string modFolder, string target)
    {
        var relative = Path.GetRelativePath(modFolder, target);
        // UnsafeToEmpty calls this only after Under (without case) found the target inside the mod's folder, so a
        // ".." or rooted relative path here can only mean a letter-case difference on a case-sensitive system
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
            return $"is spelled differently from the mod's folder {modFolder} (letter case), so its path can't be checked; spell it the same way";
        var parts = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var at = modFolder;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            at = Path.Combine(at, parts[i]);
            try
            {
                var d = new DirectoryInfo(at);
                if (!d.Exists) return null; // nothing further down exists yet
                // only symlinks and junctions (they have a target); other reparse points such as OneDrive's cloud
                // placeholders are ordinary folders
                if (d.LinkTarget != null) return $"goes through {at}, which is a link or junction to {d.LinkTarget}";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return $"goes through {at}, which couldn't be checked ({e.Message})";
            }
        }
        return null;
    }

    /// <summary>True for a dist file that belongs in the zip and the Creations set: not a zip, Papyrus source, a
    /// half-written zip, the made list or the open log file.</summary>
    public static bool Shippable(string file)
    {
        var name = Path.GetFileName(file);
        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".psc", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(Zip.PartialSuffix, StringComparison.OrdinalIgnoreCase) || name.EndsWith(Zip.SumsSuffix, StringComparison.OrdinalIgnoreCase) || Same(name, MadeList))
            return false;
        return Log.FilePath is not { } log || !Same(Full(log), Full(file));
    }

    /// <summary>True for a .ba2 in dist whose name isn't one of the archives this build makes or zip.archives lists
    /// (names match without case): an old archive, or one the builder or someone else put there. Zip and pack refuse it, so a build never
    /// passes while silently leaving out, or shipping, an archive it didn't make.</summary>
    public static bool StrayArchive(SfModProject project, string file) =>
        file.EndsWith(".ba2", StringComparison.OrdinalIgnoreCase)
        && !project.ArchiveNames.Concat(project.ZipArchives).Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase);

    /// <summary>The fix for an archive the build doesn't make, in dist or in zip.files.</summary>
    public const string StrayArchiveFix = "delete it from dist, or, if your builder writes it on purpose, list its name in zip.archives in sfmod.json; sf-mod-build ships only the archives it builds and the ones listed there";

    /// <summary>Why a stray archive stops the zip or the Creations set, with the fix.</summary>
    public static string StrayArchiveError(SfModProject project, string file, string what) =>
        StrayArchiveText(project, file, $"{what} can't take it");

    /// <summary>pack's warning (without "xbox") about a stray archive that zip will stop on, with the fix.</summary>
    public static string StrayArchiveWarning(SfModProject project, string file) =>
        StrayArchiveText(project, file, "zip will stop on it");

    static string StrayArchiveText(SfModProject project, string file, string so)
    {
        var pack = project.ArchiveNames.ToList();
        static string Names(IEnumerable<string> names) => string.Join(" and ", names.Select(n => $"\"{n}\""));
        // pack's archives and the builder's listed ones are named apart, so a listed archive isn't taken for one pack makes
        var made = project.ZipArchives.Count == 0
            ? (pack.Any() ? "the mod's archives are " + Names(pack) : "the mod has no archives")
            : (pack.Any() ? "pack makes " + Names(pack) : "pack makes no archives") + ", and zip.archives lists " + Names(project.ZipArchives);
        return $"{file} is an archive in dist that this build doesn't make ({made}), so {so}. Fix: {StrayArchiveFix}";
    }

    /// <summary>What zip and kit say about an archive that WholeArchive refuses.</summary>
    public const string NotWhole = "isn't a whole archive (a pack that was stopped or failed can leave a cut-short one)";

    /// <summary>True when a .ba2 is all there. Archive2 writes the names of the files last, and the header says how many
    /// there are and where they start, so in a whole archive of any kind they end exactly where the file ends. The header
    /// alone proves nothing: a cut file keeps it. An archive made without names (Archive2's -nostrings) says 0 there. It
    /// can't be checked, so it counts as whole; pack never makes one, and a stopped pack doesn't leave a 0.</summary>
    public static bool WholeArchive(Stream s)
    {
        // "BTDX", version, kind, number of files (4 bytes each), then where the names start (8 bytes)
        var header = new byte[24];
        if (s.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length || !header.AsSpan(0, 4).SequenceEqual("BTDX"u8)) return false;
        var count = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12));
        var names = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(16));
        if (names == 0) return true;
        if (names < (ulong)header.Length || names > long.MaxValue || !Skip(s, (long)names - header.Length)) return false;
        for (uint i = 0; i < count; i++)
        {
            int low = s.ReadByte(), high = s.ReadByte();
            if (high < 0 || !Skip(s, low | high << 8)) return false;
        }
        return s.ReadByte() < 0;
    }

    /// <summary>Moves past this many bytes (a zip entry's stream can only be read). False when the stream ends first.</summary>
    static bool Skip(Stream s, long bytes)
    {
        if (s.CanSeek)
        {
            if (bytes > s.Length - s.Position) return false;
            s.Seek(bytes, SeekOrigin.Current);
            return true;
        }
        var buffer = new byte[81920];
        while (bytes > 0)
        {
            var n = s.Read(buffer, 0, (int)Math.Min(bytes, buffer.Length));
            if (n == 0) return false;
            bytes -= n;
        }
        return true;
    }

    /// <summary>Every file in the folder with this name, matched without case (a case-sensitive disk can hold
    /// "mymod - main.ba2" beside "MyMod - Main.ba2"; the game treats them as one). Empty when the folder isn't there.</summary>
    public static List<string> FilesNamed(string folder, string name) =>
        Directory.Exists(folder)
            ? Directory.GetFiles(folder).Where(f => Same(Path.GetFileName(f), name)).Order(StringComparer.Ordinal).ToList()
            : new List<string>();

    /// <summary>The list in dist (and in creations-out, with xbox) of what sf-mod-build and the mod's own builder and
    /// steps put there (one name per line), so the next build deletes those and nothing else. It never goes in the
    /// zip; in creations-out it stays behind when the user uploads the plugin and archives.</summary>
    public const string MadeList = ".sf-mod-build-made";

    /// <summary>The mark while plugin or pack changes dist, dist-unfinished.txt beside the dist folder (not in it, because a
    /// builder may empty dist): written before the first change, gone when the step ends OK (steps.afterPlugin or
    /// steps.afterPack included). A failed or killed run leaves it, and zip and kit then refuse, and voice, pack and check
    /// (of a part's zip) too after plugin or once a steps.afterPack command had started. Its first line names the step. Under
    /// it, pack's has CommandStarted once such a command has started. While pack only copies the files to pack, its mark is
    /// PackStaging, which stops no step: zip and kit go ahead with a WARNING (<see cref="OlderArchives"/>).</summary>
    public static string UnfinishedMark(SfModProject project) => Full(project.Dist) + "-unfinished.txt";

    static string MarkText(string step) =>
        $"sf-mod-build {step} was changing the files in dist and hasn't ended OK since, so {(step == "pack" ? "" : "voice, pack, ")}zip and kit refuse them. Run sf-mod-build {step} again: it deletes this file when it ends OK.";

    const string PackStaging = "sf-mod-build pack was copying the files to pack and hasn't ended OK since. It hadn't changed dist yet. Run sf-mod-build pack again: it deletes this file when it ends OK.";

    static bool IsStaging(string mark) => File.ReadLines(mark).FirstOrDefault() == PackStaging;

    const string CommandStarted = "A steps.afterPack command had started, so voice, pack and check refuse too. Run sf-mod-build build instead: it makes dist again.";

    /// <summary>Why the step (voice, pack, zip, check or kit) can't take what is in dist (the mark is there), with the fix; else
    /// null. After a failed pack, voice, check and pack may run while no steps.afterPack command had started: pack itself
    /// leaves the plugins as they are.</summary>
    public static string? Unfinished(SfModProject project, string step)
    {
        var mark = UnfinishedMark(project);
        if (!File.Exists(mark) || IsStaging(mark)) return null;
        var lines = File.ReadAllLines(mark);
        var pack = lines.Length > 0 && lines[0] == MarkText("pack");
        // the command may have changed any file in dist, and that would stay when it is corrected; a new plugin run clears dist
        if (pack && lines.Contains(CommandStarted))
            return $"the last pack step didn't end OK in its steps.afterPack commands, so {project.Dist} may hold what one of them left half done; the mark is {mark}. Fix: once the command is right, run sf-mod-build build, which makes dist again";
        if (pack && step is "voice" or "check" or "pack") return null;
        var last = pack ? "pack" : "plugin";
        return $"the last {last} step didn't end OK, so the files in {project.Dist} may be wrong or incomplete; it left {mark}. Fix: run sf-mod-build {last} until it ends OK, then the steps after it again (sf-mod-build build runs them all)";
    }

    /// <summary>The WARNING of zip and kit when they go ahead after a failed or killed compile or voice, or a pack that hadn't
    /// changed dist yet (its mark is there; they refused any other pack mark before): no pack has ended OK since, so the
    /// zip's archives are from before that run. Null when no mark is there.</summary>
    public static string? OlderArchives(SfModProject project, string zip, string pack)
    {
        var failed = new List<(string Step, string Mark)>();
        if (project.Scripts != null || project.Parts.Any(x => x.Scripts != null)) failed.Add(("compile", Compile.UnfinishedMark(project)));
        if (project.Voice is { } voice) failed.Add(("voice", Voice.UnfinishedMark(voice)));
        failed.Add(("pack", UnfinishedMark(project)));
        failed.RemoveAll(x => !File.Exists(x.Mark));
        if (failed.Count == 0) return null;
        var one = failed.Count == 1;
        return $"WARNING  the last {string.Join(" and ", failed.Select(x => x.Step))} {(one ? "step" : "steps")} didn't end OK (left: {string.Join(" and ", failed.Select(x => x.Mark))}), so the archives in {zip} are from {pack} that ended OK before that. Fix: run {string.Join(" and ", failed.Select(x => "sf-mod-build " + x.Step))} until {(one ? "it ends" : failed.Count == 2 ? "both end" : "all end")} OK, then {(failed[^1].Step == "pack" ? "" : "pack and ")}zip again (sf-mod-build build runs them all), and test the new zip";
    }

    /// <summary>Writes the mark for the step, with these lines under its first one.</summary>
    static void MarkUnfinished(SfModProject project, string step, params string[] lines) =>
        WriteMark(UnfinishedMark(project), lines.Prepend(MarkText(step)));

    /// <summary>Writes a mark file. A link in its place is removed first, never followed.</summary>
    public static void WriteMark(string path, IEnumerable<string> lines)
    {
        var mark = new FileInfo(path);
        if (mark.LinkTarget != null) mark.Delete();
        File.WriteAllLines(path, lines);
    }

    /// <summary>Before pack empties its staging folder: writes its first mark, unless an earlier pack left one. Null when
    /// done, else why not.</summary>
    public static string? BeginStaging(SfModProject project) => Marking(project, "written", () =>
    {
        if (!File.Exists(UnfinishedMark(project))) WriteMark(UnfinishedMark(project), new[] { PackStaging });
    });

    /// <summary>Before pack first changes dist: writes its mark, unless an earlier pack left it. Null when done, else why
    /// not.</summary>
    public static string? BeginPack(SfModProject project) => Marking(project, "written", () =>
    {
        var mark = UnfinishedMark(project);
        if (Directory.Exists(project.Dist) && (!File.Exists(mark) || IsStaging(mark))) MarkUnfinished(project, "pack");
    });

    /// <summary>Before a steps.afterPack command starts: the mark says so from here on. Null when done, else why not.</summary>
    public static string? BeginCommand(SfModProject project) => Marking(project, "written", () =>
    {
        if (File.Exists(UnfinishedMark(project))) MarkUnfinished(project, "pack", CommandStarted);
    });

    /// <summary>The step ended OK: deletes the mark. Null when done, else why not.</summary>
    public static string? EndMark(SfModProject project) => Marking(project, "deleted", () =>
    {
        if (File.Exists(UnfinishedMark(project))) File.Delete(UnfinishedMark(project));
    });

    static string? Marking(SfModProject project, string what, Action change)
    {
        try { change(); return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{UnfinishedMark(project)} can't be {what}: {e.Message} Fix: check that this account can write there, close any program using it, and run sf-mod-build build";
        }
    }

    /// <summary>After the builder, and again after the steps.afterPlugin commands: everything in dist but the zips and the
    /// zip folder is the build's (CleanDist left nothing else), so that is the new made list. What a killed program had
    /// made is in no list, so the next plugin run names it.</summary>
    public static void RecordPlugin(SfModProject project) =>
        RecordMade(project.Dist, (DistEntries(project.Dist) ?? new HashSet<string>()).Where(n => !HoldsZipFolder(project, Path.Combine(project.Dist, n))), add: false);

    /// <summary>The plugin and archive names sfmod.json gives the mod (matched without case): the plugin and each
    /// part, every archive pack makes or made for them (Main and Textures, PC and Xbox, each part's, the archives
    /// list) and the names zip.archives lists. Only these and the made list's names (and, in dist only, half-written zips) are deleted
    /// from dist and creations-out; any other plugin or archive there is the user's.</summary>
    public static HashSet<string> OwnNames(SfModProject project)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { project.Plugin, project.Ba2Name, project.TexturesBa2Name, project.XboxBa2Name, project.XboxTexturesBa2Name, project.PsBa2Name, project.PsTexturesBa2Name };
        foreach (var part in project.Parts)
        {
            names.Add(part.Plugin);
            names.Add(part.Ba2Name);
            if (part.Assets != null) names.Add(part.TexturesBa2Name);
            if (project.Xbox && part.HasMainArchive) names.UnionWith(new[] { part.XboxBa2Name, part.PsBa2Name });
            if (project.Xbox && part.HasTexturesArchive) names.UnionWith(new[] { part.XboxTexturesBa2Name, part.PsTexturesBa2Name });
        }
        names.UnionWith(project.Archives.Select(a => a.Name));
        names.UnionWith(project.ZipArchives);
        return names;
    }

    /// <summary>The top-level names in dist, or null when it isn't there, is a link or can't be read.</summary>
    public static HashSet<string>? DistEntries(string dist)
    {
        try
        {
            var d = new DirectoryInfo(Path.TrimEndingDirectorySeparator(dist));
            if (!d.Exists || d.LinkTarget != null) return null;
            return d.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }).Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static bool PlainName(string name) =>
        name.Length > 0 && name != "." && name != ".." && name.IndexOfAny(new[] { '/', '\\', ':' }) < 0 && name.Trim() == name;

    /// <summary>The plain names in a folder's made list (empty when there is none).</summary>
    public static HashSet<string> ReadMadeList(string dist)
    {
        var file = Path.Combine(dist, MadeList);
        if (!File.Exists(file)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // only plain names count, so a hand-edited list can't reach outside dist
        return File.ReadAllLines(file).Where(PlainName).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Writes the names (never zips or the list itself) into a folder's made list. With add, the names already
    /// there stay, but only of what is still in the folder: any other name may be the user's by the next build. Does nothing when the folder
    /// isn't there or is a link. A failure is only logged: it means the next build names those files and stops, never
    /// that it deletes something.</summary>
    public static void RecordMade(string dist, IEnumerable<string> names, bool add)
    {
        try
        {
            var mine = names.Where(n => PlainName(n) && !Same(n, MadeList) && !n.EndsWith(".zip", PathCase)).ToList();
            if (DistEntries(dist) is not { } there) return;
            var file = new FileInfo(Path.Combine(dist, MadeList));
            if (add && mine.Count == 0 && !file.Exists) return;
            var list = add ? ReadMadeList(dist) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            list.IntersectWith(there);
            list.UnionWith(mine);
            if (file.LinkTarget != null) file.Delete();   // never written through a link
            File.WriteAllLines(file.FullName, list.Order(StringComparer.OrdinalIgnoreCase));
            Log.Write($"made list in {dist}: {string.Join(", ", list.Order(StringComparer.OrdinalIgnoreCase))}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"the made list in {dist} couldn't be written: {e.Message}");
        }
    }

    /// <summary>Runs pack, then adds whatever new it left in dist to the made list.</summary>
    public static int TrackDist(string? dist, Func<int> run, SfModProject? project = null)
    {
        var before = dist == null ? null : DistEntries(dist);
        var code = run();
        if (dist != null && DistEntries(dist) is { } after)
            RecordMade(dist, after.Where(n => (before == null || !before.Contains(n)) && !(project != null && HoldsZipFolder(project, Path.Combine(dist, n)))), add: true);
        return code;
    }

    /// <summary>True when the path is zip.folder itself.</summary>
    public static bool IsZipFolder(SfModProject project, string path) => Same(Full(project.ZipFolder), Full(path));

    /// <summary>True when the path is zip.folder or a folder holding it.</summary>
    public static bool HoldsZipFolder(SfModProject project, string path) =>
        Same(Full(project.ZipFolder), Full(path)) || Under(Full(project.ZipFolder), Full(path));

    /// <summary>Gets dist ready for a new plugin, deleting only what earlier builds made there: the names in the made
    /// list, the mod's own plugins and archives (<see cref="OwnNames"/>), and half-written zips. Zips stay. When dist holds anything else (a folder or
    /// file the user keeps there), nothing is deleted and the reason names each one. The mark (<see cref="UnfinishedMark"/>)
    /// is written before the first delete, and the builder finds only zips in dist. Null when done, else why it can't (with
    /// the fix).</summary>
    public static string? CleanDist(SfModProject project)
    {
        var folder = project.Dist;
        if (Log.FilePath is { } log && Under(Full(log), Full(folder)))
            return $"the log file {log} is inside {folder}, where the plugin's files go. Fix: give --log a file outside the mod's output folders";
        try
        {
            var d = new DirectoryInfo(Path.TrimEndingDirectorySeparator(folder));
            if (!d.Exists)
            {
                Directory.CreateDirectory(folder);
                MarkUnfinished(project, "plugin");
                return null;
            }
            // deleting files through a link would delete them wherever it points (a game's Data folder included)
            if (d.LinkTarget is { } to)
                return $"the dist folder {folder} is a link or junction to {to}, so deleting the earlier build's files there would delete them wherever it points. Fix: in {project.File}, set \"dist\" to a real folder of its own, for example \"dist\"";
            var made = ReadMadeList(folder);
            var own = OwnNames(project);
            var delete = new List<FileSystemInfo>();
            var foreign = new List<string>();
            foreach (var e in d.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }).OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                var n = e.Name;
                var file = e is FileInfo;
                if (file && (n.EndsWith(".zip", PathCase) || n.EndsWith(".zip" + Zip.SumsSuffix, PathCase))) continue;
                // zip.folder inside dist ("dist/release"): the zips stay, so the folder holding them stays too
                if (!file && HoldsZipFolder(project, e.FullName)) continue;
                // a plugin or archive counts as the build's only by a name sfmod.json gives it (0.4.0 deleted every
                // one, a backup plugin kept in dist included)
                if (Same(n, MadeList) || made.Contains(n)
                    || (file && (own.Contains(n) || n.EndsWith(Zip.PartialSuffix, PathCase))))
                    delete.Add(e);
                else foreign.Add(file ? $"\"{n}\"" : $"\"{n}\" (a folder)");
            }
            if (foreign.Count > 0)
                return $"the dist folder {folder} holds {string.Join(", ", foreign)}, which no earlier build listed as its own, and sf-mod-build deletes only the mod's own plugins and archives (the names sfmod.json gives) and what earlier builds made there, so nothing was deleted. "
                       + $"Fix: move {(foreign.Count == 1 ? "it" : "them")} out of dist and run again (a build by sf-mod-build 0.3.0 or earlier left no list of what it made, so its builder's other files are named here once; so are files that a builder or a step made in a run that was stopped), or set \"dist\" in {project.File} to a folder of its own";
            MarkUnfinished(project, "plugin");
            // the made list goes last, so a delete that fails (a file in use) leaves it for the next run
            foreach (var e in delete.OrderBy(e => Same(e.Name, MadeList)))
            {
                // a link is removed, never what it points to
                if (e is DirectoryInfo sub) { if (sub.LinkTarget != null) sub.Delete(); else sub.Delete(recursive: true); }
                else e.Delete();
                Log.Write($"deleted from dist (made by an earlier build): {e.FullName}");
            }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{folder} can't be cleaned out: {e.Message} Fix: {DeleteFix(e)}";
        }
    }

    /// <summary>The fix hint for a failed delete: Windows reports a read-only file as "access denied"
    /// (UnauthorizedAccessException), which closing programs doesn't cure; a file in use is an IOException.</summary>
    public static string DeleteFix(Exception e) => e is UnauthorizedAccessException
        ? "if a file there is read-only, clear its read-only mark (file Properties) or check you may change the folder; otherwise close any program using files there; then run again"
        : "close any program using files there and run again";

    /// <summary>File.Copy, then clears a read-only mark the copy took from its source, so the next build can delete
    /// the copy from dist, stage or creations-out.</summary>
    public static void CopyFile(string from, string to, bool overwrite = false)
    {
        File.Copy(from, to, overwrite);
        var attributes = File.GetAttributes(to);
        if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(to, attributes & ~FileAttributes.ReadOnly);
    }

    /// <summary>The --log file when it is inside the folder, else null.</summary>
    public static string? LogIn(string folder) => Log.FilePath is { } log && Under(Full(log), Full(folder)) ? log : null;

    /// <summary>Deletes the folder (when there) and makes it again, empty. With keep, the folder stays and so does the file
    /// of that name in it. Null when done, else why it failed.</summary>
    public static string? Empty(string folder, string? keep = null)
    {
        if (LogIn(folder) is { } log)
            return $"the log file {log} is inside {folder}, which is emptied on every build. Fix: give --log a file outside the mod's output folders";
        try
        {
            if (keep != null)
            {
                foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }).Where(e => !Same(e.Name, keep)).ToList())
                    if (e is DirectoryInfo sub && sub.LinkTarget == null) sub.Delete(recursive: true); else e.Delete();
            }
            else if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            Directory.CreateDirectory(folder);
            Log.Write($"emptied: {folder}");
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{folder} can't be emptied: {e.Message} Fix: {DeleteFix(e)}";
        }
    }

    /// <summary>One argument for a Windows-style command line (the rules .NET and the C runtime use to split it):
    /// left bare when it has no space, tab or quote, else quoted, with backslashes before a quote (or before the
    /// closing quote) doubled and quotes escaped. An argument with a character cmd.exe reads as syntax (&amp;, |, &lt;,
    /// &gt;, ^, parentheses) is quoted too. With <paramref name="batch"/> (a .cmd or .bat program), so is one with a
    /// character cmd.exe splits batch parameters on (, ; =), so the program gets it as one plain argument. (cmd.exe
    /// still expands %NAME% inside quotes.)</summary>
    public static string Quote(string arg, bool batch = false)
    {
        if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"', '&', '|', '<', '>', '^', '(', ')' }) < 0
            && !(batch && arg.IndexOfAny(new[] { ',', ';', '=' }) >= 0)) return arg;
        var sb = new System.Text.StringBuilder("\"");
        var backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1).Append('"');
                backslashes = 0;
                continue;
            }
            sb.Append('\\', backslashes).Append(c);
            backslashes = 0;
        }
        sb.Append('\\', backslashes * 2).Append('"');
        return sb.ToString();
    }

    /// <summary>dotnet on PATH, else in DOTNET_ROOT; null when neither has it.</summary>
    public static string? FindDotnet(IHostEnv env)
    {
        var exe = PathSearch.Find(env, "dotnet");
        if (exe == null && env.EnvVar("DOTNET_ROOT") is { Length: > 0 } root)
        {
            var candidate = Path.Combine(root, env.IsWindows ? "dotnet.exe" : "dotnet");
            if (File.Exists(candidate)) exe = candidate;
        }
        return exe;
    }

    public static IEnumerable<string> LastLines(string text, int count) =>
        text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).TakeLast(count);

    /// <summary>Prints a failed program's last output lines, indented.</summary>
    public static void ShowLastLines(TextWriter stdout, string output, int count = 15)
    {
        foreach (var line in LastLines(output, count)) stdout.WriteLine($"         {line}");
    }
}
