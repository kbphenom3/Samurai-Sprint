using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>Hover and click sounds for any Selectable (button, toggle, slider, dropdown), for the mouse
    /// and for controller / keyboard navigation (select = hover, submit = click).</summary>
    public class UISound : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        ISelectHandler, IDeselectHandler, ISubmitHandler
    {
        [SerializeField] string hoverSound = "hover";
        [SerializeField] string clickSound = "click";

        Selectable selectable;

        float targetScale = 1f;
        Vector3 baseScale;
        bool animating;
        bool scaleOnHover = true;   // only touch the scale while a hover/press animation runs

        void Awake()
        {
            selectable = GetComponent<Selectable>();
            baseScale = transform.localScale;
            // paint swatches show the selection by their scale, so they don't punch
            scaleOnHover = !(name.StartsWith("Swatch") || name.StartsWith("Rim"));
        }

        void OnDisable()
        {
            if (animating) transform.localScale = baseScale;
            targetScale = 1f;
            animating = false;
        }

        void Update()
        {
            if (!animating) return;
            float s = transform.localScale.x / Mathf.Max(0.0001f, baseScale.x);
            s = Mathf.Lerp(s, targetScale, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            transform.localScale = baseScale * s;
            if (Mathf.Abs(s - targetScale) < 0.002f) { transform.localScale = baseScale * targetScale; animating = targetScale != 1f; }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!scaleOnHover) return;
            targetScale = 1f;
            animating = true;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (selectable == null || selectable.interactable)
            {
                Sfx.Play(hoverSound, 0.6f);
                if (scaleOnHover)
                {
                    baseScale = animating ? baseScale : transform.localScale;
                    targetScale = 1.06f;
                    animating = true;
                }
            }
        }

        // controller / keyboard focus behaves like hover, Submit like a click
        public void OnSelect(BaseEventData eventData)
        {
            if (eventData is PointerEventData) return;   // a mouse click also selects: that's not navigation
            OnPointerEnter(null);
        }

        public void OnDeselect(BaseEventData eventData) => OnPointerExit(null);

        public void OnSubmit(BaseEventData eventData) => OnPointerClick(null);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (selectable == null || selectable.interactable)
            {
                Sfx.Play(clickSound);
                if (scaleOnHover)
                {
                    transform.localScale = baseScale * 0.94f;   // press punch, eases back
                    animating = true;
                }
            }
            else Sfx.Play("error", 0.7f);
        }
    }
}
