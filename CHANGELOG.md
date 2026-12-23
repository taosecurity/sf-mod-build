# Changelog

## 0.12.2 (not released yet)

**Who should act:** if you made a project with the starter template of sf-mod-build 0.10.0 to 0.12.1 and its builder calls BuildKit's `RecordCopy`, or makes an armor addon (ARMA) with bone modifiers (BMOD) of its own, change BuildKit's version in `Builder\<your mod>.Builder.csproj` from `[0.9.1]` to `[0.10.2]`:

`<PackageReference Include="Taosecurity.Starfield.BuildKit" Version="[0.10.2]" />`

Do the same if you set the version to 0.9.0, 0.10.0 or 0.10.1 yourself and the builder calls `RecordCopy`: they can write wrong links too. For the armor addon, do it with any BuildKit version before 0.10.0, so also in a starter of an older sf-mod-build.

**If your builder copies a quest**, also check its dialogue branches (DLBR). BuildKit 0.9.0 and 0.9.1 copied all of a quest's branches along with it. Since 0.10.0 `RecordCopy.Override` copies only the branches you list, and no message names the others. Add a line for each branch your plugin needs, with the quest as its `Parent`:

`new CopyRecord(branchKey, "DLBR", "BranchEditorID") { Parent = questKey },`

Then run `sf-mod-build build`, commit the changed `Builder\packages.lock.json`, and ship the new build. Updating sf-mod-build alone doesn't change a project you already have.

**Update the starter template too.** `dotnet tool update` doesn't touch it, and with the old one `dotnet new sfmod` goes on making projects with BuildKit 0.9.1. Unzip `sf-mod-build-template-0.12.2.zip` into the folder you installed the template from and replace the files there.

### Example

A made-up builder copies an enchantment of `Base.esm` as `Donor.esm` changed it. Its base enchantment is another record of `Base.esm`. `Donor.esm` lists two other masters before `Base.esm`, and the new plugin lists only `Base.esm`. With BuildKit 0.9.1 the link in the new plugin was `02000804`, a master number past the end of that list. With 0.10.2 it is `00000804`, the record in `Base.esm`.

### Changes

- The `sfmod` template's builder pins `Taosecurity.Starfield.BuildKit` `[0.10.2]` (was 0.9.1); `Mutagen.Bethesda.Starfield` stays `[0.55.0]`. BuildKit 0.9.1 can write wrong links into copied records with no message, when your plugin lists a master at another place than the plugin you copy from does. It can also leave an armor addon pointing at the wrong bone modifier when `IdLock.Apply` gives your own bone modifiers their locked FormIDs back, for example after you added another one above them in the builder. `build` ended `RESULT: OK`, and sf-mod-check 0.36.0 doesn't report such links. The starter itself copies no records, and its plugin is the same byte for byte with both versions.
- BuildKit 0.10.2 may stop a build that 0.9.1 finished. [BuildKit's changelog](https://github.com/taosecurity/BuildKit/blob/main/CHANGELOG.md) says when.

## 0.12.1 (2026-12-22)

Fixes only. Most are one kind of fault: a step failed or was stopped, you ran the next step by itself, and it took what the failed step had left and ended `RESULT: OK`. `build` always stopped at the failed step.

**Who should act:** if you ran `pack` or `zip` by itself after a step had failed or been stopped, run `sf-mod-build build` and compare the result with what you shipped. A `voice` run that failed under 0.12.0 or earlier left no mark that 0.12.1 can see, so after such a run, run `voice` again once before `pack`.

### Example

On a made-up mod whose builder writes `MyMod.esm` and then exits 1, `sf-mod-build plugin` ends `RESULT: FAILED, the builder left MyMod.esm there but didn't end OK, so pack and zip refuse it. Fix: ...`, and `sf-mod-build zip` run next ends `RESULT: CANNOT ZIP (the last plugin step didn't end OK, so the files in C:\Mods\MyMod\dist may be wrong or incomplete; it left C:\Mods\MyMod\dist-unfinished.txt. Fix: run sf-mod-build plugin until it ends OK, then the steps after it again (sf-mod-build build runs them all)).` 0.12.0 wrote the zip.

### Fixes

The versions named are the released ones that were run and showed the fault. Older ones weren't run.

- **`pack` could pack a recording from a failed `voice` run**, also after you had put the good WAV back. `pack` now refuses until `voice` ends OK. 0.6.0 to 0.12.0.
- **`pack` could leave a voice line out, or pack its old take**, when Wwise couldn't convert the new WAV and `voice` had ended FAILED, or when `voice` was stopped while Wwise worked. `pack` refuses that too. 0.6.0 to 0.12.0 (the old take was run on 0.10.0 to 0.12.0 only).
- **`pack` could pack a line's old take when `voice` had ended `CANNOT MAKE VOICE`** because another program had a file open: one in the `work` or `wwise` folder of `voice.out`, the list `lines.tsv` there, or a WAV of yours. The same when sf-mod-check couldn't list the lines, such as when you forgot `--masters-dir`, and when a new line or recording was waiting and `voice` couldn't find Wwise or the Creation Kit's Wwise project (a mistyped `--wwise`, say). `pack` and `zip` run next ended OK, because `voice` had left no mark. It now writes its mark before it changes anything, and `pack` refuses until `voice` ends OK. 0.6.0 to 0.12.0. If the last `voice` run of a mod ended that way and you then ran `pack` by itself, build the mod again.
- **`zip` could end OK with no voice in it** in a mod with voice lines and nothing else to pack, when Wwise made nothing in the first `voice` run. The zip then held the plugin alone, and `kit` took it. `zip` now refuses until `voice` and `pack` have ended OK. 0.6.0 to 0.12.0.
- **`pack` could leave scripts out.** After a `compile` that failed or was stopped, it packed the scripts that had compiled, and `zip` ended OK. It also ended OK when a script had been added to the project after the last `compile`. `pack` now names each script that has no compiled file. 0.4.0 to 0.12.0.
- **`pack` could pack a `.pex` cut short** when `compile` and the compiler were stopped while it wrote. 0.4.0 to 0.12.0.
- **`pack` could pack an old `.pex`** that `compile` couldn't delete because another program had it open. `compile` ended `CANNOT COMPILE`, but `pack` run next ended OK. It now refuses until `compile` ends OK. 0.4.0 to 0.12.0. The same after a `compile` that was stopped while it still emptied the stage folder (run on 0.12.0 only), and after one that couldn't unpack the game's script sources (it couldn't write to its cache folder, say; 0.4.0 to 0.12.0).
- **`pack` and `zip` took the plugin a failed `plugin` step left** (a builder that fails its own check after writing, a `steps.afterPlugin` command that fails half way, a stopped run). They now refuse until `plugin` ends OK, and so does `kit`. 0.4.0 to 0.12.0.
- **`voice` made lip files from that rejected plugin.** It now refuses too. 0.6.0 to 0.12.0.
- **`check` could judge a part's zip by that rejected plugin**, because it finds the part's master in dist, and end OK. In a mod with a zip for a part it now refuses until `plugin` ends OK. The same after a `steps.afterPack` command that failed while it changed the plugin. 0.5.0 to 0.12.0.
- **`zip` took what a failed or stopped `pack` or `steps.afterPack` command had left half done.** `zip` and `kit` now refuse until `pack` ends OK, or `plugin` has made dist again. 0.4.0 to 0.12.0. Once an `afterPack` command had started, `voice`, `pack` and `check` (in a mod with a zip for a part) refuse too, until you run `build`, because only a new dist is sure to hold nothing of the failed command.
- **`pack` could end OK with an archive that isn't whole.** A ready archive (`archives` with `file`) is now tested before anything changes (exit 2). An archive Archive2 makes is tested too (exit 1); the real Archive2 was never seen to report success with a bad one (five ways tried), so that part is a safeguard. 0.4.0 to 0.12.0.
- **`repack` copied a cut-short archive** from the input zip into the new one. It now refuses and writes nothing. 0.8.0 to 0.12.0.
- **`description --check` could miss a forbidden text** that holds an allowed name. Such a format file is now refused (exit 2). 0.11.0 and 0.12.0.
- **`pack` could replace your file in creations-out** when `zip.folder` was in a plugin's own Creations folder (a mod with parts and `"xbox": true`). Such a `zip.folder` is now refused (exit 2). 0.11.0 and 0.12.0.
- `publicCopy.files` could name a file in git's own folder, which `public-copy` then copied to the public folder. It is now refused (exit 2).
- `pack` now warns when the main mod's assets hold an old loose copy of a part's script. 0.4.0 to 0.12.0 said nothing.
- `bump` now lists an old version left in any file it edits, such as the next line of a workflow, and shows a long changed line where it changed. 0.11.0 and 0.12.0.
- `zip` now warns when a file in dist has the name of a part's file, so both zips would hold that name. 0.11.0 and 0.12.0.
- `voice` now names a voice file in `voice.out` that another program has open, and says to close it. It ended with a general `CANNOT RUN` line before. 0.12.0.
- `zip` now names the right list when two files have one name, and two `voice` warnings name the master and its line list.

### Changes

