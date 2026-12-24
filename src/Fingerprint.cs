using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SyncLib.Crafting;
using UnityEngine;
using Il2CppAlta.Crafting;
using Il2CppAlta.Pages;

namespace SyncLib
{
    internal static class Fingerprint
    {
        const double Geometry = 10000.0;
        const double Settings = 100000.0;

        internal static string Create(WorkbenchRecipeDefinition d, List<GenericCraftingPieceDefinition> sources, Glyph glyph)
        {
            using (MemoryStream s = new MemoryStream())
            {
                using (BinaryWriter w = new BinaryWriter(s, Encoding.UTF8, true))
                {
                    w.Write("SyncLib.Workbench/1;geometry=1e-4;settings=1e-5");
                    w.Write(d.Key);
                    w.Write(d.PagePrefabName);
                    w.Write(d.Result.name);
                    w.Write(glyph.Hash);
                    Pose(w, d.SpawnOffset);
                    w.Write(d.Stages.Length);
                    for (int i = 0; i < d.Stages.Length; i++) Stage(w, d.Stages[i], sources[i]);
                }
                StringBuilder b = new StringBuilder();
                foreach (byte x in Sha.Hash(s.ToArray())) b.Append(x.ToString("X2"));
                return b.ToString();
            }
        }

        static void Stage(BinaryWriter w, WorkbenchStage s, GenericCraftingPieceDefinition from)
        {
            w.Write(s.IngredientPrefabHash);
            w.Write(s.Level);
            w.Write(s.ResultPartHash);
            Number(w, s.FailureHealth, Settings);
            w.Write(WorkbenchRecipeRegistry.Compact(s.MaterialRequirement));
            Pose(w, s.Pose);
            Shape(w, s.Mesh);
            Shape(w, s.CollisionMesh == null ? s.Mesh : s.CollisionMesh);
            w.Write((int)from.materialChannel);
            w.Write(from.defaultMaterial == null ? "" : from.defaultMaterial.name);
            w.Write(from.avoidsAtlasing);
            Nails(w, s.Nails ?? Bench.NoNails(from), from);
        }

        static void Number(BinaryWriter w, float value, double steps)
        {
            double n = Math.Round((double)value * steps, 0, MidpointRounding.AwayFromZero) / steps;
            w.Write(n == 0.0 ? 0.0 : n);
        }

        static void Vector(BinaryWriter w, Vector3 v)
        {
            Number(w, v.x, Geometry);
            Number(w, v.y, Geometry);
            Number(w, v.z, Geometry);
        }

        static void Pose(BinaryWriter w, SerializedTransform t)
        {
            Vector(w, t.position);
            Quaternion q = t.rotation;
            Number(w, q.x, Geometry);
            Number(w, q.y, Geometry);
            Number(w, q.z, Geometry);
            Number(w, q.w, Geometry);
            Vector(w, t.scale);
        }

        static void Shape(BinaryWriter w, Mesh m)
        {
            var vertices = m.vertices;
            w.Write(vertices.Length);
            for (int i = 0; i < vertices.Length; i++) Vector(w, vertices[i]);
            var normals = m.normals;
            w.Write(normals.Length);
            for (int i = 0; i < normals.Length; i++) Vector(w, normals[i]);
            var uv = m.uv;
            w.Write(uv.Length);
            for (int i = 0; i < uv.Length; i++)
            {
                Vector2 v = uv[i];
                Number(w, v.x, Geometry);
                Number(w, v.y, Geometry);
            }
            var colors = m.colors32;
            w.Write(colors.Length);
            for (int i = 0; i < colors.Length; i++)
            {
                Color32 c = colors[i];
                w.Write(c.r);
                w.Write(c.g);
                w.Write(c.b);
                w.Write(c.a);
            }
            int parts = m.subMeshCount;
            w.Write(parts);
            for (int p = 0; p < parts; p++)
            {
                w.Write((int)m.GetTopology(p));
                var indices = m.GetIndices(p);
                w.Write(indices.Length);
                for (int i = 0; i < indices.Length; i++) w.Write(indices[i]);
            }
        }

        static void Curve(BinaryWriter w, AnimationCurve c)
        {
            w.Write((int)c.preWrapMode);
            w.Write((int)c.postWrapMode);
            var keys = c.keys;
            w.Write(keys.Length);
            for (int i = 0; i < keys.Length; i++)
            {
                Keyframe k = keys[i];
                Number(w, k.time, Settings);
                Number(w, k.value, Settings);
                Number(w, k.inTangent, Settings);
                Number(w, k.outTangent, Settings);
                Number(w, k.m_InWeight, Settings);
                Number(w, k.m_OutWeight, Settings);
                w.Write(k.m_WeightedMode);
            }
        }

        static void Nails(BinaryWriter w, NailSettings n, GenericCraftingPieceDefinition from)
        {
            var nails = n.nails;
            w.Write(nails.Length);
            for (int i = 0; i < nails.Length; i++) Pose(w, nails[i]);
            var nail = Bench.NailOf(n, from);
            w.Write(nail == null ? "" : nail.name);
            Number(w, n.nailTime, Settings);
            Number(w, n.progressHealth, Settings);
            Number(w, n.maxDeviance, Settings);
            Number(w, n.maxDamagePerHit, Settings);
            Number(w, n.damageOverflowMultiplier, Settings);
            Number(w, n.devianceMultiplier, Settings);
            Curve(w, n.devianceToDamage);
            Curve(w, n.progressToDevianceMultiplier);
            Curve(w, n.damageSplitPerDot);
        }
    }
}
