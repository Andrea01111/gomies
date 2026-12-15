using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Gomies.Referral.Editor
{
    /// <summary>Menus de démo du parrainage simulé (en Play Mode).</summary>
    static class ReferralEditor
    {
        static bool Ready()
        {
            if (!Application.isPlaying || ReferralBootstrap.Service?.Snapshot == null)
            {
                Debug.LogWarning("[Gomies.Parrainage] Lancer le jeu (Play) et attendre le chargement du profil.");
                return false;
            }
            if (ReferralBootstrap.Simulated == null)
            {
                Debug.LogWarning("[Gomies.Parrainage] Backend serveur actif : menus de démo indisponibles.");
                return false;
            }
            return true;
        }

        [MenuItem("Gomies/Parrainage/Simuler un ami inscrit")]
        static void FriendJoined()
        {
            if (!Ready()) return;
            ReferralBootstrap.Simulated.SimulateFriend(ReferralBootstrap.Service.Snapshot.myCode, false);
            _ = ReferralBootstrap.Service.Refresh();
        }

        [MenuItem("Gomies/Parrainage/Simuler un ami confirmé (niveau 3)")]
        static void FriendConfirmed()
        {
            if (!Ready()) return;
            ReferralBootstrap.Simulated.SimulateFriend(ReferralBootstrap.Service.Snapshot.myCode, true);
            _ = ReferralBootstrap.Service.Refresh();
        }

        [MenuItem("Gomies/Parrainage/Codes de démo dans la console")]
        static void DemoCodes()
        {
            Debug.Log("[Gomies.Parrainage] Codes de joueurs de démo à saisir : " + string.Join(", ", SimulatedReferralBackend.DemoCodes().ToArray())
                      + (ReferralBootstrap.Service?.Snapshot != null ? "\nTon code : " + ReferralBootstrap.Service.Snapshot.myCode : ""));
        }
    }
}
