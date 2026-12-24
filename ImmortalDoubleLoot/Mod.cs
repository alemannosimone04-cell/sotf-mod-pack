using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using TheForest.Items.Inventory;
using Sons.Inventory;
using UnityEngine;

namespace ImmortalDoubleLoot;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public class ImmortalDoubleLootPlugin : BasePlugin
{
    public const string PluginGuid = "com.simon.sotf.immortaldoubleloot";
    public const string PluginName = "Immortal Double Loot";
    public const string PluginVersion = "3.0.0";

    internal static ConfigEntry<bool> GodMode;
    internal static ConfigEntry<int> LootMultiplier;
    internal static ConfigEntry<bool> OneShot;
    internal static ConfigEntry<bool> InfiniteItems;
    internal static ConfigEntry<bool> InfiniteStamina;
    internal static ConfigEntry<int> MaxCarry;
    internal static ConfigEntry<bool> InstantBuild;
    internal static ConfigEntry<bool> AutoPickup;
    internal static ConfigEntry<float> AutoPickupRadius;
    internal static ConfigEntry<bool> LogMagnet;
    internal static ConfigEntry<bool> DebugLog;
    internal static ConfigEntry<bool> NightVision;
    internal static ConfigEntry<float> NightVisionIntensity;
    internal static new ManualLogSource Log;

    internal static UnityEngine.Light NvLight;
    internal static bool NvOn = true;
    internal static bool NvLogged = false;

    internal static ItemInstanceManager SubscribedManager = null;
    internal static System.Action<int, int> LootHandler = null;
    internal static System.Action<int, int> ItemsRemovedHandler = null;
    internal static Sons.Crafting.Structures.StructureCraftingSystem CraftSystem = null;
    // Guardia anti-ricorsione: TryAddItems rilancia ItemsAddedEvent, senza questa
    // guardia l'handler si riattiva da solo all'infinito e crasha il gioco.
    internal static bool HandlingLoot = false;
    internal static bool RestoringItems = false;

    public override void Load()
    {
        ImmortalDoubleLootPlugin.Log = base.Log;
        GodMode = Config.Bind("General", "GodMode", true, "Se true, il giocatore non subisce mai danni (immortale). Toggle nel menu (F5).");
        LootMultiplier = Config.Bind("General", "LootMultiplier", 3, "Moltiplicatore di loot raccolto (3 = triplo). Slider nel menu (F5).");
        OneShot = Config.Bind("General", "OneShot", false, "Se true, qualsiasi danno inflitto ai nemici li uccide all'istante. Toggle nel menu (F1).");
        InfiniteItems = Config.Bind("General", "InfiniteItems", true, "Se true, gli oggetti consumati/usati non vengono consumati (inventario infinito). Toggle nel menu (F1).");
        InfiniteStamina = Config.Bind("General", "InfiniteStamina", true, "Se true, la stamina resta sempre al massimo. Toggle nel menu (F1).");
        MaxCarry = Config.Bind("General", "MaxCarry", 2000, "Massimo di oggetti portabili per tipo (default 2000). Regolabile nel menu (F1).");
        InstantBuild = Config.Bind("General", "InstantBuild", true, "Se true, le strutture si costruiscono istantaneamente appena piazzate. Toggle nel menu (F1).");
        AutoPickup = Config.Bind("General", "AutoPickup", true, "Se true, raccoglie automaticamente gli oggetti vicini (raggio AutoPickupRadius). Toggle nel menu (F1).");
        AutoPickupRadius = Config.Bind("General", "AutoPickupRadius", 12f, "Raggio di auto-raccolta in metri.");
        LogMagnet = Config.Bind("General", "LogMagnet", true, "Se true, i tronchi a terra vicini vengono attratti verso il giocatore. Toggle nel menu (F1).");
        DebugLog = Config.Bind("General", "DebugLog", true, "Logga eventi loot, one-shot e visione notturna.");
        NightVision = Config.Bind("Visione", "NightVision", false, "DISABILITATA: le luci create a runtime crashano l'HDRP di questo gioco.");
        NightVisionIntensity = Config.Bind("Visione", "NightVisionIntensity", 2000f, "Intensita' luce visione notturna (lumen).");

        // Niente Harmony: componente iniettato direttamente nel mondo di gioco
        ClassInjector.RegisterTypeInIl2Cpp<ModTicker>();
        var go = new GameObject("ImmortalDoubleLootTicker");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<ModTicker>();

        Log.LogInfo($"{PluginName} v{PluginVersion} caricato (con mod menu F5). GodMode={GodMode.Value}, LootMultiplier={LootMultiplier.Value}, OneShot={OneShot.Value}");
    }
}

