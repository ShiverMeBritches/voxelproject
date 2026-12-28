using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// Spawns the saucers around the main planet. One is the companion: it follows the player and chats now
    /// and then. The others cruise and occasionally visit. Dialogue advances on its own.
    /// </summary>
    public class AlienManager : MonoBehaviour
    {
        public static AlienManager Instance { get; private set; }

        public int saucerCount = 3;
        [Tooltip("Seconds after the game is ready before the companion first speaks.")]
        public float firstTalkDelay = 20f;
        public Vector2 companionTalkInterval = new Vector2(50f, 110f);
        public Vector2 visitInterval = new Vector2(150f, 300f);

        public IReadOnlyList<AlienSaucer> Saucers => _saucers;
        public AlienSaucer Companion { get; private set; }
        public AlienSaucer Visiting { get; private set; }

        private readonly List<AlienSaucer> _saucers = new List<AlienSaucer>();
        private float _nextTalk = -1f, _nextVisit = -1f;
        private int _lastTalk = -1;
        private bool _spawned;

        private void Awake() => Instance = this;
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Update()
        {
            var gm = GameManager.Instance;
            var universe = VoxelUniverse.Instance;
            if (gm == null || universe == null || !gm.IsReady || gm.MainPlanet == null) return;
            if (!_spawned)
            {
                _spawned = true;
                for (int i = 0; i < saucerCount; i++)
                {
                    // Saucer 0 is the companion; the rest take the other visitor scripts in turn.
                    int visitor = i == 0 ? AlienScript.Companion : (i - 1) % (AlienScript.Visitors.Length - 1);
                    if (i > 0 && visitor >= AlienScript.Companion) visitor++;
                    var s = AlienSaucer.Spawn(universe, gm.MainPlanet, visitor, 100 + i * 17);
                    _saucers.Add(s);
                    if (i == 0) { Companion = s; s.Follow(gm.player.transform); }
                }
                _nextTalk = Time.time + firstTalkDelay;
                _nextVisit = Time.time + Random.Range(visitInterval.x, visitInterval.y);
            }
            if (DialogueSystem.Active) return;

            if (Companion != null && Time.time >= _nextTalk)
            {
                CompanionTalk();
                _nextTalk = Time.time + Random.Range(companionTalkInterval.x, companionTalkInterval.y);
            }
            if (Visiting == null && Time.time >= _nextVisit)
            {
                float dist = Vector3.Distance(gm.player.transform.position, gm.MainPlanet.Center) - gm.MainPlanet.Radius;
                if (dist > 120f) { _nextVisit = Time.time + 10f; return; }
                RequestVisit();
            }
        }

        /// <summary>The companion says one of its lines (random, never the same twice in a row).</summary>
        public void CompanionTalk()
        {
            if (Companion == null) return;
            var visitor = AlienScript.Visitors[Companion.visitorIndex % AlienScript.Visitors.Length];
            int pick;
            do pick = Random.Range(0, visitor.talks.Length); while (visitor.talks.Length > 1 && pick == _lastTalk);
            _lastTalk = pick;
            DialogueSystem.Begin(visitor.name, visitor.talks[pick], null);
        }

        /// <summary>Send an available saucer to the player now (also used by the debug menu).</summary>
        public bool RequestVisit()
        {
            var gm = GameManager.Instance;
            if (gm == null || Visiting != null) return false;
            AlienSaucer pick = null; float best = float.MaxValue;
            foreach (var s in _saucers)
            {
                if (!s.IsAvailable) continue;
                float d = (s.transform.position - gm.player.transform.position).sqrMagnitude;
                if (d < best) { best = d; pick = s; }
            }
            if (pick == null) { _nextVisit = Time.time + 15f; return false; }
            Visiting = pick;
            pick.Visit(gm.player.transform, () => BeginTalk(pick));
            return true;
        }

        private void BeginTalk(AlienSaucer saucer)
        {
            var visitor = AlienScript.Visitors[saucer.visitorIndex % AlienScript.Visitors.Length];
            var talk = visitor.talks[Random.Range(0, visitor.talks.Length)];
            DialogueSystem.Begin(visitor.name, talk, () =>
            {
                saucer.WarpOut();
                Visiting = null;
                _nextVisit = Time.time + Random.Range(visitInterval.x, visitInterval.y);
            });
        }
    }
}
