using UnityEngine;

namespace Racing
{
    /// <summary>
    /// A trigger box across the track. Make it a child of the CheckpointManager.
    /// Order = order in the hierarchy; the FIRST child is the start/finish line.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class Checkpoint : MonoBehaviour
    {
        public int Index { get; private set; }
        CheckpointManager manager;

        public void Init(CheckpointManager owner, int index)
        {
            manager = owner;
            Index = index;
            GetComponent<Collider>().isTrigger = true;
        }

        void Reset()
        {
            var box = GetComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(20f, 6f, 1f);
            box.center = new Vector3(0f, 3f, 0f);
        }

        void OnTriggerEnter(Collider other)
        {
            if (manager == null) return;
            var racer = other.GetComponentInParent<Racer>();
            if (racer != null) manager.OnCheckpointHit(racer, this);
        }

        void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider>();
            if (box == null) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            bool isStart = transform.GetSiblingIndex() == 0;
            Gizmos.color = isStart ? new Color(0.2f, 1f, 0.3f, 0.35f) : new Color(1f, 0.85f, 0.1f, 0.25f);
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = Color.blue;   // arrow showing the driving direction (local +Z)
            Gizmos.DrawLine(box.center, box.center + Vector3.forward * 4f);
        }
    }
}
