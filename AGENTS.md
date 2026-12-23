# AGENTS.md: sf-mod-build for AI assistants

Plain steps for an AI assistant helping someone build a Starfield mod with sf-mod-build 0.12.2. The README has the
background; this file has what to run.

## 1. What it is for

- sf-mod-build builds a Starfield mod from one project file, `sfmod.json`: it compiles the mod's Papyrus scripts
  with the Creation Kit's compiler, runs the mod's Mutagen builder to write the plugin, packs the scripts into a BA2
  with the Creation Kit's Archive2, writes a reproducible zip for Vortex or MO2 (one zip per plugin), and runs
  sf-mod-check's `release` check on each zip.
- Platforms: Tested on PC (Steam) and Xbox. PS5 is not tested.
- `dotnet new sfmod` makes a starter mod that builds as is.
- Use it when the person has (or wants) a mod whose plugin is made by a builder: a C# Mutagen builder project, or any
  other program (`builder.command`). A plugin made by hand in the Creation Kit or xEdit can be shipped as it is with
  `builder.prebuilt`, so the scripts, archives and zip still come from sf-mod-build.

## 2. Prerequisites (exact versions)

1. Windows 10 or 11.
2. Starfield on Steam with the Starfield Creation Kit installed from Steam. Needed files in the game folder:
   `Tools\Papyrus Compiler\PapyrusCompiler.exe`, `Tools\Archive2\Archive2.exe`, `Tools\ContentResources.zip`.
   A Game Pass copy has none of these.
3. The .NET 10 SDK (`dotnet --list-sdks` shows a line starting `10.`). The tool runs on the .NET 10 runtime.
4. Optional: the checker, sf-mod-check 0.7.0 or later (the first version with the `release` command), from
   https://github.com/taosecurity/sf-mod-check/releases (`sf-mod-check.exe`).
   Versions before it was renamed were called sfmodcheck (`sfmodcheck.exe`), and sf-mod-build finds either name.
   Put it on PATH or pass it with `--checker`. `check.movedRefs` needs sf-mod-check 0.31.0 or later.
