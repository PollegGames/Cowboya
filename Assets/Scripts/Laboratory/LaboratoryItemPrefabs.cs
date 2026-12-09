using UnityEngine;

/// <summary>
/// Resources paths of the items the laboratory recreates: colored cubes, Junk and cartridges.
/// </summary>
public static class LaboratoryItemPrefabs {
    private const string Folder = "Prefabs/IntereableObjects/";

    /// <summary>Prefab of a laboratory cube type, or null for an unknown type.</summary>
    public static GameObject LoadCube(LaboratoryCubeType type) {
        string name = type switch {
            LaboratoryCubeType.White => "CubeNormal",
            LaboratoryCubeType.MaxHealth => "CubeMaxHealth",
            LaboratoryCubeType.MaxEnergy => "CubeMaxEnergy",
            LaboratoryCubeType.EnergyRecharge => "CubeReloadEnergy",
            LaboratoryCubeType.AttackDamage => "CubeAttackDamage",
            _ => null
        };
        return name != null ? Resources.Load<GameObject>(Folder + name) : null;
    }

    /// <summary>Prefab of a Junk variant (Junk_1 to Junk_8), or null for None.</summary>
    public static GameObject LoadJunk(JunkVariant variant) {
        int number = (int)variant;
        return number >= 1 && number <= LaboratoryProgress.JunkVariantCount
            ? Resources.Load<GameObject>(Folder + "Junk_" + number)
            : null;
    }

    /// <summary>Prefab of a cartridge, or null when it has none.</summary>
    public static GameObject LoadCartridge(ModificationId modification) {
        string name = modification switch {
            ModificationId.Wheels => "WheelsModification",
            ModificationId.Boxing => "BoxingModification",
            ModificationId.Normal => "SampleModification",
            _ => null
        };
        return name != null ? Resources.Load<GameObject>(Folder + name) : null;
    }
}
