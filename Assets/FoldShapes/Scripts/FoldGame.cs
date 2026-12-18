using System.Collections.Generic;
using UnityEngine;

namespace FoldShapes
{
    /// <summary>The whole game: level select, play, folding, camera, buttons and the heads-up display.
    /// Add it to an empty GameObject (the Shapes > Play menu does this for you).</summary>
    public sealed class FoldGame : MonoBehaviour
    {
        enum View { Menu, Play }
        enum Phase { Idle, Folding, Unfolding, Turning }

        sealed class Btn
        {
            public string id;
            public Rect r;
            public Act act;
            public int level = -1;
            public bool on = true;
        }

        const float Pitch3 = 30f;
        const float YawOff = -32f;
        const float FlatDepth = 0.03f;
        const float StepTime = 0.16f;
        static readonly string[] SideNames = { "FRONT", "RIGHT", "BACK", "LEFT" };

        List<FoldLevel> levels;
        int index;
        FoldLevel L;
        FoldState st;
        readonly List<FoldState> undo = new List<FoldState>();
        View screen = View.Menu;

        Camera cam;
        FoldView view;
        FoldAudio sfx;

        // camera
        float yawBase, camYaw, camPitch = Pitch3, camSize = 6f;
        // the 3D camera's angle off the side it faces; chosen per level so blocks hide the pieces less
        float yawOff = YawOff;
        float fromYaw, toYaw, fromPitch, toPitch, fromSize, toSize, fromDepth, toDepth;
        Vector3 camPivot;
        // per side: the centre and half size of what the resting 3D camera actually shows (camera right/up units)
        // (0-3 the 3D views from each side, 4-7 the flat views)
        readonly Vector2[] fitCentre = new Vector2[8], fitHalf = new Vector2[8];
        Vector2 fitShift;

        Phase phase = Phase.Idle;
        float phaseStart, phaseDur;
        bool lookSwitched;
        FoldState pending;
        float busyUntil;
        bool checkWinAfterMove;
        Act queued = Act.None;

        int moves;
        bool won;
        float wonAt;
        float levelAt = -10f;
        string toast = "";
        float toastAt = -10f;

        // background shapes
        readonly List<Transform> bgShapes = new List<Transform>();
        Transform bgRoot;
        readonly List<Vector3> bgBase = new List<Vector3>();
        readonly List<float> bgScale = new List<float>();

        // ui
        readonly List<Btn> buttons = new List<Btn>();
        string pressedId = "";
        float pressedAt = -10f;
        float ui = 1f;
        // the screen's safe area in GUI pixels (y down); every HUD rect is laid out inside it
        Rect safe = new Rect(0f, 0f, 1280f, 720f);
        // the free part of the safe area, between the buttons and texts, where the puzzle is framed (safe-area pixels)
        float frameL, frameR = 1280f, frameT, frameB = 720f;
        // buttons are reused every frame instead of allocated
        readonly List<Btn> btnPool = new List<Btn>();
        int btnUsed;
        // HUD strings are built once per change, not every frame
        int textLevel = -1, textMoves = -1;
        string chipText = "", nameText = "", hintText = "", movesText = "", lockText = "";
        float titleSize = 60f, titleFor = -1f;
        static readonly string[] Numbers = BuildNumbers(99);
        static readonly string[] SideLetters = { "F", "R", "B", "L" };
        static readonly string[] KeyText = { "WANTED", "MATCHED", "EXTRA" };
        static string[] BuildNumbers(int n) { var a = new string[n + 1]; for (int i = 0; i <= n; i++) a[i] = i.ToString(); return a; }
        Font font;
        GUIStyle style;
        Texture2D circleTex, triTex, ringTex;
        float guiAlpha = 1f;

