# KittyDy0 Launcher for macOS

Version 6.0.1 · Native macOS GUI for Intel and Apple Silicon.

This repository builds the macOS app using Avalonia UI and reuses the cross-platform launcher core in KittyDy0Launcher.Core.

## Supported Macs

| Mac processor | Runtime identifier | Artifact |
|---|---|---|
| Apple Silicon (M1/M2/M3/M4 and later) | osx-arm64 | KittyDy0Launcher-macOS-osx-arm64-6.0.1.dmg |
| Intel | osx-x64 | KittyDy0Launcher-macOS-osx-x64-6.0.1.dmg |

The two builds run on matching GitHub-hosted macOS architectures. They are separate native builds, not one universal binary.

## Included in the initial GUI port

- Native Avalonia desktop window (does not open Terminal).
- Minecraft release version catalog.
- Multiple isolated instances.
- Offline and Microsoft/Xbox sign-in.
- Java 21 installer and automatic Java resolution when launching.
- Modrinth MRPACK, CurseForge ZIP, and ordinary modpack ZIP import.
- Fabric, Quilt, Forge and NeoForge loader installation through the shared core.
- Per-instance game folder and progress/log view.
- Optional quick-join to kittydy0.online.

CurseForge mod file downloads require a CurseForge API key in config.json. Do not commit or share that key.

## Not yet at full Windows feature parity

This is the first native macOS GUI pass, not a complete replacement for every Windows WPF screen. The following areas still need separate macOS UI work:

- Ely.by sign-in and account management.
- In-app Modrinth/CurseForge mod browser and mod management.
- Advanced appearance controls, glass/refraction effects and custom backgrounds.
- File association for double-clicking MRPACK files, plus full macOS app lifecycle polish.
- Windows-specific Sunrise/Horizon utilities and related integrations.

## Build locally

Requires .NET 8 SDK and macOS.

\`\`\`bash
dotnet restore KittyDy0Launcher.Gui/KittyDy0Launcher.Gui.csproj
dotnet run --project KittyDy0Launcher.Gui/KittyDy0Launcher.Gui.csproj
\`\`\`

Publish Apple Silicon:

\`\`\`bash
dotnet publish KittyDy0Launcher.Gui/KittyDy0Launcher.Gui.csproj -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true
\`\`\`

Publish Intel:

\`\`\`bash
dotnet publish KittyDy0Launcher.Gui/KittyDy0Launcher.Gui.csproj -c Release -r osx-x64 --self-contained true -p:PublishSingleFile=true
\`\`\`

## GitHub Actions

Push to main or port/**, or run Build KittyDy0 Launcher for macOS manually. Each architecture produces a DMG and ZIP artifact.

## Signing and notarization

CI currently applies an ad-hoc signature for build-integrity verification. It does not use an Apple Developer ID certificate and does not notarize the app. A public release intended for frictionless Gatekeeper installation still needs signing and notarization credentials configured as GitHub Actions secrets.

## Data location

Launcher data is stored in:
~/Library/Application Support/KittyDy0Launcher

Existing instance data and downloaded Java remain separate from the app bundle.
