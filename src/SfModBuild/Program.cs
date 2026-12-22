// sf-mod-build: builds a Starfield mod from one project file. Commands so far:
//   sf-mod-build doctor [--game <folder>] [--checker <exe>] [--my-games <folder>] [--verbose] [--log <file>]
//   sf-mod-build validate [sfmod.json] [--verbose] [--log <file>]
//   sf-mod-build compile [sfmod.json] [--game <folder>] [--check-only --out <folder>] [--verbose] [--log <file>]
//   sf-mod-build plugin [sfmod.json] [--game <folder>] [--verbose] [--log <file>]
//   sf-mod-build voice [sfmod.json] [--game <folder>] [--checker <exe>] [--wwise <folder>] [--vgmstream <folder>] [--masters-dir <folder>]... [--verbose] [--log <file>]
//   sf-mod-build pack [sfmod.json] [--game <folder>] [--verbose] [--log <file>]
//   sf-mod-build zip [sfmod.json] [--verbose] [--log <file>]
//   sf-mod-build verify <zip> --against <zip, folder or Data folder>
//   sf-mod-build repack <zip> --set <name in zip>=<file> [--set ...] --out <new zip>
//   sf-mod-build description [sfmod.json] [--features <file>] [--out <file>] [--verbose] [--log <file>]
//   sf-mod-build description --check <description file> --format <format file> [--live <saved text>]
//   sf-mod-build check [sfmod.json] [--game <folder>] [--checker <exe>] [--require-check] [--verbose] [--log <file>]
//   sf-mod-build build [sfmod.json] [--game <folder>] [--checker <exe>] [--require-check] [--verbose] [--log <file>]
//   sf-mod-build rename [folder] --from <old prefix> --to <new prefix> [--namespace <OLD>=<NEW>] [--exceptions <file>] [--keep <name>]... [--write]
//   sf-mod-build retarget [folder] --from <netN.0> --to <netN.0> [--sdk <version>] [--write]
//   sf-mod-build bump <new version> [sfmod.json] [--write]
//   sf-mod-build kit [sfmod.json] --site nexus|creations --tested <sha256 or checksum file> --out <new folder> [--zip <zip>] [--update <folder>]
//   sf-mod-build kit --archive <kit folder> --to <new folder> --uploaded "<date and link>"
//   sf-mod-build public-copy [sfmod.json] --to <folder> [--write]
//   sf-mod-build art [sfmod.json] [--write]
//   sf-mod-build --help | --version
// Exit codes: 0 OK, 1 the build or the check failed, 2 bad input or setup (a wrong option, a missing tool).
using SfModBuild;

return App.Run(args, new RealHostEnv(), Console.Out);

namespace SfModBuild
{
    internal static class ExitCodes
    {
        public const int Ok = 0;
        public const int Failed = 1;
        public const int BadInput = 2;
    }

    internal static class App
    {
        public static string Version { get; } = VersionOf(typeof(App).Assembly);
        public static string Byline => $"sf-mod-build {Version} by Richard Bejtlich - GPL-3.0 - https://github.com/taosecurity/sf-mod-build";

