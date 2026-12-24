using System;
using System.Collections.Generic;
using MelonLoader;
using SyncLib.Items;
using UnityEngine;
using Il2Cpp;
using Il2CppAlta;
using Il2CppAlta.Crafting;
using Il2CppAlta.Networking;
using Il2CppAlta.Pages;
using Object = UnityEngine.Object;

namespace SyncLib.Crafting
{
    public sealed class WorkbenchStage
    {
        public uint IngredientPrefabHash;
        public Mesh Mesh;
        public Mesh CollisionMesh;
        public SerializedTransform Pose = Bench.Pose(Vector3.zero, Quaternion.identity, Vector3.one);
        public int Level;
        public NailSettings Nails;
        public string MaterialRequirement;
        public int ResultPartHash;
        public float FailureHealth = 3f;
    }

    public sealed class WorkbenchRecipeDefinition
    {
        public string Key;
        public string PagePrefabName;
        public NetworkPrefab Result;
        public Glyph ResultGlyph;
        public WorkbenchStage[] Stages;
        public SerializedTransform SpawnOffset = Bench.Pose(new Vector3(0f, 0.35f, 0f), Quaternion.identity, Vector3.one);
    }

    public sealed class RegisteredWorkbenchRecipe
    {
        public string ModId { get; internal set; }
        public string Key { get; internal set; }
        public string Descriptor { get; internal set; }
        public GenericCraftingRecipe Recipe { get; internal set; }
        public uint RecipeHash { get { return Recipe.Hash; } }
        public NetworkPrefab Page { get; internal set; }
        public NetworkPrefab Result { get; internal set; }

        internal string Version;
        internal string Mine;
        internal Glyph Glyph;
        internal List<GenericCraftingPieceDefinition> Pieces;
        internal List<string> Materials;
        internal bool Active;
    }

    public static class WorkbenchRecipeRegistry
    {
        static readonly List<RegisteredWorkbenchRecipe> Known = new List<RegisteredWorkbenchRecipe>();

        public static IReadOnlyList<RegisteredWorkbenchRecipe> RegisteredEntries
        {
            get { return Known.FindAll(e => e.Active).AsReadOnly(); }
        }

        internal static Dictionary<uint, string> Report()
        {
            Dictionary<uint, string> d = new Dictionary<uint, string>();
            foreach (RegisteredWorkbenchRecipe e in Known) if (e.Active) d[e.RecipeHash] = e.Descriptor;
            return d;
        }

        internal static List<string> Missing(HashRegistryFile server)
        {
            List<string> list = new List<string>();
            if (server == null || server.CraftingProtocolVersion != 1) return list;
            foreach (ModHashRegistry m in server.Mods)
                foreach (string key in m.RecipeHashes.Keys)
                    if (!Known.Exists(e => e.Active && e.ModId == m.ModId && e.Key == key)) list.Add(m.ModId + ": " + key);
            return list;
        }

