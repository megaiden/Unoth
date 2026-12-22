"""Static asset/reference regression checks. Not a substitute for Play Mode."""
from pathlib import Path
import re
import struct
import unittest
import wave

ROOT = Path(__file__).resolve().parents[1]
RESOURCE = "Assets/Scenes/Multiplayer/Resources/Characters/Resources/"

def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")

def blocks(text):
    return {m[1]: m[0] for m in re.finditer(r"(?ms)^--- !u!\d+ &(\d+).*?(?=^--- !u!|\Z)", text)}

class GameplayAssets(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.player = read(RESOURCE + "Naika.prefab")
        cls.scene = read("Assets/Scenes/Multiplayer/Orgate.unity")
        cls.scene_blocks = blocks(cls.scene)
        cls.cube = read(RESOURCE + "Prefabs/DynamicItems/PushableCube.prefab")

    def test_player_presentation_wired_and_observed_once(self):
        b = blocks(self.player)
        self.assertEqual(b["1050239784658099777"].count("{fileID: 990200001}"), 1)
        action = b["990200001"]
        for field in ("sourceRenderer", "actionRenderer", "movement", "inventory", "gripFeetRenderer", "lampRenderer"):
            ref = re.search(field + r": \{fileID: (\d+)\}", action)[1]
            self.assertIn(ref, b)
        guids = re.findall(r"fileID: 7400000, guid: (\w+)", action)
        self.assertEqual(len(guids), 20)
        metas = [p.read_text() for p in (ROOT / "Assets/Addressables/CharacterAssets/NaikaElf/Animation").glob("*.anim.meta")]
        for guid in guids:
            self.assertTrue(any("guid: " + guid in m for m in metas))
        self.assertIn("presentation: {fileID: 990200001}", b["1978449951761838677"])
        self.assertIn("component: {fileID: 990200011}", b["990200002"])
        self.assertIn("component: {fileID: 990200012}", b["990200005"])
        self.assertIn("m_ApplyRootMotion: 0", b["990200011"])
        self.assertIn("owner: {fileID: 6140675970225835232}", self.player)
        self.assertIn("airborneMaterial: {fileID: 13400000, guid: b72d102766b9d0a488741f35d61713c5", self.player)

    def test_separate_item_actions_and_hold_have_one_dispatch_path(self):
        movement = read("Assets/Scripts/Behaviors/PlayerActionsBehaviour.cs")
        interactor = read("Assets/Scripts/DemoGameplay/Player/PlayerInteractor.cs")
        cube = read("Assets/Scripts/DemoGameplay/Interactables/PushableObject.cs")
        torch = read("Assets/Scripts/DemoGameplay/Interactables/TorchInteractable.cs")
        self.assertNotIn("IsHeld(GameplayAction.Interact)", movement)
        self.assertNotIn("TryPush(", movement + cube)
        self.assertNotIn("TryPull(", movement + cube)
        self.assertIn("IsHeld(GameplayAction.Glove)", interactor)
        self.assertIn("TryConsumePress(GameplayAction.Lamp)", interactor)
        self.assertIn("Resolve(GameplayAction action, out IInteractable target)", interactor)
        self.assertNotIn("Context.Release", interactor)
        self.assertIn("!player.IsGloveActionHeld", cube)
        router = blocks(self.player)["990100001"]
        self.assertIn("gloveKey: 101", router)
        self.assertIn("lampKey: 114", router)
        self.assertIn("gloveButton: 331", router)
        self.assertIn("lampButton: 333", router)
        self.assertIn("radarKey: 116", router)
        self.assertIn("radarButton: 336", router)
        self.assertIn("TryGetWorldPrompt", interactor)
        presentation = read("Assets/Scripts/DemoGameplay/Player/PlayerActionPresentation.cs")
        self.assertNotIn("360f", presentation)
        self.assertNotIn("Slice(", presentation)
        self.assertIn("player.IsGrippingCube(this)", cube)
        self.assertIn("HasToolType(ToolType.Lamp)", torch)
        for direction in ("Down", "Up", "Left", "Right"):
            clip = read("Assets/Addressables/CharacterAssets/NaikaElf/Animation/NaikaReach" + direction + ".anim")
            self.assertIn("0c3b3977064ff4e41a075d3d89bdeb69", clip)
            self.assertNotIn("ca4c89244f72dfb4d9551e7421b0a3cf", clip)

    def test_new_script_guids_resolve(self):
        for path, guid in (
            ("Assets/Scripts/DemoGameplay/Player/PlayerActionPresentation.cs", "348d02d4f03b437c9ca2922816bad12a"),
            ("Assets/Scripts/DemoGameplay/World/PlanarCollisionProbe.cs", "96605126cb864773a5fef957397b344d")):
            self.assertTrue((ROOT / path).is_file())
            self.assertIn("guid: " + guid, read(path + ".meta"))

    def test_complete_glove_assets(self):
        from PIL import Image
        path = RESOURCE + "Prefabs/DynamicItems/GlovePickup.prefab"
        pickup = read(path)
        b = blocks(pickup)
        self.assertIn("toolType: 3", b["7106005"])
        self.assertIn("worldVisualRoot: {fileID: 7106010}", b["7106005"])
        self.assertIn("pickupCollider: {fileID: 7106003}", b["7106005"])
        self.assertIn("m_IsTrigger: 1", b["7106003"])
        self.assertEqual(pickup.count("guid: aa584fbee541324448dd18d8409c7a41"), 1)
        for ref in re.findall(r"\{fileID: (\d+)\}", pickup):
            self.assertTrue(ref == "0" or ref in b, "Dangling Glove reference: " + ref)
        icon = "Assets/Resources/Inventory/Icons/Glove.png"
        with Image.open(ROOT/icon) as image:
            self.assertEqual(image.mode, "RGBA")
            alpha = image.getchannel("A")
            self.assertEqual(alpha.getextrema(), (0, 255))
            self.assertGreater(alpha.histogram()[0], image.width * image.height * .15)
        self.assertEqual((ROOT/icon).read_bytes(), (ROOT/"Assets/Addressables/ItemsArt/Glove_Source.png").read_bytes())
        self.assertIn("f7e6a9dff7404a7882f6e8e8bc5c56a0", pickup)
        self.assertIn("f7e6a9dff7404a7882f6e8e8bc5c56a0", self.player)
        self.assertIn("spritePixelsToUnits: 1280", read(icon + ".meta"))
        chest = read(RESOURCE + "Prefabs/DynamicItems/GloveChest.prefab")
        self.assertIn("guid: 6471c03efbfd7364480977380cbcef6d", chest)
        self.assertIn("propertyPath: rewardType\n      value: 3", chest)

    def test_no_duplicate_prefab_file_ids(self):
        for asset in (self.player, self.cube):
            ids = re.findall(r"(?m)^--- !u!\d+ &(\d+)", asset)
            self.assertEqual(len(ids), len(set(ids)))
            known = set(ids)
            for ref in re.findall(r"\{fileID: (\d+)\}", asset):
                self.assertTrue(ref == "0" or ref in known, "Dangling local fileID: " + ref)

    def test_cube_collider_and_transform_sync(self):
        self.assertIn("pushCollider: {fileID: 8084155444235025093}", self.cube)
        self.assertIn("pullSpeed: 1.05", self.cube)
        self.assertIn("requireGroundSupport: 1", self.cube)
        self.assertIn("OwnershipTransfer: 1", self.cube)
        self.assertIn("InterpolateLerpSpeed: 12", self.cube)
        self.assertIn("dragLoop: {fileID: 8300000, guid: f4dea91ddf340b546b6bfbebdcc18e9b", self.cube)

    def test_chest_uses_physical_fx(self):
        text = read(RESOURCE + "Prefabs/DynamicItems/Chest_Interactable.prefab")
        self.assertIn("openSound: {fileID: 8300000, guid: d0caf6f03d554761bb0122ea51a5e6dc", text)
        self.assertNotIn("896f5109c11130849ad8cd0362119e83", text)
        self.assertIn("openSoundGain: 0.35", text)
        self.assertIn("OutputAudioMixerGroup: {fileID: 8446176118346114079", text)

    def test_scene_door_audio_and_key_exception(self):
        doors = [b for b in self.scene_blocks.values() if "puzzleSolvedJingle:" in b]
        self.assertEqual(len(doors), 4)
        for door in doors:
            go = re.search(r"m_GameObject: \{fileID: (\d+)\}", door)[1]
            name = re.search(r"m_Name: (.*)", self.scene_blocks[go])[1]
            self.assertIn("playPuzzleJingle: " + ("0" if name == "KeyDoor1" else "1"), door)
            self.assertIn("df7dcd6b492846839e38acd95718865e", door)
            self.assertIn("unlockGain: 0.35", door)
            self.assertIn("puzzleVolume: 0.3", door)
            for field, group in (("doorAudioSource", "8446176118346114079"), ("puzzleJingleAudioSource", "-4803728515881825169")):
                source = re.search(field + r": \{fileID: (\d+)\}", door)[1]
                self.assertIn("OutputAudioMixerGroup: {fileID: " + group, self.scene_blocks[source])
        self.assertIn("allowManualInteract: 0", self.scene)

    def test_scene_preserves_preexisting_user_changes(self):
        # The user edited Orgate after the original polish checkpoint. This
        # corrective pass does not edit the scene: compare to its own baseline.
        current_before = ROOT / "Temp/GameplayPolish/Orgate.regression-before.unity"
        if current_before.exists():
            self.assertEqual(current_before.read_text(encoding="utf-8-sig"), self.scene)
            return
        before = ROOT / "Temp/GameplayPolish/Orgate.before.unity"
        if not before.exists(): self.skipTest("Original session snapshot not available")
        old = blocks(before.read_text(encoding="utf-8-sig"))
        self.assertEqual(set(old), set(self.scene_blocks))
        allowed = {"263862707", "263862708", "263862709", "888595601", "888595602", "888595603",
                   "921073199", "921073200", "921073201", "1566892688", "1566892689", "1566892690"}
        for key in old.keys() - allowed:
            self.assertEqual(old[key], self.scene_blocks[key], "Unrelated scene change: " + key)

    def test_archetype_speeds_and_exceptions(self):
        for name, fire, flee in (("Spider_Brown", 1.25, 1.2), ("Spider_RedBlack", 1.45, 1.3),
                                 ("Spider_Green", 1.9, 1.8), ("SpiderEnemy", 1.25, 1.2)):
            text = read(RESOURCE + "Prefabs/Enemies/" + name + ".prefab")
            self.assertIn("fireAvoidSpeed: " + str(fire), text)
            self.assertIn("fleeSpeed: " + str(flee), text)
            self.assertLess(flee, fire)
        for name in ("Spider_White", "Spider_Mother"):
            text = read(RESOURCE + "Prefabs/Enemies/" + name + ".prefab")
            self.assertIn("ignoreFire: 1", text)
            self.assertIn("fleeAtLowHealth: 0", text)
        red = read(RESOURCE + "Prefabs/Enemies/Spider_RedBlack.prefab")
        self.assertIn("statusHitsRequired: 3", red)
        self.assertIn("appliedStatusDuration: 4", red)

    def test_new_audio_pcm_headroom_and_duration(self):
        for path, duration in (("Assets/Audio/FX/Puzzles/Chest_Open_Wood_02.wav", .82),
                               ("Assets/Audio/Music/Puzzle_Resolve_02.wav", 1.42)):
            with wave.open(str(ROOT/path), "rb") as wav:
                self.assertEqual((wav.getnchannels(), wav.getsampwidth(), wav.getframerate()), (1, 2, 44100))
                self.assertAlmostEqual(wav.getnframes()/wav.getframerate(), duration, places=2)
                raw = wav.readframes(wav.getnframes())
                samples = struct.unpack("<%dh" % (len(raw)//2), raw)
                self.assertLess(max(abs(x) for x in samples), 18023)
                self.assertEqual((samples[0], samples[-1]), (0, 0))
            self.assertIn("normalize: 0", read(path + ".meta"))


    def test_chest_rewards_are_persistent_world_pickups(self):
        chest = read("Assets/Scripts/DemoGameplay/Interactables/ChestInteractable.cs")
        pickup = read("Assets/Scripts/DemoGameplay/Tools/ToolPickup.cs")
        self.assertIn("CreatePersistentWorldReward", chest)
        self.assertIn("GetRewardSpawnPosition", chest)
        self.assertIn("MasterPlayChestEmergence", chest)
        self.assertNotIn("MasterTryAssignToHolder", chest)
        self.assertIn("appeared in front of the chest", chest)
        self.assertIn("ActivePickups", pickup)
        self.assertIn("RPC_PlayChestEmergence", pickup)
        self.assertIn("isEmerging", pickup)
        self.assertIn("visible && !isEmerging", pickup)

    def test_directional_jump_uses_live_air_input_without_launch_impulse(self):
        jump = read("Assets/Scripts/DemoGameplay/Player/PlayerJumpAbility.cs")
        fixed_update = jump.split("private void FixedUpdate()", 1)[1].split("private bool CanTravelAirborne", 1)[0]
        launch = jump.split("private void StartPhysicsJump", 1)[1].split("private void FinishJump", 1)[0]
        self.assertIn("movementController.ReadMovementInput();", fixed_update)
        self.assertIn("Vector3 steering = movementController.CurrentMoveDirection", fixed_update)
        self.assertIn("0f,", launch)
        self.assertIn("verticalVelocity", launch)
        self.assertIn("playerRigidbody.velocity = new Vector3(", launch)
        self.assertNotIn("IsHardPathBlocked(jumpDirection)", jump)

    def test_radar_builds_floor_map_and_dynamic_world_markers(self):
        display = read("Assets/Scripts/DemoGameplay/Player/PlayerMapDisplay.cs")
        minimap = read("Assets/Scripts/Utils/Minimap.cs")
        enemies = read("Assets/Scripts/DemoGameplay/Enemies/EnemyAIController.cs")
        chest = read("Assets/Scripts/DemoGameplay/Interactables/ChestInteractable.cs")
        pickup = read("Assets/Scripts/DemoGameplay/Tools/ToolPickup.cs")
        tag_manager = read("ProjectSettings/TagManager.asset")
        self.assertIn("RadarMapGeometry", tag_manager)
        self.assertIn("Mesh.CombineMeshes", display)
        self.assertIn("WorldToViewportPoint", display)
        self.assertIn("PlayerTargetRegistry.ActivePlayers", display)
        self.assertIn("EnemyAIController.ActiveEnemies", display)
        self.assertIn("ChestInteractable.ActiveChests", display)
        self.assertIn("ToolPickup.ActivePickups", display)
        self.assertIn("Quaternion.Euler(90f, 0f, 0f)", minimap)
        self.assertIn("ActiveEnemies", enemies)
        self.assertIn("ActiveChests", chest)
        self.assertIn("ActivePickups", pickup)

    def test_spider_damage_reaction_and_invulnerability(self):
        health = read("Assets/Scripts/DemoGameplay/Player/PlayerHealth.cs")
        feedback = read("Assets/Scripts/DemoGameplay/Player/PlayerDamageFeedback.cs")
        enemy = read("Assets/Scripts/DemoGameplay/Enemies/EnemyAIController.cs")
        sound = ROOT / "Assets/Resources/Audio/FX/Player_Hurt_Impact_01.wav"
        self.assertIn("damageInvulnerability = 1.1f", health)
        self.assertIn("DamageReceived", health)
        self.assertIn("RPC_PlayDamageReaction", health)
        self.assertIn("PlayerDamageFeedback", health)
        self.assertIn("MasterTakeDamage(attackDamage)", enemy)
        self.assertIn("PlanarDistance", enemy)
        self.assertIn("forceRenderingOff", feedback)
        self.assertIn("PlayOneShot", feedback)
        self.assertTrue(sound.is_file())
        with wave.open(str(sound), "rb") as wav:
            self.assertEqual((wav.getnchannels(), wav.getsampwidth(), wav.getframerate()), (1, 2, 44100))
            self.assertGreater(wav.getnframes() / wav.getframerate(), 0.15)
            self.assertLess(wav.getnframes() / wav.getframerate(), 0.5)

    def test_new_damage_feedback_script_guid_resolves(self):
        script = "Assets/Scripts/DemoGameplay/Player/PlayerDamageFeedback.cs"
        meta = read(script + ".meta")
        guid = re.search(r"guid: ([0-9a-f]{32})", meta)[1]
        self.assertTrue((ROOT / script).is_file())
        self.assertEqual(len(guid), 32)

    def test_ui_symbol_not_literal_space_and_single_overlay(self):
        text = read("Assets/Scripts/DemoGameplay/Player/PlayerToolUI.cs")
        self.assertIn("slot.actionPrompt.gameObject.SetActive(!space)", text)
        self.assertIn("slot.spacebar.SetActive(space)", text)
        self.assertIn("pixelsPerUnit", text)
        self.assertEqual(text.count('new GameObject(\n                "InventoryActionPrompts"'), 1)
        self.assertNotIn('"SPACE"', text)
        self.assertNotIn("BTN0", read("Assets/Scripts/DemoGameplay/Player/GameplayInputRouter.cs"))

if __name__ == "__main__":
    unittest.main(verbosity=2)
