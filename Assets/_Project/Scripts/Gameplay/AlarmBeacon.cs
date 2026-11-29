using UnityEngine;

namespace ChokeHold.Gameplay
{
    /// <summary>
    /// Girofarul de alarma de pe perete (Alarm_Beacon): doua spoturi rosii care se rotesc, o lumina rosie in jur si
    /// sirena. Il porneste PressureState cand site-ul e disputat sau cand jammer-ul e pornit.
    /// </summary>
    public class AlarmBeacon : MonoBehaviour
    {
        private static readonly Color Red = new Color(1f, 0.08f, 0.04f);
        private static AudioClip sirenClip;

        [SerializeField] private float rotationSpeed = 300f;
        [Tooltip("Centrul domului rosu, fata de originea piesei (jos, la perete).")]
        [SerializeField] private Vector3 domeOffset = new Vector3(0f, 0.3f, 0.12f);

        private Transform spinner;
        private Light[] spots;
        private Light glow;
        private AudioSource siren;
        private float level;      // 0 oprit, 1 disputat, 2 supraincarcat

        public bool On => level > 0f;

        private void Awake()
        {
            spinner = new GameObject("BeaconSpinner").transform;
            spinner.SetParent(transform, false);
            spinner.localPosition = domeOffset;

            spots = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject s = new GameObject($"BeaconSpot{i}");
                s.transform.SetParent(spinner, false);
                s.transform.localRotation = Quaternion.Euler(10f, i * 180f, 0f);
                Light l = s.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = Red;
                l.range = 14f;
                l.spotAngle = 38f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                spots[i] = l;
            }

            GameObject g = new GameObject("BeaconGlow");
            g.transform.SetParent(transform, false);
            g.transform.localPosition = domeOffset + Vector3.forward * 0.15f;
            glow = g.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = Red;
            glow.range = 4f;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;

            siren = gameObject.AddComponent<AudioSource>();
            siren.clip = SirenClip();
            siren.loop = true;
            siren.playOnAwake = false;
            siren.spatialBlend = 1f;
            siren.rolloffMode = AudioRolloffMode.Linear;
            siren.minDistance = 4f;
            siren.maxDistance = 38f;
            siren.volume = 0.35f;
        }

        /// <summary>0 = oprit, 1 = disputat (rotire normala), 2 = supraincarcat (mai repede, mai tare).</summary>
        public void SetLevel(float value)
        {
            if (Mathf.Approximately(level, value))
            {
                return;
            }

            level = value;
            if (level > 0f && !siren.isPlaying)
            {
                siren.Play();
            }
            else if (level <= 0f && siren.isPlaying)
            {
                siren.Stop();
            }
            siren.pitch = level > 1.5f ? 1.25f : 1f;
            siren.volume = level > 1.5f ? 0.5f : 0.35f;
        }

        private void Update()
        {
            float target = level > 0f ? (level > 1.5f ? 9f : 6f) : 0f;
            foreach (Light l in spots)
            {
                l.intensity = Mathf.MoveTowards(l.intensity, target, Time.deltaTime * 40f);
            }
            glow.intensity = Mathf.MoveTowards(glow.intensity, level > 0f ? 2.5f : 0f, Time.deltaTime * 15f);

            if (level > 0f)
            {
                spinner.Rotate(0f, rotationSpeed * (level > 1.5f ? 1.6f : 1f) * Time.deltaTime, 0f, Space.Self);
            }
        }

        /// <summary>Sirena facuta din cod: un ton care urca si coboara (ca o alarma industriala), 2 s, in bucla.</summary>
        private static AudioClip SirenClip()
        {
            if (sirenClip != null)
            {
                return sirenClip;
            }

            const int rate = 22050;
            const float length = 2f;
            int samples = (int)(rate * length);
            float[] data = new float[samples];
            double phase = 0;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)rate;
                float sweep = 0.5f - 0.5f * Mathf.Cos(t / length * Mathf.PI * 2f);
                float freq = Mathf.Lerp(520f, 940f, sweep);
                phase += 2.0 * Mathf.PI * freq / rate;
                // putina distorsiune (difuzor metalic), fara clic la capetele buclei
                float s = Mathf.Sin((float)phase);
                data[i] = Mathf.Clamp(s * 1.6f, -1f, 1f) * 0.6f;
            }

            sirenClip = AudioClip.Create("K17_Siren", samples, 1, rate, false);
            sirenClip.SetData(data, 0);
            return sirenClip;
        }
    }
}
