using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// One conversation at a time: a speaker, a few pages of text and a callback when it completes. Pages
    /// advance on their own after a few seconds (Enter skips ahead). The HUD draws it; GameManager ticks it.
    /// </summary>
    public static class DialogueSystem
    {
        public static bool Active { get; private set; }
        public static string Speaker { get; private set; } = "";
        public static IReadOnlyList<string> Pages => _pages;
        public static int Page { get; private set; }
        public static bool LastPage => Page >= _pages.Count - 1;
        public static float SecondsLeft { get; private set; }
        /// <summary>Seconds a page stays up, scaled a little by its length.</summary>
        public static float baseSeconds = 3.5f;

        private static readonly List<string> _pages = new List<string>();
        private static Action _onComplete;

        public static void Begin(string speaker, IEnumerable<string> pages, Action onComplete)
        {
            _pages.Clear();
            _pages.AddRange(pages);
            if (_pages.Count == 0) _pages.Add("...");
            Speaker = speaker;
            Page = 0;
            _onComplete = onComplete;
            Active = true;
            SecondsLeft = PageSeconds(0);
        }

        private static float PageSeconds(int page) => baseSeconds + Mathf.Clamp(_pages[page].Length / 60f, 0f, 3f);

        /// <summary>Call once per frame.</summary>
        public static void Tick(float dt)
        {
            if (!Active) return;
            SecondsLeft -= dt;
            if (SecondsLeft <= 0f) Advance();
        }

        /// <summary>Next page, or complete on the last one.</summary>
        public static void Advance()
        {
            if (!Active) return;
            if (LastPage) { Active = false; var cb = _onComplete; _onComplete = null; cb?.Invoke(); }
            else { Page++; SecondsLeft = PageSeconds(Page); }
        }

        public static void Cancel()
        {
            Active = false;
            _onComplete = null;
        }
    }

    /// <summary>Starter alien script: a companion who tags along, plus a couple of visitors.</summary>
    public static class AlienScript
    {
        public struct Visitor
        {
            public string name;
            public string[][] talks;
        }

        /// <summary>Index into Visitors of the one who follows the player around.</summary>
        public const int Companion = 1;

        public static readonly Visitor[] Visitors =
        {
            new Visitor
            {
                name = "Pilot Veshk of the Tilu Survey",
                talks = new[]
                {
                    new[] { "Greetings, miner. You are new to this system; the Tilu have watched Magna for a long time.",
                            "The soil is thin but the stone underneath runs deep with copper and iron. Dig at the valley floors: the rock is closer there.",
                            "We will return. Safe cutting." },
                    new[] { "Did you know the moons were once one body? The gold on Frost and the iron on Ferrum came from the same core.",
                            "If you ever reach the diamond bands, remember who told you first." },
                }
            },
            new Visitor
            {
                name = "Quorra",
                talks = new[]
                {
                    new[] { "Hey! I am going to tag along, if that is alright. It gets quiet out here.", "Nice beam, by the way. Shame it is still locked, hm?" },
                    new[] { "Quick tip: jettisoned pods home in on your collector. You can throw them from anywhere on the planet." },
                    new[] { "Your drone works harder than you do. Set it to one ore and it will not wander." },
                    new[] { "The lava in the calderas is ancient and does not care about suits. Just saying." },
                    new[] { "That ring is dust from a moon that broke up. Pretty, is it not? Nothing to mine up there though." },
                    new[] { "Coal first. It is everywhere near the top and you will want it when your smelters come online." },
                    new[] { "The scanner pulse gives you away from orbit. Not that anyone is looking. Probably." },
                    new[] { "Blue tower, north. Red tower, south. You would be surprised how many miners forget." },
                }
            },
            new Visitor
            {
                name = "Old Mendel (prospector)",
                talks = new[]
                {
                    new[] { "Well now. Another one chasing diamonds on a rock in the dark. I did that for forty years.",
                            "I will be around. Nothing else to do out here." },
                    new[] { "Go dig. I will keep an eye on your drone." },
                }
            },
        };
    }
}
