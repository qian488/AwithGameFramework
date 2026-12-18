using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AwithGameFrame.Unity.Presentation
{
    /// <summary>Maintains native uGUI selection within one view hierarchy. Call on the Unity main thread.</summary>
    public sealed class UnitySelectionScope
    {
        private readonly Transform root;
        private Selectable previous;

        public UnitySelectionScope(Transform root)
        {
            this.root = root != null ? root : throw new ArgumentNullException(nameof(root));
        }

        /// <summary>Gets the currently remembered selectable control if it is still active, interactable, and owned by this scope.</summary>
        public Selectable Current => IsAvailable(previous) ? previous : null;

        /// <summary>Explicitly remembers <paramref name="control"/> as the preferred restore target when it belongs to this scope.</summary>
        public void Remember(Selectable control)
        {
            if (IsAvailable(control)) previous = control;
        }

        /// <summary>Retains or restores selection, then tries the fallback and finally the first available control.</summary>
        public void Restore(EventSystem events, Selectable fallback = null, bool reset = false)
        {
            if (reset) previous = null;
            if (events == null || root == null) return;

            GameObject selected = events.currentSelectedGameObject;
            var current = selected == null ? null : selected.GetComponent<Selectable>();
            if (!reset && IsAvailable(current))
            {
                previous = current;
                return;
            }

            if (!IsAvailable(previous))
                previous = IsAvailable(fallback) ? fallback : root.GetComponentsInChildren<Selectable>().FirstOrDefault(IsAvailable);

            if (previous != null) SetSelection(events, previous.gameObject);
            else if (Owns(selected)) SetSelection(events, null);
        }

        /// <summary>Remembers and releases any selection owned by this hierarchy.</summary>
        public void Release(EventSystem events)
        {
            if (events == null || !Owns(events.currentSelectedGameObject)) return;
            var current = events.currentSelectedGameObject.GetComponent<Selectable>();
            if (IsAvailable(current)) previous = current;
            SetSelection(events, null);
        }

        /// <summary>Moves to the next or previous available control in hierarchy order, wrapping at the ends.</summary>
        public void Move(EventSystem events, bool backwards)
        {
            if (events == null || root == null) return;
            var available = root.GetComponentsInChildren<Selectable>().Where(IsAvailable).ToArray();
            if (available.Length == 0)
            {
                Release(events);
                return;
            }

            var selected = events.currentSelectedGameObject;
            int index = Array.FindIndex(available, control => control.gameObject == selected);
            if (index < 0 && IsAvailable(previous))
                index = Array.IndexOf(available, previous);
            if (index < 0) index = backwards ? 0 : -1;
            int direction = backwards ? -1 : 1;
            previous = available[(index + direction + available.Length) % available.Length];
            SetSelection(events, previous.gameObject);
        }

        private static void SetSelection(EventSystem events, GameObject target)
        {
            if (events == null || events.alreadySelecting) return;
            events.SetSelectedGameObject(target);
        }

        private bool Owns(GameObject target) => target != null && root != null && target.transform.IsChildOf(root);

        private bool IsAvailable(Selectable control) =>
            control != null && control.isActiveAndEnabled && control.IsInteractable() && Owns(control.gameObject);
    }
}