5. The starter project's builder pins `Taosecurity.Starfield.BuildKit` `[0.10.2]` and `Mutagen.Bethesda.Starfield`
   `[0.55.0]` from nuget.org (the first build downloads them). For sf-mod-build 0.12.2 a full `build` of the
   starter with these pins ran on a Steam PC with .NET SDK 11.0.101 and passed sf-mod-check 0.36.0's release check
   (the built mod was not loaded in the game); don't change the pins unless the person asks. One exception: a
   project that pins BuildKit `[0.9.0]`, `[0.9.1]`, `[0.10.0]` or `[0.10.1]` and whose builder calls `RecordCopy` can get
   wrong record links. So can one that pins any version before `[0.10.0]` and whose builder makes an armor addon (ARMA)
   with bone modifiers (BMOD) of its own. Tell the person and change that line to `[0.10.2]`. If the builder copies a quest, also list each
   dialogue branch (DLBR) the plugin needs, with the quest as its `Parent`: 0.9.0 and 0.9.1 copied them all along, later
   versions leave out the ones you don't list, with no message. Then run `sf-mod-build build` and have them ship the new
   build (the CHANGELOG's 0.12.2 entry has the details).

## 3. Install

One of:

1. From the GitHub release's `sf-mod-build.<version>.nupkg` (put it in a folder of its own):

   ```
   dotnet tool install --global sf-mod-build --add-source <folder holding the .nupkg>
   ```

2. Unzip `sf-mod-build-<version>-win-x64.zip` from the GitHub release and put the folder on PATH (no .NET runtime
   needed to run it).
3. From source: make the package, then install it as in 1 (`--add-source` needs a .nupkg, not the build output):

   ```
   dotnet pack src\SfModBuild -c Release -o nupkg
   dotnet tool install --global sf-mod-build --add-source nupkg
   ```

   Or run it without installing: `dotnet run --project src\SfModBuild -c Release -- <command>`.

   To run the tests: `dotnet test sf-mod-build.sln -c Release`, with `TEMP` and `TMP` set to a folder without a space
   in its path (the tests' stand-in builder can't read such a path; the tool itself builds in one).

Then the template, from the repo:

```
dotnet new install templates\sfmod
```

Or unzip `sf-mod-build-template-<version>.zip` from the release into a folder of its own and run
`dotnet new install "<that folder>"` (the zip holds the template's files at its top level). Updating the tool doesn't
update an installed template: unzip the new release's template zip into the same folder and replace the files.

## 4. Prove the install works

```
sf-mod-build doctor
```

Expect a list ending in a `RESULT:` line and exit code 0. Exit 2 means something needed is missing; the output
says what and how to get it. A missing checker is only a WARNING (exit 0). So are the setup checks under
`setup (not needed to build ...)`: StarfieldCustom.ini's Papyrus logging lines, CreationKitCustom.ini and the
unpacked script sources. Each WARNING there prints the exact lines to add; show them to the person and let them
edit the file (doctor never writes it).

## 5. Common tasks

Run these in the mod's folder (the one with `sfmod.json`), or pass that folder or file as the first argument.

- Make a new mod: `dotnet new sfmod -n MyMod --prefix MYM --mod-author "Your Name"` then `cd MyMod`.
- Check the project file: `sf-mod-build validate`
- Build everything (compile, plugin, voice when the project has a voice section, pack, zip, check): `sf-mod-build build`. The plugin step shows BuildKit's gap check
  result (`gap check: RESULT: OK ...`, its ERROR lines, or `gap check: NOT RUN ...`); the other builder lines need
  `--verbose`. The `check` step checks the PC zips only. The Creations check runs on the creations-out folder instead
  (`"xbox": true` makes it): `sf-mod-check release creations-out --profile creations` (or the folder `"creationsOut"` names), which `build` prints at the end
  but doesn't run. When a part has scripts or loose files, each plugin has its own folder there and `build` prints one
  command for each (a part's with `--masters-dir <dist>`).
- Build with a checker that isn't on PATH: `sf-mod-build build --checker "<path>\sf-mod-check.exe"`
- Fail the build when no checker is found: `sf-mod-build build --require-check`
- Check a mod whose master plugin isn't in the Data folder (for example another mod's folder in the mod manager):
  `sf-mod-build build --masters-dir "<folder holding the master>"` (or `sf-mod-build check`; give it once per
  folder). It is passed to the checker; a folder that isn't there stops the build with exit 2 before it starts.
- Which game is used: the Steam copy when there is one (the Creation Kit's tools are only there), else Game Pass;
  `doctor` lists any other copy as a note. To pick one, or when none is found, add
  `--game "<folder holding Starfield.exe>"`.
- Pack loose files (meshes, materials, textures, sounds): put them in a folder laid out like `Data` (for example
  `Assets\Meshes\MyMod\Box.nif`, `Assets\Textures\MyMod\Box_color.dds`), add `"assets": { "source": "Assets" }` to
  `sfmod.json`, then run `sf-mod-build validate` (it lists each archive's files and any refused file) and
  `sf-mod-build build`. Textures go to `<Plugin> - Textures.ba2`, the rest to `<Plugin> - Main.ba2`.
- Xbox-format textures for the Creations set: add `"xboxTextures": "Assets-xbox"` (a second folder with the same
  layout) to the assets section, with `"xbox": true`. It must hold an Xbox copy of every PC texture (validate and
  pack refuse an empty folder or a missing copy when the mod has PC textures). Without it,
  `<Plugin> - Textures_xbox.ba2` holds the PC textures.
- Check the INI settings of a Mod Organizer 2 profile: `sf-mod-build doctor --my-games "<profile folder>"`.
- Run one more job of the mod's own after the plugin or the archives are made (copy voice files, move Strings
  tables, check the archives): add it to `steps.afterPlugin` or `steps.afterPack` in `sfmod.json` (section 6),
  then `sf-mod-build validate` to see its `runs:` line. A file a step makes and that should ship goes in dist
  (zip takes dist's files); `zip.files` takes only files that are there before the build.
- Ship a voice archive or a ready archive (another author's original): add an entry to the top-level `archives`
  list, `{ "suffix": "Voices", "source": "Voices", "compression": "none" }` (a folder laid out like Data, packed
  uncompressed so the `.wem` files play) or `{ "suffix": "Textures", "file": "Original/MyMod - Textures.ba2" }`
  (copied as it is). pack makes `<Plugin> - <suffix>.ba2` in dist and zip ships it. Not with `"xbox": true`.
- New voice lines from WAVs (console copies with `"xbox": true`, see the next-but-one item): add `"voice": { "source": "Voice" }` with the WAVs in
  `Voice\<voice type>\<FILENAME>.wav` (or point `source` at Starfield Voice Cloner's output folder), then
  `sf-mod-build build`. The voice step runs `sf-mod-check voice-lines` (0.21.0 or later), the person's own Wwise 2021.1
  (`--wwise <folder>`, else `WWISEROOT`, else `<drive>:\Audiokinetic\Wwise2021.1.*`) and the Creation Kit's LipGenerator and
  ffxc, and pack puts the `.wem` and `.ffxanim` files in Main, uncompressed. To get the line list for the voice tool
  first: `sf-mod-build plugin`, then `sf-mod-check voice-lines dist\<Plugin>.esm --out lines.tsv`. Never install
  Wwise for the person or accept its license for them: they install it with the Audiokinetic Launcher in their own
  window and register the mod as a project there. LipGenerator reads each line's text as the plugin has it (the
  subtitle), so where the voice says words and the subtitle has digits ("18,000 credits"), add the spoken words to
  `voice.spoken`, keyed `<voice type>/<FILENAME>`.
- Voice files for lines another plugin owns (0.7.0, PC and English voices only; no console copy of a reused line comes from a console archive). **Reuse**: a new line of the mod
  that should sound like an existing recording (same voice type and number) gets `"reuse": [{ "from":
  "Starfield.esm" }]` in the `voice` section; lines with no WAV take that plugin's `.wem` (and its `.ffxanim`, with a
  WARNING when it has none), found in the entry's optional `sources` (folders or `.ba2` files), then `--masters-dir`,
  then the game's Data. A line found nowhere stays silent with a WARNING. **Replace**: `"replace": ["HelperCrew.esm"]`
  makes the master's lines play new WAVs from `<voice.source>\Sound\Voice\<master>\<voice type>\<FILENAME>.wav`;
  the master must be one of the plugin's masters, and the mod's archive must load after the master's. `source` may be
  left out when the section only reuses.
- Check a build against another zip, a folder or the game's Data folder: `sf-mod-build verify <zip> --against
  <zip|folder|Data>` (exit 0 all match, 1 a file differs or is missing, 2 it couldn't check). Every zip comes with a
  `<zip>.files.sha256` list (sha256sum format). Zip entry times follow the mod's last git commit; `--source-date` or
  `SOURCE_DATE_EPOCH` overrides. Against the mod's own dist, `zip.files` entries (README, LICENSE) show as MISSING
  because they never live in dist: compare with an unzipped copy or the Data folder.
- A builder that writes more than one plugin: list the others in `parts`, `[{ "plugin": "MyMod-Extra.esm",
  "scripts": { "namespaces": ["MYMX"] } }]` (scripts optional). Each part's scripts go into `<part plugin> - Main.ba2`,
  and each part gets its own zip, `<name>-<Part>-<version>.zip` (`MyMod-Extra-0.1.0.zip`), beside the main zip.
  `"zipPart": "Extra"` on a part picks `<Part>` (letters and digits only). `"zip": { "split": false }` keeps one zip
  for every plugin instead. A part can also have loose files (`"assets": { "source": "Assets-Extra" }`, packed into its
  own Main and Textures) and files for its zip (`"files": { "README-Extra.md": "README-{plugin}.md" }`). With
  `"xbox": true`, once a part has scripts or loose files, each plugin's Creations set is in
  `creations-out\<plugin name without extension>`; a `.wem` in a part's assets is refused then. Example: on a made-up
  mod `MyMod` with two parts, `sf-mod-build pack` ends `RESULT: OK, ... and a Creations set for each plugin made in
  ...\creations-out, in the folders MyMod, MyMod-Extra, MyMod-Patch`.
- One step at a time: `sf-mod-build compile`, `sf-mod-build plugin`, `sf-mod-build voice` (only when the project has a
  voice section; `pack` doesn't notice when it was left out), `sf-mod-build pack`, `sf-mod-build zip`, `sf-mod-build check`
  (each needs the steps before it to have run).
- After a step failed or was stopped, the later steps refuse what it left (exit 2) and name the step to run again (not after
  a step that was refused before it changed anything, such as a mistake in `sfmod.json`: README, "After a step that failed or
  was stopped"):
  `pack` after `compile`, `plugin` or `voice` (also a `voice` that had a line to make and found no Wwise: give it
  `--wwise <folder>`); `voice` after `plugin`, and so does `check` when a part has its own zip;
  `zip` and `kit` after `plugin` or `pack` (their `steps` commands included). Run the named step until it ends OK, then the steps after it, or `build`. Never delete the
  mark files (`compile-unfinished.txt`, `voice-unfinished.txt`, `dist-unfinished.txt`). When `plugin` was stopped, the next
  one may name files its builder had made in dist: ask the person before you delete them. After a `steps.afterPack` command
  failed or was stopped, correct it and run `build`: `voice`, `pack`, `zip` and `kit` refuse until then, and so does `check`
  when a part has its own zip. After a failed `compile`
  or `voice`, or a `pack` that stopped while it copied files to its staging folder, `zip` and `kit` by themselves still
  take the last good archives and end OK, with a `WARNING` that names the failed step: tell the person, run that step
  until it ends OK, then `pack` and `zip`. After a `pack` that was refused before it copied anything (a script has no
  compiled file, say) they do the same with no `WARNING`, so never run `zip` or `kit` after `pack` ended `CANNOT PACK`. A `steps` command can't run
  `sf-mod-build zip` or `kit` itself, nor `pack` or `voice` (nor `check` when a part has its own zip).
- Troubleshoot: add `--verbose`, or `--log sf-mod-build-log.txt`, to any command.
- Console voice (0.8.0): with `"xbox": true` and a `voice` section, `sf-mod-build build` (or `voice`) also makes the
  Xbox and PS5 copies of every voice `.wem` (WEM Opus, with the person's own Wwise, one run for both) in
  `<voice.out>\data-xbox` and `data-ps`, and pack puts them in `Main_xbox` and `Main_ps` (and a `Textures_ps` copy).
  A `.wem` with no WAV (from `voice.reuse`, or in `assets.source` under `Sound\Voice\`) is decoded first with the
  person's own vgmstream (`--vgmstream <folder or exe>`, else `vgmstream-cli` on PATH; `doctor` lists it; never install
  it for them). A sound-effect `.wem` outside `Sound\Voice\` with `"xbox"` is an Error now. Example: made-up mod with
  `"xbox": true, "voice": { "source": "Voice" }`, then `sf-mod-build voice` and `sf-mod-build validate`: validate's `xbox:`
  line names the console archives and "console voice: yes (N file(s) in ...data-xbox)".
- Check that scripts compile without touching stage or dist: `sf-mod-build compile --check-only --out .check` (both
  options together or exit 2; `--out` is never emptied and may not be stage, dist, creations-out, `voice.out`, a script
  source, the builder or game folder; it stops at the first failing script; it takes no lock, so it can run beside a
  build). Example: exit 0 prints `RESULT: OK, 1 script(s) compile (check only: ...)`; a broken script is exit 1 with the compiler's message.
- Change the text in a zip that already passed its tests: `sf-mod-build repack <zip> --set <name in zip>=<file> --out
  <new zip>`. Only `.md` and `.txt` entries the zip already has, with UTF-8 text files; anything else is exit 2, and so is a zip with an
  archive that isn't whole. The new
  zip is read back and each entry is compared by SHA-256, and `<new zip>.files.sha256` is written. `verify` of the new zip
  against the old one lists the replaced entries as DIFFERS by design. Example: `sf-mod-build repack MyMod-0.1.0.zip --set
  README-MyMod.md=README.md --out MyMod-0.1.0-r2.zip` prints `RESULT: OK, 1 text entry replaced, 3 entries byte-identical`.
- Write the Creations description: `sf-mod-build description [--features FEATURES.md] [--out file]` makes the plain text for
  the Creation Kit's Description box from the FEATURES Markdown (headings in capitals, `- ` bullets, links as `text
  (address)`), with the `creations` section's `drop` headings and `dropSentences` left out. Over 10,000 characters (a
  line break counts as two) it prints `RESULT: TOO LONG`, exits 1 and writes nothing: cut text, don't ignore it. A drop that
  matches nothing is exit 2. Example: `sf-mod-build description --out creations-description.txt` prints the page fields (title,
  version, short description) and `wrote ... (<n> characters of 10,000, ...)`, then `RESULT: OK`.
- Change a mod's version: `sf-mod-build bump 0.1.1 [sfmod.json or its folder] [--write]`. It needs the places named once
  in `sfmod.json`: `"bump": { "number": [1000, 100, 1], "places": { "README.md": ["Version: {version}"] } }` (`number`
  only when a place uses `{number}`). Without `--write` it only lists what would change: show the person the `changed`
  and `left` lines, and add `--write` only when they agree. Don't edit a `left` line without asking; some are history.
  Example: `sf-mod-build bump 0.1.1` on a made-up mod prints four `changed` lines,
  `left     TESTPLAN.md:1: Install MyMod-0.1.0.zip first.` and `RESULT: OK, dry run: would change 4 lines in 3 files;
  1 line left. Run again with --write to change them`.
- Check a Nexus description: `sf-mod-build description --check page.bbcode.txt --format format.json [--live live.txt]`.
  The person writes the format file (README, "Check a Nexus description", lists its keys); `live.txt` is the page's text
  as they saved it. It writes nothing. Never change the text on Nexus yourself. Example: on a made-up description it
  prints `PROBLEM: line 5: a [ or ] that isn't a BBCode tag. ...` and ends `RESULT: PROBLEMS (1 PROBLEM(S);
  1 sentence(s) only in the file, 1 only in the live text)` (exit 1).
- Rename a mod's record-name prefix: `sf-mod-build rename [folder] --from DEMO_ --to BejDEMO_ [--namespace DEMO=BejDEMO]
  [--exceptions file] [--keep Name]... [--write]`. Without `--write` it only lists what would change: show the person
  the list, and add `--write` only when they agree. It keeps every name the project folder's `bej-exceptions.txt` lists (or `--exceptions`; in any letter case; a subfolder with its own list is left alone with a WARNING: rename that sub-project on its own) and every plugin's
  name, in its archive's name and a ModKey too (a WARNING), never changes Markdown, UTF-16 or non-UTF-8 text (one holding old names is a PROBLEM) or built
  files (`.esm`, `.esp`, `.esl`, `.pex`), renames a `.psc` file named with the prefix along with its script, stops
  with a PROBLEM (nothing written) when another file or folder is named with a name it would change, or a new name
  already exists in any letter case, and lists each `in code` line (the prefix alone, a name built in code; a name in
  a path; with `--namespace`, each `OLD/` or `OLD\` path, path ending in `OLD` and `"OLD"` whole string outside
  `sfmod.json`, such as a `.ppj` Folder or a builder's `Path.Combine(scripts, "OLD", ...)`, which are listed and left,
  since an asset folder named `OLD` doesn't move) to check by hand: change the ones that point into the script folder
  (`OLD:Script` names, the script folders and `sfmod.json` follow on their own). Then compile and build again. If a write fails partway, restore the project from git first. Example: on a made-up mod `BejDemo` it prints
  `changed Builder\Program.cs: 2 names`, `changed sfmod.json: 1 namespace reference` (its `namespaces` list),
  `folder Scripts\Source\DEMO -> Scripts\Source\BejDEMO` and
  `RESULT: OK, dry run: would rename 2 distinct names ...`. Exit 0 ok, 1 a problem (nothing written), 2 couldn't run.
- Catch moved persistent references: set `"check": { "movedRefs": true }` in `sfmod.json` (or `"spike"` or `"release"`).
  `check` and `build` then compare each zip with the older build of it in the zip's folder; this needs sf-mod-check
  0.31.0 or later (an older one stops the check with exit code 2). A zip with `spike` in its
  name is a spike (a move is a WARNING with a line for the test notes); any other zip is a release (a move fails
  it); the main zip decides for its parts, and a part's zip is compared with that part at the main zip's older
  version. No older build is a WARNING. Example: `BejMovedDemo-spike-0.1.1.zip` next to `BejMovedDemo-0.1.0.zip` prints
  `moved references: comparing ... (a spike: a move is a WARNING)` and `WARNING  1 persistent reference moved since
  BejMovedDemo-0.1.0.zip`. Default `false`: nothing changes.
- Move a .NET tool's folder (such as a mod's builder) to the next .NET version: `sf-mod-build retarget [folder]
  --from net9.0 --to net10.0 [--sdk 10.0.405] [--write]`. Ask the person for the SDK version; the command never looks
  it up. Without `--write` it only lists what would change: show the person the list, and add `--write` only when they
  agree. It takes a folder, not a project file, and moves every project in it and below.
  It edits TargetFramework and the SDK version in global.json. The SDK versions in workflows are listed,
  not changed: ask the person whether a workflow still needs the old .NET. Every `by hand` line is left for you: a lock
  file is remade with `dotnet restore <project> --force-evaluate`, never by hand, and each package is listed with its
  version, so ask the person which version to use. Example: on a made-up tool `MyTool` the dry run ends
  `RESULT: OK, dry run: would make 1 edit in 1 file; 4 places left by hand. ...`.
- Put together an upload: `sf-mod-build kit --site nexus|creations --tested <SHA-256 or checksum file> --out <new
  folder> [--zip <zip>] [--update <last upload's folder>]`, with a `kit` section in `sfmod.json` (README, "Put together
  an upload"). Ask the person for the hash of the zip they tested; never take it from the zip you are about to kit. A
  zip from `repack` needs the name of the zip it came from, and the SHA-256 `repack` printed. An archive that isn't
  whole, in the zip or in creations-out, stops it (exit 1): run `pack` again. Never upload for them.
  After they say they uploaded: `sf-mod-build kit --archive <kit folder> --to <new folder> --uploaded "<date and
  link>"`, which moves the kit. Example: on a made-up mod it ends `RESULT: OK, the nexus kit of MyMod-0.1.0.zip is in
  ...\upload\nexus (7 files). ...`. Exit 0 made or filed, 1 a problem (nothing made or moved; or `RESULT: FILED`, when
  only the old kit folder is left to delete), 2 couldn't run.
- Copy a mod's shared files to the folder the person publishes: `sf-mod-build public-copy --to <folder> [--write]`, with
  a `publicCopy` section (`files`, `leaveOut`, `own`, `ignored`, `words`). Without `--write` it only lists: show the
  person the list, and add `--write` only when they agree. It never deletes, commits or publishes; when it names a file
  that isn't shared, ask before you delete it. Don't take a word off the person's words file to get past a PROBLEM.
  Example: `PROBLEM  Scripts/Source/MYM/MyQuestScript.psc:2 has "SecretProject" (publicCopy.words). ...` and `RESULT:
  NOT COPIED (1 problem; nothing written). ...` (exit 1).
- Make store pictures: `sf-mod-build art [--write]`, with an `art` section (README, "Store pictures"; `art --help` lists
  the sizes). Use the person's own snapshots and font files. Without `--write` it makes and checks the pictures and
  writes nothing; `--write` replaces a picture of the same name. Look at each picture, or ask the person to, before it
  is uploaded. Example: `new      nexus/banner.png  1300x372 from store/shots/ship.png; title x 789 to 1191, y 75 to
  204`.
- Help: `sf-mod-build --help`, `sf-mod-build <command> --help`, `sf-mod-build --version`.

## 6. Inputs

- `sfmod.json` (fields in the README, "The project file"). Paths in it are relative to its folder.
- Papyrus sources under `scripts.source` (default `Scripts\Source\<Namespace>\*.psc`). They compile with
  `-optimize` unless `scripts.optimize` is `false` (a part's scripts follow that value unless they set their own).
- The builder, exactly one of:
  - `builder.project`, a .NET project run as `dotnet run -c Release --project <builder> -- <builder.args>`;
  - `builder.command`, a list (program first) run as `<program> <its arguments> <builder.args>` in the sfmod.json
    folder, without a shell; a program with a slash is relative to sfmod.json, a bare name is found on PATH;
  - `builder.prebuilt`, a ready plugin file copied into dist under the `plugin` name (no `args`; `plugin` then needs
    neither the game nor .NET).

  `{data} {dist} {scripts} {stage} {version}` are filled in as full paths (in `builder.args` and in the command's
  arguments). `builder.command` runs whatever it names: before building a mod the person didn't write, run
  `sf-mod-build validate` and show them its `runs:` lines, which list the builder and each step the build would run,
  and its `check:` line, which names the checker program (`check.checker` runs too) and its extra options.
  A mod's own `.git` folder is trusted input too: `zip` runs git in the mod folder for the zip time (with signature checks
  and the file-system monitor turned off), so git reads the config of the repository that holds the mod folder,
  which can be one in a folder above it.
  The loader refuses a control or invisible format character (tab, carriage return, escape, text-direction mark)
  in `builder.command`, `builder.args` and `steps`. It doesn't refuse them in `check.checker` or `check.args`: the
  `check:` line shows them as escapes such as `\r` instead (a tab there is printed as it is), so the lines show what runs.
- Optional `steps.afterPlugin` and `steps.afterPack`: lists of commands (each a list like `builder.command`) run in
  order at the end of `plugin` and at the end of `pack` (so also in `build`), in the sfmod.json folder, without a
  shell. Placeholders: the builder's plus `{name}` and `{plugin}` (without extension). A missing program stops the
  step before any work with exit 2; a command that exits non-zero stops it with exit 1 and a RESULT line naming it,
  such as `RESULT: FAILED at steps.afterPack[1] (python.exe exited with code 3)`. A failed builder or Archive2 run
  skips the steps. A `plugin` or `pack` step that ended this way has not ended OK (see Common tasks). These run whatever they name too, and validate shows each one as a `runs:` line.
- Loose files under `assets.source` (and Xbox textures under `assets.xboxTextures`), when the project has them.
- Optional top-level `archives`: a list of `{ "suffix", "source" or "file", "compression": "default" | "none",
  "format": "general" | "dds" }`. A `source` folder must be inside the mod's folder and apart from dist, stage and
  creations-out, and apart from `assets.source`, `assets.xboxTextures` and the other entries' sources (neither may
  hold the other); validate doesn't look inside it (a `steps.afterPlugin` command may fill it), and pack stops with
  exit 2 before Archive2 runs when it is missing, empty, holds a file at its top, a link, a dot file or folder, `Thumbs.db`,
  `desktop.ini`, or a `.psc`, plugin, archive or zip. A `file` is a ready `.ba2` that must exist (it may be outside the mod; it is only read);
  `compression` and `format` are refused with it. pack stops with exit 2 at a `file` that isn't whole. The suffix may be `Main` or `Textures` only when pack doesn't make
  that archive itself. Refused with `"xbox": true`, and a name can't also be in `zip.archives`.
- Optional `parts`: a list of `{ "plugin", "scripts", "zipPart", "files", "assets" }`, the other plugins the builder
  writes into dist. `files` is written like `zip.files`, for the part's zip (`{plugin}` is the part's name; a name in
  two zips is a WARNING). `assets` is `{ "source", "compression": "default" | "none" }`, the part's own loose files, in
  a folder apart from every other packed one. `scripts` is optional and written like the top-level one; its `source` defaults to the top-level source folders.
  `zipPart` (optional, letters and digits only) names the part's zip; the default is the part plugin's name
  without the extension, with the mod's `name` taken off the front and only letters and digits kept. validate
  refuses a part plugin whose name without the extension is the main plugin's or another part's, a name that
  breaks the plugin-name rules, a script in two places (the top level and a part, or two parts), `parts` with
  `builder.prebuilt`, a `.wem` in a part's assets with `"xbox": true`, and (with `zip.split` on) two zips with one name
  and a `zip.archives` name that starts with no plugin's name.
- Optional `zip.split` (default `true`): with `parts`, one zip per plugin; `false` keeps one zip for all of them.
- Optional `bump` (for `bump`): `{ "number", "places" }`. `places` maps a file to a list of texts in it, each with
  `{version}` or `{number}` where the version stands; each must be there exactly once. `number` says what each part of
  the version counts.
- Optional `check.movedRefs` (`false` default, `true`, `"spike"` or `"release"`): see Common tasks, moved references.
- Optional `creations` (for `description`): `{ "features", "drop", "dropSentences" }`. `features` is the FEATURES Markdown
  (default `FEATURES-<name>.md`, else `FEATURES.md`); `drop` lists `##` or `###` headings to leave out with their
  content (whole heading, letter case aside); `dropSentences` lists whole sentences to leave out, each present exactly
  once (from a sentence's start through its `.`, `!` or `?`, or to a line end; a whole list item with its marker, `- ` or `1. `). A drop that matches nothing, or a
  sentence given only in part, is exit 2. Without `--out` the text goes to stdout in UTF-8.
- Optional `voice`: `{ "source", "faces", "out", "wwiseProject", "conversion", "reuse", "replace", "spoken" }`. `source` (required unless the section only reuses) is the WAV
  folder (only read; refused when it is, holds or is inside dist, stage, `creationsOut`, `voice.out`, `assets.source`,
  `assets.xboxTextures` or an `archives` source, and it must
  keep the WAVs: a line whose WAV is gone loses its made files at the next run); `faces` maps a voice type EditorID to `"female"`, `"male"` or `"none"` (default: the voice
  type's sex from voice-lines; unknown sex gets no lip files and a WARNING); `spoken` maps `<voice type>/<FILENAME>`
  (`<master>/<voice type>/<FILENAME>` for a replaced line) to the words the recording says, which LipGenerator gets
  instead of the subtitle (an entry that matches no line with a WAV gets a WARNING and isn't used); `out` (default `.build/voice`) must be
  inside the mod's folder and apart from dist, stage, creations-out and every packed folder; `wwiseProject` is the
  person's own `.wproj` (default: a copy of the Creation Kit's `Tools\wwise\Starfield` in `<out>\wwise`);
  `conversion` defaults to `"Voice Conversion"`. With `"xbox": true` it also makes the console copies (see section 5).
- Optional `kit` (for `kit`): `{ "nexus", "creations" }`, each `{ "texts", "fields", "pictures" }`. A text's file name
  can't hold `{version}`.
- Optional `publicCopy` (for `public-copy`): `{ "files", "leaveOut", "own", "ignored", "words" }`; `files` is required.
- Optional `art` (for `art`): `{ "font", "textFont", "out", "accent", "tag", "pictures" }`; each picture is `{ "size",
  "file", "source", "crop", "cover", "title", "caption" }`. `out` (default `store/pictures`) must be inside the mod's folder.
- The game folder (found by itself, or `--game`).
- For `doctor`'s setup checks only: `StarfieldCustom.ini` in `Documents\My Games\Starfield` (or `--my-games`),
  `CreationKitCustom.ini` in the game folder, and `Data\Scripts\Source` (read, never written).

## 7. Outputs

- `<stage>\Scripts\<Namespace>\*.pex` (default `.build\stage`), emptied and refilled by `compile`.
- `<dist>\<Plugin>.esm` and `<dist>\<Plugin> - Main.ba2` (default `dist`). Before the builder runs, `plugin` deletes
  only what earlier builds made in dist: the names in `<dist>\.sf-mod-build-made` (what the builder, sf-mod-build
  and the steps wrote last time; it never goes in the zip), plugins and `.ba2` files. Zips stay, and so does a `zip.folder` inside dist. `creationsOut` may not be dist or inside it, and `zip.folder` may not be stage or inside it, nor in a plugin's own folder in creations-out: `validate` refuses these (exit 2). Anything else
  there (a folder or file the person keeps in dist) stops `plugin` with exit 2, naming each one, and nothing is
  deleted: ask the person to move it out of dist. After an update from 0.3.0 or earlier the first build may name
  the builder's own extra files this way once; they can be deleted.
- With a voice section: `<voice.out>\lines.tsv` (the voice-lines list), `<voice.out>\cache.json` (what was made from
  which WAV and text), with `"xbox"` `<voice.out>\console-made.json` (the PC `.wem` each console copy was made
  for; pack refuses a console copy made for another one), `<voice.out>\wwise\` (the project copy), `<voice.out>\work\` (emptied on each run that makes
  lines) and `<voice.out>\data\Sound\Voice\<Plugin>\<voice type>\<FILENAME>.wem` and `.ffxanim`, which pack puts in
  `<dist>\<Plugin> - Main.ba2` (uncompressed). The voice step deletes a file in `<voice.out>\data` when no current
  line with a WAV has it.
- With loose textures: `<dist>\<Plugin> - Textures.ba2`. A mod with loose files but no scripts may have no Main
  archive. pack copies the loose files into `<stage>\pack\` first.
- With `parts`: each part plugin in dist (written by the builder; `plugin` exits 1 when one is missing), and for a
  part with scripts `<stage>\parts\<Part>\Scripts\<Namespace>\*.pex`; for a part with scripts or loose files
  `<dist>\<Part> - Main.ba2`, and with `.dds` files `<dist>\<Part> - Textures.ba2`, where `<Part>` is the part
  plugin's name without the extension. zip stops with exit 2 when one is missing.
- With an `archives` list: `<dist>\<Plugin> - <suffix>.ba2` for each entry (packed from its `source`, or copied from
  its `file`). zip ships them, and stops with exit 2, naming the archive, when one isn't in dist.
- With `"xbox": true`: `creations-out\` with dist's files plus `<Plugin> - Main_xbox.ba2` and `<Plugin> - Main_ps.ba2` (with
  voice, these hold the console voice files; without, they are copies of the PC Main) and, when there are textures,
  `<Plugin> - Textures_xbox.ba2` and `<Plugin> - Textures_ps.ba2`. When a part has scripts or loose files, there is
  instead one such set per plugin, in `creations-out\<plugin name without extension>`.
- The zip, `<name>-<version>.zip` by default, in the sfmod.json folder (or `zip.folder`); its sha256 is printed.
  With `parts` (and `zip.split` not `false`) there is one zip per plugin: the main zip holds the main plugin, its
  archives and every other file (README, LICENSE, the other top-level files in dist); each part's zip,
  `<name>-<Part>-<version>.zip`, holds the part plugin, its archives, its `files` and a renamed copy of each
  LICENSE or COPYING file (`LICENSE-MyMod-Extra.txt`). A `zip.archives` entry goes in the zip of the plugin whose
  name starts it. zip stops with exit 2 (nothing written) when a plugin in dist is neither `plugin` nor a part
  (also without parts), when a `zip.archives` name starts with no plugin's name, or when two zips or two files in
  one zip would get the same name; the fix is in its RESULT line. It never deletes an old zip, and prints a `note:`
  line naming the zip of a part that was removed. `check` checks each zip, giving a part's zip `--masters-dir <dist>`.
  A `.ba2` in dist that the build doesn't make stops zip (and pack with `"xbox": true`) with exit 2 and a RESULT
  line naming it (pack without xbox only prints a `WARNING` line naming it and exits 0). Ask the person which
  case it is: an old or stray archive is deleted from dist (sf-mod-build ships only the archives it builds and the
  ones `zip.archives` lists); an archive the mod's own builder writes on purpose gets its file name listed in `zip.archives` in sfmod.json (for example `"archives": ["MyMod - Extra.ba2"]`);
  `zip` then ships it, and stops with exit 2, naming it, if it isn't in dist. `zip.archives` can't be used with
  `"xbox": true` (validate reports a PROBLEM, since pack can't make Xbox copies of them). A `.ba2` that isn't whole (a
  `pack` that was stopped can leave a cut-short one) stops zip with exit 2, naming it: run pack again. One made
  with Archive2's `-nostrings` (no file names) can't be checked, and is taken by `zip` and `kit`. `zip.files` takes no archives, and
  validate reports a `.ba2` there as a PROBLEM. pack deletes the mod's own old
  archives from dist when the mod no longer needs them (and from creations-out when xbox is on and there is nothing
  to pack; the other files there stay as the last build left them).
- With `kit`: a new folder (`--out`) with the zip or its files, texts, fields, `images\`, `update.txt` (with
  `--update`) and `MANIFEST.txt`; with `--archive`, that folder moved to `--to`.
- With `public-copy --write`: the shared files in the folder given with `--to`.
- With `art --write`: pictures in `<art.out>\nexus` and `<art.out>\creations`.
- While a step hasn't ended OK: `<stage>\compile-unfinished.txt` (compile), `<voice.out>\voice-unfinished.txt` (voice)
  and `dist-unfinished.txt` beside the dist folder (plugin and pack). They never go in a zip.
- A cache of the game's script sources in `%LOCALAPPDATA%\sf-mod-build\vanilla\<sha256>\`.
- Each command ends with one `RESULT:` line on stdout.

## 8. Exit codes

- 0: OK (warnings allowed).
- 1: the build or the check failed (compiler errors, builder failure, a `steps` command that exited non-zero, an archive from Archive2 that isn't whole, checker found problems).
- 2: bad input or setup (wrong option, broken sfmod.json, missing tool, `-release` asked for, unsafe folder, an archive in dist the build doesn't make, a file or folder in dist or creations-out that no earlier build made, a `--masters-dir` that isn't a folder, a step before that didn't end OK, a ready archive or an archive in `repack`'s input that isn't whole).

## 9. The log

- `--verbose`: log lines starting `log: ` on stderr.
- `--log <file>`: the same lines with times in that file (it refuses names ending in .esm, .esp, .esl, .ba2, .zip,
  .psc, .pex, .json, .cs, .csproj, .fsproj, .vbproj, .props, .targets, .yml or .yaml).
- On an unexpected error the tool prints `RESULT: CANNOT RUN (...)` and the log has the full error.

## 10. Limits

- Never compiles with `-release` and has no option for it (it strips every `Debug.Trace`).
- Never builds, packs or deletes in the game folder: it refuses dist or creations-out folders inside it and, in pack, a dist or
  creations-out folder that is a link or junction (in plugin, any dist that is a link or junction), and never
  empties a folder that is or holds the mod folder, a source folder, the builder or a drive root. The voice step refuses
  a link or junction on `voice.out`, on its data folder or anywhere inside it, and a `voice.out` inside the game's folder, with
  `RESULT: CANNOT MAKE VOICE` and exit 2.
- Never deletes a file it didn't make (since 0.4.1). In dist (plugin) and creations-out (pack with `"xbox": true`)
  it deletes only the names in that folder's `.sf-mod-build-made` list, the mod's own plugins and archives (the
  names sfmod.json gives: the plugin, each part, the archives pack makes, the `archives` list and `zip.archives`),
  half-written zips in dist, and in creations-out the files it is about to copy there from dist. Zips in dist, zips in creations-out
  when `zip.folder` is creations-out, and the `zip.folder` when it is inside either folder always stay. Anything else
  there (a user's file or folder, a backup plugin such as `MyMod-backup.esm`) stops the step with exit 2, naming
  each entry, before anything is deleted. Ask the person to move it out; don't delete it for them.
- A link inside `voice.out\data` or on the voice cache is refused (never removed); `validate` quotes arguments on its `runs:` and
  `check:` lines as the build does, and the loader refuses invisible characters in `builder` and `steps` commands.
- Never uploads anything, never changes the game's files, never edits the person's load order or mod manager.
- `kit` doesn't check picture sizes, text lengths or placeholder text. `public-copy` doesn't know game files. `art` runs
  on 64-bit Windows and Linux (x64) only, and needs the `libSkiaSharp` library that ships beside the program.
- Never packs an assets folder that is in the game's folder or holds it, the mod's own folder, dist, stage,
  creations-out, the builder or a script source folder; validate refuses those.
- doctor only reads the INI files and never writes them.
- Doesn't convert art: `.tif`, `.fbx` and `.wav` in `assets.source` are packed as they are (with a warning). Textures must already be
  `.dds` and sounds `.wem`; the Creation Kit's own tools make those. The one exception is new voice lines: the
  voice step converts the WAVs in `voice.source` with the person's own Wwise (never shipped or installed by
  sf-mod-build). A PC `.wem` is silent on Xbox and PlayStation 5, so with `"xbox": true` the voice step makes console copies (section 5).
- `bump` changes only `sfmod.json`'s version and the places its `bump` section names; other lines are only listed.
- `description --check` never fetches a page and doesn't read a saved `.htm` page; save the text.
- `retarget` edits only what section 5 says. It lists package versions but never changes one.
  It never restores, builds or runs anything.
- Ships no game files; uses the Creation Kit's own tools from the person's game folder.
- `compile` and `pack` need Windows (the Creation Kit's tools are Windows programs). A `pack` with only ready
  archives to copy (`archives` entries with `file`, and no scripts or loose files) needs neither Archive2 nor the game.
- Tested on PC (Steam) and Xbox. PS5 is not tested.
- A fresh compile gives `.pex` files with a new compile time, so BA2 and zip bytes change between compiles; compare
  plugins by bytes and scripts by meaning.
- Don't hand-edit files in dist, stage or creations-out: the next build empties stage and deletes the files
  earlier builds made in dist and creations-out.
- Archives the builder writes itself into dist ship only when their file names are listed in `zip.archives` (since
  0.3.0); they can't be used with `"xbox": true`. Otherwise put their files in the assets folder, so pack builds
  them into the mod's own archives, or use the `archives` list (since 0.4.0) for a folder pack should pack as its
  own archive or a ready archive to copy; that can't be used with `"xbox": true` either.
- Known limits (0.8.0): `repack` recompresses copied entries (another tool's zip may get other compressed bytes); hard links
  under `voice.out\data` aren't seen; `compile --check-only` stops at the first failing script. (0.9.0: `description`
  reads 4-space code as code and lazy list lines as part of their item, and without `--out` its PROBLEM and RESULT
  lines go to stderr, so stdout holds the description only. `rename` skips a text file over 16 MB or one it can't
  read, which keeps any old names in it; `--namespace` doesn't move a compiled-scripts folder with `.pex` files only in
  sub-namespace folders (delete it and compile again); a case-only prefix change stops at each script file on Windows; `--namespace` renames every namespace path in
  `sfmod.json`, one that isn't a script folder too, and its `namespaces` entries in the namespace's own case only.
  A saved rename report or `--log` file in the project is skipped, so it doesn't stop the `--write` run.)
- With `"xbox": true`, pack fills creations-out before `steps.afterPack` runs, so a file an afterPack command
  adds to dist or changes there reaches the zip but not creations-out. A command whose output must ship on both
  goes in `steps.afterPlugin`. A file an afterPack command writes into creations-out itself stops the next pack
  (it isn't on creations-out's made list).
