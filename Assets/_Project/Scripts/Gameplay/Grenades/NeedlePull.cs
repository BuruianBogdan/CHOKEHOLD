using UnityEngine;

namespace ChokeHold.Gameplay.Grenades
{
    /// <summary>
    /// Dupa ce te loveste Acepini: mana de pe partea lovita urca la ochi (cat partea aia e neagra), prinde acul intre
    /// degetul mare si aratator, il trage afara exact cand vederea incepe sa revina, ti-l arata o clipa si il arunca
    /// cu un bobarnac, ca pe o scobitoare. Pe dreapta arma se lasa jos cat lucreaza mana dreapta; pe stanga ramane in
    /// mana dreapta. Doar pentru jucatorul local (are maini FP).
    /// </summary>
    public class NeedlePull : MonoBehaviour
    {
        private const float ReachTime = 0.6f;      // de la arma la ochi
        private const float PullTime = 0.55f;      // acul iese (incet, se smulge) si vine in fata
        private const float ShowTime = 0.6f;       // il tii in fata ochilor
        private const float FlickTime = 0.16f;     // bobarnacul
        private const float ReturnTime = 0.4f;     // mana inapoi pe arma
        private const float HoldTime = 1.4f;       // cat tine acul si trage de el, pe intuneric
        private const float NeedleLength = 0.075f;

        private GrenadeScreenEffects screen;
        private FirstPersonAnimator animator;
        private HitscanWeapon weapon;
        private TeamMember member;

        private bool active;
        private int side;              // 1 dreapta, -1 stanga
        private float start;           // cand incepe sa urce mana
        private float pull;            // cand iese acul (orbirea incepe sa se retraga)
        private Vector3 rest;          // varful degetelor pe arma, in spatiul camerei, la inceput
        private bool released;

        private Transform needle;
        private Vector3 needleVelocity;
        private Vector3 needleSpin;
        private float needleDie;
        private static Material needleMaterial;

        /// <summary>Pentru capturi: unde e animatia (0 = nimic, 1 urca, 2 tine, 3 scoate, 4 arata, 5 arunca, 6 revine).</summary>
        public int Stage { get; private set; }

        private void Start()
        {
            screen = GetComponent<GrenadeScreenEffects>();
            weapon = GetComponentInChildren<HitscanWeapon>(true);
            member = GetComponent<TeamMember>();
            if (screen != null)
            {
                screen.NeedleHit += OnNeedleHit;
                screen.Cleared += Cancel;
            }
        }

        private void OnDestroy()
        {
            if (screen != null)
            {
                screen.NeedleHit -= OnNeedleHit;
                screen.Cleared -= Cancel;
            }
        }

        private void OnNeedleHit(int hitSide, float duration)
        {
            Cancel();
            animator ??= GetComponentInChildren<FirstPersonAnimator>(true);
            if (animator == null || animator.Arms == null || weapon == null || weapon.ViewCamera == null)
            {
                return;
            }

            side = hitSide >= 0 ? 1 : -1;
            // acul iese cand orbirea incepe sa se retraga (ultimele 1,2 s); mana ajunge la ochi inainte
            pull = Time.time + Mathf.Max(1f, duration - 1.2f);
            start = Mathf.Max(Time.time + 0.2f, pull - ReachTime - HoldTime);
            active = true;
            released = false;
            CreateNeedle();
            animator.Arms.Posed -= HoldNeedle;
            animator.Arms.Posed += HoldNeedle;
        }

        private void Cancel()
        {
            if (active && animator != null && animator.Arms != null)
            {
                animator.Arms.SetPinch(true, false, Vector3.zero, Vector3.forward, Vector3.up);
                animator.Arms.SetPinch(false, false, Vector3.zero, Vector3.forward, Vector3.up);
                if (side > 0)
                {
                    RestoreWeapon();
                }
            }
            if (animator != null && animator.Arms != null)
            {
                animator.Arms.Posed -= HoldNeedle;
            }
            active = false;
            Stage = 0;
            if (needle != null && !released)
            {
                Destroy(needle.gameObject);
                needle = null;
            }
        }