        public const string Usage =
            "usage: sf-mod-build <command> [options]\n" +
            "commands:\n" +
            "  doctor      find the game, the Creation Kit's tools, .NET and the checker; say how to get anything missing;\n" +
            "              then check the setup (Papyrus logging lines, CreationKitCustom.ini, unpacked script sources)\n" +
            "  validate    check a project file (sfmod.json) and show what a build would use\n" +
            "  compile     compile the mod's Papyrus scripts with the Creation Kit's compiler (never -release);\n" +
            "              --check-only --out <folder> only checks they compile, writing nowhere but <folder>\n" +
            "  plugin      make the plugin in dist with the mod's builder: a .NET project (such as a Mutagen builder),\n" +
            "              any command (builder.command), or a ready plugin copied in (builder.prebuilt), and check\n" +
            "              the project's other plugins (parts) are there; then the project's steps.afterPlugin commands\n" +
            "  voice       make the .wem voice files and .ffxanim lip files of the plugin's new lines from WAVs (the\n" +
            "              voice section): sf-mod-check voice-lines, your own Wwise 2021.1, the Creation Kit's\n" +
            "              LipGenerator and ffxc; pack puts them in Main. With \"xbox\": true it also makes the Xbox\n" +
            "              and PlayStation copies (WEM Opus) for Main_xbox and Main_ps\n" +
            "  pack        pack the compiled scripts and loose files into the BA2s with the Creation Kit's Archive2\n" +
            "              (Main and Textures, and for Creations the _xbox and _ps ones), pack each part's scripts and\n" +
            "              loose files into \"<part> - Main.ba2\" and \"<part> - Textures.ba2\", make the project's\n" +
            "              archives list (packed from a folder, or a ready archive copied); then steps.afterPack\n" +
            "  zip         write the mod's zip reproducibly (same files, same bytes); a mod with parts gets one zip\n" +
            "              per plugin\n" +
            "  verify      compare a zip's files with another zip, a folder or the game's Data folder by checksum\n" +
            "  repack      replace only text entries (README, FEATURES: .md and .txt) in a zip that passed its tests,\n" +
            "              copy every other entry unchanged and prove it by checksum, so the text changes without a rebuild\n" +
            "  description write the Creations description from the mod's FEATURES Markdown: plain text for the\n" +
            "              Creation Kit's Description box, chosen sections and sentences left out, 10,000 characters\n" +
            "              at most, CRLF; with --check, a Nexus description against your house format and the live text\n" +
            "  check       run sf-mod-check (or sfmodcheck) release on the zip (on each zip, for a mod with parts)\n" +
            "  build       compile, plugin, voice (with a voice section), pack, zip and check in order\n" +
            "  rename      rename the mod's own record names (an EditorID prefix) and script namespace in its source\n" +
            "              files and ids.lock.json keys, keeping the names bej-exceptions.txt lists; a dry run\n" +
            "              unless --write\n" +
            "  retarget    move a .NET tool's folder (such as the mod's builder) from one .NET version to the next:\n" +
            "              edit its target and global.json's SDK version and list every other place that names the old\n" +
            "              version; a dry run unless --write\n" +
            "  bump        change the mod's version in sfmod.json and in every place its bump section names, and list\n" +
            "              every other line that names the old version; a dry run unless --write\n" +
            "  kit         put the tested zip, store texts, page fields and pictures of one upload (Nexus or Creations)\n" +
            "              in a new folder with their checksums, and show what changes on the page; with --archive, file\n" +
            "              it away after your upload\n" +
            "  public-copy copy the files a mod shares from its private project to the folder you publish, and stop on a\n" +
            "              file that isn't shared or holds a private word; a dry run unless --write\n" +
            "  art         make the store pictures (Nexus, Creations) from your snapshots: crop, paint over, title and\n" +
            "              caption, at each site's size, and stop on a title outside the area the site keeps visible;\n" +
            "              a dry run unless --write\n" +
            "options for every command:\n" +
            "  --verbose       troubleshooting log on stderr (lines start \"log: \")\n" +
            "  --log <file>    the same log, with times, written to a file\n" +
            "  --help          help for the command\n" +
            "sf-mod-build --version    the version\n" +
            "exit codes: 0 OK, 1 the build or check failed, 2 bad input or setup";

