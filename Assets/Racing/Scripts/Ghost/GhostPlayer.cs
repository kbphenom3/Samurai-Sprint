using UnityEngine;

namespace Racing
{
    /// <summary>
    /// Replays the best-lap ghost. Put it on an empty object whose child is a copy of the car
    /// model with a transparent material and NO colliders or Rigidbody.
    /// </summary>
    public class GhostPlayer : MonoBehaviour
    {
        [Tooltip("The object that moves. Defaults to this object.")]
        [SerializeField] Transform ghostVisual;

        GhostData data;
        float clock;
        bool playing;
        Renderer[] renderers;
        Material fadeMat;          // one shared instance: faded further as you get close
        Color baseColor;
        Transform player;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public bool HasGhost => data != null && data.frames != null && data.frames.Count > 1;
        public GhostData Data => data;

        void Awake()
        {
            if (ghostVisual == null) ghostVisual = transform;
            renderers = ghostVisual.GetComponentsInChildren<Renderer>(true);
            // all ghost renderers share the builder's GhostCar material: swap in one instance we can fade
            foreach (var r in renderers)
            {
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty(BaseColorId)) continue;
                if (fadeMat == null) { fadeMat = new Material(r.sharedMaterial); baseColor = fadeMat.GetColor(BaseColorId); }
                var arr = r.sharedMaterials;
                for (int i = 0; i < arr.Length; i++) arr[i] = fadeMat;
                r.sharedMaterials = arr;
            }
            SetVisible(false);
        }

        public void SetGhost(GhostData ghost) => data = ghost;

        public void PlayFromStart()
        {
            if (!HasGhost || !SaveSystem.Settings.showGhost)
            {
                StopPlayback();
                return;
            }
            clock = 0f;
            playing = true;
            SetVisible(true);
            Apply();
        }

        public void StopPlayback()
        {
            playing = false;
            SetVisible(false);
        }

        void Update()
        {
            if (!playing) return;
            clock += Time.deltaTime;
            if (!Apply()) { StopPlayback(); return; }
            // nearly invisible when it's right on top of you, a faint outline further ahead
            if (fadeMat != null)
            {
                if (player == null) { var go = GameObject.FindWithTag("Player"); if (go != null) player = go.transform; }
                float d = player != null ? Vector3.Distance(player.position, ghostVisual.position) : 50f;
                var c = baseColor; c.a = baseColor.a * Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(3f, 15f, d));
                fadeMat.SetColor(BaseColorId, c);
            }
        }

        bool Apply()
        {
            bool more = data.Evaluate(clock, out var pos, out var rot);
            ghostVisual.SetPositionAndRotation(pos, rot);
            return more;
        }

        void SetVisible(bool visible)
        {
            if (renderers == null) return;
            foreach (var r in renderers)
                if (r != null) r.enabled = visible;
        }
    }
}
