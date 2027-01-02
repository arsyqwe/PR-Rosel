using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>The display: engine speed and speed, map, messages, the measured side of the car on Tab and the menu on Esc.
    /// It makes its own parts when the scene starts.</summary>
    [DefaultExecutionOrder(300)]                                   // after the camera
    public sealed class Hud : MonoBehaviour
    {
        [Serializable] public struct Town { public string name; public Vector2 middle; public float reach; }

        [SerializeField] VehicleBridge car;
        [SerializeField] FollowCamera eye;
        [SerializeField] CarSound sound;
        [SerializeField] TMP_FontAsset plain, bold;
        [SerializeField, TextArea] string sources;
        [SerializeField] Town[] towns = new Town[0];

        static readonly Color Back = new Color(0.035f, 0.047f, 0.067f, 0.78f), Quiet = new Color(0.66f, 0.71f, 0.78f), Bright = new Color(0.95f, 0.96f, 0.98f),
            Good = new Color(0.44f, 0.88f, 0.52f), Busy = new Color(1f, 0.80f, 0.25f), Blue = new Color(0.38f, 0.75f, 1f), Bad = new Color(1f, 0.38f, 0.30f);
        static readonly string[] Hours = { "Gündüz", "Şafak", "Gece" }, Views = { "Uzak takip", "Yakın takip", "Kaput", "Sürücü" };

        RectTransform root, drive, data, keys, menu, credits;
        Gauge gauge;
        MiniMap map;
        TMP_Text speed, gear, mode, place, note, values;
        readonly TMP_Text[] aids = new TMP_Text[3], tires = new TMP_Text[4];
        readonly Plate[] aidPlates = new Plate[3];
        Sketch tirePlan, pedals, ball;
        float nextText, noteUntil;
        Night night;
        JoinedRoad joined;
        FollowCamera.View shownView;
        Night.Hour shownHour;
        int shownPlace, chosen;
        Row[] rows;
        Plate bar;

        sealed class Row
        {
            public string Name;
            public Func<string> Value;
            public Action<int> Change;                              // -1, 1; 0: Enter or a click
            public TMP_Text Left, Right;
        }

        void Start()
        {
            // Unity goes on with the size of the last run, however small; only a size asked for at the start counts here
            if (!Application.isEditor && Screen.width < 1920 && Display.main.systemWidth >= 1920 && Array.IndexOf(Environment.GetCommandLineArgs(), "-screen-width") < 0)
                Screen.SetResolution(Screen.fullScreen ? Display.main.systemWidth : 1920, Screen.fullScreen ? Display.main.systemHeight : 1080, Screen.fullScreenMode);
            Build();
        }

        public void Build()
        {
            if (root != null) return;
            root = (RectTransform)transform;
            night = FindFirstObjectByType<Night>();
            joined = FindFirstObjectByType<JoinedRoad>();
            drive = Area("Drive", root, Vector2.zero, Vector2.one, Vector2.zero);

            gauge = Shape<Gauge>("Gauge", drive, new Vector2(1f, 0f), new Vector2(-196f, 190f), Vector2.zero);
            Transform g = gauge.transform;
            VehicleParams p = car.Simulation != null ? car.Simulation.Model.P : VehicleParams.FromJson(car.CarFile);
            gauge.Redline = (float)p.redline_rpm;
            gauge.Shift = Mathf.Min(gauge.Shift, 0.93f * gauge.Redline);
            for (int k = 0; k <= Mathf.CeilToInt(gauge.Redline / 1000f); k++)
                Text(k.ToString(), g, Drawn.Way(gauge.Angle(1000f * k)) * (Gauge.Radius - 33f), 19f, TextAlignmentOptions.Center, 1000f * k >= gauge.Shift ? Bad : Quiet);
            gear = Text("", g, new Vector2(-12f, 62f), 46f, TextAlignmentOptions.Center, Busy, bold);
            mode = Text("", g, new Vector2(20f, 56f), 17f, TextAlignmentOptions.Center, Quiet);
            speed = Text("", g, new Vector2(0f, 2f), 98f, TextAlignmentOptions.Center, Bright, bold);
            Text("km/h", g, new Vector2(0f, -49f), 20f, TextAlignmentOptions.Center, Quiet);
            Text("TURBO", g, new Vector2(-86f, -87f), 13f, TextAlignmentOptions.Center, Blue);
            pedals = Shape<Sketch>("Pedals", g, Vector2.one / 2f, new Vector2(0f, -76f), Vector2.zero);
            pedals.Draw = (s, h) =>
            {
                void Bar(float y, float share, Color32 c)
                {
                    s.Box(h, new Rect(-46f, y, 92f, 5f), 2.5f, new Color32(255, 255, 255, 38));
                    if (share > 0.01f) s.Box(h, new Rect(-46f, y, Mathf.Max(5f, 92f * share), 5f), 2.5f, c);
                }
                Bar(4f, (float)car.Throttle, Good);
                Bar(-5f, (float)car.Brake, Bad);
            };
            for (int k = 0; k < 3; k++)
            {
                aidPlates[k] = Shape<Plate>("Aid", g, Vector2.one / 2f, new Vector2(56f * (k - 1), -111f), new Vector2(50f, 24f));
                aidPlates[k].Round = 6f;
                aids[k] = Text(new[] { "ESP", "TCS", "ABS" }[k], aidPlates[k].transform, Vector2.zero, 17f, TextAlignmentOptions.Center, Color.black, bold);
            }

            map = new GameObject("Map", typeof(RectTransform)).AddComponent<MiniMap>();
            Put((RectTransform)map.transform, drive, Vector2.zero, new Vector2(150f, 176f), Vector2.zero);
            map.Build(car.transform);
            map.gameObject.SetActive(!map.Empty);
            place = Text("", drive, new Vector2(150f, 34f), 23f, TextAlignmentOptions.Center, Bright, null, Vector2.zero);
            place.outlineWidth = 0.18f;
            place.outlineColor = new Color32(0, 0, 0, 200);

            Plate plate = Shape<Plate>("Message", root, new Vector2(0.5f, 1f), new Vector2(0f, -54f), new Vector2(560f, 44f));
            plate.color = Back;
            note = Text("", plate.transform, Vector2.zero, 24f, TextAlignmentOptions.Center, Bright);

            MakeData();
            keys = Card("Keys", new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(400f, 522f));
            string list = "W A S D\tGaz, fren, direksiyon\nBoşluk\tTam fren\nV\tKamerayı değiştir\nB\tArkaya bak\nSağ fare tuşu\tEtrafa bak\nM,  E / Q\tElle vites, büyüt / küçült\nR\tGeri vites (dururken)\n" +
                "1  2  3\tESP, TCS, ABS\nN\tGündüz, şafak, gece\n" + (joined != null ? "G\tÖbür ilçeye geç\n" : "") + "T\tHava sıcaklığı\nBackspace\tBaşa dön\nC\tBaşa dön, motor soğuk\nTab\tÖlçümler\nH\tBu liste\nEsc\tMenü";
            Text("<b>Tuşlar</b>", keys, new Vector2(24f, -28f), 26f, TextAlignmentOptions.Left, Bright, bold, new Vector2(0f, 1f));
            int line = 0;
            foreach (string l in list.Split('\n'))
            {
                float y = -64f - 27f * line++;
                Text(l.Split('\t')[0], keys, new Vector2(24f, y), 20f, TextAlignmentOptions.Left, Busy, null, new Vector2(0f, 1f));
                Text(l.Split('\t')[1], keys, new Vector2(150f, y), 20f, TextAlignmentOptions.Left, Bright, null, new Vector2(0f, 1f));
            }
            keys.gameObject.SetActive(false);
            MakeMenu();
            if (sound != null) sound.Volume = PlayerPrefs.GetFloat("volume", sound.Volume);
            if (eye != null) shownView = eye.Now;
            if (night != null) shownHour = night.Now;
            if (joined != null) shownPlace = joined.Place;
            Say("Esc: menü     H: tuşlar     V: kamera", 9f);
            Refresh(0f);
        }

        // ---- making parts

        static void Put(RectTransform r, Transform under, Vector2 corner, Vector2 at, Vector2 size)
        {
            r.SetParent(under, false);
            r.anchorMin = r.anchorMax = corner;
            r.anchoredPosition = at;
            r.sizeDelta = size;
        }

        static RectTransform Area(string name, Transform under, Vector2 low, Vector2 high, Vector2 size)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(under, false);
            (r.anchorMin, r.anchorMax, r.sizeDelta) = (low, high, size);
            return r;
        }

        static T Shape<T>(string name, Transform under, Vector2 corner, Vector2 at, Vector2 size) where T : Graphic
        {
            T s = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
            Put(s.rectTransform, under, corner, at, size);
            s.raycastTarget = false;
            return s;
        }

        RectTransform Card(string name, Vector2 corner, Vector2 at, Vector2 size)
        {
            Plate p = Shape<Plate>(name, root, corner, at, size);
            p.rectTransform.pivot = corner;
            p.color = Back;
            return p.rectTransform;
        }

        TMP_Text Text(string text, Transform under, Vector2 at, float size, TextAlignmentOptions align, Color c, TMP_FontAsset font = null, Vector2? corner = null)
        {
            TMP_Text t = Shape<TextMeshProUGUI>("Text", under, corner ?? Vector2.one / 2f, at, Vector2.zero);
            t.font = font != null ? font : plain;
            (t.fontSize, t.alignment, t.color, t.text) = (size, align, c, text);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        void MakeData()
        {
            data = Card("Data", Vector2.one, new Vector2(-24f, -24f), new Vector2(372f, 470f));
            Text("Lastikler", data, new Vector2(24f, -28f), 24f, TextAlignmentOptions.Left, Bright, bold, new Vector2(0f, 1f));
            tirePlan = Shape<Sketch>("Tires", data, new Vector2(0.5f, 1f), new Vector2(0f, -138f), Vector2.zero);
            tirePlan.Draw = (s, h) =>
            {
                s.Box(h, new Rect(-27f, -74f, 54f, 148f), 20f, new Color32(255, 255, 255, 22));
                if (car.Simulation == null) return;
                for (int i = 0; i < 4; i++)
                    s.Box(h, new Rect(i % 2 == 0 ? -52f : 32f, i < 2 ? 24f : -72f, 20f, 48f), 6f, Warmth((float)car.Simulation.State[FourWheelModel.T_SURF + i]));
            };
            for (int i = 0; i < 4; i++)
            {
                tires[i] = Text("", data, new Vector2(i % 2 == 0 ? 124f : 248f, i < 2 ? -90f : -186f), 18f, i % 2 == 0 ? TextAlignmentOptions.Right : TextAlignmentOptions.Left, Bright, null, new Vector2(0f, 1f));
                tires[i].lineSpacing = -12f;
            }
            Text("İvme", data, new Vector2(24f, -246f), 24f, TextAlignmentOptions.Left, Bright, bold, new Vector2(0f, 1f));
            ball = Shape<Sketch>("Ball", data, new Vector2(0f, 1f), new Vector2(92f, -336f), Vector2.zero);
            ball.Draw = (s, h) =>
            {
                Color32 thin = new Color32(255, 255, 255, 60);
                s.Arc(h, Vector2.zero, 65f, 66f, 0f, 360f, thin, thin);          // 1.2 g
                s.Arc(h, Vector2.zero, 32.5f, 33.5f, 0f, 360f, thin, thin);
                Sketch.Line(h, new Vector2(-66f, 0f), new Vector2(66f, 0f), 0.4f, s.Rim, thin);
                Sketch.Line(h, new Vector2(0f, -66f), new Vector2(0f, 66f), 0.4f, s.Rim, thin);
                if (car.Simulation == null) return;
                // Where the driver is pushed: outwards in a bend, forwards when braking
                var push = new Vector2((float)car.Simulation.Telemetry.ay, -(float)car.Simulation.Telemetry.ax) / (float)VehicleParams.G;
                s.Disc(h, Vector2.ClampMagnitude(push / 1.2f, 1f) * 65f, 7f, Busy);
            };
            values = Text("", data, new Vector2(190f, -346f), 20f, TextAlignmentOptions.Left, Bright, null, new Vector2(0f, 1f));
            data.gameObject.SetActive(false);
        }

        static Color32 Warmth(float celsius) => celsius < 75f ? Color.Lerp(new Color(0.30f, 0.60f, 1f), Good, Mathf.InverseLerp(20f, 75f, celsius)) : Color.Lerp(Good, Bad, Mathf.InverseLerp(85f, 130f, celsius));

        void MakeMenu()
        {
            menu = Area("Menu", root, Vector2.zero, Vector2.one, Vector2.zero);
            Image shade = menu.gameObject.AddComponent<Image>();
            shade.color = new Color(0.01f, 0.015f, 0.025f, 0.62f);
            Plate card = Shape<Plate>("Card", menu, Vector2.one / 2f, Vector2.zero, new Vector2(620f, 620f));
            (card.color, card.Round) = (new Color(0.035f, 0.047f, 0.067f, 0.96f), 18f);
            Text("Project Rosel", card.transform, new Vector2(48f, -58f), 46f, TextAlignmentOptions.Left, Bright, bold, new Vector2(0f, 1f));
            Text("Mercedes-AMG C 63 S   ·   D-100", card.transform, new Vector2(48f, -98f), 22f, TextAlignmentOptions.Left, Quiet, null, new Vector2(0f, 1f));
            bar = Shape<Plate>("Chosen", card.transform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(572f, 46f));
            bar.color = new Color(1f, 0.77f, 0.29f, 0.16f);
            var all = new System.Collections.Generic.List<Row>();
            void Add(string name, Func<string> value, Action<int> change) => all.Add(new Row { Name = name, Value = value, Change = change });
            int Next(int now, int step, int count) => (now + (step == 0 ? 1 : step) + count) % count;
            Add("Devam et", null, s => { if (s == 0) Open(false); });
            if (joined != null && joined.Starts > 0) Add("Başlangıç yeri", () => joined.Name(joined.Place), s => joined.Go(Next(joined.Place, s, joined.Starts)));
            if (night != null) Add("Saat", () => Hours[(int)night.Now], s => night.Set((Night.Hour)Next((int)night.Now, s, 3)));
            if (eye != null) Add("Kamera", () => Views[(int)eye.Now], s => eye.Set((FollowCamera.View)Next((int)eye.Now, s, 4)));
            if (sound != null) Add("Ses", () => $"%{Mathf.RoundToInt(100f * sound.Volume)}", s =>
            {
                sound.Volume = s == 0 ? sound.Volume >= 0.99f ? 0f : sound.Volume + 0.1f : sound.Volume + 0.1f * s;
                PlayerPrefs.SetFloat("volume", sound.Volume);
            });
            Add("Ekran", () => Screen.fullScreen ? "Tam ekran" : "Pencere", s =>
            {
                bool window = Screen.fullScreen;
                Screen.SetResolution(window ? 1920 : Display.main.systemWidth, window ? 1080 : Display.main.systemHeight, window ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);
            });
            Add("Kaynaklar", null, s => { if (s == 0) credits.gameObject.SetActive(true); });
            Add("Oyundan çık", null, s => { if (s == 0) Application.Quit(); });
            rows = all.ToArray();
            for (int k = 0; k < rows.Length; k++)
            {
                rows[k].Left = Text(rows[k].Name, card.transform, new Vector2(48f, RowAt(k)), 27f, TextAlignmentOptions.Left, Bright, null, new Vector2(0f, 1f));
                rows[k].Right = Text("", card.transform, new Vector2(-48f, RowAt(k)), 27f, TextAlignmentOptions.Right, Busy, null, Vector2.one);
            }
            Text("Yön tuşları ve Enter, ya da fare", card.transform, new Vector2(0f, 34f), 18f, TextAlignmentOptions.Center, Quiet, null, new Vector2(0.5f, 0f));

            credits = Area("Credits", root, Vector2.zero, Vector2.one, Vector2.zero);
            credits.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.027f, 0.04f, 0.97f);
            TMP_Text t = Text(sources, credits, Vector2.zero, 24f, TextAlignmentOptions.Center, Bright);
            t.rectTransform.sizeDelta = new Vector2(1300f, 800f);
            t.textWrappingMode = TextWrappingModes.Normal;
            Text("Esc: geri", credits, new Vector2(0f, 46f), 20f, TextAlignmentOptions.Center, Quiet, null, new Vector2(0.5f, 0f));
            menu.gameObject.SetActive(false);
            credits.gameObject.SetActive(false);
        }

        static float RowAt(int k) => -160f - 50f * k;

        // ---- while driving

        public void Say(string text, float seconds = 2.5f)
        {
            note.text = text;
            note.transform.parent.gameObject.SetActive(true);
            ((RectTransform)note.transform.parent).sizeDelta = new Vector2(note.GetPreferredValues(text).x + 56f, 44f);
            noteUntil = Time.unscaledTime + seconds;
        }

        public void Open(bool open)
        {
            menu.gameObject.SetActive(open);
            credits.gameObject.SetActive(false);
            drive.gameObject.SetActive(!open);
            Time.timeScale = open ? 0f : 1f;
            AudioListener.pause = open;
            chosen = 0;
            if (open) Rows();
        }

        /// <summary>Measured values of the car beside the road, on or off.</summary>
        public void ShowData(bool on) => data.gameObject.SetActive(on);
        public void ShowKeys(bool on) => keys.gameObject.SetActive(on);
        public void ShowCredits(bool on) => credits.gameObject.SetActive(on);

        void OnDestroy()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        void Rows()
        {
            for (int k = 0; k < rows.Length; k++)
            {
                rows[k].Left.color = k == chosen ? Bright : Quiet;
                rows[k].Right.text = rows[k].Value == null ? "" : k == chosen ? "<   " + rows[k].Value() + "   >" : rows[k].Value();
            }
            bar.rectTransform.anchoredPosition = new Vector2(0f, RowAt(chosen));
        }

        void MenuKeys(Keyboard k)
        {
            if (credits.gameObject.activeSelf) return;
            Gamepad pad = Gamepad.current;
            bool Key_(Key a, Key b) => k != null && (k[a].wasPressedThisFrame || k[b].wasPressedThisFrame);
            if (Key_(Key.DownArrow, Key.S) || pad != null && pad.dpad.down.wasPressedThisFrame) chosen = (chosen + 1) % rows.Length;
            if (Key_(Key.UpArrow, Key.W) || pad != null && pad.dpad.up.wasPressedThisFrame) chosen = (chosen + rows.Length - 1) % rows.Length;
            if (Key_(Key.LeftArrow, Key.A) || pad != null && pad.dpad.left.wasPressedThisFrame) rows[chosen].Change(-1);
            else if (Key_(Key.RightArrow, Key.D) || pad != null && pad.dpad.right.wasPressedThisFrame) rows[chosen].Change(1);
            else if (Key_(Key.Enter, Key.NumpadEnter) || pad != null && pad.buttonSouth.wasPressedThisFrame) rows[chosen].Change(0);
            Mouse m = Mouse.current;
            if (m != null && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)bar.transform.parent, m.position.ReadValue(), null, out Vector2 at))
            {
                float top = ((RectTransform)bar.transform.parent).rect.yMax;
                for (int r = 0; r < rows.Length; r++)
                {
                    if (Mathf.Abs(at.x) > 286f || Mathf.Abs(at.y - top - RowAt(r)) > 24f) continue;
                    if (m.delta.ReadValue() != Vector2.zero) chosen = r;
                    if (!m.leftButton.wasPressedThisFrame) continue;
                    chosen = r;
                    rows[r].Change(rows[r].Value != null && at.x > 0f && at.x < 150f ? -1 : rows[r].Value != null ? 1 : 0);
                    break;
                }
            }
            if (menu.gameObject.activeSelf) Rows();
        }

        void LateUpdate()
        {
            if (root == null) return;
            Keyboard k = Keyboard.current;
            bool pause = k != null && k[Key.Escape].wasPressedThisFrame || Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;
            if (pause && credits.gameObject.activeSelf) credits.gameObject.SetActive(false);
            else if (pause) Open(!menu.gameObject.activeSelf);
            else if (menu.gameObject.activeSelf) MenuKeys(k);
            else if (k != null)
            {
                if (k[Key.Tab].wasPressedThisFrame) ShowData(!data.gameObject.activeSelf);
                if (k[Key.H].wasPressedThisFrame) ShowKeys(!keys.gameObject.activeSelf);
                if (k[Key.K].wasPressedThisFrame) ShowCredits(!credits.gameObject.activeSelf);
                if (k[Key.T].wasPressedThisFrame && car.Simulation != null) Say($"Hava {car.AirTemperature:0} °C");
            }
            Refresh(Time.deltaTime);
        }

        public void Refresh(float seconds)
        {
            VehicleSimulation sim = car.Simulation;
            if (noteUntil > 0f && Time.unscaledTime > noteUntil) { noteUntil = 0f; note.transform.parent.gameObject.SetActive(false); }
            if (eye != null && eye.Now != shownView) Say("Kamera: " + Views[(int)(shownView = eye.Now)]);
            if (night != null && night.Now != shownHour) Say(Hours[(int)(shownHour = night.Now)]);
            if (joined != null && joined.Place != shownPlace) Say(joined.Name(shownPlace = joined.Place));
            if (sim == null || !drive.gameObject.activeSelf) return;
            float v = Mathf.Abs((float)sim.State[FourWheelModel.VX]), rpm = CarSynth.EngineRpm(sim, car.Throttle);
            gauge.Rpm = seconds <= 0f ? rpm : Mathf.Lerp(gauge.Rpm, rpm, 1f - Mathf.Exp(-18f * seconds));
            gauge.Boost = sim.Model.P.turbo_lag > 0.0 ? Mathf.Clamp01((float)sim.State[FourWheelModel.BOOST]) : 0f;
            gauge.SetVerticesDirty();
            pedals.SetVerticesDirty();
            if (!map.Empty) map.Place(v, seconds);
            if (seconds > 0f && Time.unscaledTime < nextText) return;
            nextText = Time.unscaledTime + 0.07f;

            int g = sim.Telemetry.gear;
            speed.SetText("{0:0}", v * 3.6f);
            gear.text = g < 0 ? "R" : g == 0 ? "N" : g.ToString();
            mode.text = g <= 0 ? "" : sim.Model.FixedGear == null ? "OTO" : "ELLE";
            DriverAids a = sim.Aids;
            for (int k = 0; k < 3; k++)
            {
                bool on = a != null && (k == 0 ? a.Esp : k == 1 ? a.Tcs : a.Abs), busy = a != null && (k == 0 ? a.EspActive : k == 1 ? a.TcsActive : a.AbsActive);
                aidPlates[k].color = !on ? new Color(1f, 0.38f, 0.30f, 0.9f) : busy ? Busy : a.Sport && k < 2 ? new Color(0.38f, 0.75f, 1f, 0.85f) : new Color(1f, 1f, 1f, 0.16f);
                aids[k].color = on && !busy && !(a.Sport && k < 2) ? Quiet : new Color(0.03f, 0.04f, 0.06f);
                aids[k].fontStyle = on ? FontStyles.Normal : FontStyles.Strikethrough;
            }
            place.text = Where();
            if (!data.gameObject.activeSelf) return;
            tirePlan.SetVerticesDirty();
            ball.SetVerticesDirty();
            for (int i = 0; i < 4; i++)
            {
                TireParams t = sim.Model.Tires[i];
                double surface = sim.State[FourWheelModel.T_SURF + i], inner = sim.State[FourWheelModel.T_TIRE + i];
                tires[i].text = $"<size=24>{surface:0} °C</size>\n{t.Pressure(inner) / 100.0:0.0} bar\ntutuş %{100.0 * t.ThermalGrip(surface, inner) * sim.Telemetry.groundGrip[i]:0}\nfren {sim.State[FourWheelModel.T_DISC + i]:0} °C";
            }
            values.text = $"yanal<pos=92>{Math.Abs(sim.Telemetry.ay) / VehicleParams.G:0.00} g\n{(sim.Telemetry.ax < -0.3 ? "fren" : "hızlanma")}<pos=92>{Math.Abs(sim.Telemetry.ax) / VehicleParams.G:0.00} g\n" +
                $"motor<pos=92>{Math.Round(rpm / 50.0) * 50.0:0} d/dk\nturbo<pos=92>%{100f * gauge.Boost:0}\nyağ<pos=92>{sim.State[FourWheelModel.T_OIL]:0} °C\nhava<pos=92>{sim.Model.Env.T_air:0} °C";
        }

        /// <summary>The town the car is in, or the way to the next one ahead, as the crow flies.</summary>
        string Where()
        {
            var here = new Vector2(car.transform.position.x, car.transform.position.z);
            var ahead = new Vector2(car.transform.forward.x, car.transform.forward.z);
            string text = "";
            float best = float.MaxValue;
            foreach (Town t in towns)
            {
                float away = (t.middle - here).magnitude;
                if (away < t.reach) return t.name;
                if (Vector2.Dot(t.middle - here, ahead) > 0f && away < best) (best, text) = (away, $"{t.name}  {away / 1000f:0.0} km");
            }
            return text;
        }
    }
}