        public static int Run(string[] args, IHostEnv env, TextWriter stdout)
        {
            try
            {
                if (args.Length == 0 || args[0] is "--help" or "-h" or "/?" or "help")
                {
                    stdout.WriteLine(Byline);
                    stdout.WriteLine(Usage);
                    return args.Length == 0 ? ExitCodes.BadInput : ExitCodes.Ok;
                }
                if (args[0] is "--version" or "-v")
                {
                    stdout.WriteLine(Byline);
                    stdout.WriteLine("Free software: you can share and change it under the GNU GPL version 3. It comes with no warranty.");
                    return ExitCodes.Ok;
                }
                return args[0] switch
                {
                    "doctor" => RunCommand(args, Doctor.Spec, Doctor.Usage, p => Doctor.Run(p, env, stdout), stdout),
                    "validate" => RunCommand(args, Validate.Spec, Validate.Usage, p => Validate.Run(p, stdout), stdout),
                    "compile" => Compile.ReleaseAsked(args[1..], Compile.Spec) is { } why
                        ? Refuse(why)
                        : RunCommand(args, Compile.Spec, Compile.Usage, p => Compile.Run(p, env, stdout), stdout),
                    "plugin" => RunCommand(args, Plugin.Spec, Plugin.Usage, p => Plugin.Run(p, env, stdout), stdout),
                    "voice" => RunCommand(args, Voice.Spec, Voice.Usage, p => Voice.Run(p, env, stdout), stdout),
                    "pack" => RunCommand(args, Pack.Spec, Pack.Usage, p => Pack.Run(p, env, stdout), stdout),
                    "zip" => RunCommand(args, Zip.Spec, Zip.Usage, p => Zip.Run(p, env, stdout), stdout),
                    "verify" => RunCommand(args, Verify.Spec, Verify.Usage, p => Verify.Run(p, stdout), stdout),
                    "repack" => RunCommand(args, Repack.Spec, Repack.Usage, p => Repack.Run(p, stdout), stdout),
                    "description" => RunCommand(args, Description.Spec, Description.Usage, p => Description.WithUtf8Console(stdout, w => Description.Run(p, w)), stdout),
                    "check" => RunCommand(args, Check.Spec, Check.Usage, p => Check.Run(p, env, stdout), stdout),
                    "rename" => RunCommand(args, Rename.Spec, Rename.Usage, p => Rename.Run(p, stdout), stdout),
                    "retarget" => RunCommand(args, Retarget.Spec, Retarget.Usage, p => Retarget.Run(p, stdout), stdout),
                    "bump" => RunCommand(args, Bump.Spec, Bump.Usage, p => Bump.Run(p, stdout), stdout),
                    "kit" => RunCommand(args, Kit.Spec, Kit.Usage, p => Description.WithUtf8Console(stdout, w => Kit.Run(p, w)), stdout),
                    "public-copy" => RunCommand(args, PublicCopy.Spec, PublicCopy.Usage, p => Description.WithUtf8Console(stdout, w => PublicCopy.Run(p, w)), stdout),
                    "art" => RunCommand(args, Art.Spec, Art.Usage, p => Description.WithUtf8Console(stdout, w => Art.Run(p, w)), stdout),
                    "build" => Compile.ReleaseAsked(args[1..], Build.Spec) is { } buildWhy
                        ? Refuse(buildWhy)
                        : RunCommand(args, Build.Spec, Build.Usage, p => Build.Run(p, env, stdout), stdout),
                    _ => Unknown(args[0]),
                };
            }
            catch (Exception e)
            {
                // anything not caught on the way: one RESULT line and exit 2, the full error in the log
                stdout.WriteLine($"RESULT: CANNOT RUN ({e.GetType().Name}: {e.Message})");
                Console.Error.WriteLine(Log.On ? "The log has the full error." : "For the full error, run again with --log sf-mod-build-log.txt and look at that file.");
                Log.Write($"stopped: {e}");
                return ExitCodes.BadInput;
            }
            finally { Log.Close(); }
        }

        static int Refuse(string why)
        {
            Console.Error.WriteLine(why);
            return ExitCodes.BadInput;
        }

        static int Unknown(string command)
        {
            Console.Error.WriteLine($"unknown command \"{command}\". Run sf-mod-build --help to see the commands.");
            return ExitCodes.BadInput;
        }

        /// <summary>Parses a command's options, starts the log, prints help when asked, then runs it.</summary>
        static int RunCommand(string[] args, ArgSpec spec, string usage, Func<ParsedArgs, int> run, TextWriter stdout)
        {
            var p = Args.Parse(args[1..], spec, out var error);
            if (p == null)
            {
                Console.Error.WriteLine(error);
                Console.Error.WriteLine(usage);
                return ExitCodes.BadInput;
            }
            if (p.Has("--help"))
            {
                stdout.WriteLine(usage);
                return ExitCodes.Ok;
            }
            if (p.Has("--verbose")) Log.ToStderr();
            if (p.Get("--log") is { } logFile && Log.ToFile(logFile) is { } logError)
            {
                Console.Error.WriteLine(logError);
                return ExitCodes.BadInput;
            }
            Log.Write($"{Byline}");
            Log.Write($"command line: {string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))}");
            Log.Write($"working folder: {Environment.CurrentDirectory}");
            var code = run(p);
            Log.Write($"exit code {code}");
            return code;
        }

        /// <summary>"0.1.0+abc123" becomes "0.1.0".</summary>
        public static string VersionOf(System.Reflection.Assembly a)
        {
            var info = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(a)?.InformationalVersion;
            if (info != null) return info.Split('+')[0];
            return a.GetName().Version is { } v ? (v.Build >= 0 ? v.ToString(3) : v.ToString()) : "unknown";
        }
    }
}
