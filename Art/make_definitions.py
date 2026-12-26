"""Writes the Console Block's definition files into Content/ConsoleBlock, shaped like the stock powered blocks' with an LCD.
Usage: make_definitions.py <Content folder>
Run again after changing a name, a recipe or the construction stages. The GUIDs are part of saved games: never change them."""
import json, math, os, sys

FOLDER, STEM, TITLE = "ConsoleBlock", "c41f6a27-93bd-4e05-a8d2-6f0b57e3", "Console Block"
OUT = os.path.join(sys.argv[1], FOLDER)
DESCRIPTION = ("A tactical table. Its top is one large display and there is a screen on two opposite sides. Choose one of your blueprints on the "
               "Control page and it stands above the table as a hologram, which you can move, turn and make smaller. The hologram is for show "
               "only: it can't be welded. Attaches at the bottom. Needs power.")
V23 = {"Game2": "2.3.0.1331", "System.Runtime": "1.0.0.0", "VRage": "2.3.0.1331"}
V40 = {"Game2": "4.0.0.2306", "System.Runtime": "1.0.0.0", "VRage": "4.0.0.2306"}
BLOCKS, MENU = "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.", "Game2:Keen.Game2.Simulation.StreamedUI.Categories."
PREFAB, COMPOSITE = "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder", "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder"

# stock definitions
HOLLOW, EFFICIENCY = "3dca2cf9-e9b5-4df4-99ed-f7d12f2fce7b", "30e09afc-4437-49fe-aff5-54553d05d3c4"
EFFECTS_OF_CONTROL_PANEL, LCDS = "ea688c5e-3d20-4a08-a688-0d726a3554e4", "dd74ab72-433e-4952-8188-d3d83c3d5ade"
LCD_BASE, LCD_ON, ELECTRICITY = "57977bda-206b-4eb7-942b-6f4006ce8d81", "8a35c12c-0fb9-45fa-be7b-6d97cb624c75", "bcded093-f5c0-4997-af3a-a6fbd853ad66"
DUMMY_TERMINAL, DUMMY_PARTICLES = "b15d441f-88d0-4722-a377-7adfd75579e7", "e9f28118-a0cf-4c6c-b6ad-2e0719e6cf5a"
SCAFFOLD, RAW = "4050183d-1340-4643-b8b9-124981f2121d", "03a61f23-40d5-48bf-9fed-f9df6540fdf3"
ITEMS = {  # name: (item, kg each)
    "glass": ("f882a509-434f-4d05-ad2d-41491f6591b5", 20), "electronic parts": ("3df97616-e714-4ddc-baa6-d8fa2df800ce", 5),
    "construction component": ("824e331b-a798-479e-9276-5d35dc02df35", 5), "wire": ("e1f56096-b043-4f8e-aca0-40423c54b603", 20),
    "steel plate": ("292eba9e-e5f8-4951-8038-e476a677b584", 35)}
RECIPE = [("steel plate", 20), ("construction component", 20), ("wire", 4), ("electronic parts", 8), ("glass", 10)]
OPTIONAL = [("construction component", 10)]
# the screens: mesh part, name in the game's own LCD settings, pixels. The plugin's code goes by this order.
SCREENS = [("ConsoleTop", "Table top", 1024, 744), ("ConsoleSideA", "Front screen", 1024, 312), ("ConsoleSideB", "Rear screen", 1024, 312)]
needs = {HOLLOW, EFFICIENCY, EFFECTS_OF_CONTROL_PANEL, LCDS, LCD_BASE, LCD_ON, ELECTRICITY, DUMMY_TERMINAL, DUMMY_PARTICLES, SCAFFOLD, RAW} | {i for i, _ in ITEMS.values()}

# component keys of the stock "powerable block" templates
OWNER, CHILD, RENDER, MODEL, BREAKABLE, POWERABLE, EFFECTS, AUDIO, DECALS = (
    "b7bf405c-71aa-46a1-a5ec-4c690f2ab7e3", "e58b8f69-45da-40d4-82b0-f1a82564a53a", "a1687822-b4c2-4bcb-961e-3e44fae3221d",
    "d358358e-30b3-484a-b8b8-2e5568c7298b", "bc5652a0-1296-4040-adc3-a2b9c35d5afc", "4f2bc5f9-6a6d-4347-a1eb-5937cbce6727",
    "72e2ef60-d699-48a2-9959-4e246eecdacc", "24f8dfe2-6b3f-4764-a9db-6e4383dcae5d", "30a7eb7b-1873-479a-b7d8-fe5db6a0567e")
