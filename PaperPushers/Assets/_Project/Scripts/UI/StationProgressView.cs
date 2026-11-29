using PaperPushers.Tasks;
using UnityEngine;

namespace PaperPushers.UI
{
    /// <summary>
    /// Floating label + bar above a <see cref="TaskStation"/>, visible to everyone while a task is in progress.
    /// Turns (yaw only) to face the camera.
    /// </summary>
    public class StationProgressView : MonoBehaviour
    {
        [SerializeField] private TaskStation station;
        [SerializeField] private GameObject root;
        [SerializeField] private TextMesh label;
        [SerializeField] private Transform fill;
        [SerializeField] private float barWidth = 1f;

        private void OnEnable()
        {
            if (station != null)
                station.DisplayChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            if (station != null)
                station.DisplayChanged -= Refresh;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam == null || root == null || !root.activeSelf)
                return;
            Vector3 toCam = cam.transform.position - root.transform.position;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.001f)
                root.transform.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
        }

        private void Refresh()
        {
            if (station == null || root == null)
                return;
            bool active = !string.IsNullOrEmpty(station.TaskName) && (station.Progress01 > 0f || station.WorkerCount > 0);
            root.SetActive(active);
            if (!active)
                return;

            float p = Mathf.Clamp01(station.Progress01);
            if (label != null)
                label.text = $"{station.TaskName}  {Mathf.RoundToInt(p * 100f)}%";
            if (fill != null)
            {
                Vector3 s = fill.localScale;
                s.x = Mathf.Max(0.001f, barWidth * p);
                fill.localScale = s;
                Vector3 pos = fill.localPosition;
                pos.x = -barWidth * 0.5f + s.x * 0.5f;
                fill.localPosition = pos;
            }
        }
    }
}
