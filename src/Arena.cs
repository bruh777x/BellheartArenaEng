using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: AssemblyTitle("Bellheart Arena")]
[assembly: AssemblyVersion(BellheartArena.Arena.PluginVersion)]

namespace BellheartArena
{
    [BepInPlugin(Id, "Bellheart Arena", PluginVersion)]
    internal sealed partial class Arena : BaseUnityPlugin
    {
        internal const string PluginVersion = "1.2.4";
        const string Id = "local.silksong.bellheartarena";
        const string Home = "Belltown", Door = "door_BellheartArena";
        static Arena self;
        static GameManager GM => GameManager.UnsafeInstance;
        static HeroController Hero => HeroController.UnsafeInstance;
        enum Phase { Outside, Entering, Fighting, Returning }
        Phase phase;
        Duel duel;
        Vector2 homePoint;
        bool facing, hudVisible;
        TransitionPoint gate;
        PlayMakerFSM finale;
        string result;
        int hits;
        bool arrived;
        ConfigEntry<bool> fightPanel;
        bool FightPanel => fightPanel == null || fightPanel.Value;
#if ARENA_PROBE
        bool testing;
        static bool Isolated => self && (self.phase != Phase.Outside || self.testing);
#else
        static bool Isolated => self && self.phase != Phase.Outside;
#endif
        static bool Fighting => self && self.phase == Phase.Fighting;

        void Awake()
        {
            self = this;
            fightPanel = Config.Bind("Interface", "ShowFightPanel", true,
                "Show the panel with HP, Silk, bindings and hits in the top-right corner during a trial. Can also be toggled from the arena menu.");
            var h = new Harmony(Id);
            try
            {
                InstallGuards(h);
                InstallBindings(h);
                InstallWish(h);
                SceneManager.activeSceneChanged += Changed;
                Logger.LogInfo($"Ready | {Duel.All.Length} encounters | Belltown F8");
#if ARENA_PROBE
                StartProbe();
#endif
            }
            catch (Exception error)
            {
                h.UnpatchSelf();
                enabled = false;
                Logger.LogError(error);
            }
        }

        void Changed(Scene from, Scene to)
        {
            if (to.name != "Menu_Title" && to.name != "Quit_To_Menu") return;
            if (menu) CloseMenu();
            ClearEnding();
            leavingBenchFor = null;
            seatRequestUntil = 0;
            if (wish) wish.HasBeenSeen = false;
            guidance = null;
            prompt = false;
            welcomeUntil = 0;
            recordKey = null;
            bindings = default;
            result = null;
            duel = null;
            if (phase != Phase.Outside)
            {
                GM.NextSceneWillActivate -= SwitchData;
                GM.OnFinishedEnteringScene -= Arrived;
                Restore();
                phase = Phase.Outside;
            }
        }

