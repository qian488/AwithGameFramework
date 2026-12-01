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

            if (previous != null) events.SetSelectedGameObject(previous.gameObject);
            else if (Owns(selected)) events.SetSelectedGameObject(null);
        }

        /// <summary>Remembers and releases any selection owned by this hierarchy.</summary>
        public void Release(EventSystem events)
        {
            if (events == null || !Owns(events.currentSelectedGameObject)) return;
            var current = events.currentSelectedGameObject.GetComponent<Selectable>();
            if (IsAvailable(current)) previous = current;
            events.SetSelectedGameObject(null);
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
            if (index < 0) index = backwards ? 0 : -1;
            int direction = backwards ? -1 : 1;
            previous = available[(index + direction + available.Length) % available.Length];
            events.SetSelectedGameObject(previous.gameObject);
        }

        private bool Owns(GameObject target) => target != null && root != null && target.transform.IsChildOf(root);

        private bool IsAvailable(Selectable control) =>
            control != null && control.isActiveAndEnabled && control.IsInteractable() && Owns(control.gameObject);
    }
}
