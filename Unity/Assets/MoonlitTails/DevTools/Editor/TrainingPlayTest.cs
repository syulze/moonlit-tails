using System;
using System.Collections;
using System.Linq;
using MoonlitTails.Drinks;
using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;
using Step = MoonlitTails.Gameplay.BartenderTraining.Step;

namespace MoonlitTails.EditorTools
{
    // Unity -batchmode -nographics -projectPath Unity -executeMethod MoonlitTails.EditorTools.TrainingPlayTest.RunBatch
    [InitializeOnLoad]
    public static class TrainingPlayTest
    {
        const string Key = "Moonlit.TrainingTest";
        static IEnumerator run;
        static double deadline;
        static int frame;
        static string lastAction;
        static BartenderTraining lesson;
        static DrinkGame game;

        static TrainingPlayTest()
        {
            if (SessionState.GetBool(Key, false)) Hook();
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run the training test in batch mode.");
            PlayerPrefs.DeleteKey("TrainingTest.Step");
            PlayerPrefs.DeleteKey("TrainingTest.Done");
            PlayerPrefs.DeleteKey("TrainingTest.Story");
            EditorSceneManager.OpenScene(HeadlessRun.Root + "/Scenes/MainMenu.unity");
            SessionState.SetBool(Key, true);
            Hook();
            EditorApplication.EnterPlaymode();
        }

        static void Hook()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            deadline = EditorApplication.timeSinceStartup + 140;
        }

