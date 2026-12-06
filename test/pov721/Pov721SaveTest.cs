// PoV7 Respec gegen das Speichern des Skill-Boards in PoV 7.2.1 ("Skill board no longer resets"), 06.12.2026.
// Eigenes Programm (eigene Main), darum im Unterordner: Build-PoV7Respec.ps1 -Test nimmt nur test\*.cs.
// PoV 7.2.1 GemPlayer.Save (IL gelesen):
//  - provisional (Board vor dem Lesen der Charakterdaten angelegt, Ensure ohne pt.gb und ohne readFor): Schreiben
//    uebersprungen, Warnung "a write before the character's data was read - skipped".
//  - gespeichertes pt.gb mit hoeherer Revision als im Speicher: nicht ueberschrieben, Board neu gelesen (neues
//    BoardState-Objekt), Salvage legt Gems, die nur im Speicher standen, in die Warteschlange.
//  - sonst: pt.gb.bak = altes pt.gb, Revision + 1, pt.gb neu.
// Valheim ruft PlayerProfile.LoadPlayerData (PoVs DataRead-Postfix setzt readFor) vor Player.OnSpawned (Respecs Postfix):
// im echten Ablauf ist das Board beim Respec also nie provisional. Der Test prueft trotzdem alle drei Faelle mit
// Flow.EmptyBoard aus der unveraenderten PoV7Respec.dll: nichts verloren, nichts doppelt, Marker nur bei Erfolg.
// Bau (Assemblyname muss PoV7RespecTest sein, InternalsVisibleTo):
//   csc -nologo -target:exe -platform:x64 -out:PoV7RespecTest.exe -r:<PoV7Respec.dll> Pov721SaveTest.cs
// Aufruf: PoV7RespecTest.exe   (PoV7Respec.dll im selben Ordner)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Senfdeckel.PoV7Respec;

public static class Pov721SaveTest
{
    static int bad, cases;
    static void Ok(bool ok, string what) { cases++; if (!ok) bad++; System.Console.WriteLine((ok ? "  ok   " : "  FALSCH ") + what); }

    sealed class Gem
    {
        public string Iid, Raw; public bool Granted;
        public Gem(string iid, string raw, bool granted) { Iid = iid; Raw = raw; Granted = granted; }
    }

    // Board wie PoV 7.2.1: Zellen gehoeren zu einem BoardState-Objekt; Save kann es durch ein neu gelesenes ersetzen.
    sealed class Board721 : IBoard
    {
        public Dictionary<string, object> cells = new Dictionary<string, object>();   // das Objekt, das der Respec kennt
        public Dictionary<string, object> live;                                       // PoVs aktuelles Board nach Save
        public readonly Dictionary<string, string> input = new Dictionary<string, string>();
        public readonly HashSet<string> on = new HashSet<string>();
        public IDictionary<string, string> cd;
        public int Revision, Saves;
        public bool Provisional;
        public readonly List<string> Salvaged = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public IDictionary Cells { get { return cells; } }
        public IDictionary<string, string> Input { get { return input; } }
        public ICollection<string> On { get { return on; } }
        public bool Granted(object inst) { return ((Gem)inst).Granted; }
        public bool Deliverable(object inst) { return true; }
        public string Iid(object inst) { return ((Gem)inst).Iid; }
        public string Raw(object inst) { return ((Gem)inst).Raw; }

        public static string Serialize(int rev, Dictionary<string, object> c)
        {
            return "v2|rev=" + rev + "|" + string.Join("|", c.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + ((Gem)kv.Value).Raw).ToArray());
        }
        static int RevOf(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return -1;
            int a = raw.IndexOf("|rev=", StringComparison.Ordinal);
            int b = raw.IndexOf('|', a + 5);
            return int.Parse(raw.Substring(a + 5, (b < 0 ? raw.Length : b) - a - 5));
        }
        static Dictionary<string, object> Parse(string raw)
        {
            var d = new Dictionary<string, object>();
            foreach (string part in raw.Split('|'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0 || part.StartsWith("rev=")) continue;
                string r = part.Substring(eq + 1);
                d[part.Substring(0, eq)] = new Gem(r.Split('~')[1], r, r.Contains("granted"));
            }
            return d;
        }

