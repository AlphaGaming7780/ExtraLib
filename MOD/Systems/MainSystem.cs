using System;
using ExtraLib.Helpers;
using Unity.Collections;
using Unity.Entities;

namespace ExtraLib.Systems
{
    /// <summary>
    /// Kept only so mods built against the old API still load and compile. Use <see cref="ModHelper"/>.
    /// </summary>
    [Obsolete("Use ExtraLib.Helpers.ModHelper.")]
    public static class MainSystem
    {
        public delegate void OnEditEnities(NativeArray<Entity> entities);
        public delegate void OnMainMenu();
        public delegate void OnInitialize();

        public struct EntityRequester
        {
            public OnEditEnities onEditEnities;
            public EntityQueryDesc entityQueryDesc;

            public EntityRequester(OnEditEnities onEditEnities, EntityQueryDesc entityQueryDesc)
            {
                this.onEditEnities = onEditEnities;
                this.entityQueryDesc = entityQueryDesc;
            }
        }
    }
}