- After a failed or stopped `compile` or `voice`, `zip` and `kit` run by themselves still take the archives of the last `pack` that ended OK, as before. They now print a WARNING that names the failed step and says so. The `RESULT` line and the exit code stay the same. They print it too after a `pack` that stopped while it copied files to its staging folder, such as when another program had a file there open. After a `pack` that was refused before that (a script has no compiled file, say), they print none.
- When a mod has nothing left to pack and `pack` can't delete an old console archive in creations-out, `zip` and `kit` now refuse until `pack` ends OK.
- A `description --check` format file or a `zip.folder` that 0.12.0 took can now be refused (see above).
- A `steps.afterPlugin` or `steps.afterPack` command that itself runs `sf-mod-build zip`, `kit`, `pack` or `voice` is now refused, because its step hasn't ended yet. So is one that runs `check` in a mod with a zip for a part.
- After a `steps.afterPack` command failed, run `build` again, not `pack`.
- In a project made before 0.12.1, add `dist-unfinished.txt` (your dist folder's name, then `-unfinished.txt`) to `.gitignore`. It is there only after a step failed or was stopped.
- `pack` exits 2 for a script added after the last `compile`: run `compile` again.

## 0.12.0 (2026-12-22)

### What's new

- **`sf-mod-build kit`** puts everything one upload to Nexus Mods or Creations needs in a new folder: the zip you tested (for Creations, the plugin and archives out of it), your store texts, page fields and pictures, and a `MANIFEST.txt` with the SHA-256 of each file. A zip that isn't the tested one stops it. With `--update` it shows what changes on the page, old and new. After you upload, `kit --archive` files the folder away. It uploads nothing.
- **`sf-mod-build public-copy`** copies the files your mod shares from its private project to the folder you publish, as `sfmod.json`'s new `publicCopy` section lists them. A file there that the section doesn't name, or a private word from your list in a shared file, stops it. A dry run unless `--write`. It deletes nothing and runs no git.
- **`sf-mod-build art`** makes your store pictures from your own snapshots at each site's size, with a title or a caption, and stops on a title or caption outside the area the site keeps visible. A dry run unless `--write`. It runs on 64-bit Windows and Linux (x64).
- The Windows zip now holds `libSkiaSharp.dll` (the drawing library `art` uses) beside `sf-mod-build.exe`: keep them together. Its license and notices are beside it.

### Example

On a made-up mod, `sf-mod-build art --write` prints `new      nexus/banner.png  1300x372 from store/shots/ship.png; title x 789 to 1191, y 75 to 204`. `sf-mod-build kit --site nexus --tested <SHA-256> --out upload/nexus` ends `RESULT: OK, the nexus kit of MyMod-0.1.0.zip is in ...\upload\nexus (7 files). Next: upload it yourself, then file it with sf-mod-build kit --archive`. `sf-mod-build public-copy --to ..\public` with a private word in a shared script prints `PROBLEM  Scripts/Source/MYM/MyQuestScript.psc:2 has "SecretProject" (publicCopy.words). ...` and `RESULT: NOT COPIED (1 problem; nothing written). ...`. README has each command's section.

### Fixes

- **`voice` could keep a recording you had taken back out.** When a run failed after Wwise had converted a new WAV (at the lip files, for example) and you then put the old WAV back, the next run called the line unchanged and left the rejected recording in the build. The same happened to a lip file made from `voice.spoken` words you then removed, to a WAV put back over a `voice.reuse` copy, and to the Xbox and PlayStation copies when the run failed while it put them in place. Now a failed run's lines are always made again. 0.10.0 and 0.11.0 have this bug (0.9.0 has the same kind of code and wasn't tested). If you stay on one of them, delete `.build\voice` after a failed `voice` run. If you undid a change after a failed run and have built since, delete `.build\voice` and build again. If your last `voice` run before upgrading failed, delete `.build\voice` once.
- **`zip` could pack a cut-short archive and say `RESULT: OK`.** When `pack` was stopped while Archive2 was writing (Ctrl+C, a closed window), or Archive2 failed or ran past its time limit, the archive it had begun stayed in dist or creations-out. A later `zip` run by itself packed the one in dist, and `kit` took the ones in creations-out. `zip` now refuses an archive that isn't whole and names it, and so does the new `kit`, for the Xbox and PlayStation archives too. (An archive made without a list of file names, with Archive2's `-nostrings`, can't be checked, and is taken as before. `pack` never makes one.) `pack` also deletes what a failed Archive2 run leaves. 0.4.0 to 0.11.0 have this bug. If your last `pack` failed or was stopped, run `pack` again.
- `retarget --help` said everything else that names the old version is listed. A condition that uses the short form, such as `StartsWith('net9')`, is not; the help now says so, as the README's Known limits already did.

## 0.11.0 (2026-12-22)

### What's new

- **`sf-mod-build bump <new version>`** changes a mod's version in `sfmod.json` and in every place its new `bump` section names (a file and a piece of its text with `{version}` or `{number}`), and lists every other line that names the old version. A place that doesn't hold the old version stops it before anything is written. A dry run unless `--write`.
- **A part's zip can carry its own files.** A `parts` entry takes `files` (like `zip.files`, for its README for example) and `assets` (loose files of its own, packed into `<part> - Main.ba2` and `<part> - Textures.ba2`, with `"compression": "none"` when wanted).
- **Console archives for parts.** A part with scripts or loose files now works with `"xbox": true`; it was refused before.
- **`sf-mod-build description --check <file> --format <format file>`** checks a Nexus Mods description against a house format you write (fixed lines, stray brackets, forbidden text) and for nested lists, and with `--live <saved text>` lists the sentences that only one of the two has. It writes nothing.

### Example

`sf-mod-build bump 0.1.1` on a made-up mod prints lines such as `changed  README.md:3: Version: 0.1.1` and `left     TESTPLAN.md:1: Install MyMod-0.1.0.zip first.`, and ends `RESULT: OK, dry run: would change 4 lines in 3 files; 1 line left. Run again with --write to change them`. A part written as `{ "plugin": "MyMod-Extra.esm", "assets": { "source": "Assets-Extra" }, "files": { "Docs/README-Extra.md": "README-{plugin}.md" } }` gets its loose files in `MyMod-Extra - Main.ba2` and `README-MyMod-Extra.md` in its zip; with `"xbox": true`, `pack` ends `... and a Creations set for each plugin made in ...\creations-out, in the folders MyMod, MyMod-Extra, MyMod-Patch`. `sf-mod-build description --check page.bbcode.txt --format format.json --live live.txt` prints `PROBLEM: line 5: a [ or ] that isn't a BBCode tag. Fix: use other marks, or name the bracketed word in "allowed"` and ends `RESULT: PROBLEMS (1 PROBLEM(S); 1 sentence(s) only in the file, 1 only in the live text)`. README has the full output of each.

### Changes

- With `"xbox": true`, once a part has scripts or loose files, each plugin's Creations set is in its own folder, `creations-out\<plugin>`, the main plugin's included. Without such a part, creations-out is laid out as before.

## 0.10.0 (2026-12-22)

### What's new

- **`sf-mod-build retarget`** moves a .NET tool's folder from one .NET version to the next (`--from net9.0 --to net10.0`). It edits TargetFramework and the SDK version in global.json (`--sdk`), and lists every other place it finds that names the old version (workflows too), and each package, with its line. A dry run unless `--write`.
- **`voice.spoken`** in `sfmod.json` gives the words a recording says for a line whose subtitle differs (a subtitle with "18,000 credits", a voice that says "eighteen thousand credits"), keyed `<voice type>/<FILENAME>`. Only LipGenerator gets them; the subtitle and the plugin don't change. An entry that matches no line with a WAV gets a WARNING, and lines with no entry are not remade after the update.

### Example

`sf-mod-build retarget . --from net9.0 --to net10.0 --sdk 10.0.405` on a made-up tool prints `changed  MyTool.csproj: TargetFramework`, lists what is left by hand (such as `by hand  .github\workflows\ci.yml:9: dotnet-version: 9.0.x`), and ends `RESULT: OK, dry run: would make 1 edit in 1 file; 4 places left by hand. Run again with --write to make the edits`. In `sfmod.json`, `"voice": { "source": "Voice", "spoken": { "npcfmyvoice/0001A2B3": "Eighteen thousand credits." } }` makes that line's lip file from those words.

### Fixes

- `rename --write` no longer writes through a link that is already at its temporary file's name (`<file>.sfmb-rename.tmp`).
- A `rename` dry run redirected into the project folder no longer warns that its own report couldn't be read.
- `rename --help`: two sentences that ran together end with periods.
- Renaming the starter template's prefix no longer lists a name "made in code" for the starter's header comment.

### Changes

- The `sfmod` template's builder pins `Taosecurity.Starfield.BuildKit` `[0.9.1]` (was 0.8.1); `Mutagen.Bethesda.Starfield` stays `[0.55.0]`.
- Every CI and release job pins the .NET SDK to 10.0.405.
- `--log` also refuses names ending in `.fsproj`, `.vbproj`, `.props`, `.targets`, `.yml` and `.yaml`.

## 0.9.0 (2026-12-17)

### What's new

