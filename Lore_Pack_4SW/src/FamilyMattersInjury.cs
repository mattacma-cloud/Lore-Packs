using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.Designed;
using BattleTech.Framework;
using BattleTech.UI;
using Harmony;
using UnityEngine;

namespace LorePack.FamilyMatters
{
    public static class Main
    {
        static readonly HashSet<string> ContractIds = new HashSet<string>
        {
            "c_fp_lp4sw_FamilyMatters4_Mission4_2",
            "c_fp_lp4sw_MercRelations5_Mission5_1",
            "c_fp_lp4sw_MercRelations5_Mission5_2",
        };
        static readonly HashSet<string> BarkContractIds = new HashSet<string>
        {
            "c_fp_lp4sw_MercRelations5_Mission5_1",
            "c_fp_lp4sw_MercRelations5_Mission5_2",
        };
        static readonly Dictionary<int, string> WeiBarks = new Dictionary<int, string>
        {
            { 7, "Commander, the bioweapons are starting to affect our pilots. You need to get a move on." },
            { 14, "Commander, the effects of the biopweapons on our people are becoming serious. You cannot take much more time without putting their lives at risk." },
            { 21, "Commander, the biopweapon poisoing is becoming critical, you have to get our people out of there now!" },
        };
        const int Interval = 7;
        const int MaxWounds = 3;

        static readonly Dictionary<string, int> WoundsApplied = new Dictionary<string, int>();
        static int lastRoundApplied = -1;

        public static void Init(string directory, string settingsJSON)
        {
            var harmony = HarmonyInstance.Create("com.blacknova.lp4sw.familymatters.injury");
            var method = AccessTools.Method(typeof(TurnDirector), "EndCurrentRound");
            if (method == null)
            {
                Debug.Log("[FamilyMatters] EndCurrentRound was not found. Pathogen wounds will not apply.");
                return;
            }
            harmony.Patch(method, null, new HarmonyMethod(typeof(Main), "AfterRound"));

            var timerInit = AccessTools.Method(typeof(TimerObjective), "ContractInitialize");
            var timerWake = AccessTools.Method(typeof(TimerObjective), "OnEnterActive");
            var timerReset = AccessTools.Method(typeof(TimerObjective), "ResetTimer");
            var contractReady = AccessTools.Method(typeof(TurnDirector), "OnInitializeContractComplete");
            if (timerInit == null || timerWake == null || contractReady == null)
            {
                Debug.Log("[FamilyMatters] Drop-spacing hook was not found. Reinforcement timing stays on the map layer.");
            }
            else
            {
                harmony.Patch(timerInit, null, new HarmonyMethod(typeof(DropSpacing), "AfterTimerInit"));
                harmony.Patch(timerWake, null, new HarmonyMethod(typeof(DropSpacing), "AfterTimerWake"));
                if (timerReset != null)
                {
                    harmony.Patch(timerReset, null, new HarmonyMethod(typeof(DropSpacing), "AfterTimerReset"));
                }
                var timerListen = AccessTools.Method(typeof(TimerObjective), "SubscribeToMessages");
                if (timerListen != null)
                {
                    harmony.Patch(timerListen, new HarmonyMethod(typeof(DropSpacing), "BeforeTimerListen"), null);
                }
                var activate = AccessTools.Method(typeof(ObjectiveGameLogic), "ActivateObjective");
                var firstContact = AccessTools.Method(typeof(TurnDirector), "OnFirstContact");
                var beginRound = AccessTools.Method(typeof(TurnDirector), "BeginNewRound");
                if (activate != null)
                {
                    harmony.Patch(activate, new HarmonyMethod(typeof(DropSpacing), "BeforeDropActivate"), null);
                }
                if (firstContact != null)
                {
                    harmony.Patch(firstContact, null, new HarmonyMethod(typeof(DropSpacing), "AfterFirstContact"));
                }
                if (beginRound != null)
                {
                    harmony.Patch(beginRound, new HarmonyMethod(typeof(DropSpacing), "BeforeBeginRound"), null);
                }
                var succeed = AccessTools.Method(typeof(ObjectiveGameLogic), "SucceedObjective");
                if (succeed != null)
                {
                    harmony.Patch(succeed, null, new HarmonyMethod(typeof(DropSpacing), "AfterDropSucceed"));
                }
                harmony.Patch(contractReady, null, new HarmonyMethod(typeof(DropSpacing), "AfterContractReady"));
                Debug.Log("[FamilyMatters] Drop-spacing hook ready for Lancing a Boil and Reserve a Seat.");
            }

            Debug.Log("[FamilyMatters] Pathogen wound hook ready for Tall Stories, Wei Will Not Be Moved, and I Just Weied Myself.");
        }