        // ------------------------------------------------------------------ setup
        void Awake()
        {
            if (Application.isMobilePlatform)
            {
                Application.targetFrameRate = 60;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
            levels = FoldLevel.LoadAll();
            padOn = PlayerPrefs.GetInt("FoldShapes.pad", 1) == 1;
            cam = Camera.main;
            if (cam == null)
            {
                var cgo = new GameObject("Fold Camera");
                cgo.tag = "MainCamera";
                cam = cgo.AddComponent<Camera>();
            }
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = FoldArt.Paper;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 400f;
            cam.allowMSAA = true;
            var al = cam.GetComponent<AudioListener>();
            if (al == null && FindAnyObjectByType<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();

            var vgo = new GameObject("Fold View");
            vgo.transform.SetParent(transform, false);
            view = vgo.AddComponent<FoldView>();
            sfx = gameObject.AddComponent<FoldAudio>();

            font = Resources.Load<Font>("FoldShapes/FoldFont");
            circleTex = MakeCircle(128);
            triTex = MakeTriangle(128);
            ringTex = MakeRing(128, 0.08f);
            BuildBackground();
        }

        void Start()
        {
            ShowMenu();
        }

        static Texture2D MakeCircle(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f, rad = n * 0.5f - 1f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    byte a = (byte)(Mathf.Clamp01(rad - d + 0.5f) * 255f);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        static Texture2D MakeRing(int n, float thickness)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            float c = (n - 1) * 0.5f, outer = n * 0.5f - 1f, inner = outer - n * thickness;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        /// <summary>A triangle pointing up (in GUI space the texture's top row is drawn at the top).</summary>
        static Texture2D MakeTriangle(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // texture row 0 is the bottom; apex at the top row
                    float fy = y / (float)(n - 1);
                    float half = (1f - fy) * 0.5f;
                    float fx = Mathf.Abs(x / (float)(n - 1) - 0.5f);
                    float edge = (half - fx) * n;
                    byte a = (byte)(Mathf.Clamp01(edge + 0.5f) * 255f);
                    px[y * n + x] = new Color32(255, 255, 255, a);
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        void BuildBackground()
        {
            var root = new GameObject("Background Shapes").transform;
            bgRoot = root;
            root.SetParent(cam.transform, false);
            Color[] cols = { FoldArt.Cobalt, FoldArt.Tomato, FoldArt.Sunflower, FoldArt.Mint, FoldArt.Pink };
            Mesh[] meshes = { FoldArt.Disc, FoldArt.HalfDisc, FoldArt.Cube, FoldArt.Disc, FoldArt.HalfDisc, FoldArt.Cube, FoldArt.Disc, FoldArt.HalfDisc };
            // a small poster of shapes on the right of the menu; hidden while playing
            Vector2[] spots =
            {
                new Vector2(1.15f, 0.45f), new Vector2(1.62f, -0.35f), new Vector2(1.7f, 0.62f),
                new Vector2(1.2f, -0.95f), new Vector2(0.55f, 0.75f), new Vector2(1.92f, 0.05f), new Vector2(1.38f, 0.08f)
            };
            float[] sizes = { 0.62f, 0.55f, 0.3f, 0.42f, 0.26f, 0.36f, 0.22f };
            for (int i = 0; i < spots.Length; i++)
            {
                var holder = new GameObject("bg " + i).transform;
                holder.SetParent(root, false);
                var col = cols[i % cols.Length];
                var fill = FoldArt.MeshObject("fill", holder, meshes[i], FoldArt.Solid(col, false));
                var line = FoldArt.MeshObject("line", holder, meshes[i], FoldArt.Solid(FoldArt.Ink, false));
                var shadow = FoldArt.MeshObject("shadow", holder, meshes[i], FoldArt.Solid(FoldArt.Ink, false));
                line.transform.localPosition = new Vector3(0f, 0f, 0.25f);
                line.transform.localScale = Vector3.one * 1.1f;
                shadow.transform.localPosition = new Vector3(0.08f, -0.08f, 0.5f);
                shadow.transform.localScale = Vector3.one * 1.1f;
                if (meshes[i] == FoldArt.Cube)
                {
                    fill.transform.localScale = new Vector3(1f, 1f, 0.05f);
                    line.transform.localScale = new Vector3(1.1f, 1.1f, 0.05f);
                    shadow.transform.localScale = new Vector3(1.1f, 1.1f, 0.05f);
                }
                holder.localRotation = Quaternion.Euler(0f, 0f, i * 37f);
                bgShapes.Add(holder);
                bgBase.Add(new Vector3(spots[i].x, spots[i].y, 300f + i));
                bgScale.Add(sizes[i]);
            }
        }

        void UpdateBackground()
        {
            float aspect = Mathf.Max(0.5f, cam.aspect);
            float t = Time.time;
            bool show = screen == View.Menu && aspect > 1.2f;
            if (bgRoot != null && bgRoot.gameObject.activeSelf != show) bgRoot.gameObject.SetActive(show);
            if (!show) return;
            for (int i = 0; i < bgShapes.Count; i++)
            {
                var b = bgBase[i];
                float drift = Mathf.Sin(t * 0.21f + i * 1.7f) * 0.05f;
                float drift2 = Mathf.Cos(t * 0.17f + i * 2.3f) * 0.05f;
                bgShapes[i].localPosition = new Vector3((b.x * aspect * 0.5f + drift) * camSize, (b.y * 0.85f + drift2) * camSize, b.z);
                bgShapes[i].localScale = Vector3.one * bgScale[i] * camSize;
                bgShapes[i].localRotation = Quaternion.Euler(0f, 0f, i * 37f + t * (i % 2 == 0 ? 4f : -3f));
            }
        }

        // ------------------------------------------------------------------ screens
        void ShowMenu()
        {
            screen = View.Menu;
            swipeLive = false;
            bits.Clear();
            rings.Clear();
            view.Clear();
            CancelInvoke();
            phase = Phase.Idle;
            camPivot = Vector3.zero;
            camSize = 6f;
            camYaw = 0f;
            camPitch = 0f;
            queued = Act.None;
        }

        void StartLevel(int i)
        {
            if (levels == null || levels.Count == 0) return;
            index = Mathf.Clamp(i, 0, levels.Count - 1);
            L = levels[index];
            levelAt = Time.time;
            st = FoldRules.Start(L);
            undo.Clear();
            moves = 0;
            won = false;
            phase = Phase.Idle;
            queued = Act.None;
            screen = View.Play;
            view.squashSide = st.side;
            view.Build(L, st);
            ComputeFit();
            yawBase = -90f * st.side;
            camYaw = yawBase + yawOff;
            camPitch = Pitch3;
            fitShift = fitCentre[st.side];
            camSize = Size3();
            camPivot = view.Pivot;
            Toast("");
            if (FoldInput.TouchDevice && PlayerPrefs.GetInt("FoldShapes.tip", 0) == 0)
            {
                Toast("SWIPE TO MOVE   DOUBLE TAP TO FOLD");
                toastAt = Time.time + 0.8f;
                PlayerPrefs.SetInt("FoldShapes.tip", 1);
                PlayerPrefs.Save();
            }
            sfx.Play("pop", 0.6f);
        }

        // solved flags are read from PlayerPrefs once, not every frame the menu is drawn
        bool[] solvedCache;
        bool Solved(int i)
        {
            if (solvedCache == null || solvedCache.Length != levels.Count)
            {
                solvedCache = new bool[levels.Count];
                for (int k = 0; k < levels.Count; k++) solvedCache[k] = PlayerPrefs.GetInt("FoldShapes.solved." + k, 0) == 1;
            }
            return i >= 0 && i < solvedCache.Length && solvedCache[i];
        }

        int FirstUnsolved()
        {
            for (int i = 0; i < levels.Count; i++) if (!Solved(i)) return i;
            return 0;
        }

        void Toast(string msg)
        {
            toast = msg;
            toastAt = string.IsNullOrEmpty(msg) ? -10f : Time.time;
        }

        // ------------------------------------------------------------------ safe area and camera sizes
        /// <summary>Reads the phone's safe area (clear of notches, rounded corners and system bars) and sets the HUD scale from it.</summary>
        void UpdateSafe()
        {
            var sa = Screen.safeArea;
            if (sa.width < 64f || sa.height < 64f) sa = new Rect(0f, 0f, Screen.width, Screen.height);
            safe = new Rect(sa.x, Screen.height - sa.yMax, sa.width, sa.height);
            // landscape lays out on a 1280 x 720 page, portrait on 720 x 1280, so buttons stay finger sized both ways
            ui = safe.height > safe.width
                ? Mathf.Max(0.55f, Mathf.Min(safe.width / 720f, safe.height / 1280f))
                : Mathf.Max(0.55f, Mathf.Min(safe.width / 1280f, safe.height / 720f));
        }

        /// <summary>Camera size that fits a picture of the given half size (world units) into the free frame.</summary>
        float FitSize(float halfW, float halfH)
        {
            float fw = Mathf.Max(0.2f, (frameR - frameL) / Mathf.Max(1f, Screen.width));
            float fh = Mathf.Max(0.2f, (frameB - frameT) / Mathf.Max(1f, Screen.height));
            float aspect = Mathf.Max(0.3f, cam.aspect);
            return Mathf.Max(halfH / fh, halfW / (aspect * fw));
        }

        /// <summary>Measures, once per level, the outline of the blocks, targets and pieces from each side's resting 3D view,
        /// so the camera fits what is really there and not the level's empty corners.</summary>
        void ComputeFit()
        {
            // look from whichever diagonal hides the pieces and targets less (both ways show the same puzzle)
            float hideA = 0f, hideB = 0f;
            foreach (int s in L.sides)
            {
                float w = s == L.startSide ? 3f : 1f;
                hideA += w * Hidden(s, YawOff);
                hideB += w * Hidden(s, -YawOff);
            }
            yawOff = hideB < hideA - 0.5f ? -YawOff : YawOff;
            var pv = new Vector3((L.W - 1) * 0.5f, (L.H - 1) * 0.5f, (L.D - 1) * 0.5f);
            for (int v = 0; v < 8; v++)
            {
                int s = v & 3;
                bool flatView = v >= 4;
                var rot = flatView ? Quaternion.Euler(0f, -90f * s, 0f) : Quaternion.Euler(Pitch3, -90f * s + yawOff, 0f);
                Vector3 right = rot * Vector3.right, up = rot * Vector3.up;
                float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
                for (int x = 0; x < L.W; x++)
                    for (int y = 0; y < L.H; y++)
                        for (int z = 0; z < L.D; z++)
                        {
                            var p = new Vector3Int(x, y, z);
                            bool used = L.At(p) != Cell.Empty || L.goals.Contains(p) || L.bodies.Contains(p) || L.boxes.Contains(p);
                            if (!used) continue;
                            for (int i = 0; i < 8; i++)
                            {
                                var c = new Vector3(x + ((i & 1) == 0 ? -0.5f : 0.5f), y + ((i & 2) == 0 ? -0.5f : 0.5f), z + ((i & 4) == 0 ? -0.5f : 0.5f)) - pv;
                                float a = Vector3.Dot(c, right), b = Vector3.Dot(c, up);
                                if (a < x0) x0 = a; if (a > x1) x1 = a;
                                if (b < y0) y0 = b; if (b > y1) y1 = b;
                            }
                        }
                if (x0 > x1) { x0 = -1f; x1 = 1f; y0 = -1f; y1 = 1f; }
                fitCentre[v] = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);
                fitHalf[v] = new Vector2((x1 - x0) * 0.5f + 0.45f, (y1 - y0) * 0.5f + 0.55f);
            }
        }

        /// <summary>How much of the pieces and targets the resting 3D camera from side s would see blocked by blocks or cubes
        /// (pieces count double). Rays go from points on each one towards the camera through the grid.</summary>
        float Hidden(int s, float off)
        {
            var rot = Quaternion.Euler(Pitch3, -90f * s + off, 0f);
            Vector3 f = rot * Vector3.forward, r = rot * Vector3.right, up = rot * Vector3.up;
            float total = 0f;
            for (int n = 0; n < L.bodies.Count + L.goals.Count; n++)
            {
                bool body = n < L.bodies.Count;
                var p = body ? L.bodies[n] : L.goals[n - L.bodies.Count];
                int hid = 0;
                for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++)
                    {
                        Vector3 q = (Vector3)p + r * (0.3f * a) + up * (0.3f * b);
                        for (int k = 1; k < 300; k++)
                        {
                            var c = q - f * (k * 0.1f);
                            var cell = new Vector3Int(Mathf.FloorToInt(c.x + 0.5f), Mathf.FloorToInt(c.y + 0.5f), Mathf.FloorToInt(c.z + 0.5f));
                            if (cell == p) continue;
                            if (!L.InBounds(cell) && (cell.y > L.H + 2 || k * 0.1f > 3f * (L.W + L.H + L.D))) break;
                            if (L.At(cell) != Cell.Empty || L.boxes.Contains(cell)) { hid++; break; }
                        }
                    }
                total += (body ? 2f : 1f) * hid / 9f;
            }
            return total;
        }

        /// <summary>Fits what the resting 3D camera shows into the free frame.</summary>
        float Size3()
        {
            var h = fitHalf[st != null ? st.side : 0];
            return FitSize(h.x, h.y);
        }

        float Size2(int s)
        {
            var h = fitHalf[4 + (s & 3)];
            return FitSize(h.x, h.y);
        }

        static float EaseInOut(float x)
        {
            return x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) / 2f;
        }

        void PlaceCamera()
        {
            var rot = Quaternion.Euler(camPitch, camYaw, 0f);
            var lift = screen == View.Play ? Vector3.zero : rot * Vector3.up * (camSize * 0.05f);
            cam.transform.rotation = rot;
            var pos = camPivot - rot * Vector3.forward * 120f - lift;
            float sx = Time.time - shakeAt;
            if (sx >= 0f && sx < 0.18f) pos += rot * Vector3.right * (Mathf.Sin(sx * 70f) * (1f - sx / 0.18f) * camSize * 0.02f);
            if (screen == View.Play)
            {
                // centre the puzzle in the free frame between the buttons, not in the middle of the whole screen
                float cx = (safe.x + (frameL + frameR) * 0.5f) / Mathf.Max(1f, Screen.width) - 0.5f;
                float cy = (safe.y + (frameT + frameB) * 0.5f) / Mathf.Max(1f, Screen.height) - 0.5f;
                pos -= rot * Vector3.right * (cx * 2f * camSize * cam.aspect);
                pos += rot * Vector3.up * (cy * 2f * camSize);
                // and centre on what is really there; eased so turns and folds never jump
                pos += rot * Vector3.right * fitShift.x + rot * Vector3.up * fitShift.y;
            }
            cam.transform.position = pos;
            cam.orthographicSize = camSize;
        }

        // ------------------------------------------------------------------ update
        void Update()
        {
            UpdateSafe();
            Layout();

            Act act = FoldInput.ReadKey();
            if (FoldInput.PointerDown(out var pos))
            {
                pos -= safe.position;
                bool hit = false;
                foreach (var b in buttons) if (b.r.Contains(pos)) hit = true;
                swipeLive = !hit && screen != View.Menu;
                swipeMoved = false;
                if (swipeLive) swipeStart = pos;
                foreach (var b in buttons)
                {
                    if (!b.r.Contains(pos)) continue;
                    pressedId = b.id;
                    pressedAt = Time.time;
                    if (!b.on) { sfx.Play("blocked", 0.4f); break; }
                    sfx.Play("click", 0.6f);
                    if (b.level >= 0) { StartLevel(b.level); act = Act.None; }
                    else if (b.act == Act.None && b.id.StartsWith("side", System.StringComparison.Ordinal)) act = TurnTo(b.id[4] - '0');
                    else act = b.act;
                    break;
                }
            }

            if (swipeLive)
            {
                // a drag moves as soon as it is long enough, and keeps moving if the finger goes on
                float need = 44f * ui;
                if (act == Act.None && FoldInput.PointerHeld(out var held))
                {
                    var d = held - safe.position - swipeStart;
                    if (d.magnitude > need && !won)
                    {
                        act = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (d.x > 0f ? Act.Right : Act.Left) : (d.y > 0f ? Act.Down : Act.Up);
                        swipeStart = held - safe.position;
                        swipeMoved = true;
                    }
                }
                if (FoldInput.PointerUp(out var upPos))
                {
                    upPos -= safe.position;
                    swipeLive = false;
                    var d = upPos - swipeStart;
                    if (act == Act.None && !swipeMoved && d.magnitude > need)
                        act = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (d.x > 0f ? Act.Right : Act.Left) : (d.y > 0f ? Act.Down : Act.Up);
                    else if (act == Act.None && !swipeMoved && d.magnitude < 24f * ui)
                    {
                        // a tap: after a win it goes on, two quick taps in one place fold or unfold
                        if (won) { if (Time.time - wonAt > 0.6f) act = Act.Confirm; }
                        else if (Time.time - tapAt < 0.34f && (upPos - tapPos).magnitude < 70f * ui) { act = Act.Fold; tapAt = -10f; }
                        else { tapAt = Time.time; tapPos = upPos; }
                    }
                }
            }

            if (act == Act.Pad) { TogglePad(); act = Act.None; }

            if (screen == View.Menu)
            {
                if (act == Act.Confirm || act == Act.Fold) StartLevel(FirstUnsolved());
                camSize = Mathf.Lerp(camSize, 6f, Time.deltaTime * 4f);
                PlaceCamera();
                UpdateBackground();
                return;
            }

            StepPhase();
            StepBits();
            if (phase == Phase.Idle && Time.time >= busyUntil && checkWinAfterMove)
            {
                checkWinAfterMove = false;
                CheckWin();
            }
            if (act != Act.None) Handle(act);
            if (phase == Phase.Idle && Time.time >= busyUntil)
            {
                if (queued != Act.None && !won)
                {
                    var q = queued;
                    queued = Act.None;
                    Handle(q);
                }
            }
            if (phase == Phase.Idle)
            {
                // settle the camera on its resting values
                float yawT = yawBase + (st.flat ? 0f : yawOff);
                float k = 1f - Mathf.Exp(-Time.deltaTime * 10f);
                camYaw = Mathf.Lerp(camYaw, yawT, k);
                camPitch = Mathf.Lerp(camPitch, st.flat ? 0f : Pitch3, k);
                camSize = Mathf.Lerp(camSize, st.flat ? Size2(st.side) : Size3(), k);
            }
            var shiftT = fitCentre[st.side + (st.flat ? 4 : 0)];
            fitShift = Vector2.Lerp(fitShift, shiftT, 1f - Mathf.Exp(-Time.deltaTime * 8f));
            view.Tick(st, won);
            PlaceCamera();
            UpdateBackground();
        }

        bool Busy => phase != Phase.Idle || Time.time < busyUntil;

        FoldState foldCheckedFor;
        bool foldReady = true;

        /// <summary>Whether fold (or unfold) would work right now. Checked once per state, used to dim the button.</summary>
        bool FoldReady()
        {
            if (st == null) return true;
            if (!ReferenceEquals(st, foldCheckedFor))
            {
                foldCheckedFor = st;
                foldReady = st.flat ? FoldRules.Unfold(L, st, out _) != null : FoldRules.Fold(L, st, st.side, out _) != null;
            }
            return foldReady;
        }

        void Handle(Act a)
        {
            switch (a)
            {
                case Act.Menu: ShowMenu(); return;
                case Act.Restart: Restart(); return;
                case Act.Undo: Undo(); return;
            }
            if (won)
            {
                if (a == Act.Confirm || a == Act.Fold) StartLevel(index + 1 < levels.Count ? index + 1 : index);
                return;
            }
            if (a == Act.Confirm) return;
            if (Busy) { queued = a; return; }

            if (!st.flat)
            {
                switch (a)
                {
                    case Act.Up: Move3(FoldRules.F[st.side]); break;
                    case Act.Down: Move3(-FoldRules.F[st.side]); break;
                    case Act.Right: Move3(FoldRules.R[st.side]); break;
                    case Act.Left: Move3(-FoldRules.R[st.side]); break;
                    case Act.Fold: BeginFold(); break;
                    case Act.TurnLeft: Turn(-1); break;
                    case Act.TurnRight: Turn(1); break;
                }
            }
            else
            {
                switch (a)
                {
                    case Act.Left: Move2(-1); break;
                    case Act.Right: Move2(1); break;
                    case Act.Up:
                    case Act.Down: Toast("FLAT: ONLY LEFT AND RIGHT"); Bump(0.5f); break;
                    case Act.Fold: BeginUnfold(); break;
                    case Act.TurnLeft:
                    case Act.TurnRight: Toast("UNFOLD FIRST TO TURN"); Bump(0.5f); break;
                }
            }
        }

        void Push()
        {
            undo.Add(st.Clone());
            if (undo.Count > 400) undo.RemoveAt(0);
        }

        void Move3(Vector3Int d)
        {
            var next = FoldRules.Move3(L, st, d, out bool pushed);
            if (next == null) { Bump(0.5f); return; }
            Push();
            var old = st;
            st = next;
            moves++;
            float dur = view.Animate(old, st, StepTime);
            busyUntil = Time.time + dur;
            bool fell = false;
            for (int i = 0; i < st.bodies3.Length; i++) if (st.bodies3[i].y < old.bodies3[i].y) fell = true;
            sfx.Play(pushed ? "push" : "roll", 0.7f, Random.Range(0.94f, 1.06f));
            if (fell) Invoke(nameof(LandSound), dur * 0.85f);
            checkWinAfterMove = true;
        }

        void LandSound() { sfx.Play("land", 0.8f); }

        // ------------------------------------------------------------------ juice: shake, rings, confetti
        struct Ring { public Vector3 world; public float t0; public Color col; }
        struct Bit { public Vector2 p, v; public float rot, spin, size; public int kind; public Color col; }
        readonly List<Ring> rings = new List<Ring>();
        readonly List<Bit> bits = new List<Bit>();
        float shakeAt = -10f;
        Vector2 swipeStart;
        bool swipeLive, swipeMoved;
        // a quick second tap off the buttons folds or unfolds
        float tapAt = -10f;
        Vector2 tapPos;
        // the on-screen pad (arrows and turn buttons) can be hidden; swipes, double taps and the compass do their jobs
        bool padOn = true;
        static readonly string[] SideIds = { "side0", "side1", "side2", "side3" };

        void Bump(float vol) { sfx.Play("blocked", vol); shakeAt = Time.time; }

        void TogglePad()
        {
            padOn = !padOn;
            PlayerPrefs.SetInt("FoldShapes.pad", padOn ? 1 : 0);
            PlayerPrefs.Save();
            if (screen == View.Play && !won)
                Toast(padOn ? "ARROWS ON" : "ARROWS OFF: SWIPE TO MOVE");
        }

        /// <summary>A tap on a compass square turns the view to that side, the short way round.</summary>
        Act TurnTo(int side)
        {
            if (st == null || won) return Act.None;
            int d = (side - st.side + 4) % 4;
            if (d == 0) return Act.None;
            if (d == 2) queued = Act.TurnRight;
            return d == 3 ? Act.TurnLeft : Act.TurnRight;
        }

        void AddRing(Vector3 world, Color col) { rings.Add(new Ring { world = world, t0 = Time.time, col = col }); }

        Vector2 GuiPoint(Vector3 world)
        {
            var sp = cam.WorldToScreenPoint(world);
            return new Vector2(sp.x - safe.x, Screen.height - sp.y - safe.y);
        }

        void Confetti(Vector3 world)
        {
            var p = GuiPoint(world);
            Color[] cols = { FoldArt.Cobalt, FoldArt.Tomato, FoldArt.Sunflower, FoldArt.Mint, FoldArt.Pink };
            bits.Clear();
            for (int i = 0; i < 40; i++)
            {
                // GUI y points down, so these angles throw the shapes upward
                float a = Random.Range(-160f, -20f) * Mathf.Deg2Rad;
                float speed = Random.Range(450f, 950f) * ui;
                bits.Add(new Bit
                {
                    p = p,
                    v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * speed,
                    rot = Random.Range(0f, 360f),
                    spin = Random.Range(-420f, 420f),
                    size = Random.Range(14f, 26f) * ui,
                    kind = i % 3,
                    col = cols[i % cols.Length]
                });
            }
        }

        void StepBits()
        {
            float dt = Time.deltaTime;
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.v.y += 1900f * ui * dt;
                b.v.x *= 1f - dt * 0.6f;
                b.p += b.v * dt;
                b.rot += b.spin * dt;
                if (b.p.y > safe.height + 60f) bits.RemoveAt(i); else bits[i] = b;
            }
            rings.RemoveAll(r => Time.time - r.t0 > 0.32f);
        }

