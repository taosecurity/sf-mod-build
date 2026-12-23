# sf-mod-build

sf-mod-build builds a Starfield mod from one project file: you describe your mod once in `sfmod.json`, and one
command turns its scripts and its plugin builder into a zip that Vortex and Mod Organizer 2 install as is (one zip
per plugin, when the mod has more than one). It also
comes with a starter project (`dotnet new sfmod`), so a new mod builds on the first try.

Download the latest release from [Releases](https://github.com/taosecurity/sf-mod-build/releases); [Install](#install)
has the steps.

## First command

With the tool installed (see [Install](#install)), open a Command Prompt and check that it can find everything it
needs:

```
sf-mod-build doctor
```

It lists the game, the Creation Kit's compiler, Archive2 and script sources, the .NET SDK and the checker, and says
how to get anything that's missing. Then make a mod and build it:

```
dotnet new sfmod -n MyMod --prefix MYM
cd MyMod
sf-mod-build build
```

The last line says `RESULT: OK, built ...\MyMod-0.1.0.zip`. Drop that zip onto Vortex or MO2.

For AI assistants: step-by-step instructions are in [AGENTS.md](AGENTS.md).

## Example

`doctor` on a PC with the Steam game, the Creation Kit and the .NET SDK, but no checker yet. After the tools a build
needs, it checks the settings you want for testing and the Creation Kit, and gives the exact lines to add (output
shortened):

    > sf-mod-build doctor
    FOUND    Starfield: C:\Program Files (x86)\Steam\steamapps\common\Starfield (Steam folder)
    FOUND    Papyrus compiler: C:\Program Files (x86)\Steam\steamapps\common\Starfield\Tools\Papyrus Compiler\PapyrusCompiler.exe
    FOUND    Archive2: C:\Program Files (x86)\Steam\steamapps\common\Starfield\Tools\Archive2\Archive2.exe
    FOUND    Script sources (ContentResources.zip): C:\Program Files (x86)\Steam\steamapps\common\Starfield\Tools\ContentResources.zip
    FOUND    .NET SDK: C:\Program Files\dotnet\dotnet.exe (SDK 10.0.402, 10.0.403, 10.0.404)
    WARNING  Checker: not found
             what it is for: checks the finished zip (release check); without it the build still works, unchecked
             how to get it: Get sf-mod-check (called sfmodcheck before its rename) from https://github.com/taosecurity/sf-mod-check/releases. Put it on PATH, or give it with --checker <exe>.
    ...
    setup (not needed to build; recommended for testing and the Creation Kit):
    WARNING  CreationKitCustom.ini (Creation Kit settings): C:\Program Files (x86)\Steam\steamapps\common\Starfield\CreationKitCustom.ini: the file isn't there (or this account can't see it)
             what it is for: the Creation Kit's own settings: the Material Editor works from the unpacked materials, scripts are found in Data\Scripts\Source, and loose files win while you test
             fix: make C:\Program Files (x86)\Steam\steamapps\common\Starfield\CreationKitCustom.ini with these lines:
                 [Materials]
                 bUseCompiledDB=0
                 [Papyrus]
                 sScriptSourceFolder="Data/Scripts/Source"
                 [Archive]
                 bInvalidateOlderFiles=1
    ...
    RESULT: OK, ready to build (with 4 WARNINGS: see above)

Then `build` on a small test mod called AssetTest, made from the starter with a mesh, a material and a texture added
in its `Assets` folder, with sf-mod-check 0.9.1 given as the checker (folder names shortened to `C:\Mods\AssetTest`
and `C:\Tools`):

    > sf-mod-build build --checker C:\Tools\sf-mod-check.exe
    == compile
    game script sources: ...\sf-mod-build\vanilla\b5f3f66d6041193c2db139c50a8a4a2da7a80c862a95ba5eec929c7a2c42983c\Scripts\Source
    compiled ATM\StarterQuestScript.psc
    RESULT: OK, 1 script(s) compiled into C:\Mods\AssetTest\.build\stage\Scripts
    == plugin
    running the builder: AssetTest.Builder.csproj (the first run restores and builds it, which can take a few minutes)
             gap check: RESULT: OK (0 errors, 0 warnings)
    built    C:\Mods\AssetTest\dist\AssetTest.esm (810 bytes)
    RESULT: OK, AssetTest.esm built into C:\Mods\AssetTest\dist
    == pack
    staged   2 general and 1 texture file(s) from C:\Mods\AssetTest\Assets
    packed   C:\Mods\AssetTest\dist\AssetTest - Main.ba2 (871 bytes)
    packed   C:\Mods\AssetTest\dist\AssetTest - Textures.ba2 (122 bytes)
    RESULT: OK, "AssetTest - Main.ba2" and "AssetTest - Textures.ba2" made in C:\Mods\AssetTest\dist
    == zip
    zipped   AssetTest - Main.ba2
    zipped   AssetTest - Textures.ba2
    zipped   AssetTest.esm
    zipped   LICENSE-AssetTest.txt
    zipped   README-AssetTest.md
    sha256   92f912185c08be39cf749d5c5eef451570b5581d68fe4c58cdab24a945c49d17
    RESULT: OK, C:\Mods\AssetTest\AssetTest-0.1.0.zip written (5 files, 3154 bytes)
    == check
    checking AssetTest-0.1.0.zip with sf-mod-check.exe
             sf-mod-check 0.9.1 release (basic profile): AssetTest-0.1.0.zip (5 files, 1 plugins, 2 archives)
             NOTE     [dmmdeps] DMMDeps wasn't given (--dmmdeps), so only sf-mod-check's own check of the files the plugins need ran: attached scripts and model paths. Textures, materials and voice files were not checked.
             NOTE     [plugin-check] AssetTest.esm: OK, 0 errors, 0 warnings (light master, 0 masters, 3 records, 0 overrides (0 ITM), 2 links)
             NOTE     [mutagen-gap] AssetTest.esm: 3 own records, 0 overrides, 0 compared with their master's copy
             RESULT: OK (0 problems, 0 to review, 0 warnings)
             sf-mod-check 0.9.1 by Richard Bejtlich - GPL-3.0 - https://github.com/taosecurity/sf-mod-check
    RESULT: OK, AssetTest-0.1.0.zip passed the release check
    RESULT: OK, built C:\Mods\AssetTest\AssetTest-0.1.0.zip

The `gap check:` line comes from BuildKit's own gap check, which the starter's builder runs when it finds sf-mod-check
(the checker given with `--checker` or `check.checker`, else `BUILDKIT_SFMODCHECK`, else PATH). `build` always shows its result line (and its ERROR lines, if any). When the check couldn't run, `build` shows
`gap check: NOT RUN (...)` instead. The rest of the builder's lines (what BuildKit changed, and the full gap check
output) show with `--verbose`, or in the file you give `--log`.

The Creations check is a separate run, on the `creations-out` folder (made with `"xbox": true`), not on the PC zip:
`sf-mod-check release creations-out --profile creations` (if `sfmod.json` sets `"creationsOut"`, use that folder instead). The `check` step in `build` runs sf-mod-check on the PC
zip only, so `build` doesn't run the Creations check; with `"xbox": true` it ends by printing that command with your
creations-out folder in it. When a plugin in `parts` has scripts or loose files, each plugin has its own folder in
creations-out, and `build` prints one command for each, a part's with `--masters-dir <dist>`, since its master is there.

If you still have a copy of the checker from before its rename, called `sfmodcheck.exe`, sf-mod-build finds and runs
it the same way.

## What it does

One `sf-mod-build build` runs five steps in order and stops at the first one that fails:

1. It compiles your Papyrus scripts with **your own** Creation Kit compiler (never with `-release`, so your
   `Debug.Trace` logging keeps working).
2. It runs your mod's Mutagen builder (for example one made with BuildKit) to write the plugin, or a command of your
   own that writes it, or copies a plugin you already made.
   With a voice section, it then makes the voice and lip files of your new lines from WAVs, with **your own**
   Wwise and the Creation Kit's lip tools (see [New voice lines](#new-voice-lines-wav-to-wem-and-lip-files)).
3. It packs the compiled scripts and your loose files (meshes, materials, sounds, terrain) into `<Plugin> - Main.ba2`
   and your textures into `<Plugin> - Textures.ba2`, with **your own** Creation Kit Archive2 (and the Xbox archives
   for Creations, if you ask for them).
4. It writes a zip that Vortex and Mod Organizer 2 install as is. `zip` writes the same bytes every time from the same
   files and git commit; a fresh Papyrus compile changes the scripts' archive (see [Reproducible builds](#reproducible-builds)).
   A mod with more than one plugin gets one zip per plugin (see [More plugins: parts](#more-plugins-parts)).
5. It runs the `release` check of sf-mod-check on each zip, when you have it.

sf-mod-build ships no game files. It uses the Papyrus compiler, Archive2 and script sources that the Creation Kit
installs into your own copy of the game.

## What you need

Platforms: Tested on PC (Steam) and Xbox. PS5 is not tested.

- Windows 10 or 11 (the Creation Kit's compiler and Archive2 are Windows programs).
- Starfield on **Steam**, with the **Starfield Creation Kit** installed from Steam (Library > Tools). The Creation
  Kit puts `Tools\Papyrus Compiler\PapyrusCompiler.exe`, `Tools\Archive2\Archive2.exe` and
  `Tools\ContentResources.zip` (the game's script sources) into the game folder.
- The **.NET 10 SDK**: https://dotnet.microsoft.com/download. Your mod's builder is built with it, and the tool needs the
  .NET 10 runtime (the SDK includes it).
- Optional: **sf-mod-check** 0.7.0 or later (0.7.0 added the `release` command that sf-mod-build runs), from
  https://github.com/taosecurity/sf-mod-check/releases. Unzip it and put its folder on PATH, or give the full path
  of `sf-mod-check.exe` with `--checker`. sf-mod-build finds it under its new name `sf-mod-check` or its old name
  (`sfmodcheck`, before the rename). Without it the build still works, but the zip isn't checked. A checker given
  with `build --checker` or `check.checker` is also handed to BuildKit's gap check (as `BUILDKIT_SFMODCHECK`, in
  place of any value you set yourself) when it is sf-mod-check 0.15.0 or later, the first with the `gap` command; an
  older one gets a `note:` line, and the gap check looks for sf-mod-check itself. `check.movedRefs` needs
  sf-mod-check 0.31.0 or later.

## Install

To open a Command Prompt in a folder: open the folder in File Explorer, click the address bar at the top, type `cmd`
and press Enter. A Command Prompt window opens in that folder, ready for the commands below.

Pick one way to install the tool:

- **As a dotnet tool** (needs the .NET SDK, which you need anyway): download `sf-mod-build.0.12.2.nupkg` from the
  [release](https://github.com/taosecurity/sf-mod-build/releases) into a folder of its own, open a Command Prompt
  in that folder, and run:

  ```
  dotnet tool install --global sf-mod-build --add-source .
  ```

  Update later with `dotnet tool update --global sf-mod-build --add-source <that folder>`.
- **As a program**: download `sf-mod-build-0.12.2-win-x64.zip` from the release and check it against
  `SHA256SUMS` (`certutil -hashfile sf-mod-build-0.12.2-win-x64.zip SHA256` prints the hash; in Git Bash or on Linux,
  `sha256sum -c SHA256SUMS` in the download folder checks every file, from 0.2.1 on). Right-click the zip,
  choose **Extract All...**, and put that folder on PATH (or call `sf-mod-build.exe` by its full path). Keep the
  folder's files together: `art` needs the `libSkiaSharp.dll` beside the program.
- **From source**: `dotnet build src\SfModBuild -c Release`; the program is
  `src\SfModBuild\bin\Release\net10.0\sf-mod-build.exe`.

Then install the starter template. Unzip `sf-mod-build-template-0.12.2.zip` from the release into a folder of its
own, for example `C:\Tools\sfmod-template`, and give that folder to `dotnet new install`:

```
dotnet new install C:\Tools\sfmod-template
```

From a clone of this repo, run `dotnet new install templates\sfmod` in the repo's folder instead.
`dotnet new uninstall <the same full path>` removes it again.

## Words used here

- **Plugin:** a mod's data file (`.esm`, `.esp` or `.esl`). It adds or changes records in the game.
- **Master:** a plugin that another plugin needs loaded before it. Starfield.esm is the master of nearly every mod.
- **Light master:** a master plugin flagged to use a small slot, so it doesn't count toward the limit of about 250
  full plugins. The starter project makes one.
- **Record:** one thing in a plugin, such as a weapon, a quest, a location or a setting.
- **EditorID:** a record's readable name, such as `Ammo_556`, used by the Creation Kit and xEdit.
- **Papyrus:** Starfield's scripting language. Scripts are written as `.psc` source files and compiled into `.pex`
  files that the game runs.
- **BA2:** Bethesda's archive format. Mods pack their scripts, models and textures into `.ba2` files.
- **Creation Kit (CK):** Bethesda's official editor for making Starfield mods. It also installs the Papyrus compiler
  and Archive2, the tool that makes BA2 files.
- **Mutagen:** a .NET library for reading and writing Bethesda plugins. A Mutagen builder is a small C# program that
  writes your plugin.
- **BuildKit:** a library on top of Mutagen that the starter project's builder uses.
- **Creations:** Bethesda's own mod service, which also reaches Xbox; a Creation needs Xbox BA2s as well.
- **Loose files:** game files (meshes, textures, sounds) that sit in folders under `Data` instead of inside a BA2.
  They are handy while you work; a release packs them into archives.

## The starter project

```
dotnet new sfmod -n MyMod --prefix MYM --mod-author "Your Name"
```

- `-n` is the mod's name (also the plugin `MyMod.esm` and the folder).
- `--prefix` is the short prefix for the mod's EditorIDs and its Papyrus namespace (default `MYM`).
- `--mod-author` goes into the plugin header and the LICENSE (default "Your Name").

You get these files:

- `sfmod.json`, the project file.
- A `Builder` project that makes a small light master with one quest. It uses the nuget packages
  `Taosecurity.Starfield.BuildKit` 0.10.2 and `Mutagen.Bethesda.Starfield` 0.55.0, both pinned exactly. For sf-mod-build 0.12.2
  a full `build` of the starter with these pins ran on a Steam PC with .NET SDK 11.0.101 and passed sf-mod-check
  0.36.0's release check; the built mod was not loaded in the game.
  Each sf-mod-build release pins the BuildKit version it was tested with, and your project keeps the version it was
  made with. When BuildKit's [changelog](https://github.com/taosecurity/BuildKit/blob/main/CHANGELOG.md) lists a fix
  for something your builder uses, change that version in `Builder\<your mod>.Builder.csproj` and run
  `sf-mod-build build`.
  The builder needs the .NET 10 SDK. BuildKit 0.6.0 and later have quest helpers you can use for the quests you add (the
  starter's own quest doesn't use them).
- A commented-out `"assets"` line in `sfmod.json`, for when you add meshes, textures or sounds (see
  [Loose files](#loose-files-meshes-textures-and-sounds)).
- One starter script, `Scripts\Source\MYM\StarterQuestScript.psc`, that writes `[MyMod]` lines to the Papyrus log.
- A "Show Debug Messages (PC only)" switch in the mod's own Gameplay Options group.
- A README that says how to turn on Papyrus logging, and a LICENSE to fill in.

The starter mod edits no vanilla records.

## Commands

Every command takes the project file, or the folder that holds it, as its first argument; the default is
`sfmod.json` in the current folder. `--game <folder>` points at the game folder (the one holding `Starfield.exe`)
when it isn't found by itself. Every command has `--help`.

| Command | What it does |
|---|---|
| `sf-mod-build doctor [--game <folder>] [--checker <exe>] [--my-games <folder>]` | Finds the game, the Creation Kit's tools, .NET and the checker, and says how to get anything missing. Then it checks your setup (see [Setup checks](#setup-checks-in-doctor)). |
| `sf-mod-build validate [<sfmod.json>]` | Checks the project file and prints what a build would use. Each problem names the field and the fix. |
| `sf-mod-build compile [<sfmod.json>] [--game <folder>] [--check-only --out <folder>]` | Compiles the scripts into `<stage>\Scripts` (stage is emptied first), and each part's scripts into `<stage>\parts\<part>\Scripts` (see [More plugins](#more-plugins-parts)). Never `-release`: asking for it is refused with the reason. With `--check-only --out <folder>` it only proves that every script compiles, and writes the `.pex` files into `<folder>` instead (see [Check that the scripts compile](#check-that-the-scripts-compile-compile---check-only)). `pack` refuses until a `compile` has ended OK (see [After a step that failed or was stopped](#after-a-step-that-failed-or-was-stopped)). |
| `sf-mod-build plugin [<sfmod.json>] [--game <folder>]` | Deletes what earlier builds made in dist (see [What dist may hold](#what-dist-may-hold)) and makes the plugin there with the builder: it runs `dotnet run -c Release --project <builder> -- <args>` (`builder.project`), runs your own command (`builder.command` followed by `builder.args`), or copies a ready plugin (`builder.prebuilt`). See [Other kinds of builder](#other-kinds-of-builder). It stops (exit 1) when a plugin listed in `parts` isn't in dist. Then it runs your `steps.afterPlugin` commands (see [Your own steps](#your-own-steps)). |
| `sf-mod-build voice [<sfmod.json>] [--game <folder>] [--checker <exe>] [--wwise <folder>] [--vgmstream <folder>] [--masters-dir <folder>]...` | Makes the `.wem` voice files and `.ffxanim` lip files of the plugin's new lines from your WAVs, into `<voice.out>\data` (see [New voice lines](#new-voice-lines-wav-to-wem-and-lip-files)). It needs sf-mod-check 0.21.0 or later, your own Wwise 2021.1 and the Creation Kit. With `"xbox": true` it also makes the Xbox and PlayStation 5 copies (see [Console voice](#console-voice-with-xbox-true)). With no voice section it does nothing. It refuses (exit 2) after a `plugin` step that didn't end OK. |
| `sf-mod-build pack [<sfmod.json>] [--game <folder>]` | Packs the compiled scripts and the general loose files into `<plugin> - Main.ba2` and the textures into `<plugin> - Textures.ba2`, in dist; with `"xbox": true` it also fills creations-out with dist's files plus `<plugin> - Main_xbox.ba2` and `<plugin> - Textures_xbox.ba2`, plus `<plugin> - Main_ps.ba2` and `<plugin> - Textures_ps.ba2` for PlayStation 5 (with voice in Main, Main_xbox and Main_ps hold the console voice files, see [Console voice](#console-voice-with-xbox-true); otherwise they are copies of the PC archives), first deleting only what earlier builds made there (see [What creations-out may hold](#what-creations-out-may-hold)). It also packs each part's scripts and loose files into `<part> - Main.ba2` and `<part> - Textures.ba2` (see [More plugins](#more-plugins-parts)) and makes each archive in the `archives` list (see [More archives](#more-archives-voices-and-ready-archives)). Then it runs your `steps.afterPack` commands. Before it changes anything it refuses (exit 2) what a failed or stopped step left (see [After a step that failed or was stopped](#after-a-step-that-failed-or-was-stopped)), a script of the project with no compiled file, and a ready archive that isn't whole or can't be read. An archive Archive2 made that isn't whole fails the step (exit 1). |
| `sf-mod-build zip [<sfmod.json>] [--source-date <time>]` | Writes the zip: dist's files plus `zip.files`, sorted, with timestamps from the mod's last git commit (`--source-date` or `SOURCE_DATE_EPOCH` overrides), so the same inputs give the same bytes. It also writes `<zip>.files.sha256` beside the zip (see [Reproducible builds](#reproducible-builds)). Never `.psc`. A `.ba2` in dist that the build doesn't make and `zip.archives` doesn't list stops it (exit 2, naming the file); so does an archive from `archives` or `zip.archives`, or a plugin or archive of `parts`, that isn't in dist, and a plugin in dist that is neither `plugin` nor a part (unless `zip.split` is `false`). An archive that isn't whole, such as a cut-short one left by a `pack` that was stopped, also stops it: run `pack` again. An archive made without a list of file names (Archive2's `-nostrings`) can't be checked for that, and is taken. It also refuses (exit 2) after a `plugin` or `pack` step that didn't end OK. It warns when a file in dist has the name of a part's file, because both zips would hold that name. `zip.files` takes no archives. A mod with `parts` gets one zip per plugin (see [More plugins](#more-plugins-parts)). |
| `sf-mod-build verify <zip> --against <zip, folder or Data folder>` | Compares every file in a zip with the file of the same name in another zip, a folder or the game's Data folder, by SHA-256. One line per file (`ok`, `DIFFERS` or `MISSING`). Exit 0 when all match, 1 when one differs or is missing, 2 when it can't check. The `zip.files` entries (such as the README and LICENSE every mod from the starter template has) are never in dist, so `--against dist` shows them as `MISSING`: compare with an unzipped copy of the zip or the Data folder instead. |
| `sf-mod-build check [<sfmod.json>] [--game <folder>] [--checker <exe>] [--masters-dir <folder>]... [--require-check]` | Runs `<checker> release <zip> --data <game>\Data` on each zip, and reports the worst result. A part's zip also gets `--masters-dir <dist>`, because its master (the main plugin) is in the main zip. Each `--masters-dir` (it can be given more than once) is passed to the checker, for a master plugin that isn't in the Data folder, such as another mod's folder in your mod manager; a folder that isn't there stops it with exit 2. With a part's zip to check, it refuses (exit 2) after a `plugin` step that didn't end OK. No checker is a WARNING, or a failure with `--require-check`. |
| `sf-mod-build build [<sfmod.json>] [--game <folder>] [--checker <exe>] [--masters-dir <folder>]... [--wwise <folder>] [--vgmstream <folder>] [--source-date <time>] [--require-check]` | compile, plugin, voice (only with a voice section), pack, zip and check in order; stops at the first step that fails. |
| `sf-mod-build repack <zip> --set <name in zip>=<file>... --out <new zip>` | Writes a copy of a zip that passed its tests with only its text entries (`.md` and `.txt`) replaced, and proves the rest unchanged (see [Change a zip's text without a rebuild](#change-a-zips-text-without-a-rebuild-repack)). A zip with an archive that isn't whole is refused. |
| `sf-mod-build description [<sfmod.json>] [--features <file>] [--out <file>]` | Turns the mod's FEATURES Markdown into the plain text of the Creation Kit's Description box and counts it against the box's 10,000 characters (see [The Creations description](#the-creations-description-description)). |
| `sf-mod-build description --check <file> --format <format file> [--live <saved text>]` | Checks a Nexus Mods description against your own house format, and compares its sentences with a copy of the live page's text. Writes nothing. See [Check a Nexus description](#check-a-nexus-description-description---check). |
| `sf-mod-build rename [<folder>] --from <old prefix> --to <new prefix> [--namespace <OLD>=<NEW>] [--exceptions <file>] [--keep <name or prefix*>]... [--write]` | Renames the mod's own record names (an EditorID prefix) and script namespace in its source files and `ids.lock.json` keys, keeping the names `bej-exceptions.txt` lists. A dry run unless `--write`; see [Rename a mod's names](#rename-a-mods-names-rename). |
| `sf-mod-build retarget [<folder>] --from <netN.0> --to <netN.0> [--sdk <version>] [--write]` | Moves a .NET tool's folder (such as a mod's builder) from one .NET version to the next, and lists what's left to change by hand. A dry run unless `--write`. See [Move a tool to the next .NET version](#move-a-tool-to-the-next-net-version-retarget). |
| `sf-mod-build bump <new version> [<sfmod.json>] [--write]` | Changes the mod's version in `sfmod.json` and in every place its `bump` section names, and lists every other line that names the old one. A dry run unless `--write`; see [Change a mod's version](#change-a-mods-version-bump). |
| `sf-mod-build kit [<sfmod.json>] --site nexus\|creations --tested <SHA-256 or checksum file> --out <new folder> [--zip <zip>] [--update <folder>]` | Puts everything one upload needs in a new folder, from the zip you tested. `kit --archive <kit folder> --to <new folder> --uploaded "<date and link>"` files it after you upload. It refuses after a `plugin` or `pack` step that didn't end OK. See [Put together an upload](#put-together-an-upload-kit). |
| `sf-mod-build public-copy [<sfmod.json>] --to <folder> [--write]` | Copies the files the mod shares to the folder you publish, and stops on a file that isn't shared or holds a private word. A dry run unless `--write`. See [A mod's public copy](#a-mods-public-copy-public-copy). |
| `sf-mod-build art [<sfmod.json>] [--write]` | Makes the store pictures from your snapshots. A dry run unless `--write`. See [Store pictures](#store-pictures-art). |
| `sf-mod-build --version` | The version. |

Options for every command: `--verbose` (troubleshooting log on stderr), `--log <file>` (the same log with times, in
a file), `--help`.

The game's script sources are unpacked from `Tools\ContentResources.zip` once (only `Scripts\Source\*.psc` and the
flags file) into `%LOCALAPPDATA%\sf-mod-build\vanilla\<sha256 of the zip>\`, and reused until the Creation Kit
updates that zip. On Linux the folder is `$XDG_DATA_HOME/sf-mod-build` (or `~/.local/share/sf-mod-build`).

### What dist may hold

Before the builder runs, `plugin` deletes what earlier builds made in dist: the names in dist's
`.sf-mod-build-made` list (what the builder, sf-mod-build and your steps wrote last time), the mod's own plugins
and archives (the names sfmod.json gives: the plugin, each part, `<plugin> - Main.ba2` and the other archives
`pack` makes, the `archives` list and `zip.archives`), and half-written zips. Zips stay, and so does a
`zip.folder` inside dist. `creationsOut` can't be dist or inside it, and `zip.folder` can't be stage or inside it: `validate` and
every build refuse that with exit 2, because the next build empties those folders. When dist holds anything else, such as a folder of old copies, your notes or a backup
plugin like `MyMod-backup.esm`, `plugin` deletes nothing and stops with exit 2, naming each one:

    > sf-mod-build plugin
    RESULT: CANNOT BUILD THE PLUGIN (the dist folder C:\Mods\MyMod\dist holds "MyMod-backup.esm", "old" (a folder), which no earlier build listed as its own, and sf-mod-build deletes only the mod's own plugins and archives (the names sfmod.json gives) and what earlier builds made there, so nothing was deleted. Fix: move them out of dist and run again (...), or set "dist" in C:\Mods\MyMod\sfmod.json to a folder of its own).

Move them out of dist. The first build after you update from 0.3.0 or earlier may name your builder's own extra
files this way once, because those versions left no list; delete them and run again. The same goes for files that your
builder or a step made in a run that was stopped (Ctrl+C, a closed window): a stopped run can't list them. The list
never goes in the zip or the Creations set.

### What creations-out may hold

With `"xbox": true`, `pack` remakes creations-out. Before it deletes anything, in dist or in creations-out, it
checks creations-out: it deletes only the names in creations-out's own `.sf-mod-build-made` list (what the last
`pack` put there), the mod's own plugins and archives (as in dist, plus the `_xbox` archives) and the files it is
about to copy there from dist. Anything else, such as a Creations description draft or a folder of your own, stops
`pack` with exit 2, naming each one, and nothing is deleted:

    > sf-mod-build pack
    RESULT: CANNOT PACK (the creations-out folder C:\Mods\MyMod\creations-out holds "CreationDescription-draft.txt", "my drafts" (a folder), which sf-mod-build didn't make, and pack deletes only the mod's own plugins and archives (the names sfmod.json gives) and what earlier builds made there, so nothing was deleted. Fix: move them out of creations-out and run again (sf-mod-build 0.4.0 and earlier left no list of what they made there, so their other files are named here once), or set "creationsOut" in C:\Mods\MyMod\sfmod.json to a folder of its own).

Zips stay: when `zip.folder` is creations-out, `pack` leaves the zips there alone, and when `zip.folder` is inside
it, `pack` leaves that folder alone. It can't be in the folder of a plugin's own set (below): `validate` and every
build refuse that with exit 2. Any other zip in creations-out stops `pack` like any other file of yours. A
creations-out folder that is a link or junction is refused too. When you upload, take the plugin and the
archives; the `.sf-mod-build-made` list stays behind.

When a plugin in `parts` has scripts or loose files, each plugin's set is in its own folder in creations-out (see
[More plugins](#more-plugins-parts)). Each folder has its own list, the same rule holds in each, and when a build
changes between the one set and the folders, `pack` removes the old sets. When nothing is left to pack, it removes
only their archives (see [Limits](#limits)).

### After a step that failed or was stopped

A step that fails, or is stopped (Ctrl+C, a closed window), can leave files half made. `build` stops there. A step you
then run by itself refuses what that step left (exit 2) and names the step to run again. Until it ends OK, a step
leaves a small mark file:

| Mark | Left by | Refuses while it is there |
|---|---|---|
| `compile-unfinished.txt` in the stage folder | `compile` (not `--check-only`) | `pack` |
| `dist-unfinished.txt` beside the dist folder | `plugin`, with its `steps.afterPlugin` commands | `voice`, `pack`, `zip`, `kit`, and `check` when a part has its own zip |
| `voice-unfinished.txt` in `voice.out` | `voice`, from before it lists the lines: so also when sf-mod-check can't list them (a forgotten `--masters-dir`, say), when another program has a file open that it needs, and when Wwise makes none | `pack` |
| `dist-unfinished.txt` beside the dist folder | `pack`, with its `steps.afterPack` commands | `zip` and `kit`, unless `pack` stopped while it copied files to its staging folder (they print a WARNING then); once one of the commands had started, also `voice`, `pack`, and `check` when a part has its own zip |

`check` looks at a mark only when it finds a checker. With none, it ends `RESULT: OK, not checked (no checker)`, or
`CANNOT CHECK` when a check is required.

To clear a mark, run the step it names until it ends OK and then the steps after it, or run `build`. You don't delete
a mark by hand. A step that is refused before it changes anything (a mistake in `sfmod.json`, a missing sf-mod-check or
game folder, a file of yours in dist) leaves none, so the steps after it still run.

`voice` needs Wwise only when it has something to make. With nothing to make, it runs on a PC without Wwise, and you can
still pack voice files that are already made:

- Files an earlier `voice` run made from your WAVs: keep them in `voice.out` with its `cache.json`, and keep the WAV of
  every line in your recordings folder. The WAVs, the words of the lines and your `voice` settings must be unchanged. Copy
  the WAVs along when you move a project: `voice` deletes the finished files of a line whose WAV is gone, prints a WARNING
  that the line stays silent, and ends `RESULT: OK`.
- `.wem` files in `assets.source` or an `archives` source, and recordings that `voice.reuse` copies, when your recordings
  folder has no WAV for the same lines.

With `"xbox": true`, the console copies of these files must be made already too, and still be in `voice.out`. If not,
`voice` needs Wwise to make them, and vgmstream for a file with no WAV.

When a new line or a new recording is waiting and `voice` can't find Wwise or the Creation Kit's Wwise project, it leaves
its mark: `pack` refuses, and `zip` by itself warns or refuses. Give `--wwise` your Wwise folder, or install Wwise and the
Creation Kit, then run `voice` or `build` again. Taking the new recording away again and running `voice` clears the mark too. For a
line you recorded again, put the old WAV back: if you only delete the new one, the line ships silent. No mark goes in a
zip or a Creations set. Projects made before 0.12.1 should add `dist-unfinished.txt` (your dist folder's name, then
`-unfinished.txt`) to `.gitignore`.

- After a failed `compile` or `voice`, `zip` and `kit` run by themselves still take the archives of the last `pack` that
  ended OK. So they do after a `pack` that stopped while it copied files to its staging folder (`pack` in the stage
  folder), such as when another program has a file there open. That is on purpose: those are whole, and hold nothing of
  the failed run. They are older than your sources, so both print a WARNING that names the failed step and says so. The
  `RESULT` line and the exit code (0) stay the same. To get your newest files, run that step until it ends OK, then `pack`
  and `zip`. When there is no such archive in dist, `zip` refuses (exit 2).
- A `pack` that was refused before it copied or changed anything (a script has no compiled file, say) leaves no mark.
  `zip` and `kit` run by themselves then take the archives of the last `pack` that ended OK, with no WARNING. Correct what
  `pack` named and run it until it ends OK before you run `zip`.
- When a `steps.afterPack` command failed or was stopped, every step in that row refuses until you run `build` (or
  `plugin`, then the steps after it). Only that clears what the command left in dist. When it was stopped, `plugin` may
  name a file it had made there, because nothing tells it from one of yours: delete it and run again.
- After a stopped `plugin`, the next one may name files that the builder or a `steps.afterPlugin` command had made in dist:
  delete them and run again.
- A file you put in dist after a step failed or was stopped is still yours: `plugin` names it and deletes nothing, unless
  dist's list has its name (then it counts as the build's, as always).

## The project file, sfmod.json

Paths are relative to the folder that holds `sfmod.json`. Comments (`//` and `/* */`) and trailing commas are
allowed.

```jsonc
{
  "plugin": "MyMod.esm",                       // the plugin file the builder writes into dist (required)
  "name": "MyMod",                             // the mod's name for the zip (default: the plugin name without .esm)
  "version": "0.1.0",                          // numbers and dots (required)
  "scripts": {                                 // leave out when the mod has no scripts
    "source": "Scripts/Source",                // one folder, or a list of folders (default Scripts/Source)
    "namespaces": ["MYM"],                     // every .psc in <source>/<namespace>/ ...
    "files": ["MYM/MyQuestScript"],            // ... or an explicit list (namespace/name, .psc optional)
    "optimize": true                           // false compiles without -optimize (default true; parts follow it)
  },
  "builder": {                                 // exactly one of project, command and prebuilt (required)
    "project": "Builder",                      // a folder holding one .csproj, or the .csproj itself, run with dotnet run
    "command": ["python", "tools/build.py"],   // ... or any program and its first arguments (a list, never a shell)
    "prebuilt": "Original/MyMod.esm",          // ... or a ready plugin, copied into dist under the plugin name
    "args": ["{data}", "{dist}", "{version}"]  // what the builder is given (required with project and command,
  },                                           // refused with prebuilt)
  "steps": {                                   // your own commands, each a list like builder.command (optional):
    "afterPlugin": [["python", "tools/copy_voice.py", "{dist}"]],  // run at the end of plugin ...
    "afterPack": [["tools/check_archives.cmd", "{dist}"]]          // ... and at the end of pack, in order
  },
  "dist": "dist",                              // the plugin and the BA2 go here (default dist)
  "stage": ".build/stage",                     // compiled scripts go here (default .build/stage)
  "xbox": false,                               // also make the "_xbox" archives in creations-out
  "creationsOut": "creations-out",             // where the Creations upload set goes (default creations-out; not inside dist)
  "assets": {                                  // leave out when the mod has no loose files
    "source": "Assets",                        // a folder laid out like Data: Meshes\, Materials\, Textures\ ...
    "xboxTextures": "Assets-xbox"              // optional: Xbox-format .dds files for the _xbox texture archive
  },
  "archives": [                                // more archives pack makes in dist, "<plugin> - <suffix>.ba2" (optional)
    { "suffix": "Voices", "source": "Voices", "compression": "none" },  // a folder laid out like Data, packed ...
    { "suffix": "Extra", "file": "Original/MyMod - Extra.ba2" }        // ... or a ready archive, copied as it is
  ],
  "parts": [                                   // other plugins your builder writes into dist (optional)
    { "plugin": "MyMod-Extra.esm", "scripts": { "namespaces": ["MYMX"] },   // with its own scripts,
      "assets": { "source": "Assets-Extra" },                                //   loose files
      "files": { "README-Extra.md": "README-{plugin}.md" } },                //   and files for its zip ...
    { "plugin": "MyMod-Patch.esm", "zipPart": "Patch" }                     // ... or none; zipPart names its zip
  ],
  "zip": {
    "name": "{name}-{version}.zip",            // the zip's name (default {name}-{version}.zip)
    "folder": ".",                             // where the zip is written (default: the sfmod.json folder)
    "files": { "README.md": "README-{name}.md" },  // extra files: file here -> name inside the zip (never .psc or .ba2)
    "archives": ["MyMod - Extra.ba2"],         // archives your builder writes into dist itself: they ship in the zip
    "split": true                              // with parts: one zip per plugin (default); false: one zip for all
  },
  "check": {
    "checker": "path/to/sf-mod-check.exe",     // default: sf-mod-check or sfmodcheck on PATH
    "required": false,                         // true: a missing checker fails the build
    "args": [],                                // extra options for the checker's release command
    "movedRefs": false                         // true, "spike" or "release": compare each zip with an older build (see below)
  },
  "bump": {                                    // for the bump command (optional)
    "number": [1000, 100, 1],                  // what each part of the version counts, for {number}
    "places": { "README.md": ["Version: {version}"] }  // file -> the texts in it that hold the version
  },
  "creations": {                               // for the description command (optional)
    "features": "FEATURES-MyMod.md",           // the FEATURES Markdown (default FEATURES-{name}.md, else FEATURES.md)
    "drop": ["Credits"],                       // ## or ### headings left out, with everything under them
    "dropSentences": ["See the Nexus page."]   // sentences left out (each must be in the text exactly once)
  },
  // Three more sections, each shown with its command below: "kit", "publicCopy" and "art".
}
```

Builder argument placeholders (in `builder.args`, and in `builder.command` after the program): `{data}` the game's
Data folder, `{dist}`, `{scripts}` the (first) script source folder, `{stage}`, `{version}`; all paths are full
paths. Zip name placeholders: `{name}`, `{plugin}` (without the extension), `{version}`. Steps placeholders: the
builder's, plus `{name}` and `{plugin}` (without the extension).

### Other kinds of builder

The starter project's builder is a .NET project (`builder.project`). Two other kinds are allowed; give exactly one
of the three.

- `"command"`: any program that writes the plugin, as a list: the program first, then its first arguments.
  `builder.args` are added after them. Examples: `["dotnet", "run", "build.cs", "--"]` for a one-file C# program,
  `["python", "tools/build.py"]` for a Python builder, or a script of your own that runs a chain of tools. A
  program with a `/` or `\` in it is a path relative to `sfmod.json`; a bare name such as `python` is looked up on
  PATH. The command runs in the `sfmod.json` folder, without a shell (no `&&`, pipes or wildcards), and has 20
  minutes to finish. .NET isn't needed for this kind unless your command uses it.
- `"prebuilt"`: a plugin that is already made (in the Creation Kit, or by hand). `plugin` copies it into dist under
  the `plugin` name; it may sit outside the mod's folder and is only read. It takes no `args`, and `plugin` needs
  neither the game nor .NET for it.

```jsonc
"builder": { "command": ["python", "tools/build.py", "--out", "{dist}"], "args": ["{version}"] }
```

### Your own steps

`steps` holds commands of your own that sf-mod-build runs for you, so a mod that needs one more job (copying voice
files the builder picked, moving Strings tables into the assets folder, deleting a helper file the builder leaves
in dist, checking the archives) still builds with one `sf-mod-build build`.

- `steps.afterPlugin` runs at the end of `plugin`, after the plugin is checked; `steps.afterPack` runs at the end
  of `pack`. Running `plugin` or `pack` on its own runs its steps too, so one step at a time gives the same result
  as `build`.
- Each command is a list written like `builder.command`: the program first (a path relative to `sfmod.json`, or a
  bare name found on PATH), then its arguments, with the steps placeholders above. They run in order, in the
  `sfmod.json` folder, without a shell, and each has 20 minutes to finish. A `.cmd` or `.bat` program (which
  Windows runs through cmd.exe) gets each argument whole, spaces, `&`, `,` and `=` included, but cmd.exe still
  expands `%NAME%` in it.
- The programs (and the game, when a command uses `{data}`) are looked up before the builder or Archive2 runs, so a
  missing program stops `plugin` or `pack` before it does any work (exit 2).
- A command that exits with anything but 0 stops `plugin` or `pack` (exit 1, and `build` stops there too), and the
  RESULT line names the command, for example
  `RESULT: FAILED at steps.afterPack[1] (python.exe exited with code 3)`. The commands after it don't run, and a
  failed builder or Archive2 run skips the steps. After a `steps.afterPack` command failed, correct it and run `build`.
- A command can't run `sf-mod-build voice`, `pack`, `zip` or `kit` itself: its own step hasn't ended yet, so they
  refuse. So does `check` when a part has its own zip.
- A file that a step (or the builder) makes and that should ship goes in dist, because zip takes dist's files as
  they are (with `"xbox": true`, see [Limits](#limits) for afterPack); a step can rename it there. `zip.files` takes only files that are there before the build, since
  `validate` checks that each one exists.

```jsonc
"steps": { "afterPlugin": [["python", "tools/after.py", "{dist}/{plugin}.esm", "{name} {version}"]] }
```

```text
> sf-mod-build plugin
running the builder: python.exe (builder.command)
built    C:\Mods\MyMod\dist\MyMod.esm (20 bytes)
running  steps.afterPlugin[0]: python.exe tools/after.py C:\Mods\MyMod\dist/MyMod.esm "MyMod 0.1.0"
ok       steps.afterPlugin[0]
RESULT: OK, MyMod.esm built into C:\Mods\MyMod\dist
```

**Only build an sfmod.json you trust.** `builder.command` and `steps` run the programs they name, just as
`builder.project` runs the builder project's code, and `check.checker` names the checker program a build runs.
Before you build a mod someone else made, run `sf-mod-build validate` and read its `runs:` lines, which show the
builder and each step a build would run, and its `check:` line, which names the checker program and its extra options.

A mod's own `.git` folder is trusted input too. `zip` runs git in the mod's folder to read the time of the last
commit, so git reads the config of the git repository that holds that folder, which can also be a repository in a
folder above it. For that call sf-mod-build turns off git's signature checks and file-system monitor and stops git
from fetching anything from a remote (a partial clone then gets the newest file's time instead), and changes
nothing else in it.

`sf-mod-build` refuses an sfmod.json whose `builder.command`, `builder.args` or `steps` hold a control character
(a tab, a carriage return, an escape code) or an invisible character (such as a text-direction mark, a variation
selector or a filler), and the PROBLEM names the character. The `check:` line shows such a character in
`check.checker` or `check.args` as an escape such as `\r` (a tab there is printed as it is), and the `runs:`,
`args` and `check:` lines quote each argument as the build does, so those lines show what would run.

`validate` refuses a plugin name that ends in an official plugin's name (such as `-ShatteredSpace.esm`) or starts
with `BlueprintShips-`, because the game removes such names from Plugins.txt and they stop loading. It warns
about a name that ends in an official Creation's name (such as `-SFBGS003.esm`): that ending hasn't been tested,
but it may be dropped the same way.

## Loose files: meshes, textures and sounds

A mod with art of its own keeps its loose files in one folder laid out like the game's `Data` folder, and names
that folder in `sfmod.json`:

```jsonc
"assets": { "source": "Assets" }
```

For example `Assets\Meshes\MyMod\Box.nif`, `Assets\Materials\MyMod\Box.mat` and
`Assets\Textures\MyMod\Box_color.dds`. Each file keeps that path inside the archive, so the game finds it where the
plugin and the materials point.

- Every `.dds` goes into `<plugin> - Textures.ba2`, a texture archive (Archive2's DDS format).
- Everything else (meshes, materials, particles, terrain `.btd` files, sounds, lip files) goes into
  `<plugin> - Main.ba2`, together with the compiled scripts.
- When Main holds a `.wem` sound or an `.ffxanim` lip file, it is packed uncompressed, because those play silent
  when they are stored compressed.
- Dot files (such as `.gitkeep`), `Thumbs.db`, `desktop.ini`, links and junctions are left out.
- `validate` refuses `.psc` source, plugins, archives and zips in the folder, and files at its top level, where the
  game never looks. It warns about artists' source formats that the game doesn't read, such as `.tif` and `.fbx`.

With `"xbox": true`, the Creations set gets its own `<plugin> - Main_xbox.ba2` and `<plugin> - Textures_xbox.ba2`.
The Xbox texture archive is always a separate archive. By default it holds the same PC textures, which is what
modders do today.

If you export Xbox versions of your textures (the Creation Kit's AssetWatcher does this), put them
in a second folder laid out the same way and name it with `"xboxTextures": "Assets-xbox"`. That folder must then
hold an Xbox copy of every PC texture: `validate` and `pack` refuse a folder with no `.dds` in it (when the mod has
PC textures), and a folder that lacks a PC texture, because the console never reads the PC archive and that texture
would be missing on Xbox. An Xbox texture with no PC copy is only a warning.

A PC `.wem` plays silent on Xbox and PlayStation 5. With `"xbox": true`, a `.wem` under `Sound\Voice\` in `assets.source` is turned into console copies by the voice step (see [Console voice](#console-voice-with-xbox-true)), and a sound effect `.wem` anywhere else is an Error, because `pack` can't make a console copy of it.

`validate` shows what each archive will get (folder names shortened):

    > sf-mod-build validate
    project:  C:\Mods\AssetTest\sfmod.json
    mod:      AssetTest 0.1.0
    plugin:   AssetTest.esm (archives "AssetTest - Main.ba2" and "AssetTest - Textures.ba2")
    assets:   from C:\Mods\AssetTest\Assets: 2 general file(s), 1 texture(s)
    ...
    xbox:     yes, "AssetTest - Main_xbox.ba2" and "AssetTest - Textures_xbox.ba2" in C:\Mods\AssetTest\creations-out
    zip:      C:\Mods\AssetTest\AssetTest-0.1.0.zip
              holds AssetTest.esm, AssetTest - Main.ba2, AssetTest - Textures.ba2, README-AssetTest.md, LICENSE-AssetTest.txt
    ...
    RESULT: OK

`pack` copies each archive's files into `<stage>\pack\` first, so each archive has one root folder. A mod with
scripts and no loose files is packed exactly as before. Two loose files whose paths differ only in case (possible on
Linux) are a PROBLEM in `validate` and are refused by `pack`, because the game and Windows treat them as one file.
When the mod no longer has textures or scripts, `pack` deletes the old archive from dist (names match without
case), and with `"xbox": true` and nothing left to pack it also deletes the mod's own old archives from
creations-out.

Any other `.ba2` in dist that the build doesn't make stops `zip` (and `pack` with `"xbox": true`)
with a RESULT line naming it, so a build never passes while silently leaving out an archive. Without `"xbox": true`,
`pack` names each such archive in a WARNING line and goes on, so you hear about it before `zip`. The fix is to delete it
from dist: sf-mod-build ships only the archives it builds (the `archives` list included), plus the ones you list in `zip.archives`. `zip.files`
takes no archives; `validate` reports a `.ba2` there as a PROBLEM. The mod's own archives go into the zip under their usual names, even when dist
has them spelled in other letter case.

### More archives: voices and ready archives

The top-level `archives` list makes more archives in dist, each named `<plugin> - <suffix>.ba2`. They ship in the
zip like Main and Textures, `pack` deletes their old copies (in any letter case) before it makes them, and they never
count as stray. Each entry has a `suffix` and exactly one of these:

- `source`: a folder laid out like Data (`Sound\Voice\...`, `Meshes\...`), packed with Archive2 as it is.
  `"compression": "none"` packs it uncompressed, which voice archives need (a `.wem` stored compressed plays
  silent); the default is `"default"`. `"format": "dds"` makes a texture archive; the default is `"general"`.
- `file`: a ready archive (another author's original, for example), copied into dist as it is. It may sit outside
  the mod's folder; it is only read. `compression` and `format` don't apply to it. When `pack` has nothing to pack
  but ready archives (no scripts, no loose files, no `source` entries), it needs neither Archive2 nor the game, so
  it runs on Linux too; a wrong `--game` still stops it.

```jsonc
"archives": [
  { "suffix": "Voices", "source": "Voices", "compression": "none" },
  { "suffix": "Textures", "file": "Original/MyMod - Textures.ba2" }
]
```

The suffix may be `Main` or `Textures` only when `pack` doesn't make that archive itself (no scripts or general
loose files for Main, no `.dds` files in `assets.source` for Textures); `validate` reports the clash as a PROBLEM.
A `source` folder must be inside the mod's folder and apart from dist, stage and creations-out, and apart from
`assets.source`, `assets.xboxTextures` and the other entries' sources (one folder can't hold another), so no file
ships twice. It may be filled by a `steps.afterPlugin` command, so `validate` doesn't look inside it; `pack` stops
with exit 2, before Archive2 runs, when it isn't there, is empty, holds a file at its top, a link, or a `.psc`,
plugin, archive or zip. Because Archive2 packs the folder as it is, `pack` also stops on a dot file (such as
`.gitkeep`), a file in a dot folder (such as `.git`), `Thumbs.db` or `desktop.ini` anywhere in it, which
`assets.source` would leave out. A `file` must be there when `validate` runs, and
whole: `pack` stops with exit 2, before it changes anything, at one that isn't whole or can't be read (one made with
Archive2's `-nostrings` can't be checked, and is taken). A copy that `pack` or `plugin` makes of a read-only file is not read-only, so the next
build can replace it.

An archive can't be in both `archives` and `zip.archives`. In this version
`archives` can't be used with `"xbox": true` (`validate` reports it as a PROBLEM): `pack` can't make a correct Xbox
voice archive from PC `.wem` files, and a ready archive has no Xbox copy.

### More plugins: parts

When your builder writes more than one plugin (a main plugin and an add-on, for example), list the others in
`parts`. Each entry has a `plugin`, the file name the builder writes into dist, and optionally:

- `scripts`, written like the top-level `scripts` (its `source` defaults to the top-level source folders);
- `assets`, the part's own loose files: `{ "source": "Assets-Extra" }`, a folder laid out like Data, apart from every
  other packed folder. Add `"compression": "none"` to store that part's Main uncompressed (a Main with `.wem` or
  `.ffxanim` files is stored that way anyway). A part has no `xboxTextures`;
- `files`, extra files for the part's zip, written like `zip.files` (file here, name inside the zip). `{plugin}` in a
  name is the part's own plugin name, so `"README-{plugin}.md"` never has the main mod's README name. A file of yours
  with the name of the part's license copy takes its place. The same name in two zips is a WARNING (with both
  installed, one file replaces the other): from `validate` when sfmod.json gives both names, from `zip` when one is a
  file in dist;
- `zipPart`, the word in the part's zip name (below).

```jsonc
"parts": [
  { "plugin": "MyMod-Extra.esm", "scripts": { "namespaces": ["MYMX"] },
    "assets": { "source": "Assets-Extra" },
    "files": { "Docs/README-Extra.md": "README-{plugin}.md" } },
  { "plugin": "MyMod-Patch.esm" }
]
```

- `compile` compiles a part's scripts into `<stage>\parts\<part>\Scripts` (`<part>` is the plugin name without
  the extension), with the part's own source folders and then the top-level ones as imports, so they can use the
  main plugin's scripts.
- `pack` packs them, with the part's loose files, into `<part> - Main.ba2` in dist, and the part's `.dds` files into
  `<part> - Textures.ba2`. A part without scripts or loose files gets no archive.
- `plugin` stops (exit 1) when the builder didn't write every part plugin into dist, and `zip` stops (exit 2) when a
  part plugin or a part's archive isn't there.
- `zip` writes **one zip per plugin**, so Vortex and MO2 install each plugin as its own mod and the user picks which
  to enable. The main zip (`zip.name`, default `{name}-{version}.zip`) holds the main plugin, its archives (Main,
  Textures, the `archives` list) and every other file: dist's other top-level files and the `zip.files` entries.
  Each part's zip, `{name}-<Part>-{version}.zip` in `zip.folder`, holds the part plugin, its archives, its `files`
  and a copy of each LICENSE or COPYING file renamed for the part (`LICENSE-MyMod.txt` becomes
  `LICENSE-MyMod-Patch.txt`).
- `<Part>` is the part plugin's name without the extension, with the mod's `name` taken off the front and only
  letters and digits kept: `MyMod-Patch.esm` gives `Patch`, and `MyMod - Shattered Space.esm` gives
  `ShatteredSpace`. A part's `"zipPart": "Fixes"` (letters and digits only) picks the word itself.
- An archive in `zip.archives` goes in the zip of the plugin whose name starts it (`MyMod-Extra - Voices.ba2` goes
  with `MyMod-Extra.esm`; the longest matching name wins).
- `zip` never guesses. It stops (exit 2, with the fix) when a plugin in dist is neither `plugin` nor a part (this
  applies to a mod without parts too: 0.4.2 shipped such a plugin without a word), when a
  `zip.archives` name starts with no plugin's name, and when two zips (or two files in one zip) would get the same
  name. It writes every zip before it moves any into place, and it never deletes an old zip: a zip from a part you
  removed stays, and `zip` prints a `note:` line naming it.
- `"zip": { "split": false }` keeps all the plugins and archives in one zip, as sf-mod-build 0.4.2 and earlier did
  (and then a plugin in dist that sfmod.json doesn't name ships in it, as before, instead of stopping `zip`).
- `check` checks each zip, and gives a part's zip `--masters-dir <dist>`, since its master is in the main zip.
- `validate` prints a `part:` line for each one, and reports as a PROBLEM a part plugin whose name (without the
  extension) is the main plugin's or another part's, a name that breaks the plugin-name rules, a script that is in
  two places (the top level and a part, or two parts), `parts` with `builder.prebuilt` (which copies only one
  plugin), and the two zip problems above that sfmod.json alone shows: two zips with one name, and a `zip.archives`
  name that starts with no plugin's name. It lists each zip and what it holds.
- `pack` prints a WARNING when a part's `assets` hold a loose copy of a script or voice file that the build makes for
  another plugin's archive, or the main mod's `assets` hold one of a part's script, since the game uses only one of
  the two.
- With `"xbox": true`, once any part has scripts or loose files, every plugin is a Creation of its own: its plugin, PC
  archives and `_xbox` and `_ps` archives go in `creations-out\<plugin name without extension>`, and the main
  plugin's folder also takes the rest of dist. Without such a part, creations-out is the one set, part plugins
  included. A part's `assets` may hold no `.wem` with `"xbox": true`, because the voice step makes console copies only
  for the main plugin.

Here is `pack` on a made-up mod with `"xbox": true`, loose files of its own, an add-on with a script, loose files and
a texture, and a second add-on with a mesh (folder names shortened):

```
> sf-mod-build pack
staged   1 general and 0 texture file(s) from C:\Mods\MyMod\Assets
staged   2 general and 1 texture file(s) from C:\Mods\MyMod\Assets-Extra for MyMod-Extra.esm
staged   1 general and 0 texture file(s) from C:\Mods\MyMod\Assets-Patch for MyMod-Patch.esm
packed   C:\Mods\MyMod\dist\MyMod - Main.ba2 (430 bytes)
packed   C:\Mods\MyMod\dist\MyMod-Extra - Main.ba2 (485 bytes)
packed   C:\Mods\MyMod\dist\MyMod-Extra - Textures.ba2 (124 bytes)
packed   C:\Mods\MyMod\dist\MyMod-Patch - Main.ba2 (120 bytes)
copied   MyMod - Main.ba2 as MyMod - Main_ps.ba2 (PS5 reads the PC archive)
...
packed   C:\Mods\MyMod\creations-out\MyMod\MyMod - Main_xbox.ba2 (430 bytes)
packed   C:\Mods\MyMod\creations-out\MyMod-Extra\MyMod-Extra - Main_xbox.ba2 (485 bytes)
packed   C:\Mods\MyMod\creations-out\MyMod-Extra\MyMod-Extra - Textures_xbox.ba2 (124 bytes)
packed   C:\Mods\MyMod\creations-out\MyMod-Patch\MyMod-Patch - Main_xbox.ba2 (120 bytes)
note     "MyMod-Extra - Textures_xbox.ba2" holds the PC-format textures; a console test is the only proof they look right on Xbox
RESULT: OK, "MyMod - Main.ba2" and "MyMod-Extra - Main.ba2" and "MyMod-Extra - Textures.ba2" and "MyMod-Patch - Main.ba2" made in C:\Mods\MyMod\dist, and a Creations set for each plugin made in C:\Mods\MyMod\creations-out, in the folders MyMod, MyMod-Extra, MyMod-Patch
```


```
> sf-mod-build validate
...
part:     MyMod-Extra.esm (archive "MyMod-Extra - Main.ba2")
          scripts from C:\Mods\MyMod\Scripts\Source
          namespaces MYMX
part:     MyMod-Patch.esm (no scripts, so no archive)
...
zip:      C:\Mods\MyMod\MyMod-0.1.0.zip
          holds MyMod.esm, MyMod - Main.ba2, README-MyMod.md, LICENSE-MyMod.txt, and the other top-level files in dist
zip:      C:\Mods\MyMod\MyMod-Extra-0.1.0.zip
          holds MyMod-Extra.esm, MyMod-Extra - Main.ba2, and a copy of each LICENSE or COPYING file
zip:      C:\Mods\MyMod\MyMod-Patch-0.1.0.zip
          holds MyMod-Patch.esm, and a copy of each LICENSE or COPYING file
...
RESULT: OK
```

And `zip` on a mod with one part (`MyMod-Patch.esm`):

```
> sf-mod-build zip
zip      MyMod-0.1.0.zip
zipped   LICENSE-MyMod.txt
zipped   MyMod - Main.ba2
zipped   MyMod.esm
zipped   README-MyMod.md
sha256   ...
zip      MyMod-Patch-0.1.0.zip
zipped   LICENSE-MyMod-Patch.txt
zipped   MyMod-Patch.esm
sha256   ...
RESULT: OK, 2 zips written in C:\Mods\MyMod (MyMod-0.1.0.zip: 4 files, 2948 bytes; MyMod-Patch-0.1.0.zip: 2 files, 581 bytes)
```

### Limits

- An archive your builder writes itself has to be listed in `zip.archives` (file names in dist, for example
  `["MyMod - Extra.ba2"]`) to ship. `zip` stops, naming the file, when a listed archive isn't in dist. It can't be
  one of the names `pack` uses (`<plugin> - Main.ba2`, `<plugin> - Textures.ba2` and their `_xbox` versions), even
  for a mod whose `pack` makes no archive. Name it after the plugin (`<plugin> - <name>.ba2`), because the game
  loads only archives whose names start that way; sf-mod-build doesn't check the name beyond that list, or what
  is inside the archive. `zip.archives` can't be
  used with `"xbox": true` (`validate` reports it as a PROBLEM), because `pack` can't make the Xbox copies of
  archives your builder writes. When the archive's files are in a folder, or it is a ready archive, the
  `archives` list does the same job without the builder.
- With `"xbox": true` and nothing left to pack, `pack` deletes only the mod's old archives from creations-out; the
  plugin and other files there stay as the last build left them, so creations-out isn't refreshed on that path.
- creations-out takes dist's files only (the plugin and the archives). Other `zip.files` entries, such as a README
  or LICENSE, go into the zip but not into creations-out, since a Creation takes the plugin and its archives.
- With `"xbox": true`, `pack` fills creations-out before your `steps.afterPack` commands run, so a file one of
  them adds to dist or changes there goes into the zip but not into creations-out. Put a command whose output
  must ship on both in `steps.afterPlugin` instead. A file an afterPack command writes into creations-out itself
  isn't on creations-out's made list, so the next `pack` names it and stops: have the command write elsewhere.

## New voice lines: WAV to .wem and lip files

The `voice` step turns one WAV per line into the game's voice file (`.wem`) and lip file (`.ffxanim`), without
opening the Creation Kit. It works for every new line your plugin adds, and `pack` puts the results in
`<plugin> - Main.ba2`, uncompressed.

What you need besides the usual tools:

- **sf-mod-check 0.21.0 or later**, which lists the plugin's voiced lines (`voice-lines`).
- **Audiokinetic Wwise 2021.1** (for example 2021.1.14.8108, the version the Creation Kit's project is made for),
  installed with the Audiokinetic Launcher from [audiokinetic.com](https://www.audiokinetic.com) with Authoring and
  the Windows platform. sf-mod-build never ships Wwise: it uses your own install. Wwise's license is
  Audiokinetic's: register your mod there as a free non-commercial project, and credit Audiokinetic in your README.
- **The Creation Kit**, whose `Tools` folder holds the Wwise project (`Tools\wwise\Starfield`), LipGenerator and FaceFX's
  `ffxc`.
- **The WAVs**, for example from [Starfield Voice Cloner](https://github.com/Sonic1SVK/Starfield-Voice-Cloner) or
  your own recordings.

The steps:

1. Build the plugin, then list its lines in the Creation Kit's export format, which Voice Cloner reads:

   ```
   sf-mod-build plugin
   sf-mod-check voice-lines dist\MyMod.esm --out MyMod-lines.tsv
   ```

2. Make one WAV per line, named `<FILENAME>.wav` in a folder named after its voice type:
   `Voice\npcfmyvoice\0001A2B3.wav`. Voice Cloner's own output folder works as it is: it has
   `Sound\Voice\MyMod.esm\` above the voice type folders, and the voice step looks there first.
3. Add the voice section to `sfmod.json`, then build:

   ```jsonc
   "voice": { "source": "Voice" }
   ```

   ```
   sf-mod-build build
   ```

Here is a real run of the voice step alone on a companion plugin with 564 voiced lines, where only one new line has
a WAV so far (the plugin and voice type renamed):

```
> sf-mod-build voice
listing  the voiced lines of MyMod.esm with sf-mod-check.exe voice-lines
WARNING  563 line(s) have no WAV in C:\Mods\MyMod\Voice, so they stay silent: npcfmyvoice\00007B22, npcfmyvoice\0000B1DC, npcfmyvoice\0000D08C, npcfmyvoice\000207B8, npcfmyvoice\00023DCB and 558 more. Fix: make each one as <voice type>\<FILENAME>.wav (the voice-lines list is C:\Mods\MyMod\.build\voice\lines.tsv).
lines    564 voiced line(s): 1 with a WAV (1 to make, 0 unchanged), 563 without
wwise    converting 1 WAV(s) with C:\Audiokinetic\Wwise2021.1.14.8108\Authoring\x64\Release\bin\WwiseConsole.exe
lips     making 1 lip file(s) with LipGenerator and ffxc
RESULT: OK, 1 voice line(s) in C:\Mods\MyMod\.build\voice\data (1 made, 0 unchanged; 1 with a lip file)
```

The 563 warnings are expected in this test: the plugin's other lines keep the sound files the mod already ships,
which this test project doesn't list in `assets.source` (with them there, the `lines` line counts them as "already in
assets.source" and there is no warning). The same Wwise, LipGenerator and ffxc steps, run by hand, made a line that
played in real dialogue in game with the lips in time, and this run's `.wem` is byte for byte that line's file.

`build` runs the voice step between `plugin` and `pack` when the project has a voice section. You can run it alone
with `sf-mod-build voice`. Here is what it does:

- It runs `sf-mod-check voice-lines` on `dist\<plugin>` (with `--data` set to the game's Data folder and your
  `--masters-dir` folders) into `<out>\lines.tsv`.
- It matches each line with its WAV. A line with no WAV is a WARNING, because it stays silent in game, unless
  `assets.source` already has its `.wem` under `Sound\Voice\<plugin>\<voice type>\`. A WAV that matches no line is
  a WARNING and isn't used.
- Wwise converts every new or changed WAV in one run (`WwiseConsole convert-external-source`), with the conversion
  setting "Voice Conversion" (Wwise Vorbis, mono, like the game's own lines).
- LipGenerator makes each line's animation set from the WAV, the line's text and the face set, and `ffxc` turns them
  into `.ffxanim` files. The face set is `StarfieldHumanFemale` or `StarfieldHumanMale`, from the voice type's sex.
- Both files go into `<out>\data\Sound\Voice\<plugin>\<voice type>\`. Files there that no current line with a WAV
  has are deleted, so keep the WAVs: they are the source, and a line whose WAV is gone loses its files at the next
  run.
- A line with no text (a sigh or a laugh) gets its `.wem` but no lip file, with a WARNING, because LipGenerator needs
  the words.
- A line whose WAV, text and face set haven't changed since the last run is skipped, so a rerun with nothing new
  doesn't need Wwise.

### Console voice with "xbox": true

A PC `.wem` plays silent on Xbox and PlayStation 5. With `"xbox": true` and a `voice` section, the voice step also
makes the console copies, as WEM Opus files, with your own Wwise for the Creation Kit's `XboxCreation` and
`PS5Creation` platforms (one Wwise run makes both). They go to `<voice.out>\data-xbox` and `<voice.out>\data-ps`, and
`pack` puts them in `<plugin> - Main_xbox.ba2` and `<plugin> - Main_ps.ba2`, uncompressed, in creations-out, with the
same file names as the PC Main. For a mod with textures, `pack` also makes `<plugin> - Textures_ps.ba2` (a copy of the
PC Textures), so the set has the six archives a Creations upload takes. The copies cover every voice `.wem` the PC Main gets: each line with
a WAV, each `voice.reuse` copy and each `.wem` under `Sound\Voice\` in `assets.source`. The last two have no WAV, so
they are decoded first with [vgmstream](https://github.com/vgmstream/vgmstream), which you install yourself
(sf-mod-build never ships it): `--vgmstream <folder or vgmstream-cli.exe>`, else `vgmstream-cli` on PATH. It is looked
for only when a file needs decoding, and `doctor` lists it as a note. `pack` refuses a console archive that would hold
a PC `.wem` (a missing copy, or one that isn't Opus) before Archive2 runs; `validate` shows how many console copies
the voice step has made. Since 0.9.0 the voice step also records, in `<voice.out>\console-made.json`, which PC `.wem`
each console copy was made for, and `pack` refuses console copies made for another PC `.wem` (for example a new
recording put in `assets.source` without a voice run): run `sf-mod-build voice` (or `build`) again.

With `"xbox": true`, a voice section needs no `source` and no `reuse` when `assets.source` already holds voice `.wem`
files. A `.wem` outside `Sound\Voice\` in `assets.source` is an Error (it was a WARNING before 0.8.0), and so is a voice
`.wem` with no `voice` section: add `"voice": {}` so the voice step makes its console copies. With `"xbox"` off,
nothing changes: no console step runs and vgmstream isn't needed.

Example: a made-up mod `ConsoleTalk.esm` with one WAV for a made-up voice type:

```jsonc
{
  "plugin": "ConsoleTalk.esm", "version": "0.1.0",
  "builder": { "project": "Builder", "args": ["{data}", "{dist}"] },
  "xbox": true,
  "voice": { "source": "Voice" }      // Voice\npcmconsolevoice\00000800.wav
}
```

```
> sf-mod-build voice
listing  the voiced lines of ConsoleTalk.esm with sf-mod-check.exe voice-lines
lines    1 voiced line(s): 1 with a WAV (1 to make, 0 unchanged), 0 without
wwise    converting 1 WAV(s) with C:\Audiokinetic\Wwise2021.1.14.8108\Authoring\x64\Release\bin\WwiseConsole.exe
lips     making 1 lip file(s) with LipGenerator and ffxc
console  1 voice file(s) for Xbox and PlayStation: 1 to make, 0 unchanged
wwise    converting 1 WAV(s) for XboxCreation and PS5Creation with C:\Audiokinetic\Wwise2021.1.14.8108\Authoring\x64\Release\bin\WwiseConsole.exe
RESULT: OK, 1 voice line(s) in C:\Mods\ConsoleTalk\.build\voice\data (1 made, 0 unchanged; 1 with a lip file); 1 console copy each in C:\Mods\ConsoleTalk\.build\voice\data-xbox and C:\Mods\ConsoleTalk\.build\voice\data-ps
> sf-mod-build validate
...
xbox:     yes, "ConsoleTalk - Main_xbox.ba2", "ConsoleTalk - Main_ps.ba2" in C:\Mods\ConsoleTalk\creations-out; console voice: yes (1 file(s) in C:\Mods\ConsoleTalk\.build\voice\data-xbox)
> sf-mod-build pack
...
packed   C:\Mods\ConsoleTalk\dist\ConsoleTalk - Main.ba2 (9437 bytes)
packed   C:\Mods\ConsoleTalk\creations-out\ConsoleTalk - Main_xbox.ba2 (14747 bytes)
packed   C:\Mods\ConsoleTalk\creations-out\ConsoleTalk - Main_ps.ba2 (14747 bytes)
```

A mod with textures also gets `Textures_xbox` and `Textures_ps`.

Nobody has tested the console files on a console yet: the layout and the file formats match a hand-made Creations set.

### Lines another plugin owns: reuse and replace (0.7.0)

Two more routes give voice files to lines whose recording your WAVs don't cover. English voices only: archives of other
languages are not searched, and neither are console archives (`_xbox`, `_ps`).

**Reuse** gives a new line of your plugin an existing recording, the way a copied line in the Creation Kit would. A
line with no WAV takes the `.wem` of the same voice type and number from the plugins you list, and that plugin's
`.ffxanim` too (a WARNING when there is none). In a made-up mod `FriendlyCrew.esm`, whose new greeting is a copy of a
line in `Starfield.esm`:

```jsonc
"voice": {
  "reuse": [ { "from": "Starfield.esm" } ]
}
```

Each file is looked for in the entry's `sources` (folders or `.ba2` files, optional), then each `--masters-dir`, then
the game's Data folder; inside a folder, loose files come before archives, and a later archive (`VoicesPatch`) beats an
earlier one, as in the game. A line found nowhere stays silent, with the usual WARNING, and the build goes on. `source`
may be left out when the section only reuses. Archives are read with `sf-mod-check ba2 extract`.

**Replace** gives a master's line your own recording at the master's own path. Put the WAVs under
`<source>\Sound\Voice\<master>\<voice type>\<FILENAME>.wav`:

```jsonc
"voice": {
  "source": "Voice",
  "replace": ["HelperCrew.esm"]    // WAV: Voice\Sound\Voice\HelperCrew.esm\npcfhelper\0001A2B3.wav
}
```

The plugin must have `HelperCrew.esm` as a master, or the voice step stops. The game plays the file from the
archive that loads last, so your mod must load after that master's archives. A replaced line gets no new lip file
unless the lip pass finds its text; a WARNING names those lines. Don't list the same path in `assets.source` or an
`archives` source: a voice path may come from one place only, and the voice step says so before Wwise runs.

The fields:

| Field | What it is |
|---|---|
| `reuse` | A list of `{ "from": "<plugin>", "sources": [...] }` entries, tried in order (see above). |
| `replace` | A list of master plugins whose lines get your WAVs (see above). |
| `source` (required unless the section only reuses) | The folder of WAVs, `<voice type>\<FILENAME>.wav`, or Voice Cloner's output folder. It is only read, so it may be anywhere, but it must not be, hold or be inside dist, stage, `creationsOut` or `voice.out` (a build empties them) or a folder pack ships as it is (`assets.source`, `assets.xboxTextures` or an `archives` source). |
| `faces` | The face set per voice type, `"female"`, `"male"` or `"none"` (no lip file, for a robot voice): `{ "npcfmyvoice": "female" }`. The default is the voice type's sex. A voice type whose sex isn't known gets no lip files, with a WARNING. |
| `spoken` | The words a recording says, for a line whose subtitle differs: `{ "npcfmyvoice/0001A2B3": "Eighteen thousand credits." }` (`<voice type>/<FILENAME>`; for a replaced line, `HelperCrew.esm/npcfhelper/0001A2B3`). Only LipGenerator gets them; the subtitle doesn't change. An entry that matches no line with a WAV isn't used and gets a WARNING; `validate` warns when its WAV is missing. |
| `out` | The voice step's own folder (default `.build/voice`). It must be inside the mod's folder and apart from dist, stage, creations-out and the folders that are packed. |
| `wwiseProject` | Your own Wwise project (a `.wproj` or the folder that holds it), for example the copy you registered with Audiokinetic. The default is a copy of the Creation Kit's `Tools\wwise\Starfield` in `<out>\wwise`, made again when the Creation Kit's project changes. |
| `conversion` | The Wwise conversion setting (default `"Voice Conversion"`). |

Wwise is found with `--wwise <folder>` (the Wwise folder, such as `C:\Audiokinetic\Wwise2021.1.14.8108`, or its
`WwiseConsole.exe`), else the `WWISEROOT` variable that the Audiokinetic Launcher sets, else the newest 2021.1 in an
`Audiokinetic` folder on each drive or in Program Files. Another version gets a WARNING, because it may refuse or
change the Creation Kit's project. `doctor` lists Wwise, LipGenerator and ffxc as notes, since only a project with a
voice section needs them.

Limits of this version:

- With `"xbox": true` the voice section also makes the console copies (see [Console voice](#console-voice-with-xbox-true));
  the `archives` list is still refused with `"xbox": true`.
- Only the main plugin's lines are made, not those of `parts`.
- A quote in a line's text reaches LipGenerator as an apostrophe. The lip timing doesn't depend on it.
- LipGenerator reads the line's text as the plugin has it, which is the subtitle. When the subtitle has digits and the
  voice says words ("18,000 credits", spoken as "eighteen thousand credits"), the lip file is made from the digits
  and comes out different from one made from the spoken words. For the closest lip match, give such lines their words
  in `spoken`.

## Check scripts, change a zip's text, write the Creations description

### Check that the scripts compile: `compile --check-only`

`sf-mod-build compile --check-only --out <folder>` runs the Creation Kit's compiler on every script of the mod (and of
its parts) with the same command line as a build, never with `-release`, and writes the `.pex` files into
`<folder>\Scripts` (and `<folder>\parts\<part>\Scripts`) instead of the stage. The stage and dist are never touched,
so it is safe to run beside a build. `<folder>` is never emptied: only each `.pex` about to be made is deleted
first, so an old file can't pass for a new one. It may be inside the mod (`.check`, say), but not the stage, dist,
creations-out, `voice.out`, a script source folder, the builder's folder or a game folder, and not the mod folder
itself or a drive root. `--check-only` and `--out` go together: one without the other is refused (exit 2). It stops at
the first script that fails, as a build does (exit 1, with the compiler's own message). Example, a made-up mod
`CheckMe` with one script:

```
> sf-mod-build compile --check-only --out .check
game script sources: C:\Users\you\AppData\Local\sf-mod-build\vanilla\<sha256 of ContentResources.zip>\Scripts\Source
compiled CHK\CheckMeScript.psc
RESULT: OK, 1 script(s) compile (check only: the .pex files are in C:\Mods\CheckMe\.check; the stage and dist weren't touched)
```

### Change a zip's text without a rebuild: `repack`

After a zip has passed its tests, a typo in the README means a rebuild and a new test. `repack` writes a copy of the zip
with only text entries replaced:

```
> sf-mod-build repack CheckMe-0.1.0.zip --set README-CheckMe.md=README.md --out CheckMe-0.1.0-r2.zip
replaced README-CheckMe.md
sha256   e7f1ac3596f10f692c30a68f34fa9ed76bb500541d3108ea17dff625af04667e
files    CheckMe-0.1.0-r2.zip.files.sha256
RESULT: OK, 1 text entry replaced, 3 entries byte-identical (C:\Mods\CheckMe\CheckMe-0.1.0-r2.zip)
```

Only an entry the zip already has can be replaced (the name is matched without regard to letter case and keeps the
zip's spelling), and only a `.md` or `.txt` one, with a file that has no NUL byte and decodes as UTF-8; a plugin, an
archive or any other entry is refused (exit 2). A replaced entry keeps the old entry's time, so the same zip and the
same text give the same bytes. The new zip is read back and every entry is compared by SHA-256 with the input's
(the unpacked bytes), and `<new zip>.files.sha256` is written as `zip` writes it. If the proof fails, nothing is left
at `--out` (exit 1). `--out` must end in `.zip` and may not be the input, a folder or a link. An input zip with an
unsafe name (empty, a backslash, a leading `/`, a colon, a control character or a `..` part), a link, or two names that
differ only in letter case is refused. `verify` of the new zip against the old one lists the replaced entries as
`DIFFERS` and every other file as `ok`, by design.
A zip that holds an archive that isn't whole is refused too (exit 2) and nothing is written: run `pack` and `zip`
again.

### The Creations description: `description`

The Creation Kit's Description box takes plain text of at most 10,000 characters. `sf-mod-build description` writes it
from the mod's FEATURES Markdown: headings become ALL CAPS lines, bullets start with `- `, a link becomes `text
(address)`, the Markdown marks go, and HTML comments, rules and table separator rows go; code blocks stay as they are.
The `# ` title, the `Key: value` lines under it and `## Short description` are page fields: they are listed, not put in
the text. `## Full description` (or `## Description`) gives its text with no heading. The `creations` section of
`sfmod.json` names the file (`features`; else `FEATURES-<name>.md`, else `FEATURES.md` beside `sfmod.json`; or give
`--features`), the `##` or `###` headings to leave out with everything under them (`drop`, whole heading, letter case
aside) and sentences to leave out (`dropSentences`; each must be a whole sentence that is in the text exactly once,
from where a sentence starts through its `.`, `!` or `?`, or to a line end; a whole list item with its marker, `- ` or `1. `; part of a sentence is exit 2). A drop
that matches nothing is exit 2, listed, so a changed FEATURES file can't quietly keep the text in. The count is the
CRLF text without its closing line break, with a line break counted as two and a character above U+FFFF as one. Over
10,000 is `RESULT: TOO LONG` with exit 1 and nothing written. Written text is UTF-8 without a BOM, with CRLF line
ends; without `--out` it goes to stdout (UTF-8 too, whatever the console's code page) and the page fields to stderr.
Example, a made-up mod:

```
> sf-mod-build description --out creations-description.txt
from: C:\Mods\CheckMe\FEATURES-CheckMe.md
title: Check Me
version: 0.1.0
short description (42 characters): A made-up mod that checks its own scripts.
not in the description: Category: Utilities
left out: Building from source
wrote C:\Mods\CheckMe\creations-description.txt (301 characters of 10,000, a line break counted as two; CRLF line ends)
RESULT: OK
```

### Check a Nexus description: `description --check`

A Nexus Mods description is written in BBCode, by hand. `description --check` tests one against a house format that
you write once, and, with `--live`, shows where it and the page differ. It works offline and writes nothing.

```
sf-mod-build description --check page.bbcode.txt --format format.json --live live.txt
```

The format file is JSON (comments allowed) with any of these keys, and at least one check:

| Key | What it asks |
|---|---|
| `lines` | Texts that must be in the file, letter case included. Each may stand anywhere in a line, so `Requires Starfield 1.15` is also found in `Requires Starfield 1.15.216`. |
| `strayBrackets` | `true`: no `[` or `]` but BBCode tags. |
| `forbidden` | Text that may not appear, `[code]` blocks included. |
| `allowed` | Names that may appear although they hold a bracket or a forbidden mark, such as a log tag. A `forbidden` text that holds an allowed name would never be found, so such a format file is refused. |

A `[list]` inside a list is always a PROBLEM, because Nexus shows the outer list's later items twice. So are a
`[list]` that is never closed and a `[/list]` that closes nothing.

`--live` takes a text file with the page's text (or the editor's source) that you saved; it doesn't fetch the page and
doesn't read a saved `.htm` page. It drops BBCode tags, images, videos, `<br />` and HTML entities from both texts,
ignores line breaks, and lists each sentence that only one of the two has. A header or a line with no `.`, `!`, `?` or `…` runs
into the next sentence.

Save all three files as UTF-8. One in an older editor's Windows-1252 is refused with exit 2.

A real run on a made-up description, with this format file (folder name shortened):

```jsonc
{
  "lines": ["Made with [b]Toast Tools[/b]."],
  "strayBrackets": true,
  "forbidden": ["`", "SecretProject"],
  "allowed": ["[TOAST]"]
}
```

```
> sf-mod-build description --check page.bbcode.txt --format format.json --live live.txt
checked: C:\Mods\MyMod\page.bbcode.txt
PROBLEM: line 5: a [ or ] that isn't a BBCode tag. Fix: use other marks, or name the bracketed word in "allowed"
compared with: C:\Mods\MyMod\live.txt
only in the file, line 6: It hums quietly.
only in the live text, line 5: It hums loudly.
RESULT: PROBLEMS (1 PROBLEM(S); 1 sentence(s) only in the file, 1 only in the live text)
```

Exit 0 nothing found, 1 a PROBLEM or a sentence in only one text, 2 bad input.

### Rename a mod's names: `rename`

`sf-mod-build rename` changes the prefix of the mod's own record names (EditorIDs such as `DEMO_Quest`) in its source:
the builder's code, `.psc` scripts (property names that match; a script named with the prefix, such as
`DEMO_QuestScript.psc`, gets its file renamed too), `ids.lock.json` keys (the FormIDs stay), lists, build scripts,
project files (`.csproj`, `.ppj`) and `sfmod.json`. A plugin's name that starts with the prefix
(`DEMO_Patch` of `DEMO_Patch.esm`, `DEMO_Core` of `DEMO_Core-Patch.esm`) stays wherever it stands (in its archive's name `DEMO_Patch - Main.ba2` and a
builder's `ModKey` too), with a WARNING, since players' load orders name the file. Only scripts are moved: any other
file or folder in the project named with a name the rename would change (a builder's `DEMO_Builder.csproj`, an asset
folder `DEMO_Gun`) stops it with a PROBLEM, so rename it by hand first or keep the name with `--keep`. A name in a
path (`Textures\DEMO_Hull.dds`, which may be outside the project) is renamed and listed as an `in code` line. A new
name that already exists, in any letter case (EditorIDs and Papyrus ignore case), is a PROBLEM too.

`--namespace OLD=NEW` renames the Papyrus script namespace too: `OLD:Script` in every file (`OLD: text`, a colon and
a space, is text and stays), the script folders named `OLD` in any letter case (a folder that holds only
sub-namespaces, such as `OLD\Quests\Start.psc`, included), and in `sfmod.json` the paths into them (`"OLD/Start"`) and
`"OLD"` in its `namespaces` lists (nothing else there). Every other `OLD/` or `OLD\` in a path, path ending in `OLD`
and `"OLD"` as a whole string (a `.ppj` file's `<Folder>Scripts\Source\OLD</Folder>`, a builder's
`Path.Combine(scripts, "OLD", ...)`, a path in a script) is listed as an `in code` line with its line number and left
as it is, since an asset folder named `OLD` (`Materials\OLD\Hull.mat`) isn't moved and only you know which ones point
into the script folder: change those by hand before you build. A path in `sfmod.json` that ends in `OLD` before a
space (`"dist/OLD Builds"`) may go on into another name, so it is listed and left too.

Names the `bej-exceptions.txt` in the project folder (the folder you give) lists
(or the file given with `--exceptions`; `Name*` is a prefix) and each `--keep` are left as they are, in any letter case (a script's `DEMO_QUEST` for a listed `DEMO_Quest`), and a
`bej-exceptions.txt` itself is never changed. A subfolder with its own `bej-exceptions.txt` (an add-on with its own
project folder) is left alone, with a WARNING, since its inherited names aren't in this run's list: run rename in that
folder on its own. Markdown and
built files (`.esm`, `.esp`, `.esl`, `.pex`) are never changed: edit the docs by hand, then compile and build again.
A text file that holds old names but is UTF-16 (Windows PowerShell 5's `>` writes them) or isn't UTF-8 (an older
editor's Windows-1252) can't be changed, so it stops the rename with a PROBLEM (nothing written): save it as UTF-8 and
run again. A namespace in another letter case (`mymod:Helper` for `MyMod`) isn't renamed; a WARNING names each one.
If a write fails partway, put the project back from git (or your copy) before you run it again.
The run's own `--log` file, and a dry run's report or log saved in the project (`> rename-plan.txt`), are skipped
(not read or changed), so they don't stop the `--write` run that follows.
The prefix alone, where code puts a name together (`"DEMO_" + id`), is renamed too and listed with its line, so you
check each one. Without `--write` nothing is written. Folders starting with `.`, `bin`, `obj`, `node_modules`, `dist`
and any folder `kit` made are skipped. Exit codes: 0 renamed (or would rename, or nothing to rename), 1 a problem stopped it (nothing
written), 2 it couldn't run. Example, a made-up mod `BejDemo` with a `bej-exceptions.txt` that lists `DEMO_KeepMe`:

```
> sf-mod-build rename . --from DEMO_ --to BejDEMO_ --namespace DEMO=BejDEMO
rename: C:\Mods\BejDemo
  names: DEMO_... to BejDEMO_...
  script namespace: DEMO to BejDEMO
  kept: 1 entries from bej-exceptions.txt, 0 from --keep
  dry run: nothing is written (add --write to change the files)
changed  Builder\Program.cs: 2 names
changed  Scripts\Source\DEMO\Hello.psc: 1 name, 1 namespace reference
changed  sfmod.json: 1 namespace reference
folder   Scripts\Source\DEMO -> Scripts\Source\BejDEMO
in code  Builder\Program.cs:1: DEMO_ alone, a name made in code; renamed to BejDEMO_. Check that this is right for every name it makes
docs     README.md: 1 mention not changed (Markdown; edit by hand where it names a current record)
RESULT: OK, dry run: would rename 2 distinct names (3 places), 1 kept, 2 namespace references and 1 folders in 3 files. Run again with --write to change them
```

### Change a mod's version: `bump`

A version number is often written in several files: a README, a script property, the plugin builder, a test plan.
`sf-mod-build bump <new version>` changes `sfmod.json`'s `version` and every place the `bump` section names, so none
is forgotten.

```jsonc
"bump": {
  "number": [1000, 100, 1],
  "places": {
    "README.md": ["Version: {version}"],
    "Scripts/Source/MYM/Alpha.psc": ["ModVersion = \"{version}\"", "VersionNumber = {number}"]
  }
}
```

- A place is a file and a piece of its text, with `{version}` where the version stands. The rest of the piece must be
  the file's own text, letter for letter, and must be there once. For an assembly version, write
  `AssemblyVersion(\"{version}.0\")`.
- `{number}` is the version as one number: `number` says what each part counts (0.8.7 with `[1000, 100, 1]` is 807).
- `{version}` also finds a version written for a log rule (`0\.1\.0` or `0\\.1\\.0`) and keeps that form.
- When a place doesn't hold the version `sfmod.json` has now, `bump` says what is there and writes nothing. It also
  stops at a place that is a link, or is behind one, since that file isn't the mod's own.
- Every other line that names the old version is listed as `left` for you to read, and never changed. CHANGELOG,
  HISTORY and NOTES files (`.md`) get one line with a count. An old `{number}` outside the named places isn't searched
  for.
- It searches files with no extension (`VERSION`, `LICENSE`), Dockerfiles, and these types, each up to 16 MB: `.bat`,
  `.bbcode`, `.cmd`, `.cs`, `.csproj`, `.css`, `.csv`, `.csx`, `.dockerfile`, `.fs`, `.fsproj`, `.htm`, `.html`, `.ini`,
  `.iss`, `.js`, `.json`, `.jsonc`, `.md`, `.nuspec`, `.ppj`, `.props`, `.ps1`, `.psc`, `.pubxml`, `.py`, `.sh`,
  `.targets`, `.toml`, `.tsv`, `.txt`, `.vb`, `.vbproj`, `.wxs`, `.xml`, `.yaml`, `.yml`. A file of another type isn't
  searched, so check those by hand.
- It doesn't search folders starting with ".", `bin`, `obj`, `node_modules`, dist, the build's output folders, a folder
  `kit` made, or a subfolder with its own `sfmod.json` (another mod). A saved report of its own (`> plan.txt`) or
  `--log` file is skipped too. A file named in `places` is always searched, whatever its folder and type.
- The plugin's own version text (its description or a version global) has no key of its own: name the builder's source
  file as a place.

It is a dry run unless `--write`. A real run on a made-up mod (folder name shortened):

```
> sf-mod-build bump 0.1.1
bump: C:\Mods\MyMod
  version: 0.1.0 to 0.1.1
  number: 100 to 101
  dry run: nothing is written (add --write to change the files)
changed  sfmod.json:3: "version": "0.1.1",
changed  README.md:3: Version: 0.1.1
changed  Scripts\Source\MYM\Alpha.psc:3: String Property ModVersion = "0.1.1" Auto
changed  Scripts\Source\MYM\Alpha.psc:4: Int Property VersionNumber = 101 Auto
history  CHANGELOG.md: 1 line names 0.1.0; not listed
left     TESTPLAN.md:1: Install MyMod-0.1.0.zip first.
RESULT: OK, dry run: would change 4 lines in 3 files; 1 line left. Run again with --write to change them
```

Exit 0 changed (or would change), 1 a problem stopped it (nothing written), 2 it couldn't run.

### Moved references: `check.movedRefs`

A persistent reference (a placed object a save can remember) that moves between two builds keeps its old place in a
save made with the older build. With `"check": { "movedRefs": true }` in `sfmod.json`, `check` (and `build`) compares each
zip with an older build of it for moved references, using sf-mod-check 0.31.0 or later (the first with
`release --moved-since`; an older one stops the check with exit code 2). The value is `false` (the default: nothing
changes), `true`, `"spike"` or `"release"`. With `true`, a zip whose name (apart from the mod's own name) has the word
`spike` is a spike, and any other zip is a release; `"spike"` or `"release"` says it outright. Older builds are
told apart by their names only, so a zip checked with `"spike"` whose name has no word `spike` gets a WARNING: a
later release would take it for a release and compare with it (put `spike` in `zip.name` instead). The older build is
the zip's own folder's zip with the same name and a lower version: a spike takes the newest of its own and its release
twin, a release only releases. A part's zip (`{name}-<Part>-{version}.zip`, which has no spike word in its name) is
compared with the same part's zip at the version of the main zip's older build. A move in a spike is a WARNING with a line for the test notes; in a release it fails the
check. No older build is a WARNING, not a failure (a first release has none). `validate`'s `check:` line ends with
`moved references compared (...)` when the key is on. Example, a made-up mod `BejMovedDemo`
with the key set to `true`, checking `BejMovedDemo-spike-0.1.1.zip` next to `BejMovedDemo-0.1.0.zip`:

```
moved references: comparing BejMovedDemo-spike-0.1.1.zip with BejMovedDemo-0.1.0.zip (a spike: a move is a WARNING)
         WARNING  [moved-ref] BejMovedDemo.esm: persistent reference 000822 BejMV_ArrivalMarker (REFR) moved since BejMovedDemo-0.1.0.zip: (0.00, 0.00, 0.00) -> (5.00, 0.00, 0.00), 5.00 m. A save that has seen this reference keeps its old place; give it a new FormID, or test on a character that never loaded the mod.
WARNING  1 persistent reference moved since BejMovedDemo-0.1.0.zip (the moved-ref lines above). For the test notes: a save made with BejMovedDemo-0.1.0.zip or an earlier build keeps its old place, so test BejMovedDemo-spike-0.1.1.zip on a save made before the mod was ever installed. Before a release, give it a new FormID.
RESULT: OK, BejMovedDemo-spike-0.1.1.zip passed the release check
```

### Move a tool to the next .NET version: `retarget`

`sf-mod-build retarget` moves a .NET tool's folder, such as a mod's builder, from one .NET version to the next. It
takes a folder, not a project file, and moves every project in it and below. It edits only two kinds of place:

- `TargetFramework` in `.csproj`, `.fsproj`, `.vbproj`, `.props` and `.targets` files, when its whole value is
  `--from` (`net9.0-windows` keeps `-windows`);
- `sdk.version` in `global.json`: `--sdk` is the new one. Without it, that version is listed.

Every other place it finds that names the old version is listed with its file and line, for you to change: the SDK
versions in `.github/workflows` (a workflow may still need the old .NET, for example to test a project that keeps it),
lock files (only a restore can make them), docs, scripts, code, output paths, conditions and `TargetFrameworks`. So is
each package with its version, since it may need a newer one. A workflow that sets up .NET gets a WARNING when no
`global.json` in the top folder names an SDK version and the workflow doesn't mention one. It is a dry run unless
`--write`, uses no network, runs no other program and never looks up a version. Exit codes: 0 edited (or would edit,
or nothing to edit), 1 a problem stopped it (nothing written), 2 it couldn't run. Example, a made-up tool `MyTool`
(folder name shortened):

```
> sf-mod-build retarget . --from net9.0 --to net10.0 --sdk 10.0.405
retarget: C:\Work\MyTool
  target: net9.0 to net10.0, SDK 10.0.405
  dry run: nothing is written (add --write to change the files)
changed  MyTool.csproj: TargetFramework
by hand  .github\workflows\ci.yml:9: dotnet-version: 9.0.x
by hand  MyTool.csproj: no RollForward: unless .NET is built in, the program starts only on its own major .NET version, not a newer one. <RollForward>Major</RollForward> allows a newer one; check that the docs say the same
by hand  MyTool.csproj:7: package Made.Up.Kit [0.3.1]: check that it works on net10.0
by hand  README.md:3: Needs the .NET 9 runtime or later.
history  CHANGELOG.md: 1 line names the old .NET version; not listed
WARNING  .github\workflows\ci.yml sets up .NET, but no global.json in the top folder names an SDK version, so when the runner also has a newer SDK, dotnet uses that one; a global.json that names an SDK version the workflow installs prevents that
RESULT: OK, dry run: would make 1 edit in 1 file; 4 places left by hand. Run again with --write to make the edits
```

## Upload, publish and store pictures

These three commands work on what you already made. None of them uploads or publishes anything. The examples below
are from real runs on a made-up mod (folder names shortened).

### Put together an upload: `kit`

`sf-mod-build kit` puts everything one upload needs in one new folder, from the zip you tested. `sfmod.json` says
what each site gets; every key is optional:

```jsonc
"kit": {
  "nexus": {
    "texts": ["store/nexus-description.bbcode.txt", "store/short-description.txt"],
    "fields": ["store/page.md"],
    "pictures": "store/pictures/nexus"
  },
  "creations": { "texts": ["store/creations-description.txt"], "pictures": "store/pictures/creations" }
}
```

- `texts` are copied byte for byte. `fields` are your notes for the page's other fields and the upload steps;
  `{version}`, `{name}`, `{plugin}` and `{zip}` in them are filled in. `pictures` is a folder. The paths may hold
  `{name}`, `{plugin}` (the plugin in the zip, so each part can have its own) and `{version}` (not in a text's file
  name, because `--update` finds the last upload's text by its name).
- `--tested` is the SHA-256 the zip had when you tested it (`zip` prints it), or a checksum file. A zip with another
  hash stops the kit. `--zip` picks the zip (a part's zip needs it). A zip without `sfmod.json`'s version in
  its name (`zip.name`) gets a WARNING, because `kit` can't tell whether it was built at that version. A zip that
  `repack` wrote needs the name of the zip it came from (rename it, or give `repack --out` that name in another
  folder) and its own SHA-256, which `repack` prints.
- For Nexus the zip goes in as it is. For Creations the plugin and archives come out of the zip byte for byte, and
  with `"xbox": true` the `_xbox` and `_ps` archives come from creations-out, once its other files are proved to be
  the zip's. An Xbox archive made from other `assets.xboxTextures` files isn't noticed, because the zip has no copy.
  Neither is one that a failed `steps.afterPack` command changed, if you then run only `plugin`: run `build`, which makes them again.
- An archive that isn't whole, in the zip or among the `_xbox` and `_ps` ones, stops the kit: run `pack` again. (One made
  without a list of file names, with Archive2's `-nostrings`, can't be checked, and is taken.)
- After a `plugin` or `pack` step that didn't end OK, `kit` refuses until that step ends OK. After a failed
  `steps.afterPack` command, run `build`: `pack` refuses too.
- `--out` must be new or empty. `--update <folder of the last upload>` also shows every text that changed, old and
  new, and writes it to `update.txt` with the pictures that changed.
- It doesn't check picture sizes, text lengths or placeholder text in your notes: read the kit before you upload.

```
> sf-mod-build kit --site nexus --tested <SHA-256> --out upload/nexus --update uploads/2026-12-01
tested   MyMod-0.1.0.zip (<SHA-256>)
update   MyMod-0.1.0.zip, nexus: what changes on the page
update
update   nexus-description.bbcode.txt: 1 change
update   line 2
update     Old: It opens doors.
update     New: It opens doors and hatches.
update
update   short-description.txt: no change
update
update   pictures: no change
in kit   MyMod-0.1.0.zip
in kit   nexus-description.bbcode.txt
in kit   short-description.txt
in kit   page.md
in kit   update.txt
in kit   images/banner.png
in kit   images/door.png
in kit   MANIFEST.txt
RESULT: OK, the nexus kit of MyMod-0.1.0.zip is in C:\Mods\MyMod\upload\nexus (8 files). Next: upload it yourself, then file it with sf-mod-build kit --archive
```

After you upload, `sf-mod-build kit --archive upload/nexus --to uploads/2026-12-22 --uploaded "2026-12-22
<link>"` checks every file against `MANIFEST.txt`, copies the kit to the new folder, proves the copy, deletes the kit
folder and writes your text in the manifest. A file changed, missing or added since the kit was made stops it.

### A mod's public copy: `public-copy`

If you keep a private project and publish only some of its files from another folder, `public-copy` copies them and
shows where the two differ. `sfmod.json` says what is shared (`files` is required):

```jsonc
"publicCopy": {
  "files": ["README.md", "LICENSE", "sfmod.json", "Scripts/Source"],
  "leaveOut": ["Scripts/Source/MYM/MyDraftScript.psc"],
  "own": [".gitignore", "AGENTS.md"],
  "ignored": ["release"],
  "words": "private-words.txt"
}
```

- `files` are the files and folders to copy. In a folder, names that start with ".", `bin`, `obj`, `node_modules`,
  `dist`, `Thumbs.db` and `desktop.ini` are left out; name one there to share it. git's own folder (`.git`) is refused,
  since it holds the private project's history. `leaveOut` stays private.
  A name in `files` or `leaveOut` that isn't there stops the copy.
- `own` is what the public folder has of its own (never written, but searched for the words). `ignored` is what is
  there but isn't published, such as build output (never looked at).
- `words` is a UTF-8 text file with one private word, name or path per line. A `#` at the start of a line or after a
  space starts a comment. A word in a shared file, in one of the public folder's own files or in a name stops the
  copy. Letter case doesn't matter, a word is found inside longer ones, `/` or `\` finds both, and a space also finds
  a line end. Inside a zip, `.ba2` or picture only plain text is found. A word can be missed where it is written
  another way: a letter as an escape (`\u00fc` in a JSON file) or as a letter and a separate accent, a comment mark or
  formatting inside it (a name split over two comment lines), or a file that mixes UTF-16 with another encoding. So
  read the changes before you publish them.
- Any other file in the public folder stops it, so a file you no longer share is named until you delete it there.
- Files are taken as they are on disk, uncommitted changes too. It deletes nothing, runs no git and publishes nothing.
  It doesn't know game files: check that you share no game code yourself.
- If `sfmod.json` is shared, its `leaveOut` names are public with it.

```
> sf-mod-build public-copy --to ..\public
public-copy: C:\Mods\MyMod
  to: C:\Mods\public
  dry run: nothing is written (add --write to copy the files)
note     .gitignore (publicCopy.own) isn't in the public folder yet
changed  Scripts/Source/MYM/MyQuestScript.psc
PROBLEM  Scripts/Source/MYM/MyQuestScript.psc:2 has "SecretProject" (publicCopy.words). Fix: take it out, or don't share the file
RESULT: NOT COPIED (1 problem; nothing written). Fix each PROBLEM line, then run again
```

### Store pictures: `art`

`sf-mod-build art` makes your store pictures from your own snapshots, at each site's size. `art.pictures` in
`sfmod.json` has one entry for each:

```jsonc
"art": {
  "font": "store/fonts/Title.ttf",
  "pictures": [
    { "size": "nexus-banner", "file": "banner.png", "source": "store/shots/ship.png",
      "title": { "lines": ["MY MOD"], "subtitle": "OPENS DOORS", "height": 72, "center": [990, 140], "bar": "right" } },
    { "size": "nexus-gallery", "file": "door.png", "source": "store/shots/ship.png", "caption": "The new door" }
  ]
}
```

- `crop` is left, top and width in the snapshot; the height follows from the size, so nothing is stretched. Past the
  snapshot's edge it is filled with a blurred mirror image. Without it, as much of the middle as fits is used.
- `cover` paints rectangles over in the snapshot: left, top, width, height and, if you like, a `"#rrggbb"` color.
- A `title` has lines, a subtitle, the height of a capital letter, its middle and a bar that darkens one side. A
  `caption` is a dark bar along the bottom, with `art.tag` at its right.
- A title or a caption needs `art.font`, your own font file (`.ttf` or `.otf`). `art.textFont` is one for the
  subtitle and captions, `art.accent` the color of the rule and subtitle, `art.out` the folder (`store/pictures`).
- Sizes, and the area each keeps visible (a title or caption outside it stops `art`):

| Size | Pixels | Visible area (x, y) |
|---|---|---|
| `nexus-banner` | 1300x372 | 690 to 1290, 8 to 285 |
| `nexus-main` | 1920x1080 | 24 to 1896, 24 to 1056 |
| `nexus-square` | 1080x1080 | 24 to 1056, 24 to 1056 |
| `nexus-gallery` | 1920x1080 | 24 to 1896, 24 to 1056 |
| `creations-preview` | 900x506 | 16 to 884, 100 to 406 |
| `creations-header` | 3640x900 | 1150 to 2650, 110 to 540 |
| `creations-gallery` | 1920x1080 | 24 to 1896, 24 to 1056 |

```
> sf-mod-build art --write
art: C:\Mods\MyMod\store\pictures
new      nexus/banner.png  1300x372 from store/shots/ship.png; title x 789 to 1191, y 75 to 204
new      nexus/door.png  1920x1080 from store/shots/ship.png
RESULT: OK, wrote 2 pictures (2 new, 0 replaced); 0 already the same. Next: look at each picture in C:\Mods\MyMod\store\pictures before you upload it
```

`art` runs on 64-bit Windows and Linux with an Intel or AMD processor (x64), but not on a Linux without glibc, such as
Alpine. The other commands don't need it.

## Known limits

- `description --check` takes the `allowed` names out of a line before it looks for `forbidden` texts, so it misses a
  forbidden text that shares only part of an allowed name: with `My Beta` allowed, it doesn't find `beta build` in
  `My Beta build`.
- If this account may not write to the stage folder or `voice.out` (another account made it, say), `compile` or `voice`
  ends `CANNOT COMPILE` or `CANNOT MAKE VOICE` but can't leave its mark there. `pack` and `zip` run by themselves then use
  the scripts or voice files of the last good run. After any step that failed or was stopped, run `build`, not the single
  steps: it stops at the step that fails.
- If `compile` or `voice` is stopped in its first second (0.2 to 0.8 seconds in our runs), before it has changed anything,
  there is no mark either, and `pack` and `zip` run by themselves use the last good run's files. Run `build` here too.
- If a run is stopped while BuildKit is writing the plugin, a folder `buildkit-tmp-<8 characters>` can stay in dist. The
  next `plugin` or `build` deletes nothing in dist, stops and names that folder: move it out of dist and run `build`.
- `retarget` lists a package's version only in the project file that has it, not in docs or comments, and it doesn't
  look at action versions in workflows.
- `retarget` searches only these kinds of text file: `.csproj`, `.fsproj`, `.vbproj`, `.props`, `.targets`, `.pubxml`,
  `.nuspec`, `.cs`, `.csx`, `.fs`, `.vb`, `.psc`, `.ppj`, `.py`, `.sh`, `.ps1`, `.bat`, `.cmd`, `.json`, `.jsonc`,
  `.xml`, `.yml`, `.yaml`, `.toml`, `.ini`, `.csv`, `.tsv`, `.txt`, `.md`, `.iss`, `.wxs` and Dockerfiles, up to 16 MB.
  Search any other kind (a Makefile, `.html`) for the old version yourself.
- `retarget` doesn't list a condition that uses the short form `net9` (such as
  `$(TargetFramework.StartsWith('net9'))`): search the project files for it yourself. The "no RollForward" line comes
  only for a project whose own file sets `OutputType` to `Exe` or `WinExe`, so not for a web project or one that gets
  its `OutputType` from `Directory.Build.props`.
- `retarget --sdk` changes nothing in a `global.json` that names another major version, and says nothing about it: check that file yourself.
- `retarget` leaves out a UTF-16 project file that has no byte-order mark, and only the log says so (`--verbose`): save it as UTF-8.
- `retarget` skips folders that start with "." apart from the top folder's `.github\workflows` (so `.config` and
  `.devcontainer` are not looked at), and folders `kit` made.
- The voice cache hash leaves out the Wwise project and face-set files, and the Creation Kit project copy is remade only when `Starfield.wproj` changes. Delete `.build\voice` after changing either.
- A `WWISEROOT` that points at another Wwise version wins over an installed 2021.1; a WARNING names it.
- `doctor`'s lip item doesn't check the `.facefx` files, and a line with no letters, such as "...", still goes to LipGenerator.
- The voice overlap check runs only when the rest of the voice section is valid, and it also refuses a safe layout (a packed mesh folder inside the WAV folder) with a hedged message.
- When a program run by the build times out, the output read so far is not shown. A hang of 10 minutes or more is rare.
- A `.cmd` or `.bat` checker gets no batch quoting, so a mod path with `,` `;` or `=` and no space is split by cmd.exe. sf-mod-check ships as an `.exe`.
- A `;` in a script import path splits the Papyrus compiler's `-i` list.
- The assets-in-game guard checks only the game the build runs against, not every install. The creationsOut-inside-dist refusal also applies with `xbox` off.
- Paths: a very long path with a `\\?\` prefix and a case-only difference between names on a case-sensitive system are not handled (shared test limits `s-long-path-prefix` and `s-case-posix`).
- `--log` refuses a file name with a colon (a hidden NTFS stream) and a link to a mod file, but it doesn't see a hard link to one (`out-hardlink-to-input`); pick a log path of your own.
- Control, bidirectional and zero-width characters are escaped on every line `validate` prints, its PROBLEM and WARNING lines included. A tab is the one exception: it is printed as it is (on the `check:` line it can come from `check.args`). The names printed in voice messages (WAV file names) are not escaped yet.
- Without git, a zip's entry times come from the newest file going in, so rebuilding dist changes the zip's bytes. Give `--source-date` or `SOURCE_DATE_EPOCH` for the same bytes without git.
- `--log` refuses a colon in the file name on Linux and macOS too, where it would be a plain file.
- `voice.reuse` skips another language's voice archives by the game's naming (`<plugin> - Voices_de.ba2`, `Voices_fr_ps`); an archive that puts the language code elsewhere in its name is read as English.
- `compile --check-only` stops at the first script that fails and takes no lock of its own, so a build and a check at the same time are the caller's to keep apart.
- `repack` recompresses the entries it copies (stored stays stored, the rest is deflated as `zip` does); a zip made by `zip` on the same .NET gets the same bytes, but one made by another tool may not. The proof is on the unpacked bytes.
- `description`: a line indented four spaces (code) and a list line continued lazily are read as paragraph text; a blank line inside a list starts a new block. The Creation Kit's own counter has the last word on the length.
- The loader refuses every invisible format character in `builder` and `steps` commands, so a zero-width joiner or a soft hyphen there (even a harmless one) stops the build; `validate` escapes a backslash in a name as it is, so a real carriage return and the text `\r` print alike.
- A hard link under `voice.out\data` is not seen (a symbolic link or junction is refused).
- `check.movedRefs: true` tells a spike by the word `spike` in the zip's name after the mod's own name, so a zip named after a plugin whose name starts with that word (`Spike-Traps-1.0.0.zip` from `{plugin}`) reads as a spike. Set `"spike"` or `"release"` for such a mod.
- `rename` skips a text file over 16 MB (it says so in the log only) and one it can't read (a WARNING, such as a `.tsv` open in Excel), so a file like that which holds old names keeps them: close it and run again.
- `rename --namespace` moves a compiled-scripts folder only when it holds `.pex` files itself; one with `.pex` files only in sub-namespace folders (`Scripts\OLD\Quests\Foo.pex`) stays, so delete it and compile again. A prefix change that only changes letter case (`mymod_` to `MyMod_`) stops at each script file on Windows ("already there"); rename those files by hand.
- `rename --namespace` renames every `OLD/`, `OLD\` and path ending in `OLD` in `sfmod.json`, including one that doesn't point into a script folder (a step command's `tools/OLD/copy.py`, a `zip.folder` of `../Releases/OLD`), and that folder isn't moved: check the `changed sfmod.json` line's paths before you build. It renames `"OLD"` in the `namespaces` lists and those paths in the namespace's own letter case only, so a list entry in another case (`"oldns"` for `OldNs`) stays while its folder moves: fix the entry by hand.
- `rename` reads `bej-exceptions.txt` only from the project folder (or `--exceptions`). A project whose only list sits in a subfolder (`Data\bej-exceptions.txt` beside the plugin) keeps nothing (the run says `kept: no bej-exceptions.txt in the project folder` and `0 kept`), and that subfolder is left out as a sub-project with a WARNING: move the list to the project folder, or give it with `--exceptions Data\bej-exceptions.txt`.
- A voice section whose step makes no files still blocks your own `Main` archive suffix, and a reuse-only section that sets `wwiseProject` or `faces` gets no note that they are unused.
- A `builder.prebuilt` build checks dist against the game installs found, not against `--game`.

## Setup checks in doctor

After the tools a build needs, `doctor` checks the settings from a usual modding setup. None of them stops a build,
so each is OK or a WARNING with the exact lines to add:

- **StarfieldCustom.ini** in `Documents\My Games\Starfield`: `bEnableLogging=1`, `bEnableTrace=1` and
  `bLoadDebugInformation=1` under `[Papyrus]` (the Papyrus log, with your `Debug.Trace` lines and line numbers),
  and `bInvalidateOlderFiles=1` under `[Archive]` (loose files win over archives while you test). A file saved as
  `StarfieldCustom.ini.txt` by mistake is called out.
- **CreationKitCustom.ini** in the game folder: `bUseCompiledDB=0` under `[Materials]`,
  `sScriptSourceFolder="Data/Scripts/Source"` under `[Papyrus]` and `bInvalidateOlderFiles=1` under `[Archive]`.
- **The unpacked script sources** in `Data\Scripts\Source`, which the Creation Kit needs. sf-mod-build itself
  unpacks its own copy, so it doesn't need them.

For loose files, `bInvalidateOlderFiles=1` under `[Archive]` in both files is the one line Bethesda asks for (the
official Creation Kit wiki's "Creation Kit Setup and Installation", "Initialization (.ini) Settings" and "Creating
Overlays and World Spaces" pages). `doctor` doesn't ask for `sResourceDataDirsFinal`: the official INI page says to
avoid it, and that it only works when `bInvalidateOlderFiles` is off. A comment after a value (`; ...` or `# ...`)
is ignored. A `;` or `#` inside double quotes is part of the value; a quote that is never closed doesn't count as one.

`doctor` only reads these files; it never writes an INI file. If Mod Organizer 2 keeps INI files per profile, give
the profile's folder with `--my-games <folder>`. On Linux the default is the game's Proton folder
(`steamapps/compatdata/1716740/pfx/drive_c/users/steamuser/Documents/My Games/Starfield`). When the game isn't
found there, `doctor` says so; give `--game <folder>` or `--my-games <folder>`.

A real run with a StarfieldCustom.ini that turns on only `bEnableLogging` (folder names shortened):

    > sf-mod-build doctor --my-games C:\Mods\mygames
    ...
    setup (not needed to build; recommended for testing and the Creation Kit):
    WARNING  StarfieldCustom.ini (Papyrus log, loose files): C:\Mods\mygames\StarfieldCustom.ini: doesn't set bEnableTrace=1, bLoadDebugInformation=1, bInvalidateOlderFiles=1
             what it is for: turns on the Papyrus log with your Debug.Trace lines and line numbers, and lets loose files win over archives while you test
             fix: add these lines (each under its [section]), then restart the program:
                 [Papyrus]
                 bEnableTrace=1
                 bLoadDebugInformation=1
                 [Archive]
                 bInvalidateOlderFiles=1
    ...
    RESULT: OK, ready to build (with 3 WARNINGS: see above)

## Game installs and mod managers

- **Steam**: found by itself (the Steam registry entry and `libraryfolders.vdf`, so other Steam library drives
  work). This is the only install the Creation Kit goes into, so it's the one sf-mod-build needs.
- **Game Pass / Xbox app**: the game is found (`<drive>\XboxGames\Starfield\Content`), but it has no Creation Kit
  tools, so `compile` and `pack` can't run against it. If you have both, sf-mod-build picks Steam and lists the other
  one as a note. A mod built against Steam's Data folder works on Game Pass too.
- **Another folder**: give `--game <folder>`.
- **Vortex and Mod Organizer 2**: the zip has the plugin and BA2 at its top level, which both install as is. The
  builder reads the game's real `Data` folder (`{data}`), not a mod manager's virtual one, so it sees only the base
  game and the official plugins there.
- **The game folder is never written**: sf-mod-build refuses a dist or
  creations-out folder inside the game's folder (every Starfield install it finds, not only the one it builds
  against). `pack` also refuses a dist folder (or, with `"xbox": true`, a creations-out folder) that is a link or junction. The voice step refuses a link or junction on `voice.out`, on its data folder or anywhere inside it, and a `voice.out` inside the game's folder (`RESULT: CANNOT MAKE VOICE`, exit 2). `pack` never packs an assets folder
  that is in the folder of the game it builds against. Since 0.8.0 `pack` also refuses a link anywhere inside
  `voice.out\data` (and a file link on the voice cache), so a link can't carry a file from outside into an archive.
- **What `validate` prints is what runs** (0.8.0): the `runs:` and `check:` lines and the checker and step lines show
  each argument quoted as the build quotes it (so `"two words"` is one argument), and the loader refuses, and names,
  invisible characters (fillers, variation selectors, unassigned code points) in `builder` and `steps` commands. A
  `zip.files` name that Windows can't unpack (`< > : " | ? *`, a control character, a space at either end) is a PROBLEM.

## Linux

The tool is plain .NET 10 and is meant to run on Linux too (the CI runs its tests on Ubuntu), where `validate`
and `zip` need nothing from Windows. The Creation Kit's compiler and Archive2 are Windows programs, so `compile` and
`pack` fail there with a "couldn't be run" message (except a `pack` with only ready archives to copy). `voice` needs
Wwise and the Creation Kit's lip tools, which are Windows programs too, so it can't make voice lines there.
Running them under Wine or Proton hasn't been tried.

## Reproducible builds

The same plugin builder and inputs give a byte-identical plugin, and `zip` gives the same zip bytes from the same
files on the same operating system and .NET version (a zip records the system that made it, and another .NET
version may compress a little differently).

The game's Papyrus compiler, though, writes the compile time into every `.pex` and doesn't always put its string
table in the same order, so a fresh compile gives a BA2 (and so a zip) of slightly different bytes with the same
meaning. To compare two builds, compare plugins by bytes and scripts by meaning (for example with `pex_compare`
from sf-pex-tools).

Zip entries carry the time of the mod folder's last git commit (the newest file going in when there is no git), not the
fixed 2000-01-01 of earlier versions. `--source-date <seconds since 1970 or 2026-12-01T10:00:00Z>` (on `zip` and
`build`) and the `SOURCE_DATE_EPOCH` variable override it, in that order. Each zip comes with `<zip>.files.sha256`, one
`<hash>  <path inside the zip>` line per file, in the format `sha256sum -c` reads. To compare a zip with what is
installed:

```
> sf-mod-build verify MyMod-0.1.0.zip --against "C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data"
ok       MyMod.esm
DIFFERS  MyMod - Main.ba2
MISSING  MyMod - Textures.ba2
RESULT: DIFFERENT, of 3 files 1 match, 1 differ and 1 are missing in C:\Program Files (x86)\Steam\steamapps\common\Starfield\Data
```

## The log

Add `--verbose` to see what the tool read, what it decided and what it ran (lines starting `log: ` on stderr), or
`--log <file>` to write the same lines, with times, to a file. Send that file when you report a problem. It never
writes over plugins, archives, zips, scripts or project files, so a mistyped `--log` can't destroy your work. If the
tool stops on an unexpected error, it says so in one `RESULT: CANNOT RUN` line and puts the full error in the log.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | OK (a missing checker is only a WARNING, unless you require the check) |
| 1 | the build or the check failed (a script didn't compile, the builder failed, a `steps` command exited non-zero, Archive2 made an archive that isn't whole, the checker found problems) |
| 2 | bad input or setup (a wrong option, a broken sfmod.json, a missing tool, `-release` asked for, an archive in dist that the build doesn't make or that isn't whole, a file or folder in dist or creations-out that no earlier build made, a plugin or archive there that isn't the mod's own, a step before that didn't end OK, a zip given to `repack` with an archive that isn't whole) |

## Found a mistake?

Open an issue: https://github.com/taosecurity/sf-mod-build/issues

## Credits and license

sf-mod-build is made by Richard Bejtlich.

- The idea of one project file that drives a Papyrus build comes from **Pyro** by fireundubh
  (https://github.com/fireundubh/pyro), the build tool for Skyrim and Fallout 4 mods.
- Plugins are written by the mod's own builder with **Mutagen** (https://github.com/Mutagen-Modding/Mutagen) and,
  in the starter project, **BuildKit** (https://github.com/taosecurity/BuildKit).
- Starfield, the Creation Kit, its Papyrus compiler and Archive2 belong to Bethesda Softworks. sf-mod-build only runs
  the copies you installed.
- `art` draws with **SkiaSharp** (https://github.com/mono/SkiaSharp, MIT license), which holds Google's **Skia**
  (BSD 3-clause license). Their license and notices are `SkiaSharp-LICENSE.txt` and
  `SkiaSharp-THIRD-PARTY-NOTICES.txt` beside the program.

The license is GPL-3.0 (see [LICENSE](LICENSE)), the same as Mutagen and BuildKit. Changes are in [CHANGELOG.md](CHANGELOG.md).
What the tool reads, writes and runs, and that it sends nothing anywhere, is in [PRIVACY.md](PRIVACY.md).
