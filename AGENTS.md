# Agent instructions

## Build and test
No separate build step: a test run compiles the project first. Run headless from PowerShell. The branches use different Unity versions, so the commands read the version from the project:
  ```powershell
  $P = "<full path of your checkout or worktree>"
  $V = ((Get-Content "$P\ProjectSettings\ProjectVersion.txt" -TotalCount 1) -split " ")[1]
  $U = "C:\Program Files\Unity\Hub\Editor\$V\Editor\Unity.exe"
  & $U -batchmode -nographics -projectPath $P -runTests -testPlatform EditMode -assemblyNames BabinikuGPS.Tests.EditMode -testResults "$P\Logs\editmode.xml" -logFile "$P\Logs\editmode.log" | Out-Null
  & $U -batchmode -nographics -projectPath $P -runTests -testPlatform PlayMode -assemblyNames BabinikuGPS.Tests.PlayMode -testResults "$P\Logs\playmode.xml" -logFile "$P\Logs\playmode.log" | Out-Null
  ```
- Keep `-assemblyNames`: without it the Mapbox SDK's own tests run too, and some of them fail.
- Before a PlayMode run, back up `%USERPROFILE%\AppData\LocalLow\DefaultCompany\BabinikuGPSLEAN\playerData.json` (your local save).
- `| Out-Null` makes PowerShell wait for Unity to exit. Read the result from the `<test-run ...>` line in the XML and compile errors (`error CS`) from the log. `Logs/` is git-ignored.
- The project must not be open in the Editor during a run. The batch commands above are headless; ask Stan before launching the interactive Editor or any other GUI app.

## Obsidian vault
Stan keeps project context in an Obsidian vault.
- Rules for all agents: C:\Users\arkht\Documents\Kidian\AGENTS.md
- This project's notes: C:\Users\arkht\Documents\Kidian\Projects\BabinikuGPS\BabinikuGPS Overview.md
- At session start, read the rules and this project's `BabinikuGPS Overview.md`. At the end (or when Stan says "wrap up"), follow the wrap-up steps in the vault's `AGENTS.md`.
- If that path doesn't exist (a cloud session without Stan's PC), skip this unless Stan asks you to use the vault. Then clone https://github.com/Hoshia05/Kidian and follow its `AGENTS.md`.
