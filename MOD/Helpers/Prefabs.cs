using System;
using Colossal.IO.AssetDatabase;
using System.IO;
using ExtraLib.Prefabs;
using ExtraLib.Systems.UI;
using Game.Prefabs;
using UnityEngine;

namespace ExtraLib.Helpers
{
    public static class PrefabsHelper
    {
        internal const string CatTabName = "ExtraAssetsMenu";
        public static void LoadPrefabsInDirectory(string directoryPath, bool recursive = true)
        {
            if (!Directory.Exists(directoryPath)) return;

            LoadPrefabInDirectory(directoryPath);

            if (recursive) foreach (string dir in Directory.EnumerateDirectories(directoryPath))
                {
                    LoadPrefabsInDirectory(dir);
                }
        }

        public static void LoadPrefabInDirectory(string directoryPath)
        {
            if (!Directory.Exists(directoryPath)) return;

            foreach (string s in DefaultAssetFactory.instance.GetSupportedExtensions())
            {
                foreach (string file in Directory.GetFiles(directoryPath, $"*{s}"))
                {
                    AssetDataPath assetDataPath = AssetDataPath.Create(Path.GetDirectoryName(file), Path.GetFileName(file), EscapeStrategy.None);
                    try
                    {
                        IAssetData assetData = AssetDatabase.user.AddAsset(assetDataPath);
                        if (assetData is PrefabAsset prefabAsset)
                        {
                            PrefabBase prefabBase = prefabAsset.Load<PrefabBase>();
                            EL.m_PrefabSystem.AddPrefab(prefabBase);
                        }
                    }
                    catch (Exception e)
                    {
                        EL.Logger.Warn(e);
                    }
                }
            }
        }

