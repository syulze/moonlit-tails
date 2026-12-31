using System;
using System.Linq;
using UnityEngine;

namespace MoonlitTails.Gameplay
{
    public partial class DrinkGame
    {
        // Save between groups. A visit in progress restarts with a clean counter.
        [Serializable]
        class Checkpoint
        {
            public int day, group, coins, served, dayCoins, dayServed, bonus;
            public bool shop;
            public Guest[] guests;
            public string[] freePlayOrder, ordered;
        }

        [Serializable]
        class Guest
        {
            public string name, answer, gift, thanks, model;
            public int visits, received, story;
        }

        enum Launch { Direct, New, Continue }
        static Launch launch;
        bool saveStory;
        static string StoryKey => Application.isBatchMode ? "TrainingTest.Story" : "Moonlit.Story.v1";
        public static bool HasCheckpoint => ReadCheckpoint() != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLaunch() => launch = Launch.Direct;

        // Opening the bar directly for development or tests leaves player saves alone.
        internal static void PrepareStory(bool resume) => launch = resume ? Launch.Continue : Launch.New;

        static Checkpoint ReadCheckpoint()
        {
            if (!PlayerPrefs.HasKey(StoryKey)) return null;
            try
            {
                var data = JsonUtility.FromJson<Checkpoint>(PlayerPrefs.GetString(StoryKey));
                return data != null && data.day >= 0 && data.group >= 0 && data.guests != null &&
                    data.guests.All(g => g != null && !string.IsNullOrEmpty(g.name)) ? data : null;
            }
            catch (ArgumentException) { return null; }
        }

        void StartStorySession()
        {
            var mode = launch;
            launch = Launch.Direct;
            saveStory = mode != Launch.Direct;
            var save = mode == Launch.Continue ? ReadCheckpoint() : null;
            if (save == null)
            {
                PlanDay();
                if (mode == Launch.New) SaveCheckpoint();
                return;
            }

            dayIndex = save.day;
            Money = save.coins;
            ServedCount = save.served;
            DayCoins = save.dayCoins;
            DayServed = save.dayServed;
            if (save.bonus > 0) AddTipBonus(save.bonus);
            foreach (var guest in save.guests)
            {
                int seat = states.FindIndex(s => s.DisplayName == guest.name);
                if (seat < 0) continue;
                var s = states[seat];
                s.VisitsDone = guest.visits;
                s.GiftsReceived = guest.received;
                s.StoryIndex = guest.story;
                if (!string.IsNullOrEmpty(guest.answer)) answers[guest.name] = guest.answer;
                if (!string.IsNullOrEmpty(guest.gift)) WrapGift(seat, guest.gift, guest.thanks, guest.model);
            }
            if (save.ordered != null) orderedToday.UnionWith(save.ordered);
            PlanDay();
            if (dayIndex >= StoryDays && save.freePlayOrder?.Length == todaysGroups.Count)
            {
                var order = save.freePlayOrder.Select(name => states.FindIndex(s => s.DisplayName == name)).ToArray();
                if (order.All(i => i >= 0))
                    for (int i = 0; i < order.Length; i++) todaysGroups[i][0] = (order[i], -1);
            }
            visitIndex = Mathf.Min(save.group, todaysGroups.Count);
            RefreshGiftShelf();
            if (save.shop || visitIndex == todaysGroups.Count) EndDay();
        }

        internal void SaveCheckpoint()
        {
            if (!saveStory) return;
            // A fully served group may still be talking or walking out. Count
            // their visits now so closing the game during dialogue is safe.
            bool justServed = Phase == Visit.Served;
            var save = new Checkpoint
            {
                day = dayIndex, group = visitIndex + (justServed ? 1 : 0),
                shop = Phase == Visit.DayOver, coins = Money, served = ServedCount,
                dayCoins = DayCoins, dayServed = DayServed, bonus = TipBonus,
                ordered = orderedToday.ToArray(),
                freePlayOrder = dayIndex >= StoryDays
                    ? todaysGroups.Select(g => states[g[0].Item1].DisplayName).ToArray() : null,
                guests = states.Select((s, i) =>
                {
                    gifts.TryGetValue(i, out var gift);
                    return new Guest
                    {
                        name = s.DisplayName, answer = StoryAnswer(s.DisplayName),
                        visits = s.VisitsDone + (justServed && party.Contains(i) && s.Visit != null ? 1 : 0),
                        received = s.GiftsReceived, story = s.StoryIndex,
                        gift = gift.name, thanks = gift.thanks, model = gift.key
                    };
                }).ToArray()
            };
            PlayerPrefs.SetString(StoryKey, JsonUtility.ToJson(save));
            PlayerPrefs.Save();
        }
    }
}
