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

        private void Awake()
        {
            currentHealth = maximumHealth;
        }

        public void TakeDamage(float damage)
        {
            if (isDead || Invulnerable || damage <= 0f)
            {
                return;
            }

            if (Router != null && Router.Route(this, damage))
            {
                return;
            }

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
            if (isDead || Invulnerable || damage <= 0f)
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
