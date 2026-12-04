// Was PoV7 Respec von Path of Valheiman 7 braucht, als Tabelle. Die Laufzeit-Bindung sucht Methoden ueber Namen und die
// Kurznamen der Parameter-Typen (Type.Name, z. B. "Player", "String", "ItemData"). Der Offline-Test prueft dieselbe
// Tabelle per Mono.Cecil gegen die echte PoV-DLL, denn Valheim-Typen laden ausserhalb des Spiels nicht.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Senfdeckel.PoV7Respec
{
    internal sealed class Need
    {
        public readonly string Type, Name;
        public readonly char Kind;          // 'M' Methode, 'F' Feld, 'P' Property
        public readonly string[] Params;    // nur 'M': Kurznamen der Parameter-Typen
        public readonly bool Optional;      // fehlt es, faellt nur der Teil aus (Crafting-Baum)

        public Need(string type, char kind, string name, string[] ps, bool optional)
        {
            Type = type; Kind = kind; Name = name; Params = ps; Optional = optional;
        }

        public override string ToString()
        {
            return Type + "." + Name + (Kind == 'M' ? "(" + string.Join(",", Params) + ")" : "");
        }
    }

    internal static class PovApi
    {
        internal const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        static Need M(string t, string n, params string[] ps) { return new Need(t, 'M', n, ps, false); }
        static Need F(string t, string n) { return new Need(t, 'F', n, null, false); }
        static Need P(string t, string n) { return new Need(t, 'P', n, null, false); }

        public const string Progress = "PassiveTree.Progress", CraftProgress = "PassiveTree.CraftProgress",
            Jewels = "PassiveTree.Jewels", Gem = "PassiveTree.Jewels+Gem", Kind = "PassiveTree.Jewels+Kind",
            GemPlayer = "PassiveTree.Gems.GemPlayer", BoardState = "PassiveTree.Gems.BoardState",
            GemInstance = "PassiveTree.Gems.GemInstance", GemDef = "PassiveTree.Gems.GemDef";

        internal static readonly Need[] Needs =
        {
            P(Progress, "Current"), M(Progress, "ResetTreeFree"), P(Progress, "AvailablePoints"),
            new Need(Progress, 'F', "Craft", null, true), new Need(CraftProgress, 'M', "Respec", new string[0], true),
            M(Jewels, "GemIn", "Player", "String"), M(Jewels, "SetGem", "Player", "String", "Gem"),
            M(Gem, "Parse", "String"), M(Gem, "ApplyTo", "ItemData"), P(Gem, "Raw"), F(Gem, "Kind"), F(Kind, "Id"),
            P(GemPlayer, "State"), M(GemPlayer, "Save"), M(GemPlayer, "Queue", "Player", "String"),
            F(BoardState, "Cells"), F(BoardState, "Input"), F(BoardState, "On"),
            P(GemInstance, "Raw"), F(GemInstance, "Iid"), F(GemInstance, "Def"), P(GemDef, "IsGranted"), P(GemDef, "PrefabId"),
        };

        internal static PropertyInfo CurrentProp, AvailableProp, GemRawProp, StateProp, InstRawProp, IsGrantedProp, PrefabIdProp;
        internal static MethodInfo ResetTreeFree, CraftRespec, GemInMethod, SetGemMethod, GemParse, ApplyToMethod, SaveMethod, QueueMethod;
        internal static FieldInfo CraftField, GemKindField, KindIdField, CellsField, InputField, OnField, IidField, DefField;
        internal static bool CraftOk;

        // Bindet alle Zeilen; Rueckgabe: fehlende Pflicht-Zeilen (leer = alles da).
        internal static List<string> Bind(Assembly pov)
        {
            var missing = new List<string>();
            var got = new Dictionary<string, MemberInfo>();
            foreach (Need n in Needs)
            {
                MemberInfo m = null;
                try { m = Find(pov.GetType(n.Type, false), n); }
                catch (Exception) { }
                if (m != null) got[n.Type + "." + n.Name] = m;
                else if (!n.Optional) missing.Add(n.ToString());
            }
            CurrentProp = Get<PropertyInfo>(got, Progress, "Current");
            ResetTreeFree = Get<MethodInfo>(got, Progress, "ResetTreeFree");
            AvailableProp = Get<PropertyInfo>(got, Progress, "AvailablePoints");
            CraftField = Get<FieldInfo>(got, Progress, "Craft");
            CraftRespec = Get<MethodInfo>(got, CraftProgress, "Respec");
            CraftOk = CraftField != null && CraftRespec != null;
            GemInMethod = Get<MethodInfo>(got, Jewels, "GemIn");
            SetGemMethod = Get<MethodInfo>(got, Jewels, "SetGem");
            GemParse = Get<MethodInfo>(got, Gem, "Parse");
            ApplyToMethod = Get<MethodInfo>(got, Gem, "ApplyTo");
            GemRawProp = Get<PropertyInfo>(got, Gem, "Raw");
            GemKindField = Get<FieldInfo>(got, Gem, "Kind");
            KindIdField = Get<FieldInfo>(got, Kind, "Id");
            StateProp = Get<PropertyInfo>(got, GemPlayer, "State");
            SaveMethod = Get<MethodInfo>(got, GemPlayer, "Save");
            QueueMethod = Get<MethodInfo>(got, GemPlayer, "Queue");
            CellsField = Get<FieldInfo>(got, BoardState, "Cells");
            InputField = Get<FieldInfo>(got, BoardState, "Input");
            OnField = Get<FieldInfo>(got, BoardState, "On");
            InstRawProp = Get<PropertyInfo>(got, GemInstance, "Raw");
            IidField = Get<FieldInfo>(got, GemInstance, "Iid");
            DefField = Get<FieldInfo>(got, GemInstance, "Def");
            IsGrantedProp = Get<PropertyInfo>(got, GemDef, "IsGranted");
            PrefabIdProp = Get<PropertyInfo>(got, GemDef, "PrefabId");
            return missing;
        }

        static T Get<T>(Dictionary<string, MemberInfo> got, string type, string name) where T : MemberInfo
        {
            MemberInfo m;
            return got.TryGetValue(type + "." + name, out m) ? m as T : null;
        }

        // Sucht das Member einer Zeile auf dem Typ; null, wenn es fehlt oder nicht eindeutig ist.
        internal static MemberInfo Find(Type t, Need n)
        {
            if (t == null) return null;
            if (n.Kind == 'F') return t.GetField(n.Name, All);
            if (n.Kind == 'P')
            {
                PropertyInfo p = t.GetProperty(n.Name, All);
                return p != null && p.GetGetMethod(true) != null ? p : null;
            }
            MethodInfo hit = null;
            foreach (MethodInfo m in t.GetMethods(All))
            {
                if (m.Name != n.Name || m.DeclaringType != t) continue;
                ParameterInfo[] ps;
                try { ps = m.GetParameters(); }
                catch (Exception) { continue; }   // Parameter-Typ laedt nicht: nicht diese Ueberladung
                if (ps.Length != n.Params.Length) continue;
                bool same = true;
                for (int i = 0; i < ps.Length && same; i++) same = ps[i].ParameterType.Name == n.Params[i];
                if (!same) continue;
                if (hit != null) return null;      // nicht eindeutig
                hit = m;
            }
            return hit;
        }
    }
}
