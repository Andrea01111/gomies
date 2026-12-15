// Marqueur d'atterrissage du joueur (fall.js marker) : anneau au sol de
// l'arène au point d'impact prévu ; doré et plus grand quand la
// trajectoire vise PILE un de ses Gomies.
using UnityEngine;

namespace Gomies.Fall
{
    public class FallMarker : MonoBehaviour
    {
        [Tooltip("Hauteur du sol de l'arène")] public float floorY = 0.06f;
        Transform _ring, _dot;
        Material _mat, _dotMat;
        float _t;

        void Awake()
        {
            _mat = FallMaterials.Glow(0x35E0FF, 0.75f, false);
            _dotMat = FallMaterials.Glow(0x35E0FF, 0.35f, false);
            _ring = Make("Ring", ProcMesh.Torus(1f, 0.08f, 6, 48), _mat);
            _dot = Make("Dot", ProcMesh.Disc(0.55f, 24), _dotMat);
            Hide();
        }

        Transform Make(string n, Mesh m, Material mat)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public void Set(Vector3 pos, float radius, Color color)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            transform.position = new Vector3(pos.x, floorY, pos.z);
            _t += Time.deltaTime;
            float pulse = 1f + Mathf.Sin(_t * 8f) * 0.06f;
            _ring.localScale = Vector3.one * radius * pulse;
            _dot.localScale = Vector3.one * radius;
            FallMaterials.SetColor(_mat, new Color(color.r, color.g, color.b, 0.75f));
            FallMaterials.SetColor(_dotMat, new Color(color.r, color.g, color.b, 0.3f));
        }

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }
    }
}
