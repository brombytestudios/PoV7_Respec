// Reine Logik von PoV7 Respec (ohne Valheim- und PoV-Typen), offline getestet in test\RespecTest.cs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace Senfdeckel.PoV7Respec
{
    internal static class Steps
    {
        public const string MarkerKey = "senfdeckel.pov7respec.done";
        public const string PendingPrefix = "senfdeckel.pov7respec.pending.";
        public const string JewelPrefix = "pt.jewel.";
        public const string BoardKey = "pt.gb", BoardBackupKey = "pt.gb.bak";
        public const string Tree = "tree", Jewels = "jewels", Gems = "gems", Craft = "craft";
        const string RingPrefix = "sfc-";   // Ring-Sockel von PoV Cluster Jewels

        // Nur ab PoV 7: unter 6.0.16 bleibt das Plugin inaktiv und setzt keinen Marker.
        public static bool IsPov7(System.Version v) { return v != null && v.Major >= 7; }

        // Marker "schritt@info;schritt@info": welche Schritte schon gelaufen sind.
        public static HashSet<string> Done(string marker)
        {
            var done = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(marker)) return done;
            foreach (string part in marker.Split(';'))
            {
                int at = part.IndexOf('@');
                if (at > 0) done.Add(part.Substring(0, at));
            }
            return done;
        }

        // Traegt einen Schritt ein (ersetzt einen vorhandenen an seiner Stelle); fremde Teile bleiben.
        public static string Mark(string marker, string step, string stamp)
        {
            string entry = step + "@" + stamp;
            var parts = new List<string>();
            bool replaced = false;
            if (!string.IsNullOrEmpty(marker))
                foreach (string part in marker.Split(';'))
                {
                    if (part.Length == 0) continue;
                    if (part.StartsWith(step + "@", StringComparison.Ordinal))
                    {
                        if (!replaced) parts.Add(entry);
                        replaced = true;
                    }
                    else parts.Add(part);
                }
            if (!replaced) parts.Add(entry);
            return string.Join(";", parts.ToArray());
        }

        // Juwel-Sockel aus den Charakter-Schluesseln "pt.jewel.<id>": ohne Hand ("cursor") und den Item-Schluessel
        // "balance532". Ring-Sockel von Cluster Jewels zuerst: wird ein Cluster entfernt, gibt Cluster Jewels die Juwele
        // seiner Ringe selbst per PoV-Give zurueck, also bei voller Tasche auf den Boden.
        public static List<string> JewelSockets(IEnumerable<string> keys)
        {
            var rings = new List<string>();
            var rest = new List<string>();
            foreach (string k in keys)
            {
                if (k == null || !k.StartsWith(JewelPrefix, StringComparison.Ordinal) || k.Length == JewelPrefix.Length) continue;
                string id = k.Substring(JewelPrefix.Length);
                if (id == "cursor" || id == "balance532") continue;
                (id.StartsWith(RingPrefix, StringComparison.Ordinal) ? rings : rest).Add(id);
            }
            rings.Sort(StringComparer.Ordinal);
            rest.Sort(StringComparer.Ordinal);
            rings.AddRange(rest);
            return rings;
        }

        // Freier Wartespeicher-Schluessel fuer ein Juwel aus diesem Sockel ("~2", "~3" ... falls schon belegt).
        public static string PendingKeyFor(ICollection<string> keys, string socket)
        {
            string key = PendingPrefix + socket;
            for (int n = 2; keys.Contains(key); n++) key = PendingPrefix + socket + "~" + n;
            return key;
        }

        public static List<string> PendingKeys(IEnumerable<string> keys)
        {
            var list = new List<string>();
            foreach (string k in keys)
                if (k != null && k.StartsWith(PendingPrefix, StringComparison.Ordinal) && k.Length > PendingPrefix.Length) list.Add(k);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        // Zellen, deren Gem in die Tasche soll: belegt und nicht von PoV verliehen (keep).
        public static List<string> BoardTake(IDictionary cells, Func<object, bool> keep)
        {
            var take = new List<string>();
            foreach (DictionaryEntry e in cells)
                if (e.Value != null && !keep(e.Value)) take.Add((string)e.Key);
            take.Sort(StringComparer.Ordinal);
            return take;
        }

        public sealed class LinkUndo
        {
            public readonly List<KeyValuePair<string, string>> Links = new List<KeyValuePair<string, string>>();
            public readonly List<string> On = new List<string>();
        }

        // Wie PoVs ReleaseSealed: Trigger-Verknuepfungen (Input) in beide Richtungen und den An-Status (On) entfernen.
        public static LinkUndo Unlink(IDictionary<string, string> input, ICollection<string> on, ICollection<string> removed)
        {
            var undo = new LinkUndo();
            var gone = new List<string>();
            foreach (KeyValuePair<string, string> kv in input)
                if (removed.Contains(kv.Key) || removed.Contains(kv.Value)) { undo.Links.Add(kv); gone.Add(kv.Key); }
            foreach (string k in gone) input.Remove(k);
            foreach (string c in removed)
                if (on.Remove(c)) undo.On.Add(c);
            return undo;
        }

        public static void Relink(IDictionary<string, string> input, ICollection<string> on, LinkUndo undo)
        {
            foreach (KeyValuePair<string, string> kv in undo.Links) input[kv.Key] = kv.Value;
            foreach (string c in undo.On) if (!on.Contains(c)) on.Add(c);
        }

        // Welche Gems (per Iid) stehen noch im gespeicherten Board? Leer heisst: das Speichern hat gegriffen.
        public static List<string> StillIn(string raw, IEnumerable<string> iids)
        {
            var still = new List<string>();
            if (string.IsNullOrEmpty(raw)) return still;
            foreach (string iid in iids)
                if (!string.IsNullOrEmpty(iid) && raw.IndexOf("~" + iid + "~", StringComparison.Ordinal) >= 0) still.Add(iid);
            return still;
        }

        // Meldung nach dem Reset (Englisch wie PoV). points < 0: der Baum lief in dieser Sitzung nicht.
        public static string Summary(int points, bool craft, int jewels, int waiting, int gems)
        {
            var sb = new StringBuilder("Path of Valheiman 7: ");
            var rest = new List<string>();
            if (jewels > 0)
                rest.Add(jewels + " jewel" + (jewels == 1 ? "" : "s") + " back to the bag" +
                         (waiting > 0 ? " (" + waiting + " waiting for a free slot)" : ""));
            if (gems > 0) rest.Add(gems + " gem" + (gems == 1 ? "" : "s") + " from the skill board on their way to the bag");
            if (points >= 0)
            {
                sb.Append("your passive tree").Append(craft ? " and crafting tree were" : " was").Append(" reset, ")
                  .Append(points).Append(" points to spend (ascendancy kept).");
                if (rest.Count > 0) sb.Append('\n').Append(Cap(string.Join(", ", rest.ToArray()))).Append('.');
            }
            else sb.Append(string.Join(", ", rest.ToArray())).Append('.');
            return sb.ToString();
        }

        // Reihenfolge der Schritte: Juwele vor dem Baum (sonst gibt PoV lose Juwele per Give aus, womoeglich auf den Boden),
        // Crafting-Baum nach dem Baum, das Board unabhaengig. Jeder Schritt nur einmal.
        public static bool CanRun(string step, ICollection<string> done)
        {
            if (done.Contains(step)) return false;
            if (step == Tree) return done.Contains(Jewels);
            if (step == Craft) return done.Contains(Tree);
            return true;
        }

        // Der Juwel-Schritt gilt als erledigt, wenn kein Juwel mit Fehler im Sockel blieb. Unlesbare bleiben sicher liegen:
        // PoVs TakeOut gibt ein Juwel, das GemIn nicht liest, auch nicht aus.
        public static bool JewelsDone(Flow.JewelResult r) { return r.Failed.Count == 0; }

        // Meldung, wenn wartende Juwele nachtraeglich in die Tasche kommen.
        public static string Delivered(int n, int waiting)
        {
            return "PoV7 Respec: " + n + " jewel" + (n == 1 ? "" : "s") + " delivered to the bag" +
                   (waiting > 0 ? " (" + waiting + " still waiting for a free slot)" : "") + ".";
        }

        static string Cap(string s) { return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
    }
}
