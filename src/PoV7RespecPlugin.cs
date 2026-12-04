// PoV7 Respec: setzt beim ersten Spawn eines Charakters unter Path of Valheiman 7 einmalig den Passivbaum zurueck
// (Aszendenz bleibt) und holt Juwele aus den Baumsockeln und Gems aus dem Skill-Board in die Tasche.
// Entwurf und Stand: Docs\PoV7Respec.md. PoV nur per Reflection/Harmony.
// Gebaut mit csc (.NET Framework 4, C# 5): Tools\PoV7Respec\Build-PoV7Respec.ps1
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

[assembly: InternalsVisibleTo("PoV7RespecTest")]

namespace Senfdeckel.PoV7Respec
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(PovGuid, BepInDependency.DependencyFlags.HardDependency)]
    public class PoV7RespecPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "senfdeckel.pov7respec";
        public const string PluginName = "PoV7 Respec";
        public const string PluginVersion = "1.0.0";
        public const string PovGuid = "treextr.pathofvalheiman";

        static ManualLogSource log;
        static ConfigEntry<bool> cfgEnabled, cfgCraft;
        bool active;
        float next;
        string lastError;

        void Awake()
        {
            log = Logger;
            cfgEnabled = Config.Bind("General", "Enabled", true,
                "An: einmal je Charakter beim ersten Spawn unter PoV 7 den Passivbaum zuruecksetzen (Aszendenz bleibt), Juwele aus " +
                "den Baumsockeln und Gems aus dem Skill-Board in die Tasche. Unter PoV 6 tut das Plugin nichts.");
            cfgCraft = Config.Bind("General", "ResetCraftTree", false,
                "Zusaetzlich den Crafting-Baum einmal zuruecksetzen (PoVs CraftProgress.Respec). Aus, solange der Nutzer es nicht will.");
            PluginInfo pi;
            System.Version v = Chainloader.PluginInfos.TryGetValue(PovGuid, out pi) && pi != null ? pi.Metadata.Version : null;
            if (!Steps.IsPov7(v))
            {
                log.LogInfo(PluginName + " " + PluginVersion + ": PoV " + v + " - bleibt bis PoV 7 aus (kein Reset, kein Marker).");
                return;
            }
            Type progress = AccessTools.TypeByName("PassiveTree.Progress");
            List<string> missing = progress != null ? PovApi.Bind(progress.Assembly) : new List<string> { "PassiveTree.Progress" };
            if (missing.Count > 0)
            {
                log.LogWarning(PluginName + ": abgeschaltet, PoV " + v + " passt nicht (fehlt: " + string.Join(", ", missing.ToArray()) + "). Kein Reset.");
                return;
            }
            string bound = PovApi.Needs.Length + " PoV-Teile gebunden" + (PovApi.CraftOk ? "" : " (ohne Crafting-Baum)");
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                log.LogInfo(PluginName + " " + PluginVersion + ": PoV " + v + ", " + bound + "; Server: nichts zu tun (Charaktere liegen beim Spieler).");
                return;
            }
            Respec.Log = log;
            Respec.CraftWanted = cfgCraft.Value && PovApi.CraftOk;
            active = true;   // wartende Juwele (senfdeckel.pov7respec.pending.*) liefert das Plugin immer aus
            if (!cfgEnabled.Value)
            {
                log.LogWarning(PluginName + ": per Config aus - kein Reset; nur schon wartende Juwele werden noch ausgeliefert.");
                return;
            }
            new Harmony(PluginGuid).Patch(AccessTools.Method(typeof(Player), "OnSpawned"), null,
                new HarmonyMethod(AccessTools.Method(typeof(Respec), "SpawnPostfix")), null, null, null);
            log.LogInfo(PluginName + " " + PluginVersion + ": PoV " + v + ", " + bound + ", Reset beim ersten Spawn je Charakter" +
                        (Respec.CraftWanted ? " (mit Crafting-Baum)" : "") + ".");
        }

        void Update()
        {
            if (!active || Time.time < next) return;
            next = Time.time + 2f;
            Player p = Player.m_localPlayer;
            if (p == null) return;
            if (Respec.PendingNotice != null && Time.time >= Respec.NoticeAt)
            {
                p.Message(MessageHud.MessageType.Center, Respec.PendingNotice, 0, null, false);
                Respec.PendingNotice = null;
            }
            try
            {
                int n = Respec.DeliverPending(p);
                if (n > 0) p.Message(MessageHud.MessageType.Center, Steps.Delivered(n, Respec.Waiting(p)), 0, null, false);
            }
            catch (Exception e)
            {
                string msg = e.GetBaseException().Message;
                if (msg != lastError) log.LogError(PluginName + ": Ausliefern wartender Juwele: " + e);
                lastError = msg;   // gleiche Ausnahme nicht alle 2 s ins Log; die Juwele bleiben gespeichert
            }
        }
    }
}
