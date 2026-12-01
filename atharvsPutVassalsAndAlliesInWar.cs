using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace PutVassalsInWar
{
    [BepInPlugin("com.atharv.putvassalsandalliesinwar", "atharv's Put Vassals and Allies in War", "1.2.0")]
    public class PutVassalsInWarPlugin : BaseUnityPlugin
    {
        Harmony harmony;

        void Awake()
        {
            harmony = new Harmony("com.atharv.putvassalsandalliesinwar");
            harmony.PatchAll();
            Logger.LogInfo("loaded");
        }

        void OnDestroy()
        {
            if (harmony != null) harmony.UnpatchSelf();
        }
    }

    class WarInfo
    {
        public HashSet<int> atk, def, calledAtk = new HashSet<int>(), calledDef = new HashSet<int>();
        public Dictionary<int, float> waiting = new Dictionary<int, float>();
    }

    [HarmonyPatch(typeof(NationLogic), "Update")]
    public static class NationLogic_Update_Patch
    {
        static Dictionary<War, WarInfo> wars = new Dictionary<War, WarInfo>();
        static float nextPrune;

        public static void Postfix(NationLogic __instance)
        {
            Nation nation = Traverse.Create(__instance).Field("me").GetValue<Nation>();
            if (nation == null || nation.destroyed || !nation.IsAtWar()) return;

            if (Time.time > nextPrune)
            {
                nextPrune = Time.time + 60f;
                var dead = new List<War>();
                foreach (var w in wars.Keys)
                    if (w.attackersLeft.Count == 0 || w.defendersLeft.Count == 0) dead.Add(w);
                foreach (var w in dead) wars.Remove(w);
            }

            bool liege = nation.IsLiege();
            bool allied = nation.IsAllied();

            foreach (War war in nation.wars)
            {
                if (war == null) continue;

                WarInfo info;
                if (!wars.TryGetValue(war, out info))
                {
                    info = new WarInfo();
                    info.atk = new HashSet<int>(war.attackers);
                    info.def = new HashSet<int>(war.defenders);
                    wars[war] = info;
                }

                if (Missing(info.atk, war.attackersLeft) || Missing(info.calledAtk, war.attackersLeft) ||
                    Missing(info.def, war.defendersLeft) || Missing(info.calledDef, war.defendersLeft))
                {
                    EndWar(war);
                    continue;
                }

                if (liege)
                {
                    foreach (int id in nation.puppetIds)
                    {
                        Nation v = Events.GetN(id);
                        if (v == null || v.destroyed || InWar(war, id)) continue;
                        if (Connected(v, nation)) continue;

                        float ready;
                        if (!info.waiting.TryGetValue(id, out ready))
                        {
                            info.waiting[id] = Time.time + Random.Range(1f, 5f);
                            continue;
                        }
                        if (Time.time < ready) continue;

                        info.waiting.Remove(id);
                        Join(war, info, nation, v);
                    }
                }

                if (allied)
                {
                    foreach (int id in nation.alliance.ids)
                    {
                        if (id == nation.id) continue;
                        Nation a = Events.GetN(id);
                        if (a == null || a.destroyed || InWar(war, id)) continue;
                        Join(war, info, nation, a);
                    }
                }
            }
        }

        static bool Missing(HashSet<int> ids, List<int> left)
        {
            foreach (int id in ids)
                if (!left.Contains(id)) return true;
            return false;
        }

        static bool InWar(War war, int id)
        {
            return war.attackers.Contains(id) || war.defenders.Contains(id);
        }

        static void EndWar(War war)
        {
            var everyone = new HashSet<int>(war.attackers);
            everyone.UnionWith(war.defenders);
            everyone.UnionWith(war.attackersLeft);
            everyone.UnionWith(war.defendersLeft);

            foreach (int id in everyone)
            {
                Nation n = Events.GetN(id);
                if (n != null) n.wars.Remove(war);
            }

            war.attackersLeft.Clear();
            war.defendersLeft.Clear();
            war.attackers.Clear();
            war.defenders.Clear();
            wars.Remove(war);
        }

        static void Join(War war, WarInfo info, Nation from, Nation joiner)
        {
            bool atk = war.attackersLeft.Contains(from.id) || war.attackers.Contains(from.id);
            bool def = war.defendersLeft.Contains(from.id) || war.defenders.Contains(from.id);

            if (atk && !war.attackersLeft.Contains(joiner.id))
            {
                war.attackersLeft.Add(joiner.id);
                if (!war.attackers.Contains(joiner.id)) war.attackers.Add(joiner.id);
                if (!joiner.wars.Contains(war)) joiner.wars.Add(war);
                info.calledAtk.Add(joiner.id);
            }
            else if (!atk && def && !war.defendersLeft.Contains(joiner.id))
            {
                war.defendersLeft.Add(joiner.id);
                if (!war.defenders.Contains(joiner.id)) war.defenders.Add(joiner.id);
                if (!joiner.wars.Contains(war)) joiner.wars.Add(war);
                info.calledDef.Add(joiner.id);
            }
        }

        static bool Connected(Nation vassal, Nation liege)
        {
            if (vassal.id == liege.id) return true;

            var seen = new HashSet<int>();
            var q = new Queue<Nation>();
            q.Enqueue(vassal);
            seen.Add(vassal.id);

            while (q.Count > 0)
            {
                Nation cur = q.Dequeue();
                if (cur.neighbours == null) continue;
                foreach (Nation n in cur.neighbours)
                {
                    if (n == null) continue;
                    if (n.id == liege.id) return true;
                    if (n.liegeId == liege.id && seen.Add(n.id)) q.Enqueue(n);
                }
            }
            return false;
        }
    }
}