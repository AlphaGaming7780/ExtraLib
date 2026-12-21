using System;
using Colossal.Logging;
using Game;
using Game.Modding;
using HarmonyLib;
using System.Linq;
using Game.SceneFlow;
using System.IO;
using System.Reflection;
using Game.Prefabs;
using Game.UI.InGame;
using Game.UI.Menu;
using Unity.Entities;
using UnityEngine;
using ExtraLib.Systems;
using ExtraLib.Systems.UI;
using ExtraLib.Helpers;
using ExtraLib.Mono;
using Logger = ExtraLib.Debugger.Logger;
using ExtraLib.Systems.UI.ExtraPanels;


namespace ExtraLib
{
    public class EL : IMod
	{
		
		public static ILog log = LogManager.GetLogger($"{nameof(ExtraLib)}").SetShowsErrorsInUI(false);
#if DEBUG
		internal static Logger Logger = new(log, true);
#else
		internal static Logger Logger = new(log, false);
#endif

		private Harmony harmony;

		internal static string ResourcesIcons { get; private set; }

        public static ExtraLibMonoScript extraLibMonoScript;

        public static PrefabSystem m_PrefabSystem;
        public static EntityManager m_EntityManager;
        public static ToolbarUISystem m_ToolbarUISystem;
        public static NotificationUISystem m_NotificationUISystem;

        public void OnLoad(UpdateSystem updateSystem)
		{
			Logger.Info(nameof(OnLoad));

			if (!GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
			{
				Logger.Fatal("Failed to get the ExecutableAsset. The mod isn't loaded.");
				return;
			}

			Logger.Info($"Current ExtraLib asset at {asset.path}");

			FileInfo fileInfo = new(asset.path);
			Icons.LoadIconsFolder(Icons.IconsResourceKey, fileInfo.Directory.FullName);
			ResourcesIcons = Path.Combine(fileInfo.DirectoryName, "Icons");

			ExtraLocalization.LoadLocalization(Logger, Assembly.GetExecutingAssembly(), false);

			World world = updateSystem.World;
			m_PrefabSystem = world.GetOrCreateSystemManaged<PrefabSystem>();
			m_ToolbarUISystem = world.GetOrCreateSystemManaged<ToolbarUISystem>();
			m_NotificationUISystem = world.GetOrCreateSystemManaged<NotificationUISystem>();
			m_EntityManager = world.EntityManager;

			ModHelper.Setup();

			updateSystem.UpdateAt<AssetMultiCategory>(SystemUpdatePhase.UIUpdate);
            updateSystem.UpdateAt<ExtraPanelsUISystem>(SystemUpdatePhase.UIUpdate);

            ExtraPanelsUISystem extraPanelsUISystem = updateSystem.World.GetOrCreateSystemManaged<ExtraPanelsUISystem>();
            extraPanelsUISystem.AddExtraPanel<FileBrowserPanel>();

#if DEBUG
            extraPanelsUISystem.AddExtraPanel<TestExtraPanel>();
#endif

            EAMSupport.SetupEditEntities();

            //PrefabsHelper.LoadPrefabsInDirectory(Path.Combine(fileInfo.Directory.FullName, "Prefabs"));

            harmony = new($"{nameof(ExtraLib)}.{nameof(EL)}");
            harmony.PatchAll(typeof(EL).Assembly);
			var patchedMethods = harmony.GetPatchedMethods().ToArray();
			Logger.Info($"Plugin ExtraLib made patches! Patched methods: " + patchedMethods.Length);
			foreach (var patchedMethod in patchedMethods)
			{
				Logger.Info($"Patched method: {patchedMethod.Module.Name}:{patchedMethod.Name}");
			}
        }

		public void OnDispose()
		{
			Logger.Info(nameof(OnDispose));
            ModHelper.Dispose();
            harmony.UnpatchAll($"{nameof(ExtraLib)}.{nameof(EL)}");
			Icons.UnLoadAllIconsFolder();
		}

        internal static Stream GetEmbedded(string embeddedPath)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream("ExtraLib.embedded." + embeddedPath);
        }

        // Old API, kept so mods built against it keep working. They forward to ModHelper.

        [Obsolete("Use ModHelper.AddOnEditEntities.")]
        public static void AddOnEditEnities(MainSystem.OnEditEnities onEditEnities, EntityQueryDesc entityQueryDesc)
        {
            AddOnEditEnities(new MainSystem.EntityRequester(onEditEnities, entityQueryDesc));
        }

        [Obsolete("Use ModHelper.AddOnEditEntities.")]
        public static void AddOnEditEnities(MainSystem.EntityRequester entityRequester)
        {
            MainSystem.OnEditEnities callback = entityRequester.onEditEnities;
            if (callback == null) return;
            ModHelper.AddOnEditEntities(callback.Invoke, entityRequester.entityQueryDesc, callback.Method.DeclaringType?.ToString());
        }

        [Obsolete("Use ModHelper.AddOnMainMenu.")]
        public static void AddOnMainMenu(MainSystem.OnMainMenu OnMainMenu)
        {
            if (OnMainMenu != null) ModHelper.AddOnMainMenu(OnMainMenu.Invoke);
        }

        [Obsolete("Use ModHelper.AddOnInitialize.")]
        public static void AddOnInitialize(MainSystem.OnInitialize OnInitialize)
        {
            if (OnInitialize != null) ModHelper.AddOnInitialize(OnInitialize.Invoke);
        }

    }
}