using ExtraLib.Helpers;
using Game.SceneFlow;
using HarmonyLib;
using System.Reflection;
using System.Threading.Tasks;

namespace ExtraLib.Patches
{
    /// <summary>
    /// The game waits for its mods here, behind the loading screen and before it reads a save.
    /// Makes it also wait for what mods registered with <see cref="ModHelper.AddWaitBeforeResume"/>.
    /// </summary>
    [HarmonyPatch]
    internal static class WaitBeforeResumePatch
    {
        private static MethodBase Method => AccessTools.Method(typeof(GameManager), "WaitForModsLoaded");

        // Private game method: if an update removes it, only the wait is lost, not the other patches.
        private static bool Prepare()
        {
            if (Method != null) return true;
            EL.Logger.Warn("GameManager.WaitForModsLoaded was not found, a save resumed from the launcher will not wait for the mods.");
            return false;
        }

        private static MethodBase TargetMethod() => Method;

        private static void Postfix(ref Task __result)
        {
            __result = ModHelper.WaitBeforeResume(__result);
        }
    }
}
