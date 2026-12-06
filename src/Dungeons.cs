// Dungeon-Teil: ersetzt die Pruefung von MoreDungeonResets (EvaluateDungeon) und nutzt deren Loeschen + Neuerzeugen
// (ResetDungeonSafe, mit Queen-Fix). Unterschiede zu MDR:
// - Intervall, Ausnahmen und Grabstein-Schutz kommen vom Server (Jotunn), die Spieler-Config von MDR ist egal.
// - Beim Laden wartet der Spieler-PC bis zu "Owner wait seconds" auf den Besitz (MDR prueft nur einmal sofort und ist
//   auf einem dedizierten Server dann fast nie Besitzer).
// - Kein Reset, solange ein Grabstein drin liegt oder ein Objekt im Dungeon einem anderen Spieler gehoert.
// Der Stempel bleibt MDRs "MDR_LastResetDay", damit die vorhandenen Stempel der Welt weiter gelten.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Senfdeckel.PoVRespawn
{
    internal static class Dungeons
    {
        static MethodInfo mdrReset;
        static readonly Dictionary<int, string> lastNote = new Dictionary<int, string>();
        static readonly List<Player> tmpPlayers = new List<Player>();

        internal static void Patch(Harmony h)
        {
            Type resetter = AccessTools.TypeByName(Targets.MdrResetter);
            Type awakePatch = AccessTools.TypeByName(Targets.MdrAwakePatch);
            if (resetter == null || awakePatch == null) { RespawnPlugin.Log.LogWarning("MoreDungeonResets fehlt: Dungeon-Teil aus."); return; }
            MethodInfo eval = AccessTools.Method(resetter, Targets.MdrEvaluate, new[] { typeof(DungeonGenerator) });
            MethodInfo awake = AccessTools.Method(awakePatch, "Postfix", new[] { typeof(DungeonGenerator) });
            mdrReset = AccessTools.Method(resetter, Targets.MdrReset, new[] { typeof(DungeonGenerator) });
            if (eval == null || awake == null || mdrReset == null) { RespawnPlugin.Log.LogWarning("MoreDungeonResets hat eine andere Form: Dungeon-Teil aus."); return; }
            h.Patch(eval, new HarmonyMethod(typeof(Dungeons), "EvaluatePrefix"));
            h.Patch(awake, new HarmonyMethod(typeof(Dungeons), "AwakePrefix"));
            RespawnPlugin.Log.LogInfo("Dungeon-Teil aktiv (MoreDungeonResets gefunden).");
        }

        // Morgen-Pruefung von MDR (alle geladenen Dungeons) und mdr-interne Aufrufe.
        static bool EvaluatePrefix(DungeonGenerator __0)
        {
            try { if (__0 != null && Rules.Settled(Time.time, LoadClock.Get(__0), RespawnPlugin.SettleSeconds)) Evaluate(__0); }
            catch (Exception e) { RespawnPlugin.Log.LogWarning("Dungeon-Pruefung: " + e.Message); }
            return false;
        }

        // Dungeon wurde auf diesem Rechner geladen: im Hintergrund auf den Besitz warten.
        static bool AwakePrefix(DungeonGenerator __0)
        {
            try
            {
                if (__0 != null && RespawnPlugin.DungeonsOn && ZNet.instance != null && !ZNet.instance.IsDedicated() && __0.isActiveAndEnabled)
                {
                    LoadClock.Mark(__0);
                    __0.StartCoroutine(Watch(__0));
                }
            }
            catch (Exception e) { RespawnPlugin.Log.LogWarning("Dungeon-Laden: " + e.Message); }
            return false;
        }

        static IEnumerator Watch(DungeonGenerator dg)
        {
            float until = Time.time + RespawnPlugin.SettleSeconds + RespawnPlugin.WaitSeconds;
            yield return new WaitForSeconds(RespawnPlugin.SettleSeconds);
            while (dg != null && Time.time < until)
            {
                Result r = Result.Done;
                try { r = Evaluate(dg); }
                catch (Exception e) { RespawnPlugin.Log.LogWarning("Dungeon-Pruefung: " + e.Message); }
                if (r == Result.Done) yield break;
                yield return new WaitForSeconds(1f);
            }
        }

        internal static Result Evaluate(DungeonGenerator dg)
        {
            if (!RespawnPlugin.DungeonsOn || !Zdos.InWorld()) return Result.Done;
            ZNetView nv = dg.GetComponent<ZNetView>();
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return Result.Retry;
            string name = Rules.CleanName(dg.name);
            if (Rules.IsListed(name, RespawnPlugin.Excluded)) return Result.Done;
            Vector3 pos = dg.transform.position;
            if (pos.y < 1000f) return Result.Done;   // oberirdisch (Lager, Doerfer): bricht auch MDR ab

            ZDO zdo = nv.GetZDO();
            int today = Zdos.Today();
            int stamp = zdo.GetInt(Targets.MdrStampKey, Rules.NoStamp);
            switch (Rules.Decide(today, stamp, RespawnPlugin.DungeonDays, false))
            {
                case Decision.Wait: return Result.Done;
                case Decision.Stamp:
                    zdo.Set(Targets.MdrStampKey, today);
                    RespawnPlugin.Log.LogInfo(string.Format("Dungeon {0} bei {1}: Stempel Tag {2} (vorher {3}).", name, Where(pos), today, stamp));
                    return Result.Done;
            }

            float radius = Mathf.Max(dg.m_zoneSize.x, dg.m_zoneSize.y, dg.m_zoneSize.z) + 15f;
            tmpPlayers.Clear();
            Player.GetPlayersInRange(pos, radius, tmpPlayers);
            if (tmpPlayers.Count > 0) { Note(dg, name, pos, "Spieler drin, Reset spaeter"); return Result.Retry; }

            BoundsScan scan = Zdos.Scan(new Bounds(pos, dg.m_zoneSize));
            // Innenraum-Objekte kommen vom Server als Letzte: ohne ein einziges bekanntes Objekt noch nicht zuruecksetzen.
            if (scan.Count == 0) { Note(dg, name, pos, "Innenraum noch nicht geladen, warte"); return Result.Retry; }
            if (RespawnPlugin.ProtectTombstones && scan.Tombstones > 0)
            {
                Note(dg, name, pos, scan.Tombstones + " Grabstein(e) drin, kein Reset bis zum Abholen");
                return Result.Done;
            }
            if (scan.Foreign > 0) { Note(dg, name, pos, scan.Foreign + " Objekte gehoeren noch einem anderen Spieler, warte"); return Result.Retry; }

            zdo.Set(Targets.MdrStampKey, today);
            RespawnPlugin.Log.LogInfo(string.Format("Dungeon {0} bei {1}: Reset (letzter Tag {2}, heute {3}, {4} Objekte).", name, Where(pos), stamp, today, scan.Count));
            mdrReset.Invoke(null, new object[] { dg });
            lastNote.Remove(dg.GetInstanceID());
            return Result.Done;
        }

        static void Note(DungeonGenerator dg, string name, Vector3 pos, string text)
        {
            int id = dg.GetInstanceID();
            string old;
            if (lastNote.TryGetValue(id, out old) && old == text) return;
            lastNote[id] = text;
            RespawnPlugin.Log.LogInfo(string.Format("Dungeon {0} bei {1}: {2}.", name, Where(pos), text));
        }

        internal static string Where(Vector3 p) { return string.Format("({0:F0}, {1:F0})", p.x, p.z); }
    }
}
