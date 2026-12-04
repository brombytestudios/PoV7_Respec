// Ablaeufe von PoV7 Respec ueber schmale Schnittstellen, damit die Regeln "nichts verlieren, nichts doppelt" offline
// testbar sind (test\RespecTest.cs mit Attrappen). Die Anbindung an PoV und Valheim steht in Respec.cs.
using System;
using System.Collections;
using System.Collections.Generic;

namespace Senfdeckel.PoV7Respec
{
    // PoVs Skill-Board (GemPlayer.State) samt Speichern.
    internal interface IBoard
    {
        IDictionary Cells { get; }
        IDictionary<string, string> Input { get; }
        ICollection<string> On { get; }
        bool Granted(object inst);
        bool Deliverable(object inst);   // PoV kann daraus ein Item machen (Item-Prefab da), sonst verwirft PoVs Deliver den Eintrag
        string Iid(object inst);
        string Raw(object inst);
        void Save();
    }

    // Juwel-Sockel des Passivbaums: Take liest das Juwel (PoV normalisiert es dabei), Clear leert den Sockel ueber PoV.
    internal interface ISockets
    {
        string Take(string socket);
        void Clear(string socket);
    }

    // Tasche des Spielers. Make baut das fertige Juwel-Item ausserhalb der Tasche (Art unbekannt: null, Fehler: Ausnahme),
    // Put legt es hinein (false: kein Platz). So bleibt bei einem Fehler kein leeres Item in der Tasche.
    internal interface IBag
    {
        bool HasSlot { get; }
        object Make(string raw);
        bool Put(object item);
    }

    internal static class Flow
    {
        internal sealed class JewelResult
        {
            public int Moved;
            public readonly List<string> Unreadable = new List<string>();   // PoV liest es nicht (GemIn null): bleibt, PoV gibt es auch nicht aus
            public readonly List<string> Failed = new List<string>();       // Fehler beim Herausnehmen: Sockel blieb belegt
        }

        // Leert das Board in PoVs Warteschlange. Rueckgabe: Zahl der Gems, -1 wenn nichts geaendert wurde (dann neuer
        // Versuch beim naechsten Spawn).
        // Reihenfolge: Gems aus dem Board nehmen, speichern, pruefen, dass pt.gb sie nicht mehr enthaelt, erst dann in die
        // Warteschlange. Greift das Speichern nicht, kommt alles zurueck aufs Board (kein Gem doppelt, keiner verloren).
        internal static int EmptyBoard(IBoard b, IDictionary<string, string> cd, Action<string> enqueue, Action<string> warn)
        {
            IDictionary cells = b.Cells;
            var moved = new List<KeyValuePair<string, object>>();
            var iids = new List<string>();
            var raws = new List<string>();
            foreach (string c in Steps.BoardTake(cells, b.Granted))
            {
                object inst = cells[c];
                string iid = b.Iid(inst), raw = b.Raw(inst);
                if (string.IsNullOrEmpty(iid) || string.IsNullOrEmpty(raw)) { warn("Gem in " + c + " ohne Kennung, bleibt im Board"); continue; }
                if (!b.Deliverable(inst)) { warn("Gem in " + c + " (" + raw + ") hat kein Item-Prefab, bleibt im Board"); continue; }
                moved.Add(new KeyValuePair<string, object>(c, inst));
                iids.Add(iid);
                raws.Add(raw);
            }
            if (moved.Count == 0) return 0;

            string before;
            cd.TryGetValue(Steps.BoardKey, out before);
            var taken = new List<string>();
            foreach (KeyValuePair<string, object> kv in moved) { cells.Remove(kv.Key); taken.Add(kv.Key); }
            Steps.LinkUndo undo = Steps.Unlink(b.Input, b.On, taken);

            string why = null;
            try { b.Save(); }
            catch (Exception e) { why = "Speichern warf: " + e.Message; }
            string after;
            cd.TryGetValue(Steps.BoardKey, out after);
            if (why == null && string.IsNullOrEmpty(after)) why = "PoV hat das Board nicht geschrieben";
            if (why == null && Steps.StillIn(after, iids).Count > 0) why = "das gespeicherte Board enthaelt die Gems noch (Speichern gesperrt?)";
            if (why != null)
            {
                foreach (KeyValuePair<string, object> kv in moved) cells[kv.Key] = kv.Value;
                Steps.Relink(b.Input, b.On, undo);
                if (after != before)
                    try { b.Save(); }
                    catch (Exception e) { warn("Board nach dem Zuruecklegen nicht gespeichert: " + e.Message); }
                warn("Gems bleiben im Board, " + why + "; neuer Versuch beim naechsten Spawn.");
                return -1;
            }
            cd[Steps.BoardBackupKey] = after;   // PoV liest pt.gb.bak, wenn pt.gb unlesbar ist: dann ohne die Gems
            foreach (string raw in raws) enqueue("gem:" + raw);
            return moved.Count;
        }

        // Jedes Juwel steht zuerst im Wartespeicher, dann leert PoV den Sockel. Bleibt der Sockel belegt, wird der
        // Wartespeicher-Eintrag geloescht: das Juwel ist immer an genau einer Stelle.
        internal static JewelResult TakeOutJewels(IDictionary<string, string> cd, ISockets s, Action<string> warn)
        {
            var r = new JewelResult();
            int n = 0;
            foreach (string id in Steps.JewelSockets(new List<string>(cd.Keys)))
            {
                string sk = Steps.JewelPrefix + id;
                if (!cd.ContainsKey(sk)) continue;   // schon zurueckgegeben (Cluster Jewels beim Entfernen eines Clusters)
                string pk = null;
                try
                {
                    string raw = s.Take(id);
                    if (string.IsNullOrEmpty(raw)) { warn("Juwel in " + id + " nicht lesbar, bleibt im Sockel"); r.Unreadable.Add(id); continue; }
                    pk = Steps.PendingKeyFor(cd.Keys, id);
                    cd[pk] = raw;
                    s.Clear(id);
                }
                catch (Exception e) { warn("Juwel in " + id + ": " + e.Message); }
                if (cd.ContainsKey(sk))
                {
                    if (pk != null) cd.Remove(pk);
                    r.Failed.Add(id);
                }
                else if (pk != null) n++;
            }
            r.Moved = n;
            return r;
        }

        // Nie auf den Boden: nur bei freiem Platz. Das Item entsteht fertig ausserhalb der Tasche; scheitert das, wartet das Juwel.
        internal static int DeliverPending(IDictionary<string, string> cd, IBag bag, ICollection<string> stuck, Action<string> warn)
        {
            int n = 0;
            foreach (string pk in Steps.PendingKeys(cd.Keys))
            {
                if (stuck.Contains(pk)) continue;
                if (!bag.HasSlot) break;
                object item = null;
                try { item = bag.Make(cd[pk]); }
                catch (Exception e) { stuck.Add(pk); warn(pk + ": Juwel-Item nicht gebaut (" + e.Message + "), bleibt gespeichert"); continue; }
                if (item == null) { stuck.Add(pk); warn(pk + ": Juwel-Art unbekannt, bleibt gespeichert"); continue; }
                if (!bag.Put(item)) break;   // kein Platz: spaeter wieder
                cd.Remove(pk);
                n++;
            }
            return n;
        }
    }
}
