using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// uGUI overlay built in code. Left column: backpack (top) over the mothership cargo (bottom). Bottom
    /// centre: the hotbar. Top left: stats, nearest body, drone status. Right: scan legend. Centre: dialogue.
    /// World-anchored markers: the ship's collector, the drone, and a distance label on every scanned vein.
    /// Text that does not change every frame is rebuilt ten times a second to keep the HUD cheap.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        private Canvas _canvas;
        private Font _font;
        private Text _targetText, _hotbarText, _cargoText, _backpackText, _statsText, _helpText, _messageText, _loadingText, _heldText, _planetText,
                     _scanText, _droneText, _dialogueName, _dialogueBody, _dialoguePrompt;
        private Image _progressFill, _backpackFill;
        private GameObject _progressRoot, _loadingRoot, _helpRoot, _dialogueRoot, _backpackRoot;
        private RectTransform _canvasRect;
        private readonly StringBuilder _sb = new StringBuilder();
        private float _fps, _nextSlowUpdate;

        private class Marker { public Text arrow, label; }
        private Marker _shipMarker, _droneMarker;
        private readonly List<Text> _veinLabels = new List<Text>();
        private const int MaxVeinLabels = 18;

        private void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Build();
        }

        private void Build()
        {
            var go = new GameObject("Canvas");
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            var root = go.transform;
            _canvasRect = go.GetComponent<RectTransform>();

            for (int i = 0; i < MaxVeinLabels; i++)
            {
                var t = MakeText(root, "Vein" + i, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(240, 22), 14, TextAnchor.MiddleCenter);
                t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                t.gameObject.SetActive(false);
                _veinLabels.Add(t);
            }
            _shipMarker = MakeMarker(root, "Ship", "▲", new Color(0.45f, 0.9f, 1f, 0.95f));
            _droneMarker = MakeMarker(root, "Drone", "◆", new Color(0.75f, 0.95f, 1f, 0.95f));

            _scanText = MakeText(root, "Scan", new Vector2(1f, 0f), new Vector2(-20, 20), new Vector2(380, 400), 16, TextAnchor.LowerRight);

            MakeImage(root, "CrossH", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 2), new Color(1, 1, 1, 0.85f));
            MakeImage(root, "CrossV", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2, 18), new Color(1, 1, 1, 0.85f));

            var bg = MakeImage(root, "ProgressBg", new Vector2(0.5f, 0.5f), new Vector2(0, -28), new Vector2(140, 10), new Color(0, 0, 0, 0.5f));
            _progressRoot = bg.gameObject;
            var fill = MakeImage(bg.transform, "ProgressFill", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(136, 6), new Color(1f, 0.85f, 0.2f, 1f));
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillOrigin = 0;
            _progressFill = fill;

            _targetText = MakeText(root, "Target", new Vector2(0.5f, 0.5f), new Vector2(0, -52), new Vector2(1100, 30), 19, TextAnchor.MiddleCenter);
            _messageText = MakeText(root, "Message", new Vector2(0.5f, 0.5f), new Vector2(0, -84), new Vector2(900, 30), 19, TextAnchor.MiddleCenter);
            _messageText.color = new Color(1f, 0.75f, 0.3f);

            _heldText = MakeText(root, "Held", new Vector2(0.5f, 0f), new Vector2(0, 64), new Vector2(900, 28), 19, TextAnchor.MiddleCenter);
            _hotbarText = MakeText(root, "Hotbar", new Vector2(0.5f, 0f), new Vector2(0, 30), new Vector2(1800, 30), 20, TextAnchor.MiddleCenter);

            _cargoText = MakeText(root, "Cargo", new Vector2(0f, 0f), new Vector2(20, 20), new Vector2(420, 300), 17, TextAnchor.LowerLeft);
            var packBg = MakeImage(root, "BackpackBg", new Vector2(0f, 0f), new Vector2(14, 330), new Vector2(330, 10), new Color(0, 0, 0, 0f));
            packBg.rectTransform.pivot = new Vector2(0f, 0f);
            _backpackRoot = packBg.gameObject;
            _backpackText = MakeText(packBg.transform, "Backpack", new Vector2(0f, 0f), new Vector2(6, 16), new Vector2(420, 260), 17, TextAnchor.LowerLeft);
            var packBar = MakeImage(packBg.transform, "BackpackBar", new Vector2(0f, 0f), new Vector2(6, 2), new Vector2(300, 8), new Color(0, 0, 0, 0.55f));
            packBar.rectTransform.pivot = new Vector2(0f, 0f);
            _backpackFill = MakeImage(packBar.transform, "BackpackFill", new Vector2(0f, 0f), new Vector2(1, 1), new Vector2(298, 6), new Color(0.4f, 0.9f, 1f, 1f));
            _backpackFill.rectTransform.pivot = new Vector2(0f, 0f);
            _backpackFill.type = Image.Type.Filled; _backpackFill.fillMethod = Image.FillMethod.Horizontal; _backpackFill.fillOrigin = 0;

            _statsText = MakeText(root, "Stats", new Vector2(0f, 1f), new Vector2(20, -20), new Vector2(900, 80), 15, TextAnchor.UpperLeft);
            _planetText = MakeText(root, "Planet", new Vector2(0f, 1f), new Vector2(20, -64), new Vector2(900, 120), 18, TextAnchor.UpperLeft);
            _droneText = MakeText(root, "DroneStatus", new Vector2(0f, 1f), new Vector2(20, -118), new Vector2(900, 60), 16, TextAnchor.UpperLeft);
            _droneText.color = new Color(0.75f, 0.95f, 1f);

            var helpBg = MakeImage(root, "HelpBg", new Vector2(1f, 1f), new Vector2(-20, -20), new Vector2(520, 400), new Color(0, 0, 0, 0.5f));
            helpBg.rectTransform.pivot = new Vector2(1f, 1f);
            _helpRoot = helpBg.gameObject;
            _helpText = MakeText(helpBg.transform, "Help", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(490, 380), 16, TextAnchor.UpperLeft);
            _helpText.text =
                "<b>Controls</b>  (F1 hides this)\n" +
                "WASD move   Shift sprint/boost   Mouse look\n" +
                "Space jump / jetpack up   Ctrl jetpack down\n" +
                "1-9 / wheel select   LMB hold: laser cutter / fire / throw\n" +
                "V scanner pulse   J throw the backpack load to the ship\n" +
                "G deploy / recall mining drone   Tab drone filter\n" +
                "N shuttle to the next body   H back to the mothership deck\n" +
                "Enter skips alien chatter   F headlamp   F2 graphics   Esc mouse\n\n" +
                "Mined material fills your backpack; jettison it and the pod\n" +
                "floats to the mothership (blue arrow = its collector).\n" +
                "Blue beacon = north pole, red beacon = south pole.";

            var dlg = MakeImage(root, "Dialogue", new Vector2(0.5f, 0f), new Vector2(0, 130), new Vector2(900, 150), new Color(0.02f, 0.05f, 0.08f, 0.82f));
            dlg.rectTransform.pivot = new Vector2(0.5f, 0f);
            _dialogueRoot = dlg.gameObject;
            var dlgEdge = MakeImage(dlg.transform, "Edge", new Vector2(0f, 0.5f), new Vector2(0, 0), new Vector2(4, 150), new Color(0.4f, 0.9f, 1f, 0.9f));
            dlgEdge.rectTransform.pivot = new Vector2(0f, 0.5f);
            _dialogueName = MakeText(dlg.transform, "Name", new Vector2(0f, 1f), new Vector2(18, -10), new Vector2(860, 26), 18, TextAnchor.UpperLeft);
            _dialogueName.color = new Color(0.45f, 0.9f, 1f);
            _dialogueBody = MakeText(dlg.transform, "Body", new Vector2(0f, 1f), new Vector2(18, -40), new Vector2(860, 80), 19, TextAnchor.UpperLeft);
            _dialoguePrompt = MakeText(dlg.transform, "Prompt", new Vector2(1f, 0f), new Vector2(-14, 8), new Vector2(400, 22), 15, TextAnchor.LowerRight);
            _dialoguePrompt.color = new Color(0.8f, 0.8f, 0.8f);
            _dialogueRoot.SetActive(false);

            var loading = MakeImage(root, "Loading", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000, 4000), new Color(0.02f, 0.02f, 0.04f, 1f));
            _loadingRoot = loading.gameObject;
            _loadingText = MakeText(loading.transform, "LoadingText", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800, 60), 30, TextAnchor.MiddleCenter);
            _loadingText.text = "Generating universe...";
        }

        private Marker MakeMarker(Transform root, string name, string glyph, Color color)
        {
            var m = new Marker();
            m.arrow = MakeText(root, name + "Arrow", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60, 60), 42, TextAnchor.MiddleCenter);
            m.arrow.text = glyph; m.arrow.color = color; m.arrow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            m.label = MakeText(root, name + "Label", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260, 24), 15, TextAnchor.MiddleCenter);
            m.label.rectTransform.pivot = new Vector2(0.5f, 0.5f); m.label.color = color;
            return m;
        }

        private Image MakeImage(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color; img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return img;
        }

        private Text MakeText(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor alignment)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = _font; t.fontSize = fontSize; t.alignment = alignment; t.color = Color.white; t.raycastTarget = false;
            t.supportRichText = true; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(anchor.x, anchor.y); rt.anchoredPosition = pos; rt.sizeDelta = size;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.8f); shadow.effectDistance = new Vector2(1, -1);
            return t;
        }

        private void Update()
        {
            var gm = GameManager.Instance;
            var pi = PlayerInteraction.Instance;
            var universe = VoxelUniverse.Instance;
            var ship = Mothership.Instance;
            if (gm == null || pi == null || universe == null || _canvas == null) return;

            _fps = Mathf.Lerp(_fps, 1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime), 0.05f);
            bool ready = gm.IsReady;
            _loadingRoot.SetActive(!ready);
            if (!ready)
            {
                int generated = 0; foreach (var p in universe.Planets) if (p.IsGenerated) generated++;
                _loadingText.text = $"Generating universe...\n{generated}/{universe.Planets.Count} planets generated, {universe.PendingJobs} mesh jobs pending";
            }
            _helpRoot.SetActive(gm.ShowHelp && !DialogueSystem.Active);

            if (pi.HasTarget)
            {
                var def = universe.GetDefinition(pi.Target.id);
                string need = def.IsBreakable ? "" : "  <color=#ff8060>unbreakable</color>";
                _targetText.text = $"{def.name}{need}   <color=#aaaaaa>({pi.Target.planet.name})</color>";
            }
            else _targetText.text = "";
            _progressRoot.SetActive(pi.ActionProgress > 0f);
            _progressFill.fillAmount = pi.ActionProgress;
            _messageText.text = pi.MessageAge < 2.5f ? pi.Message : "";
            _messageText.color = new Color(1f, 0.75f, 0.3f, Mathf.Clamp01(2.5f - pi.MessageAge));

            var player = gm.player;
            var cam = Camera.main;
            bool onDeck = player.CurrentMode == SpacePlayerController.Mode.ShipDeck;
            if (ship != null && cam != null)
                UpdateMarker(_shipMarker, cam, ship.CollectorWorld, player.transform.position, !onDeck,
                    MinedChunk.ShipTractorActive ? "Mothership tractor" : "Mothership collector");
            var drone = DroneController.Instance != null ? DroneController.Instance.Drone : null;
            if (cam != null) UpdateMarker(_droneMarker, cam, drone != null ? drone.transform.position : Vector3.zero, player.transform.position, drone != null, "Drone", 0.6f);
            UpdateVeinLabels(player, cam);
            UpdateDialogue();

            if (Time.unscaledTime < _nextSlowUpdate) return;
            _nextSlowUpdate = Time.unscaledTime + 0.1f;
            SlowUpdate(gm, pi, universe, ship, player);
        }

        private void SlowUpdate(GameManager gm, PlayerInteraction pi, VoxelUniverse universe, Mothership ship, SpacePlayerController player)
        {
            var sel = pi.Selected;
            string count(PlayerInteraction.HotbarSlot s) => pi.unlimitedConsumables ? "x∞" : "x" + s.count;
            _heldText.text = sel == null ? "Nothing selected" : sel.kind switch
            {
                PlayerInteraction.SlotKind.Weapon => sel.weapon.kind == WeaponKind.Laser
                    ? $"{sel.itemId}  (range {pi.laserRange:0} m, cut {pi.laserRadius * 2f:0.0} m, {pi.laserPower:0}/s, tier {pi.laserTier})"
                    : $"{sel.itemId}  (unlimited ammo)",
                PlayerInteraction.SlotKind.Gadget => $"{sel.itemId} {count(sel)}  (LMB throw: lights the area for 4 minutes)",
                _ => $"{sel.itemId} {count(sel)}  (LMB throw)",
            };

            _sb.Clear();
            for (int i = 0; i < pi.Slots.Count && i < 9; i++)
            {
                var s = pi.Slots[i];
                bool isSel = i == pi.SelectedIndex;
                _sb.Append(isSel ? "<color=#ffd84a>[" : "<color=#cfcfcf> ");
                _sb.Append(i + 1).Append(' ').Append(s.itemId);
                if (s.kind != PlayerInteraction.SlotKind.Weapon) _sb.Append(' ').Append(count(s));
                _sb.Append(isSel ? "]</color>  " : " </color>  ");
            }
            _hotbarText.text = _sb.ToString();

            _sb.Clear();
            _sb.Append("<b>Mothership cargo</b>\n");
            if (ship != null)
            {
                foreach (var id in ship.Cargo.Order)
                {
                    _sb.Append(id).Append("  x").Append(ship.Cargo.Count(id));
                    float part = ship.Cargo.Partial(id);
                    if (part > 0.01f) _sb.Append($" <color=#888888>+{part:0.00}</color>");
                    _sb.Append('\n');
                }
                if (ship.Cargo.Order.Count == 0) _sb.Append("<color=#888888>empty</color>\n");
            }
            _cargoText.text = _sb.ToString();

            var pack = Backpack.Instance;
            _backpackRoot.SetActive(pack != null && pack.Active);
            if (pack != null && pack.Active)
            {
                _sb.Clear();
                _sb.Append($"<b>Backpack</b>  {pack.Stored:0.0} / {pack.Capacity} m³");
                if (pack.IsFull) _sb.Append("  <color=#ff8060>FULL: J to jettison</color>");
                else if (pack.Stored > 0.05f) _sb.Append("  <color=#888888>J throws it to the ship</color>");
                _sb.Append('\n');
                foreach (var id in pack.Items.Order)
                {
                    float amount = pack.Items.Count(id) + pack.Items.Partial(id);
                    _sb.Append(id).Append($"  {amount:0.0} m³\n");
                }
                if (pack.Items.Order.Count == 0) _sb.Append("<color=#888888>empty: cut something</color>\n");
                _backpackText.text = _sb.ToString();
                _backpackFill.fillAmount = pack.Fill;
                _backpackFill.color = pack.IsFull ? new Color(1f, 0.45f, 0.3f) : new Color(0.4f, 0.9f, 1f);
                _backpackRoot.GetComponent<RectTransform>().anchoredPosition = new Vector2(14, 60 + Mathf.Max(1, ship != null ? ship.Cargo.Order.Count + 1 : 1) * 22 + 10);
            }

            var drones = DroneController.Instance;
            if (drones != null && drones.Unlocked)
            {
                var d = drones.Drone;
                _droneText.text = d == null
                    ? $"<b>Drone</b> (level {drones.Level}) docked.  G deploy   Tab filter: {drones.FilterLabel}"
                    : $"<b>Drone</b> (level {drones.Level}) {d.FilterLabel}: {d.Status}   mined {d.MinedTotal:0.0} m³   {Vector3.Distance(player.transform.position, d.transform.position):0} m away   (G recall, Tab filter)";
            }
            else _droneText.text = "";

            UpdateScanText(player);

            var near = universe.NearestPlanet(player.transform.position);
            string mode = player.CurrentMode switch
            {
                SpacePlayerController.Mode.ShipDeck => "On the mothership deck",
                SpacePlayerController.Mode.Walking => $"Walking  (gravity {player.GravityStrength:0.0} m/s²)",
                _ => "Jetpack  (zero-G)"
            };
            Vector3 groundVel = player.CurrentMode == SpacePlayerController.Mode.ShipDeck && ship != null ? ship.Velocity
                              : player.GravityPlanet != null ? player.GravityPlanet.Velocity : Vector3.zero;
            string quality = QualityController.Instance != null ? $"   Graphics {QualityController.Instance.Current} (F2)" : "";
            _statsText.text = $"FPS {_fps:0}   Mesh jobs {universe.PendingJobs}   Speed {(player.Velocity - groundVel).magnitude:0.0} m/s   {mode}{quality}";
            if (near != null)
            {
                float dist = Vector3.Distance(player.transform.position, near.Center) - near.Radius;
                _planetText.text = $"<b>{near.name}</b>  ({(near.IsMoon ? "moon" : "planet")}, {near.def.kind}, r {near.Radius:0} m)   {Mathf.Max(0f, dist):0} m above surface   mined {near.MinedFraction * 100f:0.00}%\n" +
                                   $"Mothership: {(ship != null ? Vector3.Distance(player.transform.position, ship.DeckSpawnWorld) : 0f):0} m away, orbiting {(gm.CurrentPlanet != null ? gm.CurrentPlanet.name : "-")}   (N next body, H return)";
            }
        }

        private void UpdateDialogue()
        {
            bool active = DialogueSystem.Active;
            _dialogueRoot.SetActive(active);
            if (!active) return;
            _dialogueName.text = DialogueSystem.Speaker;
            _dialogueBody.text = DialogueSystem.Pages[DialogueSystem.Page];
            string next = DialogueSystem.LastPage ? "closes" : $"next ({DialogueSystem.Page + 2}/{DialogueSystem.Pages.Count})";
            _dialoguePrompt.text = $"{next} in {Mathf.CeilToInt(DialogueSystem.SecondsLeft)} s   [Enter] skip";
        }

        /// <summary>Project a world point to the screen: sits on it when in view, else clamps to the edge pointing at it.</summary>
        private bool Project(Camera cam, Vector3 world, float margin, out Vector2 local, out bool offScreen, out float angle)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            bool behind = sp.z < 0f;
            Vector2 screen = new Vector2(sp.x, sp.y);
            Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (behind) screen = centre - (screen - centre);
            Vector2 dir = screen - centre;
            offScreen = behind || screen.x < margin || screen.x > Screen.width - margin || screen.y < margin || screen.y > Screen.height - margin;
            if (offScreen)
            {
                Vector2 half = new Vector2(Screen.width * 0.5f - margin, Screen.height * 0.5f - margin);
                float k = Mathf.Min(half.x / Mathf.Max(Mathf.Abs(dir.x), 1e-3f), half.y / Mathf.Max(Mathf.Abs(dir.y), 1e-3f));
                screen = centre + dir * k;
            }
            angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out local);
        }

        private void UpdateMarker(Marker m, Camera cam, Vector3 target, Vector3 playerPos, bool show, string name, float scale = 1f)
        {
            m.arrow.gameObject.SetActive(show);
            m.label.gameObject.SetActive(show);
            if (!show) return;
            Project(cam, target, 70f, out var local, out bool offScreen, out float angle);
            m.arrow.rectTransform.anchoredPosition = local;
            m.arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, offScreen ? angle : 180f);
            m.arrow.fontSize = Mathf.RoundToInt((offScreen ? 42 : 28) * scale);
            m.label.rectTransform.anchoredPosition = local + new Vector2(0f, offScreen ? -36f * scale : 30f * scale);
            m.label.text = $"{name}  {Vector3.Distance(playerPos, target):0} m";
        }

        private void UpdateVeinLabels(SpacePlayerController player, Camera cam)
        {
            var scanner = player.GetComponent<Scanner>();
            int used = 0;
            if (scanner != null && cam != null && scanner.Veins.Count > 0 && scanner.Remaining > 0f)
            {
                float alpha = Mathf.Clamp01(scanner.Remaining / 6f);
                // Nearest veins first, so the cap keeps the useful ones.
                var veins = scanner.Veins;
                var order = new List<(float d, Scanner.Vein v)>(veins.Count);
                foreach (var v in veins) order.Add(((scanner.VeinWorld(v) - player.transform.position).sqrMagnitude, v));
                order.Sort((a, b) => a.d.CompareTo(b.d));
                foreach (var (_, v) in order)
                {
                    if (used >= MaxVeinLabels) break;
                    if (!scanner.VeinRevealed(v)) continue;
                    Vector3 world = scanner.VeinWorld(v);
                    Vector3 sp = cam.WorldToScreenPoint(world);
                    if (sp.z < 0.5f) continue;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, new Vector2(sp.x, sp.y), null, out var local)) continue;
                    var t = _veinLabels[used++];
                    t.gameObject.SetActive(true);
                    t.rectTransform.anchoredPosition = local + new Vector2(0f, 12f);
                    float dist = Vector3.Distance(player.transform.position, world);
                    string hex = ColorUtility.ToHtmlStringRGB(v.color);
                    t.text = $"<color=#{hex}>■</color> {v.name}  {dist:0} m";
                    t.color = new Color(1f, 1f, 1f, alpha);
                    t.fontSize = dist < 15f ? 15 : 13;
                }
            }
            for (int i = used; i < _veinLabels.Count; i++) if (_veinLabels[i].gameObject.activeSelf) _veinLabels[i].gameObject.SetActive(false);
        }

        private void UpdateScanText(SpacePlayerController player)
        {
            var scanner = player.GetComponent<Scanner>();
            if (scanner == null || _scanText == null) return;
            _sb.Clear();
            if (scanner.IsScanning || (scanner.WaveActive && scanner.Legend.Count == 0))
                _sb.Append($"<b>Scanning...</b>  pulse {scanner.WaveRadius:0} m");
            else if (scanner.Legend.Count > 0)
            {
                _sb.Append($"<b>Scan of {scanner.LastBody.name}</b>  ({scanner.Veins.Count} veins, {scanner.Remaining:0}s)\n");
                foreach (var (name, color) in scanner.Legend)
                    _sb.Append($"<color=#{ColorUtility.ToHtmlStringRGB(color)}>■</color> {name}\n");
                _sb.Append($"<color=#999999>depth {scanner.scanDepth:0} m, radius {scanner.scanRadius:0} m</color>");
            }
            else _sb.Append("<color=#999999>V: scanner pulse</color>");
            _scanText.text = _sb.ToString();
        }
    }
}
