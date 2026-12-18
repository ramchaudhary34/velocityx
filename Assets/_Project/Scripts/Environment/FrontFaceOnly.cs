using UnityEngine;

namespace VelocityX
{
    /// <summary>
    /// Hides a world-space TextMesh when the camera is behind it. Unity's text shader draws both
    /// sides and ignores depth, so text on the far side of a sign would otherwise show through mirrored.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public class FrontFaceOnly : MonoBehaviour
    {
        Renderer r;
        void Awake() => r = GetComponent<Renderer>();

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            // A TextMesh reads correctly when seen from its -Z side.
            r.enabled = Vector3.Dot(transform.forward, cam.transform.position - transform.position) < 0f;
        }
    }
}
