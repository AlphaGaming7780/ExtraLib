using ExtraLib.ClassExtension;
using Game.Prefabs;
using Unity.Entities;

namespace ExtraLib.Helpers
{
    /// <summary>
    /// How an asset is put in a toolbar category.
    /// </summary>
    public enum UIAssetPlacementMode
    {
        /// <summary>
        /// The category becomes the asset's main category; it is removed from its previous main category.
        /// Additional categories (UIAdditionalGroups) are kept.
        /// </summary>
        Replace,

        /// <summary>
        /// The asset stays in its current categories and also shows in this one, using the game's
        /// UIAdditionalGroupElement (1.6.5f1+). If the asset has no main category yet, behaves like <see cref="Replace"/>.
        /// </summary>
        Add,
    }

    public static class UIAssetPlacement
    {
        /// <summary>
        /// Puts an asset (prefab entity) in a toolbar category, as its main category or as an additional one.
        /// Merged categories (UIAssetCategoryMerge) are resolved the same way the game does.
        /// </summary>
        /// <param name="asset">The asset's prefab entity.</param>
        /// <param name="category">The category (UIAssetCategoryPrefab, UIAssetChildCategoryPrefab, ...).</param>
        /// <param name="priority">The sort priority of the asset in this category.</param>
        /// <param name="mode">Replace the main category, or add this one to the asset's categories.</param>
        /// <returns>False if the asset or the category is null.</returns>
        public static bool PlaceAssetInCategory(Entity asset, UIGroupPrefab category, int priority, UIAssetPlacementMode mode = UIAssetPlacementMode.Replace)
        {
            if (asset == Entity.Null || category == null)
                return false;

            EntityManager em = EL.m_EntityManager;
            UIGroupPrefab target = UIAssetCategoryMerge.Resolve(category);
            Entity targetEntity = EL.m_PrefabSystem.GetEntity(target);

            Entity mainGroup = em.HasComponent<UIObjectData>(asset)
                ? em.GetComponentData<UIObjectData>(asset).m_Group
                : Entity.Null;

            if (mode == UIAssetPlacementMode.Add && mainGroup != Entity.Null)
            {
                // Already its main category: the game ignores an additional entry equal to the main one.
                if (mainGroup == targetEntity)
                    return true;

                target.AddElement(asset);
                SetAdditionalGroup(asset, targetEntity, priority);
                return true;
            }

            Entity currentGroup = mainGroup != Entity.Null ? mainGroup : GetGroupFromPrefab(asset);
            if (currentGroup != targetEntity)
                UIGroupPrefabExtension.RemoveElement(currentGroup, asset);

            target.AddElement(asset);
            em.AddOrSetComponentData(asset, new UIObjectData
            {
                m_Group = targetEntity,
                m_Priority = priority
            });

            // The new main category must not stay listed as an additional one.
            RemoveAdditionalGroup(asset, targetEntity);
            return true;
        }

        /// <summary>
        /// Same as <see cref="PlaceAssetInCategory(Entity, UIGroupPrefab, int, UIAssetPlacementMode)"/>, from the asset's prefab.
        /// The prefab must already be added to the PrefabSystem.
        /// </summary>
        /// <returns>False if the asset or the category is null, or the prefab has no entity yet.</returns>
        public static bool PlaceAssetInCategory(PrefabBase asset, UIGroupPrefab category, int priority, UIAssetPlacementMode mode = UIAssetPlacementMode.Replace)
        {
            if (asset == null || !EL.m_PrefabSystem.TryGetEntity(asset, out Entity entity))
                return false;

            return PlaceAssetInCategory(entity, category, priority, mode);
        }

        /// <summary>
        /// Removes an asset from one of its additional categories (it stays in its main category).
        /// </summary>
        public static void RemoveAssetFromAdditionalCategory(Entity asset, UIGroupPrefab category)
        {
            if (asset == Entity.Null || category == null)
                return;

            Entity groupEntity = EL.m_PrefabSystem.GetEntity(UIAssetCategoryMerge.Resolve(category));
            if (RemoveAdditionalGroup(asset, groupEntity))
                UIGroupPrefabExtension.RemoveElement(groupEntity, asset);
        }

        private static void SetAdditionalGroup(Entity asset, Entity groupEntity, int priority)
        {
            EntityManager em = EL.m_EntityManager;
            if (!em.HasBuffer<UIAdditionalGroupElement>(asset))
                em.AddBuffer<UIAdditionalGroupElement>(asset);

            DynamicBuffer<UIAdditionalGroupElement> buffer = em.GetBuffer<UIAdditionalGroupElement>(asset);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i].m_Group == groupEntity)
                {
                    buffer[i] = new UIAdditionalGroupElement(groupEntity, priority);
                    return;
                }
            }

            buffer.Add(new UIAdditionalGroupElement(groupEntity, priority));
        }

        private static bool RemoveAdditionalGroup(Entity asset, Entity groupEntity)
        {
            EntityManager em = EL.m_EntityManager;
            if (!em.HasBuffer<UIAdditionalGroupElement>(asset))
                return false;

            DynamicBuffer<UIAdditionalGroupElement> buffer = em.GetBuffer<UIAdditionalGroupElement>(asset);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i].m_Group == groupEntity)
                {
                    buffer.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Fallback when the asset has no UIObjectData yet: the resolved group of its UIObject component.
        /// </summary>
        private static Entity GetGroupFromPrefab(Entity asset)
        {
            if (!EL.m_PrefabSystem.TryGetPrefab(asset, out PrefabBase prefab))
                return Entity.Null;

            UIObject uiObject = prefab.GetComponent<UIObject>();
            UIGroupPrefab resolved = UIAssetCategoryMerge.Resolve(uiObject?.m_Group);
            return resolved != null ? EL.m_PrefabSystem.GetEntity(resolved) : Entity.Null;
        }
    }
}