// Componente che gira ogni frame dentro il gioco (niente detour nativi)
public class ModTicker : MonoBehaviour
{
    public ModTicker(IntPtr ptr) : base(ptr) { }

    private float _nextManagerCheck = 0f;

    // stato per l'one-shot: ultima vita vista per ogni nemico
    private Dictionary<IntPtr, float> _lastHealth = new();
    private float _nextOneShotScan = 0f;

    private void Update()
    {
        // IMMORTALITA' + DOPPIO-TRIPLO LOOT (solo consumabili, mai armi/torce/equip)
        if (ImmortalDoubleLootPlugin.GodMode.Value)
        {
            try
            {
                var vitals = TheForest.Utils.LocalPlayer.Vitals;
                if (vitals != null && vitals.GetHealth() < vitals.GetMaxHealth())
                    vitals.SetHealth(vitals.GetMaxHealth());
            }
            catch { }
        }

        EnsureLootSubscription();
    }

    // Sistema di costruzione: InstantBuild (come il modo creativo del gioco)
    private float _nextCraftCheck = 0f;

    private void EnsureCraftSystem()
    {
        try
        {
            var cs = ImmortalDoubleLootPlugin.CraftSystem;
            // ri-trova se non esiste o e' stato distrutto al cambio di scena
            if (cs == null || !cs)
            {
                if (Time.time < _nextCraftCheck) return;
                _nextCraftCheck = Time.time + 2f;
                cs = UnityEngine.Object.FindObjectOfType<Sons.Crafting.Structures.StructureCraftingSystem>();
                if (cs == null) return;
                ImmortalDoubleLootPlugin.CraftSystem = cs;
                ImmortalDoubleLootPlugin.Log.LogInfo("[Build] StructureCraftingSystem trovato");
            }

            // applica ogni frame: il gioco potrebbe resettarlo
            ImmortalDoubleLootPlugin.CraftSystem.InstantBuild = ImmortalDoubleLootPlugin.InstantBuild.Value;
        }
        catch (Exception ex)
        {
            if (ImmortalDoubleLootPlugin.DebugLog.Value && Time.frameCount % 600 == 0)
                ImmortalDoubleLootPlugin.Log.LogError($"[Build] errore: {ex.Message}");
        }
    }

    // Iscrive l'evento ItemsAdded dell'inventario (ogni volta che l'istanza manager cambia)
    private static int _lastAppliedMax = -1;

