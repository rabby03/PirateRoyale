using UnityEngine;

namespace PirateRoyale.View
{
    /// <summary>
    /// Scene-dressing floater (debris, buoys). Uses the same dynamic buoyancy
    /// body as unit hulls: spring-damper points against the animated surface
    /// with inertia, so it bobs, overshoots and rolls in other objects'
    /// wake waves instead of kinematically tracking the surface.
    /// </summary>
    public sealed class WaterFloat : MonoBehaviour
    {
        public WaterSurfaceController water;
        public Transform[] buoyancyPoints;
        [Range(0f, 1f)] public float positionResponse = 0.8f;
        [Range(0f, 1f)] public float rotationResponse = 0.65f;
        public float waterlineOffset;
        public float wakeRadius = 0.35f;
        public float wakeStrength = 0.8f;

        private readonly ShipFloatBody _body = new ShipFloatBody();
        private readonly float[] _along = new float[6];
        private readonly float[] _across = new float[6];
        private readonly float[] _heights = new float[6];
        private readonly float[] _velY = new float[6];
        private Vector3 _lastPosition;
        private float _wakeTimer;
        private float _prevYawDeg;

        private void Start()
        {
            if (water == null) water = FindFirstObjectByType<WaterSurfaceController>();
            _lastPosition = transform.position;
            _prevYawDeg = transform.eulerAngles.y;
        }

        private void LateUpdate()
        {
            if (water == null || water.IsExcluded(transform.position)) return;

            int n = 0;
            if (buoyancyPoints != null)
            {
                for (int i = 0; i < buoyancyPoints.Length && i < 6; i++)
                {
                    Transform pt = buoyancyPoints[i];
                    if (pt == null || water.IsExcluded(pt.position)) continue;
                    Vector3 local = transform.InverseTransformPoint(pt.position);
                    _along[n] = local.z;
                    _across[n] = local.x;
                    _heights[n] = water.GetSurfaceHeight(pt.position);
                    _velY[n] = water.GetSurfaceVelocityY(pt.position);
                    n++;
                }
            }
            if (n == 0)
            {
                _along[0] = 0f; _across[0] = 0f;
                _heights[0] = water.GetSurfaceHeight(transform.position);
                _velY[0] = water.GetSurfaceVelocityY(transform.position);
                n = 1;
            }

            float hBow = 0f, hStern = 0f, aBow = float.NegativeInfinity, aStern = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                if (_along[i] > aBow) { aBow = _along[i]; hBow = _heights[i]; }
                if (_along[i] < aStern) { aStern = _along[i]; hStern = _heights[i]; }
            }
            float slope = (aBow - aStern) > 0.01f ? (hBow - hStern) / (aBow - aStern) : 0f;

            ShipFloatParams p = ShipFloatParams.ForClass(ShipFloatClass.SmallShip);
            p.HeaveHz *= 0.4f + positionResponse;
            p.PitchHz *= 0.4f + rotationResponse;
            p.RollHz *= 0.4f + rotationResponse;
            p.FreeboardOffset = waterlineOffset;
            p.SurfStrength *= water.SurfStrength;

            float dt = Time.deltaTime > 0f ? Time.deltaTime : 0.016f;
            float yawDeg = transform.eulerAngles.y;
            float yawRate = Mathf.Clamp(
                Mathf.DeltaAngle(_prevYawDeg, yawDeg) * Mathf.Deg2Rad / dt, -3f, 3f);
            _prevYawDeg = yawDeg;

            _body.Step(dt, _along, _across, _heights, _velY, n,
                slope, 0f, 0f, yawRate, p);

            Vector3 pos = transform.position;
            pos.y = _body.HeaveY;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(-_body.PitchDeg, yawDeg, -_body.RollDeg);

            // Wake only on real horizontal travel (not bobbing), throttled.
            _wakeTimer -= Time.deltaTime;
            Vector3 flatDelta = pos - _lastPosition; flatDelta.y = 0f;
            if (_wakeTimer <= 0f && flatDelta.sqrMagnitude > 0.0004f)
            {
                water.EmitWake(pos, wakeRadius, wakeStrength);
                _wakeTimer = 0.12f;
            }
            _lastPosition = pos;
        }
    }
}
