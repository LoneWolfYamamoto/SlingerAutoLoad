// SlingerAutoLoad 1.0.2 (SharpPluginLoader 2.0.0, Monster Hunter World: Iceborne 15.23, build 421810).
//
// Loads slinger ammo lying near your own hunter into the slinger, the way the game's own pickup does it, but without
// the pickup animation. It calls the game's own pickup functions in the game's own order:
//   FillPopRequest(gm, req)     the ammo object fills a 0x28-byte request: type +0x14, count +0x20 (with the skill
//                               bonus), category +0x18, item +0x1C, "cannot take" +0x24
//   SetPickupTarget(pop, req)   pop = player+0x7940; state pl+0x7B74 becomes 1, target pl+0x7AB0 = gm
//   BeginPickup(pop)            state 2
//   EndPickup(pop)              the object runs its own "used" step (field ammo is disabled, gm+0xBFC = 1; drops are
//                               disabled or removed), state 0
//   LoadSlingerAmmo(pl, t, n)   then SlingerVisualUpdate(pl, {t, 1})
// End comes BEFORE Load, as in the game's own pickup: ammo is only added after the object has really been used. If End
// does not bring the state back to 0, CancelPickup is called and nothing is loaded.
//
// When it acts (every check is a read; the plugin itself writes no game memory, only the game functions above do):
// - only build 421810, and only when the start bytes of all 7 functions and the request vtable are as expected;
// - only the main player, alive, in a field stage (sMhArea: no stage change / rebuild / jump / title return pending, every
//   area loaded, D334 == D328, D2EA == 0), SettleSeconds after a stage or player change, not from the results of
//   a quest on, nor after it was abandoned, returned from or left (the goal or a failure alone does not stop it, alone and
//   online the same), until another stage, a new quest, or the same stage loaded again after the quest (see FollowQuest);
// - the game's own pickup gates: sPlayer+0xB008 <= 0, sMhPad+0xE68/E88 bit 1 clear, pl+0x8954 & 0x7000 == 0, no pop kind
//   in state 2; with RespectPickupTiming also the game's pickup timing test of the current action, re-done with reads
//   (without it the ammo would be loaded in the middle of an attack). PickWhileDrawn (on by default) goes past that
//   timing test: when the test refuses, the ammo is still loaded in any action (attacks, dodges, taking damage too)
//   except while the slinger ammo itself is in use: actions whose name (act+0x20) contains SLINGER, CLAW, SHOT or BUST
//   (slinger shots, the clutch claw and its flinch shot, the capture net), and the game's own pickup.
// Which ammo: units of the uGm000 family (vtable slot +0x1F8 = FillPopRequest, message handler as expected, DTI inherits
// uGm000), active (state 8), byte +0x281 == 1 (slinger ammo), type +0xDC0 < 0x1E, available (enable state +0xBFC == 0:
// 1 taken, 2 empty / waiting / switched off, 3 coming back; the pickup point byte +0x4F8 != 0; +0x92C & 0x2800 == 0),
// not consumed / being picked (+0xE14 & 0x2710 == 0), item +0xDD0 == 0, count +0xDD8 > 0; for uGm000_014 drops also
// landed (+0x10F4 == 0) and not about to despawn. Distance from +0x160 (100 units = 1 m).
// Type rule: automatic pickup only loads the same type (with room left) or into an empty slinger (also a slinger with 0
// shots of a type 0-3, 9, 14-17, 26-29 and no capture net; AutoMayChangeType adds other types); a dropped pile
// (uGm000_014 DropType 3) only when all of it fits. The pickup key may also swap the type, like a normal pickup
// (KeyMayChangeType), but never to a DropType 3 pile (the old ammo is dropped as such a pile, so they could swap forever).
// The ammo types to pick up can be chosen (SkipTypes / PickOtherTypes; type 99 = every type not in KnownTypes).
//
// Keys (only while the game window is in front): ToggleKey (F11) switches the automatic pickup (Enabled) on and off;
// PickupKey (Insert) picks up the nearest ammo once, also while Enabled is off. The optional menu mod (ModMenu) switches
// Enabled through the field _store (property Value, bool Enabled) and the method SetEnabled(bool, string), and reads /
// writes GetTypeAllowed / SetTypeAllowed / GetRangeSetting / SetRangeSetting, all by reflection: keep these names.
// Units are walked fresh in every scan with ReadProcessMemory (a wrong pointer gives "could not read", never a crash);
// no unit pointer is kept from one frame to the next except the few addresses picked in the last seconds (only compared).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using SharpPluginLoader.Core;
using SharpPluginLoader.Core.Configuration;
using SharpPluginLoader.Core.Entities;

namespace SlingerAutoLoad
{
    public class Config : IConfig
    {
        public string Name { get; set; } = "SlingerAutoLoad";
        public string Version { get; set; } = "2";
        // Automatic pickup of ammo within RangeMeters (on by default). Switched by ToggleKey and by the optional menu mod (ModMenu).
        public bool Enabled { get; set; } = true;
        public string ToggleKey { get; set; } = "F11";
        // Picks up the nearest ammo within RangeMeters once, also while Enabled is false. "" = no key.
        public string PickupKey { get; set; } = "Insert";
        // Distance from the hunter (metres, 1 - 30) and the largest height difference (metres, 0.5 - 10).
        public float RangeMeters { get; set; } = 15f;
        public float MaxHeightMeters { get; set; } = 3f;
        // true = only when the game itself would let the hunter pick up now (not during an attack, a roll, the clutch claw...).
        public bool RespectPickupTiming { get; set; } = true;
        // true = when the game's timing test refuses (RespectPickupTiming), still load in any action (attacks, dodges and
        // taking damage too) except those that use the slinger ammo at that moment (slinger shots, the clutch claw, the
        // capture net) and the game's own pickup. This goes past the game's own pickup rule. false = the game's rule.
        public bool PickWhileDrawn { get; set; } = true;
        // The pickup key may load a different type (the ammo in the slinger is dropped, like a normal pickup).
        public bool KeyMayChangeType { get; set; } = true;
        // The automatic pickup may also load a different type (same rule as the key, and not while a pile dropped
        // earlier is still on the ground). false = the automatic pickup only loads the same type or into an empty slinger.
        public bool AutoMayChangeType { get; set; } = false;
        // Automatic pickup of an object of the loaded type whose ammo does not all fit: true = take it anyway like a normal
        // pickup (the rest is dropped at the feet as a pile), but only while no pile dropped earlier is still on the ground
        // (the game removes that earlier pile when it drops a new one). false = only objects that fit completely.
        public bool AutoOverflow { get; set; } = true;
        // Seconds between automatic scans, and the shortest time between two pickups.
        public float ScanSeconds { get; set; } = 0.25f;
        public float MinSecondsBetweenPickups { get; set; } = 0.5f;
        // Seconds to wait after a stage change or a new player object before anything is done.
        public float SettleSeconds { get; set; } = 3f;
        // Chat line when the automatic pickup is switched on or off, or cannot start (see BrokenNotice).
        public bool ShowToggleMessage { get; set; } = true;
        // Language of the chat lines: "en" (English) or "ja" (Japanese).
        public string Language { get; set; } = "en";
        // Own log file in the logs folder next to the DLL. false = no log file or folder is created.
        public bool WriteLog { get; set; } = false;
        // With WriteLog: on each press of PickupKey, write every ammo object within 10 m with its values (for checking).
        public bool LogNearbyOnKey { get; set; } = false;
        // Stage numbers where it may act (quests and expeditions: the five regions, Guiding Lands, arenas, special stages).
        public List<int> FieldStages { get; set; } = new() { 101, 102, 103, 104, 105, 106, 107, 108, 109, 201, 202, 203, 403, 405, 409, 412, 413, 415, 416, 417 };
        // Ammo types (numbers, see KnownTypes in the code) that are never picked up, by the key or automatically.
        public List<int> SkipTypes { get; set; } = new();
        // Whether types that are not in KnownTypes are picked up.
        public bool PickOtherTypes { get; set; } = true;
    }

    // The optional menu mod (ModMenu) reads _store.Value.Enabled by reflection: Value must be a property; keep the names.
    public sealed class ConfigStore
    {
        public Config Value { get; set; } = new();
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct V3
    {
        public float X, Y, Z;
        public override string ToString() => $"({X:0},{Y:0},{Z:0})";
    }

    // unit +0x00 .. +0x38
    [StructLayout(LayoutKind.Explicit, Size = 0x38)]
    internal struct UnitHead
    {
        [FieldOffset(0x00)] public long Vtable;
        [FieldOffset(0x0C)] public uint State;
        [FieldOffset(0x10)] public uint LineNo;
        [FieldOffset(0x30)] public long Next;
    }

    [StructLayout(LayoutKind.Sequential, Size = 8)]
    internal struct VisArg
    {
        public uint Type;
        public byte Show;
    }

    public unsafe class Plugin : IPlugin
    {
        public string Name => "SlingerAutoLoad";
        public string Author => "LoneWolfYamamoto";
        private const string Ver = "1.0.2";
        private const uint Build421810 = 0x66D13CB6;

