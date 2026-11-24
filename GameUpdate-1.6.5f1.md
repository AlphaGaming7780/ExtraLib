# Mise à jour du jeu 1.6.2f1 → 1.6.5f1 (Parks & Adventures) : impact sur ExtraLib

- Branche : `game-1.6.5f1` (locale uniquement, push bloqué par `branch.game-1.6.5f1.pushRemote=DO_NOT_PUSH`).
- Source : `__CS2 Code`, `git diff v1.6.2f1 v1.6.5f1` (+ `Changelogs/1.6.5f1.md`), comparé à chaque API du jeu
  utilisée par ExtraLib (C# et UI).
- Rien n'a été compilé ni testé en jeu : l'analyse est faite sur le code décompilé et le bundle UI.

## Verdict rapide

| Zone | Risque | Résumé |
|---|---|---|
| Patches Harmony (`ToolbarUISystemPatch`, `ModLoadOrderTest`, `TypePickerPanelPatch`) | Aucun | Méthodes ciblées toujours là, mêmes signatures |
| Réflexion sur `ToolbarUISystem` (`AssetMultiCategory`) | Faible | Champs et méthodes toujours là ; `GetFirstItem` change de comportement (voir 1.2) |
| Catégories / `EAMSupport` / `UIGroupPrefabExtension` | **Moyen** | Nouveaux `UIAssetCategoryMerge` et `UIAdditionalGroups` que ExtraLib ignore (voir 2) |
| UI (modules `game-ui/...`, classes SCSS, slots `append`) | Aucun | Les 72 chemins de modules, exports et classes utilisés existent toujours ; `AssetCategoryTabBar` identique |
| Types TS (`UI/types/bindings.d.ts`) | Faible | Obsolètes (`toolbar.ageMask$`, `setAgeMask`, `decorationMode$`… supprimés du jeu) |
| Notifications, ExtraPanels, FileBrowser, localisation, icônes, MainThread | Aucun | Fichiers du jeu inchangés |

## 1. ToolbarUISystem (patché + lu par réflexion)

`Game.UI.InGame/ToolbarUISystem.cs` : +154 / −63.

### 1.1 Ce qui ne casse pas

- `SelectAssetMenu(Entity)` et `SelectAssetCategory(Entity)` (cibles des patches Harmony) : toujours `private`,
  même signature.
- Champs lus par `Traverse` : `m_SelectedThemes`, `m_SelectedAssetPacks`, `m_LastSelectedCategories` : inchangés.
- Méthodes appelées par réflexion : `GetFirstItem(Entity, List<Entity>, List<Entity>)` et
  `GetSortedCategories(DynamicBuffer<UIGroupElement>)` : mêmes signatures.
- Le format `toolbar.AssetCategory` écrit par le jeu (`entity`, `name`, `icon`, `locked`, `uiTag`, `highlight`) est
  identique à celui écrit par `AssetMultiCategory.WriteAssetCategory`. (Seul `toolbar.Asset` gagne `lockedByDevTree`,
  ExtraLib ne l'écrit pas.)

### 1.2 Changements de comportement à connaître

- **`GetFirstItem` passe maintenant par `GetSortedCategories`** : il ne garde que les éléments qui ont
  `UIAssetCategoryData` **et** un buffer `UIGroupElement` non vide. Pour ExtraLib
  (`AssetMultiCategory.GetDeepestAssetCategory`), ça veut dire :
  - les `UIAssetParentCategoryPrefab` / `UIAssetChildCategoryPrefab` passent (ils ajoutent `UIAssetCategoryData`)…
  - … **sauf une catégorie vide**, qui est maintenant sautée. Avant, une catégorie enfant vide pouvait être
    sélectionnée en premier ; maintenant `GetFirstItem` renvoie la suivante, ou `Entity.Null` si toutes sont vides.
  - Un parent/enfant créé sans `parentCategoryOrMenu`/`parentCategory` n'a pas `UIAssetCategoryData` : il est ignoré.
  - Probablement une amélioration, mais à tester avec le menu EAM.
- Nouvelle méthode **publique** `ToolbarUISystem.SelectUIObject(Entity)` : appelle `SelectAssetMenu`,
  `SelectAssetCategory` ou `SelectAsset` selon les composants. Peut remplacer le `Traverse` de
  `AssetMultiCategory.SelectAssetCategory` (nos catégories parent n'ont pas `UIAssetMenuData`, donc ça part bien sur
  `SelectAssetCategory`).
- `toolbar.assetPacks` renvoie maintenant `[]` quand la catégorie a moins de 2 sources (packs + vanilla + mods) ;
  nouveau binding `toolbar.hasVanillaAssets`. Pas utilisé par ExtraLib.
- Les highlights obsolètes sont nettoyés dans les autres catégories (`RemoveStaleHighlightsInOtherCategories`).
  Pas d'effet attendu sur nos catégories.
- Supprimés : `m_ObjectToolSystem`, bindings `toolbar.ageMask` / `toolbar.decorationMode` et triggers
  `setAgeMask` / `setDecorationMode` (déplacés dans `tool.*`). Pas utilisé par ExtraLib (C# ni TSX).

## 2. Catégories d'assets : deux nouveaux mécanismes du jeu (impact réel)

### 2.1 `UIAssetCategoryMerge` (nouveau composant sur `UIAssetCategoryPrefab`)

`m_MergeInto` : une catégorie peut être fusionnée dans une autre. `UIAssetCategoryMerge.Resolve(group)` suit la
chaîne (max 8). Le jeu l'utilise maintenant dans :

- `UIAssetCategoryPrefab.LateInitialize` : une catégorie fusionnée **n'est plus ajoutée à son menu**.
- `UIObject.LateInitialize` : `UIObjectData.m_Group` et l'ajout au `UIGroupElement` se font sur la catégorie
  **résolue**, pas sur `m_Group`.

Conséquences pour ExtraLib :

- `EAMSupport.OnEditEntities` : `prefabUI.m_Group?.RemoveElement(entity)` retire l'asset de `m_Group`, alors que le
  jeu l'a ajouté à la catégorie résolue. Si `m_Group` est fusionnée, l'asset **reste dans la catégorie cible** et
  apparaît aussi dans la catégorie EAM (doublon). Fix : `UIAssetCategoryMerge.Resolve(prefabUI.m_Group)` avant
  `RemoveElement`, ou retirer depuis `UIObjectData.m_Group` (l'entité réellement utilisée).
- `UIObjectExtension.ToComponentData` : utilise `m_Group` sans `Resolve` → mauvaise entité si fusionnée.
- `PrefabsHelper.GetUIAssetCategoryPrefab` / `GetOrCreateUIAssetCategoryPrefab(..., behindcat)` : trouvent encore
  une catégorie fusionnée par son nom, mais elle n'est plus dans le menu ; ajouter des assets dedans les envoie (via
  `UIObject`) dans la cible, et `behindcat` peut viser une catégorie invisible.
- Non vérifié : quelles catégories vanilla ont un `UIAssetCategoryMerge` (c'est dans les données des prefabs, pas
  dans le code).

### 2.2 `UIAdditionalGroups` / `UIAdditionalGroupElement` (nouveau)

Un asset peut maintenant être dans **plusieurs catégories** (buffer `UIAdditionalGroupElement` = groupe + priorité).
Le jeu en tient compte dans `IsMatchingAssetCategory`, `UIObjectInfo.GetPriorityInGroup` et le nouveau
`UIObjectInfo.GetObjects(EntityManager, Entity groupEntity, buffer, allocator)`.

Conséquences pour ExtraLib :

- `EAMSupport` ne retire l'asset que de son groupe principal : s'il a des groupes additionnels, il reste visible dans
  ces catégories vanilla en plus de la catégorie EAM. À décider : comportement voulu, ou retirer aussi les groupes
  additionnels (et vider/ajuster le buffer `UIAdditionalGroupElement`).
- `UIGroupPrefabExtension.RemoveElement/AddElement` ne connaissent pas ces groupes (OK pour l'ajout, incomplet pour
  un « déplacement »).
- Opportunité : `UIAdditionalGroups` fait nativement une partie de ce que ExtraLib fait à la main (mettre un asset
  dans une autre catégorie sans le retirer de l'originale).

## 3. Autres fichiers du jeu utilisés par ExtraLib

| Fichier | Changement | Impact |
|---|---|---|
| `UIObjectInfo` | + `GetObjects(em, groupEntity, buffer, alloc)`, + `GetPriorityInGroup` | Aucun (ajouts). À utiliser si on veut respecter les priorités par groupe |
| `UIObject` | `Resolve` du groupe (voir 2.1) | Voir 2.1 |
| `UIAssetCategoryPrefab` | `Resolve` avant `m_Menu.AddElement` | Voir 2.1 |
| `PrefabSystem.AddPrefab` | Appelle `SignatureBuilding.UpgradeLegacyPrefab(prefab)` ; dépendances manquantes d'un `InfoviewPrefab` avec `m_SkipMissingDependencies` loguées en verbose | Aucun pour nos prefabs |
| `GameManager` | Attend la fin du chargement des mods (`WaitForModsLoaded`, timeout 60 s) avant de charger une partie/éditeur ; flag d'erreur fatale qui coupe `shouldUpdateManager/World` ; `Save` renvoie maintenant le vrai résultat | Aucun : `MainSystem.Initialize` attend déjà `modManager.isInitialized` + menu principal |
| `EditorAssetCategorySystem` | `SignatureBuilding` → `PlaceableZonedBuilding` pour le filtre | Aucun pour EAM (EAM lit `EditorAssetCategoryOverride`, inchangé) |
| `Colossal.UI.UIView` | Rendu (color multiplier, `SetRenderTextureData`) | Aucun |
| `PrefabAsset` | + `PrefabAsset.onMissingReference` (callback) | Aucun ; utile pour `PrefabsHelper.LoadPrefabInDirectory` si on veut loguer les références manquantes |

Inchangés (vérifié fichier par fichier) : `UIAssetMenuPrefab`, `UIGroupPrefab`, `UIObjectData`, `UIAssetCategoryData`,
`UIAssetMenuData`, `UIGroupElement`, `UnlockRequirement`, `UnlockFlags`, `UIToolbarGroupPrefab`,
`EditorAssetCategoryOverride(Data)`, `PrefabBase`, `ComponentBase`, `PrefabID`, `StaticObjectPrefab`,
`NotificationUISystem`, `ImageSystem`, `UISystemBase`, `GameSystemBase`, `UpdateSystem`, `SystemUpdatePhase`,
`ModManager`, `TypePickerPanel`, `DirectoryBrowserPanel`, `IEditorPanel`, `WidgetBindings`, `IItemPicker`,
`Locked`, `UIHighlight`, `LocalizationManager`, `MemorySource`, `UIManager`, `UISystem`, `AssetDatabase`,
`DefaultAssetFactory`, `MainThreadDispatcher`. Assemblies inchangées : `Colossal.Core`, `Colossal.UI.Binding`,
`Colossal.Logging`, `Colossal.Localization` (version seulement), `Unity.Collections`, `mscorlib`.

## 4. UI (TSX)

Vérifié par script contre `index.js` 1.6.2f1 et 1.6.5f1 (registre `moduleRegistry`) :

- Les 72 chemins `game-ui/...` des stubs de `UI/game-ui/` existent toujours ; aucun export ni classe SCSS utilisé
  n'a disparu. Seuls des ajouts : `input-bindings.radialUIBarrier`, classe `blue` dans `dialog-button`,
  `mouse-tool-options` (+ `AGE_STEP`, `editorVegetationAgeOptions`, `surfaceLayerIcons`, `useVegetationAgeOptions`).
- `AssetCategoryTabBar` (étendu par `AssetMultiCategory.tsx`) : même composant, mêmes props
  (`categories`, `selectedCategory`, `onChange`, `onClose`), même rendu.
- Slots `append` utilisés (`Game`, `Editor`, `Menu`, `UniversalModMenu`) et
  `game-ui/editor/components/toolbar/toolbar.tsx` : toujours présents.
- `toolbar.selectAssetCategory` existe toujours.
- `UI/types/bindings.d.ts` est obsolète (déclare encore `toolbar.ageMask$`, `decorationMode$`, `setAgeMask`,
  `setDecorationMode`, et pas les nouveaux bindings `tool.*` / `park*`). À rafraîchir depuis le toolchain si on
  veut les nouveaux types ; non bloquant.

Déjà présent avant la mise à jour (pas causé par 1.6.5f1) : le script signale `TypedListRenderer` sur
`description-tooltip.tsx`, `AssetCategoryTabBar` sur `asset-detail-panel.tsx`, `detailPanel` dans
`asset-menu.module.scss` et `gamepad`/`icon` dans `foldout-item.module.scss` comme absents, dans l'ancien bundle comme
dans le nouveau. Probablement des faux positifs du script (fichiers avec plusieurs chemins, types imbriqués) ; à
regarder seulement si ces stubs servent.

## 5. Nouveautés du jeu qui peuvent intéresser ExtraLib (pistes, pas des problèmes)

- `UIAdditionalGroups` + `UIAssetCategoryMerge` : support natif « asset dans plusieurs catégories » et « fusion de
  catégories » (section 2). On pourrait exposer des helpers dans `PrefabsHelper`.
- `ToolbarUISystem.SelectUIObject` public : moins de réflexion.
- `UIObjectInfo.GetPriorityInGroup` : priorités par groupe.
- Nouveaux prefabs UI : `UIAdditionalGroups`, `UIAssetCategoryMerge`, `UIDlcInfoPrefab`, `UIWhatsNewPanelPromotion`.
- Sauvegardes : 20 nouveaux `FormatTags` ; ExtraLib ne sérialise rien, pas d'impact.

## 6. Hors mise à jour, remarqué en passant

- L'index git contient des fichiers en double avec une casse différente : `MOD/...` et `mod/...`
  (`mod/Helpers/MainThreadHelper.cs`, `mod/Systems/UI/ExtraPanels/FileBrowserPanel.cs`,
  `mod/Debugger/MemorySampler.cs`). Sur Windows c'est le même dossier, mais git les suit à deux chemins.
- `ExtraLib.csproj` a une modification locale non commitée (`CustomManagedPath` vers l'install `C:\Program Files (x86)`
  au lieu de `E:\SteamLibrary`) ; elle a suivi sur la branche, je n'y ai pas touché.

## À faire (proposition, à décider)

1. ~~**Fix** `EAMSupport`~~ **fait** : l'asset est retiré du groupe où il est réellement (`UIObjectData.m_Group`,
   sinon `UIAssetCategoryMerge.Resolve(m_Group)`), comme le fait `UIInitializeSystem` du jeu. Les groupes
   additionnels (`UIAdditionalGroupElement`) sont **gardés** : ce sont des placements voulus par le prefab.
   Nouvelle surcharge `UIGroupPrefabExtension.RemoveElement(Entity group, Entity element)` (sans effet si le groupe
   est nul ou n'a pas les buffers).
2. ~~**Fix** `UIObjectExtension.ToComponentData`~~ **fait** : `Resolve` le groupe ; `m_Group` nul → `Entity.Null`
   au lieu d'une exception.
2b. **Ajouté** : choix « remplacement » ou « ajout » quand on range un asset dans une catégorie.
   - API publique `ExtraLib.Helpers.UIAssetPlacement.PlaceAssetInCategory(asset, category, priority, mode)` avec
     `UIAssetPlacementMode.Replace` (la catégorie devient la principale, l'ancienne est retirée, les additionnelles
     restent) ou `UIAssetPlacementMode.Add` (l'asset garde ses catégories et apparaît aussi dans celle-ci, via
     `UIAdditionalGroupElement` du jeu, avec sa propre priorité). `Add` sur un asset sans catégorie principale se
     comporte comme `Replace`. + `RemoveAssetFromAdditionalCategory(asset, category)`.
   - EAM : `EAM/Parent/.../Cat:priorité` = remplacement (comportement actuel, rien ne change pour les assets
     existants) ; `EAM+/Parent/.../Cat:priorité` = ajout. Seule la première entrée `EAM/` compte ; toutes les
     entrées `EAM+/` comptent.
   - Petite différence : une priorité illisible (`:abc`) donne maintenant `int.MaxValue` (fin de liste) au lieu de 0.
2c. **Fait** : `PrefabsHelper` (`MOD/Helpers/Prefabs.cs`), signatures publiques inchangées (d'autres mods les appellent).
   - Catégorie fusionnée : `GetUIAssetCategoryPrefab` et `GetOrCreateUIAssetCategoryPrefab` loguent un avertissement
     si la catégorie trouvée est fusionnée dans une autre (cachée, ses assets vont dans la cible).
   - `behindcat` fusionnée : la nouvelle catégorie se place derrière la catégorie cible (la visible).
   - **Bug corrigé** : la surcharge avec `Func<PrefabBase, string> getIcons` changeait l'icône de toute catégorie
     existante, vanilla comprise, à chaque appel. L'icône n'est maintenant donnée qu'à la création.
   - Menu introuvable : retourne `null` avec une erreur au lieu de créer une catégorie sans menu ; avant, la surcharge
     `getIcons` plantait (`NullReferenceException`) si la création échouait.
   - `behindcat` sans `UIObject` : priorité 0 au lieu d'une `NullReferenceException` (catégories et sous-catégories).
   - `CreateUIAssetMenuPrefab` appelle `GetOrCreateNewUIAssetMenuPrefab` (code en double supprimé).
   - Catégories parent : `m_IsDebugObject = false` explicite, comme les autres ; `using static` inutiles retirés.
   - `UIAssetPlacement.PlaceAssetInCategory(PrefabBase, ...)` : surcharge qui prend le prefab au lieu de l'entité.
3. **Test en jeu** : menu EAM (catégories parent/enfant, catégorie vide, sélection auto de la première catégorie).
4. **Amélioration** : `SelectUIObject` au lieu du `Traverse` pour `SelectAssetCategory`.
5. **Optionnel** : rafraîchir `UI/types`, helpers pour `UIAdditionalGroups` / `UIAssetCategoryMerge`.
