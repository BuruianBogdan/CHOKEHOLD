using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChokeHold.Gameplay
{
    /// <summary>
    /// Camera cand nu joci:
    ///  - nu exista jucator local (conectare la server, deconectare): vedere de sus peste harta;
    ///  - jucatorul local a murit: dupa 2 s urmareste un coechipier in viata (din spatele umarului).
    ///    Click stanga trece la urmatorul, click dreapta la cel dinainte. Fara coechipieri in viata ramane
    ///    privirea jucatorului mort.
    /// Sta pe obiectul "Network" (mereu activ) si porneste / opreste camera copil.
    /// </summary>
    public class SpectatorCamera : MonoBehaviour
    {
        [SerializeField] private GameObject cameraObject;
        [SerializeField] private float deathDelay = 2f;
        [SerializeField] private Vector3 shoulderOffset = new Vector3(0.45f, 1.75f, -2.6f);
        [SerializeField] private float follow = 10f;

        private Vector3 overviewPosition;
        private Quaternion overviewRotation;
        private TeamMember target;
        private TeamMember spectatingFor;
        private float diedAt = -1f;
        private Camera[] playerCameras;
        private ChokeHold.UI.CrosshairUI crosshair;
        private AudioListener playerListener;

        public TeamMember Target => target;
        public bool IsSpectating => target != null;

        private void Awake()
        {
            if (cameraObject != null)
            {
                overviewPosition = cameraObject.transform.position;
                overviewRotation = cameraObject.transform.rotation;
            }
        }

        private void LateUpdate()
        {
            if (cameraObject == null)
            {
                return;
            }

            RoundManager rounds = RoundManager.Instance;
            TeamMember local = rounds != null ? rounds.LocalPlayer : null;

            if (local == null)
            {
                StopFollowing();
                ShowOverview();
                return;
            }

            if (local.IsAlive)
            {
                diedAt = -1f;
                StopFollowing();
                cameraObject.SetActive(false);
                return;
            }

            if (diedAt < 0f)
            {
                diedAt = Time.time;
            }
            if (Time.time - diedAt < deathDelay)
            {
                return;     // cateva clipe vezi unde ai murit
            }

            List<TeamMember> candidates = Candidates(local);
            if (candidates.Count == 0)
            {
                StopFollowing();
                cameraObject.SetActive(false);
                return;
            }

            if (target == null || !target.IsAlive || !candidates.Contains(target))
            {
                target = candidates[0];
            }

            Mouse mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
            {
                int step = mouse.leftButton.wasPressedThisFrame ? 1 : -1;
                int index = (candidates.IndexOf(target) + step + candidates.Count) % candidates.Count;
                target = candidates[index];
            }

            Follow(local);
        }

        private static List<TeamMember> Candidates(TeamMember local)
        {
            List<TeamMember> list = new List<TeamMember>();
            foreach (TeamMember member in TeamMember.All)
            {
                if (member != local && member.IsAlive && member.Team == local.Team)
                {
                    list.Add(member);
                }
            }
            // oamenii inaintea tintelor de antrenament, apoi dupa nume (ordine stabila)
            list.Sort((a, b) => a.IsHuman != b.IsHuman ? (a.IsHuman ? -1 : 1) : string.CompareOrdinal(a.name, b.name));
            return list;
        }

        private void Follow(TeamMember local)
        {
            if (spectatingFor != local)
            {
                spectatingFor = local;
                playerCameras = local.GetComponentsInChildren<Camera>(true);   // camera principala si cea a mainilor
                playerListener = local.GetComponentInChildren<AudioListener>(true);
            }
            SetPlayerView(false);
            if (crosshair == null)
            {
                crosshair = FindAnyObjectByType<ChokeHold.UI.CrosshairUI>(FindObjectsInactive.Include);
            }
            if (crosshair != null)
            {
                crosshair.SetVisible(false);
            }

            bool snap = !cameraObject.activeSelf;
            cameraObject.SetActive(true);

            Transform t = target.transform;
            Vector3 wanted = t.position + t.rotation * shoulderOffset;
            Vector3 head = t.position + Vector3.up * 1.6f;

            // camera nu intra in pereti
            Vector3 toCamera = wanted - head;
            if (Physics.SphereCast(head, 0.2f, toCamera.normalized, out RaycastHit hit, toCamera.magnitude, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                wanted = head + toCamera.normalized * Mathf.Max(0.3f, hit.distance - 0.1f);
            }

            Quaternion look = Quaternion.LookRotation(head + t.forward * 8f - wanted);
            Transform cam = cameraObject.transform;
            float k = snap ? 1f : 1f - Mathf.Exp(-follow * Time.deltaTime);
            cam.SetPositionAndRotation(Vector3.Lerp(cam.position, wanted, k), Quaternion.Slerp(cam.rotation, look, k));
        }

        private void ShowOverview()
        {
            if (!cameraObject.activeSelf)
            {
                cameraObject.transform.SetPositionAndRotation(overviewPosition, overviewRotation);
                cameraObject.SetActive(true);
            }
        }

        private void StopFollowing()
        {
            if (target != null || spectatingFor != null)
            {
                SetPlayerView(true);
            }
            target = null;
            spectatingFor = null;
            playerCameras = null;
            playerListener = null;
        }

        private void SetPlayerView(bool on)
        {
            if (playerCameras != null)
            {
                foreach (Camera view in playerCameras)
                {
                    if (view != null)
                    {
                        view.enabled = on;
                    }
                }
            }
            if (playerListener != null)
            {
                playerListener.enabled = on;
            }
        }

        private void OnGUI()
        {
            if (target == null)
            {
                return;
            }

            GUIStyle style = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.UpperCenter };
            style.normal.textColor = new Color(1f, 1f, 1f, 0.9f);
            GUI.Label(new Rect(0f, Screen.height - 110f, Screen.width, 30f), $"SPECTATOR: {target.DisplayName}", style);
            style.fontSize = 14;
            style.normal.textColor = new Color(1f, 1f, 1f, 0.6f);
            GUI.Label(new Rect(0f, Screen.height - 82f, Screen.width, 24f), "click stanga / dreapta: alt coechipier", style);
        }
    }
}
