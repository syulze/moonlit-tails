using System.Collections.Generic;
using System.Linq;
using MoonlitTails.Drinks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    // The training scene owns the lesson. Load the real bar additively so the rig,
    // props, recipes and interaction thresholds stay identical to story mode.
    public sealed class BartenderTraining : MonoBehaviour
    {
        public enum Step
        {
            Wave = 1, Ticket, Catalogue, Order, Glass, Bottle, Whiskey, Cola, Cap, Shake,
            Uncap, Pour, Ice, Cherry, Coaster, Serve, SecondOrder, Bottom, Stir, FirstLayer,
            Top, SecondLayer, FinishGlass, ServeLayers, Challenge, Store, Buy, Collect, Give, Done
        }

        static string SaveKey => Application.isBatchMode ? "TrainingTest.Step" : "Moonlit.Training.Step.v1";
        static string DoneKey => Application.isBatchMode ? "TrainingTest.Done" : "Moonlit.Training.Completed";
        internal const int Tip = 10;
        public static bool Completed => PlayerPrefs.GetInt(DoneKey) == 1;
        public static bool InProgress => PlayerPrefs.HasKey(SaveKey);
        internal static void Restart()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
        }
        public static BartenderTraining Active { get; private set; }
        internal static BartenderTraining Guide => Active && !Active.restoring && Active.Current != Step.Challenge ? Active : null;
        public Step Current { get; private set; }
        internal bool ReturningWithGift => Current >= Step.Collect && !Finished;
        internal bool Finished => Current == Step.Done;
        internal int DrinksDone => Current <= Step.Serve ? 0 : Current <= Step.ServeLayers ? 1 : Current == Step.Challenge ? 2 : 3;
        internal string Greeting => DrinksDone switch
        {
            0 => "Welcome! Wave hello, then try my first order.",
            1 => "Let's try layers. Make mine one point sweeter than the recipe.",
            2 => "Your turn! Check the catalogue and make me a perfect Sweet Thunder.",
            _ => "One last thing. Can you bring me my gift?"
        };

        readonly DrinkRecipe[] recipes = { Recipe("Cola Lantern"), Recipe("Bourbon Bloom"), Recipe("Sweet Thunder") };
        static DrinkRecipe Recipe(string name) => Recipes.All.Single(r => r.Name == name);
        static readonly Taste Sweeter = new Taste(0, 1, 0);
        DrinkGame game;
        DrinkCatalogue book;
        DrinkContainer shaker, cup, rocks, highball;
        ContainerCap lid;
        IceScoop scoop;
        StirTool spoon;
        Garnish cherry, lemon;
        readonly Dictionary<IngredientId, IngredientSource> bottles = new Dictionary<IngredientId, IngredientSource>();
        Transform anchor, focus, destination, sweetButton, hintButton, markerAnchor;
        FloatingLabel prompt, marker;
        Camera view;
        bool restoring, opened, placed, leaving;
        float since, gaze, errorUntil, successUntil, hintUntil;
        string previous, error;
        ServeStation Station => game.Station;
        DayBreak Shop => game.DayBreakScreen;
        bool Ready => game && game.Phase == DrinkGame.Visit.AtBar;
        bool OnSpot(DrinkContainer glass) => Station.CoasterGlass == glass && !glass.IsHeld;
        IngredientSource Bottle(int component, int index) => bottles[recipes[DrinksDone].Components[component][index].Id];

        void Awake()
        {
            Active = this;
            Current = (Step)Mathf.Clamp(PlayerPrefs.GetInt(SaveKey, 1), 1, (int)Step.Done);
            SceneManager.sceneLoaded += Loaded;
        }

        void Start() => SceneManager.LoadSceneAsync("MoonlitBar_VR", LoadSceneMode.Additive);

        void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive && scene.name == "MoonlitBar_VR")
                SceneManager.SetActiveScene(scene);
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= Loaded;
            if (Active == this) Active = null;
        }

        internal void Configure(DrinkGame owner)
        {
            game = owner;
            book = FindFirstObjectByType<DrinkCatalogue>();
            lid = FindFirstObjectByType<ContainerCap>();
            scoop = game.IceScoop;
            spoon = FindFirstObjectByType<StirTool>();
            shaker = DrinkContainer.All.First(c => c.kind == ContainerKind.ShakeMixer);
            cup = DrinkContainer.All.First(c => c.kind == ContainerKind.StirCup);
            rocks = NearestGlass(recipes[0]);
            highball = NearestGlass(recipes[1]);
            var fruit = FindObjectsByType<Garnish>(FindObjectsSortMode.None)
                .OrderBy(g => (g.transform.position - shaker.transform.position).sqrMagnitude);
            cherry = fruit.First(g => g.color == recipes[0].Color);
            lemon = fruit.First(g => g.color == recipes[1].Color);
            foreach (var b in FindObjectsByType<IngredientSource>(FindObjectsSortMode.None)
                .OrderBy(b => (b.transform.position - shaker.transform.position).sqrMagnitude)) bottles.TryAdd(b.Id, b);
            Shop.TrainingStock(new DayBreak.Item { name = "Practice gift", price = 10, forCustomer = 0,
                model = "giftbox", thanks = "Thank you! You're ready for your first shift." });

            // Same physical poke control as Reset, beside it on the counter.
            var reset = game.ResetButtonObject.parent;
            reset.GetComponentInChildren<TMP_Text>().text = "<b>Reset</b>";
            var hint = Instantiate(reset, reset.parent);
            hint.name = "Training Hint";
            hint.position += reset.right * 0.19f;
            hint.GetComponentInChildren<TMP_Text>().text = "Hint";
            var button = hint.GetComponentInChildren<XRBaseInteractable>();
            hintButton = button.transform;
            button.selectEntered.AddListener(_ => { hintUntil = Time.time + 8f; BarAudio.PlayClick(); });
            var gate = new XRSelectFilterDelegate((_, item) => CanSelect(item.transform));
            foreach (var item in FindObjectsByType<XRBaseInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (item.name == "Button + Sweet") sweetButton = item.transform;
                item.selectFilters.Add(gate);
            }
            anchor = new GameObject("Training instructions").transform;
            prompt = FloatingLabel.Create(anchor, 0f, 0.29f);
            prompt.ConfigureDialogueBubble(0.29f, 0.8f);
            prompt.DrawOnTop();
            markerAnchor = new GameObject("Training destination").transform;
            marker = FloatingLabel.Create(markerAnchor, 0, 0.22f);
            marker.SetTitle("<color=#80DDFF><b>HERE</b></color>");
            marker.suppress = true;
            since = Time.time;
        }

        DrinkContainer NearestGlass(DrinkRecipe recipe) => DrinkContainer.All
            .Where(c => c.IsGlass && c.variant == recipe.GlassVariant)
            .OrderBy(c => (c.transform.position - shaker.transform.position).sqrMagnitude).First();

        internal DrinkOrder Order()
        {
            if (ReturningWithGift) return null;
            var order = recipes[DrinksDone].ToOrder(Tip);
            if (DrinksDone == 1) order.Target += Sweeter;
            since = Time.time;
            RestorePreparation();
            return order;
        }

        // Only deterministic guided steps are reconstructed. Never persist scene
        // references, physics poses, or a partially made independent challenge.
        void RestorePreparation()
        {
            restoring = true;
            try
            {
                if (DrinksDone == 0)
                {
                    if (Current > Step.Whiskey) shaker.ReceiveIngredient(recipes[0].Components[0][0], out _);
                    if (Current > Step.Cola) shaker.ReceiveIngredient(recipes[0].Components[0][1], out _);
                    if (Current >= Step.Shake) lid.PutOn(shaker);
                    if (Current > Step.Shake) shaker.TryMix(MixMethod.Shake);
                    if (Current > Step.Uncap) lid.TakeOff();
                    if (Current > Step.Pour) shaker.PourInto(rocks, out _);
                    if (Current > Step.Ice) rocks.AddIce(out _);
                    if (Current > Step.Cherry) rocks.AttachGarnish(cherry);
                    if (Current > Step.Coaster) Station.TrySnap(rocks, 0);
                }
                else if (DrinksDone == 1 && Current > Step.Bottom)
                {
                    foreach (var ingredient in recipes[1].Components[0]) cup.ReceiveIngredient(ingredient, out _);
                    if (Current > Step.Stir) cup.TryMix(MixMethod.Stir);
                    if (Current > Step.FirstLayer)
                    {
                        cup.PourInto(highball, out _);
                        cup.PourInto(highball, out _);
                    }
                    if (Current > Step.Top)
                    {
                        foreach (var ingredient in recipes[1].Components[1]) cup.ReceiveIngredient(ingredient, out _);
                        cup.TryMix(MixMethod.Shake);
                    }
                    if (Current > Step.SecondLayer) cup.PourInto(highball, out _);
                    if (Current > Step.FinishGlass)
                    {
                        highball.AddIce(out _);
                        highball.AttachGarnish(lemon);
                        highball.TryAdjust(Sweeter, out _);
                        Station.TrySnap(highball, 0);
                    }
                }
            }
            finally { restoring = false; }
        }

        internal void ResetStep()
        {
            if (!Ready) return;
            if (Current == Step.Challenge)
            {
                if (shaker.Cap) shaker.Cap.TakeOff();
                foreach (var c in DrinkContainer.All) c.Clear();
            }
            game.ResetAllProps();
            since = Time.time;
        }

        internal void RecipeOpened(string name)
        {
            if (Ready && (Current == Step.Order || Current == Step.SecondOrder || Current == Step.Challenge))
                opened = name == recipes[DrinksDone].Name;
        }

        bool CanSelect(Transform t)
        {
            if (!game) return false;
            if (Shop.Current != DayBreak.Page.Closed) return t.IsChildOf(Shop.transform);
            if (!Ready) return false;
            if (t == game.ResetButtonObject || t == hintButton || t == Station.Bell || Current == Step.Challenge) return true;
            if (t == lid.transform) return AllowCap || Current == Step.Uncap;
            if (t.TryGetComponent<Garnish>(out var fruit))
                return Current == Step.Cherry && fruit.color == cherry.color ||
                       Current == Step.FinishGlass && highball.Cold && !highball.Garnish && fruit.color == lemon.color;
            if (t == focus || t == destination) return true;
            if (t == rocks.transform && Current >= Step.Glass && Current <= Step.Serve) return true;
            if (t == highball.transform && Current >= Step.Bottom && Current <= Step.ServeLayers) return true;
            if (t == shaker.transform && Current >= Step.Whiskey && Current <= Step.Pour) return true;
            if (t == cup.transform && Current >= Step.Bottom && Current <= Step.SecondLayer) return true;
            return false;
        }

        internal bool AllowCap => Ready && (Current == Step.Cap || Current == Step.Shake && !shaker.Capped);
        internal bool AllowIngredient(DrinkContainer vessel, Ingredient i)
        {
            if (!Ready) return false;
            if (Current == Step.Whiskey || Current == Step.Cola)
            {
                int n = Current == Step.Whiskey ? 0 : 1;
                return vessel == shaker && vessel.PartCount == n && i == recipes[0].Components[0][n];
            }
            if (Current != Step.Bottom && Current != Step.Top) return false;
            int layer = Current == Step.Bottom ? 0 : 1;
            return vessel == cup && cup.Units < 2 && i == recipes[1].Components[layer][cup.Units];
        }

        internal bool AllowMix(DrinkContainer vessel, MixMethod method) => Ready &&
            (Current == Step.Shake && vessel == shaker && method == MixMethod.Shake ||
             Current == Step.Stir && vessel == cup && method == MixMethod.Stir ||
             Current == Step.Top && vessel == cup && method == MixMethod.Shake);

        internal bool AllowTransfer(DrinkContainer from, DrinkContainer to) => Ready &&
            (Current == Step.Pour && from == shaker && to == rocks && !shaker.Capped ||
             from == cup && to == highball && (Current == Step.FirstLayer ||
             Current == Step.SecondLayer && highball.Units == 2));
        internal bool AllowIce(DrinkContainer c) => Ready &&
            (Current == Step.Ice && c == rocks || Current == Step.FinishGlass && c == highball);
        internal bool AllowGarnish(DrinkContainer c, Garnish g) => Ready &&
            (Current == Step.Cherry && c == rocks && g.color == cherry.color ||
             Current == Step.FinishGlass && c == highball && highball.Cold && g.color == lemon.color);
        internal bool AllowAdjustment(DrinkContainer c, Taste delta) => Ready && Current == Step.FinishGlass &&
            c == highball && OnSpot(c) && c.Garnish && c.Garnish.color == lemon.color && c.FinalStats + delta == game.CurrentOrder.Target;

        internal string Correction(string message = "Try the highlighted step first.")
        {
            error = message;
            errorUntil = Time.time + 2f;
            return message;
        }

        internal bool CanRing()
        {
            if (!Ready) return false;
            if (Current == Step.Give && Station.MiddleGift && Station.MiddleGift.ForSeat == 0) return true;
            var glass = Station.CoasterGlass;
            bool serving = Current == Step.Serve && glass == rocks || Current == Step.ServeLayers && glass == highball ||
                           Current == Step.Challenge && opened;
            if (serving && glass && !glass.IsEmpty && OnSpot(glass) && Finishing.Penalties(game.CurrentOrder, glass.ToServed()) == 0)
                return true;
            Correction(serving ? "Check the ticket. Only a perfect drink on the middle coaster counts." : "Finish this step before ringing.");
            BarAudio.PlayError();
            return false;
        }

        internal bool LeaveShop()
        {
            if (Finished && !leaving)
            {
                leaving = true;
                PlayerPrefs.SetInt(DoneKey, 1);
                PlayerPrefs.DeleteKey(SaveKey);
                PlayerPrefs.Save();
                if (DrinkGame.HasCheckpoint) SceneManager.LoadSceneAsync("MainMenu");
                else
                {
                    MainMenu.RememberView(view);
                    DrinkGame.PrepareStory(false);
                    SceneManager.LoadSceneAsync("MoonlitBar_VR", LoadSceneMode.Single);
                }
                return false;
            }
            if (Current != Step.Buy || !game.GiftWaiting(0)) return false;
            Advance();
            return true;
        }

        void Advance()
        {
            Current++;
            opened = false;
            gaze = errorUntil = hintUntil = 0;
            since = Time.time;
            successUntil = since + 1f;
            PlayerPrefs.SetInt(SaveKey, (int)Current);
            PlayerPrefs.Save();
        }

        bool LookingAt(Transform t)
        {
            if (Vector3.Angle(view.transform.forward, t.position - view.transform.position) < 14f) gaze += Time.deltaTime;
            else gaze = 0;
            return gaze >= 0.55f;
        }

        void Update()
        {
            if (!game || leaving) return;
            if (!view) view = Camera.main;
            if (!view) return;
            if (game.ServedCount > DrinksDone)
            {
                Advance();
                if (Current == Step.Challenge) cup.Clear();
                PropRespawn.ResetAll();
            }
            if (game.Phase == DrinkGame.Visit.DayOver)
            {
                marker.suppress = prompt.suppress = true;
                focus = destination = null;
                if (!Shop.Busy && Shop.Current == DayBreak.Page.Store && Current == Step.Store) Advance();
                if (!Shop.Busy && Shop.Current == DayBreak.Page.Summary && Current == Step.Buy) Shop.OpenStore();
                return;
            }
            prompt.suppress = false;
            if (Ready && Current == Step.Give && game.Seats[0].GotGift) Advance();
            if (Finished && Time.time - since > 3f) { game.EndDayNow(); return; }
            string text = Ready ? Lesson() : GuideTo(DrinksDone == 0 ? "Welcome to Day 0. Wait for your guest." :
                ReturningWithGift ? "Your guest is coming back for the gift." : "Perfect drink! Wait for the next order.");
            Show(text);
        }

        string Lesson()
        {
            var guest = game.Seats[0];
            switch (Current)
            {
                case Step.Wave:
                    if (guest.WavedThisVisit) Advance();
                    return GuideTo("Wave an empty hand side to side at shoulder height.", guest.Body);
                case Step.Ticket:
                    if (LookingAt(guest.Ticket.transform)) Advance();
                    return GuideTo("Look at the order ticket on the rail.", guest.Ticket);
                case Step.Catalogue:
                    if (LookingAt(book.OrderButtonObject)) Advance();
                    return GuideTo("Turn around. Find the Drink Catalogue.", book.OrderButtonObject);
                case Step.Order:
                case Step.SecondOrder:
                    if (opened) Advance();
                    return GuideTo("Poke Order to find " + game.CurrentOrder.Name + ".", book.OrderButtonObject);
                case Step.Glass:
                    if (rocks.IsHeld) Advance();
                    return GuideTo("Grab the Rocks glass. Pinch or use grip.", rocks);
                case Step.Bottle:
                    var bottle = Bottle(0, 0);
                    if (bottle.GetComponent<XRGrabInteractable>().isSelected) Advance();
                    return GuideTo("Set the glass down. Grab Whiskey.", bottle);
                case Step.Whiskey:
                    if (shaker.PartCount == 1) Advance();
                    return GuideTo("Tip Whiskey over the Shake Mixer once.", bottles[IngredientId.Whiskey], shaker);
                case Step.Cola:
                    if (shaker.PartCount == 2) Advance();
                    return GuideTo("Add one pour of Cola to the shaker.", bottles[IngredientId.Cola], shaker);
                case Step.Cap:
                    if (shaker.Capped) Advance();
                    return GuideTo("Release the cap over the shaker's mouth.", lid, shaker);
                case Step.Shake:
                    if (!shaker.Capped) return GuideTo("Replace the cap before shaking.", lid, shaker);
                    if (shaker.PartCount == 1 && shaker.Units == 2) Advance();
                    return GuideTo("Different densities: shake briskly back and forth.", shaker);
                case Step.Uncap:
                    if (!shaker.Capped) Advance();
                    return GuideTo("Grab the cap to remove it.", lid);
                case Step.Pour:
                    if (rocks.Units == 2 && rocks.Method == PrepMethod.Mixed) Advance();
                    return GuideTo("Pour the shaker into the Rocks glass.", shaker, rocks);
                case Step.Ice:
                    if (rocks.Cold) Advance();
                    return Ice(rocks);
                case Step.Cherry:
                    if (rocks.Garnish && rocks.Garnish.color == cherry.color) Advance();
                    return GuideTo("Release the cherry at the rim.", cherry, rocks);
                case Step.Coaster:
                    if (OnSpot(rocks)) Advance();
                    return Place(rocks);
                case Step.Serve:
                case Step.ServeLayers:
                    var drink = Current == Step.Serve ? rocks : highball;
                    return OnSpot(drink) ? GuideTo("Perfect match! Press the bell to serve.", Station.Bell) : Place(drink);
                case Step.Bottom:
                    if (cup.PartCount == 2) { Advance(); return GuideTo("Both ingredients are in."); }
                    return AddToCup(0);
                case Step.Stir:
                    if (cup.PartCount == 1 && cup.Units == 2) Advance();
                    return GuideTo("Equal densities: swirl the spoon inside the Stir Cup.", spoon, cup);
                case Step.FirstLayer:
                    if (highball.Units == 2 && cup.IsEmpty) Advance();
                    return GuideTo(highball.Units == 0 ? "Pour the Stir Cup into the Highball." :
                        "Tilt upright, then pour again to finish the bottom layer.", cup, highball);
                case Step.Top:
                    if (cup.Units < 2) return AddToCup(1);
                    if (cup.PartCount == 1) Advance();
                    return GuideTo("Different densities: shake the Stir Cup. No cap needed.", cup);
                case Step.SecondLayer:
                    if (highball.Units == 3) Advance();
                    return GuideTo("Pour once into the Highball for the top layer.", cup, highball);
                case Step.FinishGlass:
                    if (!highball.Cold) return Ice(highball);
                    if (!highball.Garnish) return GuideTo("Release a lemon at the rim.", lemon, highball);
                    if (!OnSpot(highball)) return Place(highball);
                    if (highball.FinalStats == game.CurrentOrder.Target) Advance();
                    return GuideTo("One point sweeter: press + Sweet on the serve panel.", sweetButton);
                case Step.Challenge:
                    if (!opened) return GuideTo("Solo order: use Order in the catalogue for Sweet Thunder.");
                    return GuideTo(Time.time - since > 30f || Time.time < hintUntil ? "Bourbon + Cola. Shake, Martini, ice, cherry. Reset retries." :
                        "Make Sweet Thunder. Middle coaster, then bell. Reset to retry.");
                case Step.Collect:
                    var gift = GiftItem.All.FirstOrDefault(g => g && g.ForSeat == 0);
                    if (gift && gift.IsHeld) Advance();
                    return GuideTo("Grab the gift under the catalogue behind you.", gift);
                case Step.Give:
                    return Station.MiddleGift ? GuideTo("Ring the bell to hand over the gift.", Station.Bell) :
                        GuideTo("Release the gift on the middle coaster.", GiftItem.All.FirstOrDefault(), Station.ServeSpot);
                default: return GuideTo("Well done! Three perfect drinks and a happy guest.");
            }
        }

        string AddToCup(int layer)
        {
            var b = Bottle(layer, cup.Units);
            return GuideTo($"Pour {b.Ingredient.DisplayName} into the Stir Cup.", b, cup);
        }

        string Place(DrinkContainer glass) => GuideTo("Release the glass on the middle coaster.", glass, Station.ServeSpot);
        string Ice(DrinkContainer glass) => GuideTo("Dip the scoop in the ice well, then touch the glass.", scoop, glass);
        string GuideTo(string text, Component source = null, Component target = null)
        {
            focus = source ? source.transform : null;
            destination = target ? target.transform : null;
            return text;
        }

        internal void AddHighlights(HashSet<XRBaseInteractable> items)
        {
            if (!Ready) return;
            items.RemoveWhere(item => !CanSelect(item.transform));
            if (focus && focus.TryGetComponent<XRBaseInteractable>(out var a)) items.Add(a);
            if (destination && destination.TryGetComponent<XRBaseInteractable>(out var b)) items.Add(b);
        }

        void Show(string text)
        {
            var head = view.transform;
            Vector3 at = head.position + head.forward * 0.95f + head.up * 0.27f;
            anchor.position = placed ? Vector3.Lerp(anchor.position, at, 1f - Mathf.Exp(-8f * Time.deltaTime)) : at;
            placed = true;
            marker.suppress = !destination || !Ready;
            if (!marker.suppress)
            {
                var point = destination.TryGetComponent<DrinkContainer>(out var container)
                    ? container.OpeningWorld : destination.position;
                markerAnchor.position = point + Vector3.up * (0.12f + 0.012f * Mathf.Sin(Time.time * 4f));
            }
            string extra = "";
            if (focus && Ready)
            {
                var target = destination && focus.TryGetComponent<XRGrabInteractable>(out var grab) && grab.isSelected ? destination : focus;
                var dir = head.InverseTransformPoint(target.position).normalized;
                if (dir.z < 0.73f)
                    extra = dir.z < -0.65f ? "Turn around" : Mathf.Abs(dir.x) > Mathf.Abs(dir.y)
                        ? (dir.x > 0 ? "Right  >>" : "<<  Left") : (dir.y > 0 ? "Look up" : "Look down");
            }
            if (Time.time < errorUntil) extra = $"<color=#FF9585>{error}</color>";
            else if (Ready && Current != Step.Challenge && (Time.time - since > 15f || Time.time < hintUntil) && extra == "")
                extra = Current switch
                {
                    Step.Wave => "Keep your hand empty. Swing from left to right several times.",
                    Step.Ticket or Step.Catalogue => "Keep the target in the centre of your view for a moment.",
                    Step.Order or Step.SecondOrder => "Use your fingertip to press the button on the board.",
                    Step.Stir => "Keep the spoon tip inside while making small circles.",
                    Step.Shake or Step.Top when focus == shaker.transform || focus == cup.transform => "Reverse direction six times in 1.5 seconds.",
                    Step.FinishGlass when focus == sweetButton => "Look for the plus beside the Sweet bar on the serve panel.",
                    _ => Time.time - since > 30f ? "Lost a prop? Press Reset to bring it back." : "Follow the gold outline. Aim and grip to reach."
                };
            string color = Time.time < successUntil ? "#98F8B5" : "#FFE699";
            string next = $"<color={color}><b>DAY 0    /    TRAINING     {(int)Current} / 30</b></color>\n{text}";
            if (extra != "") next += $"\n<size=80%>{extra}</size>";
            if (next != previous) { prompt.Flash(next, GameVisuals.Ink, float.PositiveInfinity); previous = next; }
        }
    }
}