        void DrawRings()
        {
            foreach (var r in rings)
            {
                float x = Mathf.Clamp01((Time.time - r.t0) / 0.32f);
                if (x > 0.75f) continue; // a hard cut, no fade
                float e = 1f - Mathf.Pow(1f - x, 3f);
                float size = Mathf.Lerp(40f, 170f, e) * ui;
                var c = GuiPoint(r.world);
                var col = r.col;
                Tex(new Rect(c.x - size / 2f, c.y - size / 2f, size, size), ringTex, col);
            }
        }

        void DrawBits()
        {
            var keep = GUI.matrix;
            foreach (var b in bits)
            {
                var tex = b.kind == 0 ? circleTex : b.kind == 1 ? triTex : Texture2D.whiteTexture;
                float s = b.size, o = 4f * ui;
                // the shadow turns around its own centre, so it always falls down and to the right
                var sp = b.p + new Vector2(o, o);
                GUI.matrix = keep;
                GUIUtility.RotateAroundPivot(b.rot, sp + safe.position);
                Tex(new Rect(sp.x - s / 2f, sp.y - s / 2f, s, s), tex, FoldArt.Ink);
                GUI.matrix = keep;
                GUIUtility.RotateAroundPivot(b.rot, b.p + safe.position);
                Tex(new Rect(b.p.x - s / 2f, b.p.y - s / 2f, s, s), tex, b.col);
            }
            GUI.matrix = keep;
        }

