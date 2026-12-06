// PoV Respawn: laesst Valheim-Dungeons (ueber MoreDungeonResets) und die Erzminen von OreMines auf einem dedizierten
// Server nachspawnen. Zurueckgesetzt wird auf dem Spieler-PC, der den Dungeon bzw. die Mine gerade verwaltet (Besitzer
// des ZDO), im Hintergrund, sobald das Intervall um ist und kein Spieler drin ist. Befund und Entscheidungen:
// Docs\Respawn-Minen-Dungeons.md (Nutzer 05.12.2026: Intervall 7 Tage, Config + Plugin, Minen beim Hinlaufen).
// Gehoert auf den Server (gibt die Werte vor, Jotunn gleicht IsAdminOnly-Werte beim Verbinden ab) und zu allen Spielern.
// Gebaut mit csc (.NET Framework 4, C# 5): Tools\PoVRespawn\Build-PoVRespawn.ps1
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Utils;

namespace Senfdeckel.PoVRespawn
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(Jotunn.Main.ModGuid, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(MdrGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(OreGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    public class RespawnPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "senfdeckel.povrespawn";
        public const string PluginName = "PoV Respawn";
        public const string PluginVersion = "1.0.0";
        public const string MdrGuid = "com.loathe.MoreDungeonResets";
        public const string OreGuid = "blacks7ar.OreMines";

        internal static ManualLogSource Log;

        static ConfigEntry<bool> cfgDungeons, cfgTombstones, cfgMines;
        static ConfigEntry<int> cfgDungeonDays, cfgMineDays, cfgWaitSeconds;
        static ConfigEntry<string> cfgExcluded;

        internal static bool DungeonsOn { get { return cfgDungeons == null || cfgDungeons.Value; } }
        internal static int DungeonDays { get { return cfgDungeonDays == null ? 7 : cfgDungeonDays.Value; } }
        internal static string Excluded { get { return cfgExcluded == null ? "" : cfgExcluded.Value; } }
        internal static bool ProtectTombstones { get { return cfgTombstones == null || cfgTombstones.Value; } }
        internal static bool MinesOn { get { return cfgMines == null || cfgMines.Value; } }
        internal static int MineDays { get { return cfgMineDays == null ? 7 : cfgMineDays.Value; } }
        internal static float WaitSeconds { get { return cfgWaitSeconds == null ? 30f : cfgWaitSeconds.Value; } }
        internal static float SettleSeconds { get { return cfgSettleSeconds == null ? 10f : cfgSettleSeconds.Value; } }
        static ConfigEntry<int> cfgSettleSeconds;

        void Awake()
        {
            Log = Logger;
            cfgDungeons = Config.Bind("1 - Dungeons", "Enabled", true, Admin(
                "Valheim-Dungeons zuruecksetzen (braucht MoreDungeonResets; dessen eigene Intervall- und Dungeon-Schalter gelten dann nicht mehr)."));
            cfgDungeonDays = Config.Bind("1 - Dungeons", "Interval days", 7, Admin(
                "Spieltage zwischen zwei Resets eines Dungeons.", new AcceptableValueRange<int>(1, 500)));
            cfgExcluded = Config.Bind("1 - Dungeons", "Excluded dungeons", "", Admin(
                "Dungeon-Generatoren, die nie zurueckgesetzt werden, mit Komma getrennt (z. B. DG_DvergrBoss). Leer = alle."));
            cfgTombstones = Config.Bind("1 - Dungeons", "Protect tombstones", true, Admin(
                "Kein Reset, solange ein Grabstein im Dungeon liegt (sonst ginge er mit allem anderen verloren)."));
            cfgMines = Config.Bind("2 - Mines", "Enabled", true, Admin(
                "Erzminen von OreMines (BOM_*Mine*) zuruecksetzen: Adern neu wuerfeln, tote Wachen neu."));
            cfgMineDays = Config.Bind("2 - Mines", "Interval days", 7, Admin(
                "Spieltage zwischen zwei Resets einer Mine. Eine Mine ohne Stempel wird beim ersten Besuch zurueckgesetzt.",
                new AcceptableValueRange<int>(1, 500)));
            cfgWaitSeconds = Config.Bind("3 - Technik", "Owner wait seconds", 30, Admin(
                "So lange wartet der Spieler-PC nach dem Laden auf die Zustaendigkeit (Besitz), bevor er es beim naechsten Morgen erneut versucht.",
                new AcceptableValueRange<int>(5, 300)));
            cfgSettleSeconds = Config.Bind("3 - Technik", "Load settle seconds", 10, Admin(
                "Erst so viele Sekunden nach dem Laden zuruecksetzen: Die Objekte im Innenraum kommen vom Server als Letzte an.",
                new AcceptableValueRange<int>(0, 60)));

            var harmony = new Harmony(PluginGuid);
            Dungeons.Patch(harmony);
            Mines.Patch(harmony);
        }

        static ConfigDescription Admin(string text, AcceptableValueBase range = null)
        {
            return new ConfigDescription(text, range, new ConfigurationManagerAttributes { IsAdminOnly = true });
        }
    }
}