        public static RegisteredWorkbenchRecipe Register(MelonMod owner, WorkbenchRecipeDefinition definition)
        {
            if (owner == null) throw new ArgumentNullException("owner");
            if (definition == null) throw new ArgumentNullException("definition");
            if (!NetworkPrefabRegistry.Registering) throw new InvalidOperationException("Register workbench recipes inside NetworkPrefabRegistry.RegisterPrefabs, after their result prefab");
            Text(definition.Key, "recipe key", 1);
            Text(definition.PagePrefabName, "page prefab name", 3);
            string modId = owner.Info.Name + "." + owner.Info.Author;
            string theirs;
            uint hash = Approved(modId, definition.Key, out theirs);

            NetworkPrefab result = definition.Result;
            Pickup pickup = result == null ? null : Plat.Get<Pickup>(result);
            if (pickup == null || pickup.Item == null || !Plat.Same(pickup.Item.Prefab, result)) throw new InvalidOperationException("Workbench result must be a registered native pickup/item");
            if (!NetworkPrefabRegistry.IsRegistered(result)) throw new InvalidOperationException("Register the result prefab before its workbench recipe");
            Glyph glyph = definition.ResultGlyph != null ? definition.ResultGlyph : pickup.Item.Glyph;
            if (glyph == null || !Plat.Same(Bench.Value<Glyph>(glyph.Hash), glyph)) throw new InvalidOperationException("Workbench result needs a registered native glyph for its recipe card");
            if (definition.SpawnOffset == null) throw new ArgumentException("Missing result spawn offset");

            List<GenericCraftingPieceDefinition> sources = Sources(definition);
            string mine = Fingerprint.Create(definition, sources, glyph);
            RegisteredWorkbenchRecipe entry = Known.Find(e => e.ModId == modId && e.Key == definition.Key);
            if (entry != null)
            {
                if (entry.Mine != mine) throw new InvalidOperationException("An immutable workbench recipe key cannot change during this process: " + definition.Key);
                if (entry.Active) return entry;
                entry.Result = result;
                entry.Descriptor = Agree(modId, definition.Key, owner.Info.Version, mine, theirs);
                if (!NetworkPrefabRegistry.IsRegistered(entry.Page)) throw new InvalidOperationException("SyncLib refused recipe page " + definition.PagePrefabName);
                Activate(entry, hash);
                return entry;
            }

            string descriptor = Agree(modId, definition.Key, owner.Info.Version, mine, theirs);
            foreach (GenericCraftingRecipe r in Bench.Values<GenericCraftingRecipe>())
                if (r.ResultHash == result.Hash) throw new InvalidOperationException("A native workbench recipe already owns result " + result.name);

            entry = new RegisteredWorkbenchRecipe();
            entry.ModId = modId;
            entry.Key = definition.Key;
            entry.Version = owner.Info.Version;
            entry.Mine = mine;
            entry.Descriptor = descriptor;
            entry.Result = result;
            entry.Glyph = glyph;
            entry.Pieces = new List<GenericCraftingPieceDefinition>();
            entry.Materials = new List<string>();
            for (int i = 0; i < sources.Count; i++)
            {
                entry.Pieces.Add(Bench.Piece(definition.Stages[i], sources[i], i, definition.Key));
                entry.Materials.Add(definition.Stages[i].MaterialRequirement);
            }
            entry.Recipe = Bench.Recipe("SyncLib Workbench - " + modId + " - " + definition.Key, entry.Pieces, definition.SpawnOffset);

            GameObject copy = Bench.PageCopy(definition.PagePrefabName);
            NetworkPrefab page = NetworkPrefabRegistry.RegisterCustomPrefab(owner, copy, definition.PagePrefabName);
            if (page == null)
            {
                Object.Destroy(copy);
                throw new InvalidOperationException("SyncLib refused recipe page " + definition.PagePrefabName);
            }
            Bench.FinishPage(page);
            entry.Page = page;
            Activate(entry, hash);
            Known.Add(entry);
            Core.Log("workbench recipe " + definition.Key + " of " + modId + ": recipe " + hash + ", page " + page.Hash + ", makes " + result.name + " in " + entry.Pieces.Count + " parts, " + (mine == theirs ? "same layout as the server" : "server's layout number used (same mod version)"));
            return entry;
        }

        internal static void Again()
        {
            foreach (RegisteredWorkbenchRecipe e in Known)
            {
                if (e.Active) continue;
                try
                {
                    string theirs;
                    uint hash;
                    if (!Find(e.ModId, e.Key, out hash, out theirs)) continue;
                    if (!NetworkPrefabRegistry.IsRegistered(e.Page) || !NetworkPrefabRegistry.IsRegistered(e.Result)) continue;
                    e.Descriptor = Agree(e.ModId, e.Key, e.Version, e.Mine, theirs);
                    Activate(e, hash);
                    Core.Log("workbench recipe " + e.Key + " is back as recipe " + hash + ", page " + e.Page.Hash);
                }
                catch (Exception x)
                {
                    Core.Error("[FROM: '" + e.ModId + "'] workbench recipe " + e.Key + ": " + x.Message);
                }
            }
        }

        internal static void Clear()
        {
            bool any = false;
            foreach (RegisteredWorkbenchRecipe e in Known)
            {
                if (!e.Active) continue;
                e.Active = false;
                any = true;
                Bench.RemoveValue(e.Recipe);
            }
            if (any) Bench.ForgetResults();
        }

        static void Activate(RegisteredWorkbenchRecipe e, uint hash)
        {
            GenericCraftingRecipe there = Bench.Value<GenericCraftingRecipe>(hash);
            if (there != null && !Plat.Same(there, e.Recipe)) throw new InvalidOperationException("Invalid or occupied workbench recipe hash " + hash);
            Bench.Number(e.Recipe, hash, e.Result.Hash);
            if (there == null) Bench.AddValue(e.Recipe);
            e.Active = true;
            try
            {
                Bench.ForgetResults();
                Bench.SetItemGlyph(Plat.Get<Pickup>(e.Result).Item, e.Glyph);
                Hook(typeof(PaperPageInstance), "MarkAsDuplicate", "Marked", ref _pages);
                if (e.Materials.Exists(m => !string.IsNullOrEmpty(m))) Hook(typeof(GenericCraftingPiece), "AcceptsComponent", "Accepts", ref _materials);
            }
            catch (Exception)
            {
                e.Active = false;
                Bench.RemoveValue(e.Recipe);
                Bench.ForgetResults();
                throw;
            }
        }

        static bool _pages, _materials;

