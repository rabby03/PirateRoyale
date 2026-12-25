using System;
using System.Collections.Generic;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.Services;
using PirateRoyale.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PirateRoyale.UI
{
    /// <summary>Harbor hub: Battle / Deck / Shop / Events / Clan tabs, ported from the HTML hub.</summary>
    public class HubUI : MonoBehaviour
    {
        private GameManager _gm;
        public AiTierId SelectedTier = AiTierId.Sailor;
        /// <summary>Index into ArenaView's discovered SideDecor groups (0 = Env 1).
        /// Unlocked: every discovered environment can be picked for any mode.</summary>
        public int SelectedEnvironmentIndex;
        private string _filter = "all";
        private string _selectedSwap;
        private bool _built;

        private TextMeshProUGUI _lvText, _trophiesText, _goldText, _gemsText, _avgText1, _avgText2, _clanSunkText, _freeChestText, _heroSubText;
        private GameObject _tabBattle, _tabDeck, _tabShop, _tabEvents, _tabClan;
        private Transform _hubDeckGrid, _chestsGrid, _deckSlotsGrid, _collectionGrid, _codexGrid, _questsList, _clanRoster;
        private readonly Dictionary<string, Button> _navBtns = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _tierBtns = new Dictionary<string, Button>();
        private readonly Dictionary<int, Button> _envBtns = new Dictionary<int, Button>();
        private TextMeshProUGUI _toast;
        private GameObject _modal;
        private TextMeshProUGUI _modalTitle, _modalBody;
        private Transform _modalActions;
        private float _toastT;
        private AudioServiceRef _audio;

        // tiny indirection so HubUI does not need Services.AudioService type in signature (it does ref it anyway via gm)
        private struct AudioServiceRef { }

        public void Build(GameManager gm)
        {
            if (_built) return;
            _built = true;
            _gm = gm;
            UIFactory.Full(gameObject);
            UIFactory.Image(gameObject, new Color(0.02f, 0.09f, 0.15f));

            BuildTopBar();
            BuildContent();
            BuildNav();
            BuildModal();
            var toastGo = UIFactory.Rect(transform, "HubToast");
            UIFactory.Anchored(toastGo, 0f, 60f, 700f, 64f, new Vector2(0.5f, 1f));
            _toast = UIFactory.Text(toastGo.transform, "", 30f, UIFactory.GoldLight);
            _toast.color = new Color(_toast.color.r, _toast.color.g, _toast.color.b, 0f);
            ShowTab("Hub");
            Refresh();
        }

        private void BuildTopBar()
        {
            var bar = UIFactory.Rect(transform, "TopBar");
            UIFactory.Image(bar, new Color(0.016f, 0.07f, 0.11f, 0.95f));
            UIFactory.Anchored(bar, 0f, -46f, 1080f, 92f, new Vector2(0.5f, 1f));
            var rt = UIFactory.Rt(bar); rt.sizeDelta = new Vector2(1080f, 92f);
            // use stretch horizontally
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(0f, -92f); rt.offsetMax = new Vector2(0f, 0f);

            _lvText = Pill(bar.transform, -380f, "Lv.1", UIFactory.GoldLight);
            _trophiesText = Pill(bar.transform, -130f, "1200", UIFactory.PlayerBlue);
            _goldText = Pill(bar.transform, 120f, "1500", UIFactory.Gold);
            _gemsText = Pill(bar.transform, 370f, "200", UIFactory.Elixir);
        }

        private TextMeshProUGUI Pill(Transform parent, float x, string txt, Color c)
        {
            var go = UIFactory.Rect(parent, "Pill");
            UIFactory.Image(go, new Color(0.06f, 0.17f, 0.255f, 0.95f));
            UIFactory.Anchored(go, x, 0f, 230f, 54f, new Vector2(0.5f, 0.5f));
            var t = UIFactory.Text(go.transform, txt, 32f, c);
            UIFactory.Full(t.gameObject);
            return t;
        }

        private void BuildContent()
        {
            var scrollGo = UIFactory.Rect(transform, "HubScroll");
            UIFactory.AnchorStretched(scrollGo, 0f, 120f, 0f, 92f);
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var viewport = UIFactory.Rect(scrollGo.transform, "Viewport");
            UIFactory.Full(viewport);
            viewport.AddComponent<RectMask2D>();
            UIFactory.Image(viewport, new Color(0, 0, 0, 0f));

            var content = UIFactory.Rect(viewport.transform, "Content");
            var crt = UIFactory.Rt(content);
            crt.anchorMin = new Vector2(0f, 1f); crt.anchorMax = new Vector2(1f, 1f); crt.pivot = new Vector2(0.5f, 1f);
            crt.sizeDelta = new Vector2(0f, 2400f);
            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(20, 20, 20, 20); vlg.spacing = 18f;
            vlg.childAlignment = TextAnchor.UpperCenter; vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            scroll.viewport = UIFactory.Rt(viewport);
            scroll.content = crt;

            _tabBattle = MakeTab(content.transform, "tabBattle");
            _tabDeck = MakeTab(content.transform, "tabDeck");
            _tabShop = MakeTab(content.transform, "tabShop");
            _tabEvents = MakeTab(content.transform, "tabEvents");
            _tabClan = MakeTab(content.transform, "tabClan");

            BuildBattleTab();
            BuildDeckTab();
            BuildShopTab();
            BuildEventsTab();
            BuildClanTab();
        }

        private GameObject MakeTab(Transform parent, string name)
        {
            var go = UIFactory.Rect(parent, name);
            UIFactory.LayoutElem(go, 1400f, 1400f);
            var v = go.AddComponent<VerticalLayoutGroup>();
            v.spacing = 18f; v.childAlignment = TextAnchor.UpperCenter; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.padding = new RectOffset(4, 4, 4, 4);
            return go;
        }

        private void BuildBattleTab()
        {
            // Hero
            var hero = UIFactory.Panel(_tabBattle.transform, "Hero");
            UIFactory.LayoutElem(hero, 340f, 340f);
            var hv = hero.AddComponent<VerticalLayoutGroup>();
            hv.spacing = 12f; hv.padding = new RectOffset(20, 20, 24, 20); hv.childAlignment = TextAnchor.UpperCenter; hv.childForceExpandWidth = true;

            var title = UIFactory.Text(hero.transform, "PIRATE ROYALE", 64f, UIFactory.GoldLight);
            UIFactory.LayoutElem(title.gameObject, 84f, 84f);
            int total = _gm != null && _gm.Balance != null && !_gm.Balance.FixCodexCountComputed ? 75 : CardDatabase.TotalCardCount;
            _heroSubText = UIFactory.Text(hero.transform, $"2.5D Maritime Arena \u2022 {CardDatabase.All.Count} Playable Cards \u2022 {total}-Card Codex", 26f, UIFactory.Muted);
            UIFactory.LayoutElem(_heroSubText.gameObject, 40f, 40f);

            var tierRow = UIFactory.Rect(hero.transform, "TierRow");
            UIFactory.LayoutElem(tierRow, 64f, 64f);
            var hl = tierRow.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 10f; hl.childAlignment = TextAnchor.MiddleCenter; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            foreach (var (id, label) in new[] { (AiTierId.Sailor, "Sailor AI"), (AiTierId.Corsair, "Corsair AI"), (AiTierId.Admiral, "Admiral AI") })
            {
                var b = UIFactory.Button(tierRow.transform, label, new Color(0.03f, 0.16f, 0.26f), UIFactory.Muted, 27f);
                UIFactory.LayoutElem(b.gameObject, 60f, 60f); var le = b.GetComponent<LayoutElement>(); le.minWidth = 240f; le.preferredWidth = 240f;
                var tierCopy = id;
                b.onClick.AddListener(() => { SelectedTier = tierCopy; ClickSfx(); RefreshTierChips(); });
                _tierBtns[label] = b;
            }

            // Environment menu: chips are built from the SideDecor groups
            // discovered in the scene (SideDecor, SideDecor_2, ...), so adding
            // SideDecor_3 under Arena adds its chip here automatically.
            // Hidden when there is only one environment to pick.
            var arenaView = _gm != null && _gm.Controller != null ? _gm.Controller.Arena : null;
            int envCount = arenaView != null ? arenaView.EnvironmentCount : 0;
            if (envCount > 1)
            {
                var envRow = UIFactory.Rect(hero.transform, "EnvRow");
                UIFactory.LayoutElem(envRow, 60f, 60f);
                var el = envRow.AddComponent<HorizontalLayoutGroup>();
                el.spacing = 10f; el.childAlignment = TextAnchor.MiddleCenter; el.childForceExpandWidth = false; el.childForceExpandHeight = true;
                for (int i = 0; i < envCount; i++)
                {
                    int envCopy = i;
                    var b = UIFactory.Button(envRow.transform, arenaView.GetEnvironmentLabel(i), new Color(0.03f, 0.16f, 0.26f), UIFactory.Muted, 27f);
                    UIFactory.LayoutElem(b.gameObject, 54f, 54f); var ble = b.GetComponent<LayoutElement>(); ble.minWidth = 220f; ble.preferredWidth = 220f;
                    b.onClick.AddListener(() =>
                    {
                        SelectedEnvironmentIndex = envCopy;
                        ClickSfx();
                        _gm.Controller.Arena?.SetEnvironment(envCopy);
                        RefreshEnvChips();
                    });
                    _envBtns[envCopy] = b;
                }
            }

            var battleRow = UIFactory.Rect(hero.transform, "BattleRow");
            UIFactory.LayoutElem(battleRow, 92f, 92f);
            var brl = battleRow.AddComponent<HorizontalLayoutGroup>();
            brl.spacing = 14f; brl.childAlignment = TextAnchor.MiddleCenter; brl.childForceExpandWidth = false; brl.childForceExpandHeight = true;
            var bStd = UIFactory.Button(battleRow.transform, "SAIL TO BATTLE", UIFactory.BtnGold1, new Color(0.12f, 0.1f, 0.03f), 34f);
            UIFactory.LayoutElem(bStd.gameObject, 84f, 84f); { var le = bStd.GetComponent<LayoutElement>(); le.minWidth = 380f; le.preferredWidth = 380f; }
            bStd.onClick.AddListener(() => { ClickSfx(); _gm.StartBattle(MatchMode.Standard); });
            var bIsl = UIFactory.Button(battleRow.transform, "Beacon Siege", UIFactory.BtnBlue1, Color.white, 32f);
            UIFactory.LayoutElem(bIsl.gameObject, 84f, 84f); { var le = bIsl.GetComponent<LayoutElement>(); le.minWidth = 340f; le.preferredWidth = 340f; }
            bIsl.onClick.AddListener(() => { ClickSfx(); _gm.StartBattle(MatchMode.BeaconSiege); });

            // Active deck
            var deckPanel = UIFactory.Panel(_tabBattle.transform, "ActiveDeckPanel");
            UIFactory.LayoutElem(deckPanel, 480f, 480f);
            var dv = deckPanel.AddComponent<VerticalLayoutGroup>();
            dv.spacing = 10f; dv.padding = new RectOffset(18, 18, 16, 16); dv.childForceExpandWidth = true; dv.childForceExpandHeight = false; dv.childAlignment = TextAnchor.UpperCenter;

            var deckTitleRow = UIFactory.Rect(deckPanel.transform, "DeckTitleRow");
            UIFactory.LayoutElem(deckTitleRow, 52f, 52f);
            _avgText1 = UIFactory.Text(deckTitleRow.transform, "ACTIVE DECK", 28f, new Color(0.99f, 0.9f, 0.54f), TextAlignmentOptions.Left);
            UIFactory.Anchored(_avgText1.gameObject, -260f, 0f, 560f, 48f, new Vector2(0.5f, 0.5f));
            var editBtn = UIFactory.Button(deckTitleRow.transform, "Edit", new Color(0.04f, 0.13f, 0.2f), UIFactory.Muted, 26f);
            UIFactory.Anchored(editBtn.gameObject, 360f, 0f, 170f, 48f, new Vector2(0.5f, 0.5f));
            editBtn.onClick.AddListener(() => { ClickSfx(); ShowTab("Deck"); });

            var presetRow = UIFactory.Rect(deckPanel.transform, "PresetRow");
            UIFactory.LayoutElem(presetRow, 58f, 58f);
            var prl = presetRow.AddComponent<HorizontalLayoutGroup>();
            prl.spacing = 8f; prl.childAlignment = TextAnchor.MiddleLeft; prl.childForceExpandWidth = false; prl.childForceExpandHeight = true;
            foreach (var preset in CardDatabase.Presets)
            {
                var b = UIFactory.Button(presetRow.transform, preset.Name, new Color(0.03f, 0.16f, 0.26f), UIFactory.Muted, 25f);
                UIFactory.LayoutElem(b.gameObject, 54f, 54f); { var le = b.GetComponent<LayoutElement>(); le.minWidth = 190f; le.preferredWidth = 190f; }
                var pcopy = preset;
                b.onClick.AddListener(() => { if (_gm.ProfileSvc.SetDeck(pcopy.Cards)) { ClickSfx(); Toast(pcopy.Name + " deck equipped"); Refresh(); } });
            }

            var gridGo = UIFactory.Rect(deckPanel.transform, "HubDeckGrid");
            UIFactory.LayoutElem(gridGo, 250f, 250f);
            UIFactory.Grid(gridGo, 4, 235f, 245f, 10f);
            _hubDeckGrid = gridGo.transform;

            // Chests
            var chestPanel = UIFactory.Panel(_tabBattle.transform, "ChestPanel");
            UIFactory.LayoutElem(chestPanel, 380f, 380f);
            var cv = chestPanel.AddComponent<VerticalLayoutGroup>();
            cv.spacing = 10f; cv.padding = new RectOffset(18, 18, 16, 16); cv.childForceExpandWidth = true; cv.childForceExpandHeight = false; cv.childAlignment = TextAnchor.UpperCenter;
            var chestTitleRow = UIFactory.Rect(chestPanel.transform, "ChestTitleRow");
            UIFactory.LayoutElem(chestTitleRow, 52f, 52f);
            var ct = UIFactory.Text(chestTitleRow.transform, "CHEST SLOTS", 28f, new Color(0.99f, 0.9f, 0.54f), TextAlignmentOptions.Left);
            UIFactory.Anchored(ct.gameObject, -280f, 0f, 520f, 48f, new Vector2(0.5f, 0.5f));
            _freeChestText = UIFactory.Text(chestTitleRow.transform, "Free Chest Ready", 24f, UIFactory.Ok, TextAlignmentOptions.Right);
            UIFactory.Anchored(_freeChestText.gameObject, 320f, 0f, 380f, 48f, new Vector2(0.5f, 0.5f));
            var freeBtn = UIFactory.Button(chestTitleRow.transform, "Claim", UIFactory.BtnGold1, new Color(0.12f, 0.1f, 0.03f), 24f);
            UIFactory.Anchored(freeBtn.gameObject, 470f, 0f, 150f, 48f, new Vector2(0.5f, 0.5f));
            freeBtn.onClick.AddListener(OnClaimFreeChest);

            var cgridGo = UIFactory.Rect(chestPanel.transform, "ChestsGrid");
            UIFactory.LayoutElem(cgridGo, 250f, 250f);
            UIFactory.Grid(cgridGo, 4, 235f, 245f, 10f);
            _chestsGrid = cgridGo.transform;
        }

        private void BuildDeckTab()
        {
            var panel = UIFactory.Panel(_tabDeck.transform, "DeckPanel");
            UIFactory.LayoutElem(panel, 560f, 560f);
            var v = panel.AddComponent<VerticalLayoutGroup>();
            v.spacing = 10f; v.padding = new RectOffset(18, 18, 16, 16); v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.UpperCenter;

            var titleRow = UIFactory.Rect(panel.transform, "TitleRow");
            UIFactory.LayoutElem(titleRow, 56f, 56f);
            _avgText2 = UIFactory.Text(titleRow.transform, "8-CARD DECK", 28f, new Color(0.99f, 0.9f, 0.54f), TextAlignmentOptions.Left);
            UIFactory.Anchored(_avgText2.gameObject, -300f, 0f, 500f, 52f, new Vector2(0.5f, 0.5f));
            var defBtn = UIFactory.Button(titleRow.transform, "Default", new Color(0.04f, 0.13f, 0.2f), UIFactory.Muted, 25f);
            UIFactory.Anchored(defBtn.gameObject, 250f, 0f, 170f, 50f, new Vector2(0.5f, 0.5f));
            defBtn.onClick.AddListener(() => { _gm.ProfileSvc.SetDeck(CardDatabase.DefaultDeck); ClickSfx(); Refresh(); });
            var rndBtn = UIFactory.Button(titleRow.transform, "Random", UIFactory.BtnBlue1, Color.white, 25f);
            UIFactory.Anchored(rndBtn.gameObject, 430f, 0f, 170f, 50f, new Vector2(0.5f, 0.5f));
            rndBtn.onClick.AddListener(() =>
            {
                var ids = new List<string>();
                var all = new List<CardData>(CardDatabase.All);
                var rng = new SeedRandom((uint)DateTime.UtcNow.Ticks);
                for (int i = all.Count - 1; i > 0; i--) { int j = rng.NextInt(i + 1); (all[i], all[j]) = (all[j], all[i]); }
                for (int i = 0; i < 8; i++) ids.Add(all[i].Id);
                _gm.ProfileSvc.SetDeck(ids); ClickSfx(); Refresh();
            });

            var slotsGo = UIFactory.Rect(panel.transform, "DeckSlotsGrid");
            UIFactory.LayoutElem(slotsGo, 520f, 520f);
            UIFactory.Grid(slotsGo, 4, 235f, 245f, 10f);
            _deckSlotsGrid = slotsGo.transform;

            var colPanel = UIFactory.Panel(_tabDeck.transform, "CollectionPanel");
            UIFactory.LayoutElem(colPanel, 1900f, 1900f);
            var cv = colPanel.AddComponent<VerticalLayoutGroup>();
            cv.spacing = 12f; cv.padding = new RectOffset(18, 18, 16, 16); cv.childForceExpandWidth = true; cv.childForceExpandHeight = false; cv.childAlignment = TextAnchor.UpperCenter;

            var filterRow = UIFactory.Rect(colPanel.transform, "FilterRow");
            UIFactory.LayoutElem(filterRow, 60f, 60f);
            var frl = filterRow.AddComponent<HorizontalLayoutGroup>();
            frl.spacing = 8f; frl.childAlignment = TextAnchor.MiddleLeft; frl.childForceExpandWidth = false; frl.childForceExpandHeight = true;
            foreach (var (fid, label) in new[] { ("all", "All"), ("air", "Air"), ("water", "Water"), ("island", "Island"), ("spell", "Spell") })
            {
                var b = UIFactory.Button(filterRow.transform, label, new Color(0.03f, 0.16f, 0.26f), UIFactory.Muted, 26f);
                UIFactory.LayoutElem(b.gameObject, 56f, 56f); { var le = b.GetComponent<LayoutElement>(); le.minWidth = 180f; le.preferredWidth = 180f; }
                var fcopy = fid;
                b.onClick.AddListener(() => { _filter = fcopy; ClickSfx(); RefreshCollection(); });
            }

            var playableLabel = UIFactory.Text(colPanel.transform, $"PLAYABLE FLEET ({CardDatabase.All.Count})", 27f, new Color(0.99f, 0.9f, 0.54f), TextAlignmentOptions.Left);
            UIFactory.LayoutElem(playableLabel.gameObject, 42f, 42f);
            var colGo = UIFactory.Rect(colPanel.transform, "CollectionGrid");
            UIFactory.LayoutElem(colGo, 1750f, 1750f);
            UIFactory.Grid(colGo, 4, 235f, 245f, 10f);
            _collectionGrid = colGo.transform;

            var codexLabel = UIFactory.Text(colPanel.transform, $"CODEX ARCHIVE ({CardDatabase.TotalCardCount} TOTAL)", 27f, UIFactory.Muted, TextAlignmentOptions.Left);
            UIFactory.LayoutElem(codexLabel.gameObject, 42f, 42f);
            var codexGo = UIFactory.Rect(colPanel.transform, "CodexGrid");
            UIFactory.LayoutElem(codexGo, 2600f, 2600f);
            UIFactory.Grid(codexGo, 5, 185f, 200f, 8f);
            _codexGrid = codexGo.transform;
        }

        private void BuildShopTab()
        {
            var panel = UIFactory.Panel(_tabShop.transform, "ShopPanel");
            UIFactory.LayoutElem(panel, 260f, 260f);
            var v = panel.AddComponent<VerticalLayoutGroup>();
            v.spacing = 12f; v.padding = new RectOffset(18, 18, 16, 16); v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.UpperCenter;
            var t = UIFactory.Text(panel.transform, "HARBOR CHESTS", 28f, new Color(0.99f, 0.9f, 0.54f), TextAlignmentOptions.Left);
            UIFactory.LayoutElem(t.gameObject, 44f, 44f);
            var row = UIFactory.Rect(panel.transform, "BuyRow");
            UIFactory.LayoutElem(row, 84f, 84f);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 12f; hl.childAlignment = TextAnchor.MiddleCenter; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            var bw = UIFactory.Button(row.transform, "Wooden Chest (300g)", UIFactory.BtnBlue1, Color.white, 28f);
            UIFactory.LayoutElem(bw.gameObject, 80f, 80f); { var le = bw.GetComponent<LayoutElement>(); le.minWidth = 460f; le.preferredWidth = 460f; }
            bw.onClick.AddListener(() => { if (!_gm.ProfileSvc.BuyChestReward("wooden", out var r)) Toast("Not enough Gold!"); else { ClickSfx(); ShowChestReward(r); Refresh(); } });
            var bg = UIFactory.Button(row.transform, "Golden Chest (80 Gems)", UIFactory.BtnGold1, new Color(0.12f, 0.1f, 0.03f), 28f);
            UIFactory.LayoutElem(bg.gameObject, 80f, 80f); { var le = bg.GetComponent<LayoutElement>(); le.minWidth = 460f; le.preferredWidth = 460f; }
            bg.onClick.AddListener(() => { if (!_gm.ProfileSvc.BuyChestReward("golden", out var r)) Toast("Not enough Gems!"); else { ClickSfx(); ShowChestReward(r); Refresh(); } });

            var qPanel = UIFactory.Panel(_tabShop.transform, "QuestPanel");
            UIFactory.LayoutElem(qPanel, 320f, 320f);
            var qv = qPanel.AddComponent<VerticalLayoutGroup>();
            qv.spacing = 12f; qv.padding = new RectOffset(18, 18, 16, 16); qv.childForceExpandWidth = true; qv.childForceExpandHeight = false; qv.childAlignment = TextAnchor.UpperCenter;
            var qt = UIFactory.Text(qPanel.transform, "DAILY QUESTS", 28f, new Color(0.99f, 0.9f, 0.54f), TextAlignmentOptions.Left);
            UIFactory.LayoutElem(qt.gameObject, 44f, 44f);
            var qlist = UIFactory.Rect(qPanel.transform, "QuestsList");
            UIFactory.LayoutElem(qlist, 200f, 200f);
            var ql = qlist.AddComponent<VerticalLayoutGroup>();
            ql.spacing = 10f; ql.childForceExpandWidth = true; ql.childForceExpandHeight = false;
            _questsList = qlist.transform;
        }

        private void BuildEventsTab()
        {
            var panel = UIFactory.Panel(_tabEvents.transform, "EventsPanel");
            UIFactory.LayoutElem(panel, 380f, 380f);
            var v = panel.AddComponent<VerticalLayoutGroup>();
            v.spacing = 14f; v.padding = new RectOffset(22, 22, 20, 20); v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.UpperCenter;
            var t = UIFactory.Text(panel.transform, "Contested Island Beacon", 36f, UIFactory.GoldLight, TextAlignmentOptions.Left);
            UIFactory.LayoutElem(t.gameObject, 56f, 56f);
            var d = UIFactory.Text(panel.transform, "Hold the central island to gain bonus Elixir generation and earn extra gold rewards. Hold it for the full siege time to win instantly.", 27f, UIFactory.Ink, TextAlignmentOptions.TopLeft);
            UIFactory.LayoutElem(d.gameObject, 110f, 110f);
            var b = UIFactory.Button(panel.transform, "Launch Beacon Siege", UIFactory.BtnGold1, new Color(0.12f, 0.1f, 0.03f), 32f);
            UIFactory.LayoutElem(b.gameObject, 84f, 84f); { var le = b.GetComponent<LayoutElement>(); le.minHeight = 80f; }
            b.onClick.AddListener(() => { ClickSfx(); _gm.StartBattle(MatchMode.BeaconSiege); });
        }

        private void BuildClanTab()
        {
            var panel = UIFactory.Panel(_tabClan.transform, "ClanPanel");
            UIFactory.LayoutElem(panel, 480f, 480f);
            var v = panel.AddComponent<VerticalLayoutGroup>();
            v.spacing = 14f; v.padding = new RectOffset(22, 22, 20, 20); v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.UpperCenter;
            var t = UIFactory.Text(panel.transform, "Rum Runners Armada", 36f, UIFactory.GoldLight, TextAlignmentOptions.Left);
            UIFactory.LayoutElem(t.gameObject, 56f, 56f);
            _clanSunkText = UIFactory.Text(panel.transform, "Total Enemy Ships Sunk: 0", 28f, UIFactory.Muted, TextAlignmentOptions.Left);
            UIFactory.LayoutElem(_clanSunkText.gameObject, 46f, 46f);
            var roster = UIFactory.Rect(panel.transform, "ClanRoster");
            UIFactory.LayoutElem(roster, 260f, 260f);
            var rl = roster.AddComponent<VerticalLayoutGroup>();
            rl.spacing = 10f; rl.childForceExpandWidth = true; rl.childForceExpandHeight = false;
            _clanRoster = roster.transform;
        }

        private void BuildNav()
        {
            var nav = UIFactory.Rect(transform, "NavBar");
            UIFactory.Image(nav, new Color(0.016f, 0.063f, 0.102f, 0.97f));
            var nrt = UIFactory.Rt(nav);
            nrt.anchorMin = new Vector2(0f, 0f); nrt.anchorMax = new Vector2(1f, 0f); nrt.pivot = new Vector2(0.5f, 0f);
            nrt.offsetMin = new Vector2(0f, 0f); nrt.offsetMax = new Vector2(0f, 120f);
            var hl = nav.AddComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(12, 12, 12, 12); hl.spacing = 8f; hl.childForceExpandWidth = true; hl.childForceExpandHeight = true;
            foreach (var (tab, label) in new[] { ("Hub", "Battle"), ("Deck", "Deck"), ("Shop", "Shop"), ("Events", "Events"), ("Clan", "Clan") })
            {
                var b = UIFactory.Button(nav.transform, label, new Color(0.05f, 0.157f, 0.235f), new Color(0.8f, 0.85f, 0.88f), 29f);
                var tcopy = tab;
                b.onClick.AddListener(() => { ClickSfx(); ShowTab(tcopy); });
                _navBtns[tab] = b;
            }
        }

        private void BuildModal()
        {
            _modal = UIFactory.Rect(transform, "Modal");
            UIFactory.Full(_modal);
            UIFactory.Image(_modal, new Color(0.008f, 0.039f, 0.067f, 0.82f));
            var box = UIFactory.Panel(_modal.transform, "ModalBox");
            UIFactory.Anchored(box, 0f, 0f, 880f, 620f, new Vector2(0.5f, 0.5f));
            var v = box.AddComponent<VerticalLayoutGroup>();
            v.spacing = 16f; v.padding = new RectOffset(28, 28, 28, 28); v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.UpperCenter;
            _modalTitle = UIFactory.Text(box.transform, "Title", 42f, UIFactory.GoldLight);
            UIFactory.LayoutElem(_modalTitle.gameObject, 64f, 64f);
            _modalBody = UIFactory.Text(box.transform, "", 30f, UIFactory.Ink);
            UIFactory.LayoutElem(_modalBody.gameObject, 260f, 260f);
            var actions = UIFactory.Rect(box.transform, "ModalActions");
            UIFactory.LayoutElem(actions, 88f, 88f);
            var hl = actions.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 14f; hl.childAlignment = TextAnchor.MiddleCenter; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            _modalActions = actions.transform;
            _modal.SetActive(false);
        }

        public void ShowModal(string title, string body, params (string Label, Color Bg, Color Fg, Action Cb)[] actions)
        {
            _modalTitle.text = title;
            _modalBody.text = body;
            UIFactory.ClearChildren(_modalActions);
            foreach (var a in actions)
            {
                var b = UIFactory.Button(_modalActions.transform, a.Label, a.Bg, a.Fg, 30f);
                UIFactory.LayoutElem(b.gameObject, 80f, 80f); { var le = b.GetComponent<LayoutElement>(); le.minWidth = 320f; le.preferredWidth = 320f; }
                var cb = a.Cb;
                b.onClick.AddListener(() => { _modal.SetActive(false); cb?.Invoke(); });
            }
            _modal.SetActive(true);
        }

        public void ShowTab(string name)
        {
            _tabBattle.SetActive(name == "Hub");
            _tabDeck.SetActive(name == "Deck");
            _tabShop.SetActive(name == "Shop");
            _tabEvents.SetActive(name == "Events");
            _tabClan.SetActive(name == "Clan");
            foreach (var kv in _navBtns)
            {
                bool active = kv.Key == name;
                kv.Value.image.color = active ? new Color(0.008f, 0.518f, 0.78f) : new Color(0.05f, 0.157f, 0.235f);
                kv.Value.GetComponentInChildren<TextMeshProUGUI>().color = active ? Color.white : new Color(0.8f, 0.85f, 0.88f);
            }
            if (name == "Hub" || name == "Shop") Refresh();
        }

        private void RefreshTierChips()
        {
            foreach (var kv in _tierBtns)
            {
                bool active = (SelectedTier == AiTierId.Sailor && kv.Key.StartsWith("Sailor")) ||
                              (SelectedTier == AiTierId.Corsair && kv.Key.StartsWith("Corsair")) ||
                              (SelectedTier == AiTierId.Admiral && kv.Key.StartsWith("Admiral"));
                kv.Value.image.color = active ? new Color(0.008f, 0.518f, 0.78f) : new Color(0.03f, 0.16f, 0.26f);
                kv.Value.GetComponentInChildren<TextMeshProUGUI>().color = active ? Color.white : UIFactory.Muted;
            }
        }

        private void RefreshEnvChips()
        {
            foreach (var kv in _envBtns)
            {
                bool active = kv.Key == SelectedEnvironmentIndex;
                kv.Value.image.color = active ? new Color(0.008f, 0.518f, 0.78f) : new Color(0.03f, 0.16f, 0.26f);
                kv.Value.GetComponentInChildren<TextMeshProUGUI>().color = active ? Color.white : UIFactory.Muted;
            }
        }

        public void Toast(string msg)
        {
            if (_toast == null) return;
            _toast.text = msg;
            _toastT = 1.6f;
        }

        private void Update()
        {
            if (_toast != null && _toastT > 0f)
            {
                _toastT -= Time.deltaTime;
                float a = Mathf.Clamp01(_toastT / 0.4f);
                _toast.color = new Color(_toast.color.r, _toast.color.g, _toast.color.b, a);
            }
            // free chest countdown refresh (cheap, once changes each second boundary handled by text set)
            if (_gm != null && _freeChestText != null && gameObject.activeInHierarchy && _tabBattle.activeSelf)
            {
                long rem = _gm.ProfileSvc.FreeChestSecondsRemaining;
                string txt = rem <= 0 ? "Free Chest Ready" : $"Free {rem / 3600}h {(rem % 3600) / 60}m";
                if (_freeChestText.text != txt) _freeChestText.text = txt;
            }
        }

        private void ClickSfx() => _gm?.Audio?.Click();

        private void OnClaimFreeChest()
        {
            var r = _gm.ProfileSvc.ClaimFreeGoldenChest();
            if (r == null) { Toast("Free chest not ready yet"); return; }
            ClickSfx();
            _gm.Audio?.Chest();
            ShowChestReward(r.Value);
            Refresh();
        }

        private void ShowChestReward(ChestReward r)
        {
            var card = CardDatabase.Get(r.CardId);
            ShowModal(r.Kind == "golden" ? "Golden Chest!" : "Wooden Chest!",
                $"{card.ShortLabel}  {card.Name}\nupgraded to Lv.{r.NewCardLevel}!\n+{r.Gold} Gold  +{r.Gems} Gems",
                ("Collect", UIFactory.BtnGold1, new Color(0.12f, 0.1f, 0.03f), null));
            _gm.Audio?.Chest();
        }

        private void ShowChestReward(string kind) => Toast("Chest opened!");

        public void Refresh()
        {
            if (_gm == null || _gm.ProfileSvc == null) return;
            var p = _gm.ProfileSvc.Profile;
            _lvText.text = "Lv." + p.Level;
            _trophiesText.text = p.Trophies.ToString();
            _goldText.text = p.Gold.ToString();
            _gemsText.text = p.Gems.ToString();
            string avg = CardDatabase.AvgElixir(p.Deck).ToString("0.0");
            _avgText1.text = $"ACTIVE DECK (Avg {avg})";
            _avgText2.text = $"8-CARD DECK (Avg {avg})";
            _clanSunkText.text = $"Total Enemy Ships Sunk: {p.ShipsSunkTotal}";
            RefreshTierChips();
            RefreshEnvChips();

            UIFactory.ClearChildren(_hubDeckGrid);
            for (int i = 0; i < Math.Min(4, p.Deck.Count); i++)
            {
                var c = CardDatabase.Get(p.Deck[i]);
                UIFactory.CardTile(_hubDeckGrid, c.ShortLabel, c.Name, c.Terrain.ToString(), c.Cost, 0, true, false, out _);
            }

            UIFactory.ClearChildren(_chestsGrid);
            for (int i = 0; i < p.Chests.Count; i++)
            {
                string ch = p.Chests[i];
                int idx = i;
                var go = UIFactory.CardTile(_chestsGrid, ch == null ? "--" : ch == "golden" ? "GC" : "WC",
                    ch == null ? "Empty" : ch == "golden" ? "Golden" : "Wooden", ch == null ? "" : "Tap Open", 0, 0, false, false, out var btn);
                if (ch != null) btn.onClick.AddListener(() => { var r = _gm.ProfileSvc.OpenChestSlot(idx); _gm.Audio?.Chest(); Refresh(); if (r != null) ShowChestReward(r.Value); });
                else btn.interactable = false;
                _ = go;
            }

            UIFactory.ClearChildren(_deckSlotsGrid);
            for (int i = 0; i < p.Deck.Count; i++)
            {
                string id = p.Deck[i];
                int idx = i;
                var c = CardDatabase.Get(id);
                var go = UIFactory.CardTile(_deckSlotsGrid, c.ShortLabel, c.Name, c.Terrain.ToString(), c.Cost, p.CardLevel(id), true, false, out var btn);
                btn.onClick.AddListener(() => OnDeckSlotClicked(idx));
                _ = go;
            }

            RefreshCollection();
            RefreshCodex();
            RefreshQuests();
            RefreshClan();
        }

        private void ShowLastChestNote() => Toast("Chest opened!");

        private void OnDeckSlotClicked(int idx)
        {
            var p = _gm.ProfileSvc.Profile;
            if (_selectedSwap != null)
            {
                string old = p.Deck[idx];
                if (_selectedSwap == old) { _selectedSwap = null; Refresh(); return; }
                // swap semantics without duplicates: replace slot with selected, old card leaves deck (HTML behaviour)
                p.Deck[idx] = _selectedSwap;
                _selectedSwap = null;
                _gm.ProfileSvc.SetDeck(p.Deck);
                ClickSfx();
                Toast("Deck updated");
                Refresh();
                return;
            }
            string id = p.Deck[idx];
            var c = CardDatabase.Get(id);
            int cost = _gm.ProfileSvc.UpgradeCost(id);
            ShowModal(c.Name,
                $"{c.ShortLabel}\nTerrain: {c.Terrain}  Cost: {c.Cost}  Level: {p.CardLevel(id)}\nTap another card in the collection below to swap into this slot.",
                ($"Upgrade ({cost}g)", UIFactory.BtnGold1, new Color(0.12f, 0.1f, 0.03f), () =>
                {
                    if (!_gm.ProfileSvc.UpgradeCard(id)) { Toast("Not enough gold!"); return; }
                    _gm.Audio?.Chest();
                    Refresh();
                }),
                ("Close", new Color(0.04f, 0.13f, 0.2f), UIFactory.Muted, null));
        }

        private void RefreshCollection()
        {
            if (_collectionGrid == null) return;
            var p = _gm.ProfileSvc.Profile;
            UIFactory.ClearChildren(_collectionGrid);
            foreach (var c in CardDatabase.All)
            {
                if (_filter != "all" && c.Terrain.ToString().ToLowerInvariant() != _filter) continue;
                bool inDeck = p.Deck.Contains(c.Id);
                bool sel = _selectedSwap == c.Id;
                UIFactory.CardTile(_collectionGrid, c.ShortLabel, c.Name, inDeck ? "IN DECK" : c.Terrain.ToString(), c.Cost, 0, inDeck, sel, out var btn);
                var cid = c.Id; var cname = c.Name; var wasInDeck = inDeck;
                btn.onClick.AddListener(() =>
                {
                    if (wasInDeck) { Toast("Already in deck"); return; }
                    _selectedSwap = cid;
                    Toast($"Tap a deck slot to equip {cname}");
                    Refresh();
                });
            }
        }

        private void RefreshCodex()
        {
            if (_codexGrid == null || _codexGrid.childCount > 0) return;
            for (int i = 0; i < CardDatabase.CodexExtra.Length; i++)
            {
                var go = UIFactory.Rect(_codexGrid, "Codex" + i);
                UIFactory.Image(go, new Color(0.075f, 0.23f, 0.337f, 0.85f));
                var b = go.AddComponent<Button>(); b.targetGraphic = go.GetComponent<Image>();
                var t = UIFactory.Text(go.transform, $"#{CardDatabase.All.Count + i + 1}\n{CardDatabase.CodexExtra[i]}", 20f, UIFactory.Ink);
                UIFactory.Full(t.gameObject);
                int n = CardDatabase.All.Count + i + 1; string nm = CardDatabase.CodexExtra[i];
                b.onClick.AddListener(() => Toast($"#{n} {nm} - locked codex entry"));
            }
        }

        private void RefreshQuests()
        {
            if (_questsList == null) return;
            UIFactory.ClearChildren(_questsList);
            foreach (var q in _gm.ProfileSvc.Profile.Quests)
            {
                var row = UIFactory.Rect(_questsList.transform, "Quest_" + q.id);
                UIFactory.Image(row, new Color(0.02f, 0.11f, 0.18f, 0.85f));
                UIFactory.LayoutElem(row.gameObject, 76f, 76f);
                var label = UIFactory.Text(row.transform, $"{q.label} ({q.cur}/{q.req})", 28f, UIFactory.Ink, TextAlignmentOptions.Left);
                UIFactory.Anchored(label.gameObject, -240f, 0f, 560f, 64f, new Vector2(0.5f, 0.5f));
                bool done = q.cur >= q.req;
                var b = UIFactory.Button(row.transform, q.claimed ? "Claimed" : done ? $"+{q.reward}g" : "In Progress",
                    q.claimed ? new Color(0.04f, 0.13f, 0.2f) : done ? UIFactory.BtnGold1 : UIFactory.BtnBlue1,
                    q.claimed ? UIFactory.Muted : done ? new Color(0.12f, 0.1f, 0.03f) : Color.white, 26f);
                UIFactory.Anchored(b.gameObject, 360f, 0f, 240f, 60f, new Vector2(0.5f, 0.5f));
                b.interactable = !q.claimed && done;
                var qid = q.id;
                b.onClick.AddListener(() => { if (_gm.ProfileSvc.ClaimQuest(qid)) { _gm.Audio?.Chest(); Refresh(); } });
            }
        }

        private void RefreshClan()
        {
            if (_clanRoster == null || _clanRoster.childCount > 0 && false) { }
            UIFactory.ClearChildren(_clanRoster);
            var p = _gm.ProfileSvc.Profile;
            var rows = new[]
            {
                ("Captain Redwake", "Leader", "2,480"),
                ("Salty Barnacle", "Co-Lead", "2,110"),
                ("You (Pirate King)", "Member", p.Trophies.ToString())
            };
            foreach (var (nm, role, tr) in rows)
            {
                var row = UIFactory.Rect(_clanRoster.transform, "Member");
                UIFactory.Image(row, new Color(0.02f, 0.11f, 0.18f, 0.85f));
                UIFactory.LayoutElem(row.gameObject, 72f, 72f);
                var a = UIFactory.Text(row.transform, nm, 27f, UIFactory.Ink, TextAlignmentOptions.Left);
                UIFactory.Anchored(a.gameObject, -330f, 0f, 440f, 56f, new Vector2(0.5f, 0.5f));
                var b2 = UIFactory.Text(row.transform, role, 25f, UIFactory.Muted);
                UIFactory.Anchored(b2.gameObject, 40f, 0f, 220f, 56f, new Vector2(0.5f, 0.5f));
                var c2 = UIFactory.Text(row.transform, tr, 27f, UIFactory.GoldLight, TextAlignmentOptions.Right);
                UIFactory.Anchored(c2.gameObject, 380f, 0f, 240f, 56f, new Vector2(0.5f, 0.5f));
            }
        }
    }
}
