using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MoonlitTails.Gameplay
{
    /// <summary>A fingertip-only Home control. No physics collider to catch bottles or far rays.</summary>
    [DefaultExecutionOrder(100)]
    public sealed class HandHomeButton : MonoBehaviour
    {
        const float Radius = 0.0225f;
        readonly List<(Transform wrist, Transform index, Transform little)> left = new();
        readonly List<Transform> rightTips = new();
        PlayerHands hands;
        SpriteRenderer face;
        Transform wrist;
        bool armed, loading;

        internal static void Create(PlayerHands hands)
        {
            var rig = FindFirstObjectByType<XROrigin>();
            if (!rig) return;
            var go = new GameObject("Left hand - Home");
            go.transform.SetParent(rig.transform, false);
            var home = go.AddComponent<HandHomeButton>();
            home.hands = hands;
            home.face = go.AddComponent<SpriteRenderer>();
            home.face.sprite = Resources.Load<Sprite>("Moonlit/HandHome");
            home.face.enabled = false;

            // Both the tracked hand meshes and ControllerHandVisual use these joints.
            foreach (var bone in rig.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "R_IndexTip") home.rightTips.Add(bone);
                if (bone.name != "L_Wrist") continue;
                Transform index = null, little = null;
                foreach (var joint in bone.GetComponentsInChildren<Transform>(true))
                {
                    if (joint.name == "L_IndexProximal") index = joint;
                    if (joint.name == "L_LittleProximal") little = joint;
                }
                if (index && little) home.left.Add((bone, index, little));
            }
        }

        void LateUpdate()
        {
            if (loading) return;
            face.enabled = FollowHand();
            hands.Tick(Time.time);
            if (!face.enabled || !hands.Right.Tracked || hands.Right.Holding)
            {
                armed = false;
                face.color = Color.white;
                return;
            }
            // Use the visible fingertip even when a controller drives the hand.
            foreach (var tip in rightTips)
                if (tip && tip.gameObject.activeInHierarchy) { Poke(tip.position); return; }
            Poke(hands.Right.Tip);
        }

        bool FollowHand()
        {
            foreach (var hand in left)
            {
                if (!hand.wrist || !hand.wrist.gameObject.activeInHierarchy) continue;
                var knuckles = (hand.index.position + hand.little.position) * 0.5f;
                var along = knuckles - hand.wrist.position;
                var back = Vector3.Cross(along, hand.index.position - hand.little.position).normalized;
                if (back == Vector3.zero) continue;
                if (wrist != hand.wrist) { wrist = hand.wrist; armed = false; }
                transform.SetPositionAndRotation(wrist.position + along * 0.46f + back * 0.026f,
                    Quaternion.LookRotation(-back, along));
                return true;
            }
            return false;
        }

        // Arm in front of the face, then cross the surface. Passing below the
        // left palm or brushing the edge while mixing cannot trigger a press.
        public void Poke(Vector3 fingertip)
        {
            if (loading || !face.enabled) return;
            var p = transform.InverseTransformPoint(fingertip);
            float height = -p.z;
            if (p.x * p.x + p.y * p.y > Radius * Radius || height > 0.045f || height < -0.012f)
                armed = false;
            else if (height >= 0.015f) armed = true;
            else if (armed && height <= 0.006f) StartCoroutine(ReturnHome());
            face.color = armed ? new Color(0.65f, 1f, 0.95f) : Color.white;
        }

        IEnumerator ReturnHome()
        {
            loading = true;
            transform.localScale = Vector3.one * 0.85f;
            BarAudio.PlayClick();
            yield return new WaitForSecondsRealtime(0.1f);
            // The story and training already save at their own safe checkpoints.
            SceneManager.LoadSceneAsync("MainMenu", LoadSceneMode.Single);
        }
    }
}
