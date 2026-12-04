// Ablaeufe mit Attrappen: nichts verlieren, nichts doppelt, nichts auf den Boden.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Senfdeckel.PoV7Respec;

public static partial class RespecTest
{
    sealed class FakeGem
    {
        public string Iid, Raw;
        public bool Granted, Deliverable = true;
        public FakeGem(string iid, string raw, bool granted) { Iid = iid; Raw = raw; Granted = granted; }
    }

    // Board wie PoV: Save schreibt pt.gb (Zelle=Raw), ausser es ist gesperrt (Gem Rows nach gescheitertem Umzug) oder wirft.
    sealed class FakeBoard : IBoard
    {
        public readonly Dictionary<string, object> cells = new Dictionary<string, object>();
        public readonly Dictionary<string, string> input = new Dictionary<string, string>();
        public readonly HashSet<string> on = new HashSet<string>();
        public IDictionary<string, string> cd;
        public bool Blocked, Throws;
        public int Saves;
        public IDictionary Cells { get { return cells; } }
        public IDictionary<string, string> Input { get { return input; } }
        public ICollection<string> On { get { return on; } }
        public bool Granted(object inst) { return ((FakeGem)inst).Granted; }
        public bool Deliverable(object inst) { return ((FakeGem)inst).Deliverable; }
        public string Iid(object inst) { return ((FakeGem)inst).Iid; }
        public string Raw(object inst) { return ((FakeGem)inst).Raw; }
        public void Save()
        {
            Saves++;
            if (Throws) throw new InvalidOperationException("Test: Save wirft");
            if (Blocked) return;
            string old;
            if (cd.TryGetValue("pt.gb", out old)) cd["pt.gb.bak"] = old;
            cd["pt.gb"] = "v2|" + string.Join("|", cells.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + ((FakeGem)kv.Value).Raw).ToArray());
        }
    }

    static FakeBoard NewBoard(Dictionary<string, string> cd)
    {
        var b = new FakeBoard { cd = cd };
        b.cells["c01"] = new FakeGem("aaaaaaaaaaaaaaaa", "wide~aaaaaaaaaaaaaaaa~1", false);
        b.cells["c02"] = new FakeGem("bbbbbbbbbbbbbbbb", "spell-granted~bbbbbbbbbbbbbbbb~1", true);
        b.cells["r1s0"] = new FakeGem("cccccccccccccccc", "rune-aura~cccccccccccccccc~2", false);
        b.input["c05"] = "c01";
        b.on.Add("r1s0");
        b.Save();
        b.Saves = 0;
        return b;
    }

    sealed class FakeSockets : ISockets
    {
        public IDictionary<string, string> cd;
        public readonly List<string> cleared = new List<string>();
        public string ThrowOn, KeepOn, NullOn;
        public Dictionary<string, string[]> AlsoRemoves = new Dictionary<string, string[]>();
        public string Take(string socket)
        {
            if (socket == NullOn) return null;
            string raw;
            return cd.TryGetValue("pt.jewel." + socket, out raw) ? raw + "#n" : null;   // "#n": PoV normalisiert beim Lesen
        }
        public void Clear(string socket)
        {
            cleared.Add(socket);
            if (socket == ThrowOn) throw new InvalidOperationException("Test: SetGem wirft");
            if (socket == KeepOn) return;
            cd.Remove("pt.jewel." + socket);
            string[] more;
            if (AlsoRemoves.TryGetValue(socket, out more)) foreach (string m in more) cd.Remove("pt.jewel." + m);
        }
    }

    // Tasche: Make baut das fertige Item ausserhalb der Tasche (Art unbekannt: null), Put legt es hinein.
    sealed class FakeBag : IBag
    {
        public int Slots;
        public string MakeThrowsFor;
        public bool PutFails;
        public int Made;
        public readonly List<string> Items = new List<string>();
        public bool HasSlot { get { return Slots > 0; } }
        public object Make(string raw)
        {
            if (raw == MakeThrowsFor) throw new InvalidOperationException("Test: ApplyTo wirft");
            if (raw.StartsWith("?")) return null;
            Made++;
            int bar = raw.IndexOf('|');
            return bar > 0 ? raw.Substring(0, bar) : raw;
        }
        public bool Put(object item) { if (PutFails || Slots <= 0) return false; Slots--; Items.Add((string)item); return true; }
    }

    static void FlowTests()
    {
        System.Console.WriteLine("Board leeren");
        var warns = new List<string>();
        Action<string> warn = warns.Add;

        var cd1 = new Dictionary<string, string>();
        FakeBoard b1 = NewBoard(cd1);
        var q1 = new List<string>();
        int n1 = Flow.EmptyBoard(b1, cd1, q1.Add, warn);
        Ok(n1 == 2 && q1.SequenceEqual(new[] { "gem:wide~aaaaaaaaaaaaaaaa~1", "gem:rune-aura~cccccccccccccccc~2" }) &&
           b1.cells.Count == 1 && b1.cells.ContainsKey("c02") && b1.input.Count == 0 && b1.on.Count == 0 &&
           cd1["pt.gb"].IndexOf("aaaaaaaaaaaaaaaa", StringComparison.Ordinal) < 0 && cd1["pt.gb.bak"] == cd1["pt.gb"],
           "EmptyBoard_MovesGemsToQueue_BackupFollows (" + n1 + ", Queue " + Show(q1) + ")");

        var cd2 = new Dictionary<string, string>();
        FakeBoard b2 = NewBoard(cd2);
        string saved2 = cd2["pt.gb"];
        b2.Blocked = true;
        var q2 = new List<string>();
        int n2 = Flow.EmptyBoard(b2, cd2, q2.Add, warn);
        Ok(n2 == -1 && q2.Count == 0 && b2.cells.Count == 3 && b2.input["c05"] == "c01" && b2.on.Contains("r1s0") && cd2["pt.gb"] == saved2,
           "EmptyBoard_SaveBlocked_RollsBack (" + n2 + ", Queue " + q2.Count + ", Zellen " + b2.cells.Count + ")");

        var cd3 = new Dictionary<string, string>();
        FakeBoard b3 = NewBoard(cd3);
        b3.Throws = true;
        var q3 = new List<string>();
        int n3 = Flow.EmptyBoard(b3, cd3, q3.Add, warn);
        Ok(n3 == -1 && q3.Count == 0 && b3.cells.Count == 3 && b3.input.Count == 1 && b3.on.Count == 1, "EmptyBoard_SaveThrows_RollsBack");

        var cd4 = new Dictionary<string, string>();
        FakeBoard b4 = NewBoard(cd4);
        b4.cells["c03"] = new FakeGem("dddddddddddddddd", null, false);
        var q4 = new List<string>();
        int n4 = Flow.EmptyBoard(b4, cd4, q4.Add, warn);
        Ok(n4 == 2 && b4.cells.ContainsKey("c03") && q4.Count == 2, "EmptyBoard_GemWithoutRawStays");

        var cd5 = new Dictionary<string, string>();
        var b5 = new FakeBoard { cd = cd5 };
        b5.cells["c02"] = new FakeGem("bbbbbbbbbbbbbbbb", "spell-granted~bbbbbbbbbbbbbbbb~1", true);
        int n5 = Flow.EmptyBoard(b5, cd5, s => { }, warn);
        Ok(n5 == 0 && b5.Saves == 0, "EmptyBoard_NothingToTake_NoSave");

        var cd5b = new Dictionary<string, string>();
        FakeBoard b5b = NewBoard(cd5b);
        ((FakeGem)b5b.cells["r1s0"]).Deliverable = false;
        var q5b = new List<string>();
        int n5b = Flow.EmptyBoard(b5b, cd5b, q5b.Add, warn);
        Ok(n5b == 1 && b5b.cells.ContainsKey("r1s0") && q5b.SequenceEqual(new[] { "gem:wide~aaaaaaaaaaaaaaaa~1" }),
           "EmptyBoard_NoItemPrefab_GemStays (" + n5b + ")");

        System.Console.WriteLine("Juwele aus den Sockeln");
        var cd6 = new Dictionary<string, string> { { "pt.jewel.c3_0_5", "SFC_Large|x" }, { "pt.jewel.sfc-c3_0_5-l-1", "PT_Jewel_A|y" },
                                                  { "pt.jewel.cursor", "PT_Jewel_H|z" }, { "pt.jewel.c1_2", "PT_Jewel_B|w" } };
        var s6 = new FakeSockets { cd = cd6 };
        Flow.JewelResult r6 = Flow.TakeOutJewels(cd6, s6, warn);
        List<string> pend6 = Steps.PendingKeys(cd6.Keys);
        Ok(r6.Moved == 3 && s6.cleared.SequenceEqual(new[] { "sfc-c3_0_5-l-1", "c1_2", "c3_0_5" }) && r6.Failed.Count == 0 && r6.Unreadable.Count == 0 &&
           pend6.Count == 3 && cd6["senfdeckel.pov7respec.pending.c3_0_5"] == "SFC_Large|x#n" && cd6.ContainsKey("pt.jewel.cursor") &&
           !cd6.ContainsKey("pt.jewel.c3_0_5") && !cd6.ContainsKey("pt.jewel.c1_2"),
           "TakeOutJewels_RingsFirst_ToPending (" + r6.Moved + ", Reihenfolge " + Show(s6.cleared) + ")");

        var cd7 = new Dictionary<string, string> { { "pt.jewel.c1_2", "PT_Jewel_B|w" }, { "pt.jewel.c2_2", "PT_Jewel_C|v" }, { "pt.jewel.c4_4", "PT_Jewel_D|u" } };
        var s7 = new FakeSockets { cd = cd7, ThrowOn = "c1_2", KeepOn = "c2_2" };
        Flow.JewelResult r7 = Flow.TakeOutJewels(cd7, s7, warn);
        Ok(r7.Moved == 1 && r7.Failed.SequenceEqual(new[] { "c1_2", "c2_2" }) && r7.Unreadable.Count == 0 &&
           cd7.ContainsKey("pt.jewel.c1_2") && cd7.ContainsKey("pt.jewel.c2_2") &&
           Steps.PendingKeys(cd7.Keys).SequenceEqual(new[] { "senfdeckel.pov7respec.pending.c4_4" }),
           "TakeOutJewels_ClearFails_JewelStaysOnce_Failed (" + r7.Moved + ", gescheitert " + Show(r7.Failed) + ")");

        var cd8 = new Dictionary<string, string> { { "pt.jewel.c1_2", "?|kaputt" }, { "pt.jewel.c3_0_5", "SFC_Large|x" }, { "pt.jewel.c3_1_5", "SFC_Large|x" } };
        var s8 = new FakeSockets { cd = cd8, NullOn = "c1_2" };
        s8.AlsoRemoves["c3_0_5"] = new[] { "c3_1_5" };
        Flow.JewelResult r8 = Flow.TakeOutJewels(cd8, s8, warn);
        Ok(r8.Moved == 1 && r8.Unreadable.SequenceEqual(new[] { "c1_2" }) && r8.Failed.Count == 0 && !s8.cleared.Contains("c3_1_5") &&
           Steps.PendingKeys(cd8.Keys).Count == 1, "TakeOutJewels_UnreadableStays_GoneSkipped (" + r8.Moved + ")");

        System.Console.WriteLine("Reihenfolge der Schritte");
        Ok(Steps.CanRun(Steps.Jewels, new HashSet<string>()) && !Steps.CanRun(Steps.Tree, new HashSet<string>()) &&
           Steps.CanRun(Steps.Tree, new HashSet<string> { Steps.Jewels }) && !Steps.CanRun(Steps.Jewels, new HashSet<string> { Steps.Jewels }),
           "CanRun_TreeOnlyAfterJewels");
        Ok(!Steps.CanRun(Steps.Craft, new HashSet<string> { Steps.Jewels }) && Steps.CanRun(Steps.Craft, new HashSet<string> { Steps.Jewels, Steps.Tree }) &&
           Steps.CanRun(Steps.Gems, new HashSet<string>()) && !Steps.CanRun(Steps.Gems, new HashSet<string> { Steps.Gems }),
           "CanRun_CraftAfterTree_GemsAlone");
        Ok(Steps.JewelsDone(new Flow.JewelResult()) && !Steps.JewelsDone(r7) && Steps.JewelsDone(r8), "JewelsDone_OnlyWithoutFailures");

        System.Console.WriteLine("Juwele ausliefern");
        var cd9 = new Dictionary<string, string> { { "senfdeckel.pov7respec.pending.a", "PT_Jewel_A|1" }, { "senfdeckel.pov7respec.pending.b", "PT_Jewel_B|2" },
                                                  { "senfdeckel.pov7respec.pending.c", "PT_Jewel_C|3" } };
        var bag9 = new FakeBag { Slots = 2 };
        var stuck9 = new HashSet<string>();
        int n9 = Flow.DeliverPending(cd9, bag9, stuck9, warn);
        Ok(n9 == 2 && bag9.Items.SequenceEqual(new[] { "PT_Jewel_A", "PT_Jewel_B" }) && Steps.PendingKeys(cd9.Keys).SequenceEqual(new[] { "senfdeckel.pov7respec.pending.c" }),
           "DeliverPending_StopsWhenBagFull (" + n9 + ")");
        bag9.Slots = 5;
        int n9b = Flow.DeliverPending(cd9, bag9, stuck9, warn);
        Ok(n9b == 1 && Steps.PendingKeys(cd9.Keys).Count == 0, "DeliverPending_LaterWhenSpace");

        var cd10 = new Dictionary<string, string> { { "senfdeckel.pov7respec.pending.a", "?|unbekannt" }, { "senfdeckel.pov7respec.pending.b", "PT_Jewel_B|2" },
                                                   { "senfdeckel.pov7respec.pending.c", "PT_Jewel_C|3" } };
        var bag10 = new FakeBag { Slots = 5, MakeThrowsFor = "PT_Jewel_B|2" };
        var stuck10 = new HashSet<string>();
        int n10 = Flow.DeliverPending(cd10, bag10, stuck10, warn);
        Ok(n10 == 1 && bag10.Items.SequenceEqual(new[] { "PT_Jewel_C" }) &&
           cd10.ContainsKey("senfdeckel.pov7respec.pending.a") && cd10.ContainsKey("senfdeckel.pov7respec.pending.b") && stuck10.Count == 2,
           "DeliverPending_UnknownOrApplyFails_KeepsPending_NoBlankItem (" + n10 + ", stuck " + stuck10.Count + ")");
        int made10 = bag10.Made;
        int n10b = Flow.DeliverPending(cd10, bag10, stuck10, warn);
        Ok(n10b == 0 && bag10.Made == made10, "DeliverPending_StuckNotRetried");

        var cd11 = new Dictionary<string, string> { { "senfdeckel.pov7respec.pending.a", "PT_Jewel_A|1" } };
        var bag11 = new FakeBag { Slots = 5, PutFails = true };
        var stuck11 = new HashSet<string>();
        int n11 = Flow.DeliverPending(cd11, bag11, stuck11, warn);
        Ok(n11 == 0 && cd11.ContainsKey("senfdeckel.pov7respec.pending.a") && bag11.Items.Count == 0 && stuck11.Count == 0,
           "DeliverPending_PutFails_KeepsPending_RetriesLater");
    }
}