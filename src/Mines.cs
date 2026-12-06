// Minen-Teil: setzt die Erzminen von OreMines (Orte BOM_*Mine*) zurueck, ohne OreMines selbst zu aendern.
// OreMines kann das auf einem dedizierten Server nicht (nur Server/Host, nur geladene Minen, Morgen gibt es dort nicht).
//
// Ablauf auf dem Spieler-PC, der die Mine geladen hat:
// - Beim Laden (LocationProxy.SpawnLocation) und jeden Morgen: warten, bis die Innenraum-Objekte da sind (Ladezeit)
//   und dieser PC Besitzer des LocationProxy ist.
// - Faellig, wenn der Stempel PoVRespawn_MineDay im Proxy-ZDO fehlt oder "Interval days" alt ist, und kein Spieler im
//   Innenraum steht.
// - Adern: Die Vorlagen stecken als inaktive Kinder im geladenen Ort (Valheim legt sie im Proxy-Modus so an). Je Platz
//   die vorhandene Ader loeschen (gleiches Prefab, gleicher Platz), dann je Gruppe "minerocks" (RandomSpawn) mit der
//   Ader-Chance von OreMines wuerfeln und die Adern neu anlegen. So gibt es je Platz hoechstens eine Ader.
// - Wachen: Spawner mit lebender Kreatur bleiben; Spawner, deren Kreatur tot ist, werden frisch angelegt (Valheim
//   spawnt bei Respawn 0 sonst nie wieder); fehlende Spawner mit ihrer eigenen Chance.
// - Abbruch ohne Aenderung, wenn ein betroffenes Objekt einem anderen Spieler gehoert; dann spaeter erneut.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Senfdeckel.PoVRespawn
{
    internal static class Mines
    {
        const float SlotTolerance = 0.3f;
        const float InsideMargin = 10f;

        static FieldInfo proxyInstanceField, proxyNviewField;
        static FieldInfo oreChance;
        static readonly HashSet<int> watching = new HashSet<int>();
        static readonly Dictionary<int, string> lastNote = new Dictionary<int, string>();

        internal static void Patch(Harmony h)
        {
            proxyInstanceField = AccessTools.Field(typeof(LocationProxy), Targets.ProxyInstance);
            proxyNviewField = AccessTools.Field(typeof(LocationProxy), Targets.ProxyNview);
            if (proxyInstanceField == null || proxyNviewField == null) { RespawnPlugin.Log.LogWarning("LocationProxy hat eine andere Form: Minen-Teil aus."); return; }
            Type orePlugin = AccessTools.TypeByName(Targets.OrePlugin);
            if (orePlugin == null) { RespawnPlugin.Log.LogWarning("OreMines fehlt: Minen-Teil aus."); return; }
            oreChance = AccessTools.Field(orePlugin, Targets.OreChanceField);
            h.Patch(AccessTools.Method(typeof(LocationProxy), Targets.ProxySpawn), null, new HarmonyMethod(typeof(Mines), "SpawnPostfix"));
            h.Patch(AccessTools.Method(typeof(EnvMan), "OnMorning"), null, new HarmonyMethod(typeof(Mines), "MorningPostfix"));
            RespawnPlugin.Log.LogInfo("Minen-Teil aktiv (OreMines gefunden).");
        }

        static GameObject proxyInstance(LocationProxy p) { return proxyInstanceField.GetValue(p) as GameObject; }

        static ZNetView proxyNview(LocationProxy p) { return proxyNviewField.GetValue(p) as ZNetView; }

        static void SpawnPostfix(LocationProxy __instance)
        {
            try
            {
                if (!RespawnPlugin.MinesOn || ZNet.instance == null || ZNet.instance.IsDedicated()) return;
                GameObject inst = proxyInstance(__instance);
                if (inst == null || !Rules.IsMine(inst.name)) return;
                LoadClock.Mark(__instance);
                if (__instance.isActiveAndEnabled && watching.Add(__instance.GetInstanceID())) __instance.StartCoroutine(Watch(__instance));
            }
            catch (Exception e) { RespawnPlugin.Log.LogWarning("Mine laden: " + e.Message); }
        }

        static void MorningPostfix()
        {
            try
            {
                if (!RespawnPlugin.MinesOn || !Zdos.InWorld()) return;
                foreach (LocationProxy p in UnityEngine.Object.FindObjectsByType<LocationProxy>(FindObjectsSortMode.None))
                {
                    GameObject inst = proxyInstance(p);
                    if (inst == null || !Rules.IsMine(inst.name) || watching.Contains(p.GetInstanceID())) continue;
                    if (!Rules.Settled(Time.time, LoadClock.Get(p), RespawnPlugin.SettleSeconds)) continue;
                    Evaluate(p);
                }
            }
            catch (Exception e) { RespawnPlugin.Log.LogWarning("Minen am Morgen: " + e.Message); }
        }

        static IEnumerator Watch(LocationProxy p)
        {
            int id = p.GetInstanceID();
            float until = Time.time + RespawnPlugin.SettleSeconds + RespawnPlugin.WaitSeconds;
            yield return new WaitForSeconds(RespawnPlugin.SettleSeconds);
            while (p != null && Time.time < until)
            {
                Result r = Result.Done;
                try { r = Evaluate(p); }
                catch (Exception e) { RespawnPlugin.Log.LogWarning("Mine pruefen: " + e.Message); }
                if (r == Result.Done) break;
                yield return new WaitForSeconds(1f);
            }
            watching.Remove(id);
        }

        class Slot
        {
            public string Prefab;
            public int Hash;
            public Vector3 Pos;
            public Quaternion Rot;
            public bool Spawner;
            public float Chance;       // nur Spawner: eigene RandomSpawn-Chance
            public RandomSpawn Group;  // nur Adern: Gruppe "minerocks" (ein Wurf je Gruppe), sonst null
            public List<ZDO> Found;
        }

        internal static Result Evaluate(LocationProxy p)
        {
            if (!RespawnPlugin.MinesOn || !Zdos.InWorld()) return Result.Done;
            ZNetView nv = proxyNview(p);
            GameObject inst = proxyInstance(p);
            if (inst == null) return Result.Done;
            if (nv == null || !nv.IsValid() || !nv.IsOwner()) return Result.Retry;
            string name = Rules.CleanName(inst.name);
            Vector3 origin = p.transform.position;

            ZDO zdo = nv.GetZDO();
            int today = Zdos.Today();
            int stamp = zdo.GetInt(Targets.MineStampKey, Rules.NoStamp);
            switch (Rules.Decide(today, stamp, RespawnPlugin.MineDays, true))
            {
                case Decision.Wait: return Result.Done;
                case Decision.Stamp: zdo.Set(Targets.MineStampKey, today); return Result.Done;
            }

            List<Slot> slots = Slots(inst);
            if (slots.Count == 0) { Note(p, name, origin, "keine Vorlagen im Ort gefunden, kein Reset"); return Result.Done; }

            // Innenraum (liegt gut 5000 m ueber dem Eingang, Radius laut Ort): Spieler drin?
            Location loc = inst.GetComponent<Location>();
            float radius = (loc != null && loc.m_hasInterior ? loc.m_interiorRadius : 60f) + InsideMargin;
            foreach (Player pl in Player.GetAllPlayers())
            {
                Vector3 q = pl.transform.position;
                if (Rules.Interior(q.y, origin.y) && Rules.Near(q.x, 0f, q.z, origin.x, 0f, origin.z, radius))
                { Note(p, name, origin, "Spieler in der Mine, Reset spaeter"); return Result.Retry; }
            }
            // Innenraum-Objekte kommen vom Server als Letzte: ohne ein einziges bekanntes Objekt dort noch nicht zuruecksetzen.
            if (Zdos.CountInterior(origin, radius) == 0) { Note(p, name, origin, "Innenraum noch nicht geladen, warte"); return Result.Retry; }

            int foreign = 0;
            foreach (Slot s in slots)
            {
                s.Found = Zdos.At(s.Hash, s.Pos, SlotTolerance);
                foreach (ZDO z in s.Found) if (!z.IsOwner()) foreign++;
            }
            if (foreign > 0) { Note(p, name, origin, foreign + " Objekte gehoeren noch einem anderen Spieler, warte"); return Result.Retry; }

            float veinChance = VeinChance();
            var groupHit = new Dictionary<RandomSpawn, bool>();
            int veinsOld = 0, veinsNew = 0, guardsNew = 0, guardsKept = 0;
            foreach (Slot s in slots)
            {
                if (s.Spawner) continue;
                veinsOld += s.Found.Count;
                foreach (ZDO z in s.Found) Zdos.Destroy(z);
                bool hit;
                if (s.Group == null) hit = true;
                else if (!groupHit.TryGetValue(s.Group, out hit)) { hit = Rules.Roll(veinChance, UnityEngine.Random.Range(0f, 100f)); groupHit[s.Group] = hit; }
                if (hit && Spawn(s)) veinsNew++;
            }
            foreach (Slot s in slots)
            {
                if (!s.Spawner) continue;
                bool alive = false;
                foreach (ZDO z in s.Found) if (Zdos.CreatureAlive(z)) alive = true;
                switch (Rules.Guard(s.Found.Count > 0, alive))
                {
                    case GuardAction.Keep: guardsKept++; break;
                    case GuardAction.Rearm:
                        foreach (ZDO z in s.Found) Zdos.Destroy(z);
                        if (Spawn(s)) guardsNew++;
                        break;
                    case GuardAction.Create:
                        if (Rules.Roll(s.Chance, UnityEngine.Random.Range(0f, 100f)) && Spawn(s)) guardsNew++;
                        break;
                }
            }
            zdo.Set(Targets.MineStampKey, today);
            lastNote.Remove(p.GetInstanceID());
            RespawnPlugin.Log.LogInfo(string.Format(
                "Mine {0} bei {1}: Reset (letzter Tag {2}, heute {3}): Adern {4} alt -> {5} neu ({6} Plaetze, Chance {7:F1} %), Wachen {8} neu, {9} leben noch.",
                name, Dungeons.Where(origin), stamp, today, veinsOld, veinsNew, slots.FindAll(s => !s.Spawner).Count, veinChance, guardsNew, guardsKept));
            return Result.Done;
        }

        // Vorlagen: inaktive Kinder des geladenen Orts mit ZNetView (Adern = Destructible/MineRock, Wachen = CreatureSpawner).
        static List<Slot> Slots(GameObject inst)
        {
            var list = new List<Slot>();
            foreach (ZNetView t in inst.GetComponentsInChildren<ZNetView>(true))
            {
                GameObject go = t.gameObject;
                if (go == inst) continue;
                bool spawner = go.GetComponent<CreatureSpawner>() != null;
                bool vein = !spawner && (go.GetComponent<MineRock>() != null || go.GetComponent<MineRock5>() != null || go.GetComponent<Destructible>() != null);
                if (!spawner && !vein) continue;
                string prefab = Utils.GetPrefabName(go);
                if (ZNetScene.instance.GetPrefab(prefab) == null) continue;
                var s = new Slot { Prefab = prefab, Hash = prefab.GetStableHashCode(), Pos = go.transform.position, Rot = go.transform.rotation, Spawner = spawner };
                if (spawner)
                {
                    RandomSpawn own = go.GetComponent<RandomSpawn>();
                    s.Chance = own != null ? own.m_chanceToSpawn : 100f;
                }
                else
                {
                    Transform up = go.transform.parent;
                    while (up != null && up.gameObject != inst && s.Group == null) { s.Group = up.GetComponent<RandomSpawn>(); up = up.parent; }
                }
                list.Add(s);
            }
            return list;
        }

        static bool Spawn(Slot s)
        {
            GameObject prefab = ZNetScene.instance.GetPrefab(s.Prefab);
            if (prefab == null) return false;
            UnityEngine.Object.Instantiate(prefab, s.Pos, s.Rot);
            return true;
        }

        // Ader-Chance aus OreMines ("Ore Veins Spawn Chance", per ServerSync vom Server); ohne OreMines 100 %.
        static float VeinChance()
        {
            try
            {
                var entry = oreChance == null ? null : oreChance.GetValue(null) as ConfigEntry<float>;
                if (entry != null) return Mathf.Clamp(entry.Value, 0f, 100f);
            }
            catch (Exception) { }
            return 100f;
        }

        static void Note(LocationProxy p, string name, Vector3 pos, string text)
        {
            int id = p.GetInstanceID();
            string old;
            if (lastNote.TryGetValue(id, out old) && old == text) return;
            lastNote[id] = text;
            RespawnPlugin.Log.LogInfo(string.Format("Mine {0} bei {1}: {2}.", name, Dungeons.Where(pos), text));
        }
    }

    // Wann ein Dungeon oder eine Mine auf diesem Rechner geladen wurde (Innenraum-ZDOs kommen erst danach an).
    internal static class LoadClock
    {
        static readonly Dictionary<int, float> loadedAt = new Dictionary<int, float>();

        internal static void Mark(UnityEngine.Object o) { loadedAt[o.GetInstanceID()] = Time.time; }

        internal static float Get(UnityEngine.Object o)
        {
            float t;
            return loadedAt.TryGetValue(o.GetInstanceID(), out t) ? t : Rules.LoadUnknown;
        }
    }
}
