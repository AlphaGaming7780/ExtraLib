using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Colossal.Core;
using Colossal.IO.AssetDatabase;
using Colossal.PSI.Common;
using Colossal.Serialization.Entities;
using ExtraLib.ClassExtension;
using Game;
using Game.Common;
using Game.Prefabs;
using Game.SceneFlow;
using Game.UI.Menu;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace ExtraLib.Helpers
{
    /// <summary>
    /// Mod lifecycle callbacks. Mods can be enabled at runtime (the game then calls
    /// ModManager.Initialize(reinitialize: true), which runs the new mods' OnLoad): a callback registered after
    /// the moment it waits for is still called, on a later frame, instead of being ignored until a restart.
    /// Disabling a loaded code mod needs a restart (the game never calls OnDispose before quitting), so the
    /// Remove methods are only needed by a mod that wants to stop listening by itself.
    /// Every callback runs on the main thread, in its own try/catch.
    /// </summary>
    public static class ModHelper
    {
        public delegate void EditEntitiesCallback(NativeArray<Entity> entities);

        private class EditEntitiesRequest
        {
            public EditEntitiesCallback callback;
            public EntityQueryDesc queryDesc;
            public string name;

            // Entities already given to the callback: a later pass only gives it the new ones.
            // Entity equality includes its version, so a destroyed prefab's reused index counts as new.
            public readonly HashSet<Entity> processed = new();
        }

        private class ResumeWait
        {
            public Func<bool> isFinished;
            public string name;
        }

        private static readonly List<ResumeWait> s_ResumeWaits = new();

        // A wait that never ends must not lock the loading screen: without a new prefab for this long, it is dropped.
        private const float kMaxSecondsWithoutNewPrefab = 120f;

        // Same as the game after it adds prefabs: lets the prefab systems initialize the last ones.
        private const int kFramesAfterResumeWaits = 4;

        // The main menu, a save or a map finished loading: from then on, the player chooses what to load.
        private static bool s_FirstLoadingDone;

        private static readonly List<Action> s_OnInitialize = new();
        private static readonly List<Action> s_OnMainMenu = new();
        private static readonly List<Action> s_OnActivePlaysetChanged = new();

        // Every registered request, kept to run them again on the prefabs added by a playset change.
        private static readonly List<EditEntitiesRequest> s_EditEntitiesRequests = new();

        // Requests waiting for the next pass. Drained by EditEntities.
        private static readonly List<EditEntitiesRequest> s_PendingEditEntities = new();

        // A pass started after a playset change waits for the added prefabs to be initialized (no Created tag left),
        // as their components are only filled then. Capped in case the tag stays on a prefab.
        private const int kMaxFramesWaitingForPrefabs = 300;
        private static EntityQuery s_CreatedPrefabsQuery;
        private static bool s_HasCreatedPrefabsQuery;

        private static bool s_SetUp;
        private static bool s_Initialized;
        private static bool s_IsEditingEntities;
        private static bool s_EditEntitiesScheduled;
        private static bool s_ScheduledWaitForPrefabs;

        // True once the main menu callbacks ran for the current main menu. Reset on every game preload.
        private static bool s_MainMenuInvoked;

        private static ParadoxModsDataSource s_ModsDataSource;

        /// <summary>
        /// True once the game finished booting (mods and prefabs loaded) and the first pass of callbacks started.
        /// </summary>
        public static bool IsInitialized => s_Initialized;

        #region Registration

        /// <summary>
        /// Called once, when the game finished booting: every mod and prefab is loaded, but neither the main menu
        /// nor a save is. So it is also called when the launcher's "Resume" loads a save without the main menu.
        /// Registered after that (mod enabled at runtime), it is called on the next frame where the main menu is ready.
        /// </summary>
        public static void AddOnInitialize(Action callback)
        {
            if (callback == null) return;
            s_OnInitialize.Add(callback);

            if (s_Initialized) RunWhenReady(() =>
            {
                if (s_OnInitialize.Contains(callback)) InvokeSafe(callback);
            });
        }

        public static bool RemoveOnInitialize(Action callback) => s_OnInitialize.Remove(callback);

        /// <summary>
        /// Called each time the main menu is reached.
        /// Registered while already in the main menu (mod enabled at runtime), it is also called right away, on a later frame.
        /// </summary>
        public static void AddOnMainMenu(Action callback)
        {
            if (callback == null) return;
            s_OnMainMenu.Add(callback);

            if (s_Initialized && s_MainMenuInvoked) RunWhenReady(() =>
            {
                if (s_MainMenuInvoked && s_OnMainMenu.Contains(callback)) InvokeSafe(callback);
            });
        }

        public static bool RemoveOnMainMenu(Action callback) => s_OnMainMenu.Remove(callback);

        /// <summary>
        /// Called with the entities matching <paramref name="queryDesc"/>, when the game finished booting (prefabs loaded),
        /// before the main menu or a save is loaded.
        /// Called again after each playset change that added matching prefabs (asset mod enabled at runtime), with only
        /// the entities it never got: each entity is given once. Not called when there is no new entity.
        /// Registered after the first pass (mod enabled at runtime), a new pass runs for it alone.
        /// </summary>
        public static void AddOnEditEntities(EditEntitiesCallback callback, EntityQueryDesc queryDesc)
        {
            AddOnEditEntities(callback, queryDesc, callback?.Method.DeclaringType?.ToString());
        }

        internal static void AddOnEditEntities(EditEntitiesCallback callback, EntityQueryDesc queryDesc, string name)
        {
            if (callback == null || queryDesc == null) return;

            EditEntitiesRequest request = new() { callback = callback, queryDesc = queryDesc, name = name };
            s_EditEntitiesRequests.Add(request);
            s_PendingEditEntities.Add(request);

            SubscribeToModsDataSource();

            // Before the first pass, it picks it up.
            if (s_Initialized) ScheduleEditEntities(waitForPrefabs: false);
        }

        /// <summary>
        /// The callback is no longer called, by the pending pass nor after playset changes.
        /// </summary>
        public static bool RemoveOnEditEntities(EditEntitiesCallback callback)
        {
            s_PendingEditEntities.RemoveAll(r => r.callback == callback);
            return s_EditEntitiesRequests.RemoveAll(r => r.callback == callback) > 0;
        }

        /// <summary>
        /// Called after the active playset or a mod's status changed (a mod enabled or disabled, a playset switch),
        /// after the OnLoad of code mods enabled by this change. Also called for changes that need no restart
        /// (assets only), so the callback must be safe to run several times.
        /// </summary>
        public static void AddOnActivePlaysetChanged(Action callback)
        {
            if (callback == null) return;
            s_OnActivePlaysetChanged.Add(callback);
            SubscribeToModsDataSource();
        }

        public static bool RemoveOnActivePlaysetChanged(Action callback) => s_OnActivePlaysetChanged.Remove(callback);

        /// <summary>
        /// When the launcher's "Resume" loads the last save without the main menu, the save waits, behind the loading
        /// screen, until <paramref name="isFinished"/> returns true. For work started in <see cref="AddOnInitialize"/>
        /// that lasts several frames and adds prefabs a save can use. To register in OnLoad.
        /// Nothing loaded from the main menu, or after that first save, waits.
        /// <paramref name="isFinished"/> is called every frame on the main thread, so it must be fast. If it throws, or
        /// if no prefab is added for 2 minutes, the save loads anyway.
        /// </summary>
        /// <param name="name">Shown in the log.</param>
        public static void AddWaitBeforeResume(Func<bool> isFinished, string name = null)
        {
            if (isFinished == null) return;
            s_ResumeWaits.Add(new ResumeWait { isFinished = isFinished, name = name ?? isFinished.Method.DeclaringType?.ToString() });
        }

        public static bool RemoveWaitBeforeResume(Func<bool> isFinished) => s_ResumeWaits.RemoveAll(w => w.isFinished == isFinished) > 0;

        #endregion

        #region Setup

        internal static void Setup()
        {
            if (s_SetUp) return;
            s_SetUp = true;

            GameManager.instance.onWorldReady += OnWorldReady;
            GameManager.instance.onGamePreload += OnGamePreload;
            GameManager.instance.onGameLoadingComplete += OnGameLoadingComplete;

            // ExtraLib enabled at runtime: onWorldReady was already raised, wait for the main menu instead.
            MainThreadDispatcher.RegisterUpdater(TryInitialize);
        }

        internal static void Dispose()
        {
            if (!s_SetUp) return;
            s_SetUp = false;

            if (GameManager.instance != null)
            {
                GameManager.instance.onWorldReady -= OnWorldReady;
                GameManager.instance.onGamePreload -= OnGamePreload;
                GameManager.instance.onGameLoadingComplete -= OnGameLoadingComplete;
            }

            if (s_ModsDataSource != null)
            {
                s_ModsDataSource.onAfterActivePlaysetOrModStatusChanged -= OnModsDataSourceChanged;
                s_ModsDataSource = null;
            }
        }

        private static void SubscribeToModsDataSource()
        {
            if (s_ModsDataSource != null) return;

            try
            {
                if (AssetDatabase<ParadoxMods>.instance?.dataSource is not ParadoxModsDataSource dataSource)
                {
                    EL.Logger.Warn($"{nameof(ModHelper)}: the Paradox Mods data source was not found, playset change callbacks will not be called.");
                    return;
                }

                dataSource.onAfterActivePlaysetOrModStatusChanged += OnModsDataSourceChanged;
                s_ModsDataSource = dataSource;
            }
            catch (Exception e)
            {
                EL.Logger.Error(e);
            }
        }

        #endregion

        #region Game events

        /// <summary>
        /// Mods are loaded and the main menu is up and idle.
        /// </summary>
        private static bool IsReady()
        {
            GameManager gameManager = GameManager.instance;
            return gameManager != null &&
                gameManager.modManager != null &&
                gameManager.modManager.isInitialized &&
                gameManager.gameMode == GameMode.MainMenu &&
                gameManager.state != GameManager.State.Loading &&
                gameManager.state != GameManager.State.Booting;
        }

        private static bool TryInitialize()
        {
            if (s_Initialized) return true;
            if (!IsReady()) return false;

            Initialize();

            // The main menu loading completed before ExtraLib was loaded.
            InvokeMainMenu();
            return true;
        }

        /// <summary>
        /// Raised once by the game at the end of the boot: mods and prefabs are loaded and initialized, and the game
        /// has not chosen yet between the main menu and a save (launcher "Resume", -startGame, -startEditor).
        /// </summary>
        private static void OnWorldReady() => Initialize();

        private static void Initialize()
        {
            if (s_Initialized) return;

            // Set first: whatever a callback throws, this must not run again.
            s_Initialized = true;

            // Not spread over frames: a save can start loading right after, and must see the edited prefabs.
            RunEditEntitiesNow();

            InvokeAll(s_OnInitialize);

            // Requests added by the callbacks above.
            RunEditEntitiesNow();

            EL.Logger.Info("ExtraLib Initialized.");
        }

        private static void OnGamePreload(Purpose purpose, GameMode mode)
        {
            s_MainMenuInvoked = false;

            // Mods loaded after onWorldReady (the game defers them when Paradox Mods is slow to answer) while a save
            // was already waiting for them: last chance before the save is read.
            if (mode != GameMode.MainMenu) Initialize();
        }

        private static void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            s_FirstLoadingDone = true;
            if (mode == GameMode.MainMenu) InvokeMainMenu();
        }

        private static void InvokeMainMenu()
        {
            if (s_MainMenuInvoked) return;
            s_MainMenuInvoked = true;
            InvokeAll(s_OnMainMenu);
        }

        private static void OnModsDataSourceChanged()
        {
            MainThreadDispatcher.RunOnMainThread(() =>
            {
                InvokeAll(s_OnActivePlaysetChanged);

                // Before the first pass, it sees every prefab anyway.
                if (!s_Initialized || s_EditEntitiesRequests.Count == 0) return;

                foreach (EditEntitiesRequest request in s_EditEntitiesRequests)
                {
                    if (!s_PendingEditEntities.Contains(request)) s_PendingEditEntities.Add(request);
                }
                ScheduleEditEntities(waitForPrefabs: true);
            });
        }

        #endregion

        #region Resume

        /// <summary>
        /// Called with the game's own wait for its mods. Returns it as is when nothing more has to be waited for.
        /// </summary>
        internal static Task WaitBeforeResume(Task waitForMods)
        {
            if (s_FirstLoadingDone || s_ResumeWaits.Count == 0 || !GameManager.instance.configuration.continuelastsave)
                return waitForMods;

            return WaitForModsThenResumeWaits(waitForMods);
        }

        private static async Task WaitForModsThenResumeWaits(Task waitForMods)
        {
            await waitForMods;

            try { await RunResumeWaits(); }
            catch (Exception e) { EL.Logger.Error(e); }
        }

        private static Task RunResumeWaits()
        {
            TaskCompletionSource<bool> tcs = new();

            List<ResumeWait> waits = null;
            bool waited = false;
            int framesLeft = kFramesAfterResumeWaits;
            int prefabCount = -1;
            float startTime = 0f;
            float lastProgressTime = 0f;
            EntityQuery prefabQuery = default;

            MainThreadDispatcher.RegisterUpdater(() =>
            {
                try
                {
                    if (waits == null)
                    {
                        waits = new List<ResumeWait>(s_ResumeWaits);
                        startTime = lastProgressTime = Time.realtimeSinceStartup;
                        prefabQuery = EL.m_EntityManager.CreateEntityQuery(ComponentType.ReadOnly<PrefabData>());
                    }

                    waits.RemoveAll(IsFinished);

                    if (waits.Count > 0)
                    {
                        if (!waited)
                        {
                            waited = true;
                            EL.Logger.Info($"Resuming the last save, it waits for: {JoinNames(waits)}.");
                        }

                        int count = prefabQuery.CalculateEntityCount();
                        if (count != prefabCount)
                        {
                            prefabCount = count;
                            lastProgressTime = Time.realtimeSinceStartup;
                        }

                        if (Time.realtimeSinceStartup - lastProgressTime < kMaxSecondsWithoutNewPrefab) return false;

                        EL.Logger.Warn($"No prefab was added for {kMaxSecondsWithoutNewPrefab}s, the save loads without waiting for: {JoinNames(waits)}.");
                    }
                    else if (waited && framesLeft-- > 0) return false;

                    if (waited) EL.Logger.Info($"The resumed save waited {Time.realtimeSinceStartup - startTime:F2}s.");
                    prefabQuery.Dispose();
                    tcs.TrySetResult(true);
                }
                catch (Exception e)
                {
                    tcs.TrySetException(e);
                }
                return true;
            });

            return tcs.Task;
        }

        private static bool IsFinished(ResumeWait wait)
        {
            try { return wait.isFinished(); }
            catch (Exception e)
            {
                EL.Logger.Error(e);
                return true;
            }
        }

        private static string JoinNames(List<ResumeWait> waits) => string.Join(", ", waits.Select(w => w.name));

        #endregion

        #region Edit entities

        private static void ScheduleEditEntities(bool waitForPrefabs)
        {
            // Already scheduled: it waits for prefabs too if one of the calls asked for it.
            s_ScheduledWaitForPrefabs |= waitForPrefabs;
            if (s_EditEntitiesScheduled) return;
            s_EditEntitiesScheduled = true;

            int framesWaited = 0;
            MainThreadDispatcher.RegisterUpdater(() =>
            {
                if (!IsReady()) return false;

                if (s_ScheduledWaitForPrefabs && HasPrefabsBeingCreated() && ++framesWaited < kMaxFramesWaitingForPrefabs)
                    return false;

                s_EditEntitiesScheduled = false;
                s_ScheduledWaitForPrefabs = false;
                try { StartEditEntities(); }
                catch (Exception e) { EL.Logger.Error(e); }
                return true;
            });
        }

        private static bool HasPrefabsBeingCreated()
        {
            try
            {
                if (!s_HasCreatedPrefabsQuery)
                {
                    s_CreatedPrefabsQuery = EL.m_EntityManager.CreateEntityQuery(
                        ComponentType.ReadOnly<PrefabData>(),
                        ComponentType.ReadOnly<Created>());
                    s_HasCreatedPrefabsQuery = true;
                }
                return !s_CreatedPrefabsQuery.IsEmptyIgnoreFilter;
            }
            catch (Exception e)
            {
                EL.Logger.Error(e);
                return false;
            }
        }

        private static void StartEditEntities()
        {
            // A running pass drains the list, including requests added meanwhile.
            if (s_IsEditingEntities || s_PendingEditEntities.Count == 0) return;
            s_IsEditingEntities = true;
            GameManager.instance.StartCoroutine(EditEntities());
        }

        private static void RunEditEntitiesNow()
        {
            if (s_IsEditingEntities || s_PendingEditEntities.Count == 0) return;
            s_IsEditingEntities = true;

            try
            {
                IEnumerator pass = EditEntities();
                while (pass.MoveNext()) { }
            }
            catch (Exception e) { EL.Logger.Error(e); }
        }

        private static IEnumerator EditEntities()
        {
            int curentIndex = 0;

            // Shown only once a callback has new entities: a playset change that added nothing matching shows nothing.
            NotificationUISystem.NotificationInfo notificationInfo = default;
            bool hasNotification = false;

            try
            {
                // Take from the front instead of foreach: requests added during the yields are handled in this pass.
                while (s_PendingEditEntities.Count > 0)
                {
                    EditEntitiesRequest request = s_PendingEditEntities[0];
                    s_PendingEditEntities.RemoveAt(0);
                    bool invoked = false;

                    try
                    {
                        EntityQuery entityQuery = EL.m_EntityManager.CreateEntityQuery(request.queryDesc);
                        NativeArray<Entity> allEntities = entityQuery.ToEntityArray(Allocator.Temp);
                        entityQuery.Dispose();

                        NativeList<Entity> newEntities = new(allEntities.Length, Allocator.Temp);
                        foreach (Entity entity in allEntities)
                        {
                            if (request.processed.Add(entity)) newEntities.Add(entity);
                        }
                        allEntities.Dispose();

                        try
                        {
                            if (newEntities.Length > 0)
                            {
                                if (!hasNotification)
                                {
                                    notificationInfo = EL.m_NotificationUISystem.AddOrUpdateNotification(
                                        $"{nameof(EL)}.{nameof(ModHelper)}.{nameof(EditEntities)}",
                                        title: "ExtraLib, Editing Entities",
                                        progressState: ProgressState.Indeterminate,
                                        progress: 0,
                                        thumbnail: $"{Icons.COUIBaseLocation}/Icons/Icon.svg"
                                    );
                                    hasNotification = true;
                                }

                                notificationInfo.progressState = ProgressState.Progressing;
                                notificationInfo.progress = (int)(curentIndex / (float)(curentIndex + s_PendingEditEntities.Count + 1) * 100);
                                notificationInfo.text = request.name;
                                EL.m_NotificationUISystem.AddOrUpdateNotification(ref notificationInfo);

                                invoked = true;
                                request.callback.Invoke(newEntities.AsArray());
                            }
                        }
                        finally { newEntities.Dispose(); }
                    }
                    catch (Exception e) { EL.Logger.Error(e); }

                    curentIndex++;
                    // One callback per frame, except in RunEditEntitiesNow. Requests with nothing new cost no frame.
                    if (invoked) yield return null;
                }
            }
            finally
            {
                s_IsEditingEntities = false;
            }

            if (!hasNotification) yield break;

            EL.m_NotificationUISystem.RemoveNotification(
                identifier: notificationInfo.id,
                delay: 5f,
                text: "Complete",
                progressState: ProgressState.Complete,
                progress: 100
            );
        }

        #endregion

        #region Utils

        /// <summary>
        /// Runs the action on a later frame, once <see cref="IsReady"/> is true. Registered from a mod's OnLoad,
        /// it runs after every mod of the same ModManager pass is loaded.
        /// </summary>
        private static void RunWhenReady(Action action)
        {
            MainThreadDispatcher.RegisterUpdater(() =>
            {
                if (!IsReady()) return false;
                InvokeSafe(action);
                return true;
            });
        }

        private static void InvokeAll(List<Action> callbacks)
        {
            // Copy: a callback can add or remove callbacks.
            foreach (Action callback in callbacks.ToArray())
                InvokeSafe(callback);
        }

        private static void InvokeSafe(Action callback)
        {
            try { callback(); }
            catch (Exception e) { EL.Logger.Error(e); }
        }

        #endregion
    }
}
