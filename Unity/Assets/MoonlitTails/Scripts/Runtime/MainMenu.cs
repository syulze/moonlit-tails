using System;
using System.Collections;
using MoonlitTails.Gameplay;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails
{
    public sealed class MainMenu : MonoBehaviour
    {
        public XROrigin origin;
        public Transform seatedEyePose;
        public GameObject choices;
        public GameObject confirmation;
        public XRBaseInteractable play, tutorial, quit, cancel, confirmQuit;
        public Sprite continueIcon, newGameIcon, backIcon, replaceTitle;

        GameObject playOptions, replace;
        bool busy = true, hasStory, hasTraining;
        public bool Ready => !busy;
        static Pose? incomingView;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetView() => incomingView = null;

        IEnumerator Start()
        {
            hasStory = DrinkGame.HasCheckpoint;
            hasTraining = !BartenderTraining.Completed && BartenderTraining.InProgress;
            BuildPlayOptions();
            Bind(play, () => Show(playOptions));
            Bind(tutorial, () => Enter("BartenderTraining"));
            Bind(quit, () => Show(confirmation));
            Bind(cancel, () => Show(choices));
            Bind(confirmQuit, Exit);

            yield return Align(origin, new Pose(seatedEyePose.position, seatedEyePose.rotation));
            busy = false;
        }

        void BuildPlayOptions()
        {
            playOptions = Page("Play options");
            Instantiate(choices.transform.Find("Wordmark"), playOptions.transform, false);
            var resume = Option(playOptions, "Continue", continueIcon, -0.21f, () =>
            {
                if (hasStory) StartStory(true);
                else Enter("BartenderTraining");
            });
            if (!hasStory && !hasTraining)
            {
                resume.GetComponentInChildren<SpriteRenderer>(true).color = new Color(0.52f, 0.53f, 0.62f, 0.68f);
                resume.GetComponent<Collider>().enabled = false;
                resume.enabled = false;
            }
            Option(playOptions, "New Game", newGameIcon, 0, () =>
            {
                if (hasStory || hasTraining) Show(replace);
                else NewGame();
            });
            Option(playOptions, "Back", backIcon, 0.21f, () => Show(choices));

            replace = Page("Replace save");
            var title = Instantiate(confirmation.transform.Find("Question"), replace.transform, false);
            title.GetComponent<SpriteRenderer>().sprite = replaceTitle;
            Option(replace, "Back", backIcon, -0.11f, () => Show(playOptions));
            Option(replace, "New Game", newGameIcon, 0.11f, NewGame);
        }

        GameObject Page(string label)
        {
            var page = new GameObject(label);
            page.SetActive(false);
            page.transform.SetParent(choices.transform.parent, false);
            return page;
        }

        XRBaseInteractable Option(GameObject page, string label, Sprite icon, float x, Action action)
        {
            var button = Instantiate(play, page.transform, false);
            button.name = label;
            var pos = play.transform.localPosition;
            button.transform.localPosition = new Vector3(x, pos.y, pos.z);
            button.GetComponentInChildren<SpriteRenderer>(true).sprite = icon;
            Bind(button, action);
            return button;
        }

        void NewGame()
        {
            if (BartenderTraining.Completed) StartStory(false);
            else
            {
                BartenderTraining.Restart();
                Enter("BartenderTraining");
            }
        }

        void StartStory(bool resume)
        {
            DrinkGame.PrepareStory(resume);
            Enter("MoonlitBar_VR");
        }

        void Enter(string scene)
        {
            RememberView(origin.Camera);
            SceneManager.LoadSceneAsync(scene);
        }

        // XROrigin can recenter when a new scene starts. Carry the actual head
        // position and yaw through that reset, including a lean to poke the screen.
        internal static void RememberView(Camera camera)
        {
            if (camera) incomingView = new Pose(camera.transform.position, camera.transform.rotation);
        }

        internal static void RestoreView(DrinkGame bar)
        {
            if (!incomingView.HasValue) return;
            var pose = incomingView.Value;
            incomingView = null;
            var rig = FindFirstObjectByType<XROrigin>();
            if (rig) bar.StartCoroutine(Align(rig, pose));
        }

        static IEnumerator Align(XROrigin rig, Pose pose)
        {
            yield return null;
            var timeout = Time.realtimeSinceStartup + 3f;
            while (XRSettings.isDeviceActive && Time.realtimeSinceStartup < timeout)
            {
                var headset = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (headset.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked) break;
                yield return null;
            }
            yield return null;
            var forward = Vector3.ProjectOnPlane(pose.forward, Vector3.up);
            if (forward.sqrMagnitude > 0.001f) rig.MatchOriginUpCameraForward(Vector3.up, forward.normalized);
            rig.MoveCameraToWorldLocation(pose.position);
        }

        void Bind(XRBaseInteractable button, Action action)
        {
            var face = button.GetComponentInChildren<SpriteRenderer>(true).transform;
            button.firstHoverEntered.AddListener(_ => face.localScale = Vector3.one * 1.1f);
            button.lastHoverExited.AddListener(_ => face.localScale = Vector3.one);
            button.selectEntered.AddListener(_ =>
            {
                if (!busy && button.isActiveAndEnabled)
                {
                    face.localScale = Vector3.one;
                    StartCoroutine(Press(action));
                }
            });
        }

        IEnumerator Press(Action action)
        {
            busy = true;
            // Finish XR selection before disabling the current set of interactables.
            yield return null;
            action();
        }

        void Show(GameObject page)
        {
            choices.SetActive(page == choices);
            confirmation.SetActive(page == confirmation);
            playOptions.SetActive(page == playOptions);
            replace.SetActive(page == replace);
            StartCoroutine(Rearm());
        }

        IEnumerator Rearm()
        {
            // A finger still pressing Play must not also select the next page.
            yield return new WaitForSecondsRealtime(0.25f);
            busy = false;
        }

        static void Exit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