        public static void AfterRound(TurnDirector __instance)
        {
            try
            {
                var combat = __instance != null ? __instance.Combat : null;
                var contract = combat != null ? combat.ActiveContract : null;
                var id = contract != null && contract.Override != null ? contract.Override.ID : null;
                if (string.IsNullOrEmpty(id) || !ContractIds.Contains(id))
                {
                    WoundsApplied.Clear();
                    lastRoundApplied = -1;
                    return;
                }

                int round = __instance.CurrentRound;
                if (round == 1)
                {
                    WoundsApplied.Clear();
                    lastRoundApplied = -1;
                    return;
                }
                if (round <= 0 || round % Interval != 0 || round == lastRoundApplied)
                {
                    return;
                }
                lastRoundApplied = round;

                var team = combat.LocalPlayerTeam;
                if (team == null || team.units == null)
                {
                    return;
                }

                bool wounded = false;
                foreach (var actor in team.units)
                {
                    if (actor == null || actor.IsDead)
                    {
                        continue;
                    }
                    var pilot = actor.GetPilot();
                    if (pilot == null || pilot.IsIncapacitated)
                    {
                        continue;
                    }
                    var key = pilot.Description != null ? pilot.Description.Id : pilot.Name;
                    if (string.IsNullOrEmpty(key))
                    {
                        key = pilot.Name;
                    }
                    int count;
                    WoundsApplied.TryGetValue(key, out count);
                    if (count >= MaxWounds)
                    {
                        continue;
                    }
                    pilot.InjurePilot("lp4sw_fm_bio_injury", -1, 1, DamageType.Unknown, null, actor);
                    WoundsApplied[key] = count + 1;
                    wounded = true;
                    Debug.Log("[FamilyMatters] Pathogen wound " + (count + 1) + " on " + pilot.Callsign + " at the end of round " + round + ".");
                }

                string bark;
                if (wounded && BarkContractIds.Contains(id) && WeiBarks.TryGetValue(round, out bark))
                {
                    Say(combat, bark, round);
                }
            }
            catch (Exception ex)
            {
                Debug.Log("[FamilyMatters] Pathogen wound hook: " + ex);
            }
        }

        static void Say(CombatGameState combat, string words, int round)
        {
            var cast = combat.DataManager.CastDefs.Get("castDef_DariusDefault");
            var content = new DialogueContent(
                words,
                Color.white,
                "castDef_DariusDefault",
                "NONE",
                "",
                DialogCameraDistance.Far,
                DialogCameraHeight.Default,
                -1f);
            AccessTools.Field(typeof(DialogueContent), "castDef").SetValue(content, cast);
            var hud = UnityEngine.Object.FindObjectOfType<CombatHUD>();
            if (hud == null || hud.DialogWidget == null)
            {
                Debug.Log("[FamilyMatters] Bioweapon bark had no dialog widget at round " + round + ".");
                return;
            }
            var sequence = new InterruptDialogSequence(combat, hud.DialogWidget, "lp4sw-bio-" + round, true, true);
            AccessTools.Method(typeof(InterruptDialogSequence), "Play").Invoke(sequence, new object[] { content });
            Debug.Log("[FamilyMatters] Bioweapon bark at the end of round " + round + ".");
        }
    }

