using Game.Prefabs;
using Unity.Entities;

namespace ExtraLib.ClassExtension
{
    public static class UIObjectExtension
    {
        public static UIObjectData ToComponentData(this UIObject UIObject)
        {
            // Since 1.6.5f1 a category can be merged into another one (UIAssetCategoryMerge);
            // the game stores the resolved category in UIObjectData, so do the same.
            UIGroupPrefab group = UIAssetCategoryMerge.Resolve(UIObject.m_Group);
            return new UIObjectData
            {
                m_Group = group != null ? EL.m_PrefabSystem.GetEntity(group) : Entity.Null,
                m_Priority = UIObject.m_Priority
            };
        }
    }
}