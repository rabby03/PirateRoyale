using UnityEngine;

namespace PirateRoyale.View
{
    [RequireComponent(typeof(WaterSurfaceController))]
    public sealed class UnderwaterCaustics : MonoBehaviour
    {
        public bool underwaterEnabled = true;
        [Range(0f, 2f)] public float intensity = 0.28f;
        public Color tint = new Color(0.03f, 0.25f, 0.3f, 0.28f);
        private Material _material;
        private WaterSurfaceController _water;
        private void Awake()
        {
            _water = GetComponent<WaterSurfaceController>();
            Shader shader = Shader.Find("Hidden/PirateRoyale/UnderwaterCaustics");
            if (shader != null) _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        private void OnRenderObject()
        {
            if (_water == null || !underwaterEnabled || !_water.underwaterEnabled || _material == null || Camera.current == null) return;
            bool profileEnabled = _water.profile == null || _water.profile.underwaterEnabled;
            if (!profileEnabled) return;
            if (Camera.current.transform.position.y >= _water.GetSurfaceHeight(Camera.current.transform.position)) return;
            _material.SetColor("_Tint", tint); _material.SetFloat("_Intensity", intensity); _material.SetFloat("_TimeSeed", Time.time);
            _material.SetPass(0); GL.PushMatrix(); GL.LoadOrtho(); GL.Begin(GL.QUADS);
            GL.Vertex3(0f, 0f, 0f); GL.Vertex3(1f, 0f, 0f); GL.Vertex3(1f, 1f, 0f); GL.Vertex3(0f, 1f, 0f);
            GL.End(); GL.PopMatrix();
        }
    }
}
