// Anbindung an PoV und Valheim: Spawn-Ablauf, Adapter fuer Board, Sockel und Tasche. Die Regeln stehen in Flow.cs und
// Steps.cs (offline getestet); hier nur Aufrufe, die erst im Spiel laufen.
using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Senfdeckel.PoV7Respec
{
    internal static class Respec
    {
        internal static ManualLogSource Log;
        internal static bool CraftWanted;
        static readonly HashSet<string> stuck = new HashSet<string>();
        static readonly HashSet<string> told = new HashSet<string>();

        static void Warn(string s) { if (told.Add(s)) Log.LogWarning(s); }

        // Player.OnSpawned (auch nach jedem Tod): die Schritte laufen je Charakter nur einmal, dank Marker.
        static void SpawnPostfix(Player __instance)
        {
            if (__instance == null || __instance != Player.m_localPlayer) return;
            stuck.Clear();   // neuer Charakter oder neuer Versuch: Juwele, die zuletzt nicht lieferbar waren, wieder probieren
            try { Run(__instance); }
            catch (Exception e) { Log.LogError("PoV7 Respec: " + e); }
        }

        // Reihenfolge (Steps.CanRun): Juwele zuerst, solange die Sockel noch vergeben sind. Sonst gaebe PoVs ReturnLoose
        // (5 s nach dem Spawn) lose Juwele per Give aus, bei voller Tasche auf den Boden. Der Baum erst, wenn kein Juwel mit
        // Fehler im Sockel blieb. Dann Crafting-Baum (nur per Config) und das Skill-Board.
        static void Run(Player p)
        {
            Dictionary<string, string> cd = p.m_customData;
            if (cd == null) return;
            string marker;
            cd.TryGetValue(Steps.MarkerKey, out marker);
            HashSet<string> done = Steps.Done(marker);
            string stamp = PoV7RespecPlugin.PluginVersion + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            int points = -1, jewels = 0, gems = 0;
            bool craft = false, ran = false;

            if (Steps.CanRun(Steps.Jewels, done))
                try
                {
                    Flow.JewelResult r = Flow.TakeOutJewels(cd, new PovSockets(p), Warn);
                    jewels = r.Moved;
                    ran = r.Moved > 0;
                    if (Steps.JewelsDone(r)) Mark(cd, done, Steps.Jewels, stamp);
                    Log.LogInfo("PoV7 Respec: " + r.Moved + " Juwele aus dem Baum in den Wartespeicher" +
                                (r.Unreadable.Count > 0 ? "; unlesbar, bleiben: " + string.Join(", ", r.Unreadable.ToArray()) : "") +
                                (r.Failed.Count > 0 ? "; mit Fehler im Sockel geblieben: " + string.Join(", ", r.Failed.ToArray()) +
                                                      " - Baum-Reset wartet auf den naechsten Spawn" : "") + ".");
                }
                catch (Exception e) { Log.LogError("PoV7 Respec: Juwele nicht herausgenommen: " + e); }

            if (Steps.CanRun(Steps.Tree, done))
                try
                {
                    object pr = PovApi.CurrentProp.GetValue(null, null);
                    if (pr == null) Warn("PoV7 Respec: Progress.Current fehlt beim Spawn, Reset beim naechsten Spawn.");
                    else
                    {
                        int before = (int)PovApi.AvailableProp.GetValue(pr, null);
                        PovApi.ResetTreeFree.Invoke(pr, null);
                        points = (int)PovApi.AvailableProp.GetValue(pr, null);
                        Mark(cd, done, Steps.Tree, stamp);
                        ran = true;
                        Log.LogInfo("PoV7 Respec: Passivbaum zurueckgesetzt (PoV ResetTreeFree), freie Punkte " + before + " -> " + points + ".");
                    }
                }
                catch (Exception e) { Log.LogError("PoV7 Respec: Baum nicht zurueckgesetzt: " + e); }

            if (CraftWanted && Steps.CanRun(Steps.Craft, done))
                try
                {
                    object pr = PovApi.CurrentProp.GetValue(null, null);
                    object cp = pr != null ? PovApi.CraftField.GetValue(pr) : null;
                    if (cp != null)
                    {
                        PovApi.CraftRespec.Invoke(cp, null);
                        Mark(cd, done, Steps.Craft, stamp);
                        craft = ran = true;
                        Log.LogInfo("PoV7 Respec: Crafting-Baum zurueckgesetzt (Config ResetCraftTree).");
                    }
                }
                catch (Exception e) { Log.LogError("PoV7 Respec: Crafting-Baum nicht zurueckgesetzt: " + e); }

            if (Steps.CanRun(Steps.Gems, done))
                try
                {
                    object state = ObjectDB.instance != null ? PovApi.StateProp.GetValue(null, null) : null;
                    if (state == null) Warn("PoV7 Respec: Skill-Board oder ObjectDB nicht geladen, neuer Versuch beim naechsten Spawn.");
                    else
                    {
                        int moved = Flow.EmptyBoard(new PovBoard(state), cd, delegate (string e) { Enqueue(p, cd, e); }, Warn);
                        if (moved >= 0)
                        {
                            gems = moved;
                            Mark(cd, done, Steps.Gems, stamp);
                            ran = true;
                            Log.LogInfo("PoV7 Respec: " + gems + " Gems aus dem Skill-Board in PoVs Warteschlange (pt.gb.queue).");
                        }
                    }
                }
                catch (Exception e) { Log.LogError("PoV7 Respec: Board nicht geleert: " + e); }

            int delivered = DeliverPending(p);
            int waiting = Steps.PendingKeys(cd.Keys).Count;
            if (ran && (points >= 0 || jewels > 0 || gems > 0)) Notice(Steps.Summary(points, craft, jewels, waiting, gems));
            else if (delivered > 0) Notice(Steps.Delivered(delivered, waiting));
        }
        // Meldung in der Bildschirmmitte erst 6 s nach dem Spawn: Gem Rows und PoV melden beim Spawn ebenfalls mittig, und
        // Valheim ersetzt die aeltere Meldung.
        internal static string PendingNotice;
        internal static float NoticeAt;
        static void Notice(string text)
        {
            Log.LogInfo("PoV7 Respec: Meldung: " + text.Replace("\n", " "));
            PendingNotice = text;
            NoticeAt = UnityEngine.Time.time + 6f;
        }

        static void Mark(Dictionary<string, string> cd, HashSet<string> done, string step, string stamp)
        {
            string marker;
            cd.TryGetValue(Steps.MarkerKey, out marker);
            cd[Steps.MarkerKey] = Steps.Mark(marker, step, stamp);
            done.Add(step);
        }

        // PoVs Warteschlange (GemPlayer.Queue); wirft der Aufruf, haengt das Plugin den Eintrag im selben Format an.
        static void Enqueue(Player p, Dictionary<string, string> cd, string entry)
        {
            const string key = "pt.gb.queue";
            string q;
            try
            {
                PovApi.QueueMethod.Invoke(null, new object[] { p, entry });
                if (cd.TryGetValue(key, out q) && (q == entry || q.EndsWith("|" + entry, StringComparison.Ordinal))) return;
            }
            catch (Exception e) { Warn("PoV7 Respec: GemPlayer.Queue warf (" + e.GetBaseException().Message + "), Eintrag direkt angehaengt."); }
            cd.TryGetValue(key, out q);
            if (q != null && (q == entry || q.EndsWith("|" + entry, StringComparison.Ordinal))) return;
            cd[key] = string.IsNullOrEmpty(q) ? entry : q + "|" + entry;
        }

        // Alle 2 s aus dem Plugin und nach dem Spawn: wartende Juwele in die Tasche, solange Platz ist.
        internal static int DeliverPending(Player p)
        {
            if (p == null || p.IsDead() || p.m_customData == null) return 0;
            if (Steps.PendingKeys(p.m_customData.Keys).Count == 0) return 0;
            Inventory inv = p.GetInventory();
            if (inv == null) return 0;
            int n = Flow.DeliverPending(p.m_customData, new PlayerBag(inv), stuck, Warn);
            if (n > 0) Log.LogInfo("PoV7 Respec: " + n + " wartende Juwele in die Tasche gelegt.");
            return n;
        }

        internal static int Waiting(Player p) { return p == null || p.m_customData == null ? 0 : Steps.PendingKeys(p.m_customData.Keys).Count; }

        sealed class PovBoard : IBoard
        {
            readonly object state;
            public PovBoard(object s) { state = s; }
            public IDictionary Cells { get { return (IDictionary)PovApi.CellsField.GetValue(state); } }
            public IDictionary<string, string> Input { get { return (IDictionary<string, string>)PovApi.InputField.GetValue(state); } }
            public ICollection<string> On { get { return (ICollection<string>)PovApi.OnField.GetValue(state); } }
            public bool Granted(object inst)
            {
                object def = PovApi.DefField.GetValue(inst);
                return def != null && (bool)PovApi.IsGrantedProp.GetValue(def, null);
            }
            public bool Deliverable(object inst)
            {
                object def = PovApi.DefField.GetValue(inst);
                string prefab = def != null ? PovApi.PrefabIdProp.GetValue(def, null) as string : null;
                return ObjectDB.instance != null && !string.IsNullOrEmpty(prefab) && ObjectDB.instance.GetItemPrefab(prefab) != null;
            }
            public string Iid(object inst) { return PovApi.IidField.GetValue(inst) as string; }
            public string Raw(object inst) { return PovApi.InstRawProp.GetValue(inst, null) as string; }
            public void Save() { PovApi.SaveMethod.Invoke(null, null); }
        }

        sealed class PovSockets : ISockets
        {
            readonly Player p;
            public PovSockets(Player pl) { p = pl; }
            public string Take(string socket)
            {
                object gem = PovApi.GemInMethod.Invoke(null, new object[] { p, socket });
                return gem != null ? PovApi.GemRawProp.GetValue(gem, null) as string : null;
            }
            public void Clear(string socket) { PovApi.SetGemMethod.Invoke(null, new object[] { p, socket, null }); }
        }

        // Wie PoVs GemPlayer.Deliver: Item aus dem Prefab klonen, PoVs Juwel-Daten auftragen, erst dann in die Tasche.
        sealed class PlayerBag : IBag
        {
            readonly Inventory inv;
            public PlayerBag(Inventory i) { inv = i; }
            public bool HasSlot { get { return inv.HaveEmptySlot(); } }
            public object Make(string raw)
            {
                object gem = PovApi.GemParse.Invoke(null, new object[] { raw });
                object kind = gem != null ? PovApi.GemKindField.GetValue(gem) : null;
                string id = kind != null ? PovApi.KindIdField.GetValue(kind) as string : null;
                GameObject prefab = !string.IsNullOrEmpty(id) && ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(id) : null;
                ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                if (drop == null) return null;
                ItemDrop.ItemData item = drop.m_itemData.Clone();
                item.m_dropPrefab = prefab;
                item.m_stack = 1;
                item.m_quality = 1;
                item.m_durability = item.GetMaxDurability();
                PovApi.ApplyToMethod.Invoke(gem, new object[] { item });
                return item;
            }
            // Inventory.AddItem(ItemData) sucht einen freien Platz und legt nie auf den Boden.
            public bool Put(object item) { return inv.AddItem((ItemDrop.ItemData)item); }
        }
    }
}