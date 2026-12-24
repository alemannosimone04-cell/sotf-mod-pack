<div align="center">

# 🌲 Immortal Double Loot

**Sons of the Forest mod pack — stay immortal, multiply your loot**

![Game](https://img.shields.io/badge/game-Sons%20of%20the%20Forest-2ea44f?logo=steam)
![BepInEx](https://img.shields.io/badge/loader-BepInEx%206%20(IL2CPP)-bc4c00)
![.NET](https://img.shields.io/badge/build-.NET%208%20SDK-512bd4?logo=dotnet)
![License](https://img.shields.io/badge/use-private-8b949e)

</div>

---

## ✨ Features

| Feature | Description |
|---------|-------------|
| 🛡️ **Immortality** | Health snaps back to max **every frame** — enemies, falls, fire and starvation can't kill you |
| 💰 **Loot ×3** | Every item you pick up gets **tripled** — food, ammo, materials, medicine |
| 🚫 **Smart filter** | Guns, torches, clothes, armor and unique items are **never** duplicated |

> ⚠️ **Don't go overboard**: the loot module hooks the game's internal events with an
> anti-recursion guard — stable, but if anything behaves oddly in multiplayer, drop back
> to ×1 from the config file (see below).

---

## 📦 Installation

### 1. BepInEx (once)

You need the **IL2CPP x64** build compatible with this game:

1. Download the [`BepInExPack IL2CPP 6.0.667`](https://thunderstore.io/c/sons-of-the-forest/p/BepInEx/BepInExPack_IL2CPP/) package (build ≥ 667 — **not** the newest bleeding-edge builds: their native hooker doesn't attach to this game)
2. Extract the contents of `BepInExPack/` into the game folder:
   ```
   C:\Program Files (x86)\Steam\steamapps\common\Sons Of The Forest\
   ```
3. In `doorstop_config.ini`, make the three paths **absolute** (`target_assembly`, `coreclr_path`, `corlib_dir`) — with Steam the working directory changes and relative paths fail silently
4. Launch the game once: it generates the `BepInEx/interop/` assemblies (needed to build the plugin)

### 2. The plugin

Copy `ImmortalDoubleLoot.dll` into `BepInEx/plugins/` — you'll find a compiled copy in
`ImmortalDoubleLoot/bin/Debug/net6.0/` (or build it yourself, see below).

### 3. Launch the game

> 💡 **Important**: launch the game **directly from the executable** (or via a `.bat` that
> `cd`s into the game folder before `start`). With some setups, launching through Steam's
> "Play" button prevents Doorstop from starting, so the mod never loads. If the log lacks the
> line `Immortal Double Loot v... caricato`, the mod isn't in.

Check `BepInEx/LogOutput.log` for:
```
Immortal Double Loot v... caricato. GodMode=True, LootMultiplier=3
```

---

## ⚙️ Configuration

File: `BepInEx/config/com.simon.sotf.immortaldoubleloot.cfg` *(edit while the game is closed)*

```ini
[General]

## Immortality on/off
GodMode = true

## Loot multiplier (2 = double, 3 = triple, 1 = disabled)
LootMultiplier = 3
```

**Never** duplicated: guns/firearms, torches, clothes, armor, unique items and blueprints.

---

## 🔨 Building from source

```powershell
# requires the .NET 8 SDK (a portable install in ~/.dotnet works too)
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
cd ImmortalDoubleLoot
dotnet build
```

The `DeployToGame` target automatically copies the DLL into the game's `BepInEx/plugins/`
folder (configured via `<GameDir>` in the `.csproj`).

> ⚠️ Close the game before building, or the DLL copy will fail.

---

## 🧰 Project layout

```
├── ImmortalDoubleLoot/     # the BepInEx plugin
│   ├── Mod.cs              # god mode (health clamped every frame) + loot ×N via ItemsAddedEvent
│   └── ImmortalDoubleLoot.csproj
├── Inspector/              # tool for exploring the game's IL2CPP interop assemblies
│   └── Program.cs          # type/method/signature listing (handy to find patch targets)
└── README.md
```

### How it works (in two lines)

The game is **IL2CPP**, so no Harmony on native hooks (in this title they simply don't fire).
The plugin injects a component into the game world that:

1. **God mode** — clamps `Vitals.SetHealth(GetMaxHealth())` every frame, without touching the damage logic
2. **Loot ×N** — subscribes to `ItemInstanceManager.ItemsAddedEvent` and re-adds the item with
   `TryAddItems(id, amount × N, suppressCallback: true)` — the anti-recursion flag is essential
   (without it the event feeds itself and crashes the game)

---

## 🧪 Lessons learned (if you want to extend it)

- ❌ **Never create `Light`/`HDAdditionalLightData` at runtime**: this game's HDRP crashes natively (no dump, "unknown" module)
- ❌ Native Harmony/detours: they *register* but **never intercept** game code — use injected components (`ClassInjector` + `AddComponent`) and game events instead
- ✅ To find methods and signatures, point the `Inspector/` project at `BepInEx/interop/`
- ⚠️ In multiplayer the inventory is replicated: aggressive multipliers can desync the session

---

<div align="center">

*Made with 🔪 and tri-collected sticks*

</div>
