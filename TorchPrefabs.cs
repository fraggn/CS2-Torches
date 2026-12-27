using System;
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
        readonly Entity wood, bamboo, wallWood, wallForged;
        public readonly Entity Light;
        public bool Ready => Light != Entity.Null;

        TorchPrefabs(Entity[] ids, Entity light)
        {
            wood = ids[0];
            bamboo = ids[1];
            wallWood = ids[2];
            wallForged = ids[3];
            Light = light;
        }

        public int Kind(Entity prefab)
        {
            if (prefab == Entity.Null) return -1;
            if (prefab == wood) return 0;
            if (prefab == bamboo) return 1;
            if (prefab == wallWood) return 2;
            if (prefab == wallForged) return 3;
            return -1;
        }

        readonly struct Definition
        {
            public readonly string Name, Cid;
            public readonly float3 Offset;
            public Definition(string name, string cid, float3 offset)
            {
                Name = name;
                Cid = cid;
                Offset = offset;
            }
        }

        static readonly Definition[] Definitions =
        {
            new Definition("TorchWood01", "f01d5f953c0641ad7be5a421127911cc", new float3(0, 1.97f, 0)),
            new Definition("TorchBamboo01", "9444df38e98548b3037e112e06c5d421", new float3(0, 1.96f, 0)),
            new Definition("TorchWallWood01", "3e572f84db94388e61f796db26127bb0", new float3(0, .7735f, .3669f)),
            new Definition("TorchWallForged01", "316560b2a78e6b8dbd2ddebceda46416", new float3(0, .577f, .214f)),
        };
        public static float3 Offset(int kind) => Definitions[kind].Offset;

        public static TorchPrefabs Resolve(PrefabSystem prefabs, out int count)
        {
            count = 0;
            var ids = new Entity[Definitions.Length];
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
                    || !prefabs.TryGetEntity(p, out ids[i]) || ids[i] == Entity.Null) continue;
                light = linked;
                count++;
            }

            return count == Definitions.Length ? new TorchPrefabs(ids, light) : default;
        }
    }
}