        // Preserve the PlayerData instance identity since HeroController, FSMs, etc. cache references to it.
        static readonly FieldInfo[] Fields = typeof(PlayerData).GetFields(BindingFlags.Instance |
            BindingFlags.Public | BindingFlags.NonPublic).Where(f => !f.IsInitOnly).ToArray();
        object[] original;
        PlayerData trial;
        SceneData originalScene;
        object[] clocks;
        object worldVariables;
        string previousRoom;
        DamageMode originalDamage;
        // Timed states are tracked on cross-scene hero components rather than in PlayerData save fields.
        static readonly FieldInfo Quickening = AccessTools.Field(typeof(HeroController), "quickeningTimeLeft");
        static readonly FieldInfo Imbuement = AccessTools.Field(typeof(HeroNailImbuement), "imbuementTimeLeft");
        static readonly FieldInfo Element = AccessTools.Field(typeof(HeroNailImbuement), "primaryElement");
        // These cooldowns and crest counters live on cross-scene hero components. Notably, ClearEffectsInstant keeps Hunter focus hits.
        static readonly FieldInfo[] HeroCounters = new[] {
            "hunterUpgState", "warriorState", "reaperState", "<WandererState>k__BackingField",
            "<SeafarerV2State>k__BackingField", "<DeepPearlRechargeHitsLeft>k__BackingField",
            "deepPearlHitLimitTimeLeft", "lavaBellCooldownTimeLeft", "luckyDiceShieldedHits",
            "maggotCharmTimer", "mossCreep1Hits", "mossCreep2Hits", "silkPartsTimeLeft",
            "silkRegenDelayLeft", "silkRegenDurationLeft", "isNextSilkRegenUpgraded",
            "silkTauntEffectTimeLeft", "ringTauntEffectTimeLeft"
        }.Select(n => AccessTools.Field(typeof(HeroController), n)).ToArray();
        object[] heroCounters;
        float quickening, imbuement;
        NailElements element;
        bool lifeblood, maggoted;
        static readonly FieldInfo Variables = AccessTools.Field(typeof(StaticVariableList), "_variables");
        static readonly FieldInfo[] Clocks = new[] { "sessionPlayTimer", "timeSinceLastTimePasses", "timeInScene" }
            .Select(n => AccessTools.Field(typeof(GameManager), n)).ToArray();
        static readonly FieldInfo[] Pending = new[] { "isSaveGameQueued", "isAutoSaveQueued",
            "queuedSaveFrameDelay", "saveIconShowCounter" }.Select(n => AccessTools.Field(typeof(GameManager), n)).ToArray();
        static readonly FieldInfo AcidActive = AccessTools.Field(typeof(HeroSilkAcid), "isInsideAnyRegion");
        static bool Corroding => Hero.GetComponent<HeroSilkAcid>() is HeroSilkAcid acid && (bool)AcidActive.GetValue(acid);
        static bool Busy => GM.QueuedBlueHealth > 0 || Corroding || Pending.Any(f => Convert.ToInt32(f.GetValue(GM)) > 0);

        void Begin(Duel target)
        {
            if (phase != Phase.Outside || GM.IsInSceneTransition || Busy || GM.playerData.atBench || !Unlocked(GM.sceneData)) return;
            var p = GM.playerData;
#if ARENA_PROBE
            if (testing && args.Contains("-bench")) SnapshotAfterStanding(p);
#endif
            trial = SaveDataUtility.DeserializeSaveData<PlayerData>(SaveDataUtility.SerializeSaveData(p));
            trial.SetupExistingPlayerData();
            target.Prepare(trial);
            PrepareBindings(trial);
            original = Fields.Select(f => f.GetValue(p)).ToArray();
            originalScene = GM.sceneData;
            // Vanilla also uses cross-scene variables and timers to advance NPC and planting state.
            clocks = Clocks.Select(f => f.GetValue(GM)).ToArray();
            previousRoom = GM.lastSceneName;
            originalDamage = Hero.damageMode;
            heroCounters = HeroCounters.Select(f => f.GetValue(Hero)).ToArray();
            lifeblood = Hero.IsInLifebloodState;
            maggoted = Hero.cState.isMaggoted;
            quickening = (float)Quickening.GetValue(Hero);
            element = (NailElements)Element.GetValue(Hero.NailImbuement);
            imbuement = (float)Imbuement.GetValue(Hero.NailImbuement);
            worldVariables = Variables.GetValue(null);
            Variables.SetValue(null, null);
            duel = target;
            homePoint = Hero.transform.position;
            facing = Hero.cState.facingRight;
            hudVisible = GameCameras.instance.IsHudVisible;
            ClearEnding();
            result = null;
            hits = 0;
            Travel(Phase.Entering, target.Room);
        }

        void Travel(Phase next, string room)
        {
            phase = next;
            arrived = false;
            gate = null;
            GM.OnFinishedEnteringScene += Arrived;
            GM.NextSceneWillActivate += SwitchData;
            Logger.LogInfo($"{next} {room} / {duel.Name}");
            GM.BeginSceneTransition(new GameManager.SceneLoadInfo
            {
                SceneName = room,
                EntryGateName = Door,
                EntrySkip = true,
                AlwaysUnloadUnusedAssets = true
            });
        }

