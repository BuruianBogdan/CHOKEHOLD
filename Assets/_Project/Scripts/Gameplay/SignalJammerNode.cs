using UnityEngine;

namespace ChokeHold.Gameplay
{
    public enum JammerState
    {
        Idle,        // asteapta: lumina verde, slaba
        Activating,  // un atacator il porneste: lumina ambra, pulseaza
        Active,      // blocheaza semnalul: lumina rosie, clipeste tot mai repede
        Disabling,   // un aparator il opreste: rosu si ambra alternativ
        Disabled,    // oprit de aparatori: verde
        Overloaded   // a rezistat pana la capat: rosu fix
    }

    /// <summary>
    /// Signal Jammer-ul fizic dintr-un site (pe instanta prefab-ului Signal_Jammer). Starea o decide
    /// SignalJammerController; nodul doar o arata (lumina de stare deasupra coloanei cu antene).
    /// </summary>
    public class SignalJammerNode : MonoBehaviour
    {
        private static readonly Color IdleColor = new Color(0.35f, 1f, 0.45f);
        private static readonly Color AmberColor = new Color(1f, 0.62f, 0.12f);
        private static readonly Color AlarmColor = new Color(1f, 0.12f, 0.08f);

        [SerializeField] private string siteId = "A";
        [Tooltip("Inaltimea luminii de stare, deasupra coloanei cu antene.")]
        [SerializeField] private float lightHeight = 1.7f;

        private Light statusLight;
        private float blink;

        public string SiteId => siteId;
        public JammerState State { get; private set; }

        /// <summary>0..1 cat a ramas din timer (doar in Active), ca lumina sa clipeasca mai repede spre final.</summary>
        public float Urgency { get; set; }

        /// <summary>Punctul de interactiune: centrul jammer-ului, la nivelul podelei.</summary>
        public Vector3 Position => transform.position;

        private void Awake()
        {
            GameObject go = new GameObject("JammerStatusLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, lightHeight, 0f);
            statusLight = go.AddComponent<Light>();
            statusLight.type = LightType.Point;
            statusLight.range = 5f;
            statusLight.shadows = LightShadows.None;
            SetState(JammerState.Idle);
        }

        public void SetState(JammerState state)
        {
            State = state;
            blink = 0f;
        }

        private void Update()
        {
            blink += Time.deltaTime;

            switch (State)
            {
                case JammerState.Idle:
                case JammerState.Disabled:
                    Show(IdleColor, 0.6f);
                    break;

                case JammerState.Activating:
                    Show(AmberColor, 1.2f + Mathf.Sin(blink * 12f) * 0.8f);
                    break;

                case JammerState.Active:
                    // clipeste o data pe secunda la inceput, de patru ori pe secunda spre final
                    float rate = Mathf.Lerp(1f, 4f, Urgency);
                    Show(AlarmColor, Mathf.Repeat(blink * rate, 1f) < 0.5f ? 3f : 0.4f);
                    break;

                case JammerState.Disabling:
                    Show(Mathf.Repeat(blink * 3f, 1f) < 0.5f ? AlarmColor : AmberColor, 2f);
                    break;

                case JammerState.Overloaded:
                    Show(AlarmColor, 3f);
                    break;
            }
        }

        private void Show(Color color, float intensity)
        {
            statusLight.color = color;
            statusLight.intensity = intensity;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.8f, 0.3f);
        }
    }
}
