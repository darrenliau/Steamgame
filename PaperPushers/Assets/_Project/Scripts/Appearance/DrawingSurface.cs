using UnityEngine;
using UnityEngine.EventSystems;

namespace PaperPushers.Appearance
{
    /// <summary>The paintable area: turns mouse presses/drags on the RawImage into pen strokes.</summary>
    public class DrawingSurface : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        [SerializeField] private DrawingScreen screen;

        public void OnPointerDown(PointerEventData e)
        {
            if (TryUv(e, out Vector2 uv))
                screen.PenDown(uv);
        }

        public void OnDrag(PointerEventData e)
        {
            if (TryUv(e, out Vector2 uv))
                screen.PenMove(uv);
        }

        private bool TryUv(PointerEventData e, out Vector2 uv)
        {
            var rect = (RectTransform)transform;
            uv = default;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, e.position, e.pressEventCamera, out Vector2 local))
                return false;
            Rect r = rect.rect;
            uv = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);
            return true;
        }
    }
}
