using UnityEngine;
namespace Jimmy.Combat
{
    // Trigger volume for pits / out-of-bounds in any scene: enemies entering it die through CombatHealth (Void) and
    // are despawned. The player is ignored here on purpose — its death/respawn stays with GameFlow / FpsInputView.
    // RelayBreach's RunTrigger (kind = Kill) applies the same rule, so existing kill volumes need no change.
    [RequireComponent(typeof(Collider))]
    public sealed class VoidKillVolume : MonoBehaviour
    {
        private void Reset() => GetComponent<Collider>().isTrigger = true;
        private void OnTriggerEnter(Collider other) => EnemyVoidGuard.EnterVoid(other);
    }
}
