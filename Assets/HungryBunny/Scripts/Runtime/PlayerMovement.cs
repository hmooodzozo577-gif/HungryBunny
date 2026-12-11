using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Keyboard movement for Mochi (WASD / arrow keys) on a CharacterController.
    /// Moves 2.86 tiles per second (one hop per tile). A small corner assist pulls Mochi towards the
    /// centre line of the corridor so turns at junctions feel forgiving.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMovement : MonoBehaviour
    {
        public float speed = G.MochiSpeed;
        public float turnSpeed = 900f;
        public bool inputEnabled;
        public bool animate = true;

        // Used by the automatic playtest bot; when set it replaces the keyboard.
        public bool useExternalInput;
        public Vector2 externalInput;

        public ClipPlayer anim;
        public bool Moving { get; private set; }

        CharacterController cc;
        Vector3 lastPos;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            cc.radius = 0.3f;
            cc.height = 0.7f;
            cc.center = new Vector3(0f, 0.35f, 0f);
            cc.skinWidth = 0.02f;
            cc.stepOffset = 0.05f;
            cc.minMoveDistance = 0f;
        }

        public void Teleport(Vector3 pos, float yaw)
        {
            bool was = cc.enabled;
            cc.enabled = false;
            transform.position = new Vector3(pos.x, 0f, pos.z);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            cc.enabled = was;
            lastPos = transform.position;
        }

        void Update()
        {
            Vector2 input = Vector2.zero;
            if (inputEnabled)
            {
                input = useExternalInput ? externalInput : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            }
            Vector3 dir = new Vector3(input.x, 0f, input.y);
            if (dir.sqrMagnitude > 1f) dir.Normalize();

            Vector3 move = dir * speed * Time.deltaTime;
            Vector3 pos = transform.position;
            if (dir.sqrMagnitude > 0.01f)
            {
                float assist = speed * 0.9f * Time.deltaTime;
                bool diagonal = Mathf.Abs(dir.x) > 0.01f && Mathf.Abs(dir.z) > 0.01f;
                if (!diagonal)
                {
                    if (Mathf.Abs(dir.x) > 0.01f) move.z += Mathf.Clamp(Mathf.Round(pos.z) - pos.z, -assist, assist);
                    else move.x += Mathf.Clamp(Mathf.Round(pos.x) - pos.x, -assist, assist);
                }
                Quaternion want = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
            }
            if (cc.enabled && move.sqrMagnitude > 0f) cc.Move(move);

            Vector3 now = transform.position;
            float moved = (now - lastPos).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            lastPos = now;
            Moving = dir.sqrMagnitude > 0.01f && moved > 0.4f;

            if (animate && anim != null && inputEnabled)
            {
                if (Moving) anim.Play("hop_run");
                else anim.Play("idle");
            }
        }
    }
}
