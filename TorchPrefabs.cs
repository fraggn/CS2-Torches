using System;
using Unity.Collections;
using Game.Prefabs;
using Unity.Entities;
using Unity.Mathematics;

namespace FraggnAUT.Torches
{
    // A snapshot can safely be passed by value to a job.
    internal readonly struct TorchPrefabs
    {
        const string LightName = "fraggntorchrecolorlight";
        const string LightCid = "087bcc3af6d15e67be1f90c45e75f001";
        readonly FixedList128Bytes<Entity> entities;
        public readonly Entity Light;
        public bool Ready => Light != Entity.Null;

        TorchPrefabs(FixedList128Bytes<Entity> entities, Entity light)
        {
            this.entities = entities;
            Light = light;
        }

        public int Kind(Entity prefab)
        {
            if (prefab == Entity.Null) return -1;
            for (int i = 0; i < entities.Length; ++i)
                if (entities[i] == prefab) return i;
            return -1;
        }

        readonly struct Definition
        {
            public readonly string Name, Cid;
            public readonly float3 Offset;
            public readonly bool Wall;
            public Definition(string name, string cid, float3 offset)
            {
                Name = name;
                Cid = cid;
                Offset = offset;
                Wall = name.StartsWith("TorchWall", StringComparison.Ordinal);
            }
        }

        static readonly Definition[] Definitions =
        {
            new Definition("TorchWood01", "f01d5f953c0641ad7be5a421127911cc", new float3(0f, 1.97f, 0f)),
            new Definition("TorchWallWood01", "3e572f84db94388e61f796db26127bb0", new float3(0f, 0.7735f, 0.3669f)),
            new Definition("TorchBamboo01", "9444df38e98548b3037e112e06c5d421", new float3(0f, 1.96f, 0f)),
            new Definition("TorchWallBamboo01", "b219369f245c5950bf88b1d0c9041fea", new float3(0f, 0.785391f, 0.323192f)),
            new Definition("TorchForged01", "46e9306d15ec5a648e98d8bcb60a83a3", new float3(0f, 1.79f, 0f)),
            new Definition("TorchWallForged01", "316560b2a78e6b8dbd2ddebceda46416", new float3(0f, 0.577f, 0.214f)),
            new Definition("TorchBasket01", "fc5c988460485677a9475c0e65a84ae6", new float3(0f, 1.72f, 0f)),
            new Definition("TorchWallBasket01", "edcf189f0aaa5acfadb370b05fa2152b", new float3(0f, 0.605f, 0.294f)),
            new Definition("TorchGuard01", "f931ee124f4d5ec4ab2474f6363ad857", new float3(0f, 1.886f, 0f)),
            new Definition("TorchWallGuard01", "85bfbaa5083a569c8b7e5ea5f9dca84c", new float3(0f, 0.681f, 0.232f)),
            new Definition("TorchInox01", "b5e5c361d6ca52a3b73f19c4b1033078", new float3(0f, 1.77f, 0f)),
            new Definition("TorchWallInox01", "000cb0e17d5a519ca41d2f563386c795", new float3(0f, 0.573f, 0.245f)),
            new Definition("TorchGraphite01", "a8e44f1db113581b8729a3b994b9641a", new float3(0f, 1.58f, 0f)),
            new Definition("TorchWallGraphite01", "72448c8dd5ec55378f33cf9bfe05937c", new float3(0f, 0.587f, 0.226f)),
        };
        static readonly string[] Labels = { "Wooden", "Bamboo", "Forged", "Basket", "Castle Guard", "Stainless Steel", "Graphite" };
        public static string Label(int kind) => Labels[kind / 2] + (IsWall(kind) ? " Wall Torch" : " Torch");
        public static int Count => Definitions.Length;
        public static bool IsWall(int kind) => Definitions[kind].Wall;
        public static float3 Offset(int kind) => Definitions[kind].Offset;

        public static TorchPrefabs Resolve(PrefabSystem prefabs, out int count)
        {
            count = 0;
            var ids = new FixedList128Bytes<Entity>();
            if (Definitions.Length > ids.Capacity) throw new InvalidOperationException("Torch prefab list exceeds capacity.");
            ids.Length = Definitions.Length;
            Entity light = Entity.Null;
            for (int i = 0; i < Definitions.Length; i++)
            {
                var def = Definitions[i];
                var id = new PrefabID("StaticObjectPrefab", def.Name, Colossal.Hash128.Parse(def.Cid));
                if (!prefabs.TryGetPrefab(id, out PrefabBase p) || p == null || p.asset == null
                    || !string.Equals(p.asset.id.guid.ToString(), def.Cid, StringComparison.OrdinalIgnoreCase)
                    || !p.TryGet<EffectSource>(out var source) || source.m_Effects == null
                    || source.m_Effects.Count != 1 || source.m_Effects[0] == null) continue;
                var effect = source.m_Effects[0].m_Effect;
                if (effect == null || effect.name != LightName || effect.asset == null
                    || !string.Equals(effect.asset.id.guid.ToString(), LightCid, StringComparison.OrdinalIgnoreCase)
                    || !prefabs.TryGetEntity(effect, out Entity linked) || linked == Entity.Null
                    || (light != Entity.Null && linked != light)
                    || !prefabs.TryGetEntity(p, out Entity entity) || entity == Entity.Null) continue;
                ids[i] = entity;
                light = linked;
                count++;
            }

            return count == Definitions.Length ? new TorchPrefabs(ids, light) : default;
        }
    }
}