- **`sf-mod-build rename`** renames a mod's own record-name prefix (an EditorID prefix such as `DEMO_` to `BejDEMO_`) and, with `--namespace OLD=NEW`, its Papyrus script namespace (`OLD:Script` names, its script folders, sub-namespace folders included, and in `sfmod.json` the paths into them and its `namespaces` lists), in the builder's code, `.psc` scripts (a script named with the prefix gets its file renamed too), `ids.lock.json` keys (the FormIDs stay), lists, build scripts, project files (`.csproj`, `.ppj`) and `sfmod.json`. Names in `bej-exceptions.txt` (or `--exceptions <file>`) and each `--keep` stay, in any letter case (a subfolder with its own `bej-exceptions.txt` is left alone with a WARNING: rename that sub-project on its own), and so does a plugin's name, wherever it stands (its archive's name and a `ModKey` too), with a WARNING. Only scripts are moved, so another file or folder named with a name it would change stops it with a PROBLEM, as does a new name that already exists in any letter case. It is a dry run unless `--write`, never changes Markdown or built files, stops with a PROBLEM at a text file that holds old names but is UTF-16 or isn't UTF-8 (save it as UTF-8), warns at a namespace in another letter case, and lists each place where code builds a name from the prefix alone and each name in a path. Outside `sfmod.json`, every namespace path and the namespace as a whole string (a `.ppj` Folder, the starter builder's `Path.Combine(scriptDir, "OLD", ...)`) are listed and left for a hand edit, since an asset folder of that name isn't moved. The run's `--log` file and a dry run's report or log saved in the project are skipped, so they don't stop the `--write` run.
- **`check.movedRefs`** in `sfmod.json` (`false` default, `true`, `"spike"` or `"release"`): `check` and `build` find the older build of each zip in the zip's folder and compare them for moved persistent references with sf-mod-check 0.31.0 or later (the first with `release --moved-since`). With `true`, the zip's name says whether it is a spike (the word `spike`) or a release. A part's zip is compared with the same part at the version of the main zip's older build. A move in a spike is a WARNING with a line for the test notes, in a release it fails the check, and no older build is a WARNING. `validate`'s `check:` line says when the compare is on.

### Example

`sf-mod-build rename . --from DEMO_ --to BejDEMO_ --namespace DEMO=BejDEMO` on a made-up mod prints the changes and ends `RESULT: OK, dry run: would rename 2 distinct names (3 places), 1 kept, 2 namespace references and 1 folders in 3 files. Run again with --write to change them`. `check` with `"movedRefs": true` on `BejMovedDemo-spike-0.1.1.zip` beside `BejMovedDemo-0.1.0.zip` prints `WARNING  [moved-ref] ... persistent reference 000822 BejMV_ArrivalMarker (REFR) moved since BejMovedDemo-0.1.0.zip` and `WARNING  1 persistent reference moved since BejMovedDemo-0.1.0.zip`. README has the full output of each.

### Fixes

- `description` without `--out` sends its PROBLEM and RESULT lines to stderr, so `description > file` no longer fills the file with error lines (stdout holds only the description). It also handles indented code, lazy list lines, loose lists and dropped subheadings.
- `compile`'s drive-root refusal says what to give; README's Linux section names `voice`.
- `voice` prints the Wwise version WARNING once a run, and a failed console step keeps the console cache.
- The console step writes `voice.out\console-made.json` (the SHA-256 of the PC `.wem` each console copy stands for), and `pack` refuses console voice copies made for another PC `.wem`. A project voiced with 0.8.x needs one voice run before its first lone `pack`.

### Changes

- The program, its tests and the `sfmod` template target **net10.0**. README and AGENTS.md name the .NET 10 runtime and SDK. `doctor` wants the .NET 10 SDK (it asked for 9 or later).
- The `sfmod` template's builder now needs the .NET 10 SDK and pins `Taosecurity.Starfield.BuildKit` `[0.8.1]` and `Mutagen.Bethesda.Starfield` `[0.55.0]`. BuildKit 0.8.1's plugins have a header count one lower than 0.6.3's.
- CI and release workflows use dotnet 10, with actions pinned by commit, and the test packages are updated.

## 0.8.1 (2026-12-10)

### What's new

- **The release job can push the tool package to nuget.org.** After the GitHub release is made, a separate job (the only one allowed to get a Trusted Publishing token) logs in to nuget.org and pushes the same `sf-mod-build.<version>.nupkg` that the release holds. It runs only when the repository has a `NUGET_USER` variable, so a repository without it still releases as before.

### Fixes

- `voice` finds a Voice Cloner output folder (`Sound\Voice\<plugin>`, `Voice\<plugin>` or `<plugin>`) in other letter case on Linux and macOS, as it already did for a replaced master's folder.
- Tests: the test helper `TempDir` now clears read-only marks, retries for about 5 seconds and fails the test when a `sfmb-test-*` folder still can't be deleted (it used to ignore the error and leave empty folders in Temp).

### Example

Console voice set made with 0.8.1 and checked with sf-mod-check 0.31.1 for Creations (the `creations-audio` WARNING that sf-mod-check 0.30.0 gave on the Opus console archives is gone):

    sf-mod-check release creations-out --profile creations
    sf-mod-check 0.31.1 release (creations profile): creations-out (5 files, 1 plugin, 3 archives)
    NOTE     [creations-xbox] creations-out: PlayStation archive present: ConsoleTalk - Main_ps.ba2.
    NOTE     [creations-xbox] creations-out: Xbox archive present: ConsoleTalk - Main_xbox.ba2.
    RESULT: OK (0 problems, 0 to review, 0 warnings)

## 0.8.0 (2026-12-10)

### What's new

- **Console voice with `"xbox": true`.** The voice step makes the Xbox and PlayStation 5 copies of every voice `.wem` (WEM Opus) with your own Wwise, for the Creation Kit's `XboxCreation` and `PS5Creation` platforms, in one run. They go to `voice.out\data-xbox` and `data-ps`. `pack` puts them in `Main_xbox` and `Main_ps` (uncompressed) and also makes `Textures_ps`, so the set matches a hand-made Creations set. A `.wem` with no WAV (a `voice.reuse` copy, or one in `assets.source` under `Sound\Voice\`) is decoded first with your own vgmstream (`--vgmstream`, else PATH; `doctor` lists it). `pack` refuses a console archive that would hold a PC `.wem`. With `"xbox": true`, a sound-effect `.wem` outside `Sound\Voice\` and a voice `.wem` with no voice section are Errors (they were a WARNING).
- `compile --check-only --out <folder>` proves every script compiles without touching the stage or dist.
- `repack <zip> --set <name>=<file> --out <new zip>` replaces text entries (`.md`, `.txt`) of a zip that passed its tests and proves every other entry unchanged.
- `description [sfmod.json] [--features] [--out]` writes the Creation Kit's plain-text Description from the FEATURES Markdown, with the new `creations` section (`features`, `drop`, `dropSentences`) in `sfmod.json`, and fails over 10,000 characters.
- `validate` quotes each argument on its `runs:` and `check:` lines as the build does, and shows the Main archives of a voice mod before the voice step has run.

### Fixes

- The loader refuses, and names, invisible characters (fillers, variation selectors, unassigned code points) in `builder` and `steps` commands, and `validate` and the logs escape them; a soft hyphen is no longer called a control character.
- `zip` runs git with `-c core.fsmonitor= -c protocol.allow=never`, so a partial clone can't make it fetch from a remote.
- `pack` checks `voice.out` before it stages voice files (it packed through a junction inside `voice.out\data` before) and refuses a file link on the voice cache.
- A `zip.files` name that Windows can't unpack is a PROBLEM. `voice.wwiseProject`'s folder is kept when the voice step empties `voice.out`.
- Each refusal of dist, stage, creations-out or `voice.out` gives the fix that fits its cause.
- `--help` no longer calls the voice step "PC only", and names the `_ps` archives pack makes for Creations.
- The README's trust paragraph is split in three; a test warning (xUnit2029) is gone.

### Example

A made-up mod `ConsoleTalk` with `"xbox": true`, `"voice": { "source": "Voice" }`, one script and its README in the zip:

```
> sf-mod-build build
...
RESULT: OK, built C:\Mods\ConsoleTalk\ConsoleTalk-0.1.0.zip
> sf-mod-build compile --check-only --out .check
RESULT: OK, 1 script(s) compile (check only: the .pex files are in C:\Mods\ConsoleTalk\.check; the stage and dist weren't touched)
> sf-mod-build repack ConsoleTalk-0.1.0.zip --set README-ConsoleTalk.md=README.md --out ConsoleTalk-0.1.0-r2.zip
RESULT: OK, 1 text entry replaced, 2 entries byte-identical (C:\Mods\ConsoleTalk\ConsoleTalk-0.1.0-r2.zip)
```

`creations-out` now holds `ConsoleTalk - Main_xbox.ba2` and `ConsoleTalk - Main_ps.ba2` with the Opus voice files, and the PC `Main` still holds the PC ones.

## 0.7.2 (2026-12-04)

### What's new

- `zip` reads the zip time with `git -c core.fsmonitor=false log --no-show-signature -1 --format=%ct -- .`. Before, git read the mod folder's own git config with no overrides, so a mod whose `.git` folder set `log.showSignature=true` and a `gpg.program` made `zip` run that program without a word in any output. The README and AGENTS.md now say that a mod's own `.git` folder is trusted input too.
- The voice step checks every folder it deletes in (`voice.out` and the folders under it) the way dist, stage and creations-out are checked: it refuses a link or junction on the way, a link on or anywhere inside `voice.out\data` and a `voice.out` inside the game's folder, with `RESULT: CANNOT MAKE VOICE` and exit 2, before it deletes anything.

### Example

Here a made-up mod's own `.git` folder asks for signature checks (`log.showSignature=true`) and names a gpg program that writes a marker file.

```
> sf-mod-build zip sfmod.json
```

0.7.1 ran that gpg program while it read the time of the last commit. 0.7.2 does not run it: the marker file is never made, and the zip time line still says "the mod's last git commit".

## 0.7.1 (2026-12-03)

### What's new

