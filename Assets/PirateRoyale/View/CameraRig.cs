using UnityEngine;

namespace PirateRoyale.View
{
    /// <summary>Tilt (2.5D battle) and Top camera toggle with smooth transition + shake.</summary>
    public class CameraRig : MonoBehaviour
    {
        public Camera Cam;
        public bool TopMode { get; private set; }
        private float _shake;
        private Vector3 _fromPos, _toPos, _lookFrom, _lookTo;
        private float _fovFrom, _fovTo, _transT = 1f;
        private const float TransDur = 0.45f;

        private static readonly Vector3 TiltPos = new Vector3(0f, 13f, -11.5f);
        private static readonly Vector3 TiltLook = new Vector3(0f, 0f, 0.6f);
        private static readonly Vector3 TopPos = new Vector3(0f, 18.5f, -0.6f);
        private static readonly Vector3 TopLook = new Vector3(0f, 0f, 0.2f);

        // Vertical FOV per mode. Tilt was 60 (zoomed in a little to 55,
        // ~11% larger on screen); lower = more zoom.
        private const float TiltFov = 55f;
        private const float TopFov = 52f;

        private void Awake()
        {
            if (Cam == null) Cam = GetComponent<Camera>();
            snapTo(false);
        }

        private void snapTo(bool top)
        {
            TopMode = top;
            transform.position = top ? TopPos : TiltPos;
            transform.LookAt(top ? TopLook : TiltLook);
            if (Cam != null) Cam.fieldOfView = top ? TopFov : TiltFov;
            _fromPos = _toPos = transform.position;
            _lookFrom = _lookTo = top ? TopLook : TiltLook;
            _fovFrom = _fovTo = Cam != null ? Cam.fieldOfView : TiltFov;
            _transT = 1f;
        }

        public void Toggle()
        {
            bool top = !TopMode;
            TopMode = top;
            _fromPos = transform.position; _toPos = top ? TopPos : TiltPos;
            _lookFrom = CurrentLookTarget(); _lookTo = top ? TopLook : TiltLook;
            _fovFrom = Cam != null ? Cam.fieldOfView : TiltFov; _fovTo = top ? TopFov : TiltFov;
            _transT = 0f;
        }

        private Vector3 CurrentLookTarget()
        {
            // approximate current look point from camera forward
            return transform.position + transform.forward * 10f;
        }

        public void AddShake(float amount) => _shake = Mathf.Max(_shake, amount);

        private void Update()
        {
            Vector3 basePos;
            Vector3 look;
            if (_transT < 1f)
            {
                _transT = Mathf.Min(1f, _transT + Time.deltaTime / TransDur);
                float t = _transT * _transT * (3f - 2f * _transT);
                basePos = Vector3.Lerp(_fromPos, _toPos, t);
                look = Vector3.Lerp(_lookFrom, _lookTo, t);
                if (Cam != null) Cam.fieldOfView = Mathf.Lerp(_fovFrom, _fovTo, t);
            }
            else { basePos = _toPos; look = _lookTo; }
            transform.position = basePos;
            if (_shake > 0.001f)
            {
                _shake = Mathf.Max(0f, _shake - Time.deltaTime * 1.8f);
                transform.position += new Vector3((Random.value - 0.5f) * _shake * 0.12f, (Random.value - 0.5f) * _shake * 0.12f, 0f);
            }
            transform.LookAt(look);
        }
    }
}