    private void EnsureLootSubscription()
    {
        try
        {
            if (Time.time < _nextManagerCheck) return;
            _nextManagerCheck = Time.time + 2f;

            var inv = UnityEngine.Object.FindObjectOfType<PlayerInventory>();
            if (inv == null) return;
            var mgr = inv._itemInstanceManager;
            if (mgr == null) return;

            // Limite di trasporto: riapplica se il manager cambia o se il valore cambia dal menu
            if (!ReferenceEquals(mgr, ImmortalDoubleLootPlugin.SubscribedManager) || _lastAppliedMax != ImmortalDoubleLootPlugin.MaxCarry.Value)
                ApplyMaxCounts(mgr);

            if (ReferenceEquals(mgr, ImmortalDoubleLootPlugin.SubscribedManager)) return;

            ImmortalDoubleLootPlugin.SubscribedManager = mgr;
            System.Action<int, int> handler = (itemId, amount) =>
            {
                // se l'evento arriva dal nostro stesso TryAddItems, ignora
                if (ImmortalDoubleLootPlugin.HandlingLoot) return;
                ImmortalDoubleLootPlugin.HandlingLoot = true;
                try
                {
                    int mult = ImmortalDoubleLootPlugin.LootMultiplier.Value;
                    if (mult <= 1 || amount <= 0) return;

                    // Non duplicare armi/tools/equip (pistola, binocolo, ecc.)
                    var item = Sons.Items.Core.ItemDatabaseManager.ItemById(itemId);
                    if (item != null && LootFilter.IsEquipment(item))
                    {
                        if (ImmortalDoubleLootPlugin.DebugLog.Value)
                            ImmortalDoubleLootPlugin.Log.LogInfo($"[LootEvent] id={itemId} e' equip/arma -> niente duplicazione");
                        return;
                    }

                    if (ImmortalDoubleLootPlugin.DebugLog.Value)
                        ImmortalDoubleLootPlugin.Log.LogInfo($"[LootEvent] id={itemId} amount={amount} -> x{mult}");
                    var m = ImmortalDoubleLootPlugin.SubscribedManager;
                    // aggiungi l'extra (amount * (mult-1)) per non contare due volte l'originale
                    m?.TryAddItems(itemId, amount * (mult - 1), true);
                }
                catch (Exception ex)
                {
                    if (ImmortalDoubleLootPlugin.DebugLog.Value)
                        ImmortalDoubleLootPlugin.Log.LogError($"[LootEvent] errore: {ex.Message}");
                }
                finally
                {
                    ImmortalDoubleLootPlugin.HandlingLoot = false;
                }
            };
            ImmortalDoubleLootPlugin.LootHandler = handler;
            mgr.ItemsAddedEvent += handler;

            // Inventario infinito: quando un oggetto viene rimosso (consumato/usato),
            // lo re-inseriamo. RestoringItems evita che il loot handler moltiplichi
            // il ripristino e che il ripristino si ri-attivi da solo.
            System.Action<int, int> removedHandler = (itemId, amount) =>
            {
                try
                {
                    if (ImmortalDoubleLootPlugin.RestoringItems) return;
                    if (!ImmortalDoubleLootPlugin.InfiniteItems.Value || amount <= 0) return;
                    // Ripristina SOLO i consumabili (cibo, bevande, munizioni, medicine):
                    // ripristinare armi/tools causerebbe duplicati (equip, casse, ecc.)
                    var item = Sons.Items.Core.ItemDatabaseManager.ItemById(itemId);
                    bool isConsumable = item != null
                        && !LootFilter.IsEquipment(item)
                        && (item.HasType(Sons.Items.Core.Types.Edible)
                            || item.HasType(Sons.Items.Core.Types.Ammo)
                            || item.HasType(Sons.Items.Core.Types.Projectile));
                    if (!isConsumable) return;
                    ImmortalDoubleLootPlugin.RestoringItems = true;
                    ImmortalDoubleLootPlugin.HandlingLoot = true;
                    var m = ImmortalDoubleLootPlugin.SubscribedManager;
                    if (ImmortalDoubleLootPlugin.DebugLog.Value)
                        ImmortalDoubleLootPlugin.Log.LogInfo($"[InfiniteItems] id={itemId} amount={amount} ripristinato");
                    m?.TryAddItems(itemId, amount, true);
                }
                catch (Exception ex)
                {
                    if (ImmortalDoubleLootPlugin.DebugLog.Value)
                        ImmortalDoubleLootPlugin.Log.LogError($"[InfiniteItems] errore: {ex.Message}");
                }
                finally
                {
                    ImmortalDoubleLootPlugin.RestoringItems = false;
                    ImmortalDoubleLootPlugin.HandlingLoot = false;
                }
            };
            ImmortalDoubleLootPlugin.ItemsRemovedHandler = removedHandler;
            mgr.ItemsRemovedEvent += removedHandler;

            ImmortalDoubleLootPlugin.Log.LogInfo($"[Loot] Iscritto a ItemsAddedEvent e ItemsRemovedEvent di un nuovo ItemInstanceManager");
        }
        catch (Exception ex)
        {
            if (ImmortalDoubleLootPlugin.DebugLog.Value)
                ImmortalDoubleLootPlugin.Log.LogError($"[Loot] subscribe errore: {ex.Message}");
        }
    }

