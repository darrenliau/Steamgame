using System;
using UnityEngine;

namespace PaperPushers.Interaction
{
    [Flags]
    public enum ItemFlags
    {
        None = 0,
        /// <summary>The Boss notices you carrying it.</summary>
        Contraband = 1 << 0,
        /// <summary>Emits smell noise.</summary>
        Smelly = 1 << 1,
        /// <summary>Needs two players to carry.</summary>
        Heavy = 1 << 2,
    }

    /// <summary>A carryable item (fish, cake, red stapler…). Stub for P1.2; carrying arrives in P2.1.</summary>
    [CreateAssetMenu(menuName = "Paper Pushers/Item Definition", fileName = "NewItem")]
    public class ItemDefinition : ScriptableObject
    {
        [SerializeField] private string id = "item";
        [SerializeField] private string displayName = "Item";
        [SerializeField] private ItemFlags flags;

        public string Id => id;
        public string DisplayName => displayName;
        public ItemFlags Flags => flags;
        public bool Has(ItemFlags flag) => (flags & flag) == flag;

        /// <summary>Build a definition in code (generators, tests).</summary>
        public static ItemDefinition Create(string id, string displayName, ItemFlags flags)
        {
            ItemDefinition def = CreateInstance<ItemDefinition>();
            def.name = displayName;
            def.id = id;
            def.displayName = displayName;
            def.flags = flags;
            return def;
        }
    }
}
