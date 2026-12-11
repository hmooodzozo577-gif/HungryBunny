using UnityEngine;

namespace HungryBunny
{
    /// <summary>
    /// Fixed orthographic camera. Default view is pure top-down (position 0,20,0 and rotation 90,0,0,
    /// ortho size 8.4 as in lighting.json) showing the whole maze.
    /// Optional extras: T blends to a 65 degree tilt view; Z or the mouse wheel zooms in on Mochi
    /// (the camera then follows Mochi smoothly), and zooming out returns to the full maze view.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class MazeCamera : MonoBehaviour
    {
        public bool tilt;
        public float orthoSize = 8.4f;
        public float distance = 20f;

        [Header("Zoom (optional player feature)")]
        public Transform followTarget;      // Mochi
        public float zoomedSize = 3.6f;     // orthographic size used by the Z key
        public float minSize = 2.4f;        // closest the mouse wheel can go
        public float wheelStep = 0.6f;      // size change per mouse wheel notch
        public bool zoomAllowed = true;     // false on the title screen and during a hedge shift

        /// <summary>Close-up used by the video recorder and screenshot tools. sizeOverride &lt;= 0 means normal framing.</summary>
        public float sizeOverride;
        public Vector3 focus;

        Camera cam;
        float blend;
        float shakeAmp, shakeDur, shakeT;
        float userSize = -1f;               // wanted orthographic size while zoomed; <= 0 means full view
        float curSize = -1f;
        Vector3 curFocus;

        public bool Zoomed { get { return userSize > 0f; } }

        // Script execution order is not guaranteed (GameBootstrap may call us before our own Awake in a player),
        // so every entry point makes sure the camera is initialised first.
        void EnsureInit()
        {
            if (cam != null) return;
            cam = GetComponent<Camera>();
            cam.orthographic = true;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 60f;
            cam.clearFlags = CameraClearFlags.SolidColor;
        }

        float FullSize()
        {
            float aspect = Mathf.Max(0.5f, cam.aspect);
            return Mathf.Max(orthoSize, 13.4f / aspect);
        }

        void Awake()
        {
            EnsureInit();
            Apply();
        }

        public void SetTilt(bool value, bool immediate = false)
        {
            EnsureInit();
            tilt = value;
            if (immediate) { blend = tilt ? 1f : 0f; Apply(); }
        }

        /// <summary>Turns the zoom on (zoomedSize) or off (full maze view).</summary>
        public void SetZoomed(bool on)
        {
            userSize = on ? zoomedSize : -1f;
        }

        /// <summary>Screen shake in tiles. It never rotates the camera.</summary>
        public void Shake(float amplitude, float duration)
        {
            shakeAmp = amplitude;
            shakeDur = duration;
            shakeT = 0f;
        }

        public void SetBackground(Color c)
        {
            EnsureInit();
            cam.backgroundColor = c;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.T)) tilt = !tilt;
            if (!zoomAllowed) return;
            EnsureInit();
            if (Input.GetKeyDown(KeyCode.Z)) userSize = userSize > 0f ? -1f : zoomedSize;
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                float full = FullSize();
                float cur = userSize > 0f ? userSize : full;
                cur -= wheel * wheelStep;           // wheel up = zoom in
                userSize = cur >= full - 0.05f ? -1f : Mathf.Max(minSize, cur);
            }
        }

        void LateUpdate()
        {
            EnsureInit();
            blend = Mathf.MoveTowards(blend, tilt ? 1f : 0f, Time.unscaledDeltaTime * 3f);
            float full = FullSize();
            if (curSize < 0f) curSize = full;
            float targetSize = zoomAllowed && userSize > 0f ? userSize : full;
            float k = 1f - Mathf.Exp(-7f * Time.unscaledDeltaTime);
            curSize = Mathf.Lerp(curSize, targetSize, k);
            // the closer the zoom, the more the camera follows Mochi (nothing at full view, fully below size 4)
            float weight = Mathf.Clamp01((full - curSize) / Mathf.Max(0.1f, full - 4f));
            Vector3 want = Vector3.zero;
            if (followTarget != null) want = new Vector3(followTarget.position.x, 0f, followTarget.position.z) * weight;
            curFocus = Vector3.Lerp(curFocus, want, 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime));
            Apply();
        }

        void Apply()
        {
            EnsureInit();
            float size = sizeOverride > 0f ? sizeOverride : (curSize > 0f ? curSize : FullSize());
            Vector3 center = sizeOverride > 0f ? focus : curFocus;
            cam.orthographicSize = size;
            float e = Mathf.SmoothStep(0f, 1f, blend);
            float pitch = Mathf.Lerp(90f, 65f, e);
            Quaternion rot = Quaternion.Euler(pitch, 0f, 0f);
            Vector3 pos = center - (rot * Vector3.forward) * distance;
            if (shakeAmp > 0f)
            {
                shakeT += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(1f - shakeT / Mathf.Max(0.01f, shakeDur));
                if (k <= 0f) shakeAmp = 0f;
                else
                {
                    float s = Mathf.Sin(shakeT * 25f * Mathf.PI * 2f);
                    float c = Mathf.Cos(shakeT * 31f * Mathf.PI * 2f);
                    pos += new Vector3(s, 0f, c) * shakeAmp * k;
                }
            }
            transform.SetPositionAndRotation(pos, rot);
        }
    }
}
