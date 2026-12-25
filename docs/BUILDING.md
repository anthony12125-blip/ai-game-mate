# Build AI Game Mate from source

**Have only an idea or this guide?** [Build it with your own AI](BUILD-WITH-AI.md) includes a prompt and a specification for starting with an empty folder.

**Have the source ZIP or a clone?** The following steps build the app in this repository. You need a .NET 10 SDK, internet access for the first package restore and a terminal. The offline tests and build require no GitHub token, AI key, microphone or game.

## 1. Open the right folder

Extract the source ZIP first. Open a terminal in the folder containing `Directory.Build.props`, `src`, `docs` and `tests`. On Windows, open that folder in Explorer, type `powershell` into its address bar and press Enter. On macOS and Linux, use Terminal. Check that `dotnet --list-sdks` shows a version beginning with `10.0.`. If missing, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) for the machine doing the build, then reopen your terminal. This project was tested with SDK 10.0.405.

## 2. Ask your coding assistant

Attach the extracted source tree or open it in your coding assistant and paste this prompt.

> Read README.md and docs/BUILDING.md. Build the existing source and run the default test suite in an isolated folder. Preserve existing edits. Use .NET 10 to publish the self-contained Windows x64 app. Report failures, skips, the output path and SHA-256. Do not inspect personal files or credentials, sign in, publish, run live paid tests or start the screen-capturing self-test. If you cannot run Windows, say so. Leave the source unchanged unless I request changes.

## 3. Or run the commands yourself

Run one line at a time. Stop and investigate any nonzero exit code. If you usually set `AIGAMEMATE_HOME` or live test flags, start a fresh terminal with those overrides unset. Tests normally create an isolated profile.

```sh
dotnet --list-sdks
dotnet restore tests/GameMate.Tests
dotnet restore src/GameMate.App
dotnet test tests/GameMate.Tests -c Release --no-restore
dotnet publish src/GameMate.App -c Release -o out --no-restore
```

The default suite in this version reports **62 passed and 2 skipped**. A local stand-in for ChatGPT is compiled into the test folder. It is never bundled into the app. The file to run on a Windows x64 PC is `out/AI Game Mate.exe`. The separate debugging symbols can stay on the build machine. No installer or separate .NET runtime is needed on the player's PC.

To identify your build, use `Get-FileHash ".\out\AI Game Mate.exe" -Algorithm SHA256` in PowerShell, `shasum -a 256 "out/AI Game Mate.exe"` on macOS or `sha256sum "out/AI Game Mate.exe"` on Linux. The checksum is specific to your output. A renamed download can be called `AI-Game-Mate.exe`.

## 4. Optional offline speech check

This uses synthesized audio and local recognition. On first use it downloads the default voices and English recognition model. In a **new PowerShell window** at the project root, run the following. Close the window afterward so the profile override ends with it.

```powershell
$env:AIGAMEMATE_HOME = Join-Path $env:TEMP ("mate-speech-" + [guid]::NewGuid())
$env:LIVE_SPEECH = "1"
dotnet test tests/GameMate.Tests -c Release --filter "FullyQualifiedName~Voice_and_ears" --logger "console;verbosity=detailed"
```

For a Mac or Linux host, run this in the project directory.

```sh
AIGAMEMATE_HOME="$(mktemp -d)" LIVE_SPEECH=1 dotnet test tests/GameMate.Tests -c Release --filter "FullyQualifiedName~Voice_and_ears" --logger "console;verbosity=detailed"
```

The test checks the eight quick voices and any British voices already installed in that test profile. To check all twelve on Windows, use that same temporary profile to open the app, download the British pack on **Voice**, quit from the tray, then rerun the test without changing `AIGAMEMATE_HOME`.

## 5. Optional Windows desktop self-test

Use a signed-out Windows test desktop with no private windows or games open. Quit any running copy from the tray. The self-test sends a simulated F8, captures the desktop, saves screenshots, tests Windows encryption, downloads the speech packs and ChatGPT helper and uses a pretend AI on localhost port 48123. It requests a sign-in link and cancels before completing sign-in. A real microphone and a paid account are unnecessary.

In a new PowerShell window at the project root, run these commands.

```powershell
$run = Join-Path $env:TEMP ("mate-check-" + [guid]::NewGuid())
$env:AIGAMEMATE_HOME = Join-Path $run "profile"
$report = Join-Path $run "report"
$p = Start-Process ".\out\AI Game Mate.exe" -ArgumentList "--selftest", ('"' + $report + '"') -Wait -PassThru
Get-Content (Join-Path $report "report.txt")
$p.ExitCode
$run
```

Expect `ALL GOOD` and exit code `0`. Inspect the screenshots locally. The last command prints the temporary directory you can remove after inspection. Close the test terminal. Start the app normally from Explorer and manually verify the microphone, controller, multiple monitors, audio failure and provider sign-in with non-sensitive content. A Windows cross-build on a Mac does not exercise the Windows UI.

## 6. Optional paid or account-dependent checks

Only the account holder should sign in. The separate `LIVE_CHATGPT=1` test sends example questions and spends plan allowance. It needs a prepared, signed-in test profile and the helper. `LIVE_PICTURE` adds a real image if set. Leave both variables unset for the normal suite. Test each other provider through **Brain → Test it**, then check picture support with a harmless example on screen.

## If something fails

| Symptom | What to check |
| --- | --- |
| Project file missing | Start inside the extracted folder containing both `src` and `tests`. |
| SDK cannot target .NET 10 | Run `dotnet --version` in this folder. Install the SDK or check for a parent `global.json` selecting an older SDK. |
| Package restore fails | Check NuGet connectivity and retry the two restore commands. Keep the pinned package versions. |
| Local HTTP test fails | Check whether a firewall blocks loopback or another program owns the self-test port. |
| A download fails its fingerprint | Discard the failed download and retry. Keep the expected hash unchanged until the upstream file is verified. |
| No report appears | Check the temporary profile log if present and make sure the Windows desktop is interactive. |
| App runs but a feature fails | See [Troubleshooting](TROUBLESHOOTING.md). |

For distribution, review [third-party notices](../THIRD-PARTY.md) and [the license](../LICENSE). A local build does not publish anything. The checked-in Windows workflow builds on push or pull request and creates a release only for a matching version tag.