LCD, LCD_RENDER = "e4622cd6-89cd-4258-bfcf-e760638697b1", "dbcee27f-284a-4388-9606-5ae12fe34cf4"   # and of the stock LCDs
SERVER_KEYS = [OWNER, CHILD, MODEL, POWERABLE]
CLIENT_KEYS = [OWNER, CHILD, RENDER, MODEL, POWERABLE, EFFECTS, AUDIO, DECALS]
BREAKABLE_TAGS = ["IBlockPhysicsColliderProvider", "PhysicsColliderProvider", "IMountPointModifier", "IIntegrityModifier", "BreakableBlockComponent"]

manifest = []
delta = lambda keys, changed, removed: {"$DeltaEncoded": True, "Keys": keys, "Changed": changed, "Removed": removed}
update = lambda i, v: {"Kind": "Update", "Index": i, "Value": v}
insert = lambda i, v: {"Kind": "Insert", "Index": i, "Value": v}
LCD_TYPE = "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd.LcdMultiPanel"
LCD_RENDER_TYPE = "Game2:Keen.Game2.Client.WorldObjects.CubeBlocks.Render.Lcd.LcdPanelSurfaceRenderComponent"
xyz = lambda x, y, z: {"X": x, "Y": y, "Z": z}


def write(guid, file, type_, value, origin, bundles=V23):
    bundles = {k: v for k, v in bundles.items() if k != "Game2" or type_.startswith("Game2") or type_ in (PREFAB, COMPOSITE)}
    with open(os.path.join(OUT, file), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"$Bundles": bundles, "$Type": type_, "$Value": {"Guid": guid, **value}}, f, indent=2)
    manifest.append((guid, file, origin))