        public void Save()
        {
            Saves++;
            if (Provisional) { Warnings.Add("Skill board: a write before the character's data was read - skipped"); return; }
            string saved;
            cd.TryGetValue("pt.gb", out saved);
            if (!string.IsNullOrEmpty(saved) && RevOf(saved) > Revision)
            {
                Warnings.Add("Skill board: a newer saved board (revision " + RevOf(saved) + ") than the one in memory (" + Revision + ") - not written over, read again");
                string mem = Serialize(Revision, cells);
                live = Parse(saved);                       // neues BoardState-Objekt, das alte (cells) ist verwaist
                Revision = RevOf(saved);
                var have = new HashSet<string>(live.Values.Select(g => ((Gem)g).Iid));
                foreach (string part in mem.Split('|'))     // Salvage: nur im Speicher -> Warteschlange
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0 || part.StartsWith("rev=")) continue;
                    string r = part.Substring(eq + 1);
                    if (have.Add(r.Split('~')[1])) Salvaged.Add("gem:" + r);
                }
                return;
            }
            if (saved != null) cd["pt.gb.bak"] = saved;
            Revision++;
            cd["pt.gb"] = Serialize(Revision, cells);
            live = cells;
        }
    }

    static Board721 NewBoard(Dictionary<string, string> cd, int savedRev)
    {
        var b = new Board721 { cd = cd, Revision = savedRev };
        b.cells["c01"] = new Gem("aaaaaaaaaaaaaaaa", "wide~aaaaaaaaaaaaaaaa~1", false);
        b.cells["c02"] = new Gem("bbbbbbbbbbbbbbbb", "spell-granted~bbbbbbbbbbbbbbbb~1", true);
        b.cells["r1s0"] = new Gem("cccccccccccccccc", "rune-aura~cccccccccccccccc~2", false);
        b.input["c05"] = "c01";
        b.on.Add("r1s0");
        cd["pt.gb"] = Board721.Serialize(savedRev, b.cells);
        b.live = b.cells;
        return b;
    }

    // Zaehlt jede Gem-Kennung ueber gespeichertes Board, Warteschlange des Respec und Salvage.
    static Dictionary<string, int> Census(Dictionary<string, string> cd, List<string> queue, Board721 b)
    {
        var n = new Dictionary<string, int>();
        Action<string> add = s => { foreach (string iid in new[] { "aaaaaaaaaaaaaaaa", "bbbbbbbbbbbbbbbb", "cccccccccccccccc" }) if (s.Contains("~" + iid + "~")) n[iid] = (n.ContainsKey(iid) ? n[iid] : 0) + 1; };
        foreach (string part in cd["pt.gb"].Split('|')) add(part);
        foreach (string q in queue) add(q);
        foreach (string q in b.Salvaged) add(q);
        return n;
    }

    static int Main()
    {
        var warns = new List<string>();
        Action<string> warn = warns.Add;

        System.Console.WriteLine("Normal (Charakterdaten gelesen, Revision gleich)");
        var cd1 = new Dictionary<string, string>();
        Board721 b1 = NewBoard(cd1, 5);
        string before1 = cd1["pt.gb"];
        var q1 = new List<string>();
        int n1 = Flow.EmptyBoard(b1, cd1, q1.Add, warn);
        var c1 = Census(cd1, q1, b1);
        Ok(n1 == 2 && q1.Count == 2 && b1.Revision == 6 && cd1["pt.gb"].Contains("|rev=6|") && cd1["pt.gb.bak"] == cd1["pt.gb"] &&
           Steps.StillIn(cd1["pt.gb"], new[] { "aaaaaaaaaaaaaaaa", "cccccccccccccccc" }).Count == 0 && cd1["pt.gb"].Contains("bbbbbbbbbbbbbbbb"),
           "Normal: 2 Gems in die Warteschlange, Revision 5 -> 6, gewaehrter Gem bleibt (" + n1 + ")");
        Ok(c1.Count == 3 && c1.Values.All(x => x == 1) && before1 != cd1["pt.gb"], "Normal: jeder Gem genau einmal");

        System.Console.WriteLine("Provisional (Schreiben vor dem Lesen der Charakterdaten)");
        var cd2 = new Dictionary<string, string>();
        Board721 b2 = NewBoard(cd2, 5);
        b2.Provisional = true;
        string before2 = cd2["pt.gb"];
        var q2 = new List<string>();
        int n2 = Flow.EmptyBoard(b2, cd2, q2.Add, warn);
        var c2 = Census(cd2, q2, b2);
        Ok(n2 == -1 && q2.Count == 0 && cd2["pt.gb"] == before2 && b2.cells.Count == 3 && b2.input["c05"] == "c01" && b2.on.Contains("r1s0") && b2.Saves == 1 &&
           b2.Warnings.Count == 1, "Provisional: nichts geaendert, zurueckgelegt, kein zweites Speichern, neuer Versuch (" + n2 + ")");
        Ok(c2.Count == 3 && c2.Values.All(x => x == 1), "Provisional: jeder Gem genau einmal");

        System.Console.WriteLine("Provisional mit leerem Board (Fresh, kein pt.gb)");
        var cd2b = new Dictionary<string, string>();
        var b2b = new Board721 { cd = cd2b, Provisional = true };
        int n2b = Flow.EmptyBoard(b2b, cd2b, s => { }, warn);
        Ok(n2b == 0 && b2b.Saves == 0 && !cd2b.ContainsKey("pt.gb"), "Provisional leer: 0 Gems, kein Speichern (Respec setzt dann 'gems' als erledigt)");

        System.Console.WriteLine("Veraltet (gespeicherte Revision neuer als die im Speicher)");
        var cd3 = new Dictionary<string, string>();
        Board721 b3 = NewBoard(cd3, 5);
        b3.Revision = 4;                                   // Speicher aelter als pt.gb
        string before3 = cd3["pt.gb"];
        var q3 = new List<string>();
        int n3 = Flow.EmptyBoard(b3, cd3, q3.Add, warn);
        var c3 = Census(cd3, q3, b3);
        Ok(n3 == -1 && q3.Count == 0 && b3.Salvaged.Count == 0 && cd3["pt.gb"] == before3 && b3.live.Count == 3 && b3.Saves == 1,
           "Veraltet: PoV liest neu, Respec legt zurueck, keine Warteschlange, kein Salvage (" + n3 + ")");
        Ok(c3.Count == 3 && c3.Values.All(x => x == 1), "Veraltet: jeder Gem genau einmal");

        System.Console.WriteLine("Marker");
        Ok(!Steps.CanRun(Steps.Gems, Steps.Done("jewels@1.0.0 x;tree@1.0.0 x;gems@1.0.0 x")) &&
           !Steps.CanRun(Steps.Jewels, Steps.Done("jewels@1.0.0 x;tree@1.0.0 x;gems@1.0.0 x")) &&
           !Steps.CanRun(Steps.Tree, Steps.Done("jewels@1.0.0 x;tree@1.0.0 x;gems@1.0.0 x")),
           "Marker aus 7.0.2 (jewels, tree, gems): unter 7.2.1 laeuft kein Schritt erneut");
        Ok(Steps.IsPov7(new Version(7, 2, 1)), "IsPov7(7.2.1)");

        System.Console.WriteLine(cases + " Faelle, " + bad + " FALSCH");
        return bad == 0 ? 0 : 1;
    }
}
