using System;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal static class TrunkDuelUiWidgets
    {
        internal static RectTransform AddRect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        internal static Text AddText(Transform parent, string name, string caption, float height)
        {
            var rect = AddRect(parent, name);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 19;
            text.color = new Color32(231, 244, 226, 255);
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = caption;
            return text;
        }

        internal static Button AddButton(Transform parent, string name, string caption, Action action)
        {
            var rect = AddRect(parent, name);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color32(73, 113, 91, 255);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => action());
            var label = AddText(rect, name + " Caption", caption, 40).rectTransform;
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.one;
            label.offsetMin = label.offsetMax = Vector2.zero;
            return button;
        }

        internal static InputField AddInput(Transform parent, string name)
        {
            var rect = AddRect(parent, "M001 Profile Name");
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color32(47, 79, 63, 255);
            var field = rect.gameObject.AddComponent<InputField>();
            var value = AddText(rect, "Name", "", 40);
            var placeholder = AddText(rect, "Placeholder", "Local profile name", 40);
            foreach (var element in new[] { value.rectTransform, placeholder.rectTransform })
            {
                element.anchorMin = Vector2.zero;
                element.anchorMax = Vector2.one;
                element.offsetMin = element.offsetMax = Vector2.zero;
            }
            placeholder.color = new Color32(166, 189, 174, 255);
            field.targetGraphic = image;
            field.textComponent = value;
            field.placeholder = placeholder;
            field.characterLimit = 24;
            field.text = name;
            return field;
        }

        internal static string FormatReward(int gold, int shards)
        {
            if (gold == 0) return $"{shards} shards";
            if (shards == 0) return $"{gold} gold";
            return $"{gold} gold + {shards} shards";
        }

        internal static RectTransform AddButtonRow(Transform parent, string name)
        {
            var row = AddRect(parent, name);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 7;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            return row;
        }
    }
}
