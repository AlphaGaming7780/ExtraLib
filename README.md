# ExtraLib

Extra Lib is a crucial dependency mod that is indispensable for the operation of any tools within the EXTRA mod suite. It ensures seamless integration and enhanced functionality across the entire mod collection.

Special thanks to YenYan and T.D.W for their invaluable tips and assistance with coding and is help with the UI, as well as to CityRat for their exceptional contributions to thumbnails and all related graphic design work.

## Adding Assets to the EAM UI

You can now register any prefab into the **EAM** menu by adding a single component to your prefab.

### Setup

1. Add the **`EditorAssetCategoryOverride`** component to your prefab.
2. In the **`m_IncludeCategories`** field (string array), add an entry starting with `EAM/` or `EAM+/`.

### Format
`EAM/<Category>/<Subcategory>/.../<FinalCategory>`
`EAM+/<Category>/<Subcategory>/.../<FinalCategory>`
- Each `/` creates a **nested category level** in the UI menu.
- You need **at least 3 segments**: `EAM` (or `EAM+`), a root category, and a final category.
- The **last segment** can include an optional **priority** using `:` → `CategoryName:priority`
  - Priority is an integer that controls the **sort order** of the asset within its category (lower = appears first).
  - If omitted, defaults to `int.MaxValue (2147483647)`.

### `EAM/` or `EAM+/`

- **`EAM/`** moves the asset: the EAM category **replaces** its main category, so it no longer shows in its previous tab.
- **`EAM+/`** adds the asset: it **stays in its current categories** (its vanilla tab for example) and **also** shows in the EAM category. If the asset has no category yet, it behaves like `EAM/`.

### Examples

`EAM/Surfaces/Ground`
→ Moves the asset to **Surfaces → Ground**, priority `int.MaxValue (2147483647)`

`EAM/Surfaces/Ground:2558`
→ Same location, but with priority `2558`

`EAM+/Surfaces/Ground:2558`
→ Also shows the asset in **Surfaces → Ground**, priority `2558`, and keeps it in its current tab

`EAM/Trees/Deciduous/Oak`
→ Creates a nested path: **Trees → Deciduous → Oak**, priority `int.MaxValue (2147483647)`

`EAM/Props/Urban/Benches:10`
→ **Props → Urban → Benches**, priority `10`

`EAM/Fences/Wooden/Panels:100`
→ **Fences → Wooden → Panels**, priority `100`

An asset can have several entries, for example:
- `EAM/Props/Urban/Benches:10`
- `EAM+/Props/Parks/Benches:5`

→ The asset is moved to **Props → Urban → Benches** and also shows in **Props → Parks → Benches**.

### Notes

- Only the **first valid** `EAM/` entry is used (an asset has one main category); **every** `EAM+/` entry is used.
- If the prefab doesn't already have a `UIObject` component, one will be **created automatically** with a default icon.
- If it already has one, only the **priority** will be updated by an `EAM/` entry. An `EAM+/` entry sets the priority of the asset in that category only.
- Categories are **created on the fly** if they don't exist yet — no need to pre-register them.

# Translation
⚠️ This mod uses crowdin so there maybe inconsistencies with translations due to translations from different translators ⚠️
- ✔️French 100% : aricoseco
- ✔️Chinese Simplified 100% : RilkeXS(无手文) (RilkeXS), 一叶杳舟 (Yao_Zhou)
- ❌Chinese Traditional 0%
- ✔️German 100% : Konsi
- ❌Italian 0%
- ❌Japanese 0%
- ❌Korean 0%
- ✔️Polish 100% : Lisek
- ❌Portuguese, Brazilian 0%
- ❌Russian 0%
- ✔️Spanish 100% : elGendo87

Thanks krzychu124 for that.
Note to myself : https://dndkit.com/