using UnityEngine;

/// <summary>
/// Life Tap: trade some of your own health for mana. Drains damage health from
/// the local player and gives them manaGain mana (never above their max mana).
/// </summary>
public class LifeTapCard : Card
{
    [Tooltip("Health drained from yourself.")]
    public float damage = 10f;

    [Tooltip("Mana gained. Capped at the player's max mana.")]
    [Min(0)] public int manaGain = 3;

    private Health playerHealth;
    private PlayerMana playerMana;

    public override void Play()
    {
        if (playerHealth == null) playerHealth = FindLocalHealth();
        if (playerHealth == null) return;
        if (playerMana == null) playerMana = playerHealth.GetComponent<PlayerMana>();
        if (playerMana == null) playerMana = PlayerMana.Local();

        // Health only drops during a match (the lobby is a safe zone), so only
        // pay out the mana then too.
        if (MatchManager.Singleton != null && !MatchManager.Singleton.IsMatchInProgress()) return;

        // Self-inflicted, so the attacker is our own OwnerClientId. Goes through
        // the server, so everyone sees the health drop.
        playerHealth.TakeDamage(damage, playerHealth.OwnerClientId);

        // Mana is owned by this client; AddMana clamps to 0..maxMana and syncs it.
        if (playerMana != null) playerMana.AddMana(manaGain);
    }

    // No Health.Local() exists yet, so scan for the owned instance.
    Health FindLocalHealth()
    {
        foreach (var h in FindObjectsByType<Health>(FindObjectsSortMode.None))
            if (h.IsOwner) return h;
        return null;
    }
}
