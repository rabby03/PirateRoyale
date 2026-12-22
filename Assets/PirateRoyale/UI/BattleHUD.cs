using System;
using PirateRoyale.Core;
using PirateRoyale.Data;
using PirateRoyale.Services;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PirateRoyale.UI
{
    /// <summary>Forwards hand-card pointer events to BattleController (tap-select + drag-to-arena).</summary>
    public class HandCardView : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public int Slot;
        public GameManager Gm;
        public void OnPointerDown(PointerEventData e) => Gm?.Controller?.BeginDrag(Slot);
        public void OnPointerUp(PointerEventData e) => Gm?.Controller?.EndDragFromCard();
        public void OnPointerEnter(PointerEventData e) { }
        public void OnPointerExit(PointerEventData e) { }
    }

    /// <summary>Battle HUD: crowns/timer/controls, elixir bar, hand, next card, ticker, toasts, end modal.</summary>
    public class BattleHUD : MonoBehaviour
    {
        private GameManager _gm;
        private bool _built;
        private TextMeshProUGUI _enemyCrowns, _timerText, _playerCrowns, _modeBadge, _elixirText, _nextText, _terrainHint, _toast;
        private Image _elixirFill;
        private TextMeshProUGUI _ticker1, _ticker2;
        private Button _camBtn, _speedBtn, _pauseBtn, _soundBtn;
        private readonly HandCardView[] _handViews = new HandCardView[4];
        private readonly Image[] _handImgs = new Image[4];
        private readonly TextMeshProUGUI[] _handLabels = new TextMeshProUGUI[4];
        private readonly TextMeshProUGUI[] _handNames = new TextMeshProUGUI[4];
        private readonly TextMeshProUGUI[] _handCosts = new TextMeshProUGUI[4];
        private readonly Outline[] _handOutlines = new Outline[4];
        private string _handSig = "";
        private float _toastT;

        private GameObject _endModal;
        private TextMeshProUGUI _endTitle, _endBody;

        public void Build(GameManager gm)
        {
            if (_built) return;
            _built = true;
            _gm = gm;
            UIFactory.Full(gameObject);

            // arena area is transparent (3D behind); only HUD elements are opaque.
            // Top HUD bar
            var top = UIFactory.Rect(transform, "HudTop");
            UIFactory.Anchored(top, 0f, -50f, 1080f, 100f, new Vector2(0.5f, 1f));
            var trt = UIFactory.Rt(top);
            trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f); trt.pivot = new Vector2(0.5f, 1f);
            trt.offsetMin = new Vector2(0f, -100f); trt.offsetMax = new Vector2(0f, 0f);

            // left pills (centres within 1080 width): Enemy | Timer | You | mode
            _enemyCrowns = Pill(top.transform, 100f, 176f, "0", new Color(0.99f, 0.64f, 0.69f), "Enemy");
            _timerText = Pill(top.transform, 278f, 168f, "3:00", UIFactory.GoldLight, "");
            _playerCrowns = Pill(top.transform, 448f, 164f, "0", UIFactory.PlayerBlue, "You");
            _modeBadge = Pill(top.transform, 566f, 96f, "Tilt", UIFactory.Muted, "");

            // right buttons anchored to the right edge (centres from right): Top | 1x | II | Snd | Exit
            _camBtn = SmallBtnR(top.transform, 396f, 100f, "Top");
            _camBtn.onClick.AddListener(() => { _gm.Controller.ToggleCamera(); _modeBadge.text = _gm.Controller.CameraRigComp != null && _gm.Controller.CameraRigComp.TopMode ? "Top" : "Tilt"; _camBtn.GetComponentInChildren<TextMeshProUGUI>().text = _gm.Controller.CameraRigComp != null && _gm.Controller.CameraRigComp.TopMode ? "2.5D" : "Top"; });
            _speedBtn = SmallBtnR(top.transform, 304f, 72f, "1x");
            _speedBtn.onClick.AddListener(() => { _gm.Controller.ToggleSpeed(); _speedBtn.GetComponentInChildren<TextMeshProUGUI>().text = _gm.Controller.Speed + "x"; });
            _pauseBtn = SmallBtnR(top.transform, 226f, 72f, "II");
            _pauseBtn.onClick.AddListener(() => { _gm.Controller.TogglePause(); _pauseBtn.GetComponentInChildren<TextMeshProUGUI>().text = _gm.Controller.Paused ? ">" : "II"; _pauseBtn.image.color = _gm.Controller.Paused ? UIFactory.Ok : new Color(0.04f, 0.13f, 0.2f); });
            _soundBtn = SmallBtnR(top.transform, 148f, 72f, "Snd");
            _soundBtn.onClick.AddListener(() => { bool m = _gm.Audio.ToggleMute(); _soundBtn.GetComponentInChildren<TextMeshProUGUI>().text = m ? "Mute" : "Snd"; });
            var retreat = SmallBtnR(top.transform, 56f, 100f, "Exit");
            retreat.onClick.AddListener(() => _gm.Controller.ExitToHub());

            var hintGo = UIFactory.Rect(transform, "TerrainHint");
            UIFactory.Anchored(hintGo, 0f, -160f, 760f, 56f, new Vector2(0.5f, 1f));
            UIFactory.Image(hintGo, new Color(0.016f, 0.07f, 0.11f, 0.85f));
            _terrainHint = UIFactory.Text(hintGo.transform, "", 28f, UIFactory.Ink);
            UIFactory.Full(_terrainHint.gameObject);
            hintGo.SetActive(false);

            var toastGo = UIFactory.Rect(transform, "Toast");
            UIFactory.Anchored(toastGo, 0f, -250f, 820f, 64f, new Vector2(0.5f, 1f));
            UIFactory.Image(toastGo, new Color(0.06f, 0.09f, 0.165f, 0.92f));
            _toast = UIFactory.Text(toastGo.transform, "", 32f, UIFactory.GoldLight);
            UIFactory.Full(_toast.gameObject);
            _toast.color = new Color(_toast.color.r, _toast.color.g, _toast.color.b, 0f);
            toastGo.SetActive(false); // show on demand only (no empty dark bar)

            // combat ticker: both lines at the top-left, just below the top HUD bar
            var tickerGo = UIFactory.Rect(transform, "Ticker");
            var tkRt = UIFactory.Rt(tickerGo);
            tkRt.anchorMin = new Vector2(0f, 1f); tkRt.anchorMax = new Vector2(0f, 1f); tkRt.pivot = new Vector2(0f, 1f);
            tkRt.anchoredPosition = new Vector2(16f, -108f); tkRt.sizeDelta = new Vector2(620f, 104f);
            var tv = tickerGo.AddComponent<VerticalLayoutGroup>();
            tv.spacing = 6f; tv.childAlignment = TextAnchor.UpperLeft; tv.childForceExpandWidth = true; tv.childForceExpandHeight = false;
            _ticker1 = TickerLine(tickerGo.transform);
            _ticker2 = TickerLine(tickerGo.transform);

            BuildHandDock();
            BuildEndModal();
            gameObject.SetActive(false);
        }

        private TextMeshProUGUI Pill(Transform parent, float centerX, float w, string txt, Color c, string prefix)
        {
            var go = UIFactory.Rect(parent, "Pill");
            UIFactory.Image(go, new Color(0.06f, 0.17f, 0.255f, 0.9f));
            UIFactory.Anchored(go, centerX, 0f, w, 60f, new Vector2(0f, 0.5f));
            var t = UIFactory.Text(go.transform, prefix.Length > 0 ? prefix + " " + txt : txt, 30f, c);
            UIFactory.Full(t.gameObject);
            return t;
        }

        private Button SmallBtnR(Transform parent, float distFromRight, float w, string label)
        {
            var b = UIFactory.Button(parent, label, new Color(0.04f, 0.13f, 0.2f), UIFactory.Muted, 25f);
            UIFactory.Anchored(b.gameObject, -distFromRight, 0f, w, 56f, new Vector2(1f, 0.5f));
            return b;
        }

        private TextMeshProUGUI TickerLine(Transform parent)
        {
            var go = UIFactory.Rect(parent, "TickerLine");
            UIFactory.Image(go, new Color(0.016f, 0.063f, 0.102f, 0.75f));
            UIFactory.LayoutElem(go, 48f, 48f);
            var t = UIFactory.Text(go.transform, "", 25f, UIFactory.Ink, TextAlignmentOptions.Left);
            UIFactory.Full(t.gameObject);
            var rt = UIFactory.Rt(t.gameObject); rt.offsetMin = new Vector2(14f, 0f);
            return t;
        }

        private void BuildHandDock()
        {
            // Slim full-width dock, 150px tall: compact cards on top, Next + segmented elixir bar below.
            var dock = UIFactory.Rect(transform, "HandDock");
            UIFactory.Image(dock, new Color(0.05f, 0.24f, 0.58f, 0.97f));
            var drt = UIFactory.Rt(dock);
            drt.anchorMin = new Vector2(0f, 0f); drt.anchorMax = new Vector2(1f, 0f); drt.pivot = new Vector2(0.5f, 0f);
            drt.offsetMin = new Vector2(0f, 0f); drt.offsetMax = new Vector2(0f, 150f);
            var dol = dock.AddComponent<Outline>(); dol.effectColor = new Color(0.45f, 0.75f, 1f, 0.8f); dol.effectDistance = new Vector2(2f, -2f);

            var gridGo = UIFactory.Rect(dock.transform, "HandGrid");
            UIFactory.Anchored(gridGo, 0f, -6f, 1040f, 102f, new Vector2(0.5f, 1f));
            var gl = gridGo.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(245f, 96f); gl.spacing = new Vector2(12f, 4f);
            gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 4;
            gl.childAlignment = TextAnchor.MiddleCenter;

            for (int i = 0; i < 4; i++)
            {
                var go = UIFactory.Rect(gridGo.transform, "Hand" + i);
                _handImgs[i] = UIFactory.Image(go, new Color(0.13f, 0.42f, 0.72f));
                _handOutlines[i] = go.AddComponent<Outline>();
                _handOutlines[i].effectColor = new Color(0.75f, 0.9f, 1f); _handOutlines[i].effectDistance = new Vector2(2f, -2f);
                var view = go.AddComponent<HandCardView>();
                view.Slot = i; view.Gm = null;
                _handViews[i] = view;

                var badge = UIFactory.Rect(go.transform, "Cost");
                UIFactory.Image(badge, UIFactory.Elixir);
                UIFactory.Anchored(badge, -92f, 30f, 30f, 30f, new Vector2(0.5f, 0.5f));
                _handCosts[i] = UIFactory.Text(badge.transform, "0", 20f, Color.white);
                UIFactory.Full(_handCosts[i].gameObject);

                _handLabels[i] = UIFactory.Text(go.transform, "--", 32f, UIFactory.GoldLight);
                UIFactory.Anchored(_handLabels[i].gameObject, -58f, 0f, 96f, 44f, new Vector2(0.5f, 0.5f));
                _handNames[i] = UIFactory.Text(go.transform, "", 15f, UIFactory.Ink, TextAlignmentOptions.Left);
                UIFactory.Anchored(_handNames[i].gameObject, 48f, 0f, 142f, 44f, new Vector2(0.5f, 0.5f));
            }
            foreach (var v in _handViews) v.Gm = _gm;

            var row = UIFactory.Rect(dock.transform, "ElixirRow");
            var rrt = UIFactory.Rt(row);
            rrt.anchorMin = new Vector2(0.5f, 0f); rrt.anchorMax = new Vector2(0.5f, 0f); rrt.pivot = new Vector2(0.5f, 0f);
            rrt.anchoredPosition = new Vector2(0f, 6f); rrt.sizeDelta = new Vector2(1040f, 34f);

            // Next-card mini box (left of elixir bar)
            var nextGo = UIFactory.Rect(row.transform, "NextBox");
            UIFactory.Image(nextGo, new Color(0.03f, 0.13f, 0.3f, 0.95f));
            UIFactory.Anchored(nextGo, -468f, 0f, 76f, 32f, new Vector2(0.5f, 0.5f));
            var nol = nextGo.AddComponent<Outline>(); nol.effectColor = new Color(0.99f, 0.9f, 0.54f); nol.effectDistance = new Vector2(2f, -2f);
            _nextText = UIFactory.Text(nextGo.transform, "--", 20f, new Color(0.99f, 0.9f, 0.54f));
            UIFactory.Full(_nextText.gameObject);

            // elixir droplet + count
            var drop = UIFactory.Rect(row.transform, "Drop");
            UIFactory.Image(drop, UIFactory.Elixir);
            var drpRt = UIFactory.Rt(drop);
            drpRt.anchorMin = drpRt.anchorMax = new Vector2(0.5f, 0.5f); drpRt.pivot = new Vector2(0.5f, 0.5f);
            drpRt.anchoredPosition = new Vector2(-402f, 0f); drpRt.sizeDelta = new Vector2(20f, 20f);
            drpRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _elixirText = UIFactory.Text(row.transform, "5/10", 24f, Color.white, TextAlignmentOptions.Left);
            UIFactory.Anchored(_elixirText.gameObject, -360f, 0f, 84f, 32f, new Vector2(0.5f, 0.5f));

            // segmented elixir bar
            var barGo = UIFactory.Rect(row.transform, "ElixirBar");
            UIFactory.Image(barGo, new Color(0.02f, 0.06f, 0.14f));
            UIFactory.Anchored(barGo, 92f, 0f, 760f, 18f, new Vector2(0.5f, 0.5f));
            var ol = barGo.AddComponent<Outline>(); ol.effectColor = new Color(0.91f, 0.47f, 0.98f, 0.6f); ol.effectDistance = new Vector2(2f, -2f);
            var fillGo = UIFactory.Rect(barGo.transform, "Fill");
            var frt = UIFactory.Rt(fillGo);
            frt.anchorMin = new Vector2(0f, 0f); frt.anchorMax = new Vector2(0.5f, 1f); frt.offsetMin = new Vector2(2f, 2f); frt.offsetMax = new Vector2(-2f, -2f);
            _elixirFill = UIFactory.Image(fillGo, UIFactory.Elixir);
            for (int i = 1; i < 10; i++)
            {
                var tick = UIFactory.Rect(barGo.transform, "Tick" + i);
                UIFactory.Image(tick, new Color(0.02f, 0.06f, 0.14f, 0.85f));
                var trt2 = UIFactory.Rt(tick);
                float f = i / 10f;
                trt2.anchorMin = new Vector2(f, 0f); trt2.anchorMax = new Vector2(f, 1f);
                trt2.offsetMin = new Vector2(-1.5f, 1.5f); trt2.offsetMax = new Vector2(1.5f, -1.5f);
            }
        }

        private void BuildEndModal()
        {
            _endModal = UIFactory.Rect(transform, "EndModal");
            UIFactory.Full(_endModal);
            UIFactory.Image(_endModal, new Color(0.008f, 0.039f, 0.067f, 0.82f));
            var box = UIFactory.Panel(_endModal.transform, "EndBox");
            UIFactory.Anchored(box, 0f, 0f, 880f, 700f, new Vector2(0.5f, 0.5f));
            var v = box.AddComponent<VerticalLayoutGroup>();
            v.spacing = 18f; v.padding = new RectOffset(30, 30, 30, 30); v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.UpperCenter;
            _endTitle = UIFactory.Text(box.transform, "VICTORY!", 58f, UIFactory.GoldLight);
            UIFactory.LayoutElem(_endTitle.gameObject, 84f, 84f);
            _endBody = UIFactory.Text(box.transform, "", 32f, UIFactory.Ink);
            UIFactory.LayoutElem(_endBody.gameObject, 320f, 320f);
            var row = UIFactory.Rect(box.transform, "EndActions");
            UIFactory.LayoutElem(row, 92f, 92f);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 14f; hl.childAlignment = TextAnchor.MiddleCenter; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            var rematch = UIFactory.Button(row.transform, "Rematch", UIFactory.BtnGold1, new Color(0.12f, 0.1f, 0.03f), 32f);
            UIFactory.LayoutElem(rematch.gameObject, 84f, 84f); { var le = rematch.GetComponent<LayoutElement>(); le.minWidth = 340f; le.preferredWidth = 340f; }
            rematch.onClick.AddListener(() => { _endModal.SetActive(false); _gm.Controller.StartMatch(_gm.Controller.CurrentMode, _gm.Controller.CurrentTier); });
            var harbor = UIFactory.Button(row.transform, "Harbor", UIFactory.BtnBlue1, Color.white, 32f);
            UIFactory.LayoutElem(harbor.gameObject, 84f, 84f); { var le = harbor.GetComponent<LayoutElement>(); le.minWidth = 340f; le.preferredWidth = 340f; }
            harbor.onClick.AddListener(() => { _endModal.SetActive(false); _gm.Controller.ExitToHub(); });
            _endModal.SetActive(false);
        }

        public void OnMatchEnded(MatchReward reward, MatchSim sim)
        {
            if (sim == null) { _endModal.SetActive(false); return; }
            bool won = sim.Outcome == MatchOutcome.Victory;
            _endTitle.text = won ? "VICTORY!" : "DEFEAT";
            _endTitle.color = won ? UIFactory.GoldLight : UIFactory.Bad;
            string sign = reward.TrophyDelta >= 0 ? "+" : "";
            _endBody.text = $"Crowns: You {sim.PlayerCrowns} - {sim.EnemyCrowns} Enemy ({sign}{reward.TrophyDelta})\n\n" +
                            $"Damage Dealt: {Mathf.RoundToInt(sim.DmgDealt)}\n" +
                            $"Ships Sunk: {sim.ShipsSunk}\n" +
                            $"Reward: +{reward.Gold} gold   +{reward.XpGained} XP" + (reward.LeveledUp ? "\nLevel Up!" : "");
            _endModal.SetActive(true);
        }

        public void ShowToast(string msg)
        {
            _toast.transform.parent.gameObject.SetActive(true);
            _toast.text = msg;
            _toastT = 1.5f;
        }

        public void SetTicker(string a, string b)
        {
            _ticker1.text = a; _ticker2.text = b;
        }

        private void Update()
        {
            if (_toastT > 0f)
            {
                _toastT -= Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(_toastT / 0.4f);
                _toast.color = new Color(_toast.color.r, _toast.color.g, _toast.color.b, a);
                if (_toastT <= 0f) _toast.transform.parent.gameObject.SetActive(false);
            }
            if (_gm == null || _gm.Controller == null || _gm.Controller.Sim == null || !_gm.Controller.InBattle) return;
            var sim = _gm.Controller.Sim;

            int sec = Mathf.CeilToInt(Math.Max(0f, sim.TimeRemaining));
            _timerText.text = $"{sec / 60}:{sec % 60:00}";
            _enemyCrowns.text = "Enemy " + sim.EnemyCrowns;
            _playerCrowns.text = "You " + sim.PlayerCrowns;
            _elixirText.text = $"{Mathf.FloorToInt(sim.PlayerElixir)}/10";
            var frt = UIFactory.Rt(_elixirFill.gameObject);
            frt.anchorMax = new Vector2(Mathf.Clamp01(sim.PlayerElixir / 10f), 1f);

            var next = CardDatabase.Get(sim.NextCardId ?? sim.Hand[0]);
            _nextText.text = next.ShortLabel;

            _ticker1.transform.parent.gameObject.SetActive(sim.Ticker.Count > 0);
            _ticker2.transform.parent.gameObject.SetActive(sim.Ticker.Count > 1);
            if (sim.Ticker.Count > 0) _ticker1.text = sim.Ticker[0];
            if (sim.Ticker.Count > 1) _ticker2.text = sim.Ticker[1];

            bool sel = _gm.Controller.SelectedSlot >= 0;
            _terrainHint.transform.parent.gameObject.SetActive(sel);
            if (sel) _terrainHint.text = _gm.Controller.TerrainHintFor(_gm.Controller.SelectedSlot);

            // hand rebuild only when signature changes
            string sig = string.Join(",", sim.Hand) + "|" + Mathf.FloorToInt(sim.PlayerElixir) + "|" + _gm.Controller.SelectedSlot;
            if (sig != _handSig)
            {
                _handSig = sig;
                RefreshHand(sim);
            }
        }

        private void RefreshHand(MatchSim sim)
        {
            for (int i = 0; i < 4; i++)
            {
                if (i >= sim.Hand.Count) { _handViews[i].gameObject.SetActive(false); continue; }
                _handViews[i].gameObject.SetActive(true);
                var def = CardDatabase.Get(sim.Hand[i]);
                bool afford = sim.PlayerElixir >= def.Cost;
                bool selected = _gm.Controller.SelectedSlot == i;
                _handLabels[i].text = def.ShortLabel;
                _handNames[i].text = $"{def.Name}\n{def.Terrain}";
                _handCosts[i].text = def.Cost.ToString();
                _handImgs[i].color = afford ? new Color(0.13f, 0.42f, 0.72f) : new Color(0.13f, 0.42f, 0.72f, 0.45f);
                _handOutlines[i].effectColor = selected ? UIFactory.Ok : UIFactory.PanelBorder;
            }
        }

        public void ResetForBattle()
        {
            _handSig = "";
            _endModal.SetActive(false);
            _speedBtn.GetComponentInChildren<TextMeshProUGUI>().text = "1x";
            _pauseBtn.GetComponentInChildren<TextMeshProUGUI>().text = "II";
            _pauseBtn.image.color = new Color(0.04f, 0.13f, 0.2f);
            _modeBadge.text = "Tilt";
            if (_camBtn != null) _camBtn.GetComponentInChildren<TextMeshProUGUI>().text = "Top";
        }
    }
}