    private void ApplyMaxCounts(ItemInstanceManager mgr)
    {
        try
        {
            var items = Sons.Items.Core.ItemDatabaseManager.Items;
            int max = ImmortalDoubleLootPlugin.MaxCarry.Value;
            int n = 0;
            foreach (var it in items)
            {
                try { mgr.SetItemMaxCount(it.Id, max); n++; }
                catch { }
            }
            _lastAppliedMax = max;
            ImmortalDoubleLootPlugin.Log.LogInfo($"[MaxCarry] limite di trasporto impostato a {max} su {n} tipi di oggetto");
        }
        catch (Exception ex)
        {
            ImmortalDoubleLootPlugin.Log.LogError($"[MaxCarry] errore: {ex.Message}");
        }
    }

    private void OnGUI()
    {
        // IMGUI non renderizzato dall'HDRP del gioco: il menu e' uGUI (vedi UguiMenu)
    }
}

// Vero se l'item e' equip/arma/abbigliamento/unici: non va moltiplicato
internal static class LootFilter
{
    internal static bool IsEquipment(Sons.Items.Core.ItemData item)
    {
        try
        {
            // Escludiamo SOLO: pistole/armi da fuoco, torce, vestiti/armature, oggetti unici.
            // NIENTE esclusioni per flag Weapon/Axe: i bastoncini sono flaggati "Weapon" dal
            // gioco (si usano per colpire) ma vanno moltiplicati!
            string name = item.Name;
            if (!string.IsNullOrEmpty(name))
            {
                string n = name.ToLowerInvariant();
                if (n.Contains("torch") || n.Contains("torcia")) return true; // torce: mai duplicare
            }

            return item.HasType(Sons.Items.Core.Types.RangedWeapon)   // pistole/fucili
            || item.HasType(Sons.Items.Core.Types.Clothing)
            || item.HasType(Sons.Items.Core.Types.Armor)
            || item.HasType(Sons.Items.Core.Types.UniqueItem)
            || item.HasType(Sons.Items.Core.Types.StructureBlueprint)
            || item.MaxAmount <= 1; // oggetti unici non impilabili (sicurezza extra)
        }
        catch { return true; } // in dubbio, non duplicare
    }
}

// Auto-raccolta: raccoglie automaticamente i PickUp vicini (salta armi/equip e oggetti unici)
internal static class AutoPickupSystem
{
    private static float _nextScan = 0f;

