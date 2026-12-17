using Gomies.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Gomies.Performance
{
    /// <summary>
    /// Met la caméra 3D principale « au repos » tant que l'interface méta (Gomies.UI) couvre
    /// tout l'écran (fond opaque : accueil, collection, boutique, fin de partie) : rien n'est
    /// dessiné derrière (masque vide, ni ombres ni post-process), il ne reste qu'un clear.
    /// La caméra reste active (pas d'écran « No cameras rendering », CameraRig et AudioListener intacts).
    /// </summary>
    sealed class MenuCameraSleep : MonoBehaviour
    {
        Camera _cam;
        UniversalAdditionalCameraData _data;
        bool _asleep;
        int _mask;
        bool _post;
        CameraClearFlags _clear;

        void LateUpdate()
        {
            bool covered = Services.TryGet<IMenuHost>(out var menu) && menu.Visible;
            if (covered == _asleep && (!_asleep || _cam != null)) return;
            if (covered) Sleep();
            else Wake();
        }

        void Sleep()
        {
            var cam = Camera.main;
            if (cam == null) return;
            _cam = cam;
            _data = cam.GetComponent<UniversalAdditionalCameraData>();
            _mask = cam.cullingMask;
            _clear = cam.clearFlags;
            _post = _data != null && _data.renderPostProcessing;
            cam.cullingMask = 0;
            cam.clearFlags = CameraClearFlags.SolidColor;
            if (_data != null) _data.renderPostProcessing = false;
            _asleep = true;
        }

        void Wake()
        {
            if (_asleep && _cam != null)
            {
                _cam.cullingMask = _mask;
                _cam.clearFlags = _clear;
                if (_data != null) _data.renderPostProcessing = _post;
            }
            _asleep = false;
            _cam = null;
            _data = null;
        }

        void OnDisable() => Wake();
    }
}
