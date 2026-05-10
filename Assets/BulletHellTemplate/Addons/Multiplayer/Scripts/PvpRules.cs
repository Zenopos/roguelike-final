using UnityEngine;

namespace BulletHellTemplate
{
    /// <summary>
    /// Centralized PvP helpers: enemy checks and incoming damage scaling.
    /// Keeps damage math consistent across TDM / Arena / BR.
    /// </summary>
    public static class PvpRules
    {
        /// <summary>
        /// Returns true if A and B are enemies (different teams) in PvP.
        /// Returns false for missing data or non-PvP contexts.
        /// </summary>
        public static bool AreEnemies(CharacterEntity victim, CharacterEntity attacker)
        {
            if (!victim || !attacker) return false;
            var gm = GameplayManager.Singleton;
            if (!gm || !gm.IsPvp) return false;

#if FUSION2
            return victim.TeamId != attacker.TeamId;
#else
            return victim.Team != attacker.Team;
#endif
        }

        /// <summary>
        /// Returns the damage scale [0..1] enforced by PvP mode.
        /// If rules aren't ready or PvP isn't active, returns 1.0.
        /// </summary>
        public static float GetIncomingDamageScale()
        {
            var gm = GameplayManager.Singleton;
            if (gm == null || !gm.IsPvp) return 1f;

#if FUSION2
            if (!PvpSync.IsSpawnedReady) return 1f;
            var pvp = PvpSync.Instance;
            if (pvp == null) return 1f;
            return Mathf.Clamp(pvp.PlayerDamageTakenMultiplier, 0.01f, 1f); 
#else
  return 1f;
#endif
        }

        public static float ComputeIncomingDamage(float baseDamage)
        {
            return baseDamage * GetIncomingDamageScale(); 
        }
    }
}
