// Hilfen rund um ZDOs: Suche im bekannten Bestand dieses Rechners, Besitz, Loeschen, Tag.
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Senfdeckel.PoVRespawn
{
    internal enum Result { Done, Retry }

    internal struct BoundsScan
    {
        public int Count;       // Objekte, die MoreDungeonResets loeschen wuerde
        public int Foreign;     // davon persistent und nicht in unserem Besitz (Loeschen ginge nicht)
        public int Tombstones;  // Grabsteine
    }

    internal static class Zdos
    {
        static System.Reflection.FieldInfo byId;

        static Dictionary<ZDOID, ZDO> All()
        {
            if (byId == null) byId = AccessTools.Field(typeof(ZDOMan), Targets.ZdoById);
            return (Dictionary<ZDOID, ZDO>)byId.GetValue(ZDOMan.instance);
        }

        internal static bool InWorld()
        {
            return ZNet.instance != null && !ZNet.instance.IsDedicated() && ZDOMan.instance != null && ZNetScene.instance != null &&
                   EnvMan.instance != null && Player.m_localPlayer != null;
        }

        internal static int Today()
        {
            return EnvMan.instance.GetDay(ZNet.instance.GetTimeSeconds());
        }

        // Wie die Loeschliste von MoreDungeonResets (ResetDungeonSafe): alles im Quader ausser Spieler, Generator, LocationProxy.
        internal static BoundsScan Scan(Bounds b)
        {
            var s = new BoundsScan();
            foreach (var zdo in All().Values)
            {
                if (zdo == null || !b.Contains(zdo.GetPosition())) continue;
                GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                if (prefab != null && (prefab.GetComponent<Player>() != null || prefab.GetComponent<DungeonGenerator>() != null ||
                                       prefab.GetComponent<LocationProxy>() != null)) continue;
                s.Count++;
                if (prefab != null && prefab.GetComponent<TombStone>() != null) s.Tombstones++;
                if (zdo.Persistent && !zdo.IsOwner()) s.Foreign++;
            }
            return s;
        }

        // ZDOs eines Prefabs in der Naehe einer Position (Adern und Spawner stehen fest).
        internal static List<ZDO> At(int prefabHash, Vector3 pos, float tolerance)
        {
            var list = new List<ZDO>();
            foreach (var zdo in All().Values)
            {
                if (zdo == null || zdo.GetPrefab() != prefabHash) continue;
                Vector3 p = zdo.GetPosition();
                if (Rules.Near(p.x, p.y, p.z, pos.x, pos.y, pos.z, tolerance)) list.Add(zdo);
            }
            return list;
        }

        // Bekannte Objekte im Innenraum ueber einem Ort (Hoehe > Eingang + 1000, waagerecht im Radius).
        internal static int CountInterior(Vector3 origin, float radius)
        {
            int n = 0;
            foreach (var zdo in All().Values)
            {
                if (zdo == null) continue;
                Vector3 p = zdo.GetPosition();
                if (Rules.Interior(p.y, origin.y) && Rules.Near(p.x, 0f, p.z, origin.x, 0f, origin.z, radius)) n++;
            }
            return n;
        }

        internal static void Destroy(ZDO zdo)
        {
            ZNetView nv = ZNetScene.instance.FindInstance(zdo);
            if (nv != null) ZNetScene.instance.Destroy(nv.gameObject);
            else ZDOMan.instance.DestroyZDO(zdo);
        }

        internal static bool CreatureAlive(ZDO spawner)
        {
            ZDOID id = spawner.GetConnectionZDOID(ZDOExtraData.ConnectionType.Spawned);
            return !id.IsNone() && ZDOMan.instance.GetZDO(id) != null;
        }
    }
}
