using Game.Prefabs;
using Unity.Entities;

namespace ExtraLib.ClassExtension
{
    public static class UIGroupPrefabExtension
    {
        public static void RemoveElement(this UIGroupPrefab uIGroupPrefab, Entity entity)
        {
            RemoveElement(EL.m_PrefabSystem.GetEntity(uIGroupPrefab), entity);
        }

        /// <summary>
        /// Removes <paramref name="entity"/> from the UIGroupElement and UnlockRequirement buffers of the group entity.
        /// Does nothing if the group entity is null or has no such buffers.
        /// </summary>
        public static void RemoveElement(Entity groupEntity, Entity entity)
        {
            if (groupEntity == Entity.Null
                || !EL.m_EntityManager.HasBuffer<UIGroupElement>(groupEntity)
                || !EL.m_EntityManager.HasBuffer<UnlockRequirement>(groupEntity))
                return;

            var uiGroupBuffer = EL.m_EntityManager.GetBuffer<UIGroupElement>(groupEntity);
            var unlockRequirementBuffer = EL.m_EntityManager.GetBuffer<UnlockRequirement>(groupEntity);


            for (int i = 0; i < uiGroupBuffer.Length; i++)
            {
                if (uiGroupBuffer.ElementAt(i).m_Prefab == entity)
                {
                    uiGroupBuffer.RemoveAt(i);
                    break;
                }
            }

            for (int i = 0; i < unlockRequirementBuffer.Length; i++)
            {
                if (unlockRequirementBuffer.ElementAt(i).m_Prefab == entity)
                {
                    unlockRequirementBuffer.RemoveAt(i);
                    break;
                }
            }
        }
        public static void AddElement(this UIGroupPrefab uIGroupPrefab, Entity entity)
        {
            Entity entity2 = EL.m_PrefabSystem.GetEntity(uIGroupPrefab);
            DynamicBuffer<UIGroupElement> uiGroupBuffer = EL.m_EntityManager.GetBuffer<UIGroupElement>(entity2);

            bool isNotInTheBuffer = true;
            for (int i = 0; i < uiGroupBuffer.Length; i++)
            {
                if (uiGroupBuffer.ElementAt(i).m_Prefab == entity)
                {
                    isNotInTheBuffer = false;
                    break;
                }
            }

            if (isNotInTheBuffer) uiGroupBuffer.Add(new UIGroupElement(entity));

            DynamicBuffer<UnlockRequirement> unlockRequirements = EL.m_EntityManager.GetBuffer<UnlockRequirement>(entity2);

            isNotInTheBuffer = true;
            for (int i = 0; i < unlockRequirements.Length; i++)
            {
                if (unlockRequirements.ElementAt(i).m_Prefab == entity)
                {
                    isNotInTheBuffer = false;
                    break;
                }
            }

            if (isNotInTheBuffer) unlockRequirements.Add(new UnlockRequirement(entity, UnlockFlags.RequireAny));
        }


    }
}