        private void LateUpdate()
        {
            UpdateFlyingNeedle();
            if (!active)
            {
                return;
            }
            if (member != null && !member.IsAlive)
            {
                Cancel();
                return;
            }

            Transform cam = weapon.ViewCamera.transform;
            FirstPersonArms arms = animator.Arms;
            bool right = side > 0;
            float t = Time.time;

            if (t < start)
            {
                Stage = 0;
                PlaceStuckNeedle(cam);
                return;
            }

            if (Stage == 0)
            {
                // de unde porneste mana: varful degetelor ei pe arma, acum
                rest = cam.InverseTransformPoint(arms.PinchPoint(right));
                if (right)
                {
                    weapon.Holstered = true;
                    animator.Lowered = true;
                    animator.SetWeaponHidden(true);
                }
            }

            // cadrele cheie, in spatiul camerei (x spre partea lovita)
            Vector3 eye = new Vector3(0.045f * side, 0.004f, 0.05f);
            Vector3 show = new Vector3(0.02f * side, -0.075f, 0.27f);     // aproape de centru: se vede cand vederea revine
            Vector3 flick = new Vector3(0.15f * side, 0.0f, 0.33f);
            Vector3 fingersAtEye = new Vector3(-0.35f * side, 0.55f, -0.75f);
            Vector3 palmAtEye = new Vector3(-0.85f * side, -0.25f, 0.2f);
            Vector3 fingersShow = new Vector3(-0.35f * side, 0.6f, 0.7f);
            Vector3 palmShow = new Vector3(-0.9f * side, 0.1f, -0.3f);
            Vector3 fingersFlick = new Vector3(0.75f * side, 0.55f, 0.35f);
            Vector3 palmFlick = new Vector3(-0.3f * side, 0.2f, -0.9f);

            float reachEnd = start + ReachTime;
            float showStart = pull + PullTime;
            float flickStart = showStart + ShowTime;
            float flickEnd = flickStart + FlickTime;
            float end = flickEnd + ReturnTime;

            Vector3 tip, fingers, palm;
            if (t < reachEnd)
            {
                Stage = 1;
                float u = Smooth((t - start) / ReachTime);
                tip = Vector3.Lerp(rest, eye, u);
                fingers = Vector3.Slerp(new Vector3(0f, 0.3f, 1f), fingersAtEye, u);
                palm = Vector3.Slerp(new Vector3(-side, 0f, 0f), palmAtEye, u);
                PlaceStuckNeedle(cam);
            }
            else if (t < pull)
            {
                Stage = 2;
                // tine acul si trage usor (mic tremur), cat partea e neagra
                float wiggle = Mathf.Sin(t * 31f) * 0.002f;
                tip = eye + new Vector3(wiggle * side, wiggle, 0f);
                fingers = fingersAtEye;
                palm = palmAtEye;
                PlaceStuckNeedle(cam);
            }
            else if (t < showStart)
            {
                Stage = 3;
                float u = Smooth((t - pull) / PullTime);
                tip = Vector3.Lerp(eye, show, u);
                fingers = Vector3.Slerp(fingersAtEye, fingersShow, u);
                palm = Vector3.Slerp(palmAtEye, palmShow, u);
            }
            else if (t < flickStart)
            {
                Stage = 4;
                tip = show + new Vector3(0f, Mathf.Sin((t - showStart) * 9f) * 0.004f, 0f);
                fingers = fingersShow;
                palm = palmShow;
            }
            else if (t < flickEnd)
            {
                Stage = 5;
                float u = (t - flickStart) / FlickTime;
                tip = Vector3.Lerp(show, flick, u * u);
                fingers = Vector3.Slerp(fingersShow, fingersFlick, u);
                palm = Vector3.Slerp(palmShow, palmFlick, u);
                if (!released && u > 0.45f)
                {
                    ReleaseNeedle(cam);
                }
            }
            else if (t < end)
            {
                Stage = 6;
                float u = Smooth((t - flickEnd) / ReturnTime);
                tip = Vector3.Lerp(flick, rest, u);
                fingers = Vector3.Slerp(fingersFlick, new Vector3(0f, 0.3f, 1f), u);
                palm = Vector3.Slerp(palmFlick, new Vector3(-side, 0f, 0f), u);
            }
            else
            {
                Cancel();
                if (right)
                {
                    RestoreWeapon();
                }
                return;
            }

            arms.SetPinch(right, true, cam.TransformPoint(tip), cam.TransformDirection(fingers), cam.TransformDirection(palm));
        }