        static void Hook(Type type, string method, string mine, ref bool done)
        {
            if (done) return;
            System.Reflection.MethodInfo target = HarmonyLib.AccessTools.Method(type, method);
            if (target == null) throw new MissingMethodException(type.Name, method);
            SyncLib.instance.HarmonyInstance.Patch(target, null, new HarmonyLib.HarmonyMethod(typeof(WorkbenchRecipeRegistry), mine));
            done = true;
        }

        static void Marked(PaperPageInstance __instance, bool isDuplicate)
        {
            if (isDuplicate || NetworkSceneManager.IsServer) return;
            try
            {
                NetworkEntity entity = Plat.Get<NetworkEntity>(__instance);
                NetworkPrefab prefab = entity == null ? null : entity.Prefab;
                if (prefab == null) return;
                uint hash = prefab.Hash;
                if (Known.Exists(e => e.Active && e.Page.Hash == hash)) Bench.LetGrab(__instance);
            }
            catch (Exception e)
            {
                Core.Error("recipe page: " + e);
            }
        }

        static void Accepts(GenericCraftingPiece __instance, GenericCraftingComponent component, ref bool __result)
        {
            if (!__result) return;
            GenericCraftingPieceDefinition d = Bench.Definition(__instance);
            if (d == null) return;
            foreach (RegisteredWorkbenchRecipe e in Known)
            {
                for (int i = 0; i < e.Pieces.Count; i++)
                {
                    if (string.IsNullOrEmpty(e.Materials[i]) || !Bench.Same(e.Pieces[i], d)) continue;
                    __result = component != null && component.Material != null && Compact(component.Material.name) == Compact(e.Materials[i]);
                    return;
                }
            }
        }

        internal static string Compact(string s)
        {
            return (s ?? "").Replace(" ", "").Replace("_", "").ToLowerInvariant();
        }

        static List<GenericCraftingPieceDefinition> Sources(WorkbenchRecipeDefinition definition)
        {
            WorkbenchStage[] stages = definition.Stages;
            if (stages == null || stages.Length == 0 || stages.Length > 128) throw new ArgumentException("Workbench recipes need 1..128 stages");
            List<GenericCraftingPieceDefinition> list = new List<GenericCraftingPieceDefinition>();
            for (int i = 0; i < stages.Length; i++)
            {
                WorkbenchStage s = stages[i];
                if (s == null) throw new ArgumentException("Null workbench stage " + i);
                if (s.Pose == null) throw new ArgumentException("Missing stage " + i);
                Readable(s.Mesh, "stage " + i + " mesh");
                if (s.CollisionMesh != null) Readable(s.CollisionMesh, "stage " + i + " collision mesh");
                GenericCraftingPieceDefinition from = Bench.Template(s.IngredientPrefabHash);
                if (from == null) throw new ArgumentException("Ingredient #" + s.IngredientPrefabHash + " must have a native workbench source and glyph");
                list.Add(from);
            }
            return list;
        }

        static void Readable(Mesh mesh, string label)
        {
            if (mesh == null || !mesh.isReadable || mesh.vertexCount < 3 || mesh.subMeshCount < 1) throw new ArgumentException(label + " must be a readable triangle mesh");
        }

        static void Text(string value, string label, int least)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < least || value.Length > 160) throw new ArgumentException("Invalid " + label);
        }

        static bool Find(string modId, string key, out uint hash, out string descriptor)
        {
            hash = 0;
            descriptor = null;
            HashRegistryFile reg = NetworkPrefabRegistry.ServerRegistry;
            if (reg == null || reg.CraftingProtocolVersion != 1) return false;
            int n;
            ModHashRegistry m = reg.Mods.Find(x => x.ModId == modId);
            if (m == null || !m.RecipeHashes.TryGetValue(key, out n) || !m.RecipeDescriptors.TryGetValue(key, out descriptor)) return false;
            if (n <= 0 || n >= 65535) return false;
            hash = (uint)n;
            return true;
        }

        static uint Approved(string modId, string key, out string descriptor)
        {
            uint hash;
            if (!Find(modId, key, out hash, out descriptor)) throw new InvalidOperationException("Server did not approve crafting recipe '" + key + "'; update both server and client mods");
            return hash;
        }

        static string Agree(string modId, string key, string version, string mine, string theirs)
        {
            if (mine == theirs) return mine;
            ModHashRegistry m = NetworkPrefabRegistry.ServerRegistry.Mods.Find(x => x.ModId == modId);
            if (m != null && m.LastKnownVersion == version) return theirs;
            throw new InvalidOperationException("the server has another version of '" + key + "' (" + (m == null ? "?" : m.LastKnownVersion) + ", this one is " + version + "); update both server and client mods");
        }
    }
}