        void Arrived()
        {
            GM.OnFinishedEnteringScene -= Arrived;
            arrived = true;
        }

        void SwitchData()
        {
            GM.NextSceneWillActivate -= SwitchData;
            var p = GM.playerData;
            int health = p.health, maxHealth = p.CurrentMaxHealth;
            if (phase == Phase.Returning)
            {
                GM.QueuedBlueHealth = 0;
                Hero.ClearEffectsInstant();
                Restore();
            }
            else
            {
                foreach (var f in Fields) f.SetValue(p, f.GetValue(trial));
                GM.sceneData = SceneData.instance = new SceneData();
                trial = null;
                trialActive = true;
                Hero.ClearEffectsInstant();
                if (Bound(BossSequenceController.ChallengeBindings.Charms))
                    ToolItemManager.SendEquippedChangedEvent(true);
                foreach (var f in HeroCounters) f.SetValue(Hero, Activator.CreateInstance(f.FieldType));
                FillForTrial();
                Hero.SetDamageMode(0);
            }
            // Tool binding's equip event already refreshes the whole mask row. Notify HUD frame when only max health changes.
            if (maxHealth != p.CurrentMaxHealth && !Bound(BossSequenceController.ChallengeBindings.Charms))
            {
                EventRegister.SendEvent(EventRegisterEvents.CharmIndicatorCheck);
                EventRegister.SendEvent(EventRegisterEvents.HudFrameChanged);
            }
            // Empty masks ignore HealthUpdate. Notify vanilla display by change direction before transition pauses.
            else if (health != p.health)
                EventRegister.SendEvent(p.health > health ? EventRegisterEvents.HeroHealed : EventRegisterEvents.HealthUpdate);
        }

        static void FillForTrial()
        {
            var p = GM.playerData;
            p.health = p.CurrentMaxHealth;
            p.silk = p.CurrentSilkMax;
            p.silkParts = 0;
        }

        void Restore()
        {
            if (original == null) return;
            // Corrosion applied by Lost Garmond etc. follows the hero across scenes; ClearEffectsInstant does not clear those silk drain timers.
            // Use native Dispel before restoring town data to clear silk drain, regen block, and screen effects.
            if (trialActive && Hero)
                foreach (var region in Hero.GetComponentsInChildren<SilkAcidRegion>()) region.Dispel();
            trialActive = false;
            for (int i = 0; i < Fields.Length; i++) Fields[i].SetValue(GM.playerData, original[i]);
            GM.sceneData = SceneData.instance = originalScene;
            Variables.SetValue(null, worldVariables);
            if (Bound(BossSequenceController.ChallengeBindings.Charms))
                ToolItemManager.SendEquippedChangedEvent(true);
#if ARENA_PROBE
            if (testing) CheckRestored();
#endif
            original = null;
            originalScene = null;
            worldVariables = null;
        }

        void RestoreEffects()
        {
            if (lifeblood) Hero.HitMaxBlueHealth();
            if (maggoted) Hero.SetIsMaggoted(true);
            if (quickening > 0)
            {
                Hero.ActivateQuickening();
                Quickening.SetValue(Hero, quickening);
            }
            if (element != NailElements.None)
            {
                Hero.NailImbuement.SetElement(element);
                Imbuement.SetValue(Hero.NailImbuement, imbuement);
            }
            for (int i = 0; i < HeroCounters.Length; i++) HeroCounters[i].SetValue(Hero, heroCounters[i]);
            heroCounters = null;
            if (Hero.WarriorState.IsInRageMode)
            {
                StatusVignette.AddStatus(StatusVignette.StatusTypes.InRageMode);
                AccessTools.Method(typeof(HeroController), "RestartWarriorRageEffect").Invoke(Hero, null);
                EventRegister.SendEvent(EventRegisterEvents.WarriorRageStarted);
            }
            if (Hero.ReaperState.IsInReaperMode &&
                AccessTools.Field(typeof(HeroController), "reaperModeEffect").GetValue(Hero) is Component effect && effect)
            {
                effect.gameObject.SetActive(false);
                effect.gameObject.SetActive(true);
            }
            if (Hero.IsDeepPearlActive()) EventRegister.SendEvent(EventRegisterEvents.DeepPearlRecharged);
        }

