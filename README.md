<div align="center">

# 🌲 Immortal Double Loot

**Mod pack per Sons of the Forest — immortale e loot moltiplicato**

![Game](https://img.shields.io/badge/game-Sons%20of%20the%20Forest-2ea44f?logo=steam)
![BepInEx](https://img.shields.io/badge/loader-BepInEx%206%20(IL2CPP)-bc4c00)
![.NET](https://img.shields.io/badge/build-.NET%208%20SDK-512bd4?logo=dotnet)
![License](https://img.shields.io/badge/uso-privato-8b949e)

*Immagina la sgargiante isla • Single player & co-op*

</div>

---

## ✨ Cosa fa

| Feature | Descrizione |
|---------|-------------|
| 🛡️ **Immortalità** | La salute torna al massimo **a ogni frame**: nemici, cadute, fuoco e fame non ti uccidono più |
| 💰 **Loot ×3** | Ogni oggetto raccolto viene **triplicato** — cibo, munizioni, materiali, medicine |
| 🚫 **Filtro intelligente** | Pistole, torce, vestiti, armature e oggetti unici **non** vengono duplicati |

> ⚠️ **Sconsigliato l'abuso**: il modulo loot usa gli eventi interni del gioco con guardia
> anti-ricorsione — stabile, ma se noti comportamenti strani nel multiplayer, torna a ×1
> dal file di configurazione (vedi sotto).

---

## 📦 Installazione

### 1. BepInEx (una sola volta)

Serve la build **IL2CPP per x64** compatibile con questo gioco:

1. Scarica il pacchetto [`BepInExPack IL2CPP 6.0.667`](https://thunderstore.io/c/sons-of-the-forest/p/BepInEx/BepInExPack_IL2CPP/) (build ≥ 667, **non** le bleeding-edge recentissime: il loro hooker nativo non aggancia questo gioco)
2. Estrai il contenuto di `BepInExPack/` nella cartella del gioco:
   ```
   C:\Program Files (x86)\Steam\steamapps\common\Sons Of The Forest\
   ```
3. In `doorstop_config.ini` rendi **assoluti** i tre percorsi (`target_assembly`, `coreclr_path`, `corlib_dir`) — con Steam il percorso di lavoro cambia e i percorsi relativi fanno silently-fail
4. Avvia il gioco una volta: genera gli assembly `BepInEx/interop/` (necessari per compilare il plugin)

### 2. Il plugin

Copia `ImmortalDoubleLoot.dll` in `BepInEx/plugins/` — lo trovi già compilato in `ImmortalDoubleLoot/bin/Debug/net6.0/` (o compila tu, vedi sotto).

### 3. Avvia il gioco

> 💡 **Importante**: avvia il gioco **direttamente dall'eseguibile** (o con un `.bat` che fa `cd` nella cartella del gioco prima dello `start`). In alcune configurazioni l'avvio tramite il pulsante "Gioca" di Steam fa sì che Doorstop non parta e il mod non si carichi. Se nel log manca la riga `Immortal Double Loot v... caricato`, il mod non è dentro.

Verifica in `BepInEx/LogOutput.log`:
```
Immortal Double Loot v... caricato. GodMode=True, LootMultiplier=3
```

---

## ⚙️ Configurazione

File: `BepInEx/config/com.simon.sotf.immortaldoubleloot.cfg` *(modifica a gioco chiuso)*

```ini
[General]

## Immortalità on/off
GodMode = true

## Moltiplicatore loot (2 = doppio, 3 = triplo, 1 = disattivato)
LootMultiplier = 3
```

Non duplicati **mai**: pistole/armi da fuoco, torce, vestiti, armature, oggetti unici e progetti.

---

## 🔨 Compilare dai sorgenti

```powershell
# richiede .NET 8 SDK (anche portable in ~/.dotnet va bene)
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
cd ImmortalDoubleLoot
dotnet build
```

Il target `DeployToGame` copia automaticamente la DLL in `BepInEx/plugins/` del gioco
(configurato via `<GameDir>` nel `.csproj`).

> ⚠️ Chiudi il gioco prima di compilare, altrimenti la copia della DLL fallisce.

---

## 🧰 Struttura del progetto

```
├── ImmortalDoubleLoot/     # il plugin BepInEx
│   ├── Mod.cs              # god mode (salute clampata a ogni frame) + loot ×N via ItemsAddedEvent
│   └── ImmortalDoubleLoot.csproj
├── Inspector/              # tool per esplorare gli assembly interop IL2CPP del gioco
│   └── Program.cs          # listing tipi/metodi/firme (utile per trovare i target delle patch)
└── README.md
```

### Come funziona (in due righe)

Il gioco è **IL2CPP**, quindi niente Harmony sugli hook nativi (in questo titolo non scattano).
Il plugin inietta un componente nel mondo di gioco che:

1. **God mode** — clamp `Vitals.SetHealth(GetMaxHealth())` a ogni frame, senza toccare la logica dei danni
2. **Loot ×N** — si iscrive a `ItemInstanceManager.ItemsAddedEvent` e ri-aggiunge l'oggetto con
   `TryAddItems(id, amount × N, suppressCallback: true)` — il flag anti-ricorsione è essenziale
   (senza, l'evento si autoalimenta e crasha il gioco)

---

## 🧪 Lezioni imparate (per chi volesse estenderlo)

- ❌ **Non creare mai `Light`/`HDAdditionalLightData` a runtime**: l'HDRP di questo gioco crasha in modo nativo (crash senza dump, modulo "unknown")
- ❌ Harmony/detour nativi: si *registrano* ma **non intercettano** il codice di gioco — usare componenti iniettati (`ClassInjector` + `AddComponent`) ed eventi di gioco
- ✅ Per trovare metodi e firme usa il progetto `Inspector/` puntato su `BepInEx/interop/`
- ⚠️ In multiplayer l'inventario è replicato: moltiplicatori aggressivi possono disallineare la sessione

---

<div align="center">

*Made with 🔪 and tri-collected sticks*

</div>
