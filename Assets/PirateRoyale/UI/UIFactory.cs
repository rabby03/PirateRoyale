using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PirateRoyale.UI
{
    /// <summary>Shared uGUI/TMP construction helpers (hub + HUD built in code; scene YAML stays generated-only).</summary>
    public static class UIFactory
    {
        public static TMP_FontAsset Font;
        public static readonly Color Ink = new Color(0.973f, 0.984f, 0.988f);
        public static readonly Color Muted = new Color(0.576f, 0.773f, 0.992f);
        public static readonly Color Gold = new Color(0.984f, 0.851f, 0.082f);
        public static readonly Color GoldLight = new Color(0.992f, 0.878f, 0.184f);
        public static readonly Color Elixir = new Color(0.851f, 0.275f, 0.937f);
        public static readonly Color Ok = new Color(0.29f, 0.871f, 0.502f);
        public static readonly Color Bad = new Color(0.973f, 0.443f, 0.443f);
        public static readonly Color PlayerBlue = new Color(0.22f, 0.741f, 0.973f);
        public static readonly Color PanelCol = new Color(0.031f, 0.114f, 0.176f, 0.92f);
        public static readonly Color PanelBorder = new Color(0.204f, 0.467f, 0.612f);
        public static readonly Color BtnGold1 = new Color(0.992f, 0.878f, 0.184f);
        public static readonly Color BtnBlue1 = new Color(0.22f, 0.741f, 0.973f);
        public static readonly Color Hairline = new Color(1f, 1f, 1f, 0.12f);

        public static GameObject Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        public static RectTransform Rt(GameObject go) => go.GetComponent<RectTransform>();

        public static void Full(GameObject go)
        {
            var rt = Rt(go);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        public static void AnchorStretched(GameObject go, float l, float b, float r, float t)
        {
            var rt = Rt(go);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }

        public static void Anchored(GameObject go, float x, float y, float w, float h, Vector2 anchor)
        {
            var rt = Rt(go);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        public static Image Image(GameObject go, Color c)
        {
            var img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
            img.color = c;
            return img;
        }

        public static GameObject Panel(Transform parent, string name, Color c = default)
        {
            var go = Rect(parent, name);
            Image(go, c.a <= 0f ? PanelCol : c);
            var ol = go.AddComponent<Outline>();
            ol.effectColor = PanelBorder; ol.effectDistance = new Vector2(2f, -2f);
            return go;
        }

        public static TextMeshProUGUI Text(Transform parent, string txt, float size, Color c, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var go = Rect(parent, "Text");
            var t = go.AddComponent<TextMeshProUGUI>();
            if (Font != null) t.font = Font;
            t.text = txt; t.fontSize = size; t.color = c; t.alignment = align;
            t.enableWordWrapping = true; t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string label, Color bg, Color fg, float fontSize = 30f)
        {
            var go = Rect(parent, "Btn_" + label);
            var img = Image(go, bg);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var t = Text(go.transform, label, fontSize, fg);
            Full(t.gameObject);
            var ol = go.AddComponent<Outline>();
            ol.effectColor = new Color(1f, 1f, 1f, 0.35f); ol.effectDistance = new Vector2(1.5f, -1.5f);
            return btn;
        }

        public static void Grid(GameObject go, int cols, float cellW, float cellH, float spacing)
        {
            Full(go);
            var g = go.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(cellW, cellH);
            g.spacing = new Vector2(spacing, spacing);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = cols;
            g.childAlignment = TextAnchor.UpperCenter;
        }

        public static void Vertical(Transform parent, float spacing = 12f)
        {
            var v = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.childAlignment = TextAnchor.UpperCenter;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
        }

        public static void LayoutElem(GameObject go, float minH = -1f, float prefH = -1f)
        {
            var le = go.AddComponent<LayoutElement>();
            if (minH >= 0) le.minHeight = minH;
            if (prefH >= 0) le.preferredHeight = prefH;
        }

        /// <summary>Card tile used in hub grids and hand: cost badge, short label, name, tag.</summary>
        public static GameObject CardTile(Transform parent, string shortLabel, string name, string tag, int cost, int level, bool inDeck, bool selected, out Button btn)
        {
            var go = Rect(parent, "Tile_" + name);
            var img = Image(go, new Color(0.075f, 0.23f, 0.337f));
            btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var ol = go.AddComponent<Outline>();
            ol.effectColor = selected ? Ok : inDeck ? Gold : PanelBorder;
            ol.effectDistance = new Vector2(3f, -3f);

            var badge = Rect(go.transform, "CostBadge");
            Image(badge, Elixir);
            Anchored(badge, -34f, 34f, 44f, 44f, new Vector2(0.5f, 1f));
            var bc = Text(badge.transform, cost.ToString(), 30f, Color.white);
            Full(bc.gameObject);

            var lab = Text(go.transform, shortLabel, 44f, GoldLight);
            Anchored(lab.gameObject, 0f, 8f, 170f, 64f, new Vector2(0.5f, 0.62f));

            var nm = Text(go.transform, name, 21f, Ink);
            Anchored(nm.gameObject, 0f, -22f, 170f, 34f, new Vector2(0.5f, 0.5f));

            var tg = Text(go.transform, level > 0 ? tag + " Lv." + level : tag, 19f, Muted);
            Anchored(tg.gameObject, 0f, -48f, 170f, 30f, new Vector2(0.5f, 0.5f));
            return go;
        }

        public static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.Destroy(t.GetChild(i).gameObject);
        }
    }
}
