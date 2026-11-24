using ExtraLib.ClassExtension;
using ExtraLib.Helpers;
using ExtraLib.Prefabs;
using Game.Prefabs;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Entities;

namespace ExtraLib
{
    internal static class EAMSupport
    {
        internal static void SetupEditEntities()
        {
            EntityQueryDesc entityQueryDesc = new()
            {
                All = new[] { ComponentType.ReadOnly<EditorAssetCategoryOverrideData>() }
            };

            EL.AddOnEditEnities(new(OnEditEntities, entityQueryDesc));
        }

        // "EAM/Parent/.../Category:priority"  -> the category replaces the asset's main category (default).
        // "EAM+/Parent/.../Category:priority" -> the asset is added to the category and keeps its current ones.
        private const string ReplacePrefix = "EAM";
        private const string AddPrefix = "EAM+";

        private static void OnEditEntities(NativeArray<Entity> entities)
        {
            if (entities.Length == 0)
                return;

            foreach (Entity entity in entities)
            {
                if (!EL.m_PrefabSystem.TryGetPrefab(entity, out PrefabBase prefab))
                    continue;

                EditorAssetCategoryOverride eaco = prefab.GetComponent<EditorAssetCategoryOverride>();
                if (eaco == null || eaco.m_IncludeCategories == null)
                    continue;

                // Only the first "EAM/" entry is used (an asset has one main category);
                // every "EAM+/" entry is used.
                bool replaced = false;

                foreach (string s in eaco.m_IncludeCategories)
                {
                    if (!TryParse(s, out UIAssetPlacementMode mode, out string[] cats, out int priorityValue))
                        continue;

                    if (mode == UIAssetPlacementMode.Replace)
                    {
                        if (replaced)
                            continue;
                        replaced = true;
                    }

                    UIAssetParentCategoryPrefab assetCat = PrefabsHelper.GetOrCreateUIAssetParentCategoryPrefab(cats[1]);

                    for (int i = 2; i < cats.Length - 1; i++)
                    {
                        assetCat = PrefabsHelper.GetOrCreateUIAssetParentCategoryPrefab(cats[i], assetCat);
                    }

                    string catName = cats[cats.Length - 1];

                    var prefabUI = prefab.GetComponent<UIObject>();
                    if (prefabUI == null)
                    {
                        prefabUI = prefab.AddComponent<UIObject>();
                        prefabUI.active = true;
                        prefabUI.m_IsDebugObject = false;
                        prefabUI.m_Icon = Icons.GetIcon(prefab);
                        prefabUI.m_Priority = priorityValue;
                    }
                    else if (mode == UIAssetPlacementMode.Replace)
                    {
                        prefabUI.m_Priority = priorityValue;
                    }

                    UIGroupPrefab uIGroupe = PrefabsHelper.GetOrCreateUIAssetChildCategoryPrefab(
                        assetCat,
                        $"{catName} {assetCat.name}"
                    );

                    UIAssetPlacement.PlaceAssetInCategory(entity, uIGroupe, priorityValue, mode);
                }
            }
        }

        /// <summary>
        /// Parses an EAM include category. Returns false if the string is not an EAM entry.
        /// cats[0] is the prefix, cats[1..] the category path; the priority is removed from the last name.
        /// </summary>
        private static bool TryParse(string s, out UIAssetPlacementMode mode, out string[] cats, out int priorityValue)
        {
            mode = UIAssetPlacementMode.Replace;
            cats = null;
            priorityValue = int.MaxValue;

            if (string.IsNullOrEmpty(s) || !s.StartsWith(ReplacePrefix))
                return false;

            // Allow an optional trailing slash right before the priority separator,
            // e.g. "EAM/Surfaces/Ground/:2558" is treated the same as "EAM/Surfaces/Ground:2558".
            string normalized = s.Replace("/:", ":").Replace("\\:", ":");

            cats = normalized.Split('/', '\\');
            if (cats.Length < 3)
                return false;

            if (cats[0] == AddPrefix)
                mode = UIAssetPlacementMode.Add;
            else if (cats[0] != ReplacePrefix)
                return false;

            string[] last = cats[cats.Length - 1].Split(':');
            cats[cats.Length - 1] = last[0];

            if (last.Length > 1 && !string.IsNullOrEmpty(last[1]))
            {
                if (!int.TryParse(last[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out priorityValue))
                    priorityValue = int.MaxValue;
            }

            return true;
        }
    }
}