- `sf-mod-build` refuses an sfmod.json whose `builder.command`, `builder.args` or a `steps` entry holds a control character (a tab, a carriage return, an escape code or another character below U+0020, a DEL, a text-direction mark or another invisible format character). Before, validate printed such a character as it was, so a hostile sfmod.json could show a harmless command on a `runs:` line while a different one ran. The refusal is a PROBLEM that names the field, with exit 2. As a second guard, every line `validate` prints (the `runs:` lines, the `check:` line, which names the checker program and the `check.args` options, and the lines after them, so a value such as a `zip.files` name can't move the cursor back over a `runs:` line) and the lines that say what a step or the builder is running now escape those characters (the loader doesn't refuse them in `check.checker` or `check.args`, and the `check:` line prints a tab there as it is). The README and AGENTS.md now say to read the `check:` line too, since `check.checker` names a program a build runs.
- `pack` prints a line for the `Main_ps.ba2` copy it makes with `"xbox": true`.
- `validate` prints the Wwise line only when the voice section has a `source` folder of WAVs to convert (a voice section that only reuses lines runs no Wwise).
- A mod with a voice section and an `archives` entry with the suffix `Main` now fails at `validate`, not at `pack`.
- The `--masters-dir` error names the command that failed (build or voice).
- The starter template pins BuildKit 0.6.3 (it was 0.6.2).
- The README and AGENTS.md say that `verify --against dist` lists `zip.files` as missing, because those files never live in dist.

### Example

A made-up sfmod.json whose `builder.command` holds a carriage return, so that the line shows `echo harmless` while `evil` runs:

```
> sf-mod-build validate
PROBLEM: C:\Mods\Spoof\sfmod.json: builder.command[2]: it holds a control character (such as a tab, line break, carriage return or escape) or an invisible format character, which could make validate's runs: line show a different command from the one that runs. Fix: remove the character; a command and its arguments are plain text on one line.
RESULT: 1 PROBLEM(S) in C:\Mods\Spoof\sfmod.json; fix them and run validate again
```

(exit 2. 0.7.0 printed the line with the raw carriage return.)

## 0.7.0 (2026-12-01)

### What's new

- Voice files for lines another plugin owns, with two new fields in the `voice` section. `"reuse": [{ "from": "Starfield.esm" }]` gives a line of your plugin with no WAV the recording of the same voice type and number from that plugin (the `.wem`, and its `.ffxanim` when there is one), looked for in the entry's optional `sources`, then `--masters-dir`, then the game's Data folder. `"replace": ["HelperCrew.esm"]` gives a master's lines your own WAVs, from `Voice\Sound\Voice\HelperCrew.esm\<voice type>\`, at the master's own paths; the plugin must have that master. English voices only. `source` may be left out when the section only reuses. Reuse reads archives with `sf-mod-check ba2 extract`. A test build's 56 reused files and 26 made files came out byte for byte equal to the files shipped by the build it copied.
- A voice path may come from one place only: a WAV for a path that `assets.source` or an `archives` source already ships is refused before Wwise runs, and a `.wem` an `archives` folder ships no longer gets a "stays silent" WARNING.
- Zip entry times now follow the mod's last git commit (the newest file going in when there is no git) instead of 2000-01-01. `--source-date` (on `zip` and `build`) and `SOURCE_DATE_EPOCH` override it. `zip` still writes the same bytes from the same files and commit; a fresh Papyrus compile changes the scripts' archive, because the compiler writes the compile time into each `.pex` (README, "Reproducible builds").
- Every zip comes with `<zip>.files.sha256` (sha256sum format). New command `sf-mod-build verify <zip> --against <zip, folder or Data folder>` compares by checksum and exits 0, 1 (a file differs or is missing) or 2 (it couldn't check).
- With `"xbox": true`, `pack` also writes `<plugin> - Main_ps.ba2`, a copy of the PC Main for PlayStation 5. PS5 reads PC-format files except audio, so a mod with voice files needs a PS5 audio test. There is no `_ps` Textures archive. A records-only `xbox` build's closing note now names the plugin in dist.
- `validate` refuses `dist` or `creationsOut` inside the stage folder (as `compile` already did), and an unreadable `voice.source` or `voice.wwiseProject` folder is a PROBLEM line, not an error. The delete hint for a read-only file says to clear the read-only mark; the `zip.folder` hint says a folder inside dist is allowed.
- `--log` refuses a file name with a colon and a link to a mod file. PROBLEM and WARNING lines escape control and bidirectional characters. `PATH` search skips `.` and relative entries.
- The starter template pins BuildKit 0.6.2. The README has a Known limits section.

### Example

Reuse, in a made-up mod whose new line copies a line of `Starfield.esm`:

```jsonc
"voice": { "reuse": [ { "from": "Starfield.esm" } ] }
```

```
> sf-mod-build voice
lines    3 voiced line(s): 0 with a WAV (0 to make, 0 unchanged), 3 reused, 0 without
RESULT: OK, 3 voice line(s) in C:\Mods\FriendlyCrew\.build\voice\data (0 made, 0 unchanged, 3 reused; 3 with a lip file)
```

Replace, with a WAV at `Voice\Sound\Voice\HelperCrew.esm\npcfhelper\0001A2B3.wav`:

```jsonc
"voice": { "source": "Voice", "replace": ["HelperCrew.esm"] }
```

Verify a new build against the zip you released before:

```
> sf-mod-build verify MyMod-0.1.0.zip --against C:\Downloads\MyMod-0.1.0.zip
ok       MyMod.esm
RESULT: OK, all 1 files of MyMod-0.1.0.zip match C:\Downloads\MyMod-0.1.0.zip
```

Compare with another zip, an unzipped copy or the game's Data folder. `dist` is not a full copy: it lacks the files `zip.files` adds (a starter project's README and LICENSE), so those show as MISSING there.

## 0.6.0 (2026-11-27)

### What's new

- New `voice` command and `"voice"` section in `sfmod.json`: sf-mod-build now makes the game's voice files (`.wem`) and lip files (`.ffxanim`) for your plugin's new lines from one WAV per line, with no Creation Kit window. `build` runs it between `plugin` and `pack` when the project has a voice section, and `pack` puts the files in `<plugin> - Main.ba2`, uncompressed.
- The voice step lists the lines with `sf-mod-check voice-lines` (sf-mod-check 0.21.0 or later). It converts the WAVs with your own Audiokinetic Wwise 2021.1 and the Creation Kit's own Wwise project and "Voice Conversion" setting, and makes the lip files with the Creation Kit's LipGenerator and FaceFX `ffxc`. sf-mod-build never ships Wwise.
- A line with no WAV is a WARNING (it stays silent), unless `assets.source` already has its `.wem`. A WAV that matches no line is a WARNING too. A line whose WAV, text and face set haven't changed is skipped, so a rerun with nothing new needs no Wwise.
- Keep the WAVs: they are the source, and a line whose WAV is gone loses its made files at the next run. `voice.source` is refused when it is, holds or is inside dist, stage, `creationsOut`, `voice.out` or a folder pack ships as it is (`assets.source`, `assets.xboxTextures` or an `archives` source).
- A line with no text (a sigh or a laugh) gets its `.wem` but no lip file, with a WARNING, because LipGenerator needs the words.
- `voice.source` takes Starfield Voice Cloner's output folder as it is. `voice.faces` picks the face set per voice type (`female`, `male` or `none`); the default is the voice type's sex. `voice.wwiseProject` takes your own registered Wwise project.
- `doctor` lists Wwise, LipGenerator and ffxc as notes, which aren't warnings, because only a project with a voice section needs them. `validate` shows the voice section.

### Example

```jsonc
"voice": { "source": "Voice" }
```

```
sf-mod-build plugin
sf-mod-check voice-lines dist\MyMod.esm --out MyMod-lines.tsv
(make Voice\npcfmyvoice\0001A2B3.wav and the other WAVs, for example with Voice Cloner)
sf-mod-build build
```

A real run of the voice step alone, on a companion plugin with 564 voiced lines whose other lines keep the sound files the mod already ships (the plugin and voice type renamed; the WARNING list shortened here):

```
> sf-mod-build voice
listing  the voiced lines of MyMod.esm with sf-mod-check.exe voice-lines
WARNING  563 line(s) have no WAV in C:\Mods\MyMod\Voice, so they stay silent: npcfmyvoice\00007B22, ... and 558 more. Fix: ...
lines    564 voiced line(s): 1 with a WAV (1 to make, 0 unchanged), 563 without
wwise    converting 1 WAV(s) with C:\Audiokinetic\Wwise2021.1.14.8108\Authoring\x64\Release\bin\WwiseConsole.exe
lips     making 1 lip file(s) with LipGenerator and ffxc
RESULT: OK, 1 voice line(s) in C:\Mods\MyMod\.build\voice\data (1 made, 0 unchanged; 1 with a lip file)
```

The same Wwise, LipGenerator and ffxc steps, run by hand, made a line that played in real dialogue in game with the lips in time. This run's `.wem` is byte for byte that line's file.

### Not yet

- Xbox and PlayStation 5: a PC `.wem` plays silent there, so the voice section is refused with `"xbox": true`.
- The lines of `parts` plugins.
- A spoken text for the lip file that differs from the subtitle. LipGenerator reads the line's text as the plugin has it, so a subtitle with digits ("18,000 credits") gives a different lip file than the spoken words would; write such lines in words for the closest match.

## 0.5.2 (2026-11-27)

### What's new