        /// <summary>
        /// Dupa ce mainile sunt puse pe poza cadrului (altfel acul ar sta langa degetele din cadrul trecut sau din poza de
        /// repaus): un capat ciupit intre varful degetului mare si al aratatorului, restul iese pe directia aratatorului,
        /// ca o scobitoare. Cat se smulge din ochi, se roteste din directia in care era infipt spre cea a degetelor.
        /// </summary>
        private void HoldNeedle()
        {
            if (!active || needle == null || released || Stage < 3 || weapon == null || weapon.ViewCamera == null)
            {
                return;
            }

            bool right = side > 0;
            FirstPersonArms arms = animator.Arms;
            Transform cam = weapon.ViewCamera.transform;
            Vector3 stuck = cam.TransformDirection(new Vector3(side * 0.7f, 0.1f, 0.7f)).normalized;
            float u = Smooth(Mathf.Clamp01((Time.time - pull) / PullTime));
            Vector3 along = Vector3.Slerp(stuck, arms.PinchDirection(right), u).normalized;
            // capatul ciupit e la 1 cm in spatele varfurilor, ca acul sa treaca printre ele
            Vector3 held = arms.PinchPoint(right) - along * 0.01f;
            needle.SetPositionAndRotation(held + along * (NeedleLength * 0.5f), Quaternion.FromToRotation(Vector3.up, along));
        }

        private void RestoreWeapon()
        {
            if (weapon != null)
            {
                weapon.Holstered = false;
            }
            if (animator != null)
            {
                animator.Lowered = false;
                animator.SetWeaponHidden(false);
            }
        }

        private static float Smooth(float u)
        {
            u = Mathf.Clamp01(u);
            return u * u * (3f - 2f * u);
        }

        // ------------------------------------------------------------------
        // Acul
        // ------------------------------------------------------------------

        private void CreateNeedle()
        {
            if (needle != null && !released)
            {
                Destroy(needle.gameObject);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "NeedleInEye";
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(0.0025f, NeedleLength * 0.5f, 0.0025f);
            int layer = LayerMask.NameToLayer(FirstPersonAnimator.LayerName);
            if (layer >= 0)
            {
                go.layer = layer;
            }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = NeedleMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            needle = go.transform;
            released = false;
        }

        /// <summary>Acul infipt: varful in coltul ochiului, restul iese spre partea lovita si in fata.</summary>
        private void PlaceStuckNeedle(Transform cam)
        {
            if (needle == null)
            {
                return;
            }
            Vector3 along = cam.TransformDirection(new Vector3(side * 0.7f, 0.1f, 0.7f)).normalized;
            Vector3 tipInEye = cam.TransformPoint(new Vector3(0.028f * side, 0.004f, 0.022f));
            needle.SetPositionAndRotation(tipInEye + along * (NeedleLength * 0.5f), Quaternion.FromToRotation(Vector3.up, along));
        }

        /// <summary>Bobarnacul: acul pleaca spre partea lovita, in sus si in fata, invartindu-se.</summary>
        private void ReleaseNeedle(Transform cam)
        {
            released = true;
            if (needle == null)
            {
                return;
            }
            needle.SetParent(null, true);
            needleVelocity = cam.TransformDirection(new Vector3(1.6f * side, 1.3f, 1.4f));
            needleSpin = new Vector3(Random.Range(900f, 1400f), Random.Range(-300f, 300f), Random.Range(600f, 1000f));
            needleDie = Time.time + 0.9f;
        }

        private void UpdateFlyingNeedle()
        {
            if (!released || needle == null)
            {
                return;
            }
            needleVelocity += Physics.gravity * Time.deltaTime;
            needle.position += needleVelocity * Time.deltaTime;
            needle.Rotate(needleSpin * Time.deltaTime, Space.Self);
            if (Time.time > needleDie)
            {
                Destroy(needle.gameObject);
                needle = null;
            }
        }

        private static Material NeedleMaterial()
        {
            if (needleMaterial == null)
            {
                needleMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                needleMaterial.SetColor("_BaseColor", new Color(0.78f, 0.8f, 0.84f));
                needleMaterial.SetFloat("_Metallic", 1f);
                needleMaterial.SetFloat("_Smoothness", 0.85f);
            }
            return needleMaterial;
        }
    }
}
