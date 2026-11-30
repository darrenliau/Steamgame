using UnityEngine;

namespace PaperPushers.UI
{
    /// <summary>
    /// A dark plate behind a name tag so white names stay readable against light walls and signs (PLAN P7.3).
    /// Resizes to the text whenever it changes.
    /// </summary>
    public class NameTagPlate : MonoBehaviour
    {
        [SerializeField] private TextMesh text;
        [SerializeField] private Transform plate;
        [SerializeField] private Vector2 padding = new Vector2(0.12f, 0.06f);

        private string _shown;
        private Vector3 _size = new Vector3(-1f, -1f, -1f);

        public Vector3 PlateSize => plate != null ? plate.localScale : Vector3.zero;

        private void LateUpdate()
        {
            if (text == null || plate == null)
                return;
            // The text mesh is rebuilt lazily, so follow its bounds rather than just the string.
            var r = text.GetComponent<MeshRenderer>();
            Bounds b = r != null ? r.localBounds : new Bounds(Vector3.zero, Vector3.one * 0.3f);
            if (text.text == _shown && b.size == _size)
                return;
            _shown = text.text;
            _size = b.size;
            bool empty = string.IsNullOrEmpty(_shown);
            plate.gameObject.SetActive(!empty);
            if (empty)
                return;
            plate.localPosition = new Vector3(b.center.x, b.center.y, 0.02f);
            plate.localScale = new Vector3(b.size.x + padding.x, b.size.y + padding.y, 1f);
        }
    }
}
