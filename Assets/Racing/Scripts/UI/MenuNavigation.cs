using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Racing
{
    /// <summary>
    /// Controller (and keyboard) menu navigation on every screen. The Input System UI module already
    /// moves between buttons with the D-pad / left stick / arrow keys and presses with A / Enter –
    /// it just needs something selected. This keeps a sensible button focused whenever you're
    /// navigating that way (and moves focus into a panel that just opened), and maps B / Esc to the
    /// screen's BACK button. The mouse keeps working as before.
    /// </summary>
    public class MenuNavigation : MonoBehaviour
    {
        static MenuNavigation instance;
        bool padMode;   // last input came from a controller / navigation keys (not the mouse)
        float lastStick;
        Outline ring;            // the focus ring drawn on the selected control
        GameObject ringOwner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("MenuNavigation");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MenuNavigation>();
        }

        void Update()
        {
            var es = EventSystem.current;
            if (es == null) return;
            var pad = Gamepad.current;
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            bool padInput = false;
            if (pad != null)
            {
                Vector2 v = pad.leftStick.ReadValue() + pad.dpad.ReadValue();
                float m = v.magnitude;
                if (m > 0.5f && lastStick <= 0.5f) padInput = true;
                lastStick = m;
                if (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame) padInput = true;
            }
            if (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame ||
                               kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                padInput = true;
            if (padInput) padMode = true;
            if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 4f || mouse.leftButton.wasPressedThisFrame)) padMode = false;

            bool racing = RaceController.Current != null && RaceController.Current.State == RaceState.Racing;
            if (racing) { Ring(null); return; }   // driving: the controller drives the car

            var sel = es.currentSelectedGameObject;
            bool valid = sel != null && sel.activeInHierarchy && sel.TryGetComponent(out Selectable s) && s.IsInteractable();
            if (padMode && !valid)
            {
                var best = Best();
                if (best != null) es.SetSelectedGameObject(best.gameObject);
            }

            var now = es.currentSelectedGameObject;
            Ring(padMode && now != null && now.activeInHierarchy ? now : null);

            // B (and Esc outside races) = the screen's Back button
            bool cancel = pad != null && pad.buttonEast.wasPressedThisFrame;
            if (RaceController.Current == null && kb != null && kb.escapeKey.wasPressedThisFrame) cancel = true;
            if (cancel)
            {
                var back = FindBack();
                if (back != null) { back.onClick.Invoke(); Sfx.Play("click"); es.SetSelectedGameObject(null); }
            }
        }

        /// <summary>Bright pulsing outline around the focused control, so it's obvious where you are.</summary>
        void Ring(GameObject target)
        {
            if (target != ringOwner)
            {
                if (ring != null) Destroy(ring);
                ring = null;
                ringOwner = target;
                if (target != null && target.GetComponent<Graphic>() != null)
                {
                    ring = target.AddComponent<Outline>();
                    ring.useGraphicAlpha = false;
                }
            }
            if (ring != null)
            {
                float p = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
                ring.effectColor = new Color(1f, 0.85f, 0.25f, p);
                ring.effectDistance = new Vector2(4f, -4f);
            }
        }

        static readonly List<Selectable> buf = new List<Selectable>();

        /// <summary>The top-left interactable control on screen (newest panels first).</summary>
        static Selectable Best()
        {
            Selectable best = null;
            float bestScore = float.MinValue;
            foreach (var s in Selectable.allSelectablesArray)
            {
                if (s == null || !s.IsInteractable() || !s.gameObject.activeInHierarchy) continue;
                if (s is Scrollbar) continue;
                var canvas = s.GetComponentInParent<Canvas>();
                if (canvas == null || !canvas.enabled) continue;
                var rt = s.transform as RectTransform;
                if (rt == null) continue;
                Vector3 p = rt.position;
                float score = p.y * 1f - p.x * 0.25f + canvas.sortingOrder * 10000f;
                if (s.name.StartsWith("Swatch") || s.name.StartsWith("Rim")) score -= 5000f;   // prefer real buttons
                if (score > bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        static Button FindBack()
        {
            Button found = null;
            int order = int.MinValue;
            foreach (var s in Selectable.allSelectablesArray)
            {
                if (!(s is Button b) || !b.IsInteractable() || !b.gameObject.activeInHierarchy) continue;
                string n = b.name.ToLowerInvariant();
                if (!n.Contains("back") && !n.Contains("resume")) continue;
                var canvas = b.GetComponentInParent<Canvas>();
                int o = canvas != null ? canvas.sortingOrder : 0;
                if (n.Contains("back")) o += 1;   // Back over Resume when both are open (pause → settings)
                if (o > order) { order = o; found = b; }
            }
            return found;
        }
    }
}
