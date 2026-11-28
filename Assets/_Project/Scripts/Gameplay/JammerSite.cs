using UnityEngine;

namespace ChokeHold.Gameplay
{
    /// <summary>
    /// Zona unui obiectiv (A sau B): camera in care sta Signal Jammer-ul. Volumul se foloseste pentru callout-uri,
    /// pentru Pressure State si ca sa stim in ce site e un jammer.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class JammerSite : MonoBehaviour
    {
        [SerializeField] private string siteId = "A";

        public string SiteId => siteId;

        public bool Contains(Vector3 position)
        {
            return GetComponent<BoxCollider>().bounds.Contains(position);
        }

        public bool IsPlayerInside(FpsController player)
        {
            // Verificare directa pe volum: evenimentele de trigger pot rata iesirea la respawn.
            return player != null && Contains(player.transform.position + Vector3.up);
        }

        private void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void Awake()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void OnDrawGizmos()
        {
            BoxCollider box = GetComponent<BoxCollider>();

            if (box == null)
            {
                return;
            }

            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.8f, 0.1f, 0.15f);
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = new Color(1f, 0.8f, 0.1f, 0.9f);
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
