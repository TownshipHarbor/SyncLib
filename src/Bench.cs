using System;
using System.Collections.Generic;
using SyncLib.Crafting;
using UnityEngine;
using Il2Cpp;
using Il2CppAlta;
using Il2CppAlta.Crafting;
using Il2CppAlta.Inventory;
using Il2CppAlta.Networking;
using Il2CppAlta.Pages;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object = UnityEngine.Object;

namespace SyncLib
{
    internal static class Bench
    {
        const uint Paper = 37066;

        static List<GenericCraftingPieceDefinition> _templates;
        static SerializedTransform _pose;
        static GameObject _staging;

        internal static void Prepare()
        {
            List<GenericCraftingRecipe> recipes = Values<GenericCraftingRecipe>();
            recipes.Sort((a, b) => a.Hash.CompareTo(b.Hash));
            List<GenericCraftingPieceDefinition> list = new List<GenericCraftingPieceDefinition>();
            foreach (GenericCraftingRecipe r in recipes)
            {
                List<GenericCraftingPieceDefinition> pieces = PiecesOf(r);
                List<KeyValuePair<int, GenericCraftingPieceDefinition>> order = new List<KeyValuePair<int, GenericCraftingPieceDefinition>>();
                foreach (GenericCraftingPieceDefinition p in pieces) if (p != null && p.source != null && p.mesh != null && p.nailSettings != null) order.Add(new KeyValuePair<int, GenericCraftingPieceDefinition>(p.hash, p));
                for (int i = 1; i < order.Count; i++)
                    for (int k = i; k > 0 && order[k - 1].Key > order[k].Key; k--)
                    {
                        KeyValuePair<int, GenericCraftingPieceDefinition> t = order[k];
                        order[k] = order[k - 1];
                        order[k - 1] = t;
                    }
                foreach (KeyValuePair<int, GenericCraftingPieceDefinition> kv in order) list.Add(kv.Value);
            }
            _templates = list;
            Core.Log("this server has workbench recipes; read " + recipes.Count + " of the game's own (" + list.Count + " parts)");
        }

        static List<GenericCraftingPieceDefinition> PiecesOf(GenericCraftingRecipe r)
        {
            List<GenericCraftingPieceDefinition> list = new List<GenericCraftingPieceDefinition>();
            var pieces = r.Pieces;
            if (pieces != null) for (int i = 0; i < pieces.Length; i++) list.Add(pieces[i]);
            return list;
        }

        internal static GenericCraftingPieceDefinition Template(uint ingredient)
        {
            if (_templates == null) return null;
            foreach (GenericCraftingPieceDefinition d in _templates)
            {
                if (d.source.prefabHash != ingredient) continue;
                NetworkPrefab p = d.source.Prefab;
                if (p == null || p.Hash != ingredient) continue;
                return Plat.Get<GenericCraftingComponent>(p) == null || d.source.Glyph == null ? null : d;
            }
            return null;
        }

        internal static SerializedTransform Pose(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (_pose == null)
            {
                foreach (GenericCraftingRecipe r in Values<GenericCraftingRecipe>())
                {
                    _pose = r.SpawnOffset;
                    if (_pose != null) break;
                }
                if (_pose == null) throw new InvalidOperationException("workbench stages can be made once the game has loaded its recipes");
            }
            SerializedTransform t = Plat.Clone(_pose);
            t.position = position;
            t.rotation = rotation;
            t.scale = scale;
            return t;
        }

        static SerializedTransform Copy(SerializedTransform t)
        {
            return Pose(t.position, t.rotation, t.scale);
        }

        internal static NailSettings NoNails(GenericCraftingPieceDefinition from)
        {
            NailSettings n = Plat.Clone(from.nailSettings);
            n.nails = Plat.Array(new List<SerializedTransform>());
            n.nailTime = 90f;
            n.nailDefinition = NailOf(n, from);
            n.progressHealth = 1f;
            n.maxDeviance = 45f;
            n.maxDamagePerHit = 0.3f;
            n.damageOverflowMultiplier = 0.2f;
            n.devianceMultiplier = 500f;
            n.devianceToDamage = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            n.progressToDevianceMultiplier = AnimationCurve.Linear(0f, 1f, 1f, 0.1f);
            n.damageSplitPerDot = AnimationCurve.EaseInOut(0.3f, 0f, 0.8f, 1f);
            return n;
        }

        internal static PooledObjectDefinition NailOf(NailSettings n, GenericCraftingPieceDefinition from)
        {
            return n.nailDefinition ?? from.nailSettings.nailDefinition ?? GenericCraftingSettings.GenericNailDefaultDefinition;
        }

        static NailSettings Nails(NailSettings n, GenericCraftingPieceDefinition from)
        {
            NailSettings c = Plat.Clone(n);
            List<SerializedTransform> at = new List<SerializedTransform>();
            var nails = n.nails;
            if (nails != null) for (int i = 0; i < nails.Length; i++) at.Add(Copy(nails[i]));
            c.nails = Plat.Array(at);
            c.nailDefinition = NailOf(n, from);
            return c;
        }

        static Mesh Keep(Mesh m)
        {
            Mesh c = Plat.As<Mesh>(Object.Instantiate((Object)m));
            c.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return c;
        }

        internal static GenericCraftingPieceDefinition Piece(WorkbenchStage s, GenericCraftingPieceDefinition from, int index, string key)
        {
            GenericCraftingPieceDefinition d = Plat.Clone(from);
            Mesh mesh = Keep(s.Mesh);
            mesh.name = key + " stage " + index;
            d.hash = index + 1;
            d.level = s.Level;
            d.mesh = mesh;
            d.collisionMesh = s.CollisionMesh == null ? mesh : Keep(s.CollisionMesh);
            d.position = Copy(s.Pose);
            d.failureHealth = s.FailureHealth;
            d.isCritical = false;
            d.resultHash = s.ResultPartHash;
            d.minChiselHitDamageToFall = 0.5f;
            d.nailSettings = Nails(s.Nails ?? NoNails(from), from);
            return d;
        }