        // ---------- game addresses (RVA, build 421810) ----------
        private const long RvaLoad = 0x1F72FE0, RvaSetTarget = 0x179F920, RvaBegin = 0x179F650, RvaEnd = 0x179FBB0,
                           RvaCancel = 0x179F400, RvaVisual = 0x1F57EC0, RvaFill = 0x1CF2C10;
        private const long RvaReqVtbl = 0x322C010, RvaReqKind = 0x2419B0;           // request vtable, its slot 1 = "mov eax,2; ret"
        private const long RvaGmHandler = 0x1CF31C0, RvaGm014Handler = 0x1CF63A0;   // message handlers (vtable +0xA0)
        private const long RvaUnitMgr = 0x51238C8, RvaPlayerMgr = 0x500ECA0, RvaPad = 0x51C4558, RvaQuest = 0x500ED30;
        private const uint IdGm000 = 0x6BB98A66, IdGm000_014 = 0x20DC11EB;        // DTI ids (CRC32 & 0x7FFFFFFF)
        private const int EmptyType = 0x1E;

        private static byte[] H(string s) => s.Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray();
        private static readonly (string name, long rva, byte[] bytes)[] Fns =
        {
            ("LoadSlingerAmmo", RvaLoad, H("48 89 5C 24 08 48 89 6C 24 10 48 89 74 24 18 57 48 83 EC 20 41 8B E8 8B FA 48 8B D9 39 91 08 82 00 00")),
            ("SetPickupTarget", RvaSetTarget, H("48 83 EC 28 83 B9 34 02 00 00 02 0F 84 83 00 00 00 48 8B 42 08 48 89 81 E8 00 00 00")),
            ("BeginPickup", RvaBegin, H("40 53 48 83 EC 40 83 B9 34 02 00 00 00 48 8B D9 0F 84 89 00 00 00 48 8B 89 70 01 00 00")),
            ("EndPickup", RvaEnd, H("40 53 48 83 EC 40 83 B9 34 02 00 00 00 48 8B D9 74 69 48 8B 89 70 01 00 00")),
            ("CancelPickup", RvaCancel, H("40 53 48 83 EC 30 83 B9 34 02 00 00 02 48 8B D9 75 4B")),
            ("SlingerVisualUpdate", RvaVisual, H("48 89 5C 24 10 57 48 83 EC 30 80 7A 04 00 48 8B FA 48 8B D9 0F 84 BF 00 00 00 8B 12")),
            ("FillPopRequest", RvaFill, H("48 89 5C 24 10 57 48 83 EC 20 48 8B 02 48 8B D9 48 8B CA 48 8B FA FF 50 08 83 F8 02 0F 85 80 01 00 00")),
            ("request kind", RvaReqKind, H("B8 02 00 00 00 C3")),
        };

        private static delegate* unmanaged<nint, int, int, void> _fLoad;
        private static delegate* unmanaged<nint, nint, void> _fSetTarget, _fVisual, _fFill;
        private static delegate* unmanaged<nint, void> _fBegin, _fEnd, _fCancel;

        private readonly ConfigStore _store = new();
        private Config Cfg => _store.Value;
        private bool _saveBroken;
        private long _exe, _exeEnd;
        private bool _memOk, _fnOk;
        private string _hooked;
        private string _offReason;   // why the start check failed (for the SharpPluginLoader log line)
        private nint _req;
        private int _vkToggle, _vkPick;

        // ---------- safe memory reading ----------
        [DllImport("kernel32.dll", SetLastError = false)]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, void* buffer, nint size, out nint done);
        private static readonly IntPtr Self = new(-1);

        private static bool Plausible(long p) => p >= 0x10000 && p < 0x7FFF_FFFF_0000 && (p & 7) == 0;
        private bool InExe(long p) => p >= _exe && p < _exeEnd;

        private static bool TryRead<T>(long address, out T value) where T : unmanaged
        {
            value = default;
            if (address < 0x10000 || address >= 0x7FFF_FFFF_0000) return false;
            T v;
            if (!ReadProcessMemory(Self, new IntPtr(address), &v, sizeof(T), out var n) || n != sizeof(T)) return false;
            value = v;
            return true;
        }

        private static bool TryReadBytes(long address, byte[] buf, int len)
        {
            if (address < 0x10000 || address >= 0x7FFF_FFFF_0000 || len <= 0 || len > buf.Length) return false;
            fixed (byte* p = buf) return ReadProcessMemory(Self, new IntPtr(address), p, len, out var n) && n == len;
        }

        private static long Ptr(long address) => TryRead(address, out long v) && Plausible(v) ? v : 0;
        private static int I32(long address, int fallback = int.MinValue) => TryRead(address, out int v) ? v : fallback;
        private static uint U32(long address, uint fallback = 0xFFFFFFFF) => TryRead(address, out uint v) ? v : fallback;
        private static byte U8(long address, byte fallback = 0xFF) => TryRead(address, out byte v) ? v : fallback;
        private static float F32(long address, float fallback = float.NaN) => TryRead(address, out float v) ? v : fallback;

        // ---------- own log ----------
        private readonly object _logLock = new();
        private StreamWriter _w;
        private string _logPath;

