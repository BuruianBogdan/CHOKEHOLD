using System;
using UnityEngine;

namespace ChokeHold.Gameplay
{
    public class Health : MonoBehaviour
    {
        [SerializeField] private float maximumHealth = 100f;

        [Tooltip("Tintele simple se distrug la moarte. Jucatorii si botii (TeamMember) nu - ei sunt respawnati de RoundManager.")]
        [SerializeField] private bool destroyOnDeath = true;

        private float currentHealth;
        private bool isDead;

        public float CurrentHealth => currentHealth;
        public float MaximumHealth => maximumHealth;
        public bool IsDead => isDead;

        public bool DestroyOnDeath
        {
            get => destroyOnDeath;
            set => destroyOnDeath = value;
        }

        /// <summary>Cat timp e true, obiectul nu primeste damage (ex. perete intarit).</summary>
        public bool Invulnerable { get; set; }

        public event Action<Health, float> Damaged;
        public event Action<Health> Died;

        /// <summary>
        /// In retea tot damage-ul trece pe la server: pe client cererea pleaca la server (si nu se aplica local),
        /// pe server se aplica si se trimite viata noua tuturor. Fara retea (sau pentru obiecte necunoscute
        /// retelei) Route intoarce false si damage-ul se aplica direct.
        /// </summary>
        public interface IDamageRouter
        {
            bool Route(Health target, float damage);
        }

        public static IDamageRouter Router { get; set; }

        // ------------------------------------------------------------------
        // Cine a dat lovitura (kill feed, scoreboard): cel care loveste o anunta inainte de TakeDamage
        // ------------------------------------------------------------------

        /// <summary>Atacatorul si arma loviturii care urmeaza (setate de arma, grenada, cadere).</summary>
        public static TeamMember PendingAttacker { get; private set; }
        public static string PendingWeapon { get; private set; }
        public static bool PendingHeadshot { get; private set; }

        public static void Attribute(TeamMember attacker, string weapon, bool headshot = false)
        {
            PendingAttacker = attacker;
            PendingWeapon = weapon;
            PendingHeadshot = headshot;
        }

        public static void ClearAttribution()
        {
            PendingAttacker = null;
            PendingWeapon = null;
            PendingHeadshot = false;
        }

        /// <summary>Ultima lovitura primita: de la cine, cu ce, in cap sau nu.</summary>
        public TeamMember LastAttacker { get; private set; }
        public string LastWeapon { get; private set; }
        public bool LastHeadshot { get; private set; }

        /// <summary>Serverul noteaza atacatorul unei lovituri primite din retea.</summary>
        public void NoteAttacker(TeamMember attacker, string weapon, bool headshot)
        {
            LastAttacker = attacker;
            LastWeapon = weapon;
            LastHeadshot = headshot;
        }

        private void Awake()
        {
            currentHealth = maximumHealth;
        }

        /// <summary>Regula jocului peste damage (ex. in pregatire jucatorii nu pot fi raniti). Null = orice damage.</summary>
        public static Func<Health, bool> CanBeDamaged { get; set; }

        public void TakeDamage(float damage)
        {
            if (isDead || Invulnerable || damage <= 0f || (CanBeDamaged != null && !CanBeDamaged(this)))
            {
                return;
            }

            if (Router != null && Router.Route(this, damage))
            {
                return;
            }

            NoteAttacker(PendingAttacker, PendingWeapon, PendingHeadshot);
            ApplyDamage(damage);
        }

        /// <summary>Viata stabilita de server (clientii o primesc dupa fiecare lovitura).</summary>
        public void SetFromServer(float value, float damage)
        {
            if (isDead)
            {
                return;
            }

            currentHealth = Mathf.Clamp(value, 0f, maximumHealth);
            if (damage > 0f)
            {
                Damaged?.Invoke(this, damage);
            }

            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        /// <summary>Damage aplicat aici, fara retea (serverul il foloseste dupa ce a validat cererea).</summary>
        public void ApplyDamage(float damage)
        {
            if (isDead || Invulnerable || damage <= 0f || (CanBeDamaged != null && !CanBeDamaged(this)))
            {
                return;
            }

            currentHealth = Mathf.Max(0f, currentHealth - damage);
            Debug.Log($"{gameObject.name} mai are {currentHealth} viata.");

            Damaged?.Invoke(this, damage);

            if (currentHealth <= 0f)
            {
                Die();
            }
        }

        public void ResetHealth()
        {
            currentHealth = maximumHealth;
            isDead = false;
            NoteAttacker(null, null, false);
        }

        private void Die()
        {
            isDead = true;
            Debug.Log($"{gameObject.name} a fost eliminat");

            Died?.Invoke(this);

            if (destroyOnDeath)
            {
                Destroy(gameObject);
            }
        }
    }
}