    // Lancing a Boil and Reserve a Seat only. The round counts live on the shared
    // three-way map layer, so this rewrites the live timers after that contract loads.
    // Safety timers end on the warning bark. The 1-round drop timers end on the landing bark.
    // Wave 3 and 4 can-attack timers wait until those lances drop, then count 1 round.
    static class DropSpacing
    {
        static readonly HashSet<string> ContractIds = new HashSet<string>
        {
            "c_fp_lp4sw_MercRelations7_Mission7_1",
            "c_fp_lp4sw_MercRelations7_Mission7_2",
        };

        static readonly Dictionary<string, int> RoundsByGuid = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "21da44e2-6d5a-4abb-92b5-cc673009e073", 2 },  // additional primary warning, lands round 3
            { "b43a75b5-b10c-4987-80a4-c3603401e259", 5 },  // additional secondary warning, lands round 6
            { "8d55b7bc-1e4a-4772-b363-db2876e8b807", 8 },  // second wave primary warning, lands round 9
            { "7cbe923d-b6b1-442a-8bd7-3ead2bdf1787", 11 }, // second wave secondary warning, lands round 12
            { "103a6c2a-7464-4e11-9409-636ca6fe7a47", 1 },
            { "f4995165-3394-44af-8401-cbbffcb177b9", 1 },
            { "aae568ef-1d56-42ef-913c-1af865cc4310", 1 },
            { "04a65aa6-d0f2-49d4-8c8a-c1f90e43f2f9", 1 },
        };

        static readonly Dictionary<string, string> SafetyByDrop = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "103a6c2a-7464-4e11-9409-636ca6fe7a47", "21da44e2-6d5a-4abb-92b5-cc673009e073" },
            { "f4995165-3394-44af-8401-cbbffcb177b9", "b43a75b5-b10c-4987-80a4-c3603401e259" },
            { "aae568ef-1d56-42ef-913c-1af865cc4310", "8d55b7bc-1e4a-4772-b363-db2876e8b807" },
            { "04a65aa6-d0f2-49d4-8c8a-c1f90e43f2f9", "7cbe923d-b6b1-442a-8bd7-3ead2bdf1787" },
        };

        static readonly Dictionary<string, int> WarningRoundByDrop = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "103a6c2a-7464-4e11-9409-636ca6fe7a47", 2 },
            { "f4995165-3394-44af-8401-cbbffcb177b9", 5 },
            { "aae568ef-1d56-42ef-913c-1af865cc4310", 8 },
            { "04a65aa6-d0f2-49d4-8c8a-c1f90e43f2f9", 11 },
        };

        // Wave 3 and 4 can-attack timers start at contract load and finish on round 6.
        // Those lances now land on rounds 9 and 12, so the attack order fires while
        // they are still off the field. Hold each timer until its drop, then count
        // 1 round, matching the first two reinforcement lances.
        static readonly Dictionary<string, string> CanAttackByDrop = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "aae568ef-1d56-42ef-913c-1af865cc4310", "a5be8217-b71c-477c-b7f9-bd8b57fe8411" },
            { "04a65aa6-d0f2-49d4-8c8a-c1f90e43f2f9", "431ce2f5-dc6a-4daf-9965-ea58cd44c0e6" },
        };

        static readonly Dictionary<string, string> DropByCanAttack = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "a5be8217-b71c-477c-b7f9-bd8b57fe8411", "aae568ef-1d56-42ef-913c-1af865cc4310" },
            { "431ce2f5-dc6a-4daf-9965-ea58cd44c0e6", "04a65aa6-d0f2-49d4-8c8a-c1f90e43f2f9" },
        };

        static readonly HashSet<string> HeldDrops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> PausedDrops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> HeldCanAttacks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> StartedCanAttacks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static bool allowDropActivate;
        static bool allowCanAttackActivate;

        // The shared three-way layer counts these timers in phases. A round has enough
        // phases that 2, 5, 8, and 11 all finish during round 1. These two contracts
        // listen for the end of a round instead.
        public static void BeforeTimerListen(TimerObjective __instance, bool shouldAdd)
        {
            if (!shouldAdd || __instance == null || RoundsFor(__instance) < 0 || !IsTargetContract(__instance))
            {
                return;
            }
            AccessTools.Field(typeof(TimerObjective), "durationType").SetValue(__instance, DurationType.Rounds);
        }

        public static void AfterTimerInit(TimerObjective __instance)
        {
            Apply(__instance);
        }

        public static void AfterTimerWake(TimerObjective __instance)
        {
            Apply(__instance);
        }

        public static void AfterTimerReset(TimerObjective __instance)
        {
            Apply(__instance);
        }

        public static void AfterContractReady(TurnDirector __instance)
        {
            try
            {
                var combat = __instance != null ? __instance.Combat : null;
                var contract = combat != null ? combat.ActiveContract : null;
                var id = contract != null && contract.Override != null ? contract.Override.ID : null;
                if (string.IsNullOrEmpty(id) || !ContractIds.Contains(id))
                {
                    HeldDrops.Clear();
                    PausedDrops.Clear();
                    HeldCanAttacks.Clear();
                    StartedCanAttacks.Clear();
                    allowDropActivate = false;
                    allowCanAttackActivate = false;
                    return;
                }
                HoldAllDrops(combat);
                HoldAllCanAttacks(combat);
                var found = Resources.FindObjectsOfTypeAll<TimerObjective>();
                if (found == null)
                {
                    return;
                }
                foreach (var timer in found)
                {
                    Apply(timer);
                }
            }
            catch (Exception ex)
            {
                Debug.Log("[FamilyMatters] Drop spacing sweep: " + ex);
            }
        }

        // Surveyed fog makes first contact at encounter begin. The shared layer then
        // starts every additional-force drop timer, so the 1-round landings all fire
        // in round 1. Hold those four timers until the matching warning round.
        public static bool BeforeDropActivate(ObjectiveGameLogic __instance)
        {
            try
            {
                var timer = __instance as TimerObjective;
                if (timer == null || !IsTargetContract(timer))
                {
                    return true;
                }
                if (IsLateCanAttack(timer))
                {
                    if (allowCanAttackActivate || CanAttackMayStart(timer))
                    {
                        HeldCanAttacks.Remove(GuidOf(timer));
                        return true;
                    }
                    HoldCanAttack(timer);
                    Debug.Log("[FamilyMatters] Held " + timer.encounterObjectName + " until its lance drops.");
                    return false;
                }
                if (!IsDropTimer(timer))
                {
                    return true;
                }
                if (allowDropActivate || DropMayStart(timer))
                {
                    HeldDrops.Remove(GuidOf(timer));
                    return true;
                }
                HoldDrop(timer);
                Debug.Log("[FamilyMatters] Held " + timer.encounterObjectName + " until its warning round.");
                return false;
            }
            catch (Exception ex)
            {
                Debug.Log("[FamilyMatters] Drop hold: " + ex);
                return true;
            }
        }

        public static void AfterFirstContact(TurnDirector __instance)
        {
            try
            {
                var combat = __instance != null ? __instance.Combat : null;
                if (!IsTargetCombat(combat))
                {
                    return;
                }
                HoldAllDrops(combat);
                HoldAllCanAttacks(combat);
            }
            catch (Exception ex)
            {
                Debug.Log("[FamilyMatters] First-contact drop hold: " + ex);
            }
        }

        public static void BeforeBeginRound(TurnDirector __instance, int round)
        {
            try
            {
                var combat = __instance != null ? __instance.Combat : null;
                if (!IsTargetCombat(combat) || round <= 0)
                {
                    return;
                }
                foreach (var pair in WarningRoundByDrop)
                {
                    var drop = FindTimer(combat, pair.Key);
                    if (drop == null)
                    {
                        continue;
                    }
                    if (round == pair.Value)
                    {
                        ReleaseDrop(drop);
                    }
                    else if (round == pair.Value + 1)
                    {
                        ResumeDrop(drop);
                    }
                    else if (round < pair.Value)
                    {
                        HoldDrop(drop);
                    }
                }
                foreach (var pair in DropByCanAttack)
                {
                    var canAttack = FindTimer(combat, pair.Key);
                    var drop = FindTimer(combat, pair.Value);
                    if (canAttack == null)
                    {
                        continue;
                    }
                    if (drop != null && (drop.IsSucceeded || drop.IsObjectiveFinished))
                    {
                        StartCanAttack(canAttack);
                    }
                    else
                    {
                        HoldCanAttack(canAttack);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.Log("[FamilyMatters] Drop round gate: " + ex);
            }
        }

        public static void AfterDropSucceed(ObjectiveGameLogic __instance)
        {
            try
            {
                var drop = __instance as TimerObjective;
                if (drop == null || !IsTargetContract(drop) || !IsDropTimer(drop))
                {
                    return;
                }
                string canAttackGuid;
                if (!CanAttackByDrop.TryGetValue(GuidOf(drop), out canAttackGuid))
                {
                    return;
                }
                StartCanAttack(FindTimer(drop.Combat, canAttackGuid));
            }
            catch (Exception ex)
            {
                Debug.Log("[FamilyMatters] Can-attack start after drop: " + ex);
            }
        }

        static void Apply(TimerObjective timer)
        {
            try
            {
                if (timer == null || !IsTargetContract(timer))
                {
                    return;
                }
                if (IsLateCanAttack(timer))
                {
                    if (!allowCanAttackActivate && !CanAttackMayStart(timer))
                    {
                        HoldCanAttack(timer);
                    }
                    return;
                }
                int rounds = RoundsFor(timer);
                if (rounds < 0)
                {
                    return;
                }
                UseRoundClock(timer);
                if (IsDropTimer(timer) && !allowDropActivate && ShouldHoldDrop(timer))
                {
                    HoldDrop(timer);
                    return;
                }
                SetRounds(timer, rounds, rounds);
            }
            catch (Exception ex)
            {
                Debug.Log("[FamilyMatters] Drop spacing: " + ex);
            }
        }

        static bool IsTargetContract(TimerObjective timer)
        {
            return timer != null && IsTargetCombat(timer.Combat);
        }

        static bool IsTargetCombat(CombatGameState combat)
        {
            var contract = combat != null ? combat.ActiveContract : null;
            var id = contract != null && contract.Override != null ? contract.Override.ID : null;
            return !string.IsNullOrEmpty(id) && ContractIds.Contains(id);
        }

        static bool IsDropTimer(TimerObjective timer)
        {
            return timer != null && WarningRoundByDrop.ContainsKey(GuidOf(timer));
        }

        static bool IsLateCanAttack(TimerObjective timer)
        {
            if (timer == null)
            {
                return false;
            }
            if (DropByCanAttack.ContainsKey(GuidOf(timer)))
            {
                return true;
            }
            var name = timer.encounterObjectName;
            if (string.IsNullOrEmpty(name) || name.IndexOf("EnemyAlly", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
            return name.IndexOf("AdditionalForces_Primary_2_DoCanAttack", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("AdditionalForces_2_Secondary_DoCanAttack", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static bool CanAttackMayStart(TimerObjective canAttack)
        {
            string dropGuid;
            if (!DropByCanAttack.TryGetValue(GuidOf(canAttack), out dropGuid))
            {
                var name = canAttack != null ? canAttack.encounterObjectName : null;
                if (!string.IsNullOrEmpty(name) && name.IndexOf("AdditionalForces_Primary_2_DoCanAttack", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    dropGuid = "aae568ef-1d56-42ef-913c-1af865cc4310";
                }
                else if (!string.IsNullOrEmpty(name) && name.IndexOf("AdditionalForces_2_Secondary_DoCanAttack", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    dropGuid = "04a65aa6-d0f2-49d4-8c8a-c1f90e43f2f9";
                }
                else
                {
                    return false;
                }
            }
            var drop = FindTimer(canAttack.Combat, dropGuid);
            return drop != null && (drop.IsSucceeded || drop.IsObjectiveFinished);
        }

        static bool ShouldHoldDrop(TimerObjective drop)
        {
            if (drop == null || drop.IsObjectiveFinished)
            {
                return false;
            }
            int warning;
            if (!WarningRoundByDrop.TryGetValue(GuidOf(drop), out warning))
            {
                return false;
            }
            var director = drop.Combat != null ? drop.Combat.TurnDirector : null;
            int round = director != null ? director.CurrentRound : 0;
            return round < warning;
        }

        static bool DropMayStart(TimerObjective drop)
        {
            string safetyGuid;
            if (!SafetyByDrop.TryGetValue(GuidOf(drop), out safetyGuid))
            {
                return false;
            }
            var safety = FindTimer(drop.Combat, safetyGuid);
            if (safety == null)
            {
                return false;
            }
            if (safety.IsSucceeded || safety.IsObjectiveFinished)
            {
                return true;
            }
            int remaining = (int)AccessTools.Field(typeof(TimerObjective), "durationRemaining").GetValue(safety);
            return remaining <= 1;
        }

        static void HoldAllDrops(CombatGameState combat)
        {
            foreach (var guid in WarningRoundByDrop.Keys)
            {
                HoldDrop(FindTimer(combat, guid));
            }
        }

        static void HoldAllCanAttacks(CombatGameState combat)
        {
            foreach (var guid in DropByCanAttack.Keys)
            {
                HoldCanAttack(FindTimer(combat, guid));
            }
        }

        static void HoldCanAttack(TimerObjective canAttack)
        {
            if (canAttack == null || !IsLateCanAttack(canAttack) || canAttack.IsObjectiveFinished)
            {
                return;
            }
            if (StartedCanAttacks.Contains(GuidOf(canAttack)))
            {
                return;
            }
            HeldCanAttacks.Add(GuidOf(canAttack));
            UseRoundClock(canAttack);
            SetRounds(canAttack, 1, 2);
            if (canAttack.IsObjectiveActive)
            {
                canAttack.PauseTimer(true);
            }
        }

        static void StartCanAttack(TimerObjective canAttack)
        {
            if (canAttack == null || !IsLateCanAttack(canAttack) || canAttack.IsObjectiveFinished)
            {
                return;
            }
            if (!StartedCanAttacks.Add(GuidOf(canAttack)))
            {
                return;
            }
            HeldCanAttacks.Remove(GuidOf(canAttack));
            UseRoundClock(canAttack);
            SetRounds(canAttack, 1, 1);
            allowCanAttackActivate = true;
            try
            {
                if (!canAttack.IsObjectiveActive)
                {
                    canAttack.ActivateObjective();
                }
                canAttack.ResumeTimer(true);
                Debug.Log("[FamilyMatters] " + canAttack.encounterObjectName + " starts after its lance drops. It counts 1 round.");
            }
            finally
            {
                allowCanAttackActivate = false;
            }
        }

        static void HoldDrop(TimerObjective drop)
        {
            if (drop == null || !IsDropTimer(drop) || drop.IsObjectiveFinished)
            {
                return;
            }
            HeldDrops.Add(GuidOf(drop));
            UseRoundClock(drop);
            SetRounds(drop, 1, 2);
            if (drop.IsObjectiveActive)
            {
                drop.PauseTimer(true);
                PausedDrops.Add(GuidOf(drop));
            }
        }

        static void ReleaseDrop(TimerObjective drop)
        {
            if (drop == null || drop.IsObjectiveFinished)
            {
                return;
            }
            HeldDrops.Remove(GuidOf(drop));
            UseRoundClock(drop);
            SetRounds(drop, 1, 1);
            allowDropActivate = true;
            try
            {
                if (!drop.IsObjectiveActive)
                {
                    drop.ActivateObjective();
                }
                drop.PauseTimer(true);
                PausedDrops.Add(GuidOf(drop));
                Debug.Log("[FamilyMatters] Warning round for " + drop.encounterObjectName + ". Drop timer holds at 1 until next round.");
            }
            finally
            {
                allowDropActivate = false;
            }
        }

        static void ResumeDrop(TimerObjective drop)
        {
            if (drop == null || drop.IsObjectiveFinished)
            {
                return;
            }
            if (!PausedDrops.Remove(GuidOf(drop)) && !drop.IsObjectiveActive)
            {
                HeldDrops.Remove(GuidOf(drop));
                allowDropActivate = true;
                try
                {
                    drop.ActivateObjective();
                }
                finally
                {
                    allowDropActivate = false;
                }
            }
            UseRoundClock(drop);
            SetRounds(drop, 1, 1);
            drop.ResumeTimer(true);
            Debug.Log("[FamilyMatters] Landing round for " + drop.encounterObjectName + ". Drop timer counts this round.");
        }

        static TimerObjective FindTimer(CombatGameState combat, string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return null;
            }
            var found = Resources.FindObjectsOfTypeAll<TimerObjective>();
            if (found == null)
            {
                return null;
            }
            foreach (var timer in found)
            {
                if (timer == null)
                {
                    continue;
                }
                if (combat != null && timer.Combat != null && timer.Combat != combat)
                {
                    continue;
                }
                if (string.Equals(GuidOf(timer), guid, StringComparison.OrdinalIgnoreCase))
                {
                    return timer;
                }
            }
            return null;
        }

        static int RoundsFor(TimerObjective timer)
        {
            int rounds;
            if (RoundsByGuid.TryGetValue(GuidOf(timer), out rounds))
            {
                return rounds;
            }
            var name = timer.encounterObjectName;
            if (string.IsNullOrEmpty(name) || name.IndexOf("EnemyAlly", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return -1;
            }
            if (name.IndexOf("1RoundSafety_AddForces2_Secondary", StringComparison.OrdinalIgnoreCase) >= 0) return 11;
            if (name.IndexOf("1RoundSafety_AddForces2", StringComparison.OrdinalIgnoreCase) >= 0) return 8;
            if (name.IndexOf("1RoundSafety_AddForces_Secondary", StringComparison.OrdinalIgnoreCase) >= 0) return 5;
            if (name.IndexOf("1RoundSafety_AddForces", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (name.IndexOf("AdditionalForces_Primary_2_DoDrop", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (name.IndexOf("AdditionalForces_2_Secondary_DoDrop", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (name.IndexOf("AdditionalForces_Secondary_DoDrop", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (name.IndexOf("AdditionalForces_Primary_DoDrop", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return -1;
        }

        static string GuidOf(TimerObjective timer)
        {
            var guid = timer.encounterObjectGuid;
            if (string.IsNullOrEmpty(guid))
            {
                return "";
            }
            return guid.Trim().Trim('{', '}');
        }

        static void UseRoundClock(TimerObjective timer)
        {
            var typeField = AccessTools.Field(typeof(TimerObjective), "durationType");
            var current = (DurationType)typeField.GetValue(timer);
            if (current == DurationType.Rounds)
            {
                return;
            }
            var listen = AccessTools.Method(typeof(TimerObjective), "SubscribeToMessages");
            if (current == DurationType.Phases)
            {
                listen.Invoke(timer, new object[] { false });
            }
            typeField.SetValue(timer, DurationType.Rounds);
            listen.Invoke(timer, new object[] { true });
        }

        static void SetRounds(TimerObjective timer, int count, int remaining)
        {
            AccessTools.Field(typeof(TimerObjective), "durationToCount").SetValue(timer, count);
            AccessTools.Field(typeof(TimerObjective), "durationRemaining").SetValue(timer, remaining);
            Debug.Log("[FamilyMatters] " + timer.encounterObjectName + " counts " + count + " with " + remaining + " remaining.");
        }
    }
}