        internal static GenericCraftingRecipe Recipe(string name, List<GenericCraftingPieceDefinition> pieces, SerializedTransform offset)
        {
            ScriptableObject so = ScriptableObject.CreateInstance(Il2CppType.Of<GenericCraftingRecipe>());
            GenericCraftingRecipe r = so == null ? null : so.TryCast<GenericCraftingRecipe>();
            if (r == null) throw new InvalidOperationException("the game did not make a new recipe");
            r.name = name;
            r.hideFlags = HideFlags.DontUnloadUnusedAsset;
            r.pieces = Plat.Array(pieces);
            r.spawnOffset = Copy(offset);
            r.uniqueGlyphs = Plat.Array(new List<Glyph.Positioning>());
            return r;
        }

        internal static void Number(GenericCraftingRecipe r, uint hash, uint result)
        {
            r.hash = (int)hash;
            r.resultHash = result;
        }

        internal static void SetItemGlyph(Item item, Glyph glyph)
        {
            item.glyph = glyph;
        }

        internal static GenericCraftingPieceDefinition Definition(GenericCraftingPiece p)
        {
            return p.definition;
        }

        internal static bool Same(GenericCraftingPieceDefinition a, GenericCraftingPieceDefinition b)
        {
            return a != null && b != null && a.Pointer == b.Pointer;
        }

        internal static GameObject PageCopy(string name)
        {
            NetworkPrefab paper;
            try { paper = PrefabManager.GetPrefab(Paper); }
            catch (Exception) { paper = null; }
            if (paper == null || Plat.Get<Pickup>(paper) == null || Plat.Get<PaperPageInstance>(paper) == null) throw new InvalidOperationException("the game's own recipe page #" + Paper + " is not there");
            if (_staging == null)
            {
                _staging = new GameObject("SyncLib workbench templates");
                _staging.SetActive(false);
                Object.DontDestroyOnLoad(_staging);
            }
            GameObject page = Plat.As<GameObject>(Object.Instantiate((Object)paper.gameObject, _staging.transform, false));
            page.name = name;
            foreach (NetworkRigidbody r in Plat.Here<NetworkRigidbody>(page.transform)) Object.DestroyImmediate(r);
            return page;
        }

        internal static void FinishPage(NetworkPrefab page)
        {
            List<NetworkRigidbody> bodies = Plat.Here<NetworkRigidbody>(page);
            if (bodies.Count != 1) throw new InvalidOperationException("a recipe page needs one network rigidbody and has " + bodies.Count);
            Pickup pickup = Plat.Get<Pickup>(page);
            PageInstance instance = Plat.Get<PaperPageInstance>(page);
            bodies[0].UpdateRigidbody();
            page.SaveMode = 0;
            HashSet<long> owned = new HashSet<long>();
            List<Collider> mine = new List<Collider>(), all = Plat.Children<Collider>(page, true);
            foreach (Collider c in all) owned.Add(Plat.Key(c));
            pickup.networkRigidbody = bodies[0];
            page.canBeSpawnedThroughCommand = true;
            var had = instance.colliders;
            if (had != null) for (int i = 0; i < had.Length; i++) if (had[i] != null && owned.Remove(Plat.Key(had[i]))) mine.Add(had[i]);
            if (mine.Count == 0) mine = all;
            instance.colliders = Plat.Array(mine);
            page.gameObject.SetActive(true);
        }

        internal static void LetGrab(PaperPageInstance page)
        {
            Pickup pickup = page.Pickup;
            if (pickup == null) return;
            Il2CppSystem.Reflection.MethodInfo m = Il2CppType.Of<PaperPageInstance>().GetMethod("OriginalInteractionFilter", (Il2CppSystem.Reflection.BindingFlags)52);
            if (m == null) throw new MissingMethodException("PaperPageInstance", "OriginalInteractionFilter");
            Il2CppSystem.Delegate d = Il2CppSystem.Delegate.CreateDelegate(Il2CppType.Of<InteractionFilter>(), page, m);
            pickup.remove_InteractionFilter(d.Cast<InteractionFilter>());
        }

        internal static void ForgetResults()
        {
            GenericCraftingRecipe.mappedResult = null;
        }

        internal static List<T> Values<T>() where T : HashedGeneralValue<T>
        {
            List<T> list = new List<T>();
            HashedGeneralValue<T>.CheckItems();
            var items = HashedGeneralValue<T>.items;
            if (items == null) return list;
            foreach (var kv in items) if (kv.Value != null) list.Add(kv.Value);
            return list;
        }

        internal static T Value<T>(uint hash) where T : HashedGeneralValue<T>
        {
            HashedGeneralValue<T>.CheckItems();
            var items = HashedGeneralValue<T>.items;
            return items != null && items.ContainsKey(hash) ? items[hash] : null;
        }

        internal static void AddValue<T>(T v) where T : HashedGeneralValue<T>
        {
            HashedGeneralValue<T>.items.Add(v.Hash, v);
            HashedGeneralValue<T>.itemsByName = null;
        }

        internal static void RemoveValue<T>(T v) where T : HashedGeneralValue<T>
        {
            uint hash = v.Hash;
            T now = Value<T>(hash);
            if (now == null || !Plat.Same(now, v)) return;
            HashedGeneralValue<T>.items.Remove(hash);
            HashedGeneralValue<T>.itemsByName = null;
        }

    }
}