        static bool ResolveDoor(string entryPointName, ref TransitionPoint __result)
        {
            if (entryPointName != Door || !self || self.phase == Phase.Outside) return true;
            if (!self.gate)
            {
                // Entry marker only: do not register a collider or replace existing scene doors.
                bool home = self.phase == Phase.Returning;
                // Temporary floors over water/lava are not active yet during grounding; drop from above.
                bool drop = !home && self.duel.Room is "Bay_Cave_10" or "Bay_Island_Basement" or "Bone_East_08";
                var go = new GameObject(drop ? "top_BellheartArena" : Door);
                go.SetActive(false);
                go.transform.position = home ? self.homePoint : self.duel.Point;
                var t = go.AddComponent<TransitionPoint>();
                t.isADoor = t.dontWalkOutOfDoor = t.nonHazardGate = true;
                bool faceLeft = !home && self.duel.Room == "Dock_09";
                t.alwaysEnterRight = !home ? !faceLeft : self.facing;
                t.alwaysEnterLeft = !home ? faceLeft : !self.facing;
                self.gate = t;
            }
            __result = self.gate;
            return false;
        }

        void Update()
        {
            if (!GM || !Hero) return;
            if (phase == Phase.Outside) { TownInput(); return; }
            if (GM.IsInSceneTransition || GM.isPaused) return;
            if (phase == Phase.Entering || phase == Phase.Returning)
            {
                if (!arrived) return;
                Hero.SetHazardRespawn(Hero.transform.position, Hero.cState.facingRight);
                if (phase == Phase.Entering)
                {
                    // Scene initialization and entry actions may drain silk; top up again once control returns to the player.
#if ARENA_PROBE
                    if (testing && GM.playerData.silk != GM.playerData.CurrentSilkMax)
                        Report($"entry refill #{index} {GM.playerData.silk}->{GM.playerData.CurrentSilkMax}");
#endif
                    FillForTrial();
                    GameCameras.instance.HUDIn();
                }
                // RefreshSilk only updates filled notches; DrawSpool also redraws the spool for the current cap.
                if (SilkSpool.Instance) SilkSpool.Instance.DrawSpool();
                EventRegister.SendEvent(EventRegisterEvents.HealthUpdate);
                if (phase == Phase.Returning)
                {
                    phase = Phase.Outside;
                    RestoreEffects();
                    if (hudVisible) GameCameras.instance.HUDIn();
                    else GameCameras.instance.HUDOut();
                    Hero.damageMode = originalDamage;
                    for (int i = 0; i < Clocks.Length; i++) Clocks[i].SetValue(GM, clocks[i]);
                    GM.lastSceneName = previousRoom;
                    Hero.RegainControl();
                    Logger.LogInfo("Restored | " + result);
                    OpenMenu();
                    revealAt = Time.realtimeSinceStartup;
                    return;
                }
                phase = Phase.Fighting;
                ConfigureEncounter();
            }
            if (result == null)
            {
                SkipIntro();
                // Multi-phase fights cannot judge victory by the first zero-HP event; watch the finale controller state.
                if (duel.Won?.Invoke(GM.playerData) == true || (finale && Finished(duel.Room, finale.ActiveStateName)))
                    End("Victory");
                else if (TogglePressed) End("Aborted");
            }
            if (result != null) AdvanceEnding();
        }