def console(series, name, size, middle, pcu):
    ours = lambda n: "%s%x%03x" % (STEM, series, n)
    key = lambda n: "%s%x%03x" % (STEM, series + 8, n)   # list entry keys
    binding, server, client, server_comp, client_comp, block, model, recipe_def = (ours(i) for i in range(1, 9))
    lcd = ours(9)
    whole, fractured, bent, icon = (ours(i) for i in range(0x10, 0x14))
    ref = lambda g: "{G}" + g

    write(binding, f"{name}.def", "VRage:Keen.VRage.Multiplayer.Data.PrefabBindingDefinitionObjectBuilder", {"ServerComposite": server_comp, "ClientPrefab": client}, "e90997d9-6c5d-4493-ba8b-8bda08151bed")
    # The model has no separate fracture pieces, so the "breakable" part goes, as in the stock 25 cm Sensor.
    write(server, f"{name}_Server.def", PREFAB, {"_entity": {"Definition": server_comp, "ObjectBuilders": delta(SERVER_KEYS + [LCD], [insert(4, {"$Type": LCD_TYPE + "ObjectBuilder", "SurfaceStates": []})], [BREAKABLE])}}, "1fa87190-7256-4125-9fda-29ce92b98f86")
    write(client, f"{name}_Client.def", PREFAB, {"_entity": {"Definition": client_comp, "ObjectBuilders": delta(CLIENT_KEYS + [LCD, LCD_RENDER], [insert(8, {"$Type": LCD_TYPE + "ObjectBuilder", "SurfaceStates": []}), insert(9, None)], [BREAKABLE])}}, "57ffe0a6-678c-4090-afc8-b344b970f474")
    tags = lambda more: {"$DeltaEncoded": True, "RemovedKeys": BREAKABLE_TAGS, "ModifiedKeys": [{"$Key": "IBoundsProvider", "$Value": POWERABLE}] + [{"$Key": k, "$Value": v} for k, v in more]}
    screen = {"Definition": lcd, "Type": LCD_TYPE + "Component"}
    write(server_comp, f"{name}_ServerComposition.def", COMPOSITE, {"TagSlots": tags([("LcdMultiPanelComponent", LCD)]),
        "Components": delta(SERVER_KEYS + [LCD], [update(2, {"Definition": model}), update(3, {"Definition": block}), insert(4, screen)], [BREAKABLE])}, "d6b1a072-ef93-47fe-836d-165b00dac2dc")
    write(client_comp, f"{name}_ClientComposition.def", COMPOSITE, {"TagSlots": tags([("LcdMultiPanelComponent", LCD), ("LcdPanelSurfaceRenderComponent", LCD_RENDER)]),
        "Components": delta(CLIENT_KEYS + [LCD, LCD_RENDER], [update(3, {"Definition": model}), update(4, {"Definition": block}), update(5, {"Definition": EFFECTS_OF_CONTROL_PANEL}),
            insert(8, screen), insert(9, {"Definition": None, "Type": LCD_RENDER_TYPE})], [BREAKABLE])}, "5931874e-15e7-4b21-aee9-68a125b76778")
    write(lcd, f"{name}_LcdMultiPanelDefinition.def", LCD_TYPE + "DefinitionObjectBuilder", {"Surfaces": delta([key(0x50 + i) for i in range(len(SCREENS))],
        [insert(i, {"MeshPartName": part, "Resolution": {"X": w, "Y": h}, "DefaultScreenMaterial": LCD_ON, "AspectRatio": round(w / h, 4), "UseOnlineTexture": True, "DefaultDisplayName": title})
         for i, (part, title, w, h) in enumerate(SCREENS)], [])}, LCD_BASE, V40)

    # The game multiplies a recipe by block mass / recipe mass, rounded but at least 1. The amounts are only right if
    # that comes to 1, so check it with the game's own formula for the mass.
    cells = math.prod(size) / 0.25 ** 3
    weight = sum(ITEMS[i][1] * n for i, n in RECIPE + OPTIONAL)
    curve = 7
    mass = curve * math.sqrt(cells) * math.log10(cells) + 5
    assert max(1, round(mass / weight)) == 1, (name, mass, weight)
    print(f"{name}: {mass:.0f} kg block, {weight} kg of parts")
    write(block, f"{name}_PowerableBlockDefinition.def", BLOCKS + "PowerableBlockDefinitionObjectBuilder", {
        "UIData": {"Name": TITLE, "Icon": ref(icon)},
        "MountPointGeneratorSettings": {"Directions": "Down"},   # it stands on its bottom, nothing else can be built onto it
        "Density": HOLLOW, "Recipe": recipe_def, "RecipeEfficiency": EFFICIENCY,
        "BlockKind": KIND, "PCU": pcu, "ConsumedResource": {"Type": ELECTRICITY, "Amount": 0.1}}, "794c5233-6a1c-4932-b37c-03a0e539d069")

    part = lambda n, mesh, show, material=None: {"Key": key(n), "Value": {"MeshPart": mesh, "ShowPart": show, "SetMaterial": material, "ResetToSkinMaterial": False, "ApplyOnlyWhenDamaged": False}}
    stage = lambda n, ratio, at, parts: {"Key": key(n), "Value": {"BuildRatioLowerBound": ratio, "Model": at, "PartChanges": {"_data": parts}}}
    dummy = lambda what, type_, scale, section: {"Name": what, "Transform": {"Transform": {"Position": xyz(*middle), "Orientation": {"X": 0, "Y": 0, "Z": 0, "W": 1}}, "EulerHint": xyz(0, 0, 0)},
        "Scale": xyz(*scale), "Type": type_, "SupportingFracture": None, "HighlightSection": {"Id": section} if section else None}
    # Where the player can open the terminal: a thin box on each screen, facing out (its -Z). The game follows the line of
    # sight to the first thing it meets and takes the dummies it went through. Positions and sizes are those in
    # build_console.py; the sections (what glows) are named there too.
    def screen_dummy(section, at, turn, w, h):
        d = dummy(section, DUMMY_TERMINAL, (w, h, 0.03), section)
        d["Transform"] = {"Transform": {"Position": xyz(*at), "Orientation": dict(zip("XYZW", turn))}, "EulerHint": xyz(0, 0, 0)}
        return d
    s, c = math.sin(math.pi / 8), math.cos(math.pi / 8)
    r = math.sqrt(0.5)
    terminals = [screen_dummy("TerminalTop", (0.125, 0.547, 0.125), (r, 0, 0, r), 2.2, 1.6),
                 screen_dummy("TerminalFront", (0.125, 0.4198, 1.1678), (0, c, -s, 0), 1.6, 0.485),
                 screen_dummy("TerminalRear", (0.125, 0.4198, -0.9178), (s, 0, 0, c), 1.6, 0.485)]
    metals = ["PaintedMetalColorable", "PaintedMetalDarker", "BrushedMetal"]
    parts = metals + ["EmissiveGreen", "EmissiveWhite"] + [m for m, *_ in SCREENS]
    write(model, f"{name}_BlockModelDefinition.def", BLOCKS + "Models.BlockModelComponentDefinitionObjectBuilder", {
        "Model": ref(whole),
        "Dummies": delta([key(1), key(3), key(4), key(2)], [insert(i, d) for i, d in enumerate(terminals + [dummy("ParticleEffects", DUMMY_PARTICLES, [n * 0.4 for n in size], None)])], []),
        "FractureModel": ref(fractured), "DamagedModel": ref(bent),
        "BuildProgressModels": [
            stage(0x10, 0, ref(fractured), [part(0x20 + i, p, False) for i, p in enumerate(parts)] + [part(0x28, "Scaffold-BrushedMetal", None, SCAFFOLD)]),
            stage(0x11, 0.3, None, [part(0x30, "Scaffold-BrushedMetal", False)] + [part(0x31 + i, p, True, RAW) for i, p in enumerate(metals)]),
            stage(0x12, 1, ref(whole), [])]}, "f104e970-bdcc-4a09-892d-8cc96e039998", V40)
    write(recipe_def, f"{name}_CubeBlockRecipeDefinition.def", BLOCKS + "CubeBlockRecipeDefinitionObjectBuilder", {
        "CriticalItems": [{"Key": key(0x40 + i), "Value": {"Item": ITEMS[what][0], "Amount": n}} for i, (what, n) in enumerate(RECIPE)],
        "OptionalItems": [{"Key": key(0x48 + i), "Value": {"Item": ITEMS[what][0], "Amount": n}} for i, (what, n) in enumerate(OPTIONAL)]}, "eef8dd23-6600-4fc8-bebb-3c50d3d34e37")
    for g, file in ((whole, f"Models/{name}.vrm"), (fractured, f"Models/{name}_Fractured.vrm"), (bent, f"Models/{name}_Deformed.vrm"), (icon, f"Icons/{name}_Icon.png")):
        manifest.append((g, file, "file"))


os.makedirs(OUT, exist_ok=True)
KIND, GROUP = STEM + "0001", STEM + "0002"
console(2, "ConsoleBlock250", (2.5, 1.25, 2.5), (0.125, 0, 0.125), 100)
write(KIND, "ConsoleBlock_BlockKindDefinition.def", MENU + "BlockKindDefinitionObjectBuilder", {
    "Name": TITLE, "Description": DESCRIPTION, "OrderingPriority": 0, "BlockGroups": [{"Key": STEM + "8001", "Value": GROUP}]}, "kind")
write(GROUP, "ConsoleBlock_BlockGroupDefinition.def", MENU + "BlockGroupDefinitionObjectBuilder", {
    "Name": TITLE, "Order": 50, "Subcategories": [{"Key": STEM + "8002", "Value": LCDS}], "BlockKinds": []}, "group")
with open(os.path.join(OUT, "manifest.txt"), "w", encoding="utf-8", newline="\n") as f:
    f.write("# GUID | file | the stock definition it is a copy of (or kind, group, file). Written by Art/make_definitions.py.\n")
    f.writelines(" | ".join(m) + "\n" for m in manifest)
    f.writelines(f"{g} | - | needs\n" for g in sorted(needs))
print(len(manifest), "entries")