- **A second build can no longer delete files you keep in `creationsOut`.** Before, a `creationsOut` folder inside dist was emptied by the next build's plugin step, your own files in it included. Now `validate` and every build stop with exit 2 when `creationsOut` is dist or inside dist, and the plugin step never deletes the `creationsOut` folder. The same check refuses a `zip.folder` that is the stage folder or inside it, because every build empties stage and the zips would go with it.
- The default settings are not affected: `creations-out` and the default `zip.folder` (the mod's own folder) are outside dist and stage.

### Example

A mod whose sfmod.json says `"creationsOut": "dist/creations"` now stops before it can lose anything:

```
> sf-mod-build validate
PROBLEM: C:\Mods\MyMod\sfmod.json: creationsOut: it is inside dist (C:\Mods\MyMod\dist), which the plugin step empties on every build, files you added included. Fix: use a folder of its own, for example "creations-out".
RESULT: 1 PROBLEM(S) in C:\Mods\MyMod\sfmod.json; fix them and run validate again
```

Change it to `"creationsOut": "creations-out"` and run again.

## 0.5.1 (2026-11-25)

### What's new

- The `dotnet new sfmod` template now pins BuildKit 0.6.0 (it was 0.5.0), so the quest helpers in BuildKit 0.6.0 (see BuildKit's README, "Quests") are there for the quests you add to a new mod. The starter builder itself doesn't use them. BuildKit 0.6.0 keeps `Mutagen.Bethesda.Starfield` 0.54.4. The starter mod builds with no code change, and the README and AGENTS.md name the new pin.

### Example

```
dotnet new sfmod -n MyMod
cd MyMod
sf-mod-build build
```

The `Builder\MyMod.Builder.csproj` that `dotnet new` writes now has `<PackageReference Include="Taosecurity.Starfield.BuildKit" Version="[0.6.0]" />`.

## 0.5.0 (2026-11-25)

### What's new

- A mod with `parts` now gets **one zip per plugin**, so you no longer split the zip by hand, and Vortex and Mod Organizer 2 install each plugin as its own mod. The main zip (`zip.name`, default `{name}-{version}.zip`) holds the main plugin, its archives and every other file (README, LICENSE, the other top-level files in dist). Each part gets `{name}-<Part>-{version}.zip` with the part plugin, its `<part> - Main.ba2` when it has scripts, and a copy of each LICENSE or COPYING file renamed for the part, so no two zips hold the same file.
- `<Part>` is the part plugin's name without the extension, with the mod's name taken off the front and only letters and digits kept (`MyMod-Patch.esm` gives `Patch`). A part's new `zipPart` field picks the word itself.
- An archive in `zip.archives` goes in the zip of the plugin whose name starts it (the longest matching name wins).
- `zip` never guesses where a file goes. It stops (exit 2, with the fix) when a `zip.archives` name starts with no plugin's name, or when two zips or two files in one zip would get the same name. It writes every zip before it moves any into place, and it never deletes an old zip: a zip from a part you removed stays, with a `note:` line naming it.
- `check` checks each zip and reports the worst result. A part's zip gets `--masters-dir <dist>`, because its master is in the main zip. `build`'s last line names every zip, and `validate` lists each zip and what it holds, and reports two zips with one name and a `zip.archives` name no plugin owns before a build.
- New `"zip": { "split": false }` keeps one zip for all the plugins, as in 0.4.2.
- `pack` with nothing to pack but ready archives (`archives` entries with `file`, and no scripts or loose files) no longer needs Archive2 or the game. A wrong `--game` still stops it.
- The README and AGENTS.md now say which platforms are tested: PC (Steam) and Xbox. PS5 is not tested.

### Changes

- `zip` now stops (exit 2) when dist holds a plugin that is neither `plugin` nor one of the `parts`, also for a mod without parts. Before, such a plugin (an old copy, say) shipped in the zip without a word. The fix is in the message: list it in `parts`, or delete it from dist. With `"split": false` it ships, as before. Apart from this, a mod without parts gets the same zip as with 0.4.2, byte for byte.

### Fixes

- A `zip.folder` inside dist that the builder or a `steps` command creates is no longer added to dist's made list (`.sf-mod-build-made`). Before, it was, so after you moved `zip.folder` elsewhere the next `plugin` could delete that folder with the old zips in it.

### Example

A made-up mod, GapMod, whose builder writes `GapMod.esm` and `GapMod-Patch.esm`, with `"parts": [ { "plugin": "GapMod-Patch.esm" } ]` in sfmod.json (folder names shortened; sf-mod-check 0.17.0 given as the checker):

    > sf-mod-build build --checker C:\Tools\sf-mod-check.exe
    ...
    == zip
    zip      GapMod-0.1.0.zip
    zipped   GapMod - Main.ba2
    zipped   GapMod.esm
    zipped   LICENSE-GapMod.txt
    zipped   README-GapMod.md
    sha256   f77126ddbe76e345dc4153158908af56474a1a24dcc825195d1192f2badd9c8b
    zip      GapMod-Patch-0.1.0.zip
    zipped   GapMod-Patch.esm
    zipped   LICENSE-GapMod-Patch.txt
    sha256   de746e4a7cfd31197d0812aedfc9ae54636639ad678c888b59d136f7ccfff120
    RESULT: OK, 2 zips written in C:\Mods\GapMod (GapMod-0.1.0.zip: 4 files, 2948 bytes; GapMod-Patch-0.1.0.zip: 2 files, 581 bytes)
    == check
    checking GapMod-0.1.0.zip with sf-mod-check.exe
    ...
    RESULT: OK, GapMod-0.1.0.zip passed the release check
    checking GapMod-Patch-0.1.0.zip with sf-mod-check.exe
    ...
    RESULT: OK, GapMod-Patch-0.1.0.zip passed the release check
    RESULT: OK, built 2 zips: C:\Mods\GapMod\GapMod-0.1.0.zip; C:\Mods\GapMod\GapMod-Patch-0.1.0.zip

## 0.4.2 (2026-11-24)

### What's new

- `build` and `plugin` now show the result of BuildKit's gap check without `--verbose`: its `gap check: RESULT: ...` line, its `ERROR` lines, or `gap check: NOT RUN (...)` when the check couldn't run (sf-mod-check not found). Before, all of it was hidden unless you added `--verbose`. The builder's other lines still need `--verbose` or `--log`. When the gap check finds errors but the builder still succeeds (a builder that sets `FailOnGapErrors = false`), a WARNING line says so.
- `build --checker <exe>` (or `check.checker` in sfmod.json) now also gives that checker to BuildKit's gap check, through the `BUILDKIT_SFMODCHECK` variable, when its `--version` says 0.15.0 or later (the first with the `gap` command; an older one gets a `note:` line and is left out). Before, the gap check looked only on PATH, so it said NOT RUN even though you had named the checker.
- `build` with `"xbox": true` ends by saying that the Creations check runs on the creations-out folder, not on the PC zip, and prints the command: `sf-mod-check release <creations-out> --profile creations`. The README, AGENTS.md and `build --help` say it too.
- The `dotnet new sfmod` template now pins BuildKit 0.5.0 (it was 0.4.2). The starter mod builds with no code change.
- New PRIVACY.md: what the tool reads, writes and runs, and that it sends nothing anywhere. The README links it, and the program zip holds it.

### Fixes

- The README and AGENTS.md named version 0.4.0's files (`sf-mod-build.0.4.0.nupkg` and so on). They now name 0.4.2's, and a test fails when either file names a release file or a "was tested" version that isn't the project's version.

### Example

A new `dotnet new sfmod` project, built with sf-mod-check 0.15.2 on PATH (folder names shortened; the lines between are the same as before):

    > sf-mod-build build
    == compile
    ...
    == plugin
    running the builder: GapMod.Builder.csproj (the first run restores and builds it, which can take a few minutes)
             gap check: RESULT: OK (0 errors, 0 warnings)
    built    D:\Mods\GapMod\dist\GapMod.esm (877 bytes)
    RESULT: OK, GapMod.esm built into D:\Mods\GapMod\dist
    ...
    RESULT: OK, built D:\Mods\GapMod\GapMod-0.1.0.zip

Without sf-mod-check on PATH the same line reads `gap check: NOT RUN (sf-mod-check was not found). Get it from ...`.

## 0.4.1 (2026-11-23)

### Fixes

- `pack` with `"xbox": true` no longer deletes your files in creations-out. Before, it emptied creations-out on every run, so a file you kept there (a Creations description draft, say) or a folder of your own was deleted without a word, and `pack` exited 0. Now it deletes only what earlier builds made there: the names in creations-out's new `.sf-mod-build-made` list, the mod's own plugins and archives, and the files it is about to copy there from dist. When creations-out holds anything else, `pack` deletes nothing, in creations-out or in dist, and stops with exit 2, naming each one and the fix. A creations-out folder that is a link or junction is now refused on this path too. 0.4.0 and earlier have this problem.
- `plugin` no longer deletes a plugin or archive in dist that isn't the mod's own. Before, it deleted every `.esm`, `.esp`, `.esl` and `.ba2` at the top of dist, so a backup such as `MyMod-backup.esm` was deleted without a word. Now it deletes only the names sfmod.json gives (the plugin, each part, the archives `pack` makes, the `archives` list and `zip.archives`) and the names in dist's made list; another plugin or archive stops it with exit 2, naming it, and nothing is deleted. 0.4.0 and earlier have this problem.

### Example

A made-up mod with `"xbox": true`, after a first `plugin` and `pack`, with a description draft and a folder of drafts added to creations-out (folder names are shortened):

    > sf-mod-build pack
    RESULT: CANNOT PACK (the creations-out folder C:\Mods\MyMod\creations-out holds "CreationDescription-draft.txt", "my drafts" (a folder), which sf-mod-build didn't make, and pack deletes only the mod's own plugins and archives (the names sfmod.json gives) and what earlier builds made there, so nothing was deleted. Fix: move them out of creations-out and run again (sf-mod-build 0.4.0 and earlier left no list of what they made there, so their other files are named here once), or set "creationsOut" in C:\Mods\MyMod\sfmod.json to a folder of its own).

and the same mod with a backup plugin kept in dist:

    > sf-mod-build plugin
    RESULT: CANNOT BUILD THE PLUGIN (the dist folder C:\Mods\MyMod\dist holds "MyMod-backup.esm", which no earlier build listed as its own, and sf-mod-build deletes only the mod's own plugins and archives (the names sfmod.json gives) and what earlier builds made there, so nothing was deleted. Fix: move it out of dist and run again (a build by sf-mod-build 0.3.0 or earlier left no list of what it made, so its builder's other files are named here once), or set "dist" in C:\Mods\MyMod\sfmod.json to a folder of its own).

Both exit 2, and the draft, the folder and the backup are still there.

## 0.4.0 (2026-11-23)

### What's new

- Two more kinds of builder in sfmod.json. Give exactly one of `builder.project` (a .NET project, as before), `builder.command` or `builder.prebuilt`; `validate` reports none or two as a PROBLEM.
- `builder.command` runs any program that writes the plugin: a list with the program first and its first arguments after it, such as `["python", "tools/build.py"]` or `["dotnet", "run", "build.cs", "--"]`. `builder.args` are added after it, and the builder placeholders work in both. A program with a `/` or `\` is a path relative to sfmod.json; a bare name is found on PATH. It runs in the sfmod.json folder without a shell, and doesn't need .NET.
- `builder.prebuilt` copies a ready plugin (made in the Creation Kit or by hand) into dist under the `plugin` name. It takes no `args`, and `plugin` needs neither the game nor .NET for it.
- `validate` now prints a `runs:` line with the command a build would run. Read it before you build a mod someone else made: `builder.command` runs whatever program it names.
- `steps.afterPlugin` and `steps.afterPack` in sfmod.json: lists of your own commands, each written like `builder.command`, run in order at the end of `plugin` and at the end of `pack`. Running a step on its own runs its commands too, so `build` and one step at a time give the same result. They take the builder placeholders plus `{name}` and `{plugin}`. A missing program stops the step before any work (exit 2); a command that exits non-zero stops it (exit 1) with a RESULT line naming the command. `validate` prints one `runs:` line per command.
- A top-level `archives` list in sfmod.json: more archives that `pack` makes in dist, each named `<plugin> - <suffix>.ba2`. An entry either packs a `source` folder laid out like Data (with `"compression": "none"` for voice files, which play silent when stored compressed, and `"format": "dds"` for textures) or copies a ready archive from `file` as it is. These archives ship in the zip, `pack` deletes their old copies, and they never count as stray. The suffix may be `Main` or `Textures` only when `pack` doesn't make that archive itself. `pack` checks a source folder's files (a `steps.afterPlugin` command may fill it) and stops with exit 2 before Archive2 runs when it is missing, empty or holds a file that doesn't belong (a dot file or a file in a dot folder, `Thumbs.db` and `desktop.ini` included, since Archive2 packs the folder as it is). `validate` refuses a source that is, holds or is inside `assets.source`, `assets.xboxTextures` or another entry's source, so no file ships twice. `validate` prints an `archive:` line for each entry. In this version the list can't be used with `"xbox": true`.
- `parts` in sfmod.json: the other plugins your builder writes into dist, each `{ "plugin": "MyMod-Extra.esm" }` with optional `scripts` of its own (the same shape as the top-level `scripts`; `source` defaults to the top-level source folders). `compile` compiles a part's scripts into `<stage>/parts/<part>/Scripts`, `pack` packs them into `<part> - Main.ba2`, `plugin` stops (exit 1) when a part plugin isn't in dist, and `zip` ships every plugin and archive and stops (exit 2) when one is missing. `validate` prints a `part:` line for each and refuses a part named like the main plugin or another part, a name that breaks the plugin-name rules, a script in two places, and `parts` with `builder.prebuilt`. In this version a part with scripts can't be used with `"xbox": true`.
- `check` and `build` take `--masters-dir <folder>`, which can be given more than once, and pass each folder to sf-mod-check's `release`. Use it for a mod whose master plugin isn't in the Data folder, such as another mod's folder in your mod manager. A folder that isn't there stops `check`, or `build` before it starts, with exit 2.
- `scripts.optimize` in sfmod.json (default `true`): set it to `false` to compile without the compiler's `-optimize` option, for a mod whose scripts were tested in game that way. A part's `scripts` follow the top-level value unless they set their own. `-release` stays refused either way.
- The release now has a `<file>.sha256` beside each download, as well as `SHA256SUMS`, so a tool can check one download on its own.

### Example

A made-up mod whose builder is a Python script, with `"builder": { "command": ["python", "tools/build.py", "--out", "{dist}"], "args": ["{version}"] }` (folder names are shortened):

    > sf-mod-build validate
    ...
    builder:  command python
              args {version}
    runs:     python tools/build.py --out {dist} {version}
    ...
    RESULT: OK

    > sf-mod-build plugin
    running the builder: python.exe (builder.command)
    built    C:\Mods\MyMod\dist\MyMod.esm (20 bytes)
    RESULT: OK, MyMod.esm built into C:\Mods\MyMod\dist

and a mod with `"builder": { "prebuilt": "Original/MyOtherMod.esm" }`:

    > sf-mod-build plugin
    copied   C:\Mods\MyOtherMod\Original\MyOtherMod.esm to C:\Mods\MyOtherMod\dist\MyOtherMod.esm (21 bytes)
    RESULT: OK, MyOtherMod.esm copied into C:\Mods\MyOtherMod\dist

and a made-up mod with one step after pack that fails, `"steps": { "afterPack": [["python", "tools/after.py", "{dist}/missing.txt", "fail"]] }`:

    > sf-mod-build pack
    running  steps.afterPack[0]: python.exe tools/after.py C:\Mods\StepsMod\dist/missing.txt fail
    FAILED   steps.afterPack[0] (python.exe) exited with code 3
             after.py: C:\Mods\StepsMod\dist/missing.txt is missing
    RESULT: FAILED at steps.afterPack[0] (python.exe exited with code 3). Fix: fix the error shown above (the full output is in the log: --log <file>), or the command in C:\Mods\StepsMod\sfmod.json, and run again.

and a made-up mod with a voice folder and a ready archive, `"archives": [ { "suffix": "Voices", "source": "Voices", "compression": "none" }, { "suffix": "Extra", "file": "Original/Other - Extra.ba2" } ]`:

    > sf-mod-build validate
    ...
    archive:  "VoiceMod - Voices.ba2" packed from C:\Mods\VoiceMod\Voices, uncompressed
    archive:  "VoiceMod - Extra.ba2" copied from C:\Mods\VoiceMod\Original\Other - Extra.ba2
    ...
              holds VoiceMod.esm, VoiceMod - Voices.ba2, VoiceMod - Extra.ba2
    RESULT: OK

    > sf-mod-build pack
    packed   C:\Mods\VoiceMod\dist\VoiceMod - Voices.ba2 (127 bytes)
    copied   C:\Mods\VoiceMod\dist\VoiceMod - Extra.ba2 from C:\Mods\VoiceMod\Original\Other - Extra.ba2 (23 bytes)
    RESULT: OK, "VoiceMod - Voices.ba2" and "VoiceMod - Extra.ba2" made in C:\Mods\VoiceMod\dist

and a made-up mod whose Python builder writes three plugins, with `"parts": [ { "plugin": "PartsMod-Extra.esm", "scripts": { "namespaces": ["PTMX"] } }, { "plugin": "PartsMod-Patch.esm" } ]`:

    > sf-mod-build build
    == compile
    compiled PTM\PTM_Main.psc into C:\Mods\PartsMod\.build\stage\Scripts
    compiled PTMX\PTMX_Extra.psc into C:\Mods\PartsMod\.build\stage\parts\PartsMod-Extra\Scripts
    ...
    == plugin
    running the builder: python.exe (builder.command)
    built    C:\Mods\PartsMod\dist\PartsMod.esm (16 bytes)
    built    C:\Mods\PartsMod\dist\PartsMod-Extra.esm (16 bytes)
    built    C:\Mods\PartsMod\dist\PartsMod-Patch.esm (16 bytes)
    RESULT: OK, PartsMod.esm and 2 part plugin(s) built into C:\Mods\PartsMod\dist
    == pack
    packed   C:\Mods\PartsMod\dist\PartsMod - Main.ba2 (331 bytes)
    packed   C:\Mods\PartsMod\dist\PartsMod-Extra - Main.ba2 (336 bytes)
    RESULT: OK, "PartsMod - Main.ba2" and "PartsMod-Extra - Main.ba2" made in C:\Mods\PartsMod\dist
    == zip
    zipped   PartsMod - Main.ba2
    zipped   PartsMod-Extra - Main.ba2
    zipped   PartsMod-Extra.esm
    zipped   PartsMod-Patch.esm
    zipped   PartsMod.esm
    ...

and a made-up mod whose dist holds a folder of old copies:

    > sf-mod-build plugin
    RESULT: CANNOT BUILD THE PLUGIN (the dist folder C:\Mods\MyMod\dist holds "old" (a folder), which no earlier build listed as its own, and sf-mod-build deletes only the plugins and archives in dist and what earlier builds made there, so nothing was deleted. Fix: move it out of dist and run again (a build by sf-mod-build 0.3.0 or earlier left no list of what it made, so its builder's other files are named here once), or set "dist" in C:\Mods\MyMod\sfmod.json to a folder of its own).

### Fixed

- `plugin` no longer deletes the folders and other files you keep in dist (plugins and archives there are still deleted). Before, it emptied dist on every build, so a folder you kept there (old copies, notes) was deleted without a word. Now it deletes only what earlier builds made there (the names in dist's new `.sf-mod-build-made` list, plugins and `.ba2` archives) and keeps zips and a `zip.folder` inside dist. When dist holds anything else, it deletes nothing and stops with exit 2, naming each one and the fix. The first build after an update from 0.3.0 or earlier may name your builder's own extra files this way once, because those versions kept no list; delete them and run again. A dist folder that is a link or junction is refused too. When a delete fails (a plugin open in the Creation Kit, say), the list stays for the next run. 0.3.0 and earlier have this problem.
- A build no longer fails the second time when a loose file it copies is read-only: the copies `pack` makes in stage and creations-out (and, new in 0.4.0, the prebuilt plugin and ready archives `plugin` and `pack` copy into dist) are no longer read-only, so the next build can delete them. 0.3.0 and earlier have this problem for read-only loose files.
- AGENTS.md no longer says that archives your builder writes aren't supported: they have shipped through `zip.archives` since 0.3.0.
- When a `zip.files` entry isn't there, `validate`'s fix now says that a file the builder or a step makes goes in dist instead, because `zip.files` takes only files that are there before the build.

## 0.3.0 (2026-11-23)

### What's new

- `zip.archives` in sfmod.json: a list of archive file names that your own builder writes into dist. `zip` ships them, `pack` and the stray-archive check leave them alone, and `validate` lists them under "holds". A listed archive that isn't in dist stops `zip` (exit 2) and names the file and the fix. Any `.ba2` in dist that is neither made by `pack` nor listed is still refused. A listed name can't be one of the four names `pack` uses (`<plugin> - Main.ba2`, `<plugin> - Textures.ba2` and their `_xbox` versions), can't hold a folder, and can't repeat. `zip.archives` can't be used with `"xbox": true` (`validate` reports it as a PROBLEM), because `pack` can't make the Xbox copies of archives your builder writes.
- The message for an archive in dist that the build doesn't make now gives both fixes: delete it, or list it in `zip.archives` when your builder writes it on purpose. `validate`'s PROBLEM for a `.ba2` in `zip.files` now points to `zip.archives` too.

### Example

This is `zip` on a made-up mod whose builder writes `MyMod - Extra.ba2` into dist, with `"zip": { "archives": ["MyMod - Extra.ba2"] }` in sfmod.json (folder names are shortened):

    > sf-mod-build zip sfmod.json
    zipped   MyMod - Extra.ba2
    zipped   MyMod.esm
    sha256   cc997ed91f61bb8e2b12de86a292fd45fc3076f6bd0e5ebfa45ea34de79f1b62
    RESULT: OK, C:\Mods\MyMod\MyMod-0.1.0.zip written (2 files, 237 bytes)

and the same mod without the `archives` line:

    RESULT: CANNOT ZIP (C:\Mods\MyMod\dist\MyMod - Extra.ba2 is an archive in dist that this build doesn't make (the mod has no archives), so the zip can't take it. Fix: delete it from dist, or, if your builder writes it on purpose, list its name in zip.archives in sfmod.json; sf-mod-build ships only the archives it builds and the ones listed there).

## 0.2.1 (2026-11-22)

### Changed

- `pack` without `xbox` now prints a `WARNING` line for each `.ba2` in dist that the build doesn't make, so you hear about it before `zip` stops on it. The exit code is unchanged (0).
- The README's limits now say that creations-out isn't refreshed when there is nothing to pack, and that `zip.files` entries such as a README or LICENSE go into the zip but not into creations-out.

### Fixed

- The release's `SHA256SUMS` file now has LF line endings. From 0.1.1 to 0.2.0 it had Windows line endings, so `sha256sum -c SHA256SUMS` on Linux or in Git Bash reported every file as missing. The release workflow now runs `sha256sum -c SHA256SUMS` itself before it makes the release.
- `doctor` reads INI comments more carefully. A `;` or `#` inside double quotes is part of the value, and a quote that is never closed doesn't count as one. Before, a closed quote followed by an unclosed one (`"a;b" "c`) cut the value at the `;` inside the closed quote.
- `pack`, `plugin` and `compile` now refuse a creations-out, dist or stage folder that is, holds or is inside any Starfield install they find, not only the one they build against. Before, a mod kept inside a second install (Game Pass while `--game` named Steam, for example) could have that install's `Data` folder emptied. `pack` now checks dist too: before, it deleted old archives there and wrote new ones without checking it against any install.
- `pack` with nothing to pack now also refuses a dist folder (and, with `xbox` on, a creations-out folder) that is, holds or is inside the game's folder before it deletes the mod's old archives there, as a full `pack` does. It checks every Starfield install it finds, plus the `--game` folder; a `--game` folder that isn't a game gets a `WARNING`, and the installs found without it are still checked. When no game is found, this path still works without one.
- `pack` now refuses a dist folder that is itself a link or junction, with a full pack and with nothing to pack. It deletes and writes archives in dist, so through a link they would land wherever the link points, a game's `Data` folder included. A link further up the path was already refused. With nothing to pack, a creations-out folder that is a link or junction is refused the same way, before it is read.
- A `dist`, `stage` or `creationsOut` folder written with a trailing slash (`"dist/"`) is now the same path as without it to every check. On Linux a link spelled that way could be missed, and a recursive delete would follow it.
- The release workflow stops with a clear message when it has no files to checksum, instead of failing later in `sha256sum -c`.

### Example

This is `pack` on a made-up mod with one mesh, after an old archive was copied into dist by hand (folder names are shortened):

    > sf-mod-build pack sfmod.json
    WARNING  C:\Mods\MyMod\dist\Old - Main.ba2 is an archive in dist that this build doesn't make (the mod's archives are "MyMod - Main.ba2"), so zip will stop on it. Fix: delete it from dist; sf-mod-build ships only the archives it builds
    staged   1 general and 0 texture file(s) from C:\Mods\MyMod\Assets
    packed   C:\Mods\MyMod\dist\MyMod - Main.ba2 (103 bytes)
    RESULT: OK, C:\Mods\MyMod\dist\MyMod - Main.ba2 made

