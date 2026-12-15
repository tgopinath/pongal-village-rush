using PongalRush.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PongalRush.UI
{
    /// <summary>
    /// Builds the race HUD at runtime (safe-area aware): lap counter, your position, sugarcane boost meter, countdown,
    /// GO / WRONG WAY / FINAL LAP / SPLASH callouts, the podium standings with "Race again", and touch controls
    /// (steering stick left, BOOST + HOP right).
    /// </summary>
    public class Hud : MonoBehaviour
    {
        public Sprite RoundSprite; // optional; a plain circle is generated if missing

        Text _lap, _place, _placeOf, _centre, _sub, _standings;
        Image[] _cane;
        GameObject _results, _controls;
        Font _font;
        int _lastLap;
        float _lapFlash;

        static readonly Color Ink = new(0.18f, 0.1f, 0.08f);
        static readonly Color Gold = new(0.97f, 0.77f, 0.19f);
        static readonly Color Marigold = new(0.98f, 0.55f, 0.1f);
        static readonly Color Cane = new(0.6f, 0.82f, 0.3f);

        void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (RoundSprite == null) RoundSprite = MakeCircle();
            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1f;

            var safe = Rect("Safe", canvasGo.transform);
            ApplySafeArea(safe);

            _lap = Label(safe, "Lap", 64, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(40, -26), new Vector2(600, 90));
            _place = Label(safe, "Place", 140, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(-40, -10), new Vector2(400, 170));
            _place.color = Gold;
            _placeOf = Label(safe, "Of", 52, TextAnchor.UpperLeft, new Vector2(0.5f, 1), new Vector2(110, -80), new Vector2(200, 80));
            _placeOf.rectTransform.pivot = new Vector2(0, 1);
            _centre = Label(safe, "Centre", 150, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(1700, 220));
            _sub = Label(safe, "Sub", 54, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600, 90));

            // touch controls: steer on the left, BOOST + HOP on the right, sugarcane meter above BOOST
            _controls = Rect("Controls", safe).gameObject;
            var stickArea = Rect("StickArea", _controls.transform);
            stickArea.anchorMin = Vector2.zero; stickArea.anchorMax = new Vector2(0.45f, 0.75f); stickArea.offsetMin = stickArea.offsetMax = Vector2.zero;
            stickArea.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            var stickBase = Circle(stickArea, "Base", 220, new Color(1, 1, 1, 0.25f));
            var knob = Circle(stickBase, "Knob", 110, new Color(1, 1, 1, 0.75f));
            var joy = stickArea.gameObject.AddComponent<VirtualJoystick>(); joy.Base = stickBase; joy.Knob = knob;
            stickBase.gameObject.SetActive(false);

            Button(_controls.transform, "BOOST", new Vector2(-170, 190), 250, new Color(0.38f, 0.72f, 0.3f), true);
            Button(_controls.transform, "HOP", new Vector2(-400, 110), 170, Marigold, false);
            _cane = new Image[PongalRush.Characters.Fighter.MaxCane];
            for (int i = 0; i < _cane.Length; i++)
            {
                var c = Rect("Cane" + i, _controls.transform); c.anchorMin = c.anchorMax = new Vector2(1, 0);
                c.anchoredPosition = new Vector2(-240 + i * 70, 360); c.sizeDelta = new Vector2(26, 90);
                _cane[i] = c.gameObject.AddComponent<Image>(); _cane[i].raycastTarget = false;
            }

            // results: standings + play again
            _results = Rect("Results", safe).gameObject;
            _standings = Label(_results.transform, "Standings", 46, TextAnchor.UpperCenter, new Vector2(0.5f, 0.47f), Vector2.zero, new Vector2(1200, 420));
            _standings.horizontalOverflow = HorizontalWrapMode.Overflow; _standings.verticalOverflow = VerticalWrapMode.Overflow;
            _standings.rectTransform.pivot = new Vector2(0.5f, 1);
            var again = Circle(_results.transform, "PlayAgain", 0, Gold);
            again.anchorMin = again.anchorMax = new Vector2(0.5f, 0.1f); again.sizeDelta = new Vector2(420, 110);
            again.GetComponent<Image>().sprite = null;
            var b = again.gameObject.AddComponent<Button>();
            b.onClick.AddListener(PongalRush.Audio.GameAudio.Click);
            b.onClick.AddListener(() => MatchManager.Instance.RequestRestart());
            var t = Label(again, "Label", 52, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 110));
            t.text = "RACE AGAIN"; t.color = Ink; t.GetComponent<Outline>().enabled = false;
            _results.SetActive(false);

            var leave = Circle(safe, "Leave", 0, new Color(1, 1, 1, 0.85f));
            leave.anchorMin = leave.anchorMax = new Vector2(1, 1); leave.pivot = new Vector2(1, 1);
            leave.anchoredPosition = new Vector2(-30, -30); leave.sizeDelta = new Vector2(200, 80);
            leave.GetComponent<Image>().sprite = null;
            var lb = leave.gameObject.AddComponent<Button>();
            lb.onClick.AddListener(PongalRush.Audio.GameAudio.Click);
            lb.onClick.AddListener(PongalRush.Net.NetSession.Leave);
            var lt = Label(leave, "Label", 36, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200, 80));
            lt.text = "LEAVE"; lt.color = Ink; lt.GetComponent<Outline>().enabled = false;
        }

        public static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

        void Update()
        {
            var m = MatchManager.Instance;
            if (m == null || _lap == null || !m.IsReady) return;
            var me = m.Player;
            int place = me != null ? m.PlaceOf(me) : 0;
            _lap.text = me != null && m.State != MatchManager.Phase.Waiting ? $"LAP {me.DisplayLap}/{PongalRush.Gameplay.TrackLayout.Laps}" : "";
            _place.text = me != null && m.State is MatchManager.Phase.Playing or MatchManager.Phase.Results ? Ordinal(place) : "";
            _placeOf.text = _place.text.Length > 0 ? $"/{m.Fighters.Count}" : "";
            if (me != null)
                for (int i = 0; i < _cane.Length; i++) _cane[i].color = i < me.S.Cane ? Cane : new Color(1, 1, 1, 0.25f);

            if (me != null && me.S.Lap != _lastLap) { if (me.S.Lap == PongalRush.Gameplay.TrackLayout.Laps && _lastLap > 0) _lapFlash = 2.2f; _lastLap = me.S.Lap; }
            _lapFlash -= Time.deltaTime;

            switch (m.State)
            {
                case MatchManager.Phase.Waiting:
                    _centre.text = $"{m.HumanCount}/6"; _centre.color = Color.white;
                    _sub.text = $"Waiting for players… starting in {Mathf.CeilToInt(m.CountdownLeft)}  (bots fill empty spots)";
                    _results.SetActive(false); _controls.SetActive(false);
                    break;
                case MatchManager.Phase.Countdown:
                    int c = Mathf.CeilToInt(Mathf.Max(0.01f, m.CountdownLeft));
                    _centre.text = c > 3 ? "" : c.ToString(); _centre.color = Gold;
                    _sub.text = "3 laps round the village — grab sugarcane, BOOST on the straights!";
                    _results.SetActive(false); _controls.SetActive(true);
                    break;
                case MatchManager.Phase.Playing:
                    bool go = m.Elapsed < 1.2f;
                    if (me != null && me.IsFinished) { _centre.text = $"{Ordinal(me.S.FinishOrder)}!"; _centre.color = Gold; _sub.text = "Pongalo Pongal!  Waiting for the others…"; }
                    else if (go) { _centre.text = "GO!"; _centre.color = Cane; _sub.text = ""; }
                    else if (me != null && me.IsRespawning) { _centre.text = "SPLASH!"; _centre.color = new Color(0.6f, 0.9f, 1f); _sub.text = "Back to the last arch…"; }
                    else if (me != null && me.S.WrongWay > 1.2f) { _centre.text = "WRONG WAY"; _centre.color = new Color(1f, 0.4f, 0.3f); _sub.text = "Turn round!"; }
                    else if (_lapFlash > 0) { _centre.text = "FINAL LAP!"; _centre.color = Marigold; _sub.text = ""; }
                    else { _centre.text = ""; _sub.text = me != null && me.IsBoosting ? "" : ""; }
                    _controls.SetActive(me == null || !me.IsFinished);
                    _results.SetActive(false);
                    break;
                case MatchManager.Phase.Results:
                    _centre.text = m.LocalWon ? "YOU WIN!" : m.LocalPodium ? "ON THE PODIUM!" : "RACE OVER";
                    _centre.color = m.LocalPodium ? Gold : Color.white;
                    _sub.text = "Pongalo Pongal!" + (m.Runner.IsSinglePlayer ? "" : $"   ·   next race in {Mathf.CeilToInt(m.CountdownLeft)}");
                    var st = m.Standings; var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < st.Count; i++)
                        sb.AppendLine($"{Ordinal(i + 1)}   {st[i].DisplayName}   {(st[i].IsFinished ? FormatTime(m.RaceTime(st[i])) : $"lap {st[i].DisplayLap}")}");
                    _standings.text = sb.ToString();
                    _results.SetActive(true); _results.transform.Find("PlayAgain").gameObject.SetActive(m.IsHost); _controls.SetActive(false);
                    break;
            }
        }

        static string FormatTime(float t) => $"{(int)(t / 60)}:{t % 60:00.0}";

        RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        Text Label(Transform parent, string name, int size, TextAnchor align, Vector2 anchor, Vector2 pos, Vector2 box)
        {
            var rt = Rect(name, parent);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(anchor.x == 0 ? 0 : 0.5f, anchor.y == 1 ? 1 : 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = box;
            var t = rt.gameObject.AddComponent<Text>();
            t.font = _font; t.fontSize = size; t.alignment = align; t.fontStyle = FontStyle.Bold; t.color = Color.white;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var o = rt.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(4, -4);
            return t;
        }

        RectTransform Circle(Transform parent, string name, float size, Color c)
        {
            var rt = Rect(name, parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(size, size);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = RoundSprite; img.color = c;
            return rt;
        }

        RectTransform Button(Transform parent, string label, Vector2 pos, float size, Color c, bool jump)
        {
            var rt = Circle(parent, label, size, c);
            rt.anchorMin = rt.anchorMax = new Vector2(1, 0); rt.anchoredPosition = pos;
            rt.gameObject.AddComponent<ActionButton>().IsJump = jump;
            var t = Label(rt, "Label", (int)(size * 0.2f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            t.text = label;
            return rt;
        }

        static void ApplySafeArea(RectTransform rt)
        {
            Rect s = Screen.safeArea;
            rt.anchorMin = new Vector2(s.xMin / Screen.width, s.yMin / Screen.height);
            rt.anchorMax = new Vector2(s.xMax / Screen.width, s.yMax / Screen.height);
        }

        static Sprite MakeCircle()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                    byte a = (byte)(Mathf.Clamp01(n / 2f - d) * 255);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