    internal static void Tick()
    {
        try
        {
            if (!ImmortalDoubleLootPlugin.AutoPickup.Value) return;
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 0.5f;

            var player = TheForest.Utils.LocalPlayer.Transform;
            if (player == null) return;
            var mgr = ImmortalDoubleLootPlugin.SubscribedManager;
            if (mgr == null) return;

            var pos = player.position;
            float radius = ImmortalDoubleLootPlugin.AutoPickupRadius.Value;
            float r2 = radius * radius;

            var all = UnityEngine.Object.FindObjectsOfType<Sons.Gameplay.PickUp>();
            if (all == null) return;

            foreach (var p in all)
            {
                try
                {
                    if (p == null || p.Used || p.ForceDisabled) continue;
                    if (!p.CanPlayerGather()) continue;
                    if ((p.transform.position - pos).sqrMagnitude > r2) continue;

                    var data = p.GetItemData();
                    if (data == null) continue;
                    // salta armi/equip e oggetti unici (mod armi, ecc.)
                    if (LootFilter.IsEquipment(data) || data.EachInstanceIsUnique) continue;

                    mgr.TryAddItems(data.Id, 1, true); // il loot multiplier x3 scatta da solo via evento
                    p.Used = true;
                    p.gameObject.SetActive(false);
                    if (ImmortalDoubleLootPlugin.DebugLog.Value)
                        ImmortalDoubleLootPlugin.Log.LogInfo($"[AutoPickup] id={data.Id} raccolto automaticamente");
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            if (ImmortalDoubleLootPlugin.DebugLog.Value && Time.frameCount % 600 == 0)
                ImmortalDoubleLootPlugin.Log.LogError($"[AutoPickup] errore: {ex.Message}");
        }
    }
}

// Tronchi magnetici: i tronchi sciolti a terra vicino vengono spostati accanto al giocatore
internal static class LogMagnetSystem
{
    private static float _nextScan = 0f;

    internal static void Tick()
    {
        try
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 0.6f;

            var player = TheForest.Utils.LocalPlayer.Transform;
            if (player == null) return;
            var pos = player.position;
            float radius = 30f;
            float r2 = radius * radius;

            var all = UnityEngine.Object.FindObjectsOfType<Rigidbody>();
            if (all == null) return;

            int moved = 0;
            foreach (var rb in all)
            {
                try
                {
                    if (rb == null || rb.isKinematic) continue;
                    var t = rb.transform;
                    // solo tronchi sciolti: non parentati (non in mano/slitte/strutture) e di nome "Log"
                    if (t.parent != null) continue;
                    var n = t.name;
                    if (n.IndexOf("log", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if ((t.position - pos).sqrMagnitude > r2) continue;
                    if ((t.position - pos).sqrMagnitude < 4f) continue; // gia' vicini

                    t.position = pos + player.forward * 2.5f + new Vector3((moved % 3) - 1f, 0f, (moved / 3) % 2 - 0.5f) * 1.2f;
                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    moved++;
                    if (moved >= 20) break;
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            if (ImmortalDoubleLootPlugin.DebugLog.Value && Time.frameCount % 600 == 0)
                ImmortalDoubleLootPlugin.Log.LogError($"[LogMagnet] errore: {ex.Message}");
        }
    }
}

// One-shot: quando un nemico subisce qualsiasi danno (vita calata dall'ultima scansione),
// gli viene inflitto danno letale -> muore con la pipeline di morte normale del gioco.
internal static class OneShotSystem
{
    internal static void Tick(ref Dictionary<IntPtr, float> lastHealth, ref float nextScan)
    {
        try
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.4f;

            var playerVitals = TheForest.Utils.LocalPlayer.Vitals;
            IntPtr playerPtr = playerVitals != null ? playerVitals.Pointer : IntPtr.Zero;

            var all = UnityEngine.Object.FindObjectsOfType<Vitals>();
            if (all == null) return;

            foreach (var v in all)
            {
                if (v == null) continue;
                var ptr = v.Pointer;
                if (ptr == playerPtr || ptr == IntPtr.Zero) continue; // salta il giocatore

                float hp = v.GetHealth();
                if (hp <= 0f) { lastHealth.Remove(ptr); continue; }

                if (lastHealth.TryGetValue(ptr, out float prev) && hp < prev)
                {
                    // ha appena subito danno -> colpo letale
                    if (ImmortalDoubleLootPlugin.DebugLog.Value)
                        ImmortalDoubleLootPlugin.Log.LogInfo($"[OneShot] nemico {ptr} hp {prev}->{hp} -> ApplyDamage letale");
                    v.ApplyDamage(999999f);
                    lastHealth.Remove(ptr);
                    continue;
                }
                lastHealth[ptr] = hp;
            }

            // pulizia dei nemici non piu' in scena
            if (lastHealth.Count > 200)
                lastHealth.Clear();
        }
        catch (Exception ex)
        {
            if (ImmortalDoubleLootPlugin.DebugLog.Value && Time.frameCount % 600 == 0)
                ImmortalDoubleLootPlugin.Log.LogError($"[OneShot] errore: {ex.Message}");
        }
    }
}

// Mod menu uGUI (l'IMGUI non viene renderizzato dall'HDRP del gioco)
internal static class UguiMenu
{
    internal static bool Open = false;

    private static GameObject _canvas;
    private static Font _font;
    private static readonly List<(UnityEngine.UI.Button btn, Func<bool> get, string label)> _toggleRows = new();
    private static UnityEngine.UI.Text _lootValue;
    private static UnityEngine.UI.Text _maxCarryValue;

    internal static void Toggle()
    {
        try
        {
            Open = !Open;
            EnsureBuilt();
            if (_canvas != null) _canvas.SetActive(Open);
            if (Open) RefreshLabels();
            ImmortalDoubleLootPlugin.Log.LogInfo($"Mod menu {(Open ? "aperto" : "chiuso")} (F1)");
            if (!Open)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
        catch (Exception ex)
        {
            ImmortalDoubleLootPlugin.Log.LogError($"[Menu] errore Toggle: {ex.Message}");
        }
    }

    internal static void Tick()
    {
        if (!Open) return;
        try
        {
            // cursore libero per cliccare
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            RefreshLabels();
        }
        catch { }
    }

    private static void EnsureBuilt()
    {
        if (_canvas != null) return;
        try
        {
            _canvas = new GameObject("ModMenuCanvas");
            UnityEngine.Object.DontDestroyOnLoad(_canvas);
            _canvas.hideFlags = HideFlags.HideAndDontSave;

            var canvas = _canvas.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            _canvas.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            _canvas.SetActive(false);

            // pannello
            var panel = new GameObject("Panel");
            panel.transform.SetParent(_canvas.transform, false);
            var img = panel.AddComponent<UnityEngine.UI.Image>();
            img.color = new Color(0.08f, 0.08f, 0.1f, 0.92f);
            var rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(20f, -60f);
            rt.sizeDelta = new Vector2(380f, 490f);

            CreateText(panel, "MOD MENU  —  Immortal Double Loot v3", new Vector2(12f, -8f), 356f, 16, TextAnchor.UpperLeft);

            float y = 40f;
            AddToggleRow(panel, "Immortale (god mode)", () => ImmortalDoubleLootPlugin.GodMode.Value,
                v => ImmortalDoubleLootPlugin.GodMode.Value = v, ref y);
            AddToggleRow(panel, "One shot (un colpo = kill)", () => ImmortalDoubleLootPlugin.OneShot.Value,
                v => ImmortalDoubleLootPlugin.OneShot.Value = v, ref y);
            AddToggleRow(panel, "Inventario infinito", () => ImmortalDoubleLootPlugin.InfiniteItems.Value,
                v => ImmortalDoubleLootPlugin.InfiniteItems.Value = v, ref y);
            AddToggleRow(panel, "Stamina infinita", () => ImmortalDoubleLootPlugin.InfiniteStamina.Value,
                v => ImmortalDoubleLootPlugin.InfiniteStamina.Value = v, ref y);
            AddToggleRow(panel, "Costruzione istantanea", () => ImmortalDoubleLootPlugin.InstantBuild.Value,
                v => ImmortalDoubleLootPlugin.InstantBuild.Value = v, ref y);
            AddToggleRow(panel, "Auto-raccolta oggetti", () => ImmortalDoubleLootPlugin.AutoPickup.Value,
                v => ImmortalDoubleLootPlugin.AutoPickup.Value = v, ref y);
            AddToggleRow(panel, "Tronchi magnetici", () => ImmortalDoubleLootPlugin.LogMagnet.Value,
                v => ImmortalDoubleLootPlugin.LogMagnet.Value = v, ref y);
            AddToggleRow(panel, "Visione notturna (tasto N)", () => ImmortalDoubleLootPlugin.NvOn,
                v => ImmortalDoubleLootPlugin.NvOn = v, ref y);

            // riga loot: - [xN] +
            CreateText(panel, "Loot", new Vector2(12f, -y), 60f, 16, TextAnchor.MiddleLeft);
            AddButton(panel, "-", new Vector2(90f, -y), new Vector2(36f, 28f), () =>
            {
                if (ImmortalDoubleLootPlugin.LootMultiplier.Value > 1) ImmortalDoubleLootPlugin.LootMultiplier.Value--;
            });
            _lootValue = CreateText(panel, "x3", new Vector2(140f, -y), 60f, 16, TextAnchor.MiddleCenter);
            AddButton(panel, "+", new Vector2(220f, -y), new Vector2(36f, 28f), () =>
            {
                if (ImmortalDoubleLootPlugin.LootMultiplier.Value < 20) ImmortalDoubleLootPlugin.LootMultiplier.Value++;
            });
            y += 40f;

            // riga trasporto max: - [N] +
            CreateText(panel, "Trasporto max", new Vector2(12f, -y), 120f, 16, TextAnchor.MiddleLeft);
            AddButton(panel, "-", new Vector2(140f, -y), new Vector2(36f, 28f), () =>
            {
                if (ImmortalDoubleLootPlugin.MaxCarry.Value > 10)
                    ImmortalDoubleLootPlugin.MaxCarry.Value = ImmortalDoubleLootPlugin.MaxCarry.Value - (ImmortalDoubleLootPlugin.MaxCarry.Value > 100 ? 50 : 10);
            });
            _maxCarryValue = CreateText(panel, "2000", new Vector2(190f, -y), 80f, 16, TextAnchor.MiddleCenter);
            AddButton(panel, "+", new Vector2(280f, -y), new Vector2(36f, 28f), () =>
            {
                ImmortalDoubleLootPlugin.MaxCarry.Value = ImmortalDoubleLootPlugin.MaxCarry.Value + (ImmortalDoubleLootPlugin.MaxCarry.Value >= 100 ? 50 : 10);
            });
            y += 40f;

            AddButton(panel, "Chiudi (F1)", new Vector2(12f, -y), new Vector2(200f, 30f), () => Toggle());

            ImmortalDoubleLootPlugin.Log.LogInfo("[Menu] interfaccia uGUI creata");
        }
        catch (Exception ex)
        {
            ImmortalDoubleLootPlugin.Log.LogError($"[Menu] errore creazione UI: {ex.Message}");
            _canvas = null;
        }
    }

    private static void AddToggleRow(GameObject parent, string label, Func<bool> get, Action<bool> set, ref float y)
    {
        var btn = AddButton(parent, "", new Vector2(12f, -y), new Vector2(356f, 30f), () =>
        {
            set(!get());
            ImmortalDoubleLootPlugin.Log.LogInfo($"[Menu] {label} = {get()}");
        });
        _toggleRows.Add((btn, get, label));
        y += 36f;
    }

    private static UnityEngine.UI.Button AddButton(GameObject parent, string label, Vector2 pos, Vector2 size, Action onClick)
    {
        var go = new GameObject("Btn_" + label);
        go.transform.SetParent(parent.transform, false);
        var img = go.AddComponent<UnityEngine.UI.Image>();
        img.color = new Color(0.22f, 0.25f, 0.3f, 0.95f);
        var btn = go.AddComponent<UnityEngine.UI.Button>();
        btn.onClick.AddListener(Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(
            new Action(onClick)));

        var txt = CreateText(go, label, Vector2.zero, 0f, 14, TextAnchor.MiddleCenter);
        var trt = txt.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        return btn;
    }

    private static UnityEngine.UI.Text CreateText(GameObject parent, string text, Vector2 pos, float width, int fontSize, TextAnchor anchor)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent.transform, false);
        var t = go.AddComponent<UnityEngine.UI.Text>();
        if (_font == null)
        {
            try { _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch { _font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
        }
        t.font = _font;
        t.fontSize = fontSize;
        t.color = Color.white;
        t.text = text;
        t.alignment = anchor;
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(width, 26f);
        return t;
    }

    private static void RefreshLabels()
    {
        try
        {
            foreach (var row in _toggleRows)
            {
                var txt = row.btn.GetComponentInChildren<UnityEngine.UI.Text>();
                if (txt != null) txt.text = (row.get() ? "[ON]  " : "[OFF]  ") + row.label;
            }
            if (_lootValue != null)
                _lootValue.text = "x" + ImmortalDoubleLootPlugin.LootMultiplier.Value;
            if (_maxCarryValue != null)
                _maxCarryValue.text = ImmortalDoubleLootPlugin.MaxCarry.Value.ToString();
        }
        catch { }
    }
}

// Visione notturna: luce dinamica attaccata alla camera
internal static class NightVisionSystem
{
    // 0 = da creare, 1 = luce creata spenta, in attesa configurazione HDRP
    internal static int _nvStage = 0;
    internal static int _stageFrame = 0;

    internal static void Tick()
    {
        // Visione notturna DISABILITATA: le luci create a runtime crashano l'HDRP di questo gioco.
        if (true) return;
        try
        {
            if (!ImmortalDoubleLootPlugin.NightVision.Value)
            {
                if (ImmortalDoubleLootPlugin.NvLight != null && ImmortalDoubleLootPlugin.NvLight.enabled)
                    ImmortalDoubleLootPlugin.NvLight.enabled = false;
                return;
            }

            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.nKey.wasPressedThisFrame)
            {
                ImmortalDoubleLootPlugin.NvOn = !ImmortalDoubleLootPlugin.NvOn;
                ImmortalDoubleLootPlugin.Log.LogInfo($"Visione notturna: {(ImmortalDoubleLootPlugin.NvOn ? "ON" : "OFF")}");
            }

            var cam = Camera.main;
            if (cam == null) return;

            // FASE 1: crea la luce SPENTA, permanente (non parentata alla camera per evitare
            // ricreazioni continue quando il gioco cambia camera: era la causa dei crash HDRP)
            if (ImmortalDoubleLootPlugin.NvLight == null)
            {
                var go = new GameObject("NvLight");
                UnityEngine.Object.DontDestroyOnLoad(go);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 100f;
                l.shadows = LightShadows.None;
                l.cullingMask = ~0;
                l.enabled = false; // niente rendering finche' HDRP non e' configurato
                var hd = go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                hd.EnableShadows(false);
                hd.SetIntensity(1f, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen); // intensita' minima iniziale
                ImmortalDoubleLootPlugin.NvLight = l;
                _nvStage = 1;
                _stageFrame = Time.frameCount + 60; // configura davvero tra 60 frame
                ImmortalDoubleLootPlugin.Log.LogInfo("[NV] fase 1: luce creata spenta");
                return;
            }

            // FASE 2: dopo 60 frame porta la luce a intensita' piena e accende
            if (_nvStage == 1 && Time.frameCount >= _stageFrame)
            {
                var hd = ImmortalDoubleLootPlugin.NvLight.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                if (hd != null)
                    hd.SetIntensity(ImmortalDoubleLootPlugin.NightVisionIntensity.Value, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen);
                else
                    ImmortalDoubleLootPlugin.NvLight.intensity = ImmortalDoubleLootPlugin.NightVisionIntensity.Value;
                _nvStage = 2;
                ImmortalDoubleLootPlugin.Log.LogInfo($"[NV] fase 2: configurata a {ImmortalDoubleLootPlugin.NightVisionIntensity.Value} lm");
            }

            // segue la camera senza esservi parentata: una sola luce per tutta la sessione
            try { ImmortalDoubleLootPlugin.NvLight.transform.position = cam.transform.position; } catch { }

            ImmortalDoubleLootPlugin.NvLight.enabled = ImmortalDoubleLootPlugin.NvOn;
            if (ImmortalDoubleLootPlugin.NvOn && _nvStage == 2)
            {
                var hd = ImmortalDoubleLootPlugin.NvLight.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                if (hd != null) hd.SetIntensity(ImmortalDoubleLootPlugin.NightVisionIntensity.Value, UnityEngine.Rendering.HighDefinition.LightUnit.Lumen);
                else ImmortalDoubleLootPlugin.NvLight.intensity = ImmortalDoubleLootPlugin.NightVisionIntensity.Value;
            }
        }
        catch (Exception ex)
        {
            if (ImmortalDoubleLootPlugin.DebugLog.Value && ImmortalDoubleLootPlugin.NvLogged && Time.frameCount % 600 == 0)
                ImmortalDoubleLootPlugin.Log.LogError($"Visione notturna errore: {ex.Message}");
        }
    }
}