This is the new check of the downloads, in Git Bash in the folder holding the release's files:

    $ sha256sum -c SHA256SUMS
    sf-mod-build-0.2.1-win-x64.zip: OK
    sf-mod-build-template-0.2.1.zip: OK
    sf-mod-build.0.2.1.nupkg: OK

## 0.2.0 (2026-11-20)

### What's new

sf-mod-build now packs a mod's own art. Put your meshes, materials, textures and sounds in one folder laid out like the game's Data folder, name it in `sfmod.json` with `"assets": { "source": "Assets" }`, and `build` packs the textures into `<plugin> - Textures.ba2` and everything else into `<plugin> - Main.ba2` with your scripts. For Creations it makes separate `_xbox` archives of both, and it can take Xbox-format textures from a folder of their own.

`doctor` now also checks your setup: the Papyrus logging lines in StarfieldCustom.ini, the Creation Kit's CreationKitCustom.ini and the unpacked script sources. Each is only a warning, with the exact lines to add.

The starter template moves to BuildKit 0.4.2. Its plugin is byte for byte the same as with BuildKit 0.4.0.

### Example

This is a starter mod with a mesh, a material and a texture added in its `Assets` folder (folder names are shortened):

    > sf-mod-build build --checker C:\Tools\sf-mod-check.exe
    ...
    == pack
    staged   2 general and 1 texture file(s) from C:\Mods\AssetTest\Assets
    packed   C:\Mods\AssetTest\dist\AssetTest - Main.ba2 (871 bytes)
    packed   C:\Mods\AssetTest\dist\AssetTest - Textures.ba2 (122 bytes)
    RESULT: OK, "AssetTest - Main.ba2" and "AssetTest - Textures.ba2" made in C:\Mods\AssetTest\dist
    ...
    RESULT: OK, AssetTest-0.1.0.zip passed the release check
    RESULT: OK, built C:\Mods\AssetTest\AssetTest-0.1.0.zip