        // Only intercept during trials. Callbacks must still complete or vanilla will wait forever for the save.
        static bool SaveGate(object[] __args)
        {
            if (!Isolated) return true;
            foreach (var a in __args) if (a is Action<bool> done) done(true);
            return false;
        }
        static bool OutsideOnly() => !Isolated;
        static bool TransitionGate(GameManager.SceneLoadInfo info)
        {
            if (!self || self.phase == Phase.Outside || info.EntryGateName == Door) return true;
            self.End("Left Arena");
            return false;
        }

        bool takingDamage;
        static bool Damage(PlayerData __instance, int amount, out bool __state)
        {
            __state = false;
            if (!Fighting || amount <= 0 || __instance != GM.playerData || self.takingDamage) return true;
            if (self.result != null) return false;
            self.hits++;
            // Vanilla recursively deducts red masks when blue health runs out; count each hit only once.
            __state = self.takingDamage = true;
            return true;
        }
        static void DamageDone(PlayerData __instance, bool __state)
        {
            if (!__state) return;
            self.takingDamage = false;
            // Let vanilla handle lifeblood and fractured masks first, then trigger defeat before entering death flow.
            if (__instance.health > 0) return;
            __instance.health = 1;
            self.End("Defeat");
        }
        static bool PreventDeath(ref IEnumerator __result)
        {
            if (!Fighting) return true;
            GM.playerData.health = 1;
            self.End("Defeat");
            __result = Array.Empty<object>().GetEnumerator();
            return false;
        }

        static void InstallGuards(Harmony h)
        {
            void Pre(Type type, string method, string hook)
            {
                var methods = AccessTools.GetDeclaredMethods(type).Where(m => m.Name == method).ToArray();
                if (methods.Length == 0) throw new MissingMethodException(type.Name, method);
                foreach (var m in methods) h.Patch(m, prefix: new HarmonyMethod(typeof(Arena), hook));
            }
            foreach (string n in new[] { "SaveGame", "SaveGameWithAutoSave", "SaveGameData", "CreateRestorePoint" })
                Pre(typeof(GameManager), n, nameof(SaveGate));
            foreach (string n in new[] { "QueueSaveGame", "QueueAutoSave", "DoQueuedSaveGame", "SaveStatusRecords", "SetStatusRecordInt", "ResetStatusRecords" })
                Pre(typeof(GameManager), n, nameof(OutsideOnly));
            foreach (string n in new[] { "QueueAchievement", "QueueAchievementProgress", "AwardAchievementToPlayer", "UpdateAchievementProgress", "AwardQueuedAchievements" })
                Pre(typeof(AchievementHandler), n, nameof(OutsideOnly));
            Pre(typeof(GameManager), "FindTransitionPoint", nameof(ResolveDoor));
            Pre(typeof(InputHandler), "SetCursorVisible", nameof(HallClosed));
            Pre(typeof(HeroController), "CanOpenInventory", nameof(HallClosed));
            Pre(typeof(GameManager), "IncreaseGameTimer", nameof(HallClosed));
            Pre(typeof(BattleScene), "Awake", nameof(BossWave));
            Pre(typeof(BattleScene), "StartBattle", nameof(QueenIntro));
            Pre(typeof(SceneAdditiveLoadConditional), "TryTestLoad", nameof(ChooseGreymoor));
            Pre(typeof(GameManager), "BeginSceneTransition", nameof(TransitionGate));
            h.Patch(AccessTools.Method(typeof(PlayerData), "TakeHealth"),
                prefix: new HarmonyMethod(typeof(Arena), nameof(Damage)),
                postfix: new HarmonyMethod(typeof(Arena), nameof(DamageDone)));
            Pre(typeof(HeroController), "Die", nameof(PreventDeath));
            var die = AccessTools.GetDeclaredMethods(typeof(HealthManager)).Where(m => m.Name == "Die").OrderByDescending(m => m.GetParameters().Length).First();
            h.Patch(die, postfix: new HarmonyMethod(typeof(Arena), nameof(Died)));
            h.Patch(AccessTools.Method(typeof(EnemyDeathEffects), "EmitCorpse"),
                postfix: new HarmonyMethod(typeof(Arena), nameof(DeathActor)));
        }
    }
}
