# Build and run Translumo on Windows

These steps build the current Translumo desktop app and verify the Japanese-to-Chinese baseline. Open PowerShell in the clone root, the directory containing [Translumo.sln](../Translumo.sln).

## Install the build tools

Use Windows 10 version 2004 or later or Windows 11 on x64. Install the x64 .NET 8 SDK if `dotnet --list-sdks` does not show an 8.0 SDK. The SDK contains MSBuild and the .NET tools needed for this command-line build. [Microsoft's Windows installation instructions](https://learn.microsoft.com/dotnet/core/install/windows).

```powershell
winget install --id Microsoft.DotNet.SDK.8 --exact --architecture x64
```

Open a fresh PowerShell window and return to the clone root. Verify the SDK with `dotnet --list-sdks` and `dotnet --info`.

## Build and launch

Use **Release** for latency measurements. Use **Debug** for development and troubleshooting. Each configuration has a separate output directory.

```powershell
dotnet build .\Translumo.sln -c Release
dotnet build .\Translumo.sln -c Debug
```

The first build restores NuGet packages and runs [binaries_extract.bat](../binaries_extract.bat) to fetch and unpack the OCR assets. Allow access to NuGet and the GitHub release URL in the script. The prediction assets are used by the Windows OCR path. Build the solution so the [WPF prebuild target](../src/Translumo/Translumo.csproj#L151) receives `SolutionDir`.

After a successful build, launch the executable with its output folder as the working directory. Set `$configuration` to `Debug` to launch the Debug build. Exit any running Translumo instance from the system tray before switching builds. Translumo starts as a tray app.

```powershell
$configuration = 'Release'
$output = (Resolve-Path ".\src\Translumo\bin\$configuration\net8.0-windows10.0.19041.0\win-x64").Path
Start-Process -FilePath (Join-Path $output 'Translumo.exe') -WorkingDirectory $output
```

## Run the tests

Run the xUnit tests for automatic tutoring, filtering, and pacing from the clone root:

```powershell
dotnet test .\tests\Translumo.Learning.Tests\Translumo.Learning.Tests.csproj -c Release
```

## Recover from an OCR archive extraction loop

If the prebuild keeps printing `Zip missing or corrupted` after a successful download, stop it with **Ctrl+C**. If `ext_components` already contains `python`, `models\easyocr`, and `models\prediction`, reuse them and skip the download and extraction below.

```powershell
$assetUrl = 'https://github.com/ramjke/Translumo/releases/download/v.0.8.5/_components_v.1.0.0.zip'
curl.exe --fail --location --output components.zip $assetUrl
if ($LASTEXITCODE -ne 0) { throw 'OCR asset download failed' }

New-Item -ItemType Directory -Path .\ext_components -Force | Out-Null
tar.exe -xf components.zip -C ext_components
if ($LASTEXITCODE -ne 0) { throw 'OCR asset extraction failed' }
```

Copy the assets into the chosen configuration's output. The prebuild detects those directories on the next build.

```powershell
$configuration = 'Release'  # Set to 'Debug' to prepare the Debug build.
$output = ".\src\Translumo\bin\$configuration\net8.0-windows10.0.19041.0\win-x64"
New-Item -ItemType Directory -Path "$output\models" -Force | Out-Null
Copy-Item -LiteralPath '.\ext_components\python' -Destination $output -Recurse -Force -ErrorAction Stop
Copy-Item -LiteralPath '.\ext_components\models\easyocr', '.\ext_components\models\prediction' -Destination "$output\models" -Recurse -Force -ErrorAction Stop
dotnet build .\Translumo.sln -c $configuration
```

## Verify the OCR baseline

Open settings with **Ctrl+Alt+G** (or the tray menu) and enable Windows OCR for Japanese. If the recognizer is unavailable, add Japanese with the OCR capability in Windows **Settings → Time & language → Language & region**. Select Japanese as the source language and Chinese as the translation target.

Display an ordinary Japanese sentence in another window. Press **Ctrl+Alt+Space** and draw a rectangle around the sentence for a one-shot translation. The **OCR output** window shows the recognized lines before the translator returns. Drag the window by its header to move it. Show the translation chat with **Alt+T**.

For continuous translation, set the capture region with **Alt+S** and press the **grave accent** key to toggle processing. Change the displayed sentence and check for an update. These are the [default hotkeys](../src/Translumo/HotKeys/HotKeysConfiguration.cs#L9). Use the bindings shown in settings if your keyboard layout or configuration differs.

Press **Alt+Y** to show or hide the capture region preview. It outlines the selected area and slightly dims the rest of that display. Clicks and scrolling pass through, and the active window keeps keyboard focus. If you select a different region while the preview is visible, it updates to match.

In **Settings → Languages**, check one or more **Windows OCR languages** and select a translation language separately. Each checked language with an installed Windows OCR capability gets one pass per capture. To test the merge, check Japanese and English, select a region containing both, and compare the lines in **OCR output** with the screen. Windows OCR recognizers also read Latin text in every language pass, so the app drops lines that are not plausible for a selected language: Japanese, Chinese, Korean, and Russian require their script, while English, French, and Spanish are separated only when a line carries clues for another language. Isolated names or digits without clues may still pass, and the spaces Windows OCR inserts between Japanese and Chinese glyphs are removed.

If the build succeeds but launching or translating fails, look for logs under `Logs` in the output folder. A successful build verifies compilation and asset setup. The hotkey check verifies capture, OCR, and the configured translator.

For a Release latency baseline, time from pressing the one-shot hotkey to seeing the translation. Record the first capture and several follow-up captures using the same region size, OCR engine, and translation provider. Change the text between captures to avoid timing cached results. This end-to-end measurement includes translation provider and network latency.
