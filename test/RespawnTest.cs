// Offline-Pruefung von PoV Respawn. Startet nichts vom Spiel.
// Bauen und Aufruf: Tools\PoVRespawn\Build-PoVRespawn.ps1 -Test
// Aufruf von Hand: PoVRespawnTest.exe <Plugin-DLL> <MoreDungeonResets.dll> <OreMines.dll> <assembly_valheim.dll> <Suchordner...>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Senfdeckel.PoVRespawn;

public static class RespawnTest
{
    static readonly List<string> dirs = new List<string>();
    static int bad, cases;

    static int Main(string[] args)
    {
        dirs.Add(Path.GetDirectoryName(Path.GetFullPath(args[0])));
        for (int i = 1; i < args.Length; i++) dirs.Add(Directory.Exists(args[i]) ? args[i] : Path.GetDirectoryName(Path.GetFullPath(args[i])));
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        try { Body(args[1], args[2], args[3]); }
        catch (Exception e) { Ok(false, "Ausnahme: " + e); }
        System.Console.WriteLine(cases + " Faelle, " + bad + " FALSCH");
        return bad == 0 ? 0 : 1;
    }

    static void Ok(bool ok, string what) { cases++; if (!ok) bad++; System.Console.WriteLine((ok ? "  ok   " : "  FALSCH ") + what); }

    static void Eq<T>(T got, T want, string what) { Ok(Equals(got, want), what + " (" + got + ")"); }

    static Assembly Resolve(object sender, ResolveEventArgs e)
    {
        string name = new AssemblyName(e.Name).Name + ".dll";
        foreach (var d in dirs) { string p = Path.Combine(d, name); if (File.Exists(p)) return Assembly.LoadFrom(p); }
        return null;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Body(string mdrDll, string oreDll, string valheimDll)
    {
        System.Console.WriteLine("Faelligkeit (Dungeon: ohne Stempel nur stempeln; Mine: ohne Stempel sofort)");
        Eq(Rules.Decide(100, Rules.NoStamp, 7, false), Decision.Stamp, "Dungeon_OhneStempel_Stempeln");
        Eq(Rules.Decide(100, Rules.NoStamp, 7, true), Decision.Reset, "Mine_OhneStempel_Reset");
        Eq(Rules.Decide(106, 100, 7, false), Decision.Wait, "SechsTage_Warten");
        Eq(Rules.Decide(107, 100, 7, false), Decision.Reset, "SiebenTage_Reset");
        Eq(Rules.Decide(140, 100, 7, true), Decision.Reset, "VieleTage_Reset");
        Eq(Rules.Decide(100, 120, 7, false), Decision.Stamp, "StempelInZukunft_NeuStempeln");
        Eq(Rules.Decide(100, 120, 7, true), Decision.Stamp, "StempelInZukunft_Mine_NeuStempeln");
        Eq(Rules.Decide(100, 100, 0, false), Decision.Wait, "Intervall0_GleicherTag_Warten");
        Eq(Rules.Decide(101, 100, 0, false), Decision.Reset, "Intervall0_NaechsterTag_Reset");
        Eq(Rules.Decide(100, 100, -5, true), Decision.Wait, "IntervallNegativ_GleicherTag_Warten");

        System.Console.WriteLine("Namen und Listen");
        Eq(Rules.CleanName("DG_Cave(Clone)"), "DG_Cave", "CleanName_Clone");
        Eq(Rules.CleanName(" DG_ForestCrypt "), "DG_ForestCrypt", "CleanName_Trim");
        Eq(Rules.CleanName(null), "", "CleanName_Null");
        Eq(Rules.IsListed("DG_Hole", "DG_Cave, dg_hole"), true, "Listed_CaseInsensitiv");
        Eq(Rules.IsListed("DG_Cave", "DG_Ca"), false, "Listed_KeinTeilwort");
        Eq(Rules.IsListed("DG_Cave", ""), false, "Listed_LeereListe");
        Eq(Rules.IsListed("DG_Cave", null), false, "Listed_NullListe");
        Eq(Rules.IsMine("BOM_SilverMine02(Clone)"), true, "IsMine_Silber");
        Eq(Rules.IsMine("BOM_EikthyrKey"), false, "IsMine_Schluessel");
        Eq(Rules.IsMine("Crypt2"), false, "IsMine_Krypta");

        System.Console.WriteLine("Hildir-Ausnahme (Nutzer 05.12.2026, Server-Config wie in server-bauq)");
        const string hildir = "DG_Hildir_Cave,DG_Hildir_ForestCrypt,DG_Hildir_PlainsFortress";
        foreach (string n in new[] { "DG_Hildir_Cave", "DG_Hildir_ForestCrypt", "DG_Hildir_PlainsFortress" })
            Eq(Rules.IsListed(Rules.CleanName(n + "(Clone)"), hildir), true, "Hildir_ausgenommen_" + n);
        foreach (string n in new[] { "DG_Cave", "DG_ForestCrypt", "DG_SunkenCrypt", "DG_DvergrTown" })
            Eq(Rules.IsListed(Rules.CleanName(n + "(Clone)"), hildir), false, "Vanilla_bleibt_" + n);
        string probe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\probe\PoVRespawnProbe-20261205.txt");
        if (File.Exists(probe))
        {
            var dgs = File.ReadAllLines(probe).Where(l => l.StartsWith("DG ")).Select(l => l.Split(' ')[1]).ToList();
            foreach (string n in hildir.Split(',')) Ok(dgs.Contains(n), "Sonde kennt Generator " + n);
        }
        else Ok(false, "Sonden-Datei fehlt: " + probe);

        System.Console.WriteLine("Wuerfeln und Wachen");
        Eq(Rules.Roll(89.99f, 50f), true, "Roll_Treffer");
        Eq(Rules.Roll(89.99f, 95f), false, "Roll_Daneben");
        Eq(Rules.Roll(100f, 99.999f), true, "Roll_Immer");
        Eq(Rules.Roll(0f, 0f), false, "Roll_Nie");
        Eq(Rules.Guard(true, true), GuardAction.Keep, "Wache_lebt_bleibt");
        Eq(Rules.Guard(true, false), GuardAction.Rearm, "Wache_tot_neu");
        Eq(Rules.Guard(false, false), GuardAction.Create, "Spawner_fehlt_anlegen");

        System.Console.WriteLine("Geometrie");
        Eq(Rules.Near(0, 0, 0, 0.5f, 0.2f, -0.3f, 1f), true, "Near_innen");
        Eq(Rules.Near(0, 0, 0, 1.5f, 0f, 0f, 1f), false, "Near_aussen");

        System.Console.WriteLine("Ladezeit und Innenraum");
        Eq(Rules.Settled(10f, 0f, 8f), true, "Settled_nach8s");
        Eq(Rules.Settled(5f, 0f, 8f), false, "Settled_zuFrueh");
        Eq(Rules.Settled(5f, Rules.LoadUnknown, 8f), true, "Settled_unbekannt_gilt");
        Eq(Rules.Interior(5130f, 30f), true, "Innenraum_oben");
        Eq(Rules.Interior(35f, 30f), false, "Innenraum_Eingang");
        Eq(Targets.MineStampKey, "PoVRespawn_MineDay", "Minen-Stempel-Schluessel");

        System.Console.WriteLine("Ziele in MoreDungeonResets");
        var mdr = ModuleDefinition.ReadModule(mdrDll);
        HasStatic(mdr, Targets.MdrResetter, Targets.MdrEvaluate, "DungeonGenerator");
        HasStatic(mdr, Targets.MdrResetter, Targets.MdrReset, "DungeonGenerator");
        HasStatic(mdr, Targets.MdrAwakePatch, "Postfix", "DungeonGenerator");
        var eval = mdr.GetType(Targets.MdrResetter).Methods.First(m => m.Name == Targets.MdrEvaluate);
        Ok(eval.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == Targets.MdrStampKey), "Stempel-Schluessel " + Targets.MdrStampKey + " wie in MDR");

        System.Console.WriteLine("Ziele in OreMines");
        var ore = ModuleDefinition.ReadModule(oreDll);
        var orePlugin = ore.GetType(Targets.OrePlugin);
        Ok(orePlugin != null, "Typ " + Targets.OrePlugin);
        var chance = orePlugin == null ? null : orePlugin.Fields.FirstOrDefault(f => f.Name == Targets.OreChanceField);
        Ok(chance != null && chance.IsStatic && chance.FieldType.FullName.Contains("ConfigEntry`1<System.Single>"), "Feld " + Targets.OreChanceField + " (static ConfigEntry<float>)");
        Ok(ore.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "BOM_"), "OreMines nennt Minen BOM_*");

