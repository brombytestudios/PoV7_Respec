// Offline-Pruefung von PoV7 Respec. Startet nichts vom Spiel.
// Bauen und Aufruf: Tools\PoV7Respec\Build-PoV7Respec.ps1 -Test
// Aufruf von Hand: PoV7RespecTest.exe <Plugin-DLL> <PoV-DLL> <Suchordner...>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Senfdeckel.PoV7Respec;

public static partial class RespecTest
{
    static readonly List<string> dirs = new List<string>();
    static int bad, cases;

    static int Main(string[] args)
    {
        dirs.Add(Path.GetDirectoryName(Path.GetFullPath(args[0])));
        for (int i = 1; i < args.Length; i++) dirs.Add(Directory.Exists(args[i]) ? args[i] : Path.GetDirectoryName(Path.GetFullPath(args[i])));
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        try { Body(args[1]); }
        catch (Exception e) { Ok(false, "Ausnahme: " + e); }
        System.Console.WriteLine(cases + " Faelle, " + bad + " FALSCH");
        return bad == 0 ? 0 : 1;
    }

    static void Ok(bool ok, string what) { cases++; if (!ok) bad++; System.Console.WriteLine((ok ? "  ok   " : "  FALSCH ") + what); }

    static string Show(IEnumerable<string> xs) { return "[" + string.Join(",", xs.ToArray()) + "]"; }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Body(string povDll)
    {
        System.Console.WriteLine("Versions-Sperre");
        Ok(!Steps.IsPov7(new System.Version(6, 0, 16)), "IsPov7_False_On_6_0_16");
        Ok(Steps.IsPov7(new System.Version(7, 0, 2)) && Steps.IsPov7(new System.Version(7, 0, 1)), "IsPov7_True_On_7_0_x");
        Ok(!Steps.IsPov7(null), "IsPov7_False_On_Null");

        System.Console.WriteLine("Marker");
        Ok(Steps.Done(null).Count == 0 && Steps.Done("").Count == 0, "Done_EmptyMarker_NoSteps");
        HashSet<string> d = Steps.Done("tree@1.0.0 2026-12-04;gems@1.0.0 2026-12-04");
        Ok(d.Count == 2 && d.Contains(Steps.Tree) && d.Contains(Steps.Gems), "Done_ReadsSteps " + Show(d));
        string m1 = Steps.Mark(null, Steps.Tree, "1.0.0 2026-12-04 12:00");
        Ok(m1 == "tree@1.0.0 2026-12-04 12:00", "Mark_First (" + m1 + ")");
        string m2 = Steps.Mark("tree@a", Steps.Jewels, "b");
        Ok(m2 == "tree@a;jewels@b", "Mark_Appends (" + m2 + ")");
        string m3 = Steps.Mark("tree@a;fremd", Steps.Tree, "b");
        Ok(m3 == "tree@b;fremd", "Mark_ReplacesAndKeepsUnknown (" + m3 + ")");
        Ok(Steps.Done(m2).SetEquals(new[] { Steps.Tree, Steps.Jewels }), "Mark_RoundTrip");

        System.Console.WriteLine("Juwel-Sockel");
        var keys = new List<string> { "pt.jewel.c3_0_5", "pt.jewel.sfc-c3_0_5-l-1", "pt.jewel.cursor", "pt.jewel.balance532",
                                      "pt.gb", "pt.jewel.c1_2", "x.pt.jewel.y", "pt.jewel.", "senfdeckel.pov7respec.pending.c0_1" };
        List<string> socks = Steps.JewelSockets(keys);
        Ok(socks.SequenceEqual(new[] { "sfc-c3_0_5-l-1", "c1_2", "c3_0_5" }), "JewelSockets_RingsFirst_NoCursor " + Show(socks));
        string pk1 = Steps.PendingKeyFor(keys, "c1_2");
        Ok(pk1 == "senfdeckel.pov7respec.pending.c1_2", "PendingKeyFor_Free (" + pk1 + ")");
        var taken = new List<string>(keys) { "senfdeckel.pov7respec.pending.c1_2", "senfdeckel.pov7respec.pending.c1_2~2" };
        string pk2 = Steps.PendingKeyFor(taken, "c1_2");
        Ok(pk2 == "senfdeckel.pov7respec.pending.c1_2~3", "PendingKeyFor_Taken (" + pk2 + ")");
        List<string> pend = Steps.PendingKeys(taken);
        Ok(pend.SequenceEqual(new[] { "senfdeckel.pov7respec.pending.c0_1", "senfdeckel.pov7respec.pending.c1_2",
                                      "senfdeckel.pov7respec.pending.c1_2~2" }), "PendingKeys_Sorted " + Show(pend));

        System.Console.WriteLine("Board");
        object granted = new object();
        var cells = new Dictionary<string, object> { { "c00", granted }, { "r1s0", "g2" }, { "c02", null }, { "c01", "g1" } };
        List<string> take = Steps.BoardTake(cells, v => v == granted);
        Ok(take.SequenceEqual(new[] { "c01", "r1s0" }), "BoardTake_SkipsGrantedAndEmpty " + Show(take));
        var input = new Dictionary<string, string> { { "c05", "c01" }, { "c01", "c07" }, { "c09", "c10" } };
        var on = new HashSet<string> { "c01", "c09" };
        Steps.LinkUndo undo = Steps.Unlink(input, on, new[] { "c01" });
        Ok(input.Count == 1 && input["c09"] == "c10" && on.SetEquals(new[] { "c09" }) && undo.Links.Count == 2 && undo.On.SequenceEqual(new[] { "c01" }),
            "Unlink_RemovesBothDirectionsAndOn");
        Steps.Relink(input, on, undo);
        Ok(input.Count == 3 && input["c05"] == "c01" && input["c01"] == "c07" && on.SetEquals(new[] { "c01", "c09" }), "Relink_RestoresAll");
        List<string> still = Steps.StillIn("v2|c01=wide~0123456789abcdef~1|c03=x~1111111111111111~2",
                                           new[] { "0123456789abcdef", "fedcba9876543210" });
        Ok(still.SequenceEqual(new[] { "0123456789abcdef" }), "StillIn_FindsSavedGem " + Show(still));
        Ok(Steps.StillIn(null, new[] { "0123456789abcdef" }).Count == 0, "StillIn_NullRaw");

        System.Console.WriteLine("Meldung");
        string s1 = Steps.Summary(42, false, 3, 1, 5);
        Ok(s1 == "Path of Valheiman 7: your passive tree was reset, 42 points to spend (ascendancy kept).\n" +
                 "3 jewels back to the bag (1 waiting for a free slot), 5 gems from the skill board on their way to the bag.",
           "Summary_Full (" + s1.Replace("\n", "\\n") + ")");
        string s2 = Steps.Summary(42, true, 0, 0, 0);
        Ok(s2 == "Path of Valheiman 7: your passive tree and crafting tree were reset, 42 points to spend (ascendancy kept).",
           "Summary_TreeOnly (" + s2.Replace("\n", "\\n") + ")");
        string s3 = Steps.Summary(-1, false, 0, 0, 2);
        Ok(s3 == "Path of Valheiman 7: 2 gems from the skill board on their way to the bag.", "Summary_GemsOnly (" + s3.Replace("\n", "\\n") + ")");
        string s4 = Steps.Delivered(2, 1);
        Ok(s4 == "PoV7 Respec: 2 jewels delivered to the bag (1 still waiting for a free slot).", "Delivered_WithWaiting (" + s4 + ")");
        string s5 = Steps.Delivered(1, 0);
        Ok(s5 == "PoV7 Respec: 1 jewel delivered to the bag.", "Delivered_Last (" + s5 + ")");

        FlowTests();

        System.Console.WriteLine("Bindung");
        Type fake = typeof(Fake);
        Ok(Is(PovApi.Find(fake, new Need("Fake", 'M', "Foo", new[] { "Int32", "String" }, false)), "Foo", 2), "Find_PicksOverloadByParamNames");
        Ok(Is(PovApi.Find(fake, new Need("Fake", 'M', "Foo", new[] { "String" }, false)), "Foo", 1), "Find_OneParamOverload");
        Ok(Is(PovApi.Find(fake, new Need("Fake", 'M', "Bar", new[] { "Inner" }, false)), "Bar", 1), "Find_NestedParamShortName");
        Ok(PovApi.Find(fake, new Need("Fake", 'M', "Foo", new[] { "Double" }, false)) == null, "Find_WrongParams_Null");
        Ok(PovApi.Find(fake, new Need("Fake", 'F', "X", null, false)) is FieldInfo, "Find_Field");
        Ok(PovApi.Find(fake, new Need("Fake", 'P', "Y", null, false)) is PropertyInfo, "Find_Property");
        Ok(PovApi.Find(fake, new Need("Fake", 'F', "Nope", null, false)) == null, "Find_MissingField_Null");

        List<string> miss = CecilMissing(povDll, PovApi.Needs);
        Ok(miss.Count == 0, "Needs_AllInPov702 (" + PovApi.Needs.Length + " Zeilen, fehlt " + Show(miss) + ")");
        List<string> bogus = CecilMissing(povDll, new[] { new Need(PovApi.Jewels, 'M', "SetGem", new[] { "Player", "String" }, false) });
        Ok(bogus.Count == 1, "Needs_Check_CatchesWrongSignature");

        // Laufzeit-Bindung gegen die echte DLL: offline laden nur Methoden mit Valheim-Parametern nicht (Player, ItemData);
        // deren Signatur prueft Needs_AllInPov702.
        List<string> bindMiss = PovApi.Bind(Assembly.LoadFrom(povDll));
        var valheimTyped = new HashSet<string>(PovApi.Needs.Where(n => n.Params != null && n.Params.Any(x => x == "Player" || x == "ItemData"))
                                                               .Select(n => n.ToString()));
        Ok(bindMiss.All(valheimTyped.Contains), "Bind_OfflineOnPov702 (offline nicht ladbar: " + Show(bindMiss) + ")");
        Ok(PovApi.CurrentProp != null && PovApi.ResetTreeFree != null && PovApi.CellsField != null && PovApi.SaveMethod != null &&
           PovApi.CraftOk, "Bind_SetsMembers");
    }