        void Move2(int dx)
        {
            var next = FoldRules.Move2(L, st, dx, out var why);
            if (next == null)
            {
                Bump(0.5f);
                if (why == Blocked.Fall) Toast(FoldRules.Message(why));
                return;
            }
            Push();
            var old = st;
            st = next;
            moves++;
            float dur = view.Animate(old, st, StepTime);
            busyUntil = Time.time + dur;
            bool climbed = false, fell = false;
            for (int i = 0; i < st.bodies2.Length; i++)
            {
                if (st.bodies2[i].y > old.bodies2[i].y) climbed = true;
                if (st.bodies2[i].y < old.bodies2[i].y) fell = true;
            }
            sfx.Play(climbed ? "climb" : "roll2", 0.7f, Random.Range(0.94f, 1.06f));
            if (fell) Invoke(nameof(LandSound), dur * 0.85f);
        }

        void Turn(int dir)
        {
            int s = (st.side + (dir > 0 ? 1 : 3)) % 4;
            fromYaw = camYaw;
            yawBase += dir > 0 ? -90f : 90f;
            toYaw = yawBase + yawOff;
            st = st.Clone();
            st.side = s;
            view.squashSide = s;
            phase = Phase.Turning;
            phaseStart = Time.time;
            phaseDur = 0.32f;
            fromSize = camSize;
            toSize = Size3();
            sfx.Play("turn", 0.6f);
            if (L.window[s] != Cell.Empty)
                Toast(L.window[s] == Cell.Blue ? "BLUE WINDOW ON THIS SIDE" : "RED WINDOW ON THIS SIDE");
            else if (!L.sides.Contains(s))
                Toast("NO FOLDING FROM THIS SIDE");
            else Toast("");
        }

        string AllowedSides()
        {
            var names = new List<string>();
            foreach (int s in L.sides) names.Add(SideNames[s]);
            return string.Join(" OR ", names.ToArray());
        }

        void BeginFold()
        {
            var next = FoldRules.Fold(L, st, st.side, out var why);
            if (next == null)
            {
                Bump(0.6f);
                Toast(why == Blocked.SideLocked ? "FOLD FROM THE " + AllowedSides() + " SIDE" : FoldRules.Message(why));
                return;
            }
            Push();
            pending = next;
            view.squashSide = st.side;
            phase = Phase.Folding;
            phaseStart = Time.time;
            phaseDur = 0.5f;
            lookSwitched = false;
            fromYaw = camYaw; toYaw = yawBase;
            fromPitch = camPitch; toPitch = 0f;
            fromSize = camSize; toSize = Size2(st.side);
            fromDepth = view.depthScale; toDepth = FlatDepth;
            moves++;
            sfx.Play("fold", 0.9f);
            Toast("");
        }

        void BeginUnfold()
        {
            var next = FoldRules.Unfold(L, st, out var why);
            if (next == null)
            {
                Bump(0.6f);
                Toast(FoldRules.Message(why));
                return;
            }
            Push();
            pending = next;
            // move each shape to its landing depth while the world is still flat, so nothing jumps
            view.PlaceBodiesAtDepth(next);
            phase = Phase.Unfolding;
            phaseStart = Time.time;
            phaseDur = 0.5f;
            lookSwitched = false;
            fromYaw = camYaw; toYaw = yawBase + yawOff;
            fromPitch = camPitch; toPitch = Pitch3;
            fromSize = camSize; toSize = Size3();
            fromDepth = view.depthScale; toDepth = 1f;
            moves++;
            sfx.Play("unfold", 0.9f);
            Toast("");
        }

        void StepPhase()
        {
            if (phase == Phase.Idle) return;
            float x = Mathf.Clamp01((Time.time - phaseStart) / phaseDur);
            float e = EaseInOut(x);
            camYaw = Mathf.Lerp(fromYaw, toYaw, e);
            camSize = Mathf.Lerp(fromSize, toSize, e);
            if (phase == Phase.Folding || phase == Phase.Unfolding)
            {
                camPitch = Mathf.Lerp(fromPitch, toPitch, e);
                // depth snaps: a fold speeds up and slams flat (the thump bounces it), an unfold springs out a little past full and settles
                float de;
                // a fold first breathes out a few percent (anticipation), then speeds up and slams flat
                if (phase == Phase.Folding) de = x * x * x - 0.12f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, x * 1.6f)) * (1f - x);
                else { float q = x - 1f; de = 1f + 2f * q * q * q + 1f * q * q; }
                view.depthScale = Mathf.LerpUnclamped(fromDepth, toDepth, de);
            }
            if (phase == Phase.Folding && !lookSwitched && x > 0.55f)
            {
                lookSwitched = true;
                view.SetFlatLook(true, pending.side);
            }
            if (phase == Phase.Unfolding && !lookSwitched && x > 0.3f)
            {
                lookSwitched = true;
                view.SetFlatLook(false, pending.side);
            }
            if (x < 1f) return;

