using System;
using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Sits on the carrot (CarrotTarget). When Mochi's CharacterController enters the trigger
    /// the win state starts (OnReached). MazeManager also keeps a distance check as a fallback.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class FinishTrigger : MonoBehaviour
    {
        public Action OnReached;
        bool fired;

        void Awake()
        {
            var b = GetComponent<BoxCollider>();
            b.isTrigger = true;
            b.size = new Vector3(0.5f, 1f, 0.5f);
            b.center = new Vector3(0f, 0.4f, 0f);
            var rb = GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        public void ResetTrigger() { fired = false; }

        public void Fire()
        {
            if (fired) return;
            fired = true;
            if (OnReached != null) OnReached();
        }

        void OnTriggerEnter(Collider other)
        {
            if (other.GetComponent<PlayerMovement>() != null) Fire();
        }
    }
}
