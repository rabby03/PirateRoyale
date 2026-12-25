using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.Services;
using PirateRoyale.View;
using TMPro;
using UnityEngine;

namespace PirateRoyale.UI
{
    /// <summary>Root wiring: profile/audio services, hub <-> battle screen flow.</summary>
    public class GameManager : MonoBehaviour
    {
        public BalanceConfig BalanceConfigAsset;
        public TMP_FontAsset TmpFont;
        public BattleController Controller;
        public AudioService Audio;
        public HubUI Hub;
        public BattleHUD Hud;

        public ProfileService ProfileSvc { get; private set; }
        public BalanceData Balance { get; private set; }

        private void Awake()
        {
            UIFactory.Font = TmpFont;
            Balance = BalanceConfigAsset != null ? BalanceData.FromConfig(BalanceConfigAsset) : BalanceData.Default;
            ProfileSvc = new ProfileService(null, Balance);
            if (Audio == null) Audio = gameObject.AddComponent<AudioService>();
            if (Controller != null)
            {
                Controller.ProfileSvc = ProfileSvc;
                Controller.Audio = Audio;
                Controller.OnEnterBattle = () =>
                {
                    if (Hub != null) Hub.gameObject.SetActive(false);
                    if (Hud != null) { Hud.gameObject.SetActive(true); Hud.ResetForBattle(); }
                };
                Controller.OnExitToHub = () =>
                {
                    if (Hud != null) Hud.gameObject.SetActive(false);
                    if (Hub != null) { Hub.gameObject.SetActive(true); Hub.Refresh(); }
                    ProfileSvc.Save();
                };
                Controller.OnTicker = msg => { /* HUD reads sim.Ticker each frame */ };
                Controller.OnToast = msg => Hud?.ShowToast(msg);
                Controller.OnMatchEnded = (reward, sim) => Hud?.OnMatchEnded(reward, sim);
            }
            Hub?.Build(this);
            Hud?.Build(this);
            if (Hud != null) Hud.gameObject.SetActive(false);
            if (Hub != null) Hub.gameObject.SetActive(true);
        }

        public void StartBattle(MatchMode mode)
        {
            ProfileSvc.MaybeResetQuests();
            if (Hub != null)
                Controller.SelectedEnvironmentIndex = Hub.SelectedEnvironmentIndex;
            Controller.StartMatch(mode, Hub != null ? Hub.SelectedTier : AiTierId.Sailor);
        }
    }
}
