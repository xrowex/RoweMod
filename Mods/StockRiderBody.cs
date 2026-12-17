using System;
using System.Collections.Generic;
using Il2CppMashBox.Character.Scripts;
using rowemod.Utils;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace rowemod.Mods
{
    // Repair only the missing references in the built-in pro roster. Keep native
    // outfit assembly, bone binding and clothing occlusion in charge of the model.
    internal static class StockRiderBody
    {
        private const string BodyKey = "Human_Body_MG_01_Null";
        private static readonly Dictionary<CharacterData, (GameObject original, GameObject replacement)> repairs = new();
        private static readonly List<Material> materials = new();
        private static GameObject templates;
        private static Mesh shortSleeves, longSleeves, jumpsuit;
        private static AsyncOperationHandle<GameObject> load;
        private static bool requested, complete;
        private static float retryAt;
        private static CustomCharacterManager pending;
        private static float pendingUntil;

        internal static void OnSceneChanged()
        {
            pending = null;
            complete = false;
            retryAt = 0;
        }

        internal static void Update()
        {
            if ((complete && ReferenceEquals(pending, null)) || Time.unscaledTime < retryAt) return;
            try
            {
                if (complete)
                {
                    TryFinishInitialEquip();
                    return;
                }
                if (!requested)
                {
                    retryAt = Time.unscaledTime + .5f;
                    if (!Main.playableSceneLoaded && !SceneManager.GetSceneByName("MainMenu").isLoaded) return;
                    load = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.Object)BodyKey);
                    requested = true;
                    retryAt = 0;
                    return;
                }
                if (!load.IsDone) return;
                complete = true;
                if (load.Status != AsyncOperationStatus.Succeeded || load.Result == null)
                {
                    Log.Warning("[StockRider] Default body unavailable. Leaving game outfits unchanged.");
                    return;
                }
                Apply(load.Result);
            }
            catch (Exception ex)
            {
                complete = true;
                pending = null;
                Log.Warning("[StockRider] " + ex.Message);
            }
        }

        private static void Apply(GameObject body)
        {
            int count = 0;
            foreach (var data in Resources.FindObjectsOfTypeAll<CharacterData>())
            {
                if (data == null || data.IsCustomCharacter || data._shirt == null ||
                    data._bust == null || repairs.ContainsKey(data) || !NeedsBody(data)) continue;
                var bust = data._bust.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (bust == null || bust.sharedMaterial == null ||
                    !bust.sharedMaterial.HasProperty("_BaseColorMap") ||
                    bust.sharedMaterial.GetTexture("_BaseColorMap") == null) continue;

                // These riders have a combined head/body atlas. Use an independent
                // material so the native equip shader pass cannot modify the head.
                if (templates == null)
                {
                    templates = new GameObject("RoweMod Stock Bodies");
                    templates.SetActive(false);
                    templates.hideFlags = HideFlags.HideAndDontSave;
                    Object.DontDestroyOnLoad(templates);
                }
                var model = Object.Instantiate(body, templates.transform, false);
                model.name = body.name;
                var skin = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (skin == null) { Object.Destroy(model); continue; }
                var material = new Material(bust.sharedMaterial);
                materials.Add(material);
                skin.sharedMaterial = material;
                skin.sharedMesh = VisibleSkin(skin.sharedMesh, data.name);
                repairs.Add(data, (data._body, model));
                data._body = model;
                count++;
            }
            if (count == 0) return;
            Log.Msg($"[StockRider] Restored {count} stock body references.");
            // Handle a stock selection which finished equipping before the asset loaded.
            foreach (var manager in Object.FindObjectsOfType<CustomCharacterManager>())
            {
                if (manager == null || !manager.IsLocalCharacterManager || manager._characterData == null ||
                    !repairs.ContainsKey(manager._characterData)) continue;
                pending = manager;
                pendingUntil = Time.unscaledTime + 5f;
                TryFinishInitialEquip();
                break;
            }
        }

        private static void TryFinishInitialEquip()
        {
            var manager = pending;
            pending = null;
            if (manager == null || !manager.IsLocalCharacterManager || manager._characterData == null ||
                !repairs.TryGetValue(manager._characterData, out var pair)) return;
            var slot = manager._body;
            if (slot == null || slot._isBusyEquipping)
            {
                if (Time.unscaledTime < pendingUntil)
                {
                    pending = manager;
                    retryAt = Time.unscaledTime + .1f;
                }
                return;
            }
            if (slot._go == null || (pair.original != null && slot._go.name == pair.original.name))
                slot.Equip(pair.replacement);
        }

        // No body occlusion masks ship on this addressable. Keep the exposed skin
        // in its bind pose without altering weights, UVs or the game's shared mesh.
        private static Mesh VisibleSkin(Mesh source, string rider)
        {
            if (source == null || !source.isReadable || source.subMeshCount != 1 ||
                source.name != "SM_Body_01_Mesh" || source.vertexCount != 12541) return source;
            bool suit = rider == "Burns_CharacterData";
            bool longSleeve = rider is "Bruno_CharacterData" or "Dan_CharacterData";
            var cached = suit ? jumpsuit : longSleeve ? longSleeves : shortSleeves;
            if (cached != null) return cached;
            var bounds = source.bounds;
            if (bounds.extents.x < .54f || bounds.extents.x > .58f || bounds.max.y < 1.4f ||
                bounds.max.y > 1.55f) return source;
            var vertices = source.vertices;
            var visible = new bool[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                float side = Mathf.Abs(v.x);
                visible[i] = side > (suit ? .32f : longSleeve ? .395f : .205f) ||
                    (v.y > (suit ? 1.19f : 1.31f) && side < .135f);
            }
            var triangles = source.triangles;
            var kept = new List<int>(triangles.Length);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                if (!visible[a] && !visible[b] && !visible[c]) continue;
                kept.Add(a);
                kept.Add(b);
                kept.Add(c);
            }
            var result = Object.Instantiate(source);
            result.triangles = kept.ToArray();
            if (suit) jumpsuit = result;
            else if (longSleeve) longSleeves = result;
            else shortSleeves = result;
            return result;
        }

        private static bool NeedsBody(CharacterData data)
        {
            if (data._body == null)
                return data.name is "Bruno_CharacterData" or "Burns_CharacterData" or "Chase_CharacterData" or
                    "Corey_CharacterData" or "Dak_CharacterData" or "Dan_CharacterData" or
                    "Max_CharacterData" or "Ryan_CharacterData" or "Sean_CharacterData";
            if (data.name != "Devon_CharacterData" || data._body.name != "Devon_Body_Variant") return false;
            var renderer = data._body.GetComponentInChildren<SkinnedMeshRenderer>(true);
            return renderer != null && renderer.sharedMaterial != null &&
                renderer.sharedMaterial.name == "DefaultHDMaterial";
        }

        internal static void Release()
        {
            if (!requested) return;
            try
            {
                foreach (var pair in repairs)
                    if (pair.Key != null && pair.Key._body == pair.Value.replacement)
                        pair.Key._body = pair.Value.original;
                repairs.Clear();
                if (templates != null) Object.Destroy(templates);
                foreach (var material in materials) Object.Destroy(material);
                materials.Clear();
                if (shortSleeves != null) Object.Destroy(shortSleeves);
                if (longSleeves != null) Object.Destroy(longSleeves);
                if (jumpsuit != null) Object.Destroy(jumpsuit);
                if (load.IsValid()) Addressables.Release<GameObject>(load);
            }
            catch (Exception ex) { Log.Warning("[StockRider] Cleanup: " + ex.Message); }
            requested = false;
            OnSceneChanged();
        }
    }
}