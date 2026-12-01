using System.Collections;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Unity.Hosting;
using AwithGameFrame.Unity.Presentation;
using NUnit.Framework;
using Test.Application.Protocol;
using Test.Client.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Test.Client.Tests
{
    public sealed class TournamentLobbyInputTests
    {
        [UnityTest]
        public IEnumerator KeyboardAndGamepadUseNativeLobbyControls()
        {
            var prefab = Resources.Load<GameObject>("Tournament/Lobby");
            Assert.That(prefab, Is.Not.Null);
            var lobby = Object.Instantiate(prefab).GetComponent<TournamentLobbyView>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            try
            {
                int ready = 0;
                lobby.Initialize("http://127.0.0.1:17840", "room", "Wayfarer", null, () =>
                {
                    ready++;
                    return Task.CompletedTask;
                }, null, null);
                lobby.Present("join", "Join a tournament", null, 0, true, false, false);
                yield return null;
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(lobby.Player.gameObject));
                keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
                InputSystem.Update();
                yield return null;
                yield return null;
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(lobby.Join.gameObject));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());

                lobby.Present("join", "Join a tournament", null, 0, true, false, false);
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(lobby.Join.gameObject));
                lobby.Join.enabled = false;
                lobby.Present("join", "Join a tournament", null, 0, true, false, false);
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(lobby.Player.gameObject));
                InputSystem.Update();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Tab));
                InputSystem.Update();
                yield return null;
                yield return null;
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(lobby.Back.gameObject));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift, Key.Tab));
                InputSystem.Update();
                yield return null;
                yield return null;
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(lobby.Player.gameObject));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());

                var state = new PvpTournamentState { ConnectedMask = 3, RoundNumber = 1, Mode = "rain-pass" };
                lobby.Present("lobby", "Both players connected", state, 0, false, true, false);
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(lobby.Ready.gameObject));
                gamepad.MakeCurrent();
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.South));
                yield return null;
                yield return null;
                Assert.That(ready, Is.EqualTo(1));
                EventSystem events = EventSystem.current;
                lobby.Hide();
                Assert.That(events.currentSelectedGameObject, Is.Null);
            }
            finally
            {
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(gamepad);
                Object.Destroy(lobby.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator ModalRestoresPreviousNativeControlAndSkipsDisabledSelection()
        {
            var run = VerifyModalSelectionAsync();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();
        }

        private static async Task VerifyModalSelectionAsync()
        {
            var host = new GameHost();
            var container = new GameObject("View focus test", typeof(RectTransform));
            var eventHost = EventSystem.current == null ? new GameObject("Focus events", typeof(EventSystem)) : null;
            var events = EventSystem.current;
            await using var resources = new ResourceStore(new UnityResourceLoader());
            var views = new ViewService(host.Context, new UnityViewFactory((RectTransform)container.transform), resources);
            try
            {
                var background = await views.OpenAsync(new ViewRequest("Tournament/GeneratedView"));
                var root = container.transform.GetChild(0);
                var prototype = root.GetComponentInChildren<UnityPrototypeView>();
                var server = prototype.Get<UnityEngine.UI.InputField>("server");
                var other = prototype.Get<UnityEngine.UI.InputField>("room");
                Assert.That(events.currentSelectedGameObject, Is.EqualTo(server.gameObject));
                events.SetSelectedGameObject(other.gameObject);

                var modal = await views.OpenAsync(new ViewRequest("RainPassContract/Settings", 10, modal: true));
                Assert.That(events.currentSelectedGameObject.transform.IsChildOf(container.transform.GetChild(1)), Is.True);
                await modal.CloseAsync();
                Assert.That(events.currentSelectedGameObject, Is.EqualTo(other.gameObject));

                modal = await views.OpenAsync(new ViewRequest("RainPassContract/Settings", 10, modal: true));
                other.enabled = false;
                await modal.CloseAsync();
                Assert.That(events.currentSelectedGameObject, Is.EqualTo(server.gameObject));
                await background.CloseAsync();
                Assert.That(events.currentSelectedGameObject, Is.Null);
            }
            finally
            {
                try { await views.StopAsync(); }
                finally
                {
                    Object.Destroy(container);
                    if (eventHost != null) Object.Destroy(eventHost);
                }
            }
        }
    }
}
