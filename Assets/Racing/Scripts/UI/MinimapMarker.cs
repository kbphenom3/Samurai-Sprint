using UnityEngine;

namespace Racing
{
    /// <summary>
    /// A minimap dot that follows a car from outside its hierarchy (MVC re-layers everything
    /// inside a vehicle, which would make the dot visible to the main camera).
    /// </summary>
    public class MinimapMarker : MonoBehaviour
    {
        [SerializeField] Transform target;
        [SerializeField] float height = 80f;

        void LateUpdate()
        {
            if (target == null || !target.gameObject.activeInHierarchy) { gameObject.SetActive(false); return; }
            Vector3 p = target.position;
            transform.position = new Vector3(p.x, height, p.z);
        }
    }
}
