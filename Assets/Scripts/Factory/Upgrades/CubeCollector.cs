using System.Collections.Generic;
using UnityEngine;

public enum CubeCollectionMode {
    LaboratoryStorage = 0,
    ImmediateUpgradeLegacy = 1
}

/// <summary>
/// Collects cube resources. The default mode stores exact cube counts in the
/// current run so the following laboratory can restore them physically.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class CubeCollector : MonoBehaviour {
    [SerializeField] private CubeCollectionMode collectionMode = CubeCollectionMode.LaboratoryStorage;
    [SerializeField] private bool collectNormalCubesAsWhite = true;
    [SerializeField] private CubeUpgradeSO upgradeStore;
    [SerializeField, HideInInspector] private CubeUpgradeSO upgradeConfig;

    private readonly HashSet<int> committedCubeIds = new HashSet<int>();

    private CubeUpgradeSO ActiveUpgradeStore => upgradeStore != null ? upgradeStore : upgradeConfig;

    private void OnValidate() {
        if (upgradeStore == null && upgradeConfig != null) {
            upgradeStore = upgradeConfig;
        }
    }

    private void Awake() {
        Collider2D collectorCollider = GetComponent<Collider2D>();
        if (collectorCollider != null) {
            collectorCollider.isTrigger = true;
        }
    }

    private void OnTriggerEnter2D(Collider2D other) {
        if (other == null) {
            return;
        }

        CubePickup pickup = other.GetComponentInParent<CubePickup>();
        if (pickup != null) {
            TryCollect(pickup);
            return;
        }

        JunkPickup junk = other.GetComponentInParent<JunkPickup>();
        if (junk != null) {
            TryCollectJunk(junk);
            return;
        }

        ModificationCartridge cartridge = other.GetComponentInParent<ModificationCartridge>();
        if (cartridge != null) {
            TryCollectCartridge(cartridge);
        }
    }

    /// <summary>
    /// Stores one Junk for the next laboratory visit (it drops from the spawn-room chute there).
    /// </summary>
    public bool TryCollectJunk(JunkPickup junk) {
        LaboratoryProgress progress = RunProgressManager.Instance != null
            ? RunProgressManager.Instance.LaboratoryProgress
            : null;
        if (junk == null || progress == null || junk.IsGrabLocked || !committedCubeIds.Add(junk.GetInstanceID())) {
            return false;
        }

        if (!progress.TryStoreIncomingJunk(junk.Variant)) {
            committedCubeIds.Remove(junk.GetInstanceID());
            return false;
        }

        ReleaseFromHand(junk.gameObject);
        DisableInteractions(junk.gameObject);
        Debug.Log($"[{nameof(CubeCollector)}] Stored one {junk.Variant} for the laboratory.", this);
        DestroyCollectedCube(junk.gameObject);
        return true;
    }

    /// <summary>
    /// Adds a findable cartridge (Wheels, Boxing) to the run: it drops in the laboratory at every visit.
    /// </summary>
    public bool TryCollectCartridge(ModificationCartridge cartridge) {
        LaboratoryProgress progress = RunProgressManager.Instance != null
            ? RunProgressManager.Instance.LaboratoryProgress
            : null;
        if (cartridge == null || progress == null || cartridge.IsPlugged
            || !committedCubeIds.Add(cartridge.GetInstanceID())) {
            return false;
        }

        if (!progress.TryAddOwnedCartridge(cartridge.Modification)) {
            committedCubeIds.Remove(cartridge.GetInstanceID());
            return false;
        }

        ReleaseFromHand(cartridge.gameObject);
        DisableInteractions(cartridge.gameObject);
        Debug.Log($"[{nameof(CubeCollector)}] Cartridge {cartridge.Modification} added to the run.", this);
        DestroyCollectedCube(cartridge.gameObject);
        return true;
    }

    private static void ReleaseFromHand(GameObject item) {
        CowboyGrabController holder = item.GetComponentInParent<CowboyGrabController>();
        if (holder != null) {
            IGrabbable grabbable = item.GetComponent<IGrabbable>();
            if (grabbable != null) {
                holder.TryDetachHeldObject(grabbable);
            }
        }
    }

    private static void DisableInteractions(GameObject item) {
        foreach (Collider2D itemCollider in item.GetComponentsInChildren<Collider2D>(true)) {
            if (itemCollider != null) {
                itemCollider.enabled = false;
            }
        }
    }

    /// <summary>
    /// Collects one cube as if it had entered the collector's trigger. Used by the trigger and by
    /// ally Workers that deliver a cube in hand.
    /// </summary>
    /// <returns>True when the cube was stored (and destroyed).</returns>
    public bool TryCollect(CubePickup pickup) {
        if (pickup == null) {
            return false;
        }

        if (collectionMode == CubeCollectionMode.ImmediateUpgradeLegacy) {
            return TryCollectLegacyUpgrade(pickup);
        }

        RunProgressManager manager = RunProgressManager.Instance;
        if (manager == null) {
            Debug.LogWarning(
                $"[{nameof(CubeCollector)}] Cannot collect '{pickup.name}' because RunProgressManager is missing.",
                this);
            return false;
        }

        return TryCollectForLaboratory(pickup, manager.LaboratoryProgress);
    }

    /// <summary>
    /// Atomically records one cube in the run's incoming laboratory storage and
    /// removes its physical representation only after the state commit succeeds.
    /// </summary>
    public bool TryCollectForLaboratory(CubePickup pickup, LaboratoryProgress progress) {
        if (pickup == null || progress == null) {
            return false;
        }

        int instanceId = pickup.GetInstanceID();
        if (committedCubeIds.Contains(instanceId)) {
            return false;
        }

        if (!TryResolveLaboratoryCubeType(pickup, out LaboratoryCubeType cubeType)) {
            Debug.LogWarning(
                $"[{nameof(CubeCollector)}] '{pickup.name}' has no supported cube resource type.",
                this);
            return false;
        }

        if (!progress.TryStoreIncomingCube(cubeType)) {
            Debug.LogWarning(
                $"[{nameof(CubeCollector)}] Could not store {cubeType} from '{pickup.name}'.",
                this);
            return false;
        }

        committedCubeIds.Add(instanceId);
        DisableCubeInteractions(pickup);
        Debug.Log($"[{nameof(CubeCollector)}] Stored one {cubeType} cube for the laboratory.", this);
        DestroyCollectedCube(pickup.gameObject);
        return true;
    }

    private bool TryResolveLaboratoryCubeType(
        CubePickup pickup,
        out LaboratoryCubeType cubeType) {
        CubeUpgrade upgrade = pickup.GetComponent<CubeUpgrade>();
        if (upgrade != null) {
            switch (upgrade.UpgradeType) {
                case CubeUpgradeType.MaxHealth:
                    cubeType = LaboratoryCubeType.MaxHealth;
                    return true;
                case CubeUpgradeType.MaxEnergy:
                    cubeType = LaboratoryCubeType.MaxEnergy;
                    return true;
                case CubeUpgradeType.EnergyRecharge:
                    cubeType = LaboratoryCubeType.EnergyRecharge;
                    return true;
                case CubeUpgradeType.AttackDamage:
                    cubeType = LaboratoryCubeType.AttackDamage;
                    return true;
            }

            cubeType = default;
            return false;
        }

        if (collectNormalCubesAsWhite) {
            cubeType = LaboratoryCubeType.White;
            return true;
        }

        cubeType = default;
        return false;
    }

    private bool TryCollectLegacyUpgrade(CubePickup pickup) {
        if (pickup == null) {
            return false;
        }

        int instanceId = pickup.GetInstanceID();
        if (committedCubeIds.Contains(instanceId)) {
            return false;
        }

        CubeUpgrade cube = pickup.GetComponent<CubeUpgrade>();
        if (cube == null) {
            return false;
        }

        CubeUpgradeSO store = ActiveUpgradeStore;
        RunProgressManager manager = RunProgressManager.Instance;
        PlayerRunStats runStats = manager != null ? manager.RunStats : null;
        if (store == null || runStats == null) {
            Debug.LogWarning(
                $"[{nameof(CubeCollector)}] Legacy collection requires CubeUpgradeSO and PlayerRunStats.",
                this);
            return false;
        }

        store.Store(cube.UpgradeType);
        upgradeStore = store;
        runStats.AddCubeBonus(cube.UpgradeType, store);

        committedCubeIds.Add(instanceId);
        DisableCubeInteractions(pickup);
        Debug.Log(
            $"[{nameof(CubeCollector)}] Applied legacy {cube.UpgradeType} upgrade. "
            + $"Totals: {runStats.DescribeBonuses()}",
            this);
        DestroyCollectedCube(pickup.gameObject);
        return true;
    }

    private static void DisableCubeInteractions(CubePickup pickup) {
        Collider2D[] colliders = pickup.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders.Length; i++) {
            if (colliders[i] != null) {
                colliders[i].enabled = false;
            }
        }
    }

    private static void DestroyCollectedCube(GameObject cubeObject) {
#if UNITY_EDITOR
        if (!Application.isPlaying) {
            Object.DestroyImmediate(cubeObject);
            return;
        }
#endif
        Object.Destroy(cubeObject);
    }
}
