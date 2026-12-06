// Reine Regeln ohne Unity, offline geprueft (test\RespawnTest.cs).
using System;

namespace Senfdeckel.PoVRespawn
{
    public enum Decision { Wait, Stamp, Reset }

    public enum GuardAction { Keep, Rearm, Create }

    public static class Rules
    {
        public const int NoStamp = -1;

        // Stempel = Spieltag des letzten Resets (bzw. des ersten Besuchs). Stempel in der Zukunft (Zeit zurueckgesetzt)
        // wird nur neu gesetzt, nie geleert. Intervall unter 1 gilt als 1 (hoechstens ein Reset je Spieltag).
        public static Decision Decide(int today, int stamp, int interval, bool dueWithoutStamp)
        {
            if (stamp == NoStamp) return dueWithoutStamp ? Decision.Reset : Decision.Stamp;
            if (stamp > today) return Decision.Stamp;
            return today - stamp >= Math.Max(1, interval) ? Decision.Reset : Decision.Wait;
        }

        // Wie MoreDungeonResets: "(Clone)" weg, Leerzeichen weg.
        public static string CleanName(string goName)
        {
            return (goName ?? "").Replace("(Clone)", "").Trim();
        }

        public static bool IsListed(string name, string csv)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(csv)) return false;
            foreach (string part in csv.Split(','))
                if (string.Equals(part.Trim(), name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Wie OreMines selbst (ResetMines): Ortsname beginnt mit "BOM_" und enthaelt "Mine".
        public static bool IsMine(string locationName)
        {
            string n = CleanName(locationName);
            return n.StartsWith("BOM_", StringComparison.Ordinal) && n.Contains("Mine");
        }

        public static bool Roll(float chancePercent, float roll0to100)
        {
            return roll0to100 < chancePercent;
        }

        public static GuardAction Guard(bool spawnerFound, bool creatureAlive)
        {
            if (!spawnerFound) return GuardAction.Create;
            return creatureAlive ? GuardAction.Keep : GuardAction.Rearm;
        }

        public static bool Near(float ax, float ay, float az, float bx, float by, float bz, float tolerance)
        {
            float dx = ax - bx, dy = ay - by, dz = az - bz;
            return dx * dx + dy * dy + dz * dz <= tolerance * tolerance;
        }

        public const float LoadUnknown = -1f;

        // Ladezeit unbekannt (z. B. vor dem Plugin geladen) gilt als lange her.
        public static bool Settled(float now, float loadedAt, float settleSeconds)
        {
            return loadedAt == LoadUnknown || now - loadedAt >= settleSeconds;
        }

        // Innenraeume (Dungeons, Minen) liegen in Valheim gut 5000 m ueber dem Eingang.
        public static bool Interior(float y, float originY)
        {
            return y - originY > 1000f;
        }
    }

    // Namen der Stellen in fremden Mods und in Valheim, die das Plugin anspricht (offline gegen die DLLs geprueft).
    public static class Targets
    {
        public const string MdrResetter = "MoreDungeonResets.DungeonResetter";
        public const string MdrAwakePatch = "MoreDungeonResets.DungeonResetter+DungeonGenerator_Awake_Patch";
        public const string MdrEvaluate = "EvaluateDungeon";
        public const string MdrReset = "ResetDungeonSafe";
        public const string MdrStampKey = "MDR_LastResetDay";
        public const string OrePlugin = "OreMines.Plugin";
        public const string OreChanceField = "_oreSpawnChance";
        public const string ProxySpawn = "SpawnLocation";
        public const string ProxyInstance = "m_instance";
        public const string ProxyNview = "m_nview";
        public const string ZdoById = "m_objectsByID";
        public const string MineStampKey = "PoVRespawn_MineDay";
    }
}