    static bool Is(MemberInfo m, string name, int ps)
    {
        MethodInfo mi = m as MethodInfo;
        return mi != null && mi.Name == name && mi.GetParameters().Length == ps;
    }

    // Prueft die Bindungstabelle gegen die PoV-DLL per Mono.Cecil (ohne Typen zu laden).
    static List<string> CecilMissing(string dll, IEnumerable<Need> needs)
    {
        var rp = new ReaderParameters { ReadingMode = ReadingMode.Deferred };
        ModuleDefinition mod = ModuleDefinition.ReadModule(dll, rp);
        var types = new Dictionary<string, TypeDefinition>();
        foreach (TypeDefinition t in mod.GetTypes()) types[t.FullName.Replace('/', '+')] = t;
        var miss = new List<string>();
        foreach (Need n in needs)
        {
            TypeDefinition td;
            bool ok = types.TryGetValue(n.Type, out td);
            if (ok && n.Kind == 'F') ok = td.Fields.Any(f => f.Name == n.Name);
            else if (ok && n.Kind == 'P') ok = td.Properties.Any(p => p.Name == n.Name && p.GetMethod != null);
            else if (ok) ok = td.Methods.Count(me => me.Name == n.Name &&
                                               me.Parameters.Select(p => p.ParameterType.Name).SequenceEqual(n.Params)) == 1;
            if (!ok) miss.Add(n.ToString());
        }
        return miss;
    }

    static Assembly Resolve(object s, ResolveEventArgs e)
    {
        string name = new AssemblyName(e.Name).Name + ".dll";
        foreach (string d in dirs)
        {
            string hit = null;
            try { foreach (string f in Directory.GetFiles(d, name, SearchOption.AllDirectories)) { hit = f; break; } }
            catch (Exception) { }
            if (hit != null) return Assembly.LoadFrom(hit);
        }
        return null;
    }

    public class Fake
    {
        public class Inner { }
        public int X;
        public static string Y { get { return ""; } }
        public void Foo(string a) { }
        public static void Foo(int a, string b) { }
        void Bar(Inner i) { }
    }
}