        static void Loaded(Scene scene, LoadSceneMode mode) => HeadlessRun.SwitchOffSimulator("Training test");

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline)
                    throw new Exception($"Training timeout after {lastAction}: {lesson?.Current}, {game?.Phase}");
                if (!EditorApplication.isPlaying || frame == Time.frameCount) return;
                frame = Time.frameCount;
                run ??= Steps();
                if (run.MoveNext()) return;
                Debug.Log("[Moonlit] Training test passed: Day 0 through Day 1.");
                Finish(true);
            }
            catch (Exception e) { Debug.LogException(e); Finish(false); }
        }

        static void Finish(bool ok)
        {
            SessionState.SetBool(Key, false);
            EditorApplication.update -= Tick;
            SceneManager.sceneLoaded -= Loaded;
            HeadlessRun.End(true, ok);
        }

        static void Check(bool success, string action)
        {
            if (!success) throw new Exception($"Training {lesson?.Current}: {action}");
        }

        static XRBaseInteractable Option(MainMenu menu, string name, string page = "Play options") =>
            menu.choices.transform.parent.Find(page + "/" + name).GetComponent<XRBaseInteractable>();

        static void Press(XRBaseInteractable button)
        {
            lastAction = button.transform.parent.name + " / " + button.name;
            Debug.Log("[Moonlit] Menu test: " + lastAction);
            Check(button.isActiveAndEnabled && button.GetComponent<Collider>().enabled, button.name + " disabled");
            Check(button.GetComponentInChildren<SpriteRenderer>().sprite, button.name + " missing icon");
            button.selectEntered.Invoke(new SelectEnterEventArgs());
        }

        static void PressHome()
        {
            var home = Object.FindFirstObjectByType<HandHomeButton>();
            Check(home && home.GetComponent<SpriteRenderer>().sprite, "Home sprite");
            var bones = home.transform.parent.GetComponentsInChildren<Transform>(true);
            Check(home.GetComponent<SpriteRenderer>().enabled, "No Home anchor: " + string.Join("; ",
                bones.Where(t => t.name == "L_Wrist" || t.name == "L_IndexProximal" || t.name == "L_LittleProximal")
                    .Select(t => $"{t.name} parent={t.parent.name} active={t.gameObject.activeInHierarchy} pos={t.position:F3}")));
            var p = home.transform.position;
            home.Poke(p - home.transform.forward * 0.03f);
            home.Poke(p);
        }

        static IEnumerator Steps()
        {
            var menu = Object.FindFirstObjectByType<MainMenu>();
            while (!menu) { yield return null; menu = Object.FindFirstObjectByType<MainMenu>(); }
            while (!menu.Ready) yield return null;
            var eye = menu.seatedEyePose.position;
            var facing = menu.seatedEyePose.forward;
            Check(Vector3.Distance(eye, new Vector3(0, 1.67f, -0.1f)) < 0.001f &&
                Vector3.Dot(facing, Vector3.back) > 0.999f, "menu eye pose");
            Check(Vector3.Dot(facing, (menu.choices.transform.position - eye).normalized) > 0.98f, "monitor direction");
            Press(menu.play);
            while (!menu.Ready) yield return null;
            Check(!Option(menu, "Continue").enabled, "continue without save");
            Press(Option(menu, "Back"));
            while (!menu.Ready) yield return null;
            Press(menu.play);
            while (!menu.Ready) yield return null;
            Press(Option(menu, "New Game"));
            while (!(game = Object.FindFirstObjectByType<DrinkGame>()) || game.Seats.Count == 0) yield return null;
            lesson = BartenderTraining.Active;
            Time.timeScale = 3;
            var book = Object.FindFirstObjectByType<DrinkCatalogue>();
            var testHand = new GameObject("Test hand");
            testHand.AddComponent<SphereCollider>().isTrigger = true;
            var hand = testHand.AddComponent<XRDirectInteractor>();
            var shaker = DrinkContainer.All.First(c => c.kind == ContainerKind.ShakeMixer);
            var cup = DrinkContainer.All.First(c => c.kind == ContainerKind.StirCup);
            var cap = Object.FindFirstObjectByType<ContainerCap>();
            var rocks = Near("Rocks");
            var highball = Near("Highball");
            var martini = Near("Martini");
            var cherry = Object.FindObjectsByType<Garnish>(FindObjectsSortMode.None).First(g => g.color == "Cherry");
            var lemon = Object.FindObjectsByType<Garnish>(FindObjectsSortMode.None).First(g => g.color == "Lemon");
            var whiskey = Object.FindObjectsByType<IngredientSource>(FindObjectsSortMode.None)
                .OrderBy(b => (b.transform.position - shaker.transform.position).sqrMagnitude).First(b => b.Id == IngredientId.Whiskey);
            var shop = game.DayBreakScreen;
            var station = game.Station;
            DrinkContainer Near(string name) => DrinkContainer.All.Where(c => c.variant == name)
                .OrderBy(c => (c.transform.position - shaker.transform.position).sqrMagnitude).First();
            void Grab(Component c) => hand.StartManualInteraction((IXRSelectInteractable)c.GetComponent<XRGrabInteractable>());
            void Add(DrinkContainer c, Ingredient i) => Check(c.ReceiveIngredient(i, out var msg), msg);
            void Pour(DrinkContainer a, DrinkContainer b) => Check(a.PourInto(b, out var msg), msg);
            void Look(Transform t) => Camera.main.transform.LookAt(t);
            while (game.Phase != DrinkGame.Visit.AtBar) yield return null;
            Check(Vector3.Distance(Camera.main.transform.position, eye) < 0.002f &&
                Vector3.Dot(Camera.main.transform.forward, facing) > 0.999f, "menu-to-bar camera alignment");
            var home = Object.FindFirstObjectByType<HandHomeButton>();
            Check(home && home.GetComponent<SpriteRenderer>().sprite, "Home sprite loaded in the bar");
            if (!home.GetComponent<SpriteRenderer>().enabled)
            {
                home.transform.parent.Find("Camera Offset/Left Controller").gameObject.SetActive(true);
                yield return null;
                if (!home.GetComponent<SpriteRenderer>().enabled) PressHome();
            }
            Check(game.DayNumber == 0 && !game.HasStory, "story running in training");
            Check(!shaker.ReceiveIngredient(Ingredients.Whiskey, out _), "premature pour");
            station.Serve();
            Check(game.ServedCount == 0, "early bell");
            game.WaveBack(0);
            yield return null;
            while (lesson.Current == Step.Ticket) { Look(game.Seats[0].Ticket.transform); yield return null; }
            while (lesson.Current == Step.Catalogue) { Look(book.OrderButtonObject); yield return null; }
            Check(lesson.Current == Step.Order && book.JumpToCurrentOrder(), "order button");
            yield return null;
            Grab(rocks);
            yield return null;
            hand.EndManualInteraction();
            yield return null;
            Grab(whiskey);
            yield return null;
            hand.EndManualInteraction();
            Check(!shaker.ReceiveIngredient(Ingredients.Cola, out _), "wrong ingredient");
            Add(shaker, Ingredients.Whiskey);
            yield return null;
            Add(shaker, Ingredients.Cola);
            yield return null;
            cap.PutOn(shaker);
            yield return null;
            shaker.TryMix(MixMethod.Shake);
            yield return null;
            cap.TakeOff();
            yield return null;
            Check(!shaker.PourInto(highball, out _), "wrong glass");
            Pour(shaker, rocks);
            yield return null;
            Check(rocks.AddIce(out _), "ice");
            yield return null;
            rocks.AttachGarnish(lemon);
            Check(!rocks.Garnish, "wrong fruit");
            rocks.AttachGarnish(cherry);
            yield return null;
            station.TrySnap(rocks, 0);
            yield return null;
            station.Serve();
            Check(game.ServedCount == 1, "first drink");
            while (game.Phase != DrinkGame.Visit.AtBar) yield return null;
            Check(book.JumpToCurrentOrder(), "second recipe");
            yield return null;
            Add(cup, Ingredients.Bourbon);
            Add(cup, Ingredients.TonicWater);
            yield return null;
            cup.TryMix(MixMethod.Shake);
            Check(cup.PartCount == 2, "wrong method");
            cup.TryMix(MixMethod.Stir);
            yield return null;
            Pour(cup, highball);
            Pour(cup, highball);
            yield return null;
            Add(cup, Ingredients.Bourbon);
            Add(cup, Ingredients.OrangePeel);
            cup.TryMix(MixMethod.Shake);
            yield return null;
            Pour(cup, highball);
            yield return null;
            highball.AddIce(out _);
            highball.AttachGarnish(lemon);
            station.TrySnap(highball, 0);
            station.Serve();
            Check(game.ServedCount == 1, "partial payout was accepted");
            Check(!highball.TryAdjust(new Taste(1, 0, 0), out _), "wrong adjustment");
            Check(highball.TryAdjust(new Taste(0, 1, 0), out _), "sweet adjustment");
            yield return null;
            station.Serve();
            Check(game.ServedCount == 2, "layered drink");
            while (game.Phase != DrinkGame.Visit.AtBar) yield return null;
            Check(book.JumpToCurrentOrder(), "solo recipe");
            Add(shaker, Ingredients.Bourbon);
            Add(shaker, Ingredients.Cola);
            cap.PutOn(shaker);
            shaker.TryMix(MixMethod.Shake);
            cap.TakeOff();
            Pour(shaker, martini);
            station.TrySnap(martini, 0);
            station.Serve();
            Check(game.ServedCount == 2, "imperfect solo order");
            martini.AddIce(out _);
            martini.AttachGarnish(cherry);
            station.Serve();
            Check(game.ServedCount == 3, "solo order");
            while (shop.Busy || shop.Current != DayBreak.Page.Summary) yield return null;
            shop.NextDay();
            Check(!shop.Busy, "store skipped");
            shop.OpenStore();
            yield return null;
            Check(shop.Buy(0), "buy gift");
            shop.NextDay();
            while (game.Phase != DrinkGame.Visit.AtBar) yield return null;
            var gift = game.Shelf.OnShelf[0];
            Grab(gift);
            yield return null;
            hand.EndManualInteraction();
            yield return null;
            Check(station.PlaceGift(gift, 0), "gift placement");
            station.Serve();
            Check(game.Seats[0].GotGift, "gift delivery");
            while (shop.Busy || shop.Current != DayBreak.Page.Summary) yield return null;
            shop.NextDay();
            while (BartenderTraining.Active) yield return null;
            while (!(game = Object.FindFirstObjectByType<DrinkGame>()) || game.Seats.Count == 0) yield return null;
            Check(BartenderTraining.Completed && game.DayNumber == 1 && game.Money == 0 && game.ServedCount == 0 &&
                game.HasStory && !game.GiftWaiting(0), "Day 1 isolation");
            while (game.CurrentOrder == null) yield return null;
            var order = game.CurrentOrder;
            Check(game.TryServe(new ServedDrink { Stats = order.Target, Method = order.Method, GlassVariant = order.GlassVariant,
                Cold = order.Cold, Color = order.Color }, out _), "first story order");
            int money = game.Money;
            Object.FindFirstObjectByType<HandHomeButton>().transform.parent.Find("Camera Offset/Left Controller").gameObject.SetActive(true);
            yield return null;
            PressHome();
            while (!(menu = Object.FindFirstObjectByType<MainMenu>())) yield return null;
            while (!menu.Ready) yield return null;
            Press(menu.play);
            while (!menu.Ready) yield return null;
            Press(Option(menu, "Continue"));
            while (!(game = Object.FindFirstObjectByType<DrinkGame>()) || game.Seats.Count == 0) yield return null;
            Check(game.ServedCount == 1 && game.Money == money && game.DayNumber == 1, "story checkpoint");
            SceneManager.LoadScene("MainMenu");
            while (!(menu = Object.FindFirstObjectByType<MainMenu>())) yield return null;
            while (!menu.Ready) yield return null;
            Press(menu.play);
            while (!menu.Ready) yield return null;
            Press(Option(menu, "New Game"));
            while (!menu.Ready) yield return null;
            Press(Option(menu, "Back", "Replace save"));
            while (!menu.Ready) yield return null;
            Check(DrinkGame.HasCheckpoint, "cancelled replacement erased save");
            PlayerPrefs.SetInt("TrainingTest.Step", (int)Step.ServeLayers);
            Press(Option(menu, "Back"));
            while (!menu.Ready) yield return null;
            Check(menu.tutorial.isActiveAndEnabled && menu.tutorial.GetComponent<Collider>().enabled, "tutorial button disabled");
            Press(menu.tutorial);
            while (!(lesson = BartenderTraining.Active)) yield return null;
            while (!(game = Object.FindFirstObjectByType<DrinkGame>()) || game.Phase != DrinkGame.Visit.AtBar) yield return null;
            var restored = game.Station.CoasterGlass;
            Check(lesson.Current == Step.ServeLayers && game.ServedCount == 1 && restored &&
                Finishing.Penalties(game.CurrentOrder, restored.ToServed()) == 0, "resume layered drink");
            Object.FindFirstObjectByType<HandHomeButton>().transform.parent.Find("Camera Offset/Left Controller").gameObject.SetActive(true);
            yield return null;
            PressHome();
            while (!(menu = Object.FindFirstObjectByType<MainMenu>())) yield return null;
            Check(DrinkGame.HasCheckpoint && BartenderTraining.InProgress, "Home lost a checkpoint");
            PlayerPrefs.DeleteKey("TrainingTest.Step");
            PlayerPrefs.DeleteKey("TrainingTest.Done");
            PlayerPrefs.DeleteKey("TrainingTest.Story");
        }
    }
}
