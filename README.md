# Civilian Engine Power (AuroraPatch mod)

**Targets Aurora C# 3.3.1.** (Dynamically locates the engine builder via IL scanning and string literals rather than hard-coded obfuscated names, and fails closed if the signature does not match.)

Base off a suggestion from the Aurora forums **Civilian shipping lines** are now locked to a **50% (`x0.5`) power modifier**, regardless of how many *Minimum Engine Power Modifier* technologies you have researched:

| Engine Designer | Vanilla Behavior | With Civilian Engine Power |
|---|---|---|
| **Civilian Shipping Lines** | Uses your lowest researched *Minimum Engine Power Modifier* (`x0.5` down to `x0.1`) | **Locked to `x0.5` (50%)** — stays fast and still qualifies as a commercial engine |
| **Player Designs** | Uses the modifier you pick in the Engine Designer | **Unchanged** |
| **NPR Designs** | Vanilla behavior | **Unchanged** |

> [!CAUTION]
> **Do not report bugs on a modded save file.** Never submit bug reports to the Aurora developer using a save file created or played with this (or any other) mod installed.

## What problem it solves

In vanilla Aurora, civilian shipping lines always design their engines using the **lowest** power modifier your empire has unlocked (starting at `x0.5`, then dropping to `x0.4`, `x0.3`, `x0.25`, `x0.2`, `x0.15`, and `x0.1` as you research *Minimum Engine Power Modifier* technologies). Lower modifiers mean slower engines—so ironically, researching better engine power tech makes your civilian shipping lines progressively slower and less profitable. Locking civilian designs to `x0.5` keeps shipping lines moving at full commercial speed without interfering with your own military or commercial ship designs.

## Install

1. Ensure **AuroraPatch** is already installed in your Aurora folder (providing `AuroraPatch.exe` and `0Harmony.dll`).
2. Download the release `.zip` and extract it into `<Aurora>\Patches\` so that `CivilianEnginePower.dll` sits inside `<Aurora>\Patches\CivilianEnginePower\`.
3. Launch Aurora via `AuroraPatch.exe` and check `AuroraPatch.log` for:
   ```text
   [CivilianEnginePower] Active on ... (the engine builder). Civilian shipping lines now design their engines at power modifier x0.5...

## Building from source

If you prefer to compile the mod yourself:

1. Ensure the **.NET Framework 4.8 targeting pack** and **.NET SDK** are installed.
2. Clone or download this repository, open a terminal in the project folder, and run:
   ```powershell
   dotnet build -c Release -p:AuroraRoot="C:\Path\To\Aurora"