# SotfModPack — Immortal + Double Loot (Sons of the Forest)

Mod pack personale per Sons of the Forest: rende il giocatore immortale e raddoppia tutto il loot raccolto.

## Contenuto

- **BepInEx 6.0.0-be.793 (Unity IL2CPP, win-x64)** — installato in `C:\Program Files (x86)\Steam\steamapps\common\Sons Of The Forest`
- **ImmortalDoubleLoot v1.0.0** — plugin custom in `BepInEx\plugins\ImmortalDoubleLoot.dll`
  - `GodMode = true`: blocca ogni danno al giocatore (patch su `Vitals.ApplyDamage`)
  - `LootMultiplier = 2`: raddoppia ogni item che entra nell'inventario (patch su `PlayerInventory.AddItem`)

## Configurazione

File: `BepInEx\config\com.simon.sotf.immortaldoubleloot.cfg` — modificabile con Blocco note mentre il gioco è chiuso.

## Uso

Avvia normalmente il gioco. Per disattivare temporaneamente: imposta `GodMode = false` e/o `LootMultiplier = 1` nel config.

## Sorgenti (questa cartella)

- `ImmortalDoubleLoot\` — progetto C# del plugin. Ricompila con:
  ```
  $env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
  cd SotfModPack\ImmortalDoubleLoot
  dotnet build     # copia automaticamente la DLL nel gioco
  ```
- `Inspector\` — tool di analisi degli assembly interop usato per trovare i metodi di gioco.
- `downloads\` — archivio BepInEx originale.

## Note

- Il gioco è IL2CPP: gli assembly in `BepInEx\interop\` sono generati da BepInEx al primo avvio. Se il gioco riceve un grosso aggiornamento, riavvia il gioco una volta (gli interop si rigenerano) e ricompila il plugin se le firme sono cambiate.
- Multiplayer: il mod è pensato per single player; l'host ha il potere di decisione sui valori.
- Per rimuovere il mod: elimina `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `dotnet\` e la cartella `BepInEx\` dalla cartella del gioco.