        private void OpenLog()
        {
            lock (_logLock)
            {
                if (_w != null) return;
                try
                {
                    var exe = Process.GetCurrentProcess().MainModule?.FileName;
                    var root = exe != null ? Path.GetDirectoryName(exe) : Environment.CurrentDirectory;
                    var dir = Path.Combine(root, "nativePC", "plugins", "CSharp", "SlingerAutoLoad", "logs");
                    Directory.CreateDirectory(dir);
                    _logPath = Path.Combine(dir, $"SlingerAutoLoad_{DateTime.Now:yyyy-MM-dd_HHmmss}.log");
                    var fs = new FileStream(_logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    _w = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
                }
                catch (Exception e) { _w = null; Log.Warn($"[SlingerAutoLoad] could not open its own log file: {e.Message}"); }
            }
        }

        private void Write(string s)
        {
            lock (_logLock)
            {
                try { _w?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {s}"); } catch { }
            }
        }

        // ---------- load / unload ----------
        public PluginData Initialize() => new PluginData();

        public void OnImGuiFreeRender() => EmbeddedModMenu.EmbeddedMenu.Draw();

        public void OnLoad()
        {
            EmbeddedModMenu.EmbeddedMenu.Attach(this);
            try
            {
                bool readOk = true;
                try
                {
                    _store.Value = ConfigManager.GetConfig<Config>(this) ?? new Config();
                    if (_store.Value.Version != "2") _store.Value.Version = "2";
                }
                catch (Exception e)
                {
                    readOk = false;
                    _store.Value = new Config();
                    _saveBroken = true;
                    Log.Warn($"[SlingerAutoLoad] could not read the config, using defaults and NOT overwriting the file: {e.Message}");
                }
                if (readOk)
                {
                    // writes the file with the current fields (fields of older versions are dropped); a failed write keeps the values read
                    try { ConfigManager.SaveConfig<Config>(this); }
                    catch (Exception e)
                    {
                        _saveBroken = true;
                        Log.Warn($"[SlingerAutoLoad] could not write SlingerAutoLoad.json (read-only or locked?), the values read are used: {e.Message}");
                    }
                }
                var c = Cfg;
                c.FieldStages ??= new Config().FieldStages;
                c.RangeMeters = Math.Clamp(c.RangeMeters, 1f, 30f);          // same ranges as the menu mod's sliders
                c.MaxHeightMeters = Math.Clamp(c.MaxHeightMeters, 0.5f, 10f);
                c.ScanSeconds = Math.Clamp(c.ScanSeconds, 0.05f, 5f);
                c.MinSecondsBetweenPickups = Math.Clamp(c.MinSecondsBetweenPickups, 0.1f, 10f);
                c.SettleSeconds = Math.Clamp(c.SettleSeconds, 0.5f, 30f);
                if (c.WriteLog) OpenLog();
                _cfgGuard = new ConfigGuard(BeforeConfigUnload);

                _vkToggle = ParseKey(c.ToggleKey);
                _vkPick = ParseKey(c.PickupKey);
                CheckGame();
                if (_fnOk && _req == 0)
                {
                    _req = Marshal.AllocHGlobal(0x28);
                    NativeMemory.Clear((void*)_req, 0x28);
                }

                var msg = $"loaded {Ver}: auto pickup={c.Enabled}, toggle key={c.ToggleKey} (vk 0x{_vkToggle:X}), pickup key={c.PickupKey} (vk 0x{_vkPick:X}), " +
                          $"range {c.RangeMeters:0.#} m (height {c.MaxHeightMeters:0.#} m), respect pickup timing={c.RespectPickupTiming}, pick while drawn={c.PickWhileDrawn}, key may change type={c.KeyMayChangeType}, auto may change type={c.AutoMayChangeType}, " +
                          $"language={c.Language}, not picked: {SkipText()}, exe=0x{_exe:X} ({(_memOk ? "421810" : "NOT 421810")}), functions {(_fnOk ? (_hooked == null ? "as expected" : "as expected, some hooked by another mod: " + _hooked) : "NOT as expected (" + (_offReason ?? "?") + "): nothing will be called")}, log={_logPath ?? "off"}";
                Log.Info("[SlingerAutoLoad] " + msg);
                Write(msg);
            }
            catch (Exception e)
            {
                _fnOk = false;
                Log.Error($"[SlingerAutoLoad] load error, plugin stays off: {e}");
                Write($"load error, plugin stays off: {e}");
            }
        }

        private void CheckGame()
        {
            _memOk = _fnOk = false;
            try
            {
                var m = Process.GetCurrentProcess().MainModule;
                if (m != null) { _exe = m.BaseAddress.ToInt64(); _exeEnd = _exe + m.ModuleMemorySize; }
            }
            catch { _exe = 0; }
            uint stamp = 0;
            if (_exe != 0 && TryRead(_exe + 0x3C, out int lfanew) && lfanew > 0 && lfanew < 0x1000 && TryRead(_exe + lfanew + 8, out uint ts)) stamp = ts;
            _memOk = stamp == Build421810;
            if (!_memOk) { Off($"exe timestamp 0x{stamp:X8} is not build 421810: off"); return; }
            var hooked = new List<string>();
            foreach (var (name, rva, bytes) in Fns)
            {
                var got = new byte[bytes.Length];
                if (!TryReadBytes(_exe + rva, got, got.Length)) { Off($"{name} at exe+0x{rva:X} could not be read: off"); return; }
                if (got.AsSpan().SequenceEqual(bytes)) continue;
                // Another mod may hook a function with a 5-byte "jmp rel32" at its start (MinHook; OneTouchGathering
                // hooks EndPickup). The rest of the function is unchanged, and the game's own calls go through that hook
                // too, so calling it is the same path the game takes. Only a 5-byte jmp with the rest unchanged is accepted.
                bool jmpHook = rva != RvaReqKind && got[0] == 0xE9 && got.AsSpan(5).SequenceEqual(bytes.AsSpan(5));
                if (!jmpHook)
                {
                    Off($"{name} at exe+0x{rva:X} is not as expected ({BitConverter.ToString(got)}); another mod may have changed it: off");
                    return;
                }
                long target = _exe + rva + 5 + BitConverter.ToInt32(got, 1);
                hooked.Add($"{name} (jmp to 0x{target:X})");
            }
            if (hooked.Count > 0)
            {
                _hooked = string.Join(", ", hooked);
                Write($"hooked by another mod (calls go through that hook, as the game's own calls do): {_hooked}");
            }
            if (!TryRead(_exe + RvaReqVtbl + 8, out long slot1) || slot1 != _exe + RvaReqKind)
            {
                Off($"the request vtable exe+0x{RvaReqVtbl:X} is not as expected: off");
                return;
            }
            _fLoad = (delegate* unmanaged<nint, int, int, void>)(_exe + RvaLoad);
            _fSetTarget = (delegate* unmanaged<nint, nint, void>)(_exe + RvaSetTarget);
            _fBegin = (delegate* unmanaged<nint, void>)(_exe + RvaBegin);
            _fEnd = (delegate* unmanaged<nint, void>)(_exe + RvaEnd);
            _fCancel = (delegate* unmanaged<nint, void>)(_exe + RvaCancel);
            _fVisual = (delegate* unmanaged<nint, nint, void>)(_exe + RvaVisual);
            _fFill = (delegate* unmanaged<nint, nint, void>)(_exe + RvaFill);
            _fnOk = true;
        }

        private void Off(string why)
        {
            _offReason = why;
            Write(why);
        }

        // SharpPluginLoader saves the cached config typed as IConfig when it unloads the plugin (Name and Version only).
        // It disposes the plugin's IDisposable fields first, so this guard saves the full file and takes it out of the cache.
        private sealed class ConfigGuard : IDisposable
        {
            private Action _a;
            public ConfigGuard(Action a) { _a = a; }
            public void Dispose() { var a = _a; _a = null; try { a?.Invoke(); } catch { } }
        }

        private ConfigGuard _cfgGuard;
        private volatile bool _unloading;

        private void BeforeConfigUnload()
        {
            if (_unloading) return;
            _unloading = true;
            try { if (!_saveBroken) ConfigManager.SaveConfig<Config>(this); }
            catch (Exception e) { Write($"last save of SlingerAutoLoad.json failed: {e.Message}"); }
            try
            {
                var f = typeof(ConfigManager).GetField("Configs", BindingFlags.NonPublic | BindingFlags.Static);
                if (f?.GetValue(null) is IDictionary d)
                {
                    var key = Author + ":" + Name;
                    if (d.Contains(key)) d.Remove(key);
                }
            }
            catch { }
        }

        public void OnUnload()
        {
            EmbeddedModMenu.EmbeddedMenu.Detach();
            try
            {
                try { if (_rangeSaveAt > 0) { _rangeSaveAt = 1e-9; SaveRangeIfDue(); } } catch { }   // a change not saved yet
                try { _cfgGuard?.Dispose(); } catch { }
                _fnOk = false;
                var r = _req;
                _req = 0;
                if (r != 0) { try { Marshal.FreeHGlobal(r); } catch { } }
                Write($"unload. pickups this session: {_pickups} (by key {_keyPickups})");
                lock (_logLock)
                {
                    try { _w?.Dispose(); } catch { }
                    _w = null;
                }
            }
            catch (Exception e) { try { Log.Error($"[SlingerAutoLoad] unload error: {e.Message}"); } catch { } }
        }

        // Ammo types the plugin knows by name (names for the logs). The type numbers are the game's own.
        public static readonly (int type, string en)[] KnownTypes =
        {
            (0, "Stone"), (1, "Redpit"), (2, "Brightmoss"), (3, "Scatternut"), (9, "Torch Pod"), (10, "Dung Pod"),
            (12, "Flash Pod"), (13, "Screamer Pod"), (14, "Bomb Pod"), (15, "Piercing Pod"), (16, "Thorn Pod"),
            (17, "Dragon Pod"), (26, "Crystalburst"), (27, "Puddle Pod"),
        };
        private const int OtherTypes = 99;
        private static bool Known(int t) { foreach (var k in KnownTypes) if (k.type == t) return true; return false; }

        private bool TypeAllowed(int t)
        {
            var c = Cfg;
            if (c == null) return true;
            return Known(t) ? !(c.SkipTypes?.Contains(t) ?? false) : c.PickOtherTypes;
        }

        // the optional menu mod (ModMenu): read (by reflection, on the game thread); keep the name
        private bool GetTypeAllowed(int type) => type == OtherTypes ? (Cfg?.PickOtherTypes ?? true) : TypeAllowed(type);

        // the optional menu mod (ModMenu): write (by reflection, on the game thread); saves the json like SetEnabled
        private void SetTypeAllowed(int type, bool on, string by)
        {
            try
            {
                var c = Cfg;
                if (c == null || GetTypeAllowed(type) == on) return;
                if (type == OtherTypes) c.PickOtherTypes = on;
                else
                {
                    if (!Known(type)) return;
                    c.SkipTypes ??= new List<int>();
                    c.SkipTypes.RemoveAll(x => x == type);
                    if (!on) c.SkipTypes.Add(type);
                    c.SkipTypes.Sort();
                }
                if (!_saveBroken) { try { ConfigManager.SaveConfig<Config>(this); } catch (Exception e) { Write($"save failed: {e.Message}"); } }
                Write($"pick type {(type == OtherTypes ? "other types" : TypeLabel(type))} {(on ? "ON" : "OFF")} by {by}; not picked now: {SkipText()}");
            }
            catch (Exception e) { Write($"SetTypeAllowed error: {e.Message}"); }
        }

        private static string TypeLabel(int t) { foreach (var k in KnownTypes) if (k.type == t) return $"{t} {k.en}"; return t.ToString(); }
        private string SkipText()
        {
            var c = Cfg;
            var list = (c?.SkipTypes ?? new List<int>()).Where(Known).Select(TypeLabel).ToList();
            if (c != null && !c.PickOtherTypes) list.Add("other types");
            return list.Count == 0 ? "none" : string.Join(", ", list);
        }

        // the optional menu mod (ModMenu): read / write RangeMeters or MaxHeightMeters (by reflection, on the game thread);
        // saves the json; keep the names
        private double _rangeSaveAt;   // 0 = nothing to save
        private void SaveRangeIfDue()
        {
            if (_rangeSaveAt <= 0 || Now < _rangeSaveAt) return;
            _rangeSaveAt = 0;
            if (_saveBroken) return;
            try { ConfigManager.SaveConfig<Config>(this); var c = Cfg; Write($"saved: range {c?.RangeMeters:0.##} m, height {c?.MaxHeightMeters:0.##} m"); }
            catch (Exception e) { Write($"save failed: {e.Message}"); }
        }

        private float GetRangeSetting(string name)
        {
            var c = Cfg;
            if (c == null) return float.NaN;
            return name == "RangeMeters" ? c.RangeMeters : name == "MaxHeightMeters" ? c.MaxHeightMeters : float.NaN;
        }

        private void SetRangeSetting(string name, float v, string by)
        {
            try
            {
                var c = Cfg;
                if (c == null || float.IsNaN(v)) return;
                float old;
                if (name == "RangeMeters") { old = c.RangeMeters; v = Math.Clamp(v, 1f, 30f); if (Math.Abs(old - v) < 0.001f) return; c.RangeMeters = v; }
                else if (name == "MaxHeightMeters") { old = c.MaxHeightMeters; v = Math.Clamp(v, 0.5f, 10f); if (Math.Abs(old - v) < 0.001f) return; c.MaxHeightMeters = v; }
                else return;
                _rangeSaveAt = Now + 0.5;   // saved from OnUpdate 0.5 s after the last change (a slider drag changes it every frame)
                Write($"{name} {old:0.##} -> {v:0.##} m by {by}");
            }
            catch (Exception e) { Write($"SetRangeSetting error: {e.Message}"); }
        }

        // chat text in the language of the config ("ja" = Japanese, anything else = English)
        private bool IsJa => string.Equals(Cfg?.Language?.Trim(), "ja", StringComparison.OrdinalIgnoreCase);
        private string T(string ja, string en) => IsJa ? ja : en;

        // chat line when the start check failed (F11 in both directions, and once in the first field stage)
        private string CannotStartText() =>
            T("【スリンガー自動装填】動けません（切のまま）：ゲームの版が違うか、呼ぶ処理がほかの MOD に書き換えられています。わけは SharpPluginLoader.log に書いてあります",
              "[Slinger Auto Load] Cannot start (stays off): this game version is not supported, or another mod changed a game function it needs. See SharpPluginLoader.log.");

        // The optional menu mod (ModMenu) calls this by reflection (bool, string) from its OnUpdate; F11 calls it too.
        private void SetEnabled(bool on, string by)
        {
            try
            {
                var c = Cfg;
                if (c == null || c.Enabled == on) return;
                if (!_fnOk || _req == 0)
                {
                    // The start check failed, so the mod does nothing in this session. Switching on is refused. Switching
                    // off is stored as asked (so a menu switch does not stay on), but the chat line says why the mod is
                    // not working instead of a plain "OFF", as if it had been running.
                    if (on) Write($"automatic pickup ON by {by} refused: the game functions are not as expected");
                    else
                    {
                        c.Enabled = false;
                        if (!_saveBroken) { try { ConfigManager.SaveConfig<Config>(this); } catch (Exception e) { Write($"save failed: {e.Message}"); } }
                        Write($"automatic pickup OFF by {by} (it could not start in this session: the game functions are not as expected)");
                    }
                    if (c.ShowToggleMessage) Chat(CannotStartText());
                    return;
                }
                c.Enabled = on;
                ResetSearch();
                if (!_saveBroken) { try { ConfigManager.SaveConfig<Config>(this); } catch (Exception e) { Write($"save failed: {e.Message}"); } }
                Write($"automatic pickup {(on ? "ON" : "OFF")} by {by}");
                if (c.ShowToggleMessage)
                    Chat(on ? T($"【スリンガー自動装填】自動で拾う：入（{c.RangeMeters:0.#} m 以内）", $"[Slinger Auto Load] Auto pickup: ON (within {c.RangeMeters:0.#} m)")
                            : T("【スリンガー自動装填】自動で拾う：切", "[Slinger Auto Load] Auto pickup: OFF"));
            }
            catch (Exception e) { Write($"SetEnabled error: {e.Message}"); }
        }

        // ---------- keys ----------
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        private static bool GameInFront()
        {
            var w = GetForegroundWindow();
            if (w == IntPtr.Zero) return false;
            GetWindowThreadProcessId(w, out var pid);
            return pid == (uint)Environment.ProcessId;
        }

        private static int ParseKey(string s)
        {
            s = (s ?? "").Trim();
            var named = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["Delete"] = 0x2E, ["Del"] = 0x2E, ["Insert"] = 0x2D, ["Ins"] = 0x2D, ["Home"] = 0x24, ["End"] = 0x23,
                ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["Pause"] = 0x13,
            };
            if (named.TryGetValue(s, out var v)) return v;
            if (s.Length >= 2 && (s[0] == 'F' || s[0] == 'f') && int.TryParse(s.Substring(1), out var f) && f >= 1 && f <= 12) return 0x6F + f;
            if (s.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && s.Length == 7 && char.IsDigit(s[6])) return 0x60 + (s[6] - '0');
            if (s.Length == 1 && char.IsLetterOrDigit(s[0])) return char.ToUpperInvariant(s[0]);
            return 0;
        }

        private bool _toggleWas, _pickWas;
        private static bool Edge(int vk, bool front, ref bool was)
        {
            bool down = vk != 0 && front && (GetAsyncKeyState(vk) & 0x8000) != 0;
            bool edge = down && !was;
            was = down;
            return edge;
        }

        // ---------- chat (the game's own chat function, UTF-8; its address comes from SharpPluginLoader's internal
        // AddressRepository, found by reflection; without it there is no chat line) ----------
        private static IntPtr _displayMessage = IntPtr.Zero;
        private static bool _dmSearched;
        private readonly List<IntPtr> _texts = new();

        private void Chat(string text)
        {
            try
            {
                if (!_dmSearched)
                {
                    _dmSearched = true;
                    var t = typeof(Gui).Assembly.GetType("SharpPluginLoader.Core.Memory.AddressRepository");
                    var m = t?.GetMethod("Get", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string) }, null);
                    if (m != null) _displayMessage = (IntPtr)(nint)m.Invoke(null, new object[] { "Gui:DisplayMessage" });
                }
                if (_displayMessage == IntPtr.Zero || string.IsNullOrEmpty(text)) return;
                var chat = SingletonManager.GetSingleton("sChat");
                if (chat == null || chat.Instance == 0) return;
                var bytes = Encoding.UTF8.GetBytes(text + "\0");
                var mem = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, mem, bytes.Length);
                _texts.Add(mem);
                if (_texts.Count > 20) { Marshal.FreeHGlobal(_texts[0]); _texts.RemoveAt(0); }
                ((delegate* unmanaged<nint, nint, float, uint, byte, void>)_displayMessage)(chat.Instance, mem, 0f, 0u, (byte)0);
            }
            catch (Exception e) { Write($"chat error: {e.Message}"); }
        }

        // ---------- stage / player tracking ----------
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double Now => _clock.Elapsed.TotalSeconds;
        private int _stage = -2;
        private long _lastPlayer;
        private double _stageAt, _playerAt, _nextStageRead, _nextScan, _lastPickupAt = -100, _nextReport;
        private bool _questEnding;

        private void ResetSearch()
        {
            _lineMask = 0;
            _nextFullWalk = 0;
            Array.Clear(_lineCounts);
            _recent.Clear();
            _autoSeen.Clear();
        }

        private long AreaPtr()
        {
            try { return SingletonManager.GetSingleton("sMhArea")?.Instance ?? 0; } catch { return 0; }
        }

        private void TrackStage(double now, long pl)
        {
            if (now >= _nextStageRead)
            {
                _nextStageRead = now + 0.25;
                long a = AreaPtr();
                int s = a != 0 ? I32(a + 0xD328, -1) : -1;
                if (s != _stage)
                {
                    bool town = a != 0 && U8(a + 0xD2EA, 0) != 0;
                    bool field = Cfg.FieldStages != null && Cfg.FieldStages.Contains(s);
                    Write($"stage {_stage} -> {s}{(s > 0 && !town && !field ? " (not in FieldStages: this plugin stays off here)" : "")}");
                    _stage = s;
                    _stageAt = now;
                    _questEnding = false;
                    ResetSearch();
                }
            }
            if (pl != _lastPlayer)
            {
                _lastPlayer = pl;
                _playerAt = now;
                ResetSearch();
            }
        }

        // ---------- the quest (reads only) ----------
        // Followed once per frame by the game's own numbers, not by the quest events of SharpPluginLoader: of a goal or a failure it tells only
        // online, and it tells of everything just before the game changes its numbers. The events only go to the log.
        //   sQuest +0x54, the state: 0 none, 1 accepted, 2 running, 3 and 4 goal reached, 5 failed, 6 abandoned, 7 returned from
        //   sQuest +0x38, the phase: 2 running, 4 the count-down after the end, more than 4 the results
        // The goal or a failure alone does not end anything: the hunter can walk about until the count-down is over. A quest is over here when its
        // results begin and when it is abandoned, returned from or left. Then nothing more is loaded until another stage or a new quest, or
        // until the same stage is loaded again without a quest (the hunter stayed there).
        private int _questState = -1, _questId = -1;   // as in the last frame, -1 = not read yet
        private bool _loadsAgain;                      // the same stage is loaded again after a quest

        private void FollowQuest(double now)
        {
            long q = Ptr(_exe + RvaQuest);
            if (q == 0 || !TryRead(q + 0x54, out int state) || !TryRead(q + 0x38, out int phase) || !TryRead(q + 0x4C, out int id)) return;
            if (state >= 0 && state <= 7 && (state == 0 || id != -1))   // (a state without a number: the game is accepting the quest just now)
            {
                bool left = _questState >= 2 && (state < 2 || id != _questId);
                bool entered = state >= 2 && _questState >= 0 && (left || _questState < 2 || (state == 2 && _questState > 2));
                bool ended = state > 2 && (entered || _questState == 2);
                if (left) { _questEnding = true; Write($"quest {_questId} is left: nothing more is loaded in this stage"); }
                if (entered && _questEnding) WorkAgain(now, $"quest {id} begins");
                if (ended)
                {
                    if (state >= 6) _questEnding = true;
                    Write($"quest {id}: {(state >= 6 ? "given up or returned from: nothing more is loaded in this stage" : state == 5 ? "failed" : "goal reached")}");
                }
                _questState = state;
                _questId = id;
            }
            if (state > 2 && phase > 4 && !_questEnding)
            {
                _questEnding = true;
                Write($"the results of quest {id} begin: nothing more is loaded in this stage");
            }

            if (!_questEnding && !_loadsAgain) return;
            bool loads = SameStageLoads();
            if (_questEnding && loads && state < 2)
            {
                _loadsAgain = true;
                WorkAgain(now, "the same stage is loaded again after the quest");
            }
            if (loads && _loadsAgain) _stageAt = now;   // SettleSeconds count from the end of the loading
            else if (now - _stageAt >= Cfg.SettleSeconds) _loadsAgain = false;
        }

        private void WorkAgain(double now, string why)
        {
            _questEnding = false;
            _stageAt = now;
            ResetSearch();
            Write($"{why}: ammo is loaded again");
        }

        // The stage in which the hunter is gets loaded again. Its number stays the same: the change is pending for one frame, after that one of
        // the areas is not loaded for some seconds.
        private bool SameStageLoads()
        {
            long a = AreaPtr();
            int s = a != 0 ? I32(a + 0xD328, -1) : -1;
            if (s <= 0 || s != _stage || I32(a + 0xD320, -1) != s) return false;
            if (U8(a + 0xD330, 0) != 0) return true;
            int areas = Math.Min(8, I32(a + 0x803C, 0));
            for (int i = 0; i < areas; i++)
            {
                long ar = Ptr(a + 0x8048 + i * 8L);
                if (ar != 0 && U8(ar + 0x38, 1) == 0) return true;
            }
            return false;
        }

        // ---------- gates (all reads) ----------
        // Returns null when the plugin may act, otherwise why not.
        private string Gate(long pl, double now)
        {
            var c = Cfg;
            if (pl == 0) return "no main player";
            if ((U8(pl + 0xC, 0) & 0xE) == 0) return "player not active";
            if (Ptr(pl + 0x7948) != pl) return "pop controller owner differs";
            if (_questEnding) return "quest ended";

            long a = AreaPtr();
            if (a == 0) return "no sMhArea";
            if (U8(a + 0xD330) != 0 || U8(a + 0xD2E8) != 0 || U8(a + 0xD314) != 0 || !TryRead(a + 0x8040, out long jump) || jump != 0)
                return "stage change pending";
            int cur = I32(a + 0xD328, -1);
            if (I32(a + 0xD334, -2) != cur) return "stage just changed";
            if (U8(a + 0xD2EA) != 0) return "town";
            if (!c.FieldStages.Contains(cur)) return $"stage {cur} not in FieldStages";
            int areas = I32(a + 0x803C, -1);
            if (areas < 1 || areas > 8) return $"area count {areas}";
            for (int i = 0; i < areas; i++)
            {
                long ar = Ptr(a + 0x8048 + i * 8L);
                if (ar == 0 || U8(ar + 0x38, 0) == 0) return "area still loading";
            }
            if (now - _stageAt < c.SettleSeconds || now - _playerAt < c.SettleSeconds) return "settling";

            long sp = Ptr(_exe + RvaPlayerMgr);
            if (sp == 0) return "no sPlayer";

            // the game's own pickup gates
            if (!(F32(sp + 0xB008, 1f) <= 0f)) return "pickups blocked (sPlayer+0xB008)";
            long pad = Ptr(_exe + RvaPad);
            if (pad == 0) return "no pad object";
            if ((U32(pad + 0xE68) & 2) != 0 || (U32(pad + 0xE88) & 2) != 0) return "input locked (menu?)";
            if ((U32(pl + 0x8954) & 0x7000) != 0) return "pickups blocked (pl+0x8954)";
            for (int k = 0; k < 5; k++) if (I32(pl + 0x7B70 + k * 4, 2) == 2) return "a pickup is already running";
            long hp = Ptr(pl + 0x7630);
            if (hp == 0 || !(F32(hp + 0x64, 0f) > 0f)) return "hunter down";
            return null;
        }

        // The name of the player's current action (action controller: set pl+0x6274, id pl+0x6278; object
        // [[pl+0x6230 + set*0x10] + id*8]; name pointer act+0x20), for example "WP_01::IDLE" or "COMMON::RUN"
        private string CurrentActionName(long pl)
        {
            try
            {
                int set = I32(pl + 0x6274, -1), id = I32(pl + 0x6278, -1);
                if (set < 0 || set > 3 || id < 0) return $"?{set}:{id}";
                long arr = Ptr(pl + 0x6230 + set * 0x10L);
                if (arr == 0 || (uint)id >= U32(pl + 0x6238 + set * 0x10L, 0)) return $"?{set}:{id}";   // count at +8
                long act = Ptr(arr + id * 8L);
                if (act == 0) return $"?{set}:{id}";
                long np = Ptr(act + 0x20);
                if (np == 0) return $"?{set}:{id}";
                var b = new byte[48];
                if (!TryReadBytes(np, b, b.Length)) return $"?{set}:{id}";
                int z = Array.IndexOf(b, (byte)0);
                return System.Text.Encoding.ASCII.GetString(b, 0, z < 0 ? b.Length : z);
            }
            catch { return "?"; }
        }

        // PickWhileDrawn: every action is allowed except the ones that use the slinger ammo right now, and the game's own pickup
        private static readonly string[] AmmoInUse = { "SLINGER", "CLAW", "SHOT", "BUST", "PICK", "POP" };
        private bool CalmAction(long pl, out string name)
        {
            name = CurrentActionName(pl);
            if (name.StartsWith("?")) return false;
            string a = name.ToUpperInvariant();
            foreach (var w in AmmoInUse) if (a.Contains(w)) return false;
            return true;
        }

        // The game's pickup timing test, re-done with reads only: with pl+0x8948 bit 5 clear, some transition of the current
        // action ([pl+0x14F8]+0x4E10, count +0x4E60) must allow a pickup of this category.
        private bool PickupTimingOk(long pl, int category, out string why)
        {
            long b = Ptr(pl + 0x7D20);
            bool anyBuff(long blk) => blk != 0 && (U8(blk + 0x660, 1) | U8(blk + 0x661, 1) | U8(blk + 0x662, 1)) != 0;
            bool catFree(int k) => k == 8 || ((k - 2) & ~6) != 0;
            if (((U32(pl + 0x8948, 0) >> 5) & 1) != 0)
            {
                bool blocked = anyBuff(b) && !catFree(category);
                why = blocked ? "blocked (bit 5 path)" : "ok (bit 5 path)";
                return !blocked;
            }
            long ctl = Ptr(pl + 0x14F8);
            if (ctl == 0) { why = "no action controller"; return false; }
            if (!TryRead(ctl + 0x4E60, out ulong n) || n == 0 || n > 10) { why = $"no pickup transition in the current action (n={n})"; return false; }
            for (ulong i = 0; i < n; i++)
            {
                long t = Ptr(ctl + 0x4E10 + (long)i * 8);
                if (t == 0) continue;
                int k = I32(t + 0x38, -1);
                long tp = Ptr(t + 0x10);
                if (tp == 0) continue;
                bool okK = k == 8 || k == category;
                bool okW = U8(t + 0x3D, 0) != 0 || (U32(tp + 0x893C) & 8) == 0;
                long b2 = Ptr(tp + 0x7D20);
                if (b2 == 0) continue; // the game itself would crash here; treat as "no"
                bool okB = !anyBuff(b2) || catFree(k);
                if (okK && okW && okB) { why = $"ok (transition {i + 1}/{n}, kind {k})"; return true; }
            }
            why = $"the current action does not allow a pickup ({n} transitions, category {category})";
            return false;
        }

        // ---------- unit classes (no game code is called) ----------
        // 0 = other, 1 = uGm000 family with the expected filler and message handler, 2 = the same and uGm000_014
        private readonly Dictionary<long, byte> _kind = new();

        private long DtiOf(long vt)
        {
            if (!TryRead(vt + 0x20, out long fn) || !InExe(fn)) return 0;
            var b = new byte[8];
            if (!TryReadBytes(fn, b, 8) || b[0] != 0x48 || b[1] != 0x8D || b[2] != 0x05 || b[7] != 0xC3) return 0;
            long dti = fn + 7 + BitConverter.ToInt32(b, 3);
            return InExe(dti) ? dti : 0;
        }

        // the message handler, or a 5-byte "jmp rel32" thunk to it (uGm000_002, the field Brightmoss, has such a thunk)
        private bool IsGmHandler(long handler)
        {
            if (handler == _exe + RvaGmHandler || handler == _exe + RvaGm014Handler) return true;
            var b = new byte[5];
            if (!InExe(handler) || !TryReadBytes(handler, b, 5) || b[0] != 0xE9) return false;
            long target = handler + 5 + BitConverter.ToInt32(b, 1);
            return target == _exe + RvaGmHandler || target == _exe + RvaGm014Handler;
        }

        // class name from the DTI (+8 = name pointer), for the logs only
        private readonly Dictionary<long, string> _className = new();
        private string GmClass(long vt)
        {
            if (_className.TryGetValue(vt, out var n)) return n;
            n = "?";
            long dti = DtiOf(vt);
            if (dti != 0 && TryRead(dti + 8, out long np) && np != 0)
            {
                var b = new byte[48];
                if (TryReadBytes(np, b, b.Length)) { int z = Array.IndexOf(b, (byte)0); n = System.Text.Encoding.ASCII.GetString(b, 0, z < 0 ? b.Length : z); }
            }
            if (_className.Count < 4096) _className[vt] = n;
            return n;
        }
        private readonly HashSet<long> _otherClassLogged = new();

        private byte KindOf(long vt)
        {
            if (_kind.TryGetValue(vt, out var k)) return k;
            k = 0;
            if (InExe(vt) && TryRead(vt + 0x1F8, out long fill) && fill == _exe + RvaFill
                && TryRead(vt + 0xA0, out long handler) && IsGmHandler(handler))
            {
                long dti = DtiOf(vt);
                bool family = false, is014 = false;
                long d = dti;
                for (int i = 0; d != 0 && i < 32; i++)
                {
                    uint id = U32(d + 0x34, 0);
                    if (i == 0 && id == IdGm000_014) is014 = true;
                    if (id == IdGm000) { family = true; break; }
                    d = TryRead(d + 0x20, out long parent) && InExe(parent) ? parent : 0;
                }
                if (family) k = (byte)(is014 ? 2 : 1);
            }
            if (_kind.Count < 4096) _kind[vt] = k;
            return k;
        }

        // ---------- scan ----------
        private ulong _lineMask;          // lines where uGm000-family units were seen
        private double _nextFullWalk;
        private readonly int[] _lineCounts = new int[32];
        private readonly Dictionary<long, double> _recent = new(); // gm -> time picked (compared only, never used as a pointer)

        private sealed class Cand
        {
            public long Gm; public bool Is014; public int Type, Count, DropType; public float Dist2; public bool ChangesType;
        }

        private sealed class ScanInfo
        {
            public int Lines, Units, Family, InRange; public double Ms; public bool Full;
            public readonly Dictionary<string, int> Rejects = new();
            public readonly List<string> Nearby = new();
            public void Reject(string r) { Rejects[r] = Rejects.TryGetValue(r, out var n) ? n + 1 : 1; }
            public string RejectText() => Rejects.Count == 0 ? "-" : string.Join(", ", Rejects.Select(kv => $"{kv.Key} x{kv.Value}"));
        }

        private Cand Scan(long pl, bool isKey, double now, ScanInfo info)
        {
            var c = Cfg;
            var sw = Stopwatch.StartNew();
            long um = Ptr(_exe + RvaUnitMgr);
            if (um == 0) { info.Reject("no sMhUnit"); return null; }
            if (!TryRead(pl + 0x160, out V3 pp)) { info.Reject("no player position"); return null; }
            int lines = (int)Math.Min(U32(um + 0x3E38, 0), 32u);
            // All lines on a key press, after a stage change and every 60 s. Otherwise the lines where ammo objects were
            // seen in this stage, plus every line whose unit count went up since the last scan (a new drop raises it).
            bool full = isKey || now >= _nextFullWalk;
            if (full) _nextFullWalk = now + 60.0;
            info.Full = full;
            ulong walk = full ? ulong.MaxValue : _lineMask;
            for (int i = 0; i < lines; i++)
            {
                int cnt = U16(um + 0x38 + i * 0xF8L + 0x62);
                if (cnt > _lineCounts[i]) walk |= 1UL << i;
                _lineCounts[i] = cnt;
            }
            ulong seen = 0;
            float range = c.RangeMeters * 100f, height = c.MaxHeightMeters * 100f, range2 = range * range;
            float logRange = Math.Max(1000f, range);   // the key log covers at least the pickup range
            float logRange2 = logRange * logRange;
            int curType = I32(pl + 0x8208, -1);
            int curCount = curType >= 0 && curType < EmptyType ? I32(pl + 0x7E20 + curType * 0x18L, 0) : 0;
            int curMax = curType >= 0 && curType < EmptyType ? I32(pl + 0x7E28 + curType * 0x18L, 0) : 0;
            long lastPile = Ptr(pl + 0x7C30);
            _livePile = IsLivePile(lastPile);
            _spent = SlingerSpent(pl, curType, curCount);
            _stashLive = StashLive(pl, curType);
            Cand best = null;
            int total = 0;
            var blk = new byte[0x4F0]; // gm +0x92C .. +0xE1C

            foreach (var key in _recent.Where(kv => now - kv.Value > 3.0).Select(kv => kv.Key).ToList()) _recent.Remove(key);

            for (int i = 0; i < lines; i++)
            {
                if (((walk >> i) & 1) == 0) continue;
                info.Lines++;
                long line = um + 0x38 + i * 0xF8L;
                long u = Ptr(line + 0x48);
                int cap = U16(line + 0x62) + 64;
                for (int n = 0; u != 0 && n < cap && total < 20000; n++, total++)
                {
                    if (!TryRead(u, out UnitHead h)) break;
                    long next = Plausible(h.Next) ? h.Next : 0;
                    byte kind = InExe(h.Vtable) ? KindOf(h.Vtable) : (byte)0;
                    if (kind == 0 && isKey && InExe(h.Vtable) && !_otherClassLogged.Contains(h.Vtable) && U8(u + 0x281, 0) == 1)
                    {
                        string cn = GmClass(h.Vtable);
                        if (cn.StartsWith("uGm") && _otherClassLogged.Count < 64 && _otherClassLogged.Add(h.Vtable))
                            Write($"KEY: ammo-like unit of a class this plugin does not handle: {cn} vtable exe+0x{h.Vtable - _exe:X} " +
                                  $"(fill slot exe+0x{Ptr(h.Vtable + 0x1F8) - _exe:X}, handler exe+0x{Ptr(h.Vtable + 0xA0) - _exe:X}) at 0x{u:X}");
                    }
                    if (kind != 0)
                    {
                        info.Family++;
                        seen |= 1UL << i;
                        Consider(u, h, kind == 2, pp, range2, height, logRange2, isKey, curType, curCount, curMax, lastPile, blk, info, ref best);
                    }
                    u = next;
                }
            }
            info.Units = total;
            _lineMask |= seen; // never forgets a line within a stage (cleared by ResetSearch)
            info.Ms = sw.Elapsed.TotalMilliseconds;
            return best;
        }

        private static int U16(long address) => TryRead(address, out ushort v) ? v : 0;

        // The object's ammo does not all fit: the game would drop the rest as a new pile and remove the pile dropped
        // before ([pl+0x7C30], of any type). null = may be picked anyway.
        private bool _livePile;

        // The pile the player dropped last is still on the ground and could still be picked up. A pile that was picked
        // up stays alive (disabled) until its 120 s timer ends, so being alive is not enough.
        private static bool IsLivePile(long lp) =>
            lp != 0 && (U8(lp + 0xC, 0) & 0xE) != 0 && I32(lp + 0xBFC, 1) == 0
            && (U32(lp + 0xE14) & 0x2710) == 0 && (U32(lp + 0x92C) & 0x2800) == 0 && I32(lp + 0xDD8, 0) > 0;
        private string SlingerText(long pl)
        {
            int t = I32(pl + 0x8208, -1);
            int n = t >= 0 && t < EmptyType ? I32(pl + 0x7E20 + t * 0x18L, 0) : 0, mx = t >= 0 && t < EmptyType ? I32(pl + 0x7E28 + t * 0x18L, 0) : 0;
            return $"{t}:{n}/{mx} (stash {I32(pl + 0x8284, -1)}:{I32(pl + 0x8288, -1)}, net flag {U8(pl + 0x8280, 0xFF)}, second save {I32(pl + 0x13CD4, -1)}:{I32(pl + 0x13CD8, -1)}, counts as empty {SlingerSpent(pl, t, n)})";
        }
        // types for which the game drops nothing when the slinger has 0 shots of that type (the types that are not made
        // from a pouch item)
        private static bool ZeroCountIsEmpty(int t) => (t >= 0 && t <= 3) || t == 9 || (t >= 14 && t <= 17) || (t >= 26 && t <= 29);
        // a slinger with 0 shots left that may be treated as empty (not the capture net, flag pl+0x8280)
        private bool SlingerSpent(long pl, int curType, int curCount) =>
            curType >= 0 && curType < EmptyType && curCount <= 0 && ZeroCountIsEmpty(curType) && U8(pl + 0x8280, 1) == 0 && !StashLive(pl, curType);
        // the game keeps the hunter's ammo in a stash (pl+0x8284 type / +0x8288 count) while the capture net or an
        // item-backed type is loaded. Loading over a live stash would drop it as a pile (removing the earlier pile) or
        // overwrite it, so the automatic pickup leaves an empty or spent slinger alone while the stash holds ammo
        // (the game's own test is the same: type != 0x1E, count > 0, type != the loaded type).
        private bool StashLive(long pl, int curType)
        {
            int st = I32(pl + 0x8284, -1), sc = I32(pl + 0x8288, -1);
            if (st == -1 && sc == -1) return true;   // unreadable: be careful
            return st != EmptyType && sc > 0 && st != curType;
        }
        private bool _spent, _stashLive;
        private readonly HashSet<long> _autoSeen = new();   // objects already written as "AUTO not picked" in this stage

        private string OverflowRefusal(bool pile, bool isKey)
        {
            if (pile) return "pile does not fit";                      // never re-drop a pile
            if (isKey) return null;                                    // like a normal pickup
            if (!Cfg.AutoOverflow) return "does not fit";
            if (_livePile) return "does not fit while a dropped pile is on the ground";
            return null;
        }

        private void Consider(long gm, UnitHead h, bool is014, V3 pp, float range2, float height, float logRange2, bool isKey,
                              int curType, int curCount, int curMax, long lastPile, byte[] blk, ScanInfo info, ref Cand best)
        {
            if (!TryRead(gm + 0x160, out V3 gp)) { info.Reject("no position"); return; }
            float dx = gp.X - pp.X, dy = gp.Y - pp.Y, dz = gp.Z - pp.Z;
            float d2 = dx * dx + dy * dy + dz * dz;
            bool inRange = d2 <= range2 && Math.Abs(dy) <= height;
            bool wantLog = isKey && Cfg.LogNearbyOnKey && d2 <= logRange2;
            if (!inRange && !wantLog) return;

            byte isAmmo = U8(gm + 0x281, 0);
            if (!TryReadBytes(gm + 0x92C, blk, blk.Length)) { if (inRange) info.Reject("unreadable"); return; }
            uint f92C = BitConverter.ToUInt32(blk, 0), f930 = BitConverter.ToUInt32(blk, 4);
            int fBFC = BitConverter.ToInt32(blk, 0xBFC - 0x92C);
            byte f4F8 = U8(gm + 0x4F8, 0);   // the pickup point +0x480 is switched on
            int type = BitConverter.ToInt32(blk, 0xDC0 - 0x92C), item = BitConverter.ToInt32(blk, 0xDD0 - 0x92C), count = BitConverter.ToInt32(blk, 0xDD8 - 0x92C);
            uint fE14 = BitConverter.ToUInt32(blk, 0xE14 - 0x92C);
            int dropType = -1; byte shoot = 0, timerOn = 0; float elapsed = 0, limit = 0;
            if (is014)
            {
                dropType = I32(gm + 0x10C8, -1);
                shoot = U8(gm + 0x10F4, 1);
                timerOn = U8(gm + 0x10E8, 0);
                elapsed = F32(gm + 0x10E0, 0); limit = F32(gm + 0x10E4, 0);
            }

            string why = null;
            if (h.State != 8) why = $"state {h.State}";
            else if (isAmmo != 1) why = "not slinger ammo";
            else if (type < 0 || type >= EmptyType) why = $"type {type}";
            else if (!TypeAllowed(type)) why = $"type {type} not selected";
            // available = enable state 0 and the pickup point switched on (the game's own gate); see the header
            else if (fBFC != 0) why = fBFC == 1 ? "used (BFC 1)" : $"not available (BFC {fBFC})";
            else if (f4F8 == 0) why = "pickup point off (4F8 0)";
            else if ((f92C & 0x800) != 0) why = "removed (92C 0x800)";
            else if ((f92C & 0x2000) != 0) why = "button off (92C 0x2000)";
            else if ((fE14 & 0x2710) != 0) why = "consumed / busy";
            else if (item != 0) why = "item, not ammo";
            else if (count <= 0) why = "empty";
            else if (is014 && shoot != 0) why = "still flying";
            else if (is014 && dropType != 0 && dropType != 3) why = $"drop type {dropType}";
            else if (is014 && timerOn != 0 && limit > 0 && elapsed >= limit - 0.5f) why = "about to vanish";
            else if (_recent.ContainsKey(gm)) why = "just picked";
            bool changes = false;
            if (why == null)
            {
                bool pile = is014 && dropType == 3;
                if (curType == EmptyType && _stashLive) why = "the game holds saved ammo (stash)";
                else if (curType == EmptyType || (_spent && curType != type)) { }   // 0 shots of a plain type = empty
                else if (curType == type)
                {
                    int room = curMax - curCount;
                    if (room <= 0) why = "slinger full";
                    else if (room < count) why = OverflowRefusal(pile, isKey);
                }
                else if (!pile && gm != lastPile && (isKey ? Cfg.KeyMayChangeType : (Cfg.AutoMayChangeType && !_livePile))) changes = true;
                else why = !isKey && Cfg.AutoMayChangeType && !pile && _livePile ? "other type (a dropped pile is still on the ground)"
                         : curCount <= 0 && curType >= 0 && curType < EmptyType ? "other type (0 shots of an item-backed type or the capture net)" : "other type";
            }
            if (wantLog)
                info.Nearby.Add($"{(is014 ? "uGm000_014" : "uGm000")} 0x{gm:X} {Math.Sqrt(d2) / 100:0.0} m (dy {dy / 100:0.0}) state {h.State} line {h.LineNo & 0xFF} " +
                                $"{GmClass(h.Vtable)} ammo {isAmmo} type {type} count {count} item {item} BFC {fBFC} 4F8 {f4F8} 930 {f930:X} 92C {f92C:X} E14 {fE14:X}" +
                                (is014 ? $" drop {dropType} shoot {shoot} timer {elapsed:0.0}/{limit:0.0}" : "") + $" -> {(inRange ? why ?? "OK" : "out of range")}");
            if (!inRange) return;
            info.InRange++;
            // for the automatic pickup, write the fields of each object within range that is not picked for one of
            // these reasons once per stage (at most 60), so a case "the game lets me pick it up but the plugin does not"
            // can be seen in the log without pressing the key
            if (!isKey && why != null && (why.StartsWith("used") || why.StartsWith("removed") || why.StartsWith("button off") || why.StartsWith("not available") || why.StartsWith("pickup point off") || why == "consumed / busy" || why.StartsWith("other type")) && _autoSeen.Count < 60 && _autoSeen.Add(gm))
                Write($"AUTO not picked: {(is014 ? "uGm000_014" : "uGm000")} 0x{gm:X} {Math.Sqrt(d2) / 100:0.0} m (dy {dy / 100:0.0}) line {h.LineNo & 0xFF} " +
                      $"{GmClass(h.Vtable)} type {type} count {count} item {item} BFC {fBFC} 4F8 {f4F8} 930 {f930:X} 92C {f92C:X} E14 {fE14:X}" +
                      (is014 ? $" drop {dropType}" : "") + $"; slinger {curType}:{curCount}/{curMax} -> {why}");
            if (why != null) { info.Reject(why); return; }
            // the nearest one; an object of the loaded type (or any, when empty) always wins over one that changes the type
            bool better = best == null
                          || (best.ChangesType && !changes)
                          || (best.ChangesType == changes && d2 < best.Dist2);
            if (better)
                best = new Cand { Gm = gm, Is014 = is014, Type = type, Count = count, DropType = dropType, Dist2 = d2, ChangesType = changes };
        }

        // ---------- the pickup ----------
        private int _pickups, _keyPickups;
        private bool _listenersLogged;

        private bool TryPickup(long pl, Cand cand, bool isKey, out string result)
        {
            long gm = cand.Gm;
            long pop = pl + 0x7940;
            // re-check the object in this same frame
            if (!TryRead(gm, out UnitHead h) || h.State != 8 || KindOf(h.Vtable) == 0) { result = "target changed"; return false; }

            NativeMemory.Clear((void*)_req, 0x28);
            *(long*)(_req + 0x00) = _exe + RvaReqVtbl;
            *(long*)(_req + 0x08) = gm;
            *(int*)(_req + 0x10) = 0x21;
            *(int*)(_req + 0x14) = 0x1F;
            *(int*)(_req + 0x18) = 8;
            _fFill((nint)gm, _req);
            int type = *(int*)(_req + 0x14), category = *(int*)(_req + 0x18), item = *(int*)(_req + 0x1C), count = *(int*)(_req + 0x20);
            byte cannot = *(byte*)(_req + 0x24);
            if (type < 0 || type >= EmptyType || count <= 0 || item != 0 || cannot != 0)
            {
                result = $"request refused (type {type}, count {count}, item {item}, cannot {cannot})";
                return false;
            }
            int curType = I32(pl + 0x8208, -1);
            int curCount = curType >= 0 && curType < EmptyType ? I32(pl + 0x7E20 + curType * 0x18L, 0) : 0;
            int curMax = curType >= 0 && curType < EmptyType ? I32(pl + 0x7E28 + curType * 0x18L, 0) : 0;
            bool spent = SlingerSpent(pl, curType, curCount);
            if (!isKey && curType == EmptyType && StashLive(pl, curType)) { result = "the game holds saved ammo (stash)"; return false; }
            if (curType != EmptyType && curType != type && !spent && !cand.ChangesType) { result = $"type {type} differs from the slinger ({curType})"; return false; }
            // an automatic type change drops the loaded ammo as a new pile, which would remove a pile dropped earlier
            if (!isKey && curType != EmptyType && curType != type && !spent && cand.ChangesType && IsLivePile(Ptr(pl + 0x7C30)))
            { result = "other type (a dropped pile is still on the ground)"; return false; }
            if (curType == type && curMax - curCount < count)
            {
                _livePile = IsLivePile(Ptr(pl + 0x7C30));
                var refusal = OverflowRefusal(cand.Is014 && cand.DropType == 3, isKey);
                if (refusal != null) { result = refusal; return false; }
            }

            string timing = "not checked";
            if (Cfg.RespectPickupTiming && !PickupTimingOk(pl, category, out timing))
            {
                // PickWhileDrawn: the game has no pickup transition in many weapon actions; allow the ones that do not use the ammo
                if (!(Cfg.PickWhileDrawn && CalmAction(pl, out string an))) { result = timing + (Cfg.PickWhileDrawn ? $"; action {CurrentActionName(pl)} uses the slinger ammo or is a pickup" : ""); return false; }
                timing += $"; allowed in action {an} (PickWhileDrawn)";
            }
            if (I32(pl + 0x7B74, 2) == 2) { result = "a pickup is already running"; return false; }

            if (!_listenersLogged) { _listenersLogged = true; Write($"pop listeners at pl+0x7B88: {I32(pl + 0x7B88, -1)}"); }

            _fSetTarget((nint)pop, _req);
            int st = I32(pl + 0x7B74, -1);
            if (st != 1 || Ptr(pl + 0x7A28) != gm || Ptr(pl + 0x7AB0) != gm)
            {
                result = $"SetPickupTarget did not take (state {st})";
                return false; // state 1 is cleared by the game on the next player update
            }
            _fBegin((nint)pop);
            st = I32(pl + 0x7B74, -1);
            if (st != 2) { result = $"BeginPickup did not start (state {st})"; return false; }
            _fEnd((nint)pop);
            st = I32(pl + 0x7B74, -1);
            if (st != 0)
            {
                _fCancel((nint)pop);
                result = $"EndPickup did not finish (state {st}); cancelled, state now {I32(pl + 0x7B74, -1)}; nothing loaded";
                return false;
            }
            int t2 = I32(pl + 0x7A34, -1), n2 = I32(pl + 0x7A40, 0);
            if (t2 < 0 || t2 >= EmptyType || n2 <= 0) { result = $"consumed, but the copied type/count is odd ({t2}/{n2}); nothing loaded"; return false; }
            _fLoad((nint)pl, t2, n2);
            VisArg arg = new() { Type = (uint)t2, Show = 1 };
            _fVisual((nint)pl, (nint)(&arg));

            _recent[gm] = Now;
            int newType = I32(pl + 0x8208, -1);
            int newCount = newType >= 0 && newType < EmptyType ? I32(pl + 0x7E20 + newType * 0x18L, 0) : 0;
            int newMax = newType >= 0 && newType < EmptyType ? I32(pl + 0x7E28 + newType * 0x18L, 0) : 0;
            result = $"PICKED {(cand.Is014 ? "uGm000_014" : "uGm000")} 0x{gm:X} at {Math.Sqrt(cand.Dist2) / 100:0.0} m: type {t2} x{n2} (category {category}, timing {timing}); " +
                     $"slinger {curType}:{curCount}/{curMax} -> {newType}:{newCount}/{newMax}; object now BFC {I32(gm + 0xBFC, -1)} 92C {U32(gm + 0x92C):X}" +
                     (cand.Is014 ? $" drop type {cand.DropType}" : "") + (newType == t2 && newCount <= 0 ? " WARNING: count 0 after loading" : "");
            return true;
        }

        // ---------- main loop ----------
        private int _scans, _found, _failed;
        private double _scanMs, _gameBusyAt = -100;
        private const double GameBusySeconds = 1.5;
        private readonly Dictionary<string, int> _reasons = new();
        private int _updateErrors;

        public void OnUpdate(float deltaTime)
        {
            EmbeddedModMenu.EmbeddedMenu.Update();
            try
            {
                var c = Cfg;
                if (c == null) return;
                double now = Now;
                SaveRangeIfDue();
                bool front = GameInFront();
                if (Edge(_vkToggle, front, ref _toggleWas)) SetEnabled(!c.Enabled, "key"); // also says so when it cannot work
                bool keyPressed = Edge(_vkPick, front, ref _pickWas);
                if (!_fnOk || _req == 0) { BrokenNotice(c, now); return; }
                FollowQuest(now);   // also while the automatic pickup is switched off

                long pl = 0;
                try { pl = Player.MainPlayer?.Instance ?? 0; } catch { pl = 0; }
                TrackStage(now, pl);
                // The game's own pickup action: it consumes the object at an animation event and loads the ammo a little
                // later, so nothing is done while any pop state is 2 and for GameBusySeconds after it was last seen.
                if (pl != 0)
                    for (int k = 0; k < 5; k++)
                        if (I32(pl + 0x7B70 + k * 4, 0) == 2) { _gameBusyAt = now; break; }
                if (!c.Enabled && !keyPressed) return;
                if (!keyPressed && now < _nextScan) return;
                _nextScan = now + c.ScanSeconds;

                string gate = Gate(pl, now);
                if (gate == null && now - _gameBusyAt < GameBusySeconds) gate = "the game's own pickup just ran";
                if (gate == null && now - _lastPickupAt < c.MinSecondsBetweenPickups) gate = "too soon after the last pickup";
                if (gate != null)
                {
                    if (keyPressed) Write($"KEY: nothing done: {gate} (stage {_stage})");
                    else Count(gate);
                    Report(now);
                    return;
                }

                var info = new ScanInfo();
                var cand = Scan(pl, keyPressed, now, info);
                _scans++;
                _scanMs += info.Ms;
                if (keyPressed)
                {
                    Write($"KEY: scan of {info.Units} units in {info.Lines} lines{(info.Full ? " (full)" : "")} took {info.Ms:0.00} ms; ammo objects {info.Family}, in range {info.InRange}; " +
                          $"rejected: {info.RejectText()}; slinger {SlingerText(pl)}; pop state {I32(pl + 0x7B74, -1)}");
                    foreach (var s in info.Nearby) Write("    " + s);
                }
                if (cand == null)
                {
                    if (keyPressed) Write("KEY: no ammo to pick up");
                    foreach (var kv in info.Rejects) _reasons[kv.Key] = (_reasons.TryGetValue(kv.Key, out var n) ? n : 0) + kv.Value;
                    Report(now);
                    return;
                }
                _found++;
                bool ok = TryPickup(pl, cand, keyPressed, out var result);
                if (ok)
                {
                    _lastPickupAt = now;
                    _pickups++;
                    if (keyPressed) _keyPickups++;
                    Write($"{(keyPressed ? "KEY" : "AUTO")}: {result} (stage {_stage})");
                }
                else
                {
                    _failed++;
                    if (keyPressed) Write($"KEY: not picked: {result}");
                    else Count(result);
                    // do not retry the same object for about a second; one that does not fit (the request count can be
                    // larger than the object's own count because of the skill bonus) for the full 3 s
                    _recent[cand.Gm] = result.Contains("fit") ? now : now - 2.0;
                }
                Report(now);
            }
            catch (Exception e)
            {
                if (++_updateErrors <= 20) Write($"update error: {e.GetType().Name}: {e.Message}");
                if (_updateErrors == 1) { try { Log.Error($"[SlingerAutoLoad] update error (only the first one is written here): {e.GetType().Name}: {e.Message}"); } catch { } }
            }
        }

        private void Count(string reason)
        {
            if (reason.StartsWith("too soon") || reason == "town" || reason.StartsWith("stage ") || reason == "settling") return;
            if (reason.Length > 60) reason = reason.Substring(0, 60);
            _reasons[reason] = (_reasons.TryGetValue(reason, out var n) ? n : 0) + 1;
        }

        // one summary line every 30 s while the automatic pickup is on
        private void Report(double now)
        {
            if (now < _nextReport) return;
            _nextReport = now + 30.0;
            if (_scans == 0 && _reasons.Count == 0) return;
            Write($"AUTO summary: scans {_scans} (avg {(_scans > 0 ? _scanMs / _scans : 0):0.00} ms), candidates {_found}, not picked {_failed}, pickups so far {_pickups}; " +
                  $"line mask 0x{_lineMask:X}; skipped: {(_reasons.Count == 0 ? "-" : string.Join(", ", _reasons.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} x{kv.Value}")))}");
            _scans = _found = _failed = 0;
            _scanMs = 0;
            _reasons.Clear();
        }

        // ---------- notice when the start check failed ----------
        // Automatic pickup is on by default, so without this a failed start check would leave the player with no sign at
        // all. While Enabled and ShowToggleMessage are on, the "Cannot start" chat line is shown once per game start,
        // SettleSeconds after the hunter is first in a loaded field stage (the same reads as the stage part of Gate). On a
        // build other than 421810 the stage cannot be read, so there it comes SettleSeconds after the main player first
        // exists. Reads only; nothing else is done in this state.
        private bool _brokenNoticeShown;
        private double _brokenHereAt = -1, _nextBrokenRead;

        private void BrokenNotice(Config c, double now)
        {
            if (_brokenNoticeShown || _unloading || !c.Enabled || !c.ShowToggleMessage || now < _nextBrokenRead) return;
            _nextBrokenRead = now + 0.5;
            bool here;
            if (_memOk) here = InLoadedFieldStage(c);
            else
            {
                long p0 = 0;
                try { p0 = Player.MainPlayer?.Instance ?? 0; } catch { p0 = 0; }
                here = p0 != 0;
            }
            if (!here) { _brokenHereAt = -1; return; }
            if (_brokenHereAt < 0) { _brokenHereAt = now; return; }
            if (now - _brokenHereAt < c.SettleSeconds) return;
            _brokenNoticeShown = true;
            Write("the start check failed: the 'cannot start' chat line was shown");
            Chat(CannotStartText());
        }

        private bool InLoadedFieldStage(Config c)
        {
            long a = AreaPtr();
            if (a == 0) return false;
            if (U8(a + 0xD330) != 0 || U8(a + 0xD2E8) != 0 || U8(a + 0xD314) != 0 || !TryRead(a + 0x8040, out long jump) || jump != 0) return false;
            int cur = I32(a + 0xD328, -1);
            if (I32(a + 0xD334, -2) != cur || U8(a + 0xD2EA) != 0) return false;
            if (c.FieldStages == null || !c.FieldStages.Contains(cur)) return false;
            int areas = I32(a + 0x803C, -1);
            if (areas < 1 || areas > 8) return false;
            for (int i = 0; i < areas; i++)
            {
                long ar = Ptr(a + 0x8048 + i * 8L);
                if (ar == 0 || U8(ar + 0x38, 0) == 0) return false;
            }
            return true;
        }

        // only for the log, see FollowQuest
        public void OnQuestComplete(int questId) { try { Write($"quest complete {questId}"); } catch { } }
        public void OnQuestFail(int questId) { try { Write($"quest fail {questId}"); } catch { } }
        public void OnQuestAbandon(int questId) { try { Write($"quest abandon {questId}"); } catch { } }
        public void OnQuestReturn(int questId) { try { Write($"quest return {questId}"); } catch { } }
        public void OnQuestLeave(int questId) { try { Write($"quest leave {questId}"); } catch { } }
        public void OnQuestEnter(int questId) { try { Write($"quest enter {questId}"); } catch { } }
    }
}