        public static UIAssetCategoryPrefab GetUIAssetCategoryPrefab(string cat)
        {

            if (!EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetCategoryPrefab), cat), out var p1)
                || p1 is not UIAssetCategoryPrefab Category)
            {
                EL.Logger.Error($"Failed to get the UIAssetCategoryPrefab with this name : {cat}");
                return null;
            }

            WarnIfMerged(Category);
            return Category;

        }

        public static UIAssetCategoryPrefab GetOrCreateUIAssetCategoryPrefab(UIAssetMenuPrefab menuPrefab, string catName, Func<PrefabBase, string> getIcons, string behindcat = null)
        {
            return GetOrCreateUIAssetCategoryPrefabCore(menuPrefab, catName, null, getIcons, behindcat);
        }

        public static UIAssetCategoryPrefab GetOrCreateUIAssetCategoryPrefab(string menuName, string catName, Func<PrefabBase, string> getIcons, string behindcat = null)
        {
            return GetOrCreateUIAssetCategoryPrefab(GetUIAssetMenuPrefab(menuName), catName, getIcons, behindcat);
        }

        public static UIAssetCategoryPrefab GetOrCreateUIAssetCategoryPrefab(string menuName, string catName, string iconPath, string behindcat = null)
        {
            return GetOrCreateUIAssetCategoryPrefab(GetUIAssetMenuPrefab(menuName), catName, iconPath, behindcat);
        }

        public static UIAssetCategoryPrefab GetOrCreateUIAssetCategoryPrefab(UIAssetMenuPrefab menuPrefab, string catName, string iconPath, string behindcat = null)
        {
            return GetOrCreateUIAssetCategoryPrefabCore(menuPrefab, catName, iconPath, null, behindcat);
        }

        private static UIAssetCategoryPrefab GetOrCreateUIAssetCategoryPrefabCore(UIAssetMenuPrefab menuPrefab, string catName, string iconPath, Func<PrefabBase, string> getIcons, string behindcat)
        {
            // An existing category is returned as is: its icon and position are not changed.
            if (EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetCategoryPrefab), catName), out var p1)
                && p1 is UIAssetCategoryPrefab newCategory)
            {
                WarnIfMerged(newCategory);
                return newCategory;
            }

            if (menuPrefab == null)
            {
                EL.Logger.Error($"Can't create the UIAssetCategoryPrefab {catName}: its menu is null.");
                return null;
            }

            UIAssetCategoryPrefab behindCategory = null;

            if (behindcat != null)
            {
                if (!EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetCategoryPrefab), behindcat), out var p3)
                    || p3 is not UIAssetCategoryPrefab behindCategory2)
                {
                    EL.Logger.Error($"Failed to get the UIAssetCategoryPrefab with this name : {behindcat}");
                    return null;
                }

                // A merged category is hidden: place the new one behind the category it is merged into.
                behindCategory = UIAssetCategoryMerge.Resolve(behindCategory2) as UIAssetCategoryPrefab ?? behindCategory2;
            }

            newCategory = ScriptableObject.CreateInstance<UIAssetCategoryPrefab>();
            newCategory.name = catName;
            newCategory.m_Menu = menuPrefab;
            var newCategoryUI = newCategory.AddComponent<UIObject>();
            newCategoryUI.m_Icon = getIcons != null ? getIcons(newCategory) : iconPath;
            if (behindCategory != null) newCategoryUI.m_Priority = GetPriorityBehind(behindCategory);
            newCategoryUI.active = true;
            newCategoryUI.m_IsDebugObject = false;

            EL.m_PrefabSystem.AddPrefab(newCategory);

            return newCategory;
        }

        /// <summary>
        /// Since 1.6.5f1 a vanilla category can be merged into another one (UIAssetCategoryMerge):
        /// it is not shown in its menu and its assets show in the other category.
        /// </summary>
        private static void WarnIfMerged(UIAssetCategoryPrefab category)
        {
            UIGroupPrefab resolved = UIAssetCategoryMerge.Resolve(category);
            if (resolved != null && resolved != category)
                EL.Logger.Warn($"The UIAssetCategoryPrefab {category.name} is merged into {resolved.name}: it is not shown in the toolbar, its assets show in {resolved.name}.");
        }

        private static int GetPriorityBehind(PrefabBase behind)
        {
            UIObject behindUI = behind.GetComponent<UIObject>();
            return behindUI != null ? behindUI.m_Priority + 1 : 0;
        }

        public static UIAssetChildCategoryPrefab GetUIAssetChildCategoryPrefab(string cat)
        {

            if (!EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetChildCategoryPrefab), cat), out var p1)
                || p1 is not UIAssetChildCategoryPrefab Category)
            {
                EL.Logger.Error($"Failed to get the UIAssetChildCategoryPrefab with this name : {cat}");
                return null;
            }

            return Category;

        }

        public static UIAssetChildCategoryPrefab GetOrCreateUIAssetChildCategoryPrefab(string parentCategoryName, string catName, string iconPath = null, string behindcat = null)
        {
            return GetOrCreateUIAssetChildCategoryPrefab(GetOrCreateUIAssetParentCategoryPrefab(parentCategoryName), catName, iconPath, behindcat);
        }

        public static UIAssetChildCategoryPrefab GetOrCreateUIAssetChildCategoryPrefab(UIAssetParentCategoryPrefab parentCategory, string catName, string iconPath = null, string behindcat = null)
        {

            if (EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetChildCategoryPrefab), catName), out var p1)
                && p1 is UIAssetChildCategoryPrefab newCategory)
            {
                return newCategory;
            }

            UIAssetChildCategoryPrefab behindCategory = null;

            if (behindcat != null)
            {
                if (!EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetChildCategoryPrefab), behindcat), out var p3)
                    || p3 is not UIAssetChildCategoryPrefab behindCategory2)
                {
                    EL.Logger.Error($"Failed to get the UIAssetChildCategoryPrefab with this name : {behindcat}");
                    return null;
                }
                else
                {
                    behindCategory = behindCategory2;
                }
            }

            newCategory = ScriptableObject.CreateInstance<UIAssetChildCategoryPrefab>();
            newCategory.name = catName;
            newCategory.parentCategory = parentCategory;
            var newCategoryUI = newCategory.AddComponent<UIObject>();
            newCategoryUI.m_Icon = iconPath ?? Icons.GetIcon(newCategory);
            if (behindCategory != null) newCategoryUI.m_Priority = GetPriorityBehind(behindCategory);
            newCategoryUI.active = true;
            newCategoryUI.m_IsDebugObject = false;

            EL.m_PrefabSystem.AddPrefab(newCategory);

            return newCategory;
        }

        public static UIAssetParentCategoryPrefab GetOrCreateUIAssetParentCategoryPrefab(string parentCategoryName, string iconPath = null)
        {
            if (EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetParentCategoryPrefab), parentCategoryName), out var p1)
                && p1 is UIAssetParentCategoryPrefab parentCategory)
            {
                return parentCategory;
            }

            return GetOrCreateUIAssetParentCategoryPrefab(parentCategoryName, GetOrCreateNewUIAssetMenuPrefab(CatTabName, Icons.GetIcon), iconPath);
        }

        public static UIAssetParentCategoryPrefab GetOrCreateUIAssetParentCategoryPrefab(string parentCategoryName, UIAssetMenuPrefab parentMenuOrCat, string iconPath = null)
        {
            if (EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetParentCategoryPrefab), parentCategoryName), out var p1)
                && p1 is UIAssetParentCategoryPrefab parentCategory)
            {
                return parentCategory;
            }

            parentCategory = ScriptableObject.CreateInstance<UIAssetParentCategoryPrefab>();
            parentCategory.name = parentCategoryName;
            parentCategory.parentCategoryOrMenu = parentMenuOrCat;
            var parentCategoryUI = parentCategory.AddComponent<UIObject>();
            parentCategoryUI.m_Icon = iconPath ?? Icons.GetIcon(parentCategory);
            parentCategoryUI.active = true;
            parentCategoryUI.m_IsDebugObject = false;

            EL.m_PrefabSystem.AddPrefab(parentCategory);

            return parentCategory;
        }

        public static UIAssetMenuPrefab GetUIAssetMenuPrefab(string menuName)
        {
            if (!EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetMenuPrefab), menuName), out var p1)
                || p1 is not UIAssetMenuPrefab menuPrefab)
            {
                EL.Logger.Error($"Failed to get the UIAssetMenuPrefab with this name : {menuName}");
                return null;
            }

            return menuPrefab;
        }

        /// <summary>
        /// Create a new menu in the ToolBar.
        /// </summary>
        /// <param name="menuName">The name of the menu</param>
        /// <param name="getIcons">the function called that return the icon path.</param>
        /// <param name="toolBarGroup">The Tool bar group, can be : `Services Toolbar Group`, `Zones Toolbar Group` and `Tools Toolbar Group` or your custom tool bar group.</param>
        /// <param name="offset">The position of the menu in is group.</param>
        public static void CreateUIAssetMenuPrefab(string menuName, Func<PrefabBase, string> getIcons, string toolBarGroup = "Services Toolbar Group", int offset = 999)
        {
            GetOrCreateNewUIAssetMenuPrefab(menuName, getIcons, toolBarGroup, offset);
        }


        /// <summary>
        /// Get or Create a menu in the ToolBar.
        /// </summary>
        /// <param name="menuName">The name of the menu</param>
        /// <param name="getIcons">the function called that return the icon path.</param>
        /// <param name="toolBarGroup">The Tool bar group, can be : `Services Toolbar Group`, `Zones Toolbar Group` and `Tools Toolbar Group` or your custom tool bar group.</param>
        /// <param name="offset">The position of the menu in is group.</param>
        public static UIAssetMenuPrefab GetOrCreateNewUIAssetMenuPrefab(string menuName, Func<PrefabBase, string> getIcons = null, string toolBarGroup = "Services Toolbar Group", int offset = 999)
        {
            getIcons ??= Icons.GetIcon;

            if (EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIAssetMenuPrefab), menuName), out var p1) && p1 is UIAssetMenuPrefab menuPrefab)
            {
                return menuPrefab;
            }

            if (!EL.m_PrefabSystem.TryGetPrefab(new PrefabID(nameof(UIToolbarGroupPrefab), toolBarGroup), out PrefabBase prefab) || prefab is not UIToolbarGroupPrefab uIToolbarGroupPrefab)
            {
                EL.Logger.Error($"Failed to get the UIToolbarGroupPrefab with this name : {toolBarGroup}");
                return null;
            }

            menuPrefab = ScriptableObject.CreateInstance<UIAssetMenuPrefab>();
            menuPrefab.name = menuName;
            var MenuUI = menuPrefab.AddComponent<UIObject>();
            MenuUI.m_Icon = getIcons(menuPrefab);
            MenuUI.m_Priority = offset;
            MenuUI.active = true;
            MenuUI.m_IsDebugObject = false;
            MenuUI.m_Group = uIToolbarGroupPrefab;

            EL.m_PrefabSystem.AddPrefab(menuPrefab);

            return menuPrefab;
        }

        public static UIAssetMenuPrefab GetOrCreateEAM()
        {
            return GetOrCreateNewUIAssetMenuPrefab(CatTabName, Icons.GetIcon);
        }
    }
}