            var was = phase;
            phase = Phase.Idle;
            if (was == Phase.Folding)
            {
                // show the shapes dropping onto what they now stand on
                var pre = pending.Clone();
                for (int i = 0; i < pre.bodies2.Length; i++) pre.bodies2[i] = L.Proj(pre.bodies3[i], pre.side);
                st = pending;
                float dur = view.Animate(pre, st, StepTime);
                busyUntil = Time.time + dur;
                bool fell = false;
                for (int i = 0; i < st.bodies2.Length; i++) if (st.bodies2[i] != pre.bodies2[i]) fell = true;
                if (fell) Invoke(nameof(LandSound), dur * 0.85f);
                else view.Thump();
                view.Punch();
                for (int i = 0; i < st.bodies2.Length; i++) AddRing(view.BodyPos(i), FoldArt.Ink);
            }
            else if (was == Phase.Unfolding)
            {
                st = pending;
                view.Snap(st);
                view.Thump();
                view.Punch();
                for (int i = 0; i < st.bodies3.Length; i++) AddRing(view.BodyPos(i), FoldArt.Cobalt);
                sfx.Play("land", 0.6f);
                checkWinAfterMove = true;
            }
            pending = null;
        }

        void ApplyInstant()
        {
            phase = Phase.Idle;
            pending = null;
            busyUntil = 0f;
            CancelInvoke();
            view.squashSide = st.side;
            view.depthScale = st.flat ? FlatDepth : 1f;
            view.SetFlatLook(st.flat, st.side);
            view.Snap(st);
            checkWinAfterMove = !st.flat;
            float target = -90f * st.side;
            yawBase = target + 360f * Mathf.Round((yawBase - target) / 360f);
        }

        void Undo()
        {
            if (undo.Count == 0) { Bump(0.4f); return; }
            int side = st.side;
            st = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            if (!st.flat) { st = st.Clone(); st.side = side; }
            won = false;
            moves = Mathf.Max(0, moves - 1);
            queued = Act.None;
            ApplyInstant();
            sfx.Play("undo", 0.7f);
            Toast("");
        }

        void Restart()
        {
            if (L == null) return;
            Push();
            int side = st.side;
            st = FoldRules.Start(L);
            st.side = side;
            won = false;
            moves = 0;
            queued = Act.None;
            ApplyInstant();
            sfx.Play("undo", 0.7f, 0.8f);
            Toast("");
        }

        void CheckWin()
        {
            if (won || st.flat) return;
            if (!FoldRules.Won(L, st)) return;
            won = true;
            wonAt = Time.time;
            PlayerPrefs.SetInt("FoldShapes.solved." + index, 1);
            if (solvedCache != null && index < solvedCache.Length) solvedCache[index] = true;
            PlayerPrefs.Save();
            sfx.Play("win", 1f);
            Confetti(view.GoalPos(0));
            AddRing(view.GoalPos(0), FoldArt.Mint);
        }

        // ------------------------------------------------------------------ layout (shared by hit tests and drawing)
        Btn Add(string id, Rect r, Act act, bool on = true, int level = -1)
        {
            Btn b;
            if (btnUsed < btnPool.Count) b = btnPool[btnUsed];
            else { b = new Btn(); btnPool.Add(b); }
            btnUsed++;
            b.id = id; b.r = r; b.act = act; b.on = on; b.level = level;
            buttons.Add(b);
            return b;
        }

        void Layout()
        {
            buttons.Clear();
            btnUsed = 0;
            float W = safe.width, H = safe.height, u = ui;
            if (screen == View.Menu)
            {
                float x0 = 60 * u, y = 244 * u, tile = 64 * u, gap = 12 * u;
                bool tall = H > W;
                string chap = null;
                float x = x0;
                if (tall) y = 380 * u;
                for (int i = 0; i < levels.Count; i++)
                {
                    if (levels[i].chapter != chap)
                    {
                        // portrait: the chapter name sits on its own line above its numbers, which wrap
                        if (chap != null) y += tile + 20 * u + (tall ? 52 * u : 0f);
                        chap = levels[i].chapter;
                        x = tall ? x0 : x0 + 230 * u;
                    }
                    else if (tall && x + tile > W - 40 * u)
                    {
                        x = x0;
                        y += tile + gap;
                    }
                    Add("lvl", new Rect(x, y, tile, tile), Act.None, true, i);
                    x += tile + gap;
                }
                if (tall) Add("play", new Rect(x0, 250 * u, 300 * u, 84 * u), Act.Confirm);
                else Add("play", new Rect(W - 330 * u, 90 * u, 260 * u, 96 * u), Act.Confirm);
                return;
            }

            // top right: menu, reset, undo, and the switch for the on-screen pad
            float bw = 112 * u, bh = 52 * u, m = 24 * u, bgap = 12 * u;
            Add("menu", new Rect(W - m - bw, m, bw, bh), Act.Menu);
            Add("reset", new Rect(W - m - 2 * bw - bgap, m, bw, bh), Act.Restart);
            Add("undo", new Rect(W - m - 3 * bw - 2 * bgap, m, bw, bh), Act.Undo, undo.Count > 0);
            Add("pad", new Rect(W - m - 3 * bw - 3 * bgap - 96 * u, m, 96 * u, bh), Act.Pad);

            // small, quiet pad: arrows bottom left, fold and turn bottom right; the puzzle gets what they leave
            float k = 62 * u, cx = 28 * u + k * 1.5f, cy = H - 28 * u - k * 1.5f;
            float fr = 128 * u, tw = 92 * u, th = 50 * u;
            var fold = new Rect(W - 28 * u - fr, H - 28 * u - fr, fr, fr);
            if (H > W)
            {
                // portrait: texts on top, buttons along the bottom, the puzzle in the band between
                float top = 300 * u;
                if (L != null && L.lockInfo != null) top = Mathf.Max(top, (L.window[st != null ? st.side : 0] != Cell.Empty ? 300 : 240) * u + (L.lockInfo.h * 34 + 116) * u + 16 * u);
                frameL = 20 * u; frameR = W - 20 * u;
                frameT = top; frameB = (padOn ? Mathf.Min(cy - k * 1.5f, fold.y) : fold.y) - 18 * u;
            }
            else
            {
                // landscape: name and hint on the left, view panel top right, the puzzle in the middle
                frameL = Mathf.Max(padOn ? cx + k * 1.5f + 16 * u : 0f, 280 * u);
                frameR = Mathf.Min(W - 300 * u, fold.x - 16 * u - tw - 12 * u);
                frameT = 92 * u; frameB = H - (FoldInput.TouchDevice ? 26 : 44) * u;
            }

            if (won)
            {
                float pw = 520 * u, ph = 300 * u;
                var panel = new Rect((W - pw) * 0.5f, (H - ph) * 0.5f, pw, ph);
                Add("next", new Rect(panel.x + 40 * u, panel.yMax - 100 * u, 250 * u, 70 * u), Act.Confirm);
                Add("wmenu", new Rect(panel.xMax - 190 * u, panel.yMax - 100 * u, 150 * u, 70 * u), Act.Menu);
                return;
            }

            // the compass squares turn the view to their side
            bool flat = st != null && st.flat;
            if (st != null)
            {
                var cr = CompassRect();
                float c = cr.width / 3f;
                for (int s = 0; s < 4; s++)
                {
                    if (s == st.side) continue;
                    float gx = s == 1 ? 2 : s == 3 ? 0 : 1, gy = s == 0 ? 2 : s == 2 ? 0 : 1;
                    Add(SideIds[s], new Rect(cr.x + gx * c, cr.y + gy * c, c, c), Act.None, !flat);
                }
            }

            // fold and the two turn buttons always stay; the pad switch hides only the arrows, which swipes replace
            Add("fold", fold, Act.Fold);
            Add("turnl", new Rect(fold.x - 14 * u - tw, fold.y + fr - th * 2 - 10 * u, tw, th), Act.TurnLeft, !flat);
            Add("turnr", new Rect(fold.x - 14 * u - tw, fold.y + fr - th, tw, th), Act.TurnRight, !flat);
            if (!padOn) return;
            Add("up", new Rect(cx - k * 0.5f, cy - k * 1.5f, k, k), Act.Up, !flat);
            Add("down", new Rect(cx - k * 0.5f, cy + k * 0.5f, k, k), Act.Down, !flat);
            Add("left", new Rect(cx - k * 1.5f, cy - k * 0.5f, k, k), Act.Left);
            Add("right", new Rect(cx + k * 0.5f, cy - k * 0.5f, k, k), Act.Right);
        }

        /// <summary>Where the compass sits, in the view panel at the top right.</summary>
        Rect CompassRect()
        {
            float u = ui;
            float px = safe.width - 28 * u - 264 * u, py = 100 * u;
            return new Rect(px + 130 * u, py - 6 * u, 130 * u, 130 * u);
        }

        Btn Find(string id)
        {
            foreach (var b in buttons) if (b.id == id) return b;
            return null;
        }

        Btn LevelButton(int level)
        {
            foreach (var b in buttons) if (b.level == level && b.id == "lvl") return b;
            return null;
        }

        // ------------------------------------------------------------------ drawing
        void EnsureStyle()
        {
            if (style != null) return;
            style = new GUIStyle();
            if (font != null) style.font = font;
            style.normal.textColor = FoldArt.Ink;
            style.wordWrap = true;
            style.richText = false;
            style.clipping = TextClipping.Overflow;
        }

        void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            c.a *= guiAlpha;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        void Tex(Rect r, Texture t, Color c)
        {
            var old = GUI.color;
            c.a *= guiAlpha;
            GUI.color = c;
            GUI.DrawTexture(r, t);
            GUI.color = old;
        }

        /// <summary>A Shapes-style card: ink outline, flat fill and a hard offset shadow.</summary>
        void Card(Rect r, Color fill, float shadow = 6f, float line = 4f)
        {
            float s = shadow * ui, l = Mathf.Max(2f, line * ui);
            if (s > 0f) Fill(new Rect(r.x + s, r.y + s, r.width, r.height), FoldArt.Ink);
            Fill(r, FoldArt.Ink);
            Fill(new Rect(r.x + l, r.y + l, r.width - 2 * l, r.height - 2 * l), fill);
        }

        void Disc(Rect r, Color fill, float shadow = 6f, float line = 4f)
        {
            float s = shadow * ui, l = Mathf.Max(2f, line * ui);
            if (s > 0f) Tex(new Rect(r.x + s, r.y + s, r.width, r.height), circleTex, FoldArt.Ink);
            Tex(r, circleTex, FoldArt.Ink);
            Tex(new Rect(r.x + l, r.y + l, r.width - 2 * l, r.height - 2 * l), circleTex, fill);
        }

        void Text(Rect r, string s, float size, Color c, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = true)
        {
            style.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * ui));
            c.a *= guiAlpha;
            style.normal.textColor = c;
            style.alignment = anchor;
            style.wordWrap = wrap;
            GUI.Label(r, s, style);
        }

        /// <summary>Bold title text squeezed sideways, since a condensed face is not bundled.</summary>
        void Title(Rect r, string s, float size, Color c, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            var m = GUI.matrix;
            const float squeeze = 0.84f;
            var pivot = anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter ? r.center : new Vector2(r.x, r.center.y);
            GUIUtility.ScaleAroundPivot(new Vector2(squeeze, 1f), pivot + safe.position);
            var wide = anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter
                ? new Rect(r.center.x - r.width / squeeze * 0.5f, r.y, r.width / squeeze, r.height)
                : new Rect(r.x, r.y, r.width / squeeze, r.height);
            Text(wide, s, size, c, anchor, false);
            GUI.matrix = m;
        }

        void Triangle(Rect r, float angle, Color c)
        {
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, r.center + safe.position);
            Tex(r, triTex, c);
            GUI.matrix = m;
        }

        bool Pressed(Btn b) { return b != null && b.id == pressedId && Time.time - pressedAt < 0.14f; }

        /// <summary>Draws a button card. Pressed buttons sink into their shadow.</summary>
        Rect ButtonCard(Btn b, Color fill, bool round = false)
        {
            var r = b.r;
            bool down = Pressed(b);
            if (down) r.position += new Vector2(5f * ui, 5f * ui);
            var f = b.on ? fill : FoldArt.Tint(fill, 0.6f);
            if (round) Disc(r, f, down ? 1f : 6f);
            else Card(r, f, down ? 1f : 6f);
            return r;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            EnsureStyle();
            // everything is drawn inside the safe area, clear of notches, rounded corners and system bars
            var keep = GUI.matrix;
            GUI.matrix = Matrix4x4.Translate(new Vector3(safe.x, safe.y, 0f)) * keep;
            if (screen == View.Menu) DrawMenu();
            else if (L != null)
            {
                DrawRings();
                DrawHud();
                DrawBits();
            }
            GUI.matrix = keep;
        }

        /// <summary>Rebuilds the HUD strings only when the level or the move count changes.</summary>
        void RefreshTexts(float leftW)
        {
            if (textLevel != index)
            {
                textLevel = index;
                chipText = L.chapter + "  " + (index + 1) + "/" + levels.Count;
                nameText = L.name.ToUpperInvariant();
                hintText = L.hint.ToUpperInvariant();
                lockText = L.lockInfo != null ? "MAKE THIS FROM THE " + SideNames[L.lockInfo.side] : "";
                titleFor = -1f;
            }
            if (textMoves != moves) { textMoves = moves; movesText = "MOVES " + moves; }
            if (titleFor != leftW)
            {
                // the name shrinks until it fits the space it has; measured once per level and screen size
                titleFor = leftW;
                titleSize = 60f;
                style.fontSize = Mathf.Max(8, Mathf.RoundToInt(60f * ui));
                style.wordWrap = false;
                float w = style.CalcSize(new GUIContent(nameText)).x * 0.84f;
                if (w > leftW) titleSize = Mathf.Max(30f, 60f * leftW / w);
            }
        }

        static Color ChapterColor(string chapter)
        {
            switch (chapter)
            {
                case "FOLD": return FoldArt.Tomato;
                case "SIDES": return FoldArt.Cobalt;
                case "COLOURS": return FoldArt.Pink;
                case "CUBES": return FoldArt.Sunflower;
                case "TWINS": return FoldArt.Mint;
                default: return FoldArt.Sunflower;
            }
        }

        void DrawMenu()
        {
            float u = ui;
            float t = Time.time;
            // title with colour bars
            float bar = Mathf.Clamp01(t * 1.5f);
            Fill(new Rect(60 * u, 70 * u, 420 * u * bar, 18 * u), FoldArt.Tomato);
            Fill(new Rect(60 * u, 94 * u, 300 * u * bar, 18 * u), FoldArt.Cobalt);
            Title(new Rect(56 * u, 104 * u, 900 * u, 120 * u), "FOLD SHAPES", 104, FoldArt.Ink);
            Text(new Rect(62 * u, 196 * u, 900 * u, 40 * u), "PUZZLES IN TWO AND THREE DIMENSIONS", 22, FoldArt.Tint(FoldArt.Ink, 0.35f), TextAnchor.UpperLeft, false);

            var play = Find("play");
            if (play != null)
            {
                var r = ButtonCard(play, FoldArt.Sunflower);
                Text(r, "PLAY", 46, FoldArt.Ink, TextAnchor.MiddleCenter, false);
            }

            string chap = null;
            int firstOpen = FirstUnsolved();
            for (int i = 0; i < levels.Count; i++)
            {
                var b = LevelButton(i);
                if (b == null) continue;
                var lv = levels[i];
                var col = ChapterColor(lv.chapter);
                if (lv.chapter != chap)
                {
                    chap = lv.chapter;
                    var chip = safe.height > safe.width
                        ? new Rect(60 * u, b.r.y - 50 * u, 200 * u, 38 * u)
                        : new Rect(60 * u, b.r.y + 14 * u, 200 * u, b.r.height - 28 * u);
                    Card(chip, col, 5f);
                    Text(chip, chap, 22, col == FoldArt.Cobalt ? FoldArt.White : FoldArt.Ink, TextAnchor.MiddleCenter, false);
                }
                bool solved = Solved(i);
                bool next = i == firstOpen && !solved;
                var fill = solved ? FoldArt.Mint : next ? FoldArt.White : FoldArt.Tint(col, 0.7f);
                var r = ButtonCard(b, fill);
                if (next)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(t * 5f);
                    Fill(new Rect(r.x + 4 * u, r.yMax - 14 * u, (r.width - 8 * u) * pulse, 10 * u), col);
                }
                Text(r, Numbers[Mathf.Min(i + 1, Numbers.Length - 1)], 34, solved ? FoldArt.White : FoldArt.Ink, TextAnchor.MiddleCenter, false);
            }
            var hintR = new Rect(60 * u, safe.height - 64 * u, safe.width - 120 * u, 40 * u);
            Text(hintR, FoldInput.TouchDevice ? "TAP A NUMBER TO PLAY" : "CLICK A NUMBER, OR PRESS ENTER TO CONTINUE", 20, FoldArt.Tint(FoldArt.Ink, 0.4f), TextAnchor.MiddleLeft, false);
        }

        void DrawHud()
        {
            float u = ui, W = safe.width, H = safe.height;
            var col = ChapterColor(L.chapter);
            // in landscape the name and hint keep to the column left of the puzzle; in portrait they have the full width
            bool portrait = H > W;
            float leftW = portrait ? W - 28 * u - 300 * u : Mathf.Max(220 * u, frameL - 40 * u);
            RefreshTexts(leftW);

            // title block, top left
            var chip = new Rect(28 * u, 24 * u, 190 * u, 40 * u);
            Card(chip, FoldArt.Ink, 4f, 3f);
            Fill(new Rect(chip.x + 3 * u, chip.y + 3 * u, 10 * u, chip.height - 6 * u), col);
            Text(new Rect(chip.x + 10 * u, chip.y, chip.width - 10 * u, chip.height), chipText, 20, FoldArt.White, TextAnchor.MiddleCenter, false);
            // the name is wiped in by a bar in the chapter colour: the bar grows, then slides off to the right
            float la = Time.time - levelAt;
            float barW = Mathf.Min(leftW, L.name.Length * 31f * titleSize / 60f * u + 24f * u);
            if (la >= 0.22f) Title(new Rect(28 * u, 70 * u, leftW, 70 * u), nameText, titleSize, FoldArt.Ink);
            if (la < 0.5f)
            {
                float grow = Mathf.Clamp01(la / 0.22f), go = Mathf.Clamp01((la - 0.22f) / 0.28f);
                grow = 1f - (1f - grow) * (1f - grow);
                go = go * go;
                float x0 = 28 * u + barW * go, x1 = 28 * u + barW * grow;
                if (x1 > x0) Fill(new Rect(x0, 78 * u, x1 - x0, 56 * u), col);
            }
            Text(new Rect(30 * u, 150 * u, portrait ? Mathf.Min(leftW, 560 * u) : leftW - 6 * u, (portrait ? 140 : 230) * u), hintText, portrait ? 21 : 19, FoldArt.Tint(FoldArt.Ink, 0.25f));

            // top right buttons
            DrawTextButton("undo", "UNDO", FoldArt.White);
            DrawTextButton("reset", "RESET", FoldArt.White);
            DrawTextButton("menu", "MENU", FoldArt.White);
            var pb = Find("pad");
            if (pb != null)
            {
                var r = QuietCard(pb);
                // a little switch: the knob sits right and inked when the pad is on
                var track = new Rect(r.x + 12 * u, r.center.y - 10 * u, 34 * u, 20 * u);
                Fill(track, FoldArt.Tint(FoldArt.Ink, padOn ? 0f : 0.7f));
                Fill(new Rect(padOn ? track.xMax - 18 * u : track.x + 2 * u, track.y + 2 * u, 16 * u, 16 * u), padOn ? FoldArt.Sunflower : FoldArt.White);
                Text(new Rect(track.xMax + 4 * u, r.y, r.xMax - track.xMax - 8 * u, r.height), "PAD", 18, FoldArt.Ink, TextAnchor.MiddleCenter, false);
            }

            // view panel: mode, compass, window
            float px = W - 28 * u - 264 * u, py = 100 * u;
            var modeR = new Rect(px, py, 110 * u, 48 * u);
            Card(modeR, st.flat ? FoldArt.Ink : FoldArt.White, 4f, 3f);
            Text(modeR, st.flat ? "FLAT" : "3D", 26, st.flat ? FoldArt.White : FoldArt.Ink, TextAnchor.MiddleCenter, false);
            Text(new Rect(px, py + 54 * u, 130 * u, 30 * u), movesText, 18, FoldArt.Tint(FoldArt.Ink, 0.3f), TextAnchor.UpperLeft, false);
            DrawCompass(CompassRect());
            if (L.window[st.side] != Cell.Empty)
            {
                bool blue = L.window[st.side] == Cell.Blue;
                var wr = new Rect(px, py + 140 * u, 264 * u, 44 * u);
                Card(wr, FoldArt.White, 4f, 3f);
                Fill(new Rect(wr.x + 3 * u, wr.y + 3 * u, 14 * u, wr.height - 6 * u), blue ? FoldArt.Cobalt : FoldArt.Tomato);
                Text(new Rect(wr.x + 14 * u, wr.y, wr.width - 14 * u, wr.height), blue ? "BLUE SHOWS FLAT HERE" : "RED SHOWS FLAT HERE", 19, FoldArt.Ink, TextAnchor.MiddleCenter, false);
            }
            if (L.lockInfo != null) DrawLock(new Rect(px, py + (L.window[st.side] != Cell.Empty ? 200 : 140) * u, 264 * u, 0));

            // toast
            float age = Time.time - toastAt;
            if (!string.IsNullOrEmpty(toast) && age < 2.2f)
            {
                float a = Mathf.Clamp01((2.2f - age) / 0.3f);
                float slide = Mathf.Clamp01(age / 0.18f);
                float tw = portrait ? W - 40 * u : Mathf.Min(W * 0.6f, 760 * u);
                float ty = portrait ? frameB - 74 * u : H - 150 * u;
                var tr = new Rect((W - tw) * 0.5f, ty - (1f - slide) * 20f * u, tw, 64 * u);
                guiAlpha = a;
                Card(tr, FoldArt.Ink, 5f);
                Text(new Rect(tr.x + 16 * u, tr.y, tr.width - 32 * u, tr.height), toast, 22, FoldArt.White, TextAnchor.MiddleCenter, false);
                guiAlpha = 1f;
            }

            if (won) { DrawWin(); return; }

            // d-pad
            DrawArrow("up", 0f);
            DrawArrow("right", 90f);
            DrawArrow("down", 180f);
            DrawArrow("left", 270f);

            // fold button
            var fb = Find("fold");
            if (fb != null)
            {
                // still pressable when it would fail, so the press can say why
                bool ready = FoldReady() && !Busy;
                var face = st.flat ? FoldArt.White : FoldArt.Ink;
                var ink = st.flat ? FoldArt.Ink : FoldArt.White;
                if (!FoldReady()) { face = FoldArt.Paper; ink = FoldArt.Tint(FoldArt.Ink, 0.55f); }
                var r = ButtonCard(fb, face, true);
                if (face == FoldArt.Ink)
                {
                    float rim = r.width * 0.07f;
                    Tex(new Rect(r.x + rim, r.y + rim, r.width - 2 * rim, r.height - 2 * rim), ringTex, FoldArt.Paper);
                }
                Title(r, st.flat ? "UNFOLD" : "FOLD", st.flat ? 28 : 36, ink, TextAnchor.MiddleCenter);
                if (ready && !st.flat)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
                    float k = r.width * (0.06f + 0.03f * pulse);
                    Tex(new Rect(r.x - k, r.y - k, r.width + 2 * k, r.height + 2 * k), ringTex, FoldArt.Ink);
                }
            }
            DrawTurn("turnl", -1);
            DrawTurn("turnr", 1);

            if (!FoldInput.TouchDevice && !portrait)
            {
                Text(new Rect(0, H - 34 * u, W, 30 * u), "ARROWS MOVE   F FOLD   Q E TURN   Z UNDO   R RESET   P PAD   OR SWIPE", 16, FoldArt.Tint(FoldArt.Ink, 0.45f), TextAnchor.MiddleCenter, false);
            }
        }

        void DrawTextButton(string id, string label, Color fill, int arrow = 0)
        {
            var b = Find(id);
            if (b == null) return;
            var r = ButtonCard(b, fill);
            var tc = b.on ? FoldArt.Ink : FoldArt.Tint(FoldArt.Ink, 0.55f);
            if (arrow == 0)
            {
                Text(r, label, 22, tc, TextAnchor.MiddleCenter, false);
                return;
            }
            float s = r.height * 0.36f;
            var tri = arrow < 0 ? new Rect(r.x + 12 * ui, r.center.y - s * 0.5f, s, s) : new Rect(r.xMax - 12 * ui - s, r.center.y - s * 0.5f, s, s);
            Triangle(tri, arrow < 0 ? 270f : 90f, tc);
            var tr = arrow < 0 ? new Rect(tri.xMax, r.y, r.xMax - tri.xMax, r.height) : new Rect(r.x, r.y, tri.x - r.x, r.height);
            Text(tr, label, 20, tc, TextAnchor.MiddleCenter, false);
        }

        void DrawArrow(string id, float angle)
        {
            var b = Find(id);
            if (b == null) return;
            var r = QuietCard(b);
            float s = r.width * 0.36f;
            var c = FoldArt.Ink;
            c.a = b.on ? 0.7f : 0.25f;
            Triangle(new Rect(r.center.x - s * 0.5f, r.center.y - s * 0.5f, s, s), angle, c);
        }

        void DrawTurn(string id, int arrow)
        {
            var b = Find(id);
            if (b == null) return;
            var r = QuietCard(b);
            var tc = FoldArt.Ink;
            tc.a = b.on ? 0.75f : 0.25f;
            float s = r.height * 0.34f;
            var tri = arrow < 0 ? new Rect(r.x + 10 * ui, r.center.y - s * 0.5f, s, s) : new Rect(r.xMax - 10 * ui - s, r.center.y - s * 0.5f, s, s);
            Triangle(tri, arrow < 0 ? 270f : 90f, tc);
            var tr = arrow < 0 ? new Rect(tri.xMax, r.y, r.xMax - tri.xMax, r.height) : new Rect(r.x, r.y, tri.x - r.x, r.height);
            Text(tr, "TURN", 17, tc, TextAnchor.MiddleCenter, false);
        }

        /// <summary>A see-through button with a thin soft outline and no hard shadow, so the puzzle stays the loudest thing on screen.</summary>
        Rect QuietCard(Btn b)
        {
            var r = b.r;
            bool down = Pressed(b);
            if (down) r.position += new Vector2(2f * ui, 2f * ui);
            var face = down ? FoldArt.Sunflower : FoldArt.White;
            face.a = down ? 0.9f : 0.55f;
            Fill(r, face);
            var line = FoldArt.Ink;
            line.a = b.on ? 0.35f : 0.18f;
            float l = Mathf.Max(1.5f, 2.5f * ui);
            Fill(new Rect(r.x, r.y, r.width, l), line);
            Fill(new Rect(r.x, r.yMax - l, r.width, l), line);
            Fill(new Rect(r.x, r.y + l, l, r.height - 2 * l), line);
            Fill(new Rect(r.xMax - l, r.y + l, l, r.height - 2 * l), line);
            return r;
        }

        /// <summary>Four squares round the level: the filled one is the side the camera looks from.</summary>
        void DrawCompass(Rect r)
        {
            float u = ui;
            float c = r.width / 3f;
            var mid = new Rect(r.x + c, r.y + c, c, c);
            Card(new Rect(mid.x + 6 * u, mid.y + 6 * u, mid.width - 12 * u, mid.height - 12 * u), FoldArt.Tint(FoldArt.Ink, 0.85f), 0f, 3f);
            // side 0 front = bottom, 1 right, 2 back = top, 3 left
            for (int s = 0; s < 4; s++)
            {
                // front is the bottom cell, right the right one, back the top, left the left
                float gx = s == 1 ? 2 : s == 3 ? 0 : 1, gy = s == 0 ? 2 : s == 2 ? 0 : 1;
                var cr = new Rect(r.x + gx * c + 7 * u, r.y + gy * c + 7 * u, c - 14 * u, c - 14 * u);
                bool allowed = L.sides.Contains(s);
                bool current = s == st.side;
                Color fill = current ? FoldArt.Ink : allowed ? FoldArt.White : FoldArt.Paper;
                if (!current && Pressed(Find(SideIds[s]))) { cr.position += new Vector2(2f * u, 2f * u); fill = FoldArt.Sunflower; }
                Card(cr, fill, current ? 3f : 0f, allowed ? 3f : 2f);
                if (L.window[s] != Cell.Empty)
                    Fill(new Rect(cr.x + 3 * u, cr.yMax - 9 * u, cr.width - 6 * u, 6 * u), L.window[s] == Cell.Blue ? FoldArt.Cobalt : FoldArt.Tomato);
                if (allowed)
                    Title(cr, SideLetters[s], 22, current ? FoldArt.White : FoldArt.Ink, TextAnchor.MiddleCenter);
                if (!allowed)
                {
                    float k = cr.width * 0.12f;
                    Fill(new Rect(cr.x + k, cr.center.y - 1.5f * u, cr.width - 2 * k, 3f * u), FoldArt.Tint(FoldArt.Ink, 0.5f));
                }
            }
        }

        /// <summary>The picture a lock wants, and how much of it the flat view shows now.</summary>
        void DrawLock(Rect at)
        {
            float u = ui;
            var lk = L.lockInfo;
            bool open = FoldRules.LockOpen(L, st.boxes);
            float cell = Mathf.Min(34f * u, (at.width - 40 * u) / Mathf.Max(1, lk.w));
            float gw = cell * lk.w, gh = cell * lk.h;
            var panel = new Rect(at.x, at.y, at.width, gh + 116 * u);
            Card(panel, FoldArt.White, 5f);
            if (open) Fill(new Rect(panel.x + 4 * u, panel.y + 4 * u, panel.width - 8 * u, 36 * u), FoldArt.Mint);
            Text(new Rect(panel.x, panel.y + 8 * u, panel.width, 30 * u), open ? "PICTURE MATCHES" : lockText, 16, open ? FoldArt.White : FoldArt.Ink, TextAnchor.MiddleCenter, false);
            float gx = panel.x + (panel.width - gw) * 0.5f, gy = panel.y + 44 * u;
            for (int dy = 0; dy < lk.h; dy++)
                for (int du = 0; du < lk.w; du++)
                {
                    var c = new Vector2Int(lk.u0 + du, lk.y0 + dy);
                    var r = new Rect(gx + du * cell, gy + (lk.h - 1 - dy) * cell, cell - 3 * u, cell - 3 * u);
                    bool want = lk.target.Contains(c);
                    bool have = FoldRules.Solid2(L, lk.side, c, st.boxes);
                    // wanted cells are outlined, filled cells are solid ink, wrong ones are tomato
                    Fill(r, FoldArt.Tint(FoldArt.Ink, 0.92f));
                    if (want)
                    {
                        float l = Mathf.Max(2f, 3f * u);
                        Fill(r, FoldArt.Ink);
                        Fill(new Rect(r.x + l, r.y + l, r.width - 2 * l, r.height - 2 * l), FoldArt.White);
                    }
                    if (have)
                    {
                        float k = cell * 0.2f;
                        Fill(new Rect(r.x + k, r.y + k, r.width - 2 * k, r.height - 2 * k), want ? FoldArt.Ink : FoldArt.Tomato);
                    }
                }
            // key: wanted (outline), matched (ink), extra (tomato)
            float ky = gy + gh + 8 * u, ks = 14 * u, kx = panel.x + 16 * u;
            for (int i = 0; i < 3; i++)
            {
                var sw = new Rect(kx + i * 82 * u, ky, ks, ks);
                if (i == 0) { Fill(sw, FoldArt.Ink); Fill(new Rect(sw.x + 2 * u, sw.y + 2 * u, sw.width - 4 * u, sw.height - 4 * u), FoldArt.White); }
                else Fill(sw, i == 1 ? FoldArt.Ink : FoldArt.Tomato);
                Text(new Rect(sw.xMax + 4 * u, ky - 3 * u, 70 * u, 20 * u), KeyText[i], 12, FoldArt.Ink, TextAnchor.MiddleLeft, false);
            }
            Text(new Rect(panel.x, ky + 20 * u, panel.width, 26 * u), open ? "THE TARGETS ARE OPEN" : "TARGETS OPEN WHEN IT MATCHES", 14, FoldArt.Tint(FoldArt.Ink, 0.35f), TextAnchor.MiddleCenter, false);
        }

        void DrawWin()
        {
            float u = ui, W = safe.width, H = safe.height;
            float age = Time.time - wonAt;
            float pw = 520 * u, ph = 300 * u;
            var panel = new Rect((W - pw) * 0.5f, (H - ph) * 0.5f, pw, ph);
            // colour bar wipe, then the card snaps in
            float wipe = Mathf.Clamp01(age / 0.25f);
            Fill(new Rect(0, panel.y + 40 * u, W * wipe, 26 * u), FoldArt.Tomato);
            Fill(new Rect(W * (1f - wipe), panel.y + 74 * u, W * wipe, 26 * u), FoldArt.Cobalt);
            if (age < 0.2f) return;
            float pop = Mathf.Clamp01((age - 0.2f) / 0.25f);
            float sc = pop < 1f ? 0.85f + 0.2f * Mathf.Sin(pop * Mathf.PI * 0.75f) : 1f;
            var pr = new Rect(panel.center.x - panel.width * sc * 0.5f, panel.center.y - panel.height * sc * 0.5f, panel.width * sc, panel.height * sc);
            Card(pr, FoldArt.White, 8f, 5f);
            Fill(new Rect(pr.x + 5 * u, pr.y + 5 * u, pr.width - 10 * u, 18 * u), FoldArt.Mint);
            Title(new Rect(pr.x, pr.y + 24 * u, pr.width, 100 * u), "SOLVED", 96, FoldArt.Ink, TextAnchor.MiddleCenter);
            Text(new Rect(pr.x, pr.y + 122 * u, pr.width, 40 * u), movesText, 24, FoldArt.Ink, TextAnchor.MiddleCenter, false);
            if (pop < 1f) return;
            var nb = Find("next");
            if (nb != null)
            {
                var r = ButtonCard(nb, FoldArt.Mint);
                Text(r, index + 1 < levels.Count ? "NEXT" : "AGAIN", 32, FoldArt.White, TextAnchor.MiddleCenter, false);
            }
            var mb = Find("wmenu");
            if (mb != null)
            {
                var r = ButtonCard(mb, FoldArt.White);
                Text(r, "MENU", 26, FoldArt.Ink, TextAnchor.MiddleCenter, false);
            }
        }
    }
}