        System.Console.WriteLine("Ziele in Valheim");
        var vh = ModuleDefinition.ReadModule(valheimDll);
        var lp = vh.GetType("LocationProxy");
        Ok(lp.Methods.Any(m => m.Name == Targets.ProxySpawn && m.Parameters.Count == 0), "LocationProxy." + Targets.ProxySpawn + "()");
        Ok(lp.Fields.Any(f => f.Name == Targets.ProxyInstance), "LocationProxy." + Targets.ProxyInstance);
        Ok(lp.Fields.Any(f => f.Name == Targets.ProxyNview), "LocationProxy." + Targets.ProxyNview);
        Ok(vh.GetType("ZDOMan").Fields.Any(f => f.Name == Targets.ZdoById), "ZDOMan." + Targets.ZdoById);
        Ok(vh.GetType("EnvMan").Methods.Any(m => m.Name == "OnMorning"), "EnvMan.OnMorning");
        Ok(vh.GetType("RandomSpawn").Fields.Any(f => f.Name == "m_chanceToSpawn" && f.IsPublic), "RandomSpawn.m_chanceToSpawn");
    }

    static void HasStatic(ModuleDefinition mod, string type, string method, string param)
    {
        var t = mod.GetType(type.Replace('+', '/'));
        var m = t == null ? null : t.Methods.FirstOrDefault(x => x.Name == method);
        Ok(m != null && m.IsStatic && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.Name == param,
            type + "." + method + "(" + param + ") static");
    }
}
