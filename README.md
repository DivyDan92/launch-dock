# Launch Dock

A Windows app launcher: one desktop shortcut opens a grid of your apps, grouped how you like.
C# / .NET 10 / WPF.

## Download

Get `LaunchDock.exe` (or the zip) from [Releases](https://github.com/DivyDan92/launch-dock/releases/latest).
Run it once and it installs itself to `%LocalAppData%\Programs\Launch Dock`.

## Updates

The app checks this repo's latest GitHub Release once a day (and from Settings › About › Check for updates).
If the release's tag is newer than the running version, it asks the user, downloads the release's
`LaunchDock.exe` asset (or a `LaunchDock*.zip` holding it), and installs it over the old copy.

To ship a new version:

1. Bump `<Version>` in `src/LaunchDock/LaunchDock.csproj` (e.g. `1.2.0`).
2. Write the release notes in `notes/v1.2.0.md` (they're shown in the update prompt).
3. Commit, then push a tag: `git tag v1.2.0 && git push origin v1.2.0`.
   The Release workflow builds `LaunchDock.exe` and publishes the GitHub Release.

## Build

`dotnet publish src/LaunchDock -c Release -o out` (builds on Windows, or on Linux thanks to `EnableWindowsTargeting`).
Produces a single self-contained `LaunchDock.exe`.