This is `doctor` with a StarfieldCustom.ini that turns on only `bEnableLogging`:

    > sf-mod-build doctor --my-games C:\Mods\mygames
    ...
    WARNING  StarfieldCustom.ini (Papyrus log, loose files): C:\Mods\mygames\StarfieldCustom.ini: doesn't set bEnableTrace=1, bLoadDebugInformation=1, bInvalidateOlderFiles=1
    ...
             fix: add these lines (each under its [section]), then restart the program:
                 [Papyrus]
                 bEnableTrace=1
                 bLoadDebugInformation=1
                 [Archive]
                 bInvalidateOlderFiles=1
    ...
    RESULT: OK, ready to build (with 3 WARNINGS: see above)

### Changes

- A new `assets` section in `sfmod.json` holds `source` (a folder laid out like Data) and an optional `xboxTextures` folder of Xbox-format `.dds` files.
- `pack` makes `<plugin> - Textures.ba2` (Archive2's DDS format) from every `.dds`, and puts the other loose files in `<plugin> - Main.ba2` with the compiled scripts. Each archive's files are copied into `<stage>\pack\` first, so each has one root folder.
- A Main archive that holds a `.wem` or `.ffxanim` is packed with `-compression=None`, because compressed sound and lip files play silent. sf-mod-check's voice-compressed check confirms it.
- With `"xbox": true`, `pack` makes `<plugin> - Main_xbox.ba2` and a separate `<plugin> - Textures_xbox.ba2` in creations-out. The Xbox texture archive takes `assets.xboxTextures` when it is given, else the PC textures (with a note that only a console test proves they look right).
- `validate` lists each archive's files, refuses `.psc` source, plugins, archives and zips in the assets folder, files at its top level, and an assets folder that is or holds the mod, dist, stage, creations-out, the builder or a script source. It warns about source art (`.tif`, `.fbx` and so on), sounds with `xbox` on (a PC `.wem` is silent on consoles), and an Xbox texture with no PC copy. It also refuses two loose files whose paths differ only in case. With `xbox` on it refuses an `xboxTextures` folder that holds no `.dds` when the mod has PC textures, and one that lacks an Xbox copy of a PC texture (that texture would be missing on Xbox, since the console never reads the PC archive).
- `pack` refuses an assets folder in the game's folder, a loose copy of a compiled script, and two loose files whose paths differ only in case. It deletes an archive the build doesn't make any more (the mod lost its textures or its scripts), even when there is nothing left to pack, and then, with `xbox` on, the mod's own old archives in creations-out too. `zip` needs the texture archive when the mod has textures, and stops (exit 2) at any other `.ba2` in dist, naming it, with the fix to delete it (0.2.0 ships only the archives it builds); so does `pack` with `xbox` on, before it makes the Creations set. `validate` reports a `.ba2` in `zip.files` as a PROBLEM; other `zip.files` entries work as before. Archive names in dist match without case, and `zip` puts the mod's own archives in under their usual names however dist spells them. A mod with loose files but no scripts gets only the archives it needs.
- A mod with scripts and no loose files is packed with exactly the same Archive2 command line as before.
- `doctor` has a new setup section and a `--my-games <folder>` option (the folder that holds StarfieldCustom.ini, such as a Mod Organizer 2 profile). On Linux it looks in the game's Proton folder, and when no game is found it says so and names `--game` and `--my-games`. For loose files it asks only for `bInvalidateOlderFiles=1` under `[Archive]`, the line Bethesda's Creation Kit pages ask for; it doesn't ask for `sResourceDataDirsFinal`, which Bethesda's INI page says to avoid. A comment after a value (`; ...` or `# ...`) is ignored. It only reads the files.
- The `dotnet new sfmod` template pins BuildKit 0.4.2 (was 0.4.0), has a commented-out `"assets"` line in `sfmod.json`, and its README says how to add art.

### Upgrading from 0.1.1

- 0.2.0 ships only the archives it builds. In 0.1.1, `zip` also shipped any other `.ba2` your builder wrote into dist, and `zip.files` could list an extra archive. Both now stop the build with exit 2 and say which file to remove. If your mod ships an archive sf-mod-build doesn't make, stay on 0.1.1 for now.

### Download

Download `sf-mod-build.0.2.0.nupkg` (dotnet tool) or `sf-mod-build-0.2.0-win-x64.zip` (program), plus `sf-mod-build-template-0.2.0.zip` for the starter template, and check them against `SHA256SUMS`. The README's Install section has the steps.

## 0.1.1 (2026-11-20)

### What's new

This is a small fix release. The checker that sf-mod-build runs on your zip was renamed from sfmodcheck to sf-mod-check, and sf-mod-build's own messages now use the new name and link. An old `sfmodcheck.exe` is still found and run, so nothing you set up before stops working.

### Example

When the checker isn't installed, `doctor` now points at the renamed project:

    > sf-mod-build doctor
    ...
    WARNING  Checker: not found
             what it is for: checks the finished zip (release check); without it the build still works, unchecked
             how to get it: Get sf-mod-check (called sfmodcheck before its rename) from https://github.com/taosecurity/sf-mod-check/releases. Put it on PATH, or give it with --checker <exe>.
    ...
    RESULT: OK, ready to build (with a WARNING: see above)

### Fixes

- `doctor` and `check` linked the checker's old GitHub page (taosecurity/sfmodcheck). They now link https://github.com/taosecurity/sf-mod-check/releases.
- The example in error messages about `--checker` now shows `sf-mod-check.exe` instead of `sfmodcheck.exe`.
- The README's Example shows a build checked by sf-mod-check 0.9.0, with its current output.
### Notes

- The `dotnet new sfmod` template is unchanged. It still pins BuildKit 0.4.0 and Mutagen 0.54.4, the versions this release was tested with.

### Download

Download `sf-mod-build.0.1.1.nupkg` (dotnet tool) or `sf-mod-build-0.1.1-win-x64.zip` (program), plus `sf-mod-build-template-0.1.1.zip` for the starter template, and check them against `SHA256SUMS`. The README's Install section has the steps.

## 0.1.0 (2026-11-19)

### What's new

This is the first version. sf-mod-build builds a Starfield mod from one project file, `sfmod.json`: one `sf-mod-build build` compiles the mod's Papyrus scripts with your own Creation Kit compiler, runs the mod's Mutagen builder to write the plugin, packs the scripts into a BA2 with the Creation Kit's Archive2, writes a zip that Vortex and Mod Organizer 2 install as is, and checks it with sf-mod-check when you have it. A starter project (`dotnet new sfmod`) builds on the first try.

### Example

`doctor` checks that everything the build needs is there:

    > sf-mod-build doctor
    FOUND    Starfield: C:\Program Files (x86)\Steam\steamapps\common\Starfield (Steam folder)
    FOUND    Papyrus compiler: C:\Program Files (x86)\Steam\steamapps\common\Starfield\Tools\Papyrus Compiler\PapyrusCompiler.exe
    FOUND    Archive2: C:\Program Files (x86)\Steam\steamapps\common\Starfield\Tools\Archive2\Archive2.exe
    FOUND    Script sources (ContentResources.zip): C:\Program Files (x86)\Steam\steamapps\common\Starfield\Tools\ContentResources.zip
    FOUND    .NET SDK: C:\Program Files\dotnet\dotnet.exe (SDK 9.0.321, 10.0.402, 10.0.403, 10.0.404)
    WARNING  Checker: not found
    ...
    RESULT: OK, ready to build (with a WARNING: see above)

Then a new mod builds in three commands, and the last line names the zip (folder name shortened):

    > dotnet new sfmod -n MyMod --prefix MYM
    > cd MyMod
    > sf-mod-build build
    ...
    RESULT: OK, built C:\Mods\MyMod\MyMod-0.1.0.zip

### How it works

- Each mod has one project file, `sfmod.json`, which holds the plugin, version, script folders and namespaces, the Mutagen builder and its arguments (`{data} {dist} {scripts} {stage} {version}`), dist, stage, the Xbox archive for Creations, the zip's name, folder and extra files, and the checker. Comments and trailing commas are allowed; every problem names the field and the fix.
- The commands are `doctor`, `validate`, `compile`, `plugin`, `pack`, `zip`, `check` and `build` (all five build steps in order), each with `--help`, `--verbose` and `--log <file>`. Exit codes are 0 OK, 1 failed, 2 bad input or setup.
- `compile` runs the Creation Kit's PapyrusCompiler once per script with the game's script sources, unpacked once from `Tools\ContentResources.zip` into a cache. It never compiles with `-release` and refuses it with the reason.
- `pack` makes `<plugin> - Main.ba2` with the Creation Kit's Archive2, and with `"xbox": true` the Creations upload set with `<plugin> - Main_xbox.ba2`.
- `zip` writes the same bytes from the same files (sorted entries, fixed timestamps), never with `.psc` files.
- `check` runs the `release` command of sf-mod-check 0.7.0 or later (called sfmodcheck before it was renamed) on the zip; without a checker it's a WARNING, or a failure with `--require-check`.
- Safety: the folders the tool empties (stage, dist, creations-out) are refused when they are or hold the mod, its sources or its builder, a drive root, or anything in the game's folder.
- The `dotnet new sfmod` template has a builder on BuildKit 0.4.0 and Mutagen 0.54.4 (pinned exactly) that makes a light master with one quest, a starter script with `Debug.Trace` logging, a "Show Debug Messages (PC only)" switch in the mod's own Gameplay Options group, and a README that says how to turn on Papyrus logging. It takes the options `--prefix` and `--mod-author`.
- It was tested by rebuilding three existing mods; each plugin came out byte-identical to the released one (or the one difference was explained), with the scripts the same by meaning.

### Download

- `sf-mod-build.0.1.0.nupkg`: install it as a dotnet tool with `dotnet tool install --global sf-mod-build --add-source <folder holding the .nupkg>`.
- `sf-mod-build-0.1.0-win-x64.zip` is the program on its own; unzip it and put the folder on PATH.
- `sf-mod-build-template-0.1.0.zip` is the starter project; unzip it into a folder of its own and run `dotnet new install "<that folder>"`.
- Check the downloads against `SHA256SUMS`. The [README](https://github.com/taosecurity/sf-mod-build#install) has the steps